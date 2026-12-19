// ════════════════════════════════════════════════════════
// [D5｜資料 Data] WeaponCatalog    資料夾：Scripts/D_Data
// 用途：全部武器的清單（照商店解鎖順序）+ Boss 召喚道具 + Boss Prefab
// 位置：必須放在 Assets/Data/Resources/WeaponCatalog.asset（執行時用 Resources.Load 讀取）
//       選單 SOF > 一鍵設定魚、武器、Boss 會自動建立
// 誰會用：A8 WeaponInventory、A9 WeaponSelector、C5 BossController（召喚）
// ════════════════════════════════════════════════════════
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "FishHunter/Weapon Catalog", fileName = "WeaponCatalog")]
public class WeaponCatalog : ScriptableObject
{
    public const string ResourcePath = "WeaponCatalog";

    [Tooltip("照解鎖順序：魚叉 → 三叉戟 → 漁網 → 炸彈。生魚階段依「連續擁有到第幾把」決定")]
    public List<ToolData> weapons = new();

    [Header("Boss")]
    public ToolData bossSummonItem;
    public GameObject bossPrefab;
    [Tooltip("Boss 的魚種資料（章弒冥 chasm）：打倒時記錄到圖鑑")]
    public FishData bossSpecies;

    static WeaponCatalog cached;
    public static WeaponCatalog Load()
    {
        if (!cached) cached = Resources.Load<WeaponCatalog>(ResourcePath);
        return cached;
    }

    public ToolData FindById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var w in weapons) if (w && w.toolId == id) return w;
        if (bossSummonItem && bossSummonItem.toolId == id) return bossSummonItem;
        return null;
    }
}
