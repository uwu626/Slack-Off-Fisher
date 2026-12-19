// ════════════════════════════════════════════════════════
// [D4｜資料 Data] ToolData    資料夾：Scripts/D_Data
// 用途：「一種可以丟的東西」的資料：魚叉 / 三叉戟 / 漁網 / 炸彈，以及召喚 Boss 的道具
// 誰會用：C1 ThrowController（力道、投擲物）、C2 Projectile（傷害、範圍、召喚）、
//         A8 WeaponInventory（價格、是否擁有）、A9 WeaponSelector（切換）
// 建立方式：Project 視窗右鍵 > Create > FishHunter > Tool Data
//          或用選單 SOF > 一鍵設定魚、武器、Boss 自動建好
// ════════════════════════════════════════════════════════
using UnityEngine;

[CreateAssetMenu(menuName = "FishHunter/Tool Data", fileName = "NewTool")]
public class ToolData : ScriptableObject
{
    [Tooltip("存檔用代號，不要重複：harpoon / trident / net / bomb / boss_bait")]
    public string toolId = "harpoon";
    public string toolName = "木製魚叉";
    public GameObject projectilePrefab;   // 需掛 Projectile + Rigidbody + Collider
    [Tooltip("物品欄格子裡顯示的圖示（一鍵設定會自動產生）")]
    public Sprite icon;

    [Header("商店")]
    [Tooltip("價格（$）。0 = 免費")]
    public int price = 0;
    [Tooltip("勾選 = 起始武器（免費、購買時不用照順序）。玩家一樣要到小屋拿起來、放進物品欄才能用")]
    public bool isStarter = false;

    [Header("投擲")]
    public float forceMultiplier = 1.5f;  // 力道倍率（三叉戟調高 = 飛更遠）
    public float maxFlightTime = 4f;      // 超過這個時間還沒結果就算未命中
    [Tooltip("空氣阻力（Rigidbody Drag）。漁網張開後會被空氣拖慢、飄一下；0 = 沒有阻力。瞄準線會一起算進去")]
    public float airDrag = 0f;

    [Header("傷害")]
    public int damage = 1;
    [Tooltip("0 = 單體；>0 = 範圍武器，範圍是「正方形」，填的是半邊長：2.5 = 5×5 公尺、1 = 2×2 公尺")]
    public float areaRadius = 0f;

    [Header("範圍武器的表現")]
    [Tooltip("漁網：飛行時網口朝下、慢慢張開；落水後往下沉，沉下去途中網到的魚才算")]
    public bool isNet = false;
    [Tooltip("炸彈：落水爆炸時噴水花")]
    public bool waterSplash = false;

    [Header("Boss 召喚道具")]
    [Tooltip("勾選 = 丟進海裡會召喚 Boss，成功召喚後消耗一個")]
    public bool isBossSummon = false;
}
