using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.Audio;

public class SettingsManager : MonoBehaviour
{
    public static SettingsManager Instance { get; private set; }
    public static event Action OnLanguageChanged;
    public static event Action<bool> OnUIGravityChangedEvent;
    /// <summary>休閒 / 挑戰模式切換時通知（true = 挑戰模式）</summary>
    public static event Action<bool> OnChallengeModeChanged;

    [Header("多語系 CSV 字典設定")]
    [SerializeField] private TextAsset localizationCsv;

    [Header("預設值設定")]
    [Range(0f, 1f)][SerializeField] private float defaultMasterVolume = 0.8f;
    [Range(0f, 1f)][SerializeField] private float defaultMusicVolume = 0.8f;
    [Range(0f, 1f)][SerializeField] private float defaultSFXVolume = 0.8f;
    [SerializeField] private bool defaultMute = false;
    [SerializeField] private bool defaultUseEnglish = false; // false = 繁體中文, true = English
    [SerializeField] private bool defaultLeftHanded = false;
    [SerializeField] private bool defaultUIGravity = false;
    [Tooltip("遊戲模式的預設值。不勾 = 休閒（有瞄準線，輕輕甩就丟）；勾 = 挑戰（沒有瞄準線，甩多快就飛多遠）")]
    [SerializeField] private bool defaultChallengeMode = false;
    [Tooltip("勾選：每次開始遊戲，音量、靜音、語言、左手模式、UI 重力全部回到上面的預設值（不讀上次存的），遊戲模式也是")]
    [SerializeField] private bool resetSettingsOnStart = true;

    [Header("混音器設定")]
    [SerializeField] private AudioMixer mainAudioMixer;
    [SerializeField] private string masterVolumeParam = "MasterVol";
    [SerializeField] private string musicVolumeParam = "MusicVol";
    [SerializeField] private string sfxVolumeParam = "SFXVol";

    [Header("音量與靜音 UI 參考")]
    [SerializeField] private Slider masterSlider;
    [SerializeField] private Toggle masterMuteToggle;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Toggle musicMuteToggle;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private Toggle sfxMuteToggle;

    [Header("語言按鈕參考")]
    [SerializeField] private ButtonStrikeThrough chineseButton;
    [SerializeField] private ButtonStrikeThrough englishButton;

    [Header("其他選項 UI（目前僅保存狀態與支援恢復預設）")]
    [SerializeField] private Toggle leftHandedToggle;
    [SerializeField] private Toggle uiGravityToggle;

    // PlayerPrefs 存檔鍵值
    private const string KEY_MASTER_VOL = "Set_MasterVol";
    private const string KEY_MASTER_MUTE = "Set_MasterMute";
    private const string KEY_MUSIC_VOL = "Set_MusicVol";
    private const string KEY_MUSIC_MUTE = "Set_MusicMute";
    private const string KEY_SFX_VOL = "Set_SFXVol";
    private const string KEY_SFX_MUTE = "Set_SFXMute";
    private const string KEY_LANG_EN = "Set_LangEnglish";
    private const string KEY_LEFT_HAND = "Set_LeftHanded";
    private const string KEY_UI_GRAVITY = "Set_UIGravity";
    private const string KEY_CHALLENGE = "Set_ChallengeMode";

    private readonly Dictionary<string, (string zhTW, string en)> localizationDict =
        new Dictionary<string, (string zhTW, string en)>();

    private bool isInitialized = false;
    private bool isEnglish = false;
    public bool IsEnglish => isEnglish;
    private bool isUIGravity = false;
    public bool IsUIGravityEnabled => isUIGravity;

    /// <summary>現在是不是挑戰模式（ThrowController、Projectile、TeachingController 會看這個）</summary>
    public static bool IsChallengeMode => Instance != null && Instance.isChallengeMode;
    private bool isChallengeMode = false;
    private ButtonStrikeThrough casualButton;      // 這三個在 BuildModeRow 執行時產生
    private ButtonStrikeThrough challengeButton;
    private LocalizedText modeInfoText;

    private void Awake()
    {
        EnsureInitialized();
    }

