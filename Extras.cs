using System;
using System.Collections.Generic;
using UnityEngine;

namespace PilotProfile
{
    /// <summary>Career milestones: one-off history entries (no pop-up).</summary>
    public static class Milestones
    {
        static float Air(Stats s) => s.killsAircraft;

        public static readonly List<(string id, string text, Func<Stats, bool> reached)> All = new List<(string, string, Func<Stats, bool>)>
        {
            ("kill1", "First kill", s => s.TotalKills >= 1),
            ("air1", "First air-to-air kill", s => Air(s) >= 1),
            ("kill100", "100 kills", s => s.TotalKills >= 100),
            ("kill500", "500 kills", s => s.TotalKills >= 500),
            ("kill1000", "1,000 kills", s => s.TotalKills >= 1000),
            ("kill5000", "5,000 kills", s => s.TotalKills >= 5000),
            ("nuke1", "First nuclear detonation", s => s.nukes >= 1),
            ("deck1", "First carrier landing", s => s.carrierLandings >= 1),
            ("win1", "First mission won", s => s.Peek("BDF").victories + s.Peek("PALA").victories >= 1),
            ("h10", "10 hours in the air", s => s.flightSeconds >= 36000f),
            ("h50", "50 hours in the air", s => s.flightSeconds >= 180000f),
            ("h100", "100 hours in the air", s => s.flightSeconds >= 360000f),
            ("week1", "First weekly challenge", s => s.challengesDone >= 1),
            ("event1", "First monthly event completed", s => s.eventBadges.Count >= 1),
            ("mastery10", "First aircraft mastered", s => s.aircraft.Exists(a => a.Mastery >= 10)),
            ("prestige1", "First prestige", s => s.prestige >= 1),
        };

        /// <summary>Record newly reached milestones. On the first run (upgrade) they are marked silently.</summary>
        public static void Update(Stats s)
        {
            bool seed = !s.milestonesSeeded;
            foreach (var (id, text, reached) in All)
            {
                if (s.milestones.Contains(id) || !reached(s)) continue;
                s.milestones.Add(id);
                if (!seed) s.AddHistory("Milestone: " + text);
            }
            s.milestonesSeeded = true;
        }
    }

    /// <summary>Monthly event: a themed set of 5 harder challenges and a badge for finishing them all.</summary>
    public static class Events
    {
        public static readonly (string name, string[] ids, Color[] stripes)[] Themes =
        {
            ("Cold Start", new[] { "survive", "clean", "hours", "km", "wins" }, Cols("5AA7D6", "E8E8E8", "5AA7D6")),
            ("Dogfight Month", new[] { "air", "gun", "multi", "helis", "bombers" }, Cols("A3262A", "E8E8E8", "A3262A")),
            ("Iron Rain", new[] { "ground", "bomb", "tanks", "aa", "bigsortie" }, Cols("8A4B2A", "1C1C1C", "8A4B2A")),
            ("Sea Control", new[] { "ships", "carrier", "missile", "longkill", "survive" }, Cols("1E3557", "2E8A80", "1E3557")),
            ("Wild Weasel", new[] { "aa", "missile", "low", "clean", "ground" }, Cols("E0A030", "1C1C1C", "E0A030")),
            ("Speed Month", new[] { "supersonic", "km", "air", "longkill", "multi" }, Cols("E8E8E8", "5AA7D6", "E8E8E8")),
            ("Night Ops", new[] { "night", "low", "survive", "ground", "air" }, Cols("1C1C1C", "5AA7D6", "1C1C1C")),
            ("Atomic Summer", new[] { "nukekills", "bigsortie", "ground", "ships", "wins" }, Cols("E0A030", "4F8A3A", "E0A030")),
            ("Treetop", new[] { "low", "gun", "helis", "tanks", "clean" }, Cols("4F8A3A", "5AA7D6", "4F8A3A")),
            ("Long Range", new[] { "longkill", "missile", "air", "supersonic", "km" }, Cols("1E3557", "C9A227", "1E3557")),
            ("Carrier Month", new[] { "carrier", "ships", "air", "survive", "night" }, Cols("1E3557", "C9A227", "E8E8E8")),
            ("Total War", new[] { "wins", "bigsortie", "multi", "ground", "air" }, Cols("A3262A", "C9A227", "1C1C1C")),
        };

        static Color[] Cols(params string[] hex)
        {
            var c = new Color[hex.Length];
            for (int i = 0; i < hex.Length; i++) ColorUtility.TryParseHtmlString("#" + hex[i], out c[i]);
            return c;
        }

        public static string MonthKey(DateTime d) => d.ToString("yyyy-MM");
        public static int ThemeIndex(string monthKey) => int.Parse(monthKey.Substring(5, 2)) - 1;
        public static TimeSpan TimeLeft() { var n = DateTime.Now; return new DateTime(n.Year, n.Month, 1).AddMonths(1) - n; }

        public static List<string> Update(Stats s)
        {
            var news = new List<string>();
            string month = MonthKey(DateTime.Now);
            if (s.eventMonth != month || s.eventChallenges.Count == 0)
            {
                s.eventMonth = month;
                s.eventChallenges.Clear();
                foreach (var id in Themes[ThemeIndex(month)].ids)
                {
                    var d = Challenges.Get(id);
                    if (d != null) s.eventChallenges.Add(new ChallengeState { id = id, target = d.Targets[1] * 2f, baseline = d.Metric(s) });
                }
            }
            bool newly = false;
            foreach (var c in s.eventChallenges)
                if (!c.done && Challenges.Progress(s, c) >= c.target) { c.done = true; newly = true; }
            string badge = $"{month}|{Themes[ThemeIndex(month)].name}";
            if (newly && s.eventChallenges.TrueForAll(c => c.done) && !s.eventBadges.Contains(badge))
            {
                s.eventBadges.Add(badge);
                news.Add($"Monthly event complete\n{Themes[ThemeIndex(month)].name} badge earned");
                s.AddHistory($"Event badge: {Themes[ThemeIndex(month)].name} ({DateTime.Now:MMMM yyyy})");
            }
            return news;
        }
    }

