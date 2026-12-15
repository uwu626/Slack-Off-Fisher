using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

public class RTWorldRawImageRaycaster : MonoBehaviour
{
    [Header("來源 UI 設定")]
    [Tooltip("放有完整 UI 互動元件的來源 Canvas（例如 Menu_Canva）")]
    public Canvas sourceCanvas;

    [Tooltip("用來做 UI Raycast 的 GraphicRaycaster（通常掛在 Source Canvas 上）")]
    public GraphicRaycaster sourceGraphicRaycaster;

    [Header("VR 手把射線設定")]
    [Tooltip("留空會自動抓取場景中所有 XRRayInteractor（左右手皆可）")]
    public List<XRRayInteractor> rayInteractors = new List<XRRayInteractor>();

    [Header("桌面滑鼠備援設定（無 VR 射線時生效）")]
    [Tooltip("發射點擊射線的攝影機，留空則自動抓掛載此腳本的 Camera 或 Camera.main")]
    public Camera raycastCamera;

    [Tooltip("可點擊的 RawImage / 紙張 Collider 所在 Layer")]
    public LayerMask targetLayerMask = ~0;

    [Tooltip("最大射線距離")]
    public float maxRayDistance = 100f;

    [Header("除錯資訊")]
    public bool debugLog = false;

    private class PointerState
    {
        public int pointerId = -1;
        public bool wasPressed;
        public PointerEventData currentPointerData;
        public GameObject currentPressedObject;
        public GameObject currentDragObject;
        public GameObject currentHoverObject;
    }

    private readonly Dictionary<XRRayInteractor, PointerState> _xrStates = new Dictionary<XRRayInteractor, PointerState>();
    private readonly PointerState _mouseState = new PointerState { pointerId = -1 };
    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>();
    private float _nextInteractorScanTime;

    private void Awake()
    {
        if (raycastCamera == null)
        {
            raycastCamera = GetComponent<Camera>();
            if (raycastCamera == null)
            {
                raycastCamera = Camera.main;
            }
        }

        if (sourceCanvas != null && sourceGraphicRaycaster == null)
        {
            sourceGraphicRaycaster = sourceCanvas.GetComponent<GraphicRaycaster>();
        }

        RefreshRayInteractors();
    }

    private void RefreshRayInteractors()
    {
        rayInteractors.RemoveAll(item => item == null);
        if (rayInteractors.Count == 0)
        {
            var found = FindObjectsByType<XRRayInteractor>(FindObjectsSortMode.None);
            rayInteractors.AddRange(found);
        }
    }

    private void Update()
    {
        if (sourceCanvas == null || sourceGraphicRaycaster == null || EventSystem.current == null)
        {
            return;
        }

        if (rayInteractors.Count == 0 && Time.unscaledTime >= _nextInteractorScanTime)
        {
            RefreshRayInteractors();
            _nextInteractorScanTime = Time.unscaledTime + 1f;
        }

        bool hasActiveXRInteractor = false;

        for (int i = 0; i < rayInteractors.Count; i++)
        {
            XRRayInteractor interactor = rayInteractors[i];
            if (interactor == null || !interactor.isActiveAndEnabled) continue;

            hasActiveXRInteractor = true;
            ProcessXRInteractor(interactor);
        }

        if (!hasActiveXRInteractor && raycastCamera != null)
        {
            ProcessMouseFallback();
        }
    }

    private void ProcessXRInteractor(XRRayInteractor interactor)
    {
        if (!_xrStates.TryGetValue(interactor, out PointerState state))
        {
            state = new PointerState();
            _xrStates[interactor] = state;
        }

        bool uiModelPressed = false;
        int pointerId = interactor.GetInstanceID();

        if (interactor.TryGetUIModel(out TrackedDeviceModel uiModel))
        {
            uiModelPressed = uiModel.select;
            pointerId = uiModel.pointerId;
        }

        // 同時相容 XR Device Simulator 的滑鼠左鍵（Activate）與 VR 手把 UI 按壓鍵
        bool controllerPressed = interactor.xrController != null &&
            (interactor.xrController.uiPressInteractionState.active ||
             interactor.xrController.activateInteractionState.active);

        bool isPressed = uiModelPressed || controllerPressed;
        state.pointerId = pointerId;

        bool hasHit = false;
        Vector2 sourceScreenPoint = Vector2.zero;

        // 1. 優先檢查 XRI UI 射線命中（當 Paper_canvas 上的 RawImage 攔截射線使其變藍時走此路徑）
        if (interactor.TryGetCurrentUIRaycastResult(out RaycastResult uiHit) && uiHit.gameObject != null)
        {
            if (((1 << uiHit.gameObject.layer) & targetLayerMask.value) != 0)
            {
                RawImage rawImg = uiHit.gameObject.GetComponent<RawImage>()
                               ?? uiHit.gameObject.GetComponentInParent<RawImage>();

                if (rawImg != null && rawImg.isActiveAndEnabled)
                {
                    // 若該區塊掛有 Collider 且在彎曲時被停用，則同步阻擋互動
                    Collider col = rawImg.GetComponent<Collider>();
                    if (col == null || col.enabled)
                    {
                        hasHit = TryConvertWorldPointToSourceScreenPoint(uiHit.worldPosition, rawImg, out sourceScreenPoint);
                    }
                }
            }
        }

        // 2. 若未命中 UI 層，退回檢查 3D 物理碰撞體（Paper_canvas 上的 BoxCollider）
        if (!hasHit && interactor.TryGetCurrent3DRaycastHit(out RaycastHit hit))
        {
            if (((1 << hit.collider.gameObject.layer) & targetLayerMask.value) != 0)
            {
                RawImage rawImg = hit.collider.GetComponentInChildren<RawImage>()
                               ?? hit.collider.GetComponent<RawImage>()
                               ?? hit.collider.GetComponentInParent<RawImage>();

                if (rawImg != null && rawImg.isActiveAndEnabled)
                {
                    hasHit = TryConvertWorldPointToSourceScreenPoint(hit.point, rawImg, out sourceScreenPoint);
                }
            }
        }

        if (debugLog && hasHit && isPressed && !state.wasPressed)
        {
            Debug.Log($"[RTWorldRawImageRaycaster] XR Click Screen=({sourceScreenPoint.x:F1}, {sourceScreenPoint.y:F1})");
        }

        DispatchPointerState(state, sourceScreenPoint, hasHit, isPressed);
    }

