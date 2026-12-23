// ════════════════════════════════════════════════════════
// [C3｜魚叉與魚] Fish    資料夾：Scripts/C_Fishing
// 用途：一條魚的一生（游動 → 被打 → 翻肚浮上水面 / 30 秒到期消失），同時負責血量與存留時間
//   浮出水面：每隔幾秒有機會「露背」游一下，小魚還會跳出水面（濺水花），讓玩家看得到魚
//   受傷表現：閃紅兩下 + 身體抖一下 + 頭上出現血條和傷害數字 + 受驚往外逃
// 掛在哪：魚 Prefab（空物件，模型在 Init 時依「魚種」生成成子物件，碰撞箱自動依模型大小建立）
// 上游：C4 FishSpawner（生魚並呼叫 Init）、C2 Projectile（呼叫 TakeDamage）、D2 RarityData（血量、游速）
// 下游：A4 FishEvents（廣播捕獲 → A5 FishCatchRecorder 記錄並給錢）
// ════════════════════════════════════════════════════════
using System;
using System.Collections;
using UnityEngine;

public class Fish : MonoBehaviour, IDamageable
{
    [Header("GDD 4.4：場上存留時間")]
    public float lifetime = 30f;

    [Header("游動範圍（以出生點為中心）")]
    public float wanderRadius = 3f;
    [Tooltip("游速倍率（乘在 RarityData 的 Swim Speed 上）。FishSpawner 生魚時會用它的設定覆蓋")]
    public float speedMultiplier = 1f;
    [Tooltip("挑游動目標時會檢查是不是開放海水、路上會不會撞到島；找不到合格目標就原地停一下")]
    public bool avoidTerrain = true;

    [Header("浮出水面（讓玩家看得到魚）")]
    [Tooltip("平均每隔幾秒做一次浮上來的動作（實際會在這個值的 0.6~1.4 倍之間隨機）")]
    public float surfaceInterval = 6f;
    [Tooltip("浮上來時露出水面的比例（身體高度的幾成）")]
    [Range(0f, 0.8f)] public float surfaceExposure = 0.35f;
    [Tooltip("露背游多久（秒）")]
    public float surfaceDuration = 2.5f;
    [Tooltip("浮上來時改成「跳出水面」的機率（只有普通、稀有魚會跳；大魚只露背）")]
    [Range(0f, 1f)] public float jumpChance = 0.35f;
    [Tooltip("跳多高（公尺，魚越大跳越低）")]
    public float jumpHeight = 1.0f;
    [Tooltip("浮上來 / 沉回去各花幾秒")]
    public float surfaceRiseTime = 0.7f;
    public float surfaceSinkTime = 0.8f;
    [Tooltip("跳出水面、落回水面的水花大小（0~1）")]
    [Range(0f, 1f)] public float jumpSplashOut = 0.25f;
    [Range(0f, 1f)] public float jumpSplashIn = 0.35f;

    [Header("轉向")]
    [Tooltip("每秒最多轉幾度。魚一定往「頭」的方向游，要掉頭時會邊游邊轉（不會倒退）")]
    public float turnSpeed = 150f;

    [Header("挑戰模式（設定選單切換）")]
    [Tooltip("游速再乘幾倍（逃跑也會跟著變快）")]
    public float challengeSpeedScale = 2f;
    [Tooltip("轉彎速度乘幾倍")]
    public float challengeTurnScale = 1.6f;
    [Tooltip("游動範圍乘幾倍（越大越不會在原地打轉）")]
    public float challengeWanderScale = 2f;
    [Tooltip("存留時間乘幾倍。普通魚 3 滴血、魚叉一次扣 1，魚又快又會逃，不加長會來不及打死")]
    public float challengeLifetimeScale = 2f;
    [Tooltip("浮出水面的間隔乘幾倍、露背時間乘幾倍（越難看到魚）")]
    public float challengeSurfaceIntervalScale = 1.8f;
    [Range(0.1f, 1f)] public float challengeSurfaceDurationScale = 0.5f;
    static bool Challenge => SettingsManager.IsChallengeMode;
    float WanderRadius => wanderRadius * (Challenge ? challengeWanderScale : 1f);

