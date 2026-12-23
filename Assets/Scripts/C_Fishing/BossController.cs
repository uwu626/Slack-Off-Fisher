// ════════════════════════════════════════════════════════
// [C5｜魚叉與魚] BossController    資料夾：Scripts/C_Fishing
// 用途：Boss（章弒冥）的血量、出場、受傷、被打倒消失
// 掛在哪：Boss Prefab 根物件（選單 SOF > 一鍵設定 會建好 Assets/Prefab/Boss_Octopus.prefab）
// 召喚：Boss 召喚道具丟進海裡 → Projectile 呼叫 BossController.Summon()
//       → 在場景的出生點從海裡升起（場上同時只會有一隻）
//       出生點：掛 C6 BossSpawnPoint 的物件；沒有的話，找名字含「boss」+「spawn」或「出生」的物件
//       出生點太靠岸 / 在島上：自動往外挪到「Boss 邊緣離岸 shoreGap 公尺」最近的海面（Console 會印出調整後的位置）
//       都找不到出生點：自動放在玩家前方「離岸邊一小段距離」的海上
// 開發鍵（A8 WeaponInventory）：F5 DevSummon() 叫出 Boss｜F6 DevKill() 直接打倒｜F7 / F8 DevAttack() 立刻投石 / 抓人
// 頭上有血條和名字（C9 FeedbackFX），名字跟著選單的語言切換
// 存檔：打倒後 GameSaveManager 的 bossDefeated = true；第一次打倒會記錄通關時間並播放 B GameClearUI
// Boss 在場時 C4 FishSpawner 不會生魚
// Boss 戰期間：PlayerHealth.waterIsLethal = true（掉海會溺死），打倒後恢復
// 打倒：沉回海裡消失，並以章弒冥（chasm）記錄到圖鑑，目前不給錢
// 攻擊：同物件上的 C5b BossAttacks（投石、觸手抓人），沒掛會自動補上
// 動畫：模型上的 Animator（Assets/Animation/SMC_Boss.controller），受傷播 Hit、打倒播 Die
// 2026-12-21 換成新模型 SMC_Boss（30 m 寬、原點 = 水面），選單 SOF > Boss 新模型與動畫一鍵設定
// ════════════════════════════════════════════════════════
using System;
using System.Collections;
using UnityEngine;

public class BossController : MonoBehaviour, IDamageable
{
    public static BossController Active { get; private set; }
    public static event Action<BossController> OnBossSpawned;
    public static event Action<BossController> OnBossDefeated;
    /// <summary>(目前血量, 最大血量)：之後做 Boss 血條用</summary>
    public event Action<int, int> OnHealthChanged;

    [Header("血量（Boss 血量只看這裡；稀有度資料的「傳說」血量 Boss 不會用）")]
    public int maxHp = 100;
    [Tooltip("挑戰模式召喚的 Boss，血量乘幾倍")]
    public float challengeHpScale = 1.5f;
    [Tooltip("被打中時閃紅幾秒")]
    public float hitFlashTime = 0.15f;

    [Header("出場")]
    [Tooltip("從海面下多深的地方開始升起")]
    public float riseDepth = 6f;
    public float riseTime = 3f;
    [Tooltip("轉頭面向玩家的速度（度/秒），0 = 不轉")]
    public float turnSpeed = 30f;
    [Tooltip("模型正面不是 +Z 時調這裡")]
    public float facingYawOffset = 0f;

