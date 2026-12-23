// ════════════════════════════════════════════════════════
// [C1｜魚叉與魚] ThrowController    資料夾：Scripts/C_Fishing
// 用途：投擲手感核心。三種狀態：Ready（可瞄準）→ Aiming（瞄準中）→ Flying（飛行中）
//       並負責計算手速（GDD 5.3：最近 sampleWindow 秒的平均速度 × 工具力道倍率）
//       瞄準時畫出拋物線和落點（原本的 ThrowTrajectory 已合併進來，設定在最下面「瞄準線」）
// 掛在哪：右手控制器（XR Origin > Camera Offset > Right Controller）
// 上游：A1 GameManager 設定 InputEnabled；A8 WeaponInventory 呼叫 SetTool
// 下游：C2 Projectile（生成並 Launch）、D4 ToolData（力道倍率）
// ════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

// 掛在右手控制器（XR Origin > Camera Offset > Right Controller）上
public class ThrowController : MonoBehaviour
{
    public enum State { Ready, Aiming, Flying }

    [Header("輸入（指到 XRI Default Input Actions）")]
    public InputActionReference triggerAction; // XRI Right Interaction/Activate Value
    public InputActionReference gripAction;    // XRI Right Interaction/Select

    [Header("設定")]
    public Transform holdPoint;                // 工具在手上的位置（控制器底下的空物件）
    public ToolData currentTool;
    [Range(0.03f, 0.3f)] public float sampleWindow = 0.1f;   // GDD 5.3 速度窗口
    public float minThrowSpeed = 0.5f;         // 誤觸保護：低於此速度視為取消（m/s）
    public float triggerPressThreshold = 0.7f;
    public float triggerReleaseThreshold = 0.3f;
    [Tooltip("全部武器共用的力道倍率（乘在 ToolData 的力道上）。2.5 = 原本的 2.5 倍")]
    public float throwPowerMultiplier = 2.8f;
    [Tooltip("勾選：開始時手上沒有武器（不管 Current Tool 填什麼），要到小屋拿")]
    public bool startEmptyHanded = true;

    [Header("休閒模式：瞄準輔助（建議開著）")]
    [Tooltip("勾選：按住扳機時用「手把指的方向」決定落點，畫出來的線就是魚叉會飛的路線；\n" +
             "甩一下 + 放開扳機就照線丟出去（甩多大力不影響落點）。\n" +
             "不勾：純物理投擲（跟挑戰模式一樣的丟法）\n" +
             "玩家在設定選單切到「挑戰」時，不管這裡有沒有勾都會用純物理投擲")]
    public bool assistedAim = true;
    [Tooltip("輔助模式的出手速度（m/s）。越大丟越遠：16 → 斜 45 度約 26 公尺")]
    public float assistLaunchSpeed = 18f;
    [Tooltip("放開時用「幾秒前」的手把方向（甩手那一下會讓手把轉向，往回看才是你原本瞄的方向）")]
    [Range(0f, 0.4f)] public float assistAimLookback = 0.15f;
    [Tooltip("輔助模式也要甩一下才丟（手速超過 Min Throw Speed）；不勾 = 放開扳機就丟")]
    public bool assistRequireFlick = true;
    [Tooltip("指向用的物件，留空 = 這個控制器本身（手把前方）")]
    public Transform aimTransform;

    [Header("挑戰模式（玩家在設定選單切換：沒有瞄準線，甩多快就飛多遠）")]
    [Tooltip("挑戰模式手速至少要多快（m/s）才丟得出去。輕甩約 1、正常丟約 3、用力約 5")]
    public float challengeMinThrowSpeed = 2f;
    [Tooltip("挑戰模式的力道，1 = 原本的力道。覺得太難丟遠就調大")]
    [Range(0.5f, 2f)] public float challengePower = 1f;
    [Tooltip("挑戰模式的出手速度上限（m/s）。避免手把追蹤瞬間跳動時，武器飛到看不見的地方")]
    public float challengeMaxSpeed = 40f;

