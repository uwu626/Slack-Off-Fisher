// ════════════════════════════════════════════════════════
// [A5b｜全域管理] SfxManager    資料夾：Scripts/A_Global
// 用途：遊戲事件音效。只「聽」別的腳本發出的事件，不用改動其他人的程式
// 掛在哪：場景裡建一個空物件（例如叫 SFX），加上這支腳本
// 目前接好的事件（欄位留空 = 那個事件不播音效）：
//   買東西：GameSaveManager.OnMoneyChanged 金錢變少（商店 TryBuy 扣錢）
//   拿到錢：GameSaveManager.OnMoneyChanged 金錢變多（捕魚入帳、開發鍵加錢）
//   捕到魚：FishEvents.OnFishCaught
//   Boss 出現 / 被打倒：BossController.OnBossSpawned / OnBossDefeated
//   玩家受傷 / 死亡：PlayerHealth.OnDamaged / OnDied
//   投擲武器：Projectile.OnLaunched（魚叉、三叉戟、漁網、炸彈、召喚道具都算）
//   炸彈爆炸：Projectile.OnBombExploded（水裡、島上都算）；3D 音效，依距離、方位、音速延遲
// 讀檔、重置存檔造成的金錢變動不會播音效
// 其他腳本想播音效：SfxManager.Play(clip) 或 SfxManager.Play(clip, 音量)
// ════════════════════════════════════════════════════════
using UnityEngine;
using UnityEngine.Audio;

public class SfxManager : MonoBehaviour
{
    public static SfxManager Instance { get; private set; }

    [Header("輸出")]
    [Tooltip("拖 Main_Mixer 的 SFX 群組，音效才會跟設定頁的音效音量走；留空也能播")]
    public AudioMixerGroup output;

    [Header("商店 / 金錢")]
    [Tooltip("買東西（金錢變少）時播放，拖 Sounds/MONEY SOUND EFFECT !!.mp3")]
    public AudioClip buySound;
    [Range(0f, 1f)] public float buyVolume = 1f;
    [Tooltip("拿到錢（金錢變多）時播放，留空 = 不播")]
    public AudioClip earnMoneySound;
    [Range(0f, 1f)] public float earnMoneyVolume = 0.7f;

    [Header("捕魚")]
    [Tooltip("每次捕到魚播放，留空 = 不播")]
    public AudioClip fishCaughtSound;
    [Range(0f, 1f)] public float fishCaughtVolume = 1f;

    [Header("武器")]
    [Tooltip("每次丟出武器時播放")]
    public AudioClip throwSound;
    [Range(0f, 1f)] public float throwVolume = 1f;
    [Tooltip("投擲聲音高隨機變化幅度（0.1 = 0.9~1.1 倍），連續丟比較不會聽起來一模一樣")]
    [Range(0f, 0.3f)] public float throwPitchRandom = 0.1f;
    [Tooltip("炸彈爆炸時播放")]
    public AudioClip bombExplodeSound;
    [Range(0f, 1f)] public float bombExplodeVolume = 1f;
    [Tooltip("炸彈在水裡爆炸時的音量倍率（水裡聽起來比較悶，可調小）")]
    [Range(0f, 1f)] public float underwaterExplodeVolumeScale = 0.8f;

    [Header("爆炸聲 3D（依距離、方位）")]
    [Tooltip("勾選 = 爆炸聲從爆炸的位置發出：越遠越小聲、在左邊就從左耳聽到；不勾 = 不管多遠都一樣大聲")]
    public bool explode3D = true;
    [Tooltip("這個距離（公尺）以內都是最大聲")]
    public float explodeMinDistance = 6f;
    [Tooltip("超過這個距離（公尺）就不會再變小聲")]
    public float explodeMaxDistance = 150f;
    [Tooltip("模擬音速：先看到爆炸，隔一下才聽到（340 公尺/秒，50 公尺外約晚 0.15 秒）")]
    public bool speedOfSoundDelay = true;
    [Tooltip("水裡爆炸時把高音濾掉，聽起來比較悶（Hz，越小越悶）")]
    [Range(300f, 22000f)] public float underwaterCutoff = 1200f;

    [Header("Boss")]
    public AudioClip bossSpawnSound;
    [Range(0f, 1f)] public float bossSpawnVolume = 1f;
    public AudioClip bossDefeatedSound;
    [Range(0f, 1f)] public float bossDefeatedVolume = 1f;

    [Header("玩家")]
    public AudioClip playerHurtSound;
    [Range(0f, 1f)] public float playerHurtVolume = 1f;
    public AudioClip playerDiedSound;
    [Range(0f, 1f)] public float playerDiedVolume = 1f;

