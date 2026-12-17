using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

[Serializable]
public class FishStatRowUI
{
    [Tooltip("須與 GameSaveManager 中的魚種 ID 完全一致，例如 loach_chen")]
    public string fishId;
    public TMP_Text countText;       // 單魚種釣獲數量
    public TMP_Text maxWeightText;   // 單魚種歷史最大重量
    public TMP_Text minWeightText;   // 單魚種歷史最小重量
}

public class StatsPanelUI : MonoBehaviour
{
    [Header("整體統計數值欄位（選填，留空不會報錯）")]
    [SerializeField] private TMP_Text playerMoneyText;        // 目前持有金錢
    [SerializeField] private TMP_Text totalMoneyEarnedText;   // 累計賺取金錢
    [SerializeField] private TMP_Text totalMoneySpentText;    // 累計花費金錢
    [SerializeField] private TMP_Text totalFishCaughtText;    // 總釣獲魚隻數（支援 {0} 多語系句子）
    [SerializeField] private TMP_Text unlockedSpeciesText;    // 已解鎖圖鑑魚種數
    [SerializeField] private TMP_Text playTimeText;           // 累計遊玩時間 (HH:mm:ss)

    [Header("總釣獲句子多語系格式（避免覆蓋 {0}）")]
    [Tooltip("填入 Localization.csv 中對應「你共釣起 {0} 隻魚」的 Key；留空則使用下方預設中英文範本")]
    [SerializeField] private string totalFishFormatKey = "";
    [SerializeField] private string totalFishFallbackZH = "你共釣起 {0} 隻魚";
    [SerializeField] private string totalFishFallbackEN = "You've caught {0} fish";

    [Header("格式設定")]
    [SerializeField] private int totalSpeciesCount = 9;       // 總魚種數量
    [SerializeField] private bool showSpeciesRatio = true;    // 顯示為「3 / 9」或純數字「3」
    [SerializeField] private string weightUnit = " kg";       // 重量單位後綴
    [SerializeField] private string uncaughtWeightPlaceholder = "---"; // 未釣過時的重量顯示

    [Header("各魚種詳細統計列（選填）")]
    [SerializeField] private List<FishStatRowUI> fishStatRows = new List<FishStatRowUI>();

    private LocalizedText totalFishLocalizedText;
    private float playTimeRefreshTimer = 0f;

    private void Awake()
    {
        CacheAndPauseTotalFishLocalizedText();
    }

    private void OnEnable()
    {
        CacheAndPauseTotalFishLocalizedText();

        GameSaveManager.OnDataLoaded += RefreshAllStats;
        GameSaveManager.OnMoneyChanged += HandleMoneyChanged;
        GameSaveManager.OnFishCaughtRecorded += HandleFishCaughtRecorded;
        SettingsManager.OnLanguageChanged += RefreshAllStats;

        playTimeRefreshTimer = 0f;
        RefreshAllStats();
    }

    private void OnDisable()
    {
        GameSaveManager.OnDataLoaded -= RefreshAllStats;
        GameSaveManager.OnMoneyChanged -= HandleMoneyChanged;
        GameSaveManager.OnFishCaughtRecorded -= HandleFishCaughtRecorded;
        SettingsManager.OnLanguageChanged -= RefreshAllStats;
    }

    private void Update()
    {
        // 僅在統計面板顯示期間每秒更新一次遊玩時間，避免每幀產生字串配置
        if (playTimeText == null) return;

        playTimeRefreshTimer += Time.unscaledDeltaTime;
        if (playTimeRefreshTimer >= 1f)
        {
            playTimeRefreshTimer = 0f;
            GameSaveManager sm = GetSaveManager();
            if (sm != null)
            {
                UpdatePlayTimeText(sm.Data.totalPlayTimeSeconds);
            }
        }
    }

    /// <summary>
    /// 停用總釣獲文字物件上的 LocalizedText，避免語言切換時把數字覆蓋回原始 "{0}" 範本
    /// </summary>
    private void CacheAndPauseTotalFishLocalizedText()
    {
        if (totalFishCaughtText == null) return;

        if (totalFishLocalizedText == null)
        {
            totalFishLocalizedText = totalFishCaughtText.GetComponent<LocalizedText>();
        }

        if (totalFishLocalizedText != null && totalFishLocalizedText.enabled)
        {
            totalFishLocalizedText.enabled = false;
        }
    }

