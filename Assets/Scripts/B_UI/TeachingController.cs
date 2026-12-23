// ════════════════════════════════════════════════════════
// [B｜介面] TeachingController（教學說明書）    資料夾：Scripts/B_UI
// 用途：
//   1. 把 Teaching_Canva 的每一頁變成「左邊循環動畫 + 右邊按鍵與說明」
//   2. 沿用場景裡原本的 10 頁（標題、按鈕、手寫線條都是原本的），不夠的頁執行時複製一頁出來
//   3. 每一頁右上角有「目錄」，可以直接跳到想看的那一頁
//   4. 教學板一直留在小屋裡（場景擺 Teaching_Canva 的位置），不會關掉，隨時走回來看；看完最後一頁回到目錄
// 掛在哪：場景的 Teaching_Canva（沒掛的話遊戲開始時會自動加上，用預設值；想調數值再手動掛）
// 改內容：
//   文字 → Assets/Language/Localization.csv 的 teaching_ 開頭
//   動畫 → Assets/UI/Resources/Teaching/teach_xxx.png（一張圖切成 4 欄 × 10 列 = 40 格，左上到右下播放）
//   順序、加頁、刪頁 → Inspector 的 Pages
// 上游：SettingsManager（語言）
// ════════════════════════════════════════════════════════
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class TeachingController : MonoBehaviour
{
    [Serializable]
    public class Page
    {
        [Tooltip("場景裡 Teaching_Canva 底下的物件名稱；找不到就自動複製一頁")]
        public string objectName;
        [Tooltip("標題的語言 Key")] public string titleKey;
        [Tooltip("按哪個鍵（紅色大字）的語言 Key，可留空")] public string buttonKey;
        [Tooltip("說明的語言 Key")] public string textKey;
        [Tooltip("動畫圖的檔名（Assets/UI/Resources/Teaching 底下，不用副檔名），留空 = 沒有動畫")] public string clip;
        [Tooltip("挑戰模式改用的說明 Key，留空 = 跟休閒模式一樣")] public string challengeTextKey;
        [Tooltip("挑戰模式改用的動畫圖，留空 = 跟休閒模式一樣")] public string challengeClip;

        public string TextKey => SettingsManager.IsChallengeMode && !string.IsNullOrEmpty(challengeTextKey) ? challengeTextKey : textKey;
        public string Clip => SettingsManager.IsChallengeMode && !string.IsNullOrEmpty(challengeClip) ? challengeClip : clip;

        public Page(string objectName, string titleKey, string buttonKey, string textKey, string clip, string challengeTextKey = "", string challengeClip = "")
        {
            this.objectName = objectName; this.titleKey = titleKey; this.buttonKey = buttonKey;
            this.textKey = textKey; this.clip = clip;
            this.challengeTextKey = challengeTextKey; this.challengeClip = challengeClip;
        }
    }

    public static TeachingController Instance { get; private set; }

    [Header("頁面（照順序）")]
    public List<Page> pages = new List<Page>
    {
        new Page("Move_And_Turn",   "teaching_title_move",   "teaching_key_move",   "teaching_text_move",   "teach_move"),
        new Page("Look_Around",     "teaching_title_turn",   "teaching_key_turn",   "teaching_text_turn",   "teach_turn"),
        new Page("Jump_And_Height", "teaching_title_jump",   "teaching_key_jump",   "teaching_text_jump",   "teach_jump"),
        new Page("Grab",            "teaching_title_2",      "teaching_key_grab",   "teaching_text_grab",   "teach_grab"),
        new Page("Inventory",       "teaching_title_3",      "teaching_key_inventory", "teaching_text_inventory", "teach_inventory"),
        new Page("Grab_Items",      "teaching_title_4",      "teaching_key_put",  "teaching_grab_text",   "teach_store"),
        new Page("Equip_Items",     "teaching_title_5",      "teaching_key_store",  "teaching_equip_text",  "teach_equip"),
        new Page("Use_Items",       "teaching_title_6",      "teaching_key_use",    "teaching_use_text",    "teach_throw",
                 "teaching_use_text_challenge", "teach_throw_challenge"),
        new Page("Drop_Items",      "teaching_title_7",      "teaching_key_drop",   "teaching_drop_text",   "teach_drop"),
        new Page("Menu_And_Guide",  "teaching_title_menu",   "teaching_key_store",  "teaching_text_menu",   "teach_menu"),
        new Page("Fishing_Mode",    "teaching_title_mode",   "teaching_key_mode",   "teaching_text_mode",   "teach_mode"),
        new Page("Challenge_Mode",  "teaching_title_challenge", "teaching_key_challenge", "teaching_text_challenge", "teach_challenge"),
        new Page("Money",           "teaching_title_8",      "",                    "teaching_money_text",  "teach_money"),
        new Page("Shop",            "teaching_title_shop",   "teaching_key_grab",   "teaching_text_shop",   "teach_shop"),
        new Page("Summon_The_Boss", "teaching_title_9",      "teaching_key_use",    "teaching_summon_text", "teach_boss_summon"),
        new Page("Boss_Rock",       "teaching_title_rock",   "teaching_key_dodge",  "teaching_attacks_text_1", "teach_boss_rock",
                 "teaching_attacks_text_1_challenge", "teach_boss_rock_challenge"),
        new Page("Boss_Grab",       "teaching_title_grabbed", "teaching_key_dodge", "teaching_attacks_text_2", "teach_boss_grab",
                 "teaching_attacks_text_2_challenge"),
        new Page("Boss_Attacks",    "teaching_title_escape", "teaching_key_escape", "teaching_attacks_text_3", "teach_boss_escape"),
    };

    [Header("動畫")]
    [Tooltip("每秒幾格（40 格，10 = 4 秒循環一次）")]
    [Range(1f, 30f)] public float framesPerSecond = 10f;
    public int clipColumns = 4;
    public int clipRows = 10;

    [Header("外觀")]
    public Color buttonTextColor = new Color(0.72f, 0.24f, 0.15f);
    public float buttonFontSize = 58f;
    public float textFontSize = 50f;

    const string TemplatePageName = "Equip_Items";   // 沒有圖片、最單純的一頁，拿來複製

    readonly List<GameObject> pageObjects = new List<GameObject>();
    readonly List<RawImage> screens = new List<RawImage>();
    readonly List<LocalizedText> infoTexts = new List<LocalizedText>();
    GameObject indexPage;
    GameObject buttonTemplate;
    int current = -1;          // -1 = 目錄
    Texture2D loadedClip;
    int loadVersion;
    bool built;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance || FindAnyObjectByType<TeachingController>(FindObjectsInactive.Include)) return;
        foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (c.name != "Teaching_Canva") continue;
            c.gameObject.AddComponent<TeachingController>();
            GameManager.ReportAutoCreated("TeachingController");
            return;
        }
    }

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this); return; }
        Instance = this;
        built = Build();
        if (built) SettingsManager.OnChallengeModeChanged += OnModeChanged;
    }

    void Start()
    {
        if (!built) return;
        Show(0);   // 不能放 Awake：那時元件還沒啟用，載入動畫的協程跑不起來
    }

    void OnDestroy()
    {
        SettingsManager.OnChallengeModeChanged -= OnModeChanged;
        if (Instance == this) Instance = null;
    }

    // 休閒 / 挑戰切換：丟武器那頁的說明和動畫跟著換
    void OnModeChanged(bool challenge)
    {
        for (int i = 0; i < pages.Count; i++)
            if (!string.IsNullOrEmpty(pages[i].challengeTextKey) && infoTexts[i]) infoTexts[i].SetKey(pages[i].TextKey);
        if (current >= 0 && !string.IsNullOrEmpty(pages[current].challengeClip)) Show(current);
    }

    // 關掉時把動畫圖放掉（一張約 5 MB）
    void OnDisable() => UnloadClip();

    // ── 對外 ──────────────────────────────────────

    /// <summary>顯示第幾頁（0 開始），-1 = 目錄</summary>
    public void Show(int index)
    {
        current = Mathf.Clamp(index, -1, pageObjects.Count - 1);
        indexPage.SetActive(current < 0);
        for (int i = 0; i < pageObjects.Count; i++) pageObjects[i].SetActive(i == current);

        UnloadClip();
        if (current >= 0 && isActiveAndEnabled) StartCoroutine(LoadClip(current));
    }

    // ── 動畫（切格播放）────────────────────────────

    IEnumerator LoadClip(int index)
    {
        int version = loadVersion;
        string clip = pages[index].Clip;
        if (string.IsNullOrEmpty(clip)) yield break;

        var request = Resources.LoadAsync<Texture2D>("Teaching/" + clip);
        yield return request;
        var tex = request.asset as Texture2D;
        if (version != loadVersion) yield break;   // 載入途中已經翻頁了
        if (!tex) { Debug.LogWarning($"[Teaching] 找不到動畫圖 Resources/Teaching/{clip}"); yield break; }

        loadedClip = tex;
        var screen = screens[index];
        screen.texture = tex;
        SetFrame(screen, 0);
        screen.enabled = true;

        int count = Mathf.Max(1, clipColumns * clipRows);
        float start = Time.unscaledTime;
        while (version == loadVersion)
        {
            SetFrame(screen, (int)((Time.unscaledTime - start) * framesPerSecond) % count);
            yield return null;
        }
    }

    void SetFrame(RawImage screen, int frame)
    {
        int col = frame % clipColumns, row = frame / clipColumns;
        screen.uvRect = new Rect((float)col / clipColumns, 1f - (row + 1f) / clipRows, 1f / clipColumns, 1f / clipRows);
    }

    void UnloadClip()
    {
        loadVersion++;
        foreach (var s in screens) if (s) { s.enabled = false; s.texture = null; }
        if (loadedClip) Resources.UnloadAsset(loadedClip);
        loadedClip = null;
    }

    // ── 建立頁面 ──────────────────────────────────

    bool Build()
    {
        var template = transform.Find(TemplatePageName);
        if (!template)
        {
            Debug.LogWarning($"[Teaching] Teaching_Canva 底下找不到 {TemplatePageName}，教學維持原樣");
            return false;
        }
        var nextButton = template.Find("Button_Bar/Next_Button");
        if (!nextButton)
        {
            Debug.LogWarning($"[Teaching] {TemplatePageName} 底下找不到 Button_Bar/Next_Button，教學維持原樣");
            return false;
        }

        // 先留一份乾淨的樣板，複製完再丟掉
        var cleanPage = Instantiate(template.gameObject, transform);
        cleanPage.name = "Page_Template";
        cleanPage.SetActive(false);
        buttonTemplate = cleanPage.transform.Find("Button_Bar/Next_Button").gameObject;

        for (int i = 0; i < pages.Count; i++)
        {
            var t = transform.Find(pages[i].objectName);
            GameObject go = t ? t.gameObject : Instantiate(cleanPage, transform);
            go.name = pages[i].objectName;
            go.SetActive(false);
            BuildPage(go, i);
            pageObjects.Add(go);
        }

        indexPage = Instantiate(cleanPage, transform);
        indexPage.name = "Index_Page";
        BuildIndex(indexPage);

        Destroy(cleanPage);
        buttonTemplate = null;
        return true;
    }

    void BuildPage(GameObject go, int index)
    {
        var page = pages[index];
        SetKey(go.transform.Find("Title"), page.titleKey);

        // 中間：收起原本的靜態圖和文字，換成 動畫 + 按鍵 + 說明
        var block = go.transform.Find("Block");
        foreach (Transform child in block) child.gameObject.SetActive(false);

        var screen = NewRect("Clip", block, new Vector2(-385f, 5f), new Vector2(830f, 622.5f)).gameObject.AddComponent<RawImage>();
        screen.raycastTarget = false;
        screen.enabled = false;
        screens.Add(screen);

        bool hasButton = !string.IsNullOrEmpty(page.buttonKey);
        if (hasButton)
            NewText("Button_Text", block, new Vector2(430f, 215f), new Vector2(740f, 190f), page.buttonKey, buttonFontSize, buttonTextColor, TextAlignmentOptions.BottomLeft);
        var info = NewText("Info_Text", block, new Vector2(430f, hasButton ? -105f : 0f), new Vector2(740f, hasButton ? 410f : 620f), page.TextKey, textFontSize, InkColor,
                hasButton ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Left);
        infoTexts.Add(info.GetComponent<LocalizedText>());

        // 下面：上一步 / 下一步（最後一頁是「回到目錄」）
        var bar = go.transform.Find("Button_Bar");
        var back = bar.Find("Back_Button");
        var next = bar.Find("Next_Button") ?? bar.Find("Finish_Button");
        bool last = index == pages.Count - 1;
        if (back)
        {
            back.gameObject.SetActive(index > 0);
            SetAction(back, () => Show(index - 1));
        }
        if (next)
        {
            SetKey(next.Find("Text (TMP)"), last ? "teaching_to_index" : "teaching_next");
            SetAction(next, () => Show(last ? -1 : index + 1));   // 最後一頁 → 回目錄，板子不會關掉
        }

        NewButton(go.transform, new Vector2(680f, 455f), new Vector2(240f, 90f), "teaching_index", 44f, () => Show(-1));
        AddFooter(go.transform, index);
    }

    void BuildIndex(GameObject go)
    {
        SetKey(go.transform.Find("Title"), "teaching_title_index");
        var block = go.transform.Find("Block");
        foreach (Transform child in block) child.gameObject.SetActive(false);
        go.transform.Find("Button_Bar").gameObject.SetActive(false);

        const int columns = 2;
        int rows = Mathf.CeilToInt(pages.Count / (float)columns);
        float step = Mathf.Min(110f, 815f / rows);   // 沒有上一步 / 下一步，中間可以用到底
        float top = 325f;
        for (int i = 0; i < pages.Count; i++)
        {
            int target = i;
            int col = i / rows, row = i % rows;
            var pos = new Vector2(col == 0 ? -405f : 405f, top - step * (row + 0.5f));
            NewButton(block, pos, new Vector2(780f, step - 14f), pages[i].titleKey, 44f, () => Show(target));
        }
        AddFooter(go.transform, -1);
    }

    // 最下面一行：怎麼點按鈕 + 頁碼
    void AddFooter(Transform page, int index)
    {
        NewText("Hint_Text", page, new Vector2(-100f, -556f), new Vector2(1400f, 60f), "teaching_hint_click", 34f, new Color(InkColor.r, InkColor.g, InkColor.b, 0.75f), TextAlignmentOptions.Left);
        if (index < 0) return;
        var number = NewText("Page_Number", page, new Vector2(700f, -556f), new Vector2(200f, 60f), "", 38f, InkColor, TextAlignmentOptions.Right);
        number.text = $"{index + 1} / {pages.Count}";
    }

    // ── 小工具 ────────────────────────────────────

    static readonly Color InkColor = new Color(0.19607843f, 0.19607843f, 0.19607843f, 1f);

    static RectTransform NewRect(string name, Transform parent, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = size;
        return r;
    }

    TMP_Text NewText(string name, Transform parent, Vector2 pos, Vector2 size, string key, float fontSize, Color color, TextAlignmentOptions align)
    {
        var r = NewRect(name, parent, pos, size);
        r.gameObject.SetActive(false);   // 先關著，Key 設好再打開（LocalizedText 一打開就會去查 Key）
        var t = r.gameObject.AddComponent<TextMeshProUGUI>();
        var reference = buttonTemplate.GetComponentInChildren<TMP_Text>(true);   // 跟原本的頁面用同一個字型
        if (reference) t.font = reference.font;
        t.fontSize = fontSize;
        // 一定要自己開自動換行：先設了字級的文字，TMP 不會再套用預設值，會變成不換行 → 長句衝出面板
        t.textWrappingMode = TextWrappingModes.Normal;
        t.enableAutoSizing = true;       // 英文比較長，放不下時自動縮小
        t.fontSizeMin = fontSize * 0.6f;
        t.fontSizeMax = fontSize;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        if (!string.IsNullOrEmpty(key)) r.gameObject.AddComponent<LocalizedText>().SetKey(key);
        r.gameObject.SetActive(true);
        return t;
    }

    void NewButton(Transform parent, Vector2 pos, Vector2 size, string key, float fontSize, UnityAction action)
    {
        var go = Instantiate(buttonTemplate, parent);
        go.name = key + "_Button";
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = size;

        // 邊框、虛線、劃線都是固定長度，要跟著按鈕大小改
        Resize(go.transform, "T", size.x, -1f);
        Resize(go.transform, "B", size.x, -1f);
        Resize(go.transform, "L", -1f, size.y);
        Resize(go.transform, "R", -1f, size.y);
        foreach (string line in new[] { "Dashed", "Line" })
        {
            Resize(go.transform, line, size.x + 40f, -1f);
            var t = go.transform.Find(line);
            if (t) t.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Min(5f, Mathf.Atan2(size.y * 0.4f, size.x) * Mathf.Rad2Deg));
        }

        var label = go.transform.Find("Text (TMP)");
        if (label)
        {
            var tmp = label.GetComponent<TMP_Text>();
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = fontSize * 0.5f;
            tmp.fontSizeMax = fontSize;
            SetKey(label, key);
        }
        go.SetActive(true);
        SetAction(go.transform, action);
    }

    static void Resize(Transform parent, string child, float width, float height)
    {
        var r = parent.Find(child) as RectTransform;
        if (!r) return;
        r.sizeDelta = new Vector2(width >= 0f ? width : r.sizeDelta.x, height >= 0f ? height : r.sizeDelta.y);
    }

    static void SetKey(Transform t, string key)
    {
        if (t && t.TryGetComponent(out LocalizedText loc)) loc.SetKey(key);
    }

    // 換掉按鈕原本在 Inspector 綁的事件
    static void SetAction(Transform button, UnityAction action)
    {
        if (!button.TryGetComponent(out ButtonStrikeThrough b)) return;
        b.onStrikeComplete = new UnityEvent();
        b.onStrikeComplete.AddListener(action);
    }
}
