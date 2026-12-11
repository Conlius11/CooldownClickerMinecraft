using System.Diagnostics;

namespace CooldownClicker;

/// <summary>
/// Global input hooks + the attack thread. Must be created on the UI thread
/// (the hooks are serviced by its message loop).
/// </summary>
internal sealed class Engine : IDisposable
{
    private readonly Settings _s;
    private readonly SynchronizationContext _ui;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly AutoResetEvent _wake = new(false);
    private readonly FocusCheck _uiFocus = new();      // used on the UI/hook thread only
    private readonly FocusCheck _attackFocus = new();  // used on the attack thread only
    private readonly bool[] _down = new bool[256];
    private readonly bool[] _swallowed = new bool[256];
    private readonly Native.HookProc _kbProc, _msProc;
    private readonly IntPtr _kbHook, _msHook;
    private readonly Thread _thread;

    private double _lastClick;
    private volatile bool _toggled, _held, _running = true;
    private int _hits;

    /// <summary>Raised on the UI thread when toggle/hold/weapon changes.</summary>
    public event Action? StateChanged;

    /// <summary>When set, the next key or mouse button press (except left click) is swallowed and handed to this callback (on the UI thread).</summary>
    public Action<int>? Capture { get; set; }

    public bool Toggled => _toggled;
    public bool Held => _held;
    public int Hits => Volatile.Read(ref _hits);
    public bool MinecraftFocused => _uiFocus.IsMinecraft();