    [Header("移動補正（A5 移動系統加入後新增）")]
    [Tooltip("用玩家身體（XR Origin）當基準記錄手的位置。留空會自動找。\n" +
             "這樣走路、跳躍、Snap Turn 轉向都不會混進投擲速度")]
    public Transform trackingSpace;
    [Tooltip("勾選：邊走邊丟時，魚叉會額外帶上身體移動的速度（比較寫實）。\n" +
             "不勾：只算手甩出去的速度（比較好控制，建議）")]
    public bool inheritBodyVelocity = false;

    // 給程式 B 的狀態機訂閱：true = 有命中（含擊殺），false = 未命中
    public event Action<bool> OnThrowFinished;
    public event Action OnAimCancelled;

    public State CurrentState { get; private set; } = State.Ready;
    public bool InputEnabled = true;           // 程式 B 在非捕魚模式時設為 false

    [Header("除錯（測試完可關掉）")]
    public bool verboseLog = true;             // 在 Console 印出每個步驟
    public Key debugThrowKey = Key.F;          // 按這個鍵直接往前丟（不用甩滑鼠）
    public float debugThrowSpeed = 6f;

    // 瞄準期間每幀記錄的「時間 + 手的位置」，只保留最近 sampleWindow 秒
    readonly Queue<(float t, Vector3 pos)> samples = new();
    readonly Queue<(float t, Vector3 dir)> aimSamples = new();   // 輔助模式：手把方向歷史
    Projectile heldProjectile;
    bool waitTriggerRelease;                   // 取消後要先放開扳機才能再瞄準
    bool noToolPromptShown;                    // 沒武器的提示，按一次扳機只顯示一次
    CharacterController bodyController;        // inheritBodyVelocity 用
    Transform sampleSpace;                     // 記錄手的位置用的基準（Camera Offset）

    /// <summary>現在是不是挑戰模式（設定選單切換）</summary>
    public static bool Challenge => SettingsManager.IsChallengeMode;
    /// <summary>現在丟東西有沒有用瞄準輔助</summary>
    public bool UseAssist => assistedAim && !Challenge;
    float RequiredSpeed => Challenge ? challengeMinThrowSpeed : minThrowSpeed;

    void Awake()
    {
        if (startEmptyHanded) currentTool = null;
        InitAimLine();
        var origin = GetComponentInParent<XROrigin>();
        if (!trackingSpace)
        {
            if (origin) trackingSpace = origin.Origin ? origin.Origin.transform : origin.transform;
        }
        // 用 Camera Offset 當基準：右搖桿抬頭 / 低頭轉的是它，用 XR Origin 的話推搖桿會被當成甩手
        sampleSpace = trackingSpace;
        if (origin && origin.CameraFloorOffsetObject && transform.IsChildOf(origin.CameraFloorOffsetObject.transform))
            sampleSpace = origin.CameraFloorOffsetObject.transform;
        if (trackingSpace) bodyController = trackingSpace.GetComponent<CharacterController>();
        else Debug.LogWarning("[Throw] 找不到 XR Origin，手速會改用世界座標計算（移動時會不準）");
    }

    void OnEnable()  { triggerAction.action.Enable(); gripAction.action.Enable(); }
    void OnDisable() { triggerAction.action.Disable(); gripAction.action.Disable(); }

