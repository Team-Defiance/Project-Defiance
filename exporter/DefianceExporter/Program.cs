using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CoH2.Data;

namespace DefianceExporter;

/// <summary>
/// Reads instances/weapon, instances/ebps, instances/sbps, instances/upgrade and instances/slot_item
/// and writes exporter/out/weapon.json, ebps.json, sbps.json, upgrades.json, slot_items.json and
/// index.json, plus exporter/logs/anomalies.log (regenerated every run).
/// Nothing missing is substituted: a null field is simply absent from the JSON, and every reason is
/// one line in the log (MISSING, EMPTY, AMBIGUOUS, UNRESOLVED, DOT, DUP_KEY, PARSE, UNKNOWN_ROOT).
/// </summary>
internal static class Program
{
    private static readonly string[] KnownRoots = { "weapon", "ebps", "sbps", "upgrade", "slot_item" };
    private static readonly string[] LevelOrder = { "MISSING", "EMPTY", "AMBIGUOUS", "UNRESOLVED", "DOT", "DUP_KEY", "PARSE", "UNKNOWN_ROOT" };
    private static string _instancesRoot = "";

    private sealed record Anomaly(string Level, string Root, string File, string Field, string Detail);

    /// Provenance of a squad weapon row: "base" (loadout hardpoint), "upgrade" (entity
    /// upgrade_ext grant), "veterancy" (slot_item_add from a squad_veterancy_ext rank action),
    /// "dynamic" (weapon of an add_to_squad_loadout_action entity or a squad_action_apply_ext
    /// slot item). The frontend tints the weapon card corner by source.
    private sealed record WeaponJoin(string Key, bool Resolves, string Source);

    /// Squad key → joined weapon list, built after the read pass.
    private static Dictionary<string, IReadOnlyList<WeaponJoin>> _weaponsBySquad = new(StringComparer.Ordinal);

    /// Upgrade key → whether its slot item was exported; slot item key → whether its weapon was exported.
    private static Dictionary<string, bool> _slotItemResolvedByUpgrade = new(StringComparer.Ordinal);
    private static Dictionary<string, bool> _weaponResolvedBySlotItem = new(StringComparer.Ordinal);

    /// squad key → level → hand-authored description kept from the previous sbps.json.
    private static Dictionary<string, Dictionary<int, string>> _oldDescriptions = new(StringComparer.Ordinal);

