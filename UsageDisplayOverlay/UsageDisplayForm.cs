using System.Drawing.Drawing2D;

namespace UsageDisplayOverlay;

internal sealed class UsageDisplayForm : Form
{
    private const int QuitHotkey = 200;
    private const int EditHotkey = 201;
    private static readonly Size CompactSize = new(286, 120);
    private static readonly Size EditorSize = new(372, 340);

    private readonly UsageProvider _usageProvider;
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Dictionary<string, TextBox> _colorInputs = new();
    private readonly Label _editorStatus = new();
    private readonly Button _saveButton = new();
    private readonly Button _cancelButton = new();

    private DisplaySettings _settings;
    private UsageSnapshot _usage = UsageSnapshot.Unavailable;
    private bool _dragging;
    private bool _editMode;
    private Point _dragOffset;

    public UsageDisplayForm()
    {
        _usageProvider = new UsageProvider(AppContext.BaseDirectory);
        _settings = DisplaySettings.Load(AppContext.BaseDirectory);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(17, 20, 26);
        ForeColor = Color.White;
        Size = CompactSize;
        ApplyRoundedWindowRegion();

        var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);
        Location = new Point(screen.Right - Width - 28, screen.Top + 120);

        BuildEditorControls();

        _timer.Interval = 1500;
        _timer.Tick += (_, _) =>
        {
            _usage = _usageProvider.Read();
            Invalidate();
        };

        MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (SettingsButtonBounds.Contains(e.Location))
            {
                ToggleEditMode();
                return;
            }

