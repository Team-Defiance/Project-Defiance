// Fresh DPS engine for the WebTemplate, written from exporter/CoH2.Dps/DpsEngine.cs
// (the C# engine validated against scratch/golden.json), NOT copied from the reference site.
// Quirks kept on purpose: JS Math.round == floor(x+0.5), reload.duration only in DPSTime,
// cooldown added once more when reload.frequency.max == 0, FillRangetable mutates the shared
// range instance, accuracy 0 or >= 3 -> 0, DoT routed before everything else.
//
// Consumes WeaponData-shaped weapon objects (snake_case keys, cover_table map,
// hasprojectile bool). js/data.js adapts exporter/out/weapon.json to this shape.

export const COVER_KEYS = ["tp_defcover", "tp_light", "tp_heavy", "tp_garrison_cover", "tp_negative"];

export function round(x) { return Math.floor(x + 0.5); } // JS Math.round for every real x

export function minmax(m) { return (m.min + Math.max(m.min, m.max)) / 2; }

export function windTime(s) { return Math.floor(s * 8 + 1e-4) / 8; }

// Repairs -1 sentinels by MUTATING the shared range instance, like engine.js FillRangetable.
export function fillRange(r) {
  const d = r.distance;
  if (d.near === -1) d.near = r.min;
  if (d.far === -1) d.far = r.max;
  if (d.mid === -1) d.mid = (d.near + d.far) / 2;
}

export function rangeModifier(range, m, r) {
  if (r.distance.near === -1 || r.distance.mid === -1 || r.distance.far === -1) fillRange(r);
  let mn = m.near, mmid = m.mid, mf = m.far;
  if (m.mid === -1 && m.near !== -1 && m.far !== -1) {
    mn = m.near; mmid = (m.near + m.far) / 2; mf = m.far;
  }
  if (range > r.max || range < r.min) return 0;
  const dn = r.distance.near, dm = r.distance.mid, df = r.distance.far;
  if (range <= dn) return mn;
  if (range === dm && m.mid !== -1) return mmid;
  if (range >= df) return mf;
  if (mn === mmid && mmid === mf) return mn;
  if (range > dm) return mmid - (mmid - mf) * (range - dm) / (df - dm);
  return mn - (mn - mmid) * (range - dn) / (dm - dn);
}

export function circleA(r) { return Math.PI * r * r; }

export function distanceScatter(w, range) {
  const s = w.scatter;
  return s.distance_scatter_ratio * range < s.distance_scatter_max
    ? s.distance_scatter_ratio * range : s.distance_scatter_max;
}

export function scatterArea(w, range) {
  const s = w.scatter;
  const yscatter = distanceScatter(w, range);
  const angletan = Math.tan(s.angle_scatter * (Math.PI / 180));
  return 2 * yscatter * ((range + yscatter) * angletan + (range - yscatter) * angletan);
}

// The reference commented out the circle-segment overflow math, so overflow is always 0.
export function circleOnTrapezoid(w, range, radius, previous) {
  const s = w.scatter;
  const yscatter = distanceScatter(w, range);
  const angletan = Math.tan(s.angle_scatter * (Math.PI / 180));
  const ymax = yscatter * (1 + s.distance_scatter_offset);
  const xmax = (range + yscatter) * angletan;
  if (xmax * xmax + ymax * ymax <= radius * radius) return 1 - previous;
  const result = circleA(radius) / scatterArea(w, range) - previous;
  return result >= 0 ? result : 0;
}

// pages.js AOERadius — sample bands; the "far" sample is the blast radius itself.
export function aoeRadius(aoe) {
  const near = aoe.distance.near + (aoe.distance.mid - aoe.distance.near) / 2;
  const mid = aoe.distance.mid + (aoe.distance.far - aoe.distance.mid) / 2;
  return [near, mid, aoe.area_info.radius];
}

export function limithitpercent(hits, aoe) {
  const near = hits[0], mid = hits[1], far = hits[2];
  if (near >= 1) return near * aoe.damage.near;
  if (near + mid >= 1) return near * aoe.damage.near + (1 - near) * aoe.damage.mid;
  if (near + mid + far > 1)
    return near * aoe.damage.near + mid * aoe.damage.mid + (1 - near - mid) * aoe.damage.far;
  return near * aoe.damage.near + mid * aoe.damage.mid + far * aoe.damage.far;
}

