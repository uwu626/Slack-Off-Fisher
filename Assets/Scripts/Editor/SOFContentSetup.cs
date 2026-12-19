// ════════════════════════════════════════════════════════
// SOF 一鍵設定（Editor 專用）    資料夾：Scripts/Editor
// 選單：SOF > 一鍵設定魚、武器、Boss
// 會做的事（可以重複執行，每次都會照下面的表重新套用）：
//   1. 8 種魚的 FishData：模型、大小（照 SampleScene）、重量範圍、獎勵倍率
//   2. FishDatabase：只放這 8 種魚（Boss 章弒冥、小丑魚、金錦鯉測試資料拿掉）
//   3. RarityData 血量：普通 3、稀有 10、史詩 20、傳說(Boss) 100
//   4. 武器 Prefab（Assets/Prefab/Weapons）＋ ToolData（Assets/Data/Tools）
//      魚叉沿用原本的「木製魚叉.asset」，場景裡 ThrowController 的參照不用改
//   5. Boss Prefab（Assets/Prefab/Boss_Octopus.prefab）
//   6. WeaponCatalog（Assets/Data/Resources/WeaponCatalog.asset）
//   7. 武器圖示（Assets/Data/Tools/Icons，物品欄格子裡顯示用）
// 想改數值：改下面的表，再執行一次選單
// ════════════════════════════════════════════════════════
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class SOFContentSetup
{
    const string ToolsFolder = "Assets/Data/Tools";
    const string ResourcesFolder = "Assets/Data/Resources";
    const string WeaponPrefabFolder = "Assets/Prefab/Weapons";
    const string BossPrefabPath = "Assets/Prefab/Boss_Octopus.prefab";
    const string HarpoonToolPath = "Assets/Prefab/木製魚叉.asset";

    // ── 魚：fishId、模型、SampleScene 的縮放、重量範圍、獎勵倍率、稀有度 ──
    struct FishSpec
    {
        public string id, model; public float scale, min, max, mult; public Rarity rarity;
        public FishSpec(string id, string model, float scale, float min, float max, float mult, Rarity rarity)
        { this.id = id; this.model = model; this.scale = scale; this.min = min; this.max = max; this.mult = mult; this.rarity = rarity; }
    }

    const string F = "Assets/Model/Fish/";
    static readonly FishSpec[] Fishes =
    {
        new("loach_chen",       F + "1-Common/mud_v1.glb",     0.5f,  0.02f, 0.04f,  300f, Rarity.Common), // 沉泥鰍
        new("seaperch_huang",   F + "1-Common/yallow_v1.glb",  0.95f, 0.60f, 1.20f,  400f, Rarity.Common), // 黃結鱸
        new("aktopuses",        F + "1-Common/akira_v1.glb",   1.02f, 0.30f, 0.60f,  800f, Rarity.Common), // 辰雁章（章魚）
        new("salamander_chang", F + "2-Rare/ccj_v1.glb",       0.6f,  0.10f, 0.30f, 1500f, Rarity.Rare),   // 長夾蠑（六角恐龍）
        new("marlin_chen",      F + "2-Rare/chiikawa_v1.glb",  2.34f, 20f,   30f,   1700f, Rarity.Rare),   // 澄魚旗（劍旗魚）
        new("saury_yee",        F + "2-Rare/people1_v1.glb",   1.3f,  0.10f, 0.20f, 2000f, Rarity.Rare),   // 秋刃漪
        new("qin_whale_mad",    F + "3-Epic/yaqin_v1.glb",     4.42f, 90f,   120f,  9000f, Rarity.Epic),   // 鯨寒鳴
        new("stingray_hung",    F + "3-Epic/teng_v1.glb",      2.4f,  50f,   80f,  10000f, Rarity.Epic),   // 燈金魟（燈籠魟）
    };

    // Boss 章弒冥：不會被生魚抽到，打倒時記錄圖鑑；獎勵倍率 0（之後再決定）
    static readonly FishSpec BossFish = new("chasm", null, 1f, 1000f, 1533f, 0f, Rarity.Legendary);

    static readonly Dictionary<Rarity, int> RarityHp = new()
    {
        { Rarity.Common, 3 }, { Rarity.Rare, 10 }, { Rarity.Epic, 20 },   // Boss 血量只看 Boss Prefab 上 BossController 的 Max Hp
    };

    // ── 武器 ──
    enum Shape { Spear, Ball }
    struct ToolSpec
    {
        public string id, name, model, assetPath; public int price, damage; public float area, force, length, drag; public Shape shape; public bool starter, summon, net, splash;
    }

    const string W = "Assets/Model/Weapons/";
    static readonly ToolSpec[] Tools =
    {
        new() { id = "harpoon",   name = "魚叉",   model = W + "harpoon.glb", assetPath = HarpoonToolPath,
                price = 0,     damage = 1,  area = 0f,   force = 1.5f, length = 1.2f, shape = Shape.Spear, starter = true },
        new() { id = "trident",   name = "三叉戟", model = W + "Trident.glb", assetPath = ToolsFolder + "/Tool_Trident.asset",
                price = 3333,  damage = 5,  area = 0f,   force = 1.8f, length = 1.6f, shape = Shape.Spear },
        new() { id = "net",       name = "漁網",   model = W + "Net.glb",     assetPath = ToolsFolder + "/Tool_Net.asset",
                price = 10000, damage = 4,  area = 2.5f, force = 1.3f, length = 0.6f, shape = Shape.Ball, net = true, drag = 0.4f },   // 5×5
        new() { id = "bomb",      name = "炸彈",   model = W + "Bomb.glb",    assetPath = ToolsFolder + "/Tool_Bomb.asset",
                price = 30000, damage = 10, area = 1.0f, force = 1.4f, length = 0.35f, shape = Shape.Ball, splash = true },  // 2×2
    };

    static readonly ToolSpec BossItem = new()
    {
        id = "boss_bait", name = "Boss 召喚道具", model = null, assetPath = ToolsFolder + "/Tool_BossBait.asset",
        price = 80000, damage = 0, area = 0f, force = 1.3f, length = 0.3f, shape = Shape.Ball, summon = true,
    };

    const string BossModel = F + "4-Boss/smc/octopus/source/octopus rig 07.fbx";
    const string BossAnimator = F + "4-Boss/smc/octopus/source/Test smc.controller";

    [MenuItem("SOF/一鍵設定魚、武器、Boss")]
    public static void Run()
    {
        var log = new List<string>();
        EnsureFolder(ToolsFolder);
        EnsureFolder(ResourcesFolder);
        EnsureFolder(WeaponPrefabFolder);

        SetupFish(log);
        SetupRarity(log);

        var weapons = Tools.Select(t => BuildTool(t, log)).ToList();
        var bait = BuildTool(BossItem, log);
        var boss = BuildBossPrefab(log);

        var catalog = LoadOrCreate<WeaponCatalog>(ResourcesFolder + "/WeaponCatalog.asset");
        catalog.weapons = weapons.Where(w => w).ToList();
        catalog.bossSummonItem = bait;
        catalog.bossPrefab = boss;
        catalog.bossSpecies = BossSpecies;
        EditorUtility.SetDirty(catalog);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        string msg = string.Join("\n", log);
        Debug.Log("[SOF 設定]\n" + msg);
        EditorUtility.DisplayDialog("SOF 一鍵設定完成", msg + "\n\n詳細內容在 Console。", "OK");
    }

    // ── 魚 ──────────────────────────────────────
    static FishData BossSpecies;

    static void SetupFish(List<string> log)
    {
        var all = FindAll<FishData>();
        var used = new List<FishData>();
        foreach (var s in Fishes)
        {
            var fd = all.FirstOrDefault(f => f.fishId == s.id);
            if (!fd) { log.Add($"⚠ 找不到 fishId = {s.id} 的 FishData，略過"); continue; }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(s.model);
            if (!model) log.Add($"⚠ 找不到模型 {s.model}");
            fd.modelPrefab = model;
            fd.modelScale = s.scale;
            fd.minWeight = s.min;
            fd.maxWeight = s.max;
            fd.rewardMultiplier = s.mult;
            fd.rarity = s.rarity;
            fd.jumpChanceOverride = s.id == "aktopuses" ? 0f : -1f;   // 章魚不會跳（現實中章魚不跳），其他用預設
            EditorUtility.SetDirty(fd);
            used.Add(fd);
        }
        log.Add($"✔ 魚種資料：設定 {used.Count}/{Fishes.Length} 種");

        var chasm = all.FirstOrDefault(f => f.fishId == BossFish.id);
        if (chasm)
        {
            chasm.minWeight = BossFish.min;
            chasm.maxWeight = BossFish.max;
            chasm.rewardMultiplier = BossFish.mult;
            chasm.rarity = BossFish.rarity;
            EditorUtility.SetDirty(chasm);
            BossSpecies = chasm;
            log.Add("✔ Boss 章弒冥：1000~1533kg，打倒時記錄圖鑑");
        }
        else log.Add("⚠ 找不到 fishId = chasm 的 FishData");

        var db = FindAll<FishDatabase>().FirstOrDefault();
        if (db)
        {
            db.fishes = used;
            EditorUtility.SetDirty(db);
            log.Add($"✔ FishDatabase：生魚池 = {used.Count} 種（Boss 與測試魚已移除）");
        }
        else log.Add("⚠ 找不到 FishDatabase");
    }

    static void SetupRarity(List<string> log)
    {
        foreach (var r in FindAll<RarityData>())
        {
            if (RarityHp.TryGetValue(r.rarity, out int hp)) { r.maxHp = hp; EditorUtility.SetDirty(r); }
        }
        log.Add("✔ 稀有度血量：普通 3、稀有 10、史詩 20（Boss 血量在 Boss Prefab 的 BossController 調）");
    }

    // ── 武器 ────────────────────────────────────
    static ToolData BuildTool(ToolSpec s, List<string> log)
    {
        string prefabPath = $"{WeaponPrefabFolder}/Weapon_{s.id}.prefab";
        var root = new GameObject($"Weapon_{s.id}");

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 1f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        GameObject model = null;
        var modelAsset = string.IsNullOrEmpty(s.model) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(s.model);
        if (modelAsset)
        {
            model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            model.transform.SetParent(root.transform, false);
            foreach (var c in model.GetComponentsInChildren<Collider>()) c.enabled = false;
        }
        else
        {
            // 沒有模型（Boss 召喚道具）：先用一顆紅色球代替
            model = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            model.name = "Placeholder";
            Object.DestroyImmediate(model.GetComponent<Collider>());
            model.transform.SetParent(root.transform, false);
            if (!string.IsNullOrEmpty(s.model)) log.Add($"⚠ 找不到模型 {s.model}，用球代替");
        }

        // 縮放到指定大小，並把模型中心移到根物件原點
        Bounds b = CalcBounds(model);
        float maxDim = Mathf.Max(b.size.x, b.size.y, b.size.z);
        float scale = maxDim > 0.0001f ? s.length / maxDim : 1f;
        model.transform.localScale *= scale;
        b = CalcBounds(model);
        model.transform.localPosition -= b.center;
        b = CalcBounds(model);

        if (s.shape == Shape.Spear)
        {
            var cap = root.AddComponent<CapsuleCollider>();
            cap.direction = 2;   // Z 軸
            cap.height = b.size.z;
            cap.radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.y) * 0.5f, 0.03f, 0.1f);
        }
        else
        {
            var sph = root.AddComponent<SphereCollider>();
            sph.radius = Mathf.Max(0.05f, Mathf.Max(b.size.x, b.size.y, b.size.z) * 0.4f);
        }

        KeepSettings(root.AddComponent<Projectile>(), prefabPath);   // 重跑時保留你在 Prefab 上調過的數值
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);

        var tool = LoadOrCreate<ToolData>(s.assetPath);
        tool.toolId = s.id;
        tool.toolName = s.name;
        tool.projectilePrefab = prefab;
        tool.price = s.price;
        tool.isStarter = s.starter;
        tool.damage = s.damage;
        tool.areaRadius = s.area;
        tool.isNet = s.net;
        tool.waterSplash = s.splash;
        tool.airDrag = s.drag;
        tool.forceMultiplier = s.force;
        tool.maxFlightTime = 4f;
        tool.isBossSummon = s.summon;
        if (modelAsset) tool.icon = MakeIcon(modelAsset, s.id, log);
        EditorUtility.SetDirty(tool);

        log.Add($"✔ {s.name}：傷害 {s.damage}{(s.area > 0 ? $"、範圍 {s.area * 2}×{s.area * 2}m" : "")}、${s.price}{(s.starter ? "（初始）" : "")}");
        return tool;
    }

    // 重新建 Prefab 時，把舊 Prefab 上同一種元件的設定抄過來（不然每次一鍵設定都會把你調的數值洗掉）
    static void KeepSettings<T>(T fresh, string oldPrefabPath) where T : Component
    {
        var old = AssetDatabase.LoadAssetAtPath<GameObject>(oldPrefabPath);
        var oldComp = old ? old.GetComponent<T>() : null;
        if (oldComp) EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(oldComp), fresh);
    }

    // ── Boss ────────────────────────────────────
    static GameObject BuildBossPrefab(List<string> log)
    {
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BossModel);
        var root = new GameObject("Boss_Octopus");
        KeepSettings(root.AddComponent<BossController>(), BossPrefabPath);   // 重跑時保留血量等你調過的數值

        GameObject model;
        if (modelAsset)
        {
            model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
            model.transform.SetParent(root.transform, false);   // SampleScene 裡縮放是 1
            var anim = model.GetComponentInChildren<Animator>();
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(BossAnimator);
            if (anim && ctrl) anim.runtimeAnimatorController = ctrl;
        }
        else
        {
            model = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Object.DestroyImmediate(model.GetComponent<Collider>());
            model.transform.SetParent(root.transform, false);
            model.transform.localScale = new Vector3(4f, 4f, 4f);
            log.Add($"⚠ 找不到 Boss 模型 {BossModel}，用膠囊代替");
        }
        foreach (var c in model.GetComponentsInChildren<Collider>()) c.enabled = false;

        Bounds b = CalcBounds(model);
        var box = root.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = b.size;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, BossPrefabPath);
        Object.DestroyImmediate(root);
        log.Add($"✔ Boss Prefab：大小約 {b.size.x:0.0} x {b.size.y:0.0} x {b.size.z:0.0} m，血量 100");
        return prefab;
    }

    // ── 圖示：用暫時的相機把模型拍成透明背景的 PNG ──
    static Sprite MakeIcon(GameObject modelAsset, string id, List<string> log)
    {
        const int Layer = 31;
        const int Size = 256;
        string dir = ToolsFolder + "/Icons";
        EnsureFolder(dir);
        string assetPath = $"{dir}/Icon_{id}.png";

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        inst.transform.position = new Vector3(0f, -500f, 0f);
        foreach (var t in inst.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        Bounds b = CalcBounds(inst);

        var camGo = new GameObject("IconCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.cullingMask = 1 << Layer;
        cam.orthographic = true;
        float r = Mathf.Max(0.01f, b.extents.magnitude);
        cam.orthographicSize = r * 1.05f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = r * 6f + 10f;
        Vector3 look = Quaternion.Euler(25f, -35f, 0f) * Vector3.forward;
        cam.transform.SetPositionAndRotation(b.center - look * (r * 3f + 1f), Quaternion.LookRotation(look));

        var lightGo = new GameObject("IconLight");
        var lt = lightGo.AddComponent<Light>();
        lt.type = LightType.Directional;
        lt.intensity = 1.2f;
        lt.cullingMask = 1 << Layer;
        lightGo.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

        var rt = RenderTexture.GetTemporary(Size, Size, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);

        string fullPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, assetPath);
        File.WriteAllBytes(fullPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(inst);
        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(lightGo);

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(assetPath) is TextureImporter imp)
        {
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;   // 專案預設是 Multiple，不改的話讀不到 Sprite、圖示會是空的
            imp.alphaIsTransparency = true;
            imp.mipmapEnabled = false;
            imp.SaveAndReimport();
        }
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        if (!sprite) log.Add($"⚠ {id} 圖示產生失敗");
        return sprite;
    }

    // ── 小工具 ──────────────────────────────────
    static Bounds CalcBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.2f);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    static List<T> FindAll<T>() where T : Object =>
        AssetDatabase.FindAssets($"t:{typeof(T).Name}")
            .Select(g => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(g)))
            .Where(a => a).ToList();

    static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        var a = AssetDatabase.LoadAssetAtPath<T>(path);
        if (a) return a;
        a = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(a, path);
        return a;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int i = path.LastIndexOf('/');
        string parent = path.Substring(0, i);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(i + 1));
    }
}