    void Update()
    {
        if (!InputEnabled) return;             // 非捕魚模式完全不讀輸入
        float trigger = triggerAction.action.ReadValue<float>();
        bool inventoryOpen = HexInventoryController.AnyOpen;   // 物品欄開著時扳機是拿來點格子的

        if (verboseLog && gripAction.action.WasPressedThisFrame())
            Log($"偵測到 Grip（目前狀態：{CurrentState}）");

        // 手上沒有武器（還沒到小屋拿、或沒放進物品欄）：按扳機只提示，不生東西
        if (currentTool == null || currentTool.projectilePrefab == null)
        {
            bool pressed = trigger > triggerPressThreshold;
            if (pressed && inventoryOpen) noToolPromptShown = true;
            if (pressed && !noToolPromptShown && CurrentState == State.Ready && !inventoryOpen)
            {
                noToolPromptShown = true;
                WeaponInventory.ShowMessage(Loc.Get("hint_no_weapon", "手上沒有武器：到小屋拿武器，放進物品欄"));
            }
            if (trigger < triggerReleaseThreshold) noToolPromptShown = false;
            return;
        }

        // 除錯丟擲：按 F 用固定速度往視線前方丟
        if (CurrentState == State.Ready && Keyboard.current != null
            && Keyboard.current[debugThrowKey].wasPressedThisFrame)
        {
            BeginAim();
            Vector3 dir = Camera.main ? Camera.main.transform.forward : holdPoint.forward;
            Launch(UseAssist ? AssistVelocity(AimForward) : dir * debugThrowSpeed, "除錯鍵");
            return;
        }

        switch (CurrentState)
        {
            case State.Ready:
                // 取消後要先放開扳機，避免扳機還按著就馬上又生出一根
                if (inventoryOpen) waitTriggerRelease = true;   // 點完格子要先放開扳機
                else if (waitTriggerRelease)
                {
                    if (trigger < triggerReleaseThreshold) waitTriggerRelease = false;
                }
                else if (trigger > triggerPressThreshold && !HexInventoryController.AnyItemHeld) BeginAim();   // 手上拿著物品欄的東西時不生武器
                break;

            case State.Aiming:
                RecordSample();
                // 按 Grip → 取消；扳機放開 → 投擲
                if (gripAction.action.WasPressedThisFrame()) { CancelAim(); waitTriggerRelease = true; }
                else if (trigger < triggerReleaseThreshold) Release();
                break;
        }
    }

    // 按下扳機：在手上生出魚叉，進入瞄準
    void BeginAim()
    {
        samples.Clear();
        aimSamples.Clear();
        var go = Instantiate(currentTool.projectilePrefab, holdPoint.position, holdPoint.rotation, holdPoint);
        heldProjectile = go.GetComponent<Projectile>();
        heldProjectile.SetHeld(true);
        CurrentState = State.Aiming;
        Log($"開始瞄準，{currentTool.toolName} 已生成");
    }

    // 每幀記錄手的位置，並丟掉超過 sampleWindow 秒的舊紀錄
    void RecordSample()
    {
        float now = Time.time;
        // 記錄「相對於玩家身體」的位置，身體移動 / 轉向不會被當成甩手
        Vector3 pos = sampleSpace ? sampleSpace.InverseTransformPoint(holdPoint.position) : holdPoint.position;
        samples.Enqueue((now, pos));
        while (samples.Count > 2 && samples.Peek().t < now - sampleWindow) samples.Dequeue();

        aimSamples.Enqueue((now, AimForward));
        while (aimSamples.Count > 1 && aimSamples.Peek().t < now - assistAimLookback - 0.1f) aimSamples.Dequeue();
    }

    Vector3 AimForward => (aimTransform ? aimTransform : transform).forward;

    // 輔助模式：取 assistAimLookback 秒前的手把方向（沒有那麼舊的紀錄就用最舊的）
    Vector3 AssistDirection(bool atRelease)
    {
        if (!atRelease || aimSamples.Count == 0) return AimForward;
        float target = Time.time - assistAimLookback;
        Vector3 dir = aimSamples.Peek().dir;
        foreach (var s in aimSamples) { if (s.t > target) break; dir = s.dir; }
        return dir;
    }

    Vector3 AssistVelocity(Vector3 dir) => dir.normalized * assistLaunchSpeed;

    bool FlickRequired()
    {
        if (!assistRequireFlick) return false;
#if UNITY_EDITOR || UNITY_STANDALONE
        if (XRDeviceSimulator.instance != null) return false;   // 電腦模擬器很難甩，放開扳機就丟
#endif
        return true;
    }

    // ── 瞄準線用 ──
    public Transform HoldPoint => holdPoint;
    public ToolData CurrentTool => currentTool;
    public float MinThrowSpeed => minThrowSpeed;

    /// <summary>如果現在放開扳機，魚叉會用多快的速度飛出去（跟 Release 的算法一樣）</summary>
    public Vector3 PredictLaunchVelocity()
    {
        if (currentTool == null) return Vector3.zero;
        if (UseAssist) return AssistVelocity(AimForward);   // 輔助模式：線一直跟著手把方向
        Vector3 v = GetAverageVelocity();
        if (v.magnitude < minThrowSpeed) return Vector3.zero;
        return PhysicalVelocity(v);
    }

