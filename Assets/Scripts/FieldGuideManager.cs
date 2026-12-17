using System.Collections.Generic;
using UnityEngine;

public class FieldGuideManager : MonoBehaviour
{
    public static FieldGuideManager Instance { get; private set; }

    [Header("未釣到與最長分隔線顏色")]
    [SerializeField] private Color uncaughtColor = new Color32(0x94, 0x89, 0x79, 0xFF);    // #948979（未釣到時的外框、整條分隔線、名稱與稀有度）
    [SerializeField] private Color longDividerColor = new Color32(0x5C, 0x58, 0x52, 0xFF); // #5C5852（已釣到時的最長分隔線 D）

    [Header("四種稀有度邊框與三點顏色")]
    [SerializeField] private Color commonColor = new Color32(0x5A, 0x73, 0x59, 0xFF);    // #5A7359 普通
    [SerializeField] private Color rareColor = new Color32(0x46, 0x6D, 0x85, 0xFF);      // #466D85 稀有
    [SerializeField] private Color epicColor = new Color32(0x7A, 0x37, 0x59, 0xFF);      // #7A3759 史詩
    [SerializeField] private Color legendaryColor = new Color32(0xB5, 0x85, 0x2A, 0xFF); // #b5852a 傳說

    [Header("圖鑑條目清單（自動收集左右兩頁所有魚類）")]
    [SerializeField] private List<FishGuideItemUI> guideItems = new List<FishGuideItemUI>();

    public Color UncaughtColor => uncaughtColor;
    public Color LongDividerColor => longDividerColor;

    private void Awake()
    {
        Instance = this;
        CollectAllItems();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnEnable()
    {
        GameSaveManager.OnDataLoaded += SyncFromSaveManager;
        GameSaveManager.OnFishCaughtRecorded += HandleFishCaughtRecorded;
        SyncFromSaveManager();
    }

    private void OnDisable()
    {
        GameSaveManager.OnDataLoaded -= SyncFromSaveManager;
        GameSaveManager.OnFishCaughtRecorded -= HandleFishCaughtRecorded;
    }

    private void HandleFishCaughtRecorded(string fishId, float weight)
    {
        SetFishCaught(fishId, true);
    }

    /// <summary>
    /// 主動從 GameSaveManager 讀取各魚種數量，數量 > 0 即解鎖對應圖鑑卡片
    /// </summary>
    [ContextMenu("從存檔同步圖鑑解鎖狀態")]
    public void SyncFromSaveManager()
    {
        GameSaveManager saveManager = GameSaveManager.Instance;
        if (saveManager == null)
        {
            saveManager = FindFirstObjectByType<GameSaveManager>(FindObjectsInactive.Include);
        }
        if (saveManager == null) return;

        if (guideItems.Count == 0)
        {
            GetComponentsInChildren(true, guideItems);
        }

        for (int i = 0; i < guideItems.Count; i++)
        {
            FishGuideItemUI item = guideItems[i];
            if (item == null || string.IsNullOrEmpty(item.FishId)) continue;

            if (saveManager.TryGetFishRecord(item.FishId, out int count, out _, out _))
            {
                item.SetCaught(count > 0);
            }
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null)
            {
                RefreshAllItems();
            }
        };
    }
#endif

    /// <summary>
    /// 自動收集左右兩頁所有 FishGuideItemUI 並重新綁定各自的子物件
    /// </summary>
    [ContextMenu("重新收集左右兩頁所有魚類卡片")]
    public void CollectAllItems()
    {
        guideItems.Clear();
        GetComponentsInChildren(true, guideItems);

        for (int i = 0; i < guideItems.Count; i++)
        {
            if (guideItems[i] != null)
            {
                guideItems[i].AutoBindChildren();
            }
        }

        RefreshAllItems();
    }

    public Color GetStateColor(bool isCaught, FishRarity rarity)
    {
        if (!isCaught) return uncaughtColor;

        switch (rarity)
        {
            case FishRarity.rarity_common:    return commonColor;
            case FishRarity.rarity_rare:      return rareColor;
            case FishRarity.rarity_epic:      return epicColor;
            case FishRarity.rarity_legendary: return legendaryColor;
            default:                          return commonColor;
        }
    }

    public void SetFishCaught(string fishId, bool caught)
    {
        if (string.IsNullOrEmpty(fishId)) return;

        for (int i = 0; i < guideItems.Count; i++)
        {
            if (guideItems[i] != null && guideItems[i].FishId == fishId)
            {
                guideItems[i].SetCaught(caught);
            }
        }
    }

    public void SetAllCaught(bool caught)
    {
        for (int i = 0; i < guideItems.Count; i++)
        {
            if (guideItems[i] != null)
            {
                guideItems[i].SetCaught(caught);
            }
        }
    }

    public void RefreshAllItems()
    {
        for (int i = 0; i < guideItems.Count; i++)
        {
            if (guideItems[i] != null)
            {
                guideItems[i].RefreshVisuals();
            }
        }
    }

    [ContextMenu("測試：全部設為未釣到 (???)")]
    private void TestLockAll() => SetAllCaught(false);

    [ContextMenu("測試：全部設為已釣到")]
    private void TestUnlockAll() => SetAllCaught(true);

    [ContextMenu("重設所有魚的已釣到文字顏色為 #323232")]
    private void ResetAllCaughtTextColors()
    {
        Color32 defaultCol = new Color32(0x32, 0x32, 0x32, 0xFF);
        for (int i = 0; i < guideItems.Count; i++)
        {
            if (guideItems[i] != null)
            {
                guideItems[i].SetCaughtTextColors(defaultCol, defaultCol);
            }
        }
    }
}