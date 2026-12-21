// ════════════════════════════════════════════════════════
// [B｜介面] WeaponShopItem（小屋武器商店：展示品 + 玩家拿到的那一把）    資料夾：Scripts/B_UI
// 這支檔案有兩個類別（原本的 WeaponPickup 已合併進來）：
//   WeaponShopItem：展示品（掛在小屋裡的 Weapon_xxx 物件上）
//   WeaponPickup  ：玩家手上那一把複製品（程式自動加，不用掛）
// 用途：小屋裡展示的武器（展示品本身永遠不會動）
//   - 上方浮著「名字 + 價格」
//   - 玩家伸手抓展示品 → 手上拿到一把「複製品」，展示品留在原位（這時還沒扣錢）
//   - 把複製品放進六角物品欄的一般格子 → 這時才扣錢、購買成功，也才能拿來丟
//   - 沒放進物品欄就放手 → 複製品消失，購買取消（不扣錢）
//   - 錢不夠 / 還沒買前一把：抓了也拿不到複製品，左上角顯示原因
//   - 已擁有：只有在複製品不見時才再給一把（不用再付錢），不會重複給
//   - 丟棄：物品欄開著，射線指武器格按住 Grip → 手上抓著實體、格子圖示暫時消失
//           放開 Grip 時射線指著空格 = 放進那格；沒指著物品欄 = 掉在地上，落地 1 秒後消失（回小屋可免費再拿）
// 掛在哪：小屋裡的 4 把展示武器各掛一個（選取 → Add Component → Weapon Shop Item，會自動判斷是哪把、補元件）
//         沒掛的話，名稱是 Weapon_harpoon / Weapon_trident / Weapon_net / Weapon_bomb / Weapon_boss_bait 的物件執行時會自動加上
//         Boss 召喚道具（smc camera，$80,000）也是同一套：要先買炸彈才能買，可以重複買（每次 +1 個）
// 展示品：不受重力、不會被撞動，玩家也可以直接穿過（不會被卡住）
// 上游：A8 WeaponInventory（TryBuy、Owns）、D5 WeaponCatalog（ToolData）
// 下游：WeaponPickup（複製品，同一個檔案）、HexInventoryController（VRInventoryItem 存進格子）
// ════════════════════════════════════════════════════════
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[DisallowMultipleComponent]
public class WeaponShopItem : MonoBehaviour
{
    [Tooltip("harpoon / trident / net / bomb（加元件時依物件名稱自動判斷）")]
    public string toolId = "";

    [Header("價格牌")]
    [Tooltip("價格牌在武器上方多高（公尺）")]
    public float labelHeight = 0.35f;
    [Tooltip("價格牌至少要離模型最高點多高（公尺）：模型比較高的（例如 Boss 召喚道具）價格牌才不會卡在模型裡")]
    public float labelAboveModel = 0.2f;
    public float labelFontSize = 0.06f;   // 公尺
    public Color labelColor = new Color(1f, 0.9f, 0.4f);
    public Color ownedColor = new Color(0.6f, 1f, 0.6f);
    [Tooltip("手靠近 / 射線指到時手把震動強度")]
    [Range(0f, 1f)] public float hoverHaptic = 0.25f;

    [Header("玩家拿到的那一把（複製品）")]
    [Tooltip("拖到「已經有東西」的格子被拒絕後，武器在原地浮幾秒等你重新抓")]
    public float refusedFloatSeconds = 8f;
    [Tooltip("掉到海面下多深就當作掉進海裡（買過的會自動收回物品欄）")]
    public float seaDropDepth = 0.3f;

    ToolData tool;
    XRGrabInteractable grab;
    Vector3 homePos;
    Quaternion homeRot;
    TextMeshPro label;
    GameObject activeCopy;          // 玩家目前那一把（在手上、地上或物品欄裡）
    static bool s_cloning;          // 複製時讓複製品上的這支腳本自我移除

