using System;
using System.Collections.Generic;

namespace CoH2.Dps;

/// <summary>
/// 1:1 port of the DPS math from D:\ProgrammingProjects\COH2-VeLas-DPS\engine.js and pages.js,
/// kept quirk-for-quirk (see DISCREPANCIES.md). JS Math.round == floor(x + 0.5) for every real x.
/// </summary>
public sealed class DpsEngine
{
    public static readonly string[] CoverKeys =
        { "tp_defcover", "tp_light", "tp_heavy", "tp_garrison_cover", "tp_negative" };

    public int Cover;                       // mirrors pages.js currentcover
    public double TargetSize = 1;           // applyTarget: clamped > 0, else 1
    public double TargetArmor = 1;          // applyTarget: clamped > 0, else 1
    public List<string> TargetTypes = new() { "infantry" };
    public double DotStacks = 1;            // UI clamps 1..20 (pages.js dotstacks input)

    public static double Round(double x) => Math.Floor(x + 0.5); // JS Math.round

    /// engine.js:370 Minmax — repairs max < min by using max(min, max).
    public static double Minmax(MinMaxVal m) => (m.Min!.Value + Math.Max(m.Min!.Value, m.Max!.Value)) / 2;

    /// Same repair for {min,max} pairs like weapon.range (engine.js GenerateBallisticData).
    public static double Minmax(RangeVal r) => (r.Min + Math.Max(r.Min, r.Max)) / 2;

    /// engine.js:375 WindTime — rounds down to 1/8s ticks.
    public static double WindTime(double s) => Math.Floor(s * 8 + 1e-4) / 8;

    /// engine.js:385 burstExpectation — 32x32 midpoint integration over duration x rate-of-fire.
    public (double Time, double Shots) BurstExpectation(WeaponData w, double range, bool moving)
    {
        if (!w.Burst.CanBurst) return (0.125, 1);

        double durmod = RangeModifier(range, w.Burst.DurationMultiplier, w.Range);
        if (moving) durmod *= w.Moving.BurstMultiplier;
        double rofmod = RangeModifier(range, w.Burst.RateOfFireMultiplier, w.Range);

        double dmin = w.Burst.Duration.Min!.Value;
        double dmax = Math.Max(dmin, w.Burst.Duration.Max!.Value);
        double rmin = w.Burst.RateOfFire.Min!.Value;
        double rmax = Math.Max(rmin, w.Burst.RateOfFire.Max!.Value);

        const int N = 32;
        double ticks = 0, shots = 0;
        for (int i = 0; i < N; i++)
        {
            double x = (dmin + (dmax - dmin) * (i + 0.5) / N) * durmod * 8;
            double n = Math.Floor(x);
            double p = x - n;
            double t0 = Math.Max(1, n);
            double t1 = Math.Max(1, n + 1);
            for (int j = 0; j < N; j++)
            {
                double r = (rmin + (rmax - rmin) * (j + 0.5) / N) / 8 * rofmod;
                foreach (var (t, prob) in new[] { (t0, 1 - p), (t1, p) })
                {
                    double s = r >= 1 ? t * r : Math.Floor(1 - r + t * r + 1e-9);
                    shots += s * prob;
                    ticks += t * prob;
                }
            }
        }
        ticks /= N * N;
        shots /= N * N;
        return (ticks * 0.125, shots);
    }

    /// engine.js:415 getDamage — average damage x cover damage multiplier.
    public double GetDamage(WeaponData w) =>
        Minmax(w.Damage) * w.CoverTable[CoverKeys[Cover]].DamageMultiplier;

    /// engine.js:419 penetrate — 3% floor, capped at 1.
    public double Penetrate(double pen)
    {
        double p = pen / TargetArmor;
        if (p <= 0.03) return 0;
        if (p >= 1) return 1;
        return p;
    }

    /// engine.js:427 DPSTime. Quirk: reload.duration only (never reload.frequency), and the
    /// cooldown is added once more only when reload.frequency.max == 0.
    public double DPSTime(WeaponData w, double range, bool moving)
    {
        double burst = BurstExpectation(w, range, moving).Time;
        double windup = WindTime(w.Fire.WindUp);
        double winddown = WindTime(w.Fire.WindDown);
        double reloadfreq = Minmax(w.Reload.Frequency);
        double aimmod = RangeModifier(range, w.Aim.AimTimeMultiplier, w.Range);
        double fireaim = Minmax(w.Aim.FireAimTime) * aimmod;
        double readyaim = Minmax(w.Aim.ReadyAimTime) * aimmod;
        double cooldown = Minmax(w.Cooldown.Duration) * RangeModifier(range, w.Cooldown.DurationMultiplier, w.Range);
        double reloadduration = Minmax(w.Reload.Duration) * RangeModifier(range, w.Reload.DurationMultiplier, w.Range);
        if (moving) cooldown *= w.Moving.CooldownMultiplier;

        double time = burst + fireaim + cooldown + windup + winddown;
        time *= reloadfreq;
        time += fireaim + reloadduration + burst + windup + winddown;
        if (w.Reload.Frequency.Max == 0) time += cooldown;
        return time;
    }

