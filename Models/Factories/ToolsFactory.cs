using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

/// <summary>Hammers, measuring tapes, shovels, cutlery, ladders and drills.</summary>
public sealed class ToolsFactory : Factory
{
    public override BuildingType Type => BuildingType.ToolsFactory;
    public override string Name => "Tools Factory";
    public override int Price => 2500;
    public override int UnlockLevel => 4;
    public override bool ProducesInParallel => false;
    public override IItem[] Items => Products.Tools;
    public override string Label => "TOOLS";
    public override int PowerUse => 8;
    public override int WaterUse => 4;
}