    // 放在 Start 而不是 Awake：選單正在打開的當下不適合新增子物件
    private void Start()
    {
        BuildModeRow();
        RefreshModeState();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 確保字典與存檔在任何 LocalizedText 查詢前就已完成載入
    /// </summary>
    public void EnsureInitialized()
    {
        if (isInitialized) return;
        isInitialized = true;

        Instance = this;
        ParseLocalizationCsv();
        if (resetSettingsOnStart) ClearSavedSettings();
        LoadAndApplySettings();
        BindUIEvents();
    }

    private void ParseLocalizationCsv()
    {
        localizationDict.Clear();
        if (localizationCsv == null)
        {
            Debug.LogWarning("[SettingsManager] 尚未指定 Localization CSV 檔案。");
            return;
        }

        // 移除 Excel 存檔常見的 UTF-8 BOM 字元並統一換行符號
        string rawText = localizationCsv.text.TrimStart('\uFEFF');
        string[] lines = rawText.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);

        // 從第 1 列開始（跳過第 0 列標題 Key,zh-TW,en）
        for (int i = 1; i < lines.Length; i++)
        {
            List<string> cols = ParseCsvLine(lines[i]);
            if (cols.Count < 3) continue;

            string key = cols[0].Trim();
            if (string.IsNullOrEmpty(key)) continue;

            string zhTW = cols[1].Replace("\\n", "\n");
            string en = cols[2].Replace("\\n", "\n");

            localizationDict[key] = (zhTW, en);
        }
    }

