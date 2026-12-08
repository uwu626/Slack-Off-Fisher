// ════════════════════════════════════════════════════════
// [C2｜魚叉與魚] Projectile    資料夾：Scripts/C_Fishing
// 用途：投擲物（魚叉 / 三叉戟 / 漁網 / 炸彈）的飛行、命中判定、結算；同時定義 IDamageable 介面
// 掛在哪：魚叉 Prefab（需要 Rigidbody + Collider）
// 上游：C1 ThrowController（Launch 時交付初速與 D4 ToolData）
// 下游：C3 Fish（透過 IDamageable.TakeDamage 扣血）、C1 ThrowController.ReportResult（回報命中 / 未命中）
// 炸彈 / 漁網：D4 ToolData.areaRadius > 0 時，碰到任何東西就範圍結算（不需要另外的腳本）
// ════════════════════════════════════════════════════════
using UnityEngine;

// 魚要實作這個介面（程式 B 的魚生成器會用到）
// 之後有 Boss 也實作它，就能被魚叉打中，Projectile 不用改
public interface IDamageable
{
    void TakeDamage(int amount);   // 魚自己處理血量、翻肚、入背包
}

// 掛在魚叉 Prefab 上（需要 Rigidbody + Collider）
[RequireComponent(typeof(Rigidbody))]
public class Projectile : MonoBehaviour
{
    public string waterTag = "Water";  // 水面 Collider 設 Is Trigger 並加這個 Tag

    Rigidbody rb;
    ToolData tool;
    ThrowController owner;
    float launchTime;
    bool resolved;                     // 已經結算過就不再處理（避免重複回報）

    void Awake() => rb = GetComponent<Rigidbody>();

    // 拿在手上：關掉物理與碰撞，跟著手走
    public void SetHeld(bool held)
    {
        rb.isKinematic = held;
        GetComponent<Collider>().enabled = !held; // 拿在手上時不撞東西
    }

    // 投擲出去：開啟物理、設定初速
    public void Launch(Vector3 velocity, ToolData data, ThrowController from)
    {
        tool = data; owner = from;
        SetHeld(false);
        rb.velocity = velocity; // 升級到 Unity 6 時改成 rb.linearVelocity
        launchTime = Time.time;
    }

    void Update()
    {
        if (owner == null || resolved) return;
        // 讓魚叉頭朝飛行方向
        if (rb.velocity.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(rb.velocity);
        // 飛太久沒結果 → 算未命中
        if (Time.time - launchTime > tool.maxFlightTime) Resolve(false);
    }

    void OnCollisionEnter(Collision c) => HandleHit(c.collider);
    void OnTriggerEnter(Collider other) => HandleHit(other);

    // 命中判定：範圍工具 > 打到魚 > 掉進水
    void HandleHit(Collider other)
    {
        if (owner == null || resolved) return;

        if (tool.areaRadius > 0f) { Resolve(AreaDamage()); return; } // 漁網/炸彈：碰到任何東西就結算

        var target = other.GetComponentInParent<IDamageable>();
        if (target != null) { target.TakeDamage(tool.damage); Resolve(true); }
        else if (other.CompareTag(waterTag)) Resolve(false);
    }

    // 以目前位置為中心畫一個球，範圍內所有可被打的東西都受傷；有打到任何一個就算命中
    bool AreaDamage()
    {
        bool hitAny = false;
        foreach (var col in Physics.OverlapSphere(transform.position, tool.areaRadius))
        {
            var target = col.GetComponentInParent<IDamageable>();
            if (target != null) { target.TakeDamage(tool.damage); hitAny = true; }
        }
        return hitAny;
    }

    // 結算：通知 ThrowController 回到可以再丟的狀態，0.5 秒後刪掉自己
    void Resolve(bool hit)
    {
        resolved = true;
        owner.ReportResult(hit);
        Destroy(gameObject, 0.5f); // 留一下讓水花/音效播完
    }
}