    // ── 自動把場景裡的武器 Prefab 變成展示品 ──────────
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAttach()
    {
        foreach (var p in FindObjectsByType<Projectile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = p.gameObject;
            if (!go.scene.IsValid() || go.GetComponent<WeaponShopItem>() || go.GetComponent<WeaponPickup>()) continue;
            if (!go.name.StartsWith("Weapon_")) continue;
            string id = GuessToolId(go.name);
            if (string.IsNullOrEmpty(id)) continue;
            var shop = go.AddComponent<WeaponShopItem>();
            shop.toolId = id;
            Debug.LogWarning($"[Shop] {go.name} 沒有掛 WeaponShopItem，已自動加上（{id}）。建議手動掛上去，才能在 Inspector 調價格牌");
            GameManager.ReportAutoCreated("WeaponShopItem");
        }

        // Boss 召喚道具：場景裡直接擺的 smc camera 模型（沒有 Projectile）也自動變成展示品
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var go = t.gameObject;
            if (!go.scene.IsValid()) continue;
            string n = go.name.ToLowerInvariant();
            if (!(n.StartsWith("smc camera") || n.StartsWith("weapon_boss_bait"))) continue;
            if (go.GetComponent<WeaponShopItem>() || go.GetComponent<WeaponPickup>()) continue;
            if (t.parent && t.parent.GetComponentInParent<WeaponShopItem>()) continue;   // 已經是展示品裡的子物件
            var shop = go.AddComponent<WeaponShopItem>();
            shop.toolId = "boss_bait";
            Debug.Log($"[Shop] {go.name} 自動設成 Boss 召喚道具展示品（$80,000，要先買炸彈）");
        }
    }

    // ── 編輯器：加元件時自動判斷武器、補元件 ──────────
    void Reset()
    {
        toolId = GuessToolId(name);
        EnsureComponents();
    }

    static string GuessToolId(string objName)
    {
        string n = objName.ToLowerInvariant();
        if (n.Contains("trident")) return "trident";
        if (n.Contains("harpoon") || n.Contains("spear")) return "harpoon";
        if (n.Contains("net")) return "net";
        if (n.Contains("bomb")) return "bomb";
        if (n.Contains("boss") || n.Contains("bait") || n.Contains("smc")) return "boss_bait";
        return "";
    }

    void EnsureComponents()
    {
        foreach (var p in GetComponentsInChildren<Projectile>()) p.enabled = false;

        if (!GetComponent<Collider>())
        {
            var box = gameObject.AddComponent<BoxCollider>();
            Bounds b = CalcLocalBounds();
            box.center = b.center;
            box.size = Vector3.Max(b.size, Vector3.one * 0.05f);
        }
        var rb = GetComponent<Rigidbody>();
        if (!rb) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        if (!GetComponent<XRGrabInteractable>()) gameObject.AddComponent<XRGrabInteractable>();
        if (!GetComponent<VRInventoryItem>()) gameObject.AddComponent<VRInventoryItem>();
    }

    Bounds CalcLocalBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(Vector3.zero, Vector3.one * 0.2f);
        Bounds w = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) w.Encapsulate(rs[i].bounds);
        Vector3 c = transform.InverseTransformPoint(w.center);
        Vector3 s = transform.InverseTransformVector(w.size);
        return new Bounds(c, new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z)));
    }

    // ── 執行時 ────────────────────────────────────
    void Awake()
    {
        if (s_cloning) { Destroy(this); return; }   // 這是複製品，不需要展示台的邏輯

        EnsureComponents();
        homePos = transform.position;
        homeRot = transform.rotation;
        grab = GetComponent<XRGrabInteractable>();
        // 展示品被抓住時完全不跟手：位置、角度都不動
        grab.trackPosition = false;
        grab.trackRotation = false;
        grab.throwOnDetach = false;
    }

    void Start()
    {
        var catalog = WeaponCatalog.Load();
        tool = catalog ? catalog.FindById(toolId) : null;
        if (!tool)
        {
            Debug.LogError($"[Shop] {name}：找不到 Tool Id「{toolId}」的武器資料，請在 Inspector 設定（harpoon / trident / net / bomb / boss_bait）", this);
            enabled = false;
            return;
        }
        GetComponent<VRInventoryItem>().Configure(tool.toolId, Loc.ToolName(tool), tool.icon);
        IgnorePlayer(gameObject);
        BuildLabel();
        RefreshLabel();

        // 價格牌高度：至少在模型最高點上面 labelAboveModel 公尺
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length > 0)
        {
            float top = rs[0].bounds.max.y;
            for (int i = 1; i < rs.Length; i++) top = Mathf.Max(top, rs[i].bounds.max.y);
            labelOffsetY = Mathf.Max(labelHeight, top + labelAboveModel - homePos.y);
        }
        else labelOffsetY = labelHeight;
    }

    float labelOffsetY = -1f;

    /// <summary>武器和玩家身體互不碰撞：玩家走過去不會被卡住，也不會把武器擠走</summary>
    public static void IgnorePlayer(GameObject go)
    {
        var body = FindAnyObjectByType<CharacterController>();
        if (!body) return;
        foreach (var c in go.GetComponentsInChildren<Collider>())
            if (c.enabled) Physics.IgnoreCollision(c, body);
    }

    void OnEnable()
    {
        if (s_cloning) return;
        if (!grab) grab = GetComponent<XRGrabInteractable>();
        grab.selectEntered.AddListener(OnGrabbed);
        grab.hoverEntered.AddListener(OnHoverEnter);
        grab.hoverExited.AddListener(OnHoverExit);
        WeaponInventory.OnChanged += RefreshLabel;
        SettingsManager.OnLanguageChanged += RefreshLabel;
    }

    void OnDisable()
    {
        if (grab)
        {
            grab.selectEntered.RemoveListener(OnGrabbed);
            grab.hoverEntered.RemoveListener(OnHoverEnter);
            grab.hoverExited.RemoveListener(OnHoverExit);
        }
        WeaponInventory.OnChanged -= RefreshLabel;
        SettingsManager.OnLanguageChanged -= RefreshLabel;
    }

    void OnDestroy()
    {
        if (label) Destroy(label.gameObject);
    }

    // 手靠近 / 射線指到：價格牌多一行提示、手把震一下，確認「有抓得到」
    int hoverCount;
    void OnHoverEnter(HoverEnterEventArgs args)
    {
        hoverCount++;
        RefreshLabel();
        if (args.interactorObject is XRBaseControllerInteractor c) c.SendHapticImpulse(hoverHaptic, 0.05f);
    }

    void OnHoverExit(HoverExitEventArgs args)
    {
        hoverCount = Mathf.Max(0, hoverCount - 1);
        RefreshLabel();
    }

    void OnGrabbed(SelectEnterEventArgs args)
    {
        Debug.Log($"[Shop] 抓到展示品 {toolId}（{args.interactorObject.transform.name}）");
        var inv = WeaponInventory.Instance;
        bool give = false;
        if (tool && inv)
        {
            string name = Loc.ToolName(tool);
            if (activeCopy)
                WeaponInventory.ShowMessage(Loc.Format("shop_already_have", "{0} 已經在你身上或物品欄裡", name));
            else if (inv.Owns(tool))
                give = true;   // 擁有但複製品不見了 → 免費再給一把
            else if (inv.CanBuy(tool, out string reason))
            {
                give = true;   // 先給複製品，放進物品欄才扣錢
                WeaponInventory.ShowMessage(tool.price > 0
                    ? Loc.Format("shop_put_in_inventory", "放進物品欄就完成購買：{0}（${1:N0}）", name, tool.price)
                    : Loc.Format("shop_put_in_inventory_free", "放進物品欄就能使用：{0}", name));
            }
            else WeaponInventory.ShowMessage(reason);
        }
        StartCoroutine(HandOver(args.interactorObject, give));
    }

    // 下一幀：放開展示品；要給武器的話，生出複製品直接塞到同一隻手
    IEnumerator HandOver(IXRSelectInteractor hand, bool give)
    {
        yield return null;
        var manager = grab.interactionManager;
        if (manager && grab.isSelected) manager.CancelInteractableSelection((IXRSelectInteractable)grab);
        transform.SetPositionAndRotation(homePos, homeRot);
        if (!give) yield break;

        activeCopy = SpawnCopy();
        var copyGrab = activeCopy.GetComponent<XRGrabInteractable>();
        if (manager && hand != null && copyGrab) manager.SelectEnter(hand, (IXRSelectInteractable)copyGrab);
    }

    /// <summary>存檔還原用：直接生一把「已擁有」的複製品（給物品欄格子用）。找不到這把的展示品回傳 null</summary>
    public static VRInventoryItem CreateOwnedCopy(ToolData tool)
    {
        if (!tool) return null;
        foreach (var shop in FindObjectsByType<WeaponShopItem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (shop.toolId != tool.toolId || !shop.tool) continue;
            if (shop.activeCopy) return null;   // 已經有一把了
            shop.activeCopy = shop.SpawnCopy();
            return shop.activeCopy.GetComponent<VRInventoryItem>();
        }
        Debug.LogWarning($"[Shop] 場景裡找不到 {tool.toolId} 的展示品，無法照存檔放回物品欄");
        return null;
    }

    GameObject SpawnCopy()
    {
        GameObject copy;
        s_cloning = true;
        try { copy = Instantiate(gameObject, homePos, homeRot); }
        finally { s_cloning = false; }
        copy.name = $"{tool.toolId} (玩家)";

        var g = copy.GetComponent<XRGrabInteractable>();
        g.trackPosition = true;
        g.trackRotation = true;
        g.throwOnDetach = false;   // 放手就停在原地，不會亂飛

        copy.GetComponent<VRInventoryItem>().Configure(tool.toolId, Loc.ToolName(tool), tool.icon);
        var inv = WeaponInventory.Instance;
        copy.AddComponent<WeaponPickup>().Init(tool, pendingPurchase: !(inv && inv.Owns(tool)), refusedFloatSeconds, seaDropDepth);
        return copy;
    }

    void LateUpdate()
    {
        // 展示品永遠釘在原位（就算被什麼東西推到也會回來）
        if (transform.position != homePos || transform.rotation != homeRot)
            transform.SetPositionAndRotation(homePos, homeRot);

        if (!label) return;
        label.transform.position = homePos + Vector3.up * (labelOffsetY >= 0f ? labelOffsetY : labelHeight);
        var cam = Camera.main;
        if (cam)
        {
            Vector3 d = label.transform.position - cam.transform.position;
            if (d.sqrMagnitude > 0.0001f) label.transform.rotation = Quaternion.LookRotation(d, Vector3.up);
        }
    }

    // ── 價格牌 ────────────────────────────────────
    void BuildLabel()
    {
        var go = new GameObject($"PriceLabel_{toolId}");
        label = go.AddComponent<TextMeshPro>();
        var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/SourceHanSerif-Medium SDF");
        if (font) label.font = font;
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.rectTransform.sizeDelta = new Vector2(1f, 0.3f);
        label.fontSize = labelFontSize * 10f;   // TextMeshPro（3D）字級 10 ≈ 1 公尺
        label.enableAutoSizing = false;
        label.outlineWidth = 0.2f;
        label.outlineColor = new Color32(0, 0, 0, 200);
    }

    void RefreshLabel()
    {
        if (!label || !tool) return;
        var inv = WeaponInventory.Instance;
        bool owned = inv && inv.Owns(tool);
        string name = Loc.ToolName(tool);
        string price = owned ? Loc.Get("shop_label_owned", "已擁有")
                     : tool.price <= 0 ? Loc.Get("shop_label_free", "免費")
                     : $"${tool.price:N0}";
        string hint = hoverCount > 0 ? "\n<size=70%>" + Loc.Get("shop_label_grab_hint", "按 Grip 拿取") + "</size>" : "";
        label.text = $"{name}\n{price}{hint}";
        label.color = owned ? ownedColor : labelColor;
    }
}

