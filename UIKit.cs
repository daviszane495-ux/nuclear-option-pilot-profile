using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PilotProfile
{
    /// <summary>
    /// Small uGUI builder. Fonts and buttons are borrowed from the game's own main-menu
    /// button so the profile screen matches it. Works with legacy Text or TextMeshPro.
    /// </summary>
    internal static class UIKit
    {
        public static GameObject ButtonTemplate;
        static Font _font;
        static TMP_FontAsset _tmpFont;

        // Palette matched to the main menu: grey translucent panels, light text, amber accent.
        public static readonly Color Backdrop = new Color(0f, 0f, 0f, 0.6f);
        public static readonly Color PanelBg = new Color(0.26f, 0.26f, 0.27f, 0.96f);
        public static readonly Color Card = new Color(0.36f, 0.36f, 0.37f, 0.9f);
        public static readonly Color CardDim = new Color(0.30f, 0.30f, 0.31f, 0.6f);
        public static readonly Color Track = new Color(0.20f, 0.20f, 0.21f, 1f);
        public static readonly Color Text = new Color(0.93f, 0.93f, 0.91f);
        public static readonly Color Muted = new Color(0.68f, 0.68f, 0.66f);
        public static readonly Color Amber = new Color(0.88f, 0.63f, 0.19f);
        public static readonly Color Good = new Color(0.39f, 0.60f, 0.13f);
        public static readonly Color Bad = new Color(0.64f, 0.18f, 0.18f);

        public static void UseTemplate(GameObject button)
        {
            ButtonTemplate = button;
            var tmp = button.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) _tmpFont = tmp.font;
            var txt = button.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (txt != null) _font = txt.font;
            if (_font == null && _tmpFont == null)
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Stretch(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
            return rt;
        }

        public static Image Box(Transform parent, string name, Color c)
        {
            var img = Rect(parent, name).gameObject.AddComponent<Image>();
            img.color = c;
            return img;
        }

        public static Graphic Label(Transform parent, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var rt = Rect(parent, "Label");
            if (_tmpFont != null)
            {
                var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
                t.font = _tmpFont;
                t.text = text;
                t.fontSize = size;
                t.color = color;
                t.richText = true;
                t.raycastTarget = false;
                t.alignment = align switch
                {
                    TextAnchor.MiddleCenter => TextAlignmentOptions.Center,
                    TextAnchor.MiddleRight => TextAlignmentOptions.Right,
                    TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
                    _ => TextAlignmentOptions.Left,
                };
                return t;
            }
            var x = rt.gameObject.AddComponent<UnityEngine.UI.Text>();
            x.font = _font;
            x.text = text;
            x.fontSize = size;
            x.color = color;
            x.alignment = align;
            x.supportRichText = true;
            x.raycastTarget = false;
            x.horizontalOverflow = HorizontalWrapMode.Wrap;
            x.verticalOverflow = VerticalWrapMode.Overflow;
            return x;
        }

        public static void SetText(GameObject go, string text)
        {
            var tmp = go.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) { tmp.text = text; return; }
            var txt = go.GetComponentInChildren<UnityEngine.UI.Text>(true);
            if (txt != null) txt.text = text;
        }

        public static string GetText(GameObject go)
        {
            var tmp = go.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) return tmp.text;
            var txt = go.GetComponentInChildren<UnityEngine.UI.Text>(true);
            return txt != null ? txt.text : "";
        }

        /// <summary>Clone the game's menu button: same sprite, font, hover tint and sound.</summary>
        public static Button GameButton(Transform parent, string text, UnityAction onClick, float width, float height)
        {
            text = (text ?? "").ToUpperInvariant(); // match the game's own menu buttons
            Button b;
            // The game's button template ignores scroll clipping (it draws over the header
            // when scrolled), so buttons inside a scroll view are built plain.
            bool inScroll = parent != null && parent.GetComponentInParent<RectMask2D>() != null;
            if (ButtonTemplate != null && !inScroll)
            {
                var go = UnityEngine.Object.Instantiate(ButtonTemplate, parent, false);
                go.name = "PP_" + text;
                go.SetActive(true);
                b = go.GetComponent<Button>() ?? go.AddComponent<Button>();
                SetText(go, text);
            }
            else
            {
                var img = Box(parent, "PP_" + text, Color.white);
                b = img.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                b.colors = new ColorBlock
                {
                    normalColor = new Color(0.45f, 0.47f, 0.5f, 0.95f),
                    highlightedColor = new Color(0.58f, 0.61f, 0.66f, 1f),
                    pressedColor = new Color(0.36f, 0.38f, 0.41f, 1f),
                    selectedColor = new Color(0.45f, 0.47f, 0.5f, 0.95f),
                    disabledColor = new Color(0.3f, 0.3f, 0.3f, 0.6f),
                    colorMultiplier = 1f,
                    fadeDuration = 0.08f,
                };
                Stretch(Label(img.transform, text, 18, Text, TextAnchor.MiddleCenter).rectTransform);
            }
            b.onClick = new Button.ButtonClickedEvent(); // drop the template's persistent listeners
            b.onClick.AddListener(onClick);
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            Size(b.gameObject, width, height);
            return b;
        }

        /// <summary>One-line text box. onDone runs when you press Enter or click away.</summary>
        public static GameObject TextInput(Transform parent, string value, int maxChars, UnityAction<string> onDone, float width, float height)
        {
            var bg = Box(parent, "Input", Track);
            Size(bg.gameObject, width, height);
            var view = Stretch(Rect(bg.transform, "View"), 10, 4, 10, 4);
            view.gameObject.AddComponent<RectMask2D>();
            var label = Label(view, "", 17, Text);
            Stretch(label.rectTransform);
            // The input field builds its typing cursor when it is enabled, and only if it already
            // knows its text, so set it up while inactive and switch it on at the end.
            bg.gameObject.SetActive(false);
            if (label is TMP_Text tmp)
            {
                tmp.richText = false;
                tmp.enableWordWrapping = false;
                var f = bg.gameObject.AddComponent<TMP_InputField>();
                f.textViewport = view;
                f.textComponent = tmp;
                f.targetGraphic = bg;
                f.characterLimit = maxChars;
                f.richText = false;
                f.customCaretColor = true;
                f.caretColor = Amber;
                f.caretWidth = 3;
                f.caretBlinkRate = 0.85f;
                f.selectionColor = new Color(Amber.r, Amber.g, Amber.b, 0.35f);
                f.text = value;
                f.onEndEdit.AddListener(onDone);
            }
            else
            {
                var txt = (UnityEngine.UI.Text)label;
                txt.supportRichText = false;
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                var f = bg.gameObject.AddComponent<InputField>();
                f.textComponent = txt;
                f.targetGraphic = bg;
                f.characterLimit = maxChars;
                f.customCaretColor = true;
                f.caretColor = Amber;
                f.caretWidth = 3;
                f.selectionColor = new Color(Amber.r, Amber.g, Amber.b, 0.35f);
                f.text = value;
                f.onEndEdit.AddListener(onDone);
            }
            bg.gameObject.SetActive(true);
            return bg.gameObject;
        }

        public static LayoutElement Size(GameObject go, float w = -1, float h = -1, float flexW = -1, float flexH = -1)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            // A fixed size also means "don't stretch", unless a flex value is given.
            if (w >= 0) { le.preferredWidth = w; le.minWidth = w; le.flexibleWidth = 0; }
            if (h >= 0) { le.preferredHeight = h; le.minHeight = h; le.flexibleHeight = 0; }
            if (flexW >= 0) le.flexibleWidth = flexW;
            if (flexH >= 0) le.flexibleHeight = flexH;
            var rt = (RectTransform)go.transform;
            if (w >= 0 || h >= 0) rt.sizeDelta = new Vector2(w >= 0 ? w : rt.sizeDelta.x, h >= 0 ? h : rt.sizeDelta.y);
            return le;
        }

        public static T Layout<T>(GameObject go, float spacing, int pad = 0, bool expandW = true) where T : HorizontalOrVerticalLayoutGroup
        {
            var g = go.AddComponent<T>();
            g.spacing = spacing;
            g.padding = new RectOffset(pad, pad, pad, pad);
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = expandW;
            g.childForceExpandHeight = false;
            return g;
        }

        public static RectTransform Row(Transform parent, float height, float spacing = 8)
        {
            var rt = Rect(parent, "Row");
            Layout<HorizontalLayoutGroup>(rt.gameObject, spacing, 0, false);
            Size(rt.gameObject, h: height);
            return rt;
        }

        /// <summary>Vertical scroll area; returns the content transform to fill.</summary>
        public static RectTransform Scroll(Transform parent, float spacing = 6)
        {
            var root = Rect(parent, "Scroll");
            Stretch(root);
            var sr = root.gameObject.AddComponent<ScrollRect>();
            var vp = Rect(root, "Viewport");
            Stretch(vp);
            vp.gameObject.AddComponent<RectMask2D>();
            vp.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.001f); // catches the scroll wheel
            var content = Rect(vp, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            Layout<VerticalLayoutGroup>(content.gameObject, spacing, 2);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.viewport = vp;
            sr.content = content;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 40;
            return content;
        }

        /// <summary>Horizontal progress bar (0..1) with optional overlay caption.</summary>
        public static void Bar(Transform parent, float fraction, Color fill, float height, string caption = null)
        {
            var track = Box(parent, "Bar", Track);
            Size(track.gameObject, h: height, flexW: 1);
            var f = Box(track.transform, "Fill", fill);
            var rt = f.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(Mathf.Clamp01(fraction), 1);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            if (caption != null)
                Stretch(Label(track.transform, caption, Mathf.Max(11, (int)height - 6), Text, TextAnchor.MiddleCenter).rectTransform);
        }

        /// <summary>A service ribbon: vertical stripes plus a tier numeral. Greyed when locked.</summary>
        public static RectTransform Ribbon(Transform parent, Color[] stripes, int tier, float w, float h)
        {
            var root = Rect(parent, "Ribbon");
            Size(root.gameObject, w, h);
            // Stripes are anchored by hand: a layout group here would report flexible
            // size to the parent and blow the ribbon up to fill the header.
            for (int i = 0; i < stripes.Length; i++)
            {
                var c = stripes[i];
                var s = Box(root, "Stripe", tier > 0 ? c : Color.Lerp(c, Color.grey, 0.75f) * new Color(1, 1, 1, 0.5f)).rectTransform;
                s.anchorMin = new Vector2((float)i / stripes.Length, 0);
                s.anchorMax = new Vector2((float)(i + 1) / stripes.Length, 1);
                s.offsetMin = s.offsetMax = Vector2.zero;
            }
            if (tier > 0)
            {
                var lbl = Label(root, Unlocks.Roman(tier), Mathf.Max(10, (int)(h * 0.7f)), Color.white, TextAnchor.MiddleCenter);
                Stretch(lbl.rectTransform);
                var sh = lbl.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.9f);
            }
            HoverTarget(root);
            return root;
        }

        // ------------------------------------------------------------ medals

        public static readonly Color Bronze = new Color(0.76f, 0.49f, 0.25f);
        public static readonly Color Silver = new Color(0.80f, 0.82f, 0.85f);
        public static readonly Color GoldMetal = new Color(0.96f, 0.78f, 0.25f);

        static readonly System.Collections.Generic.Dictionary<string, Sprite> _sprites =
            new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>
        /// A medal: short striped drape on top, metal disc below with an embossed glyph
        /// (star, trefoil, wings, shield). Sprites are drawn once at runtime, no assets.
        /// </summary>
        public static RectTransform Medal(Transform parent, Color[] stripes, int metal, string glyph, float w, bool unlocked)
        {
            var root = Rect(parent, "Medal");
            Size(root.gameObject, w, w * 1.6f);
            Color metalCol = metal >= 3 ? GoldMetal : metal == 2 ? Silver : Bronze;
            Color Dim(Color c) => unlocked ? c : Color.Lerp(c, Color.grey, 0.8f) * new Color(1, 1, 1, 0.45f);

            // drape (top 45%)
            for (int i = 0; i < stripes.Length; i++)
            {
                var s = Box(root, "Drape", Dim(stripes[i])).rectTransform;
                s.anchorMin = new Vector2(0.15f + 0.7f * i / stripes.Length, 0.55f);
                s.anchorMax = new Vector2(0.15f + 0.7f * (i + 1) / stripes.Length, 1f);
                s.offsetMin = s.offsetMax = Vector2.zero;
            }
            // disc + rim + glyph (bottom, square)
            var disc = Rect(root, "Disc");
            disc.anchorMin = new Vector2(0, 0);
            disc.anchorMax = new Vector2(1, 0);
            disc.pivot = new Vector2(0.5f, 0);
            disc.sizeDelta = new Vector2(0, w);
            disc.anchoredPosition = Vector2.zero;
            AddSprite(disc, "disc", Dim(metalCol * 0.65f + new Color(0, 0, 0, 0.35f)), 0f);
            AddSprite(disc, "disc", Dim(metalCol), 0.08f);
            AddSprite(disc, glyph, Dim(metalCol * 0.55f + new Color(0, 0, 0, 0.45f)), 0.22f);
            HoverTarget(root);
            return root;
        }

        /// <summary>An invisible graphic so the whole shape catches the mouse (tooltips).</summary>
        public static void HoverTarget(RectTransform r)
        {
            if (r.GetComponent<Graphic>() != null) return;
            var g = r.gameObject.AddComponent<Image>();
            g.color = Color.clear;
            g.raycastTarget = true;
        }

        static void AddSprite(RectTransform parent, string shape, Color c, float inset)
        {
            var img = Rect(parent, shape).gameObject.AddComponent<Image>();
            img.sprite = Shape(shape);
            img.color = c;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(inset, inset);
            rt.anchorMax = new Vector2(1 - inset, 1 - inset);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>White alpha-mask sprites, 64 px, anti-aliased by 2x2 supersampling.</summary>
        static Sprite Shape(string shape)
        {
            if (_sprites.TryGetValue(shape, out var sp) && sp != null) return sp;
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                {
                    float u = (x + 0.25f + sx * 0.5f) / N * 2f - 1f, v = (y + 0.25f + sy * 0.5f) / N * 2f - 1f;
                    if (Inside(shape, u, v)) hits++;
                }
                px[y * N + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 4));
            }
            tex.SetPixels32(px);
            tex.Apply();
            sp = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
            _sprites[shape] = sp;
            return sp;
        }

        static bool Inside(string shape, float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            float a = Mathf.Atan2(v, u);
            switch (shape)
            {
                case "disc":
                    return r <= 1f;
                case "star":
                {
                    // 5-point star: radius alternates between outer and inner along the angle
                    float k = Mathf.Repeat(a - Mathf.PI / 2f, 2f * Mathf.PI / 5f) / (2f * Mathf.PI / 5f); // 0..1 per point
                    float t = Mathf.Abs(k - 0.5f) * 2f; // 1 at tips, 0 between
                    return r <= Mathf.Lerp(0.42f, 1f, t * t);
                }
                case "trefoil":
                {
                    if (r <= 0.18f) return true;
                    if (r < 0.3f || r > 1f) return false;
                    float deg = Mathf.Repeat(a * Mathf.Rad2Deg - 90f + 30f, 120f);
                    return deg < 60f;
                }
                case "wings":
                {
                    // chevron pointing up, with swept wing tips
                    float ax = Mathf.Abs(u);
                    float w = -v; // flip so the chevron points up
                    float centre = 0.55f * ax - 0.1f;
                    return ax <= 0.95f && w <= centre + 0.42f - ax * 0.15f && w >= centre - 0.05f;
                }
                case "shield":
                {
                    if (v > 0.85f || Mathf.Abs(u) > 0.75f) return false;
                    if (v >= 0f) return true;
                    return Mathf.Abs(u) <= 0.75f * (1f - Mathf.Pow(-v / 0.95f, 1.6f)) && v >= -0.95f;
                }
                default:
                    return r <= 0.5f;
            }
        }
    }
}

