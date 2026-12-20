// ════════════════════════════════════════════════════════
// [A1｜全域管理] GameManager（遊戲狀態 + 場景設定檢查）    資料夾：Scripts/A_Global
// 檔名：GameManager.cs（原本叫 GamaManager.cs，檔名和類別名不同，Unity 的 Add Component 會找不到，已改名）
// 用途：
//   1. 記住目前是「介面互動」還是「捕魚」狀態，並讀取左手 Menu 鍵（按一下切換：捕魚中 = 退出，非捕魚 = 進入）
//   2. 切換狀態時實際去開關東西（原本的 PlayerStatusController 已合併進來）：
//      介面模式：面板顯示、右手射線可點 UI、不能丟魚叉
//      捕魚模式：面板隱藏、右手射線關閉、可以丟魚叉
//   3. 開始 1 秒後在 Console 印出「場景設定檢查」：哪些腳本有掛、哪些是自動補的、缺什麼
//      （也可以在 Inspector 右上角 ⋮ → 檢查場景設定）
// 掛在哪：場景裡的「遊戲系統」空物件（全場景只放一個），建議同一個物件也掛
//         WeaponInventory、PlayerHUD、FeedbackFX，所有全域設定都在這裡調
// 上游：B1 MenuManager 的「選擇捕魚」按鈕呼叫 EnterFishing()
// 注意：開始狀態由 Inspector 的 startState 決定，但開始時不會發出事件，
//       所以訂閱者要在自己的 Start() 讀一次 CurrentState
// 保險：場景裡如果忘了放 GameManager，執行時會自動補一個並印警告
// 鍵盤測試：Enter = 進入捕魚、M = 切換（跟左手 Menu 鍵一樣）
//          （原本用 G，但 G 是 XR Device Simulator 的 Grip 鍵，按 Grip 會誤觸進入捕魚）
// ════════════════════════════════════════════════════════
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

// 遊戲狀態：Interface = 開著交互面板（手把射線點 UI）；Fishing = 捕魚模式（瞄準、投擲）
public enum GameState
{
    Interface,
    Fishing
}

public class GameManager : MonoBehaviour
{
    // 其他腳本用 GameManager.Instance 就能找到它
    public static GameManager Instance { get; private set; }

    [Tooltip("遊戲開始時的狀態。交互面板的「選擇捕魚」按鈕做好之前先用 Fishing，做好後改回 Interface")]
    public GameState startState = GameState.Fishing;

    [Header("海面（全遊戲只看這裡：生魚、溺水、魚叉入水、瞄準線、Boss 位置）")]
    [Tooltip("拖入場景的海面物件（Ocean），會自動用它的 Y；留空就用下面的數字")]
    public Transform oceanSurface;
    [Tooltip("海面的世界高度（沒有拖海面物件時使用）")]
    public float waterSurfaceY = SeaArea.DefaultWaterSurfaceY;
    public float WaterSurfaceY => oceanSurface ? oceanSurface.position.y : waterSurfaceY;

    [Header("鍵盤測試鍵")]
    [Tooltip("進入捕魚（G 是模擬器的 Grip，不要用）")]
    public string[] enterFishingKeys = { "<Keyboard>/enter", "<Keyboard>/numpadEnter" };
    [Tooltip("切換捕魚 / 非捕魚（Quest 是左手 Menu 鍵；按一下切換）")]
    public string[] exitFishingKeys = { "<XRController>{LeftHand}/menuButton", "<Keyboard>/m" };

    [Header("狀態切換時要開關的東西（原 PlayerStatusController）")]
    [Tooltip("留空會自動找")]
    public ThrowController throwController;
    [Tooltip("介面模式才顯示的物件（交互面板等，請手動拖進來）")]
    public GameObject[] interfaceOnlyObjects;
    [Tooltip("捕魚模式才顯示的物件（退出提示、工具圖示等，請手動拖進來）")]
    public GameObject[] fishingOnlyObjects;
    [Tooltip("捕魚模式要關掉的元件（留空會自動找：右手射線）")]
    public Behaviour[] disableWhileFishing;

    [Header("釣到魚")]
    [Tooltip("殺魚直接拿錢：(重量 ÷ 最小重量) × FishData 的倍率")]
    public bool addMoneyOnCatch = true;
    [Tooltip("每抓到一隻就立刻存檔（VR 當機或直接拔頭盔紀錄不會掉）")]
    public bool saveOnCatch = true;

