// ════════════════════════════════════════════════════════
// [C5b｜魚叉與魚] BossAttacks    資料夾：Scripts/C_Fishing
// 用途：Boss（章弒冥）的攻擊 AI：投石、觸手抓人（抬高 → 刺觸手 3 下掙脫 / 逾時放下）
// 掛在哪：Boss Prefab 根物件（跟 BossController 同一個；沒掛的話 BossController 會自動補上）
// 動畫：Assets/Animation/SMC_Boss.controller（選單 SOF > Boss 新模型與動畫一鍵設定 會建好）
//   參數：Throw / GrabStart / GrabEscape / GrabRelease / GrabHurt / Hit / Die（Trigger）、GrabCaught（Bool）
//   動畫事件（FBX 匯入設定裡）：Throw 第 18 格 OnRockGrab、第 39 格 OnRockRelease；Grab_Reach 第 42 格 OnGrabCheck
// 抓技會「追著玩家」：觸手舉高時一直瞄準玩家，grabLockTime 秒後鎖定位置；鎖定後走出紅圈就能躲掉
//   事件會送到 Animator 那個物件上的 BossAnimEvents（本檔第二個類別，執行時自動加上），再轉給這裡
// VR 防暈：抓人時「不會」把玩家綁在觸手骨頭上（骨頭會抖），而是用固定曲線只做垂直移動，
//          3 秒升高 liftHeight 公尺、開頭結尾緩起緩停，期間畫面四周變暗
// 同檔案其他類別（都是執行時自動加，不用手動掛）：
//   BossAnimEvents（轉送動畫事件）、BossRock（石頭飛行與命中）、BossTentacleHitbox（被抓時可以刺的觸手）、GrabVignette（四周變暗）
// ════════════════════════════════════════════════════════
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(BossController))]
public class BossAttacks : MonoBehaviour
{
    [Header("攻擊節奏")]
    [Tooltip("Boss 升出水面後，多久開始第一次攻擊（秒）")]
    public float firstAttackDelay = 4f;
    [Tooltip("兩次攻擊之間隔幾秒（隨機，最少 ~ 最多）")]
    public Vector2 attackInterval = new Vector2(5f, 9f);
    [Tooltip("每次攻擊選「抓人」的機率（抓不到的距離會自動改投石）")]
    [Range(0f, 1f)] public float grabChance = 0.4f;
    [Tooltip("勾選 = 不自動攻擊（測試用，可以用下面的右鍵選單手動觸發）")]
    public bool disableAutoAttack = false;

    [Header("投石")]
    [Tooltip("石頭 Prefab（一鍵設定會指定 Assets/Prefab/Boss_Rock.prefab）")]
    public GameObject rockPrefab;
    [Tooltip("石頭從出手到落地幾秒（越長越好躲）")]
    public float rockFlightTime = 2f;
    [Tooltip("拋物線最高點比直線高出幾公尺（實際公尺，不跟著 Boss 放大）。出手點已經有 40 幾公尺高，太大會飛出玩家的視野")]
    public float rockArcHeight = 3f;
    public float rockDamage = 20f;
    [Tooltip("落點半徑（公尺），玩家在圈內就扣血")]
    public float rockHitRadius = 3f;
    [Tooltip("石頭的實際大小倍數（石頭模型直徑約 2.2 m；不跟著 Boss 放大）")]
    public float rockSize = 2f;
    [Tooltip("石頭還在觸手上時的大小倍數：Boss 在 60 m 外，太小看不到。飛行途中會慢慢縮回 Rock Size")]
    public float rockSizeInHand = 3f;
    [Tooltip("石頭出水要幾秒（從露出水面到離水約 20 m）。這時離玩家最近（約 27 m），看得最清楚；動畫原本只有 0.06 秒")]
    public float rockEmergeTime = 1.3f;
    [Tooltip("出水後舉過 Boss 頭頂要幾秒。動畫原本 0.19 秒")]
    public float rockLiftTime = 1.1f;
    [Tooltip("第幾格放手（動畫事件是第 39 格）。37.5 = 石頭剛從 Boss 頭後面甩出來，從正前方飛向玩家；39 會在玩家頭頂附近才放手，看不到")]
    [Range(36f, 39f)] public float rockReleaseFrame = 37.5f;
    [Tooltip("石頭後面的光暈顏色（不受霧影響，暴風雨裡也看得到）；Alpha 0 = 關掉")]
    public Color rockGlowColor = new Color(1f, 0.06f, 0.04f, 0.7f);
    [Tooltip("飛行時的拖尾顏色；Alpha 0 = 關掉")]
    public Color rockTrailColor = new Color(1f, 0.2f, 0.15f, 0.6f);
    [Tooltip("石頭本身調亮幾倍（1 = 原色）")]
    public float rockBrightness = 1.8f;
    [Tooltip("石頭在觸手尖的位置（RockSocket 骨頭的本地座標，會跟著石頭在手上的大小放大）")]
    public Vector3 rockHoldOffset = new Vector3(0f, 0.4f, 0f);