    // 純物理投擲：手速 × 武器力道 × 共用倍率（挑戰模式另外有自己的倍率和上限）
    Vector3 PhysicalVelocity(Vector3 handVelocity)
    {
        Vector3 launch = handVelocity * currentTool.forceMultiplier * throwPowerMultiplier;
        if (Challenge) launch = Vector3.ClampMagnitude(launch * challengePower, challengeMaxSpeed);
        if (inheritBodyVelocity && bodyController) launch += bodyController.velocity;
        return launch;
    }

    // 用「最舊」和「最新」兩筆紀錄算平均速度 = 位移 ÷ 時間
    Vector3 GetAverageVelocity()
    {
        if (samples.Count < 2) return Vector3.zero;
        var first = samples.Peek();
        (float t, Vector3 pos) last = default;
        foreach (var s in samples) last = s;
        float dt = last.t - first.t;
        if (dt <= 0f) return Vector3.zero;
        Vector3 v = (last.pos - first.pos) / dt;
        // 轉回世界座標（TransformVector 會一併處理 XR Origin 的縮放）
        return sampleSpace ? sampleSpace.TransformVector(v) : v;
    }

    // 放開扳機：算手速，太慢視為取消，否則乘上力道倍率丟出去
    void Release()
    {
        Vector3 v = GetAverageVelocity();
        Log($"放開扳機，手速 {v.magnitude:F2} m/s（門檻 {RequiredSpeed}）");

        if (UseAssist)
        {
            if (FlickRequired() && v.magnitude < minThrowSpeed) { Log("沒有甩 → 視為取消"); CancelAim(); return; }
            Launch(AssistVelocity(AssistDirection(true)), "輔助投擲");
            return;
        }

        if (v.magnitude < RequiredSpeed)   // 誤觸保護；挑戰模式的門檻比較高
        {
            Log("手速太慢 → 視為取消");
            CancelAim();
            if (Challenge) WeaponInventory.ShowMessage(Loc.Get("hint_swing_harder", "甩得太慢，沒有丟出去"));
            return;
        }
        Launch(PhysicalVelocity(v), Challenge ? "挑戰模式投擲" : "投擲");
    }

    // 魚叉脫離手、開始飛行，狀態進入 Flying 等 Projectile 回報結果
    void Launch(Vector3 velocity, string source)
    {
        heldProjectile.transform.SetParent(null);
        heldProjectile.Launch(velocity, currentTool, this);
        // 魚叉從身體旁邊丟出，不忽略的話一出手就會撞到玩家自己的 CharacterController 而彈開
        // （IgnoreCollision 必須在 Launch 打開 Collider 之後呼叫才有效）
        if (bodyController && heldProjectile.TryGetComponent(out Collider projectileCol))
            Physics.IgnoreCollision(projectileCol, bodyController);
        heldProjectile = null;
        CurrentState = State.Flying;
        Log($"{source}：魚叉飛出，初速 {velocity.magnitude:F2} m/s");
    }

    // 取消瞄準：刪掉手上的魚叉，回到 Ready
    void CancelAim()
    {
        if (heldProjectile) Destroy(heldProjectile.gameObject);
        heldProjectile = null;
        CurrentState = State.Ready;
        Log("取消瞄準");
        OnAimCancelled?.Invoke();
    }

    // 切換到非捕魚模式時由 A3 PlayerStatusController 呼叫：瞄準中就收回魚叉
    // 注意：不要用 enabled = false 關掉本元件，OnDisable 會把 XRI 共用的扳機 / Grip 動作一起關掉
    public void ForceCancelAim()
    {
        if (CurrentState == State.Aiming) CancelAim();
        waitTriggerRelease = true;
    }

    // Projectile 結算時呼叫：工具「自動回到手上」= 回到 Ready
    public void ReportResult(bool hit)
    {
        CurrentState = State.Ready;
        Log(hit ? "結算：命中" : "結算：未命中");
        if (hit) HitHaptic();
        OnThrowFinished?.Invoke(hit);
    }

