import fs from 'fs';

const manual = JSON.parse(fs.readFileSync('WebTemplate/data/manual.json', 'utf8'));
const idx = JSON.parse(fs.readFileSync('exporter/out/index.json', 'utf8'));
const factions = ['soviet', 'aef', 'german', 'british', 'west_german'];

let missingUnits = 0, missingUpgrades = 0, hiddenUnits = 0, total = 0;
for (const faction of factions) {
  const block = manual[faction];
  if (!block?.hq_buildings) { console.log(`MISSING faction block: ${faction}`); continue; }
  for (const [tier, b] of Object.entries(block.hq_buildings)) {
    console.log(`${faction}/${tier}: ${b.name}  hp=${b.hitpoint ?? '-'}  building=${b.building ?? '-'}  units=${b.units.length}  upgrades=${b.upgrades.length}`);
    if (b.building && !fs.existsSync(`instances/${idx[b.building]?.file ?? '??'}`)) console.log(`   BAD building key: ${b.building}`);
    for (const u of b.units) {
      total++;
      const e = idx[u];
      if (!e) { console.log(`   UNKNOWN unit: ${u}`); missingUnits++; continue; }
      if (e.root !== 'sbps') { console.log(`   not sbps: ${u} (${e.root})`); missingUnits++; continue; }
      if (/_defunc|_mp\b/.test(u)) hiddenUnits++;
    }
    for (const up of b.upgrades) {
      const rel = up.key.replace(/\//g, '\\') + '.xml';
      if (!fs.existsSync(`instances/${rel}`)) { console.log(`   UNKNOWN upgrade: ${up.key}`); missingUpgrades++; }
    }
  }
}
console.log(`\nunits total=${total} unknown=${missingUnits} hidden-variant=${hiddenUnits} unknown-upgrades=${missingUpgrades}`);
