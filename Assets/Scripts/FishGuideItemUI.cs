using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public enum FishRarity
{
    rarity_common,     // 普通
    rarity_rare,       // 稀有
    rarity_epic,       // 史詩
    rarity_legendary   // 傳說
}

public class FishGuideItemUI : MonoBehaviour
{
    [Header("魚類資料與解鎖狀態")]
    [Tooltip("魚類唯一識別代號（供未來釣魚與存檔系統呼叫，例如 loach_chen）")]
    [SerializeField] private string fishId;
    [SerializeField] private FishRarity rarity = FishRarity.rarity_common;
    [SerializeField] private bool isCaught = false;

    [Header("已釣到文字顏色設定（每條魚可分開獨立調整）")]
    [SerializeField] private Color caughtNameColor = new Color32(0x32, 0x32, 0x32, 0xFF);   // #323232 已釣到名稱顏色
    [SerializeField] private Color caughtRarityColor = new Color32(0x32, 0x32, 0x32, 0xFF); // #323232 已釣到稀有度顏色

    [Header("文字與多語系設定")]
    [Tooltip("選填：對應 Localization.csv 的名稱 Key；若子物件已掛 LocalizedText 可留空")]
    [SerializeField] private string nameLocalizationKey;
    [Tooltip("當未使用 CSV Key 時顯示的預設名稱（例如 沉泥鰍）")]
    [SerializeField] private string defaultNameText;
    [Tooltip("選填：自訂稀有度 CSV Key；若子物件已掛 LocalizedText 可留空")]
    [SerializeField] private string rarityLocalizationKey;

    [Header("子物件 UI 參考（掛上腳本時會自動抓取）")]
    [SerializeField] private Image fishImage;
    [SerializeField] private GameObject questionMarkObject;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text rarityText;
    [SerializeField] private Graphic longDividerGraphic; // 最長分隔線 D 本身
    [SerializeField] private List<Graphic> frameAndDotsGraphics = new List<Graphic>(); // L/R/T/B 與 D_1~D_3

    private LocalizedText nameLocalizedText;
    private LocalizedText rarityLocalizedText;
    private FieldGuideManager cachedManager;

    public string FishId => fishId;
    public FishRarity Rarity => rarity;
    public bool IsCaught => isCaught;
    public Color CaughtNameColor => caughtNameColor;
    public Color CaughtRarityColor => caughtRarityColor;

    private void Reset()
    {
        AutoBindChildren();
    }

    private void Awake()
    {
        if (fishImage == null || nameText == null || frameAndDotsGraphics.Count == 0)
        {
            AutoBindChildren();
        }
        CacheLocalizedComponents();
    }

    private void OnEnable()
    {
        CacheLocalizedComponents();
        SettingsManager.OnLanguageChanged += RefreshVisuals;
        RefreshVisuals();
    }

    private void OnDisable()
    {
        SettingsManager.OnLanguageChanged -= RefreshVisuals;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null)
            {
                CacheLocalizedComponents();
                RefreshVisuals();
            }
        };
    }
