using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Animator))]
public class AnimationStrikeCallback : MonoBehaviour
{
    private Animator animator;
    private readonly List<ButtonStrikeThrough> pendingButtons = new List<ButtonStrikeThrough>();
    private Coroutine watchCoroutine;

    private void Awake()
    {
        animator = GetComponent<Animator>();
    }

    /// <summary>
    /// 由按鈕呼叫：登記觸發的按鈕並從頭播放指定動畫
    /// </summary>
    public void PlayAnimation(string stateName, ButtonStrikeThrough sourceButton)
    {
        if (animator == null) animator = GetComponent<Animator>();

        if (sourceButton != null && !pendingButtons.Contains(sourceButton))
        {
            pendingButtons.Add(sourceButton);
        }

        if (animator != null)
        {
            animator.Play(stateName, 0, 0f);

            if (watchCoroutine != null) StopCoroutine(watchCoroutine);
            watchCoroutine = StartCoroutine(WaitForAnimationEnd(stateName));
        }
    }

    private IEnumerator WaitForAnimationEnd(string stateName)
    {
        // 等待一幀，讓 Animator 正式切換到目標動畫狀態
        yield return null;

        // 確認已進入目標狀態（最多等待 0.5 秒防呆，避免狀態名稱輸入錯誤）
        float enterTimeout = 0.5f;
        while (animator != null && enterTimeout > 0f)
        {
            if (animator.GetCurrentAnimatorStateInfo(0).IsName(stateName))
                break;

            enterTimeout -= Time.unscaledDeltaTime;
            yield return null;
        }

        // 持續等待直到該動畫播放進度達到 100%
        while (animator != null)
        {
            AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
            if (!stateInfo.IsName(stateName) || stateInfo.normalizedTime >= 1f)
            {
                break;
            }
            yield return null;
        }

        OnAnimationFinished();
        watchCoroutine = null;
    }

    /// <summary>
    /// 動畫播放完畢後清除所有登記按鈕的劃線
    /// </summary>
    public void OnAnimationFinished()
    {
        for (int i = 0; i < pendingButtons.Count; i++)
        {
            if (pendingButtons[i] != null)
            {
                pendingButtons[i].NotifyAnimationFinished();
            }
        }
        pendingButtons.Clear();
    }
}