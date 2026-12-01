# Changelog

## 1.5.2
- Copying a card to the clipboard now uses the Windows clipboard directly instead of a
  hidden PowerShell window, so antivirus has nothing to flag.
- Aircraft logbook: LOGBOOK on any aircraft card opens its own page with sorties, K/D,
  kills per hour, survival, mastery, kills by every weapon, your best recent sortie (with its
  map) and your last 10 sorties in it.
- "Closest to unlocking" on OVERVIEW: the 3 titles or ribbon tiers you're nearest to.
- Trends on OVERVIEW: this month so far against last month for K/D, kills per hour,
  survival rate and sorties.
- All sorties map (LOG tab): your last recorded sorties on one map, with kills and losses.
- Sortie cards: CARD in the LOG sortie log saves a picture of that sortie (with its map) to
  Downloads and copies it to the clipboard.
- Mission history (RECORDS tab): HISTORY on a mission shows its win rate, best run and past
  attempts.
- Stat card styles (CUSTOMISE > Settings): Full, Compact or Aircraft. The logbook also has an
  aircraft stat card button.
- New Full Season ribbon: finish every monthly event in a season (Jan to Mar, Apr to Jun,
  Jul to Sep, Oct to Dec). Season progress is shown on the monthly event card.
- MEDALS filter: All, Unlocked, Locked, or Close (at least half way to the next unlock).
- Card preview: every card (stat, aircraft and sortie) is shown first, with DOWNLOAD and
  CANCEL. The stat card preview can also switch between Full, Compact and Aircraft.

## 1.5.1
- Wording, capitalisation and punctuation tidied up across the whole profile: for example
  "Mastery 2", "Favourite:", "Best", "Level 4" and "Max level".
- All buttons are now upper case, like the game's own menu.
- One separator style everywhere, and plainer wording instead of "=" shorthand.
- Removed old "tracked from v1.x" notes.
- The prestige text names your actual first rank (RAF, Royal Navy or custom).
- The stat card is now only as tall as its content, so there's no empty band at the bottom.
- "Speed Week" monthly event renamed to "Speed Month". "Crash / other" deaths are now
  "Crash or other" (old counts are merged).
- Release also includes a flat `PilotProfile.zip` for NOMM (Nuclear Option Mod Manager).

## 1.5.0
- Royal Navy rank names: Midshipman up to Admiral. Switch between RAF and Royal Navy in
  CUSTOMISE > Settings > Rank names (or `RankStyle` in the config). Your rank points and
  progress are the same in both.
- Custom ranks: pick Custom and type your own rank names right in CUSTOMISE > Settings.
  Use + and - to have anywhere from 2 to 20 ranks; the points are spread out so the top rank
  always needs 490. Start from the RAF, Navy or example names and edit any of them. Also
  stored as `CustomRanks` in the config.
- Callsign: set one in CUSTOMISE. It shows next to your name in the header, on the stat card
  and in Copy summary.
- Rank insignia next to your rank (stripes that grow as you rank up, a star at the top), plus a
  bar showing how close you are to the next rank.
- Weekly recap: on your first flight of a new week, a pop-up with last week's sorties, kills,
  hours and best sortie. OVERVIEW also has "This week so far" and "Last week" cards.
- Compare aircraft (AIRCRAFT tab): pick any two aircraft you've flown from drop-down lists and see kills, deaths,
  K/D, survival, kills per hour, hours, top speed, mastery and top weapon side by side.
- Stat card: saved to your Downloads folder and copied to the clipboard, ready to paste into
  Discord. It shows your callsign, rank insignia and your top 3 medals with their names.
- Backups, export and import (CUSTOMISE > Settings): load any of the last 7 daily backups,
  export your profile to one file, and load an exported profile (for example from another PC).
  Loading first keeps your current profile in `restore-points`, so it can be undone.
- Safer saving: the stats file is forced onto the disk on every save, so a PC crash or power cut
  can't leave it blank. If it is ever damaged anyway, the newest good daily backup is loaded
  automatically instead of starting a new profile, and a damaged file is never copied into the
  backups.

## 1.4.0
- Flight map: each sortie's path is drawn over the terrain with kills, damage taken and where
  you were lost. Open it with MAP in the LOG tab's sortie log. The last 10 sorties are kept.
  The terrain picture for each map is saved the first time you fly on it.
- Personal record pop-ups: one pop-up at the end of a sortie listing the records you beat,
  also shown in the after-action report.
- Career timeline (RECORDS tab): unlocks, promotions and new milestones (first kill,
  1,000 kills, first nuke, 100 hours and more), grouped by month.
- Monthly events (CHALLENGES tab): a themed set of 5 harder challenges each month. Finish
  them all for that month's badge. New Event Veteran ribbon.
- Prestige: at Air Chief Marshal, reset your rank for a prestige star. Your stats, titles and
  ribbons are kept. Challenges, mastery and event badges now also give rank points.
