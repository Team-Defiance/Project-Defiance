using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using CoH2.Dps;

// Dependency-free runner: argv[0] = repo root (deploy.yml passes the CI workspace; default "."
// covers local dotnet run). fixtures.json + golden.json are committed under this project's
// data/ so CI has them; golden.json is regenerated locally by scratch/golden.mjs against the
// external reference engine.js/pages.js and committed. Asserts the C# engine reproduces the
// reference JS numbers within 1e-9.

sealed class Fixture
{
    [JsonPropertyName("weapons")] public Dictionary<string, WeaponData> Weapons { get; set; } = new();
}

sealed class DpsCase
{
    [JsonPropertyName("weapon")] public string Weapon { get; set; } = "";
    [JsonPropertyName("cover")] public int Cover { get; set; }
    [JsonPropertyName("types")] public List<string> Types { get; set; } = new();
    [JsonPropertyName("armor")] public double Armor { get; set; }
    [JsonPropertyName("size")] public double Size { get; set; }
    [JsonPropertyName("moving")] public bool Moving { get; set; }
    [JsonPropertyName("values")] public List<double> Values { get; set; } = new();
}

sealed class BallisticCase
{
    [JsonPropertyName("weapon")] public string Weapon { get; set; } = "";
    [JsonPropertyName("cover")] public int Cover { get; set; }
    [JsonPropertyName("values")] public List<double> Values { get; set; } = new();
}

sealed class DotCase
{
    [JsonPropertyName("weapon")] public string Weapon { get; set; } = "";
    [JsonPropertyName("cover")] public int Cover { get; set; }
    [JsonPropertyName("armor")] public double Armor { get; set; }
    [JsonPropertyName("stacks")] public double Stacks { get; set; }
    [JsonPropertyName("values")] public List<double> Values { get; set; } = new();
}

sealed class ModCase
{
    [JsonPropertyName("weapon")] public string Weapon { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("operation")] public string Operation { get; set; } = "";
    [JsonPropertyName("value")] public double Value { get; set; }
    [JsonPropertyName("accuracy")] public List<double> Accuracy { get; set; } = new();
    [JsonPropertyName("damage")] public List<double> Damage { get; set; } = new();
    [JsonPropertyName("cooldown")] public List<double> Cooldown { get; set; } = new();
    [JsonPropertyName("reload")] public List<double> Reload { get; set; } = new();
    [JsonPropertyName("rangeMax")] public double RangeMax { get; set; }
    [JsonPropertyName("burstDuration")] public List<double> BurstDuration { get; set; } = new();
    [JsonPropertyName("burstRof")] public List<double> BurstRof { get; set; } = new();
    [JsonPropertyName("penetration")] public List<double> Penetration { get; set; } = new();
    [JsonPropertyName("scatter")] public List<double>? Scatter { get; set; }
    [JsonPropertyName("dpsAt15")] public double DpsAt15 { get; set; }
}

sealed class Golden
{
    [JsonPropertyName("dps")] public List<DpsCase> Dps { get; set; } = new();
    [JsonPropertyName("ballistic")] public List<BallisticCase> Ballistic { get; set; } = new();
    [JsonPropertyName("dot")] public List<DotCase> Dot { get; set; } = new();
    [JsonPropertyName("modifiers")] public List<ModCase> Modifiers { get; set; } = new();
}

static class Program
{
    const double EPS = 1e-9;
    static int checks, failures;

    static void Check(string what, double got, double expected)
    {
        checks++;
        if (!(Math.Abs(got - expected) <= EPS))
        {
            failures++;
            Console.WriteLine($"FAIL {what}: got {got} expected {expected}");
        }
    }

    static void CheckList(string what, IReadOnlyList<double> got, IReadOnlyList<double> expected)
    {
        if (got.Count != expected.Count)
        {
            failures++;
            Console.WriteLine($"FAIL {what}: length {got.Count} vs {expected.Count}");
            return;
        }
        for (int i = 0; i < expected.Count; i++) Check($"{what}[{i}]", got[i], expected[i]);
    }