    [Header("抓人：瞄準（觸手會追著玩家的位置伸過去）")]
    [Tooltip("動畫裡觸手原本抓的位置：Boss 正前方幾公尺（模型原始大小；會自動乘上 BossController 的 modelScale）")]
    public float grabDistance = 22f;
    [Tooltip("動畫裡觸手原本纏住的高度：Boss 根物件上方幾公尺（改了動畫才需要改）")]
    public float grabHeight = 1.4f;
    [Tooltip("玩家腳底到「被纏住的位置（胸口）」的高度")]
    public float playerChestHeight = 1.25f;
    [Tooltip("玩家離 Boss 多近 ~ 多遠（實際公尺，不跟著放大）才會出抓技。觸手會自己伸縮到動畫的 0.3 ~ 1.6 倍去追玩家")]
    public Vector2 grabRangeMeters = new Vector2(15f, 70f);
    [Tooltip("開始抓技後幾秒「鎖定」玩家位置（觸手舉高瞄準的時間）。鎖定之後玩家走開就能躲掉")]
    public float grabLockTime = 0.6f;
    [Tooltip("從鎖定位置到觸手甩下去（判定）要幾秒。動畫原本是 1.15 秒，拉長的部分是觸手舉在空中蓄力停住")]
    public float grabStrikeDelay = 2f;
    [Tooltip("觸手捲下去的那一刻，玩家離鎖定位置多近算被抓到（公尺）")]
    public float grabCatchRadius = 2.5f;
    [Tooltip("鎖定前在玩家腳下顯示紅色預警圈（會跟著玩家，鎖定後停住）")]
    public bool showGrabWarning = true;

    [Header("抓人：抬高（VR 防暈）")]
    [Tooltip("抬高幾公尺（要配合動畫 Grab_Lift，動畫是 2 m）")]
    public float liftHeight = 2f;
    [Tooltip("抬高 / 放下花幾秒（動畫是 3 秒）")]
    public float liftTime = 3f;
    [Tooltip("被抓時畫面四周變暗")]
    public bool vignette = true;
    [Range(0f, 1f)] public float vignetteStrength = 0.75f;

    [Header("抓人：傷害與掙脫")]
    public float grabDamagePerSecond = 5f;
    [Tooltip("要刺觸手幾下才能掙脫")]
    public int hitsToEscape = 3;
    [Tooltip("刺觸手時，Boss 本身也扣多少血（0 = 不扣）")]
    public int tentacleHitBossDamage = 1;
    [Tooltip("最多勒住幾秒，時間到會自己把玩家放下")]
    public float grabMaxHoldTime = 12f;

    [Header("除錯")]
    public bool verboseLog = true;

    public bool IsAttacking { get; private set; }
    // Boss 放大倍數：動畫裡的距離（grabDistance、grabHeight）都要乘上它
    float S => boss ? boss.ModelScale : 1f;
    public bool IsGrabbingPlayer => grabbing;

    BossController boss;
    Animator anim;
    Transform rockSocket;
    readonly List<BossTentacleHitbox> hitboxes = new();
    GameObject heldRock;
    bool rockReleased, grabChecked, grabbing, escapeRequested;
    int tentacleHits;
    Coroutine loop;
    GameObject warningRing;
    GrabVignette vig;

    static readonly int P_Throw = Animator.StringToHash("Throw");
    static readonly int P_GrabStart = Animator.StringToHash("GrabStart");
    static readonly int P_GrabEscape = Animator.StringToHash("GrabEscape");
    static readonly int P_GrabRelease = Animator.StringToHash("GrabRelease");
    static readonly int P_GrabHurt = Animator.StringToHash("GrabHurt");
    static readonly int P_GrabCaught = Animator.StringToHash("GrabCaught");
    static readonly int P_GrabReachSpeed = Animator.StringToHash("GrabReachSpeed");
    static readonly int S_GrabReach = Animator.StringToHash("Grab_Reach");
    static readonly int P_ThrowSpeed = Animator.StringToHash("ThrowSpeed");
    static readonly int S_Throw = Animator.StringToHash("Throw");
    // Throw 動畫（64 格）：18 格在水底抓到石頭、22 格出水、23.5 格離水約 20 m、28 格舉到 Boss 頭頂，之後甩到頭後面、39 格放手
    const float ThrowFrames = 64f, EmergeStart = 22f, EmergeEnd = 23.5f, LiftEnd = 28f;
    // Grab_Reach 動畫：第 16~28 格是舉在空中蓄力（姿勢不動），第 42 格判定
    const float ReachHoldStart = 16f / 48f, ReachHoldEnd = 28f / 48f, ReachFps = 24f, ReachCheckFrame = 42f;

    // Animator 能不能用（有 Controller、物件有開）。不能用時只報一次原因，不會每幀洗版
    bool animWarned;
    bool AnimReady()
    {
        bool ok = anim && anim.isActiveAndEnabled && anim.runtimeAnimatorController;
        if (!ok && !animWarned)
        {
            animWarned = true;
            Debug.LogError(anim == null ? "[BossAttacks] 找不到 Animator"
                : $"[BossAttacks] Animator（{anim.name}）不能播動畫：Controller={(anim.runtimeAnimatorController ? anim.runtimeAnimatorController.name : "空的")}，" +
                  $"元件啟用={anim.enabled}，物件啟用={anim.gameObject.activeInHierarchy}，Avatar={(anim.avatar ? anim.avatar.name : "空的")}", anim ? anim : this);
        }
        return ok;
    }

