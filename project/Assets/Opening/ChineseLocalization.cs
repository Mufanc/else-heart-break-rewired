using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

public sealed class ChineseLocalization : MonoBehaviour
{
    private const string Preference = "Rewired.Language";
    private readonly Dictionary<UnityEngine.Object, string> originals = new Dictionary<UnityEngine.Object, string>();
    private readonly Dictionary<UnityEngine.Object, string> rendered = new Dictionary<UnityEngine.Object, string>();
    private readonly HashSet<Button> languageButtons = new HashSet<Button>();
    private string previousLanguage;
    private readonly List<UnityEngine.Object> destroyedLabels = new List<UnityEngine.Object>();

    private static string currentLanguage;

    // Display hooks also run inside prefab constructors; world access belongs in LateUpdate.
    public static bool IsChinese =>
        (currentLanguage ?? PlayerPrefs.GetString(Preference, "eng")) == "zh-Hans";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        RewiredLocalization.Handler = Text;
        var host = new GameObject("ChineseLocalization");
        DontDestroyOnLoad(host);
        host.AddComponent<ChineseLocalization>();
    }

    public static string Text(string source)
    {
        if (!IsChinese || string.IsNullOrEmpty(source)) return source;

        if (Words.TryGetValue(source, out string translated)) return translated;

        string trimmed = source.Trim();

        if (Words.TryGetValue(trimmed, out translated))
        {
            int start = source.IndexOf(trimmed, StringComparison.Ordinal);

            return source.Substring(0, start) + translated + source.Substring(start + trimmed.Length);
        }

        if (source.StartsWith("\n- Design, Writing & Programming -\n", StringComparison.Ordinal))
        {
            foreach (var credit in Credits) source = source.Replace(credit.Key, credit.Value);

            return source;
        }

        // Action-menu labels append player-authored text after this separator.
        int label = source.IndexOf(" / ", StringComparison.Ordinal);

        if (label >= 0) return ItemName(source.Substring(0, label)) + source.Substring(label);

        if (source.StartsWith("put ", StringComparison.Ordinal) && source.EndsWith(" into locker", StringComparison.Ordinal))
            return "放入储物柜：" + ItemName(source.Substring(4, source.Length - 4 - " into locker".Length));

        if (source.StartsWith("put ", StringComparison.Ordinal) && source.EndsWith(" into pipe", StringComparison.Ordinal))
            return "放入传送管道：" + ItemName(source.Substring(4, source.Length - 4 - " into pipe".Length));

        if (source.StartsWith("throw ", StringComparison.Ordinal) && source.EndsWith(" into trash can", StringComparison.Ordinal))
            return "扔进垃圾桶：" + ItemName(source.Substring(6, source.Length - 6 - " into trash can".Length));

        if (source.StartsWith("use ", StringComparison.Ordinal))
        {
            int target = source.IndexOf(" on ", 4, StringComparison.Ordinal);

            if (target > 4)
                return "对" + ItemName(source.Substring(target + 4)) + "使用" + ItemName(source.Substring(4, target - 4));
        }

        if (source.EndsWith(" (empty)", StringComparison.Ordinal))
            return ItemName(source.Substring(0, source.Length - 8)) + "（空）";

        if (source.EndsWith(" (used)", StringComparison.Ordinal))
            return Text(source.Substring(0, source.Length - 7)) + "（已用过）";

        Match amount = Regex.Match(source, @" \([+]?[0-9]+(?:[.,][0-9]+)?(?:[Ee][+-]?[0-9]+)?%\)$");

        if (amount.Success) return ItemName(source.Substring(0, amount.Index)) + amount.Value;

        foreach (var prefix in Prefixes)
            if (source.StartsWith(prefix.Key, StringComparison.Ordinal))
                return prefix.Value + ItemName(source.Substring(prefix.Key.Length));

        return source;
    }

    // The same original word names an action and a liquid type.
    private static string ItemName(string source) => source == "drink" ? "饮料" : Text(source);

    private static void Persist(string language)
    {
        currentLanguage = language;
        PlayerPrefs.SetString(Preference, language);
        PlayerPrefs.Save();
    }

    private void LateUpdate()
    {
        RemoveDestroyedLabels();
        currentLanguage = WorldOwner.instance != null && WorldOwner.instance.worldIsLoaded
            ? WorldOwner.instance.world.settings.translationLanguage
            : PlayerPrefs.GetString(Preference, "eng");
        string language = currentLanguage;

        if (previousLanguage != language)
        {
            previousLanguage = language;
            RewiredLocalization.Generation++;
            RefreshDialogue();
        }

        foreach (Text label in Resources.FindObjectsOfTypeAll<Text>())
        {
            if (!label.gameObject.scene.IsValid()) continue;

            string current = label.text;

            if (!rendered.TryGetValue(label, out string last) || current != last)
            {
                originals[label] = current;
            }

            string value = Text(originals[label]);

            if (label.text != value) label.text = value;

            rendered[label] = value;
            Button button = label.GetComponentInParent<Button>();

            if (button != null && (originals[label] == "English" || originals[label] == "Swedish") && languageButtons.Add(button))
            {
                string code = originals[label] == "English" ? "eng" : "swe";
                button.onClick.AddListener(() => Persist(code));

                if (code == "eng") AddChineseButton(button);
            }
        }

        foreach (TextMesh label in Resources.FindObjectsOfTypeAll<TextMesh>())
        {
            if (!label.gameObject.scene.IsValid()) continue;

            if (!rendered.TryGetValue(label, out string last) || label.text != last)
                originals[label] = label.text;

            string value = Text(originals[label]);

            if (label.text != value) label.text = value;

            rendered[label] = value;
        }
    }

    private void RemoveDestroyedLabels()
    {
        destroyedLabels.Clear();

        foreach (UnityEngine.Object label in originals.Keys)
            if (label == null) destroyedLabels.Add(label);

        foreach (UnityEngine.Object label in destroyedLabels)
        {
            originals.Remove(label);
            rendered.Remove(label);
        }

        languageButtons.RemoveWhere(button => button == null);
    }

    private void AddChineseButton(Button english)
    {
        MainMenu menu = null;
        string action = null;

        for (int i = 0; i < english.onClick.GetPersistentEventCount(); i++)
        {
            string method = english.onClick.GetPersistentMethodName(i);

            if ((method == "NewGame" || method == "SetLanguage") && english.onClick.GetPersistentTarget(i) is MainMenu target)
            {
                menu = target;
                action = method;
                break;
            }
        }

        if (menu == null) return;

        Button chinese = Instantiate(english, english.transform.parent);
        chinese.gameObject.name = "SimplifiedChinese_Button";
        chinese.GetComponentInChildren<Text>(true).text = "简体中文";
        var rect = (RectTransform)chinese.transform;
        rect.anchoredPosition += new Vector2(0, -(rect.rect.height + 4) * 2);
        foreach (Text label in english.transform.parent.GetComponentsInChildren<Text>(true))
        {
            if (label.text.StartsWith("Can also be changed", StringComparison.Ordinal))
                label.rectTransform.anchoredPosition += new Vector2(0, -(rect.rect.height + 4));
        }

        chinese.onClick = new Button.ButtonClickedEvent();
        MainMenu targetMenu = menu;
        bool newGame = action == "NewGame";
        chinese.onClick.AddListener(() =>
        {
            Persist("zh-Hans");

            if (newGame) targetMenu.NewGame("zh-Hans");
            else targetMenu.SetLanguage("zh-Hans");
        });
        languageButtons.Add(chinese);
    }

    private static void RefreshDialogue()
    {
        // Original shells cache the last displayed line; invalidate only the display cache.
        foreach (Shell shell in FindObjectsByType<Shell>(FindObjectsSortMode.None))
        {
            var method = typeof(Shell).GetMethod("OnDialogueLineChange", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);

            if (shell.ting != null && !string.IsNullOrEmpty(shell.ting.dialogueLine))
                method.Invoke(shell, new object[] { shell.ting.dialogueLine, shell.ting.dialogueLine });
        }
    }

    private static readonly Dictionary<string, string> Credits = new Dictionary<string, string>
    {
        {"- Design, Writing & Programming -", "- 设计、编剧与程序 -"},
        {"- Art, Animation and Music -", "- 美术、动画与音乐 -"},
        {"- Character Modelling & Additional Art -", "- 角色建模与美术协作 -"},
        {"- Sound Design & Additional Music -", "- 音效设计与音乐协作 -"},
        {"- Additional Programming -", "- 程序协作 -"},
        {"- Additional Animation -", "- 动画协作 -"},
        {"- Foley sound assistant -", "- 拟音助理 -"}, {"- Music -", "- 音乐 -"},
        {"(trumpet)", "（小号）"},
        {"Soundtrack courtesy of Swedish Columbia", "原声音乐由 Swedish Columbia 提供"},
        {"- Translation -", "- 翻译 -"}, {"- Proofreading -", "- 校对 -"},
        {"- Playtester Extraordinaire -", "- 特别测试员 -"},
        {"- Additional Play Testing -", "- 测试协作 -"}, {"- Special Thanks -", "- 特别鸣谢 -"},
        {"Göteborg and all the great people here", "Göteborg 以及这里所有可爱的人们"},
        {"All our families and friends", "我们所有的家人和朋友"},
        {"THANKS FOR PLAYING!!!", "感谢游玩！！！"},
        {"Else Heart.Break() was funded by Nordic Game Program", "Else Heart.Break() 由 Nordic Game Program 资助"},
        {"Fin.", "终。"}
    };

    private static readonly KeyValuePair<string, string>[] Prefixes =
    {
        new KeyValuePair<string, string>("Extract from ", "提取程序："),
        new KeyValuePair<string, string>("Native ", "原生 "),
        new KeyValuePair<string, string>("can't talk to sleeping ", "无法与睡眠中的对象交谈："),
        new KeyValuePair<string, string>("turn off water in ", "关闭水龙头："),
        new KeyValuePair<string, string>("turn on water in ", "打开水龙头："),
        new KeyValuePair<string, string>("try to walk through ", "尝试穿过："),
        new KeyValuePair<string, string>("pick up coke from ", "取出汽水："),
        new KeyValuePair<string, string>("press button on ", "按下按钮："),
        new KeyValuePair<string, string>("walk over to ", "走向："),
        new KeyValuePair<string, string>("turn wheel ", "转动旋钮："),
        new KeyValuePair<string, string>("look inside ", "查看里面："),
        new KeyValuePair<string, string>("sleep in ", "躺到："),
        new KeyValuePair<string, string>("enter ", "进入："),
        new KeyValuePair<string, string>("open ", "打开："),
        new KeyValuePair<string, string>("turn on ", "打开："),
        new KeyValuePair<string, string>("turn off ", "关闭："),
        new KeyValuePair<string, string>("admire ", "欣赏："),
        new KeyValuePair<string, string>("You stole: ", "你偷走了："),
        new KeyValuePair<string, string>("hack ", "修改程序："),
        new KeyValuePair<string, string>("talk to ", "交谈："),
        new KeyValuePair<string, string>("can't talk to ", "无法交谈："),
        new KeyValuePair<string, string>("pick up ", "拿起："),
        new KeyValuePair<string, string>("inspect ", "检查："),
        new KeyValuePair<string, string>("drink ", "喝："),
        new KeyValuePair<string, string>("eat ", "吃："),
        new KeyValuePair<string, string>("kick ", "踢："),
        new KeyValuePair<string, string>("reset ", "重置："),
        new KeyValuePair<string, string>("smoke ", "抽："),
        new KeyValuePair<string, string>("take one ", "取一个："),
        new KeyValuePair<string, string>("answer ", "接听："),
        new KeyValuePair<string, string>("look at [m] ", "查看 [m]："),
        new KeyValuePair<string, string>("check balance ", "查询余额："),
        new KeyValuePair<string, string>("press button ", "按下按钮："),
        new KeyValuePair<string, string>("push button ", "按下按钮："),
        new KeyValuePair<string, string>("push ", "按下："),
        new KeyValuePair<string, string>("use ", "使用："),
        new KeyValuePair<string, string>("give to ", "交给："),
        new KeyValuePair<string, string>("You need ", "你需要 ")
    };

    private static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        {"Back [ESC]", "返回 [ESC]"}, {"Compile and close [ESC]", "编译并关闭 [ESC]"},
        {"Restart [ctrl + r]", "重启 [ctrl + r]"}, {"Hack [ctrl + h]", "修改程序 [ctrl + h]"},
        {"Looking inside locker", "查看储物柜"}, {"EXIT", "离开"}, {"NEXT", "下一个"}, {"TAKE ITEM", "拿取物品"},
        {"Start computer (no monitor)", "启动电脑（无显示器）"}, {"Restart", "重启"}, {"Hack", "修改程序"},
        {"dance", "跳舞"}, {"person", "人"}, {"can't talk to sleeping", "无法与睡眠中的对象交谈"}, {"talk to", "交谈"},
        {"open", "打开"}, {"sleep in", "躺到"}, {"push button", "按下按钮"},
        {"mystical Cube", "神秘方块"}, {"press button", "按下按钮"}, {"teleporting device", "传送装置"},
        {"turn wheel", "转动旋钮"}, {"radio", "收音机"}, {"press button on", "按下按钮"},
        {"mixer", "混音台"}, {"music box", "音乐盒"}, {"theremin", "特雷门琴"},
        {"gramophone", "留声机"}, {"record player", "唱片机"}, {"jukebox", "点唱机"},
        {"fuse box", "配电箱"}, {"trash can", "垃圾桶"}, {"another area", "另一片区域"},
        {"walk over to", "走向"}, {"button", "按钮"}, {"push", "按下"}, {"taser", "电击器"},
        {"machine", "机器"}, {"goods", "货物"}, {"robot", "机器人"}, {"tv", "电视"},
        {"turn off water in", "关水"}, {"turn on water in", "开水"}, {"sink", "水槽"},
        {"admire", "欣赏"}, {"fountain", "喷泉"}, {"locker", "储物柜"}, {"jewellery", "首饰"},
        {"stove", "炉灶"}, {"frying pan", "煎锅"}, {"screwdriver", "螺丝刀"}, {"enter", "进入"},
        {"tram", "电车"}, {"send pipe", "传送管道"}, {"try to walk through", "尝试穿过"},
        {"fence", "围栏"}, {"snus", "口含烟"}, {"take one", "取一个"}, {"cigarette", "香烟"},
        {"smoke", "抽烟"}, {"suitcase", "手提箱"}, {"look inside", "查看里面"}, {"map", "地图"},
        {"look at [m]", "查看 [m]"}, {"vending machine", "自动售货机"}, {"pick up coke from", "取汽水"},
        {"Start New Game", "开始新游戏"}, {"Load Game", "读取存档"}, {"Save Game", "保存游戏"},
        {"Options", "设置"}, {"Exit", "退出"}, {"Quit", "退出游戏"}, {"Back to game", "返回游戏"},
        {"Change Language", "切换语言"}, {"Can also be changed while playing", "也可在游戏中切换语言"},
        {"Screen Resolution", "屏幕分辨率"}, {"Fullscreen", "全屏"}, {"Full Screen", "全屏"},
        {"Vertical Sync", "垂直同步"},
        {"Graphics Fidelity", "画面精细度"}, {"Best", "最佳"}, {"Post FX", "后期效果"},
        {"Master Volume", "主音量"}, {"Text Speed", "文本速度"}, {"Invert Camera Rotation", "反转镜头旋转"},
        {"Reset zoom between rooms", "切换房间时重置缩放"}, {"Save successful!", "保存成功！"},
        {"Can also be changed while playing)", "也可在游戏中切换语言"}, {"Good\n", "标准"}, {"Load Game\n", "读取存档"},
        {"Graphics Quality", "画面质量"}, {"Graphics", "画面"}, {"Quality", "画质"},
        {"Good", "标准"}, {"Great", "精细"}, {"Fantastic", "极致"}, {"GOOD", "标准"}, {"GREAT", "精细"}, {"FANTASTIC", "极致"},
        {"Game Volume", "游戏音量"}, {"Music Volume", "音乐音量"}, {"Volume", "音量"},
        {"Advanced Shaders", "高级着色效果"}, {"Advanced shaders", "高级着色效果"},
        {"Invert Camera", "反转镜头"}, {"Invert camera", "反转镜头"}, {"Auto Zoom", "自动缩放"}, {"Auto zoom", "自动缩放"},
        {"Resume", "继续游戏"}, {"Saving", "正在保存"}, {"Saving...", "正在保存……"},
        {"Yes", "是"}, {"No", "否"}, {"OK", "确定"}, {"Cancel", "取消"}, {"Back", "返回"},
        {"COMPILE", "编译"}, {"RESET", "重置"}, {"UNDO", "撤销"},
        {"Compile", "编译"}, {"Reset", "重置"}, {"Undo", "撤销"}, {"Run", "运行"}, {"Stop", "停止"},
        {"Copy", "复制"}, {"Paste", "粘贴"}, {"Cut", "剪切"}, {"Select All", "全选"},
        {"open bag", "打开背包"}, {"close bag", "收起背包"}, {"put down", "放下"}, {"put into bag", "放入背包"},
        {"take out", "取出"}, {"pick up", "拿起"}, {"interact", "互动"}, {"use", "使用"},
        {"open door", "开门"}, {"close door", "关门"}, {"unlock door", "开锁"}, {"lock door", "锁门"},
        {"The door is locked", "门锁上了。"},
        {"sit down", "坐下"}, {"get up", "起身"}, {"stand up", "站起来"}, {"sleep in bed", "躺到床上"}, {"sleep", "睡觉"},
        {"answer", "接听"}, {"hang up", "挂断"}, {"dial", "拨号"}, {"call", "呼叫"},
        {"drink", "喝"}, {"eat", "吃"}, {"throw", "扔出"}, {"kick", "踢"}, {"kick lamp", "踢路灯"},
        {"check balance", "查询余额"}, {"enter tram", "上电车"}, {"leave tram", "下电车"},
        {"hack", "修改程序"}, {"modify", "修改"}, {"connect", "连接"}, {"disconnect", "断开连接"},
        {"turn on", "打开"}, {"turn off", "关闭"}, {"switch on", "开启"}, {"switch off", "关闭"},
        {"read", "阅读"}, {"look at", "查看"}, {"inspect", "检查"}, {"press", "按下"},
        {"door", "门"}, {"computer", "电脑"}, {"telephone", "电话"}, {"credit card", "银行卡"},
        {"floppy disk", "软盘"}, {"key", "钥匙"}, {"chair", "椅子"}, {"bed", "床"}, {"lamp", "灯"},
        {"water", "水"}, {"booze", "酒"}, {"cola", "可乐"}, {"grog", "格罗格酒"},
        {"Wellspring soda", "Wellspring 汽水"}, {"baguette", "法棍面包"}, {"drug", "药物"},
        {"give", "递给"}, {"hack [h]", "修改程序 [h]"},
        {"soda", "汽水"}, {"coffee", "咖啡"}, {"beer", "啤酒"}, {"drink dispenser", "饮料机"},
        {"extractor", "提取器"}, {"modifier", "修改器"}, {"floppy", "软盘"}, {"bag", "背包"},
        {"on", "开"}, {"off", "关"}, {"locked", "已上锁"}, {"unlocked", "未上锁"},
        {"empty", "空"}, {"busy", "忙碌"}, {"running", "正在运行"}, {"stopped", "已停止"},
        {"back", "返回"}, {"compile", "编译"}, {"reset", "重置"}, {"undo", "撤销"},
        {"Save", "保存"}, {"Load", "读取"}, {"Delete", "删除"}, {"Name", "名称"},
        {"Click on the ground to move around.", "点击地面即可移动。"},
        {"You can interact with things by clicking at them.", "点击物品或人物即可互动。"},
        {"You can run by double clicking!", "双击地面即可奔跑！"},
        {"Use the arrow keys or WASD to rotate the camera.", "使用方向键或 WASD 调整镜头。"},
        {"You can also hold the right mouse button and drag.", "也可按住鼠标右键拖动来调整镜头。"}
    };
}
