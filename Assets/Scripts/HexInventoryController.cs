using UnityEngine.Events;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

public class HexInventoryController : MonoBehaviour
{
    [Header("按鍵輸入設定（預設左手 X / 右手 A 開啟，食指板機點擊）")]
    [SerializeField] private InputActionProperty leftGripAction;    // 綁定左手 X (primaryButton)
    [SerializeField] private InputActionProperty rightGripAction;   // 綁定右手 A (primaryButton)
    [SerializeField] private InputActionProperty leftTriggerAction;
    [SerializeField] private InputActionProperty rightTriggerAction;

    [Tooltip("按住幾秒後叫出物品欄（設為 0 即按住立刻開啟）")]
    [SerializeField] private float holdDurationToOpen = 0f;
    [Range(0.1f, 1f)]
    [SerializeField] private float pressThreshold = 0.6f;

    [Header("VR 手把射線與交互器參考")]
    [SerializeField] private XRInteractionManager interactionManager;
    [SerializeField] private XRRayInteractor leftRayInteractor;
    [SerializeField] private XRRayInteractor rightRayInteractor;
    [SerializeField] private XRBaseInteractor leftDirectInteractor;
    [SerializeField] private XRBaseInteractor rightDirectInteractor;

    [Header("六邊形排列與彈出參數（手動右鍵套用，不會覆蓋目前擺好的位置）")]
    [Tooltip("依序填入 6 個梯形：0=右上, 1=左上, 2=左中, 3=左下(選單), 4=右下(圖鑑), 5=右中")]
    [SerializeField] private List<HexInventorySlotUI> slots = new List<HexInventorySlotUI>(6);
    [SerializeField] private float baseRadius = 62f;
    [SerializeField] private float popOutDistance = 16f;
    [SerializeField] private Vector2 bottomTwoExtraOffset = new Vector2(0f, -14f);

    [Header("射線中心生成與判定距離")]
    [SerializeField] private float spawnDistanceAlongRay = 0.65f;
    [Tooltip("物品欄離視線中心最多幾度：手把朝天、朝地或朝旁邊時打開，物品欄會移回視線內，不會開在看不到的地方。0 = 關閉")]
    [Range(0f, 60f)]
    [SerializeField] private float maxAngleFromView = 30f;
    [SerializeField] private float innerDeadzoneRadius = 22f;
    [SerializeField] private float outerMaxRadius = 150f;

    [Header("選單（左下）召喚與動畫設定")]
    [SerializeField] private GameObject menuProp;
    [SerializeField] private Animator menuAnimator;
    [Tooltip("調整選單召喚時的初始旋轉角度偏移 (X, Y, Z)")]
    [SerializeField] private Vector3 menuRotationOffset = Vector3.zero;
    [SerializeField] private string menuAppearState = "Appear";
    [SerializeField] private string menuDisappearState = "Disappear";

    [Header("選單收回／重開重置設定（保留翻頁中可收回，重開回歸主頁）")]
    [Tooltip("拖入 Menu_System 下的 Menu_Canva 的 CanvasGroup")]
    [SerializeField] private CanvasGroup menuMainCanvasGroup;
    [Tooltip("拖入 Settings_Canva 與 Statistics_Canva")]
    [SerializeField] private GameObject[] menuSubPages;
    [Tooltip("勾選：子頁面以 SetActive(false) 隱藏；取消勾選：改將子頁面 CanvasGroup Alpha 歸零")]
    [SerializeField] private bool hideSubPagesWithSetActive = true;
    [Tooltip("掛入 UIInteractionLocker 或翻頁控制腳本的重置／解鎖函式（重開動畫播完後執行）")]
    [SerializeField] private UnityEvent onMenuReset;

    [Header("圖鑑（右下）召喚與動畫設定")]
    [SerializeField] private GameObject fieldGuideProp;
    [SerializeField] private Animator fieldGuideAnimator;
    [Tooltip("調整圖鑑召喚時的初始旋轉角度偏移 (X, Y, Z)，預設 Y=90 讓書本正面朝向玩家")]
    [SerializeField] private Vector3 guideRotationOffset = new Vector3(0f, 90f, 0f);
    [SerializeField] private string guideAppearState = "Appear";
    [SerializeField] private string guideOpenState = "open";
    [SerializeField] private string guideCloseState = "close";
    [SerializeField] private string guideDisappearState = "Disappear";

    [Header("玩家視線前方浮空位置設定")]
    [SerializeField] private Transform playerHeadCamera;
    [SerializeField] private float propSummonDistance = 0.65f;
    [SerializeField] private float propVerticalOffset = -0.05f;
    [Tooltip("勾選後開場自動隱藏選單與圖鑑，等待玩家從物品欄點選召喚")]
    [SerializeField] private bool hidePropsOnStart = false;

    [Header("一般物品取出距離設定（不影響選單與圖鑑）")]
    [Tooltip("取出一般物品時，距離手把射線起點的前方距離（公尺）")]
    [SerializeField] private float itemSpawnDistance = 0.45f;
    [Tooltip("取出一般物品時的額外共用偏移（X 左右, Y 上下, Z 前後）")]
    [SerializeField] private Vector3 itemSpawnOffset = Vector3.zero;
    [Tooltip("勾選：取出後直接握在手上；取消勾選：只生成在前方空間讓玩家自己抓")]
    [SerializeField] private bool autoGrabOnTakeOut = true;

    [Header("用 Grip 把物品從物品欄抓出來（丟棄 / 換格子）── 選單、圖鑑兩格不能抓")]
    [Tooltip("物品欄開著，射線指著有東西的一般格子按住 Grip → 手上抓著實體、那格圖示暫時消失（物品欄保持開著）\n" +
             "放開 Grip：射線指著空格 = 放進那格；指著有東西的格子 / 選單 / 圖鑑 = 放回原格；沒指著物品欄 = 掉在地上消失")]
    [SerializeField] private bool gripTakeOut = true;
    [Tooltip("丟棄的物品落地後幾秒消失")]
    [SerializeField] private float dropVanishSeconds = 1f;
    [Tooltip("保險：一直沒落地（掉出地圖）最多幾秒就消失")]
    [SerializeField] private float dropMaxLifetime = 6f;
    [Tooltip("左手 Grip（留空 = 自動用 <XRController>{LeftHand}/{GripButton}，電腦模擬器是 G）")]
    [SerializeField] private InputActionProperty leftTakeOutAction;
    [Tooltip("右手 Grip（留空 = 自動用 <XRController>{RightHand}/{GripButton}）")]
    [SerializeField] private InputActionProperty rightTakeOutAction;