    private void ProcessMouseFallback()
    {
        Vector2 screenPos = Input.mousePosition;
        bool isPressed = Input.GetMouseButton(0);
        bool hasHit = false;
        Vector2 sourceScreenPoint = Vector2.zero;

        Ray ray = raycastCamera.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, maxRayDistance, targetLayerMask))
        {
            RawImage rawImg = hit.collider.GetComponentInChildren<RawImage>()
                           ?? hit.collider.GetComponent<RawImage>()
                           ?? hit.collider.GetComponentInParent<RawImage>();

            if (rawImg != null && rawImg.isActiveAndEnabled)
            {
                hasHit = TryConvertWorldPointToSourceScreenPoint(hit.point, rawImg, out sourceScreenPoint);
            }
        }

        DispatchPointerState(_mouseState, sourceScreenPoint, hasHit, isPressed);
    }

    private void DispatchPointerState(PointerState state, Vector2 sourceScreenPoint, bool hasHit, bool isPressed)
    {
        bool pressedDown = isPressed && !state.wasPressed;
        bool pressedUp = !isPressed && state.wasPressed;
        state.wasPressed = isPressed;

        Vector2 targetPos = hasHit ? sourceScreenPoint : Vector2.zero;

        if (pressedDown)
        {
            HandlePointerDown(state, targetPos, hasHit);
        }
        else if (isPressed)
        {
            HandlePointerDrag(state, targetPos);
        }
        else if (pressedUp)
        {
            HandlePointerUp(state, targetPos, hasHit);
        }
        else
        {
            HandleHover(state, targetPos, hasHit);
        }
    }

    private bool TryConvertWorldPointToSourceScreenPoint(Vector3 worldHitPoint, RawImage hitRawImage, out Vector2 sourceScreenPoint)
    {
        sourceScreenPoint = Vector2.zero;
        if (hitRawImage == null || !hitRawImage.isActiveAndEnabled) return false;

        RectTransform rawRect = hitRawImage.rectTransform;
        if (rawRect == null) return false;

        float rectWidth = rawRect.rect.width;
        float rectHeight = rawRect.rect.height;
        if (rectWidth <= Mathf.Epsilon || rectHeight <= Mathf.Epsilon) return false;

        Vector3 localPoint3D = rawRect.InverseTransformPoint(worldHitPoint);
        float uLocal = (localPoint3D.x + rectWidth * rawRect.pivot.x) / rectWidth;
        float vLocal = (localPoint3D.y + rectHeight * rawRect.pivot.y) / rectHeight;

        if (uLocal < 0f || uLocal > 1f || vLocal < 0f || vLocal > 1f)
        {
            return false;
        }

        Rect uvRect = hitRawImage.uvRect;
        float fullU = uvRect.x + uLocal * uvRect.width;
        float fullV = uvRect.y + vLocal * uvRect.height;

        RectTransform sourceRect = sourceCanvas.GetComponent<RectTransform>();
        if (sourceRect == null) return false;

        float canvasX = fullU * sourceRect.rect.width - sourceRect.rect.width * sourceRect.pivot.x;
        float canvasY = fullV * sourceRect.rect.height - sourceRect.rect.height * sourceRect.pivot.y;
        Vector3 sourceLocalPoint = new Vector3(canvasX, canvasY, 0f);

        Vector3 sourceWorldPoint = sourceRect.TransformPoint(sourceLocalPoint);
        Camera uiCam = sourceCanvas.worldCamera != null ? sourceCanvas.worldCamera : raycastCamera;
        sourceScreenPoint = RectTransformUtility.WorldToScreenPoint(uiCam, sourceWorldPoint);

        return true;
    }

    private PointerEventData CreatePointerEvent(int pointerId, Vector2 sourceScreenPoint)
    {
        return new PointerEventData(EventSystem.current)
        {
            position = sourceScreenPoint,
            pressPosition = sourceScreenPoint,
            pointerId = pointerId,
            button = PointerEventData.InputButton.Left
        };
    }

    private GameObject RaycastSourceUI(Vector2 sourceScreenPoint, out RaycastResult topResult)
    {
        topResult = default;
        PointerEventData data = new PointerEventData(EventSystem.current)
        {
            position = sourceScreenPoint
        };

        _raycastResults.Clear();
        sourceGraphicRaycaster.Raycast(data, _raycastResults);

        if (_raycastResults.Count > 0)
        {
            topResult = _raycastResults[0];
            return topResult.gameObject;
        }

        return null;
    }

    private void HandlePointerDown(PointerState state, Vector2 sourceScreenPoint, bool hasHit)
    {
        state.currentPointerData = CreatePointerEvent(state.pointerId, sourceScreenPoint);

        if (!hasHit)
        {
            state.currentPressedObject = null;
            state.currentDragObject = null;
            return;
        }

        GameObject hitUI = RaycastSourceUI(sourceScreenPoint, out RaycastResult result);
        state.currentPointerData.pointerCurrentRaycast = result;
        state.currentPointerData.pointerPressRaycast = result;

        if (hitUI != null)
        {
            GameObject pressTarget = ExecuteEvents.GetEventHandler<IPointerDownHandler>(hitUI);
            if (pressTarget != null)
            {
                state.currentPressedObject = pressTarget;
                state.currentPointerData.pointerPress = pressTarget;
                ExecuteEvents.Execute(pressTarget, state.currentPointerData, ExecuteEvents.pointerDownHandler);
            }
            else
            {
                state.currentPressedObject = hitUI;
            }

            GameObject dragTarget = ExecuteEvents.GetEventHandler<IDragHandler>(hitUI);
            if (dragTarget != null)
            {
                state.currentDragObject = dragTarget;
                state.currentPointerData.pointerDrag = dragTarget;
                ExecuteEvents.Execute(dragTarget, state.currentPointerData, ExecuteEvents.beginDragHandler);
            }
        }
    }

    private void HandlePointerDrag(PointerState state, Vector2 sourceScreenPoint)
    {
        if (state.currentPointerData == null) return;

        Vector2 prevPos = state.currentPointerData.position;
        state.currentPointerData.position = sourceScreenPoint;
        state.currentPointerData.delta = sourceScreenPoint - prevPos;

        if (state.currentDragObject != null)
        {
            state.currentPointerData.dragging = true;
            ExecuteEvents.Execute(state.currentDragObject, state.currentPointerData, ExecuteEvents.dragHandler);
        }
    }

    private void HandlePointerUp(PointerState state, Vector2 sourceScreenPoint, bool hasHit)
    {
        if (state.currentPointerData == null) return;

        state.currentPointerData.position = sourceScreenPoint;

        if (hasHit)
        {
            GameObject hitUI = RaycastSourceUI(sourceScreenPoint, out RaycastResult result);
            state.currentPointerData.pointerCurrentRaycast = result;

            if (state.currentPressedObject != null)
            {
                ExecuteEvents.Execute(state.currentPressedObject, state.currentPointerData, ExecuteEvents.pointerUpHandler);

                GameObject clickTarget = hitUI != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hitUI) : null;
                GameObject pressClickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(state.currentPressedObject);

                if (clickTarget != null && clickTarget == pressClickTarget)
                {
                    ExecuteEvents.Execute(clickTarget, state.currentPointerData, ExecuteEvents.pointerClickHandler);
                }
            }
        }
        else if (state.currentPressedObject != null)
        {
            ExecuteEvents.Execute(state.currentPressedObject, state.currentPointerData, ExecuteEvents.pointerUpHandler);
        }

        if (state.currentDragObject != null)
        {
            state.currentPointerData.dragging = false;
            ExecuteEvents.Execute(state.currentDragObject, state.currentPointerData, ExecuteEvents.endDragHandler);
        }

        state.currentPressedObject = null;
        state.currentDragObject = null;
        state.currentPointerData = null;
    }

    private void HandleHover(PointerState state, Vector2 sourceScreenPoint, bool hasHit)
    {
        GameObject newHover = null;
        PointerEventData hoverData = CreatePointerEvent(state.pointerId, sourceScreenPoint);

        if (hasHit)
        {
            GameObject hitUI = RaycastSourceUI(sourceScreenPoint, out RaycastResult result);
            hoverData.pointerCurrentRaycast = result;
            if (hitUI != null)
            {
                newHover = ExecuteEvents.GetEventHandler<IPointerEnterHandler>(hitUI) ?? hitUI;
            }
        }

        if (newHover != state.currentHoverObject)
        {
            if (state.currentHoverObject != null)
            {
                ExecuteEvents.Execute(state.currentHoverObject, hoverData, ExecuteEvents.pointerExitHandler);
            }
            if (newHover != null)
            {
                ExecuteEvents.Execute(newHover, hoverData, ExecuteEvents.pointerEnterHandler);
            }
            state.currentHoverObject = newHover;
        }
    }
}