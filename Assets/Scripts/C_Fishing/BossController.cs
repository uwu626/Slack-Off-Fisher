// ════════════════════════════════════════════════════════
// [C5｜魚叉與魚] BossController    資料夾：Scripts/C_Fishing
// 用途：Boss（章弒冥）的血量、出場、受傷、被打倒消失
// 掛在哪：Boss Prefab 根物件（選單 SOF > 一鍵設定 會建好 Assets/Prefab/Boss_Octopus.prefab）
// 召喚：Boss 召喚道具丟進海裡 → Projectile 呼叫 BossController.Summon()
//       → 在場景的出生點從海裡升起（場上同時只會有一隻）
//       出生點：掛 C6 BossSpawnPoint 的物件；沒有的話，找名字含「boss」+「spawn」或「出生」的物件
//       出生點太靠岸 / 在島上：自動往外挪到「Boss 邊緣離岸 shoreGap 公尺」最近的海面（Console 會印出調整後的位置）
//       都找不到出生點：自動放在玩家前方「離岸邊一小段距離」的海上
// 開發鍵 F5（A8 WeaponInventory）：DevSummon() → 場上的魚全部消失，Boss 直接出現在出生點
// 頭上有血條和名字（C9 FeedbackFX），名字跟著選單的語言切換
// 存檔：打倒後 GameSaveManager 的 bossDefeated = true
// Boss 在場時 C4 FishSpawner 不會生魚
// Boss 戰期間：PlayerHealth.waterIsLethal = true（掉海會溺死），打倒後恢復
// 打倒：沉回海裡消失，並以章弒冥（chasm）記錄到圖鑑，目前不給錢
// 目前沒有：Boss 攻擊玩家（之後做；攻擊時呼叫 PlayerHealth.Instance.TakeDamage）
// ════════════════════════════════════════════════════════
using System;
using System.Collections;
using UnityEngine;

public class BossController : MonoBehaviour, IDamageable
{
    public static BossController Active { get; private set; }
    public static event Action<BossController> OnBossSpawned;
    public static event Action<BossController> OnBossDefeated;
    /// <summary>(目前血量, 最大血量)：之後做 Boss 血條用</summary>
    public event Action<int, int> OnHealthChanged;

    [Header("血量（Boss 血量只看這裡；稀有度資料的「傳說」血量 Boss 不會用）")]
    public int maxHp = 100;
    [Tooltip("被打中時閃紅幾秒")]
    public float hitFlashTime = 0.15f;

    [Header("出場")]
    [Tooltip("從海面下多深的地方開始升起")]
    public float riseDepth = 6f;
    public float riseTime = 3f;
    [Tooltip("轉頭面向玩家的速度（度/秒），0 = 不轉")]
    public float turnSpeed = 30f;
    [Tooltip("模型正面不是 +Z 時調這裡")]
    public float facingYawOffset = 0f;

    [Header("位置")]
    [Tooltip("Boss 邊緣離岸邊多遠（公尺）：出生點太靠岸時會往外挪到這個距離")]
    public float shoreGap = 5f;
    [Tooltip("出生點太靠岸時，往外最多找多遠（公尺）")]
    public float spawnSearchRadius = 40f;
    [Tooltip("場景沒有出生點時：從玩家往前最多找多遠的海面（公尺）")]
    public float shoreSearchDistance = 60f;
    [Tooltip("Boss 根物件（腳底）在海面上方多高（公尺，負數 = 海面下）。\n" +
             "-1.84 = 跟 SampleScene 擺的一樣（臉露出水面）。太低看不到臉就調大")]
    public float rootHeightFromWater = -1.84f;

    [Header("模型清理")]
    [Tooltip("刪掉模型裡附帶的相機、燈光、AudioListener（FBX 匯入時帶進來的，會搶走玩家的畫面）")]
    public bool stripModelCameras = true;