    AudioSource source;
    AudioSource throwSource;   // 投擲聲獨立一個，才能隨機改音高、不影響其他音效
    int lastMoney;
    bool moneyKnown;
    PlayerHealth subscribedHealth;

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this); return; }
        Instance = this;

        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;   // 2D 音效，不受距離影響
        source.outputAudioMixerGroup = output;

        throwSource = gameObject.AddComponent<AudioSource>();
        throwSource.playOnAwake = false;
        throwSource.spatialBlend = 0f;
        throwSource.outputAudioMixerGroup = output;
    }

    void OnEnable()
    {
        GameSaveManager.OnDataLoaded += HandleDataLoaded;
        GameSaveManager.OnMoneyChanged += HandleMoneyChanged;
        FishEvents.OnFishCaught += HandleFishCaught;
        BossController.OnBossSpawned += HandleBossSpawned;
        BossController.OnBossDefeated += HandleBossDefeated;
        Projectile.OnLaunched += HandleLaunched;
        Projectile.OnBombExploded += HandleBombExploded;
    }

    void OnDisable()
    {
        GameSaveManager.OnDataLoaded -= HandleDataLoaded;
        GameSaveManager.OnMoneyChanged -= HandleMoneyChanged;
        FishEvents.OnFishCaught -= HandleFishCaught;
        BossController.OnBossSpawned -= HandleBossSpawned;
        BossController.OnBossDefeated -= HandleBossDefeated;
        Projectile.OnLaunched -= HandleLaunched;
        Projectile.OnBombExploded -= HandleBombExploded;
        UnsubscribeHealth();
    }

    void Start()
    {
        // 先記下現在的錢，之後的變動才知道是變多還是變少
        if (GameSaveManager.Instance)
        {
            lastMoney = GameSaveManager.Instance.Data.playerMoney;
            moneyKnown = true;
        }
    }

    void Update()
    {
        // PlayerHealth 可能比這支晚出現，或玩家物件被換掉，所以每幀確認一下
        if (PlayerHealth.Instance != subscribedHealth)
        {
            UnsubscribeHealth();
            subscribedHealth = PlayerHealth.Instance;
            if (subscribedHealth)
            {
                subscribedHealth.OnDamaged += HandlePlayerDamaged;
                subscribedHealth.OnDied += HandlePlayerDied;
            }
        }
    }

    void UnsubscribeHealth()
    {
        if (!subscribedHealth) return;
        subscribedHealth.OnDamaged -= HandlePlayerDamaged;
        subscribedHealth.OnDied -= HandlePlayerDied;
        subscribedHealth = null;
    }

    // ── 事件 ──────────────────────────────────────

    void HandleDataLoaded()
    {
        // 讀檔 / 重置存檔：下一次金錢變動只更新數字，不播音效
        moneyKnown = false;
    }

    void HandleMoneyChanged(int money)
    {
        if (moneyKnown)
        {
            if (money < lastMoney) Play(buySound, buyVolume);
            else if (money > lastMoney) Play(earnMoneySound, earnMoneyVolume);
        }
        lastMoney = money;
        moneyKnown = true;
    }

    void HandleFishCaught(FishData fish) => Play(fishCaughtSound, fishCaughtVolume);
    void HandleBossSpawned(BossController boss) => Play(bossSpawnSound, bossSpawnVolume);
    void HandleBossDefeated(BossController boss) => Play(bossDefeatedSound, bossDefeatedVolume);
    void HandlePlayerDamaged(float amount) => Play(playerHurtSound, playerHurtVolume);
    void HandlePlayerDied(string reason) => Play(playerDiedSound, playerDiedVolume);

    void HandleLaunched(ToolData tool, Vector3 position)
    {
        if (!throwSound) return;
        throwSource.outputAudioMixerGroup = output;
        throwSource.pitch = 1f + Random.Range(-throwPitchRandom, throwPitchRandom);
        throwSource.PlayOneShot(throwSound, throwVolume);
    }

    void HandleBombExploded(ToolData tool, Vector3 position, bool inWater)
    {
        float volume = bombExplodeVolume * (inWater ? underwaterExplodeVolumeScale : 1f);
        if (!explode3D) { Play(bombExplodeSound, volume); return; }
        if (bombExplodeSound) StartCoroutine(PlayExplosionAt(position, inWater, volume));
    }

    // 在爆炸位置放一個暫時的 3D 音源，播完自己刪掉
    System.Collections.IEnumerator PlayExplosionAt(Vector3 position, bool inWater, float volume)
    {
        var cam = Camera.main;
        if (speedOfSoundDelay && cam)
        {
            float delay = Vector3.Distance(cam.transform.position, position) / 340f;
            if (delay > 0.01f) yield return new WaitForSeconds(delay);
        }

        var go = new GameObject("BombExplosionSFX");
        go.transform.position = position;
        var a = go.AddComponent<AudioSource>();
        a.clip = bombExplodeSound;
        a.volume = volume;
        a.outputAudioMixerGroup = output;
        a.spatialBlend = 1f;                                  // 完全 3D：方位決定左右耳
        a.rolloffMode = AudioRolloffMode.Logarithmic;         // 跟真實世界一樣，近的時候衰減很快、遠了慢慢變小
        a.minDistance = Mathf.Max(0.1f, explodeMinDistance);
        a.maxDistance = Mathf.Max(a.minDistance + 1f, explodeMaxDistance);
        a.dopplerLevel = 0f;                                  // 爆炸不會動，不要都卜勒效應
        a.spread = 60f;                                       // 爆炸聲比較「寬」，近距離不會只從一邊耳朵出來
        a.playOnAwake = false;
        if (inWater)
        {
            var lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = underwaterCutoff;
        }
        a.Play();
        Destroy(go, bombExplodeSound.length + 0.2f);
    }

    // ── 給其他腳本用 ──────────────────────────────

    /// <summary>播一個 2D 音效（不會切掉正在播的其他音效）</summary>
    public static void Play(AudioClip clip, float volume = 1f)
    {
        if (!clip || !Instance) return;
        Instance.source.outputAudioMixerGroup = Instance.output;
        Instance.source.PlayOneShot(clip, volume);
    }
}
