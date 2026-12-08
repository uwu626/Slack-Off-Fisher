// ════════════════════════════════════════════════════════
// [A4｜全域管理] FishEvents    資料夾：Scripts/A_Global
// 用途：全遊戲共用的「捕獲」廣播站（靜態類別，不用掛在物件上）
// 放在 A 的原因：要把 D 的魚種資料傳給 A、B 的訂閱者，跨領域所以不放 C
// 發出者：C3 Fish（擊殺並抽出魚種後）
// 訂閱者：A3 PlayerStatusController（入背包）、A2 ProgressProcessor（圖鑑、炸彈解鎖）、
//         B6 CapturedFishDemonstrator（彈出提示）
// 訂閱要在 OnEnable，取消要在 OnDisable，否則物件刪掉後還會被呼叫而出錯
// ════════════════════════════════════════════════════════
using System;

// 全域的「捕獲」廣播站：魚被抓到時在這裡喊一聲，誰需要就自己來聽
// 背包、圖鑑、炸彈解鎖、提示 UI 都訂閱這裡，不用互相知道對方存在
public static class FishEvents
{
    // 參數：抓到的魚種資料
    public static event Action<FishData> OnFishCaught;

    public static void RaiseCaught(FishData species)
    {
        UnityEngine.Debug.Log($"[FishEvents] 捕獲：{species.displayName}（{species.rarity}，賣價 {species.sellPrice}）");
        OnFishCaught?.Invoke(species);
    }
}
