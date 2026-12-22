// ════════════════════════════════════════════════════════
// [C7｜魚叉與魚] BossBaitGroundPickup    資料夾：Scripts/C_Fishing
// 用途：Boss 召喚道具（smc camera）丟到地上之後，留在地上的那一台相機
// 掛在哪：不用掛。C2 Projectile 的相機撞到島 / 碼頭時自動加上
// 規則（相機是一次性物品）：
//   丟進海裡 → 召喚 Boss，消耗掉（Projectile 原本的流程）
//   丟到地上 → 先扣掉一個（A8 WeaponInventory.ConsumeBossSummonItem），相機留在地上
//     走過去抓起來（手直接抓或射線抓都可以）→ 還一個、放回物品欄（RestoreBossSummonItem），地上的相機消失
//     從地上滾進海裡 → 一樣召喚 Boss；Boss 已經在場上就把相機還給你
// 注意：相機在地上時離開遊戲 / 重開，那台相機就沒了（存檔裡已經扣掉）
// ════════════════════════════════════════════════════════
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

public class BossBaitGroundPickup : MonoBehaviour
{
    [Tooltip("掉進海面下多深算掉進海裡（公尺）")]
    public float seaDepth = 0.3f;

    XRGrabInteractable grab;
    bool done;

    void Start()
    {
        // 讓它真的掉在地上：有重力、不是 Trigger，才不會穿過島
        if (TryGetComponent(out Rigidbody rb))
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.velocity *= 0.3f;   // 撞到地上就不要再彈很遠（升級到 Unity 6 時改成 rb.linearVelocity）
            rb.drag = 0.5f;
            rb.angularDrag = 0.5f;
        }
        foreach (var c in GetComponents<Collider>())
        {
            c.enabled = true;
            c.isTrigger = false;
        }

        grab = GetComponent<XRGrabInteractable>();
        if (!grab) grab = gameObject.AddComponent<XRGrabInteractable>();
        grab.enabled = true;
        grab.throwOnDetach = false;
        grab.selectEntered.AddListener(OnGrabbed);
    }

    void OnDestroy()
    {
        if (grab) grab.selectEntered.RemoveListener(OnGrabbed);
    }

    void Update()
    {
        if (done) return;
        if (transform.position.y < SeaArea.WaterSurfaceY - seaDepth) FellIntoSea();
    }

    // 撿起來：還一個相機，地上這台消失
    void OnGrabbed(SelectEnterEventArgs args)
    {
        if (done) return;
        done = true;
        // 物品欄滿了時 RestoreBossSummonItem 自己會顯示提示
        if (WeaponInventory.Instance && WeaponInventory.Instance.RestoreBossSummonItem())
            WeaponInventory.ShowMessage(Loc.Get("boss_bait_picked", "撿回相機"));
        StartCoroutine(DestroyNextFrame());   // 等 XRI 這一幀的抓取流程跑完再刪
    }

    // 從地上滾進海裡：照樣召喚 Boss；Boss 已經在場上 → 還給玩家
    void FellIntoSea()
    {
        done = true;
        if (BossController.Summon())
        {
            Debug.Log("[Boss] 地上的相機滾進海裡，召喚 Boss");
        }
        else
        {
            if (WeaponInventory.Instance && WeaponInventory.Instance.RestoreBossSummonItem())
                WeaponInventory.ShowMessage(Loc.Get("boss_bait_returned", "相機掉進海裡，但 Boss 已經在場上，相機還給你"));
        }
        Destroy(gameObject);
    }

    IEnumerator DestroyNextFrame()
    {
        yield return null;
        Destroy(gameObject);
    }
}