export const MODIFIER_OPERATIONS = {
  multiplication: (x, v) => x * v,
  addition: (x, v) => x + v,
  multiplication_addition: (x, v) => x * (1 + v),
  multiply_add: (x, v) => x * v,
  set: (x, v) => v,
};

const MODIFIER_FIELDS = {
  accuracy_weapon_modifier: [["accuracy", "near"], ["accuracy", "mid"], ["accuracy", "far"]],
  damage_weapon_modifier: [["damage", "min"], ["damage", "max"]],
  cooldown_weapon_modifier: [["cooldown", "duration", "min"], ["cooldown", "duration", "max"]],
  reload_weapon_modifier: [["reload", "duration", "min"], ["reload", "duration", "max"]],
  range_weapon_modifier: [["range", "max"]],
  weapon_burst_length_modifier: [["burst", "duration", "min"], ["burst", "duration", "max"]],
  weapon_burst_rate_of_fire_modifier: [["burst", "rate_of_fire", "min"], ["burst", "rate_of_fire", "max"]],
  weapon_penetration_modifier: [["penetration", "near"], ["penetration", "mid"], ["penetration", "far"]],
  weapon_scatter: [["scatter", "angle_scatter"], ["scatter", "distance_scatter_ratio"], ["scatter", "distance_scatter_max"]],
};

// Applies to a CLONE only; skips missing or non-number fields; rounds to 4 decimals.
export function applyModifier(w, type, operation, value) {
  const op = MODIFIER_OPERATIONS[operation];
  if (!op) return;
  const fields = MODIFIER_FIELDS[type] ?? []; // suppression / fire-cone types are no-ops, like the reference
  for (const path of fields) {
    let obj = w;
    for (const k of path.slice(0, -1)) obj = obj?.[k];
    const key = path[path.length - 1];
    const cur = obj?.[key];
    if (typeof cur === "number") obj[key] = round(op(cur, value) * 10000) / 10000;
  }
}

export class Engine {
  constructor() {
    this.cover = 0;          // currentcover
    this.targetSize = 1;     // applyTarget: clamped > 0, else 1
    this.targetArmor = 1;    // applyTarget: clamped > 0, else 1
    this.targetTypes = ["infantry"];
    this.dotStacks = 1;      // UI clamps 1..20
  }

  coverVal(w) {
    return w.cover_table?.[COVER_KEYS[this.cover]] ?? { accuracy_multiplier: 1, damage_multiplier: 1 };
  }

  getDamage(w) { return minmax(w.damage) * this.coverVal(w).damage_multiplier; }

  penetrate(pen) {
    const p = pen / this.targetArmor;
    if (p <= 0.03) return 0;
    if (p >= 1) return 1;
    return p;
  }

  burstExpectation(w, range, moving) {
    if (!w.burst || !w.burst.can_burst) return [0.125, 1];
    let durmod = rangeModifier(range, w.burst.duration_multiplier, w.range);
    if (moving) durmod *= w.moving.burst_multiplier;
    const rofmod = rangeModifier(range, w.burst.rate_of_fire_multiplier, w.range);

    const dmin = w.burst.duration.min;
    const dmax = Math.max(dmin, w.burst.duration.max);
    const rmin = w.burst.rate_of_fire.min;
    const rmax = Math.max(rmin, w.burst.rate_of_fire.max);

    const N = 32;
    let ticks = 0, shots = 0;
    for (let i = 0; i < N; i++) {
      const x = (dmin + (dmax - dmin) * (i + 0.5) / N) * durmod * 8;
      const n = Math.floor(x);
      const p = x - n;
      const t0 = Math.max(1, n), t1 = Math.max(1, n + 1);
      for (let j = 0; j < N; j++) {
        const r = (rmin + (rmax - rmin) * (j + 0.5) / N) / 8 * rofmod;
        for (const [t, prob] of [[t0, 1 - p], [t1, p]]) {
          const s = r >= 1 ? t * r : Math.floor(1 - r + t * r + 1e-9);
          shots += s * prob;
          ticks += t * prob;
        }
      }
    }
    ticks /= N * N;
    shots /= N * N;
    return [ticks * 0.125, shots];
  }