    /// engine.js:454 firstshotdelay — ready aim (times the range's aim multiplier) plus wind
    /// up only; burst and fire aim are not part of it (ready aim is the first engagement).
    public double FirstShotDelay(WeaponData w, double range)
    {
        double aimmod = RangeModifier(range, w.Aim.AimTimeMultiplier, w.Range);
        return Minmax(w.Aim.ReadyAimTime) * aimmod + WindTime(w.Fire.WindUp);
    }

    /// engine.js:460 getAccuracy. Non-game rule: accuracy 0 or >= 3 (when not noclip) -> 0.
    public double GetAccuracy(WeaponData w, double range, bool moving, bool noclip = false)
    {
        double acc = RangeModifier(range, w.Accuracy, w.Range)
            * w.CoverTable[CoverKeys[Cover]].AccuracyMultiplier;
        if (acc == 0 || (acc >= 3 && !noclip)) return 0;
        acc *= TargetSize;
        if (moving) acc *= w.Moving.AccuracyMultiplier;
        if (!noclip && acc > 1) acc = 1;
        return acc;
    }

    /// engine.js:483 numberofshots — burst shots * (reload frequency + 1).
    public double NumberOfShots(WeaponData w, double range, bool moving) =>
        BurstExpectation(w, range, moving).Shots * (Minmax(w.Reload.Frequency) + 1);

    /// engine.js FillRangetable — repairs -1 sentinels by MUTATING the shared range instance.
    public static void FillRange(RangeVal r)
    {
        if (r.Distance.Near == -1) r.Distance.Near = r.Min;
        if (r.Distance.Far == -1) r.Distance.Far = r.Max;
        if (r.Distance.Mid == -1) r.Distance.Mid = (r.Distance.Near!.Value + r.Distance.Far!.Value) / 2;
    }

    /// engine.js:511 Rangemodifier — piecewise near/mid/far interpolation; repairs -1 multipliers
    /// locally (mid = (near+far)/2) without mutating the multiplier triple.
    public static double RangeModifier(double range, TripleVal m, RangeVal r)
    {
        if (r.Distance.Near == -1 || r.Distance.Mid == -1 || r.Distance.Far == -1) FillRange(r);
        double mn = m.Near!.Value, mmid = m.Mid!.Value, mf = m.Far!.Value;
        if (m.Mid == -1 && m.Near != -1 && m.Far != -1)
        {
            mn = m.Near!.Value;
            mmid = (m.Near!.Value + m.Far!.Value) / 2;
            mf = m.Far!.Value;
        }
        if (range > r.Max || range < r.Min) return 0;
        double dn = r.Distance.Near!.Value, dm = r.Distance.Mid!.Value, df = r.Distance.Far!.Value;
        if (range <= dn) return mn;
        if (range == dm && m.Mid != -1) return mmid;
        if (range >= df) return mf;
        if (mn == mmid && mmid == mf) return mn;
        if (range > dm) return mmid - (mmid - mf) * (range - dm) / (df - dm);
        return mn - (mn - mmid) * (range - dn) / (dm - dn);
    }