    [Header("受傷表現")]
    [Tooltip("被打中後受驚逃跑的速度倍率與時間")]
    public float fleeSpeedMultiplier = 3f;
    public float fleeDuration = 1.2f;
    [Tooltip("受驚往外逃多遠（游動範圍 Wander Radius 的幾倍）")]
    public float fleeDistance = 0.8f;
    [Tooltip("閃紅幾下、每下亮幾秒")]
    public int hitFlashCount = 2;
    public float hitFlashTime = 0.12f;
    [Tooltip("被打中時身體放大多少（0.3 = 大 30%）、抖多久、左右甩幾度")]
    public float hitPunchScale = 0.3f;
    public float hitPunchTime = 0.35f;
    public float hitShakeAngle = 25f;

    [Header("死亡")]
    [Tooltip("翻肚浮上水面花幾秒、浮著停幾秒才消失")]
    public float deathFloatTime = 0.9f;
    public float deathLingerTime = 1.8f;
    [Tooltip("浮在水面時身體露出多少（身體高度的幾成）")]
    [Range(0f, 1f)] public float deathFloatExposure = 0.3f;
    [Tooltip("存留時間到時，縮小消失花幾秒")]
    public float despawnShrinkTime = 0.5f;

    [Header("模型方向")]
    [Tooltip("只用在「稀有度共用模型」：自動把最長的水平方向轉到前進方向（Z）。\n魚種自己的模型不看這個，方向以模型檔為準，不對就到 FishData 調 Model Yaw Offset")]
    public bool autoAlignLongAxis = true;

    [Header("魚種總表（舊流程：生成時沒指定魚種，就在擊殺時從這裡抽）")]
    public FishDatabase database;

    [Header("測試用：有填就會在 Start 自己初始化，不用生魚器")]
    public RarityData testRarity;
    public FishData testSpecies;

    public event Action<Fish> OnKilled;      // 被打死
    public event Action<Fish> OnDespawned;   // 30 秒到期消失

    public RarityData Rarity { get; private set; }
    public FishData Species { get; private set; }         // 生成時決定（新流程）
    public int CurrentHp { get; private set; }
    public bool IsDead { get; private set; }
    public FishData CaughtSpecies { get; private set; }   // 擊殺後才會有值

    /// <summary>身體一半的大小（世界尺寸，生魚器判斷能不能放用）</summary>
    public Vector3 BodyHalfExtents { get; private set; } = Vector3.one * 0.25f;
    /// <summary>身體中心比根物件高多少</summary>
    public float BodyCenterOffsetY { get; private set; }

    /// <summary>生魚器把魚放到合格位置後呼叫，以新位置當游動中心</summary>
    public void SetHome(Vector3 position)
    {
        transform.position = position;
        home = position;
        swimY = position.y;
        ScheduleSurface();
        swimTarget = position;
        waitTimer = 0f;
        PickNewTarget();
    }

    Vector3 home;
    Vector3 swimTarget;
    float swimY;              // 平常游的高度（中心點）
    float yOffset;            // 浮上來 / 跳躍時額外的高度
    float nextSurfaceTime;
    bool surfacing;
    float fleeUntil;
    Transform modelRoot;
    Vector3 modelBaseScale;
    Quaternion modelBaseRot = Quaternion.identity;
    Coroutine punchRoutine;
    WorldHealthBar hpBar;
    float waitTimer;
    float age;
    bool gone;
    Renderer[] renderers;
    Coroutine flashRoutine;

    static readonly string[] ColorProps = { "baseColorFactor", "_BaseColor", "_Color" };  // glTFast / URP / Standard
    MaterialPropertyBlock mpb;

    void Start()
    {
        if (Rarity == null && testRarity != null) Init(testRarity, testSpecies);
    }

