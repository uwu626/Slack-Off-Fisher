using UnityEngine;

public class QuitGameButton : MonoBehaviour
{
    [Header("退出前設定")]
    [Tooltip("點擊退出時是否先執行存檔（避免部分 VR/Android 平台略過 OnApplicationQuit）")]
    [SerializeField] private bool saveBeforeQuit = true;

    private bool isQuitting = false;

    /// <summary>
    /// 綁定至「退出」按鈕的 Button -> On Click () 事件
    /// </summary>
    public void QuitGame()
    {
        if (isQuitting) return;
        isQuitting = true;

        if (saveBeforeQuit && GameSaveManager.Instance != null)
        {
            GameSaveManager.Instance.SaveGame();
        }

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}