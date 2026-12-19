// ════════════════════════════════════════════════════════
// [A7｜玩家狀態] PlayerRespawnPoint    資料夾：Scripts/A_Global
// 用途：標記玩家死亡後的重生位置（小屋前）
// 用法：建一個空物件放在小屋門口的地面上，加上這支腳本
//       Scene 視窗會畫出綠色圓圈（站的位置）和藍色箭頭（重生後面向的方向）
//       旋轉物件讓藍色箭頭對著你想讓玩家看的方向
// ════════════════════════════════════════════════════════
using UnityEngine;

public class PlayerRespawnPoint : MonoBehaviour
{
    void OnDrawGizmos()
    {
        Vector3 p = transform.position;
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.8f);
        const int seg = 24;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
            Gizmos.DrawLine(p + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * 0.3f,
                            p + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * 0.3f);
        }
        Gizmos.DrawLine(p, p + Vector3.up * 1.6f);   // 大約的身高

        Gizmos.color = new Color(0.2f, 0.5f, 1f, 1f);
        Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 tip = p + Vector3.up * 0.05f + f * 0.8f;
        Gizmos.DrawLine(p + Vector3.up * 0.05f, tip);
        Gizmos.DrawLine(tip, tip - f * 0.2f + Vector3.Cross(Vector3.up, f) * 0.12f);
        Gizmos.DrawLine(tip, tip - f * 0.2f - Vector3.Cross(Vector3.up, f) * 0.12f);
    }
}