    [Header("位置")]
    [Tooltip("勾選 = 一定出現在 BossSpawnPoint 的位置，不會因為離岸太近自動往外挪。\n" +
             "新 Boss 有 30 m 寬（觸手攤平時），自動挪常常挪到 35 m 外，觸手抓不到玩家，所以預設勾選")]
    public bool keepExactSpawnPoint = true;
    [Tooltip("Boss 邊緣離岸邊多遠（公尺）：出生點太靠岸時會往外挪到這個距離（keepExactSpawnPoint 沒勾才有用）")]
    public float shoreGap = 5f;
    [Tooltip("出生點太靠岸時，往外最多找多遠（公尺）")]
    public float spawnSearchRadius = 40f;
    [Tooltip("場景沒有出生點時：從玩家往前最多找多遠的海面（公尺）")]
    public float shoreSearchDistance = 60f;
    [Tooltip("Boss 根物件（腳底）在海面上方多高（公尺，負數 = 海面下）。\n" +
             "-1.84 = 跟 SampleScene 擺的一樣（臉露出水面）。太低看不到臉就調大")]
    public float rootHeightFromWater = 0f;

    [Header("大小")]
    [Tooltip("模型放大倍數（動畫、觸手長度、碰撞體、攻擊距離都會跟著放大）。1 = Blender 原始大小（觸手攤平 30 m 寬）")]
    public float modelScale = 2f;
    public float ModelScale => Mathf.Max(0.01f, modelScale);

    [Header("動畫（新模型 SMC_Boss）")]
    [Tooltip("模型上的 Animator，空白 = 自動找子物件")]
    public Animator animator;
    [Header("身體判定（範圍武器用）")]
    [Tooltip("身體判定的半徑 = 頭部碰撞體半徑 × 這個倍率。頭部碰撞體只包住水面上的頭，炸彈、漁網在水面爆開打不到；\n" +
             "這個判定是一根直立的柱子，從水面下到頭的中心，跟著頭水平移動")]
    public float bodyHitboxRadiusScale = 1.3f;
    [Tooltip("身體判定往水面下延伸幾公尺（要比炸彈的 Blast Depth 3.5 淺一點就打得到）")]
    public float bodyHitboxBelowWater = 3f;
    [Tooltip("血條再往上抬多少（模型單位，會乘上 Model Scale）")]
    public float hpBarExtraHeight = 1f;
    [Tooltip("觸手判定的粗細倍率：1 = 跟模型一樣粗。覺得太難打中就調大（例如 1.3）")]
    [Range(0.5f, 2f)] public float tentacleHitboxScale = 1f;
    CapsuleCollider headCollider, bodyHitbox;
    [Tooltip("備用的 Animator Controller（SMC_Boss.controller）：Animator 上的 Controller 不見時自動補上，避免 Boss 變成綁定姿勢、動畫全部失效")]
    public RuntimeAnimatorController animatorController;
    [Tooltip("Die 動畫長度（秒），播完才刪除 Boss")]
    public float dieAnimTime = 4.2f;

    /// <summary>true = 暫停上下晃動和轉向（抓人時由 BossAttacks 設定，避免觸手跟著亂動）</summary>
    [System.NonSerialized] public bool holdStill;
    public bool IsReady => ready;

    [Header("模型清理")]
    [Tooltip("刪掉模型裡附帶的相機、燈光、AudioListener（FBX 匯入時帶進來的，會搶走玩家的畫面）")]
    public bool stripModelCameras = true;

    [Header("待機晃動")]
    public float bobHeight = 0.3f;
    public float bobSpeed = 0.8f;

    public int CurrentHp { get; private set; }
    public bool IsDead { get; private set; }

    Vector3 restPos;
    bool ready;
    Renderer[] renderers;
    MaterialPropertyBlock mpb;
    static readonly string[] ColorProps = { "baseColorFactor", "_BaseColor", "_Color" };

