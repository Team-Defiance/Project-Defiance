using System.Linq;
using System.Text.Json;
using CoH2.Dps;

namespace DefianceFrontend.Client.Services;

/// <summary>One exporter weapon, adapted to the engine's input shape (mirrors WebTemplate/js/data.js).</summary>
public sealed class WeaponEntry
{
    public required string Key { get; init; }
    public string? Name { get; init; }
    public string? WeaponType { get; init; }
    public string? File { get; init; }
    public WeaponData Data { get; init; } = new();
    /// <summary>True when weapon_bag/behaviour/enable_auto_target_search is set: the weapon picks targets on its own (auto fire).</summary>
    public bool AutoFire { get; init; }
    /// <summary>Full exporter weapon object; display-only (tracking wedge, scatter geometry).</summary>
    public JsonElement Raw { get; init; }
    /// <summary>Raw exporter dot block, for display only; null when the weapon has no dot.</summary>
    public JsonElement? DotInfo { get; init; }
    /// <summary>True when a required field is absent, so no DPS curve is claimed for this weapon.</summary>
    public bool Incomplete { get; init; }
    /// <summary>True when a dot exists but its penetration extras are not authored yet.</summary>
    public bool DotUnknown { get; init; }
    public string? Description { get; init; }
}

/// <summary>One sbps squad blueprint, as shown in unit lists.</summary>
public sealed class SquadEntry
{
    public required string Key { get; init; }
    public string? Faction { get; init; }
    public string? File { get; init; }
    public string? ScreenName { get; init; }
    public double? PersonnelPop { get; init; }
    /// <summary>
    /// Population the squad costs: its own personnel_pop (squad_population_ext) plus the
    /// personnel_pop of every entity in its loadout (population_ext) times how many of them it
    /// carries. A riflemen squad reads 2 + 5×1 = 7. Null when neither carries a value.
    /// </summary>
    public double? PopulationCost { get; init; }
    public double? NumSlots { get; init; }
    public IReadOnlyList<string> SquadTypes { get; init; } = [];
    public IReadOnlyList<(string? TypeRef, double Num)> Loadout { get; init; } = [];
    /// <summary>
    /// Entities the squad adds to itself through <c>action\add_to_squad_loadout_action</c>
    /// (commander abilities, veteran ranks): entity key plus the summed count from sbps
    /// <c>dynamic_loadout</c>. They are extra members on top of the base loadout, so the HP
    /// sidebar renders them as orange segments appended to the matching base row; their weapons
    /// are already in <see cref="Weapons"/>.
    /// </summary>
    public IReadOnlyList<(string EntityKey, int Count)> DynamicLoadout { get; init; } = [];
    /// <summary>
    /// Raw hitpoints of every entity in the squad (loadout + self-added), from sbps
    /// <c>base_hp</c>. Null when the squad exports none.
    /// </summary>
    public double? BaseHp { get; init; }
    /// <summary>
    /// Extra effective HP the strongest health modifiers can add on top of the squad's effective
    /// total: the entity's own health_maximum modifiers plus the best upgrade and best
    /// veterancy-rank health_maximum / received_damage modifiers, from sbps <c>max_bonus_ehp</c>.
    /// The entity's own received_damage multiplier is <b>not</b> part of the bonus — the sidebar
    /// already divides base HP by it in its effective total, and re-adding it doubled the pool
    /// (the IS-2 showed 1210 instead of 1100). The HP sidebar renders the bonus as one orange
    /// bonus segment; its tooltip notes it assumes max upgrades and vet.
    /// </summary>
    public double? MaxBonusEhp { get; init; }
    /// <summary>
    /// Whether a <c>received_damage_modifier</c> applies anywhere in the squad — entity default
    /// modifiers, entity upgrades or veterancy-rank actions — from sbps <c>has_damage_modifier</c>.
    /// The HP sidebar labels the pool as EHP only when this is true; otherwise plain HP, even
    /// when a health_maximum bonus segment is shown.
    /// </summary>
    public bool HasDamageModifier { get; init; }
    /// <summary>
    /// Whether the squad can be reinforced. Multi-entity squads (infantry) can be topped up
    /// until the loadout is full; a squad whose loadout holds a single entity — a vehicle, gun
    /// or plane — is wiped when that entity is lost and must be rebuilt. Derived from the
    /// exported loadout, never authored in manual.json.
    /// </summary>
    public bool CanReinforce => Loadout.Sum(l => l.Num) > 1;
    /// <summary>
    /// The squad's weapons: loadout hardpoint weapons first, then the weapons its entities'
    /// upgrade_ext grants (add_weapon / change_weapon / slot_item_add) and the slot_item_add
    /// weapons from the squad's own action lists. Resolves is false when the weapon key is not
    /// in weapon.json. <c>Source</c> is the sbps provenance string — base | upgrade | veterancy |
    /// dynamic — used to tint the weapon card corner in the Weapons tab.
    /// </summary>
    public IReadOnlyList<(string? Key, bool Resolves, string Source)> Weapons { get; init; } = [];
    /// <summary>Upgrade keys from squad_upgrade_ext/upgrades, in file order.</summary>
    public IReadOnlyList<string> UpgradeKeys { get; init; } = [];
    public JsonElement Raw { get; init; }
}