    [Header("命中回饋")]
    [Tooltip("打中時右手把震動的強度與時間")]
    [Range(0f, 1f)] public float hitHapticAmplitude = 0.7f;
    public float hitHapticDuration = 0.15f;

    void HitHaptic()
    {
        var c = GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.XRBaseController>();
        if (c) c.SendHapticImpulse(hitHapticAmplitude, hitHapticDuration);
    }

    void Log(string msg)
    {
        if (verboseLog) Debug.Log($"[Throw] {msg}");
    }

    // 換工具（WeaponSelector 呼叫）：瞄準 / 飛行中不能換；傳 null = 手上沒有武器
    public void SetTool(ToolData tool)
    {
        if (CurrentState != State.Ready) return;
        currentTool = tool;
    }

    // ════════════════ 瞄準線（拋物線 + 落點）════════════════
    [Header("瞄準線（原 ThrowTrajectory）── 按住扳機時畫出魚叉會飛的拋物線和落點")]
    public bool showAimLine = true;
    public Color aimLineStartColor = new Color(1f, 1f, 1f, 0.9f);
    public Color aimLineEndColor = new Color(0.4f, 0.9f, 1f, 0.6f);
    public float aimLineWidth = 0.012f;
    public float aimMarkerRadius = 0.25f;

    
    [Tooltip("每一段的時間（秒），越小越平滑")]
    public float aimLineTimeStep = 0.03f;
    [Tooltip("最多模擬幾秒")]
    public float aimLineMaxTime = 4f;
    [Tooltip("線在海面就停（魚在海面下一點點，看海面落點最準）")]
    public bool aimLineStopAtWater = true;
    [Tooltip("平滑程度：手速每幀跳動很大，稍微平均一下線才不會一直抖")]
    [Range(0f, 1f)] public float aimLineSmoothing = 0.5f;

    LineRenderer aimLine;
    LineRenderer aimMarker;
    Vector3 aimSmoothedVelocity;
    readonly Vector3[] aimPoints = new Vector3[256];
    const int AimMarkerSegments = 32;

    void InitAimLine()
    {
        var shader = Shader.Find("Sprites/Default");
        if (!shader) shader = Shader.Find("UI/Default");
        var mat = new Material(shader);

        aimLine = NewLine("ThrowTrajectoryLine", mat);
        aimLine.widthCurve = new AnimationCurve(new Keyframe(0f, aimLineWidth), new Keyframe(1f, aimLineWidth * 0.5f));
        aimLine.colorGradient = AimGradient(aimLineStartColor, aimLineEndColor);

        aimMarker = NewLine("ThrowLandingMarker", mat);
        aimMarker.loop = true;
        aimMarker.widthMultiplier = aimLineWidth * 1.5f;
        aimMarker.positionCount = AimMarkerSegments;
        aimMarker.colorGradient = AimGradient(aimLineEndColor, aimLineEndColor);

        HideAimLine();
    }

    LineRenderer NewLine(string objName, Material mat)
    {
        var go = new GameObject(objName);   // 不放在手底下，線用世界座標
        var lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.sharedMaterial = mat;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.numCapVertices = 2;
        return lr;
    }