            _dragging = true;
            _dragOffset = e.Location;
        };
        MouseMove += (_, e) =>
        {
            if (!_dragging) return;
            Location = PointToScreen(new Point(e.X - _dragOffset.X, e.Y - _dragOffset.Y));
        };
        MouseUp += (_, _) => _dragging = false;
    }

    private Rectangle SettingsButtonBounds => new(ClientSize.Width - 62, 14, 42, 24);

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        NativeMethods.RegisterHotKey(Handle, QuitHotkey, NativeMethods.ModControl | NativeMethods.ModAlt, NativeMethods.VkQ);
        NativeMethods.RegisterHotKey(Handle, EditHotkey, NativeMethods.ModControl | NativeMethods.ModAlt, NativeMethods.VkE);
        _usage = _usageProvider.Read();
        _timer.Start();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        NativeMethods.UnregisterHotKey(Handle, QuitHotkey);
        NativeMethods.UnregisterHotKey(Handle, EditHotkey);
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WmHotkey)
        {
            var id = m.WParam.ToInt32();
            if (id == QuitHotkey)
            {
                Close();
                return;
            }

            if (id == EditHotkey)
            {
                ToggleEditMode();
                return;
            }
        }

        base.WndProc(ref m);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        DrawCard(g);
        if (_editMode)
        {
            DrawEditorShell(g);
        }
        else
        {
            DrawUsage(g);
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyRoundedWindowRegion();
    }

    private void DrawCard(Graphics g)
    {
        var bg = DisplaySettings.ToColor(_settings.BackgroundColor);
        var borderColor = DisplaySettings.ToColor(_settings.BorderColor);
        var card = new Rectangle(6, 6, ClientSize.Width - 12, ClientSize.Height - 12);

        using var shadowPath = RoundedRect(new Rectangle(card.X + 2, card.Y + 3, card.Width, card.Height), 12);
        using var shadow = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
        g.FillPath(shadow, shadowPath);

        using var path = RoundedRect(card, 12);
        using var bgBrush = new LinearGradientBrush(card, Lighten(bg, 10), bg, LinearGradientMode.Vertical);
        using var border = new Pen(Color.FromArgb(180, borderColor), 1);
        g.FillPath(bgBrush, path);
        g.DrawPath(border, path);
    }

    private void DrawUsage(Graphics g)
    {
        using var titleFont = new Font("Segoe UI", 11, FontStyle.Bold);
        using var buttonFont = new Font("Segoe UI", 8, FontStyle.Bold);
        using var textBrush = new SolidBrush(DisplaySettings.ToColor(_settings.TextColor));
        using var buttonBrush = new SolidBrush(Color.FromArgb(34, 255, 255, 255));
        using var buttonBorder = new Pen(Color.FromArgb(52, 255, 255, 255), 1);

        g.DrawString("Codex usage", titleFont, textBrush, 18, 16);

        using (var buttonPath = RoundedRect(SettingsButtonBounds, 8))
        {
            g.FillPath(buttonBrush, buttonPath);
            g.DrawPath(buttonBorder, buttonPath);
        }
        TextRenderer.DrawText(
            g,
            "SET",
            buttonFont,
            SettingsButtonBounds,
            DisplaySettings.ToColor(_settings.TextColor),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        DrawUsageRow(g, "5h", _usage.FiveHourRemaining, _usage.FiveHourTotal, _usage.IsReal, 20, 52, DisplaySettings.ToColor(_settings.FiveHourColor));
        DrawUsageRow(g, "7d", _usage.SevenDayRemaining, _usage.SevenDayTotal, _usage.IsReal, 20, 82, DisplaySettings.ToColor(_settings.SevenDayColor));
    }

    private void DrawUsageRow(Graphics g, string label, double remaining, double total, bool isReal, int x, int y, Color normalColor)
    {
        var percent = !isReal || total <= 0 ? 0.0 : Math.Clamp(remaining / total, 0, 1);
        var fillColor = GetThresholdColor(percent, normalColor);

        using var labelFont = new Font("Segoe UI", 9, FontStyle.Bold);
        using var percentFont = new Font("Segoe UI", 9, FontStyle.Bold);
        using var textBrush = new SolidBrush(DisplaySettings.ToColor(_settings.TextColor));
        using var trackBrush = new SolidBrush(DisplaySettings.ToColor(_settings.TrackColor));
        using var fillBrush = new SolidBrush(isReal ? fillColor : Color.FromArgb(96, 104, 120));

        g.DrawString(label, labelFont, textBrush, x, y - 5);

        var bar = new Rectangle(x + 34, y, 170, 13);
        using var track = RoundedRect(bar, 7);
        g.FillPath(trackBrush, track);

        if (isReal && percent > 0)
        {
            var fill = new Rectangle(bar.X, bar.Y, Math.Max(6, (int)Math.Round(bar.Width * percent)), bar.Height);
            using var fillPath = RoundedRect(fill, 7);
            g.FillPath(fillBrush, fillPath);
        }

        var pctText = isReal ? $"{Math.Round(percent * 100):0}%" : "--";
        g.DrawString(pctText, percentFont, textBrush, x + 222, y - 5);
    }

    private Color GetThresholdColor(double percent, Color normalColor)
    {
        if (percent <= 0.10) return DisplaySettings.ToColor(_settings.CriticalColor);
        if (percent <= 0.25) return DisplaySettings.ToColor(_settings.WarningColor);
        return normalColor;
    }

    private void DrawEditorShell(Graphics g)
    {
        using var titleFont = new Font("Segoe UI", 11, FontStyle.Bold);
        using var textBrush = new SolidBrush(DisplaySettings.ToColor(_settings.TextColor));
        g.DrawString("Display colors", titleFont, textBrush, 18, 16);
    }

    private void BuildEditorControls()
    {
        var fields = new (string Key, string Label, Func<string> Get)[]
        {
            ("five", "5h normal", () => _settings.FiveHourColor),
            ("seven", "7d normal", () => _settings.SevenDayColor),
            ("warning", "Warning", () => _settings.WarningColor),
            ("critical", "Critical", () => _settings.CriticalColor),
            ("background", "Background", () => _settings.BackgroundColor),
            ("border", "Border", () => _settings.BorderColor),
            ("text", "Text", () => _settings.TextColor),
            ("track", "Track", () => _settings.TrackColor)
        };

        var y = 52;
        foreach (var field in fields)
        {
            var label = new Label
            {
                Text = field.Label,
                ForeColor = Color.FromArgb(224, 230, 242),
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 8, FontStyle.Bold),
                Location = new Point(20, y + 4),
                Size = new Size(98, 20),
                Visible = false
            };
            var input = new TextBox
            {
                Text = field.Get(),
                Font = new Font("Consolas", 9, FontStyle.Regular),
                Location = new Point(128, y),
                Size = new Size(90, 24),
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(26, 29, 36),
                ForeColor = Color.White,
                Visible = false
            };
            var swatch = new Panel
            {
                Location = new Point(228, y + 2),
                Size = new Size(28, 18),
                BackColor = DisplaySettings.ToColor(field.Get()),
                Visible = false
            };

            input.TextChanged += (_, _) => UpdateInputState(input, swatch);
            Controls.Add(label);
            Controls.Add(input);
            Controls.Add(swatch);
            _colorInputs[field.Key] = input;
            y += 28;
        }

        _saveButton.Text = "Save";
        _saveButton.Location = new Point(20, 286);
        _saveButton.Size = new Size(76, 28);
        _saveButton.FlatStyle = FlatStyle.Flat;
        _saveButton.BackColor = Color.FromArgb(43, 48, 58);
        _saveButton.ForeColor = Color.White;
        _saveButton.FlatAppearance.BorderColor = Color.FromArgb(70, 78, 94);
        _saveButton.Visible = false;
        _saveButton.Click += (_, _) => SaveEditor();

        _cancelButton.Text = "Done";
        _cancelButton.Location = new Point(104, 286);
        _cancelButton.Size = new Size(76, 28);
        _cancelButton.FlatStyle = FlatStyle.Flat;
        _cancelButton.BackColor = Color.FromArgb(30, 34, 42);
        _cancelButton.ForeColor = Color.White;
        _cancelButton.FlatAppearance.BorderColor = Color.FromArgb(58, 64, 76);
        _cancelButton.Visible = false;
        _cancelButton.Click += (_, _) => ToggleEditMode();

        _editorStatus.Text = "";
        _editorStatus.ForeColor = Color.FromArgb(244, 201, 93);
        _editorStatus.BackColor = Color.Transparent;
        _editorStatus.Font = new Font("Segoe UI", 8, FontStyle.Regular);
        _editorStatus.Location = new Point(190, 292);
        _editorStatus.Size = new Size(160, 24);
        _editorStatus.Visible = false;

        Controls.Add(_saveButton);
        Controls.Add(_cancelButton);
        Controls.Add(_editorStatus);
    }

    private void ToggleEditMode()
    {
        var center = new Point(Location.X + Width / 2, Location.Y + Height / 2);
        _editMode = !_editMode;
        Size = _editMode ? EditorSize : CompactSize;
        ApplyRoundedWindowRegion();
        Location = new Point(center.X - Width / 2, center.Y - Height / 2);
        SyncEditorFromSettings();
        foreach (Control control in Controls)
        {
            control.Visible = _editMode;
        }
        Invalidate();
    }

    private void SyncEditorFromSettings()
    {
        _colorInputs["five"].Text = _settings.FiveHourColor;
        _colorInputs["seven"].Text = _settings.SevenDayColor;
        _colorInputs["warning"].Text = _settings.WarningColor;
        _colorInputs["critical"].Text = _settings.CriticalColor;
        _colorInputs["background"].Text = _settings.BackgroundColor;
        _colorInputs["border"].Text = _settings.BorderColor;
        _colorInputs["text"].Text = _settings.TextColor;
        _colorInputs["track"].Text = _settings.TrackColor;
        _editorStatus.Text = "";
    }

    private void SaveEditor()
    {
        var invalid = _colorInputs.Values.Where(input => !DisplaySettings.IsValidHex(input.Text)).ToList();
        if (invalid.Count > 0)
        {
            _editorStatus.Text = "Fix invalid hex";
            foreach (var input in invalid)
            {
                input.BackColor = Color.FromArgb(80, 34, 34);
                input.ForeColor = Color.White;
            }
            return;
        }

        _settings.FiveHourColor = _colorInputs["five"].Text;
        _settings.SevenDayColor = _colorInputs["seven"].Text;
        _settings.WarningColor = _colorInputs["warning"].Text;
        _settings.CriticalColor = _colorInputs["critical"].Text;
        _settings.BackgroundColor = _colorInputs["background"].Text;
        _settings.BorderColor = _colorInputs["border"].Text;
        _settings.TextColor = _colorInputs["text"].Text;
        _settings.TrackColor = _colorInputs["track"].Text;
        _settings.Save(AppContext.BaseDirectory);
        _editorStatus.Text = "Saved";
        Invalidate();
    }

    private static void UpdateInputState(TextBox input, Panel swatch)
    {
        if (DisplaySettings.IsValidHex(input.Text))
        {
            input.BackColor = Color.FromArgb(26, 29, 36);
            input.ForeColor = Color.White;
            swatch.BackColor = DisplaySettings.ToColor(input.Text);
        }
        else
        {
            input.BackColor = Color.FromArgb(80, 34, 34);
            input.ForeColor = Color.White;
        }
    }

    private static Color Lighten(Color color, int amount)
    {
        return Color.FromArgb(
            Math.Min(255, color.R + amount),
            Math.Min(255, color.G + amount),
            Math.Min(255, color.B + amount));
    }

    private void ApplyRoundedWindowRegion()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

        using var regionPath = RoundedRect(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), 14);
        Region?.Dispose();
        Region = new Region(regionPath);
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
