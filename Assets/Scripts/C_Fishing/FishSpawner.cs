// ════════════════════════════════════════════════════════
// [C4｜魚叉與魚] FishSpawner    資料夾：Scripts/C_Fishing
// 用途：自動生魚、補魚。依玩家「已擁有的武器」決定生魚階段與稀有度機率
// 掛在哪：場景裡的 FishSpawner 空物件，物件位置 = 生魚範圍中心（放在水面上）
// 上游：A8 WeaponInventory（目前階段）、D3 FishDatabase（魚種與稀有度資料）
// 下游：C3 Fish（Init、訂閱 OnKilled / OnDespawned）
//
// 階段（照武器解鎖順序判斷）：
//   1. 只有魚叉                 → 普通 100%
//   2. 有三叉戟、沒有漁網       → 普通 80%、稀有 20%
//   3. 有漁網、沒有炸彈         → 普通 70%、稀有 25%、史詩 5%
//   4. 全部武器                 → 普通 60%、稀有 30%、史詩 10%
// 抽到稀有度之後，同稀有度的魚種平分機率
// 生成位置：以本物件為中心、半徑 Sea Spawn Radius 的圓內隨機挑點，
//   魚整隻沉在水面下（頭頂離水面 surfaceMargin），並用 C7 SeaArea 檢查：
//   不能在島或碼頭上、不能穿進海底或島的側面、下面要有海底。試 maxTries 次都不行就這次不生
// ════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using UnityEngine;

public class FishSpawner : MonoBehaviour
{
    [Serializable]
    public class SpawnStage
    {
        public string note;
        [Range(0, 100)] public float common;
        [Range(0, 100)] public float rare;
        [Range(0, 100)] public float epic;
        public SpawnStage(string note, float c, float r, float e) { this.note = note; common = c; rare = r; epic = e; }
    }

    [Header("資料")]
    public FishDatabase database;
    public Fish fishPrefab;                  // 只掛 Fish 元件的空物件 Prefab

    [Header("生成規則")]
    public int maxFish = 5;                  // 場上最多幾條魚
    [Tooltip("全部魚的游速倍率：1 = RarityData 原本的速度（普通 1.5 / 稀有 1.2 / 史詩 1 / BOSS 0.8 m/s），0.5 = 一半")]
    [Range(0f, 2f)] public float swimSpeedMultiplier = 0.5f;
    [Tooltip("挑戰模式場上最多幾條魚")]
    public int challengeMaxFish = 8;
    int MaxFish => SettingsManager.IsChallengeMode ? Mathf.Min(maxFish, challengeMaxFish) : maxFish;
    public float spawnInterval = 2f;         // 每隔幾秒檢查一次要不要補魚
    [Tooltip("場上的魚少於這個比例時（開場、Boss 戰結束後海裡是空的），改用下面的快速間隔補魚，不用等很久")]
    [Range(0f, 1f)] public float fastFillBelow = 0.5f;
    [Tooltip("快速補魚的間隔（秒）")]
    public float fastFillInterval = 0.25f;
    [Tooltip("生成半徑（公尺）。原本是 4，現在 3 倍 = 12")]
    public float seaSpawnRadius = 12f;
    [Tooltip("魚的頭頂離水面多深（公尺）")]
    public float surfaceMargin = 0.15f;
    [Tooltip("找合格位置最多試幾次")]
    public int maxTries = 20;

    [Header("生魚階段（百分比，三格加起來 100）")]
    public SpawnStage[] stages =
    {
        new("第一階段：只有魚叉",            100, 0, 0),
        new("第二階段：有三叉戟",            80, 20, 0),
        new("第三階段：有漁網",              70, 25, 5),
        new("第四階段：全部武器（含炸彈）",  60, 30, 10),
    };

    [Header("除錯")]
    [Tooltip("0 = 依武器自動判斷；1~4 = 強制使用該階段（測試用）")]
    [Range(0, 4)] public int forceStage = 0;

    readonly List<Fish> alive = new();
    float timer;
    int lastLoggedStage = -1;

