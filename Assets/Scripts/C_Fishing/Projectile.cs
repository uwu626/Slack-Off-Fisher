// ════════════════════════════════════════════════════════
// [C2｜魚叉與魚] Projectile    資料夾：Scripts/C_Fishing
// 用途：投擲物（魚叉 / 三叉戟 / 漁網 / 炸彈 / Boss 召喚道具）的飛行、命中判定、結算；同時定義 IDamageable 介面
// 掛在哪：武器 Prefab（需要 Rigidbody + Collider；選單 SOF > 一鍵設定 會自動建好）
// 上游：C1 ThrowController（Launch 時交付初速與 D4 ToolData）
// 下游：C3 Fish / C5 BossController（IDamageable.TakeDamage）、C1 ThrowController.ReportResult、
//       A8 WeaponInventory（召喚成功時消耗道具）
// 判定規則：
//   單體（魚叉、三叉戟）：打到魚 = 命中；撞到島 / 沉到海面下 missDepth 公尺 = 未命中
//   範圍（漁網、炸彈）  ：範圍是正方形（areaRadius = 半邊長），以飛行方向擺正
//     炸彈：碰到東西或落到海面就爆炸結算，落水會噴水花（C9 FeedbackFX）
//     漁網：飛行時網口朝下、慢慢張開到範圍大小，有空氣阻力；
//           落水後往下沉（水的阻力很大），沉下去途中碰到的魚才算網到，沉到底才結算
//   召喚道具            ：落到海面 → 召喚 Boss 並消耗；撞到島 → 掉在地上（扣一個），撿起來還你（BossBaitGroundPickup）
// 命中輔助（單體武器）：
//   hitAssistRadius：判定變成「沿飛行路徑掃過的一根粗管子」，擦過魚身旁邊也算中（也避免飛太快穿過去）
//   homing：入水後會往附近的魚稍微轉彎
// ════════════════════════════════════════════════════════
using System.Collections.Generic;
using UnityEngine;

// 魚、Boss 都實作這個介面，就能被投擲物打中
public interface IDamageable
{
    void TakeDamage(int amount);
}

[RequireComponent(typeof(Rigidbody))]
public class Projectile : MonoBehaviour
{
    public string waterTag = "Water";  // 水面 Collider 設 Is Trigger 並加這個 Tag（目前場景沒有，改用下面的高度判斷）
    // 海面高度統一在 GameManager（GameSystems）調整
    float waterSurfaceY => SeaArea.WaterSurfaceY;
    [Tooltip("單體武器沉到海面下這麼深（公尺）= 沒射中。大魚肚子大約在海面下 2.5 公尺，所以預設 3.5")]
    public float missDepth = 3.5f;
    [Tooltip("結算後幾秒刪掉（魚叉、三叉戟；漁網看下面的「漁網」）")]
    public float destroyDelay = 0.5f;
    [Tooltip("Boss 召喚道具、炸彈最多飛幾秒（保險用，正常會先落海或落地）。其他武器看 ToolData 的 Max Flight Time")]
    public float mustLandMaxTime = 15f;

    [Header("命中輔助（只影響魚叉、三叉戟）")]
    [Tooltip("判定半徑（公尺）：魚身邊這麼近也算打中。0 = 只看碰撞體")]
    public float hitAssistRadius = 0.45f;
    [Tooltip("入水後會往這個範圍內最近的魚轉彎（公尺）。0 = 關閉")]
    public float homingRadius = 1.5f;
    [Tooltip("每秒最多轉幾度")]
    public float homingTurnRate = 240f;

    [Header("挑戰模式（設定選單切換）")]
    [Tooltip("魚叉、三叉戟的判定半徑（公尺），取代上面的 Hit Assist Radius。留一點點避免高速穿過魚")]
    public float challengeHitRadius = 0.05f;
    [Tooltip("勾選 = 挑戰模式入水後也會追魚")]
    public bool challengeHoming = false;
    [Tooltip("漁網、炸彈的範圍倍率（0.7 = 邊長剩 7 成）")]
    [Range(0.2f, 1f)] public float challengeAreaScale = 0.7f;
    [Tooltip("魚叉、三叉戟入水時，幾公尺內的魚會被嚇跑。0 = 關閉")]
    public float challengeScareRadius = 4f;