    // ── 召喚 ──────────────────────────────────────
    /// <param name="forceNearShore">true = 不管 BossSpawnPoint，一律放在玩家前方岸邊附近</param>
    public static bool Summon(bool forceNearShore = false)
    {
        if (Active) { Debug.Log("[Boss] Boss 已經在場上，不能再召喚"); return false; }

        var catalog = WeaponCatalog.Load();
        if (!catalog || !catalog.bossPrefab) { Debug.LogError("[Boss] WeaponCatalog 沒有設定 Boss Prefab"); return false; }

        Transform point = forceNearShore ? null : FindSpawnPoint();
        var go = Instantiate(catalog.bossPrefab, new Vector3(0f, -500f, 0f), Quaternion.identity);
        var boss = go.GetComponent<BossController>();
        if (!boss) boss = go.AddComponent<BossController>();

        if (point) boss.PlaceAtSpawnPoint(point);
        else boss.PlaceNearShore();

        // Boss 出場：清掉魚池裡所有的魚（Boss 在場時 FishSpawner 本來就不會再生魚）
        int cleared = 0;
        foreach (var f in FindObjectsByType<Fish>(FindObjectsSortMode.None)) { f.Vanish(); cleared++; }
        if (cleared > 0) Debug.Log($"[Boss] 清掉魚池裡的 {cleared} 條魚");

        Debug.Log($"[Boss] 章弒冥被召喚了！位置 {go.transform.position}");
        return true;
    }

    /// <summary>開發鍵：清掉場上的魚，Boss 出現在岸邊附近</summary>
    public static void DevSummon()
    {
        if (Active) { WeaponInventory.ShowMessage(Loc.Get("boss_already_here", "Boss 已經在場上了")); return; }
        if (Summon())
            WeaponInventory.ShowMessage(Loc.Get("dev_boss_summon", "【開發】Boss 出現了！"));
    }

    /// <summary>開發鍵 F6：直接打倒場上的 Boss（走正常的打倒流程：Die 動畫、存檔、圖鑑）</summary>
    public static void DevKill()
    {
        if (!Active || Active.IsDead) { WeaponInventory.ShowMessage("【開發】場上沒有 Boss（先按 F5 叫出來）"); return; }
        Active.TakeDamage(Active.CurrentHp);
        WeaponInventory.ShowMessage("【開發】Boss 被打倒了！");
    }

    /// <summary>開發鍵 F7 / F8：叫場上的 Boss 立刻投石 / 抓人</summary>
    public static void DevAttack(bool grab)
    {
        var a = Active && !Active.IsDead ? Active.GetComponent<BossAttacks>() : null;
        if (!a) { WeaponInventory.ShowMessage("【開發】場上沒有 Boss（先按 F5 叫出來）"); return; }
        if (!Active.IsReady || a.IsAttacking) { WeaponInventory.ShowMessage("【開發】Boss 還在升起或正在攻擊"); return; }
        if (grab) a.DevGrab(); else a.DevThrow();
    }

