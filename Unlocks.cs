using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PilotProfile
{
    public enum UnlockKind { Title, Ribbon }

    /// <summary>
    /// One title or ribbon. Progress is in display units (kills, hours, km, Mach, kt), so
    /// the tier thresholds read naturally. Untracked unlocks are hidden from the MEDALS tab.
    /// </summary>
    public sealed class UnlockDef
    {
        public string Id, Name, Description, Category, Unit;
        public UnlockKind Kind;
        public float[] Tiers;
        public Func<Stats, float> Progress;
        public bool Tracked = true;
        public bool Hidden;     // secret: name and description shown as ??? until unlocked
        public Color[] Stripes; // ribbon colours, left to right

        public int TierFor(float value)
        {
            int t = 0;
            while (t < Tiers.Length && value >= Tiers[t]) t++;
            return t;
        }
    }

    public static class Unlocks
    {
        // Faction colours: BDF blue/white, PALA red/black.
        static readonly Color BdfBlue = Hex("2F5D9E"), White = Hex("E8E8E8"), PalaRed = Hex("A3262A"),
            Black = Hex("1C1C1C"), Grey = Hex("6B6B6B"), Amber = Hex("E0A030"), Sky = Hex("5AA7D6"),
            Green = Hex("4F8A3A"), Gold = Hex("C9A227"), Navy = Hex("1E3557"), Rust = Hex("8A4B2A"), Teal = Hex("2E8A80");

        public static readonly List<UnlockDef> All = Build();

        public static UnlockDef Get(string id) => All.Find(d => d.Id == id);

        // ---------------- Medal look for titles ----------------
        static readonly HashSet<string> GoldTitles = new HashSet<string> {
            "warlord", "sky_legend", "scorched_earth", "panzer_plague", "wild_weasel", "admirals_bane", "fleet_breaker",
            "urban_planner", "ghost_hunter", "iron_curtain", "apocalypse_squadron", "doomsday", "armageddon", "mach_master",
            "to_the_moon", "old_guard", "immortal", "boscali_legend", "primevan_legend", "soldier_of_fortune", "master_aviator" };
        static readonly HashSet<string> SilverTitles = new HashSet<string> {
            "veteran", "ace_of_aces", "armour_annihilator", "giant_slayer", "one_man_army", "destroyer_of_worlds",
            "speed_demon", "around_the_world", "cockpit_resident", "survivor", "boscali_hero", "primevan_vanguard", "mercenary", "type_rated", "clean_sweep" };

        /// <summary>1 bronze, 2 silver, 3 gold: the rung on that title's ladder.</summary>
        public static int MedalMetal(UnlockDef d) => d.Category == "Secret" || GoldTitles.Contains(d.Id) ? 3 : SilverTitles.Contains(d.Id) ? 2 : 1;

        // ---------------- Rank ----------------
        static readonly (string name, int points)[] RafRanks =
        {
            ("Pilot Officer", 0), ("Flying Officer", 15), ("Flight Lieutenant", 40), ("Squadron Leader", 75),
            ("Wing Commander", 120), ("Group Captain", 175), ("Air Commodore", 240), ("Air Vice-Marshal", 315),
            ("Air Marshal", 400), ("Air Chief Marshal", 490),
        };

        // Royal Navy officer ranks, same points as the RAF ladder so switching keeps your progress.
        static readonly (string name, int points)[] RnRanks =
        {
            ("Midshipman", 0), ("Sub-Lieutenant", 15), ("Lieutenant", 40), ("Lieutenant Commander", 75),
            ("Commander", 120), ("Captain", 175), ("Commodore", 240), ("Rear Admiral", 315),
            ("Vice Admiral", 400), ("Admiral", 490),
        };

        public static readonly string[] RankStyles = { "RAF", "RN", "Custom" };
        public static string RankStyleName(string style) => style == "RN" ? "Royal Navy" : style == "Custom" ? "Custom" : "Royal Air Force";

        static string _customSrc;
        static (string name, int points)[] _custom;
        public const int MinCustomRanks = 2, MaxCustomRanks = 20;

        /// <summary>
        /// Points needed for step i of an n-rank ladder: the RAF curve stretched or squeezed to n steps,
        /// so the first rank is always 0 points and the last is always the top (490).
        /// </summary>
        public static int CustomPoints(int i, int n)
        {
            if (n <= 1) return 0;
            float x = i * (RafRanks.Length - 1f) / (n - 1f);
            int lo = Math.Min((int)x, RafRanks.Length - 2);
            float t = x - lo;
            return (int)Math.Round(RafRanks[lo].points + (RafRanks[lo + 1].points - RafRanks[lo].points) * t);
        }

        static string Fallback(int i) => i < RafRanks.Length ? RafRanks[i].name : $"Rank {i + 1}";

        /// <summary>
        /// Your own ranks from the CustomRanks config setting, lowest first, separated by commas.
        /// 2 to 20 names; empty names fall back to a default name for that step.
        /// </summary>
        static (string name, int points)[] CustomRanks()
        {
            string src = Plugin.Instance?.CustomRanks?.Value ?? "";
            if (_custom != null && src == _customSrc) return _custom;
            var names = src.Split(',').Select(x => x.Trim()).ToList();
            while (names.Count > 0 && names[names.Count - 1].Length == 0 && names.Count > MinCustomRanks) names.RemoveAt(names.Count - 1);
            int n = Math.Max(MinCustomRanks, Math.Min(MaxCustomRanks, names.Count));
            _custom = new (string, int)[n];
            for (int i = 0; i < n; i++)
            {
                string nm = i < names.Count ? names[i] : "";
                _custom[i] = (nm.Length > 0 ? nm : Fallback(i), CustomPoints(i, n));
            }
            _customSrc = src;
            return _custom;
        }

        public static string DefaultCustomRanks =>
            "Cadet, Ensign, Lieutenant, Captain, Major, Colonel, Brigadier, General, Marshal, Supreme Commander";

        static void SaveCustom(List<string> names) => Plugin.Instance.CustomRanks.Value = string.Join(", ", names);

        /// <summary>Rename one custom rank (0 = lowest). Commas are removed; empty uses a default name.</summary>
        public static void SetCustomRank(int index, string name)
        {
            var names = CustomRanks().Select(r => r.name).ToList();
            if (index < 0 || index >= names.Count) return;
            names[index] = (name ?? "").Replace(",", " ").Trim();
            if (names[index].Length == 0) names[index] = Fallback(index);
            SaveCustom(names);
        }

        /// <summary>Insert a new rank just above step index (or at the top when index is the last).</summary>
        public static void AddCustomRank(int index)
        {
            var names = CustomRanks().Select(r => r.name).ToList();
            if (names.Count >= MaxCustomRanks) return;
            names.Insert(Math.Min(index + 1, names.Count), "New rank");
            SaveCustom(names);
        }

        public static void RemoveCustomRank(int index)
        {
            var names = CustomRanks().Select(r => r.name).ToList();
            if (names.Count <= MinCustomRanks || index < 0 || index >= names.Count) return;
            names.RemoveAt(index);
            SaveCustom(names);
        }

        /// <summary>Replace all custom names with the RAF, RN or default set, as a starting point.</summary>
        public static void ResetCustomRanks(string from)
        {
            var src = from == "RAF" ? RafRanks : from == "RN" ? RnRanks : null;
            Plugin.Instance.CustomRanks.Value = src != null ? string.Join(", ", src.Select(r => r.name)) : DefaultCustomRanks;
        }

        /// <summary>The rank ladder for the chosen style (CUSTOMISE > Settings).</summary>
        public static (string name, int points)[] Ranks => Plugin.Instance?.RankStyle?.Value switch
        {
            "RN" => RnRanks,
            "Custom" => CustomRanks(),
            _ => RafRanks,
        };

        /// <summary>Rank points: titles 1/3/6 by medal metal (secrets 5), ribbons 2 per tier.</summary>
        public static int Points(Stats s)
        {
            int p = 0;
            foreach (var d in All)
            {
                int t = s.UnlockedTier(d.Id);
                if (t <= 0 || d.Id == "recruit") continue;
                if (d.Kind == UnlockKind.Ribbon) p += 2 * t;
                else if (d.Category == "Secret") p += 5;
                else p += MedalMetal(d) == 3 ? 6 : MedalMetal(d) == 2 ? 3 : 1;
            }
            foreach (var a in s.aircraft) p += MasteryPoints(a.Mastery);
            p += 2 * s.challengesDone + s.dailyDone + 10 * s.eventBadges.Count; // keeps rank growing after prestige
            return p;
        }

        /// <summary>Mastery rewards: badge metal per level band and rank points.</summary>
        public static int MasteryPoints(int lvl) => (lvl >= 3 ? 1 : 0) + (lvl >= 6 ? 2 : 0) + (lvl >= 10 ? 4 : 0);
        public static string MasteryBadge(int lvl) => lvl >= 10 ? "Gold wings" : lvl >= 6 ? "Silver wings" : lvl >= 3 ? "Bronze wings" : "";
        public static Color MasteryColor(int lvl) => lvl >= 10 ? UIKit.GoldMetal : lvl >= 6 ? UIKit.Silver : lvl >= 3 ? UIKit.Bronze : Grey;

        public const string MasteryTitlePrefix = "mastery:";

        /// <summary>The equipped title's display name. Mastery titles ("mastery:{aircraft}") need level 10 in that aircraft.</summary>
        public static string TitleName(Stats s)
        {
            if (s.equippedTitle != null && s.equippedTitle.StartsWith(MasteryTitlePrefix))
            {
                string ac = s.equippedTitle.Substring(MasteryTitlePrefix.Length);
                var a = s.aircraft.Find(x => x.name == ac);
                if (a != null && a.Mastery >= 10) return $"{ac} Master";
            }
            return (Get(s.equippedTitle) ?? Get("recruit")).Name;
        }

        /// <summary>Points toward the current rank ladder (career points minus what was spent on prestige).</summary>
        public static int RankPoints(Stats s) => Math.Max(0, Points(s) - s.prestigeBase);

        /// <summary>Rank name with the prestige star, e.g. "★2 Squadron Leader".</summary>
        public static string RankLabel(Stats s) => (s.prestige > 0 ? $"★{s.prestige} " : "") + Ranks[RankIndex(s)].name;

        public static bool CanPrestige(Stats s) => RankIndex(s) == Ranks.Length - 1;

        public static void Prestige(Stats s)
        {
            if (!CanPrestige(s)) return;
            s.prestige++;
            s.prestigeBase = Points(s);
            s.AddHistory($"Prestige {s.prestige}: back to {Ranks[0].name}");
        }

        public static int RankIndex(Stats s)
        {
            int p = RankPoints(s), i = 0;
            while (i + 1 < Ranks.Length && p >= Ranks[i + 1].points) i++;
            return i;
        }

        public static string RankName(Stats s) => Ranks[RankIndex(s)].name;

        public static string MedalGlyph(UnlockDef d) => d.Category switch
        {
            "Secret" => "star",
            "Nuclear" => "trefoil",
            "Flight" => "wings",
            "Faction" => "shield",
            _ => "star",
        };

        public static Color[] MedalStripes(UnlockDef d)
        {
            if (d.Id.StartsWith("boscali")) return new[] { BdfBlue, White, BdfBlue };
            if (d.Id.StartsWith("primevan")) return new[] { PalaRed, Black, PalaRed };
            return d.Category switch
            {
                "Secret" => new[] { Black, Gold, Black, Gold, Black },
                "Nuclear" => new[] { Amber, Black, Amber },
                "Flight" => new[] { Sky, White, Sky },
                "Faction" => new[] { BdfBlue, White, PalaRed },
                _ => new[] { PalaRed, White, Gold, White, PalaRed },
            };
        }

        static List<UnlockDef> Build()
        {
            var l = new List<UnlockDef>();
            float Air(Stats s) => s.killsAircraft;
            float Ground(Stats s) => s.killsVehicle;
            float Hours(Stats s) => s.flightSeconds / 3600f;
            float Km(Stats s) => s.metersFlown / 1000f;
            float Mach(Stats s) => s.topSpeed / 340.3f;
            float BestSortie(Stats s) => Math.Max(s.bestSortieKills, s.currentSortie?.kills ?? 0);

            // ---------------- Titles ----------------
            void T(string cat, string id, string name, string desc, float need, Func<Stats, float> p, string unit = "", bool tracked = true) =>
                l.Add(new UnlockDef { Kind = UnlockKind.Title, Category = cat, Id = id, Name = name, Description = desc,
                    Tiers = new[] { need }, Progress = p, Unit = unit, Tracked = tracked });

            T("Combat", "recruit", "Recruit", "Every pilot starts somewhere", 0, s => 0);
            T("Combat", "gunslinger", "Gunslinger", "25 kills", 25, s => s.TotalKills);
            T("Combat", "veteran", "Veteran", "1,000 kills", 1000, s => s.TotalKills);
            T("Combat", "warlord", "Warlord", "5,000 kills", 5000, s => s.TotalKills);
            T("Combat", "ace", "Ace", "100 air-to-air kills", 100, Air);
            T("Combat", "ace_of_aces", "Ace of Aces", "500 air-to-air kills", 500, Air);
            T("Combat", "sky_legend", "Sky Legend", "1,000 air-to-air kills", 1000, Air);
            T("Combat", "ground_pounder", "Ground Pounder", "250 ground vehicle kills", 250, Ground);
            T("Combat", "armour_annihilator", "Armour Annihilator", "1,000 ground vehicle kills", 1000, Ground);
            T("Combat", "scorched_earth", "Scorched Earth", "5,000 ground vehicle kills", 5000, Ground);
            T("Combat", "tank_buster", "Tank Buster", "100 tank kills", 100, s => s.killsTank);
            T("Combat", "panzer_plague", "Panzer Plague", "500 tank kills", 500, s => s.killsTank);
            T("Combat", "sead", "SEAD Specialist", "50 air-defence kills", 50, s => s.killsAirDefence);
            T("Combat", "wild_weasel", "Wild Weasel", "250 air-defence kills", 250, s => s.killsAirDefence);
            T("Combat", "shipwrecker", "Shipwrecker", "25 ship kills", 25, s => s.killsShip);
            T("Combat", "admirals_bane", "Admiral's Bane", "100 ship kills", 100, s => s.killsShip);
            T("Combat", "carrier_killer", "Carrier Killer", "3 carriers sunk", 3, s => s.killsCarrier);
            T("Combat", "fleet_breaker", "Fleet Breaker", "15 carriers sunk", 15, s => s.killsCarrier);
            T("Combat", "demolition", "Demolition Expert", "200 building kills", 200, s => s.killsBuilding);
            T("Combat", "urban_planner", "Urban Planner", "1,000 building kills", 1000, s => s.killsBuilding);
            T("Combat", "stealth_killer", "Stealth Killer", "100 Darkreach or Alkyon downed", 100, s => s.killsStealth);
            T("Combat", "ghost_hunter", "Ghost Hunter", "500 Darkreach or Alkyon downed", 500, s => s.killsStealth);
            T("Combat", "giant_slayer", "Giant Slayer", "Down an aircraft while flying a Cricket", 1, s => s.cricketAirKills);
            T("Combat", "interceptor", "Interceptor", "250 missiles shot down", 250, s => s.killsMissile);
            T("Combat", "iron_curtain", "Iron Curtain", "1,000 missiles shot down", 1000, s => s.killsMissile);
            T("Combat", "one_man_army", "One-Man Army", "15 kills in one sortie", 15, BestSortie);
            T("Combat", "apocalypse_squadron", "Apocalypse Squadron", "25 kills in one sortie", 25, BestSortie);

            T("Nuclear", "nuclear_option", "Nuclear Option", "First nuclear detonation", 1, s => s.nukes);
            T("Nuclear", "doomsday", "Doomsday", "100 nuclear detonations", 100, s => s.nukes);
            T("Nuclear", "destroyer_of_worlds", "Destroyer of Worlds", "10 Mt total yield", 10, s => s.nukeKilotonsTotal / 1000f, "Mt");
            T("Nuclear", "armageddon", "Armageddon", "100 Mt total yield", 100, s => s.nukeKilotonsTotal / 1000f, "Mt");
            T("Nuclear", "first_strike", "First Strike", "Fire the first nuke of a match", 1, s => s.firstStrikes);

            T("Flight", "speed_demon", "Speed Demon", "Reach Mach 2", 2, Mach, "Mach");
            T("Flight", "mach_master", "Mach Master", "Reach Mach 2.5", 2.5f, Mach, "Mach");
            T("Flight", "globetrotter", "Globetrotter", "10,000 km flown", 10000, Km, "km");
            T("Flight", "around_the_world", "Around the World", "40,075 km flown", 40075, Km, "km");
            T("Flight", "to_the_moon", "To the Moon", "384,400 km flown", 384400, Km, "km");
            T("Flight", "iron_butt", "Iron Butt", "100 flight hours", 100, Hours, "h");
            T("Flight", "cockpit_resident", "Cockpit Resident", "500 flight hours", 500, Hours, "h");
            T("Flight", "old_guard", "Old Guard", "1,000 flight hours", 1000, Hours, "h");
            T("Flight", "survivor", "Survivor", "50 sorties in a row without dying", 50, s => s.bestSurvivalStreak);
            T("Flight", "immortal", "Immortal", "150 sorties in a row without dying", 150, s => s.bestSurvivalStreak);
            T("Flight", "phoenix", "Phoenix", "25 ejections", 25, s => s.ejections);
            T("Flight", "night_owl", "Night Owl", "50 kills at night", 50, s => s.killsNight);
            T("Flight", "carrier_ace", "Carrier Ace", "100 carrier landings", 100, s => s.carrierLandings);

            T("Faction", "boscali_hero", "Boscali Hero", "1,000 kills flying for BDF", 1000, s => s.Peek("BDF").TotalKills);
            T("Faction", "boscali_legend", "Boscali Legend", "5,000 kills flying for BDF", 5000, s => s.Peek("BDF").TotalKills);
            T("Faction", "primevan_vanguard", "Primevan Vanguard", "1,000 kills flying for PALA", 1000, s => s.Peek("PALA").TotalKills);
            T("Faction", "primevan_legend", "Primevan Legend", "5,000 kills flying for PALA", 5000, s => s.Peek("PALA").TotalKills);
            T("Faction", "mercenary", "Mercenary", "250 kills for both factions", 250, s => Math.Min(s.Peek("BDF").TotalKills, s.Peek("PALA").TotalKills));
            T("Faction", "soldier_of_fortune", "Soldier of Fortune", "1,000 kills for both factions", 1000, s => Math.Min(s.Peek("BDF").TotalKills, s.Peek("PALA").TotalKills));

            // ---------------- Secret titles ----------------
            void X(string id, string name, string desc, Func<Stats, float> p) =>
                l.Add(new UnlockDef { Kind = UnlockKind.Title, Category = "Secret", Id = id, Name = name, Description = desc,
                    Tiers = new[] { 1f }, Progress = p, Hidden = true });
            X("dead_mans_hand", "Dead Man's Hand", "Score a kill after you've been shot down or ejected", s => s.secretDeadMan);
            X("splash_two", "Splash Two", "Down two aircraft within 10 seconds", s => s.secretSplash);
            X("grass_cutter", "Grass Cutter", "Score a kill while below 15 m", s => s.secretLowKill);
            X("speed_kill", "Speed Kills", "Score a kill above Mach 2", s => s.secretSpeedKill);
            X("own_goal", "Own Goal", "Be caught by your own nuke", s => s.secretOwnGoal);
            X("night_trap", "Night Trap", "Land on a carrier at night", s => s.secretNightDeck);

            // ---------------- Ribbons (5 tiers) ----------------
            void R(string cat, string id, string name, string desc, Color[] stripes, Func<Stats, float> p, float[] tiers, string unit = "", bool tracked = true) =>
                l.Add(new UnlockDef { Kind = UnlockKind.Ribbon, Category = cat, Id = id, Name = name, Description = desc,
                    Stripes = stripes, Progress = p, Tiers = tiers, Unit = unit, Tracked = tracked });
            float[] Tr(params float[] t) => t;

            foreach (var (side, c1, c2, cat) in new[] { ("BDF", BdfBlue, White, "BDF"), ("PALA", PalaRed, Black, "PALA") })
            {
                string sd = side;
                string k = side.ToLowerInvariant();
                R(cat, k + "_air", $"{sd} Air Superiority Ribbon", $"Air kills flying for {sd}", new[] { c1, c2, c1 }, s => s.Peek(sd).killsAircraft, Tr(10, 50, 100, 250, 500));
                R(cat, k + "_ground", $"{sd} Ground Campaign Ribbon", $"Ground kills flying for {sd}", new[] { c1, Green, c1 }, s => s.Peek(sd).killsVehicle, Tr(25, 100, 500, 1000, 2500));
                R(cat, k + "_naval", $"{sd} Naval Strike Ribbon", $"Ship kills flying for {sd}", new[] { c1, Navy, c1 }, s => s.Peek(sd).killsShip, Tr(5, 15, 30, 75, 150));
                R(cat, k + "_strategic", $"{sd} Strategic Strike Ribbon", $"Nukes detonated for {sd}", new[] { c2, Amber, c1 }, s => s.Peek(sd).nukes, Tr(1, 10, 50, 100, 250));
                R(cat, k + "_service", $"{sd} Long Service Ribbon", $"Flight hours for {sd}", new[] { c1, c2, c2, c1 }, s => s.Peek(sd).flightSeconds / 3600f, Tr(10, 50, 100, 250, 500), "h");
                R(cat, k + "_stealth", $"{sd} Stealth Hunter", $"Darkreach or Alkyon kills for {sd}", new[] { Black, c1, Black }, s => s.Peek(sd).stealthKills, Tr(10, 50, 100, 250, 500));
                R(cat, k + "_distinguished", sd == "BDF" ? "BDF Distinguished Flying Cross" : "PALA Order of the Red Sky",
                    $"Sorties with 5+ kills and no death, for {sd}", new[] { c1, Gold, c1 }, s => s.Peek(sd).cleanSorties5, Tr(1, 5, 10, 25, 50));
                R(cat, k + "_victory", sd == "BDF" ? "BDF Defender of the Homeland" : "PALA Liberation Ribbon",
                    $"Missions won as {sd}", new[] { c1, c2, Gold, c2, c1 }, s => s.Peek(sd).victories, Tr(1, 10, 50, 100, 250));
            }

            R("Combat", "first_blood", "First Blood", "Kills of any kind", new[] { PalaRed, White, PalaRed }, s => s.TotalKills, Tr(1, 100, 1000, 5000, 10000));
            R("Combat", "wings_of_steel", "Wings of Steel", "Air kills", new[] { Grey, Sky, Grey }, Air, Tr(25, 100, 500, 1000, 2500));
            R("Combat", "armour_breaker", "Armour Breaker", "Ground kills", new[] { Rust, Grey, Rust }, Ground, Tr(50, 250, 1000, 2500, 5000));
            R("Combat", "aa_suppression", "Anti-Air Suppression", "Air-defence kills", new[] { Grey, PalaRed, Grey }, s => s.killsAirDefence, Tr(10, 50, 200, 500, 1000));
            R("Combat", "deep_blue", "Deep Blue", "Ship kills", new[] { Navy, Sky, Navy }, s => s.killsShip, Tr(10, 50, 100, 250, 500));
            R("Combat", "bunker_buster", "Bunker Buster", "Building kills", new[] { Rust, Black, Rust }, s => s.killsBuilding, Tr(50, 200, 1000, 2500, 5000));
            R("Combat", "iron_dome", "Iron Dome", "Missiles shot down", new[] { Teal, White, Teal }, s => s.killsMissile, Tr(25, 100, 500, 1000, 2500));
            R("Combat", "multi_kill", "Multi-Kill", "Most kills in one sortie", new[] { Gold, PalaRed, Gold }, BestSortie, Tr(3, 5, 10, 15, 25));
            R("Combat", "rotor_hunter", "Rotor Hunter", "Helicopter kills", new[] { Green, Black, Green }, s => s.killsHelicopter, Tr(10, 50, 100, 250, 500));
            R("Combat", "bomber_interceptor", "Bomber Interceptor", "Bomber kills", new[] { Black, Grey, Black }, s => s.killsBomber, Tr(10, 50, 100, 250, 500));
            R("Combat", "clean_hands", "Clean Hands", "Kills with zero teamkills", new[] { White, Teal, White }, s => s.teamkills == 0 ? s.TotalKills : 0, Tr(100, 500, 1000, 2500, 5000));
            R("Combat", "untouchable", "Untouchable", "Kills in sorties where you took no damage", new[] { White, Gold, White }, s => s.untouchableKills + (s.currentSortie != null && !s.currentSortie.damaged ? s.currentSortie.kills : 0), Tr(5, 10, 25, 50, 100));

            R("Nuclear", "atomic_age", "Atomic Age", "Nuclear detonations", new[] { Amber, Black, Amber }, s => s.nukes, Tr(1, 10, 100, 250, 500));
            R("Nuclear", "kiloton_club", "Kiloton Club", "Total yield delivered (kt)", new[] { Black, Amber, Black }, s => s.nukeKilotonsTotal, Tr(100, 1000, 10000, 50000, 100000), "kt");
            R("Nuclear", "big_one", "Big One", "Biggest single blast (kt)", new[] { Amber, PalaRed, Amber }, s => s.nukeKilotonsMax, Tr(50, 500, 5000, 10000, 50000), "kt");
            R("Nuclear", "fallout", "Fallout", "Units destroyed by your nukes", new[] { Green, Amber, Green }, s => s.nukeKills, Tr(10, 50, 250, 1000, 2500));
            R("Nuclear", "mutually_assured", "Mutually Assured", "Nuke and be nuked in one match", new[] { Amber, White, Amber }, s => s.mutuallyAssured, Tr(1, 5, 10, 25, 50));

            R("Flight", "sound_barrier", "Sound Barrier", "Top speed (Mach)", new[] { Sky, White, Sky }, Mach, Tr(1, 1.5f, 2, 2.25f, 2.5f), "Mach");
            R("Flight", "long_haul", "Long Haul", "Distance flown (km)", new[] { Sky, Navy, Sky }, Km, Tr(1000, 5000, 25000, 100000, 250000), "km");
            R("Flight", "flight_hours", "Flight Hours", "Hours in the air", new[] { Navy, White, Navy }, Hours, Tr(10, 50, 250, 500, 1000), "h");
            R("Flight", "sortie_count", "Sortie Count", "Sorties flown", new[] { Grey, White, Grey }, s => s.sorties, Tr(25, 100, 500, 1000, 2500));
            R("Flight", "iron_will", "Iron Will", "Sorties in a row survived", new[] { Grey, Gold, Grey }, s => s.bestSurvivalStreak, Tr(10, 25, 50, 100, 200));
            R("Flight", "silk_canopy", "Silk Canopy", "Ejections", new[] { White, Sky, White }, s => s.ejections, Tr(1, 10, 25, 50, 100));
            R("Flight", "tailhook", "Tailhook", "Carrier landings", new[] { Navy, Gold, Navy }, s => s.carrierLandings, Tr(10, 50, 100, 250, 500));
            R("Flight", "treetop", "Treetop Flyer", "Seconds below 30 m AGL", new[] { Green, Sky, Green }, s => s.lowSeconds, Tr(60, 300, 900, 1800, 3600), "s");
            R("Flight", "high_flyer", "High Flyer", "Highest altitude (km)", new[] { Sky, Black, Sky }, s => s.maxAltitude / 1000f, Tr(15, 20, 25, 30, 35), "km");
            R("Flight", "night_wings", "Night Wings", "Hours flown at night", new[] { Black, Sky, Black }, s => s.nightSeconds / 3600f, Tr(1, 10, 50, 100, 250), "h");

            // ---------------- Weapons (v1.1) ----------------
            float Kind(Stats s, string k) { int n = 0; foreach (var w in s.weapons) if (w.kind == k) n += w.kills; return n; }
            R("Weapons", "missileer", "Missileer", "Missile kills", new[] { Grey, PalaRed, White, PalaRed, Grey }, s => Kind(s, "missile"), Tr(10, 50, 250, 1000, 2500));
            R("Weapons", "gunfighter", "Gunfighter", "Gun kills", new[] { Rust, Gold, Rust }, s => Kind(s, "gun"), Tr(5, 25, 100, 250, 500));
            R("Weapons", "bombardier", "Bombardier", "Bomb kills", new[] { Black, Rust, Gold, Rust, Black }, s => Kind(s, "bomb"), Tr(10, 50, 250, 1000, 2500));
            R("Weapons", "long_shot", "Long Shot", "Longest kill (km)", new[] { Navy, Teal, Navy }, s => s.longestKillKm, Tr(10, 25, 50, 80, 120), "km");
            R("Weapons", "marksman", "Marksman", "Missile and bomb accuracy (%), at least 50 launched", new[] { White, Black, Gold, Black, White },
                s => { int f = 0, h = 0; foreach (var w in s.weapons) if (w.kind != "gun") { f += w.fired; h += w.hits; } return f < 50 ? 0 : 100f * h / f; }, Tr(40, 50, 60, 70, 80), "%");

            R("Career", "versatility", "Versatility", "Different aircraft types flown", new[] { Teal, Gold, Teal }, s => s.aircraft.Count, Tr(2, 4, 6, 8, 10));
            R("Career", "specialist", "Specialist", "Hours in your most-flown airframe", new[] { Teal, Navy, Teal },
                s => { float m = 0; foreach (var a in s.aircraft) m = Math.Max(m, a.seconds); return m / 3600f; }, Tr(25, 100, 250, 500, 1000), "h");
            R("Career", "dual_service", "Dual Service", "Earn any BDF and any PALA ribbon", new[] { BdfBlue, White, PalaRed },
                s => HasAny(s, "bdf_") && HasAny(s, "pala_") ? 1 : 0, Tr(1));

            // ---------------- v1.3: challenges and mastery ----------------
            int MaxMastery(Stats s) { int m = 0; foreach (var a in s.aircraft) m = Math.Max(m, a.Mastery); return m; }
            T("Career", "clean_sweep", "Clean Sweep", "Finish all 3 weekly challenges in one week", 1, s => s.cleanWeeks);
            T("Career", "type_rated", "Type Rated", "Reach mastery level 5 in any aircraft", 5, s => MaxMastery(s));
            T("Career", "master_aviator", "Master Aviator", "Reach mastery level 10 in any aircraft", 10, s => MaxMastery(s));
            R("Career", "weekly_warrior", "Weekly Warrior", "Weekly challenges completed", new[] { Gold, Navy, Gold, Navy, Gold }, s => s.challengesDone, Tr(1, 5, 15, 30, 60));
            R("Career", "hangar_master", "Hangar Master", "Aircraft at mastery level 5+", new[] { Teal, Gold, White, Gold, Teal },
                s => { int n = 0; foreach (var a in s.aircraft) if (a.Mastery >= 5) n++; return n; }, Tr(1, 3, 5, 7, 9));
            R("Career", "daily_grind", "Daily Grind", "Daily challenges completed", new[] { Sky, Gold, Sky }, s => s.dailyDone, Tr(1, 7, 30, 100, 250));
            R("Career", "habit_forming", "Habit Forming", "Daily challenges in a row (days)", new[] { Gold, Sky, White, Sky, Gold }, s => s.bestDailyStreak, Tr(3, 7, 14, 30, 60));
            R("Career", "event_veteran", "Event Veteran", "Monthly events completed", new[] { Gold, PalaRed, Navy, PalaRed, Gold }, s => s.eventBadges.Count, Tr(1, 3, 6, 12, 24));
            R("Career", "full_season", "Full Season", "Seasons with every monthly event finished (Jan to Mar, Apr to Jun, Jul to Sep, Oct to Dec)",
                new[] { Navy, Gold, White, Gold, Navy }, s => Seasons.Full(s), Tr(1, 2, 4, 8, 12));
            R("Combat", "payback", "Payback", "Kills of your nemesis aircraft type", new[] { PalaRed, Black, Gold, Black, PalaRed }, s => s.revengeKills, Tr(1, 10, 25, 50, 100));
            return l;
        }

        static bool HasAny(Stats s, string prefix) => s.unlocks.Exists(u => u.id.StartsWith(prefix) && u.tier > 0);

        /// <summary>Recheck every unlock. Returns newly reached unlocks (for toasts).</summary>
        public static List<string> Evaluate(Stats s)
        {
            var news = new List<string>();
            if (s.history.Count == 0) SeedHistory(s);
            int rankBefore = RankIndex(s);
            news.AddRange(Challenges.Update(s));
            news.AddRange(Events.Update(s));
            foreach (var a in s.aircraft)
            {
                int lvl = a.Mastery;
                if (lvl <= a.masteryShown) continue;
                a.masteryShown = lvl;
                string reward = lvl == 10 ? "Gold wings and the title " + a.name + " Master" : lvl == 6 ? "Silver wings" : lvl == 3 ? "Bronze wings" : "";
                news.Add($"{a.name} mastery level {lvl}\n{(reward == "" ? $"{a.Xp:N0} XP" : "Reward: " + reward)}");
                s.AddHistory($"{a.name} mastery {lvl}");
            }
            foreach (var d in All)
            {
                if (!d.Tracked) continue;
                int tier = d.TierFor(d.Progress(s));
                if (d.Id == "recruit") tier = 1;
                int had = s.UnlockedTier(d.Id);
                if (tier <= had) continue;
                var st = s.unlocks.Find(x => x.id == d.Id);
                if (st == null) s.unlocks.Add(st = new UnlockState { id = d.Id });
                st.tier = tier;
                st.unlockedUtc = DateTime.UtcNow.ToString("o");
                news.Add(d.Kind == UnlockKind.Title ? $"Title unlocked: {d.Name}\n{d.Description}"
                    : $"Ribbon earned: {d.Name} {Roman(tier)}\n{d.Description}: {Fmt(d.Tiers[tier - 1])}{(d.Unit == "" ? "" : " " + d.Unit)}");
                s.AddHistory(d.Kind == UnlockKind.Title ? $"Title: {d.Name}" : $"Ribbon: {d.Name} {Roman(tier)}");
            }
            Milestones.Update(s);
            int rankAfter = RankIndex(s);
            if (rankAfter > rankBefore)
            {
                news.Add($"Promoted to {Ranks[rankAfter].name}\n{RankPoints(s)} rank points");
                s.AddHistory($"Promoted to {Ranks[rankAfter].name}");
            }
            return news;
        }

        /// <summary>The n tracked unlocks closest to their next tier (for the after-action report).</summary>
        public static List<(UnlockDef d, float have, float next)> Closest(Stats s, int n)
        {
            var l = new List<(UnlockDef, float, float, float)>();
            foreach (var d in All)
            {
                if (!d.Tracked || d.Id == "recruit") continue;
                float v = d.Progress(s);
                int t = d.TierFor(v);
                if (t >= d.Tiers.Length) continue;
                float next = d.Tiers[t];
                if (next <= 0) continue;
                l.Add((d, v, next, v / next));
            }
            l.Sort((a, b) => b.Item4.CompareTo(a.Item4));
            var r = new List<(UnlockDef, float, float)>();
            for (int i = 0; i < l.Count && i < n; i++) r.Add((l[i].Item1, l[i].Item2, l[i].Item3));
            return r;
        }

        /// <summary>First run on v1.2: build the timeline from existing unlock dates.</summary>
        static void SeedHistory(Stats s)
        {
            var seeded = new List<(string utc, string text)>();
            foreach (var u in s.unlocks)
            {
                var d = Get(u.id);
                if (d == null || d.Id == "recruit") continue;
                seeded.Add((u.unlockedUtc ?? "", d.Kind == UnlockKind.Title ? $"Title: {d.Name}" : $"Ribbon: {d.Name} {Roman(u.tier)}"));
            }
            seeded.Sort((a, b) => string.CompareOrdinal(a.utc, b.utc));
            foreach (var (utc, text) in seeded) s.AddHistory(text, utc);
            if (s.history.Count == 0) s.AddHistory("Joined the squadron");
        }

        static string Fmt(float v) => v == Math.Floor(v) ? v.ToString("N0") : v.ToString("0.##");

        public static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", 5 => "V", _ => "" };

        static Color Hex(string h) => ColorUtility.TryParseHtmlString("#" + h, out var c) ? c : Color.grey;
    }
}
