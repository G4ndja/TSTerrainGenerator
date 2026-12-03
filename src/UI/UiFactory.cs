using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TSTerrainGenerator.UI
{
    public sealed class StyledButton
    {
        public GameObject GameObject;
        public Button Button;
        public Image Background;
        public TextMeshProUGUI Label;
    }

    public sealed class LabeledSliderControl
    {
        public GameObject Root;
        public TextMeshProUGUI TitleLabel;
        public TextMeshProUGUI ValueLabel;
        public Slider Slider;
    }

    /// <summary>
    /// Runtime uGUI + TextMeshPro construction helpers with strict LayoutElement sizing.
    /// </summary>
    public static class UiFactory
    {
        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            if (parent != null)
                rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            return rt;
        }

        public static void Stretch(RectTransform rt, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        public static Image AddBackground(GameObject go, Color color, bool raycastTarget = true)
        {
            var img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycastTarget;
            return img;
        }

        public static Outline AddBorder(GameObject go, Color color, float thickness = 1f)
        {
            var outline = go.GetComponent<Outline>() ?? go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, -thickness);
            outline.useGraphicAlpha = true;
            return outline;
        }

        public static LayoutElement SetLayout(
            GameObject go,
            float minWidth = -1f,
            float preferredWidth = -1f,
            float flexibleWidth = -1f,
            float minHeight = -1f,
            float preferredHeight = -1f,
            float flexibleHeight = -1f)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (minWidth >= 0f) le.minWidth = minWidth;
            if (preferredWidth >= 0f) le.preferredWidth = preferredWidth;
            if (flexibleWidth >= 0f) le.flexibleWidth = flexibleWidth;
            if (minHeight >= 0f) le.minHeight = minHeight;
            if (preferredHeight >= 0f) le.preferredHeight = preferredHeight;
            if (flexibleHeight >= 0f) le.flexibleHeight = flexibleHeight;
            return le;
        }

        public static LayoutElement FixHeight(GameObject go, float height)
        {
            return SetLayout(go, minHeight: height, preferredHeight: height, flexibleHeight: 0f);
        }

        public static LayoutElement FixWidth(GameObject go, float width)
        {
            return SetLayout(go, minWidth: width, preferredWidth: width, flexibleWidth: 0f);
        }

        public static LayoutElement FixSize(GameObject go, float width, float height)
        {
            return SetLayout(go, minWidth: width, preferredWidth: width, flexibleWidth: 0f, minHeight: height, preferredHeight: height, flexibleHeight: 0f);
        }

        public static HorizontalLayoutGroup AddHorizontalLayout(
            GameObject go,
            float spacing = 4f,
            RectOffset padding = null,
            TextAnchor alignment = TextAnchor.MiddleLeft,
            bool expandWidth = false,
            bool expandHeight = false)
        {
            var h = go.GetComponent<HorizontalLayoutGroup>() ?? go.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = padding ?? new RectOffset(0, 0, 0, 0);
            h.childAlignment = alignment;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = expandWidth;
            h.childForceExpandHeight = expandHeight;
            return h;
        }

        public static VerticalLayoutGroup AddVerticalLayout(
            GameObject go,
            float spacing = 4f,
            RectOffset padding = null,
            TextAnchor alignment = TextAnchor.UpperLeft,
            bool expandWidth = true,
            bool expandHeight = false)
        {
            var v = go.GetComponent<VerticalLayoutGroup>() ?? go.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = padding ?? new RectOffset(0, 0, 0, 0);
            v.childAlignment = alignment;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = expandWidth;
            v.childForceExpandHeight = expandHeight;
            return v;
        }

        public static TextMeshProUGUI CreateLabel(
            Transform parent,
            string text,
            float fontSize,
            Color color,
            bool bold = false,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
            bool wrap = true,
            string name = "Label")
        {
            var rt = CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = bold ? UiTheme.BoldFont : UiTheme.RegularFont;
            tmp.text = text ?? string.Empty;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        public static StyledButton CreateButton(
            Transform parent,
            string text,
            Color backgroundColor,
            Color textColor,
            float fontSize,
            Action onClick,
            bool bold = false,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center,
            string name = "Button")
        {
            var rt = CreateRect(name, parent);
            var img = AddBackground(rt.gameObject, Color.white, true);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            ApplyButtonColor(btn, backgroundColor, forceInstant: true);

            var navigation = btn.navigation;
            navigation.mode = Navigation.Mode.None;
            btn.navigation = navigation;

            if (onClick != null)
                btn.onClick.AddListener(() => onClick());

            var lbl = CreateLabel(rt, text, fontSize, textColor, bold, alignment, false, "Text");
            Stretch(lbl.rectTransform, 5f, 1f, 5f, 1f);

            return new StyledButton
            {
                GameObject = rt.gameObject,
                Button = btn,
                Background = img,
                Label = lbl
            };
        }

        public static void ApplyButtonColor(Button btn, Color baseColor, bool forceInstant = false)
        {
            if (btn == null) return;

            ColorBlock existing = btn.colors;
            if (!forceInstant &&
                ColorsNearlyEqual(existing.normalColor, baseColor) &&
                Mathf.Abs(existing.colorMultiplier - 1f) < 0.001f &&
                Mathf.Abs(existing.fadeDuration - 0.07f) < 0.001f)
            {
                return;
            }

            Color disabledColor = new Color(baseColor.r * 0.65f, baseColor.g * 0.65f, baseColor.b * 0.65f, 0.55f);
            btn.colors = new ColorBlock
            {
                normalColor = baseColor,
                highlightedColor = UiTheme.Lighten(baseColor, 0.08f),
                pressedColor = UiTheme.Darken(baseColor, 0.06f),
                selectedColor = baseColor,
                disabledColor = disabledColor,
                colorMultiplier = 1f,
                fadeDuration = 0.07f
            };

            if (btn.targetGraphic != null)
            {
                Color effective = btn.interactable ? baseColor : disabledColor;
                if (btn.targetGraphic.canvasRenderer != null)
                    btn.targetGraphic.canvasRenderer.SetColor(effective);
                btn.targetGraphic.CrossFadeColor(effective, 0f, true, true);
            }
        }

        private static bool ColorsNearlyEqual(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f &&
                   Mathf.Abs(a.g - b.g) < 0.002f &&
                   Mathf.Abs(a.b - b.b) < 0.002f &&
                   Mathf.Abs(a.a - b.a) < 0.002f;
        }

        /// <summary>
        /// Creates a compact two-line slider control with fine -/+ nudge buttons and a properly bounded thumb handle
        /// that never overflows into the header label above.
        /// </summary>
        public static LabeledSliderControl CreateLabeledSlider(
            Transform parent,
            string title,
            float minValue,
            float maxValue,
            float initialValue,
            bool wholeNumbers,
            Func<float, string> formatValue,
            Action<float> onValueChanged,
            float stepSize = 0f)
        {
            var rootRt = CreateRect("SliderRow", parent);
            AddVerticalLayout(rootRt.gameObject, 2f, new RectOffset(0, 0, 1, 2), TextAnchor.UpperLeft, true, false);
            FixHeight(rootRt.gameObject, 36f);

            var topRow = CreateRect("Header", rootRt);
            AddHorizontalLayout(topRow.gameObject, 4f, null, TextAnchor.MiddleLeft, false, false);
            FixHeight(topRow.gameObject, 16f);

            var titleLbl = CreateLabel(topRow, title, 11.5f, UiTheme.TextSecondary, false, TextAlignmentOptions.MidlineLeft, false, "Title");
            SetLayout(titleLbl.gameObject, flexibleWidth: 1f, minHeight: 16f, preferredHeight: 16f, flexibleHeight: 0f);

            string initText = formatValue != null ? formatValue(initialValue) : initialValue.ToString("0.##");
            var valLbl = CreateLabel(topRow, initText, 11.5f, UiTheme.Gold, true, TextAlignmentOptions.MidlineRight, false, "Value");
            SetLayout(valLbl.gameObject, minWidth: 86f, preferredWidth: 112f, flexibleWidth: 0f, minHeight: 16f, preferredHeight: 16f, flexibleHeight: 0f);

            var trackRow = CreateRect("TrackRow", rootRt);
            AddHorizontalLayout(trackRow.gameObject, 4f, null, TextAnchor.MiddleCenter, false, false);
            FixHeight(trackRow.gameObject, 16f);

            float nudgeStep = stepSize > 0f
                ? stepSize
                : (wholeNumbers ? 1f : Mathf.Max(0.01f, (maxValue - minValue) * 0.02f));

            Slider slider = null;

            var minusBtn = CreateButton(
                trackRow,
                "−",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () =>
                {
                    if (slider == null) return;
                    slider.value = Mathf.Clamp(slider.value - nudgeStep, slider.minValue, slider.maxValue);
                },
                true,
                TextAlignmentOptions.Center,
                "MinusBtn");
            FixSize(minusBtn.GameObject, 18f, 15f);

            var sliderRt = CreateRect("Slider", trackRow);
            SetLayout(sliderRt.gameObject, flexibleWidth: 1f, minHeight: 16f, preferredHeight: 16f, flexibleHeight: 0f);

            var bgRt = CreateRect("Background", sliderRt);
            bgRt.anchorMin = new Vector2(0f, 0.25f);
            bgRt.anchorMax = new Vector2(1f, 0.75f);
            bgRt.offsetMin = new Vector2(2f, 0f);
            bgRt.offsetMax = new Vector2(-2f, 0f);
            AddBackground(bgRt.gameObject, UiTheme.InputBg, true);
            AddBorder(bgRt.gameObject, UiTheme.BorderSubtle, 1f);

            var fillArea = CreateRect("Fill Area", sliderRt);
            fillArea.anchorMin = new Vector2(0f, 0.25f);
            fillArea.anchorMax = new Vector2(1f, 0.75f);
            fillArea.offsetMin = new Vector2(3f, 1f);
            fillArea.offsetMax = new Vector2(-3f, -1f);

            var fillRt = CreateRect("Fill", fillArea);
            Stretch(fillRt);
            AddBackground(fillRt.gameObject, new Color(0.78f, 0.60f, 0.26f, 0.88f), false);

            var handleSlideArea = CreateRect("Handle Slide Area", sliderRt);
            handleSlideArea.anchorMin = new Vector2(0f, 0.12f);
            handleSlideArea.anchorMax = new Vector2(1f, 0.88f);
            handleSlideArea.offsetMin = new Vector2(6f, 0f);
            handleSlideArea.offsetMax = new Vector2(-6f, 0f);

            // Note: Unity Slider sets handleRect.anchorMin.y = 0 and anchorMax.y = 1 automatically,
            // so sizeDelta.y MUST be 0f so the thumb stays strictly within handleSlideArea height!
            var handleRt = CreateRect("Handle", handleSlideArea);
            handleRt.sizeDelta = new Vector2(10f, 0f);
            var handleImg = AddBackground(handleRt.gameObject, UiTheme.Gold, true);
            AddBorder(handleRt.gameObject, new Color(0.10f, 0.12f, 0.16f, 1f), 1f);

            slider = sliderRt.gameObject.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.wholeNumbers = wholeNumbers;
            slider.minValue = minValue;
            slider.maxValue = maxValue;
            slider.SetValueWithoutNotify(initialValue);

            var nav = slider.navigation;
            nav.mode = Navigation.Mode.None;
            slider.navigation = nav;

            var plusBtn = CreateButton(
                trackRow,
                "+",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () =>
                {
                    if (slider == null) return;
                    slider.value = Mathf.Clamp(slider.value + nudgeStep, slider.minValue, slider.maxValue);
                },
                true,
                TextAlignmentOptions.Center,
                "PlusBtn");
            FixSize(plusBtn.GameObject, 18f, 15f);

            slider.onValueChanged.AddListener(v =>
            {
                if (formatValue != null)
                    valLbl.text = formatValue(v);
                onValueChanged?.Invoke(v);
            });

            return new LabeledSliderControl
            {
                Root = rootRt.gameObject,
                TitleLabel = titleLbl,
                ValueLabel = valLbl,
                Slider = slider
            };
        }

        public static TMP_InputField CreateInputField(
            Transform parent,
            string placeholderText,
            float fontSize,
            bool multiLine = false,
            int characterLimit = 0,
            string name = "InputField")
        {
            var rt = CreateRect(name, parent);
            AddBackground(rt.gameObject, UiTheme.InputBg, true);
            AddBorder(rt.gameObject, UiTheme.BorderSubtle, 1f);

            var viewport = CreateRect("Text Area", rt);
            Stretch(viewport, 6f, 2f, 6f, 2f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var ph = CreateLabel(
                viewport,
                placeholderText,
                fontSize,
                UiTheme.TextMuted,
                false,
                multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft,
                multiLine,
                "Placeholder");
            Stretch(ph.rectTransform);
            ph.fontStyle = FontStyles.Italic;

            var txt = CreateLabel(
                viewport,
                string.Empty,
                fontSize,
                UiTheme.TextPrimary,
                false,
                multiLine ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.MidlineLeft,
                multiLine,
                "Text");
            Stretch(txt.rectTransform);

            var input = rt.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = viewport;
            input.textComponent = txt;
            input.placeholder = ph;
            input.fontAsset = UiTheme.RegularFont;
            input.pointSize = fontSize;
            input.lineType = multiLine ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
            input.characterLimit = characterLimit;
            input.caretColor = UiTheme.Gold;
            input.customCaretColor = true;
            input.caretWidth = 2;
            input.selectionColor = new Color(0.85f, 0.65f, 0.28f, 0.32f);
            input.scrollSensitivity = 20f;

            return input;
        }

        public static ScrollRect CreateVerticalScrollView(Transform parent, out RectTransform contentRect, string name = "ScrollView")
        {
            var rootRt = CreateRect(name, parent);
            var scrollRect = rootRt.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 32f;
            scrollRect.inertia = true;
            scrollRect.decelerationRate = 0.135f;

            var viewportRt = CreateRect("Viewport", rootRt);
            Stretch(viewportRt, 0f, 0f, 8f, 0f);
            AddBackground(viewportRt.gameObject, new Color(0f, 0f, 0f, 0.01f), true);
            viewportRt.gameObject.AddComponent<RectMask2D>();

            contentRect = CreateRect("Content", viewportRt);
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = new Vector2(0f, 0f);

            AddVerticalLayout(contentRect.gameObject, 5f, new RectOffset(4, 4, 4, 8), TextAnchor.UpperLeft, true, false);
            var csf = contentRect.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sbRt = CreateRect("Scrollbar", rootRt);
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.sizeDelta = new Vector2(6f, 0f);
            sbRt.anchoredPosition = new Vector2(-1f, 0f);
            AddBackground(sbRt.gameObject, new Color(0.08f, 0.09f, 0.12f, 0.7f), true);

            var slidingArea = CreateRect("Sliding Area", sbRt);
            Stretch(slidingArea, 1f, 2f, 1f, 2f);

            var handleRt = CreateRect("Handle", slidingArea);
            Stretch(handleRt);
            var handleImg = AddBackground(handleRt.gameObject, new Color(0.35f, 0.40f, 0.52f, 0.9f), true);

            var scrollbar = sbRt.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;

            scrollRect.viewport = viewportRt;
            scrollRect.content = contentRect;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scrollRect.verticalScrollbarSpacing = 2f;

            return scrollRect;
        }

        public static GameObject CreateDivider(Transform parent, float height = 1f)
        {
            var rt = CreateRect("Divider", parent);
            AddBackground(rt.gameObject, UiTheme.BorderSubtle, false);
            FixHeight(rt.gameObject, height);
            return rt.gameObject;
        }

        public static RectTransform CreateCard(Transform parent, Color? bgColor = null, float spacing = 4f, RectOffset padding = null, string name = "Card")
        {
            var rt = CreateRect(name, parent);
            AddBackground(rt.gameObject, bgColor ?? UiTheme.CardBg, false);
            AddBorder(rt.gameObject, UiTheme.BorderSubtle, 1f);
            AddVerticalLayout(rt.gameObject, spacing, padding ?? new RectOffset(8, 8, 6, 6), TextAnchor.UpperLeft, true, false);
            return rt;
        }
    }
}
