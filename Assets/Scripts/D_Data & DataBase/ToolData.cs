// ════════════════════════════════════════════════════════
// [D4｜資料 Data] ToolData    資料夾：Scripts/D_Data
// 用途：「一種捕魚工具」的資料（力道、傷害、範圍），木叉 / 三叉戟 / 漁網 / 炸彈各一份
// 誰會用：C1 ThrowController（取力道與投擲物）、C2 Projectile（取傷害與範圍）、
//         B5 WeaponSelector / B4 ShopController（顯示與解鎖）、A3 PlayerStatusController（已解鎖清單）
// 炸彈：不需要新腳本，建一份 areaRadius > 0 的 ToolData 即可（爆炸特效日後以附加程式碼處理）
// 建立方式：Project 視窗右鍵 > Create > FishHunter > Tool Data
// ════════════════════════════════════════════════════════
using UnityEngine;

// 每種工具一筆資料：Project 視窗右鍵 > Create > FishHunter > Tool Data
[CreateAssetMenu(menuName = "FishHunter/Tool Data", fileName = "NewTool")]
public class ToolData : ScriptableObject
{
    public string toolName = "木製魚叉";
    public GameObject projectilePrefab;   // 需掛 Projectile + Rigidbody + Collider

    [Header("投擲")]
    public float forceMultiplier = 1.5f;  // 力道倍率（三叉戟調高 = 飛更遠）
    public float maxFlightTime = 4f;      // 超過這個時間還沒結果就算未命中

    [Header("傷害")]
    public int damage = 1;
    public float areaRadius = 0f;         // 0 = 單體；>0 = 範圍（漁網、炸彈）
}
