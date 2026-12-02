using System;
using System.Linq;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Makes raw materials. Produces in parallel: every queue slot works at once.</summary>
public sealed class MaterialsFactory : Factory
{
    public override BuildingType Type => BuildingType.MaterialsFactory;
    public override string Name => "Materials Factory";
    public override int Price => 500;
    public override int UnlockLevel => 1;
    public override bool ProducesInParallel => true;
    public override IItem[] Items => Materials.All;
    public override string Label => "MAT";
    public override int PowerUse => 6;
    public override int WaterUse => 4;

    /// <summary>One Materials Factory for every two unlocked materials (rounded up), as in PhilCity.</summary>
    public override int MaxCount(int cityLevel) =>
        (int)Math.Ceiling(Materials.All.Count(m => m.UnlockLevel <= cityLevel) / 2.0);
}