    void Awake()
    {
        boss = GetComponent<BossController>();
        anim = boss.animator ? boss.animator : GetComponentInChildren<Animator>();
        if (anim && !anim.GetComponent<BossAnimEvents>()) anim.gameObject.AddComponent<BossAnimEvents>().attacks = this;

        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "RockSocket") rockSocket = t;
            var col = t.GetComponent<Collider>();
            if (col && col.isTrigger && t.name.StartsWith("T8_"))
            {
                var hb = t.gameObject.AddComponent<BossTentacleHitbox>();
                hb.attacks = this;
                col.enabled = false;
                hitboxes.Add(hb);
            }
        }
        var chain = new List<Transform>();
        for (int i = 0; ; i++)
        {
            Transform bone = null;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == $"T8_{i}") { bone = t; break; }
            if (!bone) break;
            chain.Add(bone);
        }
        if (chain.Count >= 9) t8 = chain.ToArray();
        else Debug.LogWarning("[BossAttacks] 找不到 T8_0 ~ T8_11 骨頭，抓技不會瞄準玩家");
        if (!anim) Debug.LogWarning("[BossAttacks] 找不到 Animator，Boss 不會攻擊（請跑 SOF > Boss 新模型與動畫一鍵設定）");
        if (!rockSocket) Debug.LogWarning("[BossAttacks] 模型裡沒有 RockSocket 骨頭，投石會從 Boss 中心丟出");
        if (hitboxes.Count == 0) Debug.LogWarning("[BossAttacks] T8 觸手沒有可以刺的碰撞體，被抓時只能等逾時（請重跑一鍵設定）");
    }

    void Start()
    {
        if (anim) loop = StartCoroutine(AttackLoop());
        if (PlayerHealth.Instance) PlayerHealth.Instance.OnDied += OnPlayerDied;
    }

    void OnDestroy()
    {
        if (PlayerHealth.Instance) PlayerHealth.Instance.OnDied -= OnPlayerDied;
        CleanupGrab(true);
        if (heldRock) Destroy(heldRock);
        if (warningRing) Destroy(warningRing);
    }

    /// <summary>Boss 被打倒時由 BossController 呼叫</summary>
    public void StopAll()
    {
        retargetGoal = 0f;
        if (loop != null) StopCoroutine(loop);
        loop = null;
        if (heldRock && !rockReleased) Destroy(heldRock);
        // 已經丟出去、還在空中的石頭也收掉：Boss 都倒了，玩家不該再被砸到（通關畫面時還可能被砸死）
        foreach (var r in FindObjectsByType<BossRock>(FindObjectsSortMode.None)) Destroy(r.gameObject);
        if (warningRing) Destroy(warningRing);
        if (grabbing) StartCoroutine(LowerAndFree(0f));
        foreach (var hb in hitboxes) hb.SetActive(false);
        IsAttacking = false;
    }

    // ── 攻擊迴圈 ─────────────────────────────────
    IEnumerator AttackLoop()
    {
        while (!boss.IsReady) yield return null;
        yield return new WaitForSeconds(firstAttackDelay);
        while (!boss.IsDead)
        {
            var ph = PlayerHealth.Instance;
            if (disableAutoAttack || ph == null || ph.IsBusy) { yield return null; continue; }

            if (Random.value < grabChance && PlayerInGrabRange()) yield return GrabRoutine();
            else yield return ThrowRoutine();

            yield return new WaitForSeconds(Random.Range(attackInterval.x, attackInterval.y));
        }
    }

    [ContextMenu("測試：投石")]
    public void DevThrow() { if (!IsAttacking && !boss.IsDead) StartCoroutine(ThrowRoutine()); }
    [ContextMenu("測試：抓人")]
    public void DevGrab() { if (!IsAttacking && !boss.IsDead) StartCoroutine(GrabRoutine()); }

    // ── 投石 ─────────────────────────────────────
    IEnumerator ThrowRoutine()
    {
        IsAttacking = true;
        rockReleased = false;
        if (verboseLog) Debug.Log("[BossAttacks] 投石");
        anim.SetTrigger(P_Throw);
        // 等動畫事件放開石頭；萬一事件沒設定，時間到就當作已經丟出
        // 等待時把「出水」和「舉過頭」兩段放慢，其他段維持原速
        int throwLayer = AnimReady() ? anim.GetLayerIndex("Throw") : -1;
        bool canSlow = throwLayer >= 0 && HasThrowSpeed();
        float limit = 3f + (canSlow ? rockEmergeTime + rockLiftTime : 0f);
        for (float t = 0f; t < limit && !rockReleased; t += Time.deltaTime)
        {
            if (throwLayer >= 0)
            {
                float frame = ThrowFrame(throwLayer);
                if (canSlow) anim.SetFloat(P_ThrowSpeed, ThrowSpeedAt(frame));
                if (heldRock && frame >= rockReleaseFrame) OnRockRelease();   // 比動畫事件早一點放手
            }
            yield return null;
        }
        if (canSlow) anim.SetFloat(P_ThrowSpeed, 1f);
        if (!rockReleased) { Debug.LogWarning("[BossAttacks] Throw 動畫沒有觸發 OnRockRelease 事件，請重跑一鍵設定"); OnRockRelease(); }
        yield return new WaitForSeconds(1f);   // 收招
        IsAttacking = false;
    }

    // Throw 動畫現在播到第幾格（沒在播 = -1）
    float ThrowFrame(int layer)
    {
        var st = anim.GetCurrentAnimatorStateInfo(layer);
        return st.shortNameHash == S_Throw ? st.normalizedTime * ThrowFrames : -1f;
    }

    float ThrowSpeedAt(float frame)
    {
        if (frame >= EmergeStart && frame < EmergeEnd) return SlowSpeed(EmergeEnd - EmergeStart, rockEmergeTime);
        if (frame >= EmergeEnd && frame < LiftEnd) return SlowSpeed(LiftEnd - EmergeEnd, rockLiftTime);
        return 1f;
    }

    // 讓 frames 格剛好播 seconds 秒的速度
    static float SlowSpeed(float frames, float seconds) => Mathf.Clamp(frames / ReachFps / Mathf.Max(0.01f, seconds), 0.03f, 3f);

    // 舊的 SMC_Boss.controller 沒有 ThrowSpeed 參數：照原速播，並提醒重跑設定
    bool throwSpeedChecked, throwSpeedOk;
    bool HasThrowSpeed()
    {
        if (throwSpeedChecked) return throwSpeedOk;
        throwSpeedChecked = true;
        foreach (var p in anim.parameters) if (p.nameHash == P_ThrowSpeed) throwSpeedOk = true;
        if (!throwSpeedOk) Debug.LogWarning("[BossAttacks] Animator 沒有 ThrowSpeed 參數，撈石頭會照原速播（很快）。請重跑 SOF > Boss 新模型與動畫一鍵設定");
        return throwSpeedOk;
    }

    // 動畫事件：觸手在水裡抓到石頭
    public void OnRockGrab()
    {
        if (heldRock) Destroy(heldRock);
        Transform parent = rockSocket ? rockSocket : transform;
        heldRock = rockPrefab ? Instantiate(rockPrefab, parent) : GameObject.CreatePrimitive(PrimitiveType.Sphere);
        if (!rockPrefab) { heldRock.transform.SetParent(parent, false); heldRock.transform.localScale = Vector3.one * 2f; }
        float inHand = Mathf.Max(0.1f, rockSizeInHand);
        heldRock.transform.localPosition = rockSocket ? rockHoldOffset * (inHand / Mathf.Max(0.1f, rockSize)) : Vector3.up * 5f;
        heldRock.transform.localRotation = Random.rotation;
        // 觸手放大 S 倍，石頭不要跟著變成 7 m 大：抵消父物件的縮放
        float parentScale = Mathf.Max(0.001f, parent.lossyScale.x);
        heldRock.transform.localScale = Vector3.one * (inHand / parentScale);
        heldRock.AddComponent<BossRockVisual>().Init(rockGlowColor, rockTrailColor, rockBrightness);
    }

    // 動畫事件：甩出去
    public void OnRockRelease()
    {
        if (rockReleased) return;
        rockReleased = true;
        if (!heldRock) OnRockGrab();
        var rock = heldRock; heldRock = null;
        rock.transform.SetParent(null, true);
        var br = rock.GetComponent<BossRock>();
        if (!br) br = rock.AddComponent<BossRock>();
        Vector3 target = PlayerFeet();
        br.Launch(target, rockFlightTime, rockArcHeight, rockDamage, rockHitRadius, rockSize);
    }

    // ── 抓人 ─────────────────────────────────────
    // 觸手瞄準：動畫是照「正前方 grabDistance、高 grabHeight」做的，
    // 每幀在 Animator 之後把整條 T8 觸手繞根部轉向玩家，並把前 8 節拉長 / 縮短，讓捲起來的地方剛好落在目標上
    Transform[] t8;
    Vector3 grabTarget;        // 世界座標：觸手要纏住的點（玩家胸口）
    float retargetWeight, retargetGoal;
    float liftOffset;          // 抬高時，動畫和玩家一起往上的高度

    bool PlayerInGrabRange()
    {
        if (!PlayerHealth.Instance) return false;
        float dist = Vector3.ProjectOnPlane(PlayerFeet() - transform.position, Vector3.up).magnitude;
        return dist >= grabRangeMeters.x && dist <= grabRangeMeters.y;
    }

    Vector3 PlayerChest() => PlayerFeet() + Vector3.up * playerChestHeight;

    IEnumerator GrabRoutine()
    {
        if (!PlayerInGrabRange() || t8 == null) { yield return ThrowRoutine(); yield break; }
        IsAttacking = true;
        grabChecked = false; escapeRequested = false; tentacleHits = 0; liftOffset = 0f;
        anim.SetBool(P_GrabCaught, false);
        if (verboseLog) Debug.Log("[BossAttacks] 抓人：瞄準玩家");

        boss.holdStill = true;          // 抓人期間不轉向、不晃，觸手才對得準
        boss.FacePlayerNow();
        anim.SetTrigger(P_GrabStart);
        retargetGoal = 1f;

        // 瞄準：觸手舉高時一直追著玩家，grabLockTime 秒後鎖定
        for (float t = 0f; t < grabLockTime; t += Time.deltaTime)
        {
            grabTarget = PlayerChest();
            ShowWarning(PlayerFeet() + Vector3.up * 0.05f);
            yield return null;
        }
        grabTarget = PlayerChest();
        ShowWarning(PlayerFeet() + Vector3.up * 0.05f);
        if (verboseLog) Debug.Log($"[BossAttacks] 鎖定位置 {grabTarget}，玩家現在走開就躲得掉");

        // 蓄力：把舉在空中停住的那一段放慢，讓「鎖定 → 甩下去」剛好 grabStrikeDelay 秒
        float natural = ReachCheckFrame / ReachFps - grabLockTime;                 // 不放慢時的秒數（約 1.15）
        float holdLen = (ReachHoldEnd - ReachHoldStart) * 48f / ReachFps;          // 蓄力段原本 0.5 秒
        float holdSpeed = holdLen / Mathf.Max(0.05f, holdLen + (grabStrikeDelay - natural));
        int grabLayer = AnimReady() ? anim.GetLayerIndex("Grab") : -1;
        for (float t = 0f; t < grabStrikeDelay + 1.5f && !grabChecked; t += Time.deltaTime)
        {
            if (grabLayer >= 0)
            {
                var st = anim.GetCurrentAnimatorStateInfo(grabLayer);
                bool inHold = st.shortNameHash == S_GrabReach && st.normalizedTime >= ReachHoldStart && st.normalizedTime < ReachHoldEnd;
                anim.SetFloat(P_GrabReachSpeed, inHold ? Mathf.Clamp(holdSpeed, 0.05f, 3f) : 1f);
            }
            yield return null;
        }
        anim.SetFloat(P_GrabReachSpeed, 1f);
        if (!grabChecked) OnGrabCheck();   // 動畫事件沒設定時的保險
        if (warningRing) Destroy(warningRing);

        if (!grabbing)
        {
            if (verboseLog) Debug.Log("[BossAttacks] 沒抓到（玩家躲開了）");
            yield return new WaitForSeconds(1.2f);   // Grab_Miss 拍進水裡
            retargetGoal = 0f;                       // 收回時慢慢放掉瞄準
            yield return new WaitForSeconds(0.8f);
            boss.holdStill = false;
            IsAttacking = false;
            yield break;
        }

        // 抓到：Grab_Reach 剩下 6 格 → Grab_Lift（3 秒）→ Grab_Hold
        yield return new WaitForSeconds(0.25f);
        yield return MovePlayerVertical(liftHeight, liftTime);
        foreach (var hb in hitboxes) hb.SetActive(true);

        float held = 0f, tick = 0f;
        while (!escapeRequested && held < grabMaxHoldTime && grabbing && !boss.IsDead)
        {
            held += Time.deltaTime; tick += Time.deltaTime;
            if (tick >= 1f)
            {
                tick -= 1f;
                if (PlayerHealth.Instance) PlayerHealth.Instance.TakeDamage(grabDamagePerSecond, "Boss 觸手");
            }
            yield return null;
        }
        foreach (var hb in hitboxes) hb.SetActive(false);
        if (!grabbing || boss.IsDead) { retargetGoal = 0f; boss.holdStill = false; IsAttacking = false; yield break; }

        if (escapeRequested)
        {
            if (verboseLog) Debug.Log("[BossAttacks] 玩家掙脫");
            anim.SetTrigger(P_GrabEscape);
            yield return LowerAndFree(0f);          // 觸手彈開的同時開始下降
        }
        else
        {
            if (verboseLog) Debug.Log("[BossAttacks] 勒太久，放下玩家");
            anim.SetTrigger(P_GrabRelease);
            yield return LowerAndFree(10f / 24f);   // Grab_Release 第 10 格才開始往下放
        }
        anim.SetBool(P_GrabCaught, false);
        retargetGoal = 0f;
        yield return new WaitForSeconds(1f);
        boss.holdStill = false;
        IsAttacking = false;
    }

    // 動畫事件：觸手捲到目標位置的那一格
    public void OnGrabCheck()
    {
        if (grabChecked) return;
        grabChecked = true;
        var ph = PlayerHealth.Instance;
        if (!ph || ph.IsBusy || boss.IsDead) return;
        Vector3 d = Vector3.ProjectOnPlane(PlayerChest() - grabTarget, Vector3.up);
        bool caught = d.magnitude <= grabCatchRadius;
        anim.SetBool(P_GrabCaught, caught);
        if (caught)
        {
            grabTarget = PlayerChest();   // 對到玩家實際位置（差不到 grabCatchRadius，看不出跳動）
            BeginGrab();
        }
    }

    void LateUpdate()
    {
        float speed = retargetGoal > retargetWeight ? 6f : 2f;
        retargetWeight = Mathf.MoveTowards(retargetWeight, retargetGoal, speed * Time.deltaTime);
        if (retargetWeight <= 0.001f || t8 == null) return;

        // 被抓住時，目標跟著玩家一起抬高 / 放下（動畫裡的觸手也同步抬高，所以參考點一起加）
        if (grabbing && PlayerHealth.Instance)
        {
            liftOffset = PlayerHealth.Instance.transform.position.y - playerBaseY;
            grabTarget = PlayerChest();
        }
        // 動畫裡觸手抬高 2 m（模型單位），放大後是 2×S；玩家實際抬高 liftHeight
        float animLift = liftOffset / Mathf.Max(0.01f, liftHeight) * 2f * S;
        Vector3 animPoint = transform.position + boss.ModelForward * grabDistance * S + Vector3.up * (grabHeight * S + animLift);
        RetargetChain(t8, animPoint, grabTarget, retargetWeight, CoilScale(S));
    }

    /// <summary>
    /// 把 T8 觸手從「動畫原本抓的點 animPoint」改成抓「target」：整條繞根部轉過去，前 8 節伸縮（0.3~1.6 倍）。
    /// 要在 Animator 更新之後呼叫（LateUpdate）。編輯器預覽 BossEditorPreview 也用這個。
    /// </summary>
    /// <summary>
    /// Boss 放大後，纏住玩家的那圈也會跟著變大、鬆垮。把圈縮到「玩家半徑 0.5 m + 觸手尖粗細」剛好貼身，又不會穿進頭盔
    /// （動畫裡圈的半徑 0.82、觸手尖平均半徑約 0.22，都是模型原始大小）
    /// </summary>
    public static float CoilScale(float modelScale)
    {
        float s = Mathf.Max(0.01f, modelScale);
        return Mathf.Clamp((0.5f + 0.22f * s) / (0.82f * s), 0.25f, 1f);
    }

    public static void RetargetChain(Transform[] chain, Vector3 animPoint, Vector3 target, float weight, float coilScale = 1f)
    {
        if (chain == null || chain.Length < 9 || weight <= 0f) return;
        Vector3 pivot = chain[0].position;
        Vector3 a = animPoint - pivot, d = target - pivot;
        if (a.sqrMagnitude < 0.01f || d.sqrMagnitude < 0.01f) return;
        Quaternion rot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(a, d), weight);
        float k = Mathf.Lerp(1f, Mathf.Clamp(d.magnitude / a.magnitude, 0.3f, 1.6f), weight);
        chain[0].rotation = rot * chain[0].rotation;                                 // 整條觸手繞根部轉向目標
        for (int i = 1; i <= 8 && i < chain.Length; i++) chain[i].localPosition *= k; // 伸出去的前 8 節拉長 / 縮短
        float c = Mathf.Lerp(1f, coilScale, weight);
        for (int i = 9; i < chain.Length; i++) chain[i].localPosition *= c;           // 捲的那 4 節縮到貼身
    }

    /// <summary>抓技各段動畫裡，觸手（和玩家）被抬高了多少（給編輯器預覽用）</summary>
    public static float AnimLiftAt(string clip, float t, float height = 2f, float duration = 3f)
    {
        switch (clip)
        {
            case "Grab_Lift": return height * LiftCurve(t / duration);
            case "Grab_Hold": return height;
            case "Grab_Release": return t < 10f / 24f ? height : height - height * LiftCurve((t - 10f / 24f) / duration);
            case "Grab_Escape": return height - height * LiftCurve(t / duration);
            default: return 0f;
        }
    }

    // ── 玩家被抓住：鎖移動、垂直移動、變暗 ─────
    CharacterController playerCC;
    float playerBaseY;

    void BeginGrab()
    {
        var ph = PlayerHealth.Instance;
        grabbing = true;
        if (ph.movement) ph.movement.ControlsLocked = true;   // 只鎖移動 / 跳躍，手還能丟三叉戟
        playerCC = ph.GetComponent<CharacterController>();
        if (playerCC) playerCC.enabled = false;                 // 關掉才能直接改高度
        playerBaseY = ph.transform.position.y;
        if (vignette) { vig = GrabVignette.Attach(); if (vig) vig.FadeTo(vignetteStrength, 0.4f); }
        if (verboseLog) Debug.Log("[BossAttacks] 抓到玩家");
    }

    // 垂直移動玩家：開頭結尾各 15% 緩起緩停，中間等速（跟 Grab_Lift 動畫同一條曲線）
    IEnumerator MovePlayerVertical(float height, float duration)
    {
        var ph = PlayerHealth.Instance;
        if (!ph) yield break;
        float startY = ph.transform.position.y;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            if (!grabbing || ph.IsDead) yield break;
            SetPlayerY(startY + height * LiftCurve(t / duration));
            yield return null;
        }
        SetPlayerY(startY + height);
    }

    public static float LiftCurve(float t)
    {
        const float e = 0.15f;
        t = Mathf.Clamp01(t);
        if (t < e) return t * t / (2f * e * (1f - e));
        if (t > 1f - e) return 1f - (1f - t) * (1f - t) / (2f * e * (1f - e));
        return (t - e / 2f) / (1f - e);
    }

    void SetPlayerY(float y)
    {
        var p = PlayerHealth.Instance.transform;
        p.position = new Vector3(p.position.x, y, p.position.z);
    }

    IEnumerator LowerAndFree(float delay)
    {
        if (!grabbing) yield break;
        if (delay > 0f) yield return new WaitForSeconds(delay);
        var ph = PlayerHealth.Instance;
        if (ph && !ph.IsDead)
        {
            float h = ph.transform.position.y - playerBaseY;
            if (h > 0.01f) yield return MovePlayerVertical(-h, liftTime * Mathf.Clamp01(h / Mathf.Max(0.01f, liftHeight)));
        }
        CleanupGrab(false);
    }

    void CleanupGrab(bool immediate)
    {
        if (!grabbing) return;
        grabbing = false;
        var ph = PlayerHealth.Instance;
        if (playerCC) playerCC.enabled = true;
        if (ph && !ph.IsDead && ph.movement) ph.movement.ControlsLocked = false;   // 死亡中由 PlayerHealth 自己解鎖
        if (vig) { if (immediate) Destroy(vig.gameObject); else vig.FadeTo(0f, 0.5f, true); }
        vig = null;
        foreach (var hb in hitboxes) if (hb) hb.SetActive(false);
    }

    void OnPlayerDied(string reason)
    {
        if (!grabbing) return;
        anim.SetTrigger(P_GrabRelease);
        CleanupGrab(true);   // PlayerHealth 會黑畫面傳送，不用慢慢放
    }

    // 觸手被刺中（BossTentacleHitbox 呼叫）
    public void OnTentacleHit(int damage)
    {
        if (!grabbing || escapeRequested) return;
        tentacleHits++;
        if (verboseLog) Debug.Log($"[BossAttacks] 觸手被刺 {tentacleHits}/{hitsToEscape}");
        if (tentacleHitBossDamage > 0) boss.TakeDamage(tentacleHitBossDamage);
        if (tentacleHits >= hitsToEscape) escapeRequested = true;
        else anim.SetTrigger(P_GrabHurt);
    }

    // ── 小工具 ───────────────────────────────────
    static Vector3 PlayerFeet()
    {
        var ph = PlayerHealth.Instance;
        var cam = Camera.main;
        if (!ph) return cam ? cam.transform.position - Vector3.up * 1.6f : Vector3.zero;
        Vector3 p = ph.transform.position;   // Rig 的地板 = 腳
        if (cam) { p.x = cam.transform.position.x; p.z = cam.transform.position.z; }   // 頭不一定在 Rig 中央
        return p;
    }

    void ShowWarning(Vector3 pos)
    {
        if (!showGrabWarning) return;
        if (warningRing) { warningRing.transform.position = pos; return; }
        warningRing = BossRock.MakeMarker(pos, grabCatchRadius, new Color(1f, 0.15f, 0.1f, 0.45f));
    }
}

