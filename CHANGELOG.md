# Changelog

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
