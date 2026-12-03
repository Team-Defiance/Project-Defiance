# DISCREPANCIES.md

Everything the reference site (D:\ProgrammingProjects\COH2-VeLas-DPS\engine.js + pages.js) does that
is not the game's real behavior, plus every port decision in `exporter/CoH2.Dps` that intentionally
keeps or compensates for it. The C# engine mirrors these quirk-for-quirk; parity is asserted in
`exporter/CoH2.Dps.Tests` against golden values generated from the reference JS (scratch/golden.mjs).

## Math quirks kept verbatim

1. **Minmax repair** (engine.js:370): `(min + Math.max(min, max)) / 2` — when data has `max < min`
   the game raises max to min, so the average is the expected value. Kept, including for
   `weapon.range` in GenerateBallisticData.
2. **WindTime** (engine.js:375): `floor(s*8 + 1e-4)/8` — wind-up/down rounded DOWN to 1/8s ticks.
3. **burstExpectation** (engine.js:385): 32×32 midpoint integration over duration × rate-of-fire;
   non-integer tick counts split probability between `max(1, floor(x))` and `max(1, floor(x)+1)`;
   shots per tick uses `floor(1 - r + t*r + 1e-9)` when `r < 1`. `!can_burst` returns `{time: 0.125,
   shots: 1}` regardless of any burst fields present.
4. **DPSTime** (engine.js:427-449): reload **duration** is used, reload **frequency** only scales the
   first block; the cooldown is added one extra time **only when `reload.frequency.max == 0`**.
5. **getAccuracy** (engine.js:460-468): non-game rule — accuracy `== 0` or `>= 3` (when not noclip)
   becomes 0; accuracy is multiplied by target size and clamped to 1. Compensated on the UI side:
   `isBallistic` (:432) and `fullRangeDPS` (:355) read the **raw** `accuracy.near` before any
   accuracy rules apply, so high-accuracy AT guns still render their ballistic chart.
6. **penetrate** (engine.js:419): `pen/armor` with a 3% floor (`<= 0.03 -> 0`) and cap at 1.
7. **numberofshots** (engine.js:483): burst shots × `(reload.frequency + 1)` — frequency means
   "extra shots per reload", not rate.
8. **Rangemodifier** (engine.js:511): piecewise near/mid/far interpolation; outside `[min, max]`
   returns multiplier **0** (weapon effectively does nothing out of range); `mid == -1` multiplier
   repaired to `(near+far)/2` locally without mutating the triple.
9. **FillRangetable** (engine.js:501): repairs `-1` distance sentinels by **mutating the shared
   weapon instance** — the repair persists for all later reads. C# mirrors this by mutating
   `RangeVal.Distance`.
10. **fullRangeDPS** (pages.js:344-352 override): burst weapons (`can_burst`) are forced to a DPS
    curve (`forcedps = true`) instead of the ballistic chart; DoT stack count is taken from
    `pageState[unit].dotStacks` for dot weapons only, reset to 1 otherwise.
11. **DPSCalc override** (pages.js:114-136): DoT weapons route to `dotDps` before anything else;
    `disable_moving_firing` returns 0 when moving; `typeMultipliers` picks the **first** target-type
    row matching the target list, default `{1,1,1}`; weapon accuracy multiplier applied only when
    accuracy > 0 and != 1 and clamped to 1; miss fraction `(1 - min(accuracy,1)) * splash`; armored
    path multiplies penetration by `penetration_multiplier`, blast penetration uses
    **`aoe_penetration.near` only** (mid/far ignored) and is 0 when the ref is absent; deflection
    applies only when `has_deflection_damage`.
12. **aoeFactor** (pages.js:50): 24×24 integration over the scatter wedge; target counted **once**,
    evenly spread; band far-distance clamped to blast radius; `distance_scatter_offset` excluded
    except as `inside = 1 - clamp(offset,0,1)`.
13. **dotDps** (pages.js:145-157): moving -> 0; requires `frequency > 0`; armor picks
    `vehicle_penetrated/vehicle_deflected` vs `infantry_*` from the **dot weapon**; result
    `(p*hit + (1-p)*miss) * stacks / frequency`. Note `GetDamage` (hence cover multipliers) still
    applies via `centre`; for non-armored targets `penetration.near` is clamped 0..1 and used as-is.
14. **DoT stacks**: UI input clamped to 1..20 (pages.js:693); `dotgenerator` panel line computes
    damage-per-area with stacks forced to 1 (pages.js:367-370).
15. **Ballistic caps** (engine.js:131-149): penetration chart capped at 525, reload at 20 s;
    reload divides by `numberofshots(weapon, 40, false)` (fixed 40 m reference range); returns
    `undefined` when moving (pages only draws ballistic charts stationary).
16. **circleOnTrapezoid** (engine.js:40-89): the circle-segment overflow math is **commented out**
    in the reference ("math overly complex for little difference"), so overflow is always 0 and the
    result is `circleArea / scatterArea - previous`, clamped >= 0; full overlap returns
    `1 - previous`.
17. **Limithitpercent** (engine.js:120-128): bands the three hit fractions against
    `aoe.damage.near/mid/far` tiers; note fractions can exceed 1 (kept verbatim, no clamp).
18. **AOERadius** (engine.js:112-118): sample bands `[near+(mid-near)/2, mid+(far-mid)/2,
    area_info.radius]` — the "far" sample is the blast radius itself.
19. **Modifier rounding** (pages.js:194-207): every modifier result is `Math.round(op(x,v)*10000)/10000`
    (4 decimals); fields that are missing or not numbers are skipped. `weapon_scatter` does **not**
    touch `distance_scatter_offset` (pages.js:22). C# `Round(x) = floor(x+0.5)` matches JS
    `Math.round` for all real values.
20. **EntityTR** (engine.js:600 / pages.js:600): entity size used for accuracy is hardcoded `1` in
    the reference page data; `applyTarget` clamps size/armor to > 0 else 1. Our JSON ships the real
    `target_size`; the UI must pass it through, which is a deliberate improvement over the
    reference, with the clamp kept.

## Reference-only reads NOT exported (UI must not expect them)

- `suppression_multiplier` on target rows is **exported** but only used by the stat panel, never by DPS math.
- Panel-only fields dropped from exporter JSON: `burst.focus_fire`, `burst.incremental_target_table`,
  `damage.effects`, `area_effect.damage_all_in_hold`, squad `priority` (absent from the mod tree anyway).
- The friendly-damage print in the panel multiplies a fraction by `weapon.damage.min`; not DPS-relevant.
- `.curve_chart` rule in style.css:44 is dead code in the reference site.

## Data decisions (Phase 1/2) that change what curves can show

- **DoT damage extras are inline metadata only.** The reference resolves the dot weapon separately;
  in this mod 30 of 31 `dot_weapon` refs point out-of-mod (only
  `weapon/global/dot_weapons/2cm_flame_dot_defiance.xml` exists), so `dot_weapon_resolved=false` and
  penetrated/deflected extras are null → UI shows "unknown DoT damage" and draws **no curve** for
  those weapons. No fallback guesses.
- Locstrings ship numeric ids only (`ui_name` = "0" placeholder on every weapon file).
- Categories/factions come from folder paths; hardpoint identity is positional 1-based.
- `_defunc`/`_mp` variants are distinct keys kept and logged; UI filters them deliberately.
- `site_data.js` of the reference site was never opened; fixtures for parity are hand-built
  (scratch/fixtures.json) so golden values come from the reference code, not its data.