// ════════════════════════════════════════════════════════
// 動畫事件轉送：Animator 只會把事件送到「同一個物件」上的腳本，所以掛在模型上再轉給 BossAttacks
// ════════════════════════════════════════════════════════
public class BossAnimEvents : MonoBehaviour
{
    public BossAttacks attacks;
    public void OnRockGrab() { if (attacks) attacks.OnRockGrab(); }
    public void OnRockRelease() { if (attacks) attacks.OnRockRelease(); }
    public void OnGrabCheck() { if (attacks) attacks.OnGrabCheck(); }
}

// ════════════════════════════════════════════════════════
// 石頭：拋物線飛到出手時玩家的位置，落地時圈內扣血；被玩家的武器打中會碎掉
// ════════════════════════════════════════════════════════
public class BossRock : MonoBehaviour, IDamageable
{
    Vector3 from, to;
    float duration, arc, damage, radius, t;
    bool flying;
    GameObject marker;
    Vector3 spin;
    Vector3 fromScale, toScale;

    public void Launch(Vector3 target, float flightTime, float arcHeight, float dmg, float hitRadius, float landSize)
    {
        fromScale = transform.localScale; toScale = Vector3.one * landSize;
        from = transform.position; to = target;
        duration = Mathf.Max(0.3f, flightTime); arc = arcHeight; damage = dmg; radius = hitRadius;
        spin = Random.onUnitSphere * 240f;
        flying = true; t = 0f;
        marker = MakeMarker(new Vector3(to.x, to.y + 0.05f, to.z), radius, new Color(1f, 0.35f, 0.1f, 0.45f));
        var col = GetComponent<Collider>();
        if (!col) { var sc = gameObject.AddComponent<SphereCollider>(); sc.isTrigger = true; }
    }

