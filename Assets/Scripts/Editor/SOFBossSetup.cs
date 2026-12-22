// ════════════════════════════════════════════════════════
// [Editor] SOFBossSetup    資料夾：Scripts/Editor
// 選單：SOF > Boss 新模型與動畫一鍵設定
// 做的事（可以重複執行，會保留 Boss Prefab 上 BossController / BossAttacks 調過的數值）：
//   1. 調色盤貼圖 SMC_Boss_palette.png：Point、不壓縮（Low Poly 平塗色才不會糊掉）
//   2. 建材質 SMC_Boss_Mat（自動判斷 URP / Built-in），套到 Boss 和石頭模型
//   3. SMC_Boss.fbx：Generic Rig、建立 Avatar、不匯入動畫；SMC_Rock.fbx：不匯入動畫
//   4. Assets/Animation/SMC_Boss@*.fbx：Generic、沿用 Boss 的 Avatar；Idle / Grab_Hold 循環；
//      動畫事件：Throw 18 格 OnRockGrab、39 格 OnRockRelease；Grab_Reach 42 格 OnGrabCheck
//   5. 兩個 Avatar Mask（T1 投石用、T8 抓人用）
//   6. Animator Controller：Assets/Animation/SMC_Boss.controller
//        Base（Idle / Die）｜Throw 圖層（遮罩 T1）｜Grab 圖層（遮罩 T8）｜Additive 圖層（Hit、Grab_Hurt 疊加）
//   7. 石頭 Prefab：Assets/Prefab/Boss_Rock.prefab
//   8. Boss Prefab：Assets/Prefab/Boss_Octopus.prefab（新模型 + Animator + 頭部碰撞體 + T8 觸手可刺的 Trigger）
//      並指定到 WeaponCatalog.bossPrefab
// SOF > 一鍵設定魚、武器、Boss 也會呼叫這裡的 BuildBossPrefab，不會再換回舊模型
// ════════════════════════════════════════════════════════
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class SOFBossSetup
{
    const string BossDir = "Assets/Model/Fish/4-Boss";
    public const string ModelPath = BossDir + "/SMC_Boss.fbx";
    const string RockModelPath = BossDir + "/SMC_Rock.fbx";
    const string PalettePath = BossDir + "/SMC_Boss_palette.png";
    const string MatPath = BossDir + "/SMC_Boss_Mat.mat";
    const string BlenderMatName = "SMC_Boss_Mat";
    const string AnimDir = "Assets/Animation";
    const string ControllerPath = AnimDir + "/SMC_Boss.controller";
    const string MaskT1Path = AnimDir + "/SMC_Boss_Mask_T1.mask";
    const string MaskT8Path = AnimDir + "/SMC_Boss_Mask_T8.mask";
    const string BossPrefabPath = "Assets/Prefab/Boss_Octopus.prefab";
    const string RockPrefabPath = "Assets/Prefab/Boss_Rock.prefab";
    const string CatalogPath = "Assets/Data/Resources/WeaponCatalog.asset";

    static readonly string[] LoopClips = { "Idle", "Grab_Hold" };

    [MenuItem("SOF/Boss 新模型與動畫一鍵設定")]
    public static void Run()
    {
        var log = new List<string>();
        try
        {
            var prefab = BuildBossPrefab(log);
            var catalog = AssetDatabase.LoadAssetAtPath<WeaponCatalog>(CatalogPath);
            if (catalog && prefab)
            {
                catalog.bossPrefab = prefab;
                EditorUtility.SetDirty(catalog);
                log.Add("✔ WeaponCatalog.bossPrefab 已指定新 Boss");
            }
            else if (!catalog) log.Add($"⚠ 找不到 {CatalogPath}，請先跑 SOF > 一鍵設定魚、武器、Boss");
            AssetDatabase.SaveAssets();
        }
        catch (Exception e)
        {
            log.Add("✘ 失敗：" + e.Message);
            Debug.LogException(e);
        }
        Debug.Log("[SOF Boss] 一鍵設定結果：\n" + string.Join("\n", log));
    }

    // ── 編輯器預覽（不用按 Play）─────────────────
    const string PreviewName = "Boss_Preview (EditorOnly)";
    const string PreviewCamName = "Boss_PreviewCamera (EditorOnly)";
    static readonly string[] PreviewClips = { "Idle", "Hit", "Throw", "Grab_Reach", "Grab_Lift", "Grab_Hold", "Grab_Hurt", "Grab_Escape", "Grab_Release", "Grab_Miss", "Die" };

    [MenuItem("SOF/Boss 預覽：放到出生點")]
    public static void PlacePreview()
    {
        RemovePreview();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (!model) { Debug.LogError($"[SOF Boss] 找不到 {ModelPath}"); return; }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
        var bc = prefab ? prefab.GetComponent<BossController>() : null;

        var sp = Object.FindAnyObjectByType<BossSpawnPoint>();
        Vector3 pos = sp ? sp.transform.position : Vector3.zero;
        pos.y = SeaArea.WaterSurfaceY + (bc ? bc.rootHeightFromWater : 0f);

        // 遊戲裡 Boss 會面向玩家；這裡面向玩家重生點（小屋前）
        Quaternion rot = sp ? Quaternion.Euler(0f, sp.transform.eulerAngles.y, 0f) : Quaternion.identity;
        var rp = Object.FindAnyObjectByType<PlayerRespawnPoint>();
        float dist = -1f;
        if (rp)
        {
            Vector3 to = Vector3.ProjectOnPlane(rp.transform.position - pos, Vector3.up);
            dist = to.magnitude;
            if (to.sqrMagnitude > 0.01f) rot = Quaternion.LookRotation(to);
        }
        rot *= Quaternion.Euler(0f, bc ? bc.facingYawOffset : 0f, 0f);

        var root = new GameObject(PreviewName) { tag = "EditorOnly" };
        root.transform.SetPositionAndRotation(pos, rot);
        var m = (GameObject)PrefabUtility.InstantiatePrefab(model);
        m.transform.SetParent(root.transform, false);
        var anim = m.GetComponent<Animator>();
        if (!anim) anim = m.AddComponent<Animator>();
        anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
        var pv = root.AddComponent<BossEditorPreview>();
        pv.animatedModel = m;
        pv.clips = PreviewClips.Select(Clip).Where(c => c).ToArray();
        pv.facingYawOffset = bc ? bc.facingYawOffset : 0f;
        pv.rootHeightFromWater = bc ? bc.rootHeightFromWater : 0f;
        pv.modelScale = bc ? bc.ModelScale : 2f;
        m.transform.localScale = Vector3.one * pv.modelScale;
        pv.followSpawnPoint = sp != null;
        Undo.RegisterCreatedObjectUndo(root, "Boss 預覽");

        // 玩家視角相機：站在重生點、眼睛高度，看向 Boss
        var camGo = new GameObject(PreviewCamName) { tag = "EditorOnly" };
        Vector3 eye = (rp ? rp.transform.position : pos + Vector3.forward * 22f) + Vector3.up * 1.6f;
        camGo.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(pos + Vector3.up * 3f - eye));
        var cam = camGo.AddComponent<Camera>();
        cam.depth = 100f;            // 編輯時 Game 視窗優先顯示這台
        cam.fieldOfView = 90f;       // 接近 Quest 的視野
        cam.nearClipPlane = 0.05f;
        camGo.AddComponent<BossPreviewCamera>();
        Undo.RegisterCreatedObjectUndo(camGo, "Boss 預覽相機");

        Selection.activeGameObject = root;
        var sv = SceneView.lastActiveSceneView;
        if (sv) sv.Frame(new Bounds(pos + Vector3.up * 3f, Vector3.one * 45f), false);

        string where = sp ? $"出生點 {sp.name} {pos}" : "（場景沒有 BossSpawnPoint，放在原點）";
        if (rp) LogGrabAnalysis(pos, rp.transform.position, "玩家重生點（小屋前）");
        string d = dist >= 0f ? $"，離玩家重生點 {dist:0.0} m（抓人動畫是 22 m，差 6 m 以內 Boss 會自己挪過去）" : "";
        Debug.Log($"[SOF Boss] 預覽放在{where}{d}。\n選 {PreviewName}，在 Inspector 換 Clip Index 看不同動畫、Extra Yaw 轉角度；切到 Game 視窗看玩家視角（{PreviewCamName}）。" +
                  "\n注意：遊戲裡出生點太靠岸時，Boss 會自動往外挪（見 BossController 的 shoreGap），實際位置可能跟預覽不同。");
    }

    [MenuItem("SOF/Boss 預覽：出生點移到預覽的位置")]
    public static void MoveSpawnToPreview()
    {
        var go = GameObject.Find(PreviewName);
        var sp = Object.FindAnyObjectByType<BossSpawnPoint>();
        if (!go || !sp) { Debug.LogWarning("[SOF Boss] 要先有 Boss 預覽和 BossSpawnPoint"); return; }
        Undo.RecordObject(sp.transform, "移動 Boss 出生點");
        Vector3 p = go.transform.position;
        sp.transform.position = new Vector3(p.x, SeaArea.WaterSurfaceY, p.z);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(sp.gameObject.scene);
        Debug.Log($"[SOF Boss] BossSpawnPoint 移到 {sp.transform.position}（記得存檔場景）");
        var rp = Object.FindAnyObjectByType<PlayerRespawnPoint>();
        if (rp) LogGrabAnalysis(sp.transform.position, rp.transform.position, "玩家重生點（小屋前）");
    }

    [MenuItem("SOF/Boss 預覽：分析選取的位置抓不抓得到")]
    public static void AnalyzeSelected()
    {
        var sel = Selection.activeTransform;
        var boss = GameObject.Find(PreviewName);
        Vector3 bossPos = boss ? boss.transform.position : (Object.FindAnyObjectByType<BossSpawnPoint>() is BossSpawnPoint sp ? sp.transform.position : Vector3.zero);
        if (!sel || (boss && sel == boss.transform)) { Debug.LogWarning("[SOF Boss] 先在場景選一個「玩家會站的位置」（例如碼頭末端的物件）再執行"); return; }
        LogGrabAnalysis(bossPos, sel.position, sel.name);
    }

    // 抓人需要：玩家離 Boss 水平 grabRangeMeters（預設 15~70 m）以內；觸手會自己轉向、伸縮去追玩家，高度差也會自己對準
    static void LogGrabAnalysis(Vector3 bossPos, Vector3 playerFeet, string label)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
        var ba = prefab ? prefab.GetComponent<BossAttacks>() : null;
        var bc = prefab ? prefab.GetComponent<BossController>() : null;
        float S = bc ? bc.ModelScale : 1f;
        Vector2 range = ba ? ba.grabRangeMeters : new Vector2(15f, 70f);
        float dist = Vector3.ProjectOnPlane(playerFeet - bossPos, Vector3.up).magnitude;
        float rootY = SeaArea.WaterSurfaceY + (bc ? bc.rootHeightFromWater : 0f);
        float chest = playerFeet.y + (ba ? ba.playerChestHeight : 1.25f);
        float animY = rootY + (ba ? ba.grabHeight : 1.4f) * S;
        float gd = (ba ? ba.grabDistance : 22f) * S;
        bool ok = dist >= range.x && dist <= range.y;
        float k = Mathf.Sqrt(dist * dist + (chest - animY) * (chest - animY)) / Mathf.Max(1f, Mathf.Sqrt(gd * gd));
        Debug.Log($"[SOF Boss] 站在「{label}」：{(ok ? "✔ 抓得到" : "✘ 抓不到（只會投石）")}\n" +
                  $"  水平距離 {dist:0.0} m（範圍 {range.x:0}~{range.y:0} m）{(ok ? "OK" : dist < range.x ? "太近" : "太遠")}\n" +
                  $"  觸手要伸成動畫的約 {k:0.00} 倍（{(k < 0.3f || k > 1.6f ? "超出 0.3~1.6，會對不準" : k < 0.85f ? "會縮短" : k > 1.15f ? "會拉長" : "幾乎剛好")}）；" +
                  $"玩家胸口比動畫纏住的高度{(chest >= animY ? "高" : "低")} {Mathf.Abs(chest - animY):0.0} m，觸手會自己往{(chest >= animY ? "上" : "下")}轉");
    }

    [MenuItem("SOF/Boss 預覽：移除")]
    public static void RemovePreview()
    {
        GameObject go;
        while ((go = GameObject.Find(PreviewName)) != null) Undo.DestroyObjectImmediate(go);
        while ((go = GameObject.Find(PreviewCamName)) != null) Undo.DestroyObjectImmediate(go);
    }

    /// <summary>完整設定並回傳 Boss Prefab（SOFContentSetup 也會呼叫）</summary>
    public static GameObject BuildBossPrefab(List<string> log)
    {
        if (!File.Exists(ModelPath)) { log.Add($"✘ 找不到 Boss 模型 {ModelPath}"); return null; }
        var mat = SetupPaletteAndMaterial(log);
        SetupModelImporter(ModelPath, mat, true);
        if (File.Exists(RockModelPath)) SetupModelImporter(RockModelPath, mat, false);
        log.Add("✔ 模型匯入設定完成（Generic、材質 SMC_Boss_Mat）");

        var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
        if (!avatar) { log.Add("✘ SMC_Boss.fbx 沒有產生 Avatar"); return null; }
        int clips = SetupAnimationImporters(avatar, log);
        log.Add($"✔ 動畫匯入設定完成（{clips} 個，含循環與動畫事件）");

        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var maskT1 = MakeMask(MaskT1Path, modelAsset, n => n == "Body" || n == "RockSocket" || n.StartsWith("T1_"));
        var maskT8 = MakeMask(MaskT8Path, modelAsset, n => n == "Body" || n.StartsWith("T8_"));
        log.Add("✔ Avatar Mask（T1 投石、T8 抓人）");

        var controller = BuildController(maskT1, maskT8, log);
        var rockPrefab = BuildRockPrefab(log);
        return BuildPrefab(modelAsset, avatar, controller, rockPrefab, log);
    }

    // ── 1~2. 貼圖與材質 ──────────────────────────
    static Material SetupPaletteAndMaterial(List<string> log)
    {
        if (AssetImporter.GetAtPath(PalettePath) is TextureImporter ti)
        {
            ti.textureType = TextureImporterType.Default;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.sRGBTexture = true;
            ti.SaveAndReimport();
        }
        else log.Add($"⚠ 找不到調色盤貼圖 {PalettePath}");

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
        bool urp = GraphicsSettings.currentRenderPipeline != null;
        var shader = urp ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard");
        if (!shader) shader = Shader.Find("Standard");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (!mat) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, MatPath); }
        mat.shader = shader;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        log.Add($"✔ 材質 SMC_Boss_Mat（{(urp ? "URP Lit" : "Standard")}）");
        return mat;
    }

    // ── 3. 模型 ──────────────────────────────────
    static void SetupModelImporter(string path, Material mat, bool rigged)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.importCameras = false;
        mi.importLights = false;
        mi.importAnimation = false;
        mi.preserveHierarchy = true;   // 跟動畫檔一致：保留最上層的 SMC_Boss_Rig 節點
        if (rigged)
        {
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.optimizeGameObjects = false;   // 要找到 RockSocket、T8 骨頭掛碰撞體
        }
        else mi.animationType = ModelImporterAnimationType.None;
        if (mat) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), BlenderMatName), mat);
        mi.SaveAndReimport();
    }

    // ── 4. 動畫 ──────────────────────────────────
    static int SetupAnimationImporters(Avatar avatar, List<string> log)
    {
        int n = 0;
        foreach (var file in Directory.GetFiles(AnimDir, "SMC_Boss@*.fbx"))
        {
            string path = file.Replace('\\', '/');
            string clipName = Path.GetFileNameWithoutExtension(path).Split('@')[1];
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.importCameras = false;
            mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            mi.sourceAvatar = avatar;
            mi.importAnimation = true;
            // 動畫檔只有骨架一個最上層節點，Unity 預設會把它「吃掉」當成根物件，
            // 結果動畫路徑對不到模型（觸手不會動），還會把整隻 Boss 轉 90 度躺平。保留階層就正常了
            mi.preserveHierarchy = true;

            var defs = mi.defaultClipAnimations;
            if (defs.Length == 0) { log.Add($"⚠ {clipName}：檔案裡沒有動畫"); continue; }
            var list = new List<ModelImporterClipAnimation>();
            foreach (var c in defs)
            {
                c.name = clipName;
                c.loopTime = LoopClips.Contains(clipName);
                c.loopPose = false;
                int frames = Mathf.Max(1, Mathf.RoundToInt(c.lastFrame - c.firstFrame));
                var ev = new List<AnimationEvent>();
                // ModelImporter 的事件時間是 0~1 的比例
                if (clipName == "Throw")
                {
                    ev.Add(new AnimationEvent { functionName = "OnRockGrab", time = 18f / frames });
                    ev.Add(new AnimationEvent { functionName = "OnRockRelease", time = 39f / frames });
                }
                if (clipName == "Grab_Reach")
                    ev.Add(new AnimationEvent { functionName = "OnGrabCheck", time = 42f / frames });
                c.events = ev.ToArray();
                list.Add(c);
                break;   // 每個檔案只有一個動畫
            }
            mi.clipAnimations = list.ToArray();
            mi.SaveAndReimport();
            n++;
        }
        return n;
    }

    static AnimationClip Clip(string name)
    {
        var clip = AssetDatabase.LoadAllAssetsAtPath($"{AnimDir}/SMC_Boss@{name}.fbx")
            .OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        if (!clip) Debug.LogWarning($"[SOF Boss] 找不到動畫 {name}");
        return clip;
    }

    // ── 5. Avatar Mask ───────────────────────────
    static AvatarMask MakeMask(string path, GameObject model, Func<string, bool> include)
    {
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        if (!mask) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, path); }
        mask.transformCount = 0;
        mask.AddTransformPath(model.transform, true);
        for (int i = 0; i < mask.transformCount; i++)
        {
            string p = mask.GetTransformPath(i);
            string leaf = p.Substring(p.LastIndexOf('/') + 1);
            mask.SetTransformActive(i, include(leaf));
        }
        EditorUtility.SetDirty(mask);
        return mask;
    }

    // ── 6. Animator Controller ───────────────────
    static AnimatorController BuildController(AvatarMask maskT1, AvatarMask maskT8, List<string> log)
    {
        AssetDatabase.DeleteAsset(ControllerPath);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        foreach (var p in new[] { "Hit", "GrabHurt", "Die", "Throw", "GrabStart", "GrabEscape", "GrabRelease" })
            ac.AddParameter(p, AnimatorControllerParameterType.Trigger);
        ac.AddParameter("GrabCaught", AnimatorControllerParameterType.Bool);
        var spd = new AnimatorControllerParameter { name = "GrabReachSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f };
        ac.AddParameter(spd);   // BossAttacks 用來把「觸手舉高蓄力」那段放慢
        ac.AddParameter(new AnimatorControllerParameter { name = "ThrowSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });   // 把「撈石頭」那段放慢

        // Base：Idle、Die
        var baseSm = ac.layers[0].stateMachine;
        var idle = baseSm.AddState("Idle"); idle.motion = Clip("Idle");
        baseSm.defaultState = idle;
        var die = baseSm.AddState("Die"); die.motion = Clip("Die");
        var toDie = baseSm.AddAnyStateTransition(die);
        toDie.AddCondition(AnimatorConditionMode.If, 0, "Die");
        toDie.duration = 0.25f; toDie.canTransitionToSelf = false;

        // Throw 圖層（只動 T1 + Body，其他觸手繼續 Idle）
        var throwSm = AddLayer(ac, "Throw", AnimatorLayerBlendingMode.Override, maskT1);
        var tEmpty = EmptyState(throwSm);
        var tThrow = throwSm.AddState("Throw"); tThrow.motion = Clip("Throw");
        tThrow.speedParameterActive = true;
        tThrow.speedParameter = "ThrowSpeed";
        Trig(tEmpty, tThrow, "Throw", 0.15f);
        Exit(tThrow, tEmpty, 0.2f);

        // Grab 圖層（只動 T8 + Body）
        var grabSm = AddLayer(ac, "Grab", AnimatorLayerBlendingMode.Override, maskT8);
        var gEmpty = EmptyState(grabSm);
        var reach = St(grabSm, "Grab_Reach");
        reach.speedParameterActive = true;
        reach.speedParameter = "GrabReachSpeed";
        var lift = St(grabSm, "Grab_Lift");
        var hold = St(grabSm, "Grab_Hold");
        var escape = St(grabSm, "Grab_Escape");
        var release = St(grabSm, "Grab_Release");
        var miss = St(grabSm, "Grab_Miss");
        Trig(gEmpty, reach, "GrabStart", 0.15f);
        Exit(reach, lift, 0f).AddCondition(AnimatorConditionMode.If, 0, "GrabCaught");
        Exit(reach, miss, 0.05f).AddCondition(AnimatorConditionMode.IfNot, 0, "GrabCaught");
        Exit(lift, hold, 0f);
        Trig(lift, escape, "GrabEscape", 0.05f);
        Trig(hold, escape, "GrabEscape", 0.05f);
        Trig(lift, release, "GrabRelease", 0.1f);
        Trig(hold, release, "GrabRelease", 0.1f);
        Exit(escape, gEmpty, 0.25f);
        Exit(release, gEmpty, 0.25f);
        Exit(miss, gEmpty, 0.25f);

        // Additive 圖層（受擊、觸手被刺：疊加在任何動作上）
        var addSm = AddLayer(ac, "Additive", AnimatorLayerBlendingMode.Additive, null);
        var aEmpty = EmptyState(addSm);
        var hit = St(addSm, "Hit");
        var hurt = St(addSm, "Grab_Hurt");
        foreach (var (st, p) in new[] { (hit, "Hit"), (hurt, "GrabHurt") })
        {
            var t = addSm.AddAnyStateTransition(st);
            t.AddCondition(AnimatorConditionMode.If, 0, p);
            t.duration = 0.03f; t.canTransitionToSelf = true;
            Exit(st, aEmpty, 0.05f);
        }

        EditorUtility.SetDirty(ac);
        log.Add("✔ Animator Controller：Base / Throw / Grab / Additive 四個圖層");
        return ac;
    }

    static AnimatorStateMachine AddLayer(AnimatorController ac, string name, AnimatorLayerBlendingMode mode, AvatarMask mask)
    {
        ac.AddLayer(name);
        var layers = ac.layers;
        int i = layers.Length - 1;
        layers[i].defaultWeight = 1f;
        layers[i].blendingMode = mode;
        layers[i].avatarMask = mask;
        ac.layers = layers;
        return layers[i].stateMachine;
    }

    // 空狀態：不寫入預設值，才不會把 Idle 的觸手蓋成靜止
    static AnimatorState EmptyState(AnimatorStateMachine sm)
    {
        var s = sm.AddState("Empty");
        s.writeDefaultValues = false;
        sm.defaultState = s;
        return s;
    }

    static AnimatorState St(AnimatorStateMachine sm, string clip)
    {
        var s = sm.AddState(clip);
        s.motion = Clip(clip);
        return s;
    }

    static AnimatorStateTransition Trig(AnimatorState from, AnimatorState to, string trigger, float duration)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = false; t.duration = duration; t.hasFixedDuration = true;
        t.AddCondition(AnimatorConditionMode.If, 0, trigger);
        return t;
    }

    static AnimatorStateTransition Exit(AnimatorState from, AnimatorState to, float duration)
    {
        var t = from.AddTransition(to);
        t.hasExitTime = true; t.exitTime = 1f; t.duration = duration; t.hasFixedDuration = true;
        return t;
    }

    // ── 7. 石頭 Prefab ───────────────────────────
    static GameObject BuildRockPrefab(List<string> log)
    {
        var rockModel = AssetDatabase.LoadAssetAtPath<GameObject>(RockModelPath);
        if (!rockModel) { log.Add("⚠ 找不到 SMC_Rock.fbx，投石會用灰色球代替"); return null; }
        var root = new GameObject("Boss_Rock");
        var m = (GameObject)PrefabUtility.InstantiatePrefab(rockModel);
        m.transform.SetParent(root.transform, false);
        var b = CalcBounds(m);
        var sc = root.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.center = b.center;
        sc.radius = Mathf.Max(b.extents.x, b.extents.y, b.extents.z) * 1.1f;
        float diameter = sc.radius * 2f;   // 先記下來，root 刪掉後 sc 就不能用了
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, RockPrefabPath);
        Object.DestroyImmediate(root);
        log.Add($"✔ 石頭 Prefab：{RockPrefabPath}（直徑約 {diameter:0.0} m）");
        return prefab;
    }

    // ── 8. Boss Prefab ───────────────────────────
    static GameObject BuildPrefab(GameObject modelAsset, Avatar avatar, AnimatorController ac, GameObject rockPrefab, List<string> log)
    {
        var old = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
        bool hadAttacks = old && old.GetComponent<BossAttacks>();

        var root = new GameObject("Boss_Octopus");
        var bc = root.AddComponent<BossController>();
        var ba = root.AddComponent<BossAttacks>();
        if (old)
        {
            var oc = old.GetComponent<BossController>();
            if (oc) EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(oc), bc);
            var oa = old.GetComponent<BossAttacks>();
            if (oa) EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(oa), ba);
        }
        if (!hadAttacks)
        {
            // 第一次換成新模型：舊模型專用的數值改成新模型的
            bc.rootHeightFromWater = 0f;          // 新模型原點 = 水面，浮起來的高度做在 Idle 動畫裡
            bc.riseDepth = Mathf.Max(bc.riseDepth, 10f);
            bc.bobHeight = 0.15f;                 // 動畫本身已經會上下浮
        }
        bc.stripModelCameras = true;
        ba.rockPrefab = rockPrefab;


        var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
        model.transform.SetParent(root.transform, false);
        var anim = model.GetComponent<Animator>();
        if (!anim) anim = model.AddComponent<Animator>();
        anim.runtimeAnimatorController = ac;
        anim.avatar = avatar;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // 30 m 大的 Boss，不要因為鏡頭看不到就停動畫
        model.transform.localScale = Vector3.one * bc.ModelScale; // 執行時 BossController 也會再套一次
        bc.animator = anim;
        bc.animatorController = anim.runtimeAnimatorController;

        var smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr)
        {
            smr.updateWhenOffscreen = true;   // 觸手會伸到 22 m 外，預設包圍盒太小會被裁掉
            var head = FitCapsule(smr, "Body", 0.99f, 0.9f, 0f, false);
            log.Add(head ? $"✔ 頭部碰撞體（半徑 {head.radius:0.0} m）" : "⚠ 找不到 Body 骨頭，頭部沒有碰撞體");
            int n = 0;
            for (int j = 8; j <= 11; j++)
                if (FitCapsule(smr, $"T8_{j}", 0.35f, 1.3f, 0.3f, true)) n++;   // 放大後碰撞體也跟著大，不用再加太多
            log.Add($"✔ T8 觸手可刺的 Trigger：{n} 個（只在被抓住時啟用）");
        }

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, BossPrefabPath);
        Object.DestroyImmediate(root);
        log.Add($"✔ Boss Prefab：{BossPrefabPath}");
        return prefab;
    }

    // 用「綁在這根骨頭上的頂點」算出貼合的膠囊碰撞體（在骨頭的本地座標）
    static CapsuleCollider FitCapsule(SkinnedMeshRenderer smr, string boneName, float minWeight, float radiusScale, float minRadius, bool trigger)
    {
        var mesh = smr.sharedMesh;
        var bones = smr.bones;
        int bi = Array.FindIndex(bones, b => b && b.name == boneName);
        if (bi < 0 || !mesh) return null;
        var bind = mesh.bindposes[bi];
        var verts = mesh.vertices;
        var bw = mesh.boneWeights;
        var pts = new List<Vector3>();
        for (int v = 0; v < verts.Length; v++)
        {
            var w = bw[v];
            float wt = (w.boneIndex0 == bi ? w.weight0 : 0f) + (w.boneIndex1 == bi ? w.weight1 : 0f)
                     + (w.boneIndex2 == bi ? w.weight2 : 0f) + (w.boneIndex3 == bi ? w.weight3 : 0f);
            if (wt >= minWeight) pts.Add(bind.MultiplyPoint3x4(verts[v]));
        }
        if (pts.Count < 4) return null;
        var bounds = new Bounds(pts[0], Vector3.zero);
        foreach (var p in pts) bounds.Encapsulate(p);
        Vector3 size = bounds.size;
        int dir = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
        float a = dir == 0 ? size.y : size.x, b2 = dir == 2 ? size.y : size.z;
        float radius = Mathf.Max(minRadius, Mathf.Max(a, b2) * 0.5f * radiusScale);

        var cc = bones[bi].gameObject.AddComponent<CapsuleCollider>();
        cc.direction = dir;
        cc.center = bounds.center;
        cc.radius = radius;
        cc.height = Mathf.Max(size[dir], radius * 2f);
        cc.isTrigger = trigger;
        return cc;
    }

    static Bounds CalcBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        b.center -= go.transform.position;
        return b;
    }
}