    [Header("待機晃動")]
    public float bobHeight = 0.3f;
    public float bobSpeed = 0.8f;

    public int CurrentHp { get; private set; }
    public bool IsDead { get; private set; }

    Vector3 restPos;
    bool ready;
    Renderer[] renderers;
    MaterialPropertyBlock mpb;
    static readonly string[] ColorProps = { "baseColorFactor", "_BaseColor", "_Color" };

    // ── 召喚 ──────────────────────────────────────
    /// <param name="forceNearShore">true = 不管 BossSpawnPoint，一律放在玩家前方岸邊附近</param>
    public static bool Summon(bool forceNearShore = false)
    {
        if (Active) { Debug.Log("[Boss] Boss 已經在場上，不能再召喚"); return false; }

        var catalog = WeaponCatalog.Load();
        if (!catalog || !catalog.bossPrefab) { Debug.LogError("[Boss] WeaponCatalog 沒有設定 Boss Prefab"); return false; }

        Transform point = forceNearShore ? null : FindSpawnPoint();
        var go = Instantiate(catalog.bossPrefab, new Vector3(0f, -500f, 0f), Quaternion.identity);
        var boss = go.GetComponent<BossController>();
        if (!boss) boss = go.AddComponent<BossController>();

        if (point) boss.PlaceAtSpawnPoint(point);
        else boss.PlaceNearShore();

        Debug.Log($"[Boss] 章弒冥被召喚了！位置 {go.transform.position}");
        return true;
    }

    /// <summary>開發鍵：清掉場上的魚，Boss 出現在岸邊附近</summary>
    public static void DevSummon()
    {
        if (Active) { WeaponInventory.ShowMessage(Loc.Get("boss_already_here", "Boss 已經在場上了")); return; }
        foreach (var f in FindObjectsByType<Fish>(FindObjectsSortMode.None)) f.Vanish();
        if (Summon())
            WeaponInventory.ShowMessage(Loc.Get("dev_boss_summon", "【開發】Boss 出現了！"));
    }

