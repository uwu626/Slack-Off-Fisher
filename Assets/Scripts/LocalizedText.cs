using System;
using UnityEngine;
using TMPro;

[RequireComponent(typeof(TMP_Text))]
public class LocalizedText : MonoBehaviour
{
    [Tooltip("對應 Localization.csv 中的 Key 名稱（例如 stats_total_caught）")]
    [SerializeField] private string key;

    [Header("動態數字預設值（選用）")]
    [Tooltip("勾選後，遊戲啟動時會先用下方的預設數字取代 {0}，避免畫面出現 {0} 字樣")]
    [SerializeField] private bool useDefaultIntArg = false;
    [SerializeField] private int defaultIntArg = 0;

    private TMP_Text textComponent;
    private object[] formatArgs;

    private void Awake()
    {
        textComponent = GetComponent<TMP_Text>();
        if (useDefaultIntArg)
        {
            formatArgs = new object[] { defaultIntArg };
        }
    }

    private void OnEnable()
    {
        SettingsManager.OnLanguageChanged += RefreshText;
        RefreshText();
    }

    private void OnDisable()
    {
        SettingsManager.OnLanguageChanged -= RefreshText;
    }

    /// <summary>
    /// 供程式動態更換文字代號
    /// </summary>
    public void SetKey(string newKey)
    {
        key = newKey;
        RefreshText();
    }

    /// <summary>
    /// 傳入單一整數（支援在 Inspector 的 UnityEvent 中直接綁定呼叫）
    /// </summary>
    public void SetInt(int value)
    {
        formatArgs = new object[] { value };
        RefreshText();
    }

    /// <summary>
    /// 傳入多個動態變數（例如 totalText.SetArgs(totalFishCount)）
    /// </summary>
    public void SetArgs(params object[] args)
    {
        formatArgs = args;
        RefreshText();
    }

    public void RefreshText()
    {
        if (textComponent == null) textComponent = GetComponent<TMP_Text>();
        if (textComponent == null || string.IsNullOrEmpty(key)) return;

        SettingsManager manager = SettingsManager.Instance;
        if (manager == null)
        {
            manager = FindFirstObjectByType<SettingsManager>(FindObjectsInactive.Include);
            if (manager != null)
            {
                manager.EnsureInitialized();
            }
        }

        if (manager != null)
        {
            string rawText = manager.GetLocalizedText(key);

            if (formatArgs != null && formatArgs.Length > 0)
            {
                try
                {
                    textComponent.text = string.Format(rawText, formatArgs);
                    return;
                }
                catch (FormatException)
                {
                    // 若 CSV 忘記寫 {0} 則直接顯示原始字串
                }
            }

            textComponent.text = rawText;
        }
    }

    // --- 以下為 Play 模式專用的 Inspector 測試選單 ---

    [ContextMenu("測試動態數字：設為 0")]
    private void TestSetZero() => SetInt(0);

    [ContextMenu("測試動態數字：設為 7")]
    private void TestSetSeven() => SetInt(7);

    [ContextMenu("測試動態數字：設為 12345")]
    private void TestSetLargeNumber() => SetInt(12345);
}