    // 生魚器呼叫：稀有度決定血量與游速；魚種決定模型、大小、名字、獎勵
    public void Init(RarityData rarity, FishData species = null)
    {
        Rarity = rarity;
        Species = species;
        CurrentHp = rarity.maxHp;
        home = transform.position;
        swimY = home.y;
        ScheduleSurface();
        PickNewTarget();

        GameObject modelPrefab = species && species.modelPrefab ? species.modelPrefab : rarity.modelPrefab;
        float scale = species && species.modelPrefab ? species.modelScale : rarity.bodyScale;
        float yaw = species ? species.modelYawOffset : 0f;

        if (modelPrefab != null)
        {
            // 先把自己轉正，算好模型方向與碰撞箱，再轉回生魚器給的方向
            Quaternion spawnRot = transform.rotation;
            transform.rotation = Quaternion.identity;

            var model = Instantiate(modelPrefab, transform);
            modelRoot = model.transform;
            model.transform.localPosition = Vector3.zero;
            model.transform.localScale = Vector3.one * scale;
            bool ownModel = species && species.modelPrefab;
            OrientModel(model, modelPrefab, yaw, autoAlignLongAxis && !ownModel);

            FitCollider(model);
            transform.rotation = spawnRot;
            modelBaseScale = modelRoot.localScale;
            modelBaseRot = modelRoot.localRotation;
        }
        else
        {
            transform.localScale = Vector3.one * rarity.bodyScale;
        }

        renderers = GetComponentsInChildren<Renderer>();
    }

    /// <summary>
    /// 把魚模型轉到「頭朝父物件的 +Z」。呼叫時父物件的世界旋轉要是 identity（才量得準長寬）。
    /// 注意：glb 的根物件本身就帶著 Blender 匯出的旋轉（把歪的網格轉正用的），一定要從它開始疊，
    ///       設成 identity 會讓魚歪 30~60 度、甚至倒著或側著游
    /// alignLongAxis 對魚種模型不要開：Renderer.bounds 是「外框盒」不是實際形狀，網格歪著時長寬會量錯、多轉 90 度
    /// </summary>
    public static void OrientModel(GameObject model, GameObject prefab, float yaw, bool alignLongAxis = false)
    {
        Quaternion rot = prefab.transform.localRotation;
        model.transform.localRotation = rot;
        if (alignLongAxis)
        {
            Bounds b = CalcBounds(model);
            if (b.size.x > b.size.z) rot = Quaternion.Euler(0f, 90f, 0f) * rot;
        }
        model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * rot;
    }

