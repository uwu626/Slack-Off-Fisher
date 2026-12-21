// ════════════════════════════════════════════════════════
// [C5c｜魚叉與魚] BossEditorPreview    資料夾：Scripts/C_Fishing
// 用途：不用按 Play，就能在 Scene 視窗看 Boss 擺在出生點、播放動畫的樣子（只給編輯器預覽用）
// 怎麼用：選單 SOF > Boss 預覽：放到出生點 → 場景會多一個「Boss_Preview」
//         選它，在 Inspector 選要看的動畫（Clip Index）、勾 Play、調 Speed
//         會跟著 BossSpawnPoint 移動（移動出生點就能看位置），面向玩家重生點；Extra Yaw 可以再轉角度
//         另外會建一台「Boss_PreviewCamera」放在玩家站的位置，切到 Game 視窗就能看到玩家視角
//         看完用 SOF > Boss 預覽：移除；忘了移除也沒關係：按 Play 時它會自己消失，也不會被打包進遊戲（EditorOnly）
// 預覽跟遊戲一樣分層：Throw 只動 T1、Grab_* 只動 T8（其他觸手繼續 Idle 擺動）；
//       Hit / Grab_Hurt 疊加在 Idle 上；只有 Die 是整隻一起動
// ════════════════════════════════════════════════════════
using UnityEngine;

[ExecuteAlways]
public class BossEditorPreview : MonoBehaviour
{
    [Tooltip("要預覽的動畫（一鍵設定會自動填入）")]
    public AnimationClip[] clips;
    [Tooltip("目前播第幾個（0 = Idle）")]
    public int clipIndex;
    public bool play = true;
    [Range(0.1f, 2f)] public float speed = 1f;
    [Tooltip("有 Animator 的模型物件（自動找）")]
    public GameObject animatedModel;

    [Header("位置與角度")]
    [Tooltip("勾選 = 自動放在 BossSpawnPoint（高度 = 海面），移動出生點預覽就跟著走；取消勾選就能自己拖")]
    public bool followSpawnPoint = true;
    [Tooltip("勾選 = 面向玩家重生點（遊戲裡 Boss 也會一直轉向玩家）")]
    public bool facePlayerSpawn = true;
    [Tooltip("在面向玩家的角度上再多轉幾度（只影響預覽）")]
    [Range(-180f, 180f)] public float extraYaw = 0f;
    [Tooltip("跟 Boss Prefab 上 BossController 的 facingYawOffset 一樣（一鍵設定會自動填）")]
    public float facingYawOffset = 0f;
    [Tooltip("Boss 根物件離海面高度（跟 BossController 的 rootHeightFromWater 一樣）")]
    public float rootHeightFromWater = 0f;

    [Header("抓技預覽（跟遊戲裡一樣讓觸手瞄準玩家）")]
    [Tooltip("勾選 = 播 Grab_* 動畫時，觸手會轉向「玩家位置」去抓（遊戲裡也是這樣）")]
    public bool aimGrabAtPlayer = true;
    [Tooltip("玩家位置：有 Boss_PreviewCamera 就用相機（拖相機到碼頭就能看抓碼頭上的人），沒有就用玩家重生點")]
    public Transform playerOverride;
    [Tooltip("跟 BossController 的 modelScale 一樣（一鍵設定 / 放到出生點 會自動填）")]
    public float modelScale = 2f;
    [Tooltip("跟 BossAttacks 一樣")]
    public float grabDistance = 22f, grabHeight = 1.4f, playerChestHeight = 1.25f;

    public string CurrentClipName => clips != null && clips.Length > 0 && clips[Mathf.Clamp(clipIndex, 0, clips.Length - 1)]
        ? clips[Mathf.Clamp(clipIndex, 0, clips.Length - 1)].name : "（沒有動畫）";

#if UNITY_EDITOR
    float time;
    double last;

    void OnEnable()
    {
        if (Application.isPlaying) { Destroy(gameObject); return; }   // 進遊戲就移除，不會跟真正的 Boss 打架
        last = UnityEditor.EditorApplication.timeSinceStartup;
        UnityEditor.EditorApplication.update += Tick;
    }

    void OnDisable()
    {
        UnityEditor.EditorApplication.update -= Tick;
    }

    void Tick()
    {
        if (!this) { UnityEditor.EditorApplication.update -= Tick; return; }
        double now = UnityEditor.EditorApplication.timeSinceStartup;
        float dt = (float)(now - last);
        last = now;
        UpdatePlacement();
        if (!play || clips == null || clips.Length == 0) return;
        var clip = clips[Mathf.Clamp(clipIndex, 0, clips.Length - 1)];
        if (!clip) return;
        if (!animatedModel)
        {
            var a = GetComponentInChildren<Animator>();
            animatedModel = a ? a.gameObject : gameObject;
        }
        float sc = Mathf.Max(0.01f, modelScale);
        if (Mathf.Abs(animatedModel.transform.localScale.x - sc) > 0.0001f) animatedModel.transform.localScale = Vector3.one * sc;
        time += dt * speed;
        // 不循環的動畫：播完停 1 秒再重播
        float t = clip.isLooping ? time % clip.length : Mathf.Min(time % (clip.length + 1f), clip.length);
        SampleLayered(clip, t);
        if (aimGrabAtPlayer && clip.name.StartsWith("Grab_")) AimGrab(clip.name, t);
        UnityEditor.SceneView.RepaintAll();
    }