    /// pages.js:50 aoeFactor — 24x24 integration over the scatter wedge; the target is counted
    /// once, evenly spread; distance_scatter_offset is excluded (inside = 1 - offset).
    public double AoeFactor(WeaponData w, double d)
    {
        double r = w.AreaEffect?.AreaInfo?.Radius ?? 0;
        if (!(r > 0) || w.Scatter is null) return 0;
        var aoe = w.AreaEffect!;
        var s = w.Scatter;

        double n = aoe.Distance.Near!.Value, m = aoe.Distance.Mid!.Value;
        double f = aoe.Distance.Far!.Value;
        if (f <= 0 || f > r) f = r; // pages.js aoeFactor band clamp
        double dn = aoe.Damage.Near!.Value, dm = aoe.Damage.Mid!.Value, df = aoe.Damage.Far!.Value;

        double Band(double x)
        {
            if (x > f) return 0;
            if (x <= n) return dn;
            if (x <= m) return dn + (dm - dn) * (x - n) / Math.Max(m - n, 1e-9);
            return dm + (df - dm) * (x - m) / Math.Max(f - m, 1e-9);
        }

        double half = s.AngleScatter * Math.PI / 180;
        double depth = Math.Min(s.DistanceScatterRatio * d, s.DistanceScatterMax);
        double sum = 0, weight = 0;
        const int steps = 24;
        for (int i = 0; i < steps; i++)
        {
            double rr = Math.Max(0, d - depth + 2 * depth * (i + 0.5) / steps);
            for (int j = 0; j < steps; j++)
            {
                double a = -half + 2 * half * (j + 0.5) / steps;
                double dist = Math.Sqrt(Math.Max(0, rr * rr + d * d - 2 * rr * d * Math.Cos(a)));
                double wgt = Math.Max(rr, 1e-6);
                sum += Band(dist) * wgt;
                weight += wgt;
            }
        }
        double inside = 1 - Math.Min(Math.Max(s.DistanceScatterOffset, 0), 1);
        return weight > 0 ? inside * sum / weight : 0;
    }

    /// pages.js:114 DPSCalc (the pages.js override). DoT weapons route to DotDps before anything else.
    public double DpsCalc(WeaponData w, double range, bool moving)
    {
        if (w.Dot is not null) return DotDps(w, moving);
        if (moving && w.Moving.DisableMovingFiring) return 0;

        var tm = TypeMultipliers(w);
        double accuracy = GetAccuracy(w, range, moving);
        if (accuracy > 0 && (tm.AccuracyMultiplier ?? 1) != 1)
            accuracy = Math.Min(1, accuracy * tm.AccuracyMultiplier!.Value);

        bool armored = TargetArmor > 1;
        double splash = AoeFactor(w, range);
        if (accuracy == 0 && splash == 0) return 0;

        double hit = GetDamage(w) * (tm.DamageMultiplier ?? 1);
        double blast = hit;
        if (armored)
        {
            double pen = RangeModifier(range, w.Penetration, w.Range) * (tm.PenetrationMultiplier ?? 1);
            double p = Penetrate(pen);
            double deflected = w.Deflection is not null && w.Deflection.HasDeflectionDamage
                ? w.Deflection.DeflectionDamageMultiplier : 0;
            hit *= p + (1 - p) * deflected;
            double? ap = w.AreaEffect?.AoEPenetration?.Near;
            blast *= ap.HasValue ? Penetrate(ap.Value * (tm.PenetrationMultiplier ?? 1)) : 0;
        }
        double miss = (1 - Math.Min(accuracy, 1)) * splash;
        double perShot = hit * accuracy + blast * miss;
        return perShot * NumberOfShots(w, range, moving) / DPSTime(w, range, moving);
    }

    /// pages.js:145 dotDps — moving -> 0; needs frequency > 0; stacks multiply; armour picks
    /// penetrated/deflected extras from the dot weapon.
    public double DotDps(WeaponData w, bool moving)
    {
        if (moving) return 0;
        var dot = w.Dot!;
        if (!(dot.Frequency > 0)) return 0;

        bool armored = TargetArmor > 1;
        double baseDmg = GetDamage(w) * dot.Centre;
        double pen = w.Penetration?.Near ?? 0;
        double p = armored ? Penetrate(pen) : Math.Min(Math.Max(pen, 0), 1);
        double hit = baseDmg + (armored ? dot.VehiclePenetrated : dot.InfantryPenetrated);
        double miss = baseDmg * dot.DeflectionMultiplier + (armored ? dot.VehicleDeflected : dot.InfantryDeflected);
        return (p * hit + (1 - p) * miss) * DotStacks / dot.Frequency;
    }

    /// pages.js:345 fullRangeDPS (engine.js version). forcedps = true whenever burst.can_burst.
    /// Ballistic path also triggers on raw accuracy.near < 0.1 or > 10, AoE radius > 2, or
    /// getDamage >= 80 for single-shot projectile weapons.
    public double[] FullRangeDps(WeaponData w, bool moving, bool forcedps)
    {
        if (!forcedps && w.Burst.CanBurst) forcedps = true; // pages.js:349 wrapper forces DPS curves for burst weapons
        FillRange(w.Range);
        double acc = w.Accuracy.Near!.Value;
        double radius = w.AreaEffect?.AreaInfo?.Radius ?? 0;
        if (!forcedps && w.HasProjectile
            && (acc < 0.1 || acc > 10 || radius > 2 || GetDamage(w) >= 80))
        {
            return GenerateBallisticData(w, moving) ?? Array.Empty<double>();
        }
        var dps = new double[(int)w.Range.Max + 1];
        for (int i = 0; i <= (int)w.Range.Max; i++) dps[i] = DpsCalc(w, i, moving);
        return dps;
    }

