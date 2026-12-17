using UnityEngine;
using UnityEngine.UI;

public enum InventorySlotType
{
    ItemSlot,           // 一般物品格（上方與左右共 4 格）
    MenuShortcut,       // 選單快捷格（左下，僅限選單）
    FieldGuideShortcut  // 圖鑑快捷格（右下，僅限圖鑑）
}

public class HexInventorySlotUI : MonoBehaviour
{
    [Header("格子類型設定")]
    [SerializeField] private InventorySlotType slotType = InventorySlotType.ItemSlot;

    [Header("UI 元件參考")]
    [SerializeField] private Image trapezoidImage;
    [SerializeField] private Image iconImage;
    [Tooltip("選單或圖鑑快捷格的永久固定圖示（若留空則沿用 Icon 物件原本的 Sprite）")]
    [SerializeField] private Sprite permanentShortcutIcon;

    [Header("懸停視覺回饋")]
    [SerializeField] private Color normalColor = new Color(1f, 1f, 1f, 0.78f);
    [SerializeField] private Color hoverColor = new Color(1f, 0.96f, 0.85f, 1f);
    [SerializeField] private float hoverScale = 1.06f;
    [SerializeField] private float animSpeed = 16f;

    // 一般物品格的暫存資料
    private string storedItemId;
    private string storedItemName;
    private Sprite storedIcon;
    private GameObject storedPrefab;
    private GameObject storedSceneInstance;

    // 幾何與動畫基準（直接沿用場景中已調整好的位置與縮放）
    private RectTransform rectTransform;
    private Vector2 radialDir;
    private Vector2 baseAnchoredPos;
    private Vector3 baseLocalScale = Vector3.one;
    private float popOutDistance = 16f;
    private bool isHovered;

    public InventorySlotType SlotType => slotType;
    public bool IsShortcutSlot => slotType == InventorySlotType.MenuShortcut || slotType == InventorySlotType.FieldGuideShortcut;
    public bool HasItem => slotType == InventorySlotType.ItemSlot &&
                           (!string.IsNullOrEmpty(storedItemId) || storedPrefab != null || storedSceneInstance != null);
    public GameObject StoredPrefab => storedPrefab;
    public GameObject StoredSceneInstance => storedSceneInstance;
    public string StoredItemId => storedItemId;
    public string StoredItemName => storedItemName;
    public Sprite StoredIcon => storedIcon;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        if (trapezoidImage == null) trapezoidImage = GetComponent<Image>();

        // 保留編輯器中調整好的位置與縮放，並依目前位置自動計算向外彈出方向
        baseAnchoredPos = rectTransform.anchoredPosition;
        baseLocalScale = rectTransform.localScale;
        radialDir = baseAnchoredPos.sqrMagnitude > 0.001f ? baseAnchoredPos.normalized : Vector2.up;

        if (IsShortcutSlot && iconImage != null && permanentShortcutIcon == null)
        {
            permanentShortcutIcon = iconImage.sprite;
        }

        RefreshIconDisplay();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        RefreshIconDisplay();
    }
#endif

    public void SetPopOutDistance(float distance)
    {
        popOutDistance = distance;
    }

    public void SetupGeometry(float sectorCenterAngleDeg, float trapezoidZRotationDeg, float baseRadius, Vector2 extraOffset, float popDistance)
    {
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();

        float rad = sectorCenterAngleDeg * Mathf.Deg2Rad;
        radialDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        baseAnchoredPos = radialDir * baseRadius + extraOffset;
        popOutDistance = popDistance;

        rectTransform.anchoredPosition = baseAnchoredPos;
        rectTransform.localEulerAngles = new Vector3(0f, 0f, trapezoidZRotationDeg);

        if (iconImage != null)
        {
            iconImage.rectTransform.localEulerAngles = new Vector3(0f, 0f, -trapezoidZRotationDeg);
        }
    }

    public void SetHovered(bool hovered)
    {
        isHovered = hovered;
    }

    public void ResetImmediate()
    {
        isHovered = false;
        if (rectTransform != null)
        {
            rectTransform.anchoredPosition = baseAnchoredPos;
            rectTransform.localScale = baseLocalScale;
        }
        if (trapezoidImage != null)
        {
            trapezoidImage.color = normalColor;
        }
        RefreshIconDisplay();
    }

    private void Update()
    {
        if (rectTransform == null) return;

        Vector2 targetPos = baseAnchoredPos + (isHovered ? radialDir * popOutDistance : Vector2.zero);
        Vector3 targetScale = isHovered ? baseLocalScale * hoverScale : baseLocalScale;
        Color targetCol = isHovered ? hoverColor : normalColor;

        float dt = Time.unscaledDeltaTime * animSpeed;
        rectTransform.anchoredPosition = Vector2.Lerp(rectTransform.anchoredPosition, targetPos, dt);
        rectTransform.localScale = Vector3.Lerp(rectTransform.localScale, targetScale, dt);

        if (trapezoidImage != null)
        {
            trapezoidImage.color = Color.Lerp(trapezoidImage.color, targetCol, dt);
        }
    }

    public void StoreItem(VRInventoryItem item)
    {
        if (IsShortcutSlot || item == null) return;

        storedItemId = item.ItemId;
        storedItemName = item.ItemName;
        storedIcon = item.ItemIcon;
        storedPrefab = item.ItemPrefab;

        if (storedPrefab != null)
        {
            Destroy(item.gameObject);
            storedSceneInstance = null;
        }
        else
        {
            item.gameObject.SetActive(false);
            storedSceneInstance = item.gameObject;
        }

        RefreshIconDisplay();
    }

    public void ClearItem()
    {
        if (IsShortcutSlot) return;

        storedItemId = null;
        storedItemName = null;
        storedIcon = null;
        storedPrefab = null;
        storedSceneInstance = null;
        RefreshIconDisplay();
    }

    public void RefreshIconDisplay()
    {
        if (iconImage == null) return;

        if (IsShortcutSlot)
        {
            if (permanentShortcutIcon != null)
            {
                iconImage.sprite = permanentShortcutIcon;
            }
            iconImage.enabled = iconImage.sprite != null;
            return;
        }

        iconImage.sprite = storedIcon;
        iconImage.enabled = HasItem && storedIcon != null;
    }
}