// ════════════════════════════════════════════════════════
// 整理已合併的舊腳本：把已經清成空檔的舊腳本（和 HUDStyle 設定檔）集中搬到一個資料夾，方便一次刪掉
//   開啟專案時自動執行一次；之後也可以從選單 SOF > 整理已合併的舊腳本 再執行
//   只會搬「內容已經是空檔註解」的檔案，真的有程式碼的不會動
// ════════════════════════════════════════════════════════
[InitializeOnLoad]
public static class SOFCleanupOldScripts
{
    public const string TargetFolder = "Assets/_待刪除_已合併的舊腳本";

    static readonly string[] OldFiles =
    {
        "Assets/Scripts/A_Global/GamaManager.cs",
        "Assets/Scripts/A_Global/WeaponSelector.cs",
        "Assets/Scripts/A_Global/PlayerStatusController.cs",
        "Assets/Scripts/A_Global/XRSimulatorGuard.cs",
        "Assets/Scripts/B_UI/WeaponPickup.cs",
        "Assets/Scripts/B_UI/MoneyHUD.cs",
        "Assets/Scripts/B_UI/PlayerHealthBarUI.cs",
        "Assets/Scripts/B_UI/HUDStyle.cs",
        "Assets/Scripts/C_Fishing/ThrowTrajectory.cs",
        "Assets/Scripts/C_Fishing/FishHealthBar.cs",
        "Assets/Scripts/C_Fishing/BossHealthBar.cs",
        "Assets/Scripts/C_Fishing/WaterSplashFX.cs",
    };
    const string OldStyleAsset = "Assets/Data/Resources/HUDStyle.asset";