    private List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var field = new StringBuilder();

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    result.Add(field.ToString());
                    field.Clear();
                }
                else
                {
                    field.Append(c);
                }
            }
        }

        result.Add(field.ToString());
        return result;
    }

    /// <summary>
    /// 供 LocalizedText 元件查詢目前語系對應的字串
    /// </summary>
    public string GetLocalizedText(string key)
    {
        if (string.IsNullOrEmpty(key)) return string.Empty;

        if (localizationDict.TryGetValue(key, out var entry))
        {
            return isEnglish ? entry.en : entry.zhTW;
        }

        return $"[Missing: {key}]";
    }

    private void BindUIEvents()
    {
        if (masterSlider != null) masterSlider.onValueChanged.AddListener(OnMasterVolumeChanged);
        if (masterMuteToggle != null) masterMuteToggle.onValueChanged.AddListener(OnMasterMuteChanged);

        if (musicSlider != null) musicSlider.onValueChanged.AddListener(OnMusicVolumeChanged);
        if (musicMuteToggle != null) musicMuteToggle.onValueChanged.AddListener(OnMusicMuteChanged);

        if (sfxSlider != null) sfxSlider.onValueChanged.AddListener(OnSFXVolumeChanged);
        if (sfxMuteToggle != null) sfxMuteToggle.onValueChanged.AddListener(OnSFXMuteChanged);

        if (leftHandedToggle != null) leftHandedToggle.onValueChanged.AddListener(OnLeftHandedChanged);
        if (uiGravityToggle != null) uiGravityToggle.onValueChanged.AddListener(OnUIGravityChanged);
    }

    public void LoadAndApplySettings()
    {
        float masterVol = PlayerPrefs.GetFloat(KEY_MASTER_VOL, defaultMasterVolume);
        bool masterMute = PlayerPrefs.GetInt(KEY_MASTER_MUTE, defaultMute ? 1 : 0) == 1;

        float musicVol = PlayerPrefs.GetFloat(KEY_MUSIC_VOL, defaultMusicVolume);
        bool musicMute = PlayerPrefs.GetInt(KEY_MUSIC_MUTE, defaultMute ? 1 : 0) == 1;

        float sfxVol = PlayerPrefs.GetFloat(KEY_SFX_VOL, defaultSFXVolume);
        bool sfxMute = PlayerPrefs.GetInt(KEY_SFX_MUTE, defaultMute ? 1 : 0) == 1;

        isEnglish = PlayerPrefs.GetInt(KEY_LANG_EN, defaultUseEnglish ? 1 : 0) == 1;
        bool leftHanded = PlayerPrefs.GetInt(KEY_LEFT_HAND, defaultLeftHanded ? 1 : 0) == 1;
        isUIGravity = PlayerPrefs.GetInt(KEY_UI_GRAVITY, defaultUIGravity ? 1 : 0) == 1;

        if (masterSlider != null) masterSlider.SetValueWithoutNotify(masterVol);
        if (masterMuteToggle != null) masterMuteToggle.SetIsOnWithoutNotify(masterMute);

        if (musicSlider != null) musicSlider.SetValueWithoutNotify(musicVol);
        if (musicMuteToggle != null) musicMuteToggle.SetIsOnWithoutNotify(musicMute);

        if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(sfxVol);
        if (sfxMuteToggle != null) sfxMuteToggle.SetIsOnWithoutNotify(sfxMute);

        if (leftHandedToggle != null) leftHandedToggle.SetIsOnWithoutNotify(leftHanded);
        if (uiGravityToggle != null) uiGravityToggle.SetIsOnWithoutNotify(isUIGravity);
        OnUIGravityChangedEvent?.Invoke(isUIGravity);

        isChallengeMode = PlayerPrefs.GetInt(KEY_CHALLENGE, defaultChallengeMode ? 1 : 0) == 1;
        RefreshModeState();
        OnChallengeModeChanged?.Invoke(isChallengeMode);

        ApplyAudio(masterVolumeParam, masterVol, masterMute);
        ApplyAudio(musicVolumeParam, musicVol, musicMute);
        ApplyAudio(sfxVolumeParam, sfxVol, sfxMute);

        RefreshLanguageState();
    }

    // --- 音量與靜音回呼 ---

    private void OnMasterVolumeChanged(float val)
    {
        PlayerPrefs.SetFloat(KEY_MASTER_VOL, val);
        ApplyAudio(masterVolumeParam, val, masterMuteToggle != null && masterMuteToggle.isOn);
    }

    private void OnMasterMuteChanged(bool isMuted)
    {
        PlayerPrefs.SetInt(KEY_MASTER_MUTE, isMuted ? 1 : 0);
        ApplyAudio(masterVolumeParam, masterSlider != null ? masterSlider.value : defaultMasterVolume, isMuted);
    }

    private void OnMusicVolumeChanged(float val)
    {
        PlayerPrefs.SetFloat(KEY_MUSIC_VOL, val);
        ApplyAudio(musicVolumeParam, val, musicMuteToggle != null && musicMuteToggle.isOn);
    }

    private void OnMusicMuteChanged(bool isMuted)
    {
        PlayerPrefs.SetInt(KEY_MUSIC_MUTE, isMuted ? 1 : 0);
        ApplyAudio(musicVolumeParam, musicSlider != null ? musicSlider.value : defaultMusicVolume, isMuted);
    }

    private void OnSFXVolumeChanged(float val)
    {
        PlayerPrefs.SetFloat(KEY_SFX_VOL, val);
        ApplyAudio(sfxVolumeParam, val, sfxMuteToggle != null && sfxMuteToggle.isOn);
    }

    private void OnSFXMuteChanged(bool isMuted)
    {
        PlayerPrefs.SetInt(KEY_SFX_MUTE, isMuted ? 1 : 0);
        ApplyAudio(sfxVolumeParam, sfxSlider != null ? sfxSlider.value : defaultSFXVolume, isMuted);
    }

    private void ApplyAudio(string mixerParam, float linearVal, bool isMuted)
    {
        float effectiveLinear = isMuted ? 0f : linearVal;

        if (mainAudioMixer != null && !string.IsNullOrEmpty(mixerParam))
        {
            float dB = effectiveLinear <= 0.0001f ? -80f : Mathf.Log10(Mathf.Clamp01(effectiveLinear)) * 20f;
            mainAudioMixer.SetFloat(mixerParam, dB);
        }
        else if (mixerParam == masterVolumeParam)
        {
            AudioListener.volume = effectiveLinear;
        }
    }

    // --- 語言切換（綁定至 Chinese_Button 與 English_Button 的 OnStrokeStarted） ---

    public void SetLanguageChinese()
    {
        isEnglish = false;
        PlayerPrefs.SetInt(KEY_LANG_EN, 0);
        RefreshLanguageState();
    }

    public void SetLanguageEnglish()
    {
        isEnglish = true;
        PlayerPrefs.SetInt(KEY_LANG_EN, 1);
        RefreshLanguageState();
    }

    private void RefreshLanguageState()
    {
        if (chineseButton != null && englishButton != null)
        {
            if (isEnglish)
            {
                chineseButton.ResetVisuals();
                englishButton.SelectInstantly();
            }
            else
            {
                englishButton.ResetVisuals();
                chineseButton.SelectInstantly();
            }
        }

        // 通知場景中所有已註冊的 LocalizedText 自動更新文字
        OnLanguageChanged?.Invoke();
    }

    // --- 遊戲模式（休閒 / 挑戰）---

    public void SetChallengeMode(bool challenge)
    {
        isChallengeMode = challenge;
        PlayerPrefs.SetInt(KEY_CHALLENGE, challenge ? 1 : 0);
        RefreshModeState();
        OnChallengeModeChanged?.Invoke(challenge);
        Debug.Log($"[SettingsManager] 遊戲模式：{(challenge ? "挑戰" : "休閒")}");
    }

    private void RefreshModeState()
    {
        if (casualButton == null || challengeButton == null) return;   // 設定頁還沒打開過
        (isChallengeMode ? casualButton : challengeButton).ResetVisuals();
        (isChallengeMode ? challengeButton : casualButton).SelectInstantly();
        if (modeInfoText != null) modeInfoText.SetKey(isChallengeMode ? "settings_mode_challenge_info" : "settings_mode_casual_info");
    }

    /// <summary>
    /// 複製「語言」那一排，變成「遊戲模式：休閒 / 挑戰」，放在設定頁最下面一排的下面
    /// </summary>
    private void BuildModeRow()
    {
        if (chineseButton == null || englishButton == null) return;
        var languageRow = chineseButton.transform.parent as RectTransform;
        if (languageRow == null || englishButton.transform.parent != languageRow) return;

        // 最下面一排顯示中的項目（之後把左手模式、介面重力打開也不會疊在一起）
        float lowest = languageRow.anchoredPosition.y;
        foreach (Transform child in languageRow.parent)
            if (child.gameObject.activeSelf && child is RectTransform r) lowest = Mathf.Min(lowest, r.anchoredPosition.y);

        var row = Instantiate(languageRow, languageRow.parent);
        row.name = "Game_Mode_Tag";
        row.anchoredPosition = new Vector2(languageRow.anchoredPosition.x, lowest - 150f);
        if (row.TryGetComponent(out LocalizedText title)) title.SetKey("settings_mode");

        casualButton = SetupModeButton(row.Find(chineseButton.name), "Casual_Button", "settings_mode_casual", false);
        challengeButton = SetupModeButton(row.Find(englishButton.name), "Challenge_Button", "settings_mode_challenge", true);

        // 下面一行小字：說明現在選的模式
        var info = new GameObject("Game_Mode_Info", typeof(RectTransform));
        info.layer = row.gameObject.layer;
        info.SetActive(false);   // Key 設好再打開
        var rect = (RectTransform)info.transform;
        rect.SetParent(languageRow.parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(0f, lowest - 215f);
        rect.sizeDelta = new Vector2(1080f, 130f);
        var text = info.AddComponent<TextMeshProUGUI>();
        if (languageRow.TryGetComponent(out TMP_Text reference)) { text.font = reference.font; text.color = reference.color; }
        text.fontSize = 38f;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.raycastTarget = false;
        modeInfoText = info.AddComponent<LocalizedText>();
        info.SetActive(true);
    }

    private ButtonStrikeThrough SetupModeButton(Transform button, string objectName, string key, bool challenge)
    {
        if (button == null || !button.TryGetComponent(out ButtonStrikeThrough strike)) return null;
        button.name = objectName;
        strike.onStrokeStarted = new UnityEvent();   // 丟掉複製過來的「切換語言」事件
        strike.onStrikeComplete = new UnityEvent();
        strike.onStrokeStarted.AddListener(() => SetChallengeMode(challenge));

        var label = button.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
        {
            label.enableAutoSizing = true;   // 英文比較長，放不下就自動縮小
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = label.fontSize * 0.6f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.margin = new Vector4(25f, 0f, 25f, 0f);   // 不要貼到手繪圈
            if (label.TryGetComponent(out LocalizedText loc)) loc.SetKey(key);
        }
        return strike;
    }

    // --- 預留功能接口 ---

    private void OnLeftHandedChanged(bool isOn)
    {
        PlayerPrefs.SetInt(KEY_LEFT_HAND, isOn ? 1 : 0);
    }

    private void OnUIGravityChanged(bool isOn)
    {
        isUIGravity = isOn;
        PlayerPrefs.SetInt(KEY_UI_GRAVITY, isOn ? 1 : 0);
        OnUIGravityChangedEvent?.Invoke(isUIGravity);
    }

    // 刪掉上次存的設定 → LoadAndApplySettings 讀不到就會用預設值（語言也一起回預設）
    private void ClearSavedSettings()
    {
        foreach (var key in new[] { KEY_MASTER_VOL, KEY_MASTER_MUTE, KEY_MUSIC_VOL, KEY_MUSIC_MUTE,
                                    KEY_SFX_VOL, KEY_SFX_MUTE, KEY_LANG_EN, KEY_LEFT_HAND, KEY_UI_GRAVITY, KEY_CHALLENGE })
            PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
        Debug.Log("[SettingsManager] 開始遊戲：設定回到預設值（Reset Settings On Start）");
    }

    // --- 恢復預設值（綁定至 Reset_Button 的 OnStrikeComplete） ---

    public void ResetToDefaults()
    {
        PlayerPrefs.SetFloat(KEY_MASTER_VOL, defaultMasterVolume);
        PlayerPrefs.SetInt(KEY_MASTER_MUTE, defaultMute ? 1 : 0);
        PlayerPrefs.SetFloat(KEY_MUSIC_VOL, defaultMusicVolume);
        PlayerPrefs.SetInt(KEY_MUSIC_MUTE, defaultMute ? 1 : 0);
        PlayerPrefs.SetFloat(KEY_SFX_VOL, defaultSFXVolume);
        PlayerPrefs.SetInt(KEY_SFX_MUTE, defaultMute ? 1 : 0);
        // PlayerPrefs.SetInt(KEY_LANG_EN, defaultUseEnglish ? 1 : 0);
        PlayerPrefs.SetInt(KEY_LEFT_HAND, defaultLeftHanded ? 1 : 0);
        PlayerPrefs.SetInt(KEY_UI_GRAVITY, defaultUIGravity ? 1 : 0);
        PlayerPrefs.SetInt(KEY_CHALLENGE, defaultChallengeMode ? 1 : 0);
        PlayerPrefs.Save();

        LoadAndApplySettings();
    }
}