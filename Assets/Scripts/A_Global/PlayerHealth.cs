// ════════════════════════════════════════════════════════
// [A6｜玩家狀態] PlayerHealth    資料夾：Scripts/A_Global
// 用途：玩家血量、受傷、死亡、重生
//   - 掉進海裡（腳低於海面 drownDepth 公尺）：
//       平常（waterIsLethal = false）→ 畫面變黑、傳回小屋前，不扣血、不顯示死亡畫面
//       Boss 戰（waterIsLethal = true）→ 直接溺死
//     Boss 戰開始時：PlayerHealth.Instance.waterIsLethal = true;  結束時改回 false
//   - Boss 攻擊：呼叫 PlayerHealth.Instance.TakeDamage(傷害, "Boss")
//   - 死亡 → 鎖住移動與投擲 → 顯示死亡畫面倒數 → 畫面變黑 → 傳送到重生點、補滿血 → 短暫無敵
// 掛在哪：XR Interaction Setup > XR Origin (XR Rig)（和 PlayerMovementTuner 同一個物件）
// 上游：Boss / 陷阱等呼叫 TakeDamage、Kill
// 下游：A5 PlayerMovementTuner（鎖移動、傳送）、C1 ThrowController（鎖投擲）、
//       B DeathScreenUI（畫面，沒放的話會自動生成）、A7 PlayerRespawnPoint（重生點）、B PlayerHUD（血條）
// 存檔：目前血量寫進 GameSaveManager（playerHealth），下次開始會還原（Reset Progress On Start 有勾就不會）
// ════════════════════════════════════════════════════════
using System;
using System.Collections;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerHealth : MonoBehaviour
{
    public static PlayerHealth Instance { get; private set; }

    [Header("血量")]
    public float maxHealth = 100f;
    [Tooltip("重生後幾秒內不會受傷")]
    public float invincibleAfterRespawn = 2f;

    [Header("掉進海裡")]
    public bool enableDrowning = true;
    [Tooltip("勾選 = 掉海直接溺死（Boss 戰用）；不勾 = 只傳回小屋前（平常捕魚，符合 GDD 無懲罰設計）")]
    public bool waterIsLethal = false;
    [Tooltip("腳低於海面多少公尺就算溺水（太小會在岸邊誤判）")]
    public float drownDepth = 0.3f;

    [Header("重生")]
    [Tooltip("留空會自動找場景裡的 PlayerRespawnPoint；再找不到就用開場位置")]
    public Transform respawnPoint;
    [Tooltip("死亡畫面停留幾秒後重生")]
    public float respawnDelay = 3f;

    [Header("參照（留空會自動找）")]
    public PlayerMovementTuner movement;
    public ThrowController throwController;
    public DeathScreenUI deathScreen;
    [Tooltip("左下角血條在 B PlayerHUD（外觀、位置在那裡調）")]
    public PlayerHUD hud;

    [Header("存檔")]
    [Tooltip("開始遊戲時照存檔還原血量")]
    public bool restoreHealthFromSave = true;

    [Header("除錯")]
    public bool verboseLog = true;

    public float CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }
    /// <summary>死亡中或正在被傳回岸上：這段期間不受傷、不重複觸發</summary>
    public bool IsBusy => IsDead || isReturning;
    public bool IsInvincible => Time.time < invincibleUntil;

    /// <summary>(目前血量, 最大血量)：做血條 UI 時訂閱這個</summary>
    public event Action<float, float> OnHealthChanged;
    /// <summary>受傷量（不含致死那一下以外的資訊）</summary>
    public event Action<float> OnDamaged;
    /// <summary>死亡原因，例如「溺水」「Boss」</summary>
    public event Action<string> OnDied;
    public event Action OnRespawned;

    float invincibleUntil;
    bool isReturning;
    Vector3 fallbackSpawnPos;
    Quaternion fallbackSpawnRot;

    void Awake()
    {
        Instance = this;
        if (!movement) movement = GetComponent<PlayerMovementTuner>();
        if (!throwController) throwController = GetComponentInChildren<ThrowController>(true);
        CurrentHealth = maxHealth;
    }

    void Start()
    {
        fallbackSpawnPos = transform.position;
        fallbackSpawnRot = transform.rotation;

        if (!respawnPoint)
        {
            var p = FindAnyObjectByType<PlayerRespawnPoint>();
            if (p) respawnPoint = p.transform;
            else Debug.LogWarning("[Health] 場景裡沒有 PlayerRespawnPoint，死亡後會回到開場位置");
        }
        if (!deathScreen) deathScreen = DeathScreenUI.CreateDefault();
        if (!hud) hud = PlayerHUD.Instance;
        if (hud) hud.BindHealth(this);

        var save = GameSaveManager.Instance;
        if (restoreHealthFromSave && save && save.Data.playerHealth > 0f)
            CurrentHealth = Mathf.Min(maxHealth, save.Data.playerHealth);
        OnHealthChanged += SaveHealth;

        if (respawnPoint && respawnPoint.position.y < SeaArea.WaterSurfaceY - drownDepth)
            Debug.LogError("[Health] 重生點在海面以下，重生後會立刻又溺死！請把 PlayerRespawnPoint 往上移");

        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }

    void OnDestroy()
    {
        OnHealthChanged -= SaveHealth;
        if (Instance == this) Instance = null;
    }

    // 血量變動就寫進存檔（死亡中的 0 不存，重生後會補滿再存）
    void SaveHealth(float current, float max)
    {
        var save = GameSaveManager.Instance;
        if (save && !IsDead) save.Data.playerHealth = current;
    }

    void Update()
    {
        if (IsBusy || !enableDrowning) return;
        // transform.position 是 Rig 的地板高度 = 玩家的腳
        if (transform.position.y < SeaArea.WaterSurfaceY - drownDepth)
        {
            if (waterIsLethal) Kill("溺水");
            else StartCoroutine(ReturnToShoreRoutine());
        }
    }

    /// <summary>受到傷害。Boss 攻擊命中時呼叫。</summary>
    public void TakeDamage(float amount, string source = "")
    {
        if (IsBusy || IsInvincible || amount <= 0f) return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        Log($"受到 {amount} 傷害（來源：{source}），剩 {CurrentHealth}/{maxHealth}");
        OnDamaged?.Invoke(amount);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        if (deathScreen) deathScreen.FlashDamage();

        if (CurrentHealth <= 0f) Kill(string.IsNullOrEmpty(source) ? "受到致命傷害" : source);
    }

    public void Heal(float amount)
    {
        if (IsBusy || amount <= 0f) return;
        CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
    }

    /// <summary>直接死亡（溺水、掉出地圖、即死攻擊）。無敵時間也擋不住。</summary>
    public void Kill(string reason)
    {
        if (IsBusy) return;
        StartCoroutine(DeathRoutine(reason));
    }

    IEnumerator DeathRoutine(string reason)
    {
        IsDead = true;
        CurrentHealth = 0f;
        Log($"死亡：{reason}");
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        OnDied?.Invoke(reason);

        LockControls(true);

        // 死亡畫面倒數
        if (deathScreen) deathScreen.ShowDeath(DeathMessage(reason));
        for (float t = respawnDelay; t > 0f; t -= Time.deltaTime)
        {
            if (deathScreen) deathScreen.SetCountdown(Mathf.CeilToInt(t));
            yield return null;
        }

        // 全黑之後才傳送，避免玩家看到瞬移（VR 很容易暈）
        if (deathScreen) yield return deathScreen.FadeToBlack();

        TeleportToRespawn();

        CurrentHealth = maxHealth;
        invincibleUntil = Time.time + invincibleAfterRespawn;
        IsDead = false;
        LockControls(false);

        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        OnRespawned?.Invoke();
        Log("重生完成");

        if (deathScreen) yield return deathScreen.FadeIn();
    }

    // 平常掉海：不扣血，只是黑畫面傳回小屋前
    IEnumerator ReturnToShoreRoutine()
    {
        isReturning = true;
        Log("掉進海裡 → 傳回小屋前（不扣血）");
        LockControls(true);

        if (deathScreen) yield return deathScreen.FadeToBlack();
        TeleportToRespawn();
        isReturning = false;
        LockControls(false);
        if (deathScreen) yield return deathScreen.FadeIn();
    }

    void TeleportToRespawn()
    {
        Vector3 pos = respawnPoint ? respawnPoint.position : fallbackSpawnPos;
        Quaternion rot = respawnPoint ? respawnPoint.rotation : fallbackSpawnRot;
        if (movement) movement.TeleportTo(pos, rot);
        else transform.SetPositionAndRotation(pos, rot);
    }

    void LockControls(bool locked)
    {
        if (movement) movement.ControlsLocked = locked;
        if (!throwController) return;
        if (locked)
        {
            throwController.ForceCancelAim();
            throwController.InputEnabled = false;
        }
        else
        {
            throwController.InputEnabled = GameManager.Instance == null || GameManager.Instance.IsFishing;
        }
    }

    static string DeathMessage(string reason) => reason switch
    {
        "溺水" => Loc.Get("death_drowned", "你溺水了"),
        _ => Loc.Get("death_down", "你倒下了"),
    };

    [ContextMenu("測試：受到 30 傷害")]
    void DebugDamage() => TakeDamage(30f, "測試");

    [ContextMenu("測試：掉海（依 waterIsLethal 決定溺死或傳回）")]
    void DebugFallInWater()
    {
        if (waterIsLethal) Kill("溺水");
        else if (!IsBusy) StartCoroutine(ReturnToShoreRoutine());
    }

    [ContextMenu("測試：直接死亡")]
    void DebugKill() => Kill("測試");

    void Log(string msg)
    {
        if (verboseLog) Debug.Log($"[Health] {msg}");
    }
}