- Medal sets: 6 groups of medals and ribbons (MEDALS tab). Each completed set unlocks its own
  banner colour.
- Missions (RECORDS tab) now show win rate, kills and deaths.
- Aircraft cards show your top weapon in that aircraft; hover a card for the top 5.
- "This session" summary on OVERVIEW and in the F8 window.
- Settings in the CUSTOMISE tab: turn each kind of pop-up, the after-action report and the
  flight map on or off, move pop-ups to the bottom, and set night hours.
- Stat card shows your best aircraft and mastery. New "Copy summary" button copies a short
  text summary for Discord.
- Save format v6. The sortie history is capped at 50 to keep the stats file small.

## 1.3.0
- Fixed: spawning on a carrier and stopping counted as a carrier landing. You now need a
  real flight first (20 s airborne, above 60 m).
- New LOG tab: kill streak and best streak, best multi-kill, 30-day charts of kills and
  flight time per day, how you died (enemy aircraft, air defence, ship, ground fire,
  crash, own nuke) and a log of your last 50 sorties.
- Rivals (LOG tab): your nemesis (the enemy type that has killed you most), your favourite
  prey and your top 5 killers. Killing your nemesis type pops a Revenge toast.
- New CHALLENGES tab:
  - 3 weekly challenges (easy, normal, hard) that change every Monday
  - 1 daily challenge that resets at midnight, with a day streak; it never repeats one of
    this week's types or yesterday's
  - 23 challenge types, from tanks and helicopters to 20 km kills, double kills, clean
    sorties and supersonic flying
- Aircraft mastery: each aircraft earns XP from kills, time flown and sorties survived,
  up to level 10. It's shown on the aircraft cards and in CHALLENGES.
  - Rewards: bronze wings at level 3, silver at 6 and gold at 10, worth 1, 3 and 7 rank
    points.
  - Level 10 unlocks an equippable "<Aircraft> Master" title (CHALLENGES tab).
- Double, triple and quad kill toasts.
- New unlocks:
  - titles: Clean Sweep, Type Rated, Master Aviator
  - ribbons: Weekly Warrior, Hangar Master, Daily Grind, Habit Forming, Payback
- Save format v5; older saves upgrade automatically.

## 1.2.0
- Pilot ranks: 10 RAF ranks from Pilot Officer to Air Chief Marshal, earned with rank
  points from your titles and ribbon tiers. Promotions pop up and go in your history.
- Your Steam avatar replaces the letter in the header.
- New CUSTOMISE tab: write a motto or pick a preset, choose a banner colour, pick 4
  showcase stats, and see the rank ladder.
- Choose which ribbons (up to 8) and medals (up to 14) are on display with SHOW in the
  MEDALS tab. Nothing chosen = your best are shown automatically.
- 6 secret titles, hidden until you earn them.
- Records: unlock history timeline, your last 20 kills (target, weapon, distance) and
  per-mission records (sorties, wins, best kills).
- The stat card is now a proper 1200 x 630 card with your avatar, rank, motto,
  decorations and showcase stats.

## 1.1.1
- Fixed the Weapons tab: per-weapon details overlapped instead of showing on one line.

## 1.1.0
- All placeholder unlocks now track: First Strike, Night Owl, Carrier Ace, missions won
  (BDF and PALA ribbons), Untouchable, Fallout, Mutually Assured, Tailhook, Treetop Flyer,
  High Flyer and Night Wings. (Mission Generator was removed.)
- New WEAPONS tab: kills, shots, hits, accuracy and longest kill per weapon, including
  modded weapons.
- 5 new weapon ribbons: Missileer, Gunfighter, Bombardier, Long Shot and Marksman.
- After-action report when a sortie ends.
- Records: longest kill, highest altitude and a new service record card.
- Stat card button that saves your profile as a PNG.
- Modded aircraft without a display name now show their type name instead of "Unknown".
- Unlock toasts now say what the unlock is for, e.g. "Air kills: 25".
- Free Flight no longer counts combat (kills, deaths, nukes, weapons, wins) or affects
  survival streaks. Flight stats still count. `CountFreeFlightCombat` turns combat back on.
- Unlock toasts and the after-action report can be turned off in the config.
- Daily stats backups (last 7 days). Save format v3; v1.0 saves upgrade automatically.

## 1.0.0
- First public release.
- PROFILE screen with tabs for Overview, Aircraft, Records and Medals.
- 51 unlockable titles shown as bronze, silver or gold medals, and 47 five-tier ribbons,
  including BDF and PALA faction ribbons.
- A ribbon rack and medal case in the header, with hover tooltips.
- Recent sorties strip with hover details, and greyed cards for aircraft you haven't flown.
- In-flight unlock toasts and the F8 quick window.
- Tracking: per-faction kills, nukes and hours; tanks, air defence, carriers, stealth
  aircraft, bombers and helicopters; sortie streaks and best sorties.

## 0.1.0
- Private test build: career stats with the F8 window.
