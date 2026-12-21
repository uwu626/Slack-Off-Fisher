// ════════════════════════════════════════════════════════
// [C5d｜魚叉與魚] BossPreviewCamera    資料夾：Scripts/C_Fishing
// 用途：編輯器預覽用的「玩家視角」相機（選單 SOF > Boss 預覽：放到出生點 會自動建立）
//       放在玩家重生點、眼睛高度，自動看向 Boss 預覽；切到 Game 視窗就能看到玩家眼中的 Boss
// 想換角度：取消勾選 Look At Boss，直接在 Scene 視窗拖 / 轉這台相機（或用 GameObject > Align With View）
// 按 Play 時自動關閉，不會蓋掉頭盔的相機；Tag 是 EditorOnly，不會被打包進遊戲
// ════════════════════════════════════════════════════════
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class BossPreviewCamera : MonoBehaviour
{
    [Tooltip("自動看向 Boss 預覽的頭（取消勾選就能自己調角度）")]
    public bool lookAtBoss = true;
    [Tooltip("看 Boss 根物件上方幾公尺（頭大約在 3 m）")]
    public float lookHeight = 3f;

    void OnEnable()
    {
        if (Application.isPlaying) { gameObject.SetActive(false); return; }   // 遊戲中隱藏
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update += Tick;
#endif
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.update -= Tick;
#endif
    }

#if UNITY_EDITOR
    void Tick()
    {
        if (!this) { UnityEditor.EditorApplication.update -= Tick; return; }
        if (!lookAtBoss) return;
        var boss = FindAnyObjectByType<BossEditorPreview>();
        if (!boss) return;
        Vector3 target = boss.transform.position + Vector3.up * lookHeight;
        Quaternion want = Quaternion.LookRotation(target - transform.position);
        if (Quaternion.Angle(transform.rotation, want) > 0.05f) transform.rotation = want;
    }
#endif
}
