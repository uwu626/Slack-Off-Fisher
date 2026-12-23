// ════════════════════════════════════════════════════════
// [A5c｜全域管理] WeatherController    資料夾：Scripts/A_Global
// 用途：Boss 戰天氣。Boss 出現 → 晴天轉暴風雨（天空換成暴風雨、變暗、起霧、下大雨、打雷）
//       Boss 被打倒 → 慢慢回到晴天，所有數值還原成場景原本的樣子
// 掛在哪：場景裡建一個空物件（例如叫 Weather），加上這支腳本
// 怎麼觸發：聽 C5 BossController 的 OnBossSpawned / OnBossDefeated（F5 / F6 開發鍵也會觸發）
//           不想叫 Boss 也能測：Play 中在這個元件右上角 ⋮ 選「測試：開始暴風雨」「測試：結束暴風雨」
// 天空轉換：天空先變暗 → 在最暗的那一刻換成另一張天空（同時打一道閃電蓋過去）→ 再亮回來
// 雨：程式自己產生粒子系統，跟著玩家的頭走（只有位置跟著，雨一直是往下落的）
// 不會改到任何素材檔：天空材質在執行時複製一份來調，停止 Play 後一切照舊
// ⚠ 霧要在打包後的 Quest 上有效：Project Settings > Graphics > Fog Modes 改成 Custom，勾 Exponential Squared
// ════════════════════════════════════════════════════════
using System.Collections;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;

public class WeatherController : MonoBehaviour
{
    [Header("天空")]
    [Tooltip("晴天的天空材質，空白 = 用場景現在的天空（Lighting 視窗裡設定的那個）")]
    public Material sunnySky;
    [Tooltip("暴風雨的天空材質，拖 SkySeries Freebie/DarkStorm.mat")]
    public Material stormSky;
    [Tooltip("暴風雨天空的亮度（材質的 Exposure）")]
    [Range(0f, 2f)] public float stormSkyExposure = 0.42f;
    [Tooltip("轉換到一半時天空暗到多少（換天空就藏在這一刻）")]
    [Range(0f, 1f)] public float transitionDipExposure = 0.15f;
    [Tooltip("暴風雨時天空每秒轉幾度，看起來像雲被風吹著走；0 = 不轉")]
    public float stormSkyRotateSpeed = 0.8f;
    [Tooltip("晴天的雲飄多快（度/秒）：1 = 看得出在飄（6 分鐘繞一圈），0 = 不動")]
    public float sunnyCloudSpeed = 1f;
    [Tooltip("勾選：雲在飄、太陽固定不動（用 SOFDriftingSky 這個 Shader）。不勾：整片天空連太陽一起轉")]
    public bool keepSunStill = true;
    [Tooltip("勾選：把太陽畫在 Directional Light 照過來的方向，跟影子一致；不勾：畫在天空圖原本的位置")]
    public bool alignSunWithLight = false;

    [Header("轉換時間（秒）")]
    public float stormInTime = 5f;
    public float stormOutTime = 8f;

    [Header("暴風雨時的光線（倍率 = 原本的幾倍）")]
    [Tooltip("太陽，空白 = 自動用 Lighting 視窗設定的 Sun（場景裡的 Directional Light）")]
    public Light sun;
    [Range(0f, 1f)] public float stormSunIntensityScale = 0.12f;
    public Color stormSunColor = new Color(0.55f, 0.62f, 0.72f);
    [Tooltip("環境光亮度（晴天的幾倍）。環境光會跟著暴風雨程度每一幀平滑變化，不會一格一格跳")]
    [Range(0f, 1.5f)] public float stormAmbientLevel = 0.3f;
    [Tooltip("環境光的色調（偏冷的灰藍色比較有暴風雨感）")]
    public Color stormAmbientTint = new Color(0.68f, 0.78f, 0.92f);
    [Range(0f, 1f)] public float stormReflectionScale = 0.15f;

    [Header("海面")]
    [Tooltip("暴風雨時海水的顏色（晴天是亮藍色，暴風雨轉成深灰藍）")]
    public Color stormWaterColor = new Color(0.04f, 0.07f, 0.09f, 0.92f);
    [Tooltip("要變色的海面 Renderer，空白 = 自動找材質名稱有 Water 的物件")]
    public Renderer[] waterRenderers;

    [Header("霧")]
    public Color stormFogColor = new Color(0.13f, 0.15f, 0.17f);
    [Tooltip("霧的濃度（Exponential Squared）。0.02：20 公尺內清楚，60 公尺外（Boss 的位置）只剩模糊的輪廓")]
    [Range(0f, 0.08f)] public float stormFogDensity = 0.02f;

    [Header("霧幕（蓋掉海平線）")]
    [Tooltip("勾選 = 遠方一圈和霧同色的幕，把海平線和地平線附近的天空蓋掉（Unity 的霧不會影響天空盒，不加這個海平線會很明顯）")]
    public bool fogDome = true;
    [Tooltip("海平線以上幾度內完全是霧的顏色")]
    [Range(0f, 30f)] public float fogDomeSolidUpTo = 6f;
    [Tooltip("到幾度時完全淡出、看到天空")]
    [Range(5f, 90f)] public float fogDomeFadeTop = 40f;
    [Tooltip("閃電時霧變薄多少（0.35 = 濃度少 35%）：閃一下才看得清楚 Boss 的輪廓")]
    [Range(0f, 0.9f)] public float flashFogThinning = 0.35f;

    [Header("雨")]
    [Tooltip("雨滴用的材質，編輯器會自動填 Unity 內建的粒子材質，通常不用動")]
    public Material rainMaterial;
    public Color rainColor = new Color(0.8f, 0.85f, 0.92f, 0.7f);
    [Tooltip("每秒產生幾滴雨（Quest 建議 1500~3000）")]
    public float rainRate = 2600f;
    [Tooltip("雨下在玩家周圍多大的範圍（公尺，正方形邊長）。範圍越小，同樣雨量看起來越密")]
    public float rainArea = 26f;
    [Tooltip("雨從玩家頭上多高開始落下（公尺）")]
    public float rainHeight = 14f;
    public float rainSpeed = 30f;
    [Tooltip("雨絲寬度（公尺）")]
    public float rainDropWidth = 0.035f;
    [Tooltip("雨絲長度倍率（長度 ≈ 落下速度 × 這個值）")]
    public float rainStreakLength = 0.05f;
    [Tooltip("一條雨絲在畫面上最粗能佔多少（畫面高度的比例）。貼在眼前的雨滴不會變成一根粗白柱子")]
    [Range(0.001f, 0.5f)] public float rainMaxScreenSize = 0.5f;
    [Tooltip("風把雨吹斜（公尺/秒，往 X 方向）")]
    public float windStrength = 6f;
    [Tooltip("陣風：風力忽大忽小的幅度（公尺/秒），雨會一片一片地斜掃過來")]
    public float gustStrength = 5f;
    [Tooltip("陣風變化的快慢")]
    public float gustSpeed = 0.35f;

    [Header("遮雨（屋頂下不會下雨）")]
    [Tooltip("勾選 = 雨會被屋頂擋住：不管玩家在屋內還是屋外看，屋頂底下都不會下雨；玩家頭上有屋頂時雨聲也會變悶")]
    public bool shelterFromRain = true;
    [Tooltip("量屋頂高度的格子大小（公尺）。越小屋簷邊緣越準，但射線越多")]
    [Range(0.25f, 2f)] public float roofCellSize = 0.5f;
    [Tooltip("每幀最多打幾條射線量屋頂（分散在很多幀做，不會卡）")]
    public int roofRaysPerFrame = 150;
    [Tooltip("躲在屋頂下時雨聲變悶的程度（Hz，越小越悶）")]
    [Range(500f, 22000f)] public float shelteredRainCutoff = 1800f;