// ════════════════════════════════════════════════════════
// WeaponPickup：玩家從展示台拿到的那一把武器（複製品）— 程式自動加，不用掛
//   還沒買（pending）：
//     - 放進物品欄的一般格子 → 扣錢、購買成功（錢不夠就從格子拿掉、取消）
//       放法 1：抓著武器，打開物品欄，射線指到空格按扳機
//       放法 2：抓著武器，打開物品欄，直接放開 Grip → 放進指著的空格（沒指到就放第一個空格）
//     - 沒放進物品欄就放手 → 消失，購買取消，不扣錢
//   已經買了（從物品欄按 Grip 拿出來）：
//     - 物品欄開著、射線指著空格放手 → 放進那格
//     - 指著有東西的格子放手 → 兩個對調；指著選單 / 圖鑑 → 放回原本那格
//     - 沒指著物品欄放手（或物品欄已經關了）→ 掉在地上，落地 1 秒後消失 = 丟棄
//       （還是擁有，回小屋抓展示品可以免費再拿一把）
//   複製品不受重力、不會被撞走，也不會擋玩家
// ════════════════════════════════════════════════════════
[DisallowMultipleComponent]
public class WeaponPickup : MonoBehaviour
{
    public bool PendingPurchase { get; private set; }

    ToolData tool;
    XRGrabInteractable grab;
    Rigidbody rb;
    VRInventoryItem item;
    enum DropResult { NotOpen, Stored, Refused }
    float refusedFloatSeconds = 8f;   // 拖到有東西的格子後，武器在原地浮幾秒等你重抓
    float seaDropDepth = 0.3f;
    bool dropped;
    float gripUpTime;