    void OnValidate() { time = 0f; }

    Transform[] bones;
    Vector3[] p0, p1, pi; Quaternion[] r0, r1, ri;

    AnimationClip FindClip(string n)
    {
        if (clips == null) return null;
        foreach (var c in clips) if (c && c.name == n) return c;
        return null;
    }

    // 模擬遊戲裡 Animator 的四個圖層（Base Idle / Throw 遮罩 T1 / Grab 遮罩 T8 / Additive）
    void SampleLayered(AnimationClip clip, float t)
    {
        string n = clip.name;
        var idle = FindClip("Idle");
        if (n == "Idle" || n == "Die" || !idle) { clip.SampleAnimation(animatedModel, t); return; }

        if (bones == null || bones.Length == 0 || !bones[0])
        {
            bones = animatedModel.GetComponentsInChildren<Transform>(true);
            int c = bones.Length;
            p0 = new Vector3[c]; p1 = new Vector3[c]; pi = new Vector3[c];
            r0 = new Quaternion[c]; r1 = new Quaternion[c]; ri = new Quaternion[c];
        }
        float idleT = time % idle.length;
        bool additive = n == "Hit" || n == "Grab_Hurt";

        if (additive)
        {
            clip.SampleAnimation(animatedModel, 0f); Save(p0, r0);
            clip.SampleAnimation(animatedModel, t); Save(p1, r1);
            idle.SampleAnimation(animatedModel, idleT); Save(pi, ri);
            for (int i = 0; i < bones.Length; i++)
            {
                bones[i].localRotation = ri[i] * (Quaternion.Inverse(r0[i]) * r1[i]);
                bones[i].localPosition = pi[i] + (p1[i] - p0[i]);
            }
            return;
        }

        // 遮罩：先播 Idle 記下來，再播攻擊動畫，遮罩外的骨頭還原成 Idle
        idle.SampleAnimation(animatedModel, idleT); Save(pi, ri);
        clip.SampleAnimation(animatedModel, t);
        bool throwClip = n == "Throw";
        for (int i = 0; i < bones.Length; i++)
        {
            string bn = bones[i].name;
            bool inMask = bn == "Body" || (throwClip ? (bn == "RockSocket" || bn.StartsWith("T1_")) : bn.StartsWith("T8_"));
            if (!inMask) { bones[i].localPosition = pi[i]; bones[i].localRotation = ri[i]; }
        }
    }

    void Save(Vector3[] p, Quaternion[] r)
    {
        for (int i = 0; i < bones.Length; i++) { p[i] = bones[i].localPosition; r[i] = bones[i].localRotation; }
    }

    Transform[] t8;
    void AimGrab(string clipName, float t)
    {
        if (t8 == null || t8.Length < 9 || !t8[0])
        {
            var list = new System.Collections.Generic.List<Transform>();
            var all = animatedModel.GetComponentsInChildren<Transform>(true);
            for (int i = 0; ; i++)
            {
                Transform b = System.Array.Find(all, x => x.name == $"T8_{i}");
                if (!b) break;
                list.Add(b);
            }
            t8 = list.ToArray();
        }
        Vector3 chest;
        var cam = FindAnyObjectByType<BossPreviewCamera>();
        if (playerOverride) chest = playerOverride.position + Vector3.up * playerChestHeight;
        else if (cam) chest = cam.transform.position - Vector3.up * 0.35f;   // 眼睛 → 胸口
        else
        {
            var rp = FindAnyObjectByType<PlayerRespawnPoint>();
            if (!rp) return;
            chest = rp.transform.position + Vector3.up * playerChestHeight;
        }
        float S = Mathf.Max(0.01f, modelScale);
        float lift = BossAttacks.AnimLiftAt(clipName, t);   // 玩家被抬高（公尺）；動畫裡觸手抬高 lift × S
        Vector3 fwd = Vector3.ProjectOnPlane(transform.rotation * Quaternion.Euler(0f, -facingYawOffset, 0f) * Vector3.forward, Vector3.up).normalized;
        Vector3 animPoint = transform.position + fwd * grabDistance * S + Vector3.up * (grabHeight + lift) * S;
        BossAttacks.RetargetChain(t8, animPoint, chest + Vector3.up * lift, 1f, BossAttacks.CoilScale(S));
    }

    void UpdatePlacement()
    {
        var sp = FindAnyObjectByType<BossSpawnPoint>();
        Vector3 pos = transform.position;
        if (followSpawnPoint && sp)
            pos = new Vector3(sp.transform.position.x, SeaArea.WaterSurfaceY + rootHeightFromWater, sp.transform.position.z);
        Quaternion rot = transform.rotation;
        if (facePlayerSpawn)
        {
            var rp = FindAnyObjectByType<PlayerRespawnPoint>();
            if (rp)
            {
                Vector3 to = Vector3.ProjectOnPlane(rp.transform.position - pos, Vector3.up);
                if (to.sqrMagnitude > 0.01f) rot = Quaternion.LookRotation(to) * Quaternion.Euler(0f, facingYawOffset + extraYaw, 0f);
            }
        }
        else rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);   // 只允許水平轉，不會躺平
        if ((transform.position - pos).sqrMagnitude > 1e-6f || Quaternion.Angle(transform.rotation, rot) > 0.01f)
            transform.SetPositionAndRotation(pos, rot);
    }
#endif
}
