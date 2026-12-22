// ════════════════════════════════════════════════════════
// [A8｜全域管理] WeaponInventory（武器管理：擁有 / 購買 / 切換 / 存檔）    資料夾：Scripts/A_Global
// 用途：所有「武器相關」都在這支（原本的 WeaponSelector 已合併進來）
//   1. 擁有：玩家擁有哪些武器、Boss 召喚道具有幾個（存在 GameSaveManager）
//   2. 購買：扣錢、照順序解鎖（三叉戟 → 漁網 → 炸彈）、提示訊息
//   3. 生魚階段：連續擁有到第幾把 → C4 FishSpawner 用
//   4. 切換：手上拿哪一把（物品欄點武器格 / 放開 X、A 選取；電腦 [ ] 輪流切換）
//   5. 存檔：物品欄 4 格放了什麼、手上拿哪一把 → 寫進 GameSaveManager，下次開始會還原
// 掛在哪：建議掛在場景的「遊戲系統」空物件上（和 GameManager 同一個），這樣 Inspector 看得到、調得到
//         沒掛的話遊戲開始時會自動建立（物件名 WeaponInventory (Auto)），功能一樣，但數值只能用預設
// 取得武器的流程（玩家一開始什麼都沒有）：
//   1. 到小屋拿起展示的武器（B WeaponShopItem）→ 這時扣錢、變成「擁有」
//   2. 拿在手上打開六角物品欄，放進一般格子 → 這時才「可以使用」（UsableTools）
//   拿出物品欄（拿在手上或丟在地上）就不能丟，要再放回去
// 上游：B WeaponShopItem（展示品）呼叫 CanBuy / TryBuy；HexInventoryController 點武器格
// 下游：C1 ThrowController.SetTool、C4 FishSpawner（SpawnStage）、B PlayerHUD、GameSaveManager
// 資料：Assets/Data/Resources/WeaponCatalog.asset（選單 SOF > 一鍵設定 會建立）
//
// 開發用按鍵（只在電腦有效，按鍵可以在 Inspector「開發用」改）：
//   +      → 金錢 +$10000
//   F1~F3  → 購買 三叉戟 / 漁網 / 炸彈（會扣錢）
//   F4     → 購買 Boss 召喚道具（會扣錢）
//   F5     → 【測試 Boss】場上的魚全部消失，Boss 直接出現在出生點（不扣錢、不用道具）
//   F6     → 【測試 Boss】直接打倒場上的 Boss（會播 Die、存檔、記圖鑑）
//   F7 / F8 → 【測試 Boss】叫 Boss 立刻投石 / 抓人
// ════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class WeaponInventory : MonoBehaviour
{
    public static WeaponInventory Instance { get; private set; }

    /// <summary>擁有的武器或道具數量有變動時通知（切換武器、HUD 用）</summary>
    public static event Action OnChanged;
    /// <summary>要顯示給玩家看的提示（買不起、要先買前一把、購買成功…），PlayerHUD 會顯示</summary>
    public static event Action<string> OnMessage;
    /// <summary>手上武器換了（PlayerHUD 用）</summary>
    public static event Action<ToolData> OnToolChanged;

    static void Notify(string msg)
    {
        Debug.Log($"[Weapons] {msg}");
        OnMessage?.Invoke(msg);
    }

    public WeaponCatalog Catalog { get; private set; }
    public int BossSummonCount
    {
        get
        {
            var save = GetSave();
            return save ? save.Data.bossSummonItemCount : localBossItems;
        }
    }

    [Header("切換武器")]
    [Tooltip("多久檢查一次物品欄內容（秒）")]
    public float refreshInterval = 0.25f;
    [Tooltip("空手時放進第一把武器，自動拿起來")]
    public bool autoEquipFirstWeapon = true;
    [Tooltip("電腦：輪流切換武器的按鍵")]
    public string prevWeaponKey = "<Keyboard>/leftBracket";
    public string nextWeaponKey = "<Keyboard>/rightBracket";

    [Header("存檔")]
    [Tooltip("開始遊戲時照存檔把物品欄的武器放回去、拿起上次手上那把（GameSaveManager 的 Reset Progress On Start 有勾的話存檔會被清空，這個就沒作用）")]
    public bool restoreFromSave = true;

    [Header("開發用（只在電腦有效）")]
    public bool enableDevKeys = true;
    public int devMoneyAmount = 10000;
    [Tooltip("加錢（主鍵盤的 + 和 = 是同一顆）")]
    public string[] devMoneyKeys = { "<Keyboard>/numpadPlus", "<Keyboard>/equals" };
    [Tooltip("依序購買 三叉戟 / 漁網 / 炸彈（會扣錢）")]
    public string[] devBuyWeaponKeys = { "<Keyboard>/f1", "<Keyboard>/f2", "<Keyboard>/f3" };
    [Tooltip("購買 Boss 召喚道具（會扣錢）")]
    public string devBuyBossItemKey = "<Keyboard>/f4";
    [Tooltip("【測試 Boss】清場並叫出 Boss（不扣錢、不用道具）")]
    public string devSummonBossKey = "<Keyboard>/f5";
    [Tooltip("【測試 Boss】直接打倒場上的 Boss")]
    public string devKillBossKey = "<Keyboard>/f6";
    [Tooltip("【測試 Boss】叫 Boss 立刻投石 / 抓人")]
    public string devBossThrowKey = "<Keyboard>/f7", devBossGrabKey = "<Keyboard>/f8";

    readonly HashSet<string> localOwned = new();   // 沒有 GameSaveManager 時的備用
    int localBossItems;
    InputAction devMoney, devBuy1, devBuy2, devBuy3, devBuyBoss, devBoss, devKillBoss, devBossThrow, devBossGrab, prevKey, nextKey;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance || FindAnyObjectByType<WeaponInventory>()) return;
        if (!WeaponCatalog.Load())
        {
            Debug.LogWarning("[Weapons] 找不到 Resources/WeaponCatalog，請先執行選單 SOF > 一鍵設定魚、武器、Boss");
            return;
        }
        var go = new GameObject("WeaponInventory (Auto)");
        go.AddComponent<WeaponInventory>();
        GameManager.ReportAutoCreated("WeaponInventory");
    }

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this); return; }   // 只刪重複的元件，不刪整個物件（GameSystems 上還有別的）
        Instance = this;
        Catalog = WeaponCatalog.Load();

        devMoney = new InputAction("DevMoney", InputActionType.Button);
        foreach (var k in devMoneyKeys) if (!string.IsNullOrEmpty(k)) devMoney.AddBinding(k);
        devMoney.performed += _ => DevAddMoney();
        devBuy1 = Key(devBuyWeaponKeys.Length > 0 ? devBuyWeaponKeys[0] : "", () => DevBuy(1));
        devBuy2 = Key(devBuyWeaponKeys.Length > 1 ? devBuyWeaponKeys[1] : "", () => DevBuy(2));
        devBuy3 = Key(devBuyWeaponKeys.Length > 2 ? devBuyWeaponKeys[2] : "", () => DevBuy(3));
        devBuyBoss = Key(devBuyBossItemKey, () => TryBuy(Catalog ? Catalog.bossSummonItem : null));
        devBoss = Key(devSummonBossKey, BossController.DevSummon);
        devKillBoss = Key(devKillBossKey, BossController.DevKill);
        devBossThrow = Key(devBossThrowKey, () => BossController.DevAttack(false));
        devBossGrab = Key(devBossGrabKey, () => BossController.DevAttack(true));
        prevKey = Key(prevWeaponKey, () => Cycle(-1));
        nextKey = Key(nextWeaponKey, () => Cycle(+1));

        GameSaveManager.OnDataLoaded += HandleDataLoaded;
    }

    InputAction Key(string path, Action onPress)
    {
        var a = new InputAction(string.IsNullOrEmpty(path) ? "Unbound" : path, InputActionType.Button);
        if (!string.IsNullOrEmpty(path)) a.AddBinding(path);
        a.performed += _ => onPress();
        return a;
    }

    IEnumerable<InputAction> DevActions()
    {
        yield return devMoney; yield return devBuy1; yield return devBuy2; yield return devBuy3; yield return devBuyBoss; yield return devBoss;
        yield return devKillBoss; yield return devBossThrow; yield return devBossGrab;
    }

    void OnEnable()
    {
        OnChanged += ForceRefresh;
        HexInventoryController.OnStoredItemSelected += OnInventorySlotSelected;
        if (devMoney == null) return;
        prevKey.Enable(); nextKey.Enable();
#if UNITY_EDITOR || UNITY_STANDALONE
        if (enableDevKeys) foreach (var a in DevActions()) a.Enable();
#endif
    }

    void OnDisable()
    {
        OnChanged -= ForceRefresh;
        HexInventoryController.OnStoredItemSelected -= OnInventorySlotSelected;
        if (devMoney == null) return;
        prevKey.Disable(); nextKey.Disable();
        foreach (var a in DevActions()) a.Disable();
    }

    void OnDestroy()
    {
        GameSaveManager.OnDataLoaded -= HandleDataLoaded;
        if (devMoney != null) { foreach (var a in DevActions()) a.Dispose(); prevKey.Dispose(); nextKey.Dispose(); }
        if (Instance == this) Instance = null;
    }

    void HandleDataLoaded() => OnChanged?.Invoke();

    public static void ShowMessage(string msg) => Notify(msg);

    // ── 物品欄（六角形）──────────────────────────
    HexInventorySlotUI[] slots;

    HexInventorySlotUI[] Slots
    {
        get
        {
            if (slots == null || slots.Length == 0)
                slots = FindObjectsByType<HexInventorySlotUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            return slots;
        }
    }

    /// <summary>這把武器現在有沒有放在物品欄的一般格子裡</summary>
    public bool IsInInventory(ToolData tool)
    {
        if (!tool) return false;
        foreach (var s in Slots)
            if (s && s.SlotType == InventorySlotType.ItemSlot && s.StoredItemId == tool.toolId) return true;
        return false;
    }

    static GameSaveManager GetSave() => GameSaveManager.Instance;

    // ── 查詢 ──────────────────────────────────────

    public bool Owns(ToolData tool)
    {
        if (!tool) return false;
        if (tool.isBossSummon) return BossSummonCount > 0;
        var save = GetSave();
        return save ? save.HasTool(tool.toolId) : localOwned.Contains(tool.toolId);
    }

    /// <summary>目前可以切換使用的武器：擁有 + 放在物品欄裡（照解鎖順序；有召喚道具時排在最後）</summary>
    public List<ToolData> UsableTools()
    {
        var list = new List<ToolData>();
        if (!Catalog) return list;
        foreach (var w in Catalog.weapons) if (Owns(w) && IsInInventory(w)) list.Add(w);
        var bait = Catalog.bossSummonItem;
        if (bait && Owns(bait) && IsInInventory(bait)) list.Add(bait);   // 跟武器一樣：要在物品欄裡才能用
        return list;
    }

    /// <summary>生魚階段 1~4：從三叉戟開始，照順序連續擁有幾把就 +1</summary>
    public int SpawnStage
    {
        get
        {
            if (!Catalog) return 1;
            int stage = 1;
            for (int i = 1; i < Catalog.weapons.Count; i++)   // index 0 是魚叉
            {
                if (!Owns(Catalog.weapons[i])) break;
                stage++;
            }
            return Mathf.Clamp(stage, 1, 4);
        }
    }

    public ToolData StarterTool
    {
        get
        {
            if (!Catalog) return null;
            foreach (var w in Catalog.weapons) if (w && w.isStarter) return w;
            return Catalog.weapons.Count > 0 ? Catalog.weapons[0] : null;
        }
    }

    // ── 購買與消耗 ─────────────────────────────────

    /// <summary>商店呼叫：錢夠就扣錢並取得。回傳是否成功</summary>
    public bool TryBuy(ToolData tool)
    {
        if (!CanBuy(tool, out string reason)) { if (!string.IsNullOrEmpty(reason)) Notify(reason); return false; }
        string name = Loc.ToolName(tool);

        var save = GetSave();
        if (save)
        {
            save.TrySpendMoney(tool.price);
            if (tool.isBossSummon) save.Data.bossSummonItemCount++;
            else save.AddTool(tool.toolId);
            save.SaveGame();
        }
        else
        {
            Debug.LogWarning("[Weapons] 場景沒有 GameSaveManager，免費取得（不會存檔）");
            if (tool.isBossSummon) localBossItems++;
            else localOwned.Add(tool.toolId);
        }

        Notify(tool.price > 0
            ? Loc.Format("shop_bought", "購買 {0}（-${1:N0}）", name, tool.price)
            : Loc.Format("shop_got", "取得 {0}", name));
        if (tool.isBossSummon) PutBossBaitInSlot();   // 從小屋買的已經在格子裡；開發鍵 F4 買的在這裡放進去
        Debug.Log($"[Weapons] 生魚階段 → {SpawnStage}");
        OnChanged?.Invoke();
        return true;
    }

    /// <summary>現在買不買得起（不扣錢）。不行時 reason 是要顯示給玩家的原因</summary>
    public bool CanBuy(ToolData tool, out string reason)
    {
        reason = null;
        if (!tool) return false;
        string name = Loc.ToolName(tool);
        if (!tool.isBossSummon && Owns(tool)) { reason = Loc.Format("shop_owned", "已經擁有 {0}", name); return false; }

        // 照順序解鎖（GDD：不能跳級）；免費的起始武器不算在順序裡
        if (!tool.isBossSummon && !tool.isStarter && Catalog)
        {
            int idx = Catalog.weapons.IndexOf(tool);
            for (int i = 0; i < idx; i++)
                if (!Catalog.weapons[i].isStarter && !Owns(Catalog.weapons[i]))
                {
                    reason = Loc.Format("shop_need_previous", "要先購買 {0}", Loc.ToolName(Catalog.weapons[i]));
                    return false;
                }
        }

        // Boss 召喚道具：要先買炸彈（最後一把武器）才能買
        if (tool.isBossSummon && Catalog)
        {
            var bomb = Catalog.FindById("bomb");
            if (bomb && !Owns(bomb))
            {
                reason = Loc.Format("shop_need_previous", "要先購買 {0}", Loc.ToolName(bomb));
                return false;
            }
        }

        var save = GetSave();
        if (save && save.Data.playerMoney < tool.price)
        {
            reason = Loc.Format("shop_not_enough", "金錢不足：{0} 需要 ${1:N0}，還差 ${2:N0}", name, tool.price, tool.price - save.Data.playerMoney);
            return false;
        }
        return true;
    }

    /// <summary>
    /// 掉在地上的相機被撿回來（BossBaitGroundPickup 呼叫）：還一個並放回物品欄，不用付錢。
    /// 物品欄滿了回傳 false（還是擁有，回小屋可以免費拿）
    /// </summary>
    public bool RestoreBossSummonItem()
    {
        var save = GetSave();
        if (save) save.Data.bossSummonItemCount++;
        else localBossItems++;
        bool stored = PutBossBaitInSlot();
        if (!stored)
            Notify(Loc.Format("shop_inventory_full_back", "物品欄滿了，{0} 放回小屋（可以再免費拿）", Loc.ToolName(Catalog ? Catalog.bossSummonItem : null)));
        if (save) save.SaveGame();
        OnChanged?.Invoke();
        return stored;
    }

    /// <summary>相機用掉（召喚成功）或丟到地上時由 Projectile 呼叫：數量 -1，用完就從物品欄拿掉</summary>
    public void ConsumeBossSummonItem()
    {
        var save = GetSave();
        if (save) { save.Data.bossSummonItemCount = Mathf.Max(0, save.Data.bossSummonItemCount - 1); save.SaveGame(); }
        else localBossItems = Mathf.Max(0, localBossItems - 1);
        if (BossSummonCount <= 0) RemoveBossBaitFromSlots();
        OnChanged?.Invoke();
    }

    // 相機用完：格子清空，存在格子裡的那台也刪掉。
    // （小屋展示品是看「那台還在不在」決定能不能再買，沒刪的話會一直說「已經在你身上」）
    void RemoveBossBaitFromSlots()
    {
        if (!Catalog || !Catalog.bossSummonItem) return;
        foreach (var s in Slots)
        {
            if (!s || s.SlotType != InventorySlotType.ItemSlot || s.StoredItemId != Catalog.bossSummonItem.toolId) continue;
            var go = s.StoredSceneInstance;
            s.ClearItem();
            if (go) Destroy(go);
        }
    }

    // 有相機但不在物品欄 → 放進第一個空格。沒有空格、或玩家正拿在手上 → false
    bool PutBossBaitInSlot()
    {
        var bait = Catalog ? Catalog.bossSummonItem : null;
        if (!bait || BossSummonCount <= 0) return false;
        if (IsInInventory(bait)) return true;
        var empty = GeneralSlots().Find(s => !s.HasItem);
        if (!empty) return false;
        var item = WeaponShopItem.CreateOwnedCopy(bait);
        if (!item) return false;
        empty.StoreItem(item);
        return true;
    }

    // ── 切換武器（原 WeaponSelector）────────────────

    public ToolData CurrentTool { get; private set; }
    ThrowController thrower;
    float refreshTimer;
    string lastUsableKey = "?";
    Coroutine pendingEquip;
    bool restored;

    void Start()
    {
        FindThrower();
        if (thrower) thrower.SetTool(null);   // 一開始手上沒有武器（場景裡 ThrowController 預設的魚叉也拿掉）
        StartCoroutine(RestoreFromSaveNextFrame());
    }

    void FindThrower()
    {
        if (!thrower) thrower = FindAnyObjectByType<ThrowController>();
    }

    void Update()
    {
        FindThrower();
        refreshTimer -= Time.deltaTime;
        if (refreshTimer <= 0f)
        {
            refreshTimer = refreshInterval;
            Refresh();
            SyncInventoryToSave();
        }
    }

    // 物品欄裡空手點了一格（或指著放開 X / A）：如果那格是能用的武器，就換成它
    bool OnInventorySlotSelected(HexInventorySlotUI slot)
    {
        if (!slot || string.IsNullOrEmpty(slot.StoredItemId)) return false;
        var tool = UsableTools().Find(x => x && x.toolId == slot.StoredItemId);
        if (!tool)
        {
            Debug.Log($"[Weapons] 物品欄選了 {slot.StoredItemId}，但它不是可用的武器");
            return false;   // 不是武器（或還沒買）→ 照物品欄原本的流程拿出來
        }
        Equip(tool);
        Notify(Loc.Format("hud_weapon_selected", "手上武器：{0}", Loc.ToolName(tool)));
        return true;
    }

    bool CanSwitch()
    {
        if (GameManager.Instance != null && !GameManager.Instance.IsFishing) return false;
        return thrower && thrower.CurrentState == ThrowController.State.Ready;
    }

    void Cycle(int dir)
    {
        if (!CanSwitch()) return;
        var tools = UsableTools();
        if (tools.Count == 0) return;
        int i = tools.IndexOf(CurrentTool);
        if (i < 0) i = dir > 0 ? -1 : 0;
        Equip(tools[(i + dir + tools.Count) % tools.Count]);
    }

    void ForceRefresh()
    {
        lastUsableKey = "?";
        Refresh();
    }

    // 物品欄內容變了才處理：目前的武器不能用了就換一把，原本沒武器而現在有了就拿第一把
    void Refresh()
    {
        var tools = UsableTools();
        string key = string.Join(",", tools.ConvertAll(x => x ? x.toolId : ""));
        if (key == lastUsableKey) return;
        lastUsableKey = key;

        if (CurrentTool && tools.Contains(CurrentTool)) { OnToolChanged?.Invoke(CurrentTool); return; }   // 數量變了也通知 HUD
        if (!CurrentTool && !autoEquipFirstWeapon) { OnToolChanged?.Invoke(null); return; }
        Equip(tools.Count > 0 ? tools[0] : null);
    }

    /// <summary>換成這把武器（瞄準 / 飛行中會等回到手上再換）；null = 空手</summary>
    public void Equip(ToolData tool)
    {
        FindThrower();
        if (thrower && thrower.CurrentState != ThrowController.State.Ready)
        {
            if (pendingEquip != null) StopCoroutine(pendingEquip);
            pendingEquip = StartCoroutine(EquipWhenReady(tool));
            return;
        }
        if (thrower) thrower.SetTool(tool);
        CurrentTool = tool;
        Debug.Log(tool ? $"[Weapons] 手上武器 → {tool.toolName}" : "[Weapons] 手上沒有武器");
        var save = GetSave();
        if (save && restored) save.Data.equippedToolId = tool ? tool.toolId : "";
        OnToolChanged?.Invoke(tool);
    }

    System.Collections.IEnumerator EquipWhenReady(ToolData tool)
    {
        while (thrower && thrower.CurrentState != ThrowController.State.Ready) yield return null;
        pendingEquip = null;
        Equip(tool);
    }

    // ── 存檔：物品欄內容、手上武器 ─────────────────

    // 4 個一般格子（照物品欄裡的順序）
    List<HexInventorySlotUI> GeneralSlots()
    {
        var list = new List<HexInventorySlotUI>();
        var inv = FindAnyObjectByType<HexInventoryController>(FindObjectsInactive.Include);
        IEnumerable<HexInventorySlotUI> src = inv ? inv.Slots : (IEnumerable<HexInventorySlotUI>)Slots;
        foreach (var s in src)
            if (s && s.SlotType == InventorySlotType.ItemSlot) list.Add(s);
        return list;
    }

    void SyncInventoryToSave()
    {
        var save = GetSave();
        if (!save || !restored) return;
        var general = GeneralSlots();
        for (int i = 0; i < GameSaveManager.GENERAL_SLOT_COUNT; i++)
        {
            string id = i < general.Count && general[i].HasItem ? general[i].StoredItemId ?? "" : "";
            if (save.GetInventorySlot(i) != id) save.SetInventorySlot(i, id);
        }
    }

    // 等一幀（讓物品欄、展示品都初始化完），再照存檔放回武器
    System.Collections.IEnumerator RestoreFromSaveNextFrame()
    {
        yield return null;
        var save = GetSave();
        if (restoreFromSave && save)
        {
            var general = GeneralSlots();
            for (int i = 0; i < GameSaveManager.GENERAL_SLOT_COUNT && i < general.Count; i++)
            {
                string id = save.GetInventorySlot(i);
                if (string.IsNullOrEmpty(id) || general[i].HasItem) continue;
                var tool = Catalog ? Catalog.FindById(id) : null;   // 武器和 Boss 召喚道具都找
                if (!tool || !Owns(tool)) continue;
                var item = WeaponShopItem.CreateOwnedCopy(tool);
                if (item) { general[i].StoreItem(item); Debug.Log($"[Weapons] 照存檔放回物品欄第 {i + 1} 格：{tool.toolName}"); }
            }
            restored = true;
            ForceRefresh();
            string equipped = save.Data.equippedToolId;
            var want = string.IsNullOrEmpty(equipped) ? null : UsableTools().Find(x => x && x.toolId == equipped);
            if (want) Equip(want);
        }
        restored = true;
        ForceRefresh();
    }

    // ── 開發用 ────────────────────────────────────

    void DevAddMoney()
    {
        var save = GetSave();
        if (!save) { Notify("場景沒有 GameSaveManager，無法加錢"); return; }
        save.AddMoney(devMoneyAmount);
        Notify(Loc.Format("dev_money", "【開發】+${0:N0}", devMoneyAmount));
    }

    void DevBuy(int index)
    {
        if (Catalog && index < Catalog.weapons.Count) TryBuy(Catalog.weapons[index]);
    }
}