    /// <summary>從哪一格拿出來的（放手時指著不能放的格子 → 放回這格）。HexInventoryController 拿出時設定</summary>
    public HexInventorySlotUI OriginSlot { get; set; }

    public void Init(ToolData toolData, bool pendingPurchase, float refusedFloat, float seaDepth)
    {
        tool = toolData;
        PendingPurchase = pendingPurchase;
        refusedFloatSeconds = refusedFloat;
        seaDropDepth = seaDepth;
    }

    void Awake()
    {
        grab = GetComponent<XRGrabInteractable>();
        rb = GetComponent<Rigidbody>();
        item = GetComponent<VRInventoryItem>();
        foreach (var p in GetComponentsInChildren<Projectile>()) p.enabled = false;
        if (rb) { rb.isKinematic = true; rb.useGravity = false; }
    }

    void OnEnable()
    {
        // 從物品欄拿出來時物件重新啟用，IgnoreCollision 會失效，每次啟用都設一次
        WeaponShopItem.IgnorePlayer(gameObject);
        if (grab) grab.selectExited.AddListener(OnReleased);
        HexInventoryController.TrackTakenOut(grab);
    }

    void OnDisable()
    {
        if (grab) grab.selectExited.RemoveListener(OnReleased);
    }

    string Name => tool ? Loc.ToolName(tool) : (item ? item.ItemName : name);

