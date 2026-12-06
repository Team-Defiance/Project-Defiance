// Headless check: faction grouping, display names, and filter semantics for units.html.
import fs from 'node:fs';
import { uiVisible, factionLabel, FACTION_NAMES } from '../WebTemplate/js/data.js';

const squads = JSON.parse(fs.readFileSync('exporter/out/sbps.json', 'utf8'));
const visible = squads.filter(s => uiVisible(s.key));
const byFaction = new Map();
for (const s of visible) {
  if (!byFaction.has(s.faction)) byFaction.set(s.faction, []);
  byFaction.get(s.faction).push(s);
}

let fails = 0;
const ok = (cond, msg) => { if (!cond) { fails++; console.log('FAIL', msg); } };

const keys = [...byFaction.keys()];
ok(keys.length === 5, `expected 5 factions, got ${keys.length}: ${keys.join(',')}`);
const order = ['soviet', 'aef', 'german', 'british', 'west_german'];
const sorted = keys.sort((a, b) => order.indexOf(a) - order.indexOf(b));
ok(sorted.join(',') === order.join(','), `faction order mismatch: ${sorted.join(',')}`);

ok(Object.keys(FACTION_NAMES).length === 5, 'FACTION_NAMES must cover exactly the 5 factions');
ok(factionLabel('aef') === 'US Forces', 'aef label');
ok(factionLabel('british') === 'UK Forces', 'british label');
ok(factionLabel('soviet') === 'Soviet Union', 'soviet label');
ok(factionLabel('german') === 'Wehrmacht', 'german label');
ok(factionLabel('west_german') === 'Oberkommando West', 'west_german label');

// Filter semantics (mirrors applyFilters in squads.html)
function filterGroups(fSel, q) {
  const out = [];
  for (const f of sorted) {
    if (fSel && f !== fSel) continue;
    const cards = byFaction.get(f).filter(c => !q || (c.key + ' ' + (c.squad_type ?? []).join(' ')).toLowerCase().includes(q));
    if (cards.length) out.push(f);
  }
  return out;
}
ok(filterGroups('', '').join(',') === order.join(','), 'all-factions view must show every group');
ok(filterGroups('german', '').join(',') === 'german', 'Wehrmacht selection must show only Wehrmacht');
ok(filterGroups('soviet', 'is2').join(',') === 'soviet', 'soviet + key search still has hits');
ok(filterGroups('soviet', 'sherman_m4a2_76').join(',') === 'soviet', 'lend-lease sherman_m4a2_76 lives under soviet');
ok(filterGroups('soviet', 'elefant').join(',') === '', 'german-only key under soviet filter shows nothing');
ok(byFaction.get('german').some(s => s.key.includes('panzer')), 'german contains a panzer unit');
ok(filterGroups('german', 'panzer').length === 1, 'german + panzer narrows to one group');

console.log(fails === 0 ? 'ALL PASS' : `${fails} FAILURES`);
