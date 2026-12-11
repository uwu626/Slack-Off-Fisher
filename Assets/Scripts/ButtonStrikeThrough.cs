using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.XR;
using UnityEngine.Audio;

public class ButtonStrikeThrough : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [Header("線條 UI 參考")]
    [SerializeField] private Image hoverDashedLine; // 半透明虛線
    [SerializeField] private Image clickSolidLine;  // 手繪黑線（純色 Image，Image Type 設為 Simple 即可）
    [SerializeField] private bool useRandomSolidSprites = false; // 勾選後點擊時從下方陣列隨機挑一張貼圖
    [SerializeField] private Sprite[] randomSolidSprites;        // 放入多個手繪圓圈或線條 Sprite

    [Header("手繪動畫設定")]
    [SerializeField] private float drawDuration = 0.22f;  // 畫線耗時（秒）
    [SerializeField] private float postDrawDelay = 0.1f; // 畫線完成後的延遲時間（秒）
    [SerializeField] private bool allowToggle = false;    // 是否允許再次點擊取消劃線
    [SerializeField] private bool autoResetAfterDelay = false;  // 延遲結束後是否自動消除劃線並恢復 UI 交互

    [Header("紙張劃線音效（支援外部擴充）")]
    [SerializeField] private AudioSource audioSource;           // 留空會自動建立 3D 空間音源
    [SerializeField] private AudioClip scratchClip;             // 單一劃紙音效
    [SerializeField] private bool playAudioOnCustomObject = false; // 是否改在指定物件上播放聲音（預設關閉）
    [SerializeField] private GameObject customAudioTarget;      // 指定發聲的 3D 物件（例如記事板）
    [Range(0f, 1f)]
    [SerializeField] private float audioVolume = 0.5f;
    [SerializeField] private Vector2 pitchRange = new Vector2(0.95f, 1.05f); // 音高微調，避免重複點擊太機械
    [SerializeField] private AudioMixerGroup outputMixerGroup; // 在 Inspector 拖入 SFX (Main_Mixer)

    [Header("VR 手把震動設定")]
    [SerializeField] private bool enableHaptics = true;
    [Range(0f, 1f)]
    [SerializeField] private float hapticAmplitude = 0.35f;  // 震動強度 (0 ~ 1)
    [SerializeField] private float hapticDuration = 0.15f;   // 震動持續時間（秒）

    [Header("事件擴充鉤子（可對接外部 AudioManager 或切換面板）")]
    public UnityEvent onStrokeStarted;  // 開始畫線時觸發（可在此綁定外部音效系統）
    public UnityEvent onStrikeComplete; // 畫線動畫結束後觸發

    [Header("UI 鎖定與動畫連動")]
    [SerializeField] private UIInteractionLocker uiLocker;              // 點擊後要立即鎖定的 UI 群組
    [SerializeField] private AnimationStrikeCallback animationCallback; // 播放 open/close 的目標物件
    public UnityEvent onTrackedAnimationComplete;

    private bool isStruck = false;
    private bool isPivotInitialized = false;
    private Coroutine drawCoroutine;
    private int lastRandomSpriteIndex = -1;

    private void ApplyRandomSolidSprite()
    {
        if (!useRandomSolidSprites || clickSolidLine == null || randomSolidSprites == null || randomSolidSprites.Length == 0)
            return;

        int index = Random.Range(0, randomSolidSprites.Length);
        // 若陣列有 2 張以上貼圖，避免連續兩次抽到同一個圓圈
        if (randomSolidSprites.Length > 1 && index == lastRandomSpriteIndex)
        {
            index = (index + 1) % randomSolidSprites.Length;
        }

        if (randomSolidSprites[index] != null)
        {
            clickSolidLine.sprite = randomSolidSprites[index];
            lastRandomSpriteIndex = index;
        }
    }

    private void Awake()
    {
        SetupLinePivot();
        SetupAudioSource();
        if (!isStruck)
        {
            ResetVisuals();
        }
    }

    /// <summary>
    /// 自動將實線軸心移至最左側 (0, 0.5) 並補償座標，確保線條從左往右伸長且不偏移
    /// </summary>
    private void SetupLinePivot()
    {
        // 畫線時間 <= 0（如語言選項的圓圈）為瞬間顯示，不需要移動軸心到最左側
        if (clickSolidLine == null || isPivotInitialized || drawDuration <= 0f) return;

        RectTransform rect = clickSolidLine.rectTransform;
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);

        Vector2 oldPivot = rect.pivot;
        Vector2 newPivot = new Vector2(0f, 0.5f);
        Vector2 deltaPivot = newPivot - oldPivot;
        Vector2 size = rect.rect.size;

        Vector3 localOffset = new Vector3(
            deltaPivot.x * size.x * rect.localScale.x,
            deltaPivot.y * size.y * rect.localScale.y,
            0f
        );
        Vector3 parentOffset = rect.localRotation * localOffset;

        rect.anchoredPosition += new Vector2(parentOffset.x, parentOffset.y);
        rect.pivot = newPivot;
        isPivotInitialized = true;
    }

    private void SetupAudioSource()
    {
        if (scratchClip == null) return;

        if (playAudioOnCustomObject && customAudioTarget != null)
        {
            audioSource = customAudioTarget.GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = customAudioTarget.AddComponent<AudioSource>();
            }
        }
        else if (audioSource == null)
        {
            // 預設行為：在按鈕自身建立 3D 空間音源
            audioSource = gameObject.AddComponent<AudioSource>();
        }

        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1f;
            if (outputMixerGroup != null)
            {
                audioSource.outputAudioMixerGroup = outputMixerGroup;
            }
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isStruck) return;

        if (hoverDashedLine != null)
            hoverDashedLine.gameObject.SetActive(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (hoverDashedLine != null)
            hoverDashedLine.gameObject.SetActive(false);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (isStruck)
        {
            if (allowToggle) ResetVisuals();
            return;
        }

        isStruck = true;
        if (uiLocker != null)
            uiLocker.Lock();

        if (hoverDashedLine != null)
            hoverDashedLine.gameObject.SetActive(false);

        // 1. 觸發音效與外部擴充事件
        PlayStrokeAudio();
        onStrokeStarted?.Invoke();

        // 2. 觸發對應 VR 手把震動
        if (enableHaptics)
            TriggerVRHaptic(eventData.pointerId);

        // 3. 播放無貼圖水平伸長動畫
        ApplyRandomSolidSprite();
        if (drawCoroutine != null) StopCoroutine(drawCoroutine);
        drawCoroutine = StartCoroutine(AnimateStroke());
    }

    /// <summary>
    /// 播放劃紙音效（設為 virtual 方便未來繼承覆寫對接專案的 AudioManager）
    /// </summary>
    protected virtual void PlayStrokeAudio()
    {
        if (audioSource == null || scratchClip == null) return;

        audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        audioSource.PlayOneShot(scratchClip, audioVolume);
    }

    /// <summary>
    /// 優先偵測點擊該按鈕的 VR 手把並震動，若無則退回通用 XR 裝置震動
    /// </summary>
    private void TriggerVRHaptic(int pointerId)
    {
        // 嘗試透過 XRUIInputModule 取得觸發點擊的單側手把（相容 XRI 2.x 與 3.x）
        var inputModule = EventSystem.current != null ? EventSystem.current.currentInputModule : null;
        if (inputModule != null)
        {
            var getInteractor = inputModule.GetType().GetMethod("GetInteractor", new[] { typeof(int) });
            if (getInteractor != null)
            {
                var interactor = getInteractor.Invoke(inputModule, new object[] { pointerId });
                if (interactor != null)
                {
                    var sendHaptic = interactor.GetType().GetMethod("SendHapticImpulse", new[] { typeof(float), typeof(float) });
                    if (sendHaptic != null)
                    {
                        sendHaptic.Invoke(interactor, new object[] { hapticAmplitude, hapticDuration });
                        return;
                    }
                }
            }
        }

        // 備援方案：透過 Unity 原生 XR InputDevices 觸發手持控制器震動
        var devices = new List<InputDevice>();
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.HeldInHand,
            devices
        );

        foreach (var device in devices)
        {
            if (device.TryGetHapticCapabilities(out HapticCapabilities capabilities) && capabilities.supportsImpulse)
            {
                device.SendHapticImpulse(0u, hapticAmplitude, hapticDuration);
            }
        }
    }

    /// <summary>
    /// 供 AnimationStrikeCallback 在動畫播放完畢時呼叫
    /// </summary>
    public void NotifyAnimationFinished()
    {
        ResetVisuals();
        onTrackedAnimationComplete?.Invoke();
    }

    private IEnumerator AnimateStroke()
    {
        if (clickSolidLine != null)
        {
            RectTransform rect = clickSolidLine.rectTransform;
            clickSolidLine.gameObject.SetActive(true);

            if (drawDuration > 0f)
            {
                rect.localScale = new Vector3(0f, 1f, 1f);

                float elapsed = 0f;
                while (elapsed < drawDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.Clamp01(elapsed / drawDuration);
                    float currentScaleX = Mathf.SmoothStep(0f, 1f, t);

                    rect.localScale = new Vector3(currentScaleX, 1f, 1f);
                    yield return null;
                }
            }

            rect.localScale = Vector3.one;
        }

        // 畫線完成後等待自訂時間（使用 Realtime 確保暫停時也能正常計時）
        if (postDrawDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(postDrawDelay);
        }

        drawCoroutine = null;
        onStrikeComplete?.Invoke();

        // 若勾選自動復原，先解鎖整張 Canvas 再清除按鈕上的黑線
        if (autoResetAfterDelay)
        {
            if (uiLocker != null)
                uiLocker.Unlock();

            ResetVisuals();
        }
    }

    public void ResetVisuals()
    {
        isStruck = false;
        if (drawCoroutine != null) StopCoroutine(drawCoroutine);

        if (hoverDashedLine != null)
            hoverDashedLine.gameObject.SetActive(false);

        if (clickSolidLine != null)
        {
            clickSolidLine.rectTransform.localScale = new Vector3(0f, 1f, 1f);
            clickSolidLine.gameObject.SetActive(false);
        }
    }

    /// <summary>
    /// 供 SettingsManager 在開場初始化或恢復預設時直接顯示選取線條，不觸發音效與事件
    /// </summary>
    public void SelectInstantly()
    {
        SetupLinePivot();
        isStruck = true;
        if (drawCoroutine != null) StopCoroutine(drawCoroutine);

        if (hoverDashedLine != null)
            hoverDashedLine.gameObject.SetActive(false);

        if (clickSolidLine != null)
        {
            ApplyRandomSolidSprite();
            clickSolidLine.gameObject.SetActive(true);
            clickSolidLine.rectTransform.localScale = Vector3.one;
        }
    }

    public void PlayTrackedAnimation(string stateName)
    {
        if (animationCallback != null)
        {
            animationCallback.PlayAnimation(stateName, this);
        }
    }
}