    void OnReleased(SelectExitEventArgs args)
    {
        // 放進物品欄的流程是「先放手、再收進格子（物件被關掉）」，所以等一幀再判斷
        // 物件被關掉後自己的協程會停，交給常駐的 WeaponInventory 來跑
        var runner = WeaponInventory.Instance;
        if (runner) runner.StartCoroutine(AfterRelease(this));
    }

    static IEnumerator AfterRelease(WeaponPickup p)
    {
        yield return null;
        if (!p || (p.grab && p.grab.isSelected)) yield break;   // 已被刪掉、或又被抓起來

        bool storedInInventory = !p.gameObject.activeSelf;   // 用扳機點格子放進去的

        // 已經買過的（從物品欄拿出來）：指空格 = 放進去；指其他格子 = 放回原格；沒指物品欄 = 丟棄
        if (!p.PendingPurchase)
        {
            if (storedInInventory || HexInventoryController.PlaceReleasedItem(p.item, p.OriginSlot)) { p.OriginSlot = null; yield break; }
            p.DropToFloor();
            yield break;
        }

        if (!storedInInventory)
        {
            var drop = p.TryDropIntoOpenInventory();
            if (drop == DropResult.Stored) storedInInventory = true;
            else if (drop == DropResult.Refused)
            {
                // 格子有東西：武器停在原地浮著，給玩家幾秒重新抓起來放到別格
                for (float t = 0f; t < p.refusedFloatSeconds; t += Time.deltaTime)
                {
                    yield return null;
                    if (!p || !p.gameObject.activeSelf || (p.grab && p.grab.isSelected)) yield break;
                }
                if (!p) yield break;
            }
        }
        if (storedInInventory)
        {
            if (p.PendingPurchase) p.CompletePurchase();
            yield break;
        }

        // 放在外面：取消購買
        WeaponInventory.ShowMessage(Loc.Format("shop_cancelled", "沒有放進物品欄，已取消購買：{0}", p.Name));
        Destroy(p.gameObject);
    }

