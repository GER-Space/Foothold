using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Foothold.UIKit
{
    /// <summary>
    /// A small UGUI kit for KSP mods: windows, rows and columns, labels, buttons, tabs, progress bars and scroll lists,
    /// built in code when they're opened (no Unity project, no asset bundle). They look like KSP's own windows: its
    /// UI skin's sprites, its TextMeshPro font, on its dialog canvas (so KSP's UI scale applies).
    ///
    /// Live values are bindings: a label takes a Func&lt;string&gt;, a button a Func&lt;bool&gt; for "enabled", a bar a
    /// Func&lt;float&gt;; the window calls them twice a second (Window.Refresh). Lists rebuild their rows when the set of
    /// items changes (List).
    ///
    /// Nothing here knows Foothold: the folder can move to another mod (Kerbal Konstructs) as it is, with another
    /// namespace.
    /// </summary>
    public static class Kit
    {
        public static class Colors
        {
            public static readonly Color Accent = Hex("c8e66a");
            public static readonly Color Text = Hex("dde2e6");
            public static readonly Color Muted = Hex("9aa4ad");
            public static readonly Color Warn = Hex("ff9040");
            public static readonly Color Caution = Hex("ffb060");
            public static readonly Color Good = Hex("6fcf6f");
            public static readonly Color Info = Hex("7fb4ff");
            public static readonly Color Panel = Hex("2b3238");
            public static readonly Color Row = Hex("30383f");
            public static readonly Color Track = Hex("1c2125");
            public static readonly Color Selected = Hex("4d5a2a");
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }

        public static string RichHex(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);

        public static UISkinDef Skin => UISkinManager.defaultSkin;
        public static TMP_FontAsset Font => UISkinManager.TMPFont;

        /// <summary>KSP's dialog canvas: its windows follow KSP's UI scale</summary>
        public static Transform CanvasRoot => KSP.UI.UIMasterController.Instance != null ? KSP.UI.UIMasterController.Instance.dialogCanvas.transform : null;
        public static float CanvasScale => KSP.UI.UIMasterController.Instance != null ? KSP.UI.UIMasterController.Instance.dialogCanvas.scaleFactor : 1f;

        // ------------------------------------------------------------------------------------------- building blocks

        public static RectTransform NewRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>A sliced sprite of KSP's skin (or a plain color without one)</summary>
        public static Image Background(RectTransform rect, Sprite sprite, Color color)
        {
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            return image;
        }

        public static LayoutElement Size(Component component, float width = -1f, float height = -1f, float flexWidth = -1f, float flexHeight = -1f)
        {
            LayoutElement layout = component.gameObject.GetComponent<LayoutElement>() ?? component.gameObject.AddComponent<LayoutElement>();
            // a fixed size doesn't grow (a layout group would pass on its children's flexible size otherwise)
            if (width >= 0f) { layout.preferredWidth = width; layout.minWidth = width; if (flexWidth < 0f) layout.flexibleWidth = 0f; }
            if (height >= 0f) { layout.preferredHeight = height; layout.minHeight = height; if (flexHeight < 0f) layout.flexibleHeight = 0f; }
            if (flexWidth >= 0f) { layout.flexibleWidth = flexWidth; }
            if (flexHeight >= 0f) { layout.flexibleHeight = flexHeight; }
            return layout;
        }

        /// <summary>A column: children top to bottom, as wide as the column</summary>
        public static RectTransform Column(Transform parent, float spacing = 6f, int padding = 0, string name = "Column")
        {
            RectTransform rect = NewRect(name, parent);
            VerticalLayoutGroup layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        /// <summary>A row: children left to right, vertically centered</summary>
        public static RectTransform Row(Transform parent, float spacing = 8f, int padX = 0, int padY = 0, string name = "Row")
        {
            RectTransform rect = NewRect(name, parent);
            HorizontalLayoutGroup layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(padX, padX, padY, padY);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return rect;
        }

        /// <summary>A row on a dark rounded panel (a list row, a card)</summary>
        public static RectTransform PanelRow(Transform parent, float spacing = 10f)
        {
            RectTransform row = Row(parent, spacing, 10, 6, "PanelRow");
            Background(row, Skin?.box?.normal?.background, Colors.Row);
            LayoutElement layout = row.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = 34f;        // grows with wrapped text
            return row;
        }

        /// <summary>Takes up the room left in a row</summary>
        public static RectTransform Spacer(Transform parent)
        {
            RectTransform rect = NewRect("Spacer", parent);
            Size(rect, flexWidth: 1f);
            return rect;
        }

        public static TextMeshProUGUI Label(Transform parent, string text, float size = 13f, Color? color = null, bool bold = false,
            float width = -1f, bool flex = false, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
        {
            RectTransform rect = NewRect("Label", parent);
            TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = Font;
            label.fontSize = size;
            label.color = color ?? Colors.Text;
            label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            label.richText = true;
            label.enableWordWrapping = true;
            label.alignment = align;
            label.raycastTarget = false;
            label.text = text;
            if (flex)
            {
                // takes what's left of the row and wraps there, instead of pushing the rest out
                Size(label, width: 0f, flexWidth: 1f);
            }
            else if (width >= 0f)
            {
                Size(label, width: width);
            }
            return label;
        }

        /// <summary>A label whose text comes from a binding</summary>
        public static TextMeshProUGUI Label(Transform parent, Bindings bindings, Func<string> text, float size = 13f, Color? color = null,
            bool bold = false, float width = -1f, bool flex = false)
        {
            TextMeshProUGUI label = Label(parent, text(), size, color, bold, width, flex);
            bindings.Add(() => label.text = text());
            return label;
        }

        public static TextMeshProUGUI Heading(Transform parent, string text) => Label(parent, text, 14f, Colors.Accent, true);

        /// <summary>A button in KSP's style; enabled (optional) is a binding</summary>
        public static Button Button(Transform parent, string text, Action onClick, Bindings bindings = null, Func<bool> enabled = null,
            float width = -1f, float height = 28f)
        {
            RectTransform rect = NewRect("Button", parent);
            UIStyle style = Skin?.button;
            Image image = Background(rect, style?.normal?.background, Color.white);
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            if (style?.highlight?.background != null)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState
                {
                    highlightedSprite = style.highlight.background,
                    pressedSprite = style.active?.background ?? style.highlight.background,
                    disabledSprite = style.disabled?.background ?? style.normal.background
                };
            }
            button.onClick.AddListener(() => onClick());
            TextMeshProUGUI label = Label(rect, text, 12f, align: TextAlignmentOptions.Center);
            label.enableWordWrapping = false;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(8f, 0f);
            labelRect.offsetMax = new Vector2(-8f, 0f);
            float preferred = width >= 0f ? width : Mathf.Max(60f, label.GetPreferredValues(text).x + 20f);
            Size(button, width: preferred, height: height);
            if (enabled != null && bindings != null)
            {
                bindings.Add(() =>
                {
                    bool on = enabled();
                    button.interactable = on;
                    label.color = on ? Colors.Text : Colors.Muted;
                });
            }
            return button;
        }

        /// <summary>A button whose text comes from a binding (keeps its size)</summary>
        public static Button Button(Transform parent, Bindings bindings, Func<string> text, Action onClick, Func<bool> enabled = null, float width = 80f)
        {
            Button button = Button(parent, text(), onClick, bindings, enabled, width);
            TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>();
            bindings.Add(() => label.text = text());
            return button;
        }

        /// <summary>A progress bar; value (0..1) is a binding</summary>
        public static RectTransform Bar(Transform parent, Bindings bindings, Func<float> value, Color color, float width = -1f)
        {
            RectTransform track = NewRect("Bar", parent);
            Background(track, null, Colors.Track);
            Size(track, width: width, height: 8f, flexWidth: width < 0f ? 1f : -1f);
            RectTransform fill = NewRect("Fill", track);
            Background(fill, null, color);
            fill.anchorMin = Vector2.zero;
            fill.pivot = new Vector2(0f, 0.5f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            Action update = () => fill.anchorMax = new Vector2(Mathf.Clamp01(value()), 1f);
            update();
            bindings.Add(update);
            return track;
        }

        /// <summary>
        /// A scrolling area; returns its content column. With bindings it is as tall as its content up to height
        /// (shrinks with a short list), else always height.
        /// </summary>
        public static RectTransform Scroll(Transform parent, float height, float spacing = 6f, Bindings bindings = null, float minHeight = 60f)
        {
            RectTransform view = NewRect("Scroll", parent);
            LayoutElement viewSize = Size(view, height: height, flexWidth: 1f);
            ScrollRect scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            RectTransform viewport = NewRect("Viewport", view);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = new Vector2(-12f, 0f);
            viewport.gameObject.AddComponent<RectMask2D>();
            Background(viewport, null, new Color(0f, 0f, 0f, 0.001f));     // catches the wheel over gaps

            RectTransform content = Column(viewport, spacing, 0, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            RectTransform bar = NewRect("Scrollbar", view);
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = Vector2.one;
            bar.pivot = new Vector2(1f, 0.5f);
            bar.sizeDelta = new Vector2(8f, 0f);
            Background(bar, null, Colors.Track);
            Scrollbar scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            RectTransform handle = NewRect("Handle", bar);
            handle.offsetMin = Vector2.zero;
            handle.offsetMax = Vector2.zero;
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = Background(handle, null, Colors.Muted);

            if (bindings != null)
            {
                bindings.Add(() =>
                {
                    float wanted = Mathf.Clamp(LayoutUtility.GetPreferredHeight(content), minHeight, height);
                    if (Mathf.Abs(viewSize.preferredHeight - wanted) > 1f)
                    {
                        viewSize.preferredHeight = viewSize.minHeight = wanted;
                    }
                });
            }
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            return content;
        }

        /// <summary>
        /// A picture (a texture, e.g. a model render), cropped to fill width × height from the middle; without a
        /// texture an empty dark box
        /// </summary>
        public static RawImage Picture(Transform parent, Texture texture, float width, float height)
        {
            RectTransform rect = NewRect("Picture", parent);
            RawImage image = rect.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = texture != null ? Color.white : Colors.Track;
            image.raycastTarget = false;
            if (texture != null && texture.width > 0 && texture.height > 0)
            {
                float aspect = width / height, source = (float)texture.width / texture.height;
                image.uvRect = aspect >= source
                    ? new Rect(0f, (1f - source / aspect) / 2f, 1f, source / aspect)
                    : new Rect((1f - aspect / source) / 2f, 0f, aspect / source, 1f);
            }
            Size(image, width: width, height: height);
            return image;
        }

        /// <summary>Removes all children of a container (a list being rebuilt)</summary>
        public static void Clear(Transform container)
        {
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                GameObject child = container.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }
    }
}
