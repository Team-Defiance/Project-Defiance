using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace CoH2.Data;

/// <summary>
/// Read-only parser for the blueprint XML under <c>instances/</c>. Relic blueprints identify a field
/// by the <c>name</c> attribute (the element tag is only the type: float / bool / enum / group / list),
/// and identify an extension by the <c>value</c> attribute of <c>&lt;template_reference name="exts"&gt;</c>
/// (<c>name="squadexts"</c> in sbps), not by that name attribute.
/// </summary>
public sealed class BlueprintReader
{
    /// The five cover rows engine.js indexes through cover_table_keys (engine.js:4).
    public static readonly IReadOnlyList<string> CoverKeys =
        new[] { "tp_defcover", "tp_light", "tp_heavy", "tp_garrison_cover", "tp_negative" };

    private readonly string _root;
    private readonly List<MissingValue> _missing = new();

    public BlueprintReader(string instancesRoot)
    {
        if (!Directory.Exists(instancesRoot))
            throw new DirectoryNotFoundException($"No instances directory at {instancesRoot}");
        _root = Path.GetFullPath(instancesRoot);
    }

    /// Everything missing or ambiguous across all files read so far.
    public IReadOnlyList<MissingValue> Missing => _missing;

    /// Files under instances/&lt;subfolder&gt; ("weapon", "ebps", "sbps", "upgrade", "slot_item"), in stable order.
    public static IEnumerable<string> EnumerateFiles(string instancesRoot, string subfolder) =>
        Directory.EnumerateFiles(Path.Combine(instancesRoot, subfolder), "*.xml", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal);

    /// Last path segment, without ".xml". Unique across weapon / ebps / sbps / upgrade / slot_item in this tree.
    public static string KeyOf(string pathOrReference)
    {
        var text = pathOrReference.Replace('\\', '/');
        var slash = text.LastIndexOf('/');
        if (slash >= 0) text = text[(slash + 1)..];
        return text.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? text[..^4] : text;
    }

    /// "ebpextensions\health_ext" / "sbpextensions\squad_ui_ext" -> "health_ext" / "squad_ui_ext".
    public static string? ExtensionName(XElement reference)
    {
        var value = reference.Attribute("value")?.Value;
        if (string.IsNullOrEmpty(value)) return null;
        var backslash = value!.IndexOf('\\');
        return backslash < 0 ? value : value![(backslash + 1)..];
    }

    public ReadResult<WeaponRecord> ReadWeapon(string path)
    {
        var from = _missing.Count;
        var root = Load(path, out var rel);
        var bag = Field(root, "weapon_bag");
        if (bag is null)
            throw new InvalidDataException($"{rel}: <instance template=\"weapon\"> has no weapon_bag group");

        var burst = Field(bag, "burst");
        var reload = Field(bag, "reload");
        var cooldown = Field(bag, "cooldown");
        var aim = Field(bag, "aim");
        var range = Field(bag, "range");
        var area = Field(bag, "area_effect");
        var projectile = Field(bag, "projectile");
        var projectileRef = Reference(projectile, rel, "weapon_bag/projectile", "projectile");
        var aoePenetration = Field(area, "aoe_penetration", "template_reference");
        var buildingDamageRef = Reference(area, rel, "weapon_bag/area_effect", "weapon_building_damage");
        // weapon_bag/damage_over_time wraps the dot template_reference inside a group; a bare
        // template_reference child is also accepted.
        var dotGroup = Field(bag, "damage_over_time", "group");
        var dot = dotGroup is null ? Field(bag, "damage_over_time", "template_reference") : Field(dotGroup, "damage_over_time", "template_reference");
        var moving = Field(bag, "moving");

        var record = new WeaponRecord
        {
            Key = KeyOf(rel),
            File = rel,
            Template = TemplateOf(root),
            PbgId = IdOf(root, rel),
            Label = Text(bag, rel, "weapon_bag", "name"),
            LocstringId = LocstringId(bag, rel, "weapon_bag", "ui_name"),
            WeaponType = Text(bag, rel, "weapon_bag", "weapon_type"),
            ProjectileRef = projectileRef,
            ProjectileKey = string.IsNullOrEmpty(projectileRef) ? null : KeyOf(projectileRef!),
            HasProjectile = !string.IsNullOrEmpty(projectileRef),
            Damage = MinMaxOf(Field(bag, "damage"), rel, "weapon_bag/damage"),
            Accuracy = TripleOf(Field(bag, "accuracy"), rel, "weapon_bag/accuracy"),
            RangeMin = Number(range, rel, "weapon_bag/range", "min"),
            RangeMax = Number(range, rel, "weapon_bag/range", "max"),
            Distance = TripleOf(Field(range, "distance"), rel, "weapon_bag/range/distance"),
            CanBurst = Flag(burst, rel, "weapon_bag/burst", "can_burst"),
            BurstDuration = MinMaxOf(Field(burst, "duration"), rel, "weapon_bag/burst/duration"),
            BurstDurationMultiplier = TripleOf(Field(burst, "duration_multiplier"), rel, "weapon_bag/burst/duration_multiplier"),
            BurstRateOfFire = MinMaxOf(Field(burst, "rate_of_fire"), rel, "weapon_bag/burst/rate_of_fire"),
            BurstRateOfFireMultiplier = TripleOf(Field(burst, "rate_of_fire_multiplier"), rel, "weapon_bag/burst/rate_of_fire_multiplier"),
            ReloadDuration = MinMaxOf(Field(reload, "duration"), rel, "weapon_bag/reload/duration"),
            ReloadDurationMultiplier = TripleOf(Field(reload, "duration_multiplier"), rel, "weapon_bag/reload/duration_multiplier"),
            ReloadFrequency = MinMaxOf(Field(reload, "frequency"), rel, "weapon_bag/reload/frequency"),
            CooldownDuration = MinMaxOf(Field(cooldown, "duration"), rel, "weapon_bag/cooldown/duration"),
            CooldownDurationMultiplier = TripleOf(Field(cooldown, "duration_multiplier"), rel, "weapon_bag/cooldown/duration_multiplier"),
            FireAimTime = MinMaxOf(Field(aim, "fire_aim_time"), rel, "weapon_bag/aim/fire_aim_time"),
            ReadyAimTime = MinMaxOf(Field(aim, "ready_aim_time"), rel, "weapon_bag/aim/ready_aim_time"),
            AimTimeMultiplier = TripleOf(Field(aim, "aim_time_multiplier"), rel, "weapon_bag/aim/aim_time_multiplier"),
            WindUp = Number(Field(bag, "fire"), rel, "weapon_bag/fire", "wind_up"),
            WindDown = Number(Field(bag, "fire"), rel, "weapon_bag/fire", "wind_down"),
            MovingAccuracyMultiplier = Number(moving, rel, "weapon_bag/moving", "accuracy_multiplier"),
            MovingBurstMultiplier = Number(moving, rel, "weapon_bag/moving", "burst_multiplier"),
            MovingCooldownMultiplier = Number(moving, rel, "weapon_bag/moving", "cooldown_multiplier"),
            DisableMovingFiring = Flag(moving, rel, "weapon_bag/moving", "disable_moving_firing"),
            HasFriendlyFire = Flag(area, rel, "weapon_bag/area_effect", "has_friendly_fire"),
            AreaDamage = TripleOf(Field(area, "damage"), rel, "weapon_bag/area_effect/damage"),
            AreaDamageFriendly = TripleOf(Field(area, "damage_friendly"), rel, "weapon_bag/area_effect/damage_friendly"),
            AreaRadius = Number(Field(area, "area_info"), rel, "weapon_bag/area_effect/area_info", "radius"),
            AreaDistance = TripleOf(Field(area, "distance"), rel, "weapon_bag/area_effect/distance"),
            ScatterAngle = Number(Field(bag, "scatter"), rel, "weapon_bag/scatter", "angle_scatter"),
            FowAngleMultiplier = Number(Field(bag, "scatter"), rel, "weapon_bag/scatter", "fow_angle_multiplier"),
            FowDistanceMultiplier = Number(Field(bag, "scatter"), rel, "weapon_bag/scatter", "fow_distance_multiplier"),
            ScatterDistanceOffset = Number(Field(bag, "scatter"), rel, "weapon_bag/scatter", "distance_scatter_offset"),
            ScatterDistanceRatio = Number(Field(bag, "scatter"), rel, "weapon_bag/scatter", "distance_scatter_ratio"),
            ScatterDistanceMax = Number(Field(bag, "scatter"), rel, "weapon_bag/scatter", "distance_scatter_max"),
            Penetration = TripleOf(Field(bag, "penetration"), rel, "weapon_bag/penetration"),
            HasDeflectionDamage = Flag(Field(bag, "deflection"), rel, "weapon_bag/deflection", "has_deflection_damage"),
            DeflectionDamageMultiplier = Number(Field(bag, "deflection"), rel, "weapon_bag/deflection", "deflection_damage_multiplier"),
            Cover = CoverRows(bag, rel),
            TargetTypes = TargetTypeRows(Field(bag, "target_type_table"), rel),
            DamageOverTimeRef = Reference(Field(bag, "damage_over_time"), rel, "weapon_bag/damage_over_time", "damage_over_time"),
            DamageOverTime = DotData(dot, rel),
            AoEPenetration = TripleOf(aoePenetration, rel, "weapon_bag/area_effect/aoe_penetration"),
            AoEPenetrationRef = aoePenetration?.Attribute("value")?.Value,
            WeaponBuildingDamageRef = buildingDamageRef,
            WeaponBuildingDamageKey = string.IsNullOrEmpty(buildingDamageRef) ? null : KeyOf(buildingDamageRef!),
            Tracking = TrackingOf(Field(bag, "tracking"), rel),
            AutoTargetSearch = Flag(Field(bag, "behaviour"), rel, "weapon_bag/behaviour", "enable_auto_target_search"),
        };

        return new ReadResult<WeaponRecord>(record, TakeMissing(from));
    }

