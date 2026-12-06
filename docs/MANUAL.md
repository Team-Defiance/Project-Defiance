# manual.json

`manual.json` is the hand-written layer. The exporter never reads or writes it: everything
numeric about a unit, building or weapon comes from `ebps.json`, `sbps.json` and `weapon.json`,
and this file only holds copy and the costs the XML does not expose.

There is one copy — the file the Blazor site ships:

- `DefianceWebModule/DefianceFrontend/DefianceFrontend.Client/wwwroot/data/manual.json`

The old `WebTemplate` prototype mirror has been untracked from the repo; edit this file directly.

## Key rule

Keys are blueprint keys, never display names:

| Key kind | Where it comes from |
| --- | --- |
| squad key | `sbps.json` entry `key` (e.g. `rifleman_squad_defiance`) |
| weapon key | `weapon.json` entry `key` (e.g. `m1_garand_riflemen_defiance`) |
| faction id | `aef`, `british`, `german`, `soviet`, `west_german` |

An entry whose key matches nothing renders as missing (`—`) on the site, so never invent a key.

## Text rules

- `\n` inside a string means a separate bullet. Hero descriptions, faction tier descriptions,
  squad rows and veterancy bonus text are all split on newlines; blank lines are dropped.
- Write only values you have verified. Anything absent shows as `—`; the site never fills a gap
  with a guess.
- Numbers are displayed with two decimals, so author whole numbers where the game uses them.

## Unit entry

```json
"rifleman_squad_defiance": {
  "description": "The backbone of the US Army. Riflemen are expected to adapt and improvise no matter what stands in their way. They may not arrive with all the answers, but they usually find them before the day is over.",
  "extra_text": "Can be upgraded with double M1918 BARs or dual M9 Bazooka Rocket Launchers.",
  "screen_name": "Riflemen",
  "role": "Standard Infantry / Anti-Infantry",
  "cost": { "time": 25, "manpower": 280, "munitions": 0, "fuel": 0 },
  "reinforce": { "manpower": 28, "munitions": 0, "fuel": 0 },
  "veterancy": [
    { "level": 1, "bonuses": "-20% Weapon Reload Time" },
    { "level": 2, "bonuses": "-20% Weapon Cooldown\n-15% Target Size\n-33% Ability Recharge Time" },
    { "level": 3, "bonuses": "+30% Weapon Accuracy\n-20% Target Size" },
    { "level": 4, "bonuses": "-0.5s Grenade Fuse Time\n+2.5s 'Sprint' Ability Duration" },
    { "level": 5, "bonuses": "-10 Munitions Cost for Grenades" }
  ],
  "upgrades": [
    { "key": "upgrade/defiance/item/rifleman_dualbazooka_upgrade_defiance", "category": "weapon",
      "title": "Anti-Tank Package", "description": "...", "costs": { "time": 30, "munitions": 30 } }
  ],
  "abilities": [
    { "key": "abilities/aef/modal_ability/grenades/mk2_frag_grenade_rifleman_defiance", "category": "grenade",
      "title": "Throw Mk 2 Frag Grenade", "description": "...", "costs": {  "munitions": 30 } }
  ]
}
```

| Field | What the site does with it | Notes |
| --- | --- | --- |
| `description` | hero paragraph, and the squad row on a faction page | plain string; the hero renders it as one paragraph, not bullets |
| `extra_text` | muted line below the hero description | optional supporting note (e.g. upgrade hints); omitted when not authored |
| `screen_name` | row title on faction pages; wins over the exported `ScreenName` | only worth authoring when the export value is unusable |
| `cost` | sidebar **Costs** block | numbers; the block only renders if `time` or `manpower` is present |
| `reinforce` | sidebar **Reinforce** block | numbers, same four keys; labels are title-cased (`fuel` → "Fuel"). Eligibility is derived from the exported loadout, not authored: a squad whose loadout holds a single entity (vehicle, gun, plane) shows "Cannot be reinforced" and needs no `reinforce` field |
| `veterancy` | sidebar rank list, matched to the exported rank | see below |
| `role` | yellow line above the name on the unit detail hero | free-form combat role text; omitted when not authored |
| `image` | the **portrait** on the unit detail hero | site-root-relative path, see **Images** |
| `icon` | the small icon on faction rows and unit cards | site-root-relative path, see **Images** |
| `upgrades` / `abilities` | the unit page tabs | deferred pass, shape below |

Cost keys are always `time`, `manpower`, `munitions`, `fuel`. Unit entries use `cost`; tech tiers and
upgrade/ability items use `costs` — that difference is deliberate and the UI reads each accordingly.

Nothing here duplicates an exported value. HP, sight range, speed, frontal and rear armour,
camouflage detection radius, capture and decapture multipliers, target size and magazine size all
come from the exports.

## Veterancy

Levels and the XP needed to reach them are exported: `sbps.json` carries
`veterancy.levels[].{level, xp}` (158 squads have them). Manual entries therefore only add text:

```json
"veterancy": [{ "level": 3, "bonuses": "Bonus text for rank 3.\nMore detail." }]
```