    // 出生點：先找掛 BossSpawnPoint 的物件，再找名字像出生點的空物件
    static Transform FindSpawnPoint()
    {
        var sp = FindAnyObjectByType<BossSpawnPoint>();
        if (sp) return sp.transform;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("boss") && (n.Contains("spawn") || n.Contains("出生") || n.Contains("point")))
                return t;
        }
        return null;
    }

    // 放在出生點；太靠岸或在島上就往外找「離岸 shoreGap 公尺」最近的海面
    void PlaceAtSpawnPoint(Transform point)
    {
        Bounds b = CalcBounds();
        Vector3 offset = b.center - transform.position;
        float radius = Mathf.Max(b.extents.x, b.extents.z);
        Vector3 want = point.position;
        Vector3 spot = want;
        bool ok = keepExactSpawnPoint || WaterFits(want, radius + shoreGap);

        if (!ok)
        {
            // 由近到遠一圈一圈找（每 1 公尺一圈，每圈 24 個方向），找到第一個合格的就用
            for (float r = 1f; r <= spawnSearchRadius && !ok; r += 1f)
                for (int i = 0; i < 24 && !ok; i++)
                {
                    float a = i * Mathf.PI * 2f / 24f;
                    Vector3 c = want + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (WaterFits(c, radius + shoreGap)) { spot = c; ok = true; }
                }
            if (ok)
                Debug.Log($"[Boss] 出生點 {want} 離岸太近（或在島上），自動挪到 {spot}。想固定位置的話，把出生點物件移到 X={spot.x:F1}、Z={spot.z:F1}");
            else
                Debug.LogWarning($"[Boss] 出生點 {want} 附近 {spawnSearchRadius} 公尺內找不到夠大的開放海面，照原位放");
        }

        transform.position = new Vector3(spot.x, SeaArea.WaterSurfaceY + rootHeightFromWater, spot.z);

        // 面向玩家（出生點的方向只在找不到玩家時使用）
        var cam = Camera.main;
        Vector3 toPlayer = cam ? Vector3.ProjectOnPlane(cam.transform.position - transform.position, Vector3.up) : Vector3.zero;
        transform.rotation = toPlayer.sqrMagnitude > 0.01f
            ? Quaternion.LookRotation(toPlayer) * Quaternion.Euler(0f, facingYawOffset, 0f)
            : point.rotation;
    }

    // 從玩家往前（找不到就往左右）走，第一個放得下 Boss 的海面 = 岸邊，再往外 shoreGap 公尺
    void PlaceNearShore()
    {
        Bounds b = CalcBounds();
        Vector3 offset = b.center - transform.position;
        float radius = Mathf.Max(b.extents.x, b.extents.z);
        var cam = Camera.main;
        Vector3 origin = cam ? cam.transform.position : Vector3.zero;
        Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 spot = origin + fwd * (15f + radius);
        bool found = false;
        for (int i = 0; i < 12 && !found; i++)
        {
            float ang = i == 0 ? 0f : ((i + 1) / 2) * 30f * (i % 2 == 1 ? 1f : -1f);
            Vector3 dir = Quaternion.Euler(0f, ang, 0f) * fwd;
            for (float d = 1f; d <= shoreSearchDistance; d += 0.5f)
            {
                if (!WaterFits(origin + dir * d, radius)) continue;
                Vector3 s = origin + dir * (d + shoreGap);   // d 已經是「Boss 剛好塞得下」的位置
                if (WaterFits(s, radius)) { spot = s; found = true; }
                break;
            }
        }
        if (!found) Debug.LogWarning("[Boss] 找不到岸邊附近的開放海面，放在玩家前方 15 公尺");

        transform.position = new Vector3(spot.x, SeaArea.WaterSurfaceY + rootHeightFromWater, spot.z);
        Vector3 toPlayer = Vector3.ProjectOnPlane(origin - transform.position, Vector3.up);
        if (toPlayer.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(toPlayer) * Quaternion.Euler(0f, facingYawOffset, 0f);
    }

    // 水面下這個位置放得下半徑 radius 的 Boss（下面有夠深的海、旁邊沒有島）
    static bool WaterFits(Vector3 p, float radius)
    {
        var c = new Vector3(p.x, SeaArea.WaterSurfaceY - 1.2f, p.z);
        return SeaArea.IsOpenWater(c, new Vector3(radius, 1f, radius), 0.2f);
    }

    Bounds CalcBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position, Vector3.one * 3f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    void Awake()
    {
        Active = this;
        if (SettingsManager.IsChallengeMode) maxHp = Mathf.Max(1, Mathf.RoundToInt(maxHp * challengeHpScale));   // 只改場上這一隻，不會動到 Prefab
        CurrentHp = maxHp;
        if (stripModelCameras) StripModelExtras();
        renderers = GetComponentsInChildren<Renderer>();
        if (!animator) animator = GetComponentInChildren<Animator>();
        if (animator) { animator.applyRootMotion = false; animator.transform.localScale = Vector3.one * ModelScale; }
        if (animator && !animator.runtimeAnimatorController)
        {
            if (animatorController)
            {
                animator.runtimeAnimatorController = animatorController;
                Debug.LogWarning($"[Boss] {animator.name} 的 Animator 沒有 Controller，已自動補上 {animatorController.name}。建議重跑 SOF > Boss 新模型與動畫一鍵設定", this);
            }
            else Debug.LogError("[Boss] Animator 沒有 Controller，Boss 動畫不會動！請執行選單 SOF > Boss 新模型與動畫一鍵設定", this);
        }
        if (animator && !animator.avatar) Debug.LogError("[Boss] Animator 沒有 Avatar，動畫綁不到骨頭！請執行選單 SOF > Boss 新模型與動畫一鍵設定", this);
        if (!GetComponent<BossAttacks>()) gameObject.AddComponent<BossAttacks>();
    }

    // Boss 模型（FBX）裡帶了相機：生出來的瞬間它會蓋掉玩家的頭盔畫面，視角就卡住不動
    // 在第一次畫面渲染前把它們刪掉
    void StripModelExtras()
    {
        int n = 0;
        foreach (var c in GetComponentsInChildren<Camera>(true)) { c.enabled = false; Destroy(c); n++; }
        foreach (var a in GetComponentsInChildren<AudioListener>(true)) { Destroy(a); n++; }
        foreach (var l in GetComponentsInChildren<Light>(true)) { l.enabled = false; n++; }
        if (n > 0) Debug.LogWarning($"[Boss] 模型裡附帶了 {n} 個相機 / 燈光 / AudioListener，已移除（不然會搶走玩家視角）");
    }

    void Start()
    {
        restPos = transform.position;
        if (PlayerHealth.Instance) PlayerHealth.Instance.waterIsLethal = true;
        OnBossSpawned?.Invoke(this);
        OnHealthChanged?.Invoke(CurrentHp, maxHp);
        StartCoroutine(Rise());

        Bounds b = CalcBounds();
        float top = b.max.y - transform.position.y;   // 頭頂比根物件高多少（血條放這上面）
        if (animator) top += 1.35f * ModelScale;   // 綁定姿勢裡頭比較低；Idle 動畫會把整隻往上浮 1.35 m（模型單位）
        top += hpBarExtraHeight * ModelScale;
        hpBar = FeedbackFX.CreateBossBar(this, top, Mathf.Max(b.size.x, b.size.z));
        BuildBodyHitbox();
        BuildTentacleHitboxes();
    }

    WorldHealthBar hpBar;

    void OnDestroy()
    {
        if (Active == this)
        {
            Active = null;
            if (PlayerHealth.Instance) PlayerHealth.Instance.waterIsLethal = false;
        }
    }

    IEnumerator Rise()
    {
        Vector3 from = restPos - Vector3.up * riseDepth * ModelScale;
        transform.position = from;
        for (float t = 0f; t < 1f; t += Time.deltaTime / riseTime)
        {
            transform.position = Vector3.Lerp(from, restPos, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        transform.position = restPos;
        ready = true;
    }

    // ── 身體判定：從水面下到頭部的直立柱子（Trigger，不會擋住玩家或武器的物理） ──
    // ── 觸手判定 ──
    // 每一節觸手的半徑（模型單位，從 SMC_Boss.fbx 的頂點量出來的，根部 → 尖端）。換模型的話要重量
    static readonly float[] TentacleRadius6 = { 1.20f, 1.06f, 0.89f, 0.71f, 0.53f, 0.40f };                                            // T1~T7
    static readonly float[] TentacleRadius12 = { 1.24f, 1.18f, 1.08f, 1.02f, 0.91f, 0.84f, 0.76f, 0.66f, 0.56f, 0.48f, 0.37f, 0.30f };  // T8（抓人那條）

    // 8 條觸手每一節都放一個膠囊 Trigger，掛在骨頭上跟著動畫動。
    // 沒有這個的話只有頭打得到，武器會直接穿過觸手
    // （T8 尖端 4 節 Prefab 上本來就有，沿用；T8 整條另外有 BossTentacleHitbox，被抓住時改算掙脫次數）
    void BuildTentacleHitboxes()
    {
        var bones = new System.Collections.Generic.Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
        var attacks = GetComponent<BossAttacks>();
        int layer = headCollider ? headCollider.gameObject.layer : gameObject.layer;

        int n = 0;
        for (int arm = 1; arm <= 8; arm++)
        {
            float[] radius = arm == 8 ? TentacleRadius12 : TentacleRadius6;
            for (int j = 0; j < radius.Length; j++)
            {
                if (!bones.TryGetValue($"T{arm}_{j}", out var bone)) continue;
                if (!bone.TryGetComponent(out CapsuleCollider cap))
                {
                    // 骨頭的本地 +Y 是往尖端的方向；最後一節沒有下一根骨頭，用模型量出來的長度
                    float length = bones.TryGetValue($"T{arm}_{j + 1}", out var next) ? next.localPosition.magnitude : (arm == 8 ? 1.7f : 2.8f);
                    float r = radius[j] * tentacleHitboxScale;
                    cap = bone.gameObject.AddComponent<CapsuleCollider>();
                    cap.isTrigger = true;   // 只給武器判定，不會推開玩家
                    cap.direction = 1;
                    cap.center = new Vector3(0f, length * 0.5f, 0f);
                    cap.radius = r;
                    cap.height = length + r * 2f;
                    bone.gameObject.layer = layer;
                }
                if (arm == 8 && attacks) attacks.RegisterHoldingTentacle(bone.gameObject);
                n++;
            }
        }
        if (n == 0) { Debug.LogWarning("[Boss] 找不到觸手骨頭（T1_0 ~ T8_11），觸手沒有判定，只有頭打得到", this); return; }

        // 有 Rigidbody 的話，會動的碰撞體在物理引擎裡便宜很多（不然每幀都當成「靜態物件被搬動」）
        if (!TryGetComponent(out Rigidbody rb)) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        Debug.Log($"[Boss] 觸手判定：{n} 節");
    }

    void BuildBodyHitbox()
    {
        foreach (var c in GetComponentsInChildren<CapsuleCollider>(true))
            if (!c.isTrigger && c.name == "Body") { headCollider = c; break; }
        if (!headCollider) { Debug.LogWarning("[Boss] 找不到頭部碰撞體（Body 骨頭上的 CapsuleCollider），沒有建立身體判定", this); return; }

        var go = new GameObject("BodyHitbox");
        go.transform.SetParent(transform, false);
        go.layer = headCollider.gameObject.layer;
        bodyHitbox = go.AddComponent<CapsuleCollider>();
        bodyHitbox.isTrigger = true;
        bodyHitbox.direction = 1;   // Y 軸直立
        UpdateBodyHitbox();
    }

    void UpdateBodyHitbox()
    {
        if (!bodyHitbox || !headCollider) return;
        var ht = headCollider.transform;
        Vector3 head = ht.TransformPoint(headCollider.center);
        Vector3 ls = ht.lossyScale;
        float headR = headCollider.radius * Mathf.Max(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
        float r = headR * bodyHitboxRadiusScale;
        float bottom = SeaArea.WaterSurfaceY - bodyHitboxBelowWater;
        float topY = Mathf.Max(head.y, bottom + 2f * r);

        var t = bodyHitbox.transform;
        t.SetPositionAndRotation(new Vector3(head.x, (topY + bottom) * 0.5f, head.z), Quaternion.identity);
        Vector3 s = t.lossyScale;   // Boss 根物件理論上是 1，保險起見換算
        bodyHitbox.center = Vector3.zero;
        bodyHitbox.radius = r / Mathf.Max(0.001f, Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)));
        bodyHitbox.height = (topY - bottom) / Mathf.Max(0.001f, Mathf.Abs(s.y));
    }

    void LateUpdate() => UpdateBodyHitbox();

    void Update()
    {
        if (IsDead || !ready || holdStill) return;

        // 上下晃
        transform.position = restPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed * Mathf.PI * 2f) * bobHeight);

        // 慢慢轉向玩家
        var cam = Camera.main;
        if (cam && turnSpeed > 0f)
        {
            Vector3 to = Vector3.ProjectOnPlane(cam.transform.position - transform.position, Vector3.up);
            if (to.sqrMagnitude > 0.01f)
            {
                Quaternion want = Quaternion.LookRotation(to) * Quaternion.Euler(0f, facingYawOffset, 0f);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
            }
        }
    }

    /// <summary>把 Boss 的停留位置移動 delta（抓人前靠近玩家用）</summary>
    public void ShiftRest(Vector3 delta)
    {
        restPos += delta;
        transform.position += delta;
    }

    /// <summary>立刻轉向玩家（抓人前對準用）</summary>
    public void FacePlayerNow()
    {
        var cam = Camera.main;
        if (!cam) return;
        Vector3 to = Vector3.ProjectOnPlane(cam.transform.position - transform.position, Vector3.up);
        if (to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to) * Quaternion.Euler(0f, facingYawOffset, 0f);
    }

    /// <summary>模型正前方（世界座標、水平）</summary>
    public Vector3 ModelForward => Vector3.ProjectOnPlane(transform.rotation * Quaternion.Euler(0f, -facingYawOffset, 0f) * Vector3.forward, Vector3.up).normalized;

    // ── 受傷 ──────────────────────────────────────
    public void TakeDamage(int amount)
    {
        if (IsDead || amount <= 0) return;
        CurrentHp = Mathf.Max(0, CurrentHp - amount);
        Debug.Log($"[Boss] 受到 {amount} 傷害，剩 {CurrentHp}/{maxHp}");
        OnHealthChanged?.Invoke(CurrentHp, maxHp);

        if (CurrentHp <= 0) StartCoroutine(Die());
        else
        {
            StartCoroutine(Flash());
            if (animator) animator.SetTrigger("Hit");
        }
    }

    IEnumerator Flash()
    {
        SetTint(true);
        yield return new WaitForSeconds(hitFlashTime);
        if (!IsDead) SetTint(false);
    }

    IEnumerator Die()
    {
        IsDead = true;
        Debug.Log("[Boss] 章弒冥被打倒了！");
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (PlayerHealth.Instance) PlayerHealth.Instance.waterIsLethal = false;
        OnBossDefeated?.Invoke(this);
        var save = GameSaveManager.Instance;
        if (save)
        {
            if (!save.Data.bossDefeated)   // 第一次打倒 = 通關：停止計時、播恭喜畫面
            {
                save.Data.clearTimeSeconds = save.Data.totalPlayTimeSeconds;
                GameClearUI.Play(save.Data.clearTimeSeconds);   // 要在 RaiseCaught 之前，模型展示才會排在後面
            }
            save.Data.bossDefeated = true;
        }

        // 記錄到圖鑑（章弒冥 1000~1533kg）；獎勵倍率目前是 0，之後要給錢改 FishData 的倍率
        var catalog = WeaponCatalog.Load();
        if (catalog && catalog.bossSpecies) FishEvents.RaiseCaught(catalog.bossSpecies);

        var attacks = GetComponent<BossAttacks>();
        if (attacks) attacks.StopAll();

        if (animator)
        {
            // 攻擊圖層關掉，只留 Die
            for (int i = 1; i < animator.layerCount; i++) animator.SetLayerWeight(i, 0f);
            animator.SetTrigger("Die");
            yield return new WaitForSeconds(dieAnimTime);   // 動畫裡已經沉到水下
        }
        else
        {
            // 沒有動畫（舊模型）：用程式沉回海裡
            Vector3 from = transform.position;
            Vector3 to = from - Vector3.up * riseDepth * ModelScale;
            for (float t = 0f; t < 1f; t += Time.deltaTime / riseTime)
            {
                transform.position = Vector3.Lerp(from, to, t * t);
                yield return null;
            }
        }
        Destroy(gameObject);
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
