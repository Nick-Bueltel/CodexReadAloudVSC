namespace CodexReadAloud.App;

internal sealed class OptionsForm : Form
{
    private readonly TrayAppContext _context;
    private readonly Dictionary<string, TextBox> _hotKeyBoxes = new();
    private readonly Button _save = new();
    private readonly Button _defaults = new();
    private readonly Button _cancel = new();

    public OptionsForm(TrayAppContext context)
    {
        _context = context;
        Text = "Codex Read Aloud Options";
        StartPosition = FormStartPosition.CenterScreen;
        Width = 560;
        Height = 340;
        MinimumSize = new Size(480, 300);
        BuildLayout();
        LoadSettings(context.HotKeys);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        var hint = new Label
        {
            Text = "Click a field, then press the keyboard chord you want to use.",
            AutoSize = true,
            Dock = DockStyle.Fill
        };
        root.Controls.Add(hint, 0, 0);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(0, 12, 0, 12)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(grid, 0, 1);

        AddHotKeyRow(grid, 0, "Toggle active project", nameof(HotKeySettings.ToggleProject));
        AddHotKeyRow(grid, 1, "Replay last message", nameof(HotKeySettings.ReplayLast));
        AddHotKeyRow(grid, 2, "Toggle progress updates", nameof(HotKeySettings.ToggleProgress));
        AddHotKeyRow(grid, 3, "Stop speech", nameof(HotKeySettings.StopSpeech));
        AddHotKeyRow(grid, 4, "Read selected text", nameof(HotKeySettings.ReadSelectedText));

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };

        _cancel.Text = "Cancel";
        _cancel.AutoSize = true;
        _cancel.Click += (_, _) => Hide();
        buttons.Controls.Add(_cancel);

        _save.Text = "Save";
        _save.AutoSize = true;
        _save.Click += (_, _) => Save();
        buttons.Controls.Add(_save);

        _defaults.Text = "Defaults";
        _defaults.AutoSize = true;
        _defaults.Click += (_, _) => LoadSettings(HotKeyWindow.Defaults());
        buttons.Controls.Add(_defaults);

        root.Controls.Add(buttons, 0, 2);
    }

    private void AddHotKeyRow(TableLayoutPanel grid, int row, string labelText, string key)
    {
        var label = new Label
        {
            Text = labelText,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Padding = new Padding(0, 6, 0, 0)
        };
        grid.Controls.Add(label, 0, row);

        var textBox = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            Tag = key
        };
        textBox.KeyDown += CaptureHotKey;
        _hotKeyBoxes[key] = textBox;
        grid.Controls.Add(textBox, 1, row);
    }

    private void CaptureHotKey(object? sender, KeyEventArgs args)
    {
        if (sender is not TextBox textBox)
        {
            return;
        }

        if (args.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu)
        {
            args.SuppressKeyPress = true;
            return;
        }

        var modifiers = HotKeyModifiers.None;
        if (args.Control)
        {
            modifiers |= HotKeyModifiers.Control;
        }

        if (args.Shift)
        {
            modifiers |= HotKeyModifiers.Shift;
        }

        if (args.Alt)
        {
            modifiers |= HotKeyModifiers.Alt;
        }

        textBox.Text = HotKeyWindow.FormatChord(modifiers, args.KeyCode);
        args.SuppressKeyPress = true;
    }

    public void LoadSettings(HotKeySettings settings)
    {
        _hotKeyBoxes[nameof(HotKeySettings.ToggleProject)].Text = settings.ToggleProject;
        _hotKeyBoxes[nameof(HotKeySettings.ReplayLast)].Text = settings.ReplayLast;
        _hotKeyBoxes[nameof(HotKeySettings.ToggleProgress)].Text = settings.ToggleProgress;
        _hotKeyBoxes[nameof(HotKeySettings.StopSpeech)].Text = settings.StopSpeech;
        _hotKeyBoxes[nameof(HotKeySettings.ReadSelectedText)].Text = settings.ReadSelectedText;
    }

    private void Save()
    {
        var settings = new HotKeySettings
        {
            ToggleProject = _hotKeyBoxes[nameof(HotKeySettings.ToggleProject)].Text,
            ReplayLast = _hotKeyBoxes[nameof(HotKeySettings.ReplayLast)].Text,
            ToggleProgress = _hotKeyBoxes[nameof(HotKeySettings.ToggleProgress)].Text,
            StopSpeech = _hotKeyBoxes[nameof(HotKeySettings.StopSpeech)].Text,
            ReadSelectedText = _hotKeyBoxes[nameof(HotKeySettings.ReadSelectedText)].Text
        };

        var errors = Validate(settings);
        if (errors.Count > 0)
        {
            MessageBox.Show(
                this,
                string.Join(Environment.NewLine, errors),
                "Invalid hotkeys",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        _context.UpdateHotKeys(settings);
        Hide();
    }

    private static IReadOnlyList<string> Validate(HotKeySettings settings)
    {
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ValidateOne("Toggle active project", settings.ToggleProject, errors, seen, value => settings.ToggleProject = value);
        ValidateOne("Replay last message", settings.ReplayLast, errors, seen, value => settings.ReplayLast = value);
        ValidateOne("Toggle progress updates", settings.ToggleProgress, errors, seen, value => settings.ToggleProgress = value);
        ValidateOne("Stop speech", settings.StopSpeech, errors, seen, value => settings.StopSpeech = value);
        ValidateOne("Read selected text", settings.ReadSelectedText, errors, seen, value => settings.ReadSelectedText = value);

        return errors;
    }

    private static void ValidateOne(
        string label,
        string chord,
        List<string> errors,
        HashSet<string> seen,
        Action<string> normalize)
    {
        if (!HotKeyWindow.TryNormalizeChord(chord, out var normalized, out var error))
        {
            errors.Add($"{label}: {error}");
            return;
        }

        if (!seen.Add(normalized))
        {
            errors.Add($"{label}: duplicate hotkey {normalized}.");
            return;
        }

        normalize(normalized);
    }
}
