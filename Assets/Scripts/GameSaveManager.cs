using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// 需要寫入存檔的所有遊戲整體變數（使用 Unity JsonUtility 序列化）
/// </summary>
[Serializable]
public class GameSaveData
{
    [Header("存檔後設資料")]
    public int saveVersion = 1;                 // 存檔版本號
    public string lastSaveTime = "";            // 最後存檔時間

    [Header("玩家基礎與統計")]
    public int playerMoney = 0;                 // 玩家金錢
    public int totalMoneyEarned = 0;            // 歷史累計賺取金錢（統計頁用）
    public int totalMoneySpent = 0;             // 歷史累計花費金錢（統計頁用）
    public float totalPlayTimeSeconds = 0f;     // 累計遊玩秒數（統計頁用）

    [Header("玩家最後位置（選填）")]
    public bool hasSavedPlayerTransform = false;    // 是否已記錄過玩家位置
    public Vector3 playerPosition = Vector3.zero;   // 玩家最後世界座標
    public float playerRotationY = 0f;              // 玩家最後面向角度（Y 軸）

    [Header("物品欄（僅存 4 個一般物品格，不含選單與圖鑑快捷格）")]
    public string[] inventorySlotIds = new string[4] { "", "", "", "" }; // 4 個一般物品格的道具 ID（空字串代表空格）

    [Header("武器與道具（A8 WeaponInventory 使用）")]
    public List<string> ownedToolIds = new List<string>();   // 已購買的武器 ID（魚叉是預設武器，不存）
    public int bossSummonItemCount = 0;                      // Boss 召喚道具數量
    public string equippedToolId = "";                       // 目前手上的武器 ID（空字串 = 空手）

    [Header("玩家狀態與進度")]
    public float playerHealth = -1f;                         // 目前血量（-1 = 還沒存過，用滿血）
    public bool bossDefeated = false;                        // Boss 是否打倒過
    public float clearTimeSeconds = 0f;                      // 第一次打倒 Boss 時的遊玩秒數（通關時間，0 = 還沒通關）

    [Header("各魚種釣獲數量")]
    public int loachChenCount = 0;              // 沉泥鰍釣獲數量
    public int seaperchHuangCount = 0;          // seaperchHuang 釣獲數量
    public int aktopusesCount = 0;              // aktopuses 釣獲數量
    public int salamanderChangCount = 0;        // salamanderChang 釣獲數量
    public int marlinChenCount = 0;             // marlinChen 釣獲數量
    public int sauryYeeCount = 0;               // sauryYee 釣獲數量
    public int qinWhaleMadCount = 0;            // qinWhaleMad 釣獲數量
    public int stingrayHungCount = 0;           // stingrayHung 釣獲數量
    public int chasmCount = 0;                  // chasm 釣獲數量

    [Header("各魚種歷史最大重量")]
    public float loachChenMaxWeight = 0f;       // 沉泥鰍歷史最大重量
    public float seaperchHuangMaxWeight = 0f;   // seaperchHuang 歷史最大重量
    public float aktopusesMaxWeight = 0f;       // aktopuses 歷史最大重量
    public float salamanderChangMaxWeight = 0f; // salamanderChang 歷史最大重量
    public float marlinChenMaxWeight = 0f;      // marlinChen 歷史最大重量
    public float sauryYeeMaxWeight = 0f;        // sauryYee 歷史最大重量
    public float qinWhaleMadMaxWeight = 0f;     // qinWhaleMad 歷史最大重量
    public float stingrayHungMaxWeight = 0f;    // stingrayHung 歷史最大重量
    public float chasmMaxWeight = 0f;           // chasm 歷史最大重量

