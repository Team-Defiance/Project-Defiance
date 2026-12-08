using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CoH2.Data;

/// Dependency-free parser tests. Expected values below were read out of the raw XML by hand
/// (Phase 1); the full-tree sweep asserts CoH2.Data reads every instance without throwing.
/// Exit code 0 = all assertions passed.
static class Program
{
    static int _failures;

    static void Check(bool cond, string label, object? actual = null)
    {
        if (cond) Console.WriteLine("ok   " + label);
        else { _failures++; Console.WriteLine("FAIL " + label + " — got " + (actual ?? "null")); }
    }

    static void Eq<T>(T expected, T actual, string label) =>
        CheckEq(expected, actual, label);

    static void CheckEq<T>(T expected, T actual, string label)
    {
        Check(expected is null ? actual is null : expected.Equals(actual), label, actual);
    }

    static int Main(string[] argv)
    {
        // CI passes the repo workspace root (deploy.yml), so prepend "instances" like the exporter
        // does; an argument that already points at the instances dir is accepted as-is.
        var given = argv.Length > 0 ? argv[0] : @"C:\Mod\Project-Defiance";
        given = given.TrimEnd('/', '\\');
        var instances = given.EndsWith("instances", StringComparison.Ordinal)
            ? given
            : Path.Combine(given, "instances");
        var reader = new BlueprintReader(instances);

        // ---------- weapon: 076mm_m1_m4a2_defiance ----------
        var w = reader.ReadWeapon(Path.Combine(instances, @"weapon\soviet\ballistic_weapon\tank_gun\076mm_m1_m4a2_defiance.xml")).Record;
        Eq("076mm_m1_m4a2_defiance", w.Key, "weapon key = basename minus .xml");
        Eq("weapon/soviet/ballistic_weapon/tank_gun/076mm_m1_m4a2_defiance.xml", w.File, "weapon rel path uses forward slashes");
        Eq("weapon", w.Template, "identity from root template attribute");
        Eq(1073742413L, w.PbgId, "pbgid = last child uniqueid");
        Eq("M4A2 Sherman 76mm Main Gun", w.Label, "weapon_bag/name");
        Eq("ballistic", w.WeaponType, "weapon_bag/weapon_type enum");
        Eq(100.0, w.Damage.Min, "damage min");
        Eq(100.0, w.Damage.Max, "damage max");
        Eq(0.07, w.Accuracy.Near, "accuracy near");
        Eq(0.05, w.Accuracy.Mid, "accuracy mid");
        Eq(0.03, w.Accuracy.Far, "accuracy far");
        Eq(0.0, w.RangeMin, "range min");
        Eq(50.0, w.RangeMax, "range max");
        Eq(250.0, w.Penetration.Near, "penetration near");
        Eq(205.0, w.Penetration.Mid, "penetration mid");
        Eq(170.0, w.Penetration.Far, "penetration far");
        Eq(false, w.CanBurst, "burst.can_burst");
        Eq(0.0, w.BurstDuration.Min, "burst.duration min");
        Eq(0.0, w.BurstRateOfFire.Min, "burst.rate_of_fire min");
        Eq(1.0, w.BurstDurationMultiplier.Mid, "burst.duration_multiplier mid");
        Eq(1.0, w.BurstRateOfFireMultiplier.Mid, "burst.rate_of_fire_multiplier mid");
        Eq(5.4, w.ReloadDuration.Min, "reload.duration min");
        Eq(5.8, w.ReloadDuration.Max, "reload.duration max");
        Eq(0.0, w.ReloadFrequency.Min, "reload.frequency min kept as game data");
        Eq(0.0, w.CooldownDuration.Min, "cooldown.duration min");
        Eq(0.0, w.WindUp, "fire.wind_up");
        Eq(0.0, w.WindDown, "fire.wind_down");
        Eq(0.7, w.MovingAccuracyMultiplier, "moving.accuracy_multiplier");
        Eq(1.0, w.MovingCooldownMultiplier, "moving.cooldown_multiplier");
        Eq(1.0, w.MovingBurstMultiplier, "moving.burst_multiplier");
        Eq(false, w.DisableMovingFiring, "moving.disable_moving_firing present and False");
        Eq(true, w.HasDeflectionDamage, "deflection.has_deflection_damage");
        Eq(0.1, w.DeflectionDamageMultiplier, "deflection.deflection_damage_multiplier");
        Eq(5, w.Cover.Count, "cover rows = the five engine.js cover_table_keys");
        Check(w.Cover.Select(c => c.Key).SequenceEqual(BlueprintReader.CoverKeys), "cover rows keep cover_table_keys order", string.Join(",", w.Cover.Select(c => c.Key)));
        Eq(1, w.TargetTypes.Count, "target_type_table row count");
        Eq("vehicle", w.TargetTypes[0].UnitType, "target row unit_type");
        Eq(1.4, w.TargetTypes[0].DamageMultiplier, "target row damage_multiplier");
        Eq(1.0, w.TargetTypes[0].AccuracyMultiplier, "target row accuracy_multiplier");
        Eq(1.0, w.TargetTypes[0].PenetrationMultiplier, "target row penetration_multiplier");
        Eq(1.0, w.TargetTypes[0].SuppressionMultiplier, "target row suppression_multiplier (panel-only, still exported)");
        Eq("weapon_building_damage\\aoe_profile_ap_defiance", w.WeaponBuildingDamageRef, "area_effect.weapon_building_damage ref");
        Eq("aoe_profile_ap_defiance", w.WeaponBuildingDamageKey, "weapon_building_damage key");
        Eq(@"tables\range_table", w.AoEPenetrationRef, "area_effect.aoe_penetration ref");
        Eq(10.0, w.AoEPenetration?.Near, "aoe_penetration near override");
        Eq(5.0, w.AoEPenetration?.Mid, "aoe_penetration mid override");
        Eq(1.5, w.AoEPenetration?.Far, "aoe_penetration far override");

        // ---------- weapon with inline DoT that resolves in-tree ----------
        var dot = reader.ReadWeapon(Path.Combine(instances, @"weapon\axis\ballistic_weapon\tank_gun\020mm_kwk38_luchs_flame.xml")).Record;
        Eq(@"dot_type\dot_effect", dot.DamageOverTimeRef, "damage_over_time ref");
        Check(dot.DamageOverTime is not null, "inline dot_effect parsed");
        Eq(@"weapon\global\dot_weapons\2cm_flame_dot_defiance", dot.DamageOverTime!.DotWeaponRef, "dot_weapon ref");
        Eq(true, dot.DamageOverTime.DotWeaponResolved, "dot_weapon resolves in-tree (the only one of 31)");
        Eq(1.0, dot.DamageOverTime.Frequency, "damage_frequency");
        Eq(1.0, dot.DamageOverTime.Centre, "distance_00.final_damage_multiplier");
        Eq(1.0, dot.DamageOverTime.Dots!.Min, "dots_min");
        Eq(7.5, dot.DamageOverTime.Duration!.Min, "duration_min");
        Eq(7.5, dot.DamageOverTime.Duration!.Max, "duration_max");
        Eq(4.0, dot.DamageOverTime.Radius!.Min, "radius_min");
        Eq(0.5, dot.DamageOverTime.RadiusScatter, "radius_scatter");
        Eq(@"type_ability_target_type\all", dot.DamageOverTime.TargetInfoRef, "target_info ref");
        Eq(5, dot.DamageOverTime.DistanceRows.Count, "damage_distance_table rows");
        Eq(true, dot.HasProjectile, "has_projectile true (projectile has a ref)");
        Eq(0.05, dot.DeflectionDamageMultiplier, "deflection multiplier on flame gun");

        // ---------- weapon with dot_weapon pointing out of the mod ----------
        var molo = reader.ReadWeapon(Path.Combine(instances, @"weapon\soviet\flame_throwers\grenade\molotov_cocktail_defiance.xml")).Record;
        Check(molo.DamageOverTime is not null, "molotov inline dot_effect parsed");
        Eq(false, molo.DamageOverTime!.DotWeaponResolved, "out-of-mod dot_weapon unresolved");
        Eq(@"weapon\soviet\flame_throwers\grenade\molotov_cocktail_dotdamage_mp", molo.DamageOverTime.DotWeaponRef, "dot_weapon ref kept raw");
        var molotovMissing = reader.ReadWeapon(Path.Combine(instances, @"weapon\soviet\flame_throwers\grenade\molotov_cocktail_defiance.xml")).Missing;
        Check(molotovMissing.Any(m => m.Reason == MissingReason.UnresolvedReference), "unresolved dot_weapon reported");

        // ---------- known anomaly: empty weapon_bag/name ----------
        var m44 = reader.ReadWeapon(Path.Combine(instances, @"weapon\axis\flame_throwers\grenade\m44_brandgranate.xml"));
        Eq("", m44.Record.Label, "empty name kept as game data, not defaulted");
        Check(m44.Missing.Any(m => m.XmlPath == "weapon_bag/name" && m.Reason == MissingReason.EmptyString), "weapon_bag/name empty reported");

        // ---------- ebps: t_70m_defiance ----------
        var e = reader.ReadEntity(Path.Combine(instances, @"ebps\races\soviet\vehicles\t_70\t_70m_defiance.xml")).Record;
        Eq("t_70m_defiance", e.Key, "ebps key");
        Eq("ebps/races/soviet/vehicles/t_70/t_70m_defiance.xml", e.File, "ebps rel path");
        Eq("ebps", e.Template, "ebps identity");
        Eq(1073742099L, e.PbgId, "ebps pbgid");
        Eq("11038225", e.ScreenNameId, "ui_ext screen_name locstring id");
        Eq(-1.0, e.PreciseSize, "precise_size sentinel -1 kept");
        Eq(360.0, e.Hitpoints, "health_ext hitpoints");
        Eq(90.0, e.Armor, "type_ext armor");
        Eq(50.0, e.RearArmor, "type_ext rear_armor");
        Eq(16.0, e.TargetSize, "type_ext target_size");
        Eq(6.9, e.SpeedMax, "moving_ext speed_max");
        Eq(2.5, e.Acceleration, "moving_ext acceleration");
        Eq(870.0, e.RotationRateStand, "moving_ext rotation_rate_stand");
        Eq(30.0, e.SightOuterRadius, "sight_ext/sight_package outer_radius");
        Eq(7.0, e.PersonnelPop, "population_ext personnel_pop");
        Eq(0.0, e.VehiclePop, "population_ext vehicle_pop");
        Eq("automatic", e.WeaponTargeting, "type_ext weapon_targeting");
        Eq("vehicle,vehicle_self_propelled,light_vehicle,armour,tank_awareness,t_70,soviet_vehicles,salvageable_object",
            string.Join(",", e.UnitTypes), "unit_type_list keeps file order and skips empty enums");
        Check(e.Extensions.Contains("combat_ext") && e.Extensions.Contains("health_ext") && e.Extensions.Contains("moving_ext")
            && e.Extensions.Contains("type_ext") && e.Extensions.Contains("ui_ext") && e.Extensions.Contains("entity_blueprint_ext")
            && e.Extensions.Contains("sim_entity_ext") && e.Extensions.Contains("population_ext"),
            "extension identity = value tail after first backslash");
        Eq(2, e.Hardpoints.Count, "combat_ext hardpoint slot count");
        Eq(1, e.Hardpoints[0].Slot, "hardpoint slots are positional (1-based)");
        Eq(-1.0, e.Hardpoints[0].ParentHardpoint, "slot 1 parent_hardpoint -1 sentinel");
        Eq("045mm_1938_t70_defiance", e.Hardpoints[0].Weapons[0].Key, "slot 1 weapon key");
        Eq("default", e.Hardpoints[0].Weapons[0].Type, "slot 1 weapon type enum");
        Eq(2, e.Hardpoints[1].Slot, "slot 2");
        Eq(1.0, e.Hardpoints[1].ParentHardpoint, "slot 2 parent_hardpoint 1");
        Eq("dt_t70_coax_defiance", e.Hardpoints[1].Weapons[0].Key, "slot 2 weapon key");
        Eq(0.9, reader.ReadEntity(Path.Combine(instances, @"ebps\races\soviet\vehicles\stalin_tank\is2.xml")).Record.DamageReceivedMultiplier,
            "modifier_apply_ext received_damage_modifier multiplication value (IS-2 EHP = 990 ÷ 0.9)");
        Eq<double?>(null, e.DamageReceivedMultiplier, "entity without modifier_apply_ext exports null");
        var is2 = reader.ReadEntity(Path.Combine(instances, @"ebps\races\soviet\vehicles\stalin_tank\is2.xml")).Record;
        Check(is2.HealthModifiers.Any(m => m.Kind == "received_damage" && m.Value == 0.9 && m.UsageType == "multiplication"),
            "modifier_apply_ext received_damage_modifier extracted as a health modifier (IS-2)",
            $"IS-2 health modifiers: [{string.Join(", ", is2.HealthModifiers)}], expected received_damage 0.9 multiplication");
        var flak = reader.ReadEntity(Path.Combine(instances, @"ebps\races\west_german\vehicles\halftracks\sdkfz_251_flak_defiance.xml")).Record;
        Eq(0, flak.HealthModifiers.Count, "modifiers gated in upgrade_requirement_ext are research-conditional, not defaults: not extracted");
        Eq(0, e.HealthModifiers.Count, "entity without modifier_apply_ext exports no health modifiers");
        Eq(0, e.Spawns.Count, "entity without spawner_ext exports no spawns");
        var platoon = reader.ReadEntity(Path.Combine(instances, @"ebps\races\aef\buildings\base_building\usf_tier1_platoon_defiance.xml")).Record;
        Eq(4, platoon.Spawns.Count, "spawner_ext spawn_items count");
        Eq("usf_81mm_mortar_squad_defiance", platoon.Spawns[0].SquadKey, "first spawn item squad key, file order");
        Eq<double?>(11.0, platoon.Spawns[0].UiPosition, "spawn item ui_position");
        Eq<string?>(null, platoon.Spawns[0].EntityKey, "building spawn entity slot is empty padding, exports null");
        var m5 = reader.ReadEntity(Path.Combine(instances, @"ebps\races\soviet\vehicles\halftracks\m5_soviet_halftrack_defiance.xml")).Record;
        Eq(0, m5.Spawns.Count, "spawner_ext with an empty spawn_items list exports no spawns (m5 crew comes from squad_capture_ext)");
        Check(platoon.Spawns.All(x => x.SquadKey is not null && x.EntityKey is null),
            "spawn items fill the squad slot; the entity slot is empty padding throughout ebps");

        // ---------- sbps: m21_mortar_halftrack_squad_defiance ----------
        var s = reader.ReadSquad(Path.Combine(instances, @"sbps\races\aef\doctrine\m21_mortar_halftrack_squad_defiance.xml")).Record;
        Eq("m21_mortar_halftrack_squad_defiance", s.Key, "sbps key");
        Eq("sbps", s.Template, "sbps identity");
        Eq("aef", s.Faction, "faction derived from sbps/races/<faction>/ path");
        Eq(6.0, s.NumSlots, "squad_item_slot_ext num_slots");
        Eq("stance_attack", s.DefaultStance, "squad_combat_stance_ext default_stance_name");
        Check(s.ScreenNameId is not null && Regex.IsMatch(s.ScreenNameId!, @"^\d+$"), "screen_name ships numeric locstring id", s.ScreenNameId);
        Check(s.RaceData.Count >= 1, "race_data entries captured (multi-race squads keep all)");
        Eq("m5_halftrack,light_vehicle,vehicle,aef_unit", string.Join(",", s.SquadTypes), "squad_type_list, empty entries skipped");
        Check(s.Extensions.Contains("squad_ui_ext") && s.Extensions.Contains("squad_loadout_ext") && s.Extensions.Contains("squad_type_ext"),
            "squadexts value tails parsed");
        var s2 = reader.ReadSquad(Path.Combine(instances, @"sbps\races\aef\doctrine\m36_jackson_90mm_squad_defiance.xml")).Record;
        Eq(3.0, s2.NumSlots, "second squad num_slots");

        // ---------- full-tree sweep: never throws, counts, unique keys ----------
        var expected = new Dictionary<string, int> { ["weapon"] = 559, ["ebps"] = 692, ["sbps"] = 196, ["upgrade"] = 296, ["slot_item"] = 162 };
        var keys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var root in new[] { "weapon", "ebps", "sbps", "upgrade", "slot_item" }) keys[root] = new HashSet<string>(StringComparer.Ordinal);
        var duplicates = new List<string>();
        foreach (var path in BlueprintReader.EnumerateFiles(instances, "weapon"))
        {
            try { var r = reader.ReadWeapon(path); if (!keys["weapon"].Add(r.Record.Key)) duplicates.Add("weapon/" + r.Record.Key); }
            catch (Exception ex) { _failures++; Console.WriteLine("FAIL weapon parse threw: " + path + " — " + ex.Message); }
        }
        foreach (var path in BlueprintReader.EnumerateFiles(instances, "ebps"))
        {
            try { var r = reader.ReadEntity(path); if (!keys["ebps"].Add(r.Record.Key)) duplicates.Add("ebps/" + r.Record.Key); }
            catch (Exception ex) { _failures++; Console.WriteLine("FAIL ebps parse threw: " + path + " — " + ex.Message); }
        }
        foreach (var path in BlueprintReader.EnumerateFiles(instances, "sbps"))
        {
            try { var r = reader.ReadSquad(path); if (!keys["sbps"].Add(r.Record.Key)) duplicates.Add("sbps/" + r.Record.Key); }
            catch (Exception ex) { _failures++; Console.WriteLine("FAIL sbps parse threw: " + path + " — " + ex.Message); }
        }
        foreach (var path in BlueprintReader.EnumerateFiles(instances, "upgrade"))
        {
            try { var r = reader.ReadUpgrade(path); if (!keys["upgrade"].Add(r.Record.Key)) duplicates.Add("upgrade/" + r.Record.Key); }
            catch (Exception ex) { _failures++; Console.WriteLine("FAIL upgrade parse threw: " + path + " — " + ex.Message); }
        }
        foreach (var path in BlueprintReader.EnumerateFiles(instances, "slot_item"))
        {
            try { var r = reader.ReadSlotItem(path); if (!keys["slot_item"].Add(r.Record.Key)) duplicates.Add("slot_item/" + r.Record.Key); }
            catch (Exception ex) { _failures++; Console.WriteLine("FAIL slot_item parse threw: " + path + " — " + ex.Message); }
        }
        foreach (var kv in expected) Eq(kv.Value, keys[kv.Key].Count, kv.Key + " file count");
        Eq(0, duplicates.Count, "keys unique per root");
        Check(reader.Missing.Count > 0, "anomalies reported during sweep");
        Check(reader.Missing.Any(m => m.Reason == MissingReason.UnresolvedReference), "unresolved refs reported");