    private void HandleMoneyChanged(int _) => RefreshMoneyStats();
    private void HandleFishCaughtRecorded(string _, float __) => RefreshFishStats();

    [ContextMenu("立即刷新統計文字")]
    public void RefreshAllStats()
    {
        GameSaveManager sm = GetSaveManager();
        if (sm == null) return;

        RefreshMoneyStats(sm);
        RefreshFishStats(sm);
        UpdatePlayTimeText(sm.Data.totalPlayTimeSeconds);
    }

    private void RefreshMoneyStats(GameSaveManager sm = null)
    {
        if (sm == null) sm = GetSaveManager();
        if (sm == null) return;

        if (playerMoneyText != null)
            playerMoneyText.text = sm.Data.playerMoney.ToString("N0");

        if (totalMoneyEarnedText != null)
            totalMoneyEarnedText.text = sm.Data.totalMoneyEarned.ToString("N0");

        if (totalMoneySpentText != null)
            totalMoneySpentText.text = sm.Data.totalMoneySpent.ToString("N0");
    }

    private void RefreshFishStats(GameSaveManager sm = null)
    {
        if (sm == null) sm = GetSaveManager();
        if (sm == null) return;

        if (totalFishCaughtText != null)
        {
            CacheAndPauseTotalFishLocalizedText();
            totalFishCaughtText.text = FormatTotalFishCaught(sm.TotalFishCaught);
        }

        if (unlockedSpeciesText != null)
        {
            unlockedSpeciesText.text = showSpeciesRatio
                ? $"{sm.UnlockedSpeciesCount} / {totalSpeciesCount}"
                : sm.UnlockedSpeciesCount.ToString();
        }

        for (int i = 0; i < fishStatRows.Count; i++)
        {
            FishStatRowUI row = fishStatRows[i];
            if (row == null || string.IsNullOrEmpty(row.fishId)) continue;

            if (!sm.TryGetFishRecord(row.fishId, out int count, out float maxW, out float minW))
                continue;

            if (row.countText != null)
                row.countText.text = count.ToString();

            if (row.maxWeightText != null)
                row.maxWeightText.text = count > 0 ? $"{maxW:F2}{weightUnit}" : uncaughtWeightPlaceholder;

            if (row.minWeightText != null)
                row.minWeightText.text = count > 0 ? $"{minW:F2}{weightUnit}" : uncaughtWeightPlaceholder;
        }
    }

    private string FormatTotalFishCaught(int totalCaught)
    {
        SettingsManager langManager = GetSettingsManager();
        string template = "";

        // 優先讀取 Localization.csv 中的多語系範本
        if (!string.IsNullOrEmpty(totalFishFormatKey) && langManager != null)
        {
            string csvText = langManager.GetLocalizedText(totalFishFormatKey);
            if (!string.IsNullOrEmpty(csvText) && !csvText.StartsWith("[Missing:"))
            {
                template = csvText;
            }
        }

        // 若未填寫 Key 或 CSV 找不到該 Key，改用 Inspector 上的中英文備援範本
        if (string.IsNullOrEmpty(template))
        {
            bool isEn = langManager != null && langManager.IsEnglish;
            template = isEn ? totalFishFallbackEN : totalFishFallbackZH;
        }

        if (template.Contains("{0}"))
        {
            try
            {
                return string.Format(template, totalCaught);
            }
            catch (FormatException)
            {
                Debug.LogWarning($"[StatsPanelUI] 格式字串錯誤，請確認僅包含 {{0}}：{template}");
            }
        }

        return $"{template} {totalCaught}";
    }

    private void UpdatePlayTimeText(float totalSeconds)
    {
        if (playTimeText == null) return;

        TimeSpan ts = TimeSpan.FromSeconds(Mathf.Max(0f, totalSeconds));
        playTimeText.text = $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    private GameSaveManager GetSaveManager()
    {
        if (GameSaveManager.Instance != null) return GameSaveManager.Instance;
        return FindFirstObjectByType<GameSaveManager>(FindObjectsInactive.Include);
    }

    private SettingsManager GetSettingsManager()
    {
        SettingsManager sm = SettingsManager.Instance;
        if (sm == null)
        {
            sm = FindFirstObjectByType<SettingsManager>(FindObjectsInactive.Include);
            if (sm != null) sm.EnsureInitialized();
        }
        return sm;
    }
}