    [Header("海面水花")]
    [Tooltip("雨打在海面上濺起的水花，每秒幾個；0 = 不要")]
    public float splashRate = 700f;
    [Tooltip("水花最大有多大（公尺）")]
    public float splashSize = 0.35f;
    public Color splashColor = new Color(0.85f, 0.9f, 0.95f, 0.55f);

    [Header("遠方雨幕（電影感：遠處一片一片的雨牆，被霧吃進去）")]
    [Tooltip("同時大概有幾片雨幕；0 = 不要（預設關掉）")]
    public int curtainCount = 0;
    [Tooltip("雨幕離玩家多遠（最近 / 最遠，公尺）")]
    public Vector2 curtainDistance = new Vector2(35f, 65f);
    [Tooltip("一片雨幕的寬 / 高（公尺）")]
    public Vector2 curtainSize = new Vector2(30f, 45f);
    public Color curtainColor = new Color(0.75f, 0.8f, 0.88f, 0.32f);

    [Header("海面濃霧（低低地貼著海面飄，Boss 從霧裡冒出來）")]
    [Tooltip("同時大概有幾團霧；0 = 不要。Quest 掉幀先調這個")]
    public int mistCount = 18;
    [Tooltip("霧團離玩家多遠（最近 / 最遠，公尺）")]
    public Vector2 mistDistance = new Vector2(8f, 55f);
    [Tooltip("一團霧多大（最小 / 最大，公尺）")]
    public Vector2 mistSize = new Vector2(14f, 32f);
    [Tooltip("霧團中心在海面上多高（最低 / 最高，公尺）。低一點 = 貼著海面，Boss 的頭會露在霧上面")]
    public Vector2 mistHeight = new Vector2(1f, 5f);
    public Color mistColor = new Color(0.26f, 0.29f, 0.32f, 0.32f);
    [Tooltip("一團霧存在幾秒（慢慢淡入、飄、淡出）")]
    public float mistLife = 14f;

    [Header("打雷")]
    [Tooltip("兩次打雷之間隔幾秒（最短 / 最長，隨機）")]
    public Vector2 lightningInterval = new Vector2(4f, 10f);
    [Tooltip("閃電時太陽光額外加多少強度。VR 裡太亮很刺眼，建議 1~2.5")]
    [Range(0f, 5f)] public float flashSunBoost = 1.8f;
    [Tooltip("閃電時天空亮到多少（Exposure）")]
    [Range(0f, 4f)] public float flashSkyExposure = 2f;
    [Tooltip("（舊欄位，已不用）雷聲延遲改成依閃電距離 ÷ 音速自動算")]
    public Vector2 thunderDelay = new Vector2(0.3f, 1.8f);
    [Tooltip("看得到閃電本體（打到海面的那一條）的機率；其他是遠方雲裡的閃光，只有天空亮、雷聲比較晚比較小")]
    [Range(0f, 1f)] public float visibleBoltChance = 0.6f;
    [Tooltip("看得到的閃電打在多遠（公尺）。太遠會被霧吃掉")]
    public Vector2 boltDistance = new Vector2(45f, 110f);
    public Color boltColor = new Color(0.85f, 0.9f, 1f, 1f);
    [Tooltip("閃電粗細（公尺）")]
    public float boltWidth = 0.9f;

    [Header("音效（晚點再拖進來，空白也能跑）")]
    [Tooltip("雷聲，可以放好幾個，每次隨機挑一個")]
    public AudioClip[] thunderSounds;
    [Range(0f, 1f)] public float thunderVolume = 1f;
    [Tooltip("雨聲（要能無縫循環的）")]
    public AudioClip rainLoop;
    [Range(0f, 1f)] public float rainLoopVolume = 0.6f;
    [Tooltip("拖 Main_Mixer 的 SFX 群組，才會跟設定頁的音效音量走")]
    public AudioMixerGroup output;

    // ── 狀態 ──
    public bool IsStormy { get; private set; }
    float storm;                 // 0 = 晴天，1 = 暴風雨
    Coroutine transition, lightningLoop;

    // 場景原本的數值
    Material originalSkyAsset;
    float baseSunIntensity, baseAmbient, baseReflection;
    Color baseSunColor;
    bool baseFog;
    Color baseFogColor;
    FogMode baseFogMode;
    float baseFogDensity;

    // 執行時複製的天空材質（避免改到素材檔）
    Material sunnyInstance, stormInstance, currentSky;
    float sunnyBaseExposure = 1f, sunnyRotation, stormRotation;
    float flash;                 // 閃電亮度 0~1

    // 環境光：晴天的環境光（從晴天天空算出來的）→ 暴風雨版（調暗、偏冷），每幀依程度混合
    AmbientMode baseAmbientMode;
    SphericalHarmonicsL2 sunnyAmbient, stormAmbient;
    bool ambientReady;

    // 海面顏色
    static readonly int ColorId = Shader.PropertyToID("_Color");
    MaterialPropertyBlock waterBlock;
    Color[] waterBaseColors;

    ParticleSystem rain, splash, curtains;
    float curtainSpawn, mistSpawn;

    // 遮雨：把地圖切成一格一格，從天上往下打射線，記住每一格「最高的東西」多高，雨滴低於那個高度就清掉
    // 島不會動，每格只量一次；玩家走動時只補新進入範圍的格子（陣列循環使用）
    bool sheltered;
    float nextShelterCheck;
    float[] roofY;
    int[] roofCellX, roofCellZ;   // 這個位置目前存的是哪一格（對不上 = 還沒量）
    int roofN, roofScan;
    float roofCell;
    ParticleSystem.Particle[] rainBuffer;
    readonly RaycastHit[] shelterHits = new RaycastHit[16];
    AudioLowPassFilter rainLowPass;

    // 霧幕
    MeshRenderer domeRenderer;
    Material domeMaterial;
    Mesh domeMesh;
    ParticleSystem mist;
    Texture2D mistTex;
    LineRenderer bolt, boltBranch;
    bool boltVisible;
    float boltFlashScale = 1f;
    Texture2D dotTex, rippleTex, curtainTex;
    ParticleSystem.EmissionModule rainEmission, splashEmission;
    ParticleSystem.VelocityOverLifetimeModule rainVelocity;
    AudioSource rainSource, thunderSource;

    static readonly int ExposureId = Shader.PropertyToID("_Exposure");
    static readonly int RotationId = Shader.PropertyToID("_Rotation");
    static readonly int SunInTextureId = Shader.PropertyToID("_SunInTexture");
    static readonly int SunDirectionId = Shader.PropertyToID("_SunDirection");

#if UNITY_EDITOR
    void OnValidate()
    {
        // 自動填 Unity 內建的粒子材質（存在場景裡，打包時會一起帶進去）
        if (!rainMaterial)
            rainMaterial = UnityEditor.AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
    }
#endif