    static SOFCleanupOldScripts()
    {
        EditorApplication.delayCall += () => Run(false);
    }

    [MenuItem("SOF/整理已合併的舊腳本")]
    static void RunFromMenu() => Run(true);

    static void Run(bool fromMenu)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        var toMove = new List<string>();
        foreach (var path in OldFiles)
        {
            if (!File.Exists(path)) continue;
            string text = File.ReadAllText(path);
            // 只搬空檔（只剩註解），避免誤搬組員之後真的寫了東西的檔案
            bool onlyComments = text.Split('\n').All(l => l.Trim().Length == 0 || l.TrimStart().StartsWith("//"));
            if (onlyComments) toMove.Add(path);
        }
        if (File.Exists(OldStyleAsset)) toMove.Add(OldStyleAsset);

        if (toMove.Count == 0)
        {
            if (fromMenu) Debug.Log("[SOF] 沒有需要整理的舊腳本");
            return;
        }

        if (!AssetDatabase.IsValidFolder(TargetFolder))
            AssetDatabase.CreateFolder("Assets", TargetFolder.Substring("Assets/".Length));

        var moved = new List<string>();
        foreach (var src in toMove)
        {
            string dst = TargetFolder + "/" + Path.GetFileName(src);
            if (File.Exists(dst)) AssetDatabase.DeleteAsset(dst);
            string err = AssetDatabase.MoveAsset(src, dst);
            if (string.IsNullOrEmpty(err)) moved.Add(Path.GetFileName(src));
            else Debug.LogWarning($"[SOF] 搬移 {src} 失敗：{err}");
        }
        AssetDatabase.Refresh();
        Debug.Log($"[SOF] 已把 {moved.Count} 個已合併的舊檔案搬到 {TargetFolder}：\n{string.Join("\n", moved)}\n" +
                  "確認遊戲正常後，直接把整個資料夾刪掉就好。");
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(TargetFolder));
    }
}
