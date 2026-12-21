// ════════════════════════════════════════════════════════
// [B｜介面] DeathScreenUI    資料夾：Scripts/B_UI
// 用途：死亡畫面（文字 + 倒數 + 淡出淡入）與受傷時的紅色閃光
// 重要：VR 看不到 Screen Space - Overlay 的 Canvas，所以這裡用 World Space，
//       掛在頭盔相機前方 distance 公尺（預設 1.5），頭轉到哪畫面就跟到哪
//       2026-12-22：原本 0.2 公尺太近（VR 裡眼睛對不到焦）。改成 1.5 公尺並等比例放大，看起來一樣大；
//       畫面改成永遠畫在最上層（ZTest Always），所以不會被牆、Boss 擋住
// 用法：什麼都不用做，PlayerHealth 開始時會自動生成一個（物件名 DeathScreen (Auto)）
//       想自己調字型或距離：在場景放一個空物件掛這支腳本，再拖到 PlayerHealth 的 Death Screen 欄位
// ════════════════════════════════════════════════════════
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class DeathScreenUI : MonoBehaviour
{
    [Header("外觀")]
    [Tooltip("留空會自動用專案裡的思源宋體（SourceHanSerif-Medium SDF）")]
    public TMP_FontAsset font;
    [Tooltip("畫面離眼睛多遠（公尺）。整塊會等比例放大，看起來一樣大，只是眼睛對焦比較舒服；永遠畫在最上層，不會被牆擋住")]
    public float distance = 1.5f;
    [Tooltip("文字大小倍率（1 = 原本的大小）")]
    public float textScale = 1f;
    [Tooltip("倒數文字，{0} 會換成秒數")]
    public string countdownFormat = "{0} 秒後在小屋前復活";

    [Header("時間")]
    public float fadeToDeathTime = 0.6f;   // 死亡時畫面變暗
    public float fadeBlackTime = 0.3f;     // 傳送前全黑
    public float fadeInTime = 0.6f;        // 重生後亮回來
    [Range(0f, 1f)] public float deathDarkness = 0.85f;   // 死亡畫面的暗度（1 = 全黑）

    [Header("受傷閃光")]
    public Color damageColor = new Color(0.8f, 0f, 0f, 0.35f);
    public float damageFlashTime = 0.35f;

    Canvas canvas;
    Image black, red;
    TMP_Text title, countdown;
    Coroutine fadeRoutine, flashRoutine;

    public static DeathScreenUI CreateDefault()
    {
        var existing = FindAnyObjectByType<DeathScreenUI>();
        if (existing) return existing;
        return new GameObject("DeathScreen (Auto)").AddComponent<DeathScreenUI>();
    }

    void Awake() => Build();

    void Build()
    {
        var cam = Camera.main;
        if (!cam) { Debug.LogError("[DeathScreen] 找不到 Main Camera"); return; }

        if (!font) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/SourceHanSerif-Medium SDF");
        if (!font) font = TMP_Settings.defaultFontAsset;

        // 原本：在 0.2m 距離時 1 單位 = 0.2 mm（整塊 4m x 4m 蓋滿視野）
        // 現在依距離等比例放大，不管放多遠看起來都一樣大
        float d = Mathf.Max(0.05f, distance);
        var root = new GameObject("DeathCanvas", typeof(RectTransform));
        root.transform.SetParent(cam.transform, false);
        root.transform.localPosition = new Vector3(0f, 0f, d);
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one * (0.0002f * d / 0.2f);
        canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 1000;
        ((RectTransform)root.transform).sizeDelta = new Vector2(20000f, 20000f);

        black = MakeImage(root.transform, "Black", new Color(0, 0, 0, 0));
        red = MakeImage(root.transform, "DamageFlash", new Color(damageColor.r, damageColor.g, damageColor.b, 0));
        title = MakeText(root.transform, "Title", 150 * textScale, new Vector2(0, 120 * textScale));
        countdown = MakeText(root.transform, "Countdown", 80 * textScale, new Vector2(0, -80 * textScale));

        // 永遠畫在最上層：不會被牆、島、Boss 擋住
        foreach (var img in new[] { black, red }) img.material = OnTop(img.material);
        foreach (var t in new[] { title, countdown }) t.fontSharedMaterial = OnTop(t.fontSharedMaterial);

        canvas.enabled = false;   // 平常不顯示，省效能
    }

    static Material OnTop(Material src)
    {
        if (!src) return src;
        var m = new Material(src) { name = src.name + " (OnTop)" };
        m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        m.renderQueue = 4000;
        return m;
    }

    Image MakeImage(Transform parent, string name, Color c)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    TMP_Text MakeText(Transform parent, string name, float size, Vector2 pos)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(3000f, 300f) * Mathf.Max(1f, textScale);
        rt.anchoredPosition = pos;
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font) t.font = font;
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(1, 1, 1, 0);
        t.raycastTarget = false;
        t.text = "";
        return t;
    }

    // ── PlayerHealth 呼叫 ──────────────────────────────

    public void ShowDeath(string message)
    {
        if (!canvas) return;
        canvas.enabled = true;
        title.text = message;
        countdown.text = "";
        red.color = new Color(red.color.r, red.color.g, red.color.b, 0f);
        Restart(ref fadeRoutine, Fade(deathDarkness, 1f, fadeToDeathTime));
    }

    public void SetCountdown(int seconds)
    {
        if (countdown) countdown.text = Loc.Format("death_countdown", countdownFormat, seconds);
    }

    public IEnumerator FadeToBlack()
    {
        if (!canvas) yield break;
        canvas.enabled = true;   // 平常掉海時沒有先 ShowDeath，這裡要自己打開
        StopRoutine(ref fadeRoutine);
        yield return Fade(1f, 0f, fadeBlackTime);   // 全黑、文字淡出
    }

    public IEnumerator FadeIn()
    {
        if (!canvas) yield break;
        StopRoutine(ref fadeRoutine);
        yield return Fade(0f, 0f, fadeInTime);
        canvas.enabled = false;
    }

    public void FlashDamage()
    {
        if (!canvas) return;
        Restart(ref flashRoutine, Flash());
    }

    // ── 內部 ──────────────────────────────────────────

    IEnumerator Fade(float targetBlack, float targetText, float duration)
    {
        float startBlack = black.color.a, startText = title.color.a;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = t / duration;
            SetAlpha(Mathf.Lerp(startBlack, targetBlack, k), Mathf.Lerp(startText, targetText, k));
            yield return null;
        }
        SetAlpha(targetBlack, targetText);
    }

    IEnumerator Flash()
    {
        canvas.enabled = true;
        for (float t = 0f; t < damageFlashTime; t += Time.deltaTime)
        {
            red.color = new Color(damageColor.r, damageColor.g, damageColor.b, damageColor.a * (1f - t / damageFlashTime));
            yield return null;
        }
        red.color = new Color(damageColor.r, damageColor.g, damageColor.b, 0f);
        if (black.color.a <= 0.001f) canvas.enabled = false;   // 沒有在死亡畫面才關掉
    }

    void SetAlpha(float blackA, float textA)
    {
        black.color = new Color(0, 0, 0, blackA);
        title.color = new Color(1, 1, 1, textA);
        countdown.color = new Color(1, 1, 1, textA);
    }

    void Restart(ref Coroutine slot, IEnumerator routine)
    {
        StopRoutine(ref slot);
        slot = StartCoroutine(routine);
    }

    void StopRoutine(ref Coroutine slot)
    {
        if (slot != null) StopCoroutine(slot);
        slot = null;
    }
}