    void Update()
    {
        if (!flying) return;
        t += Time.deltaTime / duration;
        Vector3 p = Vector3.Lerp(from, to, t) + Vector3.up * (arc * 4f * t * (1f - t));
        transform.position = p;
        transform.localScale = Vector3.Lerp(fromScale, toScale, t);   // 在手上比較大，飛到玩家面前縮回正常大小
        transform.Rotate(spin * Time.deltaTime, Space.World);
        if (marker) marker.transform.localScale = new Vector3(radius * 2f, 0.02f, radius * 2f) * (0.6f + 0.4f * Mathf.PingPong(Time.time * 4f, 1f));
        if (t >= 1f) Land();
    }

    void Land()
    {
        flying = false;
        var ph = PlayerHealth.Instance;
        if (ph && !ph.IsBusy)
        {
            Vector3 feet = ph.transform.position;
            var cam = Camera.main;
            if (cam) { feet.x = cam.transform.position.x; feet.z = cam.transform.position.z; }
            if (Vector3.ProjectOnPlane(feet - to, Vector3.up).magnitude <= radius && Mathf.Abs(feet.y - to.y) < 3f)
                ph.TakeDamage(damage, "Boss 投石");
        }
        Break();
    }

    // 被魚叉 / 三叉戟打中：空中擊碎
    public void TakeDamage(int amount) { if (flying) Break(); }