    /// engine.js:432 isBallistic (UI curve-type switch; reads raw accuracy.near).
    public bool IsBallistic(WeaponData w) =>
        !w.Burst.CanBurst && w.HasProjectile
        && (w.Accuracy.Near!.Value < 0.1 || w.Accuracy.Near!.Value > 10
            || (w.AreaEffect?.AreaInfo?.Radius ?? 0) > 2 || GetDamage(w) >= 80);

    /// engine.js GenerateBallisticData — caps penetration 525, reload 20s; returns null when
    /// moving (JS returns undefined; pages only draws ballistic curves stationary).
    public double[]? GenerateBallisticData(WeaponData w, bool moving)
    {
        if (moving) return null;
        var res = new double[4];
        res[0] = RangeModifier(Minmax(w.Range), w.Penetration, w.Range);
        if (res[0] >= 525) res[0] = 525;
        res[1] = DPSTime(w, Minmax(w.Range), moving) / NumberOfShots(w, 40, false);
        if (res[1] >= 20) res[1] = 20;
        res[2] = GetDamage(w);
        var radi = AoERadius(w.AreaEffect!);
        var hits = new double[3];
        hits[0] = CircleOnTrapezoid(w, 40, radi[0], 0);
        hits[1] = CircleOnTrapezoid(w, 40, radi[1], hits[0]);
        hits[2] = CircleOnTrapezoid(w, 40, radi[2], hits[1] + hits[0]);
        res[3] = res[2] * Limithitpercent(hits, w.AreaEffect!);
        return res;
    }

    public static double CircleA(double radius) => Math.PI * radius * radius;

    /// engine.js distanceScatter.
    public static double DistanceScatter(WeaponData w, double range)
    {
        var s = w.Scatter!;
        return s.DistanceScatterRatio * range < s.DistanceScatterMax
            ? s.DistanceScatterRatio * range : s.DistanceScatterMax;
    }

    /// engine.js scatterArea — trapezoid of the scatter wedge at the firing distance.
    public static double ScatterArea(WeaponData w, double range)
    {
        var s = w.Scatter!;
        double yscatter = DistanceScatter(w, range);
        double angletan = Math.Tan(s.AngleScatter * Math.PI / 180);
        double xmin = (range - yscatter) * angletan;
        double xmax = (range + yscatter) * angletan;
        return 2 * yscatter * (xmax + xmin);
    }

    /// engine.js circleOnTrapezoid — the circle-segment overflow math is commented out in the
    /// reference, so overflow is always 0: result = circleArea / scatterArea - previous, >= 0.
    public static double CircleOnTrapezoid(WeaponData w, double range, double radius, double previous)
    {
        var s = w.Scatter!;
        double offset = s.DistanceScatterOffset;
        double yscatter = DistanceScatter(w, range);
        double angletan = Math.Tan(s.AngleScatter * Math.PI / 180);
        double ymax = yscatter * (1 + offset);
        double area = CircleA(radius);
        double xmax = (range + yscatter) * angletan;
        if (xmax * xmax + ymax * ymax <= radius * radius) return 1 - previous;
        double result = area / ScatterArea(w, range) - previous;
        return result >= 0 ? result : 0;
    }

    /// pages.js:112 AOERadius — sample bands; the "far" value is the blast radius itself.
    public static double[] AoERadius(AreaVal aoe)
    {
        double near = aoe.Distance.Near!.Value + (aoe.Distance.Mid!.Value - aoe.Distance.Near!.Value) / 2;
        double mid = aoe.Distance.Mid!.Value + (aoe.Distance.Far!.Value - aoe.Distance.Mid!.Value) / 2;
        double far = aoe.AreaInfo.Radius;
        return new[] { near, mid, far };
    }

    /// engine.js:120 Limithitpercent — bands the hit fractions by the AoE damage tiers.
    public static double Limithitpercent(double[] hits, AreaVal aoe)
    {
        double near = hits[0], mid = hits[1], far = hits[2];
        if (near >= 1) return near * aoe.Damage.Near!.Value;
        if (near + mid >= 1) return near * aoe.Damage.Near!.Value + (1 - near) * aoe.Damage.Mid!.Value;
        if (near + mid + far > 1)
            return near * aoe.Damage.Near!.Value + mid * aoe.Damage.Mid!.Value + (1 - near - mid) * aoe.Damage.Far!.Value;
        return near * aoe.Damage.Near!.Value + mid * aoe.Damage.Mid!.Value + far * aoe.Damage.Far!.Value;
    }

