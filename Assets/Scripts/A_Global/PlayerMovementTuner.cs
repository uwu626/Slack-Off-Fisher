// ════════════════════════════════════════════════════════
// [A5｜玩家移動] PlayerMovementTuner    資料夾：Scripts/A_Global
// 用途：集中調整移動手感 + 跳躍（XRI 2.5.4 沒有內建跳躍）
//       檔案最下面還有 XRSimulatorGuard（編輯器接真頭盔時自動關掉模擬器，原本獨立一支，已合併進來）
// 掛在哪：XR Interaction Setup > XR Origin (XR Rig)（有 CharacterController 的那個物件）
// 依賴：同一個 Rig 底下的 Move（DynamicMoveProvider）。
//       本腳本會「接管重力」，執行時自動把 Move 的 Use Gravity 關掉，不用手動改。
//       Move 的 Move Speed 也由本腳本的 walkSpeed 控制，請改這裡，不要改 Move。
//
// 操作：
//   Quest  → 左搖桿移動（右搖桿不會移動）、右搖桿左右轉視角、上下抬頭 / 低頭、右手 B 鍵跳躍
//            （A 鍵已被 HexInventoryController 拿去開物品欄，不能共用）
//   （掉海溺死、血量、重生由 A6 PlayerHealth 負責，本腳本只管移動）
//   身高校正：開始 1 秒後自動把視角調到 Eye Height；Quest 按下左搖桿、電腦按 O 可以重新校正
//            （重新校正也會把右搖桿抬頭 / 低頭的角度歸零）
//            （坐著玩、或頭盔的地板高度設錯時，視角會太低，校正後一律變成 Eye Height）
//   電腦   → WASD 移動、空白鍵跳躍、滑鼠轉頭（XR Device Simulator 的預設 FPS 模式）
//            ※ 空白鍵原本是模擬器的「操作右手」，已改成左 Alt（或按 Y 切換）
//            ※ 電腦的 WASD 會走真正的碰撞與重力；模擬器原本的「WASD 平移頭盔」會被本腳本關掉，
//              否則會穿牆、不會掉落，測不出真實手感
// ════════════════════════════════════════════════════════
using Unity.XR.CoreUtils;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public class PlayerMovementTuner : MonoBehaviour
{
    [Header("參照（留空會自動在子物件裡找）")]
    public ContinuousMoveProviderBase moveProvider;
    [Tooltip("選填：瞄準中禁止跳躍，避免跳躍速度混進投擲速度")]
    public ThrowController throwController;

    [Header("水平移動")]
    [Tooltip("走路速度 m/s（XRI 預設 1，偏慢）")]
    public float walkSpeed = 2f;
    [Range(0f, 1f), Tooltip("空中可控制的比例，1 = 跟地面一樣")]
    public float airControl = 1f;

    [Header("跳躍")]
    public bool enableJump = true;
    [Tooltip("跳躍高度（公尺）")]
    public float jumpHeight = 0.8f;
    [Tooltip("重力倍率，>1 落下更快、比較不飄")]
    public float gravityMultiplier = 1.5f;
    public float maxFallSpeed = 20f;
    [Tooltip("走出平台邊緣後仍可起跳的寬限時間（秒）")]
    public float coyoteTime = 0.12f;
    [Tooltip("落地前提早按跳也算數的時間（秒）")]
    public float jumpBufferTime = 0.15f;

    [Header("碰撞體（XRI 預設半徑只有 0.1，太細）")]
    [Tooltip("<= 0 則不覆寫")]
    public float capsuleRadius = 0.25f;
    public float stepOffset = 0.3f;
    public float slopeLimit = 45f;

    [Header("輸入綁定（可直接在 Inspector 改鍵）")]
    [Tooltip("模擬器裡右手 B 鍵 = 鍵盤 N")]
    public string[] jumpButtonBindings = { "<XRController>{RightHand}/{SecondaryButton}", "<Keyboard>/space" };

    public enum TurnStyle { Snap, Smooth }

    [Header("右搖桿轉視角（坐著玩、有線不方便轉頭時用）")]
    [Tooltip("Snap = 一次轉一個角度（比較不暈，建議）；Smooth = 連續轉")]
    public TurnStyle turnStyle = TurnStyle.Snap;
    [Tooltip("Snap 每次轉幾度")]
    public float snapTurnAngle = 45f;
    [Tooltip("Smooth 每秒轉幾度")]
    public float smoothTurnSpeed = 90f;
    [Tooltip("Snap：搖桿推超過這個值算一次")]
    [Range(0.2f, 0.95f)] public float snapThreshold = 0.6f;
    [Tooltip("Snap：一直推著不放，每隔幾秒再轉一次（0 = 要放開才能再轉）")]
    public float snapRepeatDelay = 0.5f;

    [Header("右搖桿上下抬頭 / 低頭（以頭為中心轉整個視野）")]
    [Tooltip("注意：VR 裡用搖桿改仰角很容易暈，不舒服就關掉")]
    public bool stickPitch = true;
    [Tooltip("每秒轉幾度")]
    public float pitchSpeed = 60f;
    [Tooltip("最多抬頭 / 低頭幾度")]
    public float maxPitch = 60f;
    [Range(0.1f, 0.9f)] public float pitchDeadzone = 0.4f;
    public string rightStickBinding = "<XRController>{RightHand}/{Primary2DAxis}";
    public float CurrentPitch => pitch;

    [Header("身高校正（戴頭盔時視角太低）")]
    public bool calibrateHeight = true;
    [Tooltip("校正後眼睛離地面的高度（公尺）")]
    public float eyeHeight = 1.6f;
    [Tooltip("開始後等幾秒再自動校正（等頭盔追蹤穩定）")]
    public float calibrateDelay = 1f;
    public string[] recalibrateBindings = { "<XRController>{LeftHand}/{Primary2DAxisClick}", "<Keyboard>/o" };

    [Header("電腦測試（只在 Editor / Windows 版有效，Quest 上自動忽略）")]
    [Tooltip("WASD 走真正的移動（有碰撞、有重力）")]
    public bool keyboardWalk = true;
    [Tooltip("關掉模擬器原本「WASD 平移頭盔」的功能，避免跟上面重複移動")]
    public bool disableSimulatorBodyTranslate = true;

    [Header("除錯")]
    public bool verboseLog = false;

    public bool IsGrounded { get; private set; }
    /// <summary>true = 鎖住所有移動與跳躍（死亡、過場時由 PlayerHealth 設定）</summary>
    public bool ControlsLocked
    {
        get => controlsLocked;
        set
        {
            controlsLocked = value;
            if (moveProvider) moveProvider.enabled = !value;
            if (value) verticalVelocity = 0f;
        }
    }
    bool controlsLocked;
    public float VerticalVelocity => verticalVelocity;

    CharacterController cc;
    InputAction jumpAction, keyboardMoveAction, recalibrateAction, rightStick;
    XROrigin origin;
    float pitch;
    bool pitchApplied;
    Vector3 offsetBasePos;
    Quaternion offsetBaseRot = Quaternion.identity;
    float verticalVelocity;
    float lastGroundedTime = -99f, lastJumpPressedTime = -99f;
    bool simulatorPatched;
    [Tooltip("站在地上時往下壓的速度（m/s，負數）。太接近 0 會在斜坡上一直判定「沒踩到地」導致跳不起來")]
    public float groundStickVelocity = -2f;

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        origin = GetComponent<XROrigin>();
        if (!moveProvider) moveProvider = GetComponentInChildren<ContinuousMoveProviderBase>(true);
        if (!throwController) throwController = GetComponentInChildren<ThrowController>(true);

        if (moveProvider)
        {
            moveProvider.useGravity = false;  // 重力改由本腳本處理，避免兩邊打架
            // 只用左搖桿移動：把右手的移動輸入拿掉（右搖桿留給轉視角、切換武器）
            if (moveProvider is ActionBasedContinuousMoveProvider ab) ab.rightHandMoveAction = default;
        }
        else
            Debug.LogWarning("[Movement] 找不到 Move Provider，搖桿不能走路");

        if (capsuleRadius > 0f) cc.radius = capsuleRadius;
        cc.stepOffset = Mathf.Min(stepOffset, cc.height * 0.5f);
        cc.slopeLimit = slopeLimit;

        jumpAction = new InputAction("Jump", InputActionType.Button);
        foreach (var b in jumpButtonBindings) jumpAction.AddBinding(b);

        recalibrateAction = new InputAction("RecalibrateHeight", InputActionType.Button);
        foreach (var b in recalibrateBindings) recalibrateAction.AddBinding(b);
        recalibrateAction.performed += _ => CalibrateHeight(true);

        rightStick = new InputAction("RightStick", InputActionType.Value, rightStickBinding);

        keyboardMoveAction = new InputAction("KeyboardMove", InputActionType.Value);
        keyboardMoveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
    }

    void OnEnable()  { jumpAction.Enable(); keyboardMoveAction.Enable(); recalibrateAction.Enable(); rightStick.Enable(); }
    void OnDisable() { jumpAction.Disable(); keyboardMoveAction.Disable(); recalibrateAction.Disable(); rightStick.Disable(); }
    void OnDestroy() { jumpAction.Dispose(); keyboardMoveAction.Dispose(); recalibrateAction.Dispose(); rightStick.Dispose(); }

    IEnumerator Start()
    {
        ApplyTurnSettings();
        yield return null;
        ApplyTurnSettings();   // 再套一次：避免其他腳本的 Start 在我們之後又改回去
        if (!calibrateHeight) yield break;
        yield return new WaitForSeconds(calibrateDelay);
        CalibrateHeight(false);
    }

    // 右搖桿轉視角：自己處理，不用 XRI 內建的 Snap / Continuous Turn Provider
    //   （XRI 那套跟右手 Controller Manager、輸入區段設定綁在一起，頭盔上回報只能往右轉，整套關掉改自己算）
    //   右手 Controller Manager 也關掉：它會在搖桿往上推時開瞬移
    //   （右手的射線、抓取、瞬移在場景裡本來就是關的，關掉它沒有其他影響）
    public void ApplyTurnSettings()
    {
        foreach (var m in GetComponentsInChildren<ActionBasedControllerManager>(true))
        {
            bool right = m.GetComponentInChildren<ThrowController>(true) || m.name.ToLower().Contains("right");
            if (right) m.enabled = false;
        }
        foreach (var t in GetComponentsInChildren<SnapTurnProviderBase>(true)) t.enabled = false;
        foreach (var t in GetComponentsInChildren<ContinuousTurnProviderBase>(true)) t.enabled = false;
    }

    bool snapArmed = true;
    float nextSnapTime;

    /// <summary>右搖桿左右：轉身（繞著頭轉，不會被甩開）</summary>
    void UpdateTurn(float dt)
    {
        if (controlsLocked || !origin || !origin.Camera) return;
        Vector2 s = rightStick.ReadValue<Vector2>();
        bool horizontal = Mathf.Abs(s.x) > Mathf.Abs(s.y);

        if (turnStyle == TurnStyle.Smooth)
        {
            if (horizontal && Mathf.Abs(s.x) > pitchDeadzone)
                origin.RotateAroundCameraUsingOriginUp(s.x * smoothTurnSpeed * dt);
            return;
        }

        bool pushed = horizontal && Mathf.Abs(s.x) > snapThreshold;
        if (!pushed) { if (Mathf.Abs(s.x) < 0.3f) snapArmed = true; return; }
        bool repeat = snapRepeatDelay > 0f && Time.time >= nextSnapTime;
        if (!snapArmed && !repeat) return;

        float angle = Mathf.Sign(s.x) * snapTurnAngle;   // 往左推 = 負角度 = 左轉
        origin.RotateAroundCameraUsingOriginUp(angle);
        snapArmed = false;
        nextSnapTime = Time.time + snapRepeatDelay;
        Debug.Log($"[Movement] Snap 轉向 {angle:+0;-0}°（搖桿 x = {s.x:F2}）");
    }

    /// <summary>右搖桿上下：以「頭」為中心把整個視野（含雙手）往上 / 下轉。腳和碰撞體不受影響</summary>
    void UpdatePitch(float dt)
    {
        if (!stickPitch || !origin || !origin.Camera || !origin.CameraFloorOffsetObject) return;

        if (!controlsLocked)
        {
            Vector2 s = rightStick.ReadValue<Vector2>();
            if (Mathf.Abs(s.y) > pitchDeadzone && Mathf.Abs(s.y) > Mathf.Abs(s.x))
                pitch = Mathf.Clamp(pitch - s.y * pitchSpeed * dt, -maxPitch, maxPitch);   // 往上推 = 抬頭
        }

        Transform offset = origin.CameraFloorOffsetObject.transform;
        if (Mathf.Abs(pitch) < 0.01f)
        {
            pitch = 0f;
            if (pitchApplied) RestoreOffset(offset);
            return;
        }

        if (!pitchApplied)
        {
            offsetBasePos = offset.localPosition;
            offsetBaseRot = offset.localRotation;
            pitchApplied = true;
        }

        // 繞著頭的位置轉，頭不會被甩開；轉軸用身體的左右方向（轉頭時畫面不會跟著歪）
        Vector3 head = origin.Camera.transform.localPosition;
        Quaternion r = Quaternion.AngleAxis(pitch, Vector3.right);
        offset.localRotation = offsetBaseRot * r;
        offset.localPosition = offsetBasePos + offsetBaseRot * (head - r * head);
    }

    void RestoreOffset(Transform offset)
    {
        offset.localPosition = offsetBasePos;
        offset.localRotation = offsetBaseRot;
        pitchApplied = false;
    }

    /// <summary>抬頭 / 低頭歸零</summary>
    public void ResetPitch()
    {
        pitch = 0f;
        if (pitchApplied && origin && origin.CameraFloorOffsetObject) RestoreOffset(origin.CameraFloorOffsetObject.transform);
    }

    /// <summary>把 Camera Offset 往上 / 下推，讓眼睛離地剛好 eyeHeight（不管真人站著、坐著或頭盔地板設錯）</summary>
    [ContextMenu("Calibrate Height Now")]
    public void CalibrateHeight(bool showMessage)
    {
        if (!origin || !origin.Camera || !origin.CameraFloorOffsetObject) return;
        ResetPitch();
        Transform offset = origin.CameraFloorOffsetObject.transform;
        float headY = origin.Camera.transform.localPosition.y;   // 頭盔回報的頭部高度（相對 Camera Offset）
        Vector3 p = offset.localPosition;
        offset.localPosition = new Vector3(p.x, eyeHeight - headY, p.z);
        if (verboseLog) Debug.Log($"[Movement] 身高校正：頭盔高度 {headY:F2}m → 視角 {eyeHeight:F2}m（Offset {eyeHeight - headY:F2}）");
        if (showMessage) WeaponInventory.ShowMessage(Loc.Get("hint_height_calibrated", "已重新校正視角高度"));
    }

    // 用 LateUpdate：確保在 Move Provider 的搖桿移動之後才處理鍵盤與垂直移動
    void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        UpdateTurn(dt);
        UpdatePitch(dt);
        if (!cc.enabled || controlsLocked) return;
        float now = Time.time;

        PatchSimulator();

        if (jumpAction.WasPressedThisFrame()) lastJumpPressedTime = now;
        if (IsGrounded) lastGroundedTime = now;

        bool aiming = throwController && throwController.CurrentState == ThrowController.State.Aiming;
        bool canJump = enableJump && !aiming
                       && now - lastGroundedTime <= coyoteTime
                       && verticalVelocity <= 0.01f;

        float g = Physics.gravity.y * gravityMultiplier;   // 負值

        if (canJump && now - lastJumpPressedTime <= jumpBufferTime)
        {
            verticalVelocity = Mathf.Sqrt(2f * -g * jumpHeight);
            lastJumpPressedTime = lastGroundedTime = -99f;
            IsGrounded = false;
            if (verboseLog) Debug.Log($"[Movement] 跳躍，初速 {verticalVelocity:F2} m/s");
        }
        else if (IsGrounded && verticalVelocity <= 0f)
        {
            verticalVelocity = groundStickVelocity;
        }
        else
        {
            verticalVelocity = Mathf.Max(verticalVelocity + g * dt, -maxFallSpeed);
        }

        float speed = walkSpeed * (IsGrounded ? 1f : airControl);
        if (moveProvider) moveProvider.moveSpeed = speed;

        Vector3 motion = Vector3.up * (verticalVelocity * dt) + KeyboardMotion(speed * dt);

        var flags = cc.Move(motion);
        IsGrounded = (flags & CollisionFlags.Below) != 0;
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0f) verticalVelocity = 0f; // 撞到天花板
    }

    // 電腦 WASD：朝「視線水平方向」移動，和搖桿移動的手感一致
    Vector3 KeyboardMotion(float distance)
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        if (!keyboardWalk) return Vector3.zero;
        // 模擬器正在操作左右手時（按住 Shift / Alt，或按 T / Y 切換），WASD 是拿來移手的，不走路
        var sim = XRDeviceSimulator.instance;
        if (sim != null && !sim.manipulatingFPS) return Vector3.zero;

        Vector2 input = Vector2.ClampMagnitude(keyboardMoveAction.ReadValue<Vector2>(), 1f);
        if (input == Vector2.zero) return Vector3.zero;

        var cam = Camera.main;
        if (!cam) return Vector3.zero;
        Vector3 forward = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cam.transform.right, Vector3.up).normalized;
        return (forward * input.y + right * input.x) * distance;