    static Bounds CalcBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.3f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    // 模型身上的碰撞體關掉，改在根物件上放一個貼合模型大小的 BoxCollider（魚叉判定用）
    void FitCollider(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collider>()) c.enabled = false;
        Bounds b = CalcBounds(model);
        var box = GetComponent<BoxCollider>();
        if (!box) box = gameObject.AddComponent<BoxCollider>();
        box.center = transform.InverseTransformPoint(b.center);
        Vector3 s = transform.lossyScale;
        box.size = new Vector3(b.size.x / s.x, b.size.y / s.y, b.size.z / s.z);
        BodyHalfExtents = b.extents;
        BodyCenterOffsetY = b.center.y - transform.position.y;
    }

    void Update()
    {
        if (Rarity == null || gone) return;

        age += Time.deltaTime;
        if (age >= lifetime * (Challenge ? challengeLifetimeScale : 1f)) { Despawn(); return; }

        if (!surfacing && Time.time >= nextSurfaceTime && Time.time >= fleeUntil) StartCoroutine(SurfaceRoutine());
        Swim();
    }

    // 水平游動（高度另外由 swimY + yOffset 控制）
    void Swim()
    {
        Vector3 pos = transform.position;
        if (waitTimer > 0f)
        {
            waitTimer -= Time.deltaTime;
            if (waitTimer <= 0f) PickNewTarget();
        }
        else
        {
            Vector3 toTarget = swimTarget - pos;
            toTarget.y = 0f;
            if (toTarget.magnitude < 0.3f) PickNewTarget();
            else
            {
                // 先轉頭、再往「頭的方向」前進：目標在背後時會繞一個小彎掉頭，不會尾巴帶著身體倒退
                Vector3 dir = toTarget.normalized;
                bool fleeing = Time.time < fleeUntil;
                float speed = Rarity.swimSpeed * speedMultiplier * (Challenge ? challengeSpeedScale : 1f) * (fleeing ? fleeSpeedMultiplier : 1f);
                Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                if (fwd.sqrMagnitude < 0.0001f) fwd = dir;
                fwd.Normalize();
                Vector3 newFwd = Vector3.RotateTowards(fwd, dir, turnSpeed * (Challenge ? challengeTurnScale : 1f) * (fleeing ? 2f : 1f) * Mathf.Deg2Rad * Time.deltaTime, 0f);
                float align = Mathf.Clamp01(Vector3.Dot(newFwd, dir));     // 頭還沒對準就游慢一點
                pos += newFwd * speed * Mathf.Lerp(0.25f, 1f, align) * Time.deltaTime;
                if (!jumping) transform.rotation = Quaternion.LookRotation(newFwd);
            }
        }
        pos.y = swimY + yOffset;
        transform.position = pos;
    }

    // ───────── 浮出水面 ─────────
    bool jumping;

    void ScheduleSurface()
    {
        nextSurfaceTime = Time.time + surfaceInterval * (Challenge ? challengeSurfaceIntervalScale : 1f) * UnityEngine.Random.Range(0.6f, 1.4f);
    }

    // 身體中心在 y 時，露出水面的比例剛好是 surfaceExposure 的高度差
    float SurfacedOffset()
    {
        float centerY = swimY + BodyCenterOffsetY;
        float targetCenter = SeaArea.WaterSurfaceY - BodyHalfExtents.y + BodyHalfExtents.y * 2f * surfaceExposure;
        return Mathf.Max(0f, targetCenter - centerY);
    }

    IEnumerator SurfaceRoutine()
    {
        surfacing = true;
        bool small = Rarity.rarity == global::Rarity.Common || Rarity.rarity == global::Rarity.Rare;
        float chance = Species && Species.jumpChanceOverride >= 0f ? Species.jumpChanceOverride : (small ? jumpChance : 0f);
        bool jump = UnityEngine.Random.value < chance;
        float up = SurfacedOffset();

        // 浮上來
        yield return MoveOffset(0f, up, surfaceRiseTime);

        if (jump && !IsDead && !gone) yield return Jump(up);
        else
        {
            float stay = surfaceDuration * (Challenge ? challengeSurfaceDurationScale : 1f);
            for (float t = 0f; t < stay && !IsDead && !gone && Time.time >= fleeUntil; t += Time.deltaTime) yield return null;
        }

        // 沉回去
        if (!IsDead && !gone) yield return MoveOffset(yOffset, 0f, surfaceSinkTime);
        surfacing = false;
        ScheduleSurface();
    }

    IEnumerator MoveOffset(float from, float to, float time)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / time)
        {
            if (IsDead || gone) yield break;
            yOffset = Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        yOffset = to;
    }

    // 跳出水面：拋物線 + 頭跟著弧線上下 + 出水和入水各濺一次水花
    IEnumerator Jump(float baseOffset)
    {
        jumping = true;
        float size = Mathf.Max(BodyHalfExtents.x, BodyHalfExtents.z);
        float h = jumpHeight / Mathf.Clamp(size * 2f, 0.5f, 3f);
        float duration = 0.5f + h * 0.5f;
        Vector3 water = new Vector3(transform.position.x, SeaArea.WaterSurfaceY, transform.position.z);
        FeedbackFX.Splash(water, size, jumpSplashOut);
        Debug.Log($"[Fish] {(Species ? Species.displayName : Rarity.rarity.ToString())} 跳出水面");

        float prev = baseOffset;
        for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
        {
            if (IsDead || gone) { jumping = false; yield break; }
            float arc = 4f * h * t * (1f - t);   // 0 → h → 0
            yOffset = baseOffset + arc;
            float vy = (yOffset - prev) / Mathf.Max(0.0001f, Time.deltaTime);
            prev = yOffset;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude > 0.01f)
            {
                float hs = Mathf.Max(0.5f, Rarity.swimSpeed * speedMultiplier);
                transform.rotation = Quaternion.LookRotation(fwd * hs + Vector3.up * vy * 0.35f);
            }
            yield return null;
        }
        yOffset = baseOffset;
        water = new Vector3(transform.position.x, SeaArea.WaterSurfaceY, transform.position.z);
        FeedbackFX.Splash(water, size, jumpSplashIn);
        jumping = false;
    }

    // 在出生點附近找一個點游過去（只在水平面上游，高度不變）
    // avoidTerrain：目標要是開放海水，而且路上不能撞到島；試 8 次都不行就原地停 0.5 秒再找
    void PickNewTarget()
    {
        Vector3 up = Vector3.up * BodyCenterOffsetY;
        float radius = Mathf.Min(BodyHalfExtents.x, BodyHalfExtents.z);
        for (int i = 0; i < 8; i++)
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * WanderRadius;
            Vector3 target = home + new Vector3(r.x, 0f, r.y);
            if (!avoidTerrain ||
                (SeaArea.IsOpenWater(target + up, BodyHalfExtents) &&
                 SeaArea.IsPathClear(transform.position + up, target + up, radius)))
            {
                swimTarget = target;
                return;
            }
        }
        swimTarget = transform.position;
        waitTimer = 0.5f;
    }

    // ───────── 受傷與死亡 ─────────
    public void TakeDamage(int amount)
    {
        if (IsDead || gone) return;

        CurrentHp -= amount;
        Debug.Log($"[Fish] {Rarity.rarity} 魚被打中，剩 {CurrentHp}/{Rarity.maxHp} 血");

        // 頭上的血條與傷害數字（死掉也會看到最後一下）
        hpBar = FeedbackFX.ShowFishHealth(hpBar, this, Mathf.Max(0, CurrentHp), Rarity.maxHp);
        FeedbackFX.DamageNumber(HeadPosition(), amount);

        if (CurrentHp <= 0) Die();
        else
        {
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(FlashRed());
            if (punchRoutine != null) StopCoroutine(punchRoutine);   // 連續被打：停掉上一次的抖動，不會疊在一起
            punchRoutine = StartCoroutine(HitPunch());
            Flee();
        }
    }

    /// <summary>魚頭頂上方（血條和傷害數字的位置）</summary>
    public Vector3 HeadPosition() =>
        transform.position + Vector3.up * (BodyCenterOffsetY + BodyHalfExtents.y + 0.25f);

    // 身體放大再彈回去 + 左右甩一下
    IEnumerator HitPunch()
    {
        if (!modelRoot) yield break;
        Quaternion baseRot = modelBaseRot;   // 用原本的角度，不是抖到一半的角度（否則魚會一直歪著）
        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, hitPunchTime))
        {
            if (!modelRoot) yield break;
            float k = 1f - t;
            modelRoot.localScale = modelBaseScale * (1f + hitPunchScale * k * k);
            modelRoot.localRotation = Quaternion.Euler(0f, Mathf.Sin(t * 40f) * hitShakeAngle * k, 0f) * baseRot;
            yield return null;
        }
        if (modelRoot) { modelRoot.localScale = modelBaseScale; modelRoot.localRotation = baseRot; }
    }

    // 受驚：往離玩家遠的方向衝一段
    void Flee()
    {
        var cam = Camera.main;
        FleeAlong(cam ? transform.position - cam.transform.position : transform.forward);
    }

    /// <summary>挑戰模式：武器落在旁邊，往反方向逃（Projectile 呼叫）</summary>
    public void Scare(Vector3 from)
    {
        if (IsDead || gone || Rarity == null) return;
        FleeAlong(transform.position - from);
    }

    void FleeAlong(Vector3 away)
    {
        fleeUntil = Time.time + fleeDuration;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = transform.forward;
        Vector3 target = transform.position + away.normalized * (WanderRadius * fleeDistance);
        Vector3 up = Vector3.up * BodyCenterOffsetY;
        if (!avoidTerrain || (SeaArea.IsOpenWater(target + up, BodyHalfExtents) &&
                              SeaArea.IsPathClear(transform.position + up, target + up, Mathf.Min(BodyHalfExtents.x, BodyHalfExtents.z))))
        {
            swimTarget = target;
            waitTimer = 0f;
        }
    }

    void Die()
    {
        IsDead = true;
        gone = true;

        // 新流程：生成時就決定魚種；舊流程：現在才抽
        CaughtSpecies = Species;
        if (CaughtSpecies == null && database != null) CaughtSpecies = database.RollSpecies(Rarity.rarity);

        Debug.Log($"[Fish] {(CaughtSpecies ? CaughtSpecies.displayName : Rarity.rarity.ToString())} 被擊殺！");
        if (CaughtSpecies != null) FishEvents.RaiseCaught(CaughtSpecies);
        else Debug.LogWarning("[Fish] 沒有魚種資料，無法記錄與給錢");

        // 死掉的魚不再擋魚叉
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;

        OnKilled?.Invoke(this);
        StartCoroutine(BellyUp());
    }

    IEnumerator BellyUp()
    {
        // 翻肚 + 浮到水面（肚子露出來），讓玩家清楚看到打死了
        Quaternion from = transform.rotation;
        Vector3 flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);   // 跳到一半被打死時身體是斜的，先擺平再翻肚
        Quaternion level = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : from;
        Quaternion to = level * Quaternion.Euler(0f, 0f, 180f);
        Vector3 startPos = transform.position;
        float floatY = SeaArea.WaterSurfaceY - BodyCenterOffsetY - BodyHalfExtents.y * (1f - 2f * deathFloatExposure);
        float rise = floatY - startPos.y;   // 可以是負的：跳在空中時被打死，要掉回水面，不能停在半空中

        for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, deathFloatTime))
        {
            transform.rotation = Quaternion.Slerp(from, to, Mathf.Min(1f, t * 1.5f));
            transform.position = startPos + Vector3.up * (rise * Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        yield return new WaitForSeconds(deathLingerTime);
        Destroy(gameObject);
    }

    /// <summary>立刻消失（Boss 開發鍵清場用），不算被抓到</summary>
    public void Vanish()
    {
        if (gone) return;
        Despawn();
    }

    void Despawn()
    {
        gone = true;
        Debug.Log($"[Fish] {Rarity.rarity} 魚存留時間到，消失");
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;   // 正在縮小消失的魚不再擋魚叉、不算命中
        OnDespawned?.Invoke(this);
        StartCoroutine(ShrinkAway());
    }

    IEnumerator ShrinkAway()
    {
        Vector3 start = transform.localScale;
        for (float t = 0; t < 1f; t += Time.deltaTime / Mathf.Max(0.01f, despawnShrinkTime))
        {
            transform.localScale = Vector3.Lerp(start, Vector3.zero, t);
            yield return null;
        }
        Destroy(gameObject);
    }

    // 受傷但沒死：閃紅兩下。用 MaterialPropertyBlock，不會複製材質，也會自動找對顏色屬性
    IEnumerator FlashRed()
    {
        for (int i = 0; i < hitFlashCount; i++)
        {
            SetTint(true);
            yield return new WaitForSeconds(hitFlashTime);
            SetTint(false);
            yield return new WaitForSeconds(hitFlashTime * 0.7f);
        }
        flashRoutine = null;
    }

    void SetTint(bool red)
    {
        if (renderers == null) return;
        mpb ??= new MaterialPropertyBlock();
        foreach (var r in renderers)
        {
            if (!r) continue;
            if (!red) { r.SetPropertyBlock(null); continue; }
            var mat = r.sharedMaterial;
            if (!mat) continue;
            foreach (var p in ColorProps)
            {
                if (!mat.HasProperty(p)) continue;
                mpb.Clear();
                mpb.SetColor(p, Color.red);
                r.SetPropertyBlock(mpb);
                break;
            }
        }
    }
}