    public ReadResult<EntityRecord> ReadEntity(string path)
    {
        var from = _missing.Count;
        var root = Load(path, out var rel);
        var health = Extension(root, "health_ext", rel);
        var blueprint = Extension(root, "entity_blueprint_ext", rel);
        var moving = Extension(root, "moving_ext", rel);
        var sight = Field(Extension(root, "sight_ext", rel), "sight_package");
        var type = Extension(root, "type_ext", rel);
        var population = Extension(root, "population_ext", rel);
        var ui = Extension(root, "ui_ext", rel);
        var combat = Extension(root, "combat_ext", rel);
        var upgradeExt = Extension(root, "upgrade_ext", rel);
        var detectCamo = Field(Extension(root, "sight_ext", rel), "detect_camouflage");
        var cost = CostOf(Extension(root, "cost_ext", rel), rel);
        var modifierExt = Extension(root, "modifier_apply_ext", rel);

        var record = new EntityRecord
        {
            Key = KeyOf(rel),
            File = rel,
            Template = TemplateOf(root),
            PbgId = IdOf(root, rel),
            ScreenNameId = LocstringId(ui, rel, "ui_ext", "screen_name"),
            HelpTextId = LocstringId(ui, rel, "ui_ext", "help_text"),
            Hitpoints = Number(health, rel, "health_ext", "hitpoints"),
            Armor = Number(health, rel, "health_ext", "armor"),
            RearArmor = Number(health, rel, "health_ext", "rear_armor"),
            DamageReceivedMultiplier = DamageReceivedMultiplierOf(modifierExt),
            HealthModifiers = ExtractHealthModifiers(modifierExt),
            CamoDetectionRadius = Number(detectCamo, rel, "sight_ext/detect_camouflage", "tp_global"),
            TargetSize = Number(health, rel, "health_ext", "target_size"),
            PreciseSize = Number(blueprint, rel, "entity_blueprint_ext", "precise_size"),
            SpeedMax = Number(moving, rel, "moving_ext", "speed_max"),
            Acceleration = Number(moving, rel, "moving_ext", "acceleration"),
            RotationRateStand = Number(moving, rel, "moving_ext", "rotation_rate_stand"),
            SightOuterRadius = Number(sight, rel, "sight_ext/sight_package", "outer_radius"),
            SightInnerRadius = Number(sight, rel, "sight_ext/sight_package", "inner_radius"),
            UnitTypes = EnumValues(Field(type, "unit_type_list"), rel, "type_ext/unit_type_list"),
            WeaponTargeting = Text(type, rel, "type_ext", "weapon_targeting"),
            PersonnelPop = Number(population, rel, "population_ext", "personnel_pop"),
            VehiclePop = Number(population, rel, "population_ext", "vehicle_pop"),
            MedicPop = Number(population, rel, "population_ext", "medic_pop"),
            Cost = cost,
            Hardpoints = HardpointRows(combat, rel),
            Spawns = SpawnItemRows(Extension(root, "spawner_ext", rel), rel),
            Extensions = ExtensionNames(root),
            UpgradeRefs = UpgradeKeys(Field(upgradeExt, "standard_upgrades")),
            UpgradeWeaponRefs = UpgradeExtWeaponRefs(upgradeExt),
            HasCombatExtension = combat is not null,
            TeamWeaponUserExtension = Extension(root, "team_weapon_user_ext", rel) is not null,
            TeamWeaponExtension = Extension(root, "team_weapon_ext", rel) is not null,
        };

        return new ReadResult<EntityRecord>(record, TakeMissing(from));
    }

