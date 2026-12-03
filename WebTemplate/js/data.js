// Loads exporter/out/*.json + data/manual.json and adapts weapon.json to the engine's
// WeaponData shape (cover rows -> cover_table map, projectile -> hasprojectile,
// cooldown {min,max} -> cooldown.duration). Nothing is fabricated: weapons missing
// required fields are flagged incomplete and get no DPS curve.

const REQUIRED = ["damage", "accuracy", "cooldown", "reload", "range", "aim", "fire", "moving"];

export async function loadData() {
  const [weaponList, unitList, ebpsList, manualRaw] = await Promise.all([
    fetchJson("../exporter/out/weapon.json"),
    fetchJson("../exporter/out/sbps.json"),
    fetchJson("../exporter/out/ebps.json"),
    fetchJson("data/manual.json").catch(() => ({})),
  ]);
  const weapons = new Map();
  for (const raw of weaponList) weapons.set(raw.key, adaptWeapon(raw, manualRaw[raw.key]));
  const entities = new Map();
  for (const raw of ebpsList) entities.set(raw.key, raw);
  return { weapons, entities, units: unitList, manual: manualRaw };
}

async function fetchJson(url) {
  const res = await fetch(url);
  if (!res.ok) throw new Error(`fetch failed: ${url} (${res.status})`);
  return res.json();
}

// Variant blueprints (_defunc / _mp) are filtered from the UI lists like the reference tool.
export function uiVisible(key) {
  return !key.endsWith("_defunc") && !key.endsWith("_mp");
}

// The mod ships exactly five playable factions; sbps keys map to their display names.
export const FACTION_NAMES = {
  soviet: 'Soviet Union',
  aef: 'US Forces',
  german: 'Wehrmacht',
  british: 'UK Forces',
  west_german: 'Oberkommando West',
};
export const factionLabel = key => FACTION_NAMES[key] ?? key;

export function adaptWeapon(raw, manualEntry) {
  const coverTable = {};
  for (const row of raw.cover ?? []) {
    coverTable[row.key] = {
      accuracy_multiplier: row.accuracy_multiplier ?? 1,
      damage_multiplier: row.damage_multiplier ?? 1,
    };
  }
  const incomplete = REQUIRED.some(f => raw[f] == null);

  const dotInfo = raw.dot ?? null; // exporter dot block, for display (frequency/duration/ticks)
  let dot = null;                  // engine-capable DoT only when extras are authored in manual.json
  const extras = manualEntry?.dot;
  if (dotInfo && extras && dotInfo.dot_weapon_resolved) {
    dot = {
      frequency: dotInfo.frequency,
      centre: dotInfo.centre ?? 1,
      deflection_multiplier: extras.deflection_multiplier ?? 1,
      infantry_penetrated: extras.infantry_penetrated ?? 0,
      vehicle_penetrated: extras.vehicle_penetrated ?? 0,
      infantry_deflected: extras.infantry_deflected ?? 0,
      vehicle_deflected: extras.vehicle_deflected ?? 0,
    };
  }

  const w = { ...raw };
  w.cover_table = coverTable;
  w.hasprojectile = !!raw.projectile;
  w.cooldown = raw.cooldown ? { duration: raw.cooldown, duration_multiplier: { near: 1, mid: 1, far: 1 } } : null;
  w.reload = raw.reload ? { ...raw.reload, duration_multiplier: { near: 1, mid: 1, far: 1 } } : null;
  if (w.range && !w.range.distance) w.range.distance = { near: -1, mid: -1, far: -1 }; // -1 sentinels get repaired by fillRange
  w.dot = dot;
  w.dotInfo = dotInfo;
  w.incomplete = incomplete;
  w.dotUnknown = !!dotInfo && dot === null;
  w.description = manualEntry?.description ?? null;
  return w;
}