        // ---------- rifleman squad: veterancy ranks + hardpoint weapon join ----------
        var rifle = reader.ReadSquad(Path.Combine(instances, @"sbps\races\aef\tier_0\rifleman_squad_defiance.xml")).Record;
        Check(rifle.Loadout.Any(x => x.Ref != null && x.Key == "rifleman_defiance"), "squad_loadout_refs",
            $"rifleman squad loadout: got [{string.Join(", ", rifle.Loadout.Select(x => x.Key ?? "-"))}], expected rifleman_defiance");
        Check(rifle.VeterancyRanks.Count == 5, "squad_veterancy_ranks",
            $"rifleman squad veterancy ranks: got {rifle.VeterancyRanks.Count}, expected 5");
        Check(rifle.VeterancyRanks.Count == 5 && rifle.VeterancyRanks[0].Xp == 560 && rifle.VeterancyRanks[1].Xp == 1120,
            "squad_veterancy_xp",
            $"rifleman squad rank xp: got [{string.Join(", ", rifle.VeterancyRanks.Select(r => r.Xp?.ToString(CultureInfo.InvariantCulture) ?? "-"))}], expected 560, 1120, ...");
        var rifleman = reader.ReadEntity(Path.Combine(instances, @"ebps\races\aef\soldiers\rifleman_soldier\rifleman_defiance.xml")).Record;
        Check(rifleman.Hardpoints.Any(h => h.Weapons.Any(w => w.Key == "m1_garand_riflemen_defiance")), "entity_hardpoint_weapons",
            $"rifleman soldier hardpoint weapons: got [{string.Join(", ", rifleman.Hardpoints.SelectMany(h => h.Weapons.Select(w => w.Key ?? "-")))}], expected m1_garand_riflemen_defiance");

