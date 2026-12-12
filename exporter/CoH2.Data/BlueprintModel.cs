using System.Collections.Generic;

namespace CoH2.Data;

/// <summary>
/// Raw values read out of Relic blueprint XML under <c>instances/</c>. Nothing here is defaulted:
/// a field that is absent in the XML stays null and is reported in <see cref="MissingValue"/>.
/// Sentinel values that appear in the XML (<c>-1</c>, <c>0</c>, empty strings) are kept exactly as
/// written; they are game data, not missing data.
/// </summary>
public enum MissingReason
{
    /// The element with that <c>name</c> attribute does not exist in the file.
    Absent,
    /// The element exists but has no <c>value</c> attribute.
    EmptyValue,
    /// The element exists, has a <c>value</c>, but it is the empty string.
    EmptyString,
    /// An <c>instance_reference</c>/<c>template_reference</c> whose <c>value</c> is empty.
    EmptyReference,
    /// A numeric value that does not parse as a floating point number.
    Unparsable,
    /// A locstring id of <c>0</c>, i.e. no text is referenced.
    PlaceholderLocstring,
    /// Two inline overrides of the same extension in one blueprint; the first was used.
    AmbiguousExtension,
    /// A non-empty reference whose target file does not exist inside instances/.
    UnresolvedReference,
}

/// <summary>A file/path that produced no usable value, with the raw text that was there.</summary>
public sealed record MissingValue(string File, string XmlPath, MissingReason Reason, string? Raw);

/// <summary>Per-blueprint result plus everything that was missing in it.</summary>
public sealed record ReadResult<T>(T Record, IReadOnlyList<MissingValue> Missing);

/// <summary><c>&lt;group&gt;</c> with <c>&lt;float name="min"&gt;</c> and <c>&lt;float name="max"&gt;</c>.</summary>
public sealed record MinMax(double? Min, double? Max);

/// <summary><c>&lt;group&gt;</c> with <c>near</c> / <c>mid</c> / <c>far</c> floats.</summary>
public sealed record Triple(double? Near, double? Mid, double? Far);

/// <summary>One cover table row. Only the five keys engine.js indexes are extracted.</summary>
public sealed record CoverRow(string Key, double? AccuracyMultiplier, double? DamageMultiplier);

/// <summary>One <c>target_type_table</c> row: multipliers for a unit type.</summary>
public sealed record TargetTypeRow(string? UnitType, double? AccuracyMultiplier, double? DamageMultiplier, double? PenetrationMultiplier, double? SuppressionMultiplier);

/// <summary>A weapon entry inside a hardpoint's <c>weapon_table</c>.</summary>
public sealed record WeaponEntry(string? Ref, string? Key, string? Type);

/// <summary>
/// A hardpoint slot. The XML gives no name for a slot - the group is just <c>hardpoint</c>, so the
/// slot number is its position. Other blueprints address hardpoints by strings such as
/// "hardpoint_01" (see <c>requirements\required_active_weapon</c>); those strings cannot be matched
/// to a slot from this tree, so they are not modelled here.
/// </summary>
public sealed record Hardpoint(int Slot, double? ParentHardpoint, IReadOnlyList<WeaponEntry> Weapons);

/// <summary>One <c>squad_loadout_ext/unit_list</c> entry.</summary>
public sealed record LoadoutEntry(string? Ref, string? Key, double? Num);

/// <summary>
/// One entity-health <c>modifiers\health_maximum_modifier</c> or <c>modifiers\received_damage_modifier</c>
/// written inline under <c>modifier_apply_ext/modifiers</c>, <c>upgrade_bag/actions</c> or a
/// veterancy rank's <c>squad_actions</c>: kind ("health_maximum" or "received_damage"), the inline
/// <c>value</c> and the <c>usage_type</c> enum ("addition", "multiplication", ...). Other modifier
/// kinds (armor, reload, speed) are not health data and are not extracted.
/// </summary>
public sealed record HealthModifier(string Kind, double Value, string? UsageType);

