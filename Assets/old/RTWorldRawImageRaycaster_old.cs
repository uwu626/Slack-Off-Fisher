using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class RTWorldRawImageRaycaster_old : MonoBehaviour
{
    public enum InputSourceMode
    {
        VRFingerPoke,   // VR 食指直接觸碰
        DesktopMouse    // 電腦滑鼠測試用
    }

    [Header("互動模式")]
    public InputSourceMode inputMode = InputSourceMode.VRFingerPoke;

    [Header("VR 食指觸碰設定")]
    [Tooltip("拖入 VR 手部骨架的食指指尖節點（Index Tip）")]
    public Transform fingerTip;

    [Tooltip("射線起點往指尖後方退縮的距離（公尺），防止手指穿過紙面導致拖曳中斷")]
    public float rayBackOffset = 0.04f;

    [Tooltip("指尖距離紙面小於此數值（公尺）視為觸碰按下")]
    public float pressThreshold = 0.005f;

    [Tooltip("指尖距離紙面小於此數值（公尺）顯示懸停 Hover 效果")]
    public float hoverDistance = 0.03f;

    [Header("來源 UI 設定")]
    [Tooltip("放有完整 UI 互動元件的來源 Canvas")]
    public Canvas sourceCanvas;

    [Tooltip("用來做 UI Raycast 的 GraphicRaycaster（通常掛在 Source Canvas 上）")]
    public GraphicRaycaster sourceGraphicRaycaster;

    [Header("射線設定")]
    [Tooltip("電腦滑鼠模式下的發射攝影機，留空則自動抓 Camera.main")]
    public Camera raycastCamera;

    [Tooltip("可點擊的 RawImage / 紙張 Collider 所在 Layer")]
    public LayerMask targetLayerMask = ~0;

    [Tooltip("電腦滑鼠模式的最大射線距離")]
    public float maxRayDistance = 100f;

    [Header("除錯資訊")]
    [Tooltip("開啟後會在 Console 印出命中的 RawImage、局部 UV 與來源 UI 元件")]
    public bool debugLog = false;

    private PointerEventData _currentPointerData;
    private GameObject _currentPressedObject;
    private GameObject _currentDragObject;
    private GameObject _currentHoverObject;
    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>();

    private bool _wasPressed;
    private bool _isDownThisFrame;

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
    }

    private void Update()
    {
        if (sourceCanvas == null || sourceGraphicRaycaster == null || EventSystem.current == null)
        {
            return;
        }

        Ray ray;
        float currentMaxDistance;
        bool isPressed = false;

        if (inputMode == InputSourceMode.VRFingerPoke)
        {
            if (fingerTip == null) return;

            // 從指尖後方往指尖前方發射短距離射線
            Vector3 rayOrigin = fingerTip.position - fingerTip.forward * rayBackOffset;
            ray = new Ray(rayOrigin, fingerTip.forward);
            currentMaxDistance = rayBackOffset + hoverDistance;
        }
        else
        {
            if (raycastCamera == null) return;
            ray = raycastCamera.ScreenPointToRay(Input.mousePosition);
            currentMaxDistance = maxRayDistance;
            isPressed = Input.GetMouseButton(0);
        }

        bool hasHit = TryGetSourceCanvasScreenPoint(
            ray,
            currentMaxDistance,
            out Vector2 sourceCanvasScreenPoint,
            out float hitDistance
        );

        if (inputMode == InputSourceMode.VRFingerPoke)
        {
            // 計算指尖到紙面的實際距離（負值代表手指已稍微壓入紙面內）
            float tipToSurfaceDist = hitDistance - rayBackOffset;
            isPressed = hasHit && (tipToSurfaceDist <= pressThreshold);
        }

        _isDownThisFrame = isPressed && !_wasPressed;
        bool isHold = isPressed && _wasPressed;
        bool isUp = !isPressed && _wasPressed;
        _wasPressed = isPressed;

        Vector2 validPoint = hasHit ? sourceCanvasScreenPoint : Vector2.zero;

        if (_isDownThisFrame)
        {
            HandlePointerDown(validPoint, hasHit);
        }
        else if (isHold)
        {
            HandlePointerDrag(validPoint, hasHit);
        }
        else if (isUp)
        {
            HandlePointerUp(validPoint, hasHit);
        }
        else
        {
            HandleHover(validPoint, hasHit);
        }
    }

    private bool TryGetSourceCanvasScreenPoint(Ray ray, float distanceLimit, out Vector2 sourceScreenPoint, out float hitDistance)
    {
        sourceScreenPoint = Vector2.zero;
        hitDistance = float.MaxValue;

        if (!Physics.Raycast(ray, out RaycastHit hit, distanceLimit, targetLayerMask))
        {
            return false;
        }

        hitDistance = hit.distance;

        RawImage hitRawImage = hit.collider.GetComponentInChildren<RawImage>()
                               ?? hit.collider.GetComponent<RawImage>()
                               ?? hit.collider.GetComponentInParent<RawImage>();

        if (hitRawImage == null) return false;

        RectTransform rawRect = hitRawImage.rectTransform;
        if (rawRect == null) return false;

        float rectWidth = rawRect.rect.width;
        float rectHeight = rawRect.rect.height;
        if (rectWidth <= Mathf.Epsilon || rectHeight <= Mathf.Epsilon) return false;

        Vector3 localPoint3D = rawRect.InverseTransformPoint(hit.point);

        float uLocal = Mathf.Clamp01((localPoint3D.x + rectWidth * rawRect.pivot.x) / rectWidth);
        float vLocal = Mathf.Clamp01((localPoint3D.y + rectHeight * rawRect.pivot.y) / rectHeight);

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

        if (debugLog && _isDownThisFrame)
        {
            Debug.Log(
                $"[RTWorldRawImageRaycaster] Hit={hitRawImage.name}, " +
                $"LocalUV=({uLocal:F3}, {vLocal:F3}), FullUV=({fullU:F3}, {fullV:F3}), " +
                $"SourceScreen=({sourceScreenPoint.x:F1}, {sourceScreenPoint.y:F1})"
            );
        }

        return true;
    }

    private PointerEventData CreatePointerEvent(Vector2 sourceScreenPoint)
    {
        return new PointerEventData(EventSystem.current)
        {
            position = sourceScreenPoint,
            pressPosition = sourceScreenPoint,
            pointerId = -1,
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
            if (debugLog && _isDownThisFrame)
            {
                Debug.Log($"[RTWorldRawImageRaycaster] Source UI Hit={topResult.gameObject.name}");
            }
            return topResult.gameObject;
        }

        return null;
    }

    private void HandlePointerDown(Vector2 sourceScreenPoint, bool hasHit)
    {
        _currentPointerData = CreatePointerEvent(sourceScreenPoint);

        if (!hasHit)
        {
            _currentPressedObject = null;
            _currentDragObject = null;
            return;
        }

        GameObject hitUI = RaycastSourceUI(sourceScreenPoint, out RaycastResult result);
        _currentPointerData.pointerCurrentRaycast = result;
        _currentPointerData.pointerPressRaycast = result;

        if (hitUI != null)
        {
            GameObject pressTarget = ExecuteEvents.GetEventHandler<IPointerDownHandler>(hitUI);
            if (pressTarget != null)
            {
                _currentPressedObject = pressTarget;
                _currentPointerData.pointerPress = pressTarget;
                ExecuteEvents.Execute(pressTarget, _currentPointerData, ExecuteEvents.pointerDownHandler);
            }
            else
            {
                _currentPressedObject = hitUI;
            }

            GameObject dragTarget = ExecuteEvents.GetEventHandler<IDragHandler>(hitUI);
            if (dragTarget != null)
            {
                _currentDragObject = dragTarget;
                _currentPointerData.pointerDrag = dragTarget;
                ExecuteEvents.Execute(dragTarget, _currentPointerData, ExecuteEvents.beginDragHandler);
            }
        }
    }

    private void HandlePointerDrag(Vector2 sourceScreenPoint, bool hasHit)
    {
        if (_currentPointerData == null) return;

        Vector2 prevPos = _currentPointerData.position;
        _currentPointerData.position = sourceScreenPoint;
        _currentPointerData.delta = sourceScreenPoint - prevPos;

        if (_currentDragObject != null)
        {
            _currentPointerData.dragging = true;
            ExecuteEvents.Execute(_currentDragObject, _currentPointerData, ExecuteEvents.dragHandler);
        }
    }

    private void HandlePointerUp(Vector2 sourceScreenPoint, bool hasHit)
    {
        if (_currentPointerData == null) return;

        _currentPointerData.position = sourceScreenPoint;

        if (hasHit)
        {
            GameObject hitUI = RaycastSourceUI(sourceScreenPoint, out RaycastResult result);
            _currentPointerData.pointerCurrentRaycast = result;

            if (_currentPressedObject != null)
            {
                ExecuteEvents.Execute(_currentPressedObject, _currentPointerData, ExecuteEvents.pointerUpHandler);

                GameObject clickTarget = hitUI != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hitUI) : null;
                GameObject pressClickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(_currentPressedObject);

                if (clickTarget != null && clickTarget == pressClickTarget)
                {
                    ExecuteEvents.Execute(clickTarget, _currentPointerData, ExecuteEvents.pointerClickHandler);
                }
            }
        }
        else if (_currentPressedObject != null)
        {
            ExecuteEvents.Execute(_currentPressedObject, _currentPointerData, ExecuteEvents.pointerUpHandler);
        }

        if (_currentDragObject != null)
        {
            _currentPointerData.dragging = false;
            ExecuteEvents.Execute(_currentDragObject, _currentPointerData, ExecuteEvents.endDragHandler);
        }

        _currentPressedObject = null;
        _currentDragObject = null;
        _currentPointerData = null;
    }

    private void HandleHover(Vector2 sourceScreenPoint, bool hasHit)
    {
        GameObject newHover = null;
        PointerEventData hoverData = new PointerEventData(EventSystem.current)
        {
            position = sourceScreenPoint
        };

        if (hasHit)
        {
            GameObject hitUI = RaycastSourceUI(sourceScreenPoint, out RaycastResult result);
            hoverData.pointerCurrentRaycast = result;
            if (hitUI != null)
            {
                newHover = ExecuteEvents.GetEventHandler<IPointerEnterHandler>(hitUI) ?? hitUI;
            }
        }

        if (newHover != _currentHoverObject)
        {
            if (_currentHoverObject != null)
            {
                ExecuteEvents.Execute(_currentHoverObject, hoverData, ExecuteEvents.pointerExitHandler);
            }
            if (newHover != null)
            {
                ExecuteEvents.Execute(newHover, hoverData, ExecuteEvents.pointerEnterHandler);
            }
            _currentHoverObject = newHover;
        }
    }

    // 在 Scene 視窗繪製紅色除錯射線，方便確認指尖朝向
    private void OnDrawGizmosSelected()
    {
        if (inputMode == InputSourceMode.VRFingerPoke && fingerTip != null)
        {
            Vector3 origin = fingerTip.position - fingerTip.forward * rayBackOffset;
            Gizmos.color = Color.red;
            Gizmos.DrawLine(origin, origin + fingerTip.forward * (rayBackOffset + hoverDistance));
        }
    }
}