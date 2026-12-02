using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(10000)]
public sealed class ChineseTextLayout : MonoBehaviour
{
    private sealed class TextState
    {
        public Font font;
        public VerticalWrapMode overflow;
    }

    private sealed class MeshState
    {
        public Font font;
        public Material material;
    }

    private sealed class BubbleState
    {
        public Vector2 baseSize;
        public bool resized;
        public float buttonHeight;
    }

    private Font chineseFont;
    private int skinFrame = -1;
    private readonly Dictionary<Text, TextState> texts = new Dictionary<Text, TextState>();
    private readonly Dictionary<TextMesh, MeshState> meshes = new Dictionary<TextMesh, MeshState>();
    private readonly Dictionary<Bubble, BubbleState> bubbles = new Dictionary<Bubble, BubbleState>();
    private readonly Dictionary<GUISkin, Font> skins = new Dictionary<GUISkin, Font>();
    private readonly Dictionary<GUIStyle, Font> styles = new Dictionary<GUIStyle, Font>();
    private readonly List<Text> deadTexts = new List<Text>();
    private readonly List<TextMesh> deadMeshes = new List<TextMesh>();
    private readonly List<Bubble> deadBubbles = new List<Bubble>();
    private readonly List<Bubble> choices = new List<Bubble>();
    private readonly Vector3[] corners = new Vector3[4];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        var owner = new GameObject("Chinese Text Layout");
        DontDestroyOnLoad(owner);
        owner.AddComponent<ChineseTextLayout>();
    }

    private void Awake()
    {
        chineseFont = Resources.Load<Font>("Localization/FusionPixel12pxProportionalSC");

        if (chineseFont == null)
            throw new InvalidOperationException("The bundled Simplified Chinese font is missing.");

        Canvas.willRenderCanvases += Refresh;
    }

    private void OnDestroy() => Canvas.willRenderCanvases -= Refresh;

    private void LateUpdate() => Refresh();

    private void OnGUI() => RefreshSkins();

    public static bool ContainsChinese(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;

        foreach (char character in value)
        {
            if ((character >= '\u2e80' && character <= '\u9fff') ||
                (character >= '\uf900' && character <= '\ufaff') ||
                (character >= '\uff01' && character <= '\uff60')) return true;
        }

        return false;
    }

    private void Refresh()
    {
        bool chinese = ChineseLocalization.IsChinese;

        foreach (Text text in FindObjectsByType<Text>(FindObjectsSortMode.None))
        {
            if (!texts.TryGetValue(text, out TextState state))
            {
                state = new TextState { font = text.font, overflow = text.verticalOverflow };
                texts.Add(text, state);
            }

            bool useChinese = chinese || ContainsChinese(text.text);
            Font wanted = useChinese ? chineseFont : state.font;

            if (text.font != wanted) text.font = wanted;

            // CJK line metrics exceed some original bitmap-font label heights.
            if (text.GetComponentInParent<Bubble>() == null)
                text.verticalOverflow = useChinese ? VerticalWrapMode.Overflow : state.overflow;
        }

        foreach (TextMesh mesh in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
        {
            MeshRenderer renderer = mesh.GetComponent<MeshRenderer>();

            if (!meshes.TryGetValue(mesh, out MeshState state))
            {
                state = new MeshState { font = mesh.font, material = renderer.sharedMaterial };
                meshes.Add(mesh, state);
            }

            bool useChinese = chinese || ContainsChinese(mesh.text);
            Font wanted = useChinese ? chineseFont : state.font;

            if (mesh.font != wanted)
            {
                mesh.font = wanted;
                renderer.sharedMaterial = useChinese ? chineseFont.material : state.material;
            }
        }

        choices.Clear();

        foreach (Bubble bubble in FindObjectsByType<Bubble>(FindObjectsSortMode.None))
        {
            if ((int)bubble.bubbleType == 1 && HasOriginalPosition(bubble)) choices.Add(bubble);
        }

        choices.Sort((left, right) => Rect(left).anchoredPosition.x.CompareTo(Rect(right).anchoredPosition.x));

        foreach (Bubble bubble in FindObjectsByType<Bubble>(FindObjectsSortMode.None))
        {
            if (!HasOriginalPosition(bubble)) continue;

            Text text = bubble.transform.Find("Text").GetComponent<Text>();
            RectTransform rect = Rect(bubble);

            if (!bubbles.TryGetValue(bubble, out BubbleState state))
            {
                state = new BubbleState { baseSize = rect.sizeDelta - new Vector2(text.text.Length * 7, 0),
                    buttonHeight = ((RectTransform)bubble.transform.Find("Button")).rect.height };
                bubbles.Add(bubble, state);
            }

            if (chinese || ContainsChinese(text.text))
            {
                ResizeBubble(bubble, text, choices.Count);
                state.resized = true;
            }
            else if (state.resized)
            {
                rect.sizeDelta = state.baseSize + new Vector2(text.text.Length * 7, 0);
                RectTransform button = (RectTransform)bubble.transform.Find("Button");
                button.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, state.buttonHeight);
                text.verticalOverflow = texts[text].overflow;
                state.resized = false;
            }

            FirstPersonPreview.PlaceSpeechBubble(bubble);
        }

        LayoutChoices();
        RemoveDestroyedObjects();
    }

    private static bool HasOriginalPosition(Bubble bubble)
    {
        RectTransform rect = bubble.rectTransform;

        if (rect == null) return false;

        // BubbleCanvasController parks new bubbles offscreen until the first position update.
        Vector3 position = rect.localPosition;
        return position.x != -9999f || position.y != -9999f;
    }

    private static RectTransform Rect(Bubble bubble) => (RectTransform)bubble.transform;

    private void ResizeBubble(Bubble bubble, Text text, int choiceCount)
    {
        RectTransform rect = Rect(bubble);
        RectTransform parent = (RectTransform)rect.parent;
        RectTransform content = text.rectTransform;
        bool choice = (int)bubble.bubbleType == 1;
        float available = parent.rect.width - 32;

        if (choice) available = Mathf.Min(available, parent.rect.width / (choiceCount + 1) - 24);

        float maxWidth = Mathf.Max(80, Mathf.Min(available, text.fontSize * 26));
        float stretchX = content.anchorMax.x - content.anchorMin.x;
        float stretchY = content.anchorMax.y - content.anchorMin.y;
        TextGenerationSettings settings = text.GetGenerationSettings(Vector2.zero);
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        float preferred = text.cachedTextGeneratorForLayout.GetPreferredWidth(text.text, settings) / text.pixelsPerUnit;
        float width = Mathf.Clamp((preferred - content.sizeDelta.x) / stretchX, Mathf.Min(140, maxWidth), maxWidth);
        float textWidth = Mathf.Max(1, width * stretchX + content.sizeDelta.x);
        settings = text.GetGenerationSettings(new Vector2(textWidth, 0));
        settings.horizontalOverflow = HorizontalWrapMode.Wrap;
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        float preferredHeight = text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / text.pixelsPerUnit;
        float height = Mathf.Max(140, (preferredHeight - content.sizeDelta.y) / stretchY);
        rect.sizeDelta = new Vector2(width, height);
        ((RectTransform)bubble.transform.Find("Button")).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        text.verticalOverflow = VerticalWrapMode.Truncate;

        if (!choice) ClampToParent(rect, parent);
    }

    private void LayoutChoices()
    {
        if (choices.Count == 0) return;

        float tallest = 0;
        bool chinese = ChineseLocalization.IsChinese;

        foreach (Bubble bubble in choices)
        {
            if (chinese || ContainsChinese(bubble.transform.Find("Text").GetComponent<Text>().text))
                tallest = Mathf.Max(tallest, Rect(bubble).rect.height);
        }

        if (tallest == 0) return;

        for (int index = 0; index < choices.Count; index++)
        {
            RectTransform rect = Rect(choices[index]);
            RectTransform parent = (RectTransform)rect.parent;
            float x = parent.rect.xMin + parent.rect.width * (index + 1) / (choices.Count + 1);
            float y = parent.rect.yMin + tallest * .5f + 24;
            float anchorX = Mathf.Lerp(parent.rect.xMin, parent.rect.xMax, rect.anchorMin.x);
            float anchorY = Mathf.Lerp(parent.rect.yMin, parent.rect.yMax, rect.anchorMin.y);
            rect.anchoredPosition = new Vector2(x - anchorX, y - anchorY);
            ClampToParent(rect, parent);
        }
    }

    private void ClampToParent(RectTransform rect, RectTransform parent)
    {
        rect.GetWorldCorners(corners);
        Vector3 min = parent.InverseTransformPoint(corners[0]);
        Vector3 max = parent.InverseTransformPoint(corners[2]);
        Vector2 delta = Vector2.zero;
        Rect viewport = parent.rect;

        if (min.x < viewport.xMin + 16) delta.x = viewport.xMin + 16 - min.x;
        else if (max.x > viewport.xMax - 16) delta.x = viewport.xMax - 16 - max.x;

        if (min.y < viewport.yMin + 16) delta.y = viewport.yMin + 16 - min.y;
        else if (max.y > viewport.yMax - 16) delta.y = viewport.yMax - 16 - max.y;

        rect.anchoredPosition += delta;
    }

    private void RefreshSkins()
    {
        if (skinFrame == Time.frameCount) return;

        skinFrame = Time.frameCount;
        bool chinese = ChineseLocalization.IsChinese;

        foreach (GUISkin skin in Resources.FindObjectsOfTypeAll<GUISkin>())
        {
            if (!skins.ContainsKey(skin)) skins.Add(skin, skin.font);

            skin.font = chinese ? chineseFont : skins[skin];
            GUIStyle[] builtins = { skin.box, skin.label, skin.textField, skin.textArea, skin.button,
                skin.toggle, skin.window, skin.horizontalSlider, skin.horizontalSliderThumb,
                skin.verticalSlider, skin.verticalSliderThumb, skin.horizontalScrollbar,
                skin.horizontalScrollbarThumb, skin.horizontalScrollbarLeftButton,
                skin.horizontalScrollbarRightButton, skin.verticalScrollbar,
                skin.verticalScrollbarThumb, skin.verticalScrollbarUpButton,
                skin.verticalScrollbarDownButton, skin.scrollView };

            foreach (GUIStyle style in builtins) RefreshStyle(style, chinese);
            foreach (GUIStyle style in skin.customStyles) RefreshStyle(style, chinese);
        }
    }

    private void RefreshStyle(GUIStyle style, bool chinese)
    {
        if (!styles.ContainsKey(style)) styles.Add(style, style.font);

        style.font = chinese ? chineseFont : styles[style];
    }

    private void RemoveDestroyedObjects()
    {
        deadTexts.Clear();
        deadMeshes.Clear();
        deadBubbles.Clear();

        foreach (Text text in texts.Keys) if (text == null) deadTexts.Add(text);
        foreach (TextMesh mesh in meshes.Keys) if (mesh == null) deadMeshes.Add(mesh);
        foreach (Bubble bubble in bubbles.Keys) if (bubble == null) deadBubbles.Add(bubble);
        foreach (Text text in deadTexts) texts.Remove(text);
        foreach (TextMesh mesh in deadMeshes) meshes.Remove(mesh);
        foreach (Bubble bubble in deadBubbles) bubbles.Remove(bubble);
    }
}