    // 出生點：先找掛 BossSpawnPoint 的物件，再找名字像出生點的空物件
    static Transform FindSpawnPoint()
    {
        var sp = FindAnyObjectByType<BossSpawnPoint>();
        if (sp) return sp.transform;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            string n = t.name.ToLowerInvariant();
            if (n.Contains("boss") && (n.Contains("spawn") || n.Contains("出生") || n.Contains("point")))
                return t;
        }
        return null;
    }

    // 放在出生點；太靠岸或在島上就往外找「離岸 shoreGap 公尺」最近的海面
    void PlaceAtSpawnPoint(Transform point)
    {
        Bounds b = CalcBounds();
        Vector3 offset = b.center - transform.position;
        float radius = Mathf.Max(b.extents.x, b.extents.z);
        Vector3 want = point.position;
        Vector3 spot = want;
        bool ok = WaterFits(want, radius + shoreGap);

        if (!ok)
        {
            // 由近到遠一圈一圈找（每 1 公尺一圈，每圈 24 個方向），找到第一個合格的就用
            for (float r = 1f; r <= spawnSearchRadius && !ok; r += 1f)
                for (int i = 0; i < 24 && !ok; i++)
                {
                    float a = i * Mathf.PI * 2f / 24f;
                    Vector3 c = want + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (WaterFits(c, radius + shoreGap)) { spot = c; ok = true; }
                }
            if (ok)
                Debug.Log($"[Boss] 出生點 {want} 離岸太近（或在島上），自動挪到 {spot}。想固定位置的話，把出生點物件移到 X={spot.x:F1}、Z={spot.z:F1}");
            else
                Debug.LogWarning($"[Boss] 出生點 {want} 附近 {spawnSearchRadius} 公尺內找不到夠大的開放海面，照原位放");
        }

        transform.position = new Vector3(spot.x, SeaArea.WaterSurfaceY + rootHeightFromWater, spot.z);

        // 面向玩家（出生點的方向只在找不到玩家時使用）
        var cam = Camera.main;
        Vector3 toPlayer = cam ? Vector3.ProjectOnPlane(cam.transform.position - transform.position, Vector3.up) : Vector3.zero;
        transform.rotation = toPlayer.sqrMagnitude > 0.01f
            ? Quaternion.LookRotation(toPlayer) * Quaternion.Euler(0f, facingYawOffset, 0f)
            : point.rotation;
    }

    // 從玩家往前（找不到就往左右）走，第一個放得下 Boss 的海面 = 岸邊，再往外 shoreGap 公尺
    void PlaceNearShore()
    {
        Bounds b = CalcBounds();
        Vector3 offset = b.center - transform.position;
        float radius = Mathf.Max(b.extents.x, b.extents.z);
        var cam = Camera.main;
        Vector3 origin = cam ? cam.transform.position : Vector3.zero;
        Vector3 fwd = cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : Vector3.forward;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        fwd.Normalize();

        Vector3 spot = origin + fwd * (15f + radius);
        bool found = false;
        for (int i = 0; i < 12 && !found; i++)
        {
            float ang = i == 0 ? 0f : ((i + 1) / 2) * 30f * (i % 2 == 1 ? 1f : -1f);
            Vector3 dir = Quaternion.Euler(0f, ang, 0f) * fwd;
            for (float d = 1f; d <= shoreSearchDistance; d += 0.5f)
            {
                if (!WaterFits(origin + dir * d, radius)) continue;
                Vector3 s = origin + dir * (d + shoreGap);   // d 已經是「Boss 剛好塞得下」的位置
                if (WaterFits(s, radius)) { spot = s; found = true; }
                break;
            }
        }
        if (!found) Debug.LogWarning("[Boss] 找不到岸邊附近的開放海面，放在玩家前方 15 公尺");

        transform.position = new Vector3(spot.x, SeaArea.WaterSurfaceY + rootHeightFromWater, spot.z);
        Vector3 toPlayer = Vector3.ProjectOnPlane(origin - transform.position, Vector3.up);
        if (toPlayer.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(toPlayer) * Quaternion.Euler(0f, facingYawOffset, 0f);
    }

    // 水面下這個位置放得下半徑 radius 的 Boss（下面有夠深的海、旁邊沒有島）
    static bool WaterFits(Vector3 p, float radius)
    {
        var c = new Vector3(p.x, SeaArea.WaterSurfaceY - 1.2f, p.z);
        return SeaArea.IsOpenWater(c, new Vector3(radius, 1f, radius), 0.2f);
    }

    Bounds CalcBounds()
    {
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(transform.position, Vector3.one * 3f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    void Awake()
    {
        Active = this;
        CurrentHp = maxHp;
        if (stripModelCameras) StripModelExtras();
        renderers = GetComponentsInChildren<Renderer>();
    }

    // Boss 模型（FBX）裡帶了相機：生出來的瞬間它會蓋掉玩家的頭盔畫面，視角就卡住不動
    // 在第一次畫面渲染前把它們刪掉
    void StripModelExtras()
    {
        int n = 0;
        foreach (var c in GetComponentsInChildren<Camera>(true)) { c.enabled = false; Destroy(c); n++; }
        foreach (var a in GetComponentsInChildren<AudioListener>(true)) { Destroy(a); n++; }
        foreach (var l in GetComponentsInChildren<Light>(true)) { l.enabled = false; n++; }
        if (n > 0) Debug.LogWarning($"[Boss] 模型裡附帶了 {n} 個相機 / 燈光 / AudioListener，已移除（不然會搶走玩家視角）");
    }

    void Start()
    {
        restPos = transform.position;
        if (PlayerHealth.Instance) PlayerHealth.Instance.waterIsLethal = true;
        OnBossSpawned?.Invoke(this);
        OnHealthChanged?.Invoke(CurrentHp, maxHp);
        StartCoroutine(Rise());

        Bounds b = CalcBounds();
        float top = b.max.y - transform.position.y;   // 頭頂比根物件高多少（血條放這上面）
        hpBar = FeedbackFX.CreateBossBar(this, top, Mathf.Max(b.size.x, b.size.z));
    }

    WorldHealthBar hpBar;

    void OnDestroy()
    {
        if (Active == this)
        {
            Active = null;
            if (PlayerHealth.Instance) PlayerHealth.Instance.waterIsLethal = false;
        }
    }

    IEnumerator Rise()
    {
        Vector3 from = restPos - Vector3.up * riseDepth;
        transform.position = from;
        for (float t = 0f; t < 1f; t += Time.deltaTime / riseTime)
        {
            transform.position = Vector3.Lerp(from, restPos, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        transform.position = restPos;
        ready = true;
    }

    void Update()
    {
        if (IsDead || !ready) return;

        // 上下晃
        transform.position = restPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed * Mathf.PI * 2f) * bobHeight);

        // 慢慢轉向玩家
        var cam = Camera.main;
        if (cam && turnSpeed > 0f)
        {
            Vector3 to = Vector3.ProjectOnPlane(cam.transform.position - transform.position, Vector3.up);
            if (to.sqrMagnitude > 0.01f)
            {
                Quaternion want = Quaternion.LookRotation(to) * Quaternion.Euler(0f, facingYawOffset, 0f);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, want, turnSpeed * Time.deltaTime);
            }
        }
    }

    // ── 受傷 ──────────────────────────────────────
    public void TakeDamage(int amount)
    {
        if (IsDead || amount <= 0) return;
        CurrentHp = Mathf.Max(0, CurrentHp - amount);
        Debug.Log($"[Boss] 受到 {amount} 傷害，剩 {CurrentHp}/{maxHp}");
        OnHealthChanged?.Invoke(CurrentHp, maxHp);

        if (CurrentHp <= 0) StartCoroutine(Die());
        else StartCoroutine(Flash());
    }

    IEnumerator Flash()
    {
        SetTint(true);
        yield return new WaitForSeconds(hitFlashTime);
        if (!IsDead) SetTint(false);
    }

    IEnumerator Die()
    {
        IsDead = true;
        Debug.Log("[Boss] 章弒冥被打倒了！");
        foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        if (PlayerHealth.Instance) PlayerHealth.Instance.waterIsLethal = false;
        OnBossDefeated?.Invoke(this);
        if (GameSaveManager.Instance) GameSaveManager.Instance.Data.bossDefeated = true;

        // 記錄到圖鑑（章弒冥 1000~1533kg）；獎勵倍率目前是 0，之後要給錢改 FishData 的倍率
        var catalog = WeaponCatalog.Load();
        if (catalog && catalog.bossSpecies) FishEvents.RaiseCaught(catalog.bossSpecies);

        // 沉回海裡後消失
        Vector3 from = transform.position;
        Vector3 to = from - Vector3.up * riseDepth;
        for (float t = 0f; t < 1f; t += Time.deltaTime / riseTime)
        {
            transform.position = Vector3.Lerp(from, to, t * t);
            yield return null;
        }
        Destroy(gameObject);
    }

    void SetTint(bool red)
    {
        if (renderers == null) return;
        mpb ??= new MaterialPropertyBlock();
        foreach (var r in renderers)
        {
            if (!r) continue;
            if (!red) { r.SetPropertyBlock(null); continue; }
            var mat = r.sharedMaterial;
            if (!mat) continue;
            foreach (var p in ColorProps)
            {
                if (!mat.HasProperty(p)) continue;
                mpb.Clear();
                mpb.SetColor(p, Color.red);
                r.SetPropertyBlock(mpb);
                break;
            }
        }
    }
}
