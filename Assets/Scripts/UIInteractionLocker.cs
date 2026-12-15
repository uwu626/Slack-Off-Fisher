using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class UIInteractionLocker : MonoBehaviour
{
    private CanvasGroup canvasGroup;

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
    }

    // 立即禁止滑鼠與 VR 射線交互
    public void Lock()
    {
        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
    }

    // 供外部腳本、其他按鈕或動畫事件呼叫，恢復 UI 交互
    public void Unlock()
    {
        if (canvasGroup == null) canvasGroup = GetComponent<CanvasGroup>();
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;
    }
}