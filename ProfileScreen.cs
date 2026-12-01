using System;
using System.Collections.Generic;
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
        const int TabLog = 4, TabMedals = 6, TabCustomise = 7;
        static readonly string[] Tabs = { "Overview", "Aircraft", "Weapons", "Records", "Log", "Challenges", "Medals", "Customise" };

        Stats S => Plugin.Instance.Stats;
        RectTransform _header, _tabRow, _content;
        int _tab;
        SortieRecord _mapSortie;
        bool _confirmPrestige;
        string _confirmRestore;
        int _cmpA, _cmpB = 1, _cmpOpen;
        string _logbook, _missionOpen; // v1.6: open aircraft logbook / mission history
        bool _mapAll;
        int _medalFilter; // 0 all, 1 unlocked, 2 locked, 3 close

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

        float _avatarPoll;
        bool _avatarShown;

        void Update()
        {
            if (BepInEx.UnityInput.Current.GetKeyDown(KeyCode.Escape)) { if (_preview != null) ClosePreview(); else Close(); }
            if (!_avatarShown && (_avatarPoll += Time.unscaledDeltaTime) > 0.5f && _avatarPoll < 15f)
            {
                _avatarPoll = Mathf.Floor(_avatarPoll) + 0.01f;
                if (Avatar.Get() != null) BuildHeader();
            }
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
            UIKit.Size(_header.gameObject, h: 196);
            _tabRow = UIKit.Row(panel, 46, 10);
            _content = UIKit.Rect(panel, "Content");
            UIKit.Size(_content.gameObject, flexH: 1, flexW: 1);

            BuildHeader();
            BuildTabs();
            ShowTab(0);
        }

        static System.Collections.IEnumerator RestoreScroll(RectTransform content, float y)
        {
            yield return null; // let the layout size the new content first
            if (content == null) yield break;
            Canvas.ForceUpdateCanvases();
            var p = content.anchoredPosition;
            content.anchoredPosition = new Vector2(p.x, y);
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
            {
                UIKit.Layout<HorizontalLayoutGroup>(_header.gameObject, 18, 10).childForceExpandWidth = false;
                _header.gameObject.AddComponent<Image>();
            }
            var bc = Banner.For(S);
            _header.GetComponent<Image>().color = new Color(bc.r, bc.g, bc.b, 0.55f);

            string name = PilotName();
            var avatar = UIKit.Box(_header, "Avatar", UIKit.Card);
            UIKit.Size(avatar.gameObject, 150, 150);
            var pic = Avatar.Get();
            if (pic != null) { avatar.sprite = pic; avatar.color = Color.white; _avatarShown = true; }
            else UIKit.Stretch(UIKit.Label(avatar.transform, name.Substring(0, 1).ToUpperInvariant(), 64, UIKit.Text, TextAnchor.MiddleCenter).rectTransform);

            var info = UIKit.Rect(_header, "Info");
            UIKit.Size(info.gameObject, flexW: 1);
            UIKit.Layout<VerticalLayoutGroup>(info.gameObject, 4);
            UIKit.Size(UIKit.Label(info, NameWithCallsign(name, 26), 36, UIKit.Text).gameObject, h: 44);
            int rank = Unlocks.RankIndex(S), pts = Unlocks.RankPoints(S);
            var rankRow = UIKit.Row(info, 26, 10);
            rankRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            rankRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            RankBadge.Draw(rankRow, rank, Unlocks.Ranks.Length);
            var rankLine = UIKit.Label(rankRow, $"{Unlocks.RankLabel(S).ToUpperInvariant()}   ·   {Unlocks.TitleName(S).ToUpperInvariant()}", 20, UIKit.Amber);
            UIKit.Size(rankLine.gameObject, h: 26, flexW: 0);
            rankLine.GetComponent<LayoutElement>().preferredWidth = -1;
            float prog = RankBadge.Progress(S, out var progText);
            ProgressBar(rankRow, prog, 160, 8);
            UIKit.Size(UIKit.Label(rankRow, progText, 14, UIKit.Muted).gameObject, h: 26);
            Tip.Add(rankLine, rank + 1 < Unlocks.Ranks.Length
                ? $"{pts} rank points. {Unlocks.Ranks[rank + 1].name} at {Unlocks.Ranks[rank + 1].points}.\nEarn titles, ribbons, challenges and mastery to rank up."
                : $"{pts} rank points. Highest rank reached: you can prestige in CUSTOMISE.");
            if (!string.IsNullOrEmpty(S.motto))
                UIKit.Size(UIKit.Label(info, $"<i>\"{S.motto}\"</i>", 16, UIKit.Text).gameObject, h: 22);

            // Decorations row: ribbon rack (4 x 2, real ribbon proportions) then the medal case.
            var deco = UIKit.Row(info, 58, 16);
            deco.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var best = Display.Ribbons(S);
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

            var medals = Display.Medals(S);
            foreach (var d in medals)
                Tip.Add(UIKit.Medal(deco, Unlocks.MedalStripes(d), Unlocks.MedalMetal(d), Unlocks.MedalGlyph(d), 34, true), $"{d.Name}\n{d.Description}");
            if (best.Count == 0 && medals.Count == 0)
                UIKit.Size(UIKit.Label(deco, "Earn ribbons and medals in the MEDALS tab.", 15, UIKit.Muted).gameObject, w: 420);
            else if (medals.Count == 0)
                UIKit.Size(UIKit.Label(deco, "Unlock titles to fill your medal case.", 15, UIKit.Muted).gameObject, w: 380);

            var fav = S.aircraft.OrderByDescending(a => a.seconds).FirstOrDefault();
            UIKit.Size(UIKit.Label(info, $"{S.sorties} sorties   ·   {S.flightSeconds / 3600f:0.0} h flown" +
                (fav != null ? $"   ·   Favourite: {fav.name}" : ""), 16, UIKit.Muted).gameObject, h: 24);

            var right = UIKit.Rect(_header, "Right");
            UIKit.Layout<VerticalLayoutGroup>(right.gameObject, 8);
            UIKit.Size(right.gameObject, 260);
            UIKit.GameButton(right, "Close", Close, 260, 46);
            Tip.Add(UIKit.GameButton(right, "Download stat card", SaveCard, 260, 46),
                "Saves a PNG to your Downloads folder and copies it to the clipboard.");
            UIKit.GameButton(right, "Copy summary", CopySummary, 260, 46);
        }

        string NameWithCallsign(string name, int size) =>
            string.IsNullOrEmpty(S.callsign) ? name : $"{name}  <size={size}><color=#E0A030>\"{S.callsign}\"</color></size>";

        static void ProgressBar(Transform parent, float frac, float w, float h)
        {
            var holder = UIKit.Rect(parent, "Progress");
            UIKit.Size(holder.gameObject, w, 26);
            var track = UIKit.Box(holder, "Track", new Color(0f, 0f, 0f, 0.35f));
            var t = track.rectTransform;
            t.anchorMin = new Vector2(0f, 0.5f); t.anchorMax = new Vector2(1f, 0.5f);
            t.sizeDelta = new Vector2(0f, h); t.anchoredPosition = Vector2.zero;
            var fill = UIKit.Box(track.transform, "Fill", UIKit.Amber);
            var f = fill.rectTransform;
            f.anchorMin = Vector2.zero; f.anchorMax = new Vector2(Mathf.Clamp01(frac), 1f);
            f.offsetMin = f.offsetMax = Vector2.zero;
        }

        /// <summary>A short text summary on the clipboard, for Discord and the like.</summary>
        void CopySummary()
        {
            var best = S.aircraft.OrderByDescending(a => a.Xp).FirstOrDefault();
            string kd = (S.deaths == 0 ? S.TotalKills : (float)S.TotalKills / S.deaths).ToString("0.00");
            var lines = new System.Collections.Generic.List<string>
            {
                $"**{PilotName()}**{(string.IsNullOrEmpty(S.callsign) ? "" : $" \"{S.callsign}\"")}, {Unlocks.RankLabel(S)} · {Unlocks.TitleName(S)}",
                $"{S.TotalKills:N0} kills · K/D {kd} · {S.sorties:N0} sorties · {S.flightSeconds / 3600f:0.0} h flown · {S.nukes:N0} nukes",
            };
            if (best != null) lines.Add($"Best aircraft: {best.name} (Mastery {best.Mastery}{(Unlocks.MasteryBadge(best.Mastery) == "" ? "" : ", " + Unlocks.MasteryBadge(best.Mastery).ToLowerInvariant())})");
            lines.Add($"{Unlocks.All.Count(d => S.UnlockedTier(d.Id) > 0)} unlocks · {S.challengesDone} weekly challenges · {S.eventBadges.Count} event badges");
            lines.Add("Pilot Profile for Nuclear Option");
            GUIUtility.systemCopyBuffer = string.Join("\n", lines);
            Plugin.Instance.ShowMessage("Summary copied to the clipboard");
        }

        void SaveCard() => SaveImage("stat-card", "Stat card", () => BuildCard());

        /// <summary>Builds a card on screen, saves it to Downloads as a PNG and copies it to the clipboard.</summary>
        GameObject _preview;
        bool _capturing;

        /// <summary>Shows the card first; DOWNLOAD saves it and copies it to the clipboard.</summary>
        void SaveImage(string prefix, string what, Func<RectTransform> build)
        {
            if (_capturing) return;
            ClosePreview();
            var root = UIKit.Rect(transform, "CardPreview");
            UIKit.Stretch(root);
            root.SetAsLastSibling();
            root.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.85f); // also blocks clicks behind
            _preview = root.gameObject;
            var card = build();
            card.SetParent(root, false);

            var col = UIKit.Rect(root, "Buttons");
            col.anchorMin = col.anchorMax = new Vector2(0f, 0.5f);
            col.pivot = new Vector2(0f, 0.5f);
            col.anchoredPosition = new Vector2(30f, 0f);
            col.sizeDelta = new Vector2(260f, 420f);
            UIKit.Layout<VerticalLayoutGroup>(col.gameObject, 10).childForceExpandHeight = false;
            UIKit.Size(UIKit.Label(col, $"PREVIEW   ·   {what.ToUpperInvariant()}", 18, UIKit.Amber).gameObject, h: 30);
            UIKit.GameButton(col, "Download", () =>
            {
                var dir = CardOutput.Downloads();
                System.IO.Directory.CreateDirectory(dir);
                var file = System.IO.Path.Combine(dir, $"{prefix}-{DateTime.Now:yyyy-MM-dd-HHmmss}.png");
                StartCoroutine(Capture(file, what, card, col.gameObject));
            }, 260, 46);
            if (prefix == "stat-card")
            {
                UIKit.Size(UIKit.Label(col, "STYLE", 14, UIKit.Muted).gameObject, h: 22);
                foreach (var st in new[] { "Full", "Compact", "Aircraft" })
                {
                    string style = st;
                    bool on = Plugin.Instance.CardStyle.Value == style;
                    UIKit.GameButton(col, on ? $"[ {style} ]" : style, () => { Plugin.Instance.CardStyle.Value = style; SaveImage(prefix, what, build); }, 260, 42);
                }
            }
            UIKit.GameButton(col, "Cancel", ClosePreview, 260, 46);
        }

        void ClosePreview()
        {
            if (_preview != null) Destroy(_preview);
            _preview = null;
        }

        System.Collections.IEnumerator Capture(string file, string what, RectTransform card, GameObject buttons)
        {
            _capturing = true;
            var tip = transform.Find("Tooltip");
            if (tip != null) tip.gameObject.SetActive(false);
            buttons.SetActive(false);
            yield return new WaitForEndOfFrame();
            yield return new WaitForEndOfFrame();
            try
            {
                // Crop the screenshot to the card's on-screen rectangle.
                var corners = new Vector3[4];
                card.GetWorldCorners(corners);
                var canvas = card.GetComponentInParent<Canvas>().rootCanvas;
                Camera cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Vector2 lo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                Vector2 hi = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                int x = Mathf.Clamp(Mathf.RoundToInt(lo.x), 0, Screen.width - 1), y = Mathf.Clamp(Mathf.RoundToInt(lo.y), 0, Screen.height - 1);
                int w = Mathf.Clamp(Mathf.RoundToInt(hi.x - lo.x), 1, Screen.width - x), h = Mathf.Clamp(Mathf.RoundToInt(hi.y - lo.y), 1, Screen.height - y);
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                var crop = new Texture2D(w, h, TextureFormat.RGB24, false);
                crop.SetPixels(shot.GetPixels(x, y, w, h));
                crop.Apply();
                System.IO.File.WriteAllBytes(file, crop.EncodeToPNG());
                Destroy(shot);
                Destroy(crop);
                Plugin.Log($"Stat card saved to {file}");
                bool copied = CardOutput.CopyImage(file);
                Plugin.Instance.ShowMessage(copied ? $"{what} saved to Downloads and copied to the clipboard" : $"{what} saved to Downloads");
            }
            catch (Exception e) { Plugin.Instance.ShowMessage($"Couldn't save the {what.ToLowerInvariant()}: {e.Message}"); }
            ClosePreview();
            _capturing = false;
            if (tip != null) tip.gameObject.SetActive(true);
        }

        /// <summary>A share-sized (1200 x 630) card drawn on top of the screen for capture.</summary>
        RectTransform BuildCard(string style = null)
        {
            style = style ?? Plugin.Instance.CardStyle.Value;
            var focus = style == "Aircraft"
                ? S.aircraft.Find(a => a.name == _logbook) ?? S.aircraft.OrderByDescending(a => a.Xp).FirstOrDefault() : null;
            bool compact = style == "Compact";
            var bc = Banner.For(S);
            var card = UIKit.Box(transform, "StatCard", new Color(bc.r * 0.55f + 0.1f, bc.g * 0.55f + 0.1f, bc.b * 0.55f + 0.1f, 1f)).rectTransform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(compact ? 900 : 1200, 630);
            card.SetAsLastSibling();
            var v = UIKit.Layout<VerticalLayoutGroup>(card.gameObject, 18, 36);
            v.childForceExpandHeight = false;
            // Height follows the content, so there's no empty band at the bottom.
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var top = UIKit.Row(card, compact ? 170 : 230, 30);
            top.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var av = UIKit.Box(top, "Avatar", UIKit.Card);
            UIKit.Size(av.gameObject, compact ? 160 : 220, compact ? 160 : 220);
            var pic = Avatar.Get();
            string name = PilotName();
            if (pic != null) { av.sprite = pic; av.color = Color.white; }
            else UIKit.Stretch(UIKit.Label(av.transform, name.Substring(0, 1).ToUpperInvariant(), 96, UIKit.Text, TextAnchor.MiddleCenter).rectTransform);

            var info = UIKit.Rect(top, "Info");
            UIKit.Size(info.gameObject, flexW: 1);
            var iv = UIKit.Layout<VerticalLayoutGroup>(info.gameObject, 8);
            iv.childForceExpandHeight = false;
            UIKit.Size(UIKit.Label(info, NameWithCallsign(name, 36), 54, Color.white).gameObject, h: 62);
            var cr = UIKit.Row(info, 32, 12);
            cr.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            cr.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            RankBadge.Draw(cr, Unlocks.RankIndex(S), Unlocks.Ranks.Length, 50, 30);
            UIKit.Size(UIKit.Label(cr, $"{Unlocks.RankLabel(S).ToUpperInvariant()}   ·   {Unlocks.TitleName(S).ToUpperInvariant()}", 26, UIKit.Amber).gameObject, h: 32, flexW: 1);
            var ace = S.aircraft.OrderByDescending(a => a.Xp).FirstOrDefault();
            if (ace != null && focus == null && !compact)
                UIKit.Size(UIKit.Label(info, $"Best aircraft: {ace.name}   ·   Mastery {ace.Mastery}" +
                    (Unlocks.MasteryBadge(ace.Mastery) == "" ? "" : $"   ·   {Unlocks.MasteryBadge(ace.Mastery)}"), 20, Unlocks.MasteryColor(Math.Max(3, ace.Mastery))).gameObject, h: 26);
            if (!string.IsNullOrEmpty(S.motto)) UIKit.Size(UIKit.Label(info, $"<i>\"{S.motto}\"</i>", 22, UIKit.Text).gameObject, h: 28);

            if (!compact && focus == null)
            {
            var deco = UIKit.Row(info, 72, 18);
            deco.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            deco.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var rack = UIKit.Rect(deco, "Rack");
            UIKit.Size(rack.gameObject, 4 * 64 + 3 * 4, 2 * 21 + 4);
            var grid = rack.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(64, 21);
            grid.spacing = new Vector2(4, 4);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            foreach (var d in Display.Ribbons(S)) UIKit.Ribbon(rack, d.Stripes, S.UnlockedTier(d.Id), 64, 21);
            // Top 3 achievements: your best medals, named.
            foreach (var d in Display.Medals(S).Take(3))
            {
                var m = UIKit.Rect(deco, "Achievement");
                UIKit.Size(m.gameObject, 190, 72);
                var mh = UIKit.Layout<HorizontalLayoutGroup>(m.gameObject, 8);
                mh.childForceExpandWidth = false; mh.childAlignment = TextAnchor.MiddleLeft;
                UIKit.Medal(m, Unlocks.MedalStripes(d), Unlocks.MedalMetal(d), Unlocks.MedalGlyph(d), 42, true);
                UIKit.Size(UIKit.Label(m, d.Name, 16, Color.white).gameObject, w: 130, h: 60);
            }
            }

            if (focus != null) AircraftCardBody(card, focus);
            var tiles = UIKit.Row(card, compact ? 120 : 150, 16);
            tiles.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            IEnumerable<(string, string)> items = focus != null ? AircraftTiles(focus) : Showcase.For(S).Select(t => (t.label, t.value));
            foreach (var (label, value) in items)
            {
                var t = UIKit.Box(tiles, "Tile", new Color(0, 0, 0, 0.35f));
                UIKit.Size(t.gameObject, flexW: 1);
                UIKit.Layout<VerticalLayoutGroup>(t.gameObject, 4, 18);
                UIKit.Label(t.transform, label.ToUpperInvariant(), 18, UIKit.Muted);
                UIKit.Size(UIKit.Label(t.transform, value, compact ? 36 : 44, Color.white).gameObject, h: 56);
            }

            var foot = UIKit.Row(card, 30, 10);
            UIKit.Size(UIKit.Label(foot, $"{S.sorties} sorties   ·   {S.flightSeconds / 3600f:0.0} h flown   ·   {Unlocks.RankPoints(S)} rank points", 18, UIKit.Text).gameObject, flexW: 1);
            UIKit.Size(UIKit.Label(foot, "PILOT PROFILE   ·   NUCLEAR OPTION", 18, UIKit.Muted, TextAnchor.MiddleRight).gameObject, flexW: 1);
            return card;
        }

        static (string, string)[] AircraftTiles(AircraftStats a) => new[]
        {
            ("Kills", a.kills.ToString("N0")),
            ("K/D", (a.deaths == 0 ? a.kills : (float)a.kills / a.deaths).ToString("0.00")),
            ("Hours", $"{a.seconds / 3600f:0.0}"),
            ("Mastery", a.Mastery.ToString()),
        };

        static void AircraftCardBody(Transform card, AircraftStats a)
        {
            var ab = UIKit.Box(card, "Aircraft", new Color(0, 0, 0, 0.35f));
            UIKit.Layout<VerticalLayoutGroup>(ab.gameObject, 4, 18);
            UIKit.Size(UIKit.Label(ab.transform, a.name.ToUpperInvariant(), 40, UIKit.Amber).gameObject, h: 50);
            var tw = a.weaponKills.OrderByDescending(e => e.count).FirstOrDefault();
            string badge = Unlocks.MasteryBadge(a.Mastery);
            UIKit.Size(UIKit.Label(ab.transform, $"{a.sorties:N0} sorties   ·   {(a.sorties == 0 ? 0 : 100 * a.survived / a.sorties)}% survived   ·   Top speed {a.topSpeed * 3.6f:N0} km/h" +
                (tw != null ? $"   ·   Top weapon: {Short(tw.key)} ({tw.count})" : "") + (badge != "" ? $"   ·   {badge}" : ""), 20, UIKit.Text).gameObject, h: 28);
        }

        /// <summary>A shareable picture of one sortie (CARD in the LOG sortie log).</summary>
        RectTransform BuildSortieCard(SortieRecord r)
        {
            var bc = Banner.For(S);
            var card = UIKit.Box(transform, "SortieCard", new Color(bc.r * 0.55f + 0.1f, bc.g * 0.55f + 0.1f, bc.b * 0.55f + 0.1f, 1f)).rectTransform;
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(1200, 630);
            card.SetAsLastSibling();
            var v = UIKit.Layout<VerticalLayoutGroup>(card.gameObject, 12, 32);
            v.childForceExpandHeight = false;
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            UIKit.Size(UIKit.Label(card, NameWithCallsign(PilotName(), 30), 44, Color.white).gameObject, h: 54);
            var cr = UIKit.Row(card, 32, 12);
            cr.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            cr.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            RankBadge.Draw(cr, Unlocks.RankIndex(S), Unlocks.Ranks.Length, 50, 30);
            UIKit.Size(UIKit.Label(cr, $"{Unlocks.RankLabel(S).ToUpperInvariant()}   ·   {Unlocks.TitleName(S).ToUpperInvariant()}", 24, UIKit.Amber).gameObject, h: 32, flexW: 1);
            UIKit.Size(UIKit.Label(card, $"SORTIE REPORT   ·   {When(r.endedUtc)}", 20, UIKit.Muted).gameObject, h: 28);
            UIKit.Size(UIKit.Label(card, r.aircraft + (string.IsNullOrEmpty(r.side) ? "" : $" for {r.side}") +
                (string.IsNullOrEmpty(r.mission) ? "" : $"   ·   {r.mission}") + (string.IsNullOrEmpty(r.result) ? "" : $"   ·   {r.result}"), 26, Color.white).gameObject, h: 34);

            string outcome = r.died ? "Lost" : "Returned";
            CardTiles(card, 120, 38, new[]
            {
                ("Kills", r.kills.ToString("N0")),
                ("Time in the air", $"{r.seconds / 60f:0} min"),
                ("Distance", $"{r.meters / 1000f:N0} km"),
                ("Top speed", $"{r.topSpeed * 3.6f:N0} km/h"),
                ("Outcome", outcome),
            });
            if (r.died && !string.IsNullOrEmpty(r.deathCause))
                UIKit.Size(UIKit.Label(card, $"Lost to: {r.deathCause}", 18, UIKit.Text).gameObject, h: 26);
            if (r.records != null && r.records.Count > 0)
                UIKit.Size(UIKit.Label(card, "Records beaten: " + string.Join(", ", r.records), 18, UIKit.Amber).gameObject, h: 26);
            if (Pack.Decode(r.path).Count >= 4) DrawMap(card, new List<SortieRecord> { r }, 1136, 360, true, out _);

            var foot = UIKit.Row(card, 30, 10);
            UIKit.Size(UIKit.Label(foot, $"{S.sorties} career sorties   ·   {S.TotalKills:N0} career kills", 18, UIKit.Text).gameObject, flexW: 1);
            UIKit.Size(UIKit.Label(foot, "PILOT PROFILE   ·   NUCLEAR OPTION", 18, UIKit.Muted, TextAnchor.MiddleRight).gameObject, flexW: 1);
            return card;
        }

        static void CardTiles(Transform card, float h, int valueSize, IEnumerable<(string label, string value)> items)
        {
            var tiles = UIKit.Row(card, h, 16);
            tiles.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            foreach (var (label, value) in items)
            {
                var t = UIKit.Box(tiles, "Tile", new Color(0, 0, 0, 0.35f));
                UIKit.Size(t.gameObject, flexW: 1);
                UIKit.Layout<VerticalLayoutGroup>(t.gameObject, 4, 16);
                UIKit.Label(t.transform, label.ToUpperInvariant(), 16, UIKit.Muted);
                UIKit.Size(UIKit.Label(t.transform, value, valueSize, Color.white).gameObject, h: valueSize + 10);
            }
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
                UIKit.GameButton(_tabRow, label, () => ShowTab(idx), 172, 46);
            }
        }

        void ShowTab(int i)
        {
            // Rebuilding the same tab (Show, Equip, customise picks) keeps the scroll position.
            float keepY = -1f;
            if (i == _tab)
            {
                var old = _content.GetComponentInChildren<ScrollRect>();
                if (old != null) keepY = old.content.anchoredPosition.y;
            }
            _tab = i;
            BuildTabs();
            Clear(_content);
            var c = UIKit.Scroll(_content, 12);
            if (keepY > 0f) StartCoroutine(RestoreScroll(c, keepY));
            switch (i)
            {
                case 0: Overview(c); break;
                case 1: Aircraft(c); break;
                case 2: Weapons(c); break;
                case 3: Records(c); break;
                case 4: Log(c); break;
                case 5: ChallengesTab(c); break;
                case 7: Customise(c); break;
                default: Medals(c); break;
            }
        }

        // ------------------------------------------------------------------ overview

        void Overview(Transform c)
        {
            Tiles(c, Showcase.For(S).Select(t => (t.label, t.value, UIKit.Amber)).ToArray());
            Tiles(c, ("Kills", S.TotalKills.ToString("N0"), UIKit.Text), ("Deaths", S.deaths.ToString("N0"), UIKit.Text),
                     ("Sorties", S.sorties.ToString("N0"), UIKit.Text), ("Rank points", Unlocks.RankPoints(S).ToString("N0"), UIKit.Text));
            var sess = Plugin.Instance.Session;
            if (sess != null && sess.Sorties(S) > 0)
                UIKit.Size(UIKit.Label(Card(c, "This session"), sess.Line(S), 16, UIKit.Text).gameObject, h: 24);
            var tw = WeeklyRecap.ThisWeek(S);
            {
                var wc = Card(c, $"This week so far ({tw.key})");
                UIKit.Size(UIKit.Label(wc, WeeklyRecap.Line(tw, WeeklyRecap.DaysSoFar), 16, UIKit.Text).gameObject, h: 24);
                if (tw.best != null && tw.best.kills > 0)
                    UIKit.Size(UIKit.Label(wc, $"Best sortie: {tw.best.kills} kills in the {tw.best.aircraft}{(tw.best.died ? "" : ", made it home")}", 15, UIKit.Muted).gameObject, h: 22);
            }
            var lw = WeeklyRecap.LastWeek(S);
            if (lw.sorties > 0 || lw.hours >= 0.05f)
            {
                var wc = Card(c, $"Last week ({lw.key})");
                UIKit.Size(UIKit.Label(wc, WeeklyRecap.Line(lw), 16, UIKit.Text).gameObject, h: 24);
                if (lw.best != null && lw.best.kills > 0)
                    UIKit.Size(UIKit.Label(wc, $"Best sortie: {lw.best.kills} kills in the {lw.best.aircraft}{(lw.best.died ? "" : ", made it home")}", 15, UIKit.Muted).gameObject, h: 22);
            }
            Tiles(c, ("Flight time", $"{S.flightSeconds / 3600f:0.0} h", UIKit.Text), ("Distance", $"{S.metersFlown / 1000f:N0} km", UIKit.Text),
                     ("Top speed", $"{S.topSpeed * 3.6f:N0} km/h", UIKit.Text), ("Nukes", S.nukes.ToString("N0"), UIKit.Amber));

            ClosestCard(c);
            TrendsCard(c);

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
                UIKit.Label(b.transform, $"{r.kills} {(r.kills == 1 ? "kill" : "kills")}", 16, UIKit.Text, TextAnchor.MiddleCenter);
                UIKit.Label(b.transform, Short(r.aircraft), 12, UIKit.Text, TextAnchor.MiddleCenter);
            }
            UIKit.Label(recent, "Green: returned with kills   Grey: returned   Red: lost", 13, UIKit.Muted);
        }

        /// <summary>How far to the next tier (0-1), or -1 when there's nothing left to unlock or it's secret.</summary>
        float NextFrac(UnlockDef d)
        {
            if (!d.Tracked || d.Id == "recruit") return -1f;
            int tier = S.UnlockedTier(d.Id);
            if (tier >= d.Tiers.Length || (d.Hidden && tier == 0)) return -1f;
            float next = d.Tiers[tier];
            if (next <= 0) return -1f;
            try { return Mathf.Clamp01(d.Progress(S) / next); } catch { return -1f; }
        }

        void ClosestCard(Transform c)
        {
            var near = Unlocks.All.Select(d => (d, f: NextFrac(d))).Where(x => x.f >= 0f && x.f < 1f)
                .OrderByDescending(x => x.f).Take(3).ToList();
            if (near.Count == 0) return;
            var cc = Card(c, "Closest to unlocking");
            foreach (var (d, f) in near)
            {
                int tier = S.UnlockedTier(d.Id);
                string what = d.Kind == UnlockKind.Ribbon ? $"{d.Name} {Unlocks.Roman(tier + 1)}" : d.Name;
                BarRow(cc, what, $"{Fmt(d.Progress(S), d.Unit)} / {Fmt(d.Tiers[tier], d.Unit)}", f, UIKit.Amber, 260, 220);
                UIKit.Size(UIKit.Label(cc, d.Description, 13, UIKit.Muted).gameObject, h: 18);
            }
        }

        /// <summary>This month so far against last month, from the daily totals.</summary>
        void TrendsCard(Transform c)
        {
            var now = DateTime.Now;
            (int k, int d, int s, float h) Sum(DateTime m)
            {
                string key = m.ToString("yyyy-MM");
                int k = 0, d = 0, s = 0; float h = 0;
                foreach (var day in S.days)
                    if (day.date != null && day.date.StartsWith(key)) { k += day.kills; d += day.deaths; s += day.sorties; h += day.seconds / 3600f; }
                return (k, d, s, h);
            }
            var a = Sum(now);
            var b = Sum(now.AddMonths(-1));
            if (a.s == 0 && b.s == 0) return;
            var tc = Card(c, $"Trends   ·   {now:MMMM} so far against {now.AddMonths(-1):MMMM}");
            float Kd((int k, int d, int s, float h) x) => x.d == 0 ? x.k : (float)x.k / x.d;
            float Kph((int k, int d, int s, float h) x) => x.h < 0.05f ? 0f : x.k / x.h;
            float Surv((int k, int d, int s, float h) x) => x.s == 0 ? 0f : 100f * Math.Max(0, x.s - x.d) / x.s;
            void Trend(string label, float now_, float last, string fmt, string unit, bool have)
            {
                string change = "";
                if (have && b.s > 0)
                {
                    float diff = now_ - last;
                    change = Math.Abs(diff) < 0.005f ? "   ·   <color=#9AA0A6>no change</color>"
                        : diff > 0 ? $"   ·   <color=#6FCF6F>up {diff.ToString(fmt)}{unit}</color>"
                        : $"   ·   <color=#E06060>down {(-diff).ToString(fmt)}{unit}</color>";
                }
                KeyValue(tc, label, $"{(have ? now_.ToString(fmt) + unit : "-")}   (last month {(b.s > 0 ? last.ToString(fmt) + unit : "-")}){change}");
            }
            Trend("K/D", Kd(a), Kd(b), "0.00", "", a.s > 0);
            Trend("Kills per hour", Kph(a), Kph(b), "0.0", "", a.s > 0);
            Trend("Survival rate", Surv(a), Surv(b), "0", "%", a.s > 0);
            Trend("Sorties", a.s, b.s, "0", "", true);
            if (b.s == 0) UIKit.Size(UIKit.Label(tc, "Fly in two months in a row to see how you're trending.", 13, UIKit.Muted).gameObject, h: 18);
        }

        // ------------------------------------------------------------------ aircraft

        void Aircraft(Transform c)
        {
            if (_logbook != null)
            {
                var la = S.aircraft.Find(a => a.name == _logbook);
                if (la != null) { Logbook(c, la); return; }
                _logbook = null;
            }
            var unflown = AllAircraftNames().Where(n => !S.aircraft.Exists(a => a.name == n)).ToList();
            int total = S.aircraft.Count + unflown.Count;
            UIKit.Size(UIKit.Label(c, $"{S.aircraft.Count} of {total} aircraft flown", 16, UIKit.Muted).gameObject, h: 24);
            if (S.aircraft.Count >= 2) Compare(c);
            if (S.aircraft.Count == 0 && unflown.Count == 0) { UIKit.Label(c, "No aircraft flown yet.", 18, UIKit.Muted); return; }
            var grid = UIKit.Rect(c, "Hangar");
            var g = grid.gameObject.AddComponent<GridLayoutGroup>();
            g.cellSize = new Vector2(340, 364);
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
                var tw = a.weaponKills.OrderByDescending(e => e.count).ToList();
                KeyValue(card.transform, "Top weapon", tw.Count == 0 ? "-" : $"{Short(tw[0].key)} ({tw[0].count})");
                if (tw.Count > 0) Tip.Add(card, "Kills by weapon in this aircraft:\n" + string.Join("\n", tw.Take(5).Select(e => $"{e.key}: {e.count}")));
                MasteryBar(card.transform, a);
                var badge = Unlocks.MasteryBadge(a.Mastery);
                if (badge != "")
                {
                    // A solid metal-coloured chip with dark text: readable on both the normal and the amber "most flown" card.
                    var brow = UIKit.Row(card.transform, 26, 0);
                    brow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                    var chip = UIKit.Box(brow, "Badge", Unlocks.MasteryColor(a.Mastery));
                    UIKit.Size(chip.gameObject, a.Mastery >= 10 ? 300 : 170, 26);
                    var t = UIKit.Label(chip.transform, badge.ToUpperInvariant() + (a.Mastery >= 10 ? "   ·   TITLE UNLOCKED" : ""), 15, new Color(0.08f, 0.08f, 0.09f), TextAnchor.MiddleCenter);
                    UIKit.Stretch(t.rectTransform);
                }
                var nm = a.name;
                UIKit.GameButton(card.transform, "Logbook", () => { _logbook = nm; _tab = -1; ShowTab(1); }, 316, 36);
            }
            foreach (var n in unflown)
            {
                var card = UIKit.Box(grid, "Card", UIKit.CardDim);
                UIKit.Layout<VerticalLayoutGroup>(card.gameObject, 2, 12);
                UIKit.Size(UIKit.Label(card.transform, n, 22, UIKit.Muted).gameObject, h: 30);
                UIKit.Label(card.transform, "Not flown yet", 16, UIKit.Muted);
            }
        }

        /// <summary>One aircraft's own page: everything you've done in it.</summary>
        void Logbook(Transform c, AircraftStats a)
        {
            var top = UIKit.Row(c, 46, 10);
            top.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.GameButton(top, "Back to hangar", () => { _logbook = null; _tab = -1; ShowTab(1); }, 260, 42);
            Tip.Add(UIKit.GameButton(top, "Aircraft stat card", () => SaveImage("aircraft-card", "Aircraft card", () => BuildCard("Aircraft")), 300, 42),
                "Saves a stat card for this aircraft to Downloads and copies it to the clipboard.");
            UIKit.Size(UIKit.Label(c, $"{a.name.ToUpperInvariant()}   ·   LOGBOOK", 30, UIKit.Amber).gameObject, h: 42);
            float kd = a.deaths == 0 ? a.kills : (float)a.kills / a.deaths;
            Tiles(c, ("Sorties", a.sorties.ToString("N0"), UIKit.Text), ("Flight time", $"{a.seconds / 3600f:0.0} h", UIKit.Text),
                     ("Kills", a.kills.ToString("N0"), UIKit.Amber), ("Deaths", a.deaths.ToString("N0"), UIKit.Text));
            Tiles(c, ("K/D", kd.ToString("0.00"), UIKit.Text),
                     ("Kills per hour", a.seconds < 60f ? "-" : (a.kills / (a.seconds / 3600f)).ToString("0.0"), UIKit.Text),
                     ("Survived", a.sorties == 0 ? "-" : $"{100 * a.survived / a.sorties}%", UIKit.Text),
                     ("Top speed", $"{a.topSpeed * 3.6f:N0} km/h", UIKit.Text));

            var mc = Card(c, "Mastery");
            MasteryBar(mc, a);
            string badge = Unlocks.MasteryBadge(a.Mastery);
            UIKit.Size(UIKit.Label(mc, badge == "" ? "Bronze wings at Mastery 3, silver at 6 and gold at 10." : $"{badge} earned." +
                (a.Mastery >= 10 ? $" \"{a.name} Master\" title unlocked." : ""), 14, UIKit.Muted).gameObject, h: 20);

            var wk = Card(c, "Kills by weapon");
            var weapons = a.weaponKills.OrderByDescending(e => e.count).ToList();
            if (weapons.Count == 0) UIKit.Label(wk, "No weapon kills in this aircraft yet.", 16, UIKit.Muted);
            int wmax = weapons.Count > 0 ? Math.Max(1, weapons[0].count) : 1;
            foreach (var e in weapons) BarRow(wk, e.key, e.count.ToString("N0"), (float)e.count / wmax, UIKit.Amber, 320);

            var mine = S.recentSorties.Where(r => r.aircraft == a.name).ToList();
            var best = mine.OrderByDescending(r => r.kills).ThenBy(r => r.died).FirstOrDefault();
            var bc = Card(c, "Best recent sortie");
            if (best == null) UIKit.Label(bc, "No sorties in this aircraft among your last 50.", 16, UIKit.Muted);
            else
            {
                KeyValue(bc, $"{When(best.endedUtc)}{(string.IsNullOrEmpty(best.mission) ? "" : "   ·   " + best.mission)}",
                    $"{best.kills} kills   ·   {best.seconds / 60f:0} min   ·   {(best.died ? "Lost" : "Returned")}");
                var bb = best;
                var brow = UIKit.Row(bc, 40, 10);
                brow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.GameButton(brow, "Sortie card", () => SaveImage("sortie-card", "Sortie card", () => BuildSortieCard(bb)), 220, 38);
                if (!string.IsNullOrEmpty(best.path)) FlightMapCard(c, best);
            }

            var rc = Card(c, $"Recent sorties in the {a.name}");
            if (mine.Count == 0) UIKit.Label(rc, "None among your last 50 sorties.", 16, UIKit.Muted);
            foreach (var r in Enumerable.Reverse(mine).Take(10))
                KeyValue(rc, When(r.endedUtc), $"{r.kills} kills   ·   {r.seconds / 60f:0} min   ·   {(r.died ? "Lost" : "Returned")}" +
                    (string.IsNullOrEmpty(r.result) ? "" : $"   ·   {r.result}"));
        }

        void MasteryBar(Transform parent, AircraftStats a)
        {
            var (lvl, xp, lo, hi, max) = MasteryInfo(a);
            BarRow(parent, $"Mastery {lvl}", max ? "MAX" : $"{xp - lo:N0} / {hi - lo:N0} XP",
                max ? 1f : (float)(xp - lo) / Math.Max(1, hi - lo), UIKit.Amber, 110, 160);
        }

        static (int lvl, int xp, int lo, int hi, bool max) MasteryInfo(AircraftStats a)
        {
            int lvl = a.Mastery, xp = a.Xp;
            bool max = lvl >= AircraftStats.MasteryXp.Length;
            int lo = lvl == 0 ? 0 : AircraftStats.MasteryXp[lvl - 1];
            int hi = max ? lo : AircraftStats.MasteryXp[lvl];
            return (lvl, xp, lo, hi, max);
        }

        // ------------------------------------------------------------------ log

        void Log(Transform c)
        {
            Tiles(c, ("Kill streak", $"{S.killStreak}", UIKit.Amber), ("Best streak", $"{S.bestKillStreak}", UIKit.Amber),
                     ("Best multi-kill", S.bestMultiKill <= 1 ? "-" : $"{S.bestMultiKill}x", UIKit.Text),
                     ("Sorties survived", S.sortiesSurvived.ToString("N0"), UIKit.Text));
            UIKit.Size(UIKit.Label(c, "Kill streak: kills since your last death. Multi-kill: kills less than 8 s apart. Older sorties aren't included.", 14, UIKit.Muted).gameObject, h: 22);

            var last = Enumerable.Range(0, 30).Select(i => DateTime.Now.Date.AddDays(i - 29)).ToList();
            DayStat For(DateTime d) => S.days.Find(x => x.date == d.ToString("yyyy-MM-dd")) ?? new DayStat();
            var two = UIKit.Row(c, 250, 12);
            ((HorizontalLayoutGroup)two.GetComponent<HorizontalLayoutGroup>()).childForceExpandWidth = true;
            Chart(Card(two, "Kills per day (30 days)"),
                last.Select(d => ((float)For(d).kills, $"{d:d MMM}: {For(d).kills} kills, {For(d).deaths} deaths")).ToList(), UIKit.Amber, "kills");
            Chart(Card(two, "Flight time per day (30 days)"),
                last.Select(d => (For(d).seconds / 60f, $"{d:d MMM}: {For(d).seconds / 60f:0} min, {For(d).meters / 1000f:N0} km, {For(d).sorties} sorties")).ToList(), UIKit.Good, "min");

            var rv = Card(c, "Rivals");
            var prey = S.killsByUnit.OrderByDescending(e => e.count).FirstOrDefault();
            KeyValue(rv, "Nemesis (killed you most)", S.Nemesis == "" ? "None yet (needs 2 deaths to one type)"
                : $"{S.Nemesis}   ·   {S.deathsByKiller.Find(e => e.key == S.Nemesis).count} deaths");
            KeyValue(rv, "Favourite prey", prey == null ? "-" : $"{prey.key}   ·   {prey.count:N0} kills");
            KeyValue(rv, "Payback kills (your nemesis type)", S.revengeKills.ToString("N0"));
            var killers = S.deathsByKiller.OrderByDescending(e => e.count).Take(5).ToList();
            int kmax = killers.Count > 0 ? killers[0].count : 1;
            foreach (var e in killers) BarRow(rv, e.key, $"{e.count} deaths", (float)e.count / kmax, UIKit.Bad, 220);

            var dc = Card(c, "How you died");
            var causes = S.deathsByCause.OrderByDescending(e => e.count).ToList();
            if (causes.Count == 0) UIKit.Label(dc, "No deaths recorded yet.", 16, UIKit.Muted);
            int dmax = causes.Count > 0 ? causes[0].count : 1;
            foreach (var e in causes) BarRow(dc, e.key, e.count.ToString("N0"), (float)e.count / dmax, UIKit.Bad, 220);

            var mrow = UIKit.Row(c, 44, 10);
            mrow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            Tip.Add(UIKit.GameButton(mrow, _mapAll ? "[ All sorties map ]" : "All sorties map", () => { _mapAll = !_mapAll; ShowTab(TabLog); }, 300, 40),
                "Your last 10 recorded sorties on one map: where you fight and where you get shot down.");
            if (_mapAll) AllMapCard(c);
            if (_mapSortie != null) FlightMapCard(c, _mapSortie);
            var log = Card(c, "Sortie log (last 50)");
            if (S.recentSorties.Count == 0) UIKit.Label(log, "Fly a sortie to start your log.", 16, UIKit.Muted);
            foreach (var r in Enumerable.Reverse(S.recentSorties).Take(50))
            {
                string outcome = r.died ? "Lost" + (string.IsNullOrEmpty(r.deathCause) ? "" : $" ({r.deathCause})") : "Returned";
                string mission = string.IsNullOrEmpty(r.mission) ? "" : r.mission + "   ·   ";
                string detail = $"{mission}{r.kills} kills   ·   {r.seconds / 60f:0} min   ·   {outcome}" + (string.IsNullOrEmpty(r.result) ? "" : $"   ·   {r.result}");
                var row = UIKit.Row(log, 34, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.Size(UIKit.Label(row, $"{When(r.endedUtc)}   ·   {r.aircraft}", 16, UIKit.Text).gameObject, flexW: 1);
                UIKit.Size(UIKit.Label(row, detail, 16, UIKit.Text, TextAnchor.MiddleRight).gameObject, flexW: 2);
                var rr = r;
                if (string.IsNullOrEmpty(r.path)) UIKit.Size(UIKit.Rect(row, "NoMap").gameObject, 90, 32);
                else UIKit.GameButton(row, rr == _mapSortie ? "[ MAP ]" : "MAP", () => { _mapSortie = rr == _mapSortie ? null : rr; ShowTab(TabLog); }, 90, 32);
                Tip.Add(UIKit.GameButton(row, "Card", () => SaveImage("sortie-card", "Sortie card", () => BuildSortieCard(rr)), 90, 32),
                    "Saves a picture of this sortie to Downloads and copies it to the clipboard.");
            }
        }

        /// <summary>Simple bar chart: one column per value, hover a bar for its label.</summary>
        void Chart(Transform card, System.Collections.Generic.List<(float v, string tip)> data, Color col, string unit)
        {
            float max = Math.Max(1f, data.Max(d => d.v));
            var row = UIKit.Rect(card, "Chart");
            UIKit.Size(row.gameObject, h: 160);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 3;
            h.childAlignment = TextAnchor.LowerLeft;
            h.childControlHeight = true; h.childControlWidth = true;
            h.childForceExpandHeight = false; h.childForceExpandWidth = true;
            foreach (var (v, tip) in data)
            {
                var b = UIKit.Box(row, "Bar", v > 0 ? col : UIKit.CardDim);
                UIKit.Size(b.gameObject, h: Math.Max(3f, 155f * v / max), flexW: 1);
                Tip.Add(b, tip);
            }
            UIKit.Label(card, $"Peak {max:0} {unit}   ·   hover a bar for the day", 13, UIKit.Muted);
        }

        // ------------------------------------------------------------------ challenges

        void ChallengesTab(Transform c)
        {
            foreach (var t in Challenges.Update(S)) Plugin.Log(t);
            var left = Challenges.TimeLeft();
            UIKit.Size(UIKit.Label(c, $"Week {S.challengeWeek}   ·   new challenges in {(int)left.TotalDays}d {left.Hours}h   ·   " +
                $"{S.challengesDone} completed all time   ·   {S.cleanWeeks} clean sweeps", 16, UIKit.Muted).gameObject, h: 24);
            var dl = Challenges.DayLeft();
            var daily = Card(c, $"Today's challenge   ·   resets in {dl.Hours}h {dl.Minutes}m", UIKit.Amber);
            if (S.daily != null)
            {
                var dd = Challenges.Get(S.daily.id);
                float dp = Math.Min(Challenges.Progress(S, S.daily), S.daily.target);
                string du = dd == null || dd.Unit == "" ? "" : " " + dd.Unit;
                BarRow(daily, Challenges.Describe(S.daily), S.daily.done ? "DONE" : $"{dp:0.#} / {S.daily.target:0.#}{du}",
                    S.daily.done ? 1f : dp / Math.Max(0.01f, S.daily.target), S.daily.done ? UIKit.Good : UIKit.Amber, 420, 220);
            }
            UIKit.Label(daily, $"Streak {S.dailyStreak} day{(S.dailyStreak == 1 ? "" : "s")}   ·   Best {S.bestDailyStreak}   ·   {S.dailyDone} completed all time", 13, UIKit.Muted);

            EventCard(c);
            var card = Card(c, "This week's challenges", UIKit.Amber);
            for (int i = 0; i < S.challenges.Count; i++)
            {
                var ch = S.challenges[i];
                var d = Challenges.Get(ch.id);
                float p = Math.Min(Challenges.Progress(S, ch), ch.target);
                string unit = d == null || d.Unit == "" ? "" : " " + d.Unit;
                BarRow(card, $"{Challenges.Difficulty[Math.Min(i, 2)]}: {Challenges.Describe(ch)}", ch.done ? "DONE" : $"{p:0.#} / {ch.target:0.#}{unit}",
                    ch.done ? 1f : p / Math.Max(0.01f, ch.target), ch.done ? UIKit.Good : UIKit.Amber, 420, 220);
            }
            UIKit.Label(card, "Progress counts from the start of the week. Free Flight counts for flight challenges only.", 13, UIKit.Muted);

            var m = Card(c, "Aircraft mastery");
            UIKit.Label(m, "XP = 10 per kill + 1 per minute flown + 15 per sortie survived. Rewards: bronze wings at level 3, silver at 6, " +
                "gold at 10 plus an aircraft title you can equip. Wings add rank points (1 / 3 / 7).", 13, UIKit.Muted);
            if (S.aircraft.Count == 0) UIKit.Label(m, "Fly something to start earning mastery.", 16, UIKit.Muted);
            foreach (var a in S.aircraft.OrderByDescending(a => a.Xp))
            {
                var (lvl, xp, lo, hi, max) = MasteryInfo(a);
                BarRow(m, $"{a.name}   ·   Level {lvl}", max ? $"{xp:N0} XP   ·   Max level" : $"{xp:N0} XP   ·   {hi - xp:N0} to Level {lvl + 1}",
                    max ? 1f : (float)(xp - lo) / Math.Max(1, hi - lo), Unlocks.MasteryColor(lvl), 320, 320);
                if (lvl >= 10)
                {
                    string id = Unlocks.MasteryTitlePrefix + a.name;
                    var row = UIKit.Row(m, 40, 10);
                    UIKit.Size(UIKit.Label(row, $"Title: {a.name} Master", 16, UIKit.Amber).gameObject, flexW: 1);
                    if (S.equippedTitle == id) UIKit.Size(UIKit.Label(row, "EQUIPPED", 16, UIKit.Good).gameObject, w: 130);
                    else UIKit.GameButton(row, "Equip", () => { S.equippedTitle = id; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(_tab); }, 130, 40);
                }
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
                "Older kills aren't split by weapon.", 14, UIKit.Muted).gameObject, h: 40);
            if (ws.Count == 0) { UIKit.Label(c, "Fire something to start your weapon record.", 18, UIKit.Muted); return; }
            var card = Card(c, "By weapon");
            int max = Math.Max(1, ws.Max(w => w.kills));
            foreach (var w in ws)
            {
                string detail = w.kind == "gun" ? $"{w.kills} kills   ·   {w.hits:N0} hits"
                    : $"{w.kills} kills   ·   {w.fired} fired   ·   {(w.fired == 0 ? "-" : $"{100f * w.hits / w.fired:0}%")} hit";
                if (w.longestKillKm > 0) detail += $"   ·   Longest {w.longestKillKm:0.0} km";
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
            KeyValue(more, "First strikes   ·   nuke kills   ·   mutual nukes", $"{S.firstStrikes}   ·   {S.nukeKills:N0}   ·   {S.mutuallyAssured}");
            if (S.teamkills > 0) KeyValue(pb, "Teamkills", S.teamkills.ToString("N0"));

            var sides = Card(c, "Service by faction");
            foreach (var side in new[] { "BDF", "PALA" })
            {
                var f = S.Peek(side);
                KeyValue(sides, side, $"{f.TotalKills:N0} kills   ·   {f.victories} wins   ·   {f.nukes} nukes   ·   {f.flightSeconds / 3600f:0.0} h");
            }

            var hist = Card(c, "Career timeline");
            if (S.history.Count == 0) UIKit.Label(hist, "Nothing yet.", 16, UIKit.Muted);
            string month = null;
            foreach (var h in Enumerable.Reverse(S.history).Take(40))
            {
                string m = DateTime.TryParse(h.utc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime().ToString("MMMM yyyy") : "";
                if (m != month) { month = m; UIKit.Size(UIKit.Label(hist, m.ToUpperInvariant(), 14, UIKit.Muted).gameObject, h: 24); }
                bool big = h.text.StartsWith("Milestone") || h.text.StartsWith("Prestige") || h.text.StartsWith("Promoted") || h.text.StartsWith("Event badge");
                var row = UIKit.Row(hist, 26, 8);
                UIKit.Size(UIKit.Label(row, "   " + h.text, 16, big ? UIKit.Amber : UIKit.Text).gameObject, flexW: 1);
                UIKit.Size(UIKit.Label(row, When(h.utc), 15, UIKit.Muted, TextAnchor.MiddleRight).gameObject, w: 220);
            }

            var feed = Card(c, "Recent kills");
            if (S.killFeed.Count == 0) UIKit.Label(feed, "No kills recorded yet.", 16, UIKit.Muted);
            foreach (var k in Enumerable.Reverse(S.killFeed))
                KeyValue(feed, $"{k.target}  with {k.weapon}", $"{(k.km > 0 ? $"{k.km:0.0} km   ·   " : "")}{k.aircraft}   ·   {When(k.utc)}");

            var mb = Card(c, "Missions");
            if (S.missions.Count == 0) UIKit.Label(mb, "No missions recorded yet.", 16, UIKit.Muted);
            foreach (var m in S.missions.OrderByDescending(m => m.plays).Take(15))
            {
                var row = UIKit.Row(mb, 34, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.Size(UIKit.Label(row, m.mission, 16, UIKit.Text).gameObject, flexW: 1);
                UIKit.Size(UIKit.Label(row, $"{m.plays} sorties   ·   {m.wins} wins ({(m.plays == 0 ? 0 : 100 * m.wins / m.plays)}%)   ·   " +
                    $"{m.kills} kills   ·   {m.deaths} deaths   ·   Best {m.bestKills}" +
                    (string.IsNullOrEmpty(m.lastResult) ? "" : $"   ·   Last: {m.lastResult}"), 16, UIKit.Text, TextAnchor.MiddleRight).gameObject, flexW: 3);
                var mm = m.mission;
                UIKit.GameButton(row, _missionOpen == mm ? "[ History ]" : "History", () => { _missionOpen = _missionOpen == mm ? null : mm; ShowTab(3); }, 160, 32);
                if (_missionOpen == mm) MissionHistory(mb, m);
            }

            var most = Card(c, "Most destroyed");
            var top = S.killsByUnit.OrderByDescending(e => e.count).Take(10).ToList();
            if (top.Count == 0) UIKit.Label(most, "Nothing destroyed yet.", 16, UIKit.Muted);
            int max = top.Count > 0 ? top[0].count : 1;
            foreach (var e in top) BarRow(most, e.key, e.count.ToString("N0"), (float)e.count / max, UIKit.Amber, 220);
        }

        void MissionHistory(Transform parent, MissionBest m)
        {
            var box = UIKit.Box(parent, "History", UIKit.CardDim);
            UIKit.Layout<VerticalLayoutGroup>(box.gameObject, 4, 12);
            var t = box.transform;
            var runs = S.recentSorties.Where(r => r.mission == m.mission).ToList();
            KeyValue(t, "Win rate", m.plays == 0 ? "-" : $"{100 * m.wins / m.plays}% ({m.wins} of {m.plays})");
            KeyValue(t, "Kills per sortie", m.plays == 0 ? "-" : $"{(float)m.kills / m.plays:0.0}");
            var best = runs.OrderByDescending(r => r.kills).ThenBy(r => r.died).FirstOrDefault();
            KeyValue(t, "Best run", best == null || best.kills < m.bestKills ? $"{m.bestKills} kills"
                : $"{best.kills} kills in the {best.aircraft}, {When(best.endedUtc)}{(best.died ? "" : ", made it home")}");
            if (runs.Count == 0) { UIKit.Label(t, "No attempts among your last 50 sorties.", 15, UIKit.Muted); return; }
            UIKit.Size(UIKit.Label(t, "PAST ATTEMPTS", 15, UIKit.Muted).gameObject, h: 24);
            foreach (var r in Enumerable.Reverse(runs).Take(10))
                KeyValue(t, $"{When(r.endedUtc)}   ·   {r.aircraft}", $"{r.kills} kills   ·   {r.seconds / 60f:0} min   ·   {(r.died ? "Lost" : "Returned")}" +
                    (string.IsNullOrEmpty(r.result) ? "" : $"   ·   {r.result}"));
        }

        // ------------------------------------------------------------------ medals

        void Medals(Transform c)
        {
            int got = Unlocks.All.Count(d => S.UnlockedTier(d.Id) > 0);
            UIKit.Size(UIKit.Label(c, $"{got} of {Unlocks.All.Count(d => d.Tracked)} unlocked. Titles can be equipped once unlocked.", 16, UIKit.Muted).gameObject, h: 24);
            UIKit.Size(UIKit.Label(c, "Use SHOW to choose what's on your profile (up to 8 ribbons and 14 medals). If you choose none, your best are shown automatically.", 14, UIKit.Muted).gameObject, h: 22);
            var fr = UIKit.Row(c, 44, 10);
            fr.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            string[] filters = { "All", "Unlocked", "Locked", "Close" };
            for (int i = 0; i < filters.Length; i++)
            {
                int k = i;
                var b = UIKit.GameButton(fr, k == _medalFilter ? $"[ {filters[k]} ]" : filters[k], () => { _medalFilter = k; ShowTab(TabMedals); }, 190, 40);
                if (k == 3) Tip.Add(b, "Not unlocked yet (or the next ribbon tier) and at least half way there.");
            }
            bool Keep(UnlockDef d)
            {
                int t = S.UnlockedTier(d.Id);
                switch (_medalFilter)
                {
                    case 1: return t > 0;
                    case 2: return t == 0;
                    case 3: return NextFrac(d) >= 0.5f;
                    default: return true;
                }
            }
            int shownCount = 0;
            var sets = Card(c, "Medal sets   ·   each completed set unlocks a banner colour (hover for what's needed)");
            var sgrid = UIKit.Rect(sets, "Sets");
            var sg = sgrid.gameObject.AddComponent<GridLayoutGroup>();
            sg.cellSize = new Vector2(250, 56); sg.spacing = new Vector2(10, 10);
            sg.constraint = GridLayoutGroup.Constraint.FixedColumnCount; sg.constraintCount = 6;
            for (int i = 0; i < MedalSets.All.Length; i++)
            {
                int have = MedalSets.Have(S, i), need = MedalSets.All[i].parts.Length;
                bool done = have == need;
                var b = UIKit.Box(sgrid, "Set", done ? MedalSets.All[i].banner : UIKit.CardDim);
                UIKit.Layout<VerticalLayoutGroup>(b.gameObject, 0, 6);
                UIKit.Label(b.transform, MedalSets.All[i].name, 17, done ? Color.white : UIKit.Text, TextAnchor.MiddleCenter);
                UIKit.Label(b.transform, done ? "COMPLETE" : $"{have} / {need}", 14, done ? Color.white : UIKit.Muted, TextAnchor.MiddleCenter);
                Tip.Add(b, MedalSets.Describe(S, i));
            }
            foreach (var group in new[] { (UnlockKind.Title, "Combat"), (UnlockKind.Title, "Nuclear"), (UnlockKind.Title, "Flight"),
                                          (UnlockKind.Title, "Faction"), (UnlockKind.Title, "Career"), (UnlockKind.Title, "Secret"), (UnlockKind.Ribbon, "BDF"), (UnlockKind.Ribbon, "PALA"),
                                          (UnlockKind.Ribbon, "Combat"), (UnlockKind.Ribbon, "Weapons"), (UnlockKind.Ribbon, "Nuclear"), (UnlockKind.Ribbon, "Flight"),
                                          (UnlockKind.Ribbon, "Career") })
            {
                var defs = Unlocks.All.Where(d => d.Tracked && d.Kind == group.Item1 && d.Category == group.Item2 && Keep(d)).ToList();
                if (defs.Count == 0) continue;
                shownCount += defs.Count;
                var head = group.Item1 == UnlockKind.Title ? $"{group.Item2} titles" : $"{group.Item2} ribbons";
                var headCol = group.Item2 == "BDF" ? new Color(0.45f, 0.62f, 0.9f) : group.Item2 == "PALA" ? new Color(0.9f, 0.4f, 0.4f) : UIKit.Text;
                UIKit.Size(UIKit.Label(c, head.ToUpperInvariant(), 20, headCol).gameObject, h: 34);
                foreach (var d in defs) MedalRow(c, d);
            }
            if (shownCount == 0) UIKit.Size(UIKit.Label(c, "Nothing matches this filter yet.", 16, UIKit.Muted).gameObject, h: 30);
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
            bool secret = d.Hidden && tier == 0;
            UIKit.Label(text, secret ? "???" : d.Name, 19, tier > 0 ? UIKit.Text : UIKit.Muted);
            UIKit.Label(text, secret ? "Secret title. Keep flying to discover it." : d.Description, 14, UIKit.Muted);

            var prog = UIKit.Rect(row.transform, "Progress");
            UIKit.Size(prog.gameObject, 360, 26);
            UIKit.Layout<HorizontalLayoutGroup>(prog.gameObject, 0);
            if (secret) UIKit.Bar(prog, 0, UIKit.Track, 26, "Hidden");
            else if (tier >= d.Tiers.Length && d.Id != "recruit") UIKit.Bar(prog, 1, UIKit.Good, 26, d.Kind == UnlockKind.Title ? "Unlocked" : "Max tier");
            else if (d.Id == "recruit") UIKit.Bar(prog, 1, UIKit.Good, 26, "Unlocked");
            else
            {
                float v = d.Progress(S), next = d.Tiers[tier];
                UIKit.Bar(prog, next <= 0 ? 1 : v / next, UIKit.Amber, 26, d.Tiers.Length > 1
                    ? $"{Fmt(v, d.Unit)} / {Fmt(next, d.Unit)}   for tier {Unlocks.Roman(tier + 1)}"
                    : $"{Fmt(v, d.Unit)} / {Fmt(next, d.Unit)}");
            }

            if (tier > 0 && d.Id != "recruit")
            {
                var list = d.Kind == UnlockKind.Ribbon ? S.displayedRibbons : S.displayedMedals;
                int max = d.Kind == UnlockKind.Ribbon ? Display.MaxRibbons : Display.MaxMedals;
                bool shown = list.Contains(d.Id);
                UIKit.GameButton(row.transform, shown ? "[ SHOWN ]" : "Show", () =>
                {
                    if (!Display.Toggle(list, d.Id, max)) Plugin.Instance.ShowMessage($"You can show up to {max}. Remove one first.");
                    Plugin.Instance.SaveNow();
                    BuildHeader();
                    ShowTab(TabMedals);
                }, 130, 40);
            }
            if (d.Kind == UnlockKind.Ribbon)
                UIKit.Size(UIKit.Label(row.transform, tier > 0 ? $"{Unlocks.Roman(tier)} / {Unlocks.Roman(d.Tiers.Length)}" : $"0 / {Unlocks.Roman(d.Tiers.Length)}", 16,
                    tier > 0 ? UIKit.Text : UIKit.Muted, TextAnchor.MiddleRight).gameObject, 110, 30);
            else if (tier > 0 && S.equippedTitle == d.Id)
                UIKit.Size(UIKit.Label(row.transform, "EQUIPPED", 16, UIKit.Amber, TextAnchor.MiddleCenter).gameObject, 130, 30);
            else if (tier > 0)
                UIKit.GameButton(row.transform, "Equip", () => { S.equippedTitle = d.Id; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabMedals); }, 130, 40);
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

        static string When(string utc) =>
            DateTime.TryParse(utc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t.ToLocalTime().ToString("d MMM yyyy HH:mm") : "";

        // ------------------------------------------------------------------ customise

        void Compare(Transform c)
        {
            var list = S.aircraft.OrderByDescending(x => x.seconds).ToList();
            _cmpA = ((_cmpA % list.Count) + list.Count) % list.Count;
            _cmpB = ((_cmpB % list.Count) + list.Count) % list.Count;
            if (_cmpA == _cmpB) _cmpB = (_cmpA + 1) % list.Count;
            var a = list[_cmpA]; var b = list[_cmpB];
            var card = Card(c, "Compare aircraft");

            // Drop-down pickers: click one to open a list of your aircraft below it, click a name to pick.
            var pick = UIKit.Row(card, 42, 10);
            pick.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.Size(UIKit.Label(pick, "", 15, UIKit.Muted).gameObject, w: 200);
            for (int side = 1; side <= 2; side++)
            {
                int sd = side;
                var x = sd == 1 ? a : b;
                UIKit.GameButton(pick, $"{x.name}   {(_cmpOpen == sd ? "▲" : "▼")}", () => { _cmpOpen = _cmpOpen == sd ? 0 : sd; ShowTab(1); }, 408, 38);
            }
            if (_cmpOpen != 0)
            {
                var drop = UIKit.Rect(card, "Dropdown");
                var g = drop.gameObject.AddComponent<GridLayoutGroup>();
                g.cellSize = new Vector2(270, 34);
                g.spacing = new Vector2(8, 6);
                g.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                g.constraintCount = 5;
                int rows = (list.Count + 4) / 5;
                UIKit.Size(drop.gameObject, h: rows * 40);
                int cur = _cmpOpen == 1 ? _cmpA : _cmpB, other = _cmpOpen == 1 ? _cmpB : _cmpA;
                for (int i = 0; i < list.Count; i++)
                {
                    int idx = i;
                    string label = i == cur ? $"[ {list[i].name} ]" : list[i].name;
                    var btn = UIKit.GameButton(drop, label, () =>
                    {
                        if (_cmpOpen == 1) _cmpA = idx; else _cmpB = idx;
                        _cmpOpen = 0; ShowTab(1);
                    }, 270, 34);
                    btn.interactable = i != other; // can't compare an aircraft with itself
                }
            }

            float Kd(AircraftStats x) => x.deaths == 0 ? x.kills : (float)x.kills / x.deaths;
            float Surv(AircraftStats x) => x.sorties == 0 ? 0f : 100f * x.survived / x.sorties;
            float Kph(AircraftStats x) => x.seconds < 60f ? 0f : x.kills / (x.seconds / 3600f);
            string Top(AircraftStats x)
            {
                var w = x.weaponKills.OrderByDescending(e => e.count).FirstOrDefault();
                return w == null ? "-" : $"{w.key} ({w.count})";
            }
            void Line(string label, float va, float vb, string fmt, bool higherBetter = true, string ta = null, string tb = null)
            {
                var row = UIKit.Row(card, 28, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.Size(UIKit.Label(row, label, 15, UIKit.Muted).gameObject, w: 200);
                bool aWins = ta == null && (higherBetter ? va > vb : va < vb);
                bool bWins = tb == null && (higherBetter ? vb > va : vb < va);
                UIKit.Size(UIKit.Label(row, ta ?? va.ToString(fmt), 17, aWins ? UIKit.Amber : UIKit.Text, TextAnchor.MiddleCenter).gameObject, w: 408);
                UIKit.Size(UIKit.Label(row, tb ?? vb.ToString(fmt), 17, bWins ? UIKit.Amber : UIKit.Text, TextAnchor.MiddleCenter).gameObject, w: 408);
            }
            Line("Sorties", a.sorties, b.sorties, "N0");
            Line("Kills", a.kills, b.kills, "N0");
            Line("Deaths", a.deaths, b.deaths, "N0", higherBetter: false);
            Line("K/D", Kd(a), Kd(b), "0.00");
            Line("Came home", Surv(a), Surv(b), "0", ta: $"{Surv(a):0}%", tb: $"{Surv(b):0}%");
            Line("Kills per hour", Kph(a), Kph(b), "0.0");
            Line("Hours flown", a.seconds / 3600f, b.seconds / 3600f, "0.0");
            Line("Top speed (km/h)", a.topSpeed * 3.6f, b.topSpeed * 3.6f, "N0");
            Line("Mastery", a.Mastery, b.Mastery, "0");
            Line("Top weapon", 0, 0, "", true, Top(a), Top(b));
            UIKit.Label(card, "The better value is shown in amber.", 13, UIKit.Muted);
        }

        void Customise(Transform c)
        {
            var cs = Card(c, "Callsign");
            UIKit.Label(cs, "Shown next to your name in the header, on the stat card and in Copy summary. Click the box, type, press Enter.", 14, UIKit.Muted);
            var csRow = UIKit.Row(cs, 40, 10);
            csRow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            string had = S.callsign;
            UIKit.TextInput(csRow, had, 24, v =>
            {
                v = (v ?? "").Replace("\"", "").Replace("<", "").Replace(">", "").Trim();
                if (v == had) return;
                S.callsign = v; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise);
            }, 360, 38);
            UIKit.GameButton(csRow, "Clear", () => { S.callsign = ""; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise); }, 140, 38);

            var motto = Card(c, "Motto");
            UIKit.Label(motto, string.IsNullOrEmpty(S.motto) ? "No motto set." : $"<i>\"{S.motto}\"</i>", 18, UIKit.Text);
            var mrow = UIKit.Row(motto, 46, 10);
            mrow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.GameButton(mrow, "Edit motto", () => Plugin.Instance.EditMotto(() => { BuildHeader(); ShowTab(TabCustomise); }), 220, 44);
            UIKit.GameButton(mrow, "Clear", () => { S.motto = ""; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise); }, 140, 44);
            UIKit.Label(motto, "Or pick one:", 14, UIKit.Muted);
            foreach (var chunk in Presets.Select((p, i) => (p, i)).GroupBy(x => x.i / 3))
            {
                var r = UIKit.Row(motto, 44, 10);
                r.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                foreach (var (p, _) in chunk)
                    UIKit.GameButton(r, p, () => { S.motto = p; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise); }, 420, 42);
            }

            var banner = Card(c, "Banner colour");
            var brow = UIKit.Row(banner, 46, 8);
            brow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            foreach (var (key, label, col) in Banner.All)
            {
                var b = UIKit.GameButton(brow, S.banner == key ? $"[ {label} ]" : label, () => { S.banner = key; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise); },
                    key == "auto" ? 260 : 150, 44);
                if (key != "auto")
                {
                    var sw = UIKit.Box(b.transform, "Swatch", col);
                    sw.raycastTarget = false;
                    var rt = sw.rectTransform;
                    rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0);
                    rt.offsetMin = new Vector2(6, 3); rt.offsetMax = new Vector2(-6, 9);
                }
            }

            var srow = UIKit.Row(banner, 46, 8);
            srow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            foreach (var (key, label, col) in Banner.Sets())
            {
                bool open = MedalSets.Done(S, key);
                var b = UIKit.GameButton(srow, S.banner == key ? $"[ {label} ]" : open ? label : "Locked", () =>
                {
                    if (!MedalSets.Done(S, key)) return;
                    S.banner = key; Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise);
                }, 190, 44);
                var sw = UIKit.Box(b.transform, "Swatch", open ? col : new Color(col.r, col.g, col.b, 0.3f));
                sw.raycastTarget = false;
                var rt = sw.rectTransform;
                rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 0);
                rt.offsetMin = new Vector2(6, 3); rt.offsetMax = new Vector2(-6, 9);
                Tip.Add(b, open ? $"{label} banner (medal set complete)" : $"Complete the {label} medal set (MEDALS tab) to unlock this colour.");
            }

            var show = Card(c, "Showcase stats (pick 4)");
            UIKit.Label(show, "Shown at the top of OVERVIEW and on your stat card. Picking a 5th replaces your oldest pick.", 14, UIKit.Muted);
            var picked = S.showcase.Count > 0 ? S.showcase : Showcase.Default.ToList();
            foreach (var chunk in Showcase.All.Select((x, i) => (x, i)).GroupBy(x => x.i / 6))
            {
                var r = UIKit.Row(show, 44, 8);
                r.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                foreach (var (x, _) in chunk)
                {
                    bool on = picked.Contains(x.key);
                    UIKit.GameButton(r, on ? $"[ {x.label} ]" : x.label, () =>
                    {
                        if (S.showcase.Count == 0) S.showcase.AddRange(Showcase.Default);
                        if (S.showcase.Contains(x.key)) { if (S.showcase.Count > 1) S.showcase.Remove(x.key); }
                        else
                        {
                            if (S.showcase.Count >= 4) S.showcase.RemoveAt(0); // full: the oldest pick makes room
                            S.showcase.Add(x.key);
                        }
                        Plugin.Instance.SaveNow();
                        ShowTab(TabCustomise);
                    }, 230, 42);
                }
            }

            var disp = Card(c, "Ribbons and medals on display");
            KeyValue(disp, "Ribbons", S.displayedRibbons.Count == 0 ? "Automatic (your best 8)" : $"{S.displayedRibbons.Count} chosen");
            KeyValue(disp, "Medals", S.displayedMedals.Count == 0 ? "Automatic" : $"{S.displayedMedals.Count} chosen");
            var drow = UIKit.Row(disp, 46, 10);
            drow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.GameButton(drow, "Choose in MEDALS", () => ShowTab(TabMedals), 280, 44);
            UIKit.GameButton(drow, "Reset to automatic", () =>
            {
                S.displayedRibbons.Clear(); S.displayedMedals.Clear();
                Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise);
            }, 300, 44);

            var ranks = Card(c, "Rank");
            int cur = Unlocks.RankIndex(S), pts = Unlocks.RankPoints(S);
            UIKit.Label(ranks, $"{pts} rank points{(S.prestige > 0 ? $" (prestige {S.prestige})" : "")}. Titles give 1 / 3 / 6 (bronze / silver / gold), secret titles 5, ribbon tiers 2, " +
                "mastery wings 1 / 3 / 7, weekly challenges 2, daily 1, event badges 10.", 14, UIKit.Muted);
            if (Unlocks.CanPrestige(S))
            {
                var prow = UIKit.Row(ranks, 46, 10);
                prow.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.GameButton(prow, _confirmPrestige ? "Click again to confirm" : $"Prestige to ★{S.prestige + 1}", () =>
                {
                    if (!_confirmPrestige) { _confirmPrestige = true; ShowTab(TabCustomise); return; }
                    _confirmPrestige = false;
                    Unlocks.Prestige(S);
                    Unlocks.Evaluate(S);
                    Plugin.Instance.SaveNow(); BuildHeader(); ShowTab(TabCustomise);
                    Plugin.Instance.ShowMessage($"Prestige {S.prestige}\nBack to {Unlocks.Ranks[0].name}, with a ★ to show for it");
                }, 300, 44);
                UIKit.Size(UIKit.Label(prow, $"Resets your rank to {Unlocks.Ranks[0].name} and adds a prestige star. Stats, titles and ribbons are kept.", 14, UIKit.Muted).gameObject, flexW: 1);
            }
            for (int i = 0; i < Unlocks.Ranks.Length; i++)
            {
                var (n, need) = Unlocks.Ranks[i];
                var row = UIKit.Row(ranks, 26, 8);
                UIKit.Size(UIKit.Label(row, (i == cur ? "> " : "   ") + n, 17, i == cur ? UIKit.Amber : i < cur ? UIKit.Text : UIKit.Muted).gameObject, flexW: 1);
                UIKit.Size(UIKit.Label(row, $"{need} pts", 16, i <= cur ? UIKit.Text : UIKit.Muted, TextAnchor.MiddleRight).gameObject, flexW: 1);
            }
            Settings(c);
        }

        // ------------------------------------------------------------------ settings

        void CustomRankEditor(Transform card)
        {
            var ranksNow = Unlocks.Ranks;
            UIKit.Label(card, $"Your ranks, lowest first ({ranksNow.Length} of up to {Unlocks.MaxCustomRanks}). Click a name to edit it, then press Enter. " +
                "+ adds a rank above that one, - removes it. Points are spread out so the top rank always needs 490.", 14, UIKit.Muted);
            var ranks = Unlocks.Ranks;
            int current = Unlocks.RankIndex(S);
            for (int i = 0; i < ranks.Length; i++)
            {
                int idx = i;
                var row = UIKit.Row(card, 36, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.Size(UIKit.Label(row, $"{i + 1}.", 16, i == current ? UIKit.Amber : UIKit.Muted).gameObject, w: 36);
                string was = ranks[i].name;
                // Only rebuild when the name really changed, so clicking + or - after a box still works.
                UIKit.TextInput(row, was, 32, v => { if ((v ?? "").Trim() == was) return; Unlocks.SetCustomRank(idx, v); BuildHeader(); ShowTab(TabCustomise); }, 360, 34);
                UIKit.Size(UIKit.Label(row, i == current ? $"{ranks[i].points} pts   ·   Your rank" : $"{ranks[i].points} pts", 14,
                    i == current ? UIKit.Amber : UIKit.Muted).gameObject, w: 200);
                var add = UIKit.GameButton(row, "+", () => { Unlocks.AddCustomRank(idx); BuildHeader(); ShowTab(TabCustomise); }, 44, 34);
                add.interactable = ranks.Length < Unlocks.MaxCustomRanks;
                var del = UIKit.GameButton(row, "-", () => { Unlocks.RemoveCustomRank(idx); BuildHeader(); ShowTab(TabCustomise); }, 44, 34);
                del.interactable = ranks.Length > Unlocks.MinCustomRanks;
            }
            var r2 = UIKit.Row(card, 40, 10);
            r2.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.Size(UIKit.Label(r2, "Start again from:", 15, UIKit.Muted).gameObject, w: 170);
            foreach (var (key, label) in new[] { ("RAF", "RAF NAMES"), ("RN", "NAVY NAMES"), ("", "EXAMPLE NAMES") })
            {
                string k = key;
                UIKit.GameButton(r2, label, () => { Unlocks.ResetCustomRanks(k); BuildHeader(); ShowTab(TabCustomise); }, 190, 38);
            }
        }

        void Settings(Transform c)
        {
            var p = Plugin.Instance;
            var card = Card(c, "Settings");
            UIKit.Label(card, "Changes are saved straight away.", 14, UIKit.Muted);
            void Toggle(string label, BepInEx.Configuration.ConfigEntry<bool> e, string tip)
            {
                var row = UIKit.Row(card, 40, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                var lbl = UIKit.Label(row, label, 17, UIKit.Text);
                lbl.raycastTarget = true; // labels ignore the mouse by default; this one has a tooltip
                Tip.Add(lbl, tip);
                UIKit.Size(lbl.gameObject, flexW: 1);
                UIKit.GameButton(row, e.Value ? "[ ON ]" : "OFF", () => { e.Value = !e.Value; ShowTab(TabCustomise); }, 120, 38);
            }
            {
                var row = UIKit.Row(card, 40, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                Tip.Add(UIKit.Label(row, "Rank names", 17, UIKit.Text), "Which service's rank names to use. Your rank points and progress stay the same.");
                UIKit.Size(row.GetChild(0).gameObject, flexW: 1);
                foreach (var st in Unlocks.RankStyles)
                {
                    string style = st;
                    bool on = p.RankStyle.Value == style;
                    UIKit.GameButton(row, on ? $"[ {Unlocks.RankStyleName(style).ToUpperInvariant()} ]" : Unlocks.RankStyleName(style).ToUpperInvariant(),
                        () => { p.RankStyle.Value = style; BuildHeader(); ShowTab(TabCustomise); }, 190, 38);
                }
                if (p.RankStyle.Value == "Custom") CustomRankEditor(card);
            }
            {
                var row = UIKit.Row(card, 40, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                var lbl = UIKit.Label(row, "Stat card style", 17, UIKit.Text);
                lbl.raycastTarget = true;
                Tip.Add(lbl, "Full: everything. Compact: smaller, without decorations. Aircraft: your best aircraft (or the logbook you have open).");
                UIKit.Size(lbl.gameObject, flexW: 1);
                foreach (var st in new[] { "Full", "Compact", "Aircraft" })
                {
                    string style = st;
                    UIKit.GameButton(row, p.CardStyle.Value == style ? $"[ {style} ]" : style, () => { p.CardStyle.Value = style; ShowTab(TabCustomise); }, 190, 38);
                }
            }
            Toggle("Unlock pop-ups", p.ShowToasts, "Pop-ups for titles, ribbons, promotions, challenges and mastery.");
            Toggle("Personal record pop-ups", p.RecordPopups, "One pop-up at the end of a sortie listing the records you beat.");
            Toggle("Multi-kill pop-ups", p.MultiKillPopups, "Double kill, triple kill and so on.");
            Toggle("After-action report", p.ShowReport, "Sortie summary window when a sortie ends.");
            Toggle("Record flight map", p.FlightMap, "Saves your flight path for the map in LOG. Only the last 10 sorties are kept.");
            Toggle("Pop-ups at the bottom of the screen", p.ToastsAtBottom, "When off, pop-ups show near the top.");
            Toggle("Count combat in Free Flight", p.CountFreeFlight, "When off, Free Flight counts flight stats only.");

            void Hours(string label, BepInEx.Configuration.ConfigEntry<float> e)
            {
                var row = UIKit.Row(card, 40, 10);
                row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                UIKit.Size(UIKit.Label(row, label, 17, UIKit.Text).gameObject, flexW: 1);
                UIKit.GameButton(row, "-", () => { e.Value = (e.Value + 23.5f) % 24f; ShowTab(TabCustomise); }, 50, 38);
                int h = (int)e.Value, m = Mathf.RoundToInt((e.Value - h) * 60f);
                UIKit.Size(UIKit.Label(row, $"{h:00}:{m:00}", 18, UIKit.Amber, TextAnchor.MiddleCenter).gameObject, w: 80);
                UIKit.GameButton(row, "+", () => { e.Value = (e.Value + 0.5f) % 24f; ShowTab(TabCustomise); }, 50, 38);
            }
            Hours("Night starts (mission time)", p.NightStart);
            Hours("Night ends (mission time)", p.NightEnd);
            FilesCard(c);
        }

        void FilesCard(Transform c)
        {
            var card = Card(c, "Backups, export and import");
            UIKit.Label(card, "NOPP keeps a copy of your profile each day (last 7). Loading one first keeps your current profile in " +
                "PilotProfile/restore-points, so you can undo it. Click Load twice to confirm.", 14, UIKit.Muted);

            void List(string title, string dir, int max, string empty)
            {
                UIKit.Size(UIKit.Label(card, title, 17, UIKit.Text).gameObject, h: 26);
                var items = ProfileFiles.List(dir, max);
                if (items.Count == 0) { UIKit.Label(card, empty, 14, UIKit.Muted); return; }
                foreach (var e in items)
                {
                    var row = UIKit.Row(card, 38, 10);
                    row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
                    UIKit.Size(UIKit.Label(row, e.label, 15, e.ok ? UIKit.Text : UIKit.Bad).gameObject, w: 280);
                    UIKit.Size(UIKit.Label(row, e.detail, 14, UIKit.Muted).gameObject, flexW: 1);
                    if (!e.ok) continue;
                    string file = e.file;
                    UIKit.GameButton(row, _confirmRestore == file ? "Confirm load" : "Load", () =>
                    {
                        if (_confirmRestore != file) { _confirmRestore = file; ShowTab(TabCustomise); return; }
                        _confirmRestore = null;
                        try
                        {
                            ProfileFiles.Restore(file, out var msg);
                            Plugin.Instance.ShowMessage(msg);
                        }
                        catch (Exception ex) { Plugin.Instance.ShowMessage($"Couldn't load the file: {ex.Message}"); }
                        BuildHeader(); ShowTab(TabCustomise);
                    }, 170, 36);
                }
            }

            List("Daily backups", ProfileFiles.BackupDir, 7, "No backups yet. One is made the first time you play each day.");
            List("Exported profiles", ProfileFiles.ExportDir, 10,
                "None yet. Export makes one. To move a profile from another PC, put its file in the exports folder.");

            var row2 = UIKit.Row(card, 44, 10);
            row2.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.GameButton(row2, "Export profile", () =>
            {
                try
                {
                    var f = ProfileFiles.Export();
                    GUIUtility.systemCopyBuffer = f;
                    Plugin.Instance.ShowMessage($"Exported {System.IO.Path.GetFileName(f)}\nFile path copied to the clipboard");
                }
                catch (Exception ex) { Plugin.Instance.ShowMessage($"Export failed: {ex.Message}"); }
                ShowTab(TabCustomise);
            }, 240, 42);
            UIKit.GameButton(row2, "Open exports folder", () =>
            {
                System.IO.Directory.CreateDirectory(ProfileFiles.ExportDir);
                Application.OpenURL("file:///" + ProfileFiles.ExportDir.Replace('\\', '/'));
            }, 280, 42);
        }

        // ------------------------------------------------------------------ monthly event

        void EventCard(Transform c)
        {
            if (string.IsNullOrEmpty(S.eventMonth)) return;
            var theme = Events.Themes[Events.ThemeIndex(S.eventMonth)];
            var left = Events.TimeLeft();
            var card = Card(c, $"Monthly event: {theme.name}   ·   ends in {(int)left.TotalDays}d {left.Hours}h", UIKit.Amber);
            foreach (var ch in S.eventChallenges)
            {
                var d = Challenges.Get(ch.id);
                float p = Math.Min(Challenges.Progress(S, ch), ch.target);
                string unit = d == null || d.Unit == "" ? "" : " " + d.Unit;
                BarRow(card, Challenges.Describe(ch), ch.done ? "DONE" : $"{p:0.#} / {ch.target:0.#}{unit}",
                    ch.done ? 1f : p / Math.Max(0.01f, ch.target), ch.done ? UIKit.Good : UIKit.Amber, 420, 220);
            }
            var row = UIKit.Row(card, 30, 6);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            UIKit.Size(UIKit.Label(row, $"Finish all 5 for the {theme.name} badge.   Badges:", 14, UIKit.Muted).gameObject, w: 420);
            if (S.eventBadges.Count == 0) UIKit.Size(UIKit.Label(row, "None yet", 14, UIKit.Muted).gameObject, w: 120);
            foreach (var b in S.eventBadges)
            {
                var parts = b.Split('|');
                string name = parts.Length > 1 ? parts[1] : b;
                int idx = Array.FindIndex(Events.Themes, t => t.name == name);
                var stripes = idx >= 0 ? Events.Themes[idx].stripes : new[] { UIKit.Amber };
                Tip.Add(UIKit.Ribbon(row, stripes, 1, 52, 17), $"{name}\n{(DateTime.TryParse(parts[0] + "-01", out var dt) ? dt.ToString("MMMM yyyy") : parts[0])}");
            }
            int sd = Seasons.ThisSeasonDone(S, out var season);
            UIKit.Size(UIKit.Label(card, $"Season ({season}): {sd} of 3 events finished. Finish all 3 months for the Full Season ribbon.", 14,
                sd >= 3 ? UIKit.Good : UIKit.Muted).gameObject, h: 22);
        }

        // ------------------------------------------------------------------ flight map

        void FlightMapCard(Transform c, SortieRecord r)
        {
            var card = Card(c, $"Flight map   ·   {r.aircraft}   ·   {When(r.endedUtc)}", UIKit.Amber);
            if (Pack.Decode(r.path).Count < 4) { UIKit.Label(card, "No path recorded for this sortie.", 16, UIKit.Muted); return; }
            float step = DrawMap(card, new List<SortieRecord> { r }, 1100f, 520f, true, out bool hasMap);
            UIKit.Label(card, $"Green: start   White: end   Amber: kill   Orange: damage   Red: lost   ·   grid {step / 10f:0} km   ·   north is up" +
                (hasMap ? "" : "   ·   No terrain picture yet: it appears after your next flight on this map"), 13, UIKit.Muted);
        }

        /// <summary>The last recorded sorties on one map (the map of your latest one).</summary>
        void AllMapCard(Transform c)
        {
            var withPath = S.recentSorties.Where(r => Pack.Decode(r.path).Count >= 4).ToList(); // oldest first
            var card = Card(c, "All sorties map", UIKit.Amber);
            if (withPath.Count == 0) { UIKit.Label(card, "No flight paths recorded yet. Turn on \"Record flight map\" in CUSTOMISE.", 16, UIKit.Muted); return; }
            string key = withPath[withPath.Count - 1].map ?? "";
            var same = withPath.Where(r => (r.map ?? "") == key).ToList();
            float step = DrawMap(card, same, 1100f, 520f, false, out bool hasMap);
            UIKit.Label(card, $"{same.Count} sorties on this map. Brighter lines are more recent.   Amber: kill   Red: lost   ·   grid {step / 10f:0} km   ·   north is up" +
                (same.Count < withPath.Count ? "   ·   Sorties on other maps aren't shown" : ""), 13, UIKit.Muted);
        }

        /// <summary>Draws one or more sorties' paths over the terrain. Returns the grid step (100 m units).</summary>
        float DrawMap(Transform card, List<SortieRecord> rs, float W, float H, bool single, out bool hasMap)
        {
            var all = new List<(List<short> p, List<short> m, SortieRecord r)>();
            foreach (var s in rs)
            {
                var p = Pack.Decode(s.path);
                if (p.Count >= 4) all.Add((p, Pack.Decode(s.marks), s));
            }
            hasMap = false;
            if (all.Count == 0) return 100f;
            var r = all[all.Count - 1].r;

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var (pts, _, _) in all)
                for (int i = 0; i + 1 < pts.Count; i += 2)
                {
                    minX = Math.Min(minX, pts[i]); maxX = Math.Max(maxX, pts[i]);
                    minZ = Math.Min(minZ, pts[i + 1]); maxZ = Math.Max(maxZ, pts[i + 1]);
                }
            float span = Math.Max(Math.Max(maxX - minX, maxZ - minZ), 50f) * 1.12f; // 100 m units, at least 5 km
            float cx = (minX + maxX) / 2f, cz = (minZ + maxZ) / 2f;
            float scale = Math.Min(W, H) / span;

            var area = UIKit.Box(card, "Map", new Color(0.07f, 0.09f, 0.11f, 1f));
            UIKit.Size(area.gameObject, W, H);
            area.gameObject.AddComponent<RectMask2D>();
            var root = area.rectTransform;
            Vector2 P(float x, float z) => new Vector2((x - cx) * scale, (z - cz) * scale);

            // Terrain background: the game's map picture, saved the first time you flew on that map.
            var me = S.maps.Find(m => m.key == r.map) ?? (string.IsNullOrEmpty(r.map) && S.maps.Count == 1 ? S.maps[0] : null); // older sorties: only one map known
            var tex = me == null ? null : MapCache.Get(me.key);
            hasMap = tex != null;
            if (hasMap)
            {
                area.color = new Color(0.08f, 0.13f, 0.19f, 1f); // sea
                var bg = new GameObject("Terrain", typeof(RectTransform)).AddComponent<RawImage>();
                bg.transform.SetParent(root, false);
                bg.texture = tex;
                bg.raycastTarget = false;
                bool mask = MapCache.IsMask(tex);
                bg.color = mask ? new Color(0.30f, 0.36f, 0.27f, 1f) : new Color(0.62f, 0.62f, 0.62f, 1f);
                var brt = bg.rectTransform;
                brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
                brt.sizeDelta = new Vector2(me.sizeX / 100f * scale, me.sizeY / 100f * scale);
                brt.anchoredPosition = P(0f, 0f);
            }

            // 10 km grid (100 units), thinned when zoomed far out
            float step = 100f;
            while (step * scale < 40f) step *= 2f;
            var gridCol = new Color(1f, 1f, 1f, 0.06f);
            for (float gx = Mathf.Floor((cx - W / 2f / scale) / step) * step; gx <= cx + W / 2f / scale; gx += step)
                Line(root, P(gx, cz - H / scale), P(gx, cz + H / scale), 1f, gridCol);
            for (float gz = Mathf.Floor((cz - H / 2f / scale) / step) * step; gz <= cz + H / 2f / scale; gz += step)
                Line(root, P(cx - W / scale, gz), P(cx + W / scale, gz), 1f, gridCol);

            for (int k = 0; k < all.Count; k++)
            {
                var (pts, marks, sr) = all[k];
                float alpha = single ? 0.9f : 0.25f + 0.65f * (k + 1) / all.Count; // newest brightest
                float width = single ? 3f : 2f;
                var lineCol = new Color(0.35f, 0.75f, 1f, alpha);
                int n = pts.Count / 2, stride = Math.Max(1, n / (single ? 400 : 150));
                Vector2 prev = P(pts[0], pts[1]);
                for (int i = stride; i < n; i += stride)
                {
                    var cur = P(pts[2 * i], pts[2 * i + 1]);
                    Line(root, prev, cur, width, lineCol);
                    prev = cur;
                }
                var last = P(pts[2 * (n - 1)], pts[2 * (n - 1) + 1]);
                Line(root, prev, last, width, lineCol);
                if (single)
                {
                    Dot(root, P(pts[0], pts[1]), 14f, UIKit.Good, "Start");
                    Dot(root, last, 14f, Color.white, "End");
                }
                string who = single ? "" : $"\n{sr.aircraft}, {When(sr.endedUtc)}";
                for (int i = 0; i + 2 < marks.Count; i += 3)
                {
                    if (!single && marks[i] != 1 && marks[i] != 2) continue; // damage marks would clutter the combined map
                    var (col, what) = marks[i] == 1 ? (UIKit.Amber, "Kill") : marks[i] == 2 ? (UIKit.Bad, "Lost here") : (new Color(1f, 0.55f, 0.2f), "Took damage");
                    Dot(root, P(marks[i + 1], marks[i + 2]), marks[i] == 2 ? (single ? 16f : 13f) : (single ? 11f : 9f), col, what + who);
                }
            }
            return step;
        }

        static void Line(RectTransform parent, Vector2 a, Vector2 b, float width, Color col)
        {
            var img = UIKit.Box(parent, "Seg", col);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            var d = b - a;
            rt.sizeDelta = new Vector2(d.magnitude + width * 0.5f, width);
            rt.anchoredPosition = (a + b) / 2f;
            rt.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        static void Dot(RectTransform parent, Vector2 at, float size, Color col, string tip)
        {
            var img = UIKit.Box(parent, "Dot", col);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = at;
            rt.localRotation = Quaternion.Euler(0, 0, 45f);
            Tip.Add(img, tip);
        }

        static readonly string[] Presets =
        {
            "Fortune favours the bold", "Per ardua ad astra", "No one left behind",
            "Speed is life", "Check six", "Death from above",
            "Fly low, hit hard", "First in, last out", "Nuclear option: always on the table",
        };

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
