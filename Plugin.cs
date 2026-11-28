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
        public const string Version = "1.0.0";
        private const float MaxPlausibleSpeed = 1500f; // m/s; ignore teleports/physics spikes
        private const float MetresPerSecondAtMach1 = 340.3f;

        internal static Plugin Instance;
        internal Stats Stats;

        private string _path;
        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private ConfigEntry<float> _nukeThresholdKt;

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

        internal static void Log(string msg) => Instance?.Logger.LogInfo(msg);

        private void Awake()
        {
            Instance = this;
            _toggleKey = Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.F8),
                "Show/hide the quick Pilot Profile window.");
            _nukeThresholdKt = Config.Bind("General", "NukeThresholdKilotons", 0.1f,
                "Explosions at or above this yield (kilotons) count as nuclear.");

            _path = Path.Combine(Paths.ConfigPath, "PilotProfile", "stats.json");
            Stats = Stats.Load(_path, Logger.LogWarning);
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

            bool flying = GameManager.GetLocalAircraft(out var aircraft) && aircraft != null && !aircraft.disabled;
            if (flying)
            {
                if (!_haveLocal || !aircraft.persistentID.Equals(_localId)) BeginSortie(aircraft);
                SampleFlight(aircraft, Time.deltaTime);
            }
            else
            {
                _menuTimer += Time.unscaledDeltaTime;
                if (_menuTimer >= 1f)
                {
                    _menuTimer = 0f;
                    try { ProfileMenu.TryInstall(); }
                    catch (Exception e) { Logger.LogWarning($"Menu button: {e.Message}"); _menuTimer = -30f; }
                }
            }

            _evalTimer += Time.unscaledDeltaTime;
            if (_evalTimer >= 3f) Evaluate();

            _saveTimer += Time.unscaledDeltaTime;
            if (_saveTimer >= 60f) SaveNow();
        }

        private void BeginSortie(Aircraft aircraft)
        {
            Stats.EndSortie(); // previous aircraft (respawn) closes its sortie
            _haveLocal = true;
            _localId = aircraft.persistentID;
            var def = aircraft.definition;
            _localName = def != null && !string.IsNullOrEmpty(def.unitName) ? def.unitName : "Unknown";
            _localKey = def?.jsonKey ?? "";
            _side = CurrentSide();
            if (def != null) Stats.RecordName(def.jsonKey, def.unitName);
            Stats.sorties++;
            var a = Stats.Aircraft(_localName);
            a.sorties++;
            a.jsonKey = _localKey;
            Stats.currentSortie = new SortieRecord { aircraft = _localName, side = _side };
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
                a.seconds += dt;
                a.meters += speed * dt;
                if (Stats.currentSortie != null) Stats.currentSortie.seconds += dt;
                var f = SideStats();
                if (f != null) f.flightSeconds += dt;
            }
            if (speed > a.topSpeed) a.topSpeed = speed;
            if (speed > Stats.topSpeed)
            {
                Stats.topSpeed = speed;
                Stats.topSpeedAircraft = _localName;
            }
        }

        // --- events from Harmony hooks -------------------------------------------

        internal void OnKillMessage(PersistentID killer, PersistentID killed, KillType type)
        {
            if (!_haveLocal) return;

            if (killed.Equals(_localId))
            {
                Stats.deaths++;
                Stats.Aircraft(_localName).deaths++;
                if (Stats.currentSortie != null) Stats.currentSortie.died = true;
                bool byEnemy = !killer.Equals(killed) && UnitRegistry.TryGetPersistentUnit(killer, out _);
                if (byEnemy) Stats.deathsShotDown++; else Stats.deathsOther++;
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
                case KillType.Missile: Stats.killsMissile++; return; // intercepts: not a unit kill
            }
            Stats.Aircraft(_localName).kills++;
            if (Stats.currentSortie != null) Stats.currentSortie.kills++;
            if (type == KillType.Aircraft && _localKey == "COIN") Stats.cricketAirKills++;

            var def = victim?.definition;
            if (def != null)
            {
                Stats.RecordName(def.jsonKey, def.unitName);
                Stats.Count(Stats.killsByUnit, def.unitName);
                Classify(victim, def, type, f);
            }
            Evaluate();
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
            if (!_haveLocal || !owner.Equals(_localId) || yieldKt < _nukeThresholdKt.Value) return;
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
                    _toasts.Enqueue(t);
                    Logger.LogInfo(t);
                }
            }
            catch (Exception e) { Logger.LogWarning($"Unlock check: {e.Message}"); }
        }

        // --- persistence + UI ------------------------------------------------------

        internal void SaveNow()
        {
            _saveTimer = 0f;
            try { Stats.Save(_path); }
            catch (Exception e) { Logger.LogWarning($"Could not save stats: {e.Message}"); }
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
            var r = new Rect((Screen.width - 520) / 2f, 70, 520, 52);
            GUI.color = new Color(1, 1, 1, 0.95f);
            GUI.Box(r, _toast, _toastStyle);
            GUI.Box(r, _toast, _toastStyle); // doubled for a darker backing
            GUI.color = Color.white;
        }

        private void DrawWindow(int id)
        {
            var s = Stats;
            _scroll = GUILayout.BeginScrollView(_scroll);
            var title = Unlocks.Get(s.equippedTitle);
            if (title != null) GUILayout.Label($"<b>{title.Name}</b>");
            Header("Combat");
            Row("Kills", $"{s.TotalKills}  (air {s.killsAircraft}, ground {s.killsVehicle}, " +
                         $"ships {s.killsShip}, buildings {s.killsBuilding})");
            Row("Missiles intercepted", s.killsMissile.ToString());
            Row("Deaths", $"{s.deaths}  (shot down {s.deathsShotDown}, other {s.deathsOther})");
            Row("K/D", s.deaths == 0 ? s.TotalKills.ToString() : ((float)s.TotalKills / s.deaths).ToString("0.00"));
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

        public static void ShockwaveOwner(object[] __args)
        {
            try
            {
                Plugin.Instance?.OnExplosion((PersistentID)__args[0], (float)__args[1]);
            }
            catch (Exception e) { Debug.LogWarning($"[PilotProfile] explosion hook: {e.Message}"); }
        }
    }
}
