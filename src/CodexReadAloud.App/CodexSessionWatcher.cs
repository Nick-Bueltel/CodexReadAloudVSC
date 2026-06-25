using System.Text;
using System.Text.Json;

namespace CodexReadAloud.App;

internal sealed class CodexSessionWatcher : IDisposable
{
    private readonly string _sessionsRoot;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly Dictionary<string, SessionState> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seenMessages = new(StringComparer.Ordinal);
    private DateTime _lastScanUtc = DateTime.MinValue;
    private bool _includeCommentary;

    public CodexSessionWatcher(string? codexHome = null)
    {
        var home = codexHome ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".codex");
        _sessionsRoot = Path.Combine(home, "sessions");
        _pollTimer = new System.Windows.Forms.Timer { Interval = 750 };
        _pollTimer.Tick += (_, _) => Poll();
    }

    public event EventHandler<string>? Error;
    public event EventHandler<string>? ProjectDiscovered;
    public event EventHandler<CodexSessionMessage>? MessageReceived;

    public IReadOnlyCollection<string> ProjectRoots =>
        _sessions.Values
            .Where(session => !string.IsNullOrWhiteSpace(session.ProjectRoot))
            .Select(session => session.ProjectRoot!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public void Start(bool includeCommentary)
    {
        _includeCommentary = includeCommentary;
        ScanSessions();
        _pollTimer.Start();
    }

    public void SetIncludeCommentary(bool includeCommentary)
    {
        _includeCommentary = includeCommentary;
    }

    public void Dispose()
    {
        _pollTimer.Dispose();
    }

    private void Poll()
    {
        try
        {
            if ((DateTime.UtcNow - _lastScanUtc).TotalSeconds >= 5)
            {
                ScanSessions();
            }

            foreach (var session in _sessions.Values.ToArray())
            {
                ReadNewLines(session);
            }
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex.Message);
        }
    }

    private void ScanSessions()
    {
        _lastScanUtc = DateTime.UtcNow;
        if (!Directory.Exists(_sessionsRoot))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(_sessionsRoot, "*.jsonl", SearchOption.AllDirectories))
        {
            if (_sessions.ContainsKey(path))
            {
                continue;
            }

            var session = new SessionState(path);
            LoadMetadata(session);
            session.Offset = new FileInfo(path).Length;
            _sessions[path] = session;

            if (!string.IsNullOrWhiteSpace(session.ProjectRoot))
            {
                ProjectDiscovered?.Invoke(this, session.ProjectRoot);
            }
        }
    }

    private void LoadMetadata(SessionState session)
    {
        try
        {
            foreach (var line in File.ReadLines(session.Path).Take(200))
            {
                if (TryReadProjectRoot(line, out var root))
                {
                    session.ProjectRoot = NormalizeRoot(root);
                    return;
                }
            }
        }
        catch
        {
            // Metadata can be retried as the file grows.
        }
    }

    private void ReadNewLines(SessionState session)
    {
        var info = new FileInfo(session.Path);
        if (!info.Exists)
        {
            return;
        }

        if (info.Length < session.Offset)
        {
            session.Offset = 0;
            session.PartialLine = string.Empty;
        }

        if (info.Length == session.Offset)
        {
            return;
        }

        using var stream = new FileStream(session.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Seek(session.Offset, SeekOrigin.Begin);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var chunk = reader.ReadToEnd();
        session.Offset = stream.Position;

        if (string.IsNullOrEmpty(chunk))
        {
            return;
        }

        var combined = session.PartialLine + chunk;
        var lines = combined.Split('\n');
        var ended = combined.EndsWith('\n');
        session.PartialLine = ended ? string.Empty : lines[^1];
        var lineCount = ended ? lines.Length : lines.Length - 1;

        for (var i = 0; i < lineCount; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(session.ProjectRoot) && TryReadProjectRoot(line, out var root))
            {
                session.ProjectRoot = NormalizeRoot(root);
                ProjectDiscovered?.Invoke(this, session.ProjectRoot);
            }

            var message = TryReadMessage(session, line);
            if (message is null || !_seenMessages.Add(message.Id))
            {
                continue;
            }

            MessageReceived?.Invoke(this, message);
        }
    }

    private CodexSessionMessage? TryReadMessage(SessionState session, string line)
    {
        if (string.IsNullOrWhiteSpace(session.ProjectRoot))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var type) || type.GetString() != "response_item")
            {
                return null;
            }

            if (!root.TryGetProperty("payload", out var payload))
            {
                return null;
            }

            if (!payload.TryGetProperty("type", out var payloadType) || payloadType.GetString() != "message")
            {
                return null;
            }

            if (!payload.TryGetProperty("role", out var role) || role.GetString() != "assistant")
            {
                return null;
            }

            var phase = payload.TryGetProperty("phase", out var phaseElement)
                ? phaseElement.GetString() ?? string.Empty
                : string.Empty;
            var isFinal = phase is "final_answer" or "final";
            if (!_includeCommentary && !isFinal)
            {
                return null;
            }

            if (_includeCommentary && !isFinal && phase != "commentary")
            {
                return null;
            }

            if (!payload.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var parts = new List<string>();
            foreach (var item in content.EnumerateArray())
            {
                if (item.TryGetProperty("type", out var contentType) &&
                    contentType.GetString() == "output_text" &&
                    item.TryGetProperty("text", out var textElement))
                {
                    var text = textElement.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        parts.Add(text);
                    }
                }
            }

            var finalText = string.Join(Environment.NewLine, parts).Trim();
            if (string.IsNullOrWhiteSpace(finalText))
            {
                return null;
            }

            var id = payload.TryGetProperty("id", out var idElement)
                ? idElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(id))
            {
                id = $"{session.Path}:{session.Offset}:{finalText.GetHashCode()}";
            }

            var timestamp = root.TryGetProperty("timestamp", out var timestampElement) &&
                DateTime.TryParse(timestampElement.GetString(), out var parsed)
                    ? parsed.ToUniversalTime()
                    : DateTime.UtcNow;

            return new CodexSessionMessage(id, session.Path, session.ProjectRoot, finalText, phase, timestamp);
        }
        catch
        {
            return null;
        }
    }

    private static bool TryReadProjectRoot(string line, out string root)
    {
        root = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("type", out var type) &&
                type.GetString() == "session_meta" &&
                doc.RootElement.TryGetProperty("payload", out var payload) &&
                payload.TryGetProperty("cwd", out var cwd))
            {
                root = cwd.GetString() ?? string.Empty;
                return !string.IsNullOrWhiteSpace(root);
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static string NormalizeRoot(string root)
    {
        try
        {
            return Path.GetFullPath(root.Trim());
        }
        catch
        {
            return root.Trim();
        }
    }

    private sealed class SessionState
    {
        public SessionState(string path)
        {
            Path = path;
        }

        public string Path { get; }
        public string? ProjectRoot { get; set; }
        public long Offset { get; set; }
        public string PartialLine { get; set; } = string.Empty;
    }
}
