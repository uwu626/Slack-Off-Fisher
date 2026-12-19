// ════════════════════════════════════════════════════════
// [C7｜魚叉與魚] SeaArea    資料夾：Scripts/C_Fishing
// 用途：判斷某個位置是不是「開放的海水」：
//   - 往下打射線，第一個碰到的地形（海底 / 島）要在魚的下方，留一點空間
//     → 魚不會生在島上、碼頭上（看起來像在空中），也不會卡進海底
//   - 魚身體的範圍內不能碰到任何地形（不會穿模進島的側面）
//   - 下面完全沒有地形（超出海底範圍）也算不合格，避免魚掉到地圖外找不到
// 誰會用：C4 FishSpawner（挑生成點）、C3 Fish（挑游動目標）
// ════════════════════════════════════════════════════════
using UnityEngine;

public static class SeaArea
{
    /// <summary>海面的世界高度。全遊戲只看這一個值：在 GameSystems 的 GameManager → 海面 調整（或拖入海面物件自動讀取）</summary>
    public static float WaterSurfaceY
    {
        get
        {
            var gm = GameManager.Instance;
#if UNITY_EDITOR
            if (!gm && !Application.isPlaying) gm = Object.FindAnyObjectByType<GameManager>();   // 編輯器裡畫 Gizmo 用
#endif
            return gm ? gm.WaterSurfaceY : DefaultWaterSurfaceY;
        }
    }
    public const float DefaultWaterSurfaceY = 6f;

    static readonly RaycastHit[] hits = new RaycastHit[16];
    static readonly Collider[] overlaps = new Collider[16];

    /// <summary>會動的東西（魚、Boss、投擲物、武器、玩家）不算地形</summary>
    public static bool IsTerrain(Collider c)
    {
        if (!c || c.isTrigger) return false;
        if (c.attachedRigidbody) return false;
        if (c is CharacterController) return false;
        if (c.GetComponentInParent<Fish>() || c.GetComponentInParent<BossController>()) return false;
        return true;
    }

    /// <summary>從水面上方往下，找到第一個地形的高度；找不到回傳 false</summary>
    public static bool TryGetGroundY(Vector3 xz, out float groundY)
    {
        groundY = float.NegativeInfinity;
        Vector3 from = new Vector3(xz.x, WaterSurfaceY + 50f, xz.z);
        int n = Physics.RaycastNonAlloc(from, Vector3.down, hits, 200f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.PositiveInfinity;
        bool found = false;
        for (int i = 0; i < n; i++)
        {
            if (!IsTerrain(hits[i].collider)) continue;
            if (hits[i].distance < best) { best = hits[i].distance; groundY = hits[i].point.y; found = true; }
        }
        return found;
    }

    /// <summary>
    /// center：魚身體中心；halfExtents：魚身體一半的大小（世界座標，未旋轉也可）；
    /// clearance：魚肚子到海底至少要留的距離
    /// </summary>
    public static bool IsOpenWater(Vector3 center, Vector3 halfExtents, float clearance = 0.3f)
    {
        // 1. 下面要有地形，而且在魚肚子下方夠深的地方
        if (!TryGetGroundY(center, out float groundY)) return false;
        float bellyY = center.y - halfExtents.y;
        if (groundY > bellyY - clearance) return false;

        // 2. 用比身體大一點、水平可轉向的範圍檢查，避免游動轉身時撞進島
        float r = Mathf.Max(halfExtents.x, halfExtents.z);
        Vector3 box = new Vector3(r, halfExtents.y, r) + Vector3.one * 0.2f;
        int n = Physics.OverlapBoxNonAlloc(center, box, overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (IsTerrain(overlaps[i])) return false;

        return true;
    }

    /// <summary>從 a 游到 b 的路上會不會撞到地形</summary>
    public static bool IsPathClear(Vector3 a, Vector3 b, float radius)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return true;
        int n = Physics.SphereCastNonAlloc(a, Mathf.Max(0.05f, radius), d / len, hits, len, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
            if (IsTerrain(hits[i].collider)) return false;
        return true;
    }
}