    public int CurrentStage
    {
        get
        {
            if (forceStage > 0) return forceStage;
            var inv = WeaponInventory.Instance;
            return inv ? inv.SpawnStage : 1;
        }
    }

    void Update()
    {
        if (BossController.Active) { timer = 0f; return; }   // Boss 戰期間不生魚
        alive.RemoveAll(f => f == null || f.IsDead);
        bool lowOnFish = alive.Count < MaxFish * fastFillBelow;
        timer += Time.deltaTime;
        if (timer < (lowOnFish ? fastFillInterval : spawnInterval)) return;
        timer = 0f;

        if (alive.Count < MaxFish) SpawnOne();
    }

    Rarity RollRarityForStage(int stage)
    {
        var s = stages[Mathf.Clamp(stage, 1, stages.Length) - 1];
        float total = s.common + s.rare + s.epic;
        if (total <= 0f) return Rarity.Common;
        float pick = UnityEngine.Random.Range(0f, total);
        if (pick < s.common) return Rarity.Common;
        if (pick < s.common + s.rare) return Rarity.Rare;
        return Rarity.Epic;
    }

    void SpawnOne()
    {
        if (!database || !fishPrefab) { Debug.LogWarning("[Spawner] 沒有設定 Database 或 Fish Prefab"); return; }

        int stage = CurrentStage;
        if (stage != lastLoggedStage)
        {
            lastLoggedStage = stage;
            Debug.Log($"[Spawner] 生魚階段 → {stage}（{stages[Mathf.Clamp(stage, 1, stages.Length) - 1].note}）");
        }

        Rarity rarityEnum = RollRarityForStage(stage);
        RarityData rarity = database.GetRarityData(rarityEnum);
        FishData species = database.RollSpeciesForSpawn(rarityEnum);
        if (!rarity || !species)
        {
            Debug.LogWarning($"[Spawner] {rarityEnum} 缺少 RarityData 或魚種資料，改生普通魚");
            rarityEnum = Rarity.Common;
            rarity = database.GetRarityData(Rarity.Common);
            species = database.RollSpeciesForSpawn(Rarity.Common);
            if (!rarity) return;
        }

        // 先生出來（才知道這隻魚多大），再找合格的位置放
        Fish fish = Instantiate(fishPrefab, transform.position, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
        fish.database = database;
        fish.Init(rarity, species);
        fish.speedMultiplier = swimSpeedMultiplier;

        Vector3 half = fish.BodyHalfExtents;
        float centerY = SeaArea.WaterSurfaceY - surfaceMargin - half.y;
        bool placed = false;
        for (int i = 0; i < maxTries && !placed; i++)
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * seaSpawnRadius;
            Vector3 center = new Vector3(transform.position.x + r.x, centerY, transform.position.z + r.y);
            if (!SeaArea.IsOpenWater(center, half)) continue;
            fish.SetHome(center - Vector3.up * fish.BodyCenterOffsetY);
            placed = true;
        }
        if (!placed)
        {
            Debug.LogWarning($"[Spawner] {(species ? species.displayName : rarityEnum.ToString())} 找不到合格的海面位置（試了 {maxTries} 次），這次不生。" +
                             "若一直出現：把 FishSpawner 移到離島遠一點的海上，或確認海底有 Collider");
            Destroy(fish.gameObject);
            return;
        }

        alive.Add(fish);
        fish.OnKilled += Remove;
        fish.OnDespawned += Remove;

        Debug.Log($"[Spawner] 生成 {(species ? species.displayName : rarityEnum.ToString())}（{rarityEnum}，場上 {alive.Count}/{MaxFish} 條）");
    }

    void Remove(Fish fish) => alive.Remove(fish);

    void OnDrawGizmosSelected()
    {
        // 青色圓 = 生成範圍（畫在水面高度）
        Gizmos.color = Color.cyan;
        Vector3 c = new Vector3(transform.position.x, SeaArea.WaterSurfaceY, transform.position.z);
        const int seg = 48;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
            Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * seaSpawnRadius,
                            c + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * seaSpawnRadius);
        }
    }
}
