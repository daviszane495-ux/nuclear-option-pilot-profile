# Pilot Profile

A career profile mod for **Nuclear Option**. It keeps your stats across every session,
adds a **PROFILE** screen to the main menu, and gives you titles, ribbons and medals
to unlock.

**Latest version: [1.3.0](../../releases/latest)**. Download the zip from the release page.

## What's new in 1.3
- **Challenges:** 3 weekly challenges (easy, normal, hard) that change every Monday, plus
  a daily challenge with a day streak. 23 challenge types.
- **Aircraft mastery:** every aircraft levels up to 10. Bronze, silver and gold wings add
  rank points, and level 10 unlocks an "<Aircraft> Master" title.
- **Log tab:** kill streaks, best multi-kill, 30-day charts, how you died and your last
  50 sorties.
- **Rivals:** your nemesis, your favourite prey and your top killers. Take revenge on your
  nemesis for the Payback ribbon.
- Multi-kill pop-ups, 3 new titles and 5 new ribbons.
- Fixed: spawning on a carrier and stopping no longer counts as a carrier landing.

See the [changelog](CHANGELOG.md) for everything.

## Features
- **PROFILE button** on the main menu, under WORKSHOP, styled like the game's own buttons.
- **Header:** your Steam avatar and name, your rank and equipped title, your motto, and a
  ribbon rack and medal case you choose. Hover a ribbon or medal to see what it's for.
- **Overview:** kills, deaths, K/D, sorties, flight time, distance, top speed and nukes.
  Also kills by class, your nuclear record, and your last 10 sorties (hover for details).
- **Aircraft:** a hangar card for every aircraft, with hours, distance, kills, deaths
  and top speed, plus its mastery level and wings. Your most-flown aircraft is highlighted;
  ones you haven't flown are greyed out.
- **Weapons:** kills, shots and accuracy for every weapon you use (modded ones too),
  plus your longest kill with each.
- **Records:** personal bests, a service record (carrier landings, night flying, low
  flying, missions won), service by faction, and the units you've destroyed most.
- **Log:** kill streak and best streak, best multi-kill, 30-day charts of kills and
  flight time, how you died, rivals (nemesis, favourite prey, top killers) and your last
  50 sorties.
- **Challenges:** a daily challenge and 3 weekly challenges, plus mastery for every
  aircraft (10 levels; wings at 3, 6 and 10; an equippable title at 10).
- **Medals:** 60 titles (6 secret) and 56 five-tier ribbons, each with a progress bar.
  - Faction ribbons count only what you do while flying for that side
    (BDF in blue, PALA in red).
  - Equip any title you've unlocked.
- **After-action report** when a sortie ends: kills, time, distance, top speed, damage
  taken, anything you unlocked, and the three unlocks you're closest to.
- **Unlock toasts** when you earn something, and an **F8** quick-stats window in flight.
- **Ranks:** 10 RAF ranks from Pilot Officer to Air Chief Marshal, earned with points
  from titles (1/3/6 by medal, 5 for secrets) and ribbon tiers (2 each).
- **Customise:** motto, banner colour, 4 showcase stats, and which ribbons and medals
  are on display.
- **Secret titles:** 6 hidden titles to discover.
- **Records:** unlock history, your last 20 kills, and per-mission records.
- **Stat card:** one click saves a 1200 x 630 profile card as a PNG to share.
- **Free Flight** counts flight stats only. Kills, deaths, nukes, weapons and wins there
  don't count, so combat titles and ribbons are earned in real missions.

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

**Updating:** extract the new zip over the old one. Your stats are kept and upgraded
automatically. If you have an old loose `BepInEx/plugins/PilotProfile.dll` from an early
version, delete it so the game doesn't load two copies.

To uninstall, delete `BepInEx/plugins/PilotProfile`. Your stats are kept.

## Settings
`BepInEx/config/com.nomgen.pilotprofile.cfg` (created on first launch):

| Setting | Default | What it does |
|---|---|---|
| `ToggleKey` | F8 | Opens the in-flight quick window |
| `NukeThresholdKilotons` | 0.1 | Explosions this big or bigger count as nukes |
| `UnlockToasts` | true | Pop-ups when you earn a title, ribbon or tier |
| `CountFreeFlightCombat` | false | Also count combat in Free Flight |
| `AfterActionReport` | true | Sortie summary window when a sortie ends |
| `NightStartsHour` / `NightEndsHour` | 19.5 / 6 | Mission time of day that counts as night |

## Your data
Stats are saved in `BepInEx/config/PilotProfile/stats.json` every 60 s, after kills,
deaths and nukes, and when you quit. Back the file up to keep your career. If it's ever
damaged, it is copied to `stats.json.corrupt-<time>` and a fresh one is started.
A daily copy is kept in `PilotProfile/backups/` (last 7 days), and stat cards go to
`PilotProfile/cards/`.

## Known limits
- Kills from a weapon fired before you respawned in a new aircraft aren't counted.
- Faction stats started in v0.2, so earlier play has no faction split.
- Weapon stats, night flying, altitude and the other v1.1 stats start counting from v1.1.
- Streaks, causes of death, rivals, daily charts and the challenge counters start
  counting from v1.3. Mastery uses your existing kills and flight time.
- Weapon hits and damage taken are most reliable in single player or when you host;
  as a multiplayer client some hits may not be seen.
- A kill is credited to the last of your weapons that hit the target; kills the game
  can't link to a weapon show as "Other".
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
| `Profile.cs` | Steam avatar, showcase stats, banners, ribbon/medal display picks |
| `ProfileScreen.cs` | Main-menu button and profile screen |
| `UIKit.cs` | uGUI helpers, procedural medal sprites, tooltips |

Hooks: `MessageManager.UserCode_RpcKillMessage_*` (kills and deaths),
`Shockwave.SetOwner` (nukes), `GameManager.GetLocalAircraft` (flight),
`Aircraft.onEject`, `Encyclopedia.i.aircraft`.

## License
MIT, see [LICENSE](LICENSE). A fan-made mod, not affiliated with Shockfront Studios.
