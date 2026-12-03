using System.Collections.Generic;
using System.Linq;

namespace TinyMetropolis.Models;

/// <summary>The services that reach houses by road distance from a building.</summary>
public enum ServiceKind
{
    Police,
    Fire,
    Health,
    Education,
    Leisure
}

/// <summary>
/// Everything that makes one service different from the others. The simulation, the inspector,
/// the map overlays and the build menu all read this table, so a new service is one more entry
/// (plus its <see cref="BuildingType"/>, definition in <see cref="Defs"/> and <see cref="OverlayMode"/>).
/// </summary>
/// <param name="Title">Label in the inspector ("Police: ✔ …").</param>
/// <param name="StationNoun">One building of this service, lower case ("hospital").</param>
/// <param name="StationsName">Several buildings, capitalized ("Hospitals"), for "… nearby are full".</param>
/// <param name="CoverageName">What a house needs, lower case ("hospital coverage").</param>
/// <param name="HappinessLabel">Label in the happiness breakdown ("hospital +10").</param>
/// <param name="HasCapacity">
/// True: each building serves a limited number of residents, nearest houses first (see City.AssignService),
/// and can be upgraded. False: reaches every house within range (plazas).
/// </param>
/// <param name="RequiredFromLevel">House level from which coverage is required to upgrade (null = never).</param>
/// <param name="CoveredPoints">Happiness added when a house is covered.</param>
/// <param name="MissingPoints">Happiness added (usually negative) when it is not.</param>
/// <param name="Tint">Overlay colour, 0xRRGGBB.</param>
public sealed record ServiceInfo(
    ServiceKind Kind,
    BuildingType Station,
    OverlayMode Overlay,
    string Title,
    string StationNoun,
    string StationsName,
    string CoverageName,
    string HappinessLabel,
    bool HasCapacity,
    int? RequiredFromLevel,
    int CoveredPoints,
    int MissingPoints,
    uint Tint);

public static class Services
{
    /// <summary>All services, in the order they are listed in the inspector.</summary>
    public static readonly IReadOnlyList<ServiceInfo> All = new ServiceInfo[]
    {
        new(ServiceKind.Police, BuildingType.PoliceStation, OverlayMode.Police, "Police", "station", "Police stations",
            "police coverage", "police", HasCapacity: true, RequiredFromLevel: 4, CoveredPoints: 10, MissingPoints: -15, Tint: 0x3C78FF),
        new(ServiceKind.Fire, BuildingType.FireStation, OverlayMode.Fire, "Fire", "station", "Fire stations",
            "fire coverage", "fire", HasCapacity: true, RequiredFromLevel: 5, CoveredPoints: 5, MissingPoints: -10, Tint: 0xFF6E28),
        new(ServiceKind.Health, BuildingType.Hospital, OverlayMode.Health, "Health", "hospital", "Hospitals",
            "hospital coverage", "hospital", HasCapacity: true, RequiredFromLevel: 3, CoveredPoints: 10, MissingPoints: -10, Tint: 0x28C8A0),
        new(ServiceKind.Education, BuildingType.School, OverlayMode.Education, "School", "school", "Schools",
            "school coverage", "school", HasCapacity: true, RequiredFromLevel: null, CoveredPoints: 10, MissingPoints: 0, Tint: 0xF0BE28),
        new(ServiceKind.Leisure, BuildingType.Plaza, OverlayMode.Plaza, "Plaza", "plaza", "Plazas",
            "a plaza nearby", "plaza", HasCapacity: false, RequiredFromLevel: null, CoveredPoints: 15, MissingPoints: 0, Tint: 0x5AC85A),
    };

    private static readonly Dictionary<ServiceKind, ServiceInfo> ByKind = All.ToDictionary(s => s.Kind);
    private static readonly Dictionary<BuildingType, ServiceInfo> ByStation = All.ToDictionary(s => s.Station);
    private static readonly Dictionary<OverlayMode, ServiceInfo> ByOverlay = All.ToDictionary(s => s.Overlay);

    public static ServiceInfo Get(ServiceKind kind) => ByKind[kind];

    /// <summary>The service a building provides, or null when it isn't a service building.</summary>
    public static ServiceInfo? ForStation(BuildingType type) => ByStation.GetValueOrDefault(type);

    /// <summary>The service shown by a map overlay, or null for other overlays.</summary>
    public static ServiceInfo? ForOverlay(OverlayMode overlay) => ByOverlay.GetValueOrDefault(overlay);

    /// <summary>Services a house must have to reach a level, lowest requirement first.</summary>
    public static IEnumerable<ServiceInfo> RequiredFor(int level) =>
        All.Where(s => s.RequiredFromLevel is { } from && level >= from).OrderBy(s => s.RequiredFromLevel);
}

/// <summary>How one service reaches one building (computed by City.Recompute).</summary>
public sealed class ServiceCoverage
{
    /// <summary>Road distance to the serving building (City.Unreached = none).</summary>
    public int Distance { get; set; } = City.Unreached;

    /// <summary>Houses: served (in range and, for capacity services, fits in a building's capacity).</summary>
    public bool Covered { get; set; }

    /// <summary>Houses: within reach of a building, but every building that reaches it is full.</summary>
    public bool Overloaded { get; set; }

    /// <summary>Houses: the building serving it (capacity services only; null = none).</summary>
    public Building? By { get; set; }

    public void Clear()
    {
        Distance = City.Unreached;
        Covered = false;
        Overloaded = false;
        By = null;
    }
}