public static class Factions
{
    /// <summary>Display order follows the mod's five playable factions, not alphabetical keys.</summary>
    public static readonly string[] Order = ["soviet", "aef", "german", "british", "west_german"];

    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["soviet"] = "Soviet Union",
        ["aef"] = "US Forces",
        ["german"] = "Wehrmacht",
        ["british"] = "UK Forces",
        ["west_german"] = "Oberkommando West",
    };

    public static string Label(string key) => Names.TryGetValue(key, out string? name) ? name : key;
}

/// <summary>
/// Loads the exporter JSON once per app session and keeps the lookups pages need.
/// </summary>
public sealed class DataStore
{
    private static readonly string[] RequiredWeaponFields =
        ["damage", "accuracy", "cooldown", "reload", "range", "aim", "fire", "moving"];

    private readonly HttpClient _http;

    public IReadOnlyDictionary<string, WeaponEntry> Weapons { get; private set; } = new Dictionary<string, WeaponEntry>();
    public IReadOnlyDictionary<string, SquadEntry> Squads { get; private set; } = new Dictionary<string, SquadEntry>();
    public IReadOnlyDictionary<string, JsonElement> Entities { get; private set; } = new Dictionary<string, JsonElement>();
    public IReadOnlyDictionary<string, JsonElement> Index { get; private set; } = new Dictionary<string, JsonElement>();
    public IReadOnlyDictionary<string, JsonElement> Manual { get; private set; } = new Dictionary<string, JsonElement>();
    /// <summary>upgrade.json objects keyed by upgrade; the slot_items array holds every granted item key.</summary>
    public IReadOnlyDictionary<string, JsonElement> Upgrades { get; private set; } = new Dictionary<string, JsonElement>();
    /// <summary>slot_items.json objects keyed by slot item; the weapon block holds the granted weapon key.</summary>
    public IReadOnlyDictionary<string, JsonElement> SlotItems { get; private set; } = new Dictionary<string, JsonElement>();

    public bool Ready { get; private set; }

    public DataStore(HttpClient http) => _http = http;

    /// <summary>Variant blueprints (_defunc / _mp) stay out of the UI lists, like the reference tool.</summary>
    public static bool IsVisible(string key) => !key.EndsWith("_defunc") && !key.EndsWith("_mp");

    public async Task LoadAsync()
    {
        if (Ready) return;

        var weapons = await FetchArrayAsync("data/weapon.json");
        var squads = await FetchArrayAsync("data/sbps.json");
        var entities = await FetchArrayAsync("data/ebps.json");
        var upgrades = await FetchArrayAsync("data/upgrades.json");
        var slotItems = await FetchArrayAsync("data/slot_items.json");
        var index = await FetchObjectAsync("data/index.json");
        var manual = await FetchObjectAsync("data/manual.json");

        var weaponMap = new Dictionary<string, WeaponEntry>();
        foreach (var raw in weapons)
        {
            string key = Str(raw, "key") ?? "";
            if (key.Length == 0) continue;
            weaponMap[key] = AdaptWeapon(raw, manual.TryGetValue(key, out JsonElement m) ? m : null);
        }

        // Entity population sits in each ebps stats block, so it is looked up while squads are built.
        var entityPopByFile = new Dictionary<string, double>(StringComparer.Ordinal);
        var entityPopByKey = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var raw in entities)
        {
            if (raw.TryGetProperty("stats", out JsonElement stats) && stats.ValueKind == JsonValueKind.Object
                && Num(stats, "personnel_pop") is double pop)
            {
                if (Str(raw, "key") is string entityKey && entityKey.Length > 0) entityPopByKey[entityKey] = pop;
                if (Str(raw, "file") is string file && file.Length > 0) entityPopByFile[NormalizeRef(file)] = pop;
            }
        }

