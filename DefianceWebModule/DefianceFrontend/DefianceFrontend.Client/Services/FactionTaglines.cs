namespace DefianceFrontend.Client.Services;

/// <summary>
/// Faction taglines shared by the landing page and the faction pages.
/// </summary>
public static class FactionTaglines
{
    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["soviet"] = "Mother Russia has more men than the enemy has bullets.",
        ["german"] = "Fewer men, better machines, and the discipline to hold the line.",
        ["aef"] = "Fast, well supplied, and ready to bring every weapon to bear at once.",
        ["british"] = "Methodical, patient, and never in a hurry to lose.",
        ["west_german"] = "The last of the best, striking hard with what little remains.",
    };

    public static string For(string key) => All.TryGetValue(key, out string? line) ? line : "—";
}
