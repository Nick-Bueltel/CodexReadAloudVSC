using System.Text.Json.Serialization;

namespace CodexReadAloud.App;

internal sealed class AppSettings
{
    public bool IncludeCommentary { get; set; }
    public bool SkipCodeBlocks { get; set; } = true;
    public int Rate { get; set; } = 1;
    public int Volume { get; set; } = 100;
    public string HotKey { get; set; } = "Ctrl+Alt+F12";
    public HotKeySettings HotKeys { get; set; } = new();
    public Dictionary<string, ProjectSettings> Projects { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed class HotKeySettings
{
    public string ToggleProject { get; set; } = "Ctrl+Alt+F12";
    public string ReplayLast { get; set; } = "Ctrl+Alt+F11";
    public string ToggleProgress { get; set; } = "Ctrl+Alt+F10";
    public string StopSpeech { get; set; } = "Ctrl+Shift+Alt+S";
    public string ReadSelectedText { get; set; } = "Ctrl+Shift+Alt+R";

    public HotKeySettings Clone()
    {
        return new HotKeySettings
        {
            ToggleProject = ToggleProject,
            ReplayLast = ReplayLast,
            ToggleProgress = ToggleProgress,
            StopSpeech = StopSpeech,
            ReadSelectedText = ReadSelectedText
        };
    }
}

internal sealed class ProjectSettings
{
    public bool Enabled { get; set; }
    public string? VoiceName { get; set; }
}

internal sealed class ProjectState
{
    public ProjectState(string root)
    {
        Root = root;
        Name = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(Name))
        {
            Name = root;
        }
    }

    public string Root { get; }
    public string Name { get; }
    public bool Enabled { get; set; }
    public string? VoiceName { get; set; }
    public CodexSpeechMessage? LastMessage { get; set; }
    public int PendingCount => Pending.Count;
    public DateTime LastSeenUtc { get; set; }
    public Queue<CodexSpeechMessage> Pending { get; } = new();
}

internal sealed record CodexSpeechMessage(
    string Id,
    string ProjectRoot,
    string ProjectName,
    string? VoiceName,
    string Text,
    string Phase,
    DateTime TimestampUtc);

internal sealed record CodexSessionMessage(
    string Id,
    string SessionPath,
    string ProjectRoot,
    string Text,
    string Phase,
    DateTime TimestampUtc);

[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppJsonSerializerContext : JsonSerializerContext;
