// ════════════════════════════════════════════════════════
// [D1｜資料 Data] FishData    資料夾：Scripts/D_Data
// 用途：「一種魚」的資料（名字、稀有度、重量、模型、擊殺獎勵、圖示），同時定義 Rarity 列舉
// 誰會用：D3 FishDatabase（抽魚種）、C3 Fish（生成模型、擊殺時取得）、A4 FishEvents（傳遞）、
//         A5 FishCatchRecorder（算重量與獎勵）、圖鑑 / 存檔（fishId）
// 建立方式：Project 視窗右鍵 > Create > FishHunter > Fish Data
// 一鍵設定：選單 SOF > 一鍵設定魚、武器、Boss 會自動填好模型、重量、倍率
// ════════════════════════════════════════════════════════
using UnityEngine;

// 全專案都用這個列舉表示稀有度（順序不要亂改：判斷是用大小比較）
// Legendary 目前只給 Boss（章弒冥）用，不會被一般生魚抽到
public enum Rarity
{
    Common,     // 普通
    Rare,       // 稀有
    Epic,       // 史詩
    Legendary   // 傳說（Boss）
}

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

    [Header("模型（每種魚自己的模型，留空會用稀有度的共用模型）")]
    public GameObject modelPrefab;
    [Tooltip("模型縮放（參考 SampleScene 裡擺的大小）")]
    public float modelScale = 1f;
    [Tooltip("游泳時頭的方向不對就調這裡，通常是 0、90、180、-90")]
    public float modelYawOffset = 0f;
    [Tooltip("這種魚浮上水面時改成「跳出水面」的機率。-1 = 用 Fish 元件的預設（普通、稀有 35%，大魚不跳）")]
    [Range(-1f, 1f)] public float jumpChanceOverride = -1f;

    [Header("擊殺獎勵：(實際重量 ÷ 最小重量) × 倍率")]
    public float rewardMultiplier = 300f;

    [Header("圖示與圖鑑")]
    public Material material;                // 舊欄位：同稀有度共用模型時換材質用，現在可不填
    public Sprite icon;                      // 背包、圖鑑用的圖示
    [Tooltip("舊欄位：目前改用上面的獎勵公式，這個值只用在 Log")]
    public int sellPrice = 10;
    [TextArea(2, 4)] public string description = "圖鑑介紹文字";

    // 抽一個這隻魚的重量（公斤），四捨五入到小數點後兩位
    public float RollWeight()
    {
        float lo = Mathf.Min(minWeight, maxWeight);
        float hi = Mathf.Max(minWeight, maxWeight);
        return Mathf.Round(Random.Range(lo, hi) * 100f) / 100f;
    }

    // 擊殺獎勵 = (重量 ÷ 最小重量) × 倍率，四捨五入成整數
    public int CalculateReward(float weight)
    {
        float lo = Mathf.Max(0.0001f, Mathf.Min(minWeight, maxWeight));
        return Mathf.Max(0, Mathf.RoundToInt(weight / lo * rewardMultiplier));
    }
}
