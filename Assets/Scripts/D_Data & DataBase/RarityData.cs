// ════════════════════════════════════════════════════════
// [D2｜資料 Data] RarityData    資料夾：Scripts/D_Data
// 用途：「一個稀有度」的資料（模型、體型、血量、游速、出現權重），共 4 份
// 誰會用：D3 FishDatabase（依權重抽稀有度）、C3 Fish（Init 時套用）
// 建立方式：Project 視窗右鍵 > Create > FishHunter > Rarity Data
// ════════════════════════════════════════════════════════
using UnityEngine;

// 一個稀有度一份資料（共 4 份）：Project 視窗右鍵 > Create > FishHunter > Rarity Data
// GDD 4.4：魚生成時先抽稀有度，由這份資料決定外觀模型、血量、游速
[CreateAssetMenu(menuName = "FishHunter/Rarity Data", fileName = "NewRarity")]
public class RarityData : ScriptableObject
{
    public Rarity rarity = Rarity.Common;

    [Header("外觀")]
    public GameObject modelPrefab;          // 這個稀有度共用的魚模型（建模做好前先用方塊）
    public float bodyScale = 1f;            // 體型：越稀有越大

    [Header("戰鬥")]
    [Tooltip("這個稀有度的魚的血量。注意：Boss（傳說）不看這裡，Boss 血量在 Boss Prefab 的 BossController → Max Hp")]
    [Min(1)] public int maxHp = 1;

    [Header("游動")]
    public float swimSpeed = 1f;            // 公尺/秒

    [Header("生成")]
    [Min(0)] public float spawnWeight = 60f; // 抽中機率的權重，四份加起來不用剛好是 100
}
