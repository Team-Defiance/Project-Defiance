using System.Text.Json;
using CoH2.Dps;

namespace DefianceFrontend.Client.Services;

/// SVG geometry shared by the DPS chart: canvas plus left/right/top/bottom padding inside the viewBox.
public static class ChartGeometry
{
    public const double W = 640, H = 240, L = 38, R = 14, T = 16, B = 44;

    public static string Coord(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// A dot on the DPS curve at a near/mid/far distance, already projected to pixel coordinates.
public sealed record ChartMarker(string Cls, string X, string Y, string Lx, string Ly, string Anchor, string Text, string Tip);

/// Everything the weapon accordion renders, computed once through the real DPS engine.
public sealed class WeaponView
{
    public double MaxXmaxM = 0;
    public bool IsBallistic { get; set; }
    public string Description = "";
    public bool HasDot;
    public bool DotUnknown;
    public string Tick = "—", Dur = "—", Ticks = "—";
    public string Near = "—", Mid = "—", Far = "—", NearD = "—", MidD = "—", FarD = "—";
    public string Rpm = "—";
    public string DmgShot = "—";
    public string Deflection = ""; // empty when the weapon has no deflection damage
    public (string Near, string Mid, string Far) Acc = ("—", "—", "—"), Pen = ("—", "—", "—");
    public string Aim = "—", Burst = "—", Between = "—", Reload = "—", Magazine = "—", Moving = "—";
    public List<(string Key, string Row)> Cover = [];
    public bool ShowViz, FireConeData, TraverseData, TrapData;
    /// <summary>Weapon fires a real projectile (weapon_bag/projectile), so the scatter wedge
    /// is a genuine footprint — render the diagram even when the DPS engine scores it as a
    /// hit-chance roll (small arms), which does not change the DPS math.</summary>
    public bool ShowScatter;
    public double MinR, MaxR, Dist, ConeFrom, ConeTo, TraverseFrom, TraverseTo, AngleDeg, ScatterRatio, ScatterMax, ScatterOffset, AoeM;
    public double FowAngleMult = 1, FowDistMult = 1;
    public string VizLabel = "";
    /// <summary>Where the squad gets this weapon: base | upgrade | veterancy | dynamic. Drives the
    /// weapon card's corner-gradient tint in the Weapons tab (sbps <c>source</c>, or "upgrade" for
    /// weapons added through the squad's squad_upgrade_ext chain).</summary>
    public string Source = "base";
    public string Kind = "none"; // nodata | zero | curve | ballistic | error
    public string Points = "", MaxY = "—", MaxD = "—", Dn = "0", Dm = "0", Df = "0";
    public List<(string X, string? Label)> XTicks = [];   // every 5 m; label only every Nth
    public List<(string Y, string Label)> YTicks = [];    // horizontal gridlines
    public List<ChartMarker> Markers = [];                // near/mid/far points on the curve
    public List<(string UnitType, string Acc, string Dmg, string Pen)> TargetTypes = [];
}

/// Turns an exported weapon into the values a weapon panel displays: range bands, chips,
/// scatter geometry and the DPS curve. Markup lives in DpsChart and WeaponPanel.
public sealed class WeaponViewBuilder
{
    private readonly DpsEngine _engine;

    public WeaponViewBuilder(DpsEngine engine) => _engine = engine;

    /// <param name="targetFor">Resolves the scatter diagram's target distance, given the weapon's
    /// maximum range as the fallback.</param>
    /// <param name="source">Provenance of the weapon in this squad (base | upgrade | veterancy |
    /// dynamic), taken from the sbps weapon row or the squad upgrade chain.</param>
    public WeaponView Build(WeaponEntry w, Func<double, double> targetFor, string source = "base")
    {
        var v = new WeaponView();
        v.Source = source;
        v.Description = w.Description ?? "";
        if (w.DotInfo is JsonElement dot && dot.ValueKind == JsonValueKind.Object)
        {
            v.HasDot = true;
            v.Tick = Format.Num(Format.JsonNum(dot, "frequency"));
            v.Dur = $"{Format.Num(NestedNum(dot, "duration", "min"))}–{Format.Num(NestedNum(dot, "duration", "max"))} s";
            v.Ticks = Format.Num(NestedNum(dot, "dots", "min"));
        }
        v.DotUnknown = w.DotUnknown;
        if (w.Incomplete || v.DotUnknown) return v;

        var d = w.Data;
        try
        {
            v.IsBallistic = _engine.IsBallistic(d);
            v.ShowScatter = d.HasProjectile;
            var dist = d.Range.Distance;
            double near = dist.Near ?? d.Range.Min;
            double mid = dist.Mid ?? (d.Range.Min + d.Range.Max) / 2;
            double far = dist.Far ?? d.Range.Max;
            v.NearD = Format.Num(near); v.MidD = Format.Num(mid); v.FarD = Format.Num(far);
            v.Near = Format.Num(_engine.DpsCalc(d, near, false));
            v.Mid = Format.Num(_engine.DpsCalc(d, mid, false));
            v.Far = Format.Num(_engine.DpsCalc(d, far, false));

            double t = _engine.DPSTime(d, mid, false);
            v.Rpm = t > 0 ? Format.Num(DpsEngine.Round(_engine.NumberOfShots(d, mid, false) / t * 60)) : "—";

            v.Acc = (Format.Pct(d.Accuracy.Near), Format.Pct(d.Accuracy.Mid), Format.Pct(d.Accuracy.Far));
            v.Pen = (Format.Num(d.Penetration?.Near), Format.Num(d.Penetration?.Mid), Format.Num(d.Penetration?.Far));
            v.DmgShot = d.Damage.Min == d.Damage.Max ? Format.Num(d.Damage.Min) : $"{Format.Num(d.Damage.Min)}–{Format.Num(d.Damage.Max)}";

            // A shot that deflects off armour deals damage × deflection_damage_multiplier
            // (weapon_bag/deflection). Hidden when has_deflection_damage is false.
            if (d.Deflection is { HasDeflectionDamage: true, DeflectionDamageMultiplier: > 0 } defl)
            {
                double m = defl.DeflectionDamageMultiplier;
                v.Deflection = d.Damage.Min == d.Damage.Max
                    ? Format.Num(d.Damage.Min * m)
                    : $"{Format.Num(d.Damage.Min * m)}–{Format.Num(d.Damage.Max * m)}";
            }

            v.Aim = $"{Format.Num(DpsEngine.Minmax(d.Aim.FireAimTime))} s";
            v.Burst = d.Burst.CanBurst
                ? $"{Format.Num(DpsEngine.Minmax(d.Burst.Duration))} s @ {Format.Num(DpsEngine.Minmax(d.Burst.RateOfFire))} shots/s"
                : "single shot";
            // Cooldown is shown at the near band: duration × the near cooldown duration
            // multiplier, same range-modifier model the engine applies in DPSTime.
            v.Between = $"{Format.Num(DpsEngine.Minmax(d.Cooldown.Duration) * DpsEngine.RangeModifier(near, d.Cooldown.DurationMultiplier, d.Range))} s";
            v.Reload = $"{Format.Num(DpsEngine.Minmax(d.Reload.Duration))} s";
            v.Magazine = d.Burst.CanBurst
                ? $"{Format.Num(d.Reload.Frequency.Min)} - {Format.Num(d.Reload.Frequency.Max)} bursts"
                : $"{Format.Num(d.Reload.Frequency.Min + 1)} shots";
            v.Moving = $"×{Format.Num(d.Moving.AccuracyMultiplier)}";

            foreach (var coverKey in DpsEngine.CoverKeys)
                if (d.CoverTable.TryGetValue(coverKey, out CoverVal? cv))
                    v.Cover.Add((coverKey, $"acc ×{Format.Num(cv.AccuracyMultiplier)} · dmg ×{Format.Num(cv.DamageMultiplier)}"));

            // Raw metre data for WeaponScatterDiagram. Fire cone (weapon_bag/tracking
            // fire_cone_angle) and gun traverse arc (tracking/normal max_left/max_right) are
            // two separate concepts: the fire cone is the angle in which a target may change
            // without the weapon re-aiming (aim time does not reset), the traverse arc is the
            // turret's physical aiming limits from the gunner. Never substitute one for the
            // other. The scatter trapezoid sits at the slider distance; the component derives
            // its near/far edges from distance_scatter_ratio × d capped by distance_scatter_max,
            // biased rearward by distance_scatter_offset (near edge d − ys·(1−offset), far edge
            // d + ys·(1+offset)), scaled by the fog-of-war multipliers when toggled.
            double minR = double.IsFinite(d.Range.Min) && d.Range.Min > 0 ? d.Range.Min : 0;
            double maxR = double.IsFinite(d.Range.Max) ? d.Range.Max : 0;
            v.MinR = minR; v.MaxR = maxR;
            double target = maxR > 0 ? Math.Clamp(targetFor(maxR), minR, maxR) : 0;
            v.Dist = target;

            double coneDeg = 0, scatterDeg = 0;
            if (w.Raw.TryGetProperty("tracking", out JsonElement tr) && tr.ValueKind == JsonValueKind.Object)
            {
                if (Format.JsonNum(tr, "fire_cone_angle") is double cone && cone > 0)
                {
                    v.FireConeData = true; v.ConeFrom = -cone; v.ConeTo = cone; coneDeg = cone;
                }
                if (tr.TryGetProperty("normal", out JsonElement n) && n.ValueKind == JsonValueKind.Object
                    && Format.JsonNum(n, "max_left") is double left && Format.JsonNum(n, "max_right") is double right && left < right)
                {
                    v.TraverseData = true; v.TraverseFrom = left; v.TraverseTo = right;
                }
            }

            if (d.Scatter is ScatterVal sc && sc.AngleScatter > 0 && sc.DistanceScatterRatio > 0 && sc.DistanceScatterMax > 0)
            {
                v.TrapData = true;
                scatterDeg = sc.AngleScatter;
                v.AngleDeg = sc.AngleScatter;
                v.ScatterRatio = sc.DistanceScatterRatio;
                v.ScatterMax = sc.DistanceScatterMax;
                v.ScatterOffset = sc.DistanceScatterOffset;
                v.FowAngleMult = sc.FowAngleMultiplier;
                v.FowDistMult = sc.FowDistanceMultiplier;
            }
            if (w.Raw.TryGetProperty("area_effect", out JsonElement ae) && ae.ValueKind == JsonValueKind.Object
                && ae.TryGetProperty("area_info", out JsonElement ai) && ai.ValueKind == JsonValueKind.Object
                && Format.JsonNum(ai, "radius") is double aoe && aoe > 0)
                v.AoeM = aoe;

            if (v.ShowScatter || v.FireConeData || v.TraverseData || v.TrapData)
            {
                v.ShowViz = true;
                var parts = new List<string>();
                if (v.FireConeData) parts.Add($"Fire cone ±{Format.Num(coneDeg)}°");
                if (v.TraverseData) parts.Add($"Traverse arc {Format.Num(v.TraverseFrom)}° to {Format.Num(v.TraverseTo)}° from gunner");
                if (v.AoeM > 0) parts.Add($"AoE radius {Format.Num(v.AoeM)} m around target");
                v.VizLabel = string.Join(" | ", parts);
            }

            var vals = _engine.FullRangeDps(d, false, false);
            if (vals.Length == 0)
            {
                v.Kind = "nodata";
            }
            else if (_engine.IsBallistic(d))
            {
                v.Kind = "ballistic";
                if (w.Raw.TryGetProperty("target_type_table", out JsonElement tt) && tt.ValueKind == JsonValueKind.Array)
                {
                    foreach (var row in tt.EnumerateArray())
                    {
                        var unitType = Format.JsonStr(row, "unit_type") ?? "unknown";
                        if (row.TryGetProperty("weapon_multipliers", out JsonElement wm) && wm.ValueKind == JsonValueKind.Object)
                        {
                            v.TargetTypes.Add((
                                unitType,
                                Format.Pct(Format.JsonNum(wm, "accuracy_multiplier")),
                                Format.Num(Format.JsonNum(wm, "damage_multiplier")),
                                Format.Num(Format.JsonNum(wm, "penetration_multiplier"))
                            ));
                        }
                    }
                }
            }
            else
            {
                var finite = vals.Where(double.IsFinite).ToList();
                double maxY = finite.Count == 0 ? 0 : finite.Max();
                double maxD = vals.Length - 1;
                double Band(double x) => ChartGeometry.L + x / maxD * (ChartGeometry.W - ChartGeometry.L - ChartGeometry.R);
                double yStep = NiceStep(maxY);
                double yMax = maxY == 0 ? yStep : Math.Ceiling(maxY / yStep) * yStep;
                v.MaxD = Format.Num(maxD);
                v.MaxY = Format.Num(maxY);
                v.Dn = ChartGeometry.Coord(Band(dist.Near ?? d.Range.Min));
                v.Dm = ChartGeometry.Coord(Band(dist.Mid ?? (d.Range.Min + d.Range.Max) / 2));
                v.Df = ChartGeometry.Coord(Band(far));
                if (finite.Count == 0 || maxY == 0)
                {
                    v.Kind = "zero";
                }
                else
                {
                    v.Kind = "curve";
                    v.Points = string.Join(" ", vals.Select((val, i) => double.IsFinite(val)
                        ? $"{ChartGeometry.Coord(Band(i))},{ChartGeometry.Coord(YPix(val, yMax))}"
                        : null));

                    // Dots on the curve at the near/mid/far distances, labelled with the
                    // DPS at that exact point (same maths as the key strip above).
                    foreach (var (cls, pos) in new[] { ("near", near), ("mid", mid), ("far", far) })
                    {
                        double dps = _engine.DpsCalc(d, pos, false);
                        if (!double.IsFinite(dps)) continue;
                        double x = Band(pos), y = YPix(dps, yMax);
                        bool below = cls == "far"; // curve falls to the right, so keep labels in the empty space
                        v.Markers.Add(new ChartMarker(cls, ChartGeometry.Coord(x), ChartGeometry.Coord(y),
                            ChartGeometry.Coord(below ? x - 7 : x + 7), ChartGeometry.Coord(below ? y + 16 : y - 8),
                            below ? "end" : "start", Format.Num(dps),
                            $"{char.ToUpper(cls[0])}{cls[1..]}: {Format.Num(dps)} DPS at {Format.Num(pos)} m"));
                    }
                }

                // X markers every 5 m; labels thin out as the range grows.
                int labelEvery = maxD <= 50 ? 5 : maxD <= 100 ? 10 : 20;
                for (int m = 0; m <= maxD; m += 5)
                    v.XTicks.Add((ChartGeometry.Coord(Band(m)), m % labelEvery == 0 ? m.ToString() : null));

                // Y gridlines at round DPS values (the step adapts to the weapon's peak).
                for (double y = 0; y <= yMax + 1e-9; y += yStep)
                    v.YTicks.Add((ChartGeometry.Coord(YPix(y, yMax)), Format.Num(y)));
            }
        }
        catch
        {
            v.Kind = "error";
        }
        return v;
    }

    private static double YPix(double val, double yMax) =>
        ChartGeometry.H - ChartGeometry.B - val / yMax * (ChartGeometry.H - ChartGeometry.T - ChartGeometry.B);

    /// <summary>Round gridline step so the y axis has at most ~6 lines.</summary>
    private static double NiceStep(double maxY)
    {
        foreach (var step in new[] { 0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500 })
            if (maxY / step <= 6) return step;
        return 1000;
    }

    private static double? NestedNum(JsonElement e, string outer, string inner) =>
        e.TryGetProperty(outer, out JsonElement o) && o.ValueKind == JsonValueKind.Object
            && o.TryGetProperty(inner, out JsonElement v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble() : null;

}
