using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace PilotProfile
{
    /// <summary>
    /// Career stats for Nuclear Option. Read-only: it observes game events, changes no
    /// gameplay and sends nothing over the network. Only the local player's own aircraft
    /// is counted.
    /// </summary>
    [BepInPlugin(Guid, "Pilot Profile", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.nomgen.pilotprofile";
        public const string Version = "1.5.2";
        private const float MaxPlausibleSpeed = 1500f; // m/s; ignore teleports/physics spikes
        private const float MetresPerSecondAtMach1 = 340.3f;

        internal static Plugin Instance;
        internal Stats Stats;

        private string _path;
        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private ConfigEntry<float> _nukeThresholdKt;
        internal ConfigEntry<string> RankStyle, CustomRanks, CardStyle;
        internal ConfigEntry<bool> ShowToasts, ShowReport, CountFreeFlight, RecordPopups, MultiKillPopups, FlightMap, ToastsAtBottom;
        internal ConfigEntry<float> NightStart, NightEnd;

        // The local aircraft is cached so a kill message that arrives after it was
        // destroyed (our own death) can still be matched.
        private bool _haveLocal;
        private PersistentID _localId;
        private string _localName = "Unknown";
        private string _localKey = "";
        private string _side = "";

        private bool _show;
        private Rect _window = new Rect(40, 40, 380, 560);
        private Vector2 _scroll;
        private float _saveTimer, _evalTimer, _menuTimer;

        private readonly Queue<string> _toasts = new Queue<string>();
        private string _toast;
        private float _toastUntil;

        internal string StatsPath => _path;

        /// <summary>Reload stats.json from disk (after a restore or import).</summary>
        internal void ReloadStats()
        {
            Stats = Stats.Load(_path, Logger.LogWarning);
            Session = new SessionStart(Stats);
            Stats.EndSortie();
            Unlocks.Evaluate(Stats);
            SaveNow();
        }

        internal static void Log(string msg) => Instance?.Logger.LogInfo(msg);

        private void Awake()
        {
            Instance = this;
            _toggleKey = Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.F8),
                "Show/hide the quick Pilot Profile window.");
            _nukeThresholdKt = Config.Bind("General", "NukeThresholdKilotons", 0.1f,
                "Explosions at or above this yield (kilotons) count as nuclear.");

            ShowToasts = Config.Bind("General", "UnlockToasts", true, "Show a pop-up when you earn a title, ribbon or tier.");
            CountFreeFlight = Config.Bind("General", "CountFreeFlightCombat", false,
                "Count combat (kills, deaths, nukes, weapons, wins) in Free Flight. Flight stats always count.");
            ShowReport = Config.Bind("General", "AfterActionReport", true, "Show a sortie summary when a sortie ends.");
            RecordPopups = Config.Bind("General", "RecordPopups", true, "Pop-up at the end of a sortie when you beat a personal record.");
            MultiKillPopups = Config.Bind("General", "MultiKillPopups", true, "Pop-up for double, triple and bigger multi-kills.");
            FlightMap = Config.Bind("General", "FlightMap", true, "Record your flight path for the map in PROFILE > LOG (last 10 sorties are kept).");
            ToastsAtBottom = Config.Bind("General", "PopupsAtBottom", false, "Show pop-ups near the bottom of the screen instead of the top.");
            CardStyle = Config.Bind("General", "CardStyle", "Full",
                new ConfigDescription("Stat card layout: Full, Compact or Aircraft.", new AcceptableValueList<string>("Full", "Compact", "Aircraft")));
            RankStyle = Config.Bind("General", "RankStyle", "RAF",
                new ConfigDescription("Rank names: RAF (Royal Air Force), RN (Royal Navy) or Custom (CustomRanks below). Your progress is the same in all of them.",
                    new AcceptableValueList<string>(Unlocks.RankStyles)));
            CustomRanks = Config.Bind("General", "CustomRanks",
                Unlocks.DefaultCustomRanks,
                "Your own rank names (2 to 20), lowest first, separated by commas. Used when RankStyle = Custom. " +
                "Easiest to edit in game: PROFILE > CUSTOMISE > Settings. " +
                "Empty or missing names use the RAF name for that step.");
            NightStart = Config.Bind("Night", "NightStartsHour", 19.5f, "Mission time of day (hours) after which it counts as night.");
            NightEnd = Config.Bind("Night", "NightEndsHour", 6f, "Mission time of day (hours) before which it counts as night.");

            _path = Path.Combine(Paths.ConfigPath, "PilotProfile", "stats.json");
            Stats = Stats.Load(_path, Logger.LogWarning);
            Session = new SessionStart(Stats);
            // A sortie left open by a crash or quit is closed now, so it isn't lost.
            Stats.EndSortie();
            // Credit past totals silently: no toast flood on first load of v0.2.
            Unlocks.Evaluate(Stats);
            SaveNow();

            var harmony = new Harmony(Guid);
            // The numeric suffix is generated per game build, so match on the prefix.
            var kill = AccessTools.GetDeclaredMethods(typeof(MessageManager))
                .FirstOrDefault(m => m.Name.StartsWith("UserCode_RpcKillMessage_"));
            Patch(harmony, kill, nameof(Hooks.KillMessage), "kill messages");
            Patch(harmony, AccessTools.Method(typeof(Shockwave), "SetOwner"),
                nameof(Hooks.ShockwaveOwner), "explosions");
            Patch(harmony, AccessTools.Method(typeof(Unit), nameof(Unit.RecordDamage)), nameof(Hooks.RecordDamage), "damage");
            Patch(harmony, AccessTools.Method(typeof(Unit), nameof(Unit.RegisterHit)), nameof(Hooks.RegisterHit), "gun hits");
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(Spawner)).Where(m => m.Name == nameof(Spawner.SpawnMissile)))
                Patch(harmony, m, nameof(Hooks.MissileSpawned), "missile launches");
            var finish = AccessTools.Method(typeof(GameManager), nameof(GameManager.FinishGame));
            if (finish != null) harmony.Patch(finish, prefix: new HarmonyMethod(typeof(Hooks), nameof(Hooks.FinishGame)));
            else Logger.LogError("Hook for mission results not found; victories stay at 0.");

            Logger.LogInfo($"Pilot Profile loaded; stats at {_path}");
        }

        private void Patch(Harmony harmony, System.Reflection.MethodInfo target, string hook, string what)
        {
            if (target == null)
            {
                Logger.LogError($"Hook for {what} not found; that stat will stay at 0. Game updated?");
                return;
            }
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Hooks), hook));
        }

        private void Update()
        {
            if (_toggleKey.Value.IsDown()) _show = !_show;

            TrackMatch();
            bool flying = GameManager.GetLocalAircraft(out var aircraft) && aircraft != null && !aircraft.disabled;
            if (flying)
            {
                _offTimer = 0f;
                if (!_haveLocal || !aircraft.persistentID.Equals(_localId)) BeginSortie(aircraft);
                SampleFlight(aircraft, Time.deltaTime);
            }
            else
            {
                // Dead, ejected or back in the menu: close the sortie after a short grace
                // period so late kill messages (our own death) still count.
                if (Stats.currentSortie != null)
                {
                    _downed = true;
                    _offTimer += Time.unscaledDeltaTime;
                    if (_offTimer > 4f) CloseSortie();
                }
                _menuTimer += Time.unscaledDeltaTime;
                if (_menuTimer >= 1f)
                {
                    _menuTimer = 0f;
                    try { ProfileMenu.TryInstall(); }
                    catch (Exception e) { Logger.LogWarning($"Menu button: {e.Message}"); _menuTimer = -30f; }
                }
            }

            if (_multi >= 2 && Time.time - _lastKill >= 8f)
            {
                if (MultiKillPopups.Value) ShowMessage(_multi switch { 2 => "Double kill", 3 => "Triple kill", 4 => "Quad kill", _ => $"Multi-kill: {_multi} kills" });
                _multi = 0;
            }
            _evalTimer += Time.unscaledDeltaTime;
            if (_evalTimer >= 3f) Evaluate();

            _saveTimer += Time.unscaledDeltaTime;
            if (_saveTimer >= 60f) SaveNow();
        }

        private void BeginSortie(Aircraft aircraft)
        {
            CloseSortie(); // previous aircraft (respawn) closes its sortie
            try { WeeklyRecap.MaybeShow(Stats); } catch (Exception e) { Logger.LogWarning($"Weekly recap: {e.Message}"); }
            _haveLocal = true;
            _localId = aircraft.persistentID;
            _wasLanded = true;
            _airborne = 0f; _airborneMaxAgl = 0f;
            _revengeToasted = false;
            _recSnap = Records.Snapshot(Stats);
            _trail.Clear(); _marks.Clear(); _pathTimer = 99f; _pathInterval = 5f;
            _mapKey = null;
            try { if (FlightMap.Value) _mapKey = MapCache.Current(Stats)?.key; }
            catch (Exception e) { Logger.LogWarning($"Map picture: {e.Message}"); } _lastDamageMark = -999f;
            _downed = false;
            var def = aircraft.definition;
            // Modded aircraft may lack a display name; fall back to the type key, then the object name.
            _localName = def != null && !string.IsNullOrEmpty(def.unitName) ? def.unitName
                : def != null && !string.IsNullOrEmpty(def.jsonKey) ? def.jsonKey
                : !string.IsNullOrEmpty(aircraft.name) ? aircraft.name.Replace("(Clone)", "").Trim() : "Unknown";
            _localKey = def?.jsonKey ?? "";
            _side = CurrentSide();
            if (def != null) Stats.RecordName(def.jsonKey, def.unitName);
            Stats.sorties++;
            var a = Stats.Aircraft(_localName);
            a.sorties++;
            a.jsonKey = _localKey;
            Stats.currentSortie = new SortieRecord { aircraft = _localName, side = _side, mission = _matchMission ?? "", freeFlight = InFreeFlight };
            _matchSorties++;
            aircraft.onEject += () => { Stats.ejections++; SaveNow(); };
            SaveNow();
        }

        private static string CurrentSide()
        {
            try
            {
                if (GameManager.GetLocalHQ(out var hq) && hq != null && hq.faction != null)
                {
                    var n = hq.faction.factionName ?? "";
                    if (n.IndexOf("Boscali", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("BDF", StringComparison.OrdinalIgnoreCase) >= 0) return "BDF";
                    if (n.IndexOf("Primeva", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("PALA", StringComparison.OrdinalIgnoreCase) >= 0) return "PALA";
                }
            }
            catch { /* HQ not ready */ }
            return "";
        }

        private FactionStats SideStats()
        {
            if (_side == "") _side = CurrentSide(); // HQ may not be assigned at spawn
            if (_side == "") return null;
            if (Stats.currentSortie != null) Stats.currentSortie.side = _side;
            return Stats.Faction(_side);
        }

        private void SampleFlight(Aircraft aircraft, float dt)
        {
            float speed = aircraft.rb != null ? aircraft.rb.velocity.magnitude : aircraft.speed;
            if (speed > MaxPlausibleSpeed || dt <= 0f) return;

            var a = Stats.Aircraft(_localName);
            if (!aircraft.IsLanded())
            {
                Stats.flightSeconds += dt;
                Stats.metersFlown += speed * dt;
                var day = Stats.Today();
                day.seconds += dt;
                day.meters += speed * dt;
                a.seconds += dt;
                a.meters += speed * dt;
                if (Stats.currentSortie != null) Stats.currentSortie.seconds += dt;
                var f = SideStats();
                if (f != null) f.flightSeconds += dt;
            }
            var cs = Stats.currentSortie;
            if (cs != null && speed > cs.topSpeed) cs.topSpeed = speed;
            bool landed = aircraft.IsLanded();
            if (!landed)
            {
                _airborne += dt;
                if (aircraft.radarAlt > _airborneMaxAgl) _airborneMaxAgl = aircraft.radarAlt;
                if (cs != null) cs.meters += speed * dt;
                if (IsNight()) Stats.nightSeconds += dt;
                if (aircraft.radarAlt < 30f && speed > 40f) Stats.lowSeconds += dt;
                float alt = aircraft.transform.position.GlobalY();
                if (alt > Stats.maxAltitude && alt < 60000f) Stats.maxAltitude = alt;
            }
            else if (!_wasLanded && _airborne >= 20f && _airborneMaxAgl >= 60f && OnShip(aircraft))
            {
                // A real trap needs a real flight first: spawning on deck, a taxi bump or a
                // landing-gear bounce flips IsLanded briefly without any flying.
                Stats.carrierLandings++;
                if (IsNight()) Stats.secretNightDeck++;
                Toast("Carrier landing");
            }
            if (landed) { _airborne = 0f; _airborneMaxAgl = 0f; }
            _pathTimer += dt;
            if (FlightMap.Value && _pathTimer >= _pathInterval)
            {
                if (_trail.Count >= 1200)
                {
                    // Full: keep every other point and sample half as often (long sorties stay small).
                    var thin = new List<short>(600);
                    for (int i = 0; i + 1 < _trail.Count; i += 4) { thin.Add(_trail[i]); thin.Add(_trail[i + 1]); }
                    _trail.Clear(); _trail.AddRange(thin);
                    _pathInterval *= 2f;
                }
                _pathTimer = 0f;
                var gp = aircraft.transform.position;
                short x = Unit100(gp.GlobalX()), z = Unit100(gp.GlobalZ());
                int n = _trail.Count;
                if (n < 2 || Math.Abs(_trail[n - 2] - x) + Math.Abs(_trail[n - 1] - z) >= 2) { _trail.Add(x); _trail.Add(z); }
            }
            _wasLanded = landed;
            _lastPos = aircraft.transform.position;
            _lastSpeed = speed;
            _lastAgl = aircraft.radarAlt;
            if (speed > a.topSpeed) a.topSpeed = speed;
            if (!landed && speed / MetresPerSecondAtMach1 >= 1.2f) Stats.supersonicSeconds += dt;
            if (speed > Stats.topSpeed)
            {
                Stats.topSpeed = speed;
                Stats.topSpeedAircraft = _localName;
            }
        }

        // --- events from Harmony hooks -------------------------------------------

        internal void OnKillMessage(PersistentID killer, PersistentID killed, KillType type)
        {
            if (!_haveLocal || InFreeFlight) return;

            if (killed.Equals(_localId))
            {
                Stats.deaths++;
                Stats.Aircraft(_localName).deaths++;
                if (Stats.currentSortie != null) Stats.currentSortie.died = true;
                bool byEnemy = !killer.Equals(killed) && UnitRegistry.TryGetPersistentUnit(killer, out _);
                if (byEnemy) Stats.deathsShotDown++; else Stats.deathsOther++;
                bool ownNuke = Time.time - _lastOurNuke < 15f;
                if (ownNuke) Stats.secretOwnGoal++;
                string cause = ownNuke ? "Own nuke" : DeathCause(killer, killed);
                Stats.Count(Stats.deathsByCause, cause);
                if (!killer.Equals(killed) && UnitRegistry.TryGetPersistentUnit(killer, out var kpu) && kpu?.definition != null
                    && !string.IsNullOrEmpty(kpu.definition.unitName))
                    Stats.Count(Stats.deathsByKiller, kpu.definition.unitName);
                if (Stats.currentSortie != null) Stats.currentSortie.deathCause = cause;
                Stats.Today().deaths++;
                Mark(2);
                if (!string.IsNullOrEmpty(_matchMission) && !InFreeFlight) Stats.Mission(_matchMission).deaths++;
                Stats.killStreak = 0;
                _lastKill = -999f; // dying ends the chain: Update announces it now
                SaveNow();
                return;
            }
            if (!killer.Equals(_localId)) return;

            UnitRegistry.TryGetPersistentUnit(killed, out var victim);
            if (victim != null && GameManager.GetLocalHQ(out var ourHq) && victim.GetHQ() == ourHq)
            {
                Stats.teamkills++; // tracked separately, never counted as a kill
                return;
            }

            var f = SideStats();
            switch (type)
            {
                case KillType.Aircraft: Stats.killsAircraft++; if (f != null) f.killsAircraft++; break;
                case KillType.Vehicle: Stats.killsVehicle++; if (f != null) f.killsVehicle++; break;
                case KillType.Building: Stats.killsBuilding++; if (f != null) f.killsBuilding++; break;
                case KillType.Ship: Stats.killsShip++; if (f != null) f.killsShip++; break;
                case KillType.Missile: Stats.killsMissile++; CreditWeapon(killed, victim); return; // intercepts: not a unit kill
            }
            Stats.Aircraft(_localName).kills++;
            if (Stats.currentSortie != null) Stats.currentSortie.kills++;
            Stats.Today().kills++;
            Mark(1);
            if (!string.IsNullOrEmpty(_matchMission)) Stats.Mission(_matchMission).kills++;
            if (++Stats.killStreak > Stats.bestKillStreak) Stats.bestKillStreak = Stats.killStreak;
            _multi = Time.time - _lastKill < 8f ? _multi + 1 : 1;
            _lastKill = Time.time;
            if (_multi > Stats.bestMultiKill) Stats.bestMultiKill = _multi;
            if (_multi == 2) Stats.multiKills++;
            // The multi-kill toast waits for the chain to end (see Update), so a 7x shows once.
            var (wName, km) = CreditWeapon(killed, victim);
            if (km >= 20f) Stats.longKills++;
            Stats.Count(Stats.Aircraft(_localName).weaponKills, wName);
            if (IsNight()) Stats.killsNight++;
            if (_downed) Stats.secretDeadMan++;
            else
            {
                if (_lastAgl < 15f && _lastSpeed > 30f) Stats.secretLowKill++;
                if (_lastSpeed / MetresPerSecondAtMach1 >= 2f) Stats.secretSpeedKill++;
            }
            if (type == KillType.Aircraft)
            {
                if (Time.time - _lastAirKill < 10f) Stats.secretSplash++;
                _lastAirKill = Time.time;
            }
            Stats.AddKill(new KillRecord { utc = DateTime.UtcNow.ToString("o"), target = victim?.definition?.unitName ?? type.ToString(),
                weapon = wName, aircraft = _localName, km = km });
            if (Time.time - _lastOurNuke < 10f)
            {
                Stats.nukeKills++;
                if (Stats.currentSortie != null) Stats.currentSortie.nukeKills++;
            }
            if (type == KillType.Aircraft && _localKey == "COIN") Stats.cricketAirKills++;

            var def = victim?.definition;
            if (def != null)
            {
                Stats.RecordName(def.jsonKey, def.unitName);
                if (def.unitName == Stats.Nemesis && def.unitName != "")
                {
                    Stats.revengeKills++;
                    if (!_revengeToasted) Toast($"Revenge!\nYou got your nemesis: {def.unitName}");
                    _revengeToasted = true;
                }
                Stats.Count(Stats.killsByUnit, def.unitName);
                Classify(victim, def, type, f);
            }
            Evaluate();
        }

        /// <summary>What killed us, from the killer unit's class. No killer (or ourselves) = crash.</summary>
        private static string DeathCause(PersistentID killer, PersistentID killed)
        {
            if (killer.Equals(killed) || !UnitRegistry.TryGetPersistentUnit(killer, out var pu) || pu == null) return "Crash or other";
            try
            {
                var u = pu.unit;
                if (u is Aircraft) return "Enemy aircraft";
                if (u is Ship) return "Ship";
                var def = pu.definition;
                string key = def?.jsonKey ?? "", name = def?.unitName ?? "";
                bool Has(string x) => key.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0;
                if (Has("SAM") || Has("SPAAG") || Has("_AA") || Has("AAA")) return "Air defence";
            }
            catch { /* unit gone */ }
            return "Ground fire";
        }

        private void Classify(PersistentUnit victim, UnitDefinition def, KillType type, FactionStats f)
        {
            string key = def.jsonKey ?? "", name = def.unitName ?? "";
            bool Has(string s) => key.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0
                                  || name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;

            if (key.IndexOf("MBT", StringComparison.OrdinalIgnoreCase) >= 0) Stats.killsTank++;
            if (Has("SAM") || Has("SPAAG") || key.IndexOf("_AA", StringComparison.OrdinalIgnoreCase) >= 0) Stats.killsAirDefence++;
            if (Has("Carrier")) Stats.killsCarrier++;
            if (type != KillType.Aircraft) return;

            bool stealth = Has("Darkreach") || Has("Alkyon");
            if (stealth)
            {
                Stats.killsStealth++;
                if (f != null) f.stealthKills++;
            }
            if (stealth || Has("Bomber")) Stats.killsBomber++;
            try
            {
                if (victim.unit != null && victim.unit.GetComponentInChildren<RotorShaft>(true) != null) Stats.killsHelicopter++;
            }
            catch { /* unit already destroyed */ }
        }

        internal void OnExplosion(PersistentID owner, float yieldKt)
        {
            if (yieldKt < _nukeThresholdKt.Value || InFreeFlight) return;
            bool ours = _haveLocal && owner.Equals(_localId);
            if (!ours)
            {
                // An enemy nuke counts toward Mutually Assured; allied or unknown owners don't.
                if (UnitRegistry.TryGetPersistentUnit(owner, out var pu) && pu != null && GameManager.GetLocalHQ(out var hq) && pu.GetHQ() != null && pu.GetHQ() != hq)
                {
                    _enemyNukeThisMatch = true;
                    if (Stats.currentSortie != null) Stats.currentSortie.enemyNuke = true;
                    CheckMutual();
                }
                _nukeSeenThisMatch = true;
                return;
            }
            if (!_nukeSeenThisMatch) Stats.firstStrikes++;
            _nukeSeenThisMatch = true;
            _ourNukeThisMatch = true;
            _lastOurNuke = Time.time;
            if (Stats.currentSortie != null) Stats.currentSortie.nuked = true;
            CheckMutual();
            Stats.nukes++;
            Stats.nukeKilotonsTotal += yieldKt;
            if (yieldKt > Stats.nukeKilotonsMax) Stats.nukeKilotonsMax = yieldKt;
            var f = SideStats();
            if (f != null) f.nukes++;
            Evaluate();
            SaveNow();
        }

        private void Evaluate()
        {
            _evalTimer = 0f;
            try
            {
                foreach (var t in Unlocks.Evaluate(Stats))
                {
                    Toast(t);
                    Stats.currentSortie?.unlocked.Add(t);
                    Logger.LogInfo(t);
                }
            }
            catch (Exception e) { Logger.LogWarning($"Unlock check: {e.Message}"); }
        }

        // --- v1.1 tracking ---------------------------------------------------------

        private float _offTimer, _lastSpeed, _lastAgl = 999f, _lastAirKill = -999f;
        private bool _downed;
        private int _multi;
        private bool _revengeToasted;
        private float[] _recSnap;
        private readonly List<short> _trail = new List<short>(), _marks = new List<short>();
        private string _mapKey;
        private float _pathTimer, _pathInterval = 5f, _lastDamageMark = -999f;
        internal SessionStart Session;

        static short Unit100(float metres) => (short)Mathf.Clamp(Mathf.RoundToInt(metres / 100f), short.MinValue, short.MaxValue);

        /// <summary>Flight map marker at the current position: 1 kill, 2 death, 3 damage taken.</summary>
        private void Mark(short type)
        {
            if (!FlightMap.Value || _marks.Count > 300) return;
            _marks.Add(type); _marks.Add(Unit100(_lastPos.GlobalX())); _marks.Add(Unit100(_lastPos.GlobalZ()));
        }
        private float _lastKill = -999f;
        private bool _wasLanded;
        private float _airborne, _airborneMaxAgl; // since last touchdown
        private Vector3 _lastPos;
        private string _matchMission;
        private bool _wasOngoing, _nukeSeenThisMatch, _ourNukeThisMatch, _enemyNukeThisMatch, _mutualCounted;
        private int _matchSorties;
        private float _lastOurNuke = -999f;
        private readonly List<(Missile m, string name, string kind)> _liveMissiles = new List<(Missile, string, string)>();
        private readonly HashSet<Missile> _scored = new HashSet<Missile>();
        private readonly Dictionary<PersistentID, (string name, string kind, float t)> _lastWeapon = new Dictionary<PersistentID, (string, string, float)>();
        private SortieRecord _report;
        private Rect _reportRect;

        private bool InFreeFlight => !CountFreeFlight.Value && _matchMission != null
            && _matchMission.StartsWith("Free Flight", StringComparison.OrdinalIgnoreCase);

        private void TrackMatch()
        {
            string name = null;
            try { name = MissionManager.CurrentMission?.Name; } catch { /* no mission */ }
            bool ongoing = GameManager.gameResolution == GameResolution.Ongoing;
            if (name != _matchMission || (ongoing && !_wasOngoing))
            {
                _matchMission = name;
                _nukeSeenThisMatch = _ourNukeThisMatch = _enemyNukeThisMatch = _mutualCounted = false;
                _matchSorties = 0;
                _liveMissiles.Clear();
                _scored.Clear();
                _lastWeapon.Clear();
            }
            _wasOngoing = ongoing;
            _liveMissiles.RemoveAll(x => x.m == null);
        }

        private void CloseSortie()
        {
            _offTimer = 0f;
            var cs = Stats.currentSortie;
            if (cs != null)
            {
                if (FlightMap.Value && _trail.Count >= 4) { cs.path = Pack.Encode(_trail); cs.marks = Pack.Encode(_marks); cs.map = _mapKey ?? ""; }
                _trail.Clear(); _marks.Clear();
            }
            var s = Stats.EndSortie();
            if (s != null && !s.freeFlight)
            {
                s.records = Records.Beaten(Stats, _recSnap);
                if (s.records.Count > 0 && RecordPopups.Value)
                    ShowMessage((s.records.Count == 1 ? "New personal record\n" : "New personal records\n") + string.Join("   ·   ", s.records.Take(3)));
            }
            _recSnap = null;
            _haveLocal = false;
            if (s != null && !s.freeFlight && !string.IsNullOrEmpty(s.mission))
            {
                var mb = Stats.Mission(s.mission);
                mb.plays++;
                if (s.kills > mb.bestKills) mb.bestKills = s.kills;
                mb.lastUtc = s.endedUtc;
                if (!string.IsNullOrEmpty(s.result)) mb.lastResult = s.result;
            }
            if (s != null && ShowReport.Value && s.seconds > 20f) _report = s;
            SaveNow();
        }

        private bool IsNight()
        {
            var li = NetworkSceneSingleton<LevelInfo>.i;
            if (li == null) return false;
            float h = li.timeOfDay % 24f;
            return h >= NightStart.Value || h < NightEnd.Value;
        }

        private static bool OnShip(Aircraft a)
        {
            var p = a.transform.position;
            foreach (var hit in Physics.RaycastAll(p + Vector3.up * 2f, Vector3.down, 25f))
                if (hit.collider != null && hit.collider.GetComponentInParent<Ship>() != null) return true;
            return false;
        }

        private void CheckMutual()
        {
            if (_ourNukeThisMatch && _enemyNukeThisMatch && !_mutualCounted)
            {
                _mutualCounted = true;
                Stats.mutuallyAssured++;
            }
        }

        static string Kind(WeaponInfo w) => w == null ? "missile" : w.gun ? "gun" : w.bomb || w.glideBomb ? "bomb" : "missile";

        internal void OnMissileSpawned(Missile m, Unit owner)
        {
            if (!_haveLocal || InFreeFlight || m == null || owner == null || !owner.persistentID.Equals(_localId)) return;
            var info = m.GetWeaponInfo();
            string name = info != null && !string.IsNullOrEmpty(info.weaponName) ? info.weaponName : m.definition?.unitName ?? "Missile";
            string kind = Kind(info);
            Stats.Weapon(name, kind).fired++;
            _liveMissiles.Add((m, name, kind));
        }

        internal void OnGunHit(Unit shooter, Unit hit, WeaponInfo info)
        {
            if (!_haveLocal || InFreeFlight || shooter == null || hit == null || !shooter.persistentID.Equals(_localId)) return;
            string name = info != null && !string.IsNullOrEmpty(info.weaponName) ? info.weaponName : "Gun";
            Stats.Weapon(name, "gun").hits++;
            _lastWeapon[hit.persistentID] = (name, "gun", Time.time);
        }

        internal void OnDamage(Unit victim, PersistentID by, float amount)
        {
            if (!_haveLocal || InFreeFlight || victim == null || amount <= 0f) return;
            if (victim.persistentID.Equals(_localId))
            {
                if (!by.Equals(_localId) && Stats.currentSortie != null)
                {
                    Stats.currentSortie.damaged = true;
                    if (Time.time - _lastDamageMark > 20f) { _lastDamageMark = Time.time; Mark(3); }
                }
                return;
            }
            if (!by.Equals(_localId)) return;
            // Credit the nearest of our missiles/bombs that just went off near the victim.
            var vp = victim.transform.position;
            (Missile m, string name, string kind) best = default;
            float bestD = 600f;
            foreach (var x in _liveMissiles)
            {
                if (x.m == null) continue;
                float d = Vector3.Distance(x.m.transform.position, vp);
                if (d < bestD) { bestD = d; best = x; }
            }
            if (best.m != null)
            {
                if (_scored.Add(best.m)) Stats.Weapon(best.name, best.kind).hits++;
                _lastWeapon[victim.persistentID] = (best.name, best.kind, Time.time);
            }
            else if (Time.time - _lastOurNuke < 10f)
                _lastWeapon[victim.persistentID] = ("Nuclear weapon", "missile", Time.time);
        }

        private (string name, float km) CreditWeapon(PersistentID killed, PersistentUnit victim)
        {
            string name = "Other", kind = "";
            float dist = 0f;
            if (_lastWeapon.TryGetValue(killed, out var w) && Time.time - w.t < 90f) { name = w.name; kind = w.kind; }
            var ws = Stats.Weapon(name, kind);
            ws.kills++;
            try
            {
                if (victim?.unit != null)
                {
                    float km = Vector3.Distance(_lastPos, victim.unit.transform.position) / 1000f;
                    if (km < 500f) dist = km;
                    if (km < 500f)
                    {
                        if (km > ws.longestKillKm) ws.longestKillKm = km;
                        if (km > Stats.longestKillKm) Stats.longestKillKm = km;
                    }
                }
            }
            catch { /* victim gone */ }
            return (name, dist);
        }

        internal void OnFinish(GameResolution resolution)
        {
            if (GameManager.gameResolution != GameResolution.Ongoing || _matchSorties == 0 || InFreeFlight) return;
            if (Stats.currentSortie != null) Stats.currentSortie.result = resolution.ToString();
            if (!string.IsNullOrEmpty(_matchMission))
            {
                var mb = Stats.Mission(_matchMission);
                mb.lastResult = resolution.ToString();
                if (resolution == GameResolution.Victory) mb.wins++;
            }
            if (resolution == GameResolution.Victory)
            {
                var f = SideStats();
                if (f != null) f.victories++;
            }
            Evaluate();
            SaveNow();
        }

        private void DrawReport()
        {
            var r = _report;
            if (_reportRect.width == 0) _reportRect = new Rect((Screen.width - 460) / 2f, Screen.height * 0.18f, 460, 10);
            _reportRect = GUILayout.Window(0x5052_4F47, _reportRect, id =>
            {
                GUILayout.Label($"<b>{r.aircraft}</b>{(string.IsNullOrEmpty(r.side) ? "" : $"   ·   {r.side}")}{(string.IsNullOrEmpty(r.mission) ? "" : $"   ·   {r.mission}")}");
                if (!string.IsNullOrEmpty(r.result)) Row("Result", r.result);
                Row("Outcome", r.died ? "Shot down / lost" : "Survived");
                Row("Kills", r.kills + (r.nukeKills > 0 ? $"  ({r.nukeKills} by nuke)" : ""));
                Row("Time", $"{r.seconds / 60f:0.0} min");
                Row("Distance", $"{r.meters / 1000f:N0} km");
                Row("Top speed", $"{r.topSpeed * 3.6f:N0} km/h (Mach {r.topSpeed / MetresPerSecondAtMach1:0.00})");
                Row("Damage taken", r.damaged ? "Yes" : "None");
                if (r.records != null && r.records.Count > 0)
                {
                    Header("New personal records");
                    foreach (var x in r.records) GUILayout.Label("  " + x);
                }
                if (r.unlocked.Count > 0)
                {
                    Header("Earned this sortie");
                    foreach (var u in r.unlocked) GUILayout.Label("  " + u);
                }
                Header("Next up");
                foreach (var (d, have, next) in Unlocks.Closest(Stats, 3))
                    Row(d.Name, $"{have:0.#} / {next:0.#} {d.Unit}");
                if (!string.IsNullOrEmpty(r.path)) GUILayout.Label("<i>Flight map: PROFILE > LOG > MAP</i>");
                GUILayout.Space(6);
                if (GUILayout.Button("Close")) _report = null;
                GUI.DragWindow();
            }, "After-action report");
        }

        private bool _mottoOpen;
        private string _mottoDraft = "";
        private Action _mottoDone;
        private Rect _mottoRect;
        internal const int MottoMax = 60;

        internal void EditMotto(Action done)
        {
            _mottoDraft = Stats.motto ?? "";
            _mottoDone = done;
            _mottoOpen = true;
            _mottoRect = new Rect((Screen.width - 560) / 2f, Screen.height * 0.35f, 560, 10);
        }

        private void DrawMottoEditor()
        {
            GUI.depth = -100;
            _mottoRect = GUILayout.Window(0x5052_4F48, _mottoRect, id =>
            {
                GUILayout.Label($"Your motto (up to {MottoMax} characters):");
                GUI.SetNextControlName("motto");
                _mottoDraft = GUILayout.TextField(_mottoDraft, MottoMax);
                GUI.FocusControl("motto");
                GUILayout.BeginHorizontal();
                bool save = GUILayout.Button("Save") || (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return);
                if (save)
                {
                    Stats.motto = _mottoDraft.Trim();
                    _mottoOpen = false;
                    SaveNow();
                    _mottoDone?.Invoke();
                }
                if (GUILayout.Button("Cancel")) _mottoOpen = false;
                GUILayout.EndHorizontal();
            }, "Edit motto");
        }

        // --- persistence + UI ------------------------------------------------------

        internal void SaveNow()
        {
            _saveTimer = 0f;
            try { Stats.Save(_path); }
            catch (Exception e) { Logger.LogWarning($"Could not save stats: {e.Message}"); }
        }

        /// <summary>Always-shown message (not an unlock), e.g. "stat card saved".</summary>
        internal void ShowMessage(string t) => _toasts.Enqueue(t);

        private void Toast(string t)
        {
            if (ShowToasts.Value) _toasts.Enqueue(t);
        }

        private void OnApplicationQuit()
        {
            Stats.EndSortie();
            SaveNow();
        }

        private GUIStyle _toastStyle;

        private void OnGUI()
        {
            if (_show) _window = GUILayout.Window(0x5052_4F46, _window, DrawWindow, "Pilot Profile");
            if (_report != null) DrawReport();
            if (_mottoOpen) DrawMottoEditor();
            DrawToast();
        }

        private void DrawToast()
        {
            if (_toast == null || Time.unscaledTime > _toastUntil)
            {
                _toast = _toasts.Count > 0 ? _toasts.Dequeue() : null;
                _toastUntil = Time.unscaledTime + 5f;
                if (_toast == null) return;
            }
            _toastStyle ??= new GUIStyle(GUI.skin.box)
            {
                fontSize = 20,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.95f, 0.72f, 0.25f) },
            };
            bool two = _toast.Contains("\n");
            float h = two ? 78 : 52;
            var r = new Rect((Screen.width - 620) / 2f, ToastsAtBottom.Value ? Screen.height - 170 - h : 70, 620, h);
            GUI.color = new Color(1, 1, 1, 0.95f);
            GUI.Box(r, _toast, _toastStyle);
            GUI.Box(r, _toast, _toastStyle); // doubled for a darker backing
            GUI.color = Color.white;
        }

        private void DrawWindow(int id)
        {
            var s = Stats;
            _scroll = GUILayout.BeginScrollView(_scroll);
            GUILayout.Label($"<b>{Unlocks.TitleName(s)}</b>");
            Header("Combat");
            Row("Kills", $"{s.TotalKills}  (air {s.killsAircraft}, ground {s.killsVehicle}, " +
                         $"ships {s.killsShip}, buildings {s.killsBuilding})");
            Row("Missiles intercepted", s.killsMissile.ToString());
            Row("Deaths", $"{s.deaths}  (shot down {s.deathsShotDown}, other {s.deathsOther})");
            Row("K/D", s.deaths == 0 ? s.TotalKills.ToString() : ((float)s.TotalKills / s.deaths).ToString("0.00"));
            Row("This session", Session.Line(s));
            Row("This sortie", s.currentSortie != null ? $"{s.currentSortie.kills} kills ({(_side == "" ? "?" : _side)})" : "-");
            Row("Ejections", s.ejections.ToString());
            if (s.teamkills > 0) Row("Teamkills", s.teamkills.ToString());

            Header("Nuclear");
            Row("Detonations", s.nukes.ToString());
            Row("Total yield", Yield(s.nukeKilotonsTotal));
            Row("Biggest blast", Yield(s.nukeKilotonsMax));

            Header("Flight");
            Row("Sorties", s.sorties.ToString());
            Row("Flight time", $"{s.flightSeconds / 3600f:0.0} h");
            Row("Distance", $"{s.metersFlown / 1000f:N0} km");
            Row("Top speed", $"{s.topSpeed * 3.6f:N0} km/h (Mach {s.topSpeed / MetresPerSecondAtMach1:0.00})" +
                             (string.IsNullOrEmpty(s.topSpeedAircraft) ? "" : $" in {s.topSpeedAircraft}"));

            Header("Aircraft");
            foreach (var a in s.aircraft.OrderByDescending(x => x.seconds))
                Row(a.name, $"{a.seconds / 3600f:0.0} h, {a.meters / 1000f:N0} km, {a.kills} kills, {a.deaths} deaths");

            GUILayout.EndScrollView();
            GUILayout.Label($"{_toggleKey.Value} to close. Full profile: PROFILE on the main menu.");
            GUI.DragWindow();
        }

        private static string Yield(float kt) => kt >= 1000f ? $"{kt / 1000f:0.00} Mt" : $"{kt:0.##} kt";

        private static void Header(string text) => GUILayout.Label($"<b>{text}</b>");

        private static void Row(string label, string value)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(140));
            GUILayout.Label(value);
            GUILayout.EndHorizontal();
        }
    }

    /// <summary>Harmony postfixes. <c>__args</c> keeps them independent of parameter names.</summary>
    internal static class Hooks
    {
        public static void KillMessage(object[] __args)
        {
            try
            {
                Plugin.Instance?.OnKillMessage((PersistentID)__args[0], (PersistentID)__args[1], (KillType)__args[2]);
            }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] kill hook: {e.Message}"); }
        }

        public static void RecordDamage(Unit __instance, object[] __args)
        {
            try { Plugin.Instance?.OnDamage(__instance, (PersistentID)__args[0], (float)__args[1]); }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] damage hook: {e.Message}"); }
        }

        public static void RegisterHit(Unit __instance, object[] __args)
        {
            try { Plugin.Instance?.OnGunHit(__instance, __args[0] as Unit, __args[3] as WeaponInfo); }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] hit hook: {e.Message}"); }
        }

        public static void MissileSpawned(Missile __result, object[] __args)
        {
            try { Plugin.Instance?.OnMissileSpawned(__result, __args[__args.Length - 1] as Unit); }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] launch hook: {e.Message}"); }
        }

        public static void FinishGame(GameResolution resolution)
        {
            try { Plugin.Instance?.OnFinish(resolution); }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] finish hook: {e.Message}"); }
        }

        public static void ShockwaveOwner(object[] __args)
        {
            try
            {
                Plugin.Instance?.OnExplosion((PersistentID)__args[0], (float)__args[1]);
            }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] explosion hook: {e.Message}"); }
        }
    }

    /// <summary>Totals when the game started, for the "This session" summary.</summary>
    internal sealed class SessionStart
    {
        readonly int _kills, _deaths, _sorties, _history, _challenges;
        readonly float _seconds, _meters;

        public SessionStart(Stats s)
        {
            _kills = s.TotalKills; _deaths = s.deaths; _sorties = s.sorties; _history = s.history.Count;
            _challenges = s.challengesDone + s.dailyDone; _seconds = s.flightSeconds; _meters = s.metersFlown;
        }

        public int Sorties(Stats s) => s.sorties - _sorties;

        public string Line(Stats s)
        {
            int unlocks = Math.Max(0, s.history.Count - _history), ch = s.challengesDone + s.dailyDone - _challenges;
            return $"{Sorties(s)} sorties   ·   {s.TotalKills - _kills} kills   ·   {s.deaths - _deaths} deaths   ·   " +
                   $"{(s.flightSeconds - _seconds) / 3600f:0.0} h   ·   {(s.metersFlown - _meters) / 1000f:N0} km" +
                   (unlocks > 0 ? $"   ·   {unlocks} new in your timeline" : "") + (ch > 0 ? $"   ·   {ch} challenges" : "");
        }
    }
}
