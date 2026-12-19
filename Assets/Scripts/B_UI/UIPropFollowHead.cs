// ════════════════════════════════════════════════════════
// [B｜介面] UIPropFollowHead    資料夾：Scripts/B_UI
// 用途：讓「選單」和「圖鑑」這種拿出來的介面道具一直浮在玩家面前
//   - 跟著頭的位置走（走路、跳、傳送都會跟上），不會留在原地
//   - 轉頭時不會黏在臉上晃：頭轉超過 followAngle 度，才慢慢轉回正前方（看兩側的按鈕比較舒服）
//   - 不受重力、不會掉地板、不會被撞飛
//   - 玩家用手抓住時暫停跟隨，可以自己挪位置；放手後就以「新位置」繼續跟（距離有上下限）
//   - 按鈕、翻頁、射線點擊都照常（只是改位置，不動裡面的 UI）
// 掛在哪：不用掛，執行時自動加到場景中所有 VRUIProp（選單、圖鑑）上
// 注意：這會蓋過設定頁的「介面套用重力」：選單和圖鑑一律懸浮
// ════════════════════════════════════════════════════════
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[DisallowMultipleComponent]
public class UIPropFollowHead : MonoBehaviour
{
    [Tooltip("頭轉超過幾度，道具才轉回正前方")]
    public float followAngle = 30f;
    [Tooltip("轉回正前方的速度（越大越快）")]
    public float turnSpeed = 4f;
    [Tooltip("跟上頭部位置的速度（越大越快）")]
    public float moveSpeed = 10f;
    [Tooltip("玩家自己挪位置時，離眼睛最近 / 最遠（公尺）")]
    public float minDistance = 0.35f;
    public float maxDistance = 1.2f;

    Transform head;
    Rigidbody rb;
    XRGrabInteractable grab;

    float anchorYaw;          // 道具目前「面向」的頭部水平角度
    bool turning;
    Vector3 localPos;         // 相對於（頭的位置 + anchorYaw）的位置
    Quaternion localRot;
    bool captured;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AttachToUIProps()
    {
        foreach (var p in FindObjectsByType<VRUIProp>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!p.GetComponent<UIPropFollowHead>()) p.gameObject.AddComponent<UIPropFollowHead>();
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grab = GetComponent<XRGrabInteractable>();
    }

    void OnEnable()
    {
        captured = false;   // 每次拿出來（HexInventoryController 已經放到視線前方）重新記位置
        if (grab) grab.selectExited.AddListener(OnReleased);
    }

    void OnDisable()
    {
        if (grab) grab.selectExited.RemoveListener(OnReleased);
    }

    void OnReleased(SelectExitEventArgs _) => captured = false;   // 放手：以新位置為準

    static float YawOf(Transform t) =>
        Quaternion.LookRotation(Vector3.ProjectOnPlane(t.forward, Vector3.up).sqrMagnitude > 0.0001f
            ? Vector3.ProjectOnPlane(t.forward, Vector3.up) : Vector3.forward).eulerAngles.y;

    void Capture()
    {
        anchorYaw = YawOf(head);
        Quaternion inv = Quaternion.Inverse(Quaternion.Euler(0f, anchorYaw, 0f));
        Vector3 rel = transform.position - head.position;
        float d = rel.magnitude;
        if (d < 0.0001f) rel = Vector3.forward * minDistance;
        else rel = rel / d * Mathf.Clamp(d, minDistance, maxDistance);
        localPos = inv * rel;
        localRot = inv * transform.rotation;
        captured = true;
    }

    void LateUpdate()
    {
        if (!head) { var cam = Camera.main; if (cam) head = cam.transform; else return; }

        // 玩家抓著：交給 XRI 控制
        if (grab && grab.isSelected) return;

        // 懸浮：不受重力、不被撞
        if (rb)
        {
            if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            rb.useGravity = false;
            rb.isKinematic = true;
        }

        if (!captured) Capture();

        // 頭轉太多才跟著轉
        float headYaw = YawOf(head);
        float diff = Mathf.DeltaAngle(anchorYaw, headYaw);
        if (Mathf.Abs(diff) > followAngle) turning = true;
        if (turning)
        {
            anchorYaw = Mathf.LerpAngle(anchorYaw, headYaw, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
            if (Mathf.Abs(Mathf.DeltaAngle(anchorYaw, headYaw)) < 2f) turning = false;
        }

        Quaternion yaw = Quaternion.Euler(0f, anchorYaw, 0f);
        Vector3 targetPos = head.position + yaw * localPos;
        Quaternion targetRot = yaw * localRot;
        float k = 1f - Mathf.Exp(-moveSpeed * Time.deltaTime);
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, targetPos, k),
                                         Quaternion.Slerp(transform.rotation, targetRot, k));
    }
}