    public ReadResult<SquadRecord> ReadSquad(string path)
    {
        var from = _missing.Count;
        var root = Load(path, out var rel);
        var raceList = Field(Extension(root, "squad_ui_ext", rel), "race_list");
        var raceEntries = raceList?.Elements()
            .Where(e => e.Name.LocalName == "group" && e.Attribute("name")?.Value == "race_data")
            .ToList() ?? new List<XElement>();
        var raceData = raceEntries
            .Select(e => new SquadRaceData(RefRaw(e, "ext_key"),
                LocstringId(Field(e, "info"), rel, "squad_ui_ext/race_list/race_data/info", "screen_name")))
            .ToList();
        var info = Field(raceEntries.Count > 0 ? raceEntries[0] : null, "info");
        var population = Extension(root, "squad_population_ext", rel);
        var itemSlot = Extension(root, "squad_item_slot_ext", rel);
        var stance = Extension(root, "squad_combat_stance_ext", rel);
        var type = Extension(root, "squad_type_ext", rel);
        var veterancy = Extension(root, "squad_shared_veterancy_ext", rel);
        var capture = Extension(root, "squad_capture_strategic_point_ext", rel);
        var vetExt = Extension(root, "squad_veterancy_ext", rel);
        var ranks = VeterancyRankRows(vetExt is null ? null : Field(vetExt, "race_list"), rel);
        var requirements = RequirementRows(Field(Extension(root, "squad_requirement_ext", rel), "requirement_table"), rel);
        var engineer = Extension(root, "squad_engineer_ext", rel);
        var constructionGroups = engineer is null
            ? Array.Empty<ConstructionGroup>()
            : ConstructionGroupRows(Field(engineer, "construction_groups"), rel);
        var upgrades = UpgradeKeys(Field(Extension(root, "squad_upgrade_ext", rel), "upgrades"));
        // Weapons granted straight to the squad by action\slot_item_add: the squad_action_apply_ext
        // lists, plus the rank action lists of squad_veterancy_ext (a vet-level MG42 is granted
        // this way). Requirements are not parsed — see ExtractSlotItemsFromActions. The vet-rank
        // keys are kept separately so the exporter can label their weapons as veterancy grants.
        var applySlotItems = ExtractSlotItemsFromActions(Extension(root, "squad_action_apply_ext", rel)).ToList();
        var vetSlotItems = ExtractSlotItemsFromActions(vetExt).ToList();
        var actionSlotItems = new List<string>(applySlotItems);
        foreach (var slotItemKey in vetSlotItems)
            if (!actionSlotItems.Contains(slotItemKey)) actionSlotItems.Add(slotItemKey);
        // Entities the squad adds to itself with action\add_to_squad_loadout_action (a medic, a
        // squad leader, ...), from squad_action_apply_ext and the rank action lists of
        // squad_veterancy_ext (the commissar's vet-level rifleman). Their hardpoint weapons join
        // the squad's weapon list in the exporter.
        var actionLoadoutUnits = new List<DynamicLoadout>(ExtractLoadoutUnitsFromActions(Extension(root, "squad_action_apply_ext", rel)));
        foreach (var added in ExtractLoadoutUnitsFromActions(vetExt))
        {
            var at = actionLoadoutUnits.FindIndex(x => x.EntityKey == added.EntityKey);
            if (at < 0) actionLoadoutUnits.Add(added);
            else actionLoadoutUnits[at] = actionLoadoutUnits[at] with { Count = actionLoadoutUnits[at].Count + added.Count };
        }

        var record = new SquadRecord
        {
            Key = KeyOf(rel),
            File = rel,
            Template = TemplateOf(root),
            PbgId = IdOf(root, rel),
            ScreenNameId = LocstringId(info, rel, "squad_ui_ext/race_list/race_data/info", "screen_name"),
            Faction = FactionOf(rel),
            Loadout = LoadoutRows(Field(Extension(root, "squad_loadout_ext", rel), "unit_list"), rel),
            PersonnelPop = Number(population, rel, "squad_population_ext", "personnel_pop"),
            CaptureRateMultiplier = Number(capture, rel, "squad_capture_strategic_point_ext", "capture_rate_multiplier"),
            RevertRateMultiplier = Number(capture, rel, "squad_capture_strategic_point_ext", "revert_rate_multiplier"),
            NumSlots = Number(itemSlot, rel, "squad_item_slot_ext", "num_slots"),
            DefaultStance = Text(stance, rel, "squad_combat_stance_ext", "default_stance_name"),
            SquadTypes = EnumValues(Field(type, "squad_type_list"), rel, "squad_type_ext/squad_type_list"),
            RaceData = raceData,
            Veterancy = veterancy is null
                ? null
                : new Veterancy(
                    Number(veterancy, rel, "squad_shared_veterancy_ext", "multiplier_pct_self"),
                    Number(veterancy, rel, "squad_shared_veterancy_ext", "multiplier_pct_share"),
                    Number(veterancy, rel, "squad_shared_veterancy_ext", "radius"),
                    Text(veterancy, rel, "squad_shared_veterancy_ext", "shared_veterancy_type")),
            VeterancyRanks = ranks,
            Requirements = requirements,
            UpgradeRefs = requirements.SelectMany(r => r.Refs).Where(r => r.StartsWith("upgrade\\", StringComparison.Ordinal)).ToList(),
            Upgrades = upgrades,
            ActionSlotItemRefs = actionSlotItems,
            VeterancySlotItemRefs = vetSlotItems,
            ActionLoadoutRefs = actionLoadoutUnits,
            ConstructionGroups = constructionGroups,
            TeamWeaponExtension = Extension(root, "squad_team_weapon_ext", rel) is not null,
            Extensions = ExtensionNames(root),
        };

        return new ReadResult<SquadRecord>(record, TakeMissing(from));
    }

    public ReadResult<SlotItemRecord> ReadSlotItem(string path)
    {
        var from = _missing.Count;
        var root = Load(path, out var rel);
        var bag = Field(root, "slot_item_bag");
        if (bag is null)
            throw new InvalidDataException($"{rel}: <instance template=\"slot_item\"> has no slot_item_bag group");
        var info = Field(bag, "ui_info");
        var weaponRef = Reference(Field(bag, "weapon"), rel, "slot_item_bag/weapon", "weapon");

        var record = new SlotItemRecord
        {
            Key = KeyOf(rel),
            File = rel,
            ScreenNameId = LocstringId(info, rel, "slot_item_bag/ui_info", "screen_name"),
            HelpTextId = LocstringId(info, rel, "slot_item_bag/ui_info", "help_text"),
            Icon = Text(info, rel, "slot_item_bag/ui_info", "icon_name"),
            WeaponRef = weaponRef,
            WeaponKey = string.IsNullOrEmpty(weaponRef) ? null : KeyOf(weaponRef!),
        };

        return new ReadResult<SlotItemRecord>(record, TakeMissing(from));
    }

    public ReadResult<UpgradeRecord> ReadUpgrade(string path)
    {
        var from = _missing.Count;
        var root = Load(path, out var rel);
        var bag = Field(root, "upgrade_bag");
        if (bag is null)
            throw new InvalidDataException($"{rel}: <instance template=\"upgrade\"> has no upgrade_bag group");
        var info = Field(bag, "ui_info");
        var timeCost = Field(bag, "time_cost");
        var costGroup = Field(timeCost, "cost");
        var cost = timeCost is null
            ? null
            : new EntityCost(
                Number(timeCost, rel, "upgrade_bag/time_cost", "time_seconds"),
                Number(costGroup, rel, "upgrade_bag/time_cost/cost", "manpower"),
                Number(costGroup, rel, "upgrade_bag/time_cost/cost", "munition"),
                Number(costGroup, rel, "upgrade_bag/time_cost/cost", "fuel"));

        var actions = Field(bag, "actions");
        var actionNodes = actions?.Elements().Where(e => e.Name.LocalName == "template_reference").ToList()
            ?? new List<XElement>();
        if (actions is null)
            Report(rel, "upgrade_bag/actions", MissingReason.Absent);
        else if (actionNodes.Count == 0)
            Report(rel, "upgrade_bag/actions", MissingReason.EmptyString);
        var slotAdds = actionNodes.Where(e => e.Attribute("value")?.Value == "action\\slot_item_add").ToList();
        var action = (slotAdds.Count > 0 ? slotAdds[0] : null) ?? (actionNodes.Count > 0 ? actionNodes[0] : null);
        var slotItemRefs = new List<string>();
        var slotItemKeys = new List<string>();
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var slotAdd in slotAdds)
        {
            var slotItemRef = Reference(slotAdd, rel, "upgrade_bag/actions/slot_item_add", "slot_item");
            if (string.IsNullOrEmpty(slotItemRef)) continue; // Reference already reported the empty ref
            slotItemRefs.Add(slotItemRef!);
            if (seenKeys.Add(KeyOf(slotItemRef!))) slotItemKeys.Add(KeyOf(slotItemRef!));
        }