/// <summary>
/// One rank inside <c>squad_veterancy_ext/race_list/race_data/info/veterancy_rank_info</c>:
/// position 1..5, the <c>experience_value</c> XP threshold, and the entity-health modifiers its
/// <c>squad_actions</c> apply (health_maximum / received_damage). Other rank effects stay
/// unmodelled; the website fills a hand-authored description string for them.
/// </summary>
public sealed record VeterancyRank(int Level, double? Xp, IReadOnlyList<HealthModifier> HealthModifiers);

/// <summary>
/// One <c>squad_requirement_ext/requirement_table</c> row: the outer requirement template, the nested
/// requirement templates inside it, and every <c>instance_reference</c> value inside it (upgrade, squad,
/// slot_item, resource paths are kept raw - none of them resolve inside instances/).
/// </summary>
public sealed record RequirementEntry(string? Kind, IReadOnlyList<string> NestedKinds, IReadOnlyList<string> Refs);

/// <summary>Inline overrides on <c>squad_shared_veterancy_ext</c>. Defaults live outside instances/.</summary>
public sealed record Veterancy(double? MultiplierPctSelf, double? MultiplierPctShare, double? Radius, string? SharedVeterancyType);

/// <summary>
/// One <c>squad_ui_ext/race_list/race_data</c> entry. Squads normally carry one; multi-race squads keep
/// every entry rather than dropping the extras. <c>ext_key</c> is empty in almost every squad because
/// the default lives outside instances/, so an empty value is kept as "" and is not reported.
/// </summary>
public sealed record SquadRaceData(string? ExtKey, string? ScreenNameId);

/// <summary>One <c>damage_distance_table/distance_XX</c> row. <c>-1</c> means unused and is kept as written.</summary>
public sealed record DamageDistanceRow(string Name, double? FinalDamageMultiplier, double? MinDistance);

/// <summary>weapon_bag/dot_spawn_actions: the burn area a DoT spawns (metadata only — its extra
/// penetrated/deflected damage has no numeric inline value in this tree, see DISCREPANCIES.md).</summary>
public sealed record DotSpawnActions(string? Trigger, string? DcaActionName, double? Duration, bool? IsTerrainOnly);

/// <summary><c>weapon_bag/tracking/normal</c>: the cone a weapon can physically track within.</summary>
public sealed record TrackingCone(double? MaxUp, double? MaxDown, double? MaxLeft, double? MaxRight, double? SpeedHorizontal, double? SpeedVertical);

/// <summary>Inline overrides on <c>weapon_bag/tracking</c>. Null when the group is absent.</summary>
public sealed record TrackingData(double? FireConeAngle, double? FireConeAngleVert, bool? PivotOnly, TrackingCone? Normal);

/// <summary>
/// Inline overrides on <c>weapon_bag/damage_over_time</c>. The engine reads only <c>damage_frequency</c>,
/// the <c>distance_00</c> multiplier, and the referenced dot weapon's own damage / penetration /
/// deflection; the penetrated and deflected extras live in <c>dot_spawn_actions</c> with no numeric
/// inline value anywhere in this tree, so they are not modelled here (see DISCREPANCIES.md).
/// </summary>
public sealed record DamageOverTimeData
{
    public required string? DotTypeRef { get; init; }        // damage_over_time/@value (dot_type\dot_effect)
    public required string? DotWeaponRef { get; init; }      // damage_over_time/dot_weapon
    public required string? DotWeaponKey { get; init; }
    public required bool DotWeaponResolved { get; init; }    // the dot weapon exists inside instances/
    public required double? Frequency { get; init; }         // damage_frequency (tick period, seconds)
    public required double? Centre { get; init; }            // damage_distance_table/distance_00/final_damage_multiplier
    public required MinMax Dots { get; init; }               // dots_min / dots_max
    public required MinMax Duration { get; init; }           // duration_min / duration_max
    public required MinMax Radius { get; init; }             // radius_min / radius_max
    public required double? RadiusScatter { get; init; }     // radius_scatter
    public required string? TargetInfoRef { get; init; }     // target_info/target_info (template ref)
    public required IReadOnlyList<DamageDistanceRow> DistanceRows { get; init; } // distance_00..04, in file order
    public required DotSpawnActions? SpawnActions { get; init; }  // weapon_bag/dot_spawn_actions
}