        var squadMap = new Dictionary<string, SquadEntry>();
        foreach (var raw in squads)
        {
            string key = Str(raw, "key") ?? "";
            if (key.Length == 0) continue;
            var loadout = LoadoutList(raw);
            squadMap[key] = new SquadEntry
            {
                Key = key,
                Faction = Str(raw, "faction"),
                File = Str(raw, "file"),
                ScreenName = Str(raw, "screen_name"),
                PersonnelPop = Num(raw, "personnel_pop"),
                PopulationCost = PopulationCost(raw, loadout, entityPopByFile, entityPopByKey),
                NumSlots = Num(raw, "num_slots"),
                SquadTypes = StrList(raw, "squad_type"),
                Loadout = loadout,
                DynamicLoadout = DynamicLoadoutList(raw),
                BaseHp = Num(raw, "base_hp"),
                MaxBonusEhp = Num(raw, "max_bonus_ehp"),
                HasDamageModifier = Bool(raw, "has_damage_modifier"),
                Weapons = WeaponRefs(raw),
                UpgradeKeys = StrList(raw, "upgrades"),
                Raw = raw,
            };
        }

        Weapons = weaponMap;
        Squads = squadMap;
        Entities = ToObjectMap(entities);
        Upgrades = ToObjectMap(upgrades);
        SlotItems = ToObjectMap(slotItems);
        Index = index;
        Manual = manual;
        Ready = true;
    }

    /// <summary>Visible squads for one faction, in the exporter's own order.</summary>
    public IReadOnlyList<SquadEntry> SquadsFor(string faction) =>
        Squads.Values.Where(s => s.Faction == faction && IsVisible(s.Key)).ToList();

    /// <summary>Visible squads across the five playable factions only.</summary>
    public IReadOnlyList<SquadEntry> VisibleSquads() =>
        Squads.Values.Where(s => Factions.Names.ContainsKey(s.Faction ?? "") && IsVisible(s.Key)).ToList();

    private async Task<IReadOnlyList<JsonElement>> FetchArrayAsync(string path)
    {
        var doc = JsonDocument.Parse(await _http.GetStringAsync(path));
        return doc.RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
    }

    private async Task<IReadOnlyDictionary<string, JsonElement>> FetchObjectAsync(string path)
    {
        var doc = JsonDocument.Parse(await _http.GetStringAsync(path));
        var map = new Dictionary<string, JsonElement>();
        foreach (var prop in doc.RootElement.EnumerateObject()) map[prop.Name] = prop.Value.Clone();
        return map;
    }

    private static IReadOnlyDictionary<string, JsonElement> ToObjectMap(IReadOnlyList<JsonElement> items)
    {
        var map = new Dictionary<string, JsonElement>();
        foreach (var item in items)
        {
            string key = Str(item, "key") ?? "";
            if (key.Length > 0) map[key] = item;
        }
        return map;
    }

    /// <summary>
    /// Adapts exporter output to the engine shape: cover rows become a lookup table, and
    /// unloaded range sentinels get filled by the engine.
    /// </summary>
    private static WeaponEntry AdaptWeapon(JsonElement raw, JsonElement? manual)
    {
        var data = new WeaponData
        {
            Damage = ReadMinMax(raw, "damage"),
            Accuracy = ReadTriple(raw, "accuracy"),
            Penetration = ReadTriple(raw, "penetration"),
            Range = ReadRange(raw),
            Reload = ReadReload(raw),
            Cooldown = ReadCooldown(raw),
            Burst = ReadBurst(raw),
            Aim = ReadAim(raw),
            Fire = ReadFire(raw),
            Moving = ReadMoving(raw),
            Deflection = ReadDeflection(raw),
            AreaEffect = ReadArea(raw),
            Scatter = ReadScatter(raw),
            HasProjectile = raw.TryGetProperty("projectile", out JsonElement proj) && proj.ValueKind != JsonValueKind.Null,
        };

        if (raw.TryGetProperty("cover", out JsonElement cover) && cover.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in cover.EnumerateArray())
            {
                string key = Str(row, "key") ?? "";
                if (key.Length == 0) continue;
                data.CoverTable[key] = new CoverVal
                {
                    AccuracyMultiplier = Num(row, "accuracy_multiplier") ?? 1,
                    DamageMultiplier = Num(row, "damage_multiplier") ?? 1,
                };
            }
        }

        if (raw.TryGetProperty("target_type_table", out JsonElement targets) && targets.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in targets.EnumerateArray())
            {
                var mult = row.TryGetProperty("weapon_multipliers", out JsonElement m) && m.ValueKind == JsonValueKind.Object
                    ? new WeaponMultipliers
                    {
                        AccuracyMultiplier = Num(m, "accuracy_multiplier"),
                        DamageMultiplier = Num(m, "damage_multiplier"),
                        PenetrationMultiplier = Num(m, "penetration_multiplier"),
                    }
                    : null;
                data.TargetTypeTable.Add(new TargetRow { UnitType = Str(row, "unit_type"), Multipliers = mult });
            }
        }

        DpsEngine.FillRange(data.Range);

        JsonElement? dotInfo = raw.TryGetProperty("dot", out JsonElement dot) && dot.ValueKind == JsonValueKind.Object
            ? dot
            : null;

        DotVal? engineDot = null;
        bool dotUnknown = false;
        JsonElement? extras = manual is JsonElement m2 && m2.TryGetProperty("dot", out JsonElement d) && d.ValueKind == JsonValueKind.Object
            ? d
            : null;

        if (dotInfo is JsonElement info && extras is JsonElement ex && Bool(info, "dot_weapon_resolved"))
        {
            engineDot = new DotVal
            {
                Frequency = Num(info, "frequency") ?? 0,
                Duration = Num(info, "duration") ?? 0,
                Radius = Num(info, "radius") ?? 0,
                Patches = Num(info, "patches") ?? 1,
                Centre = Num(info, "centre") ?? 1,
                DeflectionMultiplier = Num(ex, "deflection_multiplier") ?? 1,
                InfantryPenetrated = Num(ex, "infantry_penetrated") ?? 0,
                VehiclePenetrated = Num(ex, "vehicle_penetrated") ?? 0,
                InfantryDeflected = Num(ex, "infantry_deflected") ?? 0,
                VehicleDeflected = Num(ex, "vehicle_deflected") ?? 0,
                Source = Str(ex, "source"),
            };
        }
        else if (dotInfo is not null)
        {
            dotUnknown = true;
        }

        data.Dot = engineDot;

        return new WeaponEntry
        {
            Key = Str(raw, "key") ?? "",
            Name = Str(raw, "name"),
            WeaponType = Str(raw, "weapon_type"),
            File = Str(raw, "file"),
            Data = data,
            AutoFire = raw.TryGetProperty("behaviour", out JsonElement behaviour)
                && behaviour.ValueKind == JsonValueKind.Object
                && Bool(behaviour, "enable_auto_target_search"),
            Raw = raw,
            DotInfo = dotInfo,
            Incomplete = RequiredWeaponFields.Any(f => raw.TryGetProperty(f, out JsonElement v) && v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined),
            DotUnknown = dotUnknown,
            Description = manual is JsonElement md && md.TryGetProperty("description", out JsonElement desc) && desc.ValueKind == JsonValueKind.String
                ? desc.GetString()
                : null,
        };
    }

    private static MinMaxVal ReadMinMax(JsonElement raw, string name) =>
        raw.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Object
            ? new MinMaxVal { Min = Num(v, "min"), Max = Num(v, "max") }
            : new MinMaxVal();

    private static TripleVal ReadTriple(JsonElement raw, string name) =>
        raw.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Object
            ? new TripleVal { Near = Num(v, "near"), Mid = Num(v, "mid"), Far = Num(v, "far") }
            : new TripleVal();

    private static RangeVal ReadRange(JsonElement raw)
    {
        if (!raw.TryGetProperty("range", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new RangeVal();
        TripleVal distance = v.TryGetProperty("distance", out JsonElement d) && d.ValueKind == JsonValueKind.Object
            ? new TripleVal { Near = Num(d, "near"), Mid = Num(d, "mid"), Far = Num(d, "far") }
            : new TripleVal { Near = -1, Mid = -1, Far = -1 };
        return new RangeVal { Min = Num(v, "min") ?? 0, Max = Num(v, "max") ?? 0, Distance = distance };
    }

    private static ReloadVal ReadReload(JsonElement raw)
    {
        if (!raw.TryGetProperty("reload", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new ReloadVal();
        TripleVal durationMultiplier = ReadTriple(v, "duration_multiplier");
        durationMultiplier.Near ??= 1;
        durationMultiplier.Mid ??= 1;
        durationMultiplier.Far ??= 1;
        return new ReloadVal
        {
            Duration = ReadMinMax(v, "duration"),
            Frequency = ReadMinMax(v, "frequency"),
            DurationMultiplier = durationMultiplier,
        };
    }

    private static CooldownVal ReadCooldown(JsonElement raw)
    {
        if (!raw.TryGetProperty("cooldown", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new CooldownVal();
        TripleVal durationMultiplier = ReadTriple(v, "duration_multiplier");
        durationMultiplier.Near ??= 1;
        durationMultiplier.Mid ??= 1;
        durationMultiplier.Far ??= 1;
        return new CooldownVal
        {
            Duration = ReadMinMax(v, "duration"),
            DurationMultiplier = durationMultiplier,
        };
    }

    private static BurstVal ReadBurst(JsonElement raw)
    {
        if (!raw.TryGetProperty("burst", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new BurstVal();
        TripleVal rateMultiplier = ReadTriple(v, "rate_of_fire_multiplier");
        return new BurstVal
        {
            CanBurst = v.TryGetProperty("can_burst", out JsonElement c) && c.ValueKind == JsonValueKind.True,
            Duration = ReadMinMax(v, "duration"),
            RateOfFire = ReadMinMax(v, "rate_of_fire"),
            DurationMultiplier = ReadTriple(v, "duration_multiplier"),
            RateOfFireMultiplier = rateMultiplier,
        };
    }

    private static AimVal ReadAim(JsonElement raw)
    {
        if (!raw.TryGetProperty("aim", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new AimVal();
        return new AimVal
        {
            FireAimTime = ReadMinMax(v, "fire_aim_time"),
            ReadyAimTime = ReadMinMax(v, "ready_aim_time"),
            AimTimeMultiplier = ReadTriple(v, "aim_time_multiplier"),
        };
    }

    private static FireVal ReadFire(JsonElement raw)
    {
        if (!raw.TryGetProperty("fire", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new FireVal();
        return new FireVal { WindUp = Num(v, "wind_up") ?? 0, WindDown = Num(v, "wind_down") ?? 0 };
    }

    private static MovingVal ReadMoving(JsonElement raw)
    {
        if (!raw.TryGetProperty("moving", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return new MovingVal();
        return new MovingVal
        {
            AccuracyMultiplier = Num(v, "accuracy_multiplier") ?? 1,
            CooldownMultiplier = Num(v, "cooldown_multiplier") ?? 1,
            BurstMultiplier = Num(v, "burst_multiplier") ?? 1,
            DisableMovingFiring = v.TryGetProperty("disable_moving_firing", out JsonElement d) && d.ValueKind == JsonValueKind.True,
        };
    }

    private static DeflectionVal? ReadDeflection(JsonElement raw)
    {
        if (!raw.TryGetProperty("deflection", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return null;
        return new DeflectionVal
        {
            HasDeflectionDamage = v.TryGetProperty("has_deflection_damage", out JsonElement h) && h.ValueKind == JsonValueKind.True,
            DeflectionDamageMultiplier = Num(v, "deflection_damage_multiplier") ?? 0,
        };
    }

    private static AreaVal? ReadArea(JsonElement raw)
    {
        if (!raw.TryGetProperty("area_effect", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return null;
        TripleVal? aoePen = v.TryGetProperty("aoe_penetration", out JsonElement p) && p.ValueKind == JsonValueKind.Object
            ? new TripleVal { Near = Num(p, "near"), Mid = Num(p, "mid"), Far = Num(p, "far") }
            : null;
        return new AreaVal
        {
            AreaInfo = v.TryGetProperty("area_info", out JsonElement ai) && ai.ValueKind == JsonValueKind.Object
                ? new AreaInfoVal { Radius = Num(ai, "radius") ?? 0 }
                : new AreaInfoVal(),
            Distance = ReadTriple(v, "distance"),
            Damage = ReadTriple(v, "damage"),
            AoEPenetration = aoePen,
        };
    }

    private static ScatterVal? ReadScatter(JsonElement raw)
    {
        if (!raw.TryGetProperty("scatter", out JsonElement v) || v.ValueKind != JsonValueKind.Object) return null;
        return new ScatterVal
        {
            AngleScatter = Num(v, "angle_scatter") ?? 0,
            DistanceScatterOffset = Num(v, "distance_scatter_offset") ?? 0,
            DistanceScatterRatio = Num(v, "distance_scatter_ratio") ?? 0,
            DistanceScatterMax = Num(v, "distance_scatter_max") ?? 0,
            FowAngleMultiplier = Num(v, "fow_angle_multiplier") ?? 1,
            FowDistanceMultiplier = Num(v, "fow_distance_multiplier") ?? 1,
        };
    }

    private static IReadOnlyList<(string? TypeRef, double Num)> LoadoutList(JsonElement raw)
    {
        var list = new List<(string?, double)>();
        if (!raw.TryGetProperty("loadout", out JsonElement v) || v.ValueKind != JsonValueKind.Array) return list;
        foreach (var row in v.EnumerateArray())
            list.Add((Str(row, "type_ref"), Num(row, "num") ?? 0));
        return list;
    }

    /// <summary>sbps dynamic_loadout: entity keys added by add_to_squad_loadout_action actions.</summary>
    private static IReadOnlyList<(string EntityKey, int Count)> DynamicLoadoutList(JsonElement raw)
    {
        var list = new List<(string, int)>();
        if (!raw.TryGetProperty("dynamic_loadout", out JsonElement v) || v.ValueKind != JsonValueKind.Array) return list;
        foreach (var row in v.EnumerateArray())
        {
            var key = Str(row, "key");
            if (string.IsNullOrEmpty(key)) continue;
            list.Add((key!, (int)(Num(row, "count") ?? 1)));
        }
        return list;
    }

    /// <summary>
    /// Squad population = squad_population_ext plus every loadout entity's population_ext,
    /// weighted by the number of those entities the squad spawns.
    /// </summary>
    private static double? PopulationCost(JsonElement raw, IReadOnlyList<(string? TypeRef, double Num)> loadout,
        IReadOnlyDictionary<string, double> entityPopByFile, IReadOnlyDictionary<string, double> entityPopByKey)
    {
        double? squadPop = Num(raw, "personnel_pop");
        double total = squadPop ?? 0;
        bool authored = squadPop is not null;
        foreach (var (typeRef, count) in loadout)
        {
            if (typeRef is not { Length: > 0 } reference) continue;
            double? pop = EntityPop(reference, entityPopByFile, entityPopByKey);
            if (pop is > 0)
            {
                authored = true;
                total += pop.Value * count;
            }
        }
        return authored ? total : null;
    }

    /// <summary>Entity pop by its blueprint file first, then by the trailing name of the type ref.</summary>
    private static double? EntityPop(string typeRef, IReadOnlyDictionary<string, double> entityPopByFile,
        IReadOnlyDictionary<string, double> entityPopByKey)
    {
        string reference = NormalizeRef(typeRef);
        if (entityPopByFile.TryGetValue(reference, out double filePop)) return filePop;
        int slash = reference.LastIndexOf('/');
        string tail = slash >= 0 ? reference[(slash + 1)..] : reference;
        return entityPopByKey.TryGetValue(tail, out double keyPop) ? keyPop : null;
    }

    /// <summary>Loadout refs use backslashes and entity files end in .xml; both collapse to one form.</summary>
    private static string NormalizeRef(string reference)
    {
        string path = reference.Replace('\\', '/');
        return path.EndsWith(".xml", StringComparison.Ordinal) ? path[..^4] : path;
    }

    private static IReadOnlyList<(string? Key, bool Resolves, string Source)> WeaponRefs(JsonElement raw)
    {
        var list = new List<(string?, bool, string)>();
        if (!raw.TryGetProperty("weapons", out JsonElement v) || v.ValueKind != JsonValueKind.Array) return list;
        foreach (var row in v.EnumerateArray())
            list.Add((Str(row, "key"), Bool(row, "resolves"), Str(row, "source") ?? "base"));
        return list;
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    private static double? Num(JsonElement e, string name) =>
        e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static IReadOnlyList<string> StrList(JsonElement e, string name)
    {
        var list = new List<string>();
        if (e.TryGetProperty(name, out JsonElement v) && v.ValueKind == JsonValueKind.Array)
            foreach (var item in v.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String) list.Add(item.GetString()!);
        return list;
    }
}