- `level` must match an exported level. A manual level with no exported twin renders nothing.
- `bonuses` is currently unfilled everywhere, because the rank bonuses live in the game's `.ucs`
  files and there is no `.ucs` parser yet. Hand-type the text only when you have read it from the
  file; do not paraphrase a bonus you have not seen.
- The exporter also carries forward an empty per-level `description` slot inside `sbps.json`. The
  site does not read it — bonus text belongs in `manual.json`, not in the export.

## Faction block

```json
"german": {
  "hq_buildings": {
    "T0": {
      "building": "hq_mp",
      "name": "Kampfgruppe Hauptquartier",
      "hitpoint": 3000,
      "description": "The command nexus of the Wehrmacht, the Kampfgruppe Hauptquartier organizes Pioniere, machine gun teams, and elite Panzergrenadiere. From here, the foundations of every battlefield formation are laid, ensuring strength and tactical cohesion in combat.\nAllows production of Pioniere, MG42 HMG teams and Panzergrenadiere. Research Battle Phases to unlock additional equipment, units and construction options.",
      "costs": { "time": 90, "manpower": 500, "munitions": 0, "fuel": 0 },
      "units": ["pioniere_defiance", "hmg42_machine_gun_squad_defiance", "panzergrenadiere_defiance"],
        "upgrades": [
          { "key": "upgrade/german/research/battle_phase_2_mp", "title": "Battle Phase 2" },
          { "key": "upgrade/german/research/battle_phase_3_mp", "title": "Battle Phase 3" },
          { "key": "upgrade/german/research/battle_phase_4_mp", "title": "Battle Phase 4" },
          { "key": "upgrade/german/research/medkit_upgrade_defiance", "title": "Medical Kits" },
          { "key": "upgrade/german/research/vehicle_skirts_global_wehr", "title": "Vehicle Side Skirts" }
        ]
    }
  }
}
```

This block is authored because the exporter does not read building spawn lists or upgrade lists.
Tier names are free-form; the page lists them in file order. Defiance tech buildings start at
Tier 0, so every faction's tier keys run `T0` upward.

- `building` is the real `ebps` key.
- `name` is hand-written copy — the game's locstrings are not in the repo.
- `hitpoint` and `costs` are read from the building XML (`health_ext` / `cost_ext`); keep them
  matching the export.
- `units` and `upgrades[].key` are the real `spawner_ext` / `upgrade_ext` references.
- A tier with no real structure keeps `hitpoint: null`, empty arrays and a `note`.
- `image` is the structure's large artwork, shown on the faction page building cards; tech tiers
  also carry `icon` for appearances outside that page (see **Images**).
- The faction object's own `image` is its badge: the emblem in the faction page header and the
  small badge on the index page's faction directory.

## Weapon entries

```json
"m1_garand_riflemen_defiance": { "description": "Semi-automatic rifle, eight-round magazine." }
```

`description` renders as the weapon's copy, and `image` as its artwork (see **Images**). The DoT fields (`dot.deflection_multiplier`,
`dot.infantry_penetrated`, `dot.vehicle_penetrated`, `dot.infantry_deflected`,
`dot.vehicle_deflected`) are accepted by the frontend but stay inert for now: the DoT model also
needs the tick object (`dot` with `dot_weapon_resolved`) from `weapon.json`, which the exporter does
not emit yet. 31 weapons carry a real `damage_over_time_ref` today, so DoT weapons show tick data
only. This belongs to the weapons pass.

## Images

Every entry object — a faction, a unit, a faction tech tier, an upgrade or ability item, a weapon —
may carry an `image` field. **Unit and structure entries carry two fields**: the game ships each
unit and building as a small icon and a large portrait, so

```json
"rifleman_squad_defiance": {
  "icon": "img/units/Icons_units_unit_aef_riflemen.png",
  "image": "img/units/Icons_portraits_unit_aef_rifleman_s_portrait.png",
  "description": "..."
}
```

```json
"T0": {
  "building": "german_hq_mp",
  "icon": "img/structures/Icons_buildings_building_german_hq.png",
  "image": "img/structures/Icons_portraits_building_german_headquarters_s_portrait.png",
  ...
}
```

- `image` is the large artwork: the unit detail page hero portrait, the faction badge, and the
  faction page building cards. `icon` is the small artwork and is used wherever a unit or structure
  appears **outside** its detail page — faction page unit rows, `/units` cards, construct rows.
- A portrait is never squeezed into a row and an icon is never blown up into the hero: each field
  falls back to the placeholder on its own, so authoring one without the other degrades cleanly.
- The value is a path relative to the site root, so it resolves against
  `DefianceWebModule/DefianceFrontend/DefianceFrontend.Client/wwwroot/`. Art lives under
  `wwwroot/img/` (`img/factions/…`, `img/units/…`, `img/structures/…`, `img/icons/…`).
- All art is hand-authored. The site never guesses a filename: an entry without `image`/`icon`
  shows the placeholder logo (`img/defdeflogo_border.png`), and nothing renders a path that does
  not exist.

## Deferred

- Upgrades and abilities get their own pass; until then their keys are not checked against
  `sbps.json` `upgrade_refs`.
- No validator runs against this file yet. Keys that match no exported entry simply render as `—`.
