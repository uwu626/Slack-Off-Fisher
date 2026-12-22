// ════════════════════════════════════════════════════════
// [B｜介面] GameClearUI（第一次打倒 Boss 的「恭喜通關」畫面）    資料夾：Scripts/B_UI
// 用途：第一次打倒 Boss → 玩家前方浮出半透明面板：CONGRATULATIONS! / 恭喜通關 / 通關時間
//   1. 一條光線往左右拉開 → 面板上下展開 → 標題一個字一個字出現 → 通關時間從 0 跑到結果
//   2. 停留幾秒後收起來，接著才輪到 FirstCatchRevealController 展示章弒冥的模型
// 面板跟著玩家位置移動；玩家轉頭超過 recenterAngle 度，面板才慢慢轉到正前方（不會黏在臉上，比較不暈）
// 掛在哪：建議掛在場景的「遊戲系統」空物件上，才能在 Inspector 調；沒掛的話會自動建立，用預設值
// 上游：C5 BossController.Die（只有 GameSaveManager 的 bossDefeated 還是 false 時才會呼叫）
// 下游：B FirstCatchRevealController 用 IsShowing 判斷要不要先等
// 測試：Play 模式中 Inspector 右上角 ⋮ → 測試：播放通關畫面；或 F5 叫 Boss、F6 打倒
// ════════════════════════════════════════════════════════
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class GameClearUI : MonoBehaviour
{
    public static GameClearUI Instance { get; private set; }
    /// <summary>通關畫面正在播，或已經排定要播（從 Boss 被打倒那一刻就是 true）</summary>
    public static bool IsShowing { get; private set; }

    [Header("時間（秒）")]
    [Tooltip("Boss 被打倒後等幾秒才出現（讓玩家先看到 Boss 沉下去）")]
    public float startDelay = 2.5f;
    public float lineTime = 0.3f;
    public float openTime = 0.35f;
    [Tooltip("標題每個字間隔幾秒出現")]
    public float titleCharTime = 0.05f;
    [Tooltip("通關時間從 0 跑到結果花幾秒")]
    public float countUpTime = 1.2f;
    [Tooltip("全部出現後停留幾秒")]
    public float holdTime = 5f;
    public float closeTime = 0.35f;

    [Header("位置")]
    [Tooltip("離玩家眼睛幾公尺")]
    public float distance = 2.2f;
    [Tooltip("比眼睛高幾公尺")]
    public float heightOffset = 0.1f;
    [Tooltip("面板寬幾公尺")]
    public float panelWidth = 1.6f;
    [Tooltip("玩家轉頭超過幾度，面板才跟著轉到正前方")]
    public float recenterAngle = 25f;

    [Header("外觀")]
    [Tooltip("留空 = 思源宋體（和 HUD 一樣）")]
    public TMP_FontAsset font;
    public string title = "CONGRATULATIONS!";
    public Color panelColor = new Color(0.04f, 0.09f, 0.16f, 0.82f);
    public Color lineColor = new Color(0.45f, 0.9f, 1f, 1f);
    public Color titleColor = new Color(1f, 0.85f, 0.35f);
    public Color subtitleColor = Color.white;
    public Color timeColor = new Color(0.75f, 0.95f, 1f);

    [Header("音效")]
    [Tooltip("面板展開時播放，留空 = 不播")]
    public AudioClip clearSound;
    [Range(0f, 1f)] public float clearVolume = 1f;

    // 面板內部單位：寬 1000 × 高 420
    const float W = 1000f, H = 420f;

    Transform root, head;
    RectTransform panel, lineTop, lineBottom, divider;
    TMP_Text titleText, subtitleText, timeText;
    Material uiMat;
    float clearSeconds, shownSeconds;
    Vector3 facing;
    bool recentering;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Instance = null; IsShowing = false; }

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    void OnEnable() => SettingsManager.OnLanguageChanged += RefreshText;

    void OnDisable()
    {
        SettingsManager.OnLanguageChanged -= RefreshText;
        if (Instance != this) return;
        StopAllCoroutines();
        Cleanup();   // 被關掉也要放行，不然後面的模型展示會一直等
    }

    void OnDestroy() { if (Instance == this) Instance = null; }

    /// <summary>播放通關畫面（BossController 第一次被打倒時呼叫）</summary>
    public static void Play(float seconds)
    {
        if (IsShowing) return;
        if (!Instance) Instance = FindAnyObjectByType<GameClearUI>();
        if (!Instance) Instance = new GameObject("GameClearUI (Auto)").AddComponent<GameClearUI>();
        if (!Instance.isActiveAndEnabled) return;
        IsShowing = true;
        Instance.StartCoroutine(Instance.Run(seconds));
    }

    /// <summary>秒數 → 12:34，超過一小時 → 1:02:34</summary>
    public static string FormatTime(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60:00}:{s % 60:00}";
    }

    IEnumerator Run(float seconds)
    {
        clearSeconds = seconds;
        shownSeconds = 0f;
        yield return Wait(startDelay);
        // 正在展示別的魚、或玩家剛好死亡 / 被傳回岸上 → 等畫面恢復
        while (FirstCatchRevealController.IsRevealing || (PlayerHealth.Instance && PlayerHealth.Instance.IsBusy)) yield return null;

        var cam = Camera.main;
        if (!cam) { Debug.LogWarning("[GameClear] 找不到玩家相機，跳過通關畫面"); Cleanup(); yield break; }
        head = cam.transform;
        Build();
        RefreshText();
        SnapToHead();
        SfxManager.Play(clearSound, clearVolume);

        // 光線往左右拉開 → 面板上下展開
        yield return Tween(lineTime, t => SetOpen(EaseOut(t), 0f));
        yield return Tween(openTime, t => SetOpen(1f, EaseOut(t)));

        // 標題逐字出現
        titleText.alpha = 1f;
        for (int i = 1; i <= title.Length; i++) { titleText.maxVisibleCharacters = i; yield return Wait(titleCharTime); }
        titleText.maxVisibleCharacters = 99999;

        yield return Tween(0.3f, t => { subtitleText.alpha = t; timeText.alpha = t; divider.localScale = new Vector3(t, 1f, 1f); });
        yield return Tween(countUpTime, t => { shownSeconds = clearSeconds * EaseOut(t); RefreshTime(); });
        shownSeconds = clearSeconds;
        RefreshTime();
        yield return Wait(holdTime);

        // 收起來
        yield return Tween(0.2f, t => SetTextAlpha(1f - t));
        divider.localScale = Vector3.zero;
        yield return Tween(closeTime, t => SetOpen(1f, 1f - EaseOut(t)));
        yield return Tween(lineTime, t => SetOpen(1f - EaseOut(t), 0f));
        Cleanup();
    }

    void Cleanup()
    {
        if (root) Destroy(root.gameObject);
        if (uiMat) Destroy(uiMat);
        root = null; uiMat = null;
        IsShowing = false;
    }

    // ── 建立畫面 ──────────────────────────────
    void Build()
    {
        var go = new GameObject("GameClearCanvas", typeof(RectTransform));
        root = go.transform;
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 600;   // 比 HUD（500）高、比死亡畫面（1000）低
        ((RectTransform)root).sizeDelta = new Vector2(W, H);
        root.localScale = Vector3.one * (panelWidth / W);

        // 不會被 Boss、島、雨擋住
        uiMat = new Material(Canvas.GetDefaultCanvasMaterial()) { renderQueue = 4000 };
        uiMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);

        panel = NewImage("Panel", panelColor, new Vector2(W, H));
        lineTop = NewImage("LineTop", lineColor, new Vector2(W, 5f));
        lineBottom = NewImage("LineBottom", lineColor, new Vector2(W, 5f));
        divider = NewImage("Divider", lineColor, new Vector2(560f, 2f));
        divider.anchoredPosition = new Vector2(0f, -52f);
        divider.localScale = Vector3.zero;

        titleText = NewText("Title", 100f, 92f, 120f, titleColor, FontStyles.Bold);
        titleText.text = title;
        titleText.maxVisibleCharacters = 0;
        subtitleText = NewText("Subtitle", 4f, 60f, 84f, subtitleColor, FontStyles.Bold);
        timeText = NewText("Time", -112f, 46f, 70f, timeColor, FontStyles.Normal);
        SetTextAlpha(0f);
        SetOpen(0f, 0f);
    }

    RectTransform NewImage(string name, Color c, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root, false);
        var img = go.AddComponent<Image>();
        img.color = c;
        img.material = uiMat;
        img.raycastTarget = false;
        img.rectTransform.sizeDelta = size;
        return img.rectTransform;
    }

    TMP_Text NewText(string name, float y, float size, float height, Color c, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        var f = font ? font : PlayerHUD.SharedFont;
        if (f) t.font = f;
        t.rectTransform.sizeDelta = new Vector2(W - 100f, height);
        t.rectTransform.anchoredPosition = new Vector2(0f, y);
        t.alignment = TextAlignmentOptions.Center;
        t.fontStyle = style;
        t.color = c;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.enableAutoSizing = true;   // 字太長時自動縮小，不會超出面板
        t.fontSizeMin = 20f;
        t.fontSizeMax = size;
        t.fontMaterial.SetFloat("unity_GUIZTestMode", (float)CompareFunction.Always);   // fontMaterial 是複本
        t.fontMaterial.renderQueue = 4000;
        return t;
    }

    void SetOpen(float width01, float height01)
    {
        panel.localScale = new Vector3(width01, height01, 1f);
        lineTop.localScale = lineBottom.localScale = new Vector3(width01, 1f, 1f);
        lineTop.anchoredPosition = new Vector2(0f, H * 0.5f * height01);
        lineBottom.anchoredPosition = new Vector2(0f, -H * 0.5f * height01);
    }

    void SetTextAlpha(float a)
    {
        titleText.alpha = a;
        subtitleText.alpha = a;
        timeText.alpha = a;
    }

    // 顯示中切換語言也會更新
    void RefreshText()
    {
        if (!root) return;
        subtitleText.text = Loc.Get("clear_subtitle", "恭喜通關");
        RefreshTime();
    }

    void RefreshTime() => timeText.text = Loc.Format("clear_time", "通關時間  {0}", FormatTime(shownSeconds));

    // ── 跟著玩家 ──────────────────────────────
    Vector3 HeadForward()
    {
        Vector3 f = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        return f.sqrMagnitude > 0.001f ? f.normalized : facing;
    }

    void SnapToHead()
    {
        facing = Vector3.forward;
        facing = HeadForward();
        recentering = false;
        Place();
    }

    void Place()
    {
        root.position = head.position + facing * distance + Vector3.up * heightOffset;
        root.rotation = Quaternion.LookRotation(facing, Vector3.up);
    }

    void LateUpdate()
    {
        if (!root || !head) return;
        Vector3 want = HeadForward();
        float angle = Vector3.Angle(facing, want);
        if (angle > recenterAngle) recentering = true;
        else if (angle < 2f) recentering = false;
        if (recentering) facing = Vector3.Slerp(facing, want, 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime)).normalized;
        Place();
    }

    // ── 共用 ──────────────────────────────────
    static float EaseOut(float t) => 1f - Mathf.Pow(1f - t, 3f);

    static IEnumerator Wait(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime) yield return null;
    }

    static IEnumerator Tween(float duration, System.Action<float> step)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime) { step(t / duration); yield return null; }
        step(1f);
    }

    [ContextMenu("測試：播放通關畫面")]
    void TestPlay()
    {
        if (Application.isPlaying) Play(GameSaveManager.Instance ? GameSaveManager.Instance.Data.totalPlayTimeSeconds : 754f);
        else Debug.Log("[GameClear] 請在 Play 模式中測試");
    }
}
