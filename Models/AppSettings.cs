using System.Collections.Generic;
using System;
using System.IO;
using System.Text.Json;

namespace TinyMetropolis.Models;

/// <summary>
/// UI preferences shared by every city (not part of a save). Kept in ~/TinyMetropolis/settings.json,
/// next to the Saves folder, so reinstalling keeps them.
/// </summary>
public sealed class AppSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "TinyMetropolis", "settings.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Inspector: whether the factory information panel is open.</summary>
    public bool FactoryInfoExpanded { get; set; } = true;

    /// <summary>Warehouse window: list only items with at least one in stock.</summary>
    public bool WarehouseOnlyInStock { get; set; }

    /// <summary>Warehouse window: item groups (<c>IItem.Group</c>) the player folded.</summary>
    public List<string> WarehouseCollapsedGroups { get; set; } = new();

    /// <summary>Build panel (left) shown.</summary>
    public bool LeftPanelVisible { get; set; } = true;

    /// <summary>Side panel (right) pinned open. When false it opens only while a construction is selected.</summary>
    public bool RightPanelVisible { get; set; } = true;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch
        {
            // Unreadable settings: fall back to the defaults rather than break the game.
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            SaveManager.Write(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch
        {
            // Losing a UI preference is not worth an error message.
        }
    }
}
