using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Factories;

namespace TinyMetropolis.Models;

public sealed class Building
{
    public Building(int id, BuildingDef def, int x, int y, bool isHighway = false)
    {
        Id = id;
        Def = def;
        X = x;
        Y = y;
        IsHighway = isHighway;
        if (FactoryCatalog.IsFactory(def.Type)) Factory = FactoryCatalog.Create(def.Type);
        if (def.Type == BuildingType.House) Level = 0; // starts as an empty lot
    }

    public int Id { get; }
    public BuildingDef Def { get; }
    public BuildingType Type => Def.Type;
    public int X { get; }
    public int Y { get; }
    public int Width => Def.Width;
    public int Height => Def.Height;
    public bool IsHighway { get; }
    public int Level { get; set; } = 1;

    /// <summary>Game time (days) until which flames are shown on this construction.</summary>
    public double BurningUntil { get; set; }

    /// <summary>Houses: game time (days) until which the residents are sick (no taxes, no upgrades).</summary>
    public double SickUntil { get; set; }

    /// <summary>Ruins only: game time (days) when they are cleared automatically.</summary>
    public double ClearTime { get; set; }

    /// <summary>Houses: the items this house asks for to reach its next level (random, see City).</summary>
    public List<(Items.IItem Item, int Quantity)> UpgradeRequest { get; set; } = new();

    /// <summary>Game time (days) when the house may upgrade again.</summary>
    public double NextUpgradeTime { get; set; }

    /// <summary>Houses: game time (days) when a newly asked-for request arrives (hidden until then).</summary>
    public double RequestReadyTime { get; set; }

    /// <summary>Production queue and settings (factories only).</summary>
    public Factory? Factory { get; }

    public bool IsFactory => Factory != null;

    // ---- State computed by City.Recompute() ----
    public bool Connected { get; set; }
    public bool Powered { get; set; }
    public bool Watered { get; set; }
    public bool Sewered { get; set; }
    public int PoliceDistance { get; set; } = City.Unreached;
    public int FireDistance { get; set; } = City.Unreached;
    public int HealthDistance { get; set; } = City.Unreached;
    public int EducationDistance { get; set; } = City.Unreached;
    public bool PoliceCovered { get; set; }
    public bool FireCovered { get; set; }
    public bool HealthCovered { get; set; }
    public bool EducationCovered { get; set; }

    /// <summary>Houses: within reach of a station, but every station that reaches it is full.</summary>
    public bool PoliceOverloaded { get; set; }
    public bool FireOverloaded { get; set; }
    public bool HealthOverloaded { get; set; }
    public bool EducationOverloaded { get; set; }

    /// <summary>Houses: the station protecting it (null = none).</summary>
    public Building? PoliceBy { get; set; }
    public Building? FireBy { get; set; }
    public Building? HealthBy { get; set; }
    public Building? EducationBy { get; set; }

    /// <summary>Houses: road distance to the nearest plaza that reaches them (Unreached = none).</summary>
    public int PlazaDistance { get; set; } = City.Unreached;
    public bool PlazaNearby => PlazaDistance != City.Unreached;

    /// <summary>Stations: residents protected right now (out of <see cref="ServiceCapacity"/>).</summary>
    public int ServiceLoad { get; set; }

    /// <summary>Stations: road tiles actually covered; shrinks below <see cref="ServiceRange"/> when full (-1 = nothing).</summary>
    public int EffectiveRange { get; set; } = -1;

    /// <summary>Stations: true when houses inside the range were left out because the station is full.</summary>
    public bool ServiceFull { get; set; }

    public int MaxLevel => Type switch
    {
        BuildingType.House => HouseLevels.MaxLevel,
        BuildingType.Warehouse => WarehouseLevels.MaxLevel,
        _ => FacilityLevels.IsUpgradable(Type) ? FacilityLevels.MaxLevel : 1
    };

    public bool IsUpgradable => MaxLevel > 1;

    // Level-dependent stats (houses have their own table; level 1 = the base definition).
    public int PowerUse => Type == BuildingType.House ? HouseLevels.PowerUse(Level) : FacilityLevels.PowerUse(Def, Level);
    public int PowerOutput => FacilityLevels.PowerOutput(Def, Level);
    public int WaterOutput => FacilityLevels.WaterOutput(Def, Level);
    public int SewageOutput => FacilityLevels.SewageOutput(Def, Level);
    public int ServiceRange => FacilityLevels.ServiceRange(Def, Level);
    public int ServiceCapacity => FacilityLevels.ServiceCapacity(Def, Level);
    /// <summary>Fixed daily upkeep (for power plants and water pumps: the base part).</summary>
    public int Upkeep => Type == BuildingType.House ? Def.Upkeep : FacilityLevels.Upkeep(Def, Level);

    /// <summary>Power plants / water pumps / sewage plants: how much of this building's output the city uses (set by City).</summary>
    public double OutputUsed { get; set; }

    /// <summary>Utilities: what this building produces (MW, or kL of water / treated sewage).</summary>
    public int UtilityOutput => PowerOutput > 0 ? PowerOutput : WaterOutput > 0 ? WaterOutput : SewageOutput;

    /// <summary>Daily cost of the output used (0 for buildings that don't produce a utility).</summary>
    public double UsageCost => PowerOutput > 0 ? OutputUsed * UtilityCosts.PerMwUsed
        : WaterOutput > 0 ? OutputUsed * UtilityCosts.PerKlUsed
        : SewageOutput > 0 ? OutputUsed * UtilityCosts.PerSewageKlUsed : 0;

    /// <summary>Everything this building costs per day: upkeep + usage.</summary>
    public int DailyCost => (int)Math.Round(Upkeep + UsageCost);
    public int WaterUse => Type == BuildingType.House ? HouseLevels.WaterUse(Level) : Def.WaterUse;

    /// <summary>Every building makes as much sewage as the water it uses.</summary>
    public int SewageUse => WaterUse;

    public bool Operational =>
        Type == BuildingType.Road ||
        (Connected && (PowerUse == 0 || Powered) && (WaterUse == 0 || Watered) && (SewageUse == 0 || Sewered));

    public int Residents => Type == BuildingType.House && Operational ? HouseLevels.Residents[Level] : 0;

    public string DisplayName => Type == BuildingType.House
        ? Level == 0 ? "Empty Lot (House Lv 0)" : $"{HouseLevels.Names[Level]} (House Lv {Level})"
        : IsHighway ? "Highway"
        : Type == BuildingType.Warehouse ? $"Warehouse (Lv {Level})"
        : FacilityLevels.IsUpgradable(Type) ? $"{Def.Name} — {FacilityLevels.Names[Level]} (Lv {Level})"
        : Def.Name;

    public bool Contains(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}