    void Break()
    {
        flying = false;
        if (transform.position.y < SeaArea.WaterSurfaceY + 1f) FeedbackFX.Splash(new Vector3(transform.position.x, SeaArea.WaterSurfaceY, transform.position.z), 3f, 1.5f);
        if (marker) Destroy(marker);
        Destroy(gameObject);
    }

    void OnDestroy() { if (marker) Destroy(marker); }

    // 地上的半透明圓圈（落點 / 抓人預警）
    public static GameObject MakeMarker(Vector3 pos, float r, Color c)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "BossWarningRing";
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.position = pos;
        go.transform.localScale = new Vector3(r * 2f, 0.02f, r * 2f);
        var sh = Shader.Find("Sprites/Default");
        var rend = go.GetComponent<Renderer>();
        if (sh) rend.material = new Material(sh) { color = c };
        else rend.material.color = c;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }
}

// ════════════════════════════════════════════════════════
// 石頭的外觀：出水時噴水花、調亮、背後光暈、拖尾（讓暴風雨裡 60 m 外也看得到）— 程式自動加
//   光暈和拖尾用 Sprites/Default，這個 Shader 不受霧影響
// ════════════════════════════════════════════════════════
public class BossRockVisual : MonoBehaviour
{
    Transform glow;
    Material glowMat, trailMat;
    TrailRenderer trail;
    float radius = 1f;      // 石頭半徑（縮放 1 的時候）
    bool surfaced;
    static Texture2D s_GlowTex;

