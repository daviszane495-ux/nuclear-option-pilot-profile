# Pilot Profile

A career profile mod for **Nuclear Option**. It keeps your stats across every session,
adds a **PROFILE** screen to the main menu, and gives you titles, ribbons and medals
to unlock.

## Features
- **PROFILE button** on the main menu, under WORKSHOP, styled like the game's own buttons.
- **Header:** your Steam name, your equipped title, a ribbon rack and a medal case.
  Hover a ribbon or medal to see what it's for.
- **Overview:** kills, deaths, K/D, sorties, flight time, distance, top speed and nukes.
  Also kills by class, your nuclear record, and your last 10 sorties (hover for details).
- **Aircraft:** a hangar card for every aircraft, with hours, distance, kills, deaths
  and top speed. Your most-flown aircraft is highlighted; ones you haven't flown are greyed out.
- **Records:** personal bests, service by faction, and the units you've destroyed most.
- **Medals:** 51 titles and 47 five-tier ribbons, each with a progress bar.
  - Faction ribbons count only what you do while flying for that side
    (BDF in blue, PALA in red).
  - Equip any title you've unlocked.
  - Unlocks marked "Tracking coming soon" show up now and will start counting in a later version.
- **In-flight toasts** when you unlock something, and an **F8** quick-stats window in flight.

Pilot Profile only reads game events. It changes no gameplay, sends nothing over the
network and counts only your own aircraft, so it's safe in multiplayer. Other players
don't need it.

## Install
1. Install [BepInEx 5](https://github.com/BepInEx/BepInEx/releases) (x64, 5.4.23 or newer)
   into your Nuclear Option folder, then run the game once.
2. Download `PilotProfile-<version>.zip` from [Releases](../../releases) and extract it
   into the game folder, so the DLL ends up at
   `Nuclear Option/BepInEx/plugins/PilotProfile/PilotProfile.dll`.
3. Launch the game. PROFILE appears under WORKSHOP.

To uninstall, delete `BepInEx/plugins/PilotProfile`. Your stats are kept.

## Settings
`BepInEx/config/com.nomgen.pilotprofile.cfg` (created on first launch):

| Setting | Default | What it does |
|---|---|---|
| `ToggleKey` | F8 | Opens the in-flight quick window |
| `NukeThresholdKilotons` | 0.1 | Explosions this big or bigger count as nukes |

## Your data
Stats are saved in `BepInEx/config/PilotProfile/stats.json` every 60 s, after kills,
deaths and nukes, and when you quit. Back the file up to keep your career. If it's ever
damaged, it is copied to `stats.json.corrupt-<time>` and a fresh one is started.

## Known limits
- Kills from a weapon fired before you respawned in a new aircraft aren't counted.
- Faction stats started in v0.2, so earlier play has no faction split.
- "Tracking coming soon" unlocks (missions won, night flying, carrier landings,
  altitude and so on) need game hooks that aren't built yet.
- A big game update can rename the methods the mod hooks into. If that happens, the
  BepInEx log says which stat stopped tracking, and the rest keeps working.

## Building from source
You need the .NET SDK (6 or newer) and the game installed.
```
dotnet build -c Release
dotnet build -c Release -p:GameDir="D:\Games\Nuclear Option"   # non-default install
./package.ps1                                                  # release zip in dist/
```
The game's DLLs are referenced from your install for compiling only, and none are shipped.

| File | Contents |
|---|---|
| `Plugin.cs` | Harmony hooks, tracking, F8 window, toasts |
| `Stats.cs` | Saved data model (uses the Newtonsoft.Json that ships with the game) |
| `Unlocks.cs` | Title and ribbon definitions, medal looks |
| `ProfileScreen.cs` | Main-menu button and profile screen |
| `UIKit.cs` | uGUI helpers, procedural medal sprites, tooltips |

Hooks: `MessageManager.UserCode_RpcKillMessage_*` (kills and deaths),
`Shockwave.SetOwner` (nukes), `GameManager.GetLocalAircraft` (flight),
`Aircraft.onEject`, `Encyclopedia.i.aircraft`.

## License
MIT, see [LICENSE](LICENSE). A fan-made mod, not affiliated with Shockfront Studios.
