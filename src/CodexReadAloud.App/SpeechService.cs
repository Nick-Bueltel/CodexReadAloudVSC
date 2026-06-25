namespace CodexReadAloud.App;

internal sealed class SpeechService : IDisposable
{
    private const int SvsFlagsAsync = 1;
    private const int SvsFPurgeBeforeSpeak = 2;

    private readonly Queue<CodexSpeechMessage> _queue = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly object _sync = new();
    private readonly Thread _worker;
    private volatile bool _disposed;
    private volatile bool _stopRequested;
    private bool _isSpeaking;
    private object? _voice;

    public SpeechService()
    {
        _worker = new Thread(Work)
        {
            IsBackground = true,
            Name = "Codex read-aloud speech"
        };
        _worker.SetApartmentState(ApartmentState.STA);
        _worker.Start();
    }

    public event EventHandler<string>? Error;
    public event EventHandler<CodexSpeechMessage>? Speaking;
    public event EventHandler? QueueChanged;

    public int QueuedCount
    {
        get
        {
            lock (_sync)
            {
                return _queue.Count;
            }
        }
    }

    public bool IsSpeaking
    {
        get
        {
            lock (_sync)
            {
                return _isSpeaking;
            }
        }
    }

    public IReadOnlyList<string> GetVoices()
    {
        try
        {
            var sapiType = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (sapiType is null)
            {
                return Array.Empty<string>();
            }

            dynamic voice = Activator.CreateInstance(sapiType)!;
            dynamic voices = voice.GetVoices();
            var names = new List<string>();
            for (var i = 0; i < voices.Count; i++)
            {
                names.Add((string)voices.Item(i).GetDescription());
            }

            return names;
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public void Enqueue(CodexSpeechMessage message)
    {
        if (!_disposed)
        {
            lock (_sync)
            {
                _queue.Enqueue(message);
            }

            QueueChanged?.Invoke(this, EventArgs.Empty);
            _signal.Set();
        }
    }

    public void SpeakSystemMessage(string text)
    {
        Enqueue(new CodexSpeechMessage(
            $"system:{Guid.NewGuid()}",
            string.Empty,
            "Codex Read Aloud",
            null,
            text,
            "system",
            DateTime.UtcNow));
    }

    public void Stop()
    {
        lock (_sync)
        {
            _queue.Clear();
            _stopRequested = true;
        }

        QueueChanged?.Invoke(this, EventArgs.Empty);
        _signal.Set();
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _signal.Set();
        _signal.Dispose();
    }

    private void Work()
    {
        try
        {
            var sapiType = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (sapiType is null)
            {
                Error?.Invoke(this, "SAPI.SpVoice is not available on this machine.");
                return;
            }

            _voice = Activator.CreateInstance(sapiType);
            if (_voice is null)
            {
                Error?.Invoke(this, "Could not initialize Windows speech.");
                return;
            }

            while (!_disposed)
            {
                if (_stopRequested)
                {
                    PurgeSpeech(_voice);
                }

                var message = DequeueNextMessage();
                if (message is null)
                {
                    _signal.WaitOne(250);
                    continue;
                }

                SpeakMessage(_voice, message);
            }
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex.Message);
        }
    }

    private CodexSpeechMessage? DequeueNextMessage()
    {
        CodexSpeechMessage? message;
        lock (_sync)
        {
            if (_queue.Count == 0)
            {
                return null;
            }

            _stopRequested = false;
            _isSpeaking = true;
            message = _queue.Dequeue();
        }

        QueueChanged?.Invoke(this, EventArgs.Empty);
        return message;
    }

    private void SpeakMessage(dynamic voice, CodexSpeechMessage message)
    {
        try
        {
            Speaking?.Invoke(this, message);
            ApplyVoice(voice, message.VoiceName);
            Speak(voice, $"{message.ProjectName}. {message.Text}");
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, ex.Message);
        }
        finally
        {
            lock (_sync)
            {
                _isSpeaking = false;
            }

            QueueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static void ApplyVoice(dynamic voice, string? voiceName)
    {
        if (string.IsNullOrWhiteSpace(voiceName))
        {
            return;
        }

        dynamic voices = voice.GetVoices();
        for (var i = 0; i < voices.Count; i++)
        {
            dynamic token = voices.Item(i);
            if (string.Equals((string)token.GetDescription(), voiceName, StringComparison.OrdinalIgnoreCase))
            {
                voice.Voice = token;
                return;
            }
        }
    }

    private void Speak(dynamic voice, string text)
    {
        voice.Speak(text, SvsFlagsAsync | SvsFPurgeBeforeSpeak);

        while (!_disposed && !_stopRequested)
        {
            var done = (bool)voice.WaitUntilDone(100);
            if (done)
            {
                break;
            }
        }

        if (_stopRequested)
        {
            PurgeSpeech(voice);
        }
    }

    private static void PurgeSpeech(dynamic voice)
    {
        voice.Speak(string.Empty, SvsFlagsAsync | SvsFPurgeBeforeSpeak);
    }
}
