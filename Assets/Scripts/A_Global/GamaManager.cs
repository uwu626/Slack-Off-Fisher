// ════════════════════════════════════════════════════════
// [A1｜全域管理] GameManager    資料夾：Scripts/A_Global
// 用途：記住目前是「介面互動」還是「捕魚」狀態，並讀取左手 Menu 鍵（捕魚中按下 = 退出）
// 掛在哪：場景裡的 GameManager 空物件（全場景只放一個）
// 上游：B1 MenuManager 的「選擇捕魚」按鈕呼叫 EnterFishing()
// 下游：A3 PlayerStatusController 訂閱 OnStateChanged，負責切換面板 / 射線 / ThrowController 輸入
// 注意：遊戲一開始是 Interface 狀態，但開始時不會發出事件，
//       所以訂閱者要在自己的 Start() 讀一次 CurrentState
// ════════════════════════════════════════════════════════
using System;
using UnityEngine;
using UnityEngine.InputSystem;

// 遊戲狀態：Interface = 開著交互面板（手把射線點 UI）；Fishing = 捕魚模式（瞄準、投擲）
public enum GameState
{
    Interface,
    Fishing
}

public class GameManager : MonoBehaviour
{
    // 其他腳本用 GameManager.Instance 就能找到它
    public static GameManager Instance { get; private set; }

    public GameState CurrentState { get; private set; } = GameState.Interface;
    public bool IsFishing => CurrentState == GameState.Fishing;

    // 狀態「已經」改變之後才會通知，參數是新的狀態
    public event Action<GameState> OnStateChanged;

    InputAction menuAction;       // 左手 Menu 鍵：捕魚中按下 = 退出
    InputAction debugEnterAction; // 編輯器測試用：按 G 進入捕魚（F 已經被 ThrowController 的除錯投擲使用）

    void Awake()
    {
        Instance = this;

        menuAction = new InputAction("Menu", InputActionType.Button);
        menuAction.AddBinding("<XRController>{LeftHand}/menuButton"); // Quest 左手 Menu 鍵
        menuAction.AddBinding("<Keyboard>/m");                        // 鍵盤測試用
        menuAction.performed += ctx => { if (IsFishing) ExitFishing(); };

        debugEnterAction = new InputAction("DebugEnter", InputActionType.Button, "<Keyboard>/g");
        debugEnterAction.performed += ctx => { if (!IsFishing) EnterFishing(); };
    }

    void OnEnable()
    {
        menuAction.Enable();
        debugEnterAction.Enable();
    }

    void OnDisable()
    {
        menuAction.Disable();
        debugEnterAction.Disable();
    }

    void OnDestroy()
    {
        menuAction.Dispose();
        debugEnterAction.Dispose();
        if (Instance == this) Instance = null;
    }

    // 進入捕魚模式（交互面板的「選擇捕魚」按鈕呼叫）
    public void EnterFishing()
    {
        SetState(GameState.Fishing);
    }

    // 退出捕魚模式，回到介面（捕魚中按左手 Menu 鍵會呼叫）
    public void ExitFishing()
    {
        SetState(GameState.Interface);
    }

    void SetState(GameState newState)
    {
        if (newState == CurrentState) return;   // 狀態沒變就不通知

        CurrentState = newState;
        Debug.Log($"[GameManager] 狀態切換 → {newState}");
        OnStateChanged?.Invoke(newState);
    }
}