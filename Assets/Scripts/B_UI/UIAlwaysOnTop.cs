// ════════════════════════════════════════════════════════
// [B7｜UI] UIAlwaysOnTop    資料夾：Scripts/B_UI
// 用途：讓指定的 UI 永遠畫在最上層，不會被 Boss 模型、島、雨擋住（深度測試改成 Always）
// 掛在哪：場景裡建一個空物件（例如叫 UIOnTop），加上這支腳本
// 要置頂的 UI：
//   1. 場景裡本來就有的 Canvas → 拖進 Canvases 清單（子物件、裡面的 Canvas 都會一起處理）
//   2. 遊戲中才產生的 Canvas（例如 B PlayerHUD 的 MoneyCanvas / HealthBarCanvas）→ 名字填進 Runtime Canvas Names
// 原理：把 UI 用的材質（Image、TextMeshPro 都算）複製一份，設成 ZTest Always、Render Queue 4000（Overlay）
//       同一種材質只複製一份，不會打斷合批；停用這個元件會還原成原本的材質
// 每隔 Rescan Interval 秒重新掃一次，之後才打開的面板、新加的文字也會被處理到
// ════════════════════════════════════════════════════════
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class UIAlwaysOnTop : MonoBehaviour
{
    [Tooltip("要置頂的 Canvas（場景裡本來就有的）")]
    public List<Canvas> canvases = new List<Canvas>();

    [Tooltip("遊戲中才產生的 Canvas，用名字找（完全一樣才算）")]
    public List<string> runtimeCanvasNames = new List<string> { "MoneyCanvas", "HealthBarCanvas" };

    [Tooltip("多久重新掃一次（秒）")]
    public float rescanInterval = 0.5f;

    [Tooltip("Render Queue：4000 = Overlay，會畫在雨、透明特效之後")]
    public int renderQueue = 4000;

    static readonly int ZTestId = Shader.PropertyToID("unity_GUIZTestMode");

    // 原本的材質 → 置頂版的材質
    readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
    readonly HashSet<Material> ourMaterials = new HashSet<Material>();
    // 記住每個 UI 原本的材質，停用時還原
    readonly Dictionary<Graphic, Material> originalGraphic = new Dictionary<Graphic, Material>();
    readonly Dictionary<TMP_Text, Material> originalText = new Dictionary<TMP_Text, Material>();
    readonly List<Canvas> found = new List<Canvas>();
    float nextScan;

    void OnEnable() => nextScan = 0f;

    void LateUpdate()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + Mathf.Max(0.1f, rescanInterval);
        Scan();
    }

    [ContextMenu("立刻重新掃描")]
    public void Scan()
    {
        found.Clear();
        foreach (var c in canvases) if (c) found.Add(c);
        if (runtimeCanvasNames.Count > 0)
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (runtimeCanvasNames.Contains(c.name) && !found.Contains(c)) found.Add(c);

        foreach (var c in found) Apply(c.transform);
    }

    void Apply(Transform root)
    {
        // TextMeshPro：換字型材質（同一個字型的文字共用一份）
        foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
        {
            var src = t.fontSharedMaterial;
            if (!src || ourMaterials.Contains(src)) continue;
            if (!originalText.ContainsKey(t)) originalText[t] = src;
            t.fontSharedMaterial = GetCopy(src);
        }

        // Image、RawImage 等其他 UI
        foreach (var g in root.GetComponentsInChildren<Graphic>(true))
        {
            if (g is TMP_Text || g is TMP_SubMeshUI) continue;   // 文字上面處理過了
            var src = g.material;   // 沒設定時會拿到 Unity 預設的 UI 材質
            if (!src || ourMaterials.Contains(src)) continue;
            if (!originalGraphic.ContainsKey(g)) originalGraphic[g] = g.material == g.defaultMaterial ? null : src;
            g.material = GetCopy(src);
        }
    }

    Material GetCopy(Material src)
    {
        if (copies.TryGetValue(src, out var m) && m) return m;
        m = new Material(src) { name = src.name + " (OnTop)" };
        m.SetInt(ZTestId, (int)CompareFunction.Always);   // Unity UI 和 TextMeshPro 的 Shader 都看這個值
        m.renderQueue = renderQueue;
        copies[src] = m;
        ourMaterials.Add(m);
        return m;
    }

    void OnDisable()
    {
        // 還原成原本的材質
        foreach (var kv in originalText) if (kv.Key) kv.Key.fontSharedMaterial = kv.Value;
        foreach (var kv in originalGraphic) if (kv.Key) kv.Key.material = kv.Value;
        originalText.Clear();
        originalGraphic.Clear();
    }

    void OnDestroy()
    {
        foreach (var m in ourMaterials) if (m) Destroy(m);
        ourMaterials.Clear();
        copies.Clear();
    }
}