    private static int Main(string[] argv)
    {
        var repoRoot = argv.Length > 0 ? argv[0] : @"C:\Mod\Project-Defiance";
        var instancesRoot = Path.Combine(repoRoot, "instances");
        _instancesRoot = instancesRoot;
        var outDir = Path.Combine(repoRoot, "exporter", "out");
        var logDir = Path.Combine(repoRoot, "exporter", "logs");
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(logDir);

        // Hand-authored veterancy descriptions live in sbps.json itself; carry them forward so a
        // re-export never wipes text the mod author filled in.
        _oldDescriptions = LoadOldVeterancyDescriptions(Path.Combine(outDir, "sbps.json"));

        var reader = new BlueprintReader(instancesRoot);
        var anomalies = new List<Anomaly>();
        var weapons = new List<WeaponRecord>();
        var entities = new List<EntityRecord>();
        var squads = new List<SquadRecord>();
        var upgrades = new List<UpgradeRecord>();
        var slotItems = new List<SlotItemRecord>();
        var index = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var seenKeys = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int unknownFiles = 0;
        int ebpsOutOfScope = 0;

        foreach (var path in Directory.EnumerateFiles(instancesRoot, "*.xml", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(instancesRoot, path).Replace('\\', '/');
            var parts = rel.Split('/');
            var root = parts[0];

            if (!KnownRoots.Contains(root))
            {
                anomalies.Add(new Anomaly("UNKNOWN_ROOT", root, rel, "-", $"root '{root}' is not weapon/ebps/sbps/upgrade/slot_item; not exported"));
                unknownFiles++;
                continue;
            }

            try
            {
                if (root == "weapon")
                {
                    var res = reader.ReadWeapon(path);
                    if (!AddKey(anomalies, seenKeys, root, res.Record.Key, rel)) continue;
                    weapons.Add(res.Record);
                    AddIndex(index, res.Record.Key, rel, root, parts);
                    foreach (var m in res.Missing) anomalies.Add(Map(anomalies, m));
                }
                else if (root == "ebps")
                {
                    // Only race entities are exported; entities under other ebps subfolders
                    // (terrain markers, decorative props, ...) are counted but not exported.
                    if (!rel.StartsWith("ebps/races/", StringComparison.Ordinal))
                    {
                        ebpsOutOfScope++;
                        continue;
                    }
                    var res = reader.ReadEntity(path);
                    if (!AddKey(anomalies, seenKeys, root, res.Record.Key, rel)) continue;
                    entities.Add(res.Record);
                    AddIndex(index, res.Record.Key, rel, root, parts);
                    foreach (var m in res.Missing) anomalies.Add(Map(anomalies, m));
                }
                else if (root == "upgrade")
                {
                    var res = reader.ReadUpgrade(path);
                    if (!AddKey(anomalies, seenKeys, root, res.Record.Key, rel)) continue;
                    upgrades.Add(res.Record);
                    AddIndex(index, res.Record.Key, rel, root, parts);
                    foreach (var m in res.Missing) anomalies.Add(Map(anomalies, m));
                }
                else if (root == "slot_item")
                {
                    var res = reader.ReadSlotItem(path);
                    if (!AddKey(anomalies, seenKeys, root, res.Record.Key, rel)) continue;
                    slotItems.Add(res.Record);
                    AddIndex(index, res.Record.Key, rel, root, parts);
                    foreach (var m in res.Missing) anomalies.Add(Map(anomalies, m));
                }
                else
                {
                    var res = reader.ReadSquad(path);
                    if (!AddKey(anomalies, seenKeys, root, res.Record.Key, rel)) continue;
                    squads.Add(res.Record);
                    AddIndex(index, res.Record.Key, rel, root, parts);
                    foreach (var m in res.Missing) anomalies.Add(Map(anomalies, m));
                }
            }
            catch (Exception ex)
            {
                anomalies.Add(new Anomaly("PARSE", root, rel, "-", $"{ex.GetType().Name}: {ex.Message}"));
            }
        }

        // Join each squad's loadout to its exported entities and their hardpoint weapons.
        var entityByKey = new Dictionary<string, EntityRecord>(StringComparer.Ordinal);
        foreach (var e in entities) entityByKey[e.Key] = e;
        var weaponByKey = new HashSet<string>(weapons.Select(w => w.Key), StringComparer.Ordinal);
        var upgradeByKey = new Dictionary<string, UpgradeRecord>(StringComparer.Ordinal);
        foreach (var u in upgrades) upgradeByKey[u.Key] = u;
        var slotItemByKey = new Dictionary<string, SlotItemRecord>(StringComparer.Ordinal);
        foreach (var si in slotItems) slotItemByKey[si.Key] = si;
        foreach (var s in squads)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<WeaponJoin>();
            foreach (var entry in s.Loadout)
            {
                if (entry.Ref is null) continue; // the reader already reported the empty ref
                var entityKey = Basename(entry.Ref);
                if (!entityByKey.TryGetValue(entityKey, out var entity))
                {
                    anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "squad_loadout_ext/unit_list",
                        $"UnresolvedReference: loadout ref '{entry.Ref}' is not an exported ebps/races entity"));
                    continue;
                }
                foreach (var hardpoint in entity.Hardpoints)
                    foreach (var weapon in hardpoint.Weapons)
                    {
                        if (weapon.Key is null) continue; // the reader already reported the empty ref
                        if (!seen.Add(weapon.Key)) continue;
                        var resolves = weaponByKey.Contains(weapon.Key);
                        if (!resolves)
                            anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "squad_loadout_ext/unit_list",
                            $"weapon key '{weapon.Key}' (hardpoint of entity '{entityKey}') is not exported"));
                        list.Add(new WeaponJoin(weapon.Key, resolves, "base"));
                    }
                // Weapons the entity's own upgrade_ext grants (add_weapon / change_weapon, and the
                // weapon carried by a slot_item_add's slot item). A weapon the loadout already
                // carries is not listed twice.
                foreach (var upgradeWeaponKey in entity.UpgradeWeaponRefs)
                {
                    if (!seen.Add(upgradeWeaponKey)) continue; // deduplicate
                    var resolves = weaponByKey.Contains(upgradeWeaponKey);
                    if (!resolves)
                        anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "upgrade_ext/standard_upgrades",
                            $"upgrade weapon key '{upgradeWeaponKey}' (upgrade of entity '{entityKey}') is not exported"));
                    list.Add(new WeaponJoin(upgradeWeaponKey, resolves, "upgrade"));
                }
            }
            // Entities the squad adds to itself with action\add_to_squad_loadout_action (the captain's
            // guards, the grenadier squad leader, weapon-crew medics, ...). Their hardpoint weapons
            // join the squad's weapon list through the same `seen` set, so an entity already in
            // squad_loadout_ext (or a weapon both entities carry) is not listed twice. Their own
            // upgrade_ext grants are not pulled here: those upgrades are squad-level and already
            // covered by the squad's upgrade chain.
            foreach (var added in s.ActionLoadoutRefs)
            {
                var entityKey = added.EntityKey;
                if (!entityByKey.TryGetValue(entityKey, out var entity2))
                {
                    anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "actions/add_to_squad_loadout_action",
                        $"unit_type key '{entityKey}' (add_to_squad_loadout_action of squad '{s.Key}') is not an exported ebps/races entity"));
                    continue;
                }
                foreach (var hardpoint in entity2.Hardpoints)
                    foreach (var weapon in hardpoint.Weapons)
                    {
                        if (weapon.Key is null) continue; // the reader already reported the empty ref
                        if (!seen.Add(weapon.Key)) continue;
                        var resolves = weaponByKey.Contains(weapon.Key);
                        if (!resolves)
                            anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "actions/add_to_squad_loadout_action",
                            $"weapon key '{weapon.Key}' (hardpoint of added entity '{entityKey}') is not exported"));
                        list.Add(new WeaponJoin(weapon.Key, resolves, "dynamic"));
                    }
            }
            // Slot items the squad applies to itself (squad_action_apply_ext plus veterancy rank
            // actions — e.g. the Brandenburger's ZB26, the Sturm Offizier's vet-level MG42). The
            // requirements behind those actions are not modelled, so the weapon is listed like an
            // upgrade weapon; one the loadout or an entity upgrade already carries is not listed
            // twice. Rank-action grants are labelled "veterancy", apply-ext grants "dynamic".
            var vetGranted = new HashSet<string>(s.VeterancySlotItemRefs, StringComparer.Ordinal);
            foreach (var slotItemKey in s.ActionSlotItemRefs)
            {
                if (!slotItemByKey.TryGetValue(slotItemKey, out var granted))
                {
                    anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "actions/slot_item_add",
                        $"slot item key '{slotItemKey}' (slot_item_add of squad '{s.Key}') is not exported"));
                    continue;
                }
                if (granted.WeaponKey is null)
                {
                    // A slot item that carries no weapon (armour skirts, a grenade, a unit lock-out)
                    // grants nothing to shoot with; it is game data, not a dangling join.
                    anomalies.Add(new Anomaly("MISSING", "sbps", s.File, "actions/slot_item_add",
                        $"slot item '{slotItemKey}' (slot_item_add of squad '{s.Key}') grants no weapon"));
                    continue;
                }
                var grantedWeaponKey = granted.WeaponKey!;
                if (!seen.Add(grantedWeaponKey)) continue; // deduplicate
                var resolves = weaponByKey.Contains(grantedWeaponKey);
                if (!resolves)
                    anomalies.Add(new Anomaly("UNRESOLVED", "sbps", s.File, "actions/slot_item_add",
                        $"weapon key '{grantedWeaponKey}' (slot item '{slotItemKey}' of squad '{s.Key}') is not exported"));
                list.Add(new WeaponJoin(grantedWeaponKey, resolves, vetGranted.Contains(slotItemKey) ? "veterancy" : "dynamic"));
            }
            _weaponsBySquad[s.Key] = list.OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
        }

        // Join each upgrade to every slot item its slot_item_add actions grant, and each slot
        // item to its weapon, like squad loadouts. An upgrade granting several weapons at once
        // (the partisans' smg_package adds PPSh-41, MP-40 and Sten) lists all of them.
        var slotItemKeys = new HashSet<string>(slotItems.Select(s => s.Key), StringComparer.Ordinal);
        foreach (var u in upgrades)
        {
            foreach (var slotItemKey in u.SlotItemKeys)
            {
                var resolves = slotItemKeys.Contains(slotItemKey);
                _slotItemResolvedByUpgrade[slotItemKey] = resolves;
                if (!resolves)
                    anomalies.Add(new Anomaly("UNRESOLVED", "upgrade", u.File, "upgrade_bag/actions/slot_item_add",
                        $"slot item key '{slotItemKey}' is not exported"));
            }
        }
        foreach (var si in slotItems)
        {
            var resolves = si.WeaponKey is not null && weaponByKey.Contains(si.WeaponKey!);
            _weaponResolvedBySlotItem[si.Key] = resolves;
            if (si.WeaponKey is not null && !resolves)
                anomalies.Add(new Anomaly("UNRESOLVED", "slot_item", si.File, "slot_item_bag/weapon",
                    $"weapon key '{si.WeaponKey}' is not exported"));
        }

        var sorted = anomalies
            .OrderBy(a => a.Root, StringComparer.Ordinal)
            .ThenBy(a => a.File, StringComparer.Ordinal)
            .ThenBy(a => a.Field, StringComparer.Ordinal)
            .ThenBy(a => a.Level, StringComparer.Ordinal)
            .ToList();

        WriteJson(Path.Combine(outDir, "weapon.json"),
            new JsonArray(weapons.OrderBy(w => w.Key, StringComparer.Ordinal).Select(WeaponJson).Cast<JsonNode>().ToArray()));
        WriteJson(Path.Combine(outDir, "ebps.json"),
            new JsonArray(entities.OrderBy(e => e.Key, StringComparer.Ordinal).Select(EntityJson).Cast<JsonNode>().ToArray()));
        WriteJson(Path.Combine(outDir, "sbps.json"),
            new JsonArray(squads.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => SquadJson(s, entityByKey, upgradeByKey)).Cast<JsonNode>().ToArray()));
        WriteJson(Path.Combine(outDir, "upgrades.json"),
            new JsonArray(upgrades.OrderBy(u => u.Key, StringComparer.Ordinal).Select(UpgradeJson).Cast<JsonNode>().ToArray()));
        WriteJson(Path.Combine(outDir, "slot_items.json"),
            new JsonArray(slotItems.OrderBy(s => s.Key, StringComparer.Ordinal).Select(SlotItemJson).Cast<JsonNode>().ToArray()));

        var indexNode = new JsonObject();
        foreach (var kv in index.OrderBy(k => k.Key, StringComparer.Ordinal)) indexNode[kv.Key] = kv.Value;
        WriteJson(Path.Combine(outDir, "index.json"), indexNode);

        var sb = new StringBuilder();
        sb.AppendLine("# Defiance anomaly log - written by DefianceExporter, regenerated on every run.");
        sb.AppendLine("# Nothing reported here is substituted: the exported JSON leaves those fields absent.");
        foreach (var a in sorted)
            sb.AppendLine($"{a.Level} | {a.Root} | {a.File} | {a.Field} | {a.Detail}");
        sb.AppendLine();
        sb.AppendLine($"# files exported: weapon={weapons.Count} ebps={entities.Count} sbps={squads.Count} upgrades={upgrades.Count} slot_items={slotItems.Count}; files under other roots not exported: {unknownFiles}; ebps files outside ebps/races skipped: {ebpsOutOfScope}");
        var totals = LevelOrder.Select(l => $"{l}={sorted.Count(a => a.Level == l)}");
        sb.AppendLine($"# anomaly totals: {string.Join(" ", totals)} total={sorted.Count}");
        File.WriteAllText(Path.Combine(logDir, "anomalies.log"), sb.ToString());

        Console.WriteLine($"exported weapon={weapons.Count} ebps={entities.Count} sbps={squads.Count} upgrades={upgrades.Count} slot_items={slotItems.Count} index={index.Count} anomalies={sorted.Count}");
        return 0;
    }

    private static bool AddKey(List<Anomaly> anomalies, Dictionary<string, HashSet<string>> seenKeys, string root, string key, string rel)
    {
        if (!seenKeys.TryGetValue(root, out var set))
        {
            set = new HashSet<string>(StringComparer.Ordinal);
            seenKeys[root] = set;
        }
        if (!set.Add(key))
        {
            anomalies.Add(new Anomaly("DUP_KEY", root, rel, key, "duplicate key in this root; the first file (ordinal order) is exported"));
            return false;
        }
        return true;
    }

    private static void AddIndex(Dictionary<string, JsonObject> index, string key, string rel, string root, string[] parts)
    {
        // Categories come from the instances/ folder path: weapon/<faction>/<category>/..., ebps/races/<faction>/<category>/..., sbps/races/<faction>/<category>/..., upgrade/<faction>/<category>/..., slot_item/<faction>/<category>/...
        bool flatLayout = root == "weapon" || root == "upgrade" || root == "slot_item";
        string? faction = flatLayout ? (parts.Length > 1 ? parts[1] : null) : (parts.Length > 2 ? parts[2] : null);
        string? category = flatLayout ? (parts.Length > 2 ? parts[2] : null) : (parts.Length > 3 ? parts[3] : null);
        var entry = new JsonObject { ["file"] = rel, ["root"] = root };
        if (faction != null) entry["faction"] = faction;
        if (category != null) entry["category"] = category;
        index[key] = entry;
    }

    private static Anomaly Map(List<Anomaly> anomalies, MissingValue m)
    {
        var root = m.File.Split('/')[0];
        string level;
        switch (m.Reason)
        {
            case MissingReason.Absent:
            case MissingReason.EmptyValue:
            case MissingReason.Unparsable:
                level = "MISSING";
                break;
            case MissingReason.EmptyString:
            case MissingReason.EmptyReference:
            case MissingReason.PlaceholderLocstring:
                level = "EMPTY";
                break;
            case MissingReason.AmbiguousExtension:
                level = "AMBIGUOUS";
                break;
            default:
                level = m.XmlPath.EndsWith("dot_weapon", StringComparison.Ordinal) ? "DOT" : "UNRESOLVED";
                break;
        }
        var detail = m.Raw is { Length: > 0 } ? $"{m.Reason}: {m.Raw}" : m.Reason.ToString();
        return new Anomaly(level, root, m.File, m.XmlPath, detail);
    }

    private static void WriteJson(string path, JsonNode node)
    {
        using var fs = File.Create(path);
        using var writer = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true });
        node.WriteTo(writer);
    }

    private static JsonNode? Num(double? v) => v.HasValue ? JsonValue.Create(v.Value) : null;
    private static JsonNode? Flag(bool? v) => v.HasValue ? JsonValue.Create(v.Value) : null;
    private static JsonNode? Str(string? v) => v is null ? null : JsonValue.Create(v);

    private static void Put(JsonObject o, string name, JsonNode? v)
    {
        if (v is not null) o[name] = v;
    }

    private static JsonObject? MinMaxJson(MinMax m)
    {
        var o = new JsonObject();
        Put(o, "min", Num(m.Min));
        Put(o, "max", Num(m.Max));
        return o.Count > 0 ? o : null;
    }

    private static JsonObject? TripleJson(Triple t)
    {
        var o = new JsonObject();
        Put(o, "near", Num(t.Near));
        Put(o, "mid", Num(t.Mid));
        Put(o, "far", Num(t.Far));
        return o.Count > 0 ? o : null;
    }

    private static JsonObject RefJson(string? refValue, string? key, bool resolves)
    {
        var o = new JsonObject();
        if (refValue is null) return o;
        o["ref"] = refValue;
        Put(o, "key", Str(key));
        o["resolves"] = JsonValue.Create(resolves);
        return o;
    }

    private static JsonArray CoverJson(IReadOnlyList<CoverRow> rows)
        => new JsonArray(rows.Select(r =>
        {
            var o = new JsonObject { ["key"] = r.Key };
            Put(o, "accuracy_multiplier", Num(r.AccuracyMultiplier));
            Put(o, "damage_multiplier", Num(r.DamageMultiplier));
            return (JsonNode)o;
        }).ToArray());

    private static JsonArray TargetTypesJson(IReadOnlyList<TargetTypeRow> rows)
        => new JsonArray(rows.Select(r =>
        {
            var o = new JsonObject();
            Put(o, "unit_type", Str(r.UnitType));
            var m = new JsonObject();
            Put(m, "accuracy_multiplier", Num(r.AccuracyMultiplier));
            Put(m, "damage_multiplier", Num(r.DamageMultiplier));
            Put(m, "penetration_multiplier", Num(r.PenetrationMultiplier));
            if (m.Count > 0) o["weapon_multipliers"] = m;
            return (JsonNode)o;
        }).ToArray());

    private static JsonObject? TrackingJson(TrackingData? t)
    {
        if (t is null) return null;
        var o = new JsonObject();
        Put(o, "fire_cone_angle", Num(t.FireConeAngle));
        Put(o, "fire_cone_angle_vert", Num(t.FireConeAngleVert));
        Put(o, "pivot_only", Flag(t.PivotOnly));
        if (t.Normal is not null)
        {
            var n = new JsonObject();
            Put(n, "max_up", Num(t.Normal.MaxUp));
            Put(n, "max_down", Num(t.Normal.MaxDown));
            Put(n, "max_left", Num(t.Normal.MaxLeft));
            Put(n, "max_right", Num(t.Normal.MaxRight));
            Put(n, "speed_horizontal", Num(t.Normal.SpeedHorizontal));
            Put(n, "speed_vertical", Num(t.Normal.SpeedVertical));
            if (n.Count > 0) o["normal"] = n;
        }
        return o.Count > 0 ? o : null;
    }

    private static JsonObject? DotJson(DamageOverTimeData d)
    {
        var o = new JsonObject();
        Put(o, "dot_type_ref", Str(d.DotTypeRef));
        Put(o, "dot_weapon", Str(d.DotWeaponRef));
        Put(o, "dot_weapon_resolved", JsonValue.Create(d.DotWeaponResolved));
        Put(o, "frequency", Num(d.Frequency));
        Put(o, "centre", Num(d.Centre));
        Put(o, "dots", MinMaxJson(d.Dots));
        Put(o, "duration", MinMaxJson(d.Duration));
        Put(o, "radius", MinMaxJson(d.Radius));
        Put(o, "radius_scatter", Num(d.RadiusScatter));
        Put(o, "target_info", Str(d.TargetInfoRef));
        if (d.SpawnActions is not null)
        {
            var s = new JsonObject();
            Put(s, "trigger", Str(d.SpawnActions.Trigger));
            Put(s, "dca_action_name", Str(d.SpawnActions.DcaActionName));
            Put(s, "duration", Num(d.SpawnActions.Duration));
            Put(s, "is_terrain_only", Flag(d.SpawnActions.IsTerrainOnly));
            if (s.Count > 0) o["spawn_actions"] = s;
        }
        if (d.DistanceRows.Count > 0)
        {
            var rows = new JsonArray(d.DistanceRows.Select(r =>
            {
                var g = new JsonObject { ["name"] = r.Name };
                Put(g, "final_damage_multiplier", Num(r.FinalDamageMultiplier));
                Put(g, "min_distance", Num(r.MinDistance));
                return (JsonNode)g;
            }).ToArray());
            o["distance_rows"] = rows;
        }
        return o;
    }

    private static JsonObject WeaponJson(WeaponRecord w)
    {
        var o = new JsonObject { ["key"] = w.Key, ["file"] = w.File };
        Put(o, "name", Str(w.Label));
        Put(o, "locstring_id", Str(w.LocstringId));
        Put(o, "weapon_type", Str(w.WeaponType));
        Put(o, "pbgid", Num(w.PbgId));

        var range = new JsonObject();
        Put(range, "min", Num(w.RangeMin));
        Put(range, "max", Num(w.RangeMax));
        var dist = TripleJson(w.Distance);
        if (dist is not null) range["distance"] = dist;
        if (range.Count > 0) o["range"] = range;

        Put(o, "damage", MinMaxJson(w.Damage));
        Put(o, "accuracy", TripleJson(w.Accuracy));
        Put(o, "penetration", TripleJson(w.Penetration));
        var cooldown = new JsonObject();
        Put(cooldown, "duration", MinMaxJson(w.CooldownDuration));
        Put(cooldown, "duration_multiplier", TripleJson(w.CooldownDurationMultiplier));
        if (cooldown.Count > 0) o["cooldown"] = cooldown;

        var reload = new JsonObject();
        Put(reload, "duration", MinMaxJson(w.ReloadDuration));
        Put(reload, "duration_multiplier", TripleJson(w.ReloadDurationMultiplier));
        Put(reload, "frequency", MinMaxJson(w.ReloadFrequency));
        if (reload.Count > 0) o["reload"] = reload;

        var burst = new JsonObject();
        Put(burst, "can_burst", Flag(w.CanBurst));
        Put(burst, "duration", MinMaxJson(w.BurstDuration));
        Put(burst, "rate_of_fire", MinMaxJson(w.BurstRateOfFire));
        Put(burst, "duration_multiplier", TripleJson(w.BurstDurationMultiplier));
        Put(burst, "rate_of_fire_multiplier", TripleJson(w.BurstRateOfFireMultiplier));
        if (burst.Count > 0) o["burst"] = burst;

        var aim = new JsonObject();
        Put(aim, "fire_aim_time", MinMaxJson(w.FireAimTime));
        Put(aim, "ready_aim_time", MinMaxJson(w.ReadyAimTime));
        Put(aim, "aim_time_multiplier", TripleJson(w.AimTimeMultiplier));
        if (aim.Count > 0) o["aim"] = aim;

        var fire = new JsonObject();
        Put(fire, "wind_up", Num(w.WindUp));
        Put(fire, "wind_down", Num(w.WindDown));
        if (fire.Count > 0) o["fire"] = fire;

        var moving = new JsonObject();
        Put(moving, "accuracy_multiplier", Num(w.MovingAccuracyMultiplier));
        Put(moving, "cooldown_multiplier", Num(w.MovingCooldownMultiplier));
        Put(moving, "burst_multiplier", Num(w.MovingBurstMultiplier));
        Put(moving, "disable_moving_firing", Flag(w.DisableMovingFiring));
        if (moving.Count > 0) o["moving"] = moving;

        var defl = new JsonObject();
        Put(defl, "has_deflection_damage", Flag(w.HasDeflectionDamage));
        Put(defl, "deflection_damage_multiplier", Num(w.DeflectionDamageMultiplier));
        if (defl.Count > 0) o["deflection"] = defl;

        var behaviour = new JsonObject();
        Put(behaviour, "enable_auto_target_search", Flag(w.AutoTargetSearch));
        if (behaviour.Count > 0) o["behaviour"] = behaviour;

        var area = new JsonObject();
        var info = new JsonObject();
        Put(info, "radius", Num(w.AreaRadius));
        if (info.Count > 0) area["area_info"] = info;
        Put(area, "distance", TripleJson(w.AreaDistance));
        Put(area, "damage", TripleJson(w.AreaDamage));
        Put(area, "aoe_penetration", TripleJson(w.AoEPenetration));
        Put(area, "aoe_penetration_ref", Str(w.AoEPenetrationRef));
        Put(area, "has_friendly_fire", Flag(w.HasFriendlyFire));
        Put(area, "damage_friendly", TripleJson(w.AreaDamageFriendly));
        if (area.Count > 0) o["area_effect"] = area;

        var scatter = new JsonObject();
        Put(scatter, "angle_scatter", Num(w.ScatterAngle));
        Put(scatter, "distance_scatter_ratio", Num(w.ScatterDistanceRatio));
        Put(scatter, "distance_scatter_max", Num(w.ScatterDistanceMax));
        Put(scatter, "distance_scatter_offset", Num(w.ScatterDistanceOffset));
        Put(scatter, "fow_angle_multiplier", Num(w.FowAngleMultiplier));
        Put(scatter, "fow_distance_multiplier", Num(w.FowDistanceMultiplier));
        if (scatter.Count > 0) o["scatter"] = scatter;

        Put(o, "tracking", TrackingJson(w.Tracking));
        o["cover"] = CoverJson(w.Cover);
        o["target_type_table"] = TargetTypesJson(w.TargetTypes);
        Put(o, "damage_over_time_ref", Str(w.DamageOverTimeRef));
        if (w.DamageOverTime is not null) o["dot"] = DotJson(w.DamageOverTime);
        if (w.HasProjectile)
            o["projectile"] = RefJson(w.ProjectileRef, w.ProjectileKey, Resolves(w.ProjectileKey));
        if (w.WeaponBuildingDamageRef is not null)
            o["weapon_building_damage"] = RefJson(w.WeaponBuildingDamageRef, w.WeaponBuildingDamageKey, Resolves(w.WeaponBuildingDamageKey));
        return o;
    }

    // A reference resolves when the target blueprint exists inside instances/ (same rule as the reader).
    private static bool Resolves(string? key) => key is not null && File.Exists(Path.Combine(_instancesRoot, key + ".xml"));

    private static JsonObject EntityJson(EntityRecord e)
    {
        var parts = e.File.Split('/');
        var o = new JsonObject { ["key"] = e.Key, ["file"] = e.File };
        Put(o, "locstring_id", Str(e.ScreenNameId));
        Put(o, "help_text_id", Str(e.HelpTextId));
        Put(o, "pbgid", Num(e.PbgId));
        if (parts.Length > 2) o["race"] = parts[2];
        Put(o, "precise_size", Num(e.PreciseSize));

        var stats = new JsonObject();
        Put(stats, "hitpoints", Num(e.Hitpoints));
        Put(stats, "armor", Num(e.Armor));
        Put(stats, "rear_armor", Num(e.RearArmor));
        Put(stats, "damage_received_multiplier", Num(e.DamageReceivedMultiplier));
        Put(stats, "camo_detection_radius", Num(e.CamoDetectionRadius));
        Put(stats, "target_size", Num(e.TargetSize));
        Put(stats, "sight", Num(e.SightOuterRadius));
        Put(stats, "speed_max", Num(e.SpeedMax));
        Put(stats, "acceleration", Num(e.Acceleration));
        Put(stats, "rotation_rate_stand", Num(e.RotationRateStand));
        Put(stats, "personnel_pop", Num(e.PersonnelPop));
        Put(stats, "vehicle_pop", Num(e.VehiclePop));
        Put(stats, "medic_pop", Num(e.MedicPop));
        if (e.UnitTypes.Count > 0)
            stats["unit_types"] = new JsonArray(e.UnitTypes.Select(t => (JsonNode)JsonValue.Create(t)).ToArray());
        if (stats.Count > 0) o["stats"] = stats;

        if (e.Cost is not null)
        {
            var c = new JsonObject();
            Put(c, "time_seconds", Num(e.Cost.TimeSeconds));
            Put(c, "manpower", Num(e.Cost.Manpower));
            Put(c, "munitions", Num(e.Cost.Munition));
            Put(c, "fuel", Num(e.Cost.Fuel));
            o["cost"] = c;
        }

        if (e.Hardpoints.Count > 0)
        {
            var hps = new JsonArray(e.Hardpoints.Select(hp =>
            {
                var h = new JsonObject { ["slot"] = JsonValue.Create(hp.Slot) };
                Put(h, "parent_hardpoint", Num(hp.ParentHardpoint));
                if (hp.Weapons.Count > 0)
                {
                    var ws = new JsonArray(hp.Weapons.Select(w =>
                    {
                        var we = new JsonObject();
                        Put(we, "ref", Str(w.Ref));
                        Put(we, "key", Str(w.Key));
                        Put(we, "type", Str(w.Type));
                        return (JsonNode)we;
                    }).ToArray());
                    h["weapons"] = ws;
                }
                return (JsonNode)h;
            }).ToArray());
            o["hardpoints"] = hps;
        }

        if (e.Spawns.Count > 0)
        {
            var items = new JsonArray(e.Spawns.Select(x =>
            {
                var g = new JsonObject();
                Put(g, "ui_position", Num(x.UiPosition));
                Put(g, "entity_ref", Str(x.EntityRef));
                Put(g, "entity_key", Str(x.EntityKey));
                Put(g, "squad_ref", Str(x.SquadRef));
                Put(g, "squad_key", Str(x.SquadKey));
                return (JsonNode)g;
            }).ToArray());
            o["spawner"] = new JsonObject { ["spawn_items"] = items };
        }

        // The entity's own upgrade_ext: which upgrades it offers and which weapons they grant.
        if (e.UpgradeRefs.Count > 0)
            o["upgrade_refs"] = new JsonArray(e.UpgradeRefs.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
        if (e.UpgradeWeaponRefs.Count > 0)
            o["upgrade_weapon_refs"] = new JsonArray(e.UpgradeWeaponRefs.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());

        var exts = new JsonArray(e.Extensions.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
        o["extensions"] = exts;
        if (e.TeamWeaponUserExtension) o["team_weapon_user_ext"] = JsonValue.Create(true);
        if (e.TeamWeaponExtension) o["team_weapon_ext"] = JsonValue.Create(true);
        return o;
    }

    private static JsonObject SquadJson(SquadRecord s, Dictionary<string, EntityRecord> entityByKey, Dictionary<string, UpgradeRecord> upgradeByKey)
    {
        var o = new JsonObject { ["key"] = s.Key, ["file"] = s.File };
        Put(o, "faction", Str(s.Faction));
        Put(o, "pbgid", Num(s.PbgId));
        Put(o, "screen_name", Str(s.ScreenNameId));
        Put(o, "personnel_pop", Num(s.PersonnelPop));
        Put(o, "capture_rate_multiplier", Num(s.CaptureRateMultiplier));
        Put(o, "revert_rate_multiplier", Num(s.RevertRateMultiplier));
        Put(o, "num_slots", Num(s.NumSlots));
        Put(o, "default_stance_name", Str(s.DefaultStance));

        if (s.RaceData.Count > 0)
        {
            var rd = new JsonArray(s.RaceData.Select(r =>
            {
                var g = new JsonObject();
                Put(g, "ext_key", Str(r.ExtKey));   // "" kept: the default lives outside instances/
                Put(g, "screen_name_id", Str(r.ScreenNameId));
                return (JsonNode)g;
            }).ToArray());
            o["race_data"] = rd;
        }

        if (s.Loadout.Count > 0)
        {
            var ld = new JsonArray(s.Loadout.Select(l =>
            {
                var g = new JsonObject();
                Put(g, "type_ref", Str(l.Ref));
                Put(g, "num", Num(l.Num));
                return (JsonNode)g;
            }).ToArray());
            o["loadout"] = ld;
        }

        if (s.SquadTypes.Count > 0)
            o["squad_type"] = new JsonArray(s.SquadTypes.Select(t => (JsonNode)JsonValue.Create(t)).ToArray());

        if (s.Requirements.Count > 0)
        {
            var rq = new JsonArray(s.Requirements.Select(r =>
            {
                var g = new JsonObject();
                Put(g, "kind", Str(r.Kind));
                g["nested_kinds"] = new JsonArray(r.NestedKinds.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
                g["refs"] = new JsonArray(r.Refs.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
                return (JsonNode)g;
            }).ToArray());
            o["requirement_table"] = rq;
        }

        if (s.UpgradeRefs.Count > 0)
            o["upgrade_refs"] = new JsonArray(s.UpgradeRefs.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());

        if (s.Upgrades.Count > 0)
            o["upgrades"] = new JsonArray(s.Upgrades.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());

        // Debug: slot items this squad grants itself through its own action lists; the weapons
        // derived from them are already in "weapons".
        if (s.ActionSlotItemRefs.Count > 0)
            o["action_slot_items"] = new JsonArray(s.ActionSlotItemRefs.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());

        // Entities this squad adds to itself through add_to_squad_loadout_action, with the total
        // count per entity; their weapons are already in "weapons", and the frontend renders
        // their HP bars separately.
        if (s.ActionLoadoutRefs.Count > 0)
            o["dynamic_loadout"] = new JsonArray(s.ActionLoadoutRefs.Select(d =>
            {
                var dyn = new JsonObject();
                dyn["key"] = JsonValue.Create(d.EntityKey);
                dyn["count"] = JsonValue.Create(d.Count);
                return (JsonNode)dyn;
            }).ToArray());

        // EHP potential: base_hp is the raw hitpoints of every entity in the squad (loadout +
        // self-added), max_bonus_ehp the extra effective HP the strongest modifiers can add on
        // top — the entity's own modifier_apply_ext values always apply, while entity upgrades
        // and veterancy rank actions each contribute only their best modifier (highest
        // health_maximum, lowest received_damage), since a squad holds one upgrade set and one
        // rank at a time. The two 17-pounder gun entities the frontend excludes from its HP bars
        // are excluded here too, so the exported totals match the rendered bars. Squads whose
        // entities export no hitpoints carry neither field. has_damage_modifier records whether a
        // received_damage_modifier applies anywhere (defaults, upgrades, veterancy), so the
        // frontend labels the pool as EHP only then and plain HP otherwise.
        double baseHp = 0, bonusEhp = 0;
        bool hasDamage = false;
        var vetMods = s.VeterancyRanks.SelectMany(r => r.HealthModifiers).ToList();
        foreach (var (entityKey, num) in SquadEntityCounts(s))
        {
            if (HpIgnoredEntities.Contains(entityKey)) continue;
            if (!entityByKey.TryGetValue(entityKey, out var entity)) continue; // unresolved loadout: already reported in the join
            var hp = entity.Hitpoints;
            if (hp is null || hp.Value <= 0) continue;
            baseHp += num * hp.Value;
            var upgradeMods = entity.UpgradeRefs
                .SelectMany(u => upgradeByKey.TryGetValue(u, out var up) ? up.HealthModifiers : Array.Empty<HealthModifier>());
            var upBest = BestHealthMods(upgradeMods);
            var vetBest = BestHealthMods(vetMods);
            bonusEhp += num * MaxBonusEhp(hp.Value, entity.HealthModifiers, upBest, vetBest);
            hasDamage |= entity.HealthModifiers.Any(m => m.Kind == "received_damage")
                || upBest.Damage is not null || vetBest.Damage is not null;
        }
        if (baseHp > 0)
        {
            Put(o, "base_hp", Num(Math.Round(baseHp, 1)));
            Put(o, "max_bonus_ehp", Num(Math.Round(bonusEhp, 1)));
            if (hasDamage) o["has_damage_modifier"] = JsonValue.Create(true);
        }

        if (s.ConstructionGroups.Count > 0)
        {
            var cg = new JsonArray(s.ConstructionGroups.Select(g =>
            {
                var o2 = new JsonObject();
                Put(o2, "construction_menu", Str(g.Menu));
                o2["items"] = new JsonArray(g.Items.Select(i =>
                {
                    var it = new JsonObject();
                    Put(it, "ebp", Str(i.EbpKey));
                    Put(it, "ebp_ref", Str(i.EbpRef));
                    Put(it, "ui_position", Num(i.UiPosition));
                    return (JsonNode)it;
                }).ToArray());
                return (JsonNode)o2;
            }).ToArray());
            o["construction_groups"] = cg;
        }

        if (s.Veterancy is not null)
        {
            var v = new JsonObject();
            Put(v, "multiplier_pct_self", Num(s.Veterancy.MultiplierPctSelf));
            Put(v, "multiplier_pct_share", Num(s.Veterancy.MultiplierPctShare));
            Put(v, "radius", Num(s.Veterancy.Radius));
            Put(v, "shared_veterancy_type", Str(s.Veterancy.SharedVeterancyType));
            if (v.Count > 0) o["shared_veterancy"] = v;
        }

        if (s.TeamWeaponExtension) o["squad_team_weapon_ext"] = JsonValue.Create(true);

        if (_weaponsBySquad.TryGetValue(s.Key, out var joins) && joins.Count > 0)
        {
            o["weapons"] = new JsonArray(joins.Select(x =>
            {
                var w = new JsonObject
                {
                    ["key"] = JsonValue.Create(x.Key),
                    ["resolves"] = JsonValue.Create(x.Resolves),
                };
                if (x.Source != "base") w["upgrade"] = JsonValue.Create(true);
                w["source"] = JsonValue.Create(x.Source);
                return (JsonNode)w;
            }).ToArray());
        }

        // Only the level list is exported: rank effects live in the squad's actions and cannot be
        // derived from XML, so the website shows a hand-authored description slot per level.
        if (s.VeterancyRanks.Count > 0)
        {
            _oldDescriptions.TryGetValue(s.Key, out var kept);
            o["veterancy"] = new JsonObject
            {
                ["levels"] = new JsonArray(s.VeterancyRanks.Select(r => (JsonNode)new JsonObject
                {
                    ["level"] = JsonValue.Create(r.Level),
                    ["xp"] = r.Xp.HasValue ? JsonValue.Create(r.Xp.Value) : JsonValue.Create((object?)null),
                    ["description"] = JsonValue.Create(kept is not null && kept.TryGetValue(r.Level, out var desc) ? desc : ""),
                }).ToArray()),
            };
        }

        o["extensions"] = new JsonArray(s.Extensions.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
        return o;
    }

    /// Entities whose HP the frontend bars exclude (the 17-pounder gun entities render no bar);
    /// the exported base_hp/max_bonus_ehp skip them so totals match the bars.
    private static readonly HashSet<string> HpIgnoredEntities = new(StringComparer.Ordinal)
    {
        "normal_brit_17_pounder_gun_defiance",
        "special_brit_17_pounder_gun_defiance",
    };

    /// Loadout entries and self-added entities as (entity key, count); loadout num defaults to 1.
    private static IEnumerable<(string EntityKey, double Num)> SquadEntityCounts(SquadRecord s)
    {
        foreach (var entry in s.Loadout)
            if (entry.Key is not null)
                yield return (entry.Key, entry.Num ?? 1.0);
        foreach (var d in s.ActionLoadoutRefs)
            yield return (d.EntityKey, d.Count);
    }

    /// The strongest health modifiers a squad can hold at once from one modifier pool: the highest
    /// health_maximum value and the lowest received_damage value (lower means less incoming damage).
    private static (HealthModifier? Health, HealthModifier? Damage) BestHealthMods(IEnumerable<HealthModifier> pool)
    {
        HealthModifier? health = null, damage = null;
        foreach (var m in pool)
        {
            if (m.Kind == "health_maximum")
            {
                if (health is null || m.Value > health.Value) health = m;
            }
            else if (damage is null || m.Value < damage.Value) damage = m;
        }
        return (health, damage);
    }

    /// Extra effective HP above the entity's frontend effective total (hitpoints ÷ its own
    /// received_damage multiplier) at maximum modifiers. Health_maximum is applied before
    /// received_damage: additions raise the HP ceiling, multiplications scale it;
    /// received_damage multiplications scale incoming damage (effective HP = maxHp ÷ multiplier),
    /// additions scale it by 1 + value. The entity's own received_damage multiplier is excluded
    /// from the bonus — the frontend already divides the base HP by it, so counting it in the
    /// bonus too (base/damage − base) would double it (the IS-2 bug: 990/0.9=1100 shown as 1210).
    /// Returns 0 when the best configuration is not an upgrade.
    private static double MaxBonusEhp(double baseHp, IReadOnlyList<HealthModifier> defaults,
        (HealthModifier? Health, HealthModifier? Damage) upgrade, (HealthModifier? Health, HealthModifier? Damage) veterancy)
    {
        var healthMods = defaults.Where(m => m.Kind == "health_maximum").ToList();
        if (upgrade.Health is not null) healthMods.Add(upgrade.Health);
        if (veterancy.Health is not null) healthMods.Add(veterancy.Health);

        double defaultDamageMultiplier = 1.0, damageMultiplier = 1.0;
        foreach (var m in defaults.Where(m => m.Kind == "received_damage"))
            defaultDamageMultiplier *= m.UsageType == "multiplication" ? m.Value : 1.0 + m.Value;
        damageMultiplier = defaultDamageMultiplier;
        foreach (var m in new[] { upgrade.Damage, veterancy.Damage })
            if (m is not null)
                damageMultiplier *= m.UsageType == "multiplication" ? m.Value : 1.0 + m.Value;

        double maxHp = baseHp;
        foreach (var m in healthMods)
            maxHp = m.UsageType == "multiplication" ? maxHp * m.Value : maxHp + m.Value;
        if (damageMultiplier <= 0 || defaultDamageMultiplier <= 0) return 0;
        var bonus = maxHp / damageMultiplier - baseHp / defaultDamageMultiplier;
        return bonus > 0 ? bonus : 0;
    }

    private static JsonObject UpgradeJson(UpgradeRecord u)
    {
        var o = new JsonObject { ["key"] = u.Key, ["file"] = u.File };
        Put(o, "screen_name", Str(u.ScreenNameId));
        if (u.Cost is not null)
        {
            var c = new JsonObject();
            Put(c, "time_seconds", Num(u.Cost.TimeSeconds));
            Put(c, "manpower", Num(u.Cost.Manpower));
            Put(c, "munition", Num(u.Cost.Munition));
            Put(c, "fuel", Num(u.Cost.Fuel));
            if (c.Count > 0) o["cost"] = c;
        }
        Put(o, "action_type", Str(u.ActionType));
        if (u.SlotItemRefs.Count > 0)
        {
            var items = new JsonArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var slotItemRef in u.SlotItemRefs)
            {
                var slotItemKey = Basename(slotItemRef);
                if (!seen.Add(slotItemKey)) continue;
                items.Add(RefJson(slotItemRef, slotItemKey,
                    _slotItemResolvedByUpgrade.TryGetValue(slotItemKey, out var resolves) && resolves));
            }
            o["slot_items"] = items;
        }
        return o;
    }

    private static JsonObject SlotItemJson(SlotItemRecord s)
    {
        var o = new JsonObject { ["key"] = s.Key, ["file"] = s.File };
        Put(o, "screen_name", Str(s.ScreenNameId));
        Put(o, "help_text", Str(s.HelpTextId));
        Put(o, "icon", Str(s.Icon));
        if (s.WeaponKey is not null)
            o["weapon"] = RefJson(s.WeaponRef, s.WeaponKey,
                _weaponResolvedBySlotItem.TryGetValue(s.Key, out var resolves) && resolves);
        return o;
    }

    private static string Basename(string refValue)
    {
        var last = refValue.Split('\\').Last();
        return last.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? last[..^4] : last;
    }

    /// Read hand-authored veterancy descriptions from the previous sbps.json export, if present.
    private static Dictionary<string, Dictionary<int, string>> LoadOldVeterancyDescriptions(string path)
    {
        var result = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
        if (!File.Exists(path)) return result;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var squad in doc.RootElement.EnumerateArray())
            {
                if (!squad.TryGetProperty("key", out var keyEl) || keyEl.ValueKind != JsonValueKind.String) continue;
                if (!squad.TryGetProperty("veterancy", out var vet) || !vet.TryGetProperty("levels", out var levels)) continue;
                var perLevel = new Dictionary<int, string>();
                foreach (var level in levels.EnumerateArray())
                {
                    if (!level.TryGetProperty("level", out var lvlEl) || lvlEl.ValueKind != JsonValueKind.Number) continue;
                    if (!level.TryGetProperty("description", out var descEl) || descEl.ValueKind != JsonValueKind.String) continue;
                    var text = descEl.GetString();
                    if (!string.IsNullOrEmpty(text)) perLevel[lvlEl.GetInt32()] = text;
                }
                if (perLevel.Count > 0) result[keyEl.GetString()!] = perLevel;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"previous sbps.json could not be read for description carry-forward: {ex.Message}");
        }
        return result;
    }
}