  dpsTime(w, range, moving) {
    const burst = this.burstExpectation(w, range, moving)[0];
    const windup = windTime(w.fire.wind_up);
    const winddown = windTime(w.fire.wind_down);
    const reloadfreq = minmax(w.reload.frequency);
    const aimmod = rangeModifier(range, w.aim.aim_time_multiplier, w.range);
    const fireaim = minmax(w.aim.fire_aim_time) * aimmod;
    const readyaim = minmax(w.aim.ready_aim_time) * aimmod;
    let cooldown = minmax(w.cooldown.duration) * rangeModifier(range, w.cooldown.duration_multiplier, w.range);
    const reloadduration = minmax(w.reload.duration) * rangeModifier(range, w.reload.duration_multiplier, w.range);
    if (moving) cooldown *= w.moving.cooldown_multiplier;

    let time = burst + fireaim + cooldown + windup + winddown;
    time *= reloadfreq;
    // readyaim is computed like the reference but never used; the extra cooldown is added
    // only when reload.frequency.max == 0.
    time += fireaim + reloadduration + burst + windup + winddown;
    void readyaim;
    if (w.reload.frequency.max === 0) time += cooldown;
    return time;
  }

  firstShotDelay(w, range) {
    const burst = this.burstExpectation(w, range, false)[0];
    const aimmod = rangeModifier(range, w.aim.aim_time_multiplier, w.range);
    const fireaim = minmax(w.aim.fire_aim_time) * aimmod;
    const windup = windTime(w.fire.wind_up);
    return burst + fireaim + windup;
  }

  getAccuracy(w, range, moving, noclip = false) {
    let acc = rangeModifier(range, w.accuracy, w.range) * this.coverVal(w).accuracy_multiplier;
    if (acc === 0 || (acc >= 3 && !noclip)) return 0;
    acc *= this.targetSize;
    if (moving) acc *= w.moving.accuracy_multiplier;
    if (!noclip && acc > 1) acc = 1;
    return acc;
  }

  numberOfShots(w, range, moving) {
    return this.burstExpectation(w, range, moving)[1] * (minmax(w.reload.frequency) + 1);
  }

  typeMultipliers(w) {
    for (const row of w.target_type_table ?? []) {
      if (row.unit_type && this.targetTypes.includes(row.unit_type) && row.weapon_multipliers)
        return row.weapon_multipliers;
    }
    return { accuracy_multiplier: 1, damage_multiplier: 1, penetration_multiplier: 1 };
  }

  // pages.js aoeFactor — 24x24 integration over the scatter wedge; target counted once.
  aoeFactor(w, d) {
    const r = w.area_effect?.area_info?.radius ?? 0;
    if (!(r > 0) || !w.scatter) return 0;
    const aoe = w.area_effect, s = w.scatter;
    let n = aoe.distance.near, m = aoe.distance.mid;
    let f = aoe.distance.far;
    if (f <= 0 || f > r) f = r; // band clamp
    const dn = aoe.damage.near, dm = aoe.damage.mid, df = aoe.damage.far;

    const band = (x) => {
      if (x > f) return 0;
      if (x <= n) return dn;
      if (x <= m) return dn + (dm - dn) * (x - n) / Math.max(m - n, 1e-9);
      return dm + (df - dm) * (x - m) / Math.max(f - m, 1e-9);
    };

    const half = s.angle_scatter * Math.PI / 180;
    const depth = Math.min(s.distance_scatter_ratio * d, s.distance_scatter_max);
    let sum = 0, weight = 0;
    const steps = 24;
    for (let i = 0; i < steps; i++) {
      const rr = Math.max(0, d - depth + 2 * depth * (i + 0.5) / steps);
      for (let j = 0; j < steps; j++) {
        const a = -half + 2 * half * (j + 0.5) / steps;
        const dist = Math.sqrt(Math.max(0, rr * rr + d * d - 2 * rr * d * Math.cos(a)));
        const wgt = Math.max(rr, 1e-6);
        sum += band(dist) * wgt;
        weight += wgt;
      }
    }
    const inside = 1 - Math.min(Math.max(s.distance_scatter_offset, 0), 1);
    return weight > 0 ? inside * sum / weight : 0;
  }