#else
        return Vector3.zero;
#endif
    }

    // 模擬器是執行後才生出來的，所以每幀檢查，找到後只改一次
    void PatchSimulator()
    {
#if UNITY_EDITOR || UNITY_STANDALONE
        if (simulatorPatched || !disableSimulatorBodyTranslate) return;
        var sim = XRDeviceSimulator.instance;
        if (sim == null) return;
        sim.keyboardBodyTranslateMultiplier = 0f;   // 關掉 WASD / Q / E 平移頭盔（會穿牆）
        simulatorPatched = true;
        if (verboseLog) Debug.Log("[Movement] 已關閉模擬器的 WASD 平移，改由角色控制器移動");
#endif
    }

    /// <summary>
    /// 把玩家「腳」傳送到 feetPosition，並讓「頭盔視線」面向 facing 的前方。
    /// VR 的頭不一定在 Rig 正中央，所以要用相機位置來對齊，不能直接設 transform。
    /// </summary>
    public void TeleportTo(Vector3 feetPosition, Quaternion facing)
    {
        bool wasEnabled = cc.enabled;
        cc.enabled = false;   // 關掉 CharacterController 才能直接改位置

        if (origin && origin.Camera)
        {
            Vector3 forward = Vector3.ProjectOnPlane(facing * Vector3.forward, Vector3.up);
            if (forward.sqrMagnitude > 0.0001f) origin.MatchOriginUpCameraForward(Vector3.up, forward.normalized);
            Vector3 headOffset = origin.Camera.transform.position - transform.position;
            headOffset.y = 0f;
            transform.position = feetPosition - headOffset;
        }
        else
        {
            transform.SetPositionAndRotation(feetPosition, facing);
        }

        cc.enabled = wasEnabled;
        verticalVelocity = 0f;
        IsGrounded = false;
        if (verboseLog) Debug.Log($"[Movement] 傳送到 {feetPosition}");
    }
}