/// <summary>
/// One <c>instances/weapon/**.xml</c> blueprint. Field list follows what engine.js and pages.js
/// actually read, plus tracking (shown by the UI for AA arcs); anything they never reference
/// (behaviour, anim_table, setup, teardown, suppressed, offhand, ui_map_colour, fx_*, priority) is
/// deliberately not extracted — priority is AI targeting data with no DPS meaning (see DISCREPANCIES.md).
/// </summary>
public sealed record WeaponRecord
{
    public required string Key { get; init; }                    // file name without .xml, unique across the tree
    public required string File { get; init; }                   // path relative to instances/
    public required string Template { get; init; }               // root instance/@template
    public required long? PbgId { get; init; }                   // uniqueid/@value
    public required string? Label { get; init; }                 // weapon_bag/name (reused across weapons)
    public required string? LocstringId { get; init; }           // weapon_bag/ui_name locstring id ("0" = placeholder; numeric ids only)
    public required string? WeaponType { get; init; }            // weapon_bag/weapon_type (not read by the engine)
    public required string? ProjectileRef { get; init; }         // weapon_bag/projectile/projectile
    public required string? ProjectileKey { get; init; }
    public required bool HasProjectile { get; init; }            // ref present and non-empty
    public required MinMax Damage { get; init; }                 // weapon_bag/damage/min,max
    public required Triple Accuracy { get; init; }               // weapon_bag/accuracy/near,mid,far
    public required double? RangeMin { get; init; }              // weapon_bag/range/min,max
    public required double? RangeMax { get; init; }
    public required Triple Distance { get; init; }               // weapon_bag/range/distance/near,mid,far (-1 kept)
    public required bool? CanBurst { get; init; }                // weapon_bag/burst/can_burst
    public required MinMax BurstDuration { get; init; }          // weapon_bag/burst/duration
    public required Triple BurstDurationMultiplier { get; init; } // weapon_bag/burst/duration_multiplier
    public required MinMax BurstRateOfFire { get; init; }        // weapon_bag/burst/rate_of_fire
    public required Triple BurstRateOfFireMultiplier { get; init; } // weapon_bag/burst/rate_of_fire_multiplier
    public required MinMax ReloadDuration { get; init; }         // weapon_bag/reload/duration
    public required Triple ReloadDurationMultiplier { get; init; } // weapon_bag/reload/duration_multiplier
    public required MinMax ReloadFrequency { get; init; }        // weapon_bag/reload/frequency
    public required MinMax CooldownDuration { get; init; }       // weapon_bag/cooldown/duration
    public required Triple CooldownDurationMultiplier { get; init; } // weapon_bag/cooldown/duration_multiplier
    public required MinMax FireAimTime { get; init; }            // weapon_bag/aim/fire_aim_time
    public required MinMax ReadyAimTime { get; init; }           // weapon_bag/aim/ready_aim_time
    public required Triple AimTimeMultiplier { get; init; }      // weapon_bag/aim/aim_time_multiplier
    public required double? WindUp { get; init; }                // weapon_bag/fire/wind_up (whole ticks)
    public required double? WindDown { get; init; }              // weapon_bag/fire/wind_down (whole ticks)
    public required double? MovingAccuracyMultiplier { get; init; }  // weapon_bag/moving/accuracy_multiplier
    public required double? MovingBurstMultiplier { get; init; }     // weapon_bag/moving/burst_multiplier
    public required double? MovingCooldownMultiplier { get; init; }  // weapon_bag/moving/cooldown_multiplier
    public required bool? HasFriendlyFire { get; init; }         // weapon_bag/area_effect/has_friendly_fire
    public required Triple AreaDamage { get; init; }             // weapon_bag/area_effect/damage (fractions of damage.min)
    public required Triple AreaDamageFriendly { get; init; }     // weapon_bag/area_effect/damage_friendly
    public required double? AreaRadius { get; init; }            // weapon_bag/area_effect/area_info/radius
    public required Triple AreaDistance { get; init; }           // weapon_bag/area_effect/distance
    public required double? ScatterAngle { get; init; }          // weapon_bag/scatter/angle_scatter
    public required double? ScatterDistanceOffset { get; init; } // weapon_bag/scatter/distance_scatter_offset
    public required double? ScatterDistanceRatio { get; init; }  // weapon_bag/scatter/distance_scatter_ratio
    public required double? ScatterDistanceMax { get; init; }    // weapon_bag/scatter/distance_scatter_max
    public required double? FowAngleMultiplier { get; init; }    // weapon_bag/scatter/fow_angle_multiplier
    public required double? FowDistanceMultiplier { get; init; } // weapon_bag/scatter/fow_distance_multiplier
    public required Triple Penetration { get; init; }            // weapon_bag/penetration/near,mid,far
    public required bool? HasDeflectionDamage { get; init; }     // weapon_bag/deflection/has_deflection_damage
    public required double? DeflectionDamageMultiplier { get; init; } // weapon_bag/deflection/deflection_damage_multiplier
    public required IReadOnlyList<CoverRow> Cover { get; init; } // weapon_bag/cover_table, engine key order
    public required IReadOnlyList<TargetTypeRow> TargetTypes { get; init; } // weapon_bag/target_type_table
    public required string? DamageOverTimeRef { get; init; }     // weapon_bag/damage_over_time/damage_over_time (template ref)
    public required DamageOverTimeData? DamageOverTime { get; init; } // inline overrides; null when the ref is dot_type\none
    public required bool? DisableMovingFiring { get; init; }     // weapon_bag/moving/disable_moving_firing
    public required Triple AoEPenetration { get; init; }         // weapon_bag/area_effect/aoe_penetration inline near,mid,far
    public required string? AoEPenetrationRef { get; init; }     // weapon_bag/area_effect/aoe_penetration/@value (a table root, outside instances/)
    public required string? WeaponBuildingDamageRef { get; init; } // weapon_bag/area_effect/weapon_building_damage
    public required string? WeaponBuildingDamageKey { get; init; }
    public required TrackingData? Tracking { get; init; }          // weapon_bag/tracking (AA fire cones)
    public required bool? AutoTargetSearch { get; init; }          // weapon_bag/behaviour/enable_auto_target_search (auto-firing weapon)
}

