// Parity harness for WebTemplate/js/engine.js: replays the same case loops as
// scratch/golden.mjs and asserts against scratch/golden.json (generated from the
// reference engine.js/pages.js), EPS 1e-9. Mirrors CoH2.Dps.Tests.
import fs from 'node:fs';
import path from 'node:path';
import { Engine, applyModifier } from '../WebTemplate/js/engine.js';

const SCRATCH = 'C:/Mod/Project-Defiance/scratch';
const EPS = 1e-9;
const fx = JSON.parse(fs.readFileSync(path.join(SCRATCH, 'fixtures.json'), 'utf8'));
const golden = JSON.parse(fs.readFileSync(path.join(SCRATCH, 'golden.json'), 'utf8'));

let checks = 0, failures = 0, label = "";
function near(a, b) {
  checks++;
  if (!(Number.isNaN(a) && Number.isNaN(b)) && Math.abs(a - b) > EPS) {
    failures++;
    console.log(`FAIL [${label}] ${a} != ${b} (diff ${Math.abs(a - b)})`);
  }
}
function nearArr(a, b) {
  if (a === null || b === null) { checks++; if (a === b) return; failures++; console.log(`FAIL null mismatch`); return; }
  if (a.length !== b.length) { checks++; failures++; console.log(`FAIL length ${a.length} != ${b.length}`); return; }
  for (let i = 0; i < a.length; i++) near(a[i], b[i]);
}

const eng = new Engine();
const weapons = fx.weapons;
// golden.mjs's pages.js FillRangetable is PURE: SITE.weapons keep their -1 sentinels,
// so modifier clones start pristine. Take the untouched copy BEFORE any case loops.
const pristine = JSON.parse(JSON.stringify(fx.weapons));
const keys = Object.keys(weapons);
const covers = [0, 1, 2, 3, 4];
const armors = [1, 2, 3];
const sizes = [1, 10];
const typeSets = [["infantry"], ["vehicle"], ["plane"]];

function setTarget(types, size, armor) {
  eng.targetTypes = types; eng.targetSize = size; eng.targetArmor = armor;
}

// --- dot / ballistic / dps cases, same loop order as golden.mjs ---
for (let k = 0; k < keys.length; k++) {
  const wk = keys[k];
  if (weapons[wk].dot) {
    for (const c of covers) for (const a of armors) for (let s = 1; s <= 4; s += 3) {
      eng.cover = c; setTarget(["infantry"], 1, a); eng.dotStacks = s;
      const g = golden.dot.find(x => x.weapon === wk && x.cover === c && x.armor === a && x.stacks === s);
      label = `dot ${wk} cover${c} armor${a} stacks${s}`;
      nearArr(eng.fullRangeDps(weapons[wk], false, true), g.values);
    }
    eng.dotStacks = 1;
    continue;
  }
  for (const c of covers) {
    eng.cover = c; setTarget(["infantry"], 1, 1);
    const gb = golden.ballistic.find(x => x.weapon === wk && x.cover === c);
    label = `ballistic ${wk} cover${c}`;
    nearArr(eng.fullRangeDps(weapons[wk], false, false), gb.values);
    for (const t of typeSets) for (const a of armors) for (const sz of sizes) for (const mv of [false, true]) {
      if (mv && weapons[wk].moving.disable_moving_firing) continue;
      setTarget(t, sz, a);
      label = `dps ${wk} cover${c} ${t.join()} armor${a} size${sz} moving=${mv}`;
      const g = golden.dps.find(x => x.weapon === wk && x.cover === c
        && x.types.join() === t.join() && x.armor === a && x.size === sz && x.moving === mv);
      nearArr(eng.fullRangeDps(weapons[wk], mv, true), g.values);
    }
  }
}

// --- modifier cases ---
const modCases = [
  ["accuracy_weapon_modifier", "multiplication", 0.75],
  ["accuracy_weapon_modifier", "addition", 0.05],
  ["damage_weapon_modifier", "multiplication_addition", 0.333333],
  ["damage_weapon_modifier", "multiply_add", 2.5],
  ["cooldown_weapon_modifier", "set", 0.5],
  ["reload_weapon_modifier", "multiplication", 0.6],
  ["range_weapon_modifier", "addition", 12],
  ["weapon_burst_length_modifier", "multiplication_addition", 0.25],
  ["weapon_burst_rate_of_fire_modifier", "addition", 1],
  ["weapon_penetration_modifier", "multiplication_addition", 0.3333333333],
  ["weapon_scatter", "multiplication", 0.5],
  ["weapon_suppression_modifier", "multiplication", 2],
  ["weapon_horizontal_fire_cone", "set", 30],
];
eng.cover = 0; eng.dotStacks = 1; setTarget(["infantry"], 1, 1);
for (let k = 0; k < keys.length; k++) {
  for (const [type, op, value] of modCases) {
    const copy = JSON.parse(JSON.stringify(pristine[keys[k]]));
    applyModifier(copy, type, op, value);
    if (copy.range) fill(copy.range);
    const g = golden.modifiers.find(x => x.weapon === keys[k] && x.type === type && x.operation === op);
    label = `modifier ${keys[k]} ${type}/${op}`;
    nearArr(copy.accuracy ? [copy.accuracy.near, copy.accuracy.mid, copy.accuracy.far] : null, g.accuracy);
    nearArr(copy.damage ? [copy.damage.min, copy.damage.max] : null, g.damage);
    nearArr(copy.cooldown ? [copy.cooldown.duration.min, copy.cooldown.duration.max] : null, g.cooldown);
    nearArr(copy.reload ? [copy.reload.duration.min, copy.reload.duration.max] : null, g.reload);
    near(copy.range?.max, g.rangeMax);
    nearArr(copy.burst ? [copy.burst.duration.min, copy.burst.duration.max] : null, g.burstDuration);
    nearArr(copy.burst ? [copy.burst.rate_of_fire.min, copy.burst.rate_of_fire.max] : null, g.burstRof);
    nearArr(copy.penetration ? [copy.penetration.near, copy.penetration.mid, copy.penetration.far] : null, g.penetration);
    nearArr(copy.scatter ? [copy.scatter.angle_scatter, copy.scatter.distance_scatter_offset,
      copy.scatter.distance_scatter_ratio, copy.scatter.distance_scatter_max] : null, g.scatter);
    near(eng.dpsCalc(copy, 15, false), g.dpsAt15);
  }
}

function fill(r) {
  if (r.distance.near === -1) r.distance.near = r.min;
  if (r.distance.far === -1) r.distance.far = r.max;
  if (r.distance.mid === -1) r.distance.mid = (r.distance.near + r.distance.far) / 2;
}

console.log(`engine-check: ${checks} checks, ${failures} failures`);
process.exit(failures ? 1 : 0);