    [Header("除錯")]
    public bool verboseLog = true;
    [Tooltip("開始 1 秒後在 Console 印出場景設定檢查")]
    public bool checkSetupOnStart = true;

    public GameState CurrentState { get; private set; } = GameState.Interface;
    public bool IsFishing => CurrentState == GameState.Fishing;

    // 狀態「已經」改變之後才會通知，參數是新的狀態
    public event Action<GameState> OnStateChanged;

    InputAction menuAction;       // 左手 Menu 鍵：按一下切換捕魚 / 非捕魚
    InputAction debugEnterAction; // 編輯器測試用：按 Enter 進入捕魚（F 是除錯投擲、G 是模擬器 Grip）

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[GameManager] 場景裡有兩個 GameManager，刪掉多的那個");
            Destroy(this);
            return;
        }
        Instance = this;
        CurrentState = startState;
        FishCatchRecorder.AddMoneyOnCatch = addMoneyOnCatch;
        FishCatchRecorder.SaveOnCatch = saveOnCatch;

        menuAction = new InputAction("Menu", InputActionType.Button);
        foreach (var k in exitFishingKeys) if (!string.IsNullOrEmpty(k)) menuAction.AddBinding(k);
        menuAction.performed += ctx => { if (IsFishing) ExitFishing(); else EnterFishing(); };

        debugEnterAction = new InputAction("DebugEnter", InputActionType.Button);
        foreach (var k in enterFishingKeys) if (!string.IsNullOrEmpty(k)) debugEnterAction.AddBinding(k);
        debugEnterAction.performed += ctx => { if (!IsFishing) EnterFishing(); };
    }

    // 保險：場景載入後若沒有 GameManager 就自動補上
    // （AfterSceneLoad 在所有 Awake 之後、Start 之前執行）
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void EnsureExists()
    {
        if (Instance == null)
        {
            new GameObject("GameManager (Auto)").AddComponent<GameManager>();
            ReportAutoCreated("GameManager");
        }
    }

    // ── 狀態套用（原 PlayerStatusController）──────────
    void Start()
    {
        if (!throwController) throwController = FindAnyObjectByType<ThrowController>(FindObjectsInactive.Include);
        if (disableWhileFishing == null || disableWhileFishing.Length == 0) AutoFindFishingConflicts();
        Apply(CurrentState);   // 開始時不發事件，自己套用一次
        if (checkSetupOnStart) StartCoroutine(CheckSetupLater());
    }

    // 自動找出「捕魚時會跟右手操作打架」的元件：右手射線（捕魚時扳機是丟魚叉，不該同時點到 UI）
    void AutoFindFishingConflicts()
    {
        var list = new List<Behaviour>();
        if (throwController)
            foreach (var ray in throwController.GetComponentsInChildren<XRRayInteractor>(true)) list.Add(ray);
        disableWhileFishing = list.ToArray();
        if (verboseLog) Debug.Log($"[GameManager] 自動找到 {list.Count} 個捕魚時要關閉的元件");
    }

    void Apply(GameState state)
    {
        bool fishing = state == GameState.Fishing;
        if (interfaceOnlyObjects != null) foreach (var go in interfaceOnlyObjects) if (go) go.SetActive(!fishing);
        if (fishingOnlyObjects != null)   foreach (var go in fishingOnlyObjects)   if (go) go.SetActive(fishing);
        if (disableWhileFishing != null)  foreach (var b in disableWhileFishing)   if (b) b.enabled = !fishing;

        if (throwController)
        {
            if (!fishing) throwController.ForceCancelAim();   // 瞄準到一半退出 → 收回魚叉
            // 死亡 / 傳回岸上期間由 PlayerHealth 鎖住，這裡不能把它打開
            bool busy = PlayerHealth.Instance != null && PlayerHealth.Instance.IsBusy;
            throwController.InputEnabled = fishing && !busy;   // 不要關掉元件本身，見 ThrowController 註解
        }
        if (verboseLog) Debug.Log($"[GameManager] 套用狀態 → {state}");
    }

    // ── 場景設定檢查 ─────────────────────────────
    static readonly List<string> s_AutoCreated = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => s_AutoCreated.Clear();

    /// <summary>沒掛在場景、由程式自動建立的元件會呼叫這個，檢查報告會列出來</summary>
    public static void ReportAutoCreated(string component)
    {
        if (!s_AutoCreated.Contains(component)) s_AutoCreated.Add(component);
    }

    IEnumerator CheckSetupLater()
    {
        yield return new WaitForSeconds(1f);
        CheckSetup();
    }

    [ContextMenu("檢查場景設定")]
    public void CheckSetup()
    {
        var ok = new List<string>();
        var warn = new List<string>();

        void Need<T>(string what, string where) where T : UnityEngine.Object
        {
            var c = FindAnyObjectByType<T>(FindObjectsInactive.Include);
            string n = typeof(T).Name;
            if (!c) warn.Add($"✘ 缺 {n}（{what}）→ 掛在 {where}");
            else if (s_AutoCreated.Contains(n)) warn.Add($"△ {n} 是自動建立的（{what}）→ 建議掛在 {where}，才能在 Inspector 調數值");
            else ok.Add($"✔ {n}（{(c is Component comp ? comp.gameObject.name : c.name)}）");
        }

        Need<GameManager>("遊戲狀態", "遊戲系統空物件");
        Need<WeaponInventory>("武器擁有 / 購買 / 切換", "遊戲系統空物件");
        Need<PlayerHUD>("左上金錢、左下血條", "遊戲系統空物件");
        Need<FeedbackFX>("水花、魚和 Boss 的血條、傷害數字", "遊戲系統空物件");
        Need<GameSaveManager>("存檔（組員的）", "遊戲系統空物件或原本的位置");
        Need<SettingsManager>("語言切換（組員的）", "原本的位置");
        Need<PlayerHealth>("玩家血量、溺水、重生", "XR Origin (XR Rig)");
        Need<PlayerMovementTuner>("移動、跳躍、轉向、身高校正", "XR Origin (XR Rig)");
        Need<ThrowController>("投擲 + 瞄準線", "Right Controller");
        Need<FishSpawner>("生魚", "海上的 FishSpawner 空物件");
        Need<HexInventoryController>("六角物品欄（組員的）", "原本的位置");
        Need<PlayerRespawnPoint>("重生點", "小屋前的空物件");

        // Boss 出生點：BossSpawnPoint 腳本或名字
        if (FindAnyObjectByType<BossSpawnPoint>()) ok.Add("✔ BossSpawnPoint");
        else warn.Add("✘ 缺 BossSpawnPoint → 在海上放一個空物件並掛 BossSpawnPoint（沒有的話 Boss 會出現在你前方岸邊附近）");

        // 小屋展示武器
        var shops = FindObjectsByType<WeaponShopItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var catalog = WeaponCatalog.Load();
        int expected = catalog ? catalog.weapons.Count : 4;
        if (shops.Length >= expected) ok.Add($"✔ WeaponShopItem × {shops.Length}（小屋展示武器）");
        else warn.Add($"✘ WeaponShopItem 只有 {shops.Length} 個（應該 {expected} 個）→ 小屋裡每把展示武器各掛一個");
        if (s_AutoCreated.Contains("WeaponShopItem")) warn.Add("△ 有展示武器的 WeaponShopItem 是自動加的 → 建議手動掛上去");

        if (!catalog) warn.Add("✘ 找不到 Resources/WeaponCatalog → 執行選單 SOF > 一鍵設定魚、武器、Boss");

        string report = "[GameManager] ── 場景設定檢查 ──\n" + string.Join("\n", ok) +
                        (warn.Count > 0 ? "\n── 需要處理 ──\n" + string.Join("\n", warn) : "\n全部 OK");
        if (warn.Count > 0) Debug.LogWarning(report, this);
        else Debug.Log(report, this);
    }

    void OnEnable()
    {
        if (menuAction == null) return;   // 重複的 GameManager 已在 Awake 被移除
        menuAction.Enable();
        debugEnterAction.Enable();
    }

    void OnDisable()
    {
        if (menuAction == null) return;
        menuAction.Disable();
        debugEnterAction.Disable();
    }

    void OnDestroy()
    {
        menuAction?.Dispose();
        debugEnterAction?.Dispose();
        if (Instance == this) Instance = null;
    }

    // 進入捕魚模式（交互面板的「選擇捕魚」按鈕呼叫）
    public void EnterFishing()
    {
        SetState(GameState.Fishing);
    }

    // 退出捕魚模式，回到介面（捕魚中按左手 Menu 鍵會呼叫；非捕魚中再按一次會進入）
    public void ExitFishing()
    {
        SetState(GameState.Interface);
    }

    void SetState(GameState newState)
    {
        if (newState == CurrentState) return;   // 狀態沒變就不通知

        CurrentState = newState;
        Debug.Log($"[GameManager] 狀態切換 → {newState}");
        Apply(newState);
        OnStateChanged?.Invoke(newState);
    }
}