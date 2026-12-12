# Minecraft Cooldown Clicker

An auto clicker for Minecraft Java Edition (1.9+) that attacks the moment your weapon's attack cooldown is fully charged, so every hit does full damage.

## Features

- Precise timing for each weapon: swords, every axe tier, trident, mace, pickaxes, shovels, hoes and bare fist
- Hold a key to attack, or toggle auto-attack on and off
- Hotbar keys 1-9 can switch the weapon automatically
- Rebindable hotkeys (keyboard or mouse buttons), each with a "pass to game" option
- Only clicks while the Minecraft window is focused
- Follows the Windows light/dark theme, and saves your settings between runs

## Download

Get `CooldownClicker.exe` from the [Releases](https://github.com/Conlius11/CooldownClickerMinecraft/releases) page and double-click it. You don't need to install anything.

The exe isn't signed, so Windows SmartScreen may warn you. Click **More info → Run anyway**. Some antivirus programs flag auto clickers because they read and send input. That's a false alarm here, and the source code is in this repository if you want to check it yourself.

## Usage

| Default key | Action |
|---|---|
| Mouse 4 (back side button), held | Auto-attack while held |
| F6 | Toggle auto-attack on/off |
| F7 / F8 | Previous / next weapon |
| 1-9 | Switch weapon according to your hotbar slot setup |

1. Start the app and pick your weapon, or set up the hotbar slots so it switches automatically.
2. Switch to Minecraft and hold the attack key, or press the toggle key.

You can change every key in the app. Hover over any setting for an explanation.

### How the timing works

Minecraft's attack cooldown lasts `20 / attack speed` game ticks (50 ms each). The clicker waits until the cooldown is fully charged, then adds a small safety margin (15 ms by default, adjustable). For example, a sword (attack speed 1.6) hits every 665 ms. Switching items, scrolling the hotbar and your own left clicks all restart the timer, like they do in the game.

The clicker doesn't read the game itself. Effects like Haste or Mining Fatigue, and modded weapons, change attack speed in ways it can't see.

## Fair play

Most multiplayer servers count auto clickers as cheating and may ban you for using one. Use it in singleplayer or on servers that allow it.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
# run it
dotnet run --project CooldownClicker

# build a single self-contained exe into ./publish
dotnet publish CooldownClicker -c Release -o publish
```

Settings are stored in `%AppData%\MinecraftCooldownClicker\settings.json`.

## License

[MIT](LICENSE)