// ════════════════════════════════════════════════════════
// XRSimulatorGuard（原本獨立一支，已合併到這裡）— 只在編輯器裡自動執行，不用掛
// 用途：在 Unity 編輯器裡按 Play 時，如果有接真的頭盔（Quest Link / Air Link），
//       自動關掉 XR Device Simulator，確保真頭盔的追蹤在運作
// 為什麼：模擬器啟動時預設會把「真的頭盔」從輸入系統移除，結果手把會動、但轉頭畫面不動
//   沒接頭盔時不會做任何事，鍵盤滑鼠測試照常
// ════════════════════════════════════════════════════════
#if UNITY_EDITOR
namespace SOF.EditorOnly
{
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using UnityEngine;
    using UnityEngine.InputSystem;
    using UnityEngine.InputSystem.XR;
    using UnityEngine.XR;
    using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

    public class XRSimulatorGuard : MonoBehaviour
    {
        static readonly List<UnityEngine.InputSystem.InputDevice> realHeadsets = new();

        // 場景載入前（模擬器還沒生出來）先記下真的頭盔裝置
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Snapshot()
        {
            realHeadsets.Clear();
            realHeadsets.AddRange(InputSystem.devices.Where(d => d is XRHMD && !(d is XRSimulatedHMD)));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            var go = new GameObject("XRSimulatorGuard (Auto)");
            DontDestroyOnLoad(go);
            go.AddComponent<XRSimulatorGuard>();
        }

