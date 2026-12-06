using System.Text.Json;
using CoH2.Dps;

namespace DefianceFrontend.Client.Services;

/// A right-aligned cost chip: a coloured dot plus the value, matching the .cost style.
public sealed record CostChip(string Dot, string Value);

/// A labelled block in the entry's stat column. Chips replace the single value when given;
/// an empty chip list renders the "—" placeholder.
public sealed record StatBlock(string Label, string? Value = null, IReadOnlyList<CostChip>? Chips = null);

/// Shared display formatting so every page renders the same numbers the same way.
/// Missing or non-finite values always render as the "—" placeholder; a real 0 renders as 0.
public static class Format
{
    /// Fallback art for entries whose image is not authored yet.
    public const string PlaceholderImage = "img/defdeflogo_border.png";

    /// Authored large artwork for a manual entry (site-root relative), or the placeholder when
    /// no image is written. Unit entries use this as the detail-page portrait; faction entries
    /// use it as their badge. Never a guessed path.
    public static string ImageSrc(JsonElement entry) =>
        JsonText(entry, "image") is { Length: > 0 } path ? path : PlaceholderImage;

    /// Authored small icon for a manual entry, or the placeholder when no icon is written.
    /// Units appear as icons everywhere except the unit detail page; a portrait never shrinks
    /// into a row, so this reads `icon` only and falls back to the placeholder.
    public static string IconSrc(JsonElement entry) =>
        JsonText(entry, "icon") is { Length: > 0 } path ? path : PlaceholderImage;

    public static double? JsonNum(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : null;

    public static string? JsonStr(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    /// Same lookup with an empty string instead of null, for callers that concatenate or split directly.
    public static string JsonText(JsonElement e, string name) => JsonStr(e, name) ?? "";

    public static IReadOnlyList<string> JsonStrList(JsonElement e, string name)
    {
        var list = new List<string>();
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Array)
            foreach (var item in v.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString()!);
        return list;
    }

    /// Authored description text split into display lines; blank lines are dropped.
    public static IReadOnlyList<string> Lines(string? text) =>
        string.IsNullOrEmpty(text)
            ? Array.Empty<string>()
            : text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // Mirrors unit.html num: two decimals, JS Math.round == floor(x + 0.5).
    public static string Num(double? v) =>
        v.HasValue && double.IsFinite(v.Value) ? (DpsEngine.Round(v.Value * 100) / 100).ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";

    public static string Secs(double? v) =>
        v.HasValue && double.IsFinite(v.Value) ? $"{(long)DpsEngine.Round(v.Value)}s" : "—";

    /// Fraction rendered as a percentage with two decimals.
    public static string Pct(double? v) =>
        v.HasValue && double.IsFinite(v.Value) ? (DpsEngine.Round(v.Value * 10000) / 100).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%" : "—";

    public static string TitleCase(string key) =>
        string.Concat(key.Split('_').Select(w => w.Length == 0 ? w : char.ToUpper(w[0]) + w[1..]));

    /// Hover text for a cost dot; keys are the exporter's cost names. Shared by the unit
    /// sidebar, faction rows, building cards and construct rows.
    private static readonly Dictionary<string, string> CostTips = new(StringComparer.Ordinal)
    {
        ["time"] = "Build time",
        ["manpower"] = "Manpower",
        ["munitions"] = "Munitions",
        ["fuel"] = "Fuel",
        ["population"] = "Population",
    };

    public static string CostTip(string cls) =>
        CostTips.TryGetValue(cls, out string? tip) ? tip : TitleCase(cls);

    /// Display name from a blueprint key: each caller names the internal markers to drop
    /// (defiance, mp, defunc, construction, ai). Falls back to the plain title case.
    public static string DisplayName(string key, params string[] drop)
    {
        var dropped = drop as IReadOnlyList<string> ?? Array.Empty<string>();
        var tokens = key.Split('_')
            .Where(t => t.Length > 0 && !dropped.Contains(t))
            .Select(w => char.ToUpper(w[0]) + w[1..])
            .ToList();
        return tokens.Count > 0 ? string.Join(' ', tokens) : TitleCase(key);
    }

    /// Display title for a squad: authored manual copy first, then an alphabetic exported
    /// ScreenName, then the blueprint key with its internal markers dropped.
    public static string Title(string? authoredName, string? exportedScreenName, string key, params string[] drop) =>
        !string.IsNullOrEmpty(authoredName) ? authoredName
        : exportedScreenName is { Length: > 0 } sn && sn.All(char.IsLetter) ? sn : DisplayName(key, drop);
}