        var record = new UpgradeRecord
        {
            Key = KeyOf(rel),
            File = rel,
            ScreenNameId = LocstringId(info, rel, "upgrade_bag/ui_info", "screen_name"),
            Cost = cost,
            ActionType = action is null ? null : ExtensionName(action),
            SlotItemRefs = slotItemRefs,
            SlotItemKeys = slotItemKeys,
            HealthModifiers = ExtractHealthModifiers(actions),
        };

        return new ReadResult<UpgradeRecord>(record, TakeMissing(from));
    }

    /// Keys from <c>squad_upgrade_ext/upgrades</c> or <c>upgrade_ext/standard_upgrades</c>, in file
    /// order. Squads/entities without the extension or with an empty list export no upgrades: an
    /// empty list is padding (the squad simply has none), not missing data, so nothing is reported.
    private static IReadOnlyList<string> UpgradeKeys(XElement? list) =>
        list is null
            ? Array.Empty<string>()
            : list.Elements().Where(e => e.Name.LocalName == "instance_reference")
                .Select(e => e.Attribute("value")?.Value)
                .Where(v => !string.IsNullOrEmpty(v))
                .Select(v => KeyOf(v!))
                .ToList();

    /// <summary>
    /// Weapon keys granted by <c>upgrade_ext/standard_upgrades</c>, in file order, deduplicated.
    /// Each referenced upgrade file is read from instances/, and its actions are searched
    /// recursively so both the flat <c>upgrade_bag/actions</c> list and the nested
    /// <c>action\requirement_action/action_table</c> variant are covered.
    /// <c>action\add_weapon</c>/<c>action\change_weapon</c> contribute their own weapon reference;
    /// <c>action\slot_item_add</c> contributes the weapon of the referenced slot item file. Nothing
    /// is reported here: an upgrade file outside instances/, or an upgrade with no weapon action,
    /// is normal data — the exporter reports the resulting unresolved weapon key through the squad
    /// join instead, and no substitute is invented.
    /// </summary>
    private IReadOnlyList<string> UpgradeExtWeaponRefs(XElement? upgradeExt)
    {
        var list = Field(upgradeExt, "standard_upgrades");
        if (list is null) return Array.Empty<string>();
        var keys = new List<string>();
        foreach (var entry in list.Elements().Where(e => e.Name.LocalName == "instance_reference"))
        {
            var upgradeRef = entry.Attribute("value")?.Value;
            if (string.IsNullOrEmpty(upgradeRef)) continue; // padding slot, like the squad upgrade list
            foreach (var weaponRef in WeaponRefsGrantedByUpgrade(upgradeRef!))
            {
                var key = KeyOf(weaponRef);
                if (!keys.Contains(key)) keys.Add(key);
            }
        }
        return keys;
    }

    /// Weapon references inside one upgrade file: <c>add_weapon</c>/<c>change_weapon</c> at any
    /// nesting depth, plus the weapon carried by a <c>slot_item_add</c>'s slot item file.
    private IEnumerable<string> WeaponRefsGrantedByUpgrade(string upgradeRef)
    {
        var root = TryLoadReference(upgradeRef);
        if (root is null) yield break;
        foreach (var action in root.Descendants().Where(e => e.Name.LocalName == "template_reference"))
        {
            switch (action.Attribute("value")?.Value)
            {
                case "action\\add_weapon":
                case "action\\change_weapon":
                    var weaponRef = ActionWeaponRef(action);
                    if (!string.IsNullOrEmpty(weaponRef)) yield return weaponRef!;
                    break;
                case "action\\slot_item_add":
                    var slotItemRef = RefRaw(action, "slot_item");
                    if (string.IsNullOrEmpty(slotItemRef)) break;
                    var slotWeaponRef = SlotItemWeaponRef(slotItemRef!);
                    if (!string.IsNullOrEmpty(slotWeaponRef)) yield return slotWeaponRef!;
                    break;
            }
        }
    }

    /// Load a referenced blueprint without reporting; a ref that does not resolve inside instances/
    /// (vanilla paths, tables\, dangling mod refs) or cannot be parsed yields null.
    private XElement? TryLoadReference(string reference)
    {
        var open = Path.Combine(_root, reference.Replace('\\', '/') + ".xml");
        if (!File.Exists(open)) return null;
        try
        {
            return XDocument.Load(open).Root;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// The weapon of an <c>add_weapon</c>/<c>change_weapon</c> action: change_weapon holds the
    /// <c>instance_reference</c> directly, add_weapon wraps it in a <c>group name="weapon"</c>.
    private static string? ActionWeaponRef(XElement action)
    {
        var field = Field(action, "weapon");
        if (field is null) return null;
        return field.Name.LocalName == "instance_reference" ? field.Attribute("value")?.Value : RefRaw(field, "weapon");
    }

    /// The weapon of <c>slot_item_bag/weapon/weapon</c>, read silently (the slot item's own missing
    /// values are reported when the exporter reads that file as a root).
    private string? SlotItemWeaponRef(string slotItemRef)
    {
        var root = TryLoadReference(slotItemRef);
        var bag = root is null ? null : Field(root, "slot_item_bag");
        return bag is null ? null : RefRaw(Field(bag, "weapon"), "weapon");
    }

    /// <summary>
    /// Keys of <c>action\slot_item_add</c> actions inside a squad extension's action lists, in file
    /// order, deduplicated. Searching <c>Descendants()</c> covers every nesting shape: the action
    /// sitting directly in <c>&lt;list name="actions"&gt;</c>, one nested under
    /// <c>action\requirement_action → &lt;list name="action_table"&gt;</c>, and a veterancy rank's
    /// <c>squad_actions</c> list. Requirements (vet level, "not in combat") are deliberately not
    /// parsed — the website lists the granted weapon without claiming the condition holds. Nothing
    /// is reported here: an empty list is padding, and a slot item that is not exported is reported
    /// by the exporter's squad join instead.
    /// </summary>
    private static IReadOnlyList<string> ExtractSlotItemsFromActions(XElement? actionApplyExt)
    {
        if (actionApplyExt is null) return Array.Empty<string>();
        var keys = new List<string>();
        foreach (var action in actionApplyExt.Descendants().Where(e => e.Name.LocalName == "template_reference"
            && e.Attribute("value")?.Value == "action\\slot_item_add"))
        {
            var slotItemRef = RefRaw(action, "slot_item");
            if (string.IsNullOrEmpty(slotItemRef)) continue; // padding action slot with no item
            var key = KeyOf(slotItemRef!);
            if (!keys.Contains(key)) keys.Add(key);
        }
        return keys;
    }

    /// <summary>
    /// Entities from <c>action\add_to_squad_loadout_action</c> entries in a squad's action
    /// extension, as <c>(entity key, count)</c> in file order. <c>Descendants()</c> covers the flat
    /// <c>&lt;list name="actions"&gt;</c> shape and the <c>action\requirement_action →
    /// &lt;list name="action_table"&gt;</c> nesting; requirements are not parsed. Several actions
    /// adding the same entity sum their counts (the captain squad adds three guards from three
    /// actions); a <c>count</c> tag missing from the XML adds one, and a count of 0 adds nothing.
    /// </summary>
    private static IReadOnlyList<DynamicLoadout> ExtractLoadoutUnitsFromActions(XElement? actionApplyExt)
    {
        if (actionApplyExt is null) return Array.Empty<DynamicLoadout>();
        var order = new List<string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var action in actionApplyExt.Descendants().Where(e => e.Name.LocalName == "template_reference"
            && e.Attribute("value")?.Value == "action\\add_to_squad_loadout_action"))
        {
            var unitTypeRef = RefRaw(action, "unit_type");
            if (string.IsNullOrEmpty(unitTypeRef)) continue; // padding action with no unit
            var key = KeyOf(unitTypeRef!);
            var raw = Field(action, "count")?.Attribute("value")?.Value;
            var count = int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : 1;
            if (count <= 0) continue;
            if (!counts.TryAdd(key, count)) counts[key] += count;
            else order.Add(key);
        }
        return order.Select(k => new DynamicLoadout(k, counts[k])).ToList();
    }

    /// <summary>
    /// Ranks from <c>squad_veterancy_ext/race_list/race_data/info/veterancy_rank_info</c>, in file order
    /// (level = position 1..5). Only the first <c>race_data</c> entry is used; a second entry with a
    /// different rank list is reported as AmbiguousExtension rather than merged.
    /// </summary>
    private IReadOnlyList<VeterancyRank> VeterancyRankRows(XElement? raceList, string rel)
    {
        if (raceList is null) return Array.Empty<VeterancyRank>();
        var infos = raceList.Elements()
            .Where(e => e.Name.LocalName == "group" && e.Attribute("name")?.Value == "race_data")
            .Select(e => Field(e, "info"))
            .Where(i => i is not null)
            .ToList();
        if (infos.Count == 0) return Array.Empty<VeterancyRank>();
        var ranks = RankRows(infos[0]!, 0, rel);
        for (int i = 1; i < infos.Count; i++)
        {
            var other = RankRows(infos[i]!, i, rel);
            if (!ranks.SequenceEqual(other))
                _missing.Add(new MissingValue(rel, $"squad_veterancy_ext/race_list/race_data[{i}]",
                    MissingReason.AmbiguousExtension, "rank list differs from race_data[0]; the first entry is exported"));
        }
        return ranks;
    }

    private IReadOnlyList<VeterancyRank> RankRows(XElement info, int raceIndex, string rel)
    {
        var list = Field(info, "veterancy_rank_info");
        if (list is null)
        {
            Report(rel, $"squad_veterancy_ext/race_list/race_data[{raceIndex}]/info/veterancy_rank_info", MissingReason.Absent);
            return Array.Empty<VeterancyRank>();
        }
        var rows = list.Elements().Where(e => e.Name.LocalName == "group" && e.Attribute("name")?.Value == "veterancy_rank").ToList();
        var result = new List<VeterancyRank>(rows.Count);
        for (int j = 0; j < rows.Count; j++)
            result.Add(new VeterancyRank(j + 1, Number(rows[j], rel,
                $"squad_veterancy_ext/race_list/race_data[{raceIndex}]/info/veterancy_rank_info/veterancy_rank[{j}]", "experience_value"),
                ExtractHealthModifiers(Field(rows[j], "squad_actions"))));
        return result;
    }

    private IReadOnlyList<MissingValue> TakeMissing(int from) => _missing.Skip(from).ToList();

    private XElement Load(string path, out string rel)
    {
        // Callers may hand us Windows-style relative paths (the mod tree is authored on Windows).
        // On Linux '\' is not a separator, so normalize to '/' before the path reaches XDocument.Load.
        var open = path.Replace('\\', '/');
        rel = Path.GetRelativePath(_root, open).Replace('\\', '/');
        var document = XDocument.Load(open);
        var root = document.Root ?? throw new InvalidDataException($"{rel}: file has no root element");
        if (root.Name.LocalName != "instance")
            throw new InvalidDataException($"{rel}: root element is <{root.Name.LocalName}>, expected <instance>");
        return root;
    }

    private static string TemplateOf(XElement root) => root.Attribute("template")?.Value ?? "";

    /// Field lookup by @name, any element type. Returns null when the parent is null or the field is absent.
    private static XElement? Field(XElement? parent, string name) =>
        parent?.Elements().FirstOrDefault(e => string.Equals(e.Attribute("name")?.Value, name, StringComparison.Ordinal));

    /// Same lookup restricted to one element type, so an <c>enum name="type"</c> can never be read as a reference.
    private static XElement? Field(XElement? parent, string name, string localName) =>
        parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName && string.Equals(e.Attribute("name")?.Value, name, StringComparison.Ordinal));

    private IEnumerable<XElement> ExtensionNodes(XElement root)
    {
        var list = Field(root, "extensions");
        return list is null ? Enumerable.Empty<XElement>() : list.Elements().Where(e => e.Name.LocalName == "template_reference");
    }

    /// First inline override for an extension; a second one is reported rather than merged.
    private XElement? Extension(XElement root, string extensionName, string rel)
    {
        var matches = ExtensionNodes(root).Where(e => ExtensionName(e) == extensionName).Take(2).ToList();
        if (matches.Count > 1)
            _missing.Add(new MissingValue(rel, $"extensions/{extensionName}", MissingReason.AmbiguousExtension, matches[1].Attribute("value")?.Value));
        return matches.Count == 0 ? null : matches[0];
    }

    private IReadOnlyList<string> ExtensionNames(XElement root) =>
        ExtensionNodes(root).Select(ExtensionName).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).ToList();

    private long? IdOf(XElement root, string rel)
    {
        var element = Field(root, "pbgid");
        if (element is null)
        {
            Report(rel, "uniqueid/@value", MissingReason.Absent);
            return null;
        }
        var raw = element.Attribute("value")?.Value;
        if (raw is null)
        {
            Report(rel, "uniqueid/@value", MissingReason.EmptyValue);
            return null;
        }
        if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            Report(rel, "uniqueid/@value", MissingReason.Unparsable, raw);
            return null;
        }
        return value;
    }

    private double? Number(XElement? parent, string rel, string parentPath, string name)
    {
        var element = Field(parent, name);
        if (element is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.Absent);
            return null;
        }
        var raw = element.Attribute("value")?.Value;
        if (raw is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.EmptyValue);
            return null;
        }
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.Unparsable, raw);
            return null;
        }
        return value;
    }

    private bool? Flag(XElement? parent, string rel, string parentPath, string name)
    {
        var element = Field(parent, name);
        if (element is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.Absent);
            return null;
        }
        var raw = element.Attribute("value")?.Value;
        if (raw is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.EmptyValue);
            return null;
        }
        if (!bool.TryParse(raw, out var value))
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.Unparsable, raw);
            return null;
        }
        return value;
    }

    /// Raw string, kept as written (including ""). Missing values are reported, never replaced.
    private string? Text(XElement? parent, string rel, string parentPath, string name)
    {
        var element = Field(parent, name);
        if (element is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.Absent);
            return null;
        }
        var raw = element.Attribute("value")?.Value;
        if (raw is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.EmptyValue);
            return null;
        }
        if (raw.Length == 0) Report(rel, $"{parentPath}/{name}", MissingReason.EmptyString, raw);
        return raw;
    }

    /// A reference whose value is empty is kept as "" and reported - the engine reads that as "no projectile".
    private string? Reference(XElement? parent, string rel, string parentPath, string name)
    {
        var element = Field(parent, name, "instance_reference") ?? Field(parent, name, "template_reference");
        if (element is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.Absent);
            return null;
        }
        var raw = element.Attribute("value")?.Value;
        if (raw is null)
        {
            Report(rel, $"{parentPath}/{name}", MissingReason.EmptyValue);
            return null;
        }
        if (raw.Length == 0) Report(rel, $"{parentPath}/{name}", MissingReason.EmptyReference, raw);
        return raw;
    }

    private string? LocstringId(XElement? parent, string rel, string parentPath, string name)
    {
        var value = Text(parent, rel, parentPath, name);
        if (value == "0") Report(rel, $"{parentPath}/{name}", MissingReason.PlaceholderLocstring, value);
        return value;
    }

    /// Reference value without reporting. squad_ui_ext/race_list/race_data/ext_key is empty in nearly
    /// every squad (the default lives outside instances/), so an empty value is padding, not missing
    /// data. An element that is absent still yields null.
    private static string? RefRaw(XElement? parent, string name) =>
        Field(parent, name)?.Attribute("value")?.Value;

    /// <summary>
    /// Entity-health modifiers written inline under <paramref name="container"/>: every
    /// <c>modifiers\health_maximum_modifier</c> or <c>modifiers\received_damage_modifier</c>
    /// descendant, whether written directly in <c>modifier_apply_ext/modifiers</c> or inside an
    /// <c>action\apply_modifiers_action</c> (upgrade actions and veterancy rank squad_actions nest
    /// them, often a second level deeper inside <c>action\change_target_action</c>). Each carries its
    /// <c>float value</c> and <c>enum usage_type</c>; a modifier with no parsable value is skipped.
    /// Nothing is reported: containers without health modifiers are normal data.
    /// </summary>
    private static IReadOnlyList<HealthModifier> ExtractHealthModifiers(XElement? container)
    {
        if (container is null) return Array.Empty<HealthModifier>();
        var mods = new List<HealthModifier>();
        foreach (var modifier in container.Descendants().Where(e => e.Name.LocalName == "template_reference"))
        {
            var kind = modifier.Attribute("value")?.Value switch
            {
                "modifiers\\health_maximum_modifier" => "health_maximum",
                "modifiers\\received_damage_modifier" => "received_damage",
                _ => null,
            };
            if (kind is null) continue;
            var raw = modifier.Elements().FirstOrDefault(
                e => e.Name.LocalName == "float" && e.Attribute("name")?.Value == "value")?.Attribute("value")?.Value;
            if (raw is null || !double.TryParse(raw, CultureInfo.InvariantCulture, out var value)) continue;
            var usage = modifier.Elements().FirstOrDefault(
                e => e.Name.LocalName == "enum" && e.Attribute("name")?.Value == "usage_type")?.Attribute("value")?.Value;
            mods.Add(new HealthModifier(kind, value, usage));
        }
        return mods;
    }

    /// <summary>
    /// Effective-HP multiplier from <c>modifier_apply_ext/modifiers</c>: the product of the <c>value</c>
    /// of every <c>received_damage_modifier</c> whose <c>usage_type</c> is "multiplication" — incoming
    /// damage is scaled by that value, so effective HP is hitpoints ÷ multiplier (IS-2: 990 ÷ 0.9 = 1100).
    /// Addition modifiers cannot be expressed as a multiplier and are skipped. Files without the
    /// extension, or without such modifiers, export null; the extension is optional on entities, so
    /// its absence is not reported.
    /// </summary>
    private static double? DamageReceivedMultiplierOf(XElement? modApply)
    {
        var list = Field(modApply, "modifiers");
        if (list is null) return null;
        double? product = null;
        foreach (var modifier in list.Elements().Where(e => e.Name.LocalName == "template_reference"
                                                        && e.Attribute("value")?.Value == "modifiers\\received_damage_modifier"))
        {
            var usage = modifier.Elements().FirstOrDefault(
                e => e.Name.LocalName == "enum" && e.Attribute("name")?.Value == "usage_type")?.Attribute("value")?.Value;
            if (usage != "multiplication") continue;
            var raw = modifier.Elements().FirstOrDefault(
                e => e.Name.LocalName == "float" && e.Attribute("name")?.Value == "value")?.Attribute("value")?.Value;
            if (raw is null || !double.TryParse(raw, CultureInfo.InvariantCulture, out var value)) continue;
            product = (product ?? 1.0) * value;
        }
        return product;
    }

    /// <c>dot_type\none</c> means the weapon has no DoT: no inline fields are read and nothing is
    /// reported. An active dot_type reads its inline overrides and resolves dot_weapon in this tree.
    private DamageOverTimeData? DotData(XElement? dot, string rel)
    {
        if (dot is null) return null;
        if (ExtensionName(dot) == "none") return null;

        var dotWeapon = Reference(dot, rel, "weapon_bag/damage_over_time", "dot_weapon");
        // weapon_bag/damage_over_time/dot_spawn_actions is a <list> of action template_references
        // (e.g. action\trigger_dca_action with dca_action_name / duration / is_terrain_only children).
        var actions = Field(dot, "dot_spawn_actions");
        DotSpawnActions? spawn = null;
        if (actions is null)
        {
            Report(rel, "weapon_bag/damage_over_time/dot_spawn_actions", MissingReason.Absent);
        }
        else
        {
            var actionList = actions.Elements().Where(e => e.Name.LocalName == "template_reference").ToList();
            if (actionList.Count == 0)
            {
                Report(rel, "weapon_bag/damage_over_time/dot_spawn_actions", MissingReason.EmptyReference);
            }
            else
            {
                if (actionList.Count > 1)
                    Report(rel, "weapon_bag/damage_over_time/dot_spawn_actions", MissingReason.AmbiguousExtension, $"{actionList.Count} actions; the first is exported");
                var action = actionList[0];
                var path = "weapon_bag/damage_over_time/dot_spawn_actions/action";
                spawn = new DotSpawnActions(
                    ExtensionName(action),
                    Text(action, rel, path, "dca_action_name"),
                    Number(action, rel, path, "duration"),
                    Flag(action, rel, path, "is_terrain_only"));
            }
        }
        var table = Field(dot, "damage_distance_table");
        if (table is null)
            Report(rel, "weapon_bag/damage_over_time/damage_distance_table", MissingReason.Absent);
        var rows = table?.Elements()
            .Where(e => e.Name.LocalName == "group" && e.Attribute("name")?.Value?.StartsWith("distance_", StringComparison.Ordinal) == true)
            .Select(e =>
            {
                var name = e.Attribute("name")!.Value!;
                var path = $"weapon_bag/damage_over_time/damage_distance_table/{name}";
                return new DamageDistanceRow(name,
                    Number(e, rel, path, "final_damage_multiplier"),
                    Number(e, rel, path, "min_distance"));
            })
            .ToList() ?? new List<DamageDistanceRow>();

        return new DamageOverTimeData
        {
            DotTypeRef = dot.Attribute("value")?.Value,
            DotWeaponRef = dotWeapon,
            DotWeaponKey = string.IsNullOrEmpty(dotWeapon) ? null : KeyOf(dotWeapon!),
            DotWeaponResolved = ResolvesInTree(dotWeapon, rel, "weapon_bag/damage_over_time/dot_weapon"),
            Frequency = Number(dot, rel, "weapon_bag/damage_over_time", "damage_frequency"),
            Centre = rows.Count > 0 ? rows[0].FinalDamageMultiplier : null,
            Dots = new MinMax(
                Number(dot, rel, "weapon_bag/damage_over_time", "dots_min"),
                Number(dot, rel, "weapon_bag/damage_over_time", "dots_max")),
            Duration = new MinMax(
                Number(dot, rel, "weapon_bag/damage_over_time", "duration_min"),
                Number(dot, rel, "weapon_bag/damage_over_time", "duration_max")),
            Radius = new MinMax(
                Number(dot, rel, "weapon_bag/damage_over_time", "radius_min"),
                Number(dot, rel, "weapon_bag/damage_over_time", "radius_max")),
            RadiusScatter = Number(dot, rel, "weapon_bag/damage_over_time", "radius_scatter"),
            TargetInfoRef = Reference(Field(dot, "target_info"), rel, "weapon_bag/damage_over_time/target_info", "target_info"),
            DistanceRows = rows,
            SpawnActions = spawn,
        };
    }

    /// True when a non-empty reference points at a blueprint that exists inside instances/. Values
    /// under other roots (tables\, upgrade\, requirements\, weapon_building_damage\ from vanilla) are
    /// reported as unresolved: the engine cannot read them and no substitute is invented.
    private bool ResolvesInTree(string? reference, string rel, string xmlPath)
    {
        if (string.IsNullOrEmpty(reference)) return false; // the empty value was already reported
        var path = Path.Combine(_root, reference!.Replace('\\', '/') + ".xml");
        if (File.Exists(path)) return true;
        Report(rel, xmlPath, MissingReason.UnresolvedReference, reference);
        return false;
    }

    private MinMax MinMaxOf(XElement? parent, string rel, string path) =>
        new(Number(parent, rel, path, "min"), Number(parent, rel, path, "max"));

    private Triple TripleOf(XElement? parent, string rel, string path) =>
        new(Number(parent, rel, path, "near"), Number(parent, rel, path, "mid"), Number(parent, rel, path, "far"));

    /// Inline overrides on weapon_bag/tracking. A missing group is reported; a missing sub-field is reported individually.
    private TrackingData? TrackingOf(XElement? tracking, string rel)
    {
        if (tracking is null)
        {
            Report(rel, "weapon_bag/tracking", MissingReason.Absent);
            return null;
        }
        var normal = Field(tracking, "normal");
        if (normal is null) Report(rel, "weapon_bag/tracking/normal", MissingReason.Absent);
        var normalPath = "weapon_bag/tracking/normal";
        return new TrackingData(
            Number(tracking, rel, "weapon_bag/tracking", "fire_cone_angle"),
            Number(tracking, rel, "weapon_bag/tracking", "fire_cone_angle_vert"),
            Flag(tracking, rel, "weapon_bag/tracking", "pivot_only"),
            normal is null ? null : new TrackingCone(
                Number(normal, rel, normalPath, "max_up"),
                Number(normal, rel, normalPath, "max_down"),
                Number(normal, rel, normalPath, "max_left"),
                Number(normal, rel, normalPath, "max_right"),
                Number(normal, rel, normalPath, "speed_horizontal"),
                Number(normal, rel, normalPath, "speed_vertical")));
    }

    private IReadOnlyList<CoverRow> CoverRows(XElement bag, string rel)
    {
        var table = Field(bag, "cover_table");
        var rows = new List<CoverRow>();
        foreach (var key in CoverKeys)
        {
            var row = Field(table, key);
            if (row is null)
            {
                Report(rel, $"weapon_bag/cover_table/{key}", MissingReason.Absent);
                continue;
            }
            rows.Add(new CoverRow(
                key,
                Number(row, rel, $"weapon_bag/cover_table/{key}", "accuracy_multiplier"),
                Number(row, rel, $"weapon_bag/cover_table/{key}", "damage_multiplier")));
        }
        return rows;
    }

    /// An empty target_type_table is real data (no per-unit-type multipliers), so it is not reported as missing.
    private IReadOnlyList<TargetTypeRow> TargetTypeRows(XElement? list, string rel)
    {
        if (list is null)
        {
            Report(rel, "weapon_bag/target_type_table", MissingReason.Absent);
            return Array.Empty<TargetTypeRow>();
        }
        var rows = new List<TargetTypeRow>();
        foreach (var row in list.Elements().Where(e => e.Name.LocalName == "group"))
        {
            var multipliers = Field(row, "weapon_multipliers");
            var path = $"weapon_bag/target_type_table/{row.Attribute("name")?.Value}/weapon_multipliers";
            rows.Add(new TargetTypeRow(
                Text(row, rel, "weapon_bag/target_type_table", "unit_type"),
                Number(multipliers, rel, path, "accuracy_multiplier"),
                Number(multipliers, rel, path, "damage_multiplier"),
                Number(multipliers, rel, path, "penetration_multiplier"),
                Number(multipliers, rel, path, "suppression_multiplier")));
        }
        return rows;
    }

    private IReadOnlyList<Hardpoint> HardpointRows(XElement? combat, string rel)
    {
        var list = Field(combat, "hardpoints");
        if (list is null)
        {
            Report(rel, combat is null ? "combat_ext" : "combat_ext/hardpoints", MissingReason.Absent);
            return Array.Empty<Hardpoint>();
        }
        var slots = new List<Hardpoint>();
        foreach (var group in list.Elements().Where(e => e.Name.LocalName == "group"))
        {
            var slot = slots.Count + 1;
            var path = $"combat_ext/hardpoints[{slot}]";
            var weapons = new List<WeaponEntry>();
            var table = Field(group, "weapon_table");
            if (table is null)
            {
                Report(rel, $"{path}/weapon_table", MissingReason.Absent);
            }
            else
            {
                foreach (var entry in table.Elements().Where(e => e.Name.LocalName == "group"))
                {
                    var reference = Reference(entry, rel, $"{path}/weapon_table", "weapon");
                    weapons.Add(new WeaponEntry(reference, string.IsNullOrEmpty(reference) ? null : KeyOf(reference!), Text(entry, rel, $"{path}/weapon_table", "type")));
                }
            }
            slots.Add(new Hardpoint(slot, Number(group, rel, path, "parent_hardpoint"), weapons));
        }
        return slots;
    }

    /// Build cost from <c>cost_ext/time_cost/cost</c>. Entities without cost_ext (units that are
    /// spawned by a squad, not built) export no cost and are not reported as missing.
    private EntityCost? CostOf(XElement? costExt, string rel)
    {
        if (costExt is null) return null;
        var timeCost = Field(costExt, "time_cost");
        var group = Field(timeCost, "cost");
        return new EntityCost(
            Number(timeCost, rel, "cost_ext/time_cost", "time_seconds"),
            Number(group, rel, "cost_ext/time_cost/cost", "manpower"),
            Number(group, rel, "cost_ext/time_cost/cost", "munition"),
            Number(group, rel, "cost_ext/time_cost/cost", "fuel"));
    }

    /// Items a squad can build from <c>squad_engineer_ext/construction_groups/construction_group</c>,
    /// in file order. Squads without the extension export no groups (not reported as missing):
    /// only engineer/HQ squads have one. An empty item list inside a group is reported.
    private IReadOnlyList<ConstructionGroup> ConstructionGroupRows(XElement? groups, string rel)
    {
        if (groups is null)
        {
            Report(rel, "squad_engineer_ext/construction_groups", MissingReason.Absent);
            return Array.Empty<ConstructionGroup>();
        }
        var rows = new List<ConstructionGroup>();
        foreach (var group in groups.Elements().Where(e => e.Name.LocalName == "group"))
        {
            var path = $"squad_engineer_ext/construction_groups[{rows.Count}]";
            var menu = RefRaw(group, "construction_menu");
            var items = new List<ConstructionItem>();
            var itemList = Field(group, "construction_items");
            if (itemList is null)
            {
                Report(rel, $"{path}/construction_items", MissingReason.Absent);
            }
            else
            {
                foreach (var item in itemList.Elements().Where(e => e.Name.LocalName == "group"))
                {
                    var reference = Reference(item, rel, $"{path}/construction_items[{items.Count}]", "ebp");
                    items.Add(new ConstructionItem(reference, string.IsNullOrEmpty(reference) ? null : KeyOf(reference!),
                        Number(item, rel, $"{path}/construction_items[{items.Count}]", "ui_position")));
                }
                if (items.Count == 0) Report(rel, $"{path}/construction_items", MissingReason.EmptyString);
            }
            rows.Add(new ConstructionGroup(menu, items));
        }
        if (rows.Count == 0) Report(rel, "squad_engineer_ext/construction_groups", MissingReason.EmptyString);
        return rows;
    }

    /// Items an entity spawns from <c>spawner_ext/spawn_items</c>, in file order. Only tech
    /// buildings and transports carry spawner_ext; entities without it (or with an empty list —
    /// vehicle crews come from squad_capture_ext) export no spawns and are not reported as
    /// missing. Every filled item names a squad and leaves <c>entity</c> empty — that empty
    /// slot is padding, not a missing value — so both slots read without reporting; refs that
    /// point outside instances/ surface as anomalies through the index, not here.
    private IReadOnlyList<SpawnItem> SpawnItemRows(XElement? spawner, string rel)
    {
        var list = Field(spawner, "spawn_items");
        if (list is null) return Array.Empty<SpawnItem>();
        var rows = new List<SpawnItem>();
        foreach (var item in list.Elements().Where(e => e.Name.LocalName == "group"))
        {
            var entityRef = RefRaw(item, "entity");
            var squadRef = RefRaw(item, "squad");
            rows.Add(new SpawnItem(
                Number(item, rel, $"spawner_ext/spawn_items[{rows.Count}]", "ui_position"),
                string.IsNullOrEmpty(entityRef) ? null : entityRef,
                string.IsNullOrEmpty(entityRef) ? null : KeyOf(entityRef!),
                string.IsNullOrEmpty(squadRef) ? null : squadRef,
                string.IsNullOrEmpty(squadRef) ? null : KeyOf(squadRef!)));
        }
        return rows;
    }

    /// Padding slots in unit_type_list / squad_type_list are empty enums and are skipped, not reported.
    private IReadOnlyList<string> EnumValues(XElement? container, string rel, string path)
    {
        if (container is null)
        {
            Report(rel, path, MissingReason.Absent);
            return Array.Empty<string>();
        }
        var values = container.Elements().Where(e => e.Name.LocalName == "enum")
            .Select(e => e.Attribute("value")?.Value)
            .Where(v => !string.IsNullOrEmpty(v))
            .Select(v => v!)
            .ToList();
        if (values.Count == 0) Report(rel, path, MissingReason.EmptyString);
        return values;
    }

    private IReadOnlyList<LoadoutEntry> LoadoutRows(XElement? list, string rel)
    {
        if (list is null)
        {
            Report(rel, "squad_loadout_ext/unit_list", MissingReason.Absent);
            return Array.Empty<LoadoutEntry>();
        }
        var rows = new List<LoadoutEntry>();
        foreach (var group in list.Elements().Where(e => e.Name.LocalName == "group"))
        {
            var path = $"squad_loadout_ext/unit_list[{rows.Count}]";
            var reference = Reference(group, rel, path, "type");
            rows.Add(new LoadoutEntry(reference, string.IsNullOrEmpty(reference) ? null : KeyOf(reference!), Number(group, rel, path, "num")));
        }
        return rows;
    }

    private IReadOnlyList<RequirementEntry> RequirementRows(XElement? table, string rel)
    {
        if (table is null)
        {
            Report(rel, "squad_requirement_ext/requirement_table", MissingReason.Absent);
            return Array.Empty<RequirementEntry>();
        }
        var rows = new List<RequirementEntry>();
        foreach (var row in table.Elements().Where(e => e.Name.LocalName == "template_reference"))
        {
            var nested = row.Descendants().Where(e => e.Name.LocalName == "template_reference" && e.Attribute("name")?.Value == "requirement")
                .Select(e => e.Attribute("value")?.Value)
                .Where(v => !string.IsNullOrEmpty(v))
                .Select(v => v!)
                .ToList();
            var refs = row.Descendants().Where(e => e.Name.LocalName == "instance_reference")
                .Select(e => e.Attribute("value")?.Value)
                .Where(v => !string.IsNullOrEmpty(v))
                .Select(v => v!)
                .ToList();
            rows.Add(new RequirementEntry(row.Attribute("value")?.Value, nested, refs));
        }
        return rows;
    }

    /// Derived from the file path (sbps/races/&lt;faction&gt;/...), not from the XML. Null when the file is not under races/.
    private static string? FactionOf(string rel)
    {
        var parts = rel.Split('/');
        return parts.Length >= 3 && parts[0] == "sbps" && parts[1] == "races" ? parts[2] : null;
    }

    private void Report(string rel, string xmlPath, MissingReason reason, string? raw = null) =>
        _missing.Add(new MissingValue(rel, xmlPath, reason, raw));
}