        // ---------- upgrades: squad -> upgrade -> slot item -> weapon chain ----------
        Check(rifle.Upgrades.Contains("rifleman_m1918_1st_upgrade_defiance"), "squad_upgrade_ext/upgrades keys parsed",
            $"rifleman squad upgrades: [{string.Join(", ", rifle.Upgrades)}]");
        Eq(0, s.Upgrades.Count, "squad_upgrade_ext with an empty upgrades list exports no upgrades");
        var up = reader.ReadUpgrade(Path.Combine(instances, @"upgrade\aef\items\rifleman_m1918_1st_upgrade_defiance.xml")).Record;
        Eq("rifleman_m1918_1st_upgrade_defiance", up.Key, "upgrade key");
        Eq("upgrade/aef/items/rifleman_m1918_1st_upgrade_defiance.xml", up.File, "upgrade rel path");
        Eq("slot_item_add", up.ActionType, "upgrade action type = slot_item_add tail");
        Eq(20.0, up.Cost!.TimeSeconds, "upgrade_bag/time_cost/time_seconds");
        Eq(45.0, up.Cost.Munition, "upgrade_bag/time_cost/cost/munition");
        Eq(@"slot_item\aef\small_arms\m1918_generic_item_defiance", up.SlotItemRefs[0], "slot_item ref kept raw");
        Eq("m1918_generic_item_defiance", up.SlotItemKeys[0], "upgrade slot_item key");
        Eq(1, up.SlotItemKeys.Count, "single slot_item_add upgrade exports one slot item key");
        // An upgrade that grants several weapons at once keeps every slot_item_add action.
        var smg = reader.ReadUpgrade(Path.Combine(instances, @"upgrade\soviet\items\partisans_smg_package.xml")).Record;
        Check(smg.SlotItemKeys.Contains("ppsh41_partisan_item")
            && smg.SlotItemKeys.Contains("mp40_partisan_item")
            && smg.SlotItemKeys.Contains("sten_partisan_item"),
            "multi slot_item_add upgrade exports all three slot items",
            $"partisans smg_package slot items: [{string.Join(", ", smg.SlotItemKeys)}], expected ppsh41 + mp40 + sten partisan items");
        Eq(3, smg.SlotItemKeys.Count, "partisans smg_package grants exactly three slot items");
        var skirts = reader.ReadUpgrade(Path.Combine(instances, @"upgrade\aef\items\m20_side_skirts_defiance.xml")).Record;
        Check(skirts.HealthModifiers.Any(m => m.Kind == "health_maximum" && m.Value == 35 && m.UsageType == "addition")
            && skirts.HealthModifiers.Any(m => m.Kind == "received_damage" && m.Value == 0.875 && m.UsageType == "multiplication"),
            "upgrade apply_modifiers_action health modifiers extracted (M20 side skirts: +35 HP, damage x0.875)",
            $"m20_side_skirts health modifiers: [{string.Join(", ", skirts.HealthModifiers)}], expected health_maximum 35 addition + received_damage 0.875 multiplication");
        Eq(2, skirts.HealthModifiers.Count, "only health modifiers extracted: the armor_modifier in the same action is skipped");
        foreach (var slotKey in smg.SlotItemKeys)
        {
            var partisanItem = reader.ReadSlotItem(Path.Combine(instances, @"slot_item\soviet\small_arms\", slotKey + ".xml")).Record;
            Check(!string.IsNullOrEmpty(partisanItem.WeaponKey), $"{slotKey} grants a weapon",
                $"slot item {slotKey} weapon key: {partisanItem.WeaponKey ?? "-"}");
        }
        var item = reader.ReadSlotItem(Path.Combine(instances, @"slot_item\aef\small_arms\m1918_generic_item_defiance.xml")).Record;
        Eq("m1918_generic_item_defiance", item.Key, "slot item key");
        Eq("Icons_weapons_weapon_bar", item.Icon, "slot_item_bag/ui_info/icon_name");
        Eq(@"weapon\aef\small_arms\machine_gun\light_machine_gun\m1918a2_bar_fastfire_defiance", item.WeaponRef, "slot item weapon ref kept raw");
        Eq("m1918a2_bar_fastfire_defiance", item.WeaponKey, "slot item weapon key");

        // ---------- entity upgrade_ext -> weapon keys (flat actions + slot_item_add + nested) ----------
        var p4 = reader.ReadEntity(Path.Combine(instances, @"ebps\races\west_german\vehicles\panzer\panzer_iv_k_defiance.xml")).Record;
        Check(p4.UpgradeRefs.Count == 3 && p4.UpgradeRefs.Contains("p4_wg_kwk_40_upgrade"), "upgrade_ext/standard_upgrades keys parsed",
            $"P4 K upgrades: [{string.Join(", ", p4.UpgradeRefs)}]");
        Check(p4.UpgradeWeaponRefs.Contains("075mm_kwk40") && p4.UpgradeWeaponRefs.Contains("075mm_kwk40_heat"),
            "upgrade add_weapon/change_weapon weapon keys",
            $"P4 K upgrade weapons: [{string.Join(", ", p4.UpgradeWeaponRefs)}], expected 075mm_kwk40 + 075mm_kwk40_heat");
        Check(p4.UpgradeWeaponRefs.Contains("mg42_pintle_pziv_defiance"), "upgrade slot_item_add resolves through the slot item's weapon",
            $"P4 K upgrade weapons: [{string.Join(", ", p4.UpgradeWeaponRefs)}], expected mg42_pintle_pziv_defiance");
        // change_weapon holds its ref directly, add_weapon wraps it in a group: both yield one key per weapon.
        Eq(4, p4.UpgradeWeaponRefs.Count, "upgrade weapon keys deduplicated (kwk40 add+change, kwk40_heat, rocket gun, pintle MG42)");
        var scout = reader.ReadEntity(Path.Combine(instances, @"ebps\races\west_german\vehicles\sdkfz_221_223\sdkfz_221_223_defiance.xml")).Record;
        Check(scout.UpgradeWeaponRefs.Contains("222_scoutcar_mg34_defiance"),
            "weapon actions nested under action\\delay/delayed_actions are parsed",
            $"sdkfz 221/223 upgrade weapons: [{string.Join(", ", scout.UpgradeWeaponRefs)}], expected 222_scoutcar_mg34_defiance");
        Check(rifleman.UpgradeWeaponRefs.Count == 0, "entity with an empty standard_upgrades list exports no upgrade weapons",
            $"rifleman soldier upgrade weapons: [{string.Join(", ", rifleman.UpgradeWeaponRefs)}]");

        // ---------- squad action lists -> slot_item_add (flat, nested requirement_action, vet rank) ----------
        var brandenburger = reader.ReadSquad(Path.Combine(instances, @"sbps\races\german\doctrine\overwatch\brandenburger\brandenburger.xml")).Record;
        Check(brandenburger.ActionSlotItemRefs.Contains("brandenburger_zb26_item")
            && brandenburger.ActionSlotItemRefs.Contains("k43_sniper_rifle_grenadier_item"),
            "squad_action_apply_ext actions slot_item_add keys parsed",
            $"Brandenburger action slot items: [{string.Join(", ", brandenburger.ActionSlotItemRefs)}], expected brandenburger_zb26_item + k43_sniper_rifle_grenadier_item");
        var marksman = reader.ReadSquad(Path.Combine(instances, @"sbps\races\aef\tier_1\designated_marksman_squad_defiance.xml")).Record;
        Check(marksman.ActionSlotItemRefs.Contains("john_bazooka_item_defiance"),
            "slot_item_add nested under action\\requirement_action action_table is parsed",
            $"designated marksman action slot items: [{string.Join(", ", marksman.ActionSlotItemRefs)}], expected john_bazooka_item_defiance");
        var sturm = reader.ReadSquad(Path.Combine(instances, @"sbps\races\west_german\soldiers\sturmoffizer\sturmoffizer_defiance.xml")).Record;
        Check(sturm.ActionSlotItemRefs.Contains("ober_mg42_lmg_defiance"),
            "slot_item_add inside a squad_veterancy_ext rank action list is parsed",
            $"Sturm Offizier action slot items: [{string.Join(", ", sturm.ActionSlotItemRefs)}], expected ober_mg42_lmg_defiance");
        var pgren = reader.ReadSquad(Path.Combine(instances, @"sbps\races\german\soldiers\panzergrenadiere\panzergrenadiere_defiance.xml")).Record;
        Eq(1, pgren.ActionSlotItemRefs.Count, "duplicate slot_item_add actions grant one slot item key");
        var panzerIV = reader.ReadSquad(Path.Combine(instances, @"sbps\races\west_german\vehicles\panzer_iv_squad\wg_panzer_iv_squad_defiance.xml")).Record;
        Eq(0, panzerIV.ActionSlotItemRefs.Count, "squad with empty action lists grants no slot items");

        // ---------- squad action lists -> add_to_squad_loadout_action (flat, nested, vet rank, counts) ----------
        var grenadiere = reader.ReadSquad(Path.Combine(instances, @"sbps\races\german\soldiers\grenadiere\grenadiere_defiance.xml")).Record;
        Check(grenadiere.ActionLoadoutRefs.Any(d => d.EntityKey == "grenadier_squadlead_defiance" && d.Count == 1),
            "add_to_squad_loadout_action nested under action\\requirement_action action_table is parsed",
            $"grenadiere dynamic loadout: [{string.Join(", ", grenadiere.ActionLoadoutRefs)}], expected grenadier_squadlead_defiance x1");
        var captain = reader.ReadSquad(Path.Combine(instances, @"sbps\races\aef\tier_0\captain_squad_defiance.xml")).Record;
        Eq(1, captain.ActionLoadoutRefs.Count, "three add_to_squad_loadout_action actions adding the same guard yield one entry");
        Check(captain.ActionLoadoutRefs.Any(d => d.EntityKey == "captain_riflemen_guard" && d.Count == 3),
            "three guard actions sum to count 3",
            $"captain dynamic loadout: [{string.Join(", ", captain.ActionLoadoutRefs)}], expected captain_riflemen_guard x3");
        var commissar = reader.ReadSquad(Path.Combine(instances, @"sbps\races\soviet\commander\reserve_infantry_tactics\infantry\commissar_commander_squad_defiance.xml")).Record;
        Check(commissar.ActionLoadoutRefs.Any(d => d.EntityKey == "commissar_rifleman_defiance" && d.Count == 1),
            "add_to_squad_loadout_action inside a squad_veterancy_ext rank action list is parsed",
            $"commissar dynamic loadout: [{string.Join(", ", commissar.ActionLoadoutRefs)}], expected commissar_rifleman_defiance x1");
        var partisan = reader.ReadSquad(Path.Combine(instances, @"sbps\races\soviet\commander\terror_tactics\infantry\partisan_squad_defiance.xml")).Record;
        Check(partisan.ActionLoadoutRefs.Any(d => d.EntityKey == "partisans_mosin_defiance" && d.Count == 2),
            "flat add_to_squad_loadout_action in squad_action_apply_ext is parsed, count tag honored (partisans add 2 Mosin riflemen)",
            $"partisan dynamic loadout: [{string.Join(", ", partisan.ActionLoadoutRefs)}], expected partisans_mosin_defiance x2");
        Eq(0, panzerIV.ActionLoadoutRefs.Count, "squad with empty action lists adds no units");

        // ---------- veterancy rank squad_actions -> health modifiers ----------
        var tiger = reader.ReadSquad(Path.Combine(instances, @"sbps\races\german\vehicles\tiger_squad\tiger_squad_defiance.xml")).Record;
        var tigerHealth = tiger.VeterancyRanks.SelectMany(r => r.HealthModifiers).ToList();
        Check(tigerHealth.Any(m => m.Kind == "health_maximum" && m.Value == 80 && m.UsageType == "addition"),
            "health_maximum nested under a vet rank squad_actions change_target_action is parsed (Tiger rank: +80 HP)",
            $"tiger rank health modifiers: [{string.Join(", ", tigerHealth)}], expected health_maximum 80 addition");
        Check(tiger.VeterancyRanks.Count(r => r.HealthModifiers.Count > 0) >= 1,
            "rank modifiers are stored per rank, not merged squad-wide",
            $"tiger ranks with modifiers: {tiger.VeterancyRanks.Count(r => r.HealthModifiers.Count > 0)}, expected at least 1");
        Eq(0, panzerIV.VeterancyRanks.SelectMany(r => r.HealthModifiers).Count(), "rank actions without health modifiers export none");
        Eq(0, tigerHealth.Count(m => m.Kind == "received_damage"),
            "tiger never carries a received_damage_modifier: its HP pool must stay labelled plain HP, never EHP");

        Console.WriteLine(_failures == 0 ? "ALL PASS" : _failures + " FAILURE(S)");
        return _failures == 0 ? 0 : 1;
    }
}
