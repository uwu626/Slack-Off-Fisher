// ════════════════════════════════════════════════════════
// [D1｜資料 Data] FishData    資料夾：Scripts/D_Data
// 用途：「一種魚」的資料（名字、稀有度、賣價、圖示），同時定義 Rarity 列舉
// 誰會用：D3 FishDatabase（抽魚種）、C3 Fish（擊殺時取得）、A4 FishEvents（傳遞）、
//         B2 InventoryPanel / B3 CodexPanel / B4 ShopController（顯示）
// 建立方式：Project 視窗右鍵 > Create > FishHunter > Fish Data
// ════════════════════════════════════════════════════════
using UnityEngine;

// 稀有度：GDD 4.2，普通 7 種、稀有 5 種、史詩 2 種、傳說 1 種
// 全專案都用這個列舉表示稀有度（順序不要亂改：Epic 以上的判斷是用大小比較）
public enum Rarity
{
    Common,     // 普通
    Rare,       // 稀有
    Epic,       // 史詩
    Legendary   // 傳說
}

// 目前只做湖邊小屋一個場景，所以不需要「出現場景」欄位
// 一種魚一份資料：Project 視窗右鍵 > Create > FishHunter > Fish Data
[CreateAssetMenu(menuName = "FishHunter/Fish Data", fileName = "NewFish")]
public class FishData : ScriptableObject
{
    [Header("基本資料")]
    public string fishId = "fish_01";       // 程式用的代號，不要重複（存檔、圖鑑會用）
    public string displayName = "小丑魚";    // 顯示給玩家看的名字
    public Rarity rarity = Rarity.Common;

    [Header("重量範圍（公斤）：抓到時在範圍內隨機，取到小數點後兩位")]
    public float minWeight = 0.1f;
    public float maxWeight = 1f;

    [Header("外觀（同稀有度共用模型，靠材質區分）")]
    public Material material;
    public Sprite icon;                      // 背包、圖鑑用的圖示

    [Header("經濟與圖鑑")]
    public int sellPrice = 10;
    [TextArea(2, 4)] public string description = "圖鑑介紹文字";

    // 抽一個這隻魚的重量（公斤），四捨五入到小數點後兩位
    public float RollWeight()
    {
        float lo = Mathf.Min(minWeight, maxWeight);
        float hi = Mathf.Max(minWeight, maxWeight);
        return Mathf.Round(Random.Range(lo, hi) * 100f) / 100f;
    }
}
