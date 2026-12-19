using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

[RequireComponent(typeof(XRGrabInteractable))]
public class VRInventoryItem : MonoBehaviour
{
    [Header("物品欄顯示資料")]
    [SerializeField] private string itemId;
    [SerializeField] private string itemName;
    [SerializeField] private Sprite itemIcon;

    [Tooltip("從物品欄取出時要生成的 Prefab（若留空則直接重新啟用此場景物件）")]
    [SerializeField] private GameObject itemPrefab;

    [Header("取出時的出現位置與角度設定")]
    [Tooltip("此物品取出時，相對於手把朝向的額外位置偏移 (X 左右, Y 上下, Z 前後)")]
    [SerializeField] private Vector3 spawnPositionOffset = Vector3.zero;
    [Tooltip("從物品欄取出此物品時，相對於手把方向的旋轉角度偏移 (X, Y, Z)")]
    [SerializeField] private Vector3 spawnRotationOffset = Vector3.zero;

    public string ItemId => itemId;
    public string ItemName => itemName;
    public Sprite ItemIcon => itemIcon;
    public GameObject ItemPrefab => itemPrefab;
    public Vector3 SpawnPositionOffset => spawnPositionOffset;
    public Vector3 SpawnRotationOffset => spawnRotationOffset;

    // 給程式在執行時設定（WeaponShopItem 會用：武器的 ID、名字、圖示由 ToolData 決定）
    public void Configure(string id, string displayName, Sprite icon)
    {
        itemId = id;
        itemName = displayName;
        itemIcon = icon;
        itemPrefab = null;   // 武器要存「這個物件本身」（身上有購買狀態），不能被換成 prefab
    }
}