    public void Init(Color glowColor, Color trailColor, float brightness)
    {
        if (TryGetComponent(out SphereCollider sc)) radius = sc.radius;

        var mpb = new MaterialPropertyBlock();
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            var mat = r.sharedMaterial;
            if (!mat) continue;
            string prop = mat.HasProperty("_BaseColor") ? "_BaseColor" : mat.HasProperty("_Color") ? "_Color" : null;
            if (prop == null) continue;
            Color c = mat.GetColor(prop) * brightness; c.a = 1f;
            mpb.SetColor(prop, c);
            r.SetPropertyBlock(mpb);
        }

        var sh = Shader.Find("Sprites/Default");
        if (!sh) return;
        if (glowColor.a > 0.001f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "BossRockGlow";
            Destroy(go.GetComponent<Collider>());
            glow = go.transform;   // 不放在石頭底下，石頭會一直轉
            glowMat = new Material(sh) { mainTexture = GlowTexture(), color = glowColor };
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = glowMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
        }
        if (trailColor.a > 0.001f)
        {
            trail = gameObject.AddComponent<TrailRenderer>();
            trailMat = new Material(sh);
            trail.sharedMaterial = trailMat;
            trail.time = 0.5f;
            trail.minVertexDistance = 0.5f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.startColor = trailColor;
            trail.endColor = new Color(trailColor.r, trailColor.g, trailColor.b, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.emitting = false;
        }
    }