        IEnumerator Start()
        {
            // 等模擬器和 OpenXR 都啟動完
            yield return null;
            yield return null;

            if (!XRSettings.isDeviceActive)
            {
                Destroy(gameObject);   // 沒有真頭盔：保留模擬器給鍵盤滑鼠用
                yield break;
            }

            var sim = XRDeviceSimulator.instance;
            if (sim)
            {
                Destroy(sim.gameObject);
                yield return null;   // 等它把模擬的頭盔、手把移除
            }

            // 把被模擬器拿掉的真頭盔裝回來（開場前記下的、或輸入系統的已斷線清單）
            int restored = 0;
            var candidates = realHeadsets.Concat(InputSystem.disconnectedDevices.Where(d => d is XRHMD && !(d is XRSimulatedHMD)));
            foreach (var d in candidates.Distinct().ToArray())
            {
                if (d == null || d.added) continue;
                try { InputSystem.AddDevice(d); restored++; }
                catch (System.Exception e) { Debug.LogWarning($"[XRSimulatorGuard] 無法接回 {d.name}：{e.Message}"); }
            }

            var hmds = InputSystem.devices.Where(d => d is XRHMD).Select(d => d.name).ToArray();
            Debug.Log($"[XRSimulatorGuard] 偵測到真的頭盔（{XRSettings.loadedDeviceName}），已關閉 XR Device Simulator。" +
                      $"接回 {restored} 個；目前頭盔裝置：{(hmds.Length > 0 ? string.Join(", ", hmds) : "無（頭部追蹤不會動！）")}");
            Destroy(gameObject);
        }
    }
}
#endif
