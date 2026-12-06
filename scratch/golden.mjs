// Parity harness: runs the REFERENCE engine.js + pages.js (read-only) in a stubbed
// Node context over the committed fixtures and writes golden values back to
// exporter/CoH2.Dps.Tests/data/. The C# CoH2.Dps.Tests assert the C# engine
// reproduces these numbers exactly; commit both files after regenerating.
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';

const REF = 'D:/ProgrammingProjects/COH2-VeLas-DPS';
const DATA = 'C:/Mod/Project-Defiance/exporter/CoH2.Dps.Tests/data';
const fx = JSON.parse(fs.readFileSync(path.join(DATA, 'fixtures.json'), 'utf8'));

function el() {
  return {
    style: {}, classList: { toggle() {} }, appendChild() {}, setAttribute() {},
    addEventListener() {}, innerHTML: '', textContent: '', value: '',
  };
}
const ctx = vm.createContext({
  SITE: {
    pages: fx.pages, weapons: fx.weapons, factions: ['aef'], categories: ['c'],
    generated: 'fixture',
  },
  document: { createElement: el, getElementById: () => null, createTextNode: () => ({}) },
  window: { addEventListener() {} },
  location: { hash: '' },
  history: { replaceState() {} },
  google: { visualization: { DataTable: function () {}, LineChart: function () {}, BubbleChart: function () {} } },
  console,
});
vm.runInNewContext(fs.readFileSync(path.join(REF, 'engine.js'), 'utf8'), ctx);
vm.runInNewContext(fs.readFileSync(path.join(REF, 'pages.js'), 'utf8'), ctx);

const script = `
var out = { dps: [], ballistic: [], dot: [], modifiers: [] };
function setTarget(types, size, armor) { TARGET.types = types; TARGET.size = size; TARGET.armor = armor; applyTarget(); }
var keys = Object.keys(SITE.weapons);
var covers = [0, 1, 2, 3, 4];
var armors = [1, 2, 3];
var sizes = [1, 10];
var typeSets = [["infantry"], ["vehicle"], ["plane"]];

for (var k = 0; k < keys.length; k++) {
  var wk = keys[k];
  if (SITE.weapons[wk].dot) {
    for (var c = 0; c < covers.length; c++) {
      for (var a = 0; a < armors.length; a++) {
        for (var s = 1; s <= 4; s += 3) { // stacks 1 and 4
          currentcover = c;
          setTarget(["infantry"], 1, armors[a]);
          pageState[0].dotStacks = s;
          out.dot.push({ weapon: wk, cover: c, armor: armors[a], stacks: s, values: fullRangeDPS(0, k, false, true) });
        }
      }
    }
    pageState[0].dotStacks = 1;
    continue;
  }
  for (var c = 0; c < covers.length; c++) {
    currentcover = c;
    setTarget(["infantry"], 1, 1);
    out.ballistic.push({ weapon: wk, cover: c, values: fullRangeDPS(0, k, false, false) });
    for (var t = 0; t < typeSets.length; t++) {
      for (var a = 0; a < armors.length; a++) {
        for (var sz = 0; sz < sizes.length; sz++) {
          for (var mv = 0; mv <= 1; mv++) {
            if (mv && SITE.weapons[wk].moving.disable_moving_firing) continue;
            setTarget(typeSets[t], sizes[sz], armors[a]);
            out.dps.push({ weapon: wk, cover: c, types: typeSets[t], armor: armors[a], size: sizes[sz], moving: mv === 1, values: fullRangeDPS(0, k, mv === 1, true) });
          }
        }
      }
    }
  }
}

var modCases = [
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
  ["weapon_horizontal_fire_cone", "set", 30]
];
currentcover = 0;
dotStacksNow = 1;
setTarget(["infantry"], 1, 1);
for (var k = 0; k < keys.length; k++) {
  for (var m = 0; m < modCases.length; m++) {
    var copy = JSON.parse(JSON.stringify(SITE.weapons[keys[k]]));
    applyModifier(copy, modCases[m][0], modCases[m][1], modCases[m][2]);
    copy.range = FillRangetable(copy.range);
    out.modifiers.push({
      weapon: keys[k], type: modCases[m][0], operation: modCases[m][1], value: modCases[m][2],
      accuracy: [copy.accuracy.near, copy.accuracy.mid, copy.accuracy.far],
      damage: [copy.damage.min, copy.damage.max],
      cooldown: [copy.cooldown.duration.min, copy.cooldown.duration.max],
      reload: [copy.reload.duration.min, copy.reload.duration.max],
      rangeMax: copy.range.max,
      burstDuration: [copy.burst.duration.min, copy.burst.duration.max],
      burstRof: [copy.burst.rate_of_fire.min, copy.burst.rate_of_fire.max],
      penetration: [copy.penetration.near, copy.penetration.mid, copy.penetration.far],
      scatter: copy.scatter ? [copy.scatter.angle_scatter, copy.scatter.distance_scatter_offset, copy.scatter.distance_scatter_ratio, copy.scatter.distance_scatter_max] : null,
      dpsAt15: DPSCalc(copy, 15, false)
    });
  }
}
JSON.stringify(out);
`;

const result = vm.runInNewContext(script, ctx);
fs.writeFileSync(path.join(DATA, 'golden.json'), result);
const parsed = JSON.parse(result);
console.log(`golden.json: dps=${parsed.dps.length} ballistic=${parsed.ballistic.length} dot=${parsed.dot.length} modifiers=${parsed.modifiers.length}`);
