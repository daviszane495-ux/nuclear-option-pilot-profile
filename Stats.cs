using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace PilotProfile
{
    /// <summary>Per-airframe career totals, keyed by the in-game display name.</summary>
    [Serializable]
    public class AircraftStats
    {
        public string name;
        public string jsonKey;
        public int sorties;
        public int kills;
        public int deaths;
        public float seconds;
        public float meters;
        public float topSpeed; // m/s
        // v1.3
        public int survived;
        public int masteryShown; // highest mastery level already announced
        public List<CountEntry> weaponKills = new List<CountEntry>(); // v1.4

        public static readonly int[] MasteryXp = { 100, 300, 600, 1000, 1500, 2200, 3000, 4000, 5500, 7500 };
        [JsonIgnore] public int Xp => kills * 10 + (int)(seconds / 60f) + survived * 15;
        [JsonIgnore] public int Mastery { get { int l = 0; while (l < MasteryXp.Length && Xp >= MasteryXp[l]) l++; return l; } }
    }

    /// <summary>What the player did while flying for one side. Side is "BDF" or "PALA".</summary>
    [Serializable]
    public class FactionStats
    {
        public string side;
        public int killsAircraft, killsVehicle, killsBuilding, killsShip;
        public int nukes, stealthKills, cleanSorties5, victories;
        public float flightSeconds;

        [JsonIgnore]
        public int TotalKills => killsAircraft + killsVehicle + killsBuilding + killsShip;
    }

    [Serializable]
    public class SortieRecord
    {
        public string aircraft;
        public string side;
        public int kills;
        public bool died;
        public float seconds;
        public string endedUtc;
        // v1.1 (zero on older records)
        public float meters, topSpeed;
        public bool damaged, nuked, enemyNuke;
        public int nukeKills;
        public bool freeFlight;  // combat isn't counted; doesn't touch streaks
        public string mission = "";
        public string result = "";
        public List<string> unlocked = new List<string>();
        public string deathCause = ""; // v1.3
        // v1.4: flight map (base64 int16: x,z pairs / type,x,z triples, 100 m units) and records beaten
        public string path = "", marks = "";
        public string map = ""; // MapCache key
        public List<string> records = new List<string>();
    }

    [Serializable]
    public class DayStat
    {
        public string date; // yyyy-MM-dd local
        public int kills, deaths, sorties;
        public float seconds, meters;
    }

    [Serializable]
    public class ChallengeState
    {
        public string id;        // template id
        public float target, baseline;
        public bool done;
    }

    [Serializable]
    public class HistoryEntry
    {
        public string utc;
        public string text;
    }

    [Serializable]
    public class KillRecord
    {
        public string utc, target, weapon, aircraft;
        public float km;
    }

    [Serializable]
    public class MissionBest
    {
        public string mission;
        public int plays, wins, bestKills;
        public int kills, deaths; // v1.4
        public string lastResult = "", lastUtc = "";
    }

    /// <summary>Per-weapon totals, keyed by the weapon's in-game name.</summary>
    [Serializable]
    public class WeaponStats
    {
        public string name;
        public string kind = "";   // gun, missile, bomb
        public int fired, hits, kills;
        public float longestKillKm;
    }

    [Serializable]
    public class UnlockState
    {
        public string id;
        public int tier;          // 1-based; titles are always 1
        public string unlockedUtc;
    }

    [Serializable]
    public class CountEntry
    {
        public string key;
        public int count;
    }

    /// <summary>Mission-file type ID (UnitDefinition.jsonKey) to in-game name, e.g. COIN to Cricket.</summary>
    [Serializable]
    public class NameEntry
    {
        public string jsonKey;
        public string displayName;
    }

    /// <summary>
    /// Career stats, saved with the game's bundled Newtonsoft.Json. Unity's JsonUtility
    /// silently drops lists of plugin-defined classes, so it can't be used here.
    /// Fields added in later versions default to 0/empty, so older files still load.
    /// </summary>
    [Serializable]
    public class Stats
    {
        public int version = 6;

        // Combat (kills credited to the local player's current aircraft)
        public int killsAircraft, killsVehicle, killsBuilding, killsShip, killsMissile;
        public int teamkills;
        public int killsTank, killsAirDefence, killsCarrier, killsHelicopter, killsBomber, killsStealth;
        public int cricketAirKills;
        public List<CountEntry> killsByUnit = new List<CountEntry>();

        // Losses
        public int deaths, deathsShotDown, deathsOther, ejections;

        // Nuclear
        public int nukes;
        public float nukeKilotonsTotal, nukeKilotonsMax;

        // Flight
        public int sorties;
        public float flightSeconds, metersFlown;
        public float topSpeed; // m/s
        public string topSpeedAircraft = "";

        // v1.1
        public int killsNight, carrierLandings, firstStrikes, nukeKills, mutuallyAssured, untouchableKills;
        public float nightSeconds, lowSeconds, maxAltitude; // seconds, seconds below 30 m AGL, metres
        public float longestKillKm;
        public List<WeaponStats> weapons = new List<WeaponStats>();

        // v1.2: secrets, history, kill feed, mission bests
        public int secretDeadMan, secretSplash, secretLowKill, secretSpeedKill, secretOwnGoal, secretNightDeck;
        public List<HistoryEntry> history = new List<HistoryEntry>();
        public List<KillRecord> killFeed = new List<KillRecord>();
        public List<MissionBest> missions = new List<MissionBest>();

        // v1.2: profile customisation ("" / empty = automatic)
        public string motto = "";
        public string callsign = "";      // v1.5
        public string lastRecapWeek = ""; // v1.5
        public string banner = "auto";
        public List<string> showcase = new List<string>();
        public List<string> displayedRibbons = new List<string>();
        public List<string> displayedMedals = new List<string>();

        // v1.3: deeper stats, weekly challenges
        public List<CountEntry> deathsByCause = new List<CountEntry>();
        public int killStreak, bestKillStreak, bestMultiKill, sortiesSurvived;
        public List<DayStat> days = new List<DayStat>();
        public string challengeWeek = "";
        public List<ChallengeState> challenges = new List<ChallengeState>();
        public int challengesDone, cleanWeeks;

        // v1.4: rivals, daily challenge
        public List<CountEntry> deathsByKiller = new List<CountEntry>();
        public int revengeKills;
        public string dailyDate = "", lastDailyDone = "";
        public ChallengeState daily;
        public int dailyDone, dailyStreak, bestDailyStreak;
        public int longKills, multiKills, bigSorties, cleanReturns; // challenge counters

        // v1.4: timeline, monthly events, prestige
        public List<string> milestones = new List<string>();
        public bool milestonesSeeded;
        public string eventMonth = "";
        public List<ChallengeState> eventChallenges = new List<ChallengeState>();
        public List<string> eventBadges = new List<string>(); // "yyyy-MM|Theme"
        public int prestige, prestigeBase;
        public List<MapEntry> maps = new List<MapEntry>(); // known maps: size for the flight map background
        public float supersonicSeconds;

        /// <summary>The enemy type that has killed you most (at least 2 times), or "".</summary>
        [JsonIgnore]
        public string Nemesis
        {
            get
            {
                CountEntry best = null;
                foreach (var e in deathsByKiller) if (e.count >= 2 && (best == null || e.count > best.count)) best = e;
                return best?.key ?? "";
            }
        }

        public DayStat Today()
        {
            var d = DateTime.Now.ToString("yyyy-MM-dd");
            var t = days.Count > 0 ? days[days.Count - 1] : null;
            if (t == null || t.date != d)
            {
                days.Add(t = new DayStat { date = d });
                if (days.Count > 120) days.RemoveAt(0);
            }
            return t;
        }

        // Sorties
        public int bestSortieKills;
        public int survivalStreak, bestSurvivalStreak;
        public SortieRecord currentSortie;
        public List<SortieRecord> recentSorties = new List<SortieRecord>();

        public List<AircraftStats> aircraft = new List<AircraftStats>();
        public List<FactionStats> factions = new List<FactionStats>();
        public List<NameEntry> unitNames = new List<NameEntry>();

        // Unlocks
        public string equippedTitle = "recruit";
        public List<UnlockState> unlocks = new List<UnlockState>();

        [JsonIgnore]
        public int TotalKills => killsAircraft + killsVehicle + killsBuilding + killsShip;

        public AircraftStats Aircraft(string name)
        {
            var a = aircraft.Find(x => x.name == name);
            if (a == null)
            {
                a = new AircraftStats { name = name };
                aircraft.Add(a);
            }
            return a;
        }

        public FactionStats Faction(string side)
        {
            var f = factions.Find(x => x.side == side);
            if (f == null)
            {
                f = new FactionStats { side = side };
                factions.Add(f);
            }
            return f;
        }

        /// <summary>Read-only lookup: returns an empty record instead of adding one.</summary>
        public FactionStats Peek(string side) => factions.Find(x => x.side == side) ?? new FactionStats { side = side };

        public WeaponStats Weapon(string name, string kind)
        {
            var w = weapons.Find(x => x.name == name);
            if (w == null)
            {
                w = new WeaponStats { name = name, kind = kind };
                weapons.Add(w);
            }
            return w;
        }

        public MissionBest Mission(string name)
        {
            var m = missions.Find(x => x.mission == name);
            if (m == null)
            {
                m = new MissionBest { mission = name };
                missions.Add(m);
            }
            return m;
        }

        public void AddHistory(string text, string utc = null)
        {
            history.Add(new HistoryEntry { utc = utc ?? DateTime.UtcNow.ToString("o"), text = text });
            if (history.Count > 300) history.RemoveAt(0);
        }

        public void AddKill(KillRecord k)
        {
            killFeed.Add(k);
            if (killFeed.Count > 20) killFeed.RemoveAt(0);
        }

        public int UnlockedTier(string id) => unlocks.Find(x => x.id == id)?.tier ?? 0;

        public void Count(List<CountEntry> list, string key)
        {
            var e = list.Find(x => x.key == key);
            if (e == null) list.Add(new CountEntry { key = key, count = 1 });
            else e.count++;
        }

        public void RecordName(string jsonKey, string displayName)
        {
            if (string.IsNullOrEmpty(jsonKey) || unitNames.Exists(x => x.jsonKey == jsonKey)) return;
            unitNames.Add(new NameEntry { jsonKey = jsonKey, displayName = displayName });
        }

        /// <summary>Close the running sortie: streaks, best-of records, recent-sorties strip.</summary>
        /// <summary>Close the running sortie. Returns it (for the after-action report), or null.</summary>
        public SortieRecord EndSortie()
        {
            var s = currentSortie;
            if (s == null) return null;
            currentSortie = null;
            s.endedUtc = DateTime.UtcNow.ToString("o");
            recentSorties.Add(s);
            if (recentSorties.Count > 50) recentSorties.RemoveAt(0);
            // Only the newest 10 sorties keep a flight map (size).
            for (int i = 0, kept = 0; i < recentSorties.Count; i++)
            {
                var r = recentSorties[recentSorties.Count - 1 - i];
                if (string.IsNullOrEmpty(r.path)) continue;
                if (++kept > 10) { r.path = ""; r.marks = ""; }
            }
            Today().sorties++;
            if (s.freeFlight) return s;
            if (s.kills > bestSortieKills) bestSortieKills = s.kills;
            if (s.died) survivalStreak = 0;
            else
            {
                survivalStreak++;
                sortiesSurvived++;
                Aircraft(s.aircraft ?? "Unknown").survived++;
                if (survivalStreak > bestSurvivalStreak) bestSurvivalStreak = survivalStreak;
                if (s.kills >= 5 && !string.IsNullOrEmpty(s.side)) Faction(s.side).cleanSorties5++;
            }
            if (!s.damaged) untouchableKills += s.kills;
            if (s.kills >= 3) bigSorties++;
            if (!s.died && !s.damaged && s.seconds > 60f) cleanReturns++;
            return s;
        }

        // --- persistence -------------------------------------------------------

        /// <summary>True when the file holds real JSON (a crash can leave it empty or full of zero bytes).</summary>
        static bool LooksValid(string path)
        {
            try
            {
                var t = File.ReadAllText(path).Trim('\0', ' ', '\r', '\n', '\t', '﻿');
                return t.StartsWith("{") && t.EndsWith("}");
            }
            catch { return false; }
        }

        public static Stats Load(string path, Action<string> warn)
        {
            if (!File.Exists(path)) return new Stats();
            if (!LooksValid(path))
            {
                // Keep the broken file, then fall back to the newest good daily backup.
                var bad = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(path, bad, true);
                var dir = Path.Combine(Path.GetDirectoryName(path), "backups");
                var files = Directory.Exists(dir) ? Directory.GetFiles(dir, "stats-*.json") : new string[0];
                Array.Sort(files);
                for (int i = files.Length - 1; i >= 0; i--)
                {
                    if (!LooksValid(files[i])) continue;
                    warn($"stats.json was damaged (kept as {bad}); restored from {files[i]}");
                    File.Copy(files[i], path, true);
                    return Load(path, warn);
                }
                warn($"stats.json was damaged (kept as {bad}) and no good backup was found; starting fresh");
                return new Stats();
            }
            try
            {
                var s = JsonConvert.DeserializeObject<Stats>(File.ReadAllText(path)) ?? throw new Exception("empty stats file");
                s.killsByUnit ??= new List<CountEntry>();
                s.aircraft ??= new List<AircraftStats>();
                s.factions ??= new List<FactionStats>();
                s.unitNames ??= new List<NameEntry>();
                s.recentSorties ??= new List<SortieRecord>();
                s.unlocks ??= new List<UnlockState>();
                s.weapons ??= new List<WeaponStats>();
                s.history ??= new List<HistoryEntry>();
                s.killFeed ??= new List<KillRecord>();
                s.missions ??= new List<MissionBest>();
                s.showcase ??= new List<string>();
                s.displayedRibbons ??= new List<string>();
                s.displayedMedals ??= new List<string>();
                s.motto ??= ""; s.callsign ??= ""; s.lastRecapWeek ??= "";
                s.deathsByCause ??= new List<CountEntry>();
                // 1.5.1 renamed "Crash / other": merge old counts so "How you died" keeps one row.
                var oldCrash = s.deathsByCause.Find(e => e.key == "Crash / other");
                if (oldCrash != null)
                {
                    var newCrash = s.deathsByCause.Find(e => e.key == "Crash or other");
                    if (newCrash != null) { newCrash.count += oldCrash.count; s.deathsByCause.Remove(oldCrash); }
                    else oldCrash.key = "Crash or other";
                }
                s.days ??= new List<DayStat>();
                s.challenges ??= new List<ChallengeState>();
                s.challengeWeek ??= "";
                s.deathsByKiller ??= new List<CountEntry>();
                s.milestones ??= new List<string>();
                s.maps ??= new List<MapEntry>();
                foreach (var r in s.recentSorties) r.map ??= "";
                s.eventChallenges ??= new List<ChallengeState>();
                s.eventBadges ??= new List<string>();
                s.eventMonth ??= "";
                foreach (var a in s.aircraft) a.weaponKills ??= new List<CountEntry>();
                foreach (var r in s.recentSorties) { r.path ??= ""; r.marks ??= ""; r.records ??= new List<string>(); }
                if (s.currentSortie != null) { s.currentSortie.path ??= ""; s.currentSortie.marks ??= ""; s.currentSortie.records ??= new List<string>(); }
                while (s.recentSorties.Count > 50) s.recentSorties.RemoveAt(0);
                s.dailyDate ??= ""; s.lastDailyDone ??= "";
                foreach (var r in s.recentSorties) r.deathCause ??= "";
                if (string.IsNullOrEmpty(s.banner)) s.banner = "auto";
                foreach (var r in s.recentSorties) r.unlocked ??= new List<string>();
                if (s.currentSortie != null) s.currentSortie.unlocked ??= new List<string>();
                if (string.IsNullOrEmpty(s.equippedTitle)) s.equippedTitle = "recruit";
                if (s.version < 5) foreach (var a in s.aircraft) a.masteryShown = a.Mastery; // no toast flood on upgrade
                s.version = 6; // older versions: new fields default to zero/empty; history is seeded by Unlocks
                return s;
            }
            catch (Exception e)
            {
                // Keep the unreadable file for recovery instead of overwriting it.
                var backup = path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(path, backup, true);
                warn($"stats.json unreadable ({e.Message}); backed up to {backup}, starting fresh");
                return new Stats();
            }
        }

        /// <summary>Keep a daily copy of the stats file (last 7 days) before overwriting it.</summary>
        public static void Backup(string path)
        {
            if (!File.Exists(path)) return;
            var dir = Path.Combine(Path.GetDirectoryName(path), "backups");
            Directory.CreateDirectory(dir);
            var today = Path.Combine(dir, $"stats-{DateTime.Now:yyyy-MM-dd}.json");
            // Never back up a damaged file: it would replace a good copy of today.
            if (!File.Exists(today) && LooksValid(path)) File.Copy(path, today);
            var old = Directory.GetFiles(dir, "stats-*.json");
            Array.Sort(old);
            for (int i = 0; i < old.Length - 7; i++) File.Delete(old[i]);
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            Backup(path);
            var tmp = path + ".tmp";
            var bytes = new System.Text.UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(this, Formatting.Indented));
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true); // force it onto the disk, so a power cut can't leave a file of zero bytes
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path); // write-then-swap so a crash mid-save can't truncate the file
        }
    }
}