    private WeaponMultipliers TypeMultipliers(WeaponData w)
    {
        foreach (var row in w.TargetTypeTable)
            if (row.UnitType is not null && TargetTypes.Contains(row.UnitType) && row.Multipliers is not null)
                return row.Multipliers;
        return new WeaponMultipliers { AccuracyMultiplier = 1, DamageMultiplier = 1, PenetrationMultiplier = 1 };
    }

    public static readonly Dictionary<string, Func<double, double, double>> ModifierOperations = new()
    {
        ["multiplication"] = (x, v) => x * v,
        ["addition"] = (x, v) => x + v,
        ["multiplication_addition"] = (x, v) => x * (1 + v),
        ["multiply_add"] = (x, v) => x * v,
        ["set"] = (x, v) => v,
    };

    /// pages.js:13 MODIFIER_FIELDS. Targets absent from WeaponData (suppression, tracking,
    /// horizontal traverse) are no-ops, exactly like the reference skipping missing objects.
    private static List<KeyValuePair<Func<double?>, Action<double>>> ModifierTargets(WeaponData w, string type)
    {
        var list = new List<KeyValuePair<Func<double?>, Action<double>>>();
        void Add(Func<double?> g, Action<double> s) => list.Add(new KeyValuePair<Func<double?>, Action<double>>(g, s));
        switch (type)
        {
            case "accuracy_weapon_modifier":
                Add(() => w.Accuracy.Near, v => w.Accuracy.Near = v);
                Add(() => w.Accuracy.Mid, v => w.Accuracy.Mid = v);
                Add(() => w.Accuracy.Far, v => w.Accuracy.Far = v);
                break;
            case "damage_weapon_modifier":
                Add(() => w.Damage.Min, v => w.Damage.Min = v);
                Add(() => w.Damage.Max, v => w.Damage.Max = v);
                break;
            case "cooldown_weapon_modifier":
                Add(() => w.Cooldown.Duration.Min, v => w.Cooldown.Duration.Min = v);
                Add(() => w.Cooldown.Duration.Max, v => w.Cooldown.Duration.Max = v);
                break;
            case "reload_weapon_modifier":
                Add(() => w.Reload.Duration.Min, v => w.Reload.Duration.Min = v);
                Add(() => w.Reload.Duration.Max, v => w.Reload.Duration.Max = v);
                break;
            case "range_weapon_modifier":
                Add(() => w.Range.Max, v => w.Range.Max = v);
                break;
            case "weapon_burst_length_modifier":
                Add(() => w.Burst.Duration.Min, v => w.Burst.Duration.Min = v);
                Add(() => w.Burst.Duration.Max, v => w.Burst.Duration.Max = v);
                break;
            case "weapon_burst_rate_of_fire_modifier":
                Add(() => w.Burst.RateOfFire.Min, v => w.Burst.RateOfFire.Min = v);
                Add(() => w.Burst.RateOfFire.Max, v => w.Burst.RateOfFire.Max = v);
                break;
            case "weapon_penetration_modifier":
                Add(() => w.Penetration.Near, v => w.Penetration.Near = v);
                Add(() => w.Penetration.Mid, v => w.Penetration.Mid = v);
                Add(() => w.Penetration.Far, v => w.Penetration.Far = v);
                break;
            case "weapon_scatter":
                // pages.js:22 — the offset is deliberately NOT a modifier target.
                if (w.Scatter is not null)
                {
                    var s = w.Scatter;
                    Add(() => s.AngleScatter, v => s.AngleScatter = v);
                    Add(() => s.DistanceScatterRatio, v => s.DistanceScatterRatio = v);
                    Add(() => s.DistanceScatterMax, v => s.DistanceScatterMax = v);
                }
                break;
            default:
                break;
        }
        return list;
    }

    /// pages.js applyModifier — skips missing/non-number fields; rounds to 4 decimals.
    public static void ApplyModifier(WeaponData w, string type, string operation, double value)
    {
        if (!ModifierOperations.TryGetValue(operation, out var op)) return;
        foreach (var t in ModifierTargets(w, type))
        {
            double? cur = t.Key();
            if (cur.HasValue) t.Value(Round(op(cur.Value, value) * 10000) / 10000);
        }
    }
}