    void Awake()
    {
        if (!sun) sun = RenderSettings.sun;
        if (sun) { baseSunIntensity = sun.intensity; baseSunColor = sun.color; }
        baseAmbient = RenderSettings.ambientIntensity;
        baseReflection = RenderSettings.reflectionIntensity;
        baseFog = RenderSettings.fog;
        baseFogColor = RenderSettings.fogColor;
        baseFogMode = RenderSettings.fogMode;
        baseFogDensity = RenderSettings.fogDensity;

        originalSkyAsset = RenderSettings.skybox;
        if (!sunnySky) sunnySky = originalSkyAsset;
        if (sunnySky)
        {
            sunnyInstance = new Material(sunnySky);
            if (sunnyInstance.HasProperty(ExposureId)) sunnyBaseExposure = sunnyInstance.GetFloat(ExposureId);
            if (sunnyInstance.HasProperty(RotationId)) sunnyRotation = sunnyInstance.GetFloat(RotationId);
            SetupDriftingSky();
            SetSky(sunnyInstance);
        }
        if (stormSky) stormInstance = new Material(stormSky);
        else Debug.LogWarning("[Weather] 沒有指定暴風雨天空（Storm Sky），只會變暗、起霧、下雨，不會換天空");

        baseAmbientMode = RenderSettings.ambientMode;
        CollectWater();

        CreateRain();
        rainSource = CreateAudio("RainLoop", true);
        rainLowPass = rainSource.gameObject.AddComponent<AudioLowPassFilter>();
        rainLowPass.cutoffFrequency = 22000f;
        thunderSource = CreateAudio("Thunder", false);
        thunderSource.spatialBlend = 0.7f;   // 七成 3D：聽得出方向，又不會因為距離變太小聲
        thunderSource.minDistance = 50f;
        thunderSource.maxDistance = 500f;
        thunderSource.dopplerLevel = 0f;
        thunderSource.spread = 90f;
    }

    // 晴天天空換成「雲會飄、太陽不動」的 Shader（圖片、顏色、亮度照舊）；換不了就維持內建的，整片一起轉
    void SetupDriftingSky()
    {
        if (!keepSunStill || sunnyCloudSpeed == 0f || !sunnyInstance.HasProperty("_FrontTex")) return;
        var shader = Resources.Load<Shader>("SOFDriftingSky");
        if (!shader || !shader.isSupported)
        {
            Debug.LogWarning("[Weather] 找不到或不支援 Resources/SOFDriftingSky，晴天天空改成整片一起轉");
            return;
        }
        sunnyInstance.shader = shader;   // 同名的屬性（6 張圖、Tint、Exposure、Rotation）會保留
        Vector3 inTexture = ((Vector3)sunnyInstance.GetVector(SunInTextureId)).normalized;
        sunnyInstance.SetVector(SunInTextureId, inTexture);
        // 重新畫的太陽：預設放在天空圖原本的位置（含材質一開始的旋轉）
        Vector3 dir = Quaternion.Euler(0f, -sunnyRotation, 0f) * inTexture;
        if (alignSunWithLight && sun) dir = -sun.transform.forward;
        sunnyInstance.SetVector(SunDirectionId, dir.normalized);
    }

    // 晴天的環境光要等 Unity 從天空算完（呼叫 UpdateEnvironment 後的下一幀）才讀得到
    IEnumerator Start()
    {
        yield return null;
        yield return null;
        CaptureAmbient();
    }

    void CaptureAmbient()
    {
        sunnyAmbient = RenderSettings.ambientProbe;
        stormAmbient = sunnyAmbient * stormAmbientLevel;
        for (int c = 0; c < 9; c++)   // 每個色版乘上色調
        {
            stormAmbient[0, c] *= stormAmbientTint.r;
            stormAmbient[1, c] *= stormAmbientTint.g;
            stormAmbient[2, c] *= stormAmbientTint.b;
        }
        ambientReady = true;
    }

    void CollectWater()
    {
        if (waterRenderers == null || waterRenderers.Length == 0)
        {
            var list = new System.Collections.Generic.List<Renderer>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.sharedMaterial && r.sharedMaterial.name.Contains("Water") && r.sharedMaterial.HasProperty(ColorId)) list.Add(r);
            waterRenderers = list.ToArray();
        }
        waterBaseColors = new Color[waterRenderers.Length];
        for (int i = 0; i < waterRenderers.Length; i++)
            if (waterRenderers[i] && waterRenderers[i].sharedMaterial && waterRenderers[i].sharedMaterial.HasProperty(ColorId))
                waterBaseColors[i] = waterRenderers[i].sharedMaterial.GetColor(ColorId);
        waterBlock = new MaterialPropertyBlock();
    }

    void ApplyWater(float s)
    {
        if (waterRenderers == null) return;
        for (int i = 0; i < waterRenderers.Length; i++)
        {
            var r = waterRenderers[i];
            if (!r) continue;
            if (s <= 0.001f) { r.SetPropertyBlock(null); continue; }   // 晴天：拿掉覆蓋，回到材質原本的顏色
            r.GetPropertyBlock(waterBlock);
            waterBlock.SetColor(ColorId, Color.Lerp(waterBaseColors[i], stormWaterColor, s) * (1f + flash * 0.8f));
            r.SetPropertyBlock(waterBlock);
        }
    }

    void OnEnable()
    {
        BossController.OnBossSpawned += HandleBossSpawned;
        BossController.OnBossDefeated += HandleBossDefeated;
    }

    void OnDisable()
    {
        BossController.OnBossSpawned -= HandleBossSpawned;
        BossController.OnBossDefeated -= HandleBossDefeated;
    }

    void OnDestroy()
    {
        // 離開場景：還原 Lighting 設定，刪掉複製出來的材質
        flash = 0f;
        ApplyLighting(0f);
        RenderSettings.ambientMode = baseAmbientMode;
        if (ambientReady) RenderSettings.ambientProbe = sunnyAmbient;
        RenderSettings.fog = baseFog;
        if (originalSkyAsset) RenderSettings.skybox = originalSkyAsset;
        if (sunnyInstance) Destroy(sunnyInstance);
        if (dotTex) Destroy(dotTex);
        if (rippleTex) Destroy(rippleTex);
        if (curtainTex) Destroy(curtainTex);
        if (mistTex) Destroy(mistTex);
        if (domeMaterial) Destroy(domeMaterial);
        if (domeMesh) Destroy(domeMesh);
        if (stormInstance) Destroy(stormInstance);
    }

    void HandleBossSpawned(BossController boss) => StartStorm();
    void HandleBossDefeated(BossController boss) => EndStorm();

    // ── 對外 ──────────────────────────────────────

    [ContextMenu("套用：大暴雨建議數值（不會動到拖進來的素材）")]
    void ApplyHeavyStormPreset()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "大暴雨建議數值");