    [Header("漁網")]
    [Tooltip("丟出去後幾秒張開到完整大小")]
    public float netOpenTime = 0.6f;
    [Tooltip("落水後往下沉的速度（m/s）")]
    public float netSinkSpeed = 1.6f;
    [Tooltip("落水後最多沉多深（公尺），沉到就結算")]
    public float netSinkDepth = 3f;
    [Tooltip("網子的厚度判定（公尺）：網子上下這麼近的魚會被網到")]
    public float netCatchThickness = 0.8f;
    [Tooltip("落水那一刻，水平速度剩下幾成（水的阻力）")]
    [Range(0f, 1f)] public float netWaterSpeedKeep = 0.15f;
    [Tooltip("沉的時候水平速度每秒減少的比例（越大越快停）")]
    public float netWaterDecel = 3f;
    [Tooltip("飛行時左右晃動的角度與速度")]
    public float netSwayAngle = 8f;
    public float netSwaySpeed = 2.5f;
    [Tooltip("沉到底結算後幾秒刪掉")]
    public float netDestroyDelay = 1.2f;

    [Header("範圍判定（炸彈）")]
    [Tooltip("炸彈爆炸往水面下炸多深（公尺）")]
    public float blastDepth = 3.5f;
    [Tooltip("爆炸範圍從海面往上多高也算（公尺，打得到浮上來的魚）")]
    public float blastAboveWater = 0.5f;
    [Tooltip("炸彈落水（或落地）後過幾秒才爆炸")]
    public float bombFuseTime = 0.5f;
    [Tooltip("炸彈在水裡的阻力（越大沉得越慢）")]
    public float bombWaterDrag = 4f;
    [Tooltip("落水那一刻速度剩下幾成")]
    [Range(0f, 1f)] public float bombWaterSpeedKeep = 0.25f;
    [Tooltip("倒數時脹大的幅度（0.15 = 最多大 15%）")]
    public float bombPulseScale = 0.15f;

    Rigidbody rb;
    Vector3 lastPos;
    Quaternion areaYaw = Quaternion.identity;   // 範圍正方形的方向（跟著丟出去的水平方向）

    // 漁網狀態
    Transform netVisual;
    Vector3 netVisualBaseScale;
    float netOpenScale = 1f;
    bool netSinking;
    float netSinkStartY;
    /// <summary>投擲物被丟出去（工具資料, 出手位置）：音效用</summary>
    public static event System.Action<ToolData, Vector3> OnLaunched;
    /// <summary>炸彈爆炸（工具資料, 爆炸位置, 是否在水裡）：音效用</summary>
    public static event System.Action<ToolData, Vector3, bool> OnBombExploded;

    readonly HashSet<IDamageable> netCaught = new();

    // 炸彈引信
    bool fuseLit;
    bool fuseInWater;
    float explodeAt;
    Vector3 fuseBaseScale;
    bool IsBomb => tool != null && tool.waterSplash && tool.areaRadius > 0f;

    // 落水 / 落地：開始倒數，水裡會慢慢往下沉
    void LightFuse(bool inWater)
    {
        if (fuseLit) return;
        fuseLit = true;
        fuseInWater = inWater;
        explodeAt = Time.time + bombFuseTime;
        fuseBaseScale = transform.localScale;
        if (inWater)
        {
            rb.drag = bombWaterDrag;   // 水的阻力
            rb.velocity *= bombWaterSpeedKeep;
        }
        else
        {
            rb.isKinematic = true;   // 卡在島上等爆炸
        }
        Debug.Log($"[Projectile] 炸彈引信點燃，{bombFuseTime} 秒後爆炸");
    }

