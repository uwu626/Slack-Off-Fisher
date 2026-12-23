// ════════════════════════════════════════════════════════
// [B｜介面] PlayerHUD（玩家視野上的 HUD：左上金錢區 + 左下血條）    資料夾：Scripts/B_UI
// 原本的 MoneyHUD、PlayerHealthBarUI、HUDStyle 已合併成這一支
//   左上：第 1 行 金錢；第 2 行 通關計時（第一次打倒 Boss 後消失，下面幾行往上遞補）；接著是 手上武器（非捕魚模式變灰、改顯示「武器已收起」）；
//         第 3 行 殺魚獎勵（一次抓到很多隻會列成清單 + 合計，顯示完淡出；清單會把下面幾行往下推）；
//         第 4 行 Boss 血量（Boss 在場時）；第 5 行 提示訊息（金錢不足、購買成功…，2.5 秒淡出）
//   左下：HP 數字 + 血條 + 受傷時的白色殘影
// 做法：World Space Canvas 掛在頭盔相機底下（VR 沒有真正的螢幕角落），頭轉到哪都在同一個位置
// 掛在哪：建議掛在場景的「遊戲系統」空物件上（和 GameManager 同一個）
//         位置、字體、顏色、背景圖都在 Inspector 改；執行中改會即時生效（停止後會還原，滿意的數字記得抄回來）
//         沒掛的話遊戲開始時會自動建立（物件名 PlayerHUD (Auto)），用預設外觀
// 換圖片：PNG 的 Texture Type 設成 Sprite (2D and UI) → 拖進 Money Background / Health Frame Sprite / Health Fill Sprite
//         有設九宮格邊框會自動用 Sliced（拉長不變形）；顏色欄位是「乘上去的顏色」，白色 = 原圖
// 上游：GameSaveManager（金錢）、A6 PlayerHealth（血量）、A5 FishCatchRecorder（獎勵）、
//       A8 WeaponInventory（武器、提示訊息）、C5 BossController（Boss 血量）、SettingsManager（語言）
// ════════════════════════════════════════════════════════
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PlayerHUD : MonoBehaviour
{
    public static PlayerHUD Instance { get; private set; }

    [Header("共用")]
    [Tooltip("留空 = 思源宋體（Resources/Fonts & Materials/SourceHanSerif-Medium SDF）")]
    public TMP_FontAsset font;
    [Tooltip("稍微轉向眼睛，斜看時比較清楚")]
    public bool faceEye = true;
    [Tooltip("被 Boss 觸手抓住時，HUD 畫在最上層：觸手纏在身邊 0.5 m，HUD 在 0.8 m，不這樣會整個被觸手擋住")]
    public bool onTopWhenGrabbed = true;

    [Header("金錢區（左上）── 位置相對頭盔相機（公尺）：X 負 = 左、Y 正 = 上、Z = 距離")]
    public bool showMoneyPanel = true;
    public Vector3 moneyOffset = new Vector3(-0.28f, 0.03f, 0.8f);
    public float moneyFontSize = 30f;
    public Color moneyColor = new Color(1f, 0.85f, 0.3f);
    public float lineFontSize = 18f;
    public Color weaponColor = Color.white;
    public Color rewardColor = new Color(0.55f, 1f, 0.55f);
    public Color bossColor = new Color(1f, 0.45f, 0.4f);
    public Color noticeColor = new Color(1f, 0.6f, 0.25f);
    [Tooltip("殺魚獎勵顯示幾秒（顯示中又抓到魚 → 加進同一份清單、重新計時）")]
    public float rewardShowTime = 1.5f;
    [Tooltip("清單每多一隻，多顯示幾秒（讓玩家看得完）")]
    public float rewardExtraTimePerFish = 0.4f;
    [Tooltip("一次抓到很多隻時，最多列幾隻（其他的合併成「…還有 N 隻」）")]
    [Min(1)] public int maxRewardLines = 5;
    [Tooltip("非捕魚模式時武器那一行的顏色")]
    public Color weaponInactiveColor = new Color(0.6f, 0.6f, 0.6f);
    [Tooltip("進入 / 退出捕魚模式時，在提示那一行顯示一次")]
    public bool notifyModeChange = true;
    [Tooltip("提示訊息顯示幾秒")]
    public float noticeShowTime = 2.5f;
    [Tooltip("獎勵、提示訊息淡出花幾秒")]
    public float popupFadeTime = 0.4f;
    [Tooltip("文字排版（mm）：第一行（金錢）的高度、金錢和第二行的距離、之後每行的行距、文字左邊的位置")]
    public float firstLineY = 42f;
    public float moneyLineGap = 28f;
    public float lineSpacing = 24f;
    public float textLeftX = 90f;
    [Tooltip("顯示通關計時（第一次打倒 Boss 後自動消失）")]
    public bool showTimer = true;
    public Color timerColor = new Color(0.75f, 0.95f, 1f);
    [Tooltip("其他也要顯示目前金錢的文字（例如選單裡的 Money）。留空會自動找選單 Menu_Canva 底下叫 Money 的文字")]
    public TMP_Text[] extraMoneyTexts;
    [Tooltip("上面那些文字的格式，{0} = 金錢")]
    public string extraMoneyFormat = "{0:N0}";
    [Tooltip("金錢區背景圖（留空 + 顏色透明 = 沒有背景）")]
    public Sprite moneyBackground;
    [Tooltip("放了圖時是「乘上去的顏色」：白色 = 原圖；沒放圖時就是純色背景")]
    public Color moneyBackgroundColor = new Color(0f, 0f, 0f, 0f);
    [Tooltip("背景比文字多出來的邊（mm）")]
    public Vector2 moneyBackgroundPadding = new Vector2(12f, 8f);

    [Header("血條（左下）── 位置相對頭盔相機（公尺）：X 負 = 左、Y 負 = 下、Z = 距離")]
    public bool showHealthBar = true;
    public Vector3 healthOffset = new Vector3(-0.28f, -0.4f, 0.8f);
    public float healthFontSize = 20f;
    public Color healthLabelColor = Color.white;
    [Tooltip("血量 > 50% / 25~50% / < 25% 的顏色")]
    public Color healthHighColor = new Color(0.35f, 0.85f, 0.4f);
    public Color healthMidColor = new Color(0.95f, 0.8f, 0.25f);
    public Color healthLowColor = new Color(0.9f, 0.25f, 0.2f);
    [Tooltip("受傷時的白色殘影")]
    public Color healthTrailColor = new Color(1f, 1f, 1f, 0.7f);
    [Tooltip("殘影追上目前血量的速度（每秒比例）")]
    public float healthTrailSpeed = 0.6f;
    public Sprite healthFrameSprite;
    public Color healthFrameColor = new Color(0f, 0f, 0f, 0.55f);
    [Tooltip("血條本體的圖（顏色會乘上上面的高 / 中 / 低血量顏色，建議用白色或灰階圖）")]
    public Sprite healthFillSprite;
    [Tooltip("滿血時隱藏血條（GDD：捕魚時畫面盡量乾淨）")]
    public bool hideHealthWhenFull = false;

    // ── 內部 ──
    Canvas moneyCanvas, healthCanvas;
    Image moneyBg, frameImg, trailImg, fillImg;
    RectTransform fillRect, trailRect;
    TMP_Text moneyText, timerText, weaponText, rewardText, bossText, noticeText, healthLabel;
    Coroutine rewardRoutine, noticeRoutine;
    BossController trackedBoss;
    ToolData shownTool;
    PlayerHealth health;
    float shownRatio = 1f, trailRatio = 1f;
    TMP_Text[] lines;
    struct CatchEntry { public FishData species; public float weight; public int reward; }
    readonly System.Collections.Generic.List<CatchEntry> catches = new System.Collections.Generic.List<CatchEntry>();
    int rewardLineCount = 1;   // 獎勵清單目前佔幾行（排版用）
    GameManager boundGameManager;
    static TMP_FontAsset s_DefaultFont;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindAnyObjectByType<PlayerHUD>()) return;
        if (!Camera.main) return;   // 沒有玩家相機的場景（純 UI 測試場景）不顯示
        new GameObject("PlayerHUD (Auto)").AddComponent<PlayerHUD>();
        GameManager.ReportAutoCreated("PlayerHUD");
    }

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this); return; }
        Instance = this;
        Build();
    }

    void OnEnable()
    {
        GameSaveManager.OnMoneyChanged += SetMoney;
        GameSaveManager.OnDataLoaded += RefreshMoney;
        FishCatchRecorder.OnRewarded += ShowReward;
        WeaponInventory.OnToolChanged += SetWeapon;
        WeaponInventory.OnMessage += ShowNotice;
        BossController.OnBossSpawned += TrackBoss;
        SettingsManager.OnLanguageChanged += RefreshLanguage;
    }

    void OnDisable()
    {
        GameSaveManager.OnMoneyChanged -= SetMoney;
        GameSaveManager.OnDataLoaded -= RefreshMoney;
        FishCatchRecorder.OnRewarded -= ShowReward;
        WeaponInventory.OnToolChanged -= SetWeapon;
        WeaponInventory.OnMessage -= ShowNotice;
        BossController.OnBossSpawned -= TrackBoss;
        SettingsManager.OnLanguageChanged -= RefreshLanguage;
        if (trackedBoss) trackedBoss.OnHealthChanged -= SetBossHp;
        rewardRoutine = null;   // 關掉時協程會停，下次要重新開始
        noticeRoutine = null;
    }

    void OnDestroy()
    {
        if (health) health.OnHealthChanged -= OnHealthChanged;
        if (boundGameManager) boundGameManager.OnStateChanged -= OnGameStateChanged;
        if (moneyCanvas) Destroy(moneyCanvas.gameObject);
        if (healthCanvas) Destroy(healthCanvas.gameObject);
        foreach (var m in onTopMaterials.Values) if (m) Destroy(m);
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        RefreshMoney();
        if (WeaponInventory.Instance) SetWeapon(WeaponInventory.Instance.CurrentTool);
        else SetWeapon(null);
        if (PlayerHealth.Instance) BindHealth(PlayerHealth.Instance);
        boundGameManager = GameManager.Instance;
        if (boundGameManager) boundGameManager.OnStateChanged += OnGameStateChanged;
        SetWeapon(shownTool);
    }

    bool IsFishingNow => GameManager.Instance == null || GameManager.Instance.IsFishing;

    void OnGameStateChanged(GameState state)
    {
        SetWeapon(shownTool);
        if (!notifyModeChange) return;
        ShowNotice(state == GameState.Fishing
            ? Loc.Get("hud_enter_fishing", "進入捕魚模式")
            : Loc.Get("hud_exit_fishing", "已退出捕魚模式：武器收起來了"));
    }

    /// <summary>PlayerHealth 開始時會呼叫；也可以自己呼叫換綁定</summary>
    public void BindHealth(PlayerHealth target)
    {
        if (health == target) return;
        if (health) health.OnHealthChanged -= OnHealthChanged;
        health = target;
        if (!health) return;
        health.OnHealthChanged += OnHealthChanged;
        OnHealthChanged(health.CurrentHealth, health.maxHealth);
        trailRatio = shownRatio;
    }

    TMP_FontAsset ResolveFont()
    {
        if (font) return font;
        if (!s_DefaultFont) s_DefaultFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/SourceHanSerif-Medium SDF");
        return s_DefaultFont ? s_DefaultFont : TMP_Settings.defaultFontAsset;
    }

    /// <summary>給其他世界空間文字（魚的傷害數字、Boss 名字）用同一個字體</summary>
    public static TMP_FontAsset SharedFont => Instance ? Instance.ResolveFont()
        : (s_DefaultFont ? s_DefaultFont : (s_DefaultFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/SourceHanSerif-Medium SDF")));

    // ── 建立畫面 ─────────────────────────────────
    void Build()
    {
        var cam = Camera.main;
        if (!cam) { Debug.LogError("[HUD] 找不到 Main Camera"); return; }

        // 金錢區：1 單位 = 1 mm
        moneyCanvas = NewCanvas("MoneyCanvas", cam.transform, new Vector2(220f, 120f));
        moneyBg = NewImage(moneyCanvas.transform, "Background", Color.clear);
        moneyText = NewText(moneyCanvas.transform, Vector2.zero, FontStyles.Bold, TextAlignmentOptions.Left);
        timerText = NewText(moneyCanvas.transform, Vector2.zero, FontStyles.Normal, TextAlignmentOptions.Left);
        weaponText = NewText(moneyCanvas.transform, Vector2.zero, FontStyles.Normal, TextAlignmentOptions.Left);
        rewardText = NewText(moneyCanvas.transform, Vector2.zero, FontStyles.Normal, TextAlignmentOptions.TopLeft);
        rewardText.rectTransform.pivot = new Vector2(0.5f, 1f);   // 從上往下長（多行清單）
        bossText = NewText(moneyCanvas.transform, Vector2.zero, FontStyles.Bold, TextAlignmentOptions.Left);
        noticeText = NewText(moneyCanvas.transform, Vector2.zero, FontStyles.Bold, TextAlignmentOptions.Left);

        // 血條：整塊 20cm x 4.6cm
        healthCanvas = NewCanvas("HealthBarCanvas", cam.transform, new Vector2(200f, 46f));
        healthLabel = NewText(healthCanvas.transform, new Vector2(0f, 10f), FontStyles.Normal, TextAlignmentOptions.Left);
        healthLabel.rectTransform.sizeDelta = new Vector2(200f, 24f);
        frameImg = NewImage(healthCanvas.transform, "Frame", Color.black);
        var fr = frameImg.rectTransform;
        fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(1f, 0f);
        fr.offsetMin = Vector2.zero; fr.offsetMax = new Vector2(0f, 18f);
        trailImg = NewImage(frameImg.transform, "Trail", Color.white);
        trailRect = trailImg.rectTransform;
        fillImg = NewImage(frameImg.transform, "Fill", Color.green);
        fillRect = fillImg.rectTransform;
        SetBar(trailRect, 1f);
        SetBar(fillRect, 1f);

        ApplyLook();
    }

    Canvas NewCanvas(string name, Transform cam, Vector2 size)
    {
        var root = new GameObject(name, typeof(RectTransform));
        root.transform.SetParent(cam, false);
        root.transform.localScale = Vector3.one * 0.001f;
        var c = root.AddComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;
        c.sortingOrder = 500;   // 比死亡畫面（1000）低，死亡時會被蓋住
        ((RectTransform)root.transform).sizeDelta = size;
        return c;
    }

    TMP_Text NewText(Transform parent, Vector2 pos, FontStyles style, TextAlignmentOptions align)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        ((RectTransform)go.transform).anchoredPosition = pos;
        var t = go.AddComponent<TextMeshProUGUI>();
        t.fontStyle = style;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.text = "";
        return t;
    }

    static Image NewImage(Transform parent, string name, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    // ── 每幀套用 Inspector 的設定（執行中改可以即時看到）──
    void LateUpdate()
    {
        if (!moneyCanvas) return;
        UpdateTimer();
        ApplyLook();
        UpdateOnTop();

        trailRatio = trailRatio > shownRatio
            ? Mathf.MoveTowards(trailRatio, shownRatio, healthTrailSpeed * Time.deltaTime)
            : shownRatio;
        SetBar(trailRect, trailRatio);
    }

    // ── 被抓住時畫在最上層 ──
    // 只在被抓的期間開：平常也開的話，HUD 會疊在拿到面前的選單、圖鑑上面
    const float OnTopLinger = 0.6f;   // 放開後觸手還在旁邊收回去，多留一下
    bool onTop;
    float onTopUntil;
    readonly System.Collections.Generic.Dictionary<Graphic, Material> normalMaterials = new System.Collections.Generic.Dictionary<Graphic, Material>();
    readonly System.Collections.Generic.Dictionary<Material, Material> onTopMaterials = new System.Collections.Generic.Dictionary<Material, Material>();

    void UpdateOnTop()
    {
        if (onTopWhenGrabbed && BossAttacks.PlayerGrabbed) onTopUntil = Time.time + OnTopLinger;
        bool want = Time.time < onTopUntil;
        if (want == onTop) return;
        onTop = want;

        foreach (var canvas in new[] { moneyCanvas, healthCanvas })
        {
            if (!canvas) continue;
            foreach (var g in canvas.GetComponentsInChildren<Graphic>(true))
            {
                if (g is TMP_SubMeshUI) continue;
                var text = g as TMP_Text;
                if (want)
                {
                    var normal = text ? text.fontSharedMaterial : g.material;
                    if (!normal) continue;
                    normalMaterials[g] = normal;
                    if (text) text.fontSharedMaterial = OnTopCopy(normal); else g.material = OnTopCopy(normal);
                }
                else if (normalMaterials.TryGetValue(g, out var normal))
                {
                    if (text) text.fontSharedMaterial = normal; else g.material = normal;
                }
            }
        }
        if (!want) normalMaterials.Clear();
    }

    Material OnTopCopy(Material src)
    {
        if (onTopMaterials.TryGetValue(src, out var m) && m) return m;
        m = new Material(src) { name = src.name + " (HUD OnTop)" };
        m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);   // 不管前面有沒有東西都畫
        m.renderQueue = 4001;   // 在「四周變暗」（4000）之後畫，血條不會跟著變暗
        onTopMaterials[src] = m;
        return m;
    }

    void ApplyLook()
    {
        Place(moneyCanvas.transform, moneyOffset);
        Place(healthCanvas.transform, healthOffset);
        moneyCanvas.enabled = showMoneyPanel;
        bool full = shownRatio >= 0.999f && trailRatio >= 0.999f;
        healthCanvas.enabled = showHealthBar && !(hideHealthWhenFull && full);

        var f = ResolveFont();
        SetLook(moneyText, f, moneyFontSize, moneyColor, 400f);
        SetLook(timerText, f, lineFontSize, timerColor, 400f);
        SetLook(weaponText, f, lineFontSize, IsFishingNow ? weaponColor : weaponInactiveColor, 400f);
        SetLook(rewardText, f, lineFontSize, rewardColor, 400f);
        SetLook(bossText, f, lineFontSize, bossColor, 400f);
        SetLook(noticeText, f, lineFontSize, noticeColor, 400f);
        SetLook(healthLabel, f, healthFontSize, healthLabelColor, 200f);

        // 左上 5 行的位置
        float y = firstLineY;
        moneyText.rectTransform.anchoredPosition = new Vector2(textLeftX, y);
        y -= moneyLineGap;
        lines ??= new[] { timerText, weaponText, rewardText, bossText, noticeText };
        foreach (var line in lines)
        {
            if (line == timerText && !timerVisible) continue;   // 通關後不佔位置
            if (line == rewardText)
            {
                // 獎勵清單：頂端對齊這一行，往下佔 rewardLineCount 行，後面的行跟著往下推
                float oneLine = lineFontSize + 6f;
                var rt = rewardText.rectTransform;
                rt.sizeDelta = new Vector2(400f, oneLine + lineSpacing * (rewardLineCount - 1));
                rt.anchoredPosition = new Vector2(textLeftX, y + oneLine * 0.5f);
                var fi = rewardText.font ? rewardText.font.faceInfo : default;
                if (fi.pointSize > 0f && fi.lineHeight > 0f)   // 讓清單行距 = lineSpacing
                    rewardText.lineSpacing = (lineSpacing - fi.lineHeight / fi.pointSize * lineFontSize) / lineFontSize * 100f;
                y -= lineSpacing * rewardLineCount;
                continue;
            }
            line.rectTransform.anchoredPosition = new Vector2(textLeftX, y);
            y -= lineSpacing;
        }

        ApplySprite(moneyBg, moneyBackground, moneyBackgroundColor);
        moneyBg.enabled = moneyBackground || moneyBackgroundColor.a > 0.001f;
        var r = moneyBg.rectTransform;
        float extraH = lineSpacing * (rewardLineCount - 1 + (timerVisible ? 1 : 0));   // 清單變長時背景跟著往下長
        r.anchoredPosition = new Vector2(40f, -6f - extraH * 0.5f);
        r.sizeDelta = new Vector2(300f, 130f + extraH) + moneyBackgroundPadding * 2f;

        ApplySprite(frameImg, healthFrameSprite, healthFrameColor);
        ApplySprite(trailImg, healthFillSprite, healthTrailColor);
        ApplySprite(fillImg, healthFillSprite,
            shownRatio > 0.5f ? healthHighColor : shownRatio > 0.25f ? healthMidColor : healthLowColor);
    }

    void Place(Transform t, Vector3 offset)
    {
        t.localPosition = offset;
        t.localRotation = faceEye && offset.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(offset.normalized, Vector3.up)
            : Quaternion.identity;
    }

    static void SetLook(TMP_Text t, TMP_FontAsset font, float size, Color c, float width)
    {
        if (!t) return;
        if (font && t.font != font) t.font = font;
        t.fontSize = size;
        t.color = new Color(c.r, c.g, c.b, t.color.a);   // 保留淡出中的透明度
        if (t.alignment == TextAlignmentOptions.Left && width > 300f)
            t.rectTransform.sizeDelta = new Vector2(width, size + 6f);
    }

    static void ApplySprite(Image img, Sprite sprite, Color color)
    {
        if (!img) return;
        if (sprite && color.a <= 0.001f) color = Color.white;   // 放了圖但顏色全透明 → 直接用原圖顏色
        if (img.sprite != sprite)
        {
            img.sprite = sprite;
            img.type = sprite && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
        }
        img.color = color;
    }

    static void SetBar(RectTransform r, float ratio)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        r.offsetMin = new Vector2(3, 3);
        r.offsetMax = new Vector2(-3, -3);
    }

    // ── 血量 ─────────────────────────────────────
    void OnHealthChanged(float current, float max)
    {
        shownRatio = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        if (shownRatio > trailRatio) trailRatio = shownRatio;   // 補血時殘影直接跟上
        SetBar(fillRect, shownRatio);
        if (healthLabel) healthLabel.text = $"HP {Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
    }

    // ── 金錢、武器、獎勵、提示 ─────────────────────
    void RefreshMoney()
    {
        var save = GameSaveManager.Instance;
        SetMoney(save ? save.Data.playerMoney : 0);
    }

    void SetMoney(int money)
    {
        if (moneyText) moneyText.text = $"$ {money:N0}";
        // 選單上的金錢：原本只有「統計頁」打開時才會更新，關著的時候賺的錢不會反映到選單，所以統一在這裡更新
        if (extraMoneyTexts == null || extraMoneyTexts.Length == 0) extraMoneyTexts = FindMenuMoneyTexts();
        foreach (var t in extraMoneyTexts)
            if (t) t.text = string.Format(extraMoneyFormat, money);
    }

    static TMP_Text[] FindMenuMoneyTexts()
    {
        var list = new System.Collections.Generic.List<TMP_Text>();
        foreach (var t in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == "Money" && t.GetComponentInParent<Canvas>(true) && t.GetComponentInParent<Canvas>(true).name.Contains("Menu"))
                list.Add(t);
        return list.ToArray();
    }

    // 通關計時：還沒打倒過 Boss 才顯示，數字用存檔的累計遊玩時間；每秒才改一次文字
    bool timerVisible;
    int shownTimerSecond = -1;
    void UpdateTimer()
    {
        var save = GameSaveManager.Instance;
        timerVisible = showTimer && save && !save.Data.bossDefeated;
        timerText.enabled = timerVisible;
        if (!timerVisible) return;
        int s = Mathf.FloorToInt(save.Data.totalPlayTimeSeconds);
        if (s == shownTimerSecond) return;
        shownTimerSecond = s;
        timerText.text = Loc.Format("hud_timer", "通關計時  {0}", GameClearUI.FormatTime(s));
    }

    void RefreshLanguage()
    {
        SetWeapon(shownTool);
        shownTimerSecond = -1;   // 下一幀用新語言重寫
        if (rewardRoutine != null && catches.Count > 0) rewardText.text = BuildRewardText(out rewardLineCount);   // 正在顯示的捕獲通知也跟著換
        if (trackedBoss && !trackedBoss.IsDead) SetBossHp(trackedBoss.CurrentHp, trackedBoss.maxHp);
    }

    void SetWeapon(ToolData tool)
    {
        shownTool = tool;
        if (!weaponText) return;
        if (!IsFishingNow)
        {
            weaponText.text = Loc.Get("hud_weapon_stowed", "非捕魚模式：武器已收起（按左手 Menu 鍵回到捕魚）");
            return;
        }
        if (!tool) { weaponText.text = Loc.Get("hud_no_weapon", "武器：無（到小屋拿武器，放進物品欄）"); return; }
        string extra = tool.isBossSummon && WeaponInventory.Instance ? $" ×{WeaponInventory.Instance.BossSummonCount}" : "";
        weaponText.text = Loc.Format("hud_weapon", "武器：{0}", Loc.ToolName(tool) + extra);
    }

    // 一次抓到很多隻（漁網、炸彈）：顯示中又抓到 → 加進同一份清單
    void ShowReward(FishData species, float weight, int reward)
    {
        if (!rewardText) return;
        if (rewardRoutine != null) StopCoroutine(rewardRoutine);
        else catches.Clear();   // 上一份已經淡出完 → 開新清單
        catches.Add(new CatchEntry { species = species, weight = weight, reward = reward });
        rewardText.text = BuildRewardText(out rewardLineCount);
        rewardText.alpha = 1f;
        float time = rewardShowTime + rewardExtraTimePerFish * (catches.Count - 1);
        rewardRoutine = StartCoroutine(RewardPopup(time));
    }

    static string CatchLine(CatchEntry c)
    {
        string money = c.reward > 0 ? $"+${c.reward:N0}  " : "";   // Boss 目前沒有獎勵，只顯示名字和重量
        return $"{money}{Loc.FishName(c.species)} {c.weight:0.00}kg";
    }

    string BuildRewardText(out int lineCount)
    {
        int n = catches.Count;
        if (n == 1) { lineCount = 1; return CatchLine(catches[0]); }

        int total = 0;
        foreach (var c in catches) total += c.reward;
        var sb = new System.Text.StringBuilder();
        sb.Append(Loc.Format("hud_catch_total", "釣到 {0} 隻  合計 +${1:N0}", n, total));
        int show = Mathf.Min(n, Mathf.Max(1, maxRewardLines));
        lineCount = 1 + show;
        if (n > show)   // 比較早抓的合併成一行
        {
            sb.Append("\n  ").Append(Loc.Format("hud_catch_more", "…還有 {0} 隻", n - show));
            lineCount++;
        }
        for (int i = n - show; i < n; i++) sb.Append("\n  ").Append(CatchLine(catches[i]));   // 列最新的幾隻
        return sb.ToString();
    }

    IEnumerator RewardPopup(float showTime)
    {
        yield return new WaitForSeconds(showTime);
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, popupFadeTime))
        {
            rewardText.alpha = 1f - t;
            yield return null;
        }
        rewardText.text = "";
        catches.Clear();
        rewardLineCount = 1;
        rewardRoutine = null;
    }

    void ShowNotice(string msg)
    {
        if (!noticeText) return;
        if (noticeRoutine != null) StopCoroutine(noticeRoutine);
        noticeRoutine = StartCoroutine(Popup(noticeText, msg, noticeShowTime));
    }

    // 顯示一段時間後淡出
    IEnumerator Popup(TMP_Text text, string msg, float showTime)
    {
        text.text = msg;
        text.alpha = 1f;
        yield return new WaitForSeconds(showTime);
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, popupFadeTime))
        {
            text.alpha = 1f - t;
            yield return null;
        }
        text.text = "";
    }

    // ── Boss ─────────────────────────────────────
    void TrackBoss(BossController boss)
    {
        if (trackedBoss) trackedBoss.OnHealthChanged -= SetBossHp;
        trackedBoss = boss;
        boss.OnHealthChanged += SetBossHp;
        SetBossHp(boss.CurrentHp, boss.maxHp);
    }

    void SetBossHp(int hp, int max)
    {
        if (!bossText) return;
        bossText.text = hp > 0 ? Loc.Format("hud_boss_hp", "Boss {0} / {1}", hp, max)
                               : Loc.Get("hud_boss_defeated", "Boss 被打倒了！");
        if (hp <= 0) StartCoroutine(ClearBossTextLater());
    }

    IEnumerator ClearBossTextLater()
    {
        yield return new WaitForSeconds(3f);
        if (bossText && (!trackedBoss || trackedBoss.IsDead)) bossText.text = "";
    }
}