    [Header("各魚種歷史最小重量")]
    public float loachChenMinWeight = 0f;       // 沉泥鰍歷史最小重量
    public float seaperchHuangMinWeight = 0f;   // seaperchHuang 歷史最小重量
    public float aktopusesMinWeight = 0f;       // aktopuses 歷史最小重量
    public float salamanderChangMinWeight = 0f; // salamanderChang 歷史最小重量
    public float marlinChenMinWeight = 0f;      // marlinChen 歷史最小重量
    public float sauryYeeMinWeight = 0f;        // sauryYee 歷史最小重量
    public float qinWhaleMadMinWeight = 0f;     // qinWhaleMad 歷史最小重量
    public float stingrayHungMinWeight = 0f;    // stingrayHung 歷史最小重量
    public float chasmMinWeight = 0f;           // chasm 歷史最小重量

    [Header("圖鑑已發現魚種（首次捕獲動畫用）")]
    public List<string> discoveredFishIds = new List<string>(); // 已經發現過的魚種 ID（只記一次，不看數量）
}

public class GameSaveManager : MonoBehaviour
{
    public const int GENERAL_SLOT_COUNT = 4;    // 一般物品格固定數量

    public static GameSaveManager Instance { get; private set; }

    [Header("存檔檔案設定")]
    [SerializeField] private string saveFileName = "game_save.json";  // 存檔檔名
    [SerializeField] private bool loadOnAwake = true;                 // 啟動時自動讀檔
    [Tooltip("勾選：每次開始遊戲都從頭來（金錢、武器、Boss 道具、圖鑑、統計全部歸 0，存檔會被刪掉）\n" +
             "語言、音量等設定不受影響（存在 PlayerPrefs）")]
    [SerializeField] private bool resetProgressOnStart = true;
    [SerializeField] private bool autoSaveOnQuit = true;              // 關閉遊戲時自動存檔
    [SerializeField] private bool trackPlayTime = true;               // 是否累計遊玩時間

    [Header("玩家參考（選填，用於記錄與恢復位置）")]
    [SerializeField] private Transform playerRigTransform;            // 場景中的 XR Origin

    [Header("魚種 ID 對照（需與圖鑑各 FishGuideItemUI 的 Fish Id 完全一致）")]
    [SerializeField] private string loachChenId = "loach_chen";             // 沉泥鰍對應 ID
    [SerializeField] private string seaperchHuangId = "seaperch_huang";     // seaperchHuang 對應 ID
    [SerializeField] private string aktopusesId = "aktopuses";              // aktopuses 對應 ID
    [SerializeField] private string salamanderChangId = "salamander_chang"; // salamanderChang 對應 ID
    [SerializeField] private string marlinChenId = "marlin_chen";           // marlinChen 對應 ID
    [SerializeField] private string sauryYeeId = "saury_yee";               // sauryYee 對應 ID
    [SerializeField] private string qinWhaleMadId = "qin_whale_mad";        // qinWhaleMad 對應 ID
    [SerializeField] private string stingrayHungId = "stingray_hung";       // stingrayHung 對應 ID
    [SerializeField] private string chasmId = "chasm";                      // chasm 對應 ID

    [Header("目前遊戲資料（執行期即時檢視）")]
    [SerializeField] private GameSaveData data = new GameSaveData();        // 遊戲整體資料

    public GameSaveData Data => data;                                       // 外部讀取完整資料
    public string SaveFilePath => Path.Combine(Application.persistentDataPath, saveFileName); // 存檔完整路徑

    // 動態計算屬性（不重複寫入存檔，避免與各魚數量不同步）
    public int TotalFishCaught =>
        data.loachChenCount +
        data.seaperchHuangCount +
        data.aktopusesCount +
        data.salamanderChangCount +
        data.marlinChenCount +
        data.sauryYeeCount +
        data.qinWhaleMadCount +
        data.stingrayHungCount +
        data.chasmCount;                                                    // 總釣獲魚隻數

