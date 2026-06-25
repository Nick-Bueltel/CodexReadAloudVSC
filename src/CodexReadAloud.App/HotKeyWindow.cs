namespace CodexReadAloud.App;

internal sealed class HotKeyWindow : NativeWindow, IDisposable
{
    private const int ToggleProjectHotKeyId = 100;
    private const int ReplayLastHotKeyId = 101;
    private const int ToggleProgressHotKeyId = 102;
    private const int StopSpeechHotKeyId = 103;
    private const int ReadSelectedTextHotKeyId = 104;
    private readonly HashSet<int> _registeredIds = new();

    public HotKeyWindow()
    {
        CreateHandle(new CreateParams());
    }

    public event EventHandler? ToggleProjectPressed;
    public event EventHandler? ReplayLastPressed;
    public event EventHandler? ToggleProgressPressed;
    public event EventHandler? StopSpeechPressed;
    public event EventHandler? ReadSelectedTextPressed;

    public IReadOnlyList<string> Register(HotKeySettings settings)
    {
        UnregisterAll();
        var failures = new List<string>();
        RegisterOne(ToggleProjectHotKeyId, settings.ToggleProject, "toggle active project", failures);
        RegisterOne(ReplayLastHotKeyId, settings.ReplayLast, "replay last message", failures);
        RegisterOne(ToggleProgressHotKeyId, settings.ToggleProgress, "toggle progress updates", failures);
        RegisterOne(StopSpeechHotKeyId, settings.StopSpeech, "stop speech", failures);
        RegisterOne(ReadSelectedTextHotKeyId, settings.ReadSelectedText, "read selected text", failures);
        return failures;
    }

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WmHotKey)
        {
            switch (m.WParam.ToInt32())
            {
                case ToggleProjectHotKeyId:
                    ToggleProjectPressed?.Invoke(this, EventArgs.Empty);
                    break;
                case ReplayLastHotKeyId:
                    ReplayLastPressed?.Invoke(this, EventArgs.Empty);
                    break;
                case ToggleProgressHotKeyId:
                    ToggleProgressPressed?.Invoke(this, EventArgs.Empty);
                    break;
                case StopSpeechHotKeyId:
                    StopSpeechPressed?.Invoke(this, EventArgs.Empty);
                    break;
                case ReadSelectedTextHotKeyId:
                    ReadSelectedTextPressed?.Invoke(this, EventArgs.Empty);
                    break;
            }

            return;
        }

        base.WndProc(ref m);
    }

    public static HotKeySettings Defaults() => new();

    public static bool TryNormalizeChord(string chord, out string normalized, out string error)
    {
        normalized = string.Empty;
        if (!TryParseChord(chord, out var modifiers, out var key, out error))
        {
            return false;
        }

        normalized = FormatChord(modifiers, key);
        return true;
    }

    public static string FormatChord(HotKeyModifiers modifiers, Keys key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(HotKeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotKeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(HotKeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(HotKeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(FormatKey(key));
        return string.Join("+", parts);
    }

    public static bool TryParseChord(string chord, out HotKeyModifiers modifiers, out Keys key, out string error)
    {
        modifiers = HotKeyModifiers.None;
        key = Keys.None;
        error = string.Empty;

        var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            error = "Hotkey is empty.";
            return false;
        }

        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotKeyModifiers.Control;
                continue;
            }

            if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotKeyModifiers.Shift;
                continue;
            }

            if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotKeyModifiers.Alt;
                continue;
            }

            if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= HotKeyModifiers.Windows;
                continue;
            }

            if (key != Keys.None)
            {
                error = "Only one non-modifier key is allowed.";
                return false;
            }

            if (!TryParseKey(part, out key))
            {
                error = $"Unknown key: {part}.";
                return false;
            }
        }

        if (key == Keys.None)
        {
            error = "Hotkey needs a non-modifier key.";
            return false;
        }

        if ((modifiers & (HotKeyModifiers.Control | HotKeyModifiers.Shift | HotKeyModifiers.Alt | HotKeyModifiers.Windows)) == 0)
        {
            error = "Hotkey needs at least one modifier.";
            return false;
        }

        return true;
    }

    private void RegisterOne(int id, string chord, string actionLabel, List<string> failures)
    {
        if (!TryParseChord(chord, out var modifiers, out var key, out var error))
        {
            failures.Add($"{actionLabel}: {error}");
            return;
        }

        var label = FormatChord(modifiers, key);
        var registered = NativeMethods.RegisterHotKey(
            Handle,
            id,
            modifiers | HotKeyModifiers.NoRepeat,
            (uint)key);

        if (registered)
        {
            _registeredIds.Add(id);
        }
        else
        {
            failures.Add($"{actionLabel}: {label}");
        }
    }

    private void UnregisterAll()
    {
        foreach (var id in _registeredIds.ToArray())
        {
            NativeMethods.UnregisterHotKey(Handle, id);
        }

        _registeredIds.Clear();
    }

    private static bool TryParseKey(string value, out Keys key)
    {
        key = Keys.None;
        if (value.Length == 1)
        {
            var c = char.ToUpperInvariant(value[0]);
            if (c is >= 'A' and <= 'Z')
            {
                key = (Keys)c;
                return true;
            }

            if (c is >= '0' and <= '9')
            {
                key = (Keys)((int)Keys.D0 + (c - '0'));
                return true;
            }
        }

        if (value.StartsWith('F') &&
            int.TryParse(value[1..], out var functionKey) &&
            functionKey is >= 1 and <= 24)
        {
            key = (Keys)((int)Keys.F1 + functionKey - 1);
            return true;
        }

        return Enum.TryParse(value, ignoreCase: true, out key) && key != Keys.None;
    }

    private static string FormatKey(Keys key)
    {
        if ((int)key >= (int)Keys.A && (int)key <= (int)Keys.Z)
        {
            return key.ToString();
        }

        if ((int)key >= (int)Keys.D0 && (int)key <= (int)Keys.D9)
        {
            return ((int)key - (int)Keys.D0).ToString();
        }

        return key.ToString();
    }
}