    // LateUpdate：觸手被 Animator 移動之後才跟上
    void LateUpdate()
    {
        float r = radius * transform.lossyScale.x;
        if (!surfaced)
        {
            if (transform.position.y < SeaArea.WaterSurfaceY) return;   // 還在水底，先不要露餡
            surfaced = true;
            FeedbackFX.Splash(new Vector3(transform.position.x, SeaArea.WaterSurfaceY, transform.position.z), 4f, 1f);
            if (glow) glow.gameObject.SetActive(true);
            if (trail) { trail.Clear(); trail.emitting = true; }
        }
        if (trail) trail.widthMultiplier = r * 1.2f;

        var cam = Camera.main;
        if (!glow || !cam) return;
        Vector3 away = transform.position - cam.transform.position;
        if (away.sqrMagnitude < 0.01f) return;
        away.Normalize();
        // 放在石頭後面：中間被石頭擋住，只看到外圍一圈光 → 石頭輪廓變清楚
        glow.SetPositionAndRotation(transform.position + away * r, Quaternion.LookRotation(away, Vector3.up));
        glow.localScale = Vector3.one * (r * 3.6f);
    }

    static Texture2D GlowTexture()
    {
        if (s_GlowTex) return s_GlowTex;
        const int n = 64;
        s_GlowTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "BossRockGlow" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x - (n - 1) * 0.5f, y - (n - 1) * 0.5f).magnitude / (n * 0.5f);
                float a = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.4f, 1f, d));
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        s_GlowTex.SetPixels32(px);
        s_GlowTex.Apply(false, true);
        return s_GlowTex;
    }

    void OnDestroy()
    {
        if (glow) Destroy(glow.gameObject);
        if (glowMat) Destroy(glowMat);
        if (trailMat) Destroy(trailMat);
    }
}

// ════════════════════════════════════════════════════════
// 被抓時可以刺的觸手（T8_8 ~ T8_11 骨頭上的 Trigger），只有被抓住時才開
// ════════════════════════════════════════════════════════
public class BossTentacleHitbox : MonoBehaviour, IDamageable
{
    public BossAttacks attacks;
    Collider col;
    void Awake() { col = GetComponent<Collider>(); }
    public void SetActive(bool on) { if (!col) col = GetComponent<Collider>(); if (col) col.enabled = on; }
    public void TakeDamage(int amount) { if (attacks) attacks.OnTentacleHit(amount); }
}

// ════════════════════════════════════════════════════════
// 被抓時畫面四周變暗（VR 防暈）：掛在相機前方的一圈黑色漸層
// ════════════════════════════════════════════════════════
public class GrabVignette : MonoBehaviour
{
    Mesh mesh;
    Color32[] colors;
    float current, target, speed;
    bool destroyWhenClear;
    const int Seg = 40;

    public static GrabVignette Attach()
    {
        var cam = Camera.main;
        if (!cam) return null;
        var go = new GameObject("GrabVignette");
        go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, Mathf.Max(cam.nearClipPlane * 1.5f, 0.2f));
        go.transform.localRotation = Quaternion.identity;
        var v = go.AddComponent<GrabVignette>();
        v.Build(go.transform.localPosition.z);
        return v;
    }

    void Build(float dist)
    {
        // 內圈透明 → 外圈黑；內圈半徑約對應 55° 視角
        float inner = dist * 0.52f, mid = dist * 0.9f, outer = dist * 4f;
        var verts = new Vector3[Seg * 3];
        colors = new Color32[Seg * 3];
        for (int i = 0; i < Seg; i++)
        {
            float a = i * Mathf.PI * 2f / Seg;
            var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
            verts[i] = d * inner; verts[Seg + i] = d * mid; verts[Seg * 2 + i] = d * outer;
        }
        var tris = new List<int>();
        for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < Seg; i++)
            {
                int a = ring * Seg + i, b = ring * Seg + (i + 1) % Seg, c = a + Seg, d = b + Seg;
                tris.AddRange(new[] { a, c, b, b, c, d });
            }
        mesh = new Mesh { vertices = verts };
        mesh.SetTriangles(tris, 0);
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = gameObject.AddComponent<MeshRenderer>();
        var sh = Shader.Find("Sprites/Default");
        r.sharedMaterial = new Material(sh) { renderQueue = 4000 };
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Apply();
    }

    public void FadeTo(float strength, float seconds, bool destroyAfter = false)
    {
        target = strength; speed = Mathf.Abs(target - current) / Mathf.Max(0.01f, seconds);
        destroyWhenClear = destroyAfter;
    }

    void Update()
    {
        current = Mathf.MoveTowards(current, target, speed * Time.deltaTime);
        Apply();
        if (destroyWhenClear && current <= 0.001f) Destroy(gameObject);
    }

    void Apply()
    {
        if (mesh == null) return;
        byte mid = (byte)(255 * current * 0.85f), full = (byte)(255 * current);
        for (int i = 0; i < Seg; i++)
        {
            colors[i] = new Color32(0, 0, 0, 0);
            colors[Seg + i] = new Color32(0, 0, 0, mid);
            colors[Seg * 2 + i] = new Color32(0, 0, 0, full);
        }
        mesh.colors32 = colors;
    }
}
