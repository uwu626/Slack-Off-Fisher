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
    static void ResetStatics() { s_OpenCount = 0; OnStoredItemSelected = null; }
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
    private void OnDisable() { SetOpen(false); }
    private bool activeHandIsLeft = false;

    private float leftHoldTimer = 0f;
    private float rightHoldTimer = 0f;
    private bool leftSuppressUntilRelease = false;
    private bool rightSuppressUntilRelease = false;
    private bool wasTriggerPressed = false;
    private int currentHoveredIndex = -1;

    private bool isMenuOut = false;
    private bool isMenuAnimating = false;
    private bool isFieldGuideOut = false;
    private bool isFieldGuideAnimating = false;

    private void Awake()
    {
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
        }
    }

    private bool IsActionPressed(InputActionProperty actionProp)
    {
        InputAction action = actionProp.action;
        if (action == null) return false;

        if (action.type == InputActionType.Button)
            return action.IsPressed();

        return action.ReadValue<float>() >= pressThreshold;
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
        currentHoveredIndex = -1;

        Transform origin = rayInteractor.rayOriginTransform != null ? rayInteractor.rayOriginTransform : rayInteractor.transform;
        transform.position = origin.position + origin.forward * spawnDistanceAlongRay;
        transform.rotation = Quaternion.LookRotation(origin.forward, Vector3.up);

        for (int i = 0; i < slots.Count; i++)
        {
            slots[i]?.ResetImmediate();
        }

        canvasGroup.alpha = 1f;
        canvasGroup.blocksRaycasts = false;
        SendHaptic(isLeftHand, hoverHapticAmp, hoverHapticDur);
    }

    public void CloseInventory()
    {
        SetOpen(false);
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

            // 手上拿著東西點到「已經有東西」的格子：不能取代原本的物品
            if (heldItem != null)
            {
                ShowSlotOccupiedMessage();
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

    public void ToggleMenuProp()
    {
        if (menuProp == null || isMenuAnimating) return;
        StartCoroutine(MenuSequenceRoutine(!isMenuOut));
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

    public void ToggleFieldGuideProp()
    {
        if (fieldGuideProp == null || isFieldGuideAnimating) return;
        StartCoroutine(FieldGuideSequenceRoutine(!isFieldGuideOut));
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

    private void SpawnAndEquipItem(GameObject prefab, GameObject sceneInstance, XRBaseInteractor targetInteractor)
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

        if (autoGrabOnTakeOut && spawned != null && interactionManager != null && targetInteractor != null)
        {
            if (spawned.TryGetComponent(out XRGrabInteractable grab))
            {
                interactionManager.SelectEnter((IXRSelectInteractor)targetInteractor, (IXRSelectInteractable)grab);
            }
        }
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