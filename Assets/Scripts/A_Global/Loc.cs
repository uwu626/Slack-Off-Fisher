// ════════════════════════════════════════════════════════
// [A10｜全域管理] Loc    資料夾：Scripts/A_Global
// 用途：程式裡要顯示的文字，統一從 Localization.csv 取（中 / 英切換跟著 SettingsManager）
// 命名規則（組內約定）：
//   語言 Key：name_abcdef（全小寫、去掉底線），例：name_loachchen、name_harpoon
//   ID      ：abc_def（小寫加底線），例：loach_chen、boss_bait
//   程式變數：AbcDef
// 用法：Loc.Get("hud_weapon", "武器：{0}")、Loc.FishName(fishData)、Loc.ToolName(toolData)
//       CSV 找不到 Key 或場景沒有 SettingsManager 時，回傳第二個參數（備用文字）
// ════════════════════════════════════════════════════════
using UnityEngine;

public static class Loc
{
    /// <summary>ID（abc_def）→ 語言 Key（name_abcdef）</summary>
    public static string NameKey(string id) => "name_" + (id ?? "").Replace("_", "").ToLowerInvariant();

    public static string Get(string key, string fallback)
    {
        var m = SettingsManager.Instance;
        if (m == null)
        {
            m = Object.FindFirstObjectByType<SettingsManager>(FindObjectsInactive.Include);
            if (m == null) return fallback;
            m.EnsureInitialized();
        }
        string s = m.GetLocalizedText(key);
        return string.IsNullOrEmpty(s) || s.StartsWith("[Missing") ? fallback : s;
    }

    public static string Format(string key, string fallback, params object[] args)
    {
        string f = Get(key, fallback);
        try { return string.Format(f, args); }
        catch (System.FormatException) { return string.Format(fallback, args); }
    }

    public static string FishName(FishData f) => f ? Get(NameKey(f.fishId), f.displayName) : "";
    public static string ToolName(ToolData t) => t ? Get(NameKey(t.toolId), t.toolName) : "";
}
