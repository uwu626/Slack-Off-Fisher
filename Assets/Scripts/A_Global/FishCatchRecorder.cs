// ════════════════════════════════════════════════════════
// [A5｜全域管理] FishCatchRecorder    資料夾：Scripts/A_Global
// 用途：把釣魚系統（A4 FishEvents）接到存檔、圖鑑與金錢
// 運作：遊戲一開始自動訂閱，不用掛在任何物件上；場景裡有 GameSaveManager 就會寫入
// 流程：C3 Fish 被擊殺 → FishEvents.RaiseCaught → 這裡依 FishData 的重量範圍抽重量
//       → 算獎勵：(重量 ÷ 最小重量) × 倍率 → 直接加錢
//       → GameSaveManager.RecordFishCaught(fishId, weight) → 圖鑑解鎖、統計更新
//       → 第一次抓到這種魚時發出 OnFirstCatch（首次捕獲展示動畫用）
// 下游：B MoneyHUD 訂閱 OnRewarded 顯示「+$300 沉泥鰍 0.03kg」
// ════════════════════════════════════════════════════════
using System;
using UnityEngine;

public static class FishCatchRecorder
{
    // 抓到魚時直接把獎勵加進玩家金錢（目前的設計：殺魚直接拿錢）
    public static bool AddMoneyOnCatch = true;

    // 每抓到一隻就立刻存檔（VR 當機或直接拔掉頭盔時紀錄不會掉）
    public static bool SaveOnCatch = true;

    /// <summary>(魚種, 重量 kg, 獎勵 $)</summary>
    public static event Action<FishData, float, int> OnRewarded;

    /// <summary>某魚種第一次被捕獲（首次捕獲展示動畫訂閱這個）</summary>
    public static event Action<FishData> OnFirstCatch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Init()
    {
        // 先取消再訂閱，避免關閉 Domain Reload 時重複訂閱
        FishEvents.OnFishCaught -= HandleFishCaught;
        FishEvents.OnFishCaught += HandleFishCaught;
        OnRewarded = null;
        OnFirstCatch = null;
    }

    private static void HandleFishCaught(FishData species)
    {
        if (species == null) return;

        float weight = species.RollWeight();
        int reward = species.CalculateReward(weight);

        GameSaveManager save = GameSaveManager.Instance;
        if (save == null)
        {
            save = UnityEngine.Object.FindFirstObjectByType<GameSaveManager>(FindObjectsInactive.Include);
        }
        if (save == null)
        {
            Debug.LogWarning($"[FishCatchRecorder] 場景中沒有 GameSaveManager，{species.displayName} 沒有被記錄，也拿不到錢");
            return;
        }

        // 先給錢：就算圖鑑 ID 對不上，玩家也要拿到錢
        if (AddMoneyOnCatch) save.AddMoney(reward);

        bool recorded = save.RecordFishCaught(species.fishId, weight, out bool isFirstCatch);
        Debug.Log($"[FishCatchRecorder] {species.displayName}（{species.fishId}）{weight:0.00} kg → +${reward}" +
                  (recorded ? "" : "（圖鑑沒有這個 ID，未記錄）"));

        OnRewarded?.Invoke(species, weight, reward);
        if (isFirstCatch)
        {
            int listeners = OnFirstCatch?.GetInvocationList().Length ?? 0;
            Debug.Log($"[FishCatchRecorder] 首次捕獲 {species.displayName}，通知 {listeners} 個展示動畫");
            OnFirstCatch?.Invoke(species);
        }
        if (SaveOnCatch) save.SaveGame();
    }
}