#endif

    private void CacheLocalizedComponents()
    {
        if (nameText != null && nameLocalizedText == null)
        {
            nameLocalizedText = nameText.GetComponent<LocalizedText>();
        }
        if (rarityText != null && rarityLocalizedText == null)
        {
            rarityLocalizedText = rarityText.GetComponent<LocalizedText>();
        }
    }

    /// <summary>
    /// 自動綁定邊框（L/R/T/B）、最長分隔線（D）、右側三點（D_1~D_3）、文字與問號
    /// </summary>
    [ContextMenu("自動抓取子物件參考")]
    public void AutoBindChildren()
    {
        fishImage = GetComponent<Image>();

        Transform qm = transform.Find("Question_Mark");
        questionMarkObject = qm != null ? qm.gameObject : null;

        Transform nameTrans = transform.Find("Name");
        if (nameTrans != null)
        {
            nameText = nameTrans.GetComponent<TMP_Text>();
            if (nameText != null && string.IsNullOrEmpty(defaultNameText) && nameText.text != "???")
            {
                defaultNameText = nameText.text;
            }
        }

        Transform rarityTrans = transform.Find("Rarity");
        if (rarityTrans != null)
        {
            rarityText = rarityTrans.GetComponent<TMP_Text>();
        }

        CacheLocalizedComponents();

        frameAndDotsGraphics.Clear();
        string[] borderNames = { "L", "R", "T", "B" };
        foreach (string borderName in borderNames)
        {
            Transform border = transform.Find(borderName);
            if (border != null && border.TryGetComponent(out Graphic g))
            {
                frameAndDotsGraphics.Add(g);
            }
        }

        // 將最長分隔線 D 本身與右側三個點（D_1~D_3 子物件）分開抓取
        longDividerGraphic = null;
        Transform dividerRoot = transform.Find("D");
        if (dividerRoot != null)
        {
            dividerRoot.TryGetComponent(out longDividerGraphic);

            for (int i = 0; i < dividerRoot.childCount; i++)
            {
                Transform dot = dividerRoot.GetChild(i);
                if (dot.TryGetComponent(out Graphic dotGraphic))
                {
                    frameAndDotsGraphics.Add(dotGraphic);
                }
            }
        }
    }

    public void SetCaught(bool caught)
    {
        isCaught = caught;
        RefreshVisuals();
    }

    public void SetCaughtTextColors(Color newNameColor, Color newRarityColor)
    {
        caughtNameColor = newNameColor;
        caughtRarityColor = newRarityColor;
        RefreshVisuals();
    }

    public void RefreshVisuals()
    {
        if (cachedManager == null)
        {
            cachedManager = GetComponentInParent<FieldGuideManager>(true);
        }
        CacheLocalizedComponents();

        // 1. 切換魚圖片與問號顯示（不更動 Question_Mark 顏色）
        if (fishImage != null)
        {
            fishImage.enabled = isCaught;
        }

        if (questionMarkObject != null)
        {
            questionMarkObject.SetActive(!isCaught);
        }

        // 2. 取得未釣到統一色（#948979）與已釣到最長分隔線顏色（#5C5852）
        Color uncaughtCol = cachedManager != null
            ? cachedManager.UncaughtColor
            : new Color32(0x94, 0x89, 0x79, 0xFF);

        Color longDividerCol = cachedManager != null
            ? cachedManager.LongDividerColor
            : new Color32(0x5C, 0x58, 0x52, 0xFF);

        if (!isCaught)
        {
            // 未釣到：邊框、整條分隔線（含 D 與三點）、名稱、稀有度全部顯示為 #948979
            if (longDividerGraphic != null) longDividerGraphic.color = uncaughtCol;
            if (nameText != null) nameText.color = uncaughtCol;
            if (rarityText != null) rarityText.color = uncaughtCol;

            for (int i = 0; i < frameAndDotsGraphics.Count; i++)
            {
                if (frameAndDotsGraphics[i] != null)
                {
                    frameAndDotsGraphics[i].color = uncaughtCol;
                }
            }

            // 暫停子物件的 LocalizedText 並顯示 ???
            if (nameLocalizedText != null) nameLocalizedText.enabled = false;
            if (rarityLocalizedText != null) rarityLocalizedText.enabled = false;

            if (nameText != null) nameText.text = "???";
            if (rarityText != null) rarityText.text = "???";
        }
        else
        {
            // 已釣到：最長分隔線 D 維持 #5C5852；名稱與稀有度各自套用此卡片的獨立顏色（預設 #323232）
            if (longDividerGraphic != null) longDividerGraphic.color = longDividerCol;
            if (nameText != null) nameText.color = caughtNameColor;
            if (rarityText != null) rarityText.color = caughtRarityColor;

            // 外框（L/R/T/B）與右側三點（D_1~D_3）套用稀有度顏色
            Color rarityCol = cachedManager != null
                ? cachedManager.GetStateColor(true, rarity)
                : GetFallbackColor(true, rarity);

            for (int i = 0; i < frameAndDotsGraphics.Count; i++)
            {
                if (frameAndDotsGraphics[i] != null)
                {
                    frameAndDotsGraphics[i].color = rarityCol;
                }
            }

            // 恢復名稱與稀有度文字
            if (nameText != null)
            {
                if (nameLocalizedText != null)
                {
                    nameLocalizedText.enabled = true;
                    if (!string.IsNullOrEmpty(nameLocalizationKey))
                        nameLocalizedText.SetKey(nameLocalizationKey);
                    else
                        nameLocalizedText.RefreshText();
                }
                else
                {
                    nameText.text = ResolveFishName();
                }
            }

            if (rarityText != null)
            {
                if (rarityLocalizedText != null)
                {
                    rarityLocalizedText.enabled = true;
                    if (!string.IsNullOrEmpty(rarityLocalizationKey))
                        rarityLocalizedText.SetKey(rarityLocalizationKey);
                    else
                        rarityLocalizedText.RefreshText();
                }
                else
                {
                    rarityText.text = ResolveRarityText();
                }
            }
        }
    }

    private string ResolveFishName()
    {
        if (!string.IsNullOrEmpty(nameLocalizationKey))
        {
            SettingsManager sm = GetSettingsManager();
            if (sm != null) return sm.GetLocalizedText(nameLocalizationKey);
        }
        return defaultNameText;
    }

    private string ResolveRarityText()
    {
        SettingsManager sm = GetSettingsManager();

        if (!string.IsNullOrEmpty(rarityLocalizationKey) && sm != null)
        {
            return sm.GetLocalizedText(rarityLocalizationKey);
        }

        if (sm != null)
        {
            string autoKey = rarity.ToString();
            string csvResult = sm.GetLocalizedText(autoKey);
            if (!string.IsNullOrEmpty(csvResult) && !csvResult.StartsWith("[Missing:"))
            {
                return csvResult;
            }
        }

        bool isEn = sm != null && sm.IsEnglish;
        switch (rarity)
        {
            case FishRarity.rarity_common:    return isEn ? "Common" : "普通";
            case FishRarity.rarity_rare:      return isEn ? "Rare" : "稀有";
            case FishRarity.rarity_epic:      return isEn ? "Epic" : "史詩";
            case FishRarity.rarity_legendary: return isEn ? "Legendary" : "傳說";
            default:                          return isEn ? "Common" : "普通";
        }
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

    private Color GetFallbackColor(bool caught, FishRarity targetRarity)
    {
        if (!caught) return new Color32(0x94, 0x89, 0x79, 0xFF);

        switch (targetRarity)
        {
            case FishRarity.rarity_common:    return new Color32(0x5A, 0x73, 0x59, 0xFF);
            case FishRarity.rarity_rare:      return new Color32(0x46, 0x6D, 0x85, 0xFF);
            case FishRarity.rarity_epic:      return new Color32(0x7A, 0x37, 0x59, 0xFF);
            case FishRarity.rarity_legendary: return new Color32(0xB5, 0x85, 0x2A, 0xFF);
            default:                          return new Color32(0x5A, 0x73, 0x59, 0xFF);
        }
    }
}