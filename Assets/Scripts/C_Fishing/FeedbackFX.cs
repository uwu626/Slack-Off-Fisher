// ════════════════════════════════════════════════════════
// [C9｜魚叉與魚] FeedbackFX（打中 / 爆炸的畫面回饋）    資料夾：Scripts/C_Fishing
// 原本的 WaterSplashFX、FishHealthBar、BossHealthBar 已合併成這一支
//   1. 水花：炸彈爆炸（大）、魚跳出 / 落回水面（小）
//   2. 魚頭上的小血條：被打中後出現幾秒，一直面向玩家
//   3. 傷害數字「-5」：從被打的地方往上飄、淡出
//   4. Boss 頭上的名字 + 血條（名字跟著選單語言切換：章弒冥 / CHASM）
// 全部用程式產生，不需要美術素材
// 掛在哪：建議掛在場景的「遊戲系統」空物件上（和 GameManager 同一個），所有顏色、大小、數量都在 Inspector 調
//         沒掛的話第一次用到時會自動建立（物件名 FeedbackFX (Auto)），用預設值
// 上游：C3 Fish（受傷、跳躍）、C2 Projectile（炸彈）、C5 BossController（出場）
// ════════════════════════════════════════════════════════
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class FeedbackFX : MonoBehaviour
{
    [Header("水花")]
    public Color splashWaterColor = new Color(0.85f, 0.95f, 1f, 0.95f);
    public Color splashMistColor = new Color(1f, 1f, 1f, 0.45f);
    [Tooltip("大水花（amount = 1）的水滴 / 水霧 / 水圈粒子數，小水花照比例減少")]
    public int splashColumnCount = 140;
    public int splashMistCount = 25;
    public int splashRingCount = 70;
    [Tooltip("水柱：往上噴的速度（m/s）、水滴大小（公尺）、存在時間（秒）、噴射角度、重力")]
    public Vector2 splashColumnSpeed = new Vector2(5f, 11f);
    public Vector2 splashColumnSize = new Vector2(0.06f, 0.22f);
    public Vector2 splashColumnLife = new Vector2(1.0f, 1.8f);
    public float splashColumnAngle = 22f;
    public float splashColumnGravity = 1.2f;
    [Tooltip("水霧：擴散速度、大小、存在時間")]
    public Vector2 splashMistSpeed = new Vector2(0.5f, 2.5f);
    public Vector2 splashMistSize = new Vector2(0.8f, 1.6f);
    public Vector2 splashMistLife = new Vector2(1.0f, 1.6f);
    [Tooltip("水圈：往外擴散速度、大小、存在時間")]
    public Vector2 splashRingSpeed = new Vector2(3f, 5f);
    public Vector2 splashRingSize = new Vector2(0.15f, 0.35f);
    public Vector2 splashRingLife = new Vector2(0.6f, 1.0f);
    [Tooltip("水花存在幾秒後刪掉")]
    public float splashLifetime = 3f;

    [Header("魚頭上的血條")]
    [Tooltip("被打中後顯示幾秒")]
    public float fishBarShowTime = 2.5f;
    [Tooltip("血條寬、高（公尺）")]
    public Vector2 fishBarSize = new Vector2(0.6f, 0.08f);
    [Tooltip("在魚頭上方多高（公尺）")]
    public float fishBarHeight = 0.25f;
    public Color fishBarHighColor = new Color(0.35f, 0.9f, 0.4f);
    public Color fishBarLowColor = new Color(0.95f, 0.3f, 0.2f);
    public Color fishBarFrameColor = new Color(0f, 0f, 0f, 0.6f);

    [Header("傷害數字")]
    public bool showDamageNumbers = true;
    public Color damageColor = new Color(1f, 0.85f, 0.25f);
    [Tooltip("字的大小（TextMeshPro 3D 的字級，4 ≈ 40 公分高）")]
    public float damageFontSize = 4f;
    [Tooltip("往上飄多高、飄幾秒")]
    public float damageRise = 0.8f;
    public float damageDuration = 1f;
    [Tooltip("出現時彈跳放大到幾倍")]
    public float damagePopScale = 1.4f;

    [Header("Boss 頭上的名字和血條")]
    public Color bossNameColor = new Color(1f, 0.82f, 0.35f);
    public float bossNameFontSize = 32f;
    public Color bossFillColor = new Color(0.85f, 0.15f, 0.15f);
    public Color bossTrailColor = new Color(1f, 1f, 1f, 0.75f);
    public Color bossFrameColor = new Color(0f, 0f, 0f, 0.65f);
    [Tooltip("血條寬度範圍（公尺）：會依 Boss 大小自動算，限制在這個範圍內")]
    public Vector2 bossBarWidthRange = new Vector2(2f, 6f);
    [Tooltip("在 Boss 頭頂上方多高（公尺）")]
    public float bossBarHeight = 0.8f;
    [Tooltip("Boss 被打倒後血條淡出花幾秒")]
    public float bossBarFadeTime = 1.4f;
    [Tooltip("Boss 離玩家超過這個距離（公尺），名字和血條會跟著放大，遠遠的也看得清楚；0 = 不放大")]
    public float bossBarReferenceDistance = 15f;

    static FeedbackFX s_Instance;
    static Material s_ParticleMaterial;

    /// <summary>場景裡的 FeedbackFX；沒有就自動建一個（用預設值）</summary>
    public static FeedbackFX Instance
    {
        get
        {
            if (s_Instance) return s_Instance;
            s_Instance = FindAnyObjectByType<FeedbackFX>();
            if (!s_Instance)
            {
                s_Instance = new GameObject("FeedbackFX (Auto)").AddComponent<FeedbackFX>();
                GameManager.ReportAutoCreated("FeedbackFX");
            }
            return s_Instance;
        }
    }

    void Awake()
    {
        if (s_Instance && s_Instance != this) { Destroy(this); return; }
        s_Instance = this;
    }

    void OnDestroy()
    {
        if (s_Instance == this) s_Instance = null;
    }

    // ══════════ 1. 水花 ══════════

    /// <param name="size">範圍半邊長（公尺），水花大小會跟著放大</param>
    /// <param name="amount">0~1：粒子數量與速度的比例（炸彈 1、魚跳水 0.3 左右）</param>
    public static void Splash(Vector3 surfacePoint, float size, float amount = 1f) => Instance.SpawnSplash(surfacePoint, size, amount);

    void SpawnSplash(Vector3 surfacePoint, float size, float amount)
    {
        amount = Mathf.Clamp(amount, 0.05f, 1f);
        float s = Mathf.Clamp(size, 0.2f, 4f) * Mathf.Lerp(0.5f, 1f, amount);
        var root = new GameObject("WaterSplash");
        root.transform.position = surfacePoint;

        // 水柱：往上噴，受重力掉回來
        Burst(root.transform, "Column", Mathf.Max(8, (int)(splashColumnCount * amount)), splashColumnSpeed * Mathf.Sqrt(s),
              splashColumnSize * s, splashColumnLife, splashColumnGravity, splashWaterColor, splashColumnAngle, false, false);
        // 水霧：中間一團慢慢變大、變淡
        Burst(root.transform, "Mist", Mathf.Max(3, (int)(splashMistCount * amount)), splashMistSpeed,
              splashMistSize * s, splashMistLife, -0.05f, splashMistColor, 60f, false, true);
        // 水圈：沿海面往外擴散
        Burst(root.transform, "Ring", Mathf.Max(8, (int)(splashRingCount * amount)), splashRingSpeed * Mathf.Sqrt(s),
              splashRingSize * s, splashRingLife, 0.6f, splashWaterColor, 0f, true, false);

        Destroy(root, splashLifetime);
    }

    static void Burst(Transform parent, string name, int count, Vector2 speed, Vector2 size, Vector2 life,
                      float gravity, Color color, float coneAngle, bool ring, bool grow)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localRotation = ring ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.Euler(-90f, 0f, 0f);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startColor = color;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = count;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        if (ring)
        {
            shape.shapeType = ParticleSystemShapeType.Circle;   // Circle 在 XY 平面，上面轉成水平
            shape.radius = 0.3f;
            shape.radiusThickness = 0f;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = 0.25f;
        }

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                  new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(color.a, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = grow
            ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f))
            : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ParticleMaterial();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        ps.Play();
    }

    // 圓形、邊緣柔和的水滴貼圖（程式畫的）
    static Material ParticleMaterial()
    {
        if (s_ParticleMaterial) return s_ParticleMaterial;
        const int N = 64;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (3f - 2f * a);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        var shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("UI/Default");
        s_ParticleMaterial = new Material(shader) { mainTexture = tex };
        return s_ParticleMaterial;
    }

    // ══════════ 2. 魚頭上的血條 ══════════

    /// <summary>魚被打中時呼叫：顯示 / 更新頭上的血條</summary>
    public static WorldHealthBar ShowFishHealth(WorldHealthBar existing, Fish fish, int hp, int max)
    {
        var fx = Instance;
        var bar = existing;
        if (!bar)
        {
            bar = WorldHealthBar.Create("FishHealthBar", fx.fishBarSize * 100f, fx.fishBarFrameColor,
                                        fx.fishBarHighColor, Color.clear, null);
            bar.Follow(() => fish ? fish.HeadPosition() + Vector3.up * fx.fishBarHeight : (Vector3?)null);
        }
        float r = max > 0 ? Mathf.Clamp01(hp / (float)max) : 0f;
        bar.SetFillColor(Color.Lerp(fx.fishBarLowColor, fx.fishBarHighColor, r));
        bar.SetHealth(hp, max, false);
        bar.ShowFor(fx.fishBarShowTime);
        return bar;
    }

    // ══════════ 3. 傷害數字 ══════════

    public static void DamageNumber(Vector3 position, int amount)
    {
        var fx = Instance;
        if (!fx.showDamageNumbers) return;
        var go = new GameObject("DamagePopup");
        go.transform.position = position + Vector3.up * 0.15f;
        var t = go.AddComponent<TextMeshPro>();
        var font = PlayerHUD.SharedFont;
        if (font) t.font = font;
        t.text = $"-{amount}";
        t.fontSize = fx.damageFontSize;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = fx.damageColor;
        t.outlineWidth = 0.2f;
        t.outlineColor = Color.black;
        t.rectTransform.sizeDelta = new Vector2(3f, 1f);
        fx.StartCoroutine(fx.DamagePopupMotion(t));
    }

    // 往上飄，先放大再縮回，最後淡出
    IEnumerator DamagePopupMotion(TextMeshPro text)
    {
        Transform tr = text.transform;
        Vector3 start = tr.position;
        float dur = Mathf.Max(0.1f, damageDuration);
        for (float t = 0f; t < 1f; t += Time.deltaTime / dur)
        {
            if (!text) yield break;
            tr.position = start + Vector3.up * (damageRise * t);
            float pop = t < 0.15f ? Mathf.Lerp(0.6f, damagePopScale, t / 0.15f) : Mathf.Lerp(damagePopScale, 1f, (t - 0.15f) / 0.85f);
            tr.localScale = Vector3.one * pop;
            text.alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
            WorldHealthBar.Billboard(tr);
            yield return null;
        }
        if (text) Destroy(text.gameObject);
    }

    // ══════════ 4. Boss 頭上的名字 + 血條 ══════════

    /// <param name="topOffset">Boss 頭頂比根物件高多少（公尺）</param>
    public static WorldHealthBar CreateBossBar(BossController boss, float topOffset, float bossWidth)
    {
        var fx = Instance;
        float w = Mathf.Clamp(bossWidth * 0.8f, fx.bossBarWidthRange.x, fx.bossBarWidthRange.y) * 100f;
        var bar = WorldHealthBar.Create("BossHealthBar", new Vector2(w, 22f), fx.bossFrameColor, fx.bossFillColor,
                                        fx.bossTrailColor, PlayerHUD.SharedFont);
        bar.SetName(BossName, fx.bossNameColor, fx.bossNameFontSize);
        bar.scaleReferenceDistance = fx.bossBarReferenceDistance;
        bar.Follow(() => boss ? boss.transform.position + Vector3.up * (topOffset + fx.bossBarHeight) : (Vector3?)null);
        boss.OnHealthChanged += (hp, max) => { if (bar) bar.SetHealth(hp, max, true); };
        System.Action<BossController> onDefeated = b => { if (b == boss && bar) bar.FadeOut(fx.bossBarFadeTime); };
        BossController.OnBossDefeated += onDefeated;
        bar.OnDestroyed += () => BossController.OnBossDefeated -= onDefeated;
        bar.SetHealth(boss.CurrentHp, boss.maxHp, true);
        return bar;
    }

    static string BossName()
    {
        var catalog = WeaponCatalog.Load();
        return catalog && catalog.bossSpecies ? Loc.FishName(catalog.bossSpecies) : "Boss";
    }
}

