// ════════════════════════════════════════════════════════
// [A5｜全域管理] BgmManager    資料夾：Scripts/A_Global
// 用途：背景音樂切換。Boss 出現 → 預設 BGM 淡出、戰鬥 BGM 淡入；
//       Boss 被打倒 → 戰鬥 BGM 淡出、預設 BGM 淡入（從剛剛停的地方接著播）
// 掛在哪：場景裡的「BGM」物件（跟原本的 AudioSource 放在一起）
// 怎麼觸發：聽 C5 BossController 的 OnBossSpawned / OnBossDefeated 事件，
//           Boss 召喚道具丟進海裡 → Summon() → Boss 出場就會自動切換，F5 / F6 開發鍵也會切
// 音量：沿用 AudioSource 原本的 Volume 當「滿音量」，玩家設定的音樂音量照樣由 AudioMixer 控制
// ════════════════════════════════════════════════════════
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class BgmManager : MonoBehaviour
{
    [Header("音樂")]
    [Tooltip("平常的 BGM，空白 = 用 AudioSource 上原本的 Clip")]
    public AudioClip defaultBgm;
    [Tooltip("Boss 戰的 BGM")]
    public AudioClip battleBgm;

    [Header("淡入淡出（秒）")]
    [Tooltip("Boss 出現時，預設 BGM 淡出要幾秒")]
    public float fadeOutToBattle = 1.5f;
    [Tooltip("戰鬥 BGM 淡入要幾秒")]
    public float fadeInBattle = 1f;
    [Tooltip("Boss 被打倒後，戰鬥 BGM 緩緩淡出要幾秒")]
    public float fadeOutAfterWin = 3f;
    [Tooltip("打倒 Boss 後，安靜幾秒再回到預設 BGM")]
    public float silenceAfterWin = 1f;
    [Tooltip("預設 BGM 淡回來要幾秒")]
    public float fadeInDefault = 2f;

    [Header("其他")]
    [Tooltip("勾選 = 回到預設 BGM 時從剛剛停的地方接著播；不勾 = 從頭播")]
    public bool resumeDefaultPosition = true;

    AudioSource source;
    float fullVolume;
    float defaultTime;
    bool inBattle;
    Coroutine fading;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        fullVolume = source.volume;
        if (!defaultBgm) defaultBgm = source.clip;
    }

    void OnEnable()
    {
        BossController.OnBossSpawned += HandleBossSpawned;
        BossController.OnBossDefeated += HandleBossDefeated;
    }

    void OnDisable()
    {
        BossController.OnBossSpawned -= HandleBossSpawned;
        BossController.OnBossDefeated -= HandleBossDefeated;
    }

    void Update()
    {
        // 保險：Boss 不是被打倒而是直接消失（例如被刪掉）時，也要回到預設 BGM
        if (inBattle && fading == null && !BossController.Active)
            HandleBossDefeated(null);
    }

    void HandleBossSpawned(BossController boss)
    {
        if (inBattle || !battleBgm) return;
        inBattle = true;
        if (source.clip == defaultBgm) defaultTime = source.time;
        Switch(battleBgm, fadeOutToBattle, 0f, fadeInBattle, 0f);
    }

    void HandleBossDefeated(BossController boss)
    {
        if (!inBattle) return;
        inBattle = false;
        float startAt = resumeDefaultPosition ? defaultTime : 0f;
        Switch(defaultBgm, fadeOutAfterWin, silenceAfterWin, fadeInDefault, startAt);
    }

    void Switch(AudioClip next, float fadeOut, float silence, float fadeIn, float startTime)
    {
        if (fading != null) StopCoroutine(fading);
        fading = StartCoroutine(SwitchRoutine(next, fadeOut, silence, fadeIn, startTime));
    }

    IEnumerator SwitchRoutine(AudioClip next, float fadeOut, float silence, float fadeIn, float startTime)
    {
        // 1. 目前的音樂淡出
        yield return Fade(source.volume, 0f, fadeOut);
        source.Stop();

        // 2. 中間留白
        if (silence > 0f) yield return new WaitForSecondsRealtime(silence);

        // 3. 換歌、淡入
        source.clip = next;
        if (next)
        {
            source.time = Mathf.Clamp(startTime, 0f, Mathf.Max(0f, next.length - 0.1f));
            source.Play();
            yield return Fade(0f, fullVolume, fadeIn);
        }
        fading = null;
    }

    IEnumerator Fade(float from, float to, float duration)
    {
        if (duration <= 0f) { source.volume = to; yield break; }
        for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / duration)
        {
            source.volume = Mathf.Lerp(from, to, t);
            yield return null;
        }
        source.volume = to;
    }
}