    static int Main(string[] argv)
    {
        var dataDir = Path.Combine(argv.Length > 0 ? argv[0] : ".", "exporter", "CoH2.Dps.Tests", "data");
        var fixture = JsonSerializer.Deserialize<Fixture>(
            File.ReadAllText(Path.Combine(dataDir, "fixtures.json")))!;
        var weapons = fixture.Weapons;
        var golden = JsonSerializer.Deserialize<Golden>(
            File.ReadAllText(Path.Combine(dataDir, "golden.json")))!;

        foreach (var c in golden.Dps)
        {
            var engine = new DpsEngine
            {
                Cover = c.Cover,
                TargetTypes = c.Types,
                TargetArmor = c.Armor,
                TargetSize = c.Size,
                DotStacks = 1,
            };
            var w = weapons[c.Weapon].Clone();
            CheckList($"dps {c.Weapon} c{c.Cover} t{string.Join(",", c.Types)} a{c.Armor} s{c.Size} m{c.Moving}",
                engine.FullRangeDps(w, c.Moving, true), c.Values);
        }

        foreach (var c in golden.Ballistic)
        {
            var engine = new DpsEngine { Cover = c.Cover, TargetTypes = new() { "infantry" } };
            var w = weapons[c.Weapon].Clone();
            CheckList($"ballistic {c.Weapon} c{c.Cover}", engine.FullRangeDps(w, false, false), c.Values);
        }

        foreach (var c in golden.Dot)
        {
            var engine = new DpsEngine
            {
                Cover = c.Cover,
                TargetTypes = new() { "infantry" },
                TargetArmor = c.Armor,
                DotStacks = c.Stacks,
            };
            var w = weapons[c.Weapon].Clone();
            CheckList($"dot {c.Weapon} c{c.Cover} a{c.Armor} x{c.Stacks}",
                engine.FullRangeDps(w, false, true), c.Values);
        }

        foreach (var m in golden.Modifiers)
        {
            var w = weapons[m.Weapon].Clone();
            DpsEngine.ApplyModifier(w, m.Type, m.Operation, m.Value);
            DpsEngine.FillRange(w.Range);
            string tag = $"mod {m.Weapon} {m.Type}/{m.Operation}/{m.Value}";
            CheckList(tag + " accuracy", new[] { w.Accuracy.Near!.Value, w.Accuracy.Mid!.Value, w.Accuracy.Far!.Value }, m.Accuracy);
            CheckList(tag + " damage", new[] { w.Damage.Min!.Value, w.Damage.Max!.Value }, m.Damage);
            CheckList(tag + " cooldown", new[] { w.Cooldown.Duration.Min!.Value, w.Cooldown.Duration.Max!.Value }, m.Cooldown);
            CheckList(tag + " reload", new[] { w.Reload.Duration.Min!.Value, w.Reload.Duration.Max!.Value }, m.Reload);
            Check(tag + " rangeMax", w.Range.Max, m.RangeMax);
            CheckList(tag + " burstDuration", new[] { w.Burst.Duration.Min!.Value, w.Burst.Duration.Max!.Value }, m.BurstDuration);
            CheckList(tag + " burstRof", new[] { w.Burst.RateOfFire.Min!.Value, w.Burst.RateOfFire.Max!.Value }, m.BurstRof);
            CheckList(tag + " penetration", new[] { w.Penetration.Near!.Value, w.Penetration.Mid!.Value, w.Penetration.Far!.Value }, m.Penetration);
            if (m.Scatter is not null)
                CheckList(tag + " scatter",
                    new[] { w.Scatter!.AngleScatter, w.Scatter.DistanceScatterOffset, w.Scatter.DistanceScatterRatio, w.Scatter.DistanceScatterMax }, m.Scatter);
            var engine = new DpsEngine { Cover = 0, TargetTypes = new() { "infantry" } };
            Check(tag + " dps@15", engine.DpsCalc(w, 15, false), m.DpsAt15);
        }

        Console.WriteLine($"{checks} checks, {failures} failures " +
            $"(dps={golden.Dps.Count} ballistic={golden.Ballistic.Count} dot={golden.Dot.Count} modifiers={golden.Modifiers.Count})");
        if (failures > 0) Console.WriteLine("FAIL");
        else Console.WriteLine("ALL PASS");
        return failures > 0 ? 1 : 0;
    }
}