    void UpdateFuse()
    {
        // 快爆炸時一閃一閃地脹大
        float left = explodeAt - Time.time;
        float pulse = 1f + bombPulseScale * Mathf.Abs(Mathf.Sin(Time.time * Mathf.Lerp(30f, 12f, left / Mathf.Max(0.01f, bombFuseTime))));
        transform.localScale = fuseBaseScale * pulse;
        if (left > 0f) return;

        Vector3 p = transform.position;
        if (fuseInWater) FeedbackFX.Splash(new Vector3(p.x, waterSurfaceY, p.z), AreaRadius);
        OnBombExploded?.Invoke(tool, p, fuseInWater);   // A5b SfxManager 播爆炸聲
        Resolve(AreaDamage(fuseInWater ? waterSurfaceY : p.y));
    }
    ToolData tool;
    ThrowController owner;
    float launchTime;
    bool challengeThrow;   // 出手時是挑戰模式：用力甩會飛超過 maxFlightTime，要等到落海 / 落地才結算
    bool resolved;

    RigidbodyInterpolation flightInterpolation;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        flightInterpolation = rb.interpolation;
    }

    // 拿在手上：關掉物理與碰撞，跟著手走
    // 注意：拿在手上時一定要關掉 Rigidbody 的插值（Interpolate）。
    //   插值會用「物理引擎記得的位置」覆蓋物件位置，玩家移動時手跟著走，武器卻被拉回原地（瞄準時邊走邊看到武器停在後面）
    public void SetHeld(bool held)
    {
        rb.interpolation = held ? RigidbodyInterpolation.None : flightInterpolation;
        rb.isKinematic = held;
        foreach (var c in GetComponents<Collider>()) c.enabled = !held;   // 只動根物件的碰撞體（模型上的保持關閉）
    }

    public void Launch(Vector3 velocity, ToolData data, ThrowController from)
    {
        tool = data; owner = from;
        SetHeld(false);
        rb.velocity = velocity; // 升級到 Unity 6 時改成 rb.linearVelocity
        rb.drag = data ? data.airDrag : 0f;
        launchTime = Time.time;
        challengeThrow = ThrowController.Challenge;
        lastPos = transform.position;

        Vector3 flat = Vector3.ProjectOnPlane(velocity, Vector3.up);
        areaYaw = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : Quaternion.identity;
        if (IsNet) PrepareNet();
        OnLaunched?.Invoke(data, transform.position);   // A5b SfxManager 播投擲聲
    }

    bool IsNet => tool != null && tool.isNet && tool.areaRadius > 0f;

    // 找出網子模型，算出「張開到範圍大小」要放大幾倍
    void PrepareNet()
    {
        var mf = GetComponentInChildren<MeshFilter>();
        var r = GetComponentInChildren<Renderer>();
        netVisual = mf ? mf.transform : (r ? r.transform : null);
        if (netVisual == transform) netVisual = null;   // 不縮放根物件（碰撞體在根上）
        if (!netVisual) return;
        // 縮放模型最上層（模型根），不要縮單一 Mesh
        while (netVisual.parent && netVisual.parent != transform) netVisual = netVisual.parent;
        netVisualBaseScale = netVisual.localScale;

        float width = 0.6f;
        if (mf && mf.sharedMesh)
        {
            Vector3 s = mf.sharedMesh.bounds.size;
            Vector3 ls = mf.transform.lossyScale;
            width = Mathf.Max(s.x * Mathf.Abs(ls.x), s.z * Mathf.Abs(ls.z));
        }
        netOpenScale = Mathf.Max(1f, AreaRadius * 2f / Mathf.Max(0.05f, width));
    }

    float AreaRadius => tool.areaRadius * (challengeThrow ? challengeAreaScale : 1f);
    bool scared;

    // 挑戰模式：武器入水的水花會把附近的魚嚇跑（一次出手只嚇一次）
    void ScareFish(Vector3 pos)
    {
        if (scared || !challengeThrow || challengeScareRadius <= 0f || pos.y > waterSurfaceY) return;
        scared = true;
        var done = new HashSet<Fish>();
        foreach (var col in Physics.OverlapSphere(pos, challengeScareRadius, ~0, QueryTriggerInteraction.Collide))
        {
            var fish = col.GetComponentInParent<Fish>();
            if (fish && done.Add(fish)) fish.Scare(pos);
        }
    }

    bool SingleTarget => tool != null && tool.areaRadius <= 0f && !tool.isBossSummon;

    void FixedUpdate()
    {
        if (owner == null || resolved) return;
        if (netSinking) { NetSinkStep(); return; }
        if (!SingleTarget) { lastPos = transform.position; return; }

        Vector3 pos = rb.position;
        if (!challengeThrow || challengeHoming) Homing(pos);

        // 從上一幀位置到現在掃一顆球：粗判定 + 防止高速穿過魚
        float hitRadius = challengeThrow ? challengeHitRadius : hitAssistRadius;
        if (hitRadius > 0f)
        {
            Vector3 d = pos - lastPos;
            float dist = d.magnitude;
            if (dist > 0.0001f)
            {
                IDamageable best = null;
                float bestDist = float.MaxValue;
                foreach (var h in Physics.SphereCastAll(lastPos, hitRadius, d / dist, dist, ~0, QueryTriggerInteraction.Collide))
                {
                    var target = TargetOf(h.collider);
                    if (target == null || (target is Fish f && f.IsDead)) continue;
                    if (h.distance < bestDist) { bestDist = h.distance; best = target; }
                }
                if (best != null) { best.TakeDamage(tool.damage); Resolve(true); return; }
            }
        }
        ScareFish(pos);   // 放在命中判定後面：正中的不會先跑掉
        lastPos = pos;
    }

    // 入水後往附近活著的魚微微轉彎（只轉方向，不加速）
    void Homing(Vector3 pos)
    {
        if (homingRadius <= 0f || pos.y > waterSurfaceY) return;
        Vector3 v = rb.velocity;
        if (v.sqrMagnitude < 0.01f) return;

        Vector3 bestDir = Vector3.zero;
        float bestDist = float.MaxValue;
        foreach (var col in Physics.OverlapSphere(pos, homingRadius, ~0, QueryTriggerInteraction.Collide))
        {
            var fish = col.GetComponentInParent<Fish>();
            if (!fish || fish.IsDead) continue;
            Vector3 to = col.bounds.center - pos;
            if (Vector3.Dot(to, v) <= 0f) continue;   // 已經在後面的不追
            float m = to.magnitude;
            if (m < bestDist) { bestDist = m; bestDir = to; }
        }
        if (bestDir == Vector3.zero) return;
        rb.velocity = Vector3.RotateTowards(v, bestDir, homingTurnRate * Mathf.Deg2Rad * Time.fixedDeltaTime, 0f);
    }

    void Update()
    {
        if (owner == null || resolved) return;

        if (IsNet)
        {
            // 漁網：保持水平、網口朝下（模型本身是網口朝上的碗形，所以翻 180 度），邊飛邊張開
            transform.rotation = areaYaw * Quaternion.Euler(180f, 0f, 0f) * Quaternion.Euler(0f, Mathf.Sin(Time.time * netSwaySpeed) * netSwayAngle, 0f);
            if (!netSinking)
            {
                SetNetOpen(Mathf.Clamp01((Time.time - launchTime) / Mathf.Max(0.01f, netOpenTime)));
                if (transform.position.y < waterSurfaceY) StartNetSinking();
                else if (Time.time - launchTime > (BossController.Active || challengeThrow ? Mathf.Max(tool.maxFlightTime, mustLandMaxTime) : tool.maxFlightTime)) Resolve(false);
            }
            return;
        }

        if (fuseLit) { UpdateFuse(); return; }

        // 長條武器頭朝飛行方向（炸彈也轉，不影響判定）
        if (rb.velocity.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(rb.velocity);

        float y = transform.position.y;

        // 範圍武器 / 召喚道具：碰到海面就結算
        if (y < waterSurfaceY && (tool.areaRadius > 0f || tool.isBossSummon))
        {
            if (tool.isBossSummon) { Resolve(TrySummonBoss()); return; }
            if (IsBomb) { LightFuse(true); return; }
            Resolve(AreaDamage(waterSurfaceY));
            return;
        }

        // 單體武器沉太深 → 一定沒射中
        if (y < waterSurfaceY - missDepth) { Resolve(false); return; }
        // 召喚道具、炸彈一定要落地 / 落海才有結果：往高處丟會飛超過 maxFlightTime，不能在半空中就刪掉
        // Boss 在 60 m 外，往高處丟要飛 4 秒以上，Boss 戰時所有武器都等到落海才算沒中
        bool mustLand = tool.isBossSummon || IsBomb || BossController.Active || challengeThrow;
        if (Time.time - launchTime <= (mustLand ? Mathf.Max(tool.maxFlightTime, mustLandMaxTime) : tool.maxFlightTime)) return;
        if (tool.isBossSummon)   // 真的一直沒落下來（卡住、飛出地圖）：沒有用掉，跟玩家說
            WeaponInventory.ShowMessage(Loc.Get("boss_bait_timeout", "相機沒有掉進海裡，已回到物品欄"));
        Resolve(false);
    }

    void OnCollisionEnter(Collision c) => HandleHit(c.collider);
    void OnTriggerEnter(Collider other) => HandleHit(other);

    void HandleHit(Collider other)
    {
        if (owner == null || resolved || netSinking) return;

        bool isWater = !string.IsNullOrEmpty(waterTag) && other.tag == waterTag;

        if (tool.isBossSummon)
        {
            if (isWater) Resolve(TrySummonBoss());
            else if (!other.isTrigger) DropBossBaitOnGround();   // 丟到島上：掉在地上，要走過去撿
            return;
        }

        if (IsBomb)
        {
            // 直接砸到 Boss（頭、身體或觸手）→ 當場爆炸，不會彈開掉進遠處的海裡
            // 例外：正抓著玩家的觸手就纏在身上，不然一丟出去就在自己臉上爆
            var tentacle = other.GetComponentInParent<BossTentacleHitbox>();
            if (!fuseLit && other.GetComponentInParent<BossController>() && !(tentacle && tentacle.IsHolding))
            {
                LightFuse(false);
                explodeAt = Time.time;
                Debug.Log("[Projectile] 炸彈砸到 Boss，立刻爆炸");
                return;
            }
            if (!fuseLit && !other.isTrigger && other.GetComponentInParent<IDamageable>() == null) LightFuse(false);
            return;
        }

        if (tool.areaRadius > 0f)
        {
            if (other.GetComponentInParent<IDamageable>() != null && transform.position.y < SeaArea.WaterSurfaceY) return;   // 碰到魚不算，交給範圍判定
            Resolve(AreaDamage(transform.position.y));   // 撞到島 / 碼頭：在落點直接結算（不會噴水花）
            return;
        }

        var target = TargetOf(other);
        if (target != null) { target.TakeDamage(tool.damage); Resolve(true); }
        else if (isWater) Resolve(false);
        else if (!other.isTrigger) Resolve(false);   // 撞到島、碼頭等實體 → 未命中，工具馬上回到手上
    }

    // 碰撞體 → 要扣血的對象。Boss 抓人的觸手有很多節，統一換成同一個對象，一次攻擊只算一下
    static IDamageable TargetOf(Collider c)
    {
        var tentacle = c.GetComponentInParent<BossTentacleHitbox>();
        return tentacle ? tentacle.Target : c.GetComponentInParent<IDamageable>();
    }

    // 正方形範圍（半邊長 areaRadius，方向跟著丟出去的水平方向），從 topY 往下 blastDepth 公尺
    // 範圍內所有可被打的東西都受傷（同一個目標只算一次）；有打到任何一個就算命中
    bool AreaDamage(float topY)
    {
        var done = new HashSet<IDamageable>();
        DamageInBox(topY + blastAboveWater, topY - blastDepth, done);
        Debug.Log($"[Projectile] {tool.toolName} 範圍結算，{AreaRadius * 2:0.#}×{AreaRadius * 2:0.#}m，打到 {done.Count} 個");
        return done.Count > 0;
    }

    void DamageInBox(float topY, float bottomY, HashSet<IDamageable> done)
    {
        Vector3 p = transform.position;
        float half = Mathf.Max(0.05f, (topY - bottomY) * 0.5f);
        var center = new Vector3(p.x, (topY + bottomY) * 0.5f, p.z);
        var extents = new Vector3(AreaRadius, half, AreaRadius);
        foreach (var col in Physics.OverlapBox(center, extents, areaYaw, ~0, QueryTriggerInteraction.Collide))
        {
            var target = TargetOf(col);
            if (target == null || (target is Fish f && f.IsDead) || !done.Add(target)) continue;
            target.TakeDamage(tool.damage);
        }
    }

    // ── 漁網 ──
    void StartNetSinking()
    {
        netSinking = true;
        netSinkStartY = SeaArea.WaterSurfaceY;
        rb.useGravity = false;
        rb.drag = 0f;
        Vector3 v = rb.velocity;
        rb.velocity = new Vector3(v.x * netWaterSpeedKeep, -netSinkSpeed, v.z * netWaterSpeedKeep);   // 水的阻力：水平速度幾乎被吃掉
        SetNetOpen(1f);
        foreach (var c in GetComponents<Collider>()) c.isTrigger = true;   // 沉的時候不要被魚或海底卡住
        Debug.Log($"[Projectile] 漁網落水，開始下沉");
    }

    void NetSinkStep()
    {
        float y = rb.position.y;
        // 網子現在的高度上下 netCatchThickness 的範圍內的魚都被網到
        DamageInBox(y + netCatchThickness * 0.5f, y - netCatchThickness * 0.5f, netCaught);

        // 水平速度慢慢停下來
        Vector3 v = rb.velocity;
        float k = Mathf.Clamp01(1f - netWaterDecel * Time.fixedDeltaTime);
        rb.velocity = new Vector3(v.x * k, -netSinkSpeed, v.z * k);

        bool hitBottom = SeaArea.TryGetGroundY(rb.position, out float groundY) && y <= groundY + 0.2f;
        if (y <= netSinkStartY - netSinkDepth || hitBottom)
        {
            Debug.Log($"[Projectile] 漁網沉到底，網到 {netCaught.Count} 個");
            Resolve(netCaught.Count > 0);
        }
    }

    void SetNetOpen(float t01)
    {
        if (!netVisual) return;
        float e = 1f - (1f - t01) * (1f - t01);   // 先快後慢地張開
        netVisual.localScale = netVisualBaseScale * Mathf.Lerp(1f, netOpenScale, e);
    }

    // Boss 召喚道具（相機）丟到地上：扣掉一個，相機留在地上變成可以撿的物品（BossBaitGroundPickup）
    void DropBossBaitOnGround()
    {
        resolved = true;
        owner.ReportResult(false);
        if (WeaponInventory.Instance) WeaponInventory.Instance.ConsumeBossSummonItem();
        WeaponInventory.ShowMessage(Loc.Get("boss_bait_dropped", "相機掉在地上了，走過去撿起來"));
        enabled = false;
        gameObject.AddComponent<BossBaitGroundPickup>();
    }

    bool TrySummonBoss()
    {
        if (BossController.Active)
        {
            // 沒有用掉：相機留在物品欄，跟玩家說原因
            WeaponInventory.ShowMessage(Loc.Get("boss_already_here", "Boss 已經在場上了"));
            return false;
        }
        if (!BossController.Summon()) return false;
        if (WeaponInventory.Instance) WeaponInventory.Instance.ConsumeBossSummonItem();
        return true;
    }

    // 結算：通知 ThrowController 回到可以再丟的狀態，0.5 秒後刪掉自己
    void Resolve(bool hit)
    {
        resolved = true;
        owner.ReportResult(hit);
        if (tool != null && tool.waterSplash) { Destroy(gameObject); return; }   // 炸彈炸掉就不見
        Destroy(gameObject, IsNet ? netDestroyDelay : destroyDelay);
    }
}
