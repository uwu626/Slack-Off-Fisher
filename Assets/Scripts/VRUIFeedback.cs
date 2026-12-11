using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.XR;
using UnityEngine.Audio;

public class VRUIFeedback : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    [Header("VR 手把震動設定")]
    [SerializeField] private bool enableHaptics = true;
    [Range(0f, 1f)]
    [SerializeField] private float clickAmplitude = 0.35f;   // 點擊 Toggle 或點下 Slider 的震動強度
    [SerializeField] private float clickDuration = 0.1f;     // 點擊震動時間（秒）

    [Header("滑條拖曳刻度震動（僅 Slider 有效）")]
    [Range(0f, 1f)]
    [SerializeField] private float dragTickAmplitude = 0.12f; // 拖曳時的微震動強度
    [SerializeField] private float dragTickDuration = 0.03f;  // 拖曳時的微震動時間（秒）
    [Range(0.01f, 0.2f)]
    [SerializeField] private float valueStepForTick = 0.05f;  // 每變動多少比例（預設 5%）震動一次

    [Header("Toggle 隨機勾選貼圖（僅 Toggle 有效）")]
    [SerializeField] private bool useRandomCheckmarks = false; // 勾選後每次打勾從下方陣列隨機挑一張貼圖
    [SerializeField] private Sprite[] randomCheckmarkSprites;  // 放入多個手繪勾勾 Sprite

    [Header("選用音效（可留空）")]
    [SerializeField] private AudioClip interactClip;
    [SerializeField] private GameObject customAudioTarget;    // 可指定記事板 menu 物件發聲
    [Range(0f, 1f)]
    [SerializeField] private float audioVolume = 0.6f;
    [SerializeField] private AudioMixerGroup outputMixerGroup; // 在 Inspector 拖入 SFX (Main_Mixer)

    private Toggle targetToggle;
    private Slider targetSlider;
    private AudioSource audioSource;
    private int activePointerId = -1;
    private float lastTickNormalizedValue = -1f;
    private bool lastToggleState = false;
    private int lastCheckmarkIndex = -1;

    private void Awake()
    {
        targetToggle = GetComponent<Toggle>();
        targetSlider = GetComponent<Slider>();

        if (targetToggle != null)
        {
            lastToggleState = targetToggle.isOn;
            if (targetToggle.isOn)
            {
                ApplyRandomCheckmarkSprite();
            }
        }

        if (targetSlider != null)
        {
            targetSlider.onValueChanged.AddListener(OnSliderValueChanged);
        }

        SetupAudioSource();
    }

    private void Update()
    {
        // 同時涵蓋手動點擊與 SettingsManager.SetIsOnWithoutNotify 的狀態切換
        if (!useRandomCheckmarks || targetToggle == null) return;

        if (targetToggle.isOn != lastToggleState)
        {
            lastToggleState = targetToggle.isOn;
            if (lastToggleState)
            {
                ApplyRandomCheckmarkSprite();
            }
        }
    }

    private void OnDestroy()
    {
        if (targetSlider != null)
        {
            targetSlider.onValueChanged.RemoveListener(OnSliderValueChanged);
        }
    }

    private void ApplyRandomCheckmarkSprite()
    {
        if (!useRandomCheckmarks || targetToggle == null || randomCheckmarkSprites == null || randomCheckmarkSprites.Length == 0)
            return;

        Image checkmarkImage = targetToggle.graphic as Image;
        if (checkmarkImage == null) return;

        int index = Random.Range(0, randomCheckmarkSprites.Length);
        // 若陣列有 2 張以上貼圖，避免連續兩次抽到同一個勾勾
        if (randomCheckmarkSprites.Length > 1 && index == lastCheckmarkIndex)
        {
            index = (index + 1) % randomCheckmarkSprites.Length;
        }

        if (randomCheckmarkSprites[index] != null)
        {
            checkmarkImage.sprite = randomCheckmarkSprites[index];
            lastCheckmarkIndex = index;
        }
    }

    private void SetupAudioSource()
    {
        if (interactClip == null) return;

        GameObject target = customAudioTarget != null ? customAudioTarget : gameObject;
        audioSource = target.GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = target.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 1f;
        if (outputMixerGroup != null)
        {
            audioSource.outputAudioMixerGroup = outputMixerGroup;
        }
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        // 若元件處於不可互動狀態（例如 CanvasGroup 被鎖定），不觸發回饋
        if ((targetToggle != null && !targetToggle.IsInteractable()) ||
            (targetSlider != null && !targetSlider.IsInteractable()))
        {
            return;
        }

        activePointerId = eventData.pointerId;

        if (targetSlider != null)
        {
            lastTickNormalizedValue = targetSlider.normalizedValue;
        }

        PlayFeedbackSound();

        if (enableHaptics)
        {
            TriggerVRHaptic(activePointerId, clickAmplitude, clickDuration);
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        activePointerId = eventData.pointerId;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        activePointerId = -1;
    }

    private void OnSliderValueChanged(float value)
    {
        if (!enableHaptics || targetSlider == null || activePointerId == -1) return;

        float currentNorm = targetSlider.normalizedValue;
        if (lastTickNormalizedValue < 0f)
        {
            lastTickNormalizedValue = currentNorm;
            return;
        }

        if (Mathf.Abs(currentNorm - lastTickNormalizedValue) >= valueStepForTick)
        {
            lastTickNormalizedValue = currentNorm;
            TriggerVRHaptic(activePointerId, dragTickAmplitude, dragTickDuration);
        }
    }

    private void PlayFeedbackSound()
    {
        if (audioSource == null || interactClip == null) return;
        audioSource.pitch = Random.Range(0.96f, 1.04f);
        audioSource.PlayOneShot(interactClip, audioVolume);
    }

    private void TriggerVRHaptic(int pointerId, float amplitude, float duration)
    {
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
                        sendHaptic.Invoke(interactor, new object[] { amplitude, duration });
                        return;
                    }
                }
            }
        }

        var devices = new List<InputDevice>();
        InputDevices.GetDevicesWithCharacteristics(
            InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.HeldInHand,
            devices
        );

        foreach (var device in devices)
        {
            if (device.TryGetHapticCapabilities(out HapticCapabilities capabilities) && capabilities.supportsImpulse)
            {
                device.SendHapticImpulse(0u, amplitude, duration);
            }
        }
    }
}