    static Gradient AimGradient(Color a, Color b)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                  new[] { new GradientAlphaKey(a.a, 0f), new GradientAlphaKey(b.a, 1f) });
        return g;
    }

    void OnDestroy() => DestroyAimLine();

    void DestroyAimLine()
    {
        if (aimLine) Destroy(aimLine.gameObject);
        if (aimMarker) Destroy(aimMarker.gameObject);
    }

    void HideAimLine()
    {
        aimLine.enabled = false;
        aimMarker.enabled = false;
        aimSmoothedVelocity = Vector3.zero;
    }

    void LateUpdate()
    {
        if (!showAimLine || Challenge || CurrentState != State.Aiming || !holdPoint)
        {
            HideAimLine();
            return;
        }

        Vector3 v = PredictLaunchVelocity();
        if (v == Vector3.zero) { HideAimLine(); return; }   // 揮太慢，放開會被取消

        float k = UseAssist ? 0f : aimLineSmoothing;   // 輔助模式本來就穩，不用平滑（線才會跟出手完全一樣）
        aimSmoothedVelocity = aimSmoothedVelocity == Vector3.zero ? v : Vector3.Lerp(v, aimSmoothedVelocity, k);
        Simulate(holdPoint.position, aimSmoothedVelocity);
    }

    ToolData Tool => currentTool;

    void Simulate(Vector3 start, Vector3 velocity)
    {
        Vector3 g = Physics.gravity;
        Vector3 p = start;
        int count = 0;
        aimPoints[count++] = p;
        Vector3? landing = null;
        Vector3 landingNormal = Vector3.up;

        // 跟物理引擎一樣一步一步算（才能把空氣阻力算進去）
        float drag = Tool ? Tool.airDrag : 0f;
        float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : 0.02f;
        int stride = Mathf.Max(1, Mathf.RoundToInt(aimLineTimeStep / dt));   // 每幾步記一個點
        int maxSteps = Mathf.CeilToInt(aimLineMaxTime / dt);
        Vector3 v = velocity;
        Vector3 cur = start;
        for (int i = 1; i <= maxSteps && count < aimPoints.Length - 1; i++)
        {
            v += g * dt;
            if (drag > 0f) v *= Mathf.Clamp01(1f - drag * dt);
            cur += v * dt;
            if (i % stride != 0) continue;
            Vector3 next = cur;

            // 碰到地形（島、碼頭、海底）
            Vector3 seg = next - p;
            if (Physics.Raycast(p, seg.normalized, out RaycastHit hit, seg.magnitude, ~0, QueryTriggerInteraction.Ignore)
                && SeaArea.IsTerrain(hit.collider))
            {
                aimPoints[count++] = hit.point;
                landing = hit.point;
                landingNormal = hit.normal;
                break;
            }

            // 碰到海面
            if (aimLineStopAtWater && p.y >= SeaArea.WaterSurfaceY && next.y < SeaArea.WaterSurfaceY)
            {
                float k = (p.y - SeaArea.WaterSurfaceY) / (p.y - next.y);
                Vector3 w = Vector3.Lerp(p, next, k);
                aimPoints[count++] = w;
                landing = w;
                break;
            }

            aimPoints[count++] = next;
            p = next;
        }

        aimLine.positionCount = count;
        for (int i = 0; i < count; i++) aimLine.SetPosition(i, aimPoints[i]);
        aimLine.enabled = true;

        if (landing.HasValue)
        {
            var tool = Tool;
            if (tool && tool.areaRadius > 0f) DrawSquare(landing.Value, velocity, tool.areaRadius);
            else DrawMarker(landing.Value, landingNormal);
        }
        else aimMarker.enabled = false;
    }

    // 範圍武器：畫出實際打得到的正方形（方向跟著丟出去的水平方向，跟 Projectile 一樣）
    void DrawSquare(Vector3 center, Vector3 launchVelocity, float half)
    {
        Vector3 flat = Vector3.ProjectOnPlane(launchVelocity, Vector3.up);
        Quaternion yaw = flat.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(flat) : Quaternion.identity;
        int perSide = AimMarkerSegments / 4;
        var corners = new[] { new Vector3(-half, 0, -half), new Vector3(half, 0, -half), new Vector3(half, 0, half), new Vector3(-half, 0, half) };
        for (int side = 0; side < 4; side++)
            for (int j = 0; j < perSide; j++)
            {
                Vector3 local = Vector3.Lerp(corners[side], corners[(side + 1) % 4], j / (float)perSide);
                aimMarker.SetPosition(side * perSide + j, center + yaw * local + Vector3.up * 0.03f);
            }
        aimMarker.enabled = true;
    }

    void DrawMarker(Vector3 center, Vector3 normal)
    {
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, normal);
        for (int i = 0; i < AimMarkerSegments; i++)
        {
            float a = i * Mathf.PI * 2f / AimMarkerSegments;
            aimMarker.SetPosition(i, center + rot * (new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * aimMarkerRadius + Vector3.up * 0.02f));
        }
        aimMarker.enabled = true;
    }
}
