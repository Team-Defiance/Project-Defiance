using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoH2.Dps;

/// <summary>
/// Engine input mirroring the weapon objects engine.js/pages.js read (site_data.js shape), with the
/// same snake_case JSON keys. Groups are nullable like absent JS objects; leaf numbers inside a group
/// are nullable because applyModifier only touches fields that are numbers (pages.js:applyModifier).
/// Range.Distance is mutable on purpose: FillRangetable mutates the shared instance, like engine.js.
/// </summary>
public sealed class MinMaxVal
{
    [JsonPropertyName("min")] public double? Min { get; set; }
    [JsonPropertyName("max")] public double? Max { get; set; }
}

public sealed class TripleVal
{
    [JsonPropertyName("near")] public double? Near { get; set; }
    [JsonPropertyName("mid")] public double? Mid { get; set; }
    [JsonPropertyName("far")] public double? Far { get; set; }
}

public sealed class RangeVal
{
    [JsonPropertyName("min")] public double Min { get; set; }
    [JsonPropertyName("max")] public double Max { get; set; }
    [JsonPropertyName("distance")] public TripleVal Distance { get; set; } = new();
}

public sealed class CoverVal
{
    [JsonPropertyName("accuracy_multiplier")] public double AccuracyMultiplier { get; set; } = 1;
    [JsonPropertyName("damage_multiplier")] public double DamageMultiplier { get; set; } = 1;
}

public sealed class WeaponMultipliers
{
    [JsonPropertyName("accuracy_multiplier")] public double? AccuracyMultiplier { get; set; }
    [JsonPropertyName("damage_multiplier")] public double? DamageMultiplier { get; set; }
    [JsonPropertyName("penetration_multiplier")] public double? PenetrationMultiplier { get; set; }
}

public sealed class TargetRow
{
    [JsonPropertyName("unit_type")] public string? UnitType { get; set; }
    [JsonPropertyName("weapon_multipliers")] public WeaponMultipliers? Multipliers { get; set; }
}

public sealed class ReloadVal
{
    [JsonPropertyName("duration")] public MinMaxVal Duration { get; set; } = new();
    [JsonPropertyName("frequency")] public MinMaxVal Frequency { get; set; } = new();
    [JsonPropertyName("duration_multiplier")] public TripleVal DurationMultiplier { get; set; } = new();
}

public sealed class CooldownVal
{
    [JsonPropertyName("duration")] public MinMaxVal Duration { get; set; } = new();
    [JsonPropertyName("duration_multiplier")] public TripleVal DurationMultiplier { get; set; } = new();
}

public sealed class BurstVal
{
    [JsonPropertyName("can_burst")] public bool CanBurst { get; set; }
    [JsonPropertyName("duration")] public MinMaxVal Duration { get; set; } = new();
    [JsonPropertyName("rate_of_fire")] public MinMaxVal RateOfFire { get; set; } = new();
    [JsonPropertyName("duration_multiplier")] public TripleVal DurationMultiplier { get; set; } = new();
    [JsonPropertyName("rate_of_fire_multiplier")] public TripleVal RateOfFireMultiplier { get; set; } = new();
}

public sealed class AimVal
{
    [JsonPropertyName("fire_aim_time")] public MinMaxVal FireAimTime { get; set; } = new();
    [JsonPropertyName("ready_aim_time")] public MinMaxVal ReadyAimTime { get; set; } = new();
    [JsonPropertyName("aim_time_multiplier")] public TripleVal AimTimeMultiplier { get; set; } = new();
}

public sealed class FireVal
{
    [JsonPropertyName("wind_up")] public double WindUp { get; set; }
    [JsonPropertyName("wind_down")] public double WindDown { get; set; }
}

public sealed class MovingVal
{
    [JsonPropertyName("accuracy_multiplier")] public double AccuracyMultiplier { get; set; } = 1;
    [JsonPropertyName("cooldown_multiplier")] public double CooldownMultiplier { get; set; } = 1;
    [JsonPropertyName("burst_multiplier")] public double BurstMultiplier { get; set; } = 1;
    [JsonPropertyName("disable_moving_firing")] public bool DisableMovingFiring { get; set; }
}

public sealed class DeflectionVal
{
    [JsonPropertyName("has_deflection_damage")] public bool HasDeflectionDamage { get; set; }
    [JsonPropertyName("deflection_damage_multiplier")] public double DeflectionDamageMultiplier { get; set; }
}

