using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
// 若你使用的是 XR Interaction Toolkit 3.0 以上版本，請改用下方這行並註解掉上一行：
// using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class VRUIProp : MonoBehaviour
{
    [Header("未找到 SettingsManager 時的預設重力")]
    [SerializeField] private bool fallbackGravity = false;

    private Rigidbody rb;
    private XRGrabInteractable grabInteractable;
    private bool currentGravityEnabled;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabInteractable = GetComponent<XRGrabInteractable>();

        // 關閉 XRI 內建的放手強制重力，改由本腳本依設定精準控制
        grabInteractable.forceGravityOnDetach = false;
        // 啟用動態抓取點：從哪裡抓就固定在該相對位置，不會瞬移吸附到正中央
        grabInteractable.useDynamicAttach = true;
    }

    private void OnEnable()
    {
        SettingsManager.OnUIGravityChangedEvent += OnGravitySettingChanged;
        grabInteractable.selectExited.AddListener(OnReleased);

        SyncFromSettingsManager();
    }

    private void OnDisable()
    {
        SettingsManager.OnUIGravityChangedEvent -= OnGravitySettingChanged;
        grabInteractable.selectExited.RemoveListener(OnReleased);
    }

    private void Start()
    {
        SyncFromSettingsManager();
    }

    private void SyncFromSettingsManager()
    {
        SettingsManager manager = SettingsManager.Instance;
        if (manager == null)
        {
            manager = FindFirstObjectByType<SettingsManager>(FindObjectsInactive.Include);
            if (manager != null) manager.EnsureInitialized();
        }

        currentGravityEnabled = manager != null ? manager.IsUIGravityEnabled : fallbackGravity;
        ApplyPhysicsState();
    }

    private void OnGravitySettingChanged(bool isEnabled)
    {
        currentGravityEnabled = isEnabled;
        ApplyPhysicsState();
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        // 放開物件後立即套用目前的重力或懸浮狀態
        ApplyPhysicsState();
    }

    private void ApplyPhysicsState()
    {
        if (rb == null || grabInteractable == null) return;

        // 玩家正拿在手上時交由 XRI 控制移動，放手後才切換物理狀態
        if (grabInteractable.isSelected) return;

        if (currentGravityEnabled)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
        }
        else
        {
            rb.useGravity = false;
            // 僅在非 Kinematic 狀態下清零速度，避免 Unity 跳出不支援設定速度的警告
            if (!rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
        }
    }
}