    public Engine(Settings settings)
    {
        _s = settings;
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create Engine on the UI thread.");

        _kbProc = KeyboardHook;
        _msProc = MouseHook;
        IntPtr hMod = Native.GetModuleHandle(null);
        _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kbProc, hMod, 0);
        _msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _msProc, hMod, 0);
        if (_kbHook == IntPtr.Zero || _msHook == IntPtr.Zero)
            throw new InvalidOperationException("Failed to install input hooks.");

        ResetCooldown();
        _thread = new Thread(AttackLoop) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Attack" };
        _thread.Start();
    }

    public void SetToggled(bool on)
    {
        _toggled = on;
        _wake.Set();
        RaiseChanged();
    }

    public void SelectWeapon(int i)
    {
        _s.CurrentWeapon = Math.Clamp(i, 0, Weapons.All.Length - 1);
        ResetCooldown(); // switching items resets the cooldown in-game
        _wake.Set();
        RaiseChanged();
    }

    private double Now() => _clock.Elapsed.TotalMilliseconds;
    private void ResetCooldown() => Volatile.Write(ref _lastClick, Now());
    private void RaiseChanged() => _ui.Post(_ => StateChanged?.Invoke(), null);

    // --------------------------- attack thread ---------------------------

    private void AttackLoop()
    {
        while (_running)
        {
            if (!(_toggled || _held) || !_attackFocus.IsMinecraft())
            {
                _wake.WaitOne(100);
                continue;
            }

            double remaining = Weapons.CooldownMs(_s.CurrentWeapon, _s.SafetyMs) - (Now() - Volatile.Read(ref _lastClick));
            if (remaining > 3)
                _wake.WaitOne((int)remaining - 2); // coarse wait, interruptible by input changes
            else if (remaining > 0)
                Thread.SpinWait(20);               // spin for the last couple of ms
            else
            {
                Native.LeftClick();
                ResetCooldown();
                Interlocked.Increment(ref _hits);
            }
        }
    }

    // ------------------------------- hooks -------------------------------

    private IntPtr KeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = Native.ReadKeyboard(lParam);
            if ((k.flags & Native.LLKHF_INJECTED) == 0)
            {
                int msg = (int)wParam;
                bool isDown = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
                if (OnInput((int)(k.vkCode & 0xFF), isDown)) return 1;
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    private IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var m = Native.ReadMouse(lParam);
            if ((m.flags & Native.LLMHF_INJECTED) == 0) // ignore our own clicks
            {
                int msg = (int)wParam;
                int vk = 0;
                bool isDown = false;
                switch (msg)
                {
                    case Native.WM_LBUTTONDOWN: vk = Native.VK_LBUTTON; isDown = true; break;
                    case Native.WM_LBUTTONUP:   vk = Native.VK_LBUTTON; break;
                    case Native.WM_RBUTTONDOWN: vk = Native.VK_RBUTTON; isDown = true; break;
                    case Native.WM_RBUTTONUP:   vk = Native.VK_RBUTTON; break;
                    case Native.WM_MBUTTONDOWN: vk = Native.VK_MBUTTON; isDown = true; break;
                    case Native.WM_MBUTTONUP:   vk = Native.VK_MBUTTON; break;
                    case Native.WM_XBUTTONDOWN:
                    case Native.WM_XBUTTONUP:
                        vk = (m.mouseData >> 16) == 1 ? Native.VK_XBUTTON1 : Native.VK_XBUTTON2;
                        isDown = msg == Native.WM_XBUTTONDOWN;
                        break;
                    case Native.WM_MOUSEWHEEL: // scrolling the hotbar switches items
                        if (_uiFocus.IsMinecraft()) { ResetCooldown(); _wake.Set(); }
                        break;
                }
                if (vk != 0 && OnInput(vk, isDown)) return 1;
            }
        }
        return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    /// <summary>Handles a key/button transition. Returns true to swallow it.</summary>
    private bool OnInput(int vk, bool isDown)
    {
        if (!isDown)
        {
            _down[vk] = false;
            if (vk == _s.Hold.Vk && _held) { _held = false; _wake.Set(); RaiseChanged(); }
            if (_swallowed[vk]) { _swallowed[vk] = false; return true; }
            return false;
        }

        // Rebinding from the UI: grab the next press anywhere
        if (Capture is { } capture && vk != Native.VK_LBUTTON)
        {
            Capture = null;
            _down[vk] = true;
            _swallowed[vk] = true;
            _ui.Post(_ => capture(vk), null);
            return true;
        }

        bool repeat = _down[vk];
        _down[vk] = true;
        if (repeat) return _swallowed[vk]; // keyboard auto-repeat

        if (!_uiFocus.IsMinecraft()) return false;

        if (vk == Native.VK_LBUTTON) // manual swing resets the cooldown
        {
            ResetCooldown();
            _wake.Set();
            return false;
        }

        Binding? hit = null;
        if (vk == _s.Hold.Vk)        { _held = true; hit = _s.Hold; }
        else if (vk == _s.Toggle.Vk) { _toggled = !_toggled; hit = _s.Toggle; }
        else if (vk == _s.Prev.Vk)   { SelectWeapon(_s.CurrentWeapon == 0 ? Weapons.All.Length - 1 : _s.CurrentWeapon - 1); hit = _s.Prev; }
        else if (vk == _s.Next.Vk)   { SelectWeapon(_s.CurrentWeapon == Weapons.All.Length - 1 ? 0 : _s.CurrentWeapon + 1); hit = _s.Next; }

        if (vk is >= 0x31 and <= 0x39) // hotbar keys 1-9 always reach the game
        {
            int mapped = _s.SlotMap[vk - 0x31];
            if (_s.HotbarSwitching && mapped > 0) SelectWeapon(mapped - 1);
            else ResetCooldown();
            _wake.Set();
        }

        if (hit is null) return false;

        _wake.Set();
        RaiseChanged();
        if (hit.PassThrough) return false;
        _swallowed[vk] = true;
        return true;
    }

    public void Dispose()
    {
        _running = false;
        _wake.Set();
        Native.UnhookWindowsHookEx(_kbHook);
        Native.UnhookWindowsHookEx(_msHook);
        _thread.Join(500);
        GC.KeepAlive(_kbProc);
        GC.KeepAlive(_msProc);
    }
}

/// <summary>Checks whether the foreground window is Minecraft (java/javaw + "Minecraft" in the title). Not thread-safe; one instance per thread.</summary>
internal sealed class FocusCheck
{
    private IntPtr _lastHwnd;
    private bool _lastIsJava;

    public bool IsMinecraft()
    {
        IntPtr hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;

        if (hwnd != _lastHwnd)
        {
            _lastIsJava = false;
            try
            {
                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                using var p = Process.GetProcessById((int)pid);
                _lastIsJava = p.ProcessName.Equals("javaw", StringComparison.OrdinalIgnoreCase)
                           || p.ProcessName.Equals("java", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            _lastHwnd = hwnd;
        }
        return _lastIsJava && Native.GetWindowTitle(hwnd).Contains("Minecraft", StringComparison.OrdinalIgnoreCase);
    }
}