public sealed class AreaInfoVal
{
    [JsonPropertyName("radius")] public double Radius { get; set; }
}

public sealed class AreaVal
{
    [JsonPropertyName("area_info")] public AreaInfoVal AreaInfo { get; set; } = new();
    [JsonPropertyName("distance")] public TripleVal Distance { get; set; } = new();
    [JsonPropertyName("damage")] public TripleVal Damage { get; set; } = new();
    [JsonPropertyName("aoe_penetration")] public TripleVal? AoEPenetration { get; set; }
}

public sealed class ScatterVal
{
    [JsonPropertyName("angle_scatter")] public double AngleScatter { get; set; }
    [JsonPropertyName("distance_scatter_offset")] public double DistanceScatterOffset { get; set; }
    [JsonPropertyName("distance_scatter_ratio")] public double DistanceScatterRatio { get; set; }
    [JsonPropertyName("distance_scatter_max")] public double DistanceScatterMax { get; set; }
    /// <summary>Scatter angle multiplier when the target position is in fog of war.</summary>
    [JsonPropertyName("fow_angle_multiplier")] public double FowAngleMultiplier { get; set; } = 1;
    /// <summary>Scatter distance multiplier when the target position is in fog of war (still capped by distance_scatter_max).</summary>
    [JsonPropertyName("fow_distance_multiplier")] public double FowDistanceMultiplier { get; set; } = 1;
}

/// <summary>Dot fields the reference site resolves from the dot weapon; null extras mean the dot
/// weapon is out of mod, so the UI shows "unknown DoT damage" instead of guessing.</summary>
public sealed class DotVal
{
    [JsonPropertyName("frequency")] public double Frequency { get; set; }
    [JsonPropertyName("duration")] public double Duration { get; set; }
    [JsonPropertyName("radius")] public double Radius { get; set; }
    [JsonPropertyName("patches")] public double Patches { get; set; } = 1;
    [JsonPropertyName("centre")] public double Centre { get; set; } = 1;
    [JsonPropertyName("deflection_multiplier")] public double DeflectionMultiplier { get; set; }
    [JsonPropertyName("infantry_penetrated")] public double InfantryPenetrated { get; set; }
    [JsonPropertyName("vehicle_penetrated")] public double VehiclePenetrated { get; set; }
    [JsonPropertyName("infantry_deflected")] public double InfantryDeflected { get; set; }
    [JsonPropertyName("vehicle_deflected")] public double VehicleDeflected { get; set; }
    [JsonPropertyName("source")] public string? Source { get; set; }
}

public sealed class WeaponData
{
    [JsonPropertyName("damage")] public MinMaxVal Damage { get; set; } = new();
    [JsonPropertyName("accuracy")] public TripleVal Accuracy { get; set; } = new();
    [JsonPropertyName("penetration")] public TripleVal Penetration { get; set; } = new();
    [JsonPropertyName("range")] public RangeVal Range { get; set; } = new();
    [JsonPropertyName("reload")] public ReloadVal Reload { get; set; } = new();
    [JsonPropertyName("cooldown")] public CooldownVal Cooldown { get; set; } = new();
    [JsonPropertyName("burst")] public BurstVal Burst { get; set; } = new();
    [JsonPropertyName("aim")] public AimVal Aim { get; set; } = new();
    [JsonPropertyName("fire")] public FireVal Fire { get; set; } = new();
    [JsonPropertyName("moving")] public MovingVal Moving { get; set; } = new();
    [JsonPropertyName("deflection")] public DeflectionVal? Deflection { get; set; }
    [JsonPropertyName("area_effect")] public AreaVal? AreaEffect { get; set; }
    [JsonPropertyName("scatter")] public ScatterVal? Scatter { get; set; }
    [JsonPropertyName("cover_table")] public Dictionary<string, CoverVal> CoverTable { get; set; } = new();
    [JsonPropertyName("target_type_table")] public List<TargetRow> TargetTypeTable { get; set; } = new();
    [JsonPropertyName("hasprojectile")] public bool HasProjectile { get; set; }
    [JsonPropertyName("dot")] public DotVal? Dot { get; set; }

    public WeaponData Clone() => JsonSerializer.Deserialize<WeaponData>(JsonSerializer.Serialize(this))!;
}