/// <summary>Build cost from <c>cost_ext/time_cost</c>: seconds plus the resource group.</summary>
public sealed record EntityCost(double? TimeSeconds, double? Manpower, double? Munition, double? Fuel);

/// <summary>
/// One <c>instances/ebps/**.xml</c> blueprint. The engine's positional entity stat slots
/// (engine.js:607-623) map to: [1] SightOuter, [2] SpeedMax, [3] Acceleration, [4] RotationRateStand,
/// [5] Armor, [6] RearArmor, [7] Hitpoints. Slot [0] and [8] have no reader in engine.js/pages.js.
/// </summary>
public sealed record EntityRecord
{
    public required string Key { get; init; }
    public required string File { get; init; }
    public required string Template { get; init; }
    public required long? PbgId { get; init; }
    public required string? ScreenNameId { get; init; }      // ui_ext/screen_name locstring id, no text in this tree
    public required string? HelpTextId { get; init; }        // ui_ext/help_text locstring id
    public required double? Hitpoints { get; init; }         // health_ext/hitpoints
    public required double? Armor { get; init; }             // health_ext/armor
    public required double? RearArmor { get; init; }         // health_ext/rear_armor
    public required double? DamageReceivedMultiplier { get; init; } // modifier_apply_ext/modifiers: product of multiplication received_damage_modifier values; effective HP = hitpoints ÷ it
    public required IReadOnlyList<HealthModifier> HealthModifiers { get; init; } // modifier_apply_ext/modifiers health_maximum + received_damage values, file order
    public required double? CamoDetectionRadius { get; init; } // sight_ext/detect_camouflage/tp_global
    public required double? TargetSize { get; init; }        // health_ext/target_size
    public required double? PreciseSize { get; init; }       // entity_blueprint_ext/precise_size (-1 kept)
    public required double? SpeedMax { get; init; }          // moving_ext/speed_max
    public required double? Acceleration { get; init; }      // moving_ext/acceleration
    public required double? RotationRateStand { get; init; } // moving_ext/rotation_rate_stand
    public required double? SightOuterRadius { get; init; }  // sight_ext/sight_package/outer_radius
    public required double? SightInnerRadius { get; init; }  // sight_ext/sight_package/inner_radius
    public required IReadOnlyList<string> UnitTypes { get; init; } // type_ext/unit_type_list (empty entries skipped)
    public required string? WeaponTargeting { get; init; }   // type_ext/weapon_targeting, inline only
    public required double? PersonnelPop { get; init; }      // population_ext/personnel_pop
    public required double? VehiclePop { get; init; }        // population_ext/vehicle_pop
    public required double? MedicPop { get; init; }          // population_ext/medic_pop
    public required EntityCost? Cost { get; init; }          // cost_ext/time_cost (null when the extension is absent)
    public required IReadOnlyList<Hardpoint> Hardpoints { get; init; } // combat_ext/hardpoints
    public required IReadOnlyList<SpawnItem> Spawns { get; init; }     // spawner_ext/spawn_items, file order (empty without the extension)
    public required IReadOnlyList<string> Extensions { get; init; }    // extension names, in file order
    public required IReadOnlyList<string> UpgradeRefs { get; init; }   // upgrade_ext/standard_upgrades keys, file order
    public required IReadOnlyList<string> UpgradeWeaponRefs { get; init; } // weapon keys granted by those upgrades (add_weapon / change_weapon / slot_item_add), deduplicated
    public required bool HasCombatExtension { get; init; }
    public required bool TeamWeaponUserExtension { get; init; }  // team_weapon_user_ext present, no inline fields
    public required bool TeamWeaponExtension { get; init; }      // team_weapon_ext present, no inline fields
}