    public int UnlockedSpeciesCount =>
        (data.loachChenCount > 0 ? 1 : 0) +
        (data.seaperchHuangCount > 0 ? 1 : 0) +
        (data.aktopusesCount > 0 ? 1 : 0) +
        (data.salamanderChangCount > 0 ? 1 : 0) +
        (data.marlinChenCount > 0 ? 1 : 0) +
        (data.sauryYeeCount > 0 ? 1 : 0) +
        (data.qinWhaleMadCount > 0 ? 1 : 0) +
        (data.stingrayHungCount > 0 ? 1 : 0) +
        (data.chasmCount > 0 ? 1 : 0);                                      // 已解鎖圖鑑魚種數（0~9）

    // 事件通知（可供 UI、統計頁或圖鑑訂閱）
    public static event Action<int> OnMoneyChanged;                         // 金錢變動事件
    public static event Action<string, float> OnFishCaughtRecorded;         // 釣魚紀錄更新事件
    public static event Action OnDataLoaded;                                // 讀檔完成事件
    public static event Action<string> OnFishFirstDiscovered;               // 某魚種第一次被捕獲（參數：fishId）

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (resetProgressOnStart)
        {
            ResetSaveData();
            Debug.Log("[GameSaveManager] 每次開始都歸 0：已重置所有進度");
        }
        else if (loadOnAwake)
        {
            LoadGame();
        }
        else
        {
            EnsureDataIntegrity();
        }
    }

    private void Start()
    {
        SyncAllToFieldGuide();
    }

    private void Update()
    {
        if (trackPlayTime)
        {
            // 上限 1 秒：拿下頭盔、程式暫停再回來時，那段時間不算進遊玩時間（通關計時也用這個）
            data.totalPlayTimeSeconds += Mathf.Min(Time.unscaledDeltaTime, 1f);
        }
    }

    private void OnApplicationQuit()
    {
        if (autoSaveOnQuit)
        {
            SaveGame();
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus && autoSaveOnQuit)
        {
            SaveGame();
        }
    }

    // --- 釣魚紀錄與圖鑑同步 ---

    /// <summary>
    /// 記錄釣到一隻魚：自動累加數量、更新最大/最小重量並解鎖圖鑑
    /// </summary>
    public bool RecordFishCaught(string fishId, float weight)
    {
        return RecordFishCaught(fishId, weight, out _);
    }

    /// <summary>
    /// 同上，另外回傳這次是不是「第一次」抓到這種魚（看 discoveredFishIds，不看數量，一次抓多隻也不會漏）
    /// </summary>
    public bool RecordFishCaught(string fishId, float weight, out bool isFirstCatch)
    {
        isFirstCatch = false;
        if (string.IsNullOrEmpty(fishId)) return false;

        // 一定要在數量 +1 之前檢查：EnsureDataIntegrity 會把「數量 > 0」的魚補記成已發現
        EnsureDataIntegrity();
        bool alreadyDiscovered = data.discoveredFishIds.Contains(fishId);

        bool matched = false;

        if (fishId == loachChenId)
            matched = UpdateFishStats(ref data.loachChenCount, ref data.loachChenMaxWeight, ref data.loachChenMinWeight, weight);
        else if (fishId == seaperchHuangId)
            matched = UpdateFishStats(ref data.seaperchHuangCount, ref data.seaperchHuangMaxWeight, ref data.seaperchHuangMinWeight, weight);
        else if (fishId == aktopusesId)
            matched = UpdateFishStats(ref data.aktopusesCount, ref data.aktopusesMaxWeight, ref data.aktopusesMinWeight, weight);
        else if (fishId == salamanderChangId)
            matched = UpdateFishStats(ref data.salamanderChangCount, ref data.salamanderChangMaxWeight, ref data.salamanderChangMinWeight, weight);
        else if (fishId == marlinChenId)
            matched = UpdateFishStats(ref data.marlinChenCount, ref data.marlinChenMaxWeight, ref data.marlinChenMinWeight, weight);
        else if (fishId == sauryYeeId)
            matched = UpdateFishStats(ref data.sauryYeeCount, ref data.sauryYeeMaxWeight, ref data.sauryYeeMinWeight, weight);
        else if (fishId == qinWhaleMadId)
            matched = UpdateFishStats(ref data.qinWhaleMadCount, ref data.qinWhaleMadMaxWeight, ref data.qinWhaleMadMinWeight, weight);
        else if (fishId == stingrayHungId)
            matched = UpdateFishStats(ref data.stingrayHungCount, ref data.stingrayHungMaxWeight, ref data.stingrayHungMinWeight, weight);
        else if (fishId == chasmId)
            matched = UpdateFishStats(ref data.chasmCount, ref data.chasmMaxWeight, ref data.chasmMinWeight, weight);

        if (!matched)
        {
            Debug.LogWarning($"[GameSaveManager] 找不到對應的魚種 ID：{fishId}，請確認 Inspector 中的魚種 ID 對照設定。");
            return false;
        }

        // 首次發現判斷：只在 ID 對得上時才記錄
        if (!alreadyDiscovered)
        {
            if (!data.discoveredFishIds.Contains(fishId)) data.discoveredFishIds.Add(fishId);
            isFirstCatch = true;
        }

        if (FieldGuideManager.Instance != null)
        {
            FieldGuideManager.Instance.SetFishCaught(fishId, true);
        }

        OnFishCaughtRecorded?.Invoke(fishId, weight);
        if (isFirstCatch)
        {
            OnFishFirstDiscovered?.Invoke(fishId);
        }
        return true;
    }

    /// <summary>
    /// 這種魚是否已經在圖鑑中發現過
    /// </summary>
    public bool IsFishDiscovered(string fishId)
    {
        EnsureDataIntegrity();
        return !string.IsNullOrEmpty(fishId) && data.discoveredFishIds.Contains(fishId);
    }

    private bool UpdateFishStats(ref int count, ref float maxWeight, ref float minWeight, float weight)
    {
        if (weight < 0f) weight = 0f;

        // 首次釣到時同時寫入最大與最小重量，避免最小重量停在初始值 0
        if (count <= 0 || minWeight <= 0f)
        {
            maxWeight = weight;
            minWeight = weight;
        }
        else
        {
            if (weight > maxWeight) maxWeight = weight;
            if (weight < minWeight) minWeight = weight;
        }

        count++;
        return true;
    }

    /// <summary>
    /// 依 fishId 查詢該魚種的釣獲次數、最大重量、最小重量
    /// </summary>
    public bool TryGetFishRecord(string fishId, out int count, out float maxWeight, out float minWeight)
    {
        count = 0;
        maxWeight = 0f;
        minWeight = 0f;

        if (fishId == loachChenId)
        {
            count = data.loachChenCount; maxWeight = data.loachChenMaxWeight; minWeight = data.loachChenMinWeight; return true;
        }
        if (fishId == seaperchHuangId)
        {
            count = data.seaperchHuangCount; maxWeight = data.seaperchHuangMaxWeight; minWeight = data.seaperchHuangMinWeight; return true;
        }
        if (fishId == aktopusesId)
        {
            count = data.aktopusesCount; maxWeight = data.aktopusesMaxWeight; minWeight = data.aktopusesMinWeight; return true;
        }
        if (fishId == salamanderChangId)
        {
            count = data.salamanderChangCount; maxWeight = data.salamanderChangMaxWeight; minWeight = data.salamanderChangMinWeight; return true;
        }
        if (fishId == marlinChenId)
        {
            count = data.marlinChenCount; maxWeight = data.marlinChenMaxWeight; minWeight = data.marlinChenMinWeight; return true;
        }
        if (fishId == sauryYeeId)
        {
            count = data.sauryYeeCount; maxWeight = data.sauryYeeMaxWeight; minWeight = data.sauryYeeMinWeight; return true;
        }
        if (fishId == qinWhaleMadId)
        {
            count = data.qinWhaleMadCount; maxWeight = data.qinWhaleMadMaxWeight; minWeight = data.qinWhaleMadMinWeight; return true;
        }
        if (fishId == stingrayHungId)
        {
            count = data.stingrayHungCount; maxWeight = data.stingrayHungMaxWeight; minWeight = data.stingrayHungMinWeight; return true;
        }
        if (fishId == chasmId)
        {
            count = data.chasmCount; maxWeight = data.chasmMaxWeight; minWeight = data.chasmMinWeight; return true;
        }

        return false;
    }

    /// <summary>
    /// 依據目前各魚種釣獲數量，批量更新圖鑑解鎖外觀
    /// </summary>
    [ContextMenu("同步存檔狀態至圖鑑")]
    public void SyncAllToFieldGuide()
    {
        FieldGuideManager manager = FieldGuideManager.Instance;
        if (manager == null) return;

        manager.SetFishCaught(loachChenId, data.loachChenCount > 0);
        manager.SetFishCaught(seaperchHuangId, data.seaperchHuangCount > 0);
        manager.SetFishCaught(aktopusesId, data.aktopusesCount > 0);
        manager.SetFishCaught(salamanderChangId, data.salamanderChangCount > 0);
        manager.SetFishCaught(marlinChenId, data.marlinChenCount > 0);
        manager.SetFishCaught(sauryYeeId, data.sauryYeeCount > 0);
        manager.SetFishCaught(qinWhaleMadId, data.qinWhaleMadCount > 0);
        manager.SetFishCaught(stingrayHungId, data.stingrayHungCount > 0);
        manager.SetFishCaught(chasmId, data.chasmCount > 0);
    }

    // --- 玩家金錢操作 ---

    public void AddMoney(int amount)
    {
        if (amount <= 0) return;
        data.playerMoney += amount;
        data.totalMoneyEarned += amount;
        OnMoneyChanged?.Invoke(data.playerMoney);
    }

    // --- 武器擁有狀態（A8 WeaponInventory 使用） ---

    public bool HasTool(string toolId)
    {
        EnsureDataIntegrity();
        return !string.IsNullOrEmpty(toolId) && data.ownedToolIds.Contains(toolId);
    }

    public void AddTool(string toolId)
    {
        EnsureDataIntegrity();
        if (string.IsNullOrEmpty(toolId) || data.ownedToolIds.Contains(toolId)) return;
        data.ownedToolIds.Add(toolId);
    }

    public bool TrySpendMoney(int amount)
    {
        if (amount <= 0) return true;
        if (data.playerMoney < amount) return false;

        data.playerMoney -= amount;
        data.totalMoneySpent += amount;
        OnMoneyChanged?.Invoke(data.playerMoney);
        return true;
    }

    // --- 四個一般物品格操作（索引 0~3） ---

    public string GetInventorySlot(int generalSlotIndex)
    {
        EnsureDataIntegrity();
        if (generalSlotIndex < 0 || generalSlotIndex >= GENERAL_SLOT_COUNT) return "";
        return data.inventorySlotIds[generalSlotIndex];
    }

    public void SetInventorySlot(int generalSlotIndex, string itemId)
    {
        EnsureDataIntegrity();
        if (generalSlotIndex < 0 || generalSlotIndex >= GENERAL_SLOT_COUNT) return;
        data.inventorySlotIds[generalSlotIndex] = string.IsNullOrEmpty(itemId) ? "" : itemId;
    }

    public void ClearInventorySlot(int generalSlotIndex)
    {
        SetInventorySlot(generalSlotIndex, "");
    }

    // --- 玩家位置記錄與恢復 ---

    public void RecordPlayerTransform(Transform target = null)
    {
        Transform t = target != null ? target : playerRigTransform;
        if (t == null) return;

        data.hasSavedPlayerTransform = true;
        data.playerPosition = t.position;
        data.playerRotationY = t.eulerAngles.y;
    }

    public void ApplySavedPlayerTransform(Transform target = null)
    {
        Transform t = target != null ? target : playerRigTransform;
        if (t == null || !data.hasSavedPlayerTransform) return;

        t.position = data.playerPosition;
        t.rotation = Quaternion.Euler(0f, data.playerRotationY, 0f);
    }

    // --- 存檔、讀檔與重置 ---

    [ContextMenu("手動存檔")]
    public void SaveGame()
    {
        EnsureDataIntegrity();

        if (playerRigTransform != null)
        {
            RecordPlayerTransform(playerRigTransform);
        }

        data.lastSaveTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

        try
        {
            string json = JsonUtility.ToJson(data, true);
            string dir = Path.GetDirectoryName(SaveFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(SaveFilePath, json);
        }
        catch (Exception e)
        {
            Debug.LogError($"[GameSaveManager] 存檔失敗：{e.Message}");
        }
    }

    [ContextMenu("手動讀檔")]
    public void LoadGame()
    {
        if (!File.Exists(SaveFilePath))
        {
            data = new GameSaveData();
            EnsureDataIntegrity();
            OnDataLoaded?.Invoke();
            return;
        }

        try
        {
            string json = File.ReadAllText(SaveFilePath);
            GameSaveData loaded = JsonUtility.FromJson<GameSaveData>(json);
            data = loaded != null ? loaded : new GameSaveData();
        }
        catch (Exception e)
        {
            Debug.LogError($"[GameSaveManager] 讀檔失敗，改用預設資料：{e.Message}");
            data = new GameSaveData();
        }

        EnsureDataIntegrity();
        SyncAllToFieldGuide();
        OnDataLoaded?.Invoke();
        OnMoneyChanged?.Invoke(data.playerMoney);
    }

    [ContextMenu("重置存檔資料")]
    public void ResetSaveData()
    {
        data = new GameSaveData();
        EnsureDataIntegrity();

        if (File.Exists(SaveFilePath))
        {
            File.Delete(SaveFilePath);
        }

        SyncAllToFieldGuide();
        OnDataLoaded?.Invoke();
        OnMoneyChanged?.Invoke(data.playerMoney);
    }

    [ContextMenu("在 Console 印出存檔路徑")]
    private void LogSavePath()
    {
        Debug.Log($"[GameSaveManager] 存檔路徑：{SaveFilePath}");
    }

    private void EnsureDataIntegrity()
    {
        if (data == null)
        {
            data = new GameSaveData();
        }

        if (data.ownedToolIds == null)
        {
            data.ownedToolIds = new List<string>();
        }

        if (data.discoveredFishIds == null)
        {
            data.discoveredFishIds = new List<string>();
        }

        // 舊存檔相容：數量 > 0 但還沒記在已發現清單的魚，補記為已發現（不播動畫）
        string[] allFishIds =
        {
            loachChenId, seaperchHuangId, aktopusesId, salamanderChangId, marlinChenId,
            sauryYeeId, qinWhaleMadId, stingrayHungId, chasmId
        };
        foreach (string id in allFishIds)
        {
            if (string.IsNullOrEmpty(id) || data.discoveredFishIds.Contains(id)) continue;
            if (TryGetFishRecord(id, out int count, out _, out _) && count > 0)
            {
                data.discoveredFishIds.Add(id);
            }
        }

        if (data.inventorySlotIds == null || data.inventorySlotIds.Length != GENERAL_SLOT_COUNT)
        {
            string[] fixedSlots = new string[GENERAL_SLOT_COUNT];
            for (int i = 0; i < GENERAL_SLOT_COUNT; i++)
            {
                fixedSlots[i] = (data.inventorySlotIds != null && i < data.inventorySlotIds.Length && data.inventorySlotIds[i] != null)
                    ? data.inventorySlotIds[i]
                    : "";
            }
            data.inventorySlotIds = fixedSlots;
        }
        else
        {
            for (int i = 0; i < GENERAL_SLOT_COUNT; i++)
            {
                if (data.inventorySlotIds[i] == null)
                {
                    data.inventorySlotIds[i] = "";
                }
            }
        }
    }
}