    [Header("手把震動回饋")]
    [SerializeField] private float hoverHapticAmp = 0.15f;
    [SerializeField] private float hoverHapticDur = 0.04f;
    [SerializeField] private float clickHapticAmp = 0.35f;
    [SerializeField] private float clickHapticDur = 0.1f;

    private static readonly float[] SectorAngles = { 60f, 120f, 180f, 240f, 300f, 0f };
    private static readonly float[] TrapezoidZRotations = { -30f, 30f, 90f, 150f, -150f, -90f };

    private CanvasGroup canvasGroup;
    private bool isOpen = false;

    // ── 給其他腳本用的掛勾（WeaponSelector / WeaponPickup / ThrowController）──
    /// <summary>有任何一個物品欄正打開（打開時扳機是用來點格子，ThrowController 不會開始瞄準）</summary>
    public static bool AnyOpen => s_OpenCount > 0;
    static int s_OpenCount;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        s_OpenCount = 0; OnStoredItemSelected = null;
        s_TakenOut.Clear();
        s_LeftGripWatch?.Dispose(); s_RightGripWatch?.Dispose();
        s_LeftGripWatch = s_RightGripWatch = null;
    }

    // ── 手上拿著從物品欄 / 商店拿出來的實體（2026-12-22 加）──────────────
    // 1. ThrowController 用 AnyItemHeld 判斷：手上拿著物品時按扳機不會再生出武器
    // 2. ReleaseIfGripUp：保險機制，Grip 已經放開但 XRI 沒有讓物品離手（卡在手上）時，強制放手
    //    放手後走原本的流程（放進物品欄 / 丟棄）
    static readonly List<XRGrabInteractable> s_TakenOut = new List<XRGrabInteractable>();
    static InputAction s_LeftGripWatch, s_RightGripWatch;

    /// <summary>登記一個「從物品欄 / 商店拿出來的實體」（WeaponPickup、InventoryReleaseWatcher 呼叫）</summary>
    public static void TrackTakenOut(XRGrabInteractable g)
    {
        if (g && !s_TakenOut.Contains(g)) s_TakenOut.Add(g);
    }

    /// <summary>有任何一隻手正拿著從物品欄 / 商店拿出來的實體</summary>
    public static bool AnyItemHeld
    {
        get
        {
            s_TakenOut.RemoveAll(g => !g);
            foreach (var g in s_TakenOut) if (g.isSelected) return true;
            return false;
        }
    }

    /// <summary>每幀呼叫：抓著物品的那隻手 Grip 已經放開超過 0.25 秒，還沒離手 → 強制放手</summary>
    public static void ReleaseIfGripUp(XRGrabInteractable grab, ref float gripUpTime)
    {
        if (!grab || !grab.isSelected) { gripUpTime = 0f; return; }
        var interactor = grab.firstInteractorSelecting;
        var comp = interactor as Component;
        var t = comp ? comp.transform : null;
        if (IsGripHeld(t)) { gripUpTime = 0f; return; }

        gripUpTime += Time.unscaledDeltaTime;
        if (gripUpTime < 0.25f) return;
        gripUpTime = 0f;
        var manager = grab.interactionManager;
        if (manager == null || interactor == null) return;
        Debug.Log($"[Inventory] Grip 已放開但 {grab.name} 還黏在手上，強制放手");
        manager.SelectExit(interactor, (IXRSelectInteractable)grab);
    }

    static bool IsGripHeld(Transform interactor)
    {
        if (s_LeftGripWatch == null)
        {
            s_LeftGripWatch = new InputAction("LeftGripWatch", InputActionType.Button, "<XRController>{LeftHand}/{GripButton}");
            s_RightGripWatch = new InputAction("RightGripWatch", InputActionType.Button, "<XRController>{RightHand}/{GripButton}");
            s_LeftGripWatch.Enable(); s_RightGripWatch.Enable();
        }
        bool left = s_LeftGripWatch.IsPressed(), right = s_RightGripWatch.IsPressed();
        // 從物件名稱判斷是哪一隻手（XR Origin 底下的 Left / Right Controller）
        for (var p = interactor; p != null; p = p.parent)
        {
            if (p.name.Contains("Left")) return left;
            if (p.name.Contains("Right")) return right;
        }
        return left || right;   // 分不出哪隻手：任一隻按著都算
    }
    /// <summary>空手點「有東西的格子」時先問這個；回傳 true = 已處理（例如切換武器），就不把物品拿出來</summary>
    public static System.Func<HexInventorySlotUI, bool> OnStoredItemSelected;
    public bool IsOpen => isOpen;
    /// <summary>全部 6 個格子（照 Inspector 的順序）</summary>
    public IReadOnlyList<HexInventorySlotUI> Slots => slots;
    /// <summary>射線目前指著的格子（沒打開或沒指到 = null）</summary>
    public HexInventorySlotUI HoveredSlot =>
        isOpen && currentHoveredIndex >= 0 && currentHoveredIndex < slots.Count ? slots[currentHoveredIndex] : null;
    void SetOpen(bool open)
    {
        if (isOpen == open) return;
        isOpen = open;
        s_OpenCount = Mathf.Max(0, s_OpenCount + (open ? 1 : -1));
    }
    private void OnDisable()
    {
        SetOpen(false);
        fallbackLeftTakeOut?.Disable();
        fallbackRightTakeOut?.Disable();
    }
    private bool activeHandIsLeft = false;

    private float leftHoldTimer = 0f;
    private float rightHoldTimer = 0f;
    private bool leftSuppressUntilRelease = false;
    private bool rightSuppressUntilRelease = false;
    private bool wasTriggerPressed = false;
    private bool wasLeftTakeOut = false;
    private bool wasRightTakeOut = false;
    private InputAction fallbackLeftTakeOut, fallbackRightTakeOut;
    private int currentHoveredIndex = -1;

    private bool isMenuOut = false;
    private bool isMenuAnimating = false;
    private bool isFieldGuideOut = false;
    private bool isFieldGuideAnimating = false;

    static float s_DropVanishSeconds = 1f, s_DropMaxLifetime = 6f;

    private void Awake()
    {
        s_DropVanishSeconds = dropVanishSeconds;
        s_DropMaxLifetime = dropMaxLifetime;
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();

        if (interactionManager == null)
            interactionManager = FindFirstObjectByType<XRInteractionManager>();

        if (playerHeadCamera == null && Camera.main != null)
            playerHeadCamera = Camera.main.transform;

        // 僅同步懸停彈出距離，不覆蓋你在編輯器中擺好的格子位置與縮放
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null)
            {
                slots[i].SetPopOutDistance(popOutDistance);
            }
        }

        if (menuProp != null)
        {
            if (menuAnimator == null) menuAnimator = menuProp.GetComponentInChildren<Animator>(true);
            if (hidePropsOnStart) menuProp.SetActive(false);
            isMenuOut = menuProp.activeSelf;
        }

        if (fieldGuideProp != null)
        {
            if (fieldGuideAnimator == null) fieldGuideAnimator = fieldGuideProp.GetComponentInChildren<Animator>(true);
            if (hidePropsOnStart) fieldGuideProp.SetActive(false);
            isFieldGuideOut = fieldGuideProp.activeSelf;
        }

        CloseInventory();
    }

    private void OnEnable()
    {
        leftGripAction.action?.Enable();
        rightGripAction.action?.Enable();
        leftTriggerAction.action?.Enable();
        rightTriggerAction.action?.Enable();
        leftTakeOutAction.action?.Enable();
        rightTakeOutAction.action?.Enable();
        if (fallbackLeftTakeOut == null)
        {
            fallbackLeftTakeOut = new InputAction("TakeOutLeft", InputActionType.Button);
            fallbackLeftTakeOut.AddBinding("<XRController>{LeftHand}/{GripButton}");
            fallbackRightTakeOut = new InputAction("TakeOutRight", InputActionType.Button);
            fallbackRightTakeOut.AddBinding("<XRController>{RightHand}/{GripButton}");
        }
        fallbackLeftTakeOut.Enable();
        fallbackRightTakeOut.Enable();
    }

    private void OnDestroy()
    {
        fallbackLeftTakeOut?.Dispose();
        fallbackRightTakeOut?.Dispose();
    }

    private bool IsTakeOutPressed(bool left)
    {
        InputActionProperty prop = left ? leftTakeOutAction : rightTakeOutAction;
        if (prop.action != null && prop.action.bindings.Count > 0) return IsActionPressed(prop);
        InputAction fb = left ? fallbackLeftTakeOut : fallbackRightTakeOut;
        return fb != null && fb.IsPressed();
    }

    [ContextMenu("套用六邊形梯形排列（會重設位置）")]
    public void ApplyHexagonLayout()
    {
        for (int i = 0; i < slots.Count && i < 6; i++)
        {
            if (slots[i] == null) continue;
            Vector2 extra = (i == 3 || i == 4) ? bottomTwoExtraOffset : Vector2.zero;
            slots[i].SetupGeometry(SectorAngles[i], TrapezoidZRotations[i], baseRadius, extra, popOutDistance);
        }
    }

    private void Update()
    {
        bool leftGrip = IsActionPressed(leftGripAction);
        bool rightGrip = IsActionPressed(rightGripAction);

        if (!leftGrip) leftSuppressUntilRelease = false;
        if (!rightGrip) rightSuppressUntilRelease = false;

        if (!isOpen)
        {
            if (leftGrip && !leftSuppressUntilRelease)
            {
                leftHoldTimer += Time.unscaledDeltaTime;
                if (holdDurationToOpen <= 0f || leftHoldTimer >= holdDurationToOpen)
                {
                    OpenInventory(true);
                }
            }
            else
            {
                leftHoldTimer = 0f;
            }

            if (!isOpen && rightGrip && !rightSuppressUntilRelease)
            {
                rightHoldTimer += Time.unscaledDeltaTime;
                if (holdDurationToOpen <= 0f || rightHoldTimer >= holdDurationToOpen)
                {
                    OpenInventory(false);
                }
            }
            else if (!rightGrip || rightSuppressUntilRelease)
            {
                rightHoldTimer = 0f;
            }
        }
        else
        {
            bool activeGripHeld = activeHandIsLeft ? leftGrip : rightGrip;
            if (!activeGripHeld)
            {
                SelectHoveredWeaponOnRelease();   // 指著武器格放開按鍵 = 換成那把武器
                CloseInventory();
                return;
            }

            UpdateRayHover();

            // 兩隻手的扳機都可以點（之前只認開物品欄那隻手，按另一隻手的扳機會沒反應）
            bool triggerPressed = IsActionPressed(leftTriggerAction) || IsActionPressed(rightTriggerAction);
            if (triggerPressed && !wasTriggerPressed)
            {
                OnSlotClicked();
            }
            wasTriggerPressed = triggerPressed;
            if (!isOpen) return;   // 點完格子可能已經關掉

            // 指著武器格按 Grip → 拿到那隻手上（要丟掉或換格子）
            if (gripTakeOut)
            {
                bool leftTake = IsTakeOutPressed(true);
                bool rightTake = IsTakeOutPressed(false);
                if (leftTake && !wasLeftTakeOut) TryTakeOutHovered(true);
                else if (rightTake && !wasRightTakeOut) TryTakeOutHovered(false);
                wasLeftTakeOut = leftTake;
                wasRightTakeOut = rightTake;
            }
        }
    }

    // 物品欄開著、射線指著有東西的一般格子、按 Grip 的那隻手是空的 → 把東西拿到那隻手上
    private void TryTakeOutHovered(bool leftHand)
    {
        if (currentHoveredIndex < 0 || currentHoveredIndex >= slots.Count) return;
        HexInventorySlotUI slot = slots[currentHoveredIndex];
        if (slot == null || slot.SlotType != InventorySlotType.ItemSlot || !slot.HasItem) return;

        XRBaseInteractor hand = leftHand ? leftDirectInteractor : rightDirectInteractor;
        if (hand == null || !hand.isActiveAndEnabled) hand = leftHand ? leftRayInteractor : rightRayInteractor;
        if (hand == null) return;
        if (hand.hasSelection)
        {
            Debug.Log("[Inventory] 按了 Grip，但那隻手已經拿著東西");
            return;
        }

        GameObject prefabToSpawn = slot.StoredPrefab;
        GameObject instanceToActivate = slot.StoredSceneInstance;
        Debug.Log($"[Inventory] Grip 抓出第 {currentHoveredIndex} 格（{slot.StoredItemId}）");
        slot.ClearItem();   // 圖示暫時消失，放回去時會再出現
        GameObject spawned = SpawnAndEquipItem(prefabToSpawn, instanceToActivate, hand, forceGrab: true);
        if (spawned != null)
        {
            if (spawned.TryGetComponent(out XRGrabInteractable takenGrab)) TrackTakenOut(takenGrab);
            if (spawned.TryGetComponent(out WeaponPickup pickup)) pickup.OriginSlot = slot;
            else   // 非武器的一般物品也一樣處理
            {
                if (!spawned.TryGetComponent(out InventoryReleaseWatcher watcher)) watcher = spawned.AddComponent<InventoryReleaseWatcher>();
                watcher.Init(slot);
            }
        }
        SendHaptic(leftHand, clickHapticAmp, clickHapticDur);
        // 物品欄保持開著：放開 Grip 時看射線指哪裡決定放進去還是丟棄
    }

    // ── 抓出來的物品放手時的處理（WeaponPickup、InventoryReleaseWatcher 共用）──

    /// <summary>放手時物品欄開著、射線指著格子 → 放進去（或放回原格），回傳 true；沒指著物品欄 → false（呼叫端去丟棄）</summary>
    public static bool PlaceReleasedItem(VRInventoryItem item, HexInventorySlotUI origin)
    {
        if (item == null) return false;
        foreach (var inv in FindObjectsByType<HexInventoryController>(FindObjectsSortMode.None))
        {
            if (!inv.IsOpen) continue;
            HexInventorySlotUI hovered = inv.HoveredSlot;
            if (hovered == null) return false;   // 物品欄開著但沒指到格子 = 丟棄

            // 一般格：空的直接放；有東西就和原本那格對調
            if (hovered.SlotType == InventorySlotType.ItemSlot)
            {
                if (TryPlaceInSlot(hovered, item, origin)) return true;
                ShowSlotOccupiedMessage();
            }
            // 指著選單、圖鑑（或真的放不下）→ 放回原本那格
            if (origin != null && !origin.HasItem) { origin.StoreItem(item); return true; }
            foreach (var s in inv.slots)
                if (s != null && s.SlotType == InventorySlotType.ItemSlot && !s.HasItem) { s.StoreItem(item); return true; }
            return false;
        }
        return false;   // 物品欄已經關了 = 丟棄
    }

    // ── 放進有東西的格子：對調 / 順時針擠開 ──────────────

    /// <summary>從物品欄抓出來的物品原本在哪一格（剛買、還沒放過的回傳 null）</summary>
    public static HexInventorySlotUI GetOrigin(VRInventoryItem item)
    {
        if (item == null) return null;
        if (item.TryGetComponent(out WeaponPickup wp)) return wp.PendingPurchase ? null : wp.OriginSlot;
        if (item.TryGetComponent(out InventoryReleaseWatcher w)) return w.Origin;
        return null;
    }

    static bool IsFreeItemSlot(HexInventorySlotUI s, HexInventorySlotUI except) =>
        s != null && s != except && s.SlotType == InventorySlotType.ItemSlot && !s.HasItem;

    static HexInventoryController OwnerOf(HexInventorySlotUI slot)
    {
        foreach (var inv in FindObjectsByType<HexInventoryController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (inv.slots.Contains(slot)) return inv;
        return null;
    }

    /// <summary>從 start 開始順時針（照格子實際擺的位置算）的一般格，不含 start；選單、圖鑑跳過</summary>
    float SlotAngle(HexInventorySlotUI s)
    {
        Vector3 p = transform.InverseTransformPoint(s.transform.position);
        float a = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
        return a < 0f ? a + 360f : a;
    }

    List<HexInventorySlotUI> ClockwiseItemSlotsAfter(HexInventorySlotUI start)
    {
        float startAngle = SlotAngle(start);
        var list = new List<HexInventorySlotUI>();
        foreach (var s in slots)
            if (s != null && s != start && s.SlotType == InventorySlotType.ItemSlot) list.Add(s);
        // 順時針 = 角度往下減
        list.Sort((a, b) => Mathf.Repeat(startAngle - SlotAngle(a), 360f).CompareTo(Mathf.Repeat(startAngle - SlotAngle(b), 360f)));
        return list;
    }

    /// <summary>這個物品能不能放進 target（空格 / 可以對調 / 順時針還有空位可以擠）</summary>
    public static bool CanPlaceInSlot(HexInventorySlotUI target, HexInventorySlotUI origin)
    {
        if (target == null || target.SlotType != InventorySlotType.ItemSlot) return false;
        if (!target.HasItem || IsFreeItemSlot(origin, target)) return true;
        var inv = OwnerOf(target);
        return inv != null && inv.ClockwiseItemSlotsAfter(target).Exists(s => !s.HasItem);
    }

    /// <summary>
    /// 放進 target：空格直接放；有東西時
    ///   有原格（從物品欄抓出來的）→ 兩個對調
    ///   沒有原格（剛買的）→ 原本的東西順時針擠一格，那格也有東西就一路往下擠到第一個空格（選單、圖鑑跳過）
    /// 放不下回傳 false，什麼都不動
    /// </summary>
    public static bool TryPlaceInSlot(HexInventorySlotUI target, VRInventoryItem item, HexInventorySlotUI origin)
    {
        if (target == null || item == null || target.SlotType != InventorySlotType.ItemSlot) return false;
        if (!target.HasItem) { target.StoreItem(item); return true; }

        if (IsFreeItemSlot(origin, target))
        {
            Debug.Log($"[Inventory] 對調：{target.StoredItemId} 移到原本的格子");
            target.MoveItemTo(origin);
            target.StoreItem(item);
            return true;
        }

        var inv = OwnerOf(target);
        if (inv == null) return false;
        var order = inv.ClockwiseItemSlotsAfter(target);
        int empty = order.FindIndex(s => !s.HasItem);
        if (empty < 0) return false;   // 4 格都滿
        for (int i = empty; i > 0; i--) order[i - 1].MoveItemTo(order[i]);
        target.MoveItemTo(order[0]);
        Debug.Log($"[Inventory] 順時針擠開 {empty + 1} 格，放進 {item.ItemId}");
        target.StoreItem(item);
        return true;
    }

    /// <summary>丟棄：放開物理掉到地上，落地後 Drop Vanish Seconds 秒消失</summary>
    public static void DropAndVanish(GameObject go)
    {
        if (go == null) return;
        if (go.TryGetComponent(out XRGrabInteractable g)) g.enabled = false;   // 掉下去途中不能再抓
        if (go.TryGetComponent(out Rigidbody rb))
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.velocity = Vector3.zero;   // 直接掉下去，不是丟出去（升級到 Unity 6 時改成 rb.linearVelocity）
            rb.angularVelocity = Vector3.zero;
        }
        if (!go.TryGetComponent(out InventoryDroppedItem d)) d = go.AddComponent<InventoryDroppedItem>();
        d.Begin(s_DropVanishSeconds, s_DropMaxLifetime);
    }

    private bool IsActionPressed(InputActionProperty actionProp)
    {
        InputAction action = actionProp.action;
        if (action == null) return false;

        if (action.type == InputActionType.Button)
            return action.IsPressed();

        return action.ReadValue<float>() >= pressThreshold;
    }

    // 打開後跟著玩家（XR Origin）移動 / 轉向：記住物品欄相對玩家身體的位置（手揮動時不跟，射線才好指）
    private Transform followRoot;
    private Vector3 followLocalPos;
    private Quaternion followLocalRot;

    private void LateUpdate()
    {
        if (!isOpen || followRoot == null) return;
        transform.SetPositionAndRotation(followRoot.TransformPoint(followLocalPos), followRoot.rotation * followLocalRot);
    }

    private void OpenInventory(bool isLeftHand)
    {
        XRRayInteractor rayInteractor = isLeftHand ? leftRayInteractor : rightRayInteractor;
        if (rayInteractor == null) return;

        SetOpen(true);
        activeHandIsLeft = isLeftHand;
        leftHoldTimer = 0f;
        rightHoldTimer = 0f;
        wasTriggerPressed = IsActionPressed(isLeftHand ? leftTriggerAction : rightTriggerAction);
        wasLeftTakeOut = IsTakeOutPressed(true);     // 打開時已經按著的 Grip（例如手上拿著武器）不算
        wasRightTakeOut = IsTakeOutPressed(false);
        currentHoveredIndex = -1;

        Transform origin = rayInteractor.rayOriginTransform != null ? rayInteractor.rayOriginTransform : rayInteractor.transform;
        transform.position = origin.position + origin.forward * spawnDistanceAlongRay;
        transform.rotation = Quaternion.LookRotation(origin.forward, Vector3.up);
        bool moved = KeepInView();
        Debug.Log($"[Inventory] 打開物品欄（{(isLeftHand ? "左手" : "右手")}{(moved ? "，手把沒對著前方，已移到視線內" : "")}）");

        followRoot = PlayerHealth.Instance != null ? PlayerHealth.Instance.transform
                   : (playerHeadCamera != null ? playerHeadCamera.root : null);
        if (followRoot != null)
        {
            followLocalPos = followRoot.InverseTransformPoint(transform.position);
            followLocalRot = Quaternion.Inverse(followRoot.rotation) * transform.rotation;
        }

        for (int i = 0; i < slots.Count; i++)
        {
            slots[i]?.ResetImmediate();
        }

        canvasGroup.alpha = 1f;
        canvasGroup.blocksRaycasts = false;
        SendHaptic(isLeftHand, hoverHapticAmp, hoverHapticDur);
    }

    // 打開的位置離視線中心太遠 → 沿原本的方向拉回視線內，並面向玩家。回傳有沒有移動
    private bool KeepInView()
    {
        if (maxAngleFromView <= 0f || playerHeadCamera == null) return false;
        Vector3 toPanel = transform.position - playerHeadCamera.position;
        Vector3 view = playerHeadCamera.forward;
        if (toPanel.sqrMagnitude > 0.0001f && Vector3.Angle(view, toPanel) <= maxAngleFromView) return false;

        Vector3 dir = toPanel.sqrMagnitude > 0.0001f
            ? Vector3.RotateTowards(view, toPanel.normalized, maxAngleFromView * Mathf.Deg2Rad, 0f)
            : view;
        transform.position = playerHeadCamera.position + dir * Mathf.Max(0.6f, spawnDistanceAlongRay);
        transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        return true;
    }

    public void CloseInventory()
    {
        SetOpen(false);
        followRoot = null;
        currentHoveredIndex = -1;
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;

        for (int i = 0; i < slots.Count; i++)
        {
            slots[i]?.ResetImmediate();
        }
    }

    private void UpdateRayHover()
    {
        XRRayInteractor rayInteractor = activeHandIsLeft ? leftRayInteractor : rightRayInteractor;
        if (rayInteractor == null) return;

        Transform origin = rayInteractor.rayOriginTransform != null ? rayInteractor.rayOriginTransform : rayInteractor.transform;
        Ray ray = new Ray(origin.position, origin.forward);
        Plane canvasPlane = new Plane(transform.forward, transform.position);

        int newHovered = -1;

        if (canvasPlane.Raycast(ray, out float enter) && enter > 0f)
        {
            Vector3 worldHit = ray.GetPoint(enter);
            Vector3 localHit = transform.InverseTransformPoint(worldHit);
            Vector2 hit2D = new Vector2(localHit.x, localHit.y);

            float dist = hit2D.magnitude;
            if (dist >= innerDeadzoneRadius && dist <= outerMaxRadius)
            {
                float angle = Mathf.Atan2(hit2D.y, hit2D.x) * Mathf.Rad2Deg;
                if (angle < 0f) angle += 360f;
                newHovered = AngleToSlotIndex(angle);
            }
        }

        if (newHovered != currentHoveredIndex)
        {
            if (currentHoveredIndex >= 0 && currentHoveredIndex < slots.Count)
                slots[currentHoveredIndex]?.SetHovered(false);

            currentHoveredIndex = newHovered;

            if (currentHoveredIndex >= 0 && currentHoveredIndex < slots.Count)
            {
                slots[currentHoveredIndex]?.SetHovered(true);
                SendHaptic(activeHandIsLeft, hoverHapticAmp, hoverHapticDur);
            }
        }
    }

    private int AngleToSlotIndex(float angleDeg)
    {
        if (angleDeg >= 30f && angleDeg < 90f) return 0;   // 右上
        if (angleDeg >= 90f && angleDeg < 150f) return 1;  // 左上
        if (angleDeg >= 150f && angleDeg < 210f) return 2; // 左中
        if (angleDeg >= 210f && angleDeg < 270f) return 3; // 左下（選單）
        if (angleDeg >= 270f && angleDeg < 330f) return 4; // 右下（圖鑑）
        return 5;                                          // 右中
    }

    // 指著一格武器、手上沒拿東西時放開開啟鍵：切換成那把武器（像轉盤選單一樣）
    private void SelectHoveredWeaponOnRelease()
    {
        if (currentHoveredIndex < 0 || currentHoveredIndex >= slots.Count) return;
        HexInventorySlotUI slot = slots[currentHoveredIndex];
        if (slot == null || slot.SlotType != InventorySlotType.ItemSlot || !slot.HasItem) return;
        if (FindHeldInventoryItem(out _) != null || OnStoredItemSelected == null) return;
        Debug.Log($"[Inventory] 放開按鍵選取第 {currentHoveredIndex} 格（{slot.StoredItemId}）");
        if (OnStoredItemSelected(slot)) SendHaptic(activeHandIsLeft, clickHapticAmp, clickHapticDur);
    }

    private void OnSlotClicked()
    {
        if (currentHoveredIndex < 0 || currentHoveredIndex >= slots.Count)
        {
            Debug.Log("[Inventory] 按了扳機，但射線沒有指到任何格子");
            return;
        }

        HexInventorySlotUI slot = slots[currentHoveredIndex];
        if (slot == null) return;
        Debug.Log($"[Inventory] 點擊第 {currentHoveredIndex} 格（{slot.SlotType}，{(slot.HasItem ? slot.StoredItemId : "空")}）");

        SendHaptic(activeHandIsLeft, clickHapticAmp, clickHapticDur);

        // 1. 左下角：僅供切換選單
        if (slot.SlotType == InventorySlotType.MenuShortcut)
        {
            ToggleMenuProp();
            SuppressAndClose();
            return;
        }

        // 2. 右下角：僅供切換圖鑑
        if (slot.SlotType == InventorySlotType.FieldGuideShortcut)
        {
            ToggleFieldGuideProp();
            SuppressAndClose();
            return;
        }

        // 3. 其餘四格：一般物品存取
        VRInventoryItem heldItem = FindHeldInventoryItem(out XRBaseInteractor holdingInteractor);

        if (!slot.HasItem)
        {
            if (heldItem != null)
            {
                ForceReleaseFromInteractor(holdingInteractor, heldItem);
                slot.StoreItem(heldItem);
                SuppressAndClose();
            }
        }
        else
        {
            // 空手點武器格 → 切換成那把武器（不拿出來）
            if (heldItem == null && OnStoredItemSelected != null && OnStoredItemSelected(slot))
            {
                SuppressAndClose();
                return;
            }

            // 手上拿著東西點到「已經有東西」的格子：
            //   從物品欄抓出來的 → 兩個對調；剛買的 → 原本那個順時針擠一格（選單、圖鑑跳過）
            if (heldItem != null)
            {
                HexInventorySlotUI origin = GetOrigin(heldItem);
                if (!CanPlaceInSlot(slot, origin)) { ShowSlotOccupiedMessage(); return; }
                ForceReleaseFromInteractor(holdingInteractor, heldItem);
                TryPlaceInSlot(slot, heldItem, origin);
                SuppressAndClose();
                return;
            }

            GameObject prefabToSpawn = slot.StoredPrefab;
            GameObject instanceToActivate = slot.StoredSceneInstance;
            slot.ClearItem();

            if (heldItem != null)
            {
                ForceReleaseFromInteractor(holdingInteractor, heldItem);
                slot.StoreItem(heldItem);
            }

            XRBaseInteractor receiveInteractor = GetPreferredReceiveInteractor(holdingInteractor);
            SpawnAndEquipItem(prefabToSpawn, instanceToActivate, receiveInteractor);
            SuppressAndClose();
        }
    }

    // --- 選單召喚與收起序列 ---

    // 選單和圖鑑一次只能出來一個：叫選單時圖鑑在外面 → 先收圖鑑，收完再拿出選單
    public void ToggleMenuProp()
    {
        if (menuProp == null || isMenuAnimating || isFieldGuideAnimating) return;
        bool show = !isMenuOut;
        if (show && isFieldGuideOut && fieldGuideProp != null)
            StartCoroutine(CloseThenOpen(FieldGuideSequenceRoutine(false), MenuSequenceRoutine(true)));
        else
            StartCoroutine(MenuSequenceRoutine(show));
    }

    private IEnumerator CloseThenOpen(IEnumerator close, IEnumerator open)
    {
        yield return StartCoroutine(close);
        yield return StartCoroutine(open);
    }

    private IEnumerator MenuSequenceRoutine(bool show)
    {
        isMenuAnimating = true;

        if (show)
        {
            HideMenuSubPages(); // 拿出前先清除殘留子頁面，避免 Take_Out 途中閃現
            PlacePropInPlayerGaze(menuProp.transform, menuRotationOffset);
            menuProp.SetActive(true);
            yield return WaitForAnimatorState(menuAnimator, menuAppearState);
            UnlockAndResetMainMenu(); // 播完拿出動畫後才解鎖主選單並重置旗標
            isMenuOut = true;
        }
        else
        {
            ForceReleasePropIfHeld(menuProp);
            yield return WaitForAnimatorState(menuAnimator, menuDisappearState);
            menuProp.SetActive(false);
            HideMenuSubPages();
            isMenuOut = false;
        }

        isMenuAnimating = false;
    }

    private void HideMenuSubPages()
    {
        if (menuSubPages == null) return;

        foreach (GameObject page in menuSubPages)
        {
            if (page == null) continue;

            if (hideSubPagesWithSetActive)
            {
                page.SetActive(false);
            }
            else if (page.TryGetComponent(out CanvasGroup cg))
            {
                cg.alpha = 0f;
                cg.interactable = false;
                cg.blocksRaycasts = false;
            }
        }
    }

    private void UnlockAndResetMainMenu()
    {
        HideMenuSubPages();

        if (menuMainCanvasGroup != null)
        {
            menuMainCanvasGroup.alpha = 1f;
            menuMainCanvasGroup.interactable = true;
            menuMainCanvasGroup.blocksRaycasts = true;
        }

        onMenuReset?.Invoke();
    }

    // --- 圖鑑召喚（Appear -> open）與收起（close -> Disappear）序列 ---

    // 叫圖鑑時選單在外面 → 先收選單，收完再拿出圖鑑
    public void ToggleFieldGuideProp()
    {
        if (fieldGuideProp == null || isFieldGuideAnimating || isMenuAnimating) return;
        bool show = !isFieldGuideOut;
        if (show && isMenuOut && menuProp != null)
            StartCoroutine(CloseThenOpen(MenuSequenceRoutine(false), FieldGuideSequenceRoutine(true)));
        else
            StartCoroutine(FieldGuideSequenceRoutine(show));
    }

    private IEnumerator FieldGuideSequenceRoutine(bool show)
    {
        isFieldGuideAnimating = true;

        if (show)
        {
            PlacePropInPlayerGaze(fieldGuideProp.transform, guideRotationOffset);
            fieldGuideProp.SetActive(true);
            yield return WaitForAnimatorState(fieldGuideAnimator, guideAppearState);
            yield return WaitForAnimatorState(fieldGuideAnimator, guideOpenState);
            isFieldGuideOut = true;
        }
        else
        {
            ForceReleasePropIfHeld(fieldGuideProp);
            yield return WaitForAnimatorState(fieldGuideAnimator, guideCloseState);
            yield return WaitForAnimatorState(fieldGuideAnimator, guideDisappearState);
            fieldGuideProp.SetActive(false);
            isFieldGuideOut = false;
        }

        isFieldGuideAnimating = false;
    }

    /// <summary>
    /// 將物件放置在玩家視線正前方浮空位置，並套用各自的獨立旋轉角度偏移
    /// </summary>
    private void PlacePropInPlayerGaze(Transform prop, Vector3 rotationOffset)
    {
        if (prop == null) return;

        if (prop.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
        {
            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (playerHeadCamera != null)
        {
            Vector3 lookDir = playerHeadCamera.forward.normalized;
            prop.position = playerHeadCamera.position + lookDir * propSummonDistance + Vector3.up * propVerticalOffset;

            Vector3 flatForward = Vector3.ProjectOnPlane(lookDir, Vector3.up).normalized;
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;

            prop.rotation = Quaternion.LookRotation(flatForward, Vector3.up) * Quaternion.Euler(rotationOffset);
        }
        else
        {
            prop.rotation = Quaternion.Euler(rotationOffset);
        }
    }

    private IEnumerator WaitForAnimatorState(Animator animator, string stateName)
    {
        if (animator == null || string.IsNullOrEmpty(stateName))
            yield break;

        int stateHash = Animator.StringToHash(stateName);
        if (!animator.HasState(0, stateHash))
        {
            Debug.LogWarning($"[HexInventoryController] {animator.gameObject.name} 的 Animator 中找不到狀態 '{stateName}'，已略過等待。");
            yield break;
        }

        animator.Play(stateHash, 0, 0f);
        animator.Update(0f);
        yield return null;

        while (animator != null && animator.gameObject.activeInHierarchy)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            if (info.shortNameHash == stateHash || info.IsName(stateName))
            {
                if (!animator.IsInTransition(0) && info.normalizedTime >= 1f)
                {
                    break;
                }
            }
            else if (!animator.IsInTransition(0))
            {
                break;
            }
            yield return null;
        }
    }

    private void ForceReleasePropIfHeld(GameObject propObj)
    {
        if (interactionManager == null || propObj == null) return;
        if (!propObj.TryGetComponent(out XRGrabInteractable grab)) return;

        XRBaseInteractor[] allInteractors = { leftDirectInteractor, leftRayInteractor, rightDirectInteractor, rightRayInteractor };
        foreach (var interactor in allInteractors)
        {
            if (interactor != null && interactor.hasSelection && interactor.firstInteractableSelected == (IXRSelectInteractable)grab)
            {
                interactionManager.SelectExit((IXRSelectInteractor)interactor, (IXRSelectInteractable)grab);
            }
        }
    }

    // --- 一般物品存取輔助方法 ---

    private VRInventoryItem FindHeldInventoryItem(out XRBaseInteractor holdingInteractor)
    {
        XRBaseInteractor[] candidates = activeHandIsLeft
            ? new[] { leftDirectInteractor, leftRayInteractor, rightDirectInteractor, rightRayInteractor }
            : new[] { rightDirectInteractor, rightRayInteractor, leftDirectInteractor, leftRayInteractor };

        foreach (var interactor in candidates)
        {
            if (interactor == null || !interactor.hasSelection) continue;

            var selected = interactor.firstInteractableSelected;
            if (selected != null && selected.transform.TryGetComponent(out VRInventoryItem item))
            {
                holdingInteractor = interactor;
                return item;
            }
        }

        holdingInteractor = null;
        return null;
    }

    private XRBaseInteractor GetPreferredReceiveInteractor(XRBaseInteractor freedInteractor)
    {
        if (freedInteractor != null) return freedInteractor;

        XRBaseInteractor primary = activeHandIsLeft ? leftDirectInteractor : rightDirectInteractor;
        if (primary != null && !primary.hasSelection) return primary;

        XRBaseInteractor secondary = activeHandIsLeft ? rightDirectInteractor : leftDirectInteractor;
        if (secondary != null && !secondary.hasSelection) return secondary;

        return activeHandIsLeft ? leftRayInteractor : rightRayInteractor;
    }

    private void ForceReleaseFromInteractor(XRBaseInteractor interactor, VRInventoryItem item)
    {
        if (interactionManager != null && interactor != null && item != null)
        {
            var grab = item.GetComponent<XRGrabInteractable>();
            if (grab != null && interactor.hasSelection)
            {
                interactionManager.SelectExit((IXRSelectInteractor)interactor, (IXRSelectInteractable)grab);
            }
        }
    }

    private GameObject SpawnAndEquipItem(GameObject prefab, GameObject sceneInstance, XRBaseInteractor targetInteractor, bool forceGrab = false)
    {
        // 依接收道具的那隻手取得射線起點與朝向，與選單/圖鑑距離完全獨立
        bool isTargetLeft = (targetInteractor == leftDirectInteractor || targetInteractor == leftRayInteractor);
        XRRayInteractor targetRay = isTargetLeft ? leftRayInteractor : rightRayInteractor;
        Transform aimOrigin = (targetRay != null && targetRay.rayOriginTransform != null)
            ? targetRay.rayOriginTransform
            : (targetInteractor != null ? targetInteractor.transform : transform);

        Vector3 perItemPosOffset = Vector3.zero;
        Vector3 perItemRotOffset = Vector3.zero;

        GameObject templateObj = prefab != null ? prefab : sceneInstance;
        if (templateObj != null && templateObj.TryGetComponent(out VRInventoryItem itemData))
        {
            perItemPosOffset = itemData.SpawnPositionOffset;
            perItemRotOffset = itemData.SpawnRotationOffset;
        }

        Vector3 localOffset = itemSpawnOffset + perItemPosOffset;
        Vector3 spawnPos = aimOrigin.position
            + aimOrigin.forward * itemSpawnDistance
            + aimOrigin.rotation * localOffset;
        Quaternion spawnRot = aimOrigin.rotation * Quaternion.Euler(perItemRotOffset);

        GameObject spawned = null;
        if (prefab != null)
        {
            spawned = Instantiate(prefab, spawnPos, spawnRot);
        }
        else if (sceneInstance != null)
        {
            spawned = sceneInstance;
            if (spawned.TryGetComponent(out Rigidbody rb) && !rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            spawned.transform.position = spawnPos;
            spawned.transform.rotation = spawnRot;
            spawned.SetActive(true);
        }

        if ((autoGrabOnTakeOut || forceGrab) && spawned != null && interactionManager != null && targetInteractor != null)
        {
            if (spawned.TryGetComponent(out XRGrabInteractable grab))
            {
                interactionManager.SelectEnter((IXRSelectInteractor)targetInteractor, (IXRSelectInteractable)grab);
            }
        }
        return spawned;
    }

    /// <summary>格子已經有東西時的提示（WeaponPickup 拖放時也會用）</summary>
    public static void ShowSlotOccupiedMessage()
    {
        WeaponInventory.ShowMessage(Loc.Get("inventory_slot_full", "物品欄已滿，請選擇其他物品欄"));
    }

    private void SuppressAndClose()
    {
        if (activeHandIsLeft) leftSuppressUntilRelease = true;
        else rightSuppressUntilRelease = true;
        CloseInventory();
    }

    private void SendHaptic(bool isLeftHand, float amplitude, float duration)
    {
        XRRayInteractor interactor = isLeftHand ? leftRayInteractor : rightRayInteractor;
        if (interactor != null)
        {
            interactor.SendHapticImpulse(amplitude, duration);
        }
    }
}

// ════════════════════════════════════════════════════════
// 丟棄的物品：落地後過幾秒消失（掉進海裡直接消失）— 程式自動加，不用掛
// ════════════════════════════════════════════════════════
public class InventoryDroppedItem : MonoBehaviour
{
    float vanishSeconds = 1f;
    float maxLifetime = 6f;
    bool landed;
    bool running;

    public void Begin(float vanish, float maxLife)
    {
        vanishSeconds = vanish;
        maxLifetime = maxLife;
        if (running) return;
        running = true;
        StartCoroutine(Run());
    }

    void OnCollisionEnter(Collision c)
    {
        if (!c.collider.isTrigger) landed = true;
    }

    IEnumerator Run()
    {
        float t = 0f;
        while (!landed && t < maxLifetime)
        {
            if (transform.position.y < SeaArea.WaterSurfaceY - 0.3f) break;   // 掉進海裡
            t += Time.deltaTime;
            yield return null;
        }
        if (landed) yield return new WaitForSeconds(vanishSeconds);
        Destroy(gameObject);
    }
}

// ════════════════════════════════════════════════════════
// 非武器的一般物品從物品欄抓出來時用（武器由 WeaponPickup 處理）— 程式自動加，不用掛
// ════════════════════════════════════════════════════════
public class InventoryReleaseWatcher : MonoBehaviour
{
    HexInventorySlotUI origin;
    XRGrabInteractable grab;
    VRInventoryItem item;
    public HexInventorySlotUI Origin => origin;

    float gripUpTime;

    public void Init(HexInventorySlotUI originSlot)
    {
        origin = originSlot;
        grab = GetComponent<XRGrabInteractable>();
        item = GetComponent<VRInventoryItem>();
        HexInventoryController.TrackTakenOut(grab);
        if (grab)
        {
            grab.selectExited.RemoveListener(OnReleased);   // 同一個物品可能被抓出來很多次
            grab.selectExited.AddListener(OnReleased);
        }
    }

    void OnDestroy()
    {
        if (grab) grab.selectExited.RemoveListener(OnReleased);
    }

    void Update() => HexInventoryController.ReleaseIfGripUp(grab, ref gripUpTime);   // 卡在手上的保險

    void OnReleased(SelectExitEventArgs args)
    {
        if (!gameObject.activeInHierarchy) return;   // 已經用扳機放進格子
        StartCoroutine(AfterRelease());
    }

    IEnumerator AfterRelease()
    {
        yield return null;
        if (grab && grab.isSelected) yield break;   // 又被抓起來
        if (!gameObject.activeSelf || HexInventoryController.PlaceReleasedItem(item, origin)) yield break;
        HexInventoryController.DropAndVanish(gameObject);
    }
}