    /// <summary>Medal sets: groups of unlocks that together unlock a banner colour.</summary>
    public static class MedalSets
    {
        public static readonly (string key, string name, (string id, int tier)[] parts, Color banner)[] All =
        {
            ("carrier_ops", "Carrier Ops", new[] { ("carrier_ace", 1), ("tailhook", 2), ("night_wings", 1), ("deep_blue", 1), ("survivor", 1) }, new Color(0.16f, 0.42f, 0.42f)),
            ("wild_weasel_set", "Wild Weasel", new[] { ("sead", 1), ("aa_suppression", 2), ("missileer", 2), ("treetop", 1), ("iron_dome", 1) }, new Color(0.66f, 0.36f, 0.08f)),
            ("ace_pilot", "Ace Pilot", new[] { ("ace", 1), ("wings_of_steel", 2), ("gunfighter", 2), ("multi_kill", 1), ("stealth_killer", 1) }, new Color(0.45f, 0.47f, 0.52f)),
            ("nuclear_triad", "Nuclear Triad", new[] { ("nuclear_option", 1), ("atomic_age", 2), ("kiloton_club", 2), ("fallout", 1), ("first_strike", 1) }, new Color(0.30f, 0.46f, 0.12f)),
            ("mud_mover", "Mud Mover", new[] { ("ground_pounder", 1), ("tank_buster", 1), ("armour_breaker", 2), ("bombardier", 2), ("bunker_buster", 1) }, new Color(0.55f, 0.46f, 0.28f)),
            ("globetrotter_set", "Globetrotter", new[] { ("globetrotter", 1), ("long_haul", 2), ("sound_barrier", 2), ("high_flyer", 1), ("versatility", 2) }, new Color(0.22f, 0.50f, 0.72f)),
        };

        public static int Have(Stats s, int i)
        {
            int n = 0;
            foreach (var (id, tier) in All[i].parts) if (s.UnlockedTier(id) >= tier) n++;
            return n;
        }

        public static bool Done(Stats s, int i) => Have(s, i) == All[i].parts.Length;

        public static bool Done(Stats s, string key)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].key == key) return Done(s, i);
            return false;
        }

        public static string Describe(Stats s, int i)
        {
            var parts = new List<string>();
            foreach (var (id, tier) in All[i].parts)
            {
                var d = Unlocks.Get(id);
                string name = d == null ? id : d.Kind == UnlockKind.Ribbon ? $"{d.Name} {Unlocks.Roman(tier)}" : d.Name;
                parts.Add((s.UnlockedTier(id) >= tier ? "[x] " : "[  ] ") + name);
            }
            return $"{All[i].name}: unlocks the {All[i].name} banner\n" + string.Join("\n", parts);
        }
    }

    /// <summary>Compact int16 lists for the flight map, stored as base64 (keeps stats.json small).</summary>
    public static class Pack
    {
        public static string Encode(List<short> v)
        {
            if (v == null || v.Count == 0) return "";
            var b = new byte[v.Count * 2];
            for (int i = 0; i < v.Count; i++) { b[2 * i] = (byte)(v[i] & 0xFF); b[2 * i + 1] = (byte)((v[i] >> 8) & 0xFF); }
            return Convert.ToBase64String(b);
        }

        public static List<short> Decode(string s)
        {
            var l = new List<short>();
            if (string.IsNullOrEmpty(s)) return l;
            try
            {
                var b = Convert.FromBase64String(s);
                for (int i = 0; i + 1 < b.Length; i += 2) l.Add((short)(b[i] | (b[i + 1] << 8)));
            }
            catch { /* damaged: no map */ }
            return l;
        }
    }

    /// <summary>Personal bests compared at the start and end of a sortie.</summary>
    public static class Records
    {
        public static readonly (string label, Func<Stats, float> value, Func<float, string> fmt)[] All =
        {
            ("Top speed", s => s.topSpeed, v => $"{v * 3.6f:N0} km/h"),
            ("Highest altitude", s => s.maxAltitude, v => $"{v / 1000f:0.0} km"),
            ("Longest kill", s => s.longestKillKm, v => $"{v:0.0} km"),
            ("Most kills in a sortie", s => s.bestSortieKills, v => $"{v:0}"),
            ("Biggest blast", s => s.nukeKilotonsMax, v => v >= 1000f ? $"{v / 1000f:0.00} Mt" : $"{v:0.##} kt"),
            ("Best kill streak", s => s.bestKillStreak, v => $"{v:0}"),
            ("Best multi-kill", s => s.bestMultiKill, v => $"{v:0}x"),
        };

        public static float[] Snapshot(Stats s)
        {
            var a = new float[All.Length];
            for (int i = 0; i < All.Length; i++) a[i] = All[i].value(s);
            return a;
        }

        /// <summary>Records beaten since the snapshot. First-ever values (old 0) don't count.</summary>
        public static List<string> Beaten(Stats s, float[] before)
        {
            var l = new List<string>();
            if (before == null) return l;
            for (int i = 0; i < All.Length; i++)
            {
                float now = All[i].value(s);
                if (before[i] > 0f && now > before[i] * 1.001f) l.Add($"{All[i].label}: {All[i].fmt(now)}");
            }
            return l;
        }
    }
}
