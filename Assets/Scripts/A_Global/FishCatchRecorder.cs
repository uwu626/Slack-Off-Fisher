// ════════════════════════════════════════════════════════
// [A5｜全域管理] FishCatchRecorder    資料夾：Scripts/A_Global
// 用途：把釣魚系統（A4 FishEvents）接到存檔與圖鑑（GameSaveManager / FieldGuideManager）
// 運作：遊戲一開始自動訂閱，不用掛在任何物件上；場景裡有 GameSaveManager 就會寫入
// 流程：C3 Fish 被擊殺 → FishEvents.RaiseCaught → 這裡依 FishData 的重量範圍抽重量
//       → GameSaveManager.RecordFishCaught(fishId, weight) → 圖鑑解鎖、統計更新
// ════════════════════════════════════════════════════════
using UnityEngine;

public static class FishCatchRecorder
{
    // 抓到魚時是否把賣價直接加進玩家金錢（之後做商店賣魚的話保持 false）
    public static bool AddMoneyOnCatch = false;

    // 每抓到一隻就立刻存檔（VR 當機或直接拔掉頭盔時紀錄不會掉）
    public static bool SaveOnCatch = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        // 先取消再訂閱，避免關閉 Domain Reload 時重複訂閱
        FishEvents.OnFishCaught -= HandleFishCaught;
        FishEvents.OnFishCaught += HandleFishCaught;
    }

    private static void HandleFishCaught(FishData species)
    {
        if (species == null) return;

        GameSaveManager save = GameSaveManager.Instance;
        if (save == null)
        {
            save = Object.FindFirstObjectByType<GameSaveManager>(FindObjectsInactive.Include);
        }
        if (save == null)
        {
            Debug.LogWarning($"[FishCatchRecorder] 場景中沒有 GameSaveManager，{species.displayName} 沒有被記錄");
            return;
        }

        float weight = species.RollWeight();
        bool recorded = save.RecordFishCaught(species.fishId, weight);
        if (!recorded) return;   // ID 對不上時 GameSaveManager 會自己印警告

        Debug.Log($"[FishCatchRecorder] 記錄：{species.displayName}（{species.fishId}）{weight:0.00} kg");

        if (AddMoneyOnCatch) save.AddMoney(species.sellPrice);
        if (SaveOnCatch) save.SaveGame();
    }
}
