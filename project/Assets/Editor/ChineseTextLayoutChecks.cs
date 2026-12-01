using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class ChineseTextLayoutChecks
{
    private static void CheckUiTranslations()
    {
        const string key = "Rewired.Language";
        bool hadPreference = PlayerPrefs.HasKey(key);
        string previous = PlayerPrefs.GetString(key);

        try
        {
            PlayerPrefs.SetString(key, "zh-Hans");

            if (ChineseLocalization.Text("talk to Sebastian") != "交谈：Sebastian" ||
                ChineseLocalization.Text("open locker") != "打开：储物柜" ||
                ChineseLocalization.Text("Native (2560 x 1440)") != "原生 (2560 x 1440)" ||
                ChineseLocalization.Text("cigarette (used)") != "香烟（已用过）" ||
                ChineseLocalization.Text("HomeApartment_DoorToCorridor") != "HomeApartment_DoorToCorridor" ||
                ChineseLocalization.Text("  Click on the ground to move around. ") != "  点击地面即可移动。 ")
                throw new Exception("Chinese UI templates changed an identifier or left a known label untranslated.");

            CheckDynamicUiTranslations();
            PlayerPrefs.SetString(key, "eng");

            if (ChineseLocalization.Text("open locker") != "open locker")
                throw new Exception("English UI did not retain the original text.");
        }
        finally
        {
            if (hadPreference) PlayerPrefs.SetString(key, previous);
            else PlayerPrefs.DeleteKey(key);
        }
    }

    private static void CheckDynamicUiTranslations()
    {
        var cases = new (string source, string expected)[]
        {
            ("inspect trash can", "检查：垃圾桶"),
            ("inspect fuse box", "检查：配电箱"),
            ("inspect send pipe", "检查：传送管道"),
            ("water", "水"), ("booze", "酒"), ("cola", "可乐"),
            ("grog", "格罗格酒"), ("Wellspring soda", "Wellspring 汽水"),
            ("water (100%)", "水 (100%)"),
            ("water (12.5%)", "水 (12.5%)"),
            ("water (12,5%)", "水 (12,5%)"),
            ("water (1E-05%)", "水 (1E-05%)"),
            ("beer (100%)", "啤酒 (100%)"),
            ("booze (empty)", "酒（空）"),
            ("snus (empty)", "口含烟（空）"),
            ("cigarette (used)", "香烟（已用过）"),
            ("drink", "喝"), ("drink (100%)", "饮料 (100%)"),
            ("drink drink (12.5%)", "喝：饮料 (12.5%)"),
            ("pick up beer (100%)", "拿起：啤酒 (100%)"),
            ("push button mystical Cube", "按下按钮：神秘方块"),
            ("press button teleporting device", "按下按钮：传送装置"),
            ("push button", "按下按钮"), ("push button button", "按下按钮：按钮"),
            ("push robot", "按下：机器人"), ("answer telephone", "接听：电话"),
            ("eat baguette", "吃：法棍面包"), ("eat drug", "吃：药物"),
            ("kick lamp", "踢路灯"), ("reset extractor", "重置：提取器"),
            ("smoke cigarette", "抽：香烟"), ("take one snus", "取一个：口含烟"),
            ("check balance credit card", "查询余额：银行卡"), ("look at [m] map", "查看 [m]：地图"),
            ("put water (100%) into locker", "放入储物柜：水 (100%)"),
            ("put beer (empty) into pipe", "放入传送管道：啤酒（空）"),
            ("throw booze (12,5%) into trash can", "扔进垃圾桶：酒 (12,5%)"),
            ("Extract from computer", "提取程序：电脑"),
            ("use screwdriver on computer", "对电脑使用螺丝刀"),
            ("use Water on HomeApartment_DoorToCorridor", "对HomeApartment_DoorToCorridor使用Water"),
            ("water (100%) / inspect trash can", "水 (100%) / inspect trash can"),
            ("beer (empty) / water / booze (used)", "啤酒（空） / water / booze (used)"),
            ("drink (100%) / Print(1)\n / water", "饮料 (100%) / Print(1)\n / water"),
            ("CustomLiquid (12.5%)", "CustomLiquid (12.5%)"),
            ("pick up CustomLiquid (empty)", "拿起：CustomLiquid（空）"),
            ("water (not-a-number%)", "water (not-a-number%)"),
            ("Water", "Water"), ("FolkBeer", "FolkBeer"), ("AlcoholicDrink", "AlcoholicDrink"),
            ("Bun", "Bun"), ("inspect Bun", "检查：Bun"), ("BlankSlate", "BlankSlate"),
            ("HomeApartment_GlassOfWater_GlassOfBooze_1", "HomeApartment_GlassOfWater_GlassOfBooze_1"),
            ("Sebastian", "Sebastian"), ("Ministry", "Ministry"),
            ("Print(\"water\")", "Print(\"water\")"), ("hack [h]", "修改程序 [h]"), ("give", "递给")
        };
        foreach (var item in cases)
        {
            string translated = ChineseLocalization.Text(item.source);
            if (translated != item.expected)
                throw new Exception($"Dynamic UI mismatch: {item.source} => {translated}, expected {item.expected}");
            if (ChineseLocalization.Text(translated) != translated)
                throw new Exception("Dynamic UI translation is not idempotent: " + item.source);
        }
        PlayerPrefs.SetString("Rewired.Language", "eng");
        foreach (var item in cases)
            if (ChineseLocalization.Text(item.source) != item.source)
                throw new Exception("English dynamic UI changed: " + item.source);
        PlayerPrefs.SetString("Rewired.Language", "zh-Hans");
        foreach (var item in cases)
            if (ChineseLocalization.Text(item.source) != item.expected)
                throw new Exception("Chinese dynamic UI failed after switching language: " + item.source);
        Debug.Log("DYNAMIC UI PASS: " + cases.Length + " cases; quantities, actions, labels, identifiers and Chinese-English-Chinese switching");
    }

    private static void CheckSettingsLabels(Font font)
    {
        const string preference = "Rewired.Language";
        bool hadPreference = PlayerPrefs.HasKey(preference);
        string previous = PlayerPrefs.GetString(preference);
        var host = new GameObject("Settings label proof");
        var layout = host.AddComponent<ChineseTextLayout>();
        typeof(ChineseTextLayout).GetField("chineseFont", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(layout, font);
        var refresh = typeof(ChineseTextLayout).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
        var originals = new System.Collections.Generic.Dictionary<Text, (Font font, VerticalWrapMode overflow)>();
        var targets = new System.Collections.Generic.List<Text>();

        try
        {
            var menu = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/PauseMenuGuiController.prefab"), host.transform);
            var resolution = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/ResolutionButton.prefab"), host.transform);
            foreach (Transform child in host.GetComponentsInChildren<Transform>(true)) child.gameObject.SetActive(true);
            PlayerPrefs.SetString(preference, "zh-Hans");
            foreach (Text label in host.GetComponentsInChildren<Text>())
            {
                originals.Add(label, (label.font, label.verticalOverflow));
                if (label.text == "Good\n" || label.text == "Great" || label.text == "Best" ||
                    label.text == "Master Volume" || label.text == "Text Speed" || label.text == "64 x 32")
                    targets.Add(label);
                label.text = ChineseLocalization.Text(label.text);
            }
            refresh.Invoke(layout, null);
            if (targets.Count != 7) throw new Exception("Settings label fixtures changed: " + targets.Count);
            foreach (Text label in targets)
            {
                TextGenerationSettings settings = label.GetGenerationSettings(label.rectTransform.rect.size);
                label.cachedTextGenerator.Populate(label.text, settings);
                Debug.Log($"SETTINGS GLYPHS {label.text}: height={label.rectTransform.rect.height}, preferred={label.preferredHeight}, vertices={label.cachedTextGenerator.vertexCount}");
                if (label.cachedTextGenerator.vertexCount <= 4)
                    throw new Exception("Settings label disappeared with the Chinese font: " + label.text);
            }
            PlayerPrefs.SetString(preference, "eng");
            foreach (Text label in originals.Keys) label.text = "English label";
            refresh.Invoke(layout, null);
            foreach (var item in originals)
                if (item.Key.font != item.Value.font || item.Key.verticalOverflow != item.Value.overflow)
                    throw new Exception("English font or clipping mode was not restored.");
            Debug.Log("CHINESE SETTINGS PASS: resolution, quality, volume and text speed labels emit glyphs; English settings restored");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (hadPreference) PlayerPrefs.SetString(preference, previous);
            else PlayerPrefs.DeleteKey(preference);
        }
    }

    private static void CheckFontCoverage(Font font)
    {
        var importer = (TrueTypeFontImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font));
        Font fallback = AssetDatabase.LoadAssetAtPath<Font>("Assets/Font/Laconic_Regular.otf");
        if (!importer.includeFontData || !System.Linq.Enumerable.Contains(importer.fontReferences, fallback) ||
            !System.Linq.Enumerable.Contains(importer.fontNames, "Laconic"))
            throw new Exception("Pixel font and explicit symbol fallback must be embedded.");
        string root = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../.."));
        var characters = new System.Collections.Generic.HashSet<char>();
        var pair = new System.Text.RegularExpressions.Regex("^\"(.*)\" => \"(.*)\"$");
        foreach (string file in System.IO.Directory.GetFiles(System.IO.Path.Combine(root, "InitData/Translations/ChineseSimplified"), "*.mtf"))
            foreach (string line in System.IO.File.ReadLines(file))
            {
                var match = pair.Match(line);
                if (match.Success) foreach (char character in match.Groups[2].Value) characters.Add(character);
            }
        foreach (var match in System.Text.RegularExpressions.Regex.Matches(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.dataPath, "Opening/ChineseLocalization.cs")), "\"([^\"\n]*)\""))
            foreach (char character in ((System.Text.RegularExpressions.Match)match).Groups[1].Value) characters.Add(character);
        foreach (char character in characters)
            if (!char.IsWhiteSpace(character) && !font.HasCharacter(character) && !fallback.HasCharacter(character))
                throw new Exception("Missing bundled glyph: " + character + " U+" + ((int)character).ToString("X4"));
        var generator = new TextGenerator();
        var settings = new TextGenerationSettings { font = font, fontSize = 24, color = Color.white,
            generationExtents = new Vector2(400, 100), horizontalOverflow = HorizontalWrapMode.Overflow,
            verticalOverflow = VerticalWrapMode.Overflow, scaleFactor = 1 };
        font.RequestCharactersInTexture("%78€&H", 24);
        if (!generator.Populate("%78€&H", settings) || generator.vertexCount != 24)
            throw new Exception("Symbol fallback did not render the original dialogue fragment.");
        Debug.Log("PIXEL FONT COVERAGE PASS: " + characters.Count + " characters; embedded euro fallback renders");
    }

    private static void CheckPendingBubbles(Font font)
    {
        const string preference = "Rewired.Language";
        bool hadPreference = PlayerPrefs.HasKey(preference);
        string previous = PlayerPrefs.GetString(preference);
        var host = new GameObject("Pending bubble proof", typeof(RectTransform));
        host.GetComponent<RectTransform>().sizeDelta = new Vector2(1280, 720);
        var layout = host.AddComponent<ChineseTextLayout>();
        typeof(ChineseTextLayout).GetField("chineseFont", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(layout, font);
        var refresh = typeof(ChineseTextLayout).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/Bubble.prefab");
        try
        {
            foreach (string language in new[] { "zh-Hans", "eng" })
            foreach (int type in new[] { 0, 1 })
            {
                PlayerPrefs.SetString(preference, language);
                var instance = UnityEngine.Object.Instantiate(prefab, host.transform, false);
                var bubble = instance.GetComponent<Bubble>();
                var rect = instance.GetComponent<RectTransform>();
                var text = instance.transform.Find("Text").GetComponent<Text>();
                bubble.bubbleType = (BubbleType)type;
                text.text = language == "zh-Hans" ? "测试气泡初始化" : "Pending bubble";
                rect.localPosition = new Vector2(-9999, -9999);
                Vector2 pendingPosition = rect.anchoredPosition;
                Vector2 pendingSize = rect.sizeDelta;
                if (bubble.rectTransform != null) throw new Exception("Fixture must precede Bubble.Start.");
                refresh.Invoke(layout, null);
                if (rect.anchoredPosition != pendingPosition || rect.sizeDelta != pendingSize)
                    throw new Exception($"Pending {language} bubble type {type} was pulled onscreen before Start.");
                // Start caches the rect before the game's Update assigns its first visible position.
                typeof(Bubble).GetField("_rectTransform", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(bubble, rect);
                refresh.Invoke(layout, null);
                if (rect.anchoredPosition != pendingPosition || rect.sizeDelta != pendingSize)
                    throw new Exception($"Pending {language} bubble type {type} was pulled onscreen before positioning.");

                rect.anchoredPosition = Vector2.zero;
                refresh.Invoke(layout, null);
                if (language == "zh-Hans" && rect.sizeDelta == pendingSize)
                    throw new Exception("Initialized Chinese bubble was never measured.");
                UnityEngine.Object.DestroyImmediate(instance);
            }
            Debug.Log("BUBBLE INITIALIZATION PASS: speech and choices stay offscreen until first positioning; initialized layout resumes");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            if (hadPreference) PlayerPrefs.SetString(preference, previous);
            else PlayerPrefs.DeleteKey(preference);
        }
    }

    public static void Run()
    {
        CheckUiTranslations();

        Font font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Localization/FusionPixel12pxProportionalSC.otf");

        if (font == null || !font.HasCharacter('中') || !font.HasCharacter('，') || !font.HasCharacter('。'))
            throw new Exception("Bundled Chinese font or required glyphs are missing.");

        CheckFontCoverage(font);
        CheckSettingsLabels(font);
        CheckPendingBubbles(font);

        var parent = new GameObject("Chinese layout proof", typeof(RectTransform));
        var viewport = parent.GetComponent<RectTransform>();
        viewport.sizeDelta = new Vector2(1280, 720);
        var layout = parent.AddComponent<ChineseTextLayout>();
        GameObject instance = null;

        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameObject/Bubble.prefab");
            instance = UnityEngine.Object.Instantiate(prefab, parent.transform, false);
            var bubble = instance.GetComponent<Bubble>();
            var text = instance.transform.Find("Text").GetComponent<Text>();
            var rect = instance.GetComponent<RectTransform>();
            text.font = font;
            text.text = string.Concat(System.Linq.Enumerable.Repeat("这是一段用于验证中文气泡实际测量、自动换行和视口边界的长句。", 5));
            var measure = typeof(ChineseTextLayout).GetMethod("ResizeBubble", BindingFlags.Instance | BindingFlags.NonPublic);
            bubble.bubbleType = (BubbleType)0;
            measure.Invoke(layout, new object[] { bubble, text, 0 });

            if (rect.rect.width > text.fontSize * 26 + 1 || rect.rect.height <= 140)
                throw new Exception("Chinese speech bubble did not wrap and grow using font measurements.");

            if (text.preferredHeight > text.rectTransform.rect.height + 1)
                throw new Exception("Measured Chinese text exceeds its speech bubble content box.");

            var hitbox = (RectTransform)instance.transform.Find("Button");

            if (hitbox.rect.height < rect.rect.height)
                throw new Exception("Long Chinese speech has an undersized click target.");

            bubble.bubbleType = (BubbleType)1;
            measure.Invoke(layout, new object[] { bubble, text, 7 });

            if (rect.rect.width > viewport.rect.width / 8 - 23)
                throw new Exception("Choice bubble exceeds its assigned viewport column.");

            viewport.pivot = Vector2.zero;
            var choices = (System.Collections.Generic.List<Bubble>)typeof(ChineseTextLayout)
                .GetField("choices", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(layout);
            choices.Add(bubble);
            typeof(ChineseTextLayout).GetMethod("LayoutChoices", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(layout, null);
            Vector3 center = viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center));

            if (Mathf.Abs(center.x - viewport.rect.center.x) > 1)
                throw new Exception("Chinese choices shift horizontally when the canvas pivot is zero.");

            Debug.Log("CHINESE LAYOUT PASS: bundled glyphs, measured wrapping, automatic height and seven-choice width");
        }
        finally
        {
            if (instance != null) UnityEngine.Object.DestroyImmediate(instance);

            UnityEngine.Object.DestroyImmediate(parent);
        }
    }
}