#endif
        // 昏暗、壓迫：天空、太陽、環境光都壓很低，平常幾乎看不清楚，靠閃電照亮
        stormSkyExposure = 0.42f;
        stormSunIntensityScale = 0.12f;
        stormSunColor = new Color(0.55f, 0.62f, 0.72f);
        stormAmbientLevel = 0.3f;
        stormAmbientTint = new Color(0.68f, 0.78f, 0.92f);
        stormReflectionScale = 0.15f;
        stormWaterColor = new Color(0.04f, 0.07f, 0.09f, 0.92f);
        flashSkyExposure = 1.6f; flashSunBoost = 2.2f;
        // 雨：維持之前看過、覺得 OK 的那一版
        rainColor = new Color(0.55f, 0.6f, 0.68f, 0.55f);   // 只把雨調暗，其他跟之前一樣（太亮的白雨絲會讓畫面變亮）
        rainRate = 2600f; rainArea = 26f; rainHeight = 14f; rainSpeed = 30f;
        rainDropWidth = 0.035f; rainStreakLength = 0.05f; rainMaxScreenSize = 0.5f;
        windStrength = 6f; gustStrength = 5f; gustSpeed = 0.35f;
        lightningInterval = new Vector2(4f, 10f);
        mistCount = 22; mistDistance = new Vector2(8f, 55f); mistSize = new Vector2(14f, 32f);
        mistHeight = new Vector2(1f, 5f); mistColor = new Color(0.26f, 0.29f, 0.32f, 0.38f); mistLife = 14f;
        stormFogColor = new Color(0.13f, 0.15f, 0.17f);
        stormFogDensity = 0.02f;
        fogDome = true; fogDomeSolidUpTo = 6f; fogDomeFadeTop = 40f; flashFogThinning = 0.35f;
        curtainCount = 0; curtainDistance = new Vector2(35f, 65f); curtainSize = new Vector2(30f, 45f);
        curtainColor = new Color(0.75f, 0.8f, 0.88f, 0.32f);
        visibleBoltChance = 0.6f; boltDistance = new Vector2(45f, 110f); boltWidth = 0.9f;
        splashRate = 700f; splashSize = 0.35f;
        splashColor = new Color(0.5f, 0.55f, 0.6f, 0.45f);
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
        Debug.Log("[Weather] 已套用大暴雨建議數值（Play 中改的話要停止再按一次 Play 才會生效）");
    }

    [ContextMenu("測試：開始暴風雨")]
    public void StartStorm()
    {
        if (IsStormy) return;
        IsStormy = true;
        Debug.Log("[Weather] 開始暴風雨");
        nextDiag = Time.time + 2f;
        testMode = !BossController.Active;
        Restart(ref transition, Transition(1f, stormInTime));
        Restart(ref lightningLoop, LightningLoop());
    }

    [ContextMenu("測試：結束暴風雨")]
    public void EndStorm()
    {
        if (!IsStormy) return;
        IsStormy = false;
        Debug.Log("[Weather] 結束暴風雨");
        testMode = false;
        if (lightningLoop != null) { StopCoroutine(lightningLoop); lightningLoop = null; }
        Restart(ref transition, Transition(0f, stormOutTime));
    }

    void Restart(ref Coroutine slot, IEnumerator routine)
    {
        if (slot != null) StopCoroutine(slot);
        slot = StartCoroutine(routine);
    }

    // ── 每幀 ──────────────────────────────────────

    void Update()
    {
        if (IsStormy && Time.time >= nextDiag) { nextDiag = Time.time + 4f; LogRainState(); }
        if (shelterFromRain && storm > 0.001f && Time.time >= nextShelterCheck)
        {
            nextShelterCheck = Time.time + 0.2f;
            UpdateShelter();
        }
        else if (storm <= 0.001f) sheltered = false;
        if (rainLowPass)   // 屋頂下雨聲變悶
        {
            float target = sheltered ? shelteredRainCutoff : 22000f;
            rainLowPass.cutoffFrequency = Mathf.Lerp(rainLowPass.cutoffFrequency, target, Time.deltaTime * 4f);
        }

        // 保險：Boss 不是被打倒而是直接消失時，也要放晴
        if (IsStormy && transition == null && !testMode && !BossController.Active) EndStorm();

        // 陣風：雨一片一片斜掃
        if (rain && storm > 0.001f)
        {
            float gust = (Mathf.PerlinNoise(Time.time * gustSpeed, 0.37f) - 0.5f) * 2f * gustStrength;
            float w = -(windStrength + gust);
            rainVelocity.x = new ParticleSystem.MinMaxCurve(w - 0.8f, w + 0.8f);
        }

        // 暴風雨天空慢慢轉
        if (stormInstance && currentSky == stormInstance && stormInstance.HasProperty(RotationId))
        {
            stormRotation = Mathf.Repeat(stormRotation + stormSkyRotateSpeed * Time.deltaTime, 360f);
            stormInstance.SetFloat(RotationId, stormRotation);
        }

        // 晴天：雲慢慢飄
        if (sunnyInstance && currentSky == sunnyInstance && sunnyInstance.HasProperty(RotationId))
        {
            sunnyRotation = Mathf.Repeat(sunnyRotation + sunnyCloudSpeed * Time.deltaTime, 360f);
            sunnyInstance.SetFloat(RotationId, sunnyRotation);
        }
    }

    // 右鍵選單測試時，場上沒有 Boss 也不要自動放晴
    bool testMode;

    // 診斷：暴風雨期間每 4 秒在 Console 印一次雨的狀態（找「雨不見了」這類問題用，Verbose Log 取消勾選就不印）
    [Header("除錯")]
    public bool verboseLog = true;
    float nextDiag;

    void LogRainState()
    {
        if (!verboseLog) return;
        var cam = Camera.main;
        if (!rain) { Debug.LogWarning("[Weather] 雨的粒子系統不見了（被刪掉？）"); return; }
        var r = rain.GetComponent<ParticleSystemRenderer>();
        Debug.Log($"[Weather] 雨：播放中={rain.isPlaying}、粒子={rain.particleCount}/{rain.main.maxParticles}、每秒={rainEmission.rateOverTime.constant:0}、" +
                  $"暴風雨程度={storm:0.00}、雨物件啟用={rain.gameObject.activeInHierarchy}、Renderer={(r ? r.enabled.ToString() : "無")}、" +
                  $"材質={(r && r.sharedMaterial ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name : "無")}、" +
                  $"雨的位置={rain.transform.position}、相機={(cam ? cam.name + " " + cam.transform.position : "找不到 Main Camera")}、" +
                  $"相機 Culling Mask 有雨的圖層={(cam ? ((cam.cullingMask & (1 << rain.gameObject.layer)) != 0).ToString() : "?")}");
    }

    void LateUpdate()
    {
        // 雨跟著玩家的頭（只跟位置）
        var cam = Camera.main;
        if (rain && cam)
        {
            Vector3 p = cam.transform.position;
            rain.transform.SetPositionAndRotation(p + Vector3.up * rainHeight, Quaternion.identity);
            // 雨被風往 -X 吹：雨的發射區往上風處偏一點，玩家頭上才不會缺雨
            rain.transform.position += Vector3.right * windStrength * (rainHeight / Mathf.Max(1f, rainSpeed));
        }
        if (splash && cam)
        {
            Vector3 p = cam.transform.position;
            splash.transform.position = new Vector3(p.x, SeaArea.WaterSurfaceY + 0.03f, p.z);
        }
        if (shelterFromRain && storm > 0.001f && cam)
        {
            UpdateRoofMap(cam);
            KillShelteredRain();
        }
        ApplyLighting(storm);
        UpdateFogDome(cam);
    }

    // ── 霧幕 ──────────────────────────────────────

    void UpdateFogDome(Camera cam)
    {
        if (!fogDome || !cam) { if (domeRenderer) domeRenderer.enabled = false; return; }
        if (!domeRenderer) CreateFogDome();
        if (!domeRenderer) return;
        bool on = storm > 0.001f;
        domeRenderer.enabled = on;
        if (!on) return;
        // 放在相機遠裁切面內側，跟著玩家走；比它近的東西（Boss、島）都會畫在霧幕前面
        float r = Mathf.Clamp(cam.farClipPlane * 0.85f, 100f, 900f);
        domeRenderer.transform.SetPositionAndRotation(cam.transform.position, Quaternion.identity);
        domeRenderer.transform.localScale = Vector3.one * r;
        Color c = RenderSettings.fogColor;   // 跟霧同色（閃電時一起變亮）
        c.a = storm;
        domeMaterial.color = c;
    }

    void CreateFogDome()
    {
        var sh = Shader.Find("Sprites/Default");   // 吃頂點顏色、不受霧影響、雙面
        if (!sh) { Debug.LogWarning("[Weather] 找不到 Sprites/Default，霧幕關閉"); fogDome = false; return; }
        domeMaterial = new Material(sh) { name = "FogDome", renderQueue = 2501 };   // 天空盒畫完之後、透明物件之前

        // 單位半徑的半球帶：從海平線下 30° 到頭頂附近，頂點 Alpha 由下往上淡出
        float[] elev = { -30f, -10f, 0f, fogDomeSolidUpTo, Mathf.Lerp(fogDomeSolidUpTo, fogDomeFadeTop, 0.33f),
                         Mathf.Lerp(fogDomeSolidUpTo, fogDomeFadeTop, 0.66f), fogDomeFadeTop, Mathf.Min(89f, fogDomeFadeTop + 15f) };
        const int seg = 48;
        int rows = elev.Length;
        var verts = new Vector3[rows * (seg + 1)];
        var cols = new Color[verts.Length];
        for (int j = 0; j < rows; j++)
        {
            float e = elev[j] * Mathf.Deg2Rad;
            float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(fogDomeSolidUpTo, fogDomeFadeTop, elev[j]));
            for (int i = 0; i <= seg; i++)
            {
                float t = i / (float)seg * Mathf.PI * 2f;
                verts[j * (seg + 1) + i] = new Vector3(Mathf.Cos(t) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Sin(t) * Mathf.Cos(e));
                cols[j * (seg + 1) + i] = new Color(1f, 1f, 1f, a);
            }
        }
        var tris = new int[(rows - 1) * seg * 6];
        int k = 0;
        for (int j = 0; j < rows - 1; j++)
            for (int i = 0; i < seg; i++)
            {
                int a0 = j * (seg + 1) + i, a1 = a0 + 1, b0 = a0 + seg + 1, b1 = b0 + 1;
                tris[k++] = a0; tris[k++] = b0; tris[k++] = a1;
                tris[k++] = a1; tris[k++] = b0; tris[k++] = b1;
            }
        domeMesh = new Mesh { name = "FogDome", vertices = verts, colors = cols, triangles = tris };
        domeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);

        var go = new GameObject("FogDome");
        go.transform.SetParent(transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = domeMesh;
        domeRenderer = go.AddComponent<MeshRenderer>();
        domeRenderer.sharedMaterial = domeMaterial;
        domeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        domeRenderer.receiveShadows = false;
        domeRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        domeRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        domeRenderer.enabled = false;
    }

    // ── 遮雨 ──────────────────────────────────────

    // 玩家頭上有沒有屋頂（只用來決定雨聲要不要變悶）
    void UpdateShelter()
    {
        var cam = Camera.main;
        sheltered = cam && rain && RoofAbove(cam.transform.position, cam.transform.root, out _);
    }

    static int Wrap(int v, int n) { v %= n; return v < 0 ? v + n : v; }

    // 補量玩家周圍還沒量過的格子，每幀最多 roofRaysPerFrame 條射線
    void UpdateRoofMap(Camera cam)
    {
        float cell = Mathf.Max(0.25f, roofCellSize);
        if (roofY == null || !Mathf.Approximately(cell, roofCell))
        {
            // 範圍 = 雨的發射區 + 雨滴落下途中被風吹走的距離
            float life = (rainHeight + 4f) / Mathf.Max(1f, rainSpeed);
            float half = rainArea * 0.5f + (Mathf.Abs(windStrength) + Mathf.Abs(gustStrength)) * life + 1f;
            roofCell = cell;
            roofN = Mathf.CeilToInt(half / cell) * 2 + 1;
            roofY = new float[roofN * roofN];
            roofCellX = new int[roofN * roofN];
            roofCellZ = new int[roofN * roofN];
            for (int i = 0; i < roofCellX.Length; i++) roofCellX[i] = int.MinValue;
            roofScan = 0;
        }

        Vector3 c = cam.transform.position;
        int cx = Mathf.FloorToInt(c.x / cell), cz = Mathf.FloorToInt(c.z / cell), h = roofN / 2;
        int total = roofN * roofN, rays = Mathf.Max(1, roofRaysPerFrame);
        for (int step = 0; step < total && rays > 0; step++)
        {
            int k = roofScan;
            roofScan = (roofScan + 1) % total;
            int ix = cx - h + k % roofN, iz = cz - h + k / roofN;
            int slot = Wrap(iz, roofN) * roofN + Wrap(ix, roofN);
            if (roofCellX[slot] == ix && roofCellZ[slot] == iz) continue;   // 量過了
            roofCellX[slot] = ix; roofCellZ[slot] = iz;
            roofY[slot] = TopSurface((ix + 0.5f) * cell, (iz + 0.5f) * cell, c.y, cam.transform.root);
            rays--;
        }
    }

    // 這個位置最高的固定物體（屋頂、地面）有多高；會動的東西（Boss、武器、魚）和玩家不算
    float TopSurface(float x, float z, float playerY, Transform player)
    {
        const float above = 60f;
        int count = Physics.RaycastNonAlloc(new Vector3(x, playerY + above, z), Vector3.down, shelterHits, above * 2f, ~0, QueryTriggerInteraction.Ignore);
        float top = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            var h = shelterHits[i];
            if (!h.collider || h.collider.attachedRigidbody || h.collider.transform.IsChildOf(player)) continue;
            if (h.point.y > top) top = h.point.y;
        }
        return top;
    }

    // 從 origin 往上打射線，找最近的「不是玩家自己」的實體碰撞體
    bool RoofAbove(Vector3 origin, Transform player, out float roofHeight)
    {
        roofHeight = 0f;
        int count = Physics.RaycastNonAlloc(origin, Vector3.up, shelterHits, rainHeight + 2f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var h = shelterHits[i];
            if (!h.collider || h.collider.transform.IsChildOf(player)) continue;
            if (h.distance < best) { best = h.distance; roofHeight = h.point.y; }
        }
        return best < float.MaxValue;
    }

    void KillShelteredRain()
    {
        if (!rain || roofY == null) return;
        int max = rain.main.maxParticles;
        if (rainBuffer == null || rainBuffer.Length < max) rainBuffer = new ParticleSystem.Particle[max];
        int count = rain.GetParticles(rainBuffer);
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            Vector3 p = rainBuffer[i].position;
            int ix = Mathf.FloorToInt(p.x / roofCell), iz = Mathf.FloorToInt(p.z / roofCell);
            int slot = Wrap(iz, roofN) * roofN + Wrap(ix, roofN);
            if (roofCellX[slot] != ix || roofCellZ[slot] != iz) continue;   // 這格還沒量
            if (p.y < roofY[slot])   // 已經穿過屋頂（或地面）→ 清掉
            {
                rainBuffer[i].remainingLifetime = 0f;
                changed = true;
            }
        }
        if (changed) rain.SetParticles(rainBuffer, count);
    }

    // ── 轉換 ──────────────────────────────────────

    IEnumerator Transition(float target, float duration)
    {
        float from = storm;
        Material fromSky = currentSky;
        Material toSky = target > 0.5f ? (stormInstance ? stormInstance : sunnyInstance) : sunnyInstance;
        float fromExposure = SkyBaseExposure(fromSky);
        float toExposure = SkyBaseExposure(toSky);
        bool swapped = fromSky == toSky;

        if (target > 0.5f && rain) rain.Play();
        if (target > 0.5f && splash) splash.Play();
        if (target > 0.5f && curtains) curtains.Play();
        if (target > 0.5f && mist) mist.Play();
        if (rainSource && rainLoop && !rainSource.isPlaying) { rainSource.clip = rainLoop; rainSource.Play(); }

        duration = Mathf.Max(0.01f, duration);
        for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
        {
            storm = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t));

            // 天空：前半段變暗，最暗時換天空，後半段亮回來
            if (t < 0.5f)
                SetExposure(fromSky, Mathf.Lerp(fromExposure, transitionDipExposure, t * 2f));
            else
            {
                if (!swapped)
                {
                    swapped = true;
                    SetExposure(fromSky, fromExposure);   // 換掉之前先還原，下次用才正常
                    SetSky(toSky);
                    if (target > 0.5f) StartCoroutine(Flash(true));   // 第一道閃電蓋過換天空的那一刻
                }
                SetExposure(toSky, Mathf.Lerp(transitionDipExposure, toExposure, (t - 0.5f) * 2f));
            }
            yield return null;
        }

        storm = target;
        if (!swapped) SetSky(toSky);
        SetExposure(toSky, toExposure);
        if (target < 0.5f)
        {
            if (rain) rain.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (splash) splash.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (curtains) curtains.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (mist) mist.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (rainSource) rainSource.Stop();
        }
        transition = null;
    }

    float SkyBaseExposure(Material m) => m == stormInstance ? stormSkyExposure : sunnyBaseExposure;

    void SetSky(Material m)
    {
        if (!m) return;
        currentSky = m;
        RenderSettings.skybox = m;
        // 只有第一次（遊戲開始）讓 Unity 從晴天天空算環境光；之後換天空不重算，
        // 環境光改由 ApplyLighting 每幀平滑混合，模型才不會在換天空那一刻突然變色
        if (!ambientReady) DynamicGI.UpdateEnvironment();
    }

    static void SetExposure(Material m, float value)
    {
        if (m && m.HasProperty(ExposureId)) m.SetFloat(ExposureId, value);
    }

    // 依暴風雨程度 0~1 套用光線、霧、雨量、雨聲；閃電另外疊上去
    void ApplyLighting(float s)
    {
        if (sun)
        {
            sun.intensity = Mathf.Lerp(baseSunIntensity, baseSunIntensity * stormSunIntensityScale, s) + flash * flashSunBoost;
            sun.color = Color.Lerp(baseSunColor, stormSunColor, s);
        }
        if (ambientReady)
        {
            if (s > 0.001f || flash > 0f)
            {
                // 晴天環境光 → 暴風雨環境光，每幀平滑混合；閃電時整體亮一下
                var probe = sunnyAmbient * (1f - s) + stormAmbient * s;
                if (flash > 0f) probe.AddAmbientLight(new Color(0.55f, 0.6f, 0.7f) * flash);
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.ambientProbe = probe;
            }
            else if (RenderSettings.ambientMode != baseAmbientMode)
            {
                RenderSettings.ambientMode = baseAmbientMode;
                RenderSettings.ambientProbe = sunnyAmbient;
            }
        }
        RenderSettings.ambientIntensity = baseAmbient;
        ApplyWater(s);
        RenderSettings.reflectionIntensity = Mathf.Lerp(baseReflection, baseReflection * stormReflectionScale, s);

        if (s > 0.001f)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(baseFog ? baseFogColor : stormFogColor, stormFogColor, s) * (1f + flash * 0.6f);
            RenderSettings.fogDensity = Mathf.Lerp(baseFog ? baseFogDensity : 0f, stormFogDensity, s) * (1f - flash * flashFogThinning);
        }
        else
        {
            RenderSettings.fog = baseFog;
            RenderSettings.fogMode = baseFogMode;
            RenderSettings.fogColor = baseFogColor;
            RenderSettings.fogDensity = baseFogDensity;
        }

        if (rain) rainEmission.rateOverTime = rainRate * s;
        if (splash) splashEmission.rateOverTime = splashRate * s;
        if (curtains && s > 0.001f)
        {
            // 雨幕自己算位置產生（玩家周圍一圈，比 Shape 好控制）
            curtainSpawn += curtainCount / 7f * s * Time.deltaTime;
            while (curtainSpawn >= 1f) { curtainSpawn -= 1f; EmitCurtain(); }
        }
        if (mist && s > 0.001f)
        {
            // 霧慢慢聚過來：暴風雨程度越高，產生得越快
            mistSpawn += mistCount / Mathf.Max(1f, mistLife) * s * Time.deltaTime;
            while (mistSpawn >= 1f) { mistSpawn -= 1f; EmitMist(); }
        }
        if (rainSource) rainSource.volume = rainLoopVolume * s;
    }

    // ── 打雷 ──────────────────────────────────────

    IEnumerator LightningLoop()
    {
        while (IsStormy)
        {
            yield return new WaitForSeconds(Random.Range(lightningInterval.x, lightningInterval.y));
            if (IsStormy && storm > 0.8f) StartCoroutine(Flash(Random.value < visibleBoltChance));
        }
    }

    IEnumerator Flash(bool withBolt = true)
    {
        // 方向：隨機，但偏向玩家前方（看得到的機會比較大）
        var cam = Camera.main;
        Vector3 origin = cam ? cam.transform.position : transform.position;
        Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        Vector3 dir = Quaternion.Euler(0f, Random.Range(-70f, 70f), 0f) * fwd;

        // 看得到的閃電：近（45~110 m），雷聲很快就到、很大聲
        // 雲裡的閃光：遠（300~900 m），只有天空亮，雷聲晚到、比較小聲
        float dist = withBolt ? Random.Range(boltDistance.x, boltDistance.y) : Random.Range(300f, 900f);
        boltFlashScale = withBolt ? 1f : Random.Range(0.35f, 0.6f);
        if (withBolt) BuildBolt(origin + dir * dist);

        // 閃爍節奏：亮 → 暗 → 亮 →（有時再一下）→ 慢慢退掉
        float skyBase = currentSky ? SkyBaseExposure(currentSky) : 1f;
        boltVisible = withBolt;
        float[] levels = Random.value < 0.5f ? new[] { 1f, 0.25f, 0.85f } : new[] { 1f, 0.2f, 0.9f, 0.3f, 0.7f };
        foreach (float lv in levels)
        {
            SetFlash(lv * boltFlashScale, skyBase);
            yield return new WaitForSeconds(Random.Range(0.04f, 0.08f));
        }
        boltVisible = false;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.4f)
        {
            SetFlash(Mathf.Lerp(0.7f, 0f, t) * boltFlashScale, skyBase);
            yield return null;
        }
        SetFlash(0f, skyBase);

        // 雷聲：距離 ÷ 音速（340 m/s），從閃電的方向傳來
        float delay = dist / 340f - 0.4f;   // 已經閃了大約 0.4 秒
        if (delay > 0f) yield return new WaitForSeconds(delay);
        PlayThunder(dir, withBolt ? 1f : Mathf.Lerp(0.8f, 0.45f, (dist - 300f) / 600f));
    }

    void SetFlash(float amount, float skyBase)
    {
        flash = amount;
        if (currentSky == stormInstance && transition == null)
            SetExposure(stormInstance, Mathf.Lerp(skyBase, flashSkyExposure, amount));
        bool show = boltVisible && amount > 0.5f;
        if (bolt) bolt.enabled = show;
        if (boltBranch) boltBranch.enabled = show && boltBranch.positionCount > 1;
    }

    // 從天上打到海面的鋸齒閃電（再加一條分岔）
    void BuildBolt(Vector3 groundPoint)
    {
        if (!bolt) return;
        float sea = SeaArea.WaterSurfaceY;
        Vector3 bottom = new Vector3(groundPoint.x, sea, groundPoint.z);
        Vector3 top = bottom + new Vector3(Random.Range(-15f, 15f), Random.Range(70f, 95f), Random.Range(-15f, 15f));
        const int segments = 18;
        var pts = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector3 p = Vector3.Lerp(top, bottom, t);
            if (i > 0 && i < segments)
                p += new Vector3(Random.Range(-1f, 1f), Random.Range(-0.3f, 0.3f), Random.Range(-1f, 1f)) * 3.5f;
            pts[i] = p;
        }
        bolt.positionCount = pts.Length;
        bolt.SetPositions(pts);

        // 分岔：從中段長出一小條
        int from = Random.Range(segments / 4, segments / 2);
        Vector3 bdir = (new Vector3(Random.Range(-1f, 1f), -1.2f, Random.Range(-1f, 1f))).normalized;
        var bp = new Vector3[7];
        bp[0] = pts[from];
        for (int i = 1; i < bp.Length; i++)
            bp[i] = bp[i - 1] + bdir * 4f + new Vector3(Random.Range(-1f, 1f), Random.Range(-0.5f, 0.5f), Random.Range(-1f, 1f)) * 2f;
        boltBranch.positionCount = bp.Length;
        boltBranch.SetPositions(bp);
    }

    void PlayThunder(Vector3 dir, float volumeScale)
    {
        if (thunderSounds == null || thunderSounds.Length == 0 || !thunderSource) return;
        var clip = thunderSounds[Random.Range(0, thunderSounds.Length)];
        if (!clip) return;
        // 音源放在閃電的方向（不放到真的那麼遠，不然聽不到）：轉頭時聽得出雷從哪邊來
        var cam = Camera.main;
        if (cam) thunderSource.transform.position = cam.transform.position + dir * 30f;
        thunderSource.pitch = Random.Range(0.9f, 1.05f);
        thunderSource.PlayOneShot(clip, thunderVolume * volumeScale);
    }

    // ── 產生雨和音源 ──────────────────────────────

    // ── 程式產生的貼圖（不用另外找素材）──────────

    // 柔和的圓點：拉長之後就是兩頭尖、邊緣柔的雨絲
    static Texture2D MakeDotTexture()
    {
        const int n = 32;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "RainDot" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Exp(-(dx * dx + dy * dy) * 5f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
        t.SetPixels32(px); t.Apply(false, true);
        return t;
    }

    // 水花：一圈細細的漣漪
    static Texture2D MakeRippleTexture()
    {
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "RainRipple" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.09f, 2f)) + 0.35f * Mathf.Exp(-r * r * 30f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
            }
        t.SetPixels32(px); t.Apply(false, true);
        return t;
    }

    // 雨幕：8 格動畫，每格是一片直條紋雨，一格一格往下移（無縫循環）
    const int CurtainFrames = 8;
    static Texture2D MakeCurtainTexture()
    {
        const int w = 128, h = 128;   // 一格的大小
        var t = new Texture2D(w, h * CurtainFrames, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "RainCurtain" };
        var px = new Color32[w * h * CurtainFrames];
        var rnd = new System.Random(7);
        // 每一欄一條雨線：亮度、週期（h 的整數分之一，才能無縫循環）、相位、線段長度
        var bright = new float[w]; var period = new int[w]; var phase = new float[w]; var duty = new float[w];
        for (int x = 0; x < w; x++)
        {
            bright[x] = (float)rnd.NextDouble();
            period[x] = h / (1 + rnd.Next(3));            // h、h/2、h/3
            phase[x] = (float)rnd.NextDouble() * h;
            duty[x] = 0.35f + 0.5f * (float)rnd.NextDouble();
        }
        for (int f = 0; f < CurtainFrames; f++)
        {
            int rowBase = (CurtainFrames - 1 - f) * h;      // 第 0 格在貼圖最上面
            float shift = f * (h / (float)CurtainFrames);
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                float vEnv = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v * 4f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - v) * 2.5f));
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)(w - 1);
                    float uEnv = Mathf.Sin(u * Mathf.PI);                      // 左右兩邊淡出
                    float density = 0.55f + 0.45f * Mathf.Sin(u * 9.3f + 1.7f) * Mathf.Sin(u * 4.1f);   // 一片一片濃淡不均
                    float pos = Mathf.Repeat(y + shift + phase[x], period[x]) / period[x];
                    float streak = pos < duty[x] ? Mathf.Sin(pos / duty[x] * Mathf.PI) : 0f;
                    float a = streak * (0.25f + 0.75f * bright[x]) * vEnv * uEnv * Mathf.Clamp01(density);
                    px[(rowBase + y) * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            }
        }
        t.SetPixels32(px); t.Apply(false, true);
        return t;
    }

    // 霧團：雲狀的雜訊（幾層 Perlin 疊起來），邊緣柔和地淡出
    static Texture2D MakeMistTexture()
    {
        const int n = 128;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "StormMist" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                float dx = u * 2f - 1f, dy = v * 2f - 1f;
                float r2 = dx * dx + dy * dy;
                float fall = Mathf.Clamp01(1f - r2);
                fall *= fall;                                  // 越靠邊越淡
                float noise = 0f, amp = 0.55f, freq = 3f;
                for (int o = 0; o < 4; o++)
                {
                    noise += Mathf.PerlinNoise(u * freq + 11.3f, v * freq + 4.7f) * amp;
                    amp *= 0.5f; freq *= 2.1f;
                }
                float a = Mathf.Clamp01((noise - 0.25f) * 1.6f) * fall;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        t.SetPixels32(px); t.Apply(false, true);
        return t;
    }

    void CreateMist()
    {
        var go = new GameObject("StormMist");
        go.transform.SetParent(transform, false);
        mist = go.AddComponent<ParticleSystem>();
        mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = mist.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(mistLife * 0.8f, mistLife * 1.2f);
        main.startSpeed = 0f;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);   // 每團轉不同角度，看起來不會一模一樣
        main.startColor = mistColor;
        main.maxParticles = Mathf.Max(1, Mathf.CeilToInt(mistCount * 1.5f));

        var emission = mist.emission;
        emission.enabled = false;   // 由 EmitMist 自己產生
        var shape = mist.shape;
        shape.enabled = false;

        // 跟著風慢慢飄、慢慢轉
        var vel = mist.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-windStrength * 0.35f, -windStrength * 0.15f);
        vel.y = new ParticleSystem.MinMaxCurve(0f, 0.15f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        var rot = mist.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);

        // 慢慢變大、淡入 → 停留 → 淡出
        var size = mist.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.8f, 1f, 1.15f));
        var col = mist.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 3f;   // 靠很近的霧團也照樣顯示（預設 0.5 會被縮小）
        var m = MakeParticleMaterial(mistTex, "StormMist");
        if (m) r.sharedMaterial = m;
    }

    // 在玩家周圍 mistDistance 的範圍裡放一團霧（貼著海面）
    void EmitMist()
    {
        var cam = Camera.main;
        if (!cam) return;
        Vector3 c = cam.transform.position;
        float a = Random.Range(0f, Mathf.PI * 2f);
        float d = Random.Range(mistDistance.x, mistDistance.y);
        var ep = new ParticleSystem.EmitParams
        {
            position = new Vector3(c.x + Mathf.Cos(a) * d, SeaArea.WaterSurfaceY + Random.Range(mistHeight.x, mistHeight.y), c.z + Mathf.Sin(a) * d),
            applyShapeToPosition = false,
            startSize = Random.Range(mistSize.x, mistSize.y),
        };
        mist.Emit(ep, 1);
    }

    Material MakeParticleMaterial(Texture tex, string name)
    {
        if (!rainMaterial) rainMaterial = FallbackParticleMaterial();
        if (!rainMaterial) return null;
        var m = new Material(rainMaterial) { name = name };
        m.mainTexture = tex;
        return m;
    }

    void CreateCurtains()
    {
        var go = new GameObject("RainCurtains");
        go.transform.SetParent(transform, false);
        curtains = go.AddComponent<ParticleSystem>();
        curtains.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        const float life = 7f;
        var main = curtains.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = life;
        main.startSpeed = 0f;
        main.startSize3D = true;   // 實際大小在 EmitCurtain 裡給
        main.startColor = curtainColor;
        main.maxParticles = Mathf.Max(1, curtainCount + 4);

        var emission = curtains.emission;
        emission.enabled = false;   // 由 EmitCurtain 自己產生
        var shape = curtains.shape;
        shape.enabled = false;

        // 跟著風慢慢飄
        var vel = curtains.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-windStrength * 0.6f, -windStrength * 0.3f);
        vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.z = new ParticleSystem.MinMaxCurve(-1f, 1f);

        // 淡入 → 停留 → 淡出
        var col = curtains.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        // 8 格動畫：雨線一直往下落（每秒約 12 格）
        var tsa = curtains.textureSheetAnimation;
        tsa.enabled = true;
        tsa.mode = ParticleSystemAnimationMode.Grid;
        tsa.numTilesX = 1;
        tsa.numTilesY = CurtainFrames;
        tsa.animation = ParticleSystemAnimationType.WholeSheet;
        tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        tsa.cycleCount = Mathf.Max(1, Mathf.RoundToInt(life * 12f / CurtainFrames));
        tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, CurtainFrames - 1);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.VerticalBillboard;   // 永遠直立、面向玩家
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 10f;   // 比近處的雨晚畫
        var m = MakeParticleMaterial(curtainTex, "RainCurtain");
        if (m) r.sharedMaterial = m;
    }

    // 在玩家周圍 curtainDistance 的一圈裡放一片雨幕
    void EmitCurtain()
    {
        var cam = Camera.main;
        if (!cam) return;
        Vector3 c = cam.transform.position;
        float a = Random.Range(0f, Mathf.PI * 2f);
        float d = Random.Range(curtainDistance.x, curtainDistance.y);
        float h = Random.Range(curtainSize.y * 0.85f, curtainSize.y * 1.1f);
        var ep = new ParticleSystem.EmitParams
        {
            position = new Vector3(c.x + Mathf.Cos(a) * d, SeaArea.WaterSurfaceY + h * 0.5f - 2f, c.z + Mathf.Sin(a) * d),
            applyShapeToPosition = false,
            startSize3D = new Vector3(Random.Range(curtainSize.x * 0.7f, curtainSize.x * 1.2f), h, 1f),
        };
        curtains.Emit(ep, 1);
    }

    void CreateBolt()
    {
        // 閃電不要被霧吃掉：優先用不吃霧的 Sprites/Default
        var sh = Shader.Find("Sprites/Default");
        Material m = sh ? new Material(sh) { name = "LightningBolt" } : MakeParticleMaterial(Texture2D.whiteTexture, "LightningBolt");
        bolt = MakeLine("LightningBolt", m, boltWidth);
        boltBranch = MakeLine("LightningBranch", m, boltWidth * 0.5f);
    }

    LineRenderer MakeLine(string name, Material m, float width)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.sharedMaterial = m;
        lr.widthMultiplier = width;
        lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.35f));
        lr.startColor = lr.endColor = boltColor;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.positionCount = 0;
        lr.enabled = false;
        return lr;
    }

    void CreateRain()
    {
        if (curtainCount > 0) curtainTex = MakeCurtainTexture();
        if (mistCount > 0) mistTex = MakeMistTexture();
        var go = new GameObject("Rain");
        go.transform.SetParent(transform, false);
        rain = go.AddComponent<ParticleSystem>();
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float life = (rainHeight + 4f) / Mathf.Max(1f, rainSpeed);   // 落到海面再多一點

        var main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = life;
        main.startSpeed = 0f;
        main.startSize = rainDropWidth;
        main.startColor = rainColor;
        main.gravityModifier = 0f;
        main.maxParticles = Mathf.CeilToInt(rainRate * life * 1.2f);

        rainEmission = rain.emission;
        rainEmission.rateOverTime = 0f;

        var shape = rain.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(rainArea, 0.1f, rainArea);

        // 往下落，帶一點點斜風
        var vel = rain.velocityOverLifetime;
        rainVelocity = vel;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-windStrength - 0.8f, -windStrength + 0.8f);
        vel.y = new ParticleSystem.MinMaxCurve(-rainSpeed * 1.1f, -rainSpeed * 0.9f);
        vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = rainStreakLength;
        r.maxParticleSize = rainMaxScreenSize;   // 貼在眼前的雨滴不要變成粗柱子
        r.minParticleSize = 0f;
        r.lengthScale = 0f;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (!rainMaterial) rainMaterial = FallbackParticleMaterial();
        if (rainMaterial) r.sharedMaterial = rainMaterial;
        else Debug.LogWarning("[Weather] 沒有雨滴材質（Rain Material），雨會變粉紅色或看不到");

        if (splashRate > 0f) CreateSplash();
        if (curtainCount > 0) CreateCurtains();
        if (mistCount > 0) CreateMist();
        CreateBolt();
    }

    // 海面水花：平貼海面的小圓圈，一冒出來就擴大、變淡
    void CreateSplash()
    {
        var go = new GameObject("RainSplash");
        go.transform.SetParent(transform, false);
        splash = go.AddComponent<ParticleSystem>();
        splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = splash.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.35f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(splashSize * 0.5f, splashSize);
        main.startColor = splashColor;
        main.maxParticles = Mathf.CeilToInt(splashRate * 0.35f * 1.2f);

        splashEmission = splash.emission;
        splashEmission.rateOverTime = 0f;

        var shape = splash.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(rainArea, 0.01f, rainArea);

        var size = splash.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.2f, 1f, 1f));

        var col = splash.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (rainMaterial) r.sharedMaterial = rainMaterial;
    }

    // 雨滴材質不見時的備案：找內建的粒子 Shader 做一個
    static Material FallbackParticleMaterial()
    {
        foreach (var n in new[] { "Particles/Standard Unlit", "Legacy Shaders/Particles/Alpha Blended", "Sprites/Default" })
        {
            var sh = Shader.Find(n);
            if (sh) return new Material(sh) { name = "Rain (Fallback)" };
        }
        return null;
    }

    AudioSource CreateAudio(string name, bool loop)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var a = go.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.loop = loop;
        a.spatialBlend = 0f;
        a.volume = loop ? 0f : 1f;
        a.outputAudioMixerGroup = output;
        return a;
    }
}
