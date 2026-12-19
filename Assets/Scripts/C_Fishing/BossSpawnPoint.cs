// ════════════════════════════════════════════════════════
// [C6｜魚叉與魚] BossSpawnPoint    資料夾：Scripts/C_Fishing
// 用途：標記 Boss 出現的固定位置
// 用法：建一個空物件放在海上（Y 就是 Boss 最後浮出來的高度），加上這支腳本
//       Scene 視窗會畫出紅色圓圈和箭頭（Boss 一開始面向的方向）
// ════════════════════════════════════════════════════════
using UnityEngine;

public class BossSpawnPoint : MonoBehaviour
{
    public float gizmoRadius = 3f;

    void OnDrawGizmos()
    {
        Vector3 p = transform.position;
        Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.9f);
        const int seg = 32;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
            Gizmos.DrawLine(p + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * gizmoRadius,
                            p + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * gizmoRadius);
        }
        Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized * gizmoRadius;
        Gizmos.DrawLine(p, p + f);
        Gizmos.DrawLine(p, p + Vector3.up * gizmoRadius);
    }
}