  dotDps(w, moving) {
    if (moving) return 0;
    const dot = w.dot;
    if (!dot || !(dot.frequency > 0)) return 0;
    const armored = this.targetArmor > 1;
    const baseDmg = this.getDamage(w) * dot.centre;
    const pen = w.penetration?.near ?? 0;
    const p = armored ? this.penetrate(pen) : Math.min(Math.max(pen, 0), 1);
    const hit = baseDmg + (armored ? dot.vehicle_penetrated : dot.infantry_penetrated);
    const miss = baseDmg * dot.deflection_multiplier + (armored ? dot.vehicle_deflected : dot.infantry_deflected);
    return (p * hit + (1 - p) * miss) * this.dotStacks / dot.frequency;
  }

  dpsCalc(w, range, moving) {
    if (w.dot) return this.dotDps(w, moving); // DoT routed first, no distance curve
    if (moving && w.moving?.disable_moving_firing) return 0;

    const tm = this.typeMultipliers(w);
    let accuracy = this.getAccuracy(w, range, moving);
    if (accuracy > 0 && (tm.accuracy_multiplier ?? 1) !== 1)
      accuracy = Math.min(1, accuracy * tm.accuracy_multiplier);

    const armored = this.targetArmor > 1;
    const splash = this.aoeFactor(w, range);
    if (accuracy === 0 && splash === 0) return 0;

    let hit = this.getDamage(w) * (tm.damage_multiplier ?? 1);
    let blast = hit;
    if (armored) {
      const pen = rangeModifier(range, w.penetration, w.range) * (tm.penetration_multiplier ?? 1);
      const p = this.penetrate(pen);
      const deflected = w.deflection && w.deflection.has_deflection_damage
        ? w.deflection.deflection_damage_multiplier : 0;
      hit *= p + (1 - p) * deflected;
      const ap = w.area_effect?.aoe_penetration?.near;
      blast *= ap !== undefined && ap !== null ? this.penetrate(ap * (tm.penetration_multiplier ?? 1)) : 0;
    }
    const miss = (1 - Math.min(accuracy, 1)) * splash;
    const perShot = hit * accuracy + blast * miss;
    return perShot * this.numberOfShots(w, range, moving) / this.dpsTime(w, range, moving);
  }

  // engine.js isBallistic — raw accuracy.near gate; stationary only in the UI.
  isBallistic(w) {
    const acc = w.accuracy?.near;
    const radius = w.area_effect?.area_info?.radius ?? 0;
    return !(w.burst && w.burst.can_burst) && !!w.hasprojectile
      && (acc < 0.1 || acc > 10 || radius > 2 || this.getDamage(w) >= 80);
  }

  // Full-range DPS array [0..range.max]; ballistic weapons return [penetration, seconds,
  // hitDamage, aoeDamage] instead of a curve. NaN inputs (incomplete weapon data) -> [].
  fullRangeDps(w, moving, forcedps) {
    if (!forcedps && w.burst && w.burst.can_burst) forcedps = true;
    if (w.range) fillRange(w.range);
    const acc = w.accuracy?.near;
    const radius = w.area_effect?.area_info?.radius ?? 0;
    if (!forcedps && w.hasprojectile
      && (acc < 0.1 || acc > 10 || radius > 2 || this.getDamage(w) >= 80)) {
      return this.generateBallisticData(w, moving) ?? [];
    }
    const max = Math.floor(w.range?.max);
    if (!Number.isFinite(max)) return [];
    const dps = new Array(max + 1);
    for (let i = 0; i <= max; i++) dps[i] = this.dpsCalc(w, i, moving);
    return dps;
  }

  // GenerateBallisticData — penetration capped 525, reload seconds capped 20; null when moving.
  generateBallisticData(w, moving) {
    if (moving) return null;
    if (!w.scatter || !w.area_effect) return null;
    const res = new Array(4);
    res[0] = rangeModifier(minmax(w.range), w.penetration, w.range);
    if (res[0] >= 525) res[0] = 525;
    res[1] = this.dpsTime(w, minmax(w.range), moving) / this.numberOfShots(w, 40, false);
    if (res[1] >= 20) res[1] = 20;
    res[2] = this.getDamage(w);
    const radi = aoeRadius(w.area_effect);
    const h0 = circleOnTrapezoid(w, 40, radi[0], 0);
    const h1 = circleOnTrapezoid(w, 40, radi[1], h0);
    const h2 = circleOnTrapezoid(w, 40, radi[2], h0 + h1);
    res[3] = res[2] * limithitpercent([h0, h1, h2], w.area_effect);
    return res;
  }
}
