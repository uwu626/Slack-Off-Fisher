// ════════════════════════════════════════════════════════
// [D3｜資料 Data] FishDatabase    資料夾：Scripts/D_Data
// 用途：魚的總表（全部稀有度 + 全部魚種）
// 誰會用：C4 FishSpawner（依階段抽稀有度後，用 RollSpeciesForSpawn 抽魚種）、
//         C3 Fish（舊流程：擊殺時 RollSpecies）、圖鑑（讀 fishes 清單）
// 注意：全遊戲只需要一份；新增 FishData 後一定要拖進 fishes，不然永遠抽不到
//       fishes 裡不要放 Boss（Legendary），Boss 是另外召喚的
// ════════════════════════════════════════════════════════
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "FishHunter/Fish Database", fileName = "FishDatabase")]
public class FishDatabase : ScriptableObject
{
    public List<RarityData> rarities = new();   // 拖入 RarityData（血量、游速）
    public List<FishData> fishes = new();       // 拖入會在海裡出現的 FishData

    // 舊流程：依 RarityData.spawnWeight 抽稀有度（新版 FishSpawner 改用階段表，保留給其他腳本）
    public RarityData RollRarity()
    {
        float total = 0f;
        foreach (var r in rarities) total += r.spawnWeight;

        float pick = Random.Range(0f, total);
        foreach (var r in rarities)
        {
            if (pick < r.spawnWeight) return r;
            pick -= r.spawnWeight;
        }
        return rarities[rarities.Count - 1];
    }

    public RarityData GetRarityData(Rarity rarity)
    {
        foreach (var r in rarities) if (r && r.rarity == rarity) return r;
        return null;
    }

    public List<FishData> GetSpecies(Rarity rarity) => fishes.FindAll(f => f && f.rarity == rarity);

    // 新流程：生成時就決定魚種（每種魚模型不同），同稀有度平分機率
    public FishData RollSpeciesForSpawn(Rarity rarity) => RollSpecies(rarity);

    // 從「該稀有度」的魚種池平均抽一種
    public FishData RollSpecies(Rarity rarity)
    {
        var pool = GetSpecies(rarity);
        if (pool.Count == 0)
        {
            Debug.LogWarning($"[FishDatabase] 沒有任何 {rarity} 稀有度的魚種資料！");
            return null;
        }
        return pool[Random.Range(0, pool.Count)];
    }
}
