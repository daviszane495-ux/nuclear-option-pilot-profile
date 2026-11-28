using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PilotProfile
{
    /// <summary>Adds a PROFILE button under WORKSHOP on the game's main menu.</summary>
    internal static class ProfileMenu
    {
        const string ButtonName = "PP_PROFILE";

        /// <summary>Called about once a second outside flight. Cheap when already installed.</summary>
        public static void TryInstall()
        {
            var menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            if (menu == null) return;
            var buttons = menu.GetComponentsInChildren<Button>(true);
            if (buttons.Any(b => b.name == ButtonName)) return;

            var workshop = buttons.FirstOrDefault(IsWorkshop);
            if (workshop == null) return; // menu still loading

            UIKit.UseTemplate(workshop.gameObject);
            var parent = workshop.transform.parent;
            var go = UnityEngine.Object.Instantiate(workshop.gameObject, parent, false);
            go.name = ButtonName;
            UIKit.SetText(go, MatchCase(UIKit.GetText(workshop.gameObject), "Profile"));
            var btn = go.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            var overlay = AccessTools.Field(typeof(MainMenu), "overlayMenuLayer")?.GetValue(menu) as Transform
                          ?? workshop.GetComponentInParent<Canvas>().rootCanvas.transform;
            btn.onClick.AddListener(() => ProfileScreen.Open(overlay));
            go.transform.SetSiblingIndex(workshop.transform.GetSiblingIndex() + 1);

            // Menus without a layout group: place it one button-step below WORKSHOP.
            if (parent.GetComponent<LayoutGroup>() == null)
            {
                var w = (RectTransform)workshop.transform;
                float step = w.rect.height + 10f;
                var above = buttons.Where(b => b != workshop && b.transform.parent == parent)
                    .Select(b => (RectTransform)b.transform)
                    .Where(r => r.anchoredPosition.y > w.anchoredPosition.y + 1f)
                    .OrderBy(r => r.anchoredPosition.y).FirstOrDefault();
                if (above != null) step = above.anchoredPosition.y - w.anchoredPosition.y;
                ((RectTransform)go.transform).anchoredPosition = w.anchoredPosition - new Vector2(0, step);
            }
            Plugin.Log("PROFILE button added to main menu");
        }

        static bool IsWorkshop(Button b)
        {
            for (int i = 0; i < b.onClick.GetPersistentEventCount(); i++)
                if (b.onClick.GetPersistentMethodName(i) == "SelectWorkshop") return true;
            return UIKit.GetText(b.gameObject).Trim().Equals("workshop", StringComparison.OrdinalIgnoreCase);
        }

        static string MatchCase(string sample, string word) =>
            sample.Length > 0 && sample == sample.ToUpperInvariant() ? word.ToUpperInvariant() : word;
    }

    /// <summary>The profile overlay: header + OVERVIEW / AIRCRAFT / WEAPONS / RECORDS / MEDALS tabs.</summary>
    internal sealed class ProfileScreen : MonoBehaviour
    {
        static ProfileScreen _open;
        static readonly string[] Tabs = { "Overview", "Aircraft", "Weapons", "Records", "Medals" };

        Stats S => Plugin.Instance.Stats;
        RectTransform _header, _tabRow, _content;
        int _tab;

        public static void Open(Transform overlay)
        {
            if (_open != null) Destroy(_open.gameObject);
            var root = UIKit.Rect(overlay, "PilotProfileScreen");
            UIKit.Stretch(root);
            root.gameObject.AddComponent<Image>().color = UIKit.Backdrop; // also blocks clicks to the menu
            _open = root.gameObject.AddComponent<ProfileScreen>();
            _open.Build();
            TooltipView.Create(root);
        }

        void Update()
        {
            if (BepInEx.UnityInput.Current.GetKeyDown(KeyCode.Escape)) Close();
        }

        void Close()
        {
            Plugin.Instance.SaveNow();
            Destroy(gameObject);
            _open = null;
        }

        void Build()
        {
            var panel = UIKit.Box(transform, "Panel", UIKit.PanelBg).rectTransform;
            panel.anchorMin = new Vector2(0.05f, 0.05f);
            panel.anchorMax = new Vector2(0.95f, 0.95f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            UIKit.Layout<VerticalLayoutGroup>(panel.gameObject, 12, 20);

            _header = UIKit.Rect(panel, "Header");
            UIKit.Size(_header.gameObject, h: 160);
            _tabRow = UIKit.Row(panel, 46, 10);
            _content = UIKit.Rect(panel, "Content");
            UIKit.Size(_content.gameObject, flexH: 1, flexW: 1);

            BuildHeader();
            BuildTabs();
            ShowTab(0);
        }

        static void Clear(Transform t)
        {
            foreach (Transform c in t) Destroy(c.gameObject);
        }

        // ------------------------------------------------------------------ header

        void BuildHeader()
        {
            Clear(_header);
            // Rebuilt after Equip: only add the layout group the first time.
            if (_header.GetComponent<HorizontalLayoutGroup>() == null)
                UIKit.Layout<HorizontalLayoutGroup>(_header.gameObject, 18).childForceExpandWidth = false;

            string name = PilotName();
            var avatar = UIKit.Box(_header, "Avatar", UIKit.Card);
            UIKit.Size(avatar.gameObject, 140, 140);
            UIKit.Stretch(UIKit.Label(avatar.transform, name.Substring(0, 1).ToUpperInvariant(), 64, UIKit.Text, TextAnchor.MiddleCenter).rectTransform);

            var info = UIKit.Rect(_header, "Info");
            UIKit.Size(info.gameObject, flexW: 1);
            UIKit.Layout<VerticalLayoutGroup>(info.gameObject, 4);
            UIKit.Size(UIKit.Label(info, name, 36, UIKit.Text).gameObject, h: 44);
            var title = Unlocks.Get(S.equippedTitle) ?? Unlocks.Get("recruit");
            UIKit.Size(UIKit.Label(info, title.Name.ToUpperInvariant(), 20, UIKit.Amber).gameObject, h: 26);

            // Decorations row: ribbon rack (4 x 2, real ribbon proportions) then the medal case.
            var deco = UIKit.Row(info, 58, 16);
            deco.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var best = Unlocks.All.Where(d => d.Kind == UnlockKind.Ribbon && S.UnlockedTier(d.Id) > 0)
                .OrderByDescending(d => S.UnlockedTier(d.Id)).Take(8).ToList();
            var rack = UIKit.Rect(deco, "Rack");
            UIKit.Size(rack.gameObject, 4 * 52 + 3 * 3, 2 * 17 + 3);
            var grid = rack.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(52, 17);
            grid.spacing = new Vector2(3, 3);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            foreach (var d in best)
                Tip.Add(UIKit.Ribbon(rack, d.Stripes, S.UnlockedTier(d.Id), 52, 17),
                    $"{d.Name} {Unlocks.Roman(S.UnlockedTier(d.Id))}\n{d.Description}");
            for (int i = best.Count; i < 8; i++) UIKit.Box(rack, "EmptySlot", new Color(0, 0, 0, 0.18f)); // empty slots show the rack size

            var medals = Unlocks.All.Where(d => d.Kind == UnlockKind.Title && d.Id != "recruit" && S.UnlockedTier(d.Id) > 0)
                .OrderByDescending(Unlocks.MedalMetal)
                .ThenBy(d => S.unlocks.Find(u => u.id == d.Id)?.unlockedUtc ?? "").Take(14).ToList();
            foreach (var d in medals)
                Tip.Add(UIKit.Medal(deco, Unlocks.MedalStripes(d), Unlocks.MedalMetal(d), Unlocks.MedalGlyph(d), 34, true), $"{d.Name}\n{d.Description}");
            if (best.Count == 0 && medals.Count == 0)
                UIKit.Size(UIKit.Label(deco, "Earn ribbons and medals in the Medals tab.", 15, UIKit.Muted).gameObject, w: 420);
            else if (medals.Count == 0)
                UIKit.Size(UIKit.Label(deco, "Unlock titles to fill your medal case.", 15, UIKit.Muted).gameObject, w: 380);

            var fav = S.aircraft.OrderByDescending(a => a.seconds).FirstOrDefault();
            UIKit.Size(UIKit.Label(info, $"{S.sorties} sorties   ·   {S.flightSeconds / 3600f:0.0} h flown" +
                (fav != null ? $"   ·   favourite: {fav.name}" : ""), 16, UIKit.Muted).gameObject, h: 24);

            var right = UIKit.Rect(_header, "Right");
            UIKit.Layout<VerticalLayoutGroup>(right.gameObject, 8);
            UIKit.Size(right.gameObject, 260);
            UIKit.GameButton(right, "Close", Close, 260, 46);
            UIKit.GameButton(right, "Download stat card", SaveCard, 260, 46);
        }

        void SaveCard()
        {
            var dir = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "PilotProfile", "cards");
            System.IO.Directory.CreateDirectory(dir);
            var file = System.IO.Path.Combine(dir, $"stat-card-{DateTime.Now:yyyy-MM-dd-HHmmss}.png");
            StartCoroutine(Capture(file));
        }

        System.Collections.IEnumerator Capture(string file)
        {
            ShowTab(0);
            var tip = transform.Find("Tooltip");
            if (tip != null) tip.gameObject.SetActive(false);
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            System.IO.File.WriteAllBytes(file, tex.EncodeToPNG());
            Destroy(tex);
            if (tip != null) tip.gameObject.SetActive(true);
            Plugin.Log($"Stat card saved to {file}");
            Plugin.Instance.ShowMessage($"Stat card saved: {System.IO.Path.GetFileName(file)}");
        }

        static string PilotName()
        {
            try
            {
                var n = Steamworks.SteamFriends.GetPersonaName();
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch { /* Steam not initialised */ }
            return "Pilot";
        }

        void BuildTabs()
        {
            Clear(_tabRow);
            for (int i = 0; i < Tabs.Length; i++)
            {
                int idx = i;
                string label = i == _tab ? $"[ {Tabs[i].ToUpperInvariant()} ]" : Tabs[i].ToUpperInvariant();
                UIKit.GameButton(_tabRow, label, () => ShowTab(idx), 200, 46);
            }
        }

        void ShowTab(int i)
        {
            _tab = i;
            BuildTabs();
            Clear(_content);
            var c = UIKit.Scroll(_content, 12);
            switch (i)
            {
                case 0: Overview(c); break;
                case 1: Aircraft(c); break;
                case 2: Weapons(c); break;
                case 3: Records(c); break;
                default: Medals(c); break;
            }
        }

        // ------------------------------------------------------------------ overview

        void Overview(Transform c)
        {
            float kd = S.deaths == 0 ? S.TotalKills : (float)S.TotalKills / S.deaths;
            Tiles(c, ("Kills", S.TotalKills.ToString("N0"), UIKit.Text), ("Deaths", S.deaths.ToString("N0"), UIKit.Text),
                     ("K/D", kd.ToString("0.00"), UIKit.Text), ("Sorties", S.sorties.ToString("N0"), UIKit.Text));
            Tiles(c, ("Flight time", $"{S.flightSeconds / 3600f:0.0} h", UIKit.Text), ("Distance", $"{S.metersFlown / 1000f:N0} km", UIKit.Text),
                     ("Top speed", $"{S.topSpeed * 3.6f:N0} km/h", UIKit.Text), ("Nukes", S.nukes.ToString("N0"), UIKit.Amber));

            var two = UIKit.Row(c, 250, 12);
            ((HorizontalLayoutGroup)two.GetComponent<HorizontalLayoutGroup>()).childForceExpandWidth = true;

            var kills = Card(two, "Kills by class");
            int max = Math.Max(1, new[] { S.killsAircraft, S.killsVehicle, S.killsShip, S.killsBuilding, S.killsMissile }.Max());
            foreach (var (label, n) in new[] { ("Air", S.killsAircraft), ("Ground", S.killsVehicle), ("Ships", S.killsShip),
                                               ("Buildings", S.killsBuilding), ("Missiles", S.killsMissile) })
                BarRow(kills, label, n.ToString("N0"), (float)n / max, UIKit.Amber);

            var nuke = Card(two, "Nuclear record", UIKit.Amber);
            KeyValue(nuke, "Detonations", S.nukes.ToString("N0"));
            KeyValue(nuke, "Total yield", Yield(S.nukeKilotonsTotal));
            KeyValue(nuke, "Biggest blast", Yield(S.nukeKilotonsMax));
            KeyValue(nuke, "BDF / PALA nukes", $"{S.Peek("BDF").nukes} / {S.Peek("PALA").nukes}");

            var recent = Card(c, "Recent sorties");
            var strip = UIKit.Row(recent, 64, 8);
            if (S.recentSorties.Count == 0)
                UIKit.Size(UIKit.Label(strip, "Fly a sortie to start your record.", 16, UIKit.Muted).gameObject, w: 500);
            foreach (var r in Enumerable.Reverse(S.recentSorties))
            {
                var col = r.died ? UIKit.Bad : r.kills > 0 ? UIKit.Good : UIKit.CardDim;
                var b = UIKit.Box(strip, "Sortie", col);
                UIKit.Size(b.gameObject, 92, 64);
                Tip.Add(b, $"{r.aircraft}{(string.IsNullOrEmpty(r.side) ? "" : " for " + r.side)}\n{r.kills} kills, {r.seconds / 60f:0} min in the air, {(r.died ? "lost" : "returned")}" +
                    (DateTime.TryParse(r.endedUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var when) ? $"\n{when.ToLocalTime():d MMM HH:mm}" : ""));
                UIKit.Layout<VerticalLayoutGroup>(b.gameObject, 0, 4);
                UIKit.Label(b.transform, $"{r.kills} K", 20, UIKit.Text, TextAnchor.MiddleCenter);
                UIKit.Label(b.transform, Short(r.aircraft), 12, UIKit.Text, TextAnchor.MiddleCenter);
            }
            UIKit.Label(recent, "Green: returned with kills   Grey: returned   Red: lost", 13, UIKit.Muted);
        }

        // ------------------------------------------------------------------ aircraft

        void Aircraft(Transform c)
        {
            var unflown = AllAircraftNames().Where(n => !S.aircraft.Exists(a => a.name == n)).ToList();
            int total = S.aircraft.Count + unflown.Count;
            UIKit.Size(UIKit.Label(c, $"{S.aircraft.Count} of {total} aircraft flown", 16, UIKit.Muted).gameObject, h: 24);
            if (S.aircraft.Count == 0 && unflown.Count == 0) { UIKit.Label(c, "No aircraft flown yet.", 18, UIKit.Muted); return; }
            var grid = UIKit.Rect(c, "Hangar");
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(340, 230);
            g.spacing = new Vector2(12, 12);
            g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            g.constraintCount = 4;
            var fav = S.aircraft.OrderByDescending(a => a.seconds).FirstOrDefault();
            foreach (var a in S.aircraft.OrderByDescending(a => a.seconds))
            {
                var card = UIKit.Box(grid, "Card", UIKit.Card);
                UIKit.Layout<VerticalLayoutGroup>(card.gameObject, 2, 12);
                if (a == fav)
                {
                    var o = card.gameObject.AddComponent<Outline>();
                    o.effectColor = UIKit.Amber;
                    o.effectDistance = new Vector2(2, -2);
                    UIKit.Label(card.transform, "MOST FLOWN", 13, UIKit.Amber);
                }
                UIKit.Size(UIKit.Label(card.transform, a.name, 22, UIKit.Text).gameObject, h: 30);
                KeyValue(card.transform, "Sorties", a.sorties.ToString("N0"));
                KeyValue(card.transform, "Flight time", $"{a.seconds / 3600f:0.0} h");
                KeyValue(card.transform, "Distance", $"{a.meters / 1000f:N0} km");
                KeyValue(card.transform, "Kills / deaths", $"{a.kills} / {a.deaths}");
                KeyValue(card.transform, "Top speed", $"{a.topSpeed * 3.6f:N0} km/h");
            }
            foreach (var n in unflown)
            {
                var card = UIKit.Box(grid, "Card", UIKit.CardDim);
                UIKit.Layout<VerticalLayoutGroup>(card.gameObject, 2, 12);
                UIKit.Size(UIKit.Label(card.transform, n, 22, UIKit.Muted).gameObject, h: 30);
                UIKit.Label(card.transform, "Not flown yet", 16, UIKit.Muted);
            }
        }

        /// <summary>Every aircraft in the game's encyclopedia (display names). Empty if not loaded.</summary>
        static System.Collections.Generic.List<string> AllAircraftNames()
        {
            try
            {
                return Encyclopedia.i.aircraft.Where(a => a != null && !string.IsNullOrEmpty(a.unitName))
                    .Select(a => a.unitName).Distinct().ToList();
            }
            catch { return new System.Collections.Generic.List<string>(); }
        }

        // ------------------------------------------------------------------ weapons

        void Weapons(Transform c)
        {
            var ws = S.weapons.Where(w => w.kills > 0 || w.fired > 0 || w.hits > 0).OrderByDescending(w => w.kills).ThenByDescending(w => w.fired).ToList();
            int fired = ws.Where(w => w.kind != "gun").Sum(w => w.fired), hits = ws.Where(w => w.kind != "gun").Sum(w => w.hits);
            int Kills(string k) => ws.Where(w => w.kind == k).Sum(w => w.kills);
            Tiles(c, ("Missile kills", Kills("missile").ToString("N0"), UIKit.Text), ("Bomb kills", Kills("bomb").ToString("N0"), UIKit.Text),
                     ("Gun kills", Kills("gun").ToString("N0"), UIKit.Text),
                     ("Accuracy", fired == 0 ? "-" : $"{100f * hits / fired:0}%", UIKit.Amber));
            UIKit.Size(UIKit.Label(c, "Accuracy counts missiles and bombs that damaged something, out of those launched. Guns show hits only. " +
                "Weapon stats start from v1.1; earlier kills are not split by weapon.", 14, UIKit.Muted).gameObject, h: 40);
            if (ws.Count == 0) { UIKit.Label(c, "Fire something to start your weapon record.", 18, UIKit.Muted); return; }
            var card = Card(c, "By weapon");
            int max = Math.Max(1, ws.Max(w => w.kills));
            foreach (var w in ws)
            {
                string detail = w.kind == "gun" ? $"{w.kills} kills   ·   {w.hits:N0} hits"
                    : $"{w.kills} kills   ·   {w.fired} fired   ·   {(w.fired == 0 ? "-" : $"{100f * w.hits / w.fired:0}%")} hit";
                if (w.longestKillKm > 0) detail += $"   ·   longest {w.longestKillKm:0.0} km";
                BarRow(card, w.name, detail, (float)w.kills / max, w.kind == "gun" ? UIKit.Muted : UIKit.Amber, 300, 620);
            }
        }

        // ------------------------------------------------------------------ records

        void Records(Transform c)
        {
            var pb = Card(c, "Personal bests");
            KeyValue(pb, "Top speed", $"{S.topSpeed * 3.6f:N0} km/h  (Mach {S.topSpeed / 340.3f:0.00})" +
                (string.IsNullOrEmpty(S.topSpeedAircraft) ? "" : $"  in {S.topSpeedAircraft}"));
            KeyValue(pb, "Biggest blast", Yield(S.nukeKilotonsMax));
            KeyValue(pb, "Most kills in one sortie", Math.Max(S.bestSortieKills, S.currentSortie?.kills ?? 0).ToString());
            KeyValue(pb, "Longest survival streak", $"{S.bestSurvivalStreak} sorties (current {S.survivalStreak})");
            KeyValue(pb, "Stealth aircraft downed", S.killsStealth.ToString("N0"));
            KeyValue(pb, "Ejections", S.ejections.ToString("N0"));
            KeyValue(pb, "Longest kill", S.longestKillKm > 0 ? $"{S.longestKillKm:0.0} km" : "-");
            KeyValue(pb, "Highest altitude", $"{S.maxAltitude / 1000f:0.0} km");

            var more = Card(c, "Service record");
            KeyValue(more, "Carrier landings", S.carrierLandings.ToString("N0"));
            KeyValue(more, "Night flying", $"{S.nightSeconds / 3600f:0.0} h   ·   {S.killsNight:N0} kills at night");
            KeyValue(more, "Low flying (under 30 m)", $"{S.lowSeconds / 60f:0} min");
            KeyValue(more, "Kills without taking damage", S.untouchableKills.ToString("N0"));
            KeyValue(more, "First strikes  ·  nuke kills  ·  mutual nukes", $"{S.firstStrikes}  ·  {S.nukeKills:N0}  ·  {S.mutuallyAssured}");
            if (S.teamkills > 0) KeyValue(pb, "Teamkills", S.teamkills.ToString("N0"));

            var sides = Card(c, "Service by faction");
            foreach (var side in new[] { "BDF", "PALA" })
            {
                var f = S.Peek(side);
                KeyValue(sides, side, $"{f.TotalKills:N0} kills   ·   {f.victories} wins   ·   {f.nukes} nukes   ·   {f.flightSeconds / 3600f:0.0} h");
            }

            var most = Card(c, "Most destroyed");
            var top = S.killsByUnit.OrderByDescending(e => e.count).Take(10).ToList();
            if (top.Count == 0) UIKit.Label(most, "Nothing destroyed yet.", 16, UIKit.Muted);
            int max = top.Count > 0 ? top[0].count : 1;
            foreach (var e in top) BarRow(most, e.key, e.count.ToString("N0"), (float)e.count / max, UIKit.Amber, 220);
        }

        // ------------------------------------------------------------------ medals

        void Medals(Transform c)
        {
            int got = Unlocks.All.Count(d => S.UnlockedTier(d.Id) > 0);
            UIKit.Size(UIKit.Label(c, $"{got} of {Unlocks.All.Count} unlocked. Titles can be equipped once unlocked.", 16, UIKit.Muted).gameObject, h: 24);
            foreach (var group in new[] { (UnlockKind.Title, "Combat"), (UnlockKind.Title, "Nuclear"), (UnlockKind.Title, "Flight"),
                                          (UnlockKind.Title, "Faction"), (UnlockKind.Ribbon, "BDF"), (UnlockKind.Ribbon, "PALA"),
                                          (UnlockKind.Ribbon, "Combat"), (UnlockKind.Ribbon, "Weapons"), (UnlockKind.Ribbon, "Nuclear"), (UnlockKind.Ribbon, "Flight"),
                                          (UnlockKind.Ribbon, "Career") })
            {
                var defs = Unlocks.All.Where(d => d.Kind == group.Item1 && d.Category == group.Item2).ToList();
                if (defs.Count == 0) continue;
                var head = group.Item1 == UnlockKind.Title ? $"{group.Item2} titles" : $"{group.Item2} ribbons";
                var headCol = group.Item2 == "BDF" ? new Color(0.45f, 0.62f, 0.9f) : group.Item2 == "PALA" ? new Color(0.9f, 0.4f, 0.4f) : UIKit.Text;
                UIKit.Size(UIKit.Label(c, head.ToUpperInvariant(), 20, headCol).gameObject, h: 34);
                foreach (var d in defs) MedalRow(c, d);
            }
        }

        void MedalRow(Transform c, UnlockDef d)
        {
            int tier = S.UnlockedTier(d.Id);
            var row = UIKit.Box(c, "Medal", tier > 0 ? UIKit.Card : UIKit.CardDim);
            UIKit.Size(row.gameObject, h: 66);
            var hl = UIKit.Layout<HorizontalLayoutGroup>(row.gameObject, 14, 10);
            hl.childForceExpandWidth = false;
            hl.childAlignment = TextAnchor.MiddleLeft;

            if (d.Kind == UnlockKind.Ribbon) UIKit.Ribbon(row.transform, d.Stripes, tier, 72, 24);
            else
            {
                var holder = UIKit.Rect(row.transform, "MedalHolder");
                UIKit.Size(holder.gameObject, 72, 50);
                var m = UIKit.Medal(holder, Unlocks.MedalStripes(d), Unlocks.MedalMetal(d), Unlocks.MedalGlyph(d), 30, tier > 0);
                m.anchorMin = m.anchorMax = new Vector2(0.5f, 0.5f);
                m.anchoredPosition = Vector2.zero;
            }

            var text = UIKit.Rect(row.transform, "Text");
            UIKit.Size(text.gameObject, flexW: 1);
            UIKit.Layout<VerticalLayoutGroup>(text.gameObject, 0);
            UIKit.Label(text, d.Name, 19, tier > 0 ? UIKit.Text : UIKit.Muted);
            UIKit.Label(text, d.Description, 14, UIKit.Muted);

            var prog = UIKit.Rect(row.transform, "Progress");
            UIKit.Size(prog.gameObject, 360, 26);
            UIKit.Layout<HorizontalLayoutGroup>(prog.gameObject, 0);
            if (!d.Tracked) UIKit.Bar(prog, 0, UIKit.Track, 26, "Tracking coming soon");
            else if (tier >= d.Tiers.Length && d.Id != "recruit") UIKit.Bar(prog, 1, UIKit.Good, 26, d.Kind == UnlockKind.Title ? "Unlocked" : "Max tier");
            else if (d.Id == "recruit") UIKit.Bar(prog, 1, UIKit.Good, 26, "Unlocked");
            else
            {
                float v = d.Progress(S), next = d.Tiers[tier];
                UIKit.Bar(prog, next <= 0 ? 1 : v / next, UIKit.Amber, 26, d.Tiers.Length > 1
                    ? $"{Fmt(v, d.Unit)} / {Fmt(next, d.Unit)}   for tier {Unlocks.Roman(tier + 1)}"
                    : $"{Fmt(v, d.Unit)} / {Fmt(next, d.Unit)}");
            }

            if (d.Kind == UnlockKind.Ribbon)
                UIKit.Size(UIKit.Label(row.transform, tier > 0 ? $"{Unlocks.Roman(tier)} / {Unlocks.Roman(d.Tiers.Length)}" : $"0 / {Unlocks.Roman(d.Tiers.Length)}", 16,
                    tier > 0 ? UIKit.Text : UIKit.Muted, TextAnchor.MiddleRight).gameObject, 110, 30);
            else if (tier > 0 && S.equippedTitle == d.Id)
                UIKit.Size(UIKit.Label(row.transform, "EQUIPPED", 16, UIKit.Amber, TextAnchor.MiddleCenter).gameObject, 130, 30);
            else if (tier > 0)
                UIKit.GameButton(row.transform, "Equip", () => { S.equippedTitle = d.Id; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(4); }, 130, 40);
            else
                UIKit.Size(UIKit.Label(row.transform, "LOCKED", 16, UIKit.Muted, TextAnchor.MiddleCenter).gameObject, 130, 30);
        }

        // ------------------------------------------------------------------ pieces

        static void Tiles(Transform c, params (string label, string value, Color color)[] tiles)
        {
            var row = UIKit.Row(c, 92, 12);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            foreach (var t in tiles)
            {
                var tile = UIKit.Box(row, "Tile", UIKit.Card);
                UIKit.Size(tile.gameObject, flexW: 1);
                UIKit.Layout<VerticalLayoutGroup>(tile.gameObject, 2, 12);
                UIKit.Label(tile.transform, t.label.ToUpperInvariant(), 14, UIKit.Muted);
                UIKit.Size(UIKit.Label(tile.transform, t.value, 32, t.color).gameObject, h: 40);
            }
        }

        static Transform Card(Transform parent, string title, Color? titleColor = null)
        {
            var card = UIKit.Box(parent, "Card", UIKit.Card);
            UIKit.Size(card.gameObject, flexW: 1);
            UIKit.Layout<VerticalLayoutGroup>(card.gameObject, 6, 14);
            UIKit.Size(UIKit.Label(card.transform, title.ToUpperInvariant(), 18, titleColor ?? UIKit.Text).gameObject, h: 28);
            return card.transform;
        }

        static void KeyValue(Transform parent, string key, string value)
        {
            var row = UIKit.Row(parent, 26, 8);
            UIKit.Size(UIKit.Label(row, key, 16, UIKit.Muted).gameObject, flexW: 1);
            UIKit.Size(UIKit.Label(row, value, 16, UIKit.Text, TextAnchor.MiddleRight).gameObject, flexW: 1);
        }

        static void BarRow(Transform parent, string label, string value, float frac, Color color, float labelWidth = 120, float valueWidth = 70)
        {
            var row = UIKit.Row(parent, 26, 10);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            UIKit.Size(UIKit.Label(row, label, 16, UIKit.Text).gameObject, labelWidth);
            UIKit.Bar(row, frac, color, 14);
            UIKit.Size(UIKit.Label(row, value, 16, UIKit.Text, TextAnchor.MiddleRight).gameObject, valueWidth);
        }

        static string Yield(float kt) => kt >= 1000f ? $"{kt / 1000f:0.00} Mt" : $"{kt:0.##} kt";

        static string Fmt(float v, string unit) => unit switch
        {
            "Mach" => $"Mach {v:0.00}",
            "h" => $"{v:0.0} h",
            "km" => $"{v:N0} km",
            "kt" => $"{v:N0} kt",
            "Mt" => $"{v:0.00} Mt",
            "s" => $"{v:N0} s",
            _ => v.ToString("N0"),
        };

        static string Short(string aircraft)
        {
            if (string.IsNullOrEmpty(aircraft)) return "";
            var parts = aircraft.Split(' ');
            return parts[parts.Length - 1];
        }
    }
}
