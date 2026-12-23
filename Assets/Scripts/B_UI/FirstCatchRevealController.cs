// ════════════════════════════════════════════════════════
// [B｜介面] FirstCatchRevealController（首次捕獲展示動畫）    資料夾：Scripts/B_UI
// 用途：某種魚「第一次」被抓到時，播放展示動畫
//   1. 畫面變暗（黑色 0% → 70%，1 秒）
//   2. 魚的模型在玩家正前方從 0 放大到池子裡的大小（FishData.modelScale），全程順時針每秒轉 90 度
//      下方顯示「新發現！」＋魚名（跟著語言設定）
//   3. 播放音效（只播一次，不會被切掉），背景音樂暫時降低音量
//   4. 停留 5 秒後，魚縮小到 0、文字淡出、畫面恢復透明（同時進行，1 秒）
// 一次抓到好幾種新魚 → 排隊一隻一隻播，不會重疊
// 展示的魚只是模型：沒有碰撞、不能被抓、不會游、不擋魚叉；動畫期間玩家照常操作
// 上游：A5 FishCatchRecorder.OnFirstCatch（GameSaveManager 用 discoveredFishIds 判斷首次）
// 掛在哪：場景的「遊戲系統」空物件上（和 GameManager 同一個），把 fish unlock.mp3 拖進 Reveal Sound
//         沒掛的話遊戲開始時會自動建立一個（物件名 FirstCatchReveal (Auto)），但沒有音效
// 變暗用的 Shader：Assets/Shaders/Resources/FirstCatchRevealDim.shader（放在 Resources 才會被打包進 Quest）
// ════════════════════════════════════════════════════════
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class FirstCatchRevealController : MonoBehaviour
{
    public static FirstCatchRevealController Instance { get; private set; }
    /// <summary>正在展示某一隻魚（排隊等待中不算）；GameClearUI 用</summary>
    public static bool IsRevealing { get; private set; }

    [Header("時間（秒）")]
    [Tooltip("畫面變暗花幾秒")]
    public float dimInDuration = 1f;
    [Tooltip("魚從 0 放大到原本大小花幾秒")]
    public float popInDuration = 0.5f;
    [Tooltip("魚完全放大後停留幾秒（音效從這時開始播）")]
    public float showDuration = 5f;
    [Tooltip("魚縮小消失、畫面恢復透明花幾秒（兩個同時進行）")]
    public float popOutDuration = 1f;

    [Header("畫面變暗")]
    [Range(0f, 1f)] public float maxDimAlpha = 0.7f;
    public Color dimColor = Color.black;

    [Header("魚")]
    [Tooltip("每秒轉幾度（正值 = 從上往下看順時針）")]
    public float rotateSpeed = 90f;
    [Tooltip("魚出現在玩家眼睛前方幾公尺")]
    public float spawnDistance = 1.2f;
    [Tooltip("勾選：展示跟著玩家走（走路、跳躍、搖桿轉視角都會跟上）；不勾：固定在出現的位置")]
    public bool followPlayer = true;
    [Tooltip("轉頭超過幾度，展示才慢慢轉回正前方。小幅度轉頭不跟，不會黏在臉上晃")]
    [Range(0f, 60f)] public float followAngle = 25f;
    [Tooltip("跟上玩家位置 / 轉回正前方的速度（越大越快）")]
    public float followMoveSpeed = 12f;
    public float followTurnSpeed = 5f;
    [Tooltip("放大 / 縮小時有一點彈性（放大會稍微超過再縮回）")]
    public bool bouncyScale = true;

    [Header("大魚處理（保持池子裡的大小，改成放遠一點）")]
    [Tooltip("魚最多佔玩家視野幾度（越小，大魚會放越遠）")]
    [Range(10f, 90f)] public float maxViewAngle = 45f;
    [Tooltip("魚最遠放幾公尺；超過這個距離還放不下，才把魚縮小")]
    public float maxSpawnDistance = 3f;
    [Tooltip("魚放得比較遠時，文字也等比例放大，看起來和近的時候一樣大")]
    public bool scaleTextWithDistance = true;

    [Header("音效")]
    [Tooltip("拖入 Sounds/fish unlock.mp3")]
    public AudioClip revealSound;
    [Range(0f, 1f)] public float revealVolume = 1f;
    [Tooltip("音效輸出到哪個混音器群組（建議拖 Main_Mixer 的 SFX，才會跟設定頁的音效音量走；留空也能播）")]
    public UnityEngine.Audio.AudioMixerGroup revealOutput;

    [Header("背景音樂降低音量")]
    [Tooltip("要降低音量的背景音樂 AudioSource；留空 = 自動找場景裡正在循環播放的長音樂")]
    public List<AudioSource> musicSources = new List<AudioSource>();
    [Tooltip("降到原本音量的幾倍（0.3 = 剩 30%）")]
    [Range(0f, 1f)] public float musicDuckRatio = 0.3f;
    [Tooltip("音樂降低 / 恢復花幾秒")]
    public float musicFadeTime = 0.4f;

    [Header("文字")]
    [Tooltip("留空 = 思源宋體（和 HUD 一樣）")]
    public TMP_FontAsset font;
    public Color titleColor = new Color(1f, 0.85f, 0.3f);
    public Color nameColor = Color.white;
    [Tooltip("「新發現！」字的大小（公尺為單位的大概高度 × 10）")]
    public float titleFontSize = 0.9f;
    public float nameFontSize = 1.3f;
    [Tooltip("文字在魚下方多少公尺（從魚的底部算）")]
    public float textGap = 0.06f;

    // 繪製順序：遮罩（Transparent+100）→ 魚（3200）→ 文字（3300），魚和字才不會被黑色蓋住
    const int DimQueue = 3100;
    const int FishQueue = 3200;
    const int TextQueue = 3300;

    readonly Queue<FishData> pending = new Queue<FishData>();
    bool playing;

    Transform head;
    GameObject dimObject;
    Material dimMaterial;
    Transform currentPivot;          // 正在旋轉的魚（外層，負責縮放、旋轉）
    Transform currentTextRoot;
    // followPlayer 用：展示目前面向的水平角度、離眼睛多遠、平滑後的頭部位置
    float anchorYaw, displayDistance;
    Vector3 followedHead;
    bool turning;
    float displayScale = 1f;         // 魚太大、放到最遠還塞不下時 < 1
    readonly List<Material> tempMaterials = new List<Material>();

    AudioSource revealSource;
    readonly Dictionary<AudioSource, float> musicOriginalVolume = new Dictionary<AudioSource, float>();
    Coroutine musicFadeRoutine;
    bool musicDucked;

    // ---------- 自動建立（場景沒掛時） ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<FirstCatchRevealController>(FindObjectsInactive.Include)) return;
        var go = new GameObject("FirstCatchReveal (Auto)");
        DontDestroyOnLoad(go);
        go.AddComponent<FirstCatchRevealController>();
        Debug.LogWarning("[FirstCatchReveal] 場景沒有掛 FirstCatchRevealController，已自動建立（沒有音效）。" +
                         "請把元件掛到「遊戲系統」物件上，並拖入 fish unlock.mp3");
    }

    // ---------- 生命週期 ----------

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this); return; }
        Instance = this;

        revealSource = gameObject.AddComponent<AudioSource>();
        revealSource.playOnAwake = false;
        revealSource.loop = false;
        revealSource.spatialBlend = 0f;   // 2D：怎麼轉頭音量都一樣
        revealSource.ignoreListenerPause = true;
    }

    void OnEnable()
    {
        FishCatchRecorder.OnFirstCatch += Enqueue;
    }

    void OnDisable()
    {
        FishCatchRecorder.OnFirstCatch -= Enqueue;
        StopAllCoroutines();
        CleanupCurrent();
        if (dimObject) dimObject.SetActive(false);
        RestoreMusicImmediate();
        pending.Clear();
        playing = false;
        IsRevealing = false;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (dimMaterial) Destroy(dimMaterial);
        if (dimObject) Destroy(dimObject);
    }

    void Update()
    {
        if (!currentPivot) return;

        // 全程旋轉：繞世界 Y 軸，正值從上往下看是順時針
        currentPivot.Rotate(0f, rotateSpeed * Time.unscaledDeltaTime, 0f, Space.World);

    }

    // LateUpdate：等玩家這一幀移動完再跟，才不會慢半拍抖動
    void LateUpdate()
    {
        if (!followPlayer || !currentPivot || !head) return;
        float dt = Time.unscaledDeltaTime;

        // 方向：頭轉太多才轉回正前方
        Vector3 look = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (look.sqrMagnitude > 0.0001f)
        {
            float headYaw = Quaternion.LookRotation(look).eulerAngles.y;
            if (Mathf.Abs(Mathf.DeltaAngle(anchorYaw, headYaw)) > followAngle) turning = true;
            if (turning)
            {
                anchorYaw = Mathf.LerpAngle(anchorYaw, headYaw, 1f - Mathf.Exp(-followTurnSpeed * dt));
                if (Mathf.Abs(Mathf.DeltaAngle(anchorYaw, headYaw)) < 2f) turning = false;
            }
        }

        // 位置：平滑跟上頭；被傳送（重生）時直接跳過去
        followedHead = (head.position - followedHead).sqrMagnitude > 9f
            ? head.position
            : Vector3.Lerp(followedHead, head.position, 1f - Mathf.Exp(-followMoveSpeed * dt));

        Quaternion facing = Quaternion.Euler(0f, anchorYaw, 0f);
        currentPivot.position = followedHead + facing * Vector3.forward * displayDistance;
        if (currentTextRoot)
            currentTextRoot.SetPositionAndRotation(currentPivot.position + textLocalOffset, facing);
    }

    // ---------- 佇列 ----------

    /// <summary>加入一隻要展示的魚（也可以從其他程式直接呼叫來測試）</summary>
    public void Enqueue(FishData fish)
    {
        if (fish == null) return;
        Debug.Log($"[FirstCatchReveal] 收到首次捕獲：{fish.displayName}，排隊播放");
        pending.Enqueue(fish);
        if (!playing) StartCoroutine(PlayQueue());
    }

    IEnumerator PlayQueue()
    {
        playing = true;
        while (pending.Count > 0)
        {
            while (GameClearUI.IsShowing) yield return null;   // 第一次打倒 Boss：先播恭喜通關，再展示模型
            IsRevealing = true;
            yield return PlayReveal(pending.Dequeue());
            IsRevealing = false;
        }
        playing = false;
        StartCoroutine(RestoreMusicWhenSoundEnds());
    }

    // ---------- 一次完整的展示 ----------

    Vector3 textLocalOffset;
    TMP_Text titleText, nameText;

    IEnumerator PlayReveal(FishData fish)
    {
        if (!FindHead()) { Debug.LogWarning("[FirstCatchReveal] 找不到玩家相機，跳過動畫"); yield break; }

        EnsureDim();
        dimObject.SetActive(true);
        SetDimAlpha(0f);

        // 1. 畫面變暗
        yield return Tween(dimInDuration, t => SetDimAlpha(Mathf.Lerp(0f, maxDimAlpha, t)));
        SetDimAlpha(maxDimAlpha);

        // 2. 生成魚（scale 0），放大到池子裡的大小，文字淡入
        bool built = BuildFish(fish);
        if (built)
        {
            yield return Tween(popInDuration, t =>
            {
                float s = bouncyScale ? EaseOutBack(t) : EaseOutCubic(t);
                currentPivot.localScale = Vector3.one * (s * displayScale);
                SetTextAlpha(t);
            });
            currentPivot.localScale = Vector3.one * displayScale;
            SetTextAlpha(1f);
        }

        // 3. 播音效（只播一次，不切掉）＋背景音樂降低
        PlayRevealSound();

        // 4. 停留
        yield return WaitUnscaled(showDuration);

        // 5. 魚縮小、文字淡出、畫面恢復（同時）
        yield return Tween(popOutDuration, t =>
        {
            if (currentPivot)
            {
                float s = bouncyScale ? 1f - EaseInBack(t) : 1f - EaseInCubic(t);
                currentPivot.localScale = Vector3.one * (Mathf.Max(0f, s) * displayScale);
            }
            SetTextAlpha(1f - t);
            SetDimAlpha(Mathf.Lerp(maxDimAlpha, 0f, t));
        });

        CleanupCurrent();
        SetDimAlpha(0f);
        dimObject.SetActive(false);
    }

    // ---------- 魚 ----------

    bool BuildFish(FishData fish)
    {
        if (!fish.modelPrefab)
        {
            Debug.LogWarning($"[FirstCatchReveal] {fish.displayName} 沒有 modelPrefab，只顯示文字");
        }

        // 方向：眼睛正前方（只取水平方向，抬頭低頭時魚不會跑到天上或地上）
        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();

        // 外層 pivot：負責位置、旋轉、縮放動畫；先放在預設距離、scale 1 量大小
        var pivotGo = new GameObject($"FirstCatchReveal_{fish.fishId}");
        currentPivot = pivotGo.transform;
        currentPivot.SetPositionAndRotation(head.position + fwd * spawnDistance, Quaternion.LookRotation(-fwd, Vector3.up));
        currentPivot.localScale = Vector3.one;

        float halfHeight = 0.15f;      // 魚的一半高度
        float sweepRadius = 0.15f;     // 魚轉一圈時掃過的半徑（水平）
        if (fish.modelPrefab)
        {
            var model = Instantiate(fish.modelPrefab, currentPivot);
            model.transform.localPosition = Vector3.zero;
            model.transform.localScale = Vector3.one * fish.modelScale;   // 和池子裡一樣大
            // 方向跟池子裡游的魚用同一套算法（量長寬時 pivot 要先轉正）
            Quaternion pivotRot = currentPivot.rotation;
            currentPivot.rotation = Quaternion.identity;
            Fish.OrientModel(model, fish.modelPrefab, fish.modelYawOffset);
            currentPivot.rotation = pivotRot;

            MakeDisplayOnly(model);

            // 模型的軸心不一定在正中間 → 移到中心，旋轉時才會原地轉
            if (TryGetBounds(model, out Bounds b))
            {
                model.transform.position += currentPivot.position - b.center;
                halfHeight = b.extents.y;
                sweepRadius = new Vector2(b.extents.x, b.extents.z).magnitude;
            }
        }

        // 大魚放遠一點：讓魚（含轉圈掃過的範圍）只佔 maxViewAngle 度的視野
        float size = Mathf.Max(sweepRadius, halfHeight);
        float needed = sweepRadius + size / Mathf.Tan(maxViewAngle * 0.5f * Mathf.Deg2Rad);
        float distance = Mathf.Max(spawnDistance, needed);
        displayScale = 1f;
        if (distance > maxSpawnDistance)
        {
            // 放到最遠還太大 → 等比例縮小（距離和大小一起縮，剛好放在最遠處）
            displayScale = Mathf.Max(0.05f, maxSpawnDistance / needed);
            distance = Mathf.Max(spawnDistance, maxSpawnDistance);
            Debug.Log($"[FirstCatchReveal] {fish.displayName} 太大，展示時縮小成 {displayScale:0.00} 倍");
        }

        Vector3 center = head.position + fwd * distance;
        currentPivot.position = center;
        displayDistance = distance;
        anchorYaw = Quaternion.LookRotation(fwd).eulerAngles.y;
        followedHead = head.position;
        turning = false;

        float textScale = scaleTextWithDistance ? distance / Mathf.Max(0.1f, spawnDistance) : 1f;
        BuildText(fish, center, fwd, halfHeight * displayScale, textScale);
        currentPivot.localScale = Vector3.zero;
        return true;
    }

    // 只留外觀：拿掉碰撞、剛體、所有程式，關掉影子，改繪製順序
    void MakeDisplayOnly(GameObject model)
    {
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (var rb in model.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (var mb in model.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb);

        int ignoreRaycast = LayerMask.NameToLayer("Ignore Raycast");
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (ignoreRaycast >= 0) t.gameObject.layer = ignoreRaycast;

        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mats = r.materials;   // 產生複本，不會改到原本的材質
            foreach (var m in mats)
            {
                if (!m) continue;
                m.renderQueue = FishQueue;
                tempMaterials.Add(m);
            }
            r.materials = mats;
        }
    }

    static bool TryGetBounds(GameObject go, out Bounds bounds)
    {
        bounds = default;
        bool has = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (!has) { bounds = r.bounds; has = true; }
            else bounds.Encapsulate(r.bounds);
        }
        return has;
    }

    // ---------- 文字 ----------

    void BuildText(FishData fish, Vector3 center, Vector3 fwd, float halfHeight, float textScale)
    {
        var root = new GameObject("FirstCatchReveal_Text").transform;
        currentTextRoot = root;
        textLocalOffset = Vector3.down * (halfHeight + textGap * textScale);
        root.position = center + textLocalOffset;
        root.rotation = Quaternion.LookRotation(fwd, Vector3.up);   // 文字正面朝向玩家
        root.localScale = Vector3.one * textScale;

        TMP_FontAsset f = font ? font : PlayerHUD.SharedFont;

        titleText = MakeText(root, "Title", Loc.Get("reveal_new_fish", "新發現！"), f, titleFontSize, titleColor, 0f);
        nameText = MakeText(root, "Name", Loc.FishName(fish), f, nameFontSize, nameColor, -titleFontSize * 0.12f);
        SetTextAlpha(0f);
    }

    TMP_Text MakeText(Transform parent, string name, string content, TMP_FontAsset f, float size, Color color, float y)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, y, 0f);

        var t = go.AddComponent<TextMeshPro>();
        if (f) t.font = f;
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.rectTransform.sizeDelta = new Vector2(3f, size * 0.15f);   // 寬 3 m，名字不會被換行
        t.rectTransform.pivot = new Vector2(0.5f, 1f);
        t.fontMaterial.renderQueue = TextQueue;   // fontMaterial 是複本，不影響其他文字
        // 文字永遠畫在最上層：魚轉圈時就算轉到文字前面，也不會把字擋住
        t.fontMaterial.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
        tempMaterials.Add(t.fontMaterial);
        return t;
    }

    void SetTextAlpha(float a)
    {
        if (titleText) titleText.alpha = a;
        if (nameText) nameText.alpha = a;
    }

    // ---------- 變暗遮罩 ----------

    void EnsureDim()
    {
        if (dimObject)
        {
            if (head && dimObject.transform.parent != head) dimObject.transform.SetParent(head, false);
            return;
        }

        Shader shader = Resources.Load<Shader>("FirstCatchRevealDim");
        if (!shader) shader = Shader.Find("Hidden/SOF/FirstCatchRevealDim");
        if (!shader)
        {
            Debug.LogError("[FirstCatchReveal] 找不到 FirstCatchRevealDim.shader（要放在 Assets/Shaders/Resources/）");
            shader = Shader.Find("Sprites/Default");
        }

        dimMaterial = new Material(shader) { renderQueue = DimQueue };

        // 包住頭的小球：從裡面看出去整個視野都會被蓋到（VR 兩眼都有效）
        dimObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dimObject.name = "FirstCatchReveal_Dim";
        Destroy(dimObject.GetComponent<Collider>());
        dimObject.transform.SetParent(head, false);
        dimObject.transform.localPosition = Vector3.zero;
        dimObject.transform.localScale = Vector3.one * 0.6f;   // 半徑 0.3 m，比相機近平面大
        var r = dimObject.GetComponent<MeshRenderer>();
        r.sharedMaterial = dimMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        dimObject.SetActive(false);
    }

    void SetDimAlpha(float a)
    {
        if (!dimMaterial) return;
        Color c = dimColor;
        c.a = a;
        dimMaterial.SetColor("_Color", c);
    }

    // ---------- 音效與背景音樂 ----------

    void PlayRevealSound()
    {
        if (!revealSound) return;
        revealSource.outputAudioMixerGroup = revealOutput;
        revealSource.PlayOneShot(revealSound, revealVolume);   // 不會切掉上一個，播完自然結束
        DuckMusic();
    }

    void DuckMusic()
    {
        if (musicDucked) return;
        musicDucked = true;

        CollectMusicSources();
        musicOriginalVolume.Clear();
        foreach (var s in musicSources)
            if (s) musicOriginalVolume[s] = s.volume;

        if (musicFadeRoutine != null) StopCoroutine(musicFadeRoutine);
        musicFadeRoutine = StartCoroutine(FadeMusic(musicDuckRatio));
    }

    IEnumerator RestoreMusicWhenSoundEnds()
    {
        // 音效播完、而且沒有新的展示在排隊，才把音樂調回來
        while (revealSource && revealSource.isPlaying && !playing) yield return null;
        if (playing || !musicDucked) yield break;

        musicDucked = false;
        if (musicFadeRoutine != null) StopCoroutine(musicFadeRoutine);
        musicFadeRoutine = StartCoroutine(FadeMusic(1f));
    }

    IEnumerator FadeMusic(float ratio)
    {
        var start = new Dictionary<AudioSource, float>();
        foreach (var kv in musicOriginalVolume) if (kv.Key) start[kv.Key] = kv.Key.volume;

        yield return Tween(musicFadeTime, t =>
        {
            foreach (var kv in musicOriginalVolume)
                if (kv.Key && start.TryGetValue(kv.Key, out float from))
                    kv.Key.volume = Mathf.Lerp(from, kv.Value * ratio, t);
        });
        musicFadeRoutine = null;
    }

    void RestoreMusicImmediate()
    {
        if (!musicDucked) return;
        foreach (var kv in musicOriginalVolume) if (kv.Key) kv.Key.volume = kv.Value;
        musicDucked = false;
    }

    void CollectMusicSources()
    {
        musicSources.RemoveAll(s => !s);
        if (musicSources.Count > 0) return;

        // 自動找：正在循環播放、長度超過 20 秒的音樂
        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (s == revealSource || !s.clip) continue;
            if (s.loop && s.isPlaying && s.clip.length > 20f) musicSources.Add(s);
        }
        if (musicSources.Count == 0)
            Debug.Log("[FirstCatchReveal] 沒找到背景音樂 AudioSource，不降低音量（可在 Inspector 指定 Music Sources）");
    }

    // ---------- 共用 ----------

    bool FindHead()
    {
        if (head) return true;
        // 先找標成 MainCamera 的相機，找不到就找 VR 頭盔相機（有輸出到雙眼的那顆）
        var cam = Camera.main;
        if (!cam)
        {
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (!c.isActiveAndEnabled || c.targetTexture) continue;
                if (c.stereoTargetEye != StereoTargetEyeMask.None) { cam = c; break; }
                if (!cam) cam = c;
            }
        }
        if (!cam) return false;
        head = cam.transform;
        return true;
    }

    void CleanupCurrent()
    {
        if (currentPivot) Destroy(currentPivot.gameObject);
        if (currentTextRoot) Destroy(currentTextRoot.gameObject);
        currentPivot = null;
        currentTextRoot = null;
        titleText = nameText = null;
        foreach (var m in tempMaterials) if (m) Destroy(m);
        tempMaterials.Clear();
    }

    static IEnumerator WaitUnscaled(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    // 用 unscaledDeltaTime：遊戲暫停（timeScale = 0）時動畫也不會卡住
    static IEnumerator Tween(float duration, System.Action<float> step)
    {
        if (duration <= 0f) { step(1f); yield break; }
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            step(Mathf.Clamp01(t / duration));
            yield return null;
        }
        step(1f);
    }

    static float EaseOutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
    static float EaseInCubic(float t) => t * t * t;
    static float EaseOutBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f); }
    static float EaseInBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; return c3 * t * t * t - c1 * t * t; }

    // ---------- 測試 ----------

    [Header("測試（Play 模式中按右上角 ⋮ 選單）")]
    public FishData testFish;

    [ContextMenu("測試：播放 Test Fish 的展示動畫")]
    void TestPlay()
    {
        if (!Application.isPlaying) { Debug.Log("[FirstCatchReveal] 請在 Play 模式中測試"); return; }
        if (testFish) Enqueue(testFish);
        else Debug.Log("[FirstCatchReveal] 先把一個 FishData 拖進 Test Fish");
    }

#if UNITY_EDITOR
    // 掛上元件時自動找 fish unlock.mp3
    void Reset()
    {
        foreach (var guid in UnityEditor.AssetDatabase.FindAssets("fish unlock t:AudioClip"))
        {
            revealSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (revealSound) break;
        }
    }
#endif
}