/// <summary>One <c>squad_engineer_ext/construction_groups/construction_group</c>: the menu and its items.</summary>
public sealed record ConstructionGroup(string? Menu, IReadOnlyList<ConstructionItem> Items);

/// <summary>One <c>construction_item</c>: an ebps reference plus its UI position.</summary>
public sealed record ConstructionItem(string? EbpRef, string? EbpKey, double? UiPosition);

/// <summary>
/// One <c>spawner_ext/spawn_items/spawn_item</c>: menu position plus the squad it spawns.
/// Every spawn item in the tree fills the <c>squad</c> slot; the <c>entity</c> slot is empty
/// padding (vehicle crews come from squad_capture_ext instead).
/// </summary>
public sealed record SpawnItem(double? UiPosition, string? EntityRef, string? EntityKey, string? SquadRef, string? SquadKey);

/// <summary>
/// One <c>instances/slot_item/**.xml</c> blueprint: UI info plus the weapon the item grants.
/// The weapon key is exported whether or not the ref resolves; the exporter reports the join.
/// </summary>
public sealed record SlotItemRecord
{
    public required string Key { get; init; }
    public required string File { get; init; }
    public required string? ScreenNameId { get; init; }  // slot_item_bag/ui_info/screen_name locstring id
    public required string? HelpTextId { get; init; }    // slot_item_bag/ui_info/help_text locstring id
    public required string? Icon { get; init; }          // slot_item_bag/ui_info/icon_name
    public required string? WeaponRef { get; init; }     // slot_item_bag/weapon/weapon instance_reference
    public required string? WeaponKey { get; init; }
}

