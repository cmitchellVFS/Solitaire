using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Solitaire
{
    /// <summary>Small helpers to build uGUI hierarchies from code. Text is TextMesh Pro, so it stays sharp at any size.</summary>
    public static class UIBuilder
    {
        /// <summary>The font every label uses: TMP's default (Liberation Sans, set in TMP Settings).</summary>
        public static TMP_FontAsset Font => TMP_Settings.defaultFontAsset;

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Places the rect between relative anchors, e.g. (0.1, 0.2) to (0.9, 0.5) of its parent.</summary>
        public static RectTransform Anchor(this RectTransform rt, float minX, float minY, float maxX, float maxY)
        {
            rt.anchorMin = new Vector2(minX, minY);
            rt.anchorMax = new Vector2(maxX, maxY);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, float cornerScale = 0f)
        {
            RectTransform rt = Rect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            if (sprite != null && sprite.border != Vector4.zero)
            {
                img.type = UnityEngine.UI.Image.Type.Sliced;
                if (cornerScale > 0f) img.pixelsPerUnitMultiplier = cornerScale;
            }
            return img;
        }

        /// <summary>A single line of text that may run past its rect. Set <see cref="TMP_Text.textWrappingMode"/> to wrap.</summary>
        public static TextMeshProUGUI Label(Transform parent, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, FontStyles style = FontStyles.Normal)
        {
            RectTransform rt = Rect("Label", parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            // The font has no bold face, so TMP thickens the regular one and spreads the letters to make room.
            // Pull most of that spread back, or bold words look tracked out.
            if ((style & FontStyles.Bold) != 0) t.characterSpacing = -5f;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        public static Button Button(Transform parent, string label, UnityAction onClick, Color background, Color textColor,
            float fontSize = 30, float height = 76f)
        {
            Button button = PlainButton(parent, label, onClick, background, height);
            TextMeshProUGUI t = Label(button.transform, label, fontSize, textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            t.rectTransform.Stretch(8, 0, 8, 0);
            return button;
        }

        /// <summary>A button with an icon over a short caption, as on a phone's tool bar.</summary>
        public static Button IconButton(Transform parent, string label, Sprite icon, UnityAction onClick, Color background,
            Color foreground, float height)
        {
            Button button = PlainButton(parent, label, onClick, background, height);
            Image image = Image(button.transform, "Icon", icon, foreground);
            image.preserveAspect = true;
            image.rectTransform.Anchor(0.2f, 0.42f, 0.8f, 0.9f);
            TextMeshProUGUI t = Label(button.transform, label, 21, foreground, TextAlignmentOptions.Center, FontStyles.Bold);
            t.rectTransform.Anchor(0f, 0.06f, 1f, 0.4f);
            return button;
        }

        /// <summary>Recolors a button's icon and caption, such as when it is turned off.</summary>
        public static void SetForeground(this Button button, Color color)
        {
            foreach (Graphic g in button.GetComponentsInChildren<Graphic>(true))
                if (g != button.targetGraphic && g.name != "Selected") g.color = color;
        }

        static Button PlainButton(Transform parent, string label, UnityAction onClick, Color background, float height)
        {
            Image bg = Image(parent, label + " Button", CardArt.Rounded, background, 1.6f);
            bg.raycastTarget = true;
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.93f, 0.93f, 0.93f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.35f);
            colors.fadeDuration = 0.06f;
            button.colors = colors;
            var nav = new Navigation { mode = Navigation.Mode.None };
            button.navigation = nav;
            if (onClick != null) button.onClick.AddListener(onClick);

            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            return button;
        }

        public static void SetLabel(this Button button, string text) => button.GetComponentInChildren<TMP_Text>().text = text;

        public static VerticalLayoutGroup Column(RectTransform rt, float spacing, RectOffset padding = null,
            TextAnchor align = TextAnchor.UpperCenter)
        {
            var g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            g.spacing = spacing;
            g.padding = padding ?? new RectOffset();
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = false;
            return g;
        }

        public static HorizontalLayoutGroup Row(RectTransform rt, float spacing, RectOffset padding = null,
            TextAnchor align = TextAnchor.MiddleCenter)
        {
            var g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.padding = padding ?? new RectOffset();
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = true;
            g.childForceExpandHeight = true;
            return g;
        }

        public static LayoutElement Layout(Component c, float preferredHeight = -1f, float preferredWidth = -1f, float flexibleWidth = -1f)
        {
            // Not ??: a missing Unity component can be a "fake null" object in the Editor.
            if (!c.TryGetComponent(out LayoutElement le)) le = c.gameObject.AddComponent<LayoutElement>();
            if (preferredHeight >= 0f) { le.minHeight = preferredHeight; le.preferredHeight = preferredHeight; }
            if (preferredWidth >= 0f) { le.minWidth = preferredWidth; le.preferredWidth = preferredWidth; }
            if (flexibleWidth >= 0f) le.flexibleWidth = flexibleWidth;
            return le;
        }

        /// <summary>A row of mutually exclusive choices. Returns a function that redraws it for a new selection.</summary>
        public static Action<int> Segmented(Transform parent, string[] options, int selected, Action<int> onSelect,
            Color[] swatches = null, float height = 70f)
        {
            RectTransform row = Rect("Choices", parent);
            Row(row, 10f);
            Layout(row, height);
            var buttons = new Button[options.Length];
            var frames = new Image[options.Length];
            int current = selected;

            void Paint()
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    bool on = i == current;
                    var bg = (Image)buttons[i].targetGraphic;
                    var text = buttons[i].GetComponentInChildren<TMP_Text>();
                    if (swatches != null)
                    {
                        bg.color = swatches[i];
                        text.color = Theme.Text;
                        frames[i].enabled = on;
                    }
                    else
                    {
                        bg.color = on ? Theme.Button : Theme.ButtonQuiet;
                        text.color = on ? Theme.ButtonText : Theme.Text;
                    }
                }
            }

            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                buttons[i] = Button(row, options[i], () =>
                {
                    current = index;
                    Paint();
                    onSelect(index);
                }, Theme.ButtonQuiet, Theme.Text, 26, height);
                Image frame = Image(buttons[i].transform, "Selected", CardArt.RoundedOutline, Theme.Accent, 1.6f);
                frame.rectTransform.Stretch(-3, -3, -3, -3);
                frames[i] = frame;
                frame.enabled = false;
            }
            Paint();
            return s =>
            {
                current = s;
                Paint();
            };
        }
    }
}