// ════════════════════════════════════════════════════════
// WorldHealthBar：浮在世界裡、一直面向玩家的血條（魚、Boss 共用）— 程式自動建立，不用掛
//   可選：名字（跟著語言切換）、白色殘影、目前 / 最大數字
// ════════════════════════════════════════════════════════
public class WorldHealthBar : MonoBehaviour
{
    System.Func<Vector3?> follow;
    System.Func<string> nameSource;
    RectTransform fillRect, trailRect;
    Image fillImg;
    TMP_Text nameText, hpText;
    CanvasGroup group;
    float ratio = 1f, trail = 1f;
    float hideAt = float.MaxValue;
    float fadeSpeed;
    bool hasTrail;

    /// <param name="size">血條大小（公分）</param>
    public static WorldHealthBar Create(string name, Vector2 size, Color frame, Color fill, Color trailColor, TMP_FontAsset font)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var bar = go.AddComponent<WorldHealthBar>();
        bar.Build(size, frame, fill, trailColor, font);
        return bar;
    }

    void Build(Vector2 size, Color frame, Color fill, Color trailColor, TMP_FontAsset font)
    {
        transform.localScale = Vector3.one * 0.01f;   // 1 單位 = 1 cm
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 450;
        ((RectTransform)transform).sizeDelta = new Vector2(size.x, size.y + 40f);
        group = gameObject.AddComponent<CanvasGroup>();

        var frameImg = NewImage(transform, "Frame", frame);
        var fr = frameImg.rectTransform;
        fr.sizeDelta = size;
        fr.anchoredPosition = Vector2.zero;

        hasTrail = trailColor.a > 0f;
        if (hasTrail)
        {
            trailRect = NewImage(frameImg.transform, "Trail", trailColor).rectTransform;
            SetBar(trailRect, 1f);
        }
        fillImg = NewImage(frameImg.transform, "Fill", fill);
        fillRect = fillImg.rectTransform;
        SetBar(fillRect, 1f);

        if (font)
        {
            hpText = NewText(frameImg.transform, font, Mathf.Max(8f, size.y * 0.75f), Color.white, Vector2.zero, size);
            hpText.gameObject.SetActive(false);
        }
        nameFont = font;
        nameOffsetY = size.y * 0.5f + 20f;
    }

    TMP_FontAsset nameFont;
    float nameOffsetY;

    public void Follow(System.Func<Vector3?> target) { follow = target; LateUpdate(); }

    public void SetName(System.Func<string> source, Color color, float fontSize)
    {
        nameSource = source;
        if (!nameText)
        {
            float w = ((RectTransform)transform).sizeDelta.x * 1.5f;
            nameText = NewText(transform, nameFont, fontSize, color, new Vector2(0f, nameOffsetY), new Vector2(w, fontSize + 8f));
            nameText.fontStyle = FontStyles.Bold;
            nameText.outlineWidth = 0.2f;
            nameText.outlineColor = Color.black;
            SettingsManager.OnLanguageChanged += RefreshName;
        }
        RefreshName();
    }

    void RefreshName()
    {
        if (nameText && nameSource != null) nameText.text = nameSource();
    }

    public event System.Action OnDestroyed;

    /// <summary>大於 0：離相機超過這個距離就等比例放大（看起來大小不變）</summary>
    public float scaleReferenceDistance;

    void OnDestroy()
    {
        SettingsManager.OnLanguageChanged -= RefreshName;
        OnDestroyed?.Invoke();
    }

    public void SetFillColor(Color c) { if (fillImg) fillImg.color = c; }

    public void SetHealth(int hp, int max, bool showNumbers)
    {
        ratio = max > 0 ? Mathf.Clamp01(hp / (float)max) : 0f;
        if (!hasTrail) trail = ratio;
        SetBar(fillRect, ratio);
        if (hpText)
        {
            hpText.gameObject.SetActive(showNumbers);
            hpText.text = $"{Mathf.Max(0, hp)} / {max}";
        }
    }

    /// <summary>顯示幾秒後淡出（魚用）</summary>
    public void ShowFor(float seconds)
    {
        group.alpha = 1f;
        fadeSpeed = 3f;
        hideAt = Time.time + seconds;
    }

    /// <summary>現在開始淡出（Boss 被打倒）</summary>
    public void FadeOut(float seconds)
    {
        fadeSpeed = 1f / Mathf.Max(0.05f, seconds);
        hideAt = Time.time;
    }

    void LateUpdate()
    {
        Vector3? pos = follow?.Invoke();
        if (pos == null) { Destroy(gameObject); return; }
        transform.position = pos.Value;
        Billboard(transform);
        if (scaleReferenceDistance > 0f && Camera.main)
        {
            float d = Vector3.Distance(Camera.main.transform.position, transform.position);
            transform.localScale = Vector3.one * (0.01f * Mathf.Max(1f, d / scaleReferenceDistance));
        }

        if (hasTrail)
        {
            trail = trail > ratio ? Mathf.MoveTowards(trail, ratio, 0.5f * Time.deltaTime) : ratio;
            SetBar(trailRect, trail);
        }
        if (Time.time > hideAt && group.alpha > 0f)
            group.alpha = Mathf.MoveTowards(group.alpha, 0f, Time.deltaTime * fadeSpeed);
    }

    public static void Billboard(Transform t)
    {
        var cam = Camera.main;
        if (!cam) return;
        Vector3 dir = t.position - cam.transform.position;
        if (dir.sqrMagnitude > 0.0001f) t.rotation = Quaternion.LookRotation(dir, Vector3.up);
    }

    static void SetBar(RectTransform r, float v)
    {
        if (!r) return;
        r.anchorMin = Vector2.zero;
        r.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
        r.offsetMin = new Vector2(1.5f, 1.5f);
        r.offsetMax = new Vector2(-1.5f, -1.5f);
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

    static TMP_Text NewText(Transform parent, TMP_FontAsset font, float size, Color c, Vector2 pos, Vector2 box)
    {
        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchoredPosition = pos;
        r.sizeDelta = box;
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font) t.font = font;
        t.fontSize = size;
        t.color = c;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        return t;
    }
}