/// <summary>
/// One <c>instances/upgrade/**.xml</c> blueprint: cost, UI name and the action the upgrade performs.
/// <c>ActionType</c> is the first action's extension name ("slot_item_add" for weapon-granting
/// upgrades); <c>SlotItemRefs</c>/<c>SlotItemKeys</c> carry every <c>action\slot_item_add</c>
/// action in file order — an upgrade like the partisans' smg_package grants three weapons at once.
/// </summary>
public sealed record UpgradeRecord
{
    public required string Key { get; init; }
    public required string File { get; init; }
    public required string? ScreenNameId { get; init; }  // upgrade_bag/ui_info/screen_name locstring id
    public required EntityCost? Cost { get; init; }      // upgrade_bag/time_cost (null when absent)
    public required string? ActionType { get; init; }    // first action template_reference, e.g. "slot_item_add"
    public required IReadOnlyList<string> SlotItemRefs { get; init; } // every slot_item_add slot_item instance_reference, file order
    public required IReadOnlyList<string> SlotItemKeys { get; init; } // basenames of those refs, file order, deduplicated
    public required IReadOnlyList<HealthModifier> HealthModifiers { get; init; } // health_maximum + received_damage modifiers in upgrade_bag/actions (incl. nested requirement_action tables), file order
}

/// <summary>An entity the squad adds to itself with <c>action\add_to_squad_loadout_action</c>:
/// entity key plus the total count added (several actions adding the same unit sum their counts).</summary>
public sealed record DynamicLoadout(string EntityKey, int Count);

/// <summary>One <c>instances/sbps/**.xml</c> blueprint.</summary>
public sealed record SquadRecord
{
    public required string Key { get; init; }
    public required string File { get; init; }
    public required string Template { get; init; }
    public required long? PbgId { get; init; }
    public required string? ScreenNameId { get; init; }      // squad_ui_ext/race_list/race_data/info/screen_name
    public required string? Faction { get; init; }           // first path segment under sbps/, e.g. "aef"
    public required IReadOnlyList<LoadoutEntry> Loadout { get; init; } // squad_loadout_ext/unit_list
    public required double? PersonnelPop { get; init; }      // squad_population_ext/personnel_pop (41 squads only)
    public required double? CaptureRateMultiplier { get; init; } // squad_capture_strategic_point_ext/capture_rate_multiplier
    public required double? RevertRateMultiplier { get; init; }  // squad_capture_strategic_point_ext/revert_rate_multiplier
    public required double? NumSlots { get; init; }          // squad_item_slot_ext/num_slots
    public required string? DefaultStance { get; init; }     // squad_combat_stance_ext/default_stance_name
    public required IReadOnlyList<SquadRaceData> RaceData { get; init; } // squad_ui_ext/race_list/race_data, all entries
    public required IReadOnlyList<string> SquadTypes { get; init; } // squad_type_ext/squad_type_list
    public required Veterancy? Veterancy { get; init; }      // squad_shared_veterancy_ext inline overrides
    public required IReadOnlyList<VeterancyRank> VeterancyRanks { get; init; } // squad_veterancy_ext ranks, level = position 1..5
    public required IReadOnlyList<RequirementEntry> Requirements { get; init; } // squad_requirement_ext/requirement_table
    public required IReadOnlyList<string> UpgradeRefs { get; init; } // requirement refs under upgrade\
    public required IReadOnlyList<string> Upgrades { get; init; }    // squad_upgrade_ext/upgrades keys, file order
    public required IReadOnlyList<string> ActionSlotItemRefs { get; init; } // slot_item_add keys applied to the squad by its own action lists, file order, deduplicated
    public required IReadOnlyList<string> VeterancySlotItemRefs { get; init; } // subset granted by squad_veterancy_ext rank actions (vet-level weapons, e.g. the Sturm Offizier MG42)
    public required IReadOnlyList<DynamicLoadout> ActionLoadoutRefs { get; init; } // add_to_squad_loadout_action entities from squad_action_apply_ext + squad_veterancy_ext rank actions, file order, same entity summed
    public required IReadOnlyList<ConstructionGroup> ConstructionGroups { get; init; } // squad_engineer_ext/construction_groups
    public required bool TeamWeaponExtension { get; init; }  // squad_team_weapon_ext present, no inline fields
    public required IReadOnlyList<string> Extensions { get; init; }  // extension names, in file order
}
