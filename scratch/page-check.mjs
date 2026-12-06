// Reproduce unit-page weapon rendering in Node against the real exporter JSON.
import fs from 'node:fs';
import { loadData, adaptWeapon } from '../WebTemplate/js/data.js';
import { Engine, COVER_KEYS, minmax } from '../WebTemplate/js/engine.js';

globalThis.fetch = async (url) => {
  const rel = url.startsWith('../exporter') ? url.slice(3) : 'WebTemplate/' + url;
  return { ok: true, json: async () => JSON.parse(fs.readFileSync(rel, 'utf8')) };
};

const { weapons } = await loadData();
const w = weapons.get('m1_garand_riflemen_defiance');
const eng = new Engine();
const vals = eng.fullRangeDps(w, false, false);
console.log('vals len', vals.length, 'first', vals[0], 'last', vals.at(-1), 'ballistic', eng.isBallistic(w));
console.log('cooldown:', JSON.stringify(w.cooldown));