namespace PilotProfile
{
    /// <summary>Hover text for any UI element; shown by <see cref="TooltipView"/>.</summary>
    internal sealed class Tip : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public string Text;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => TooltipView.Show(Text);
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => TooltipView.Hide();
        void OnDisable() => TooltipView.Hide();

        public static void Add(Component target, string text)
        {
            if (string.IsNullOrEmpty(text) || target == null) return;
            var t = target.gameObject.GetComponent<Tip>() ?? target.gameObject.AddComponent<Tip>();
            t.Text = text;
        }
    }

    /// <summary>One floating tooltip box that follows the mouse inside the profile screen.</summary>
    internal sealed class TooltipView : MonoBehaviour
    {
        static TooltipView _i;
        RectTransform _rt, _parent;
        UnityEngine.UI.Graphic _label;
        Canvas _canvas;

        public static void Create(RectTransform parent)
        {
            var box = UIKit.Box(parent, "Tooltip", new Color(0.12f, 0.12f, 0.13f, 0.97f));
            box.raycastTarget = false;
            var rt = box.rectTransform;
            rt.pivot = new Vector2(0, 1);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            var v = UIKit.Layout<UnityEngine.UI.VerticalLayoutGroup>(box.gameObject, 0, 8);
            var fit = box.gameObject.AddComponent<UnityEngine.UI.ContentSizeFitter>();
            fit.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            fit.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            _i = box.gameObject.AddComponent<TooltipView>();
            _i._rt = rt;
            _i._parent = parent;
            _i._canvas = parent.GetComponentInParent<Canvas>().rootCanvas;
            _i._label = UIKit.Label(box.transform, "", 16, UIKit.Text);
            if (_i._label is UnityEngine.UI.Text t) t.horizontalOverflow = HorizontalWrapMode.Overflow;
            box.gameObject.SetActive(false);
        }

        public static void Show(string text)
        {
            if (_i == null) return;
            UIKit.SetText(_i.gameObject, text);
            _i.transform.SetAsLastSibling();
            _i.gameObject.SetActive(true);
            _i.Follow();
        }

        public static void Hide()
        {
            if (_i != null) _i.gameObject.SetActive(false);
        }

        void Update() => Follow();

        void Follow()
        {
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_parent, BepInEx.UnityInput.Current.mousePosition, cam, out var p))
                _rt.anchoredPosition = p + new Vector2(18, -18) - _parent.rect.center + Vector2.zero;
        }
    }
}