    void CompletePurchase()
    {
        var inv = WeaponInventory.Instance;
        if (inv && tool && inv.TryBuy(tool))   // 成功訊息由 WeaponInventory 顯示
        {
            PendingPurchase = false;
            return;
        }
        // 買不起（例如錢在這段時間變少了）：從格子拿掉
        foreach (var slot in FindObjectsByType<HexInventorySlotUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (slot.StoredSceneInstance == gameObject) slot.ClearItem();
        Destroy(gameObject);
    }

    // 丟棄：掉在地上，落地後過一下就消失（消失時間在 HexInventoryController 的 Drop Vanish Seconds）
    void DropToFloor()
    {
        if (dropped) return;
        dropped = true;
        OriginSlot = null;
        WeaponInventory.ShowMessage(Loc.Format("inventory_discarded", "丟棄 {0}（回小屋可以免費再拿）", Name));
        HexInventoryController.DropAndVanish(gameObject);
    }

    void Update()
    {
        if (dropped) return;
        if (grab && grab.isSelected)
        {
            HexInventoryController.ReleaseIfGripUp(grab, ref gripUpTime);   // Grip 放開了卻卡在手上的保險
            return;
        }
        // 保險：被什麼東西推進海裡（還沒買的直接消失，買過的當作丟棄）
        if (transform.position.y < SeaArea.WaterSurfaceY - seaDropDepth)
        {
            if (PendingPurchase) Destroy(gameObject);
            else DropToFloor();
        }
    }

    // 物品欄開著的時候放手（還沒買的）：
    //   指著空格 → 放進那格；指著有東西的格子 → 原本的東西順時針擠一格；4 格都滿 → 提示，武器停在原地幾秒讓你重抓
    //   沒指到一般格子 → 放第一個空格；全部都滿 → 同上
    DropResult TryDropIntoOpenInventory()
    {
        if (!item) return DropResult.NotOpen;
        foreach (var inv in FindObjectsByType<HexInventoryController>(FindObjectsSortMode.None))
        {
            if (!inv.IsOpen) continue;
            var hovered = inv.HoveredSlot;
            if (hovered && hovered.SlotType == InventorySlotType.ItemSlot)
            {
                // 指著有東西的格子：原本的東西順時針擠一格（選單、圖鑑跳過）；4 格都滿才不能放
                if (HexInventoryController.TryPlaceInSlot(hovered, item, null)) return DropResult.Stored;
                HexInventoryController.ShowSlotOccupiedMessage();
                return DropResult.Refused;
            }
            if (TryStoreInInventory()) return DropResult.Stored;
            HexInventoryController.ShowSlotOccupiedMessage();
            return DropResult.Refused;
        }
        return DropResult.NotOpen;
    }


    bool TryStoreInInventory()
    {
        if (!item) return false;
        foreach (var slot in FindObjectsByType<HexInventorySlotUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (slot.SlotType != InventorySlotType.ItemSlot || slot.HasItem) continue;
            slot.StoreItem(item);   // 會把這個物件關掉，從物品欄拿出來時再打開
            return true;
        }
        return false;
    }
}
