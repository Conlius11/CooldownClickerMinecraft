using System.Text.Json;

namespace CooldownClicker;

/// <summary>A hotkey: a virtual-key code (keyboard or mouse button, 0 = unbound) and whether the press also reaches the game.</summary>
internal sealed class Binding
{
    public int Vk { get; set; }
    public bool PassThrough { get; set; }
}

/// <summary>User settings, stored in %AppData%\MinecraftCooldownClicker\settings.json.</summary>
internal sealed class Settings
{
    public int SafetyMs { get; set; } = 15;
    public int CurrentWeapon { get; set; }
    public bool HotbarSwitching { get; set; } = true;
    public bool AlwaysOnTop { get; set; }

    /// <summary>Hotbar slot 1-9 -> weapon number (1-based, 0 = don't change).</summary>
    public int[] SlotMap { get; set; } = DefaultSlotMap();

    public Binding Hold { get; set; } = new() { Vk = Native.VK_XBUTTON1 };
    public Binding Toggle { get; set; } = new() { Vk = Native.VK_F6 };
    public Binding Prev { get; set; } = new() { Vk = Native.VK_F7 };
    public Binding Next { get; set; } = new() { Vk = Native.VK_F8 };

    public Binding[] AllBindings() => [Hold, Toggle, Prev, Next];

    private static int[] DefaultSlotMap() => [1, 4, 6, 0, 0, 0, 0, 0, 0]; // sword, netherite axe, mace

    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MinecraftCooldownClicker");
    private static string FilePath => Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) is { } s)
            {
                s.Validate();
                return s;
            }
        }
        catch { /* corrupt file -> defaults */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch { /* not critical */ }
    }

    private void Validate()
    {
        int n = Weapons.All.Length;
        SafetyMs = Math.Clamp(SafetyMs, 0, 200);
        CurrentWeapon = Math.Clamp(CurrentWeapon, 0, n - 1);
        if (SlotMap is null || SlotMap.Length != 9) SlotMap = DefaultSlotMap();
        for (int i = 0; i < 9; i++) SlotMap[i] = Math.Clamp(SlotMap[i], 0, n);
        Hold ??= new() { Vk = Native.VK_XBUTTON1 };
        Toggle ??= new() { Vk = Native.VK_F6 };
        Prev ??= new() { Vk = Native.VK_F7 };
        Next ??= new() { Vk = Native.VK_F8 };
        foreach (var b in AllBindings())
            if (b.Vk is < 0 or > 255 || b.Vk == Native.VK_LBUTTON) b.Vk = 0;
    }
}

internal static class Weapons
{
    // Vanilla Java Edition attack speeds
    public static readonly (string Name, double Speed)[] All =
    [
        ("Sword (any)",              1.6),
        ("Axe - Wood/Stone",         0.8),
        ("Axe - Iron",               0.9),
        ("Axe - Gold/Diamond/Neth.", 1.0),
        ("Trident",                  1.1),
        ("Mace",                     0.6),
        ("Pickaxe (any)",            1.2),
        ("Shovel (any)",             1.0),
        ("Hoe - Wood/Gold",          1.0),
        ("Hoe - Stone",              2.0),
        ("Hoe - Iron",               3.0),
        ("Hoe - Diamond/Netherite",  4.0),
        ("Fist / non-tool item",     4.0),
    ];

    /// <summary>Full charge after ceil(20 / speed) client ticks (50 ms each), plus the safety margin.</summary>
    public static double CooldownMs(int i, int safetyMs) => Math.Ceiling(20 / All[i].Speed) * 50 + safetyMs;
}
