namespace CooldownClicker;

internal sealed class MainForm : Form
{
    private static readonly Color OnColor = Color.FromArgb(46, 160, 67);
    private static readonly Color HoldColor = Color.FromArgb(230, 145, 0);

    private readonly Settings _s = Settings.Load();
    private Engine? _engine;

    private readonly Label _state, _weapon, _info;
    private readonly Button _toggleBtn;
    private readonly ListBox _weapons;
    private readonly (Binding Binding, Button Button)[] _bindRows;
    private readonly ComboBox[] _slots = new ComboBox[9];
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    private readonly ToolTip _tips = new() { AutoPopDelay = 20000, InitialDelay = 400, ReshowDelay = 100 };
    private int _weaponTipIndex = -1;
    private Button? _capturing;
    private bool _updating;

    public MainForm()
    {
        Text = "Minecraft Cooldown Clicker";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);
        TopMost = _s.AlwaysOnTop;

        var root = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        // ---- status bar ----
        var status = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 8) };
        status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var labels = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _state = new Label { AutoSize = true, Font = new Font("Segoe UI", 20f, FontStyle.Bold), Margin = Padding.Empty };
        _weapon = new Label { AutoSize = true, Font = new Font("Segoe UI", 11f), Margin = new Padding(2, 0, 0, 2) };
        _info = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 0, 0) };
        labels.Controls.AddRange([_state, _weapon, _info]);
        _toggleBtn = new Button { MinimumSize = new Size(120, 44), AutoSize = true, Anchor = AnchorStyles.Right, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
        _toggleBtn.Click += (_, _) => _engine?.SetToggled(!_engine.Toggled);
        _tips.SetToolTip(_toggleBtn, "Turn auto-attack on or off.\nIt only clicks while the Minecraft window is focused,\nso you can press Start and then switch to the game.");
        _tips.SetToolTip(_state,
            "OFF: not clicking\nON: toggled on, clicking whenever the cooldown is full\n" +
            "ATTACKING: the hold key is pressed\n(paused): active, but Minecraft is not the focused window");
        _tips.SetToolTip(_weapon, "The selected weapon and how long the clicker waits between hits\n(full charge + safety margin).");
        _tips.SetToolTip(_info, "Whether Minecraft is the focused window, how many clicks were sent\nthis session, and your current attack keys.");
        status.Controls.Add(labels, 0, 0);
        status.Controls.Add(_toggleBtn, 1, 0);
        root.Controls.Add(status, 0, 0);
        root.SetColumnSpan(status, 2);

        // ---- weapon list ----
        _weapons = new ListBox
        {
            DrawMode = DrawMode.OwnerDrawFixed,
            IntegralHeight = false,
            Width = 270,
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
        };
        _weapons.ItemHeight = Font.Height + 6;
        _weapons.Height = _weapons.ItemHeight * Weapons.All.Length + 4;
        foreach (var w in Weapons.All) _weapons.Items.Add(w.Name);
        _weapons.DrawItem += DrawWeaponItem;
        _weapons.SelectedIndexChanged += (_, _) =>
        {
            if (!_updating && _weapons.SelectedIndex >= 0) _engine?.SelectWeapon(_weapons.SelectedIndex);
        };
        _weapons.MouseMove += (_, e) =>
        {
            int idx = _weapons.IndexFromPoint(e.Location);
            if (idx == _weaponTipIndex) return;
            _weaponTipIndex = idx;
            _tips.SetToolTip(_weapons, idx >= 0 ? WeaponTip(idx) : "");
        };
        _weapons.MouseLeave += (_, _) => _weaponTipIndex = -1;
        var weaponPanel = new TableLayoutPanel { ColumnCount = 1, RowCount = 1, AutoSize = true };
        weaponPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        weaponPanel.Controls.Add(_weapons, 0, 0);
        var gWeapons = Group("Weapon", weaponPanel);
        root.Controls.Add(gWeapons, 0, 1);

        // ---- right column: hotkeys + options ----
        var hotkeys = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Fill };
        _bindRows =
        [
            AddBindRow(hotkeys, "Hold to attack", _s.Hold, "Auto-attack for as long as this key or button is held down."),
            AddBindRow(hotkeys, "Toggle on/off", _s.Toggle, "Press once to start auto-attacking, press again to stop."),
            AddBindRow(hotkeys, "Previous weapon", _s.Prev, "Select the previous weapon in the list."),
            AddBindRow(hotkeys, "Next weapon", _s.Next, "Select the next weapon in the list."),
        ];
        var hint = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(330, 0),
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3, 6, 3, 0),
            Text = "Click a key button, then press any key or mouse button.\nEsc cancels, Del unbinds. \"Pass to game\" also sends the press to Minecraft.",
        };
        hotkeys.Controls.Add(hint);
        hotkeys.SetColumnSpan(hint, 3);

        var options = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        var topMost = new CheckBox { Text = "Always on top", AutoSize = true, Checked = _s.AlwaysOnTop };
        topMost.CheckedChanged += (_, _) => { TopMost = _s.AlwaysOnTop = topMost.Checked; _s.Save(); };
        options.Controls.Add(topMost);
        options.SetColumnSpan(topMost, 2);
        var safetyLabel = new Label { Text = "Safety margin (ms)", AutoSize = true, Anchor = AnchorStyles.Left };
        var safety = new NumericUpDown { Minimum = 0, Maximum = 200, Value = _s.SafetyMs, Width = 70 };
        safety.ValueChanged += (_, _) =>
        {
            _s.SafetyMs = (int)safety.Value;
            _s.Save();
            _weapons.Invalidate();
            _weaponTipIndex = -1; // rebuild the hovered weapon's tooltip with the new margin
            RefreshStatus();
        };
        options.Controls.Add(safetyLabel);
        options.Controls.Add(safety);
        _tips.SetToolTip(topMost, "Keep this window above other windows, including Minecraft in windowed mode.");
        const string safetyTip = "Extra wait after the cooldown is technically full.\n" +
                                 "Covers small timing differences between your PC and the game.\n" +
                                 "Raise it if you sometimes get weak hits (e.g. on laggy servers),\nlower it for faster hits.";
        _tips.SetToolTip(safetyLabel, safetyTip);
        _tips.SetToolTip(safety, safetyTip);

        var right = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Margin = Padding.Empty, Dock = DockStyle.Fill };
        var gHotkeys = Group("Hotkeys", hotkeys);
        var gOptions = Group("Options", options);
        right.Controls.AddRange([gHotkeys, gOptions]);
        right.Layout += (_, _) => gOptions.Width = gHotkeys.Width;
        root.Controls.Add(right, 1, 1);

        // ---- hotbar map ----
        var hotbar = new TableLayoutPanel { ColumnCount = 6, AutoSize = true, Dock = DockStyle.Fill };
        var hotbarSwitch = new CheckBox { Text = "Hotbar keys 1-9 switch the weapon (the key still reaches the game)", AutoSize = true, Checked = _s.HotbarSwitching };
        hotbarSwitch.CheckedChanged += (_, _) =>
        {
            _s.HotbarSwitching = hotbarSwitch.Checked;
            foreach (var c in _slots) c.Enabled = hotbarSwitch.Checked;
            _s.Save();
        };
        hotbar.Controls.Add(hotbarSwitch);
        hotbar.SetColumnSpan(hotbarSwitch, 6);
        _tips.SetToolTip(hotbarSwitch, "When you press 1-9 in Minecraft, switch to the weapon set for that slot below.\n" +
                                       "Switching items always restarts the cooldown timer, like in the game.");
        for (int i = 0; i < 9; i++)
        {
            int slot = i;
            var lbl = new Label { Text = $"Slot {i + 1}", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(i % 3 == 0 ? 3 : 12, 3, 3, 3) };
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Enabled = _s.HotbarSwitching };
            combo.Items.Add("(no change)");
            foreach (var w in Weapons.All) combo.Items.Add(w.Name);
            combo.SelectedIndex = _s.SlotMap[i];
            combo.SelectedIndexChanged += (_, _) => { _s.SlotMap[slot] = combo.SelectedIndex; _s.Save(); };
            _slots[i] = combo;
            string slotTip = $"The weapon in your hotbar slot {i + 1}.\n\"(no change)\" keeps the current weapon when you press {i + 1}.";
            _tips.SetToolTip(lbl, slotTip);
            _tips.SetToolTip(combo, slotTip);
            hotbar.Controls.Add(lbl);
            hotbar.Controls.Add(combo);
        }
        var gHotbar = Group("Hotbar slots", hotbar);
        root.Controls.Add(gHotbar, 0, 2);
        root.SetColumnSpan(gHotbar, 2);

        Controls.Add(root);

        _timer.Tick += (_, _) => RefreshStatus();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        try
        {
            _engine = new Engine(_s);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Cooldown Clicker", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        _engine.StateChanged += RefreshStatus;
        RefreshBindings();
        RefreshStatus();
        _timer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _timer.Stop();
        _engine?.Dispose();
        _s.Save();
        base.OnFormClosing(e);
    }

    // ---------------------------------------------------------------------

    private static GroupBox Group(string title, Control content)
    {
        var g = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 4, 8, 8), Dock = DockStyle.Fill };
        content.Dock = DockStyle.Fill;
        g.Controls.Add(content);
        return g;
    }

    private (Binding, Button) AddBindRow(TableLayoutPanel table, string label, Binding binding, string description)
    {
        var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left };
        var btn = new Button { Width = 130, Height = 28 };
        var pass = new CheckBox { Text = "Pass to game", AutoSize = true, Checked = binding.PassThrough, Anchor = AnchorStyles.Left };
        _tips.SetToolTip(lbl, description);
        _tips.SetToolTip(btn, description + "\n\nClick, then press the key or mouse button you want.\nEsc cancels, Del removes the binding.");
        _tips.SetToolTip(pass, "Ticked: Minecraft also receives this key press.\n" +
                               "Unticked: only the clicker sees it (avoids triggering an in-game action).\n" +
                               "Hotkeys only work while Minecraft is focused.");
        btn.Click += (_, _) => StartCapture(binding, btn);
        pass.CheckedChanged += (_, _) => { binding.PassThrough = pass.Checked; _s.Save(); };
        table.Controls.Add(lbl);
        table.Controls.Add(btn);
        table.Controls.Add(pass);
        return (binding, btn);
    }

    private void StartCapture(Binding binding, Button btn)
    {
        if (_engine is null) return;
        if (_capturing is not null) RefreshBindings(); // cancel a previous capture
        _capturing = btn;
        btn.Text = "Press a key...";
        _engine.Capture = vk =>
        {
            _capturing = null;
            if (vk is Native.VK_DELETE or Native.VK_BACK)
                binding.Vk = 0;
            else if (vk != Native.VK_ESCAPE)
            {
                foreach (var other in _s.AllBindings())
                    if (other != binding && other.Vk == vk) other.Vk = 0; // no duplicate bindings
                binding.Vk = vk;
            }
            RefreshBindings();
            _s.Save();
        };
    }

    private void RefreshBindings()
    {
        foreach (var (binding, button) in _bindRows)
            button.Text = KeyName(binding.Vk);
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        if (_engine is null) return;
        bool on = _engine.Toggled, held = _engine.Held, focused = _engine.MinecraftFocused;
        int i = _s.CurrentWeapon;

        string state = on ? "ON" : held ? "ATTACKING" : "OFF";
        if ((on || held) && !focused) state += "  (paused)";
        SetText(_state, state);
        _state.ForeColor = on ? OnColor : held ? HoldColor : SystemColors.GrayText;

        SetText(_weapon, $"{Weapons.All[i].Name}  -  {Weapons.CooldownMs(i, _s.SafetyMs):0} ms");
        string hold = _s.Hold.Vk != 0 ? $"hold {KeyName(_s.Hold.Vk)}" : "";
        string toggle = _s.Toggle.Vk != 0 ? $"{KeyName(_s.Toggle.Vk)} to toggle" : "";
        string keys = string.Join(" or ", new[] { hold, toggle }.Where(x => x.Length > 0));
        SetText(_info, (focused ? "Minecraft focused" : "Minecraft not focused") +
                       $"  |  {_engine.Hits} hits" + (keys.Length > 0 ? $"  |  {keys}" : ""));
        SetText(_toggleBtn, on ? "Stop" : "Start");

        if (_weapons.SelectedIndex != i)
        {
            _updating = true;
            _weapons.SelectedIndex = i;
            _updating = false;
        }
    }

    private string WeaponTip(int i)
    {
        var (name, speed) = Weapons.All[i];
        int ticks = (int)Math.Ceiling(20 / speed);
        return $"{name}\nAttack speed: {speed:0.0#}\n" +
               $"Full charge after {ticks} ticks = {ticks * 50} ms\n" +
               $"+ {_s.SafetyMs} ms safety margin = {Weapons.CooldownMs(i, _s.SafetyMs):0} ms between hits";
    }

    private static void SetText(Control c, string text)
    {
        if (c.Text != text) c.Text = text;
    }

    private void DrawWeaponItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        e.DrawBackground();
        var bounds = Rectangle.Inflate(e.Bounds, -6, 0);
        string ms = $"{Weapons.CooldownMs(e.Index, _s.SafetyMs):0} ms";
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, Weapons.All[e.Index].Name, e.Font, bounds, e.ForeColor, flags | TextFormatFlags.Left);
        TextRenderer.DrawText(e.Graphics, ms, e.Font, bounds, e.ForeColor, flags | TextFormatFlags.Right);
        e.DrawFocusRectangle();
    }

    private static string KeyName(int vk) => vk switch
    {
        0 => "(none)",
        Native.VK_RBUTTON => "Right mouse",
        Native.VK_MBUTTON => "Middle mouse",
        Native.VK_XBUTTON1 => "Mouse 4 (back)",
        Native.VK_XBUTTON2 => "Mouse 5 (forward)",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        _ => ((Keys)vk).ToString(),
    };
}
