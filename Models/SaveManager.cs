using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TinyMetropolis.Models;

/// <summary>Summary of a saved city, for the start screen.</summary>
public sealed record SavedCityInfo(string FilePath, string Name, long Money, int Population, string DateText, DateTime LastPlayedUtc);

/// <summary>Keeps one save file per city in the user's profile folder.</summary>
public static class SaveManager
{
    /// <summary>~/TinyMetropolis/Saves (C:\Users\&lt;you&gt;\TinyMetropolis\Saves on Windows).</summary>
    public static string SavesFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "TinyMetropolis", "Saves");

    /// <summary>Where older versions of the game kept their single auto-save.</summary>
    private static readonly string LegacyAutoSave = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TinyMetropolis", "autosave.json");

    public static IReadOnlyList<SavedCityInfo> ListCities()
    {
        if (!Directory.Exists(SavesFolder)) return Array.Empty<SavedCityInfo>();
        var result = new List<SavedCityInfo>();
        foreach (var file in Directory.EnumerateFiles(SavesFolder, "*.json"))
        {
            try
            {
                var data = SaveData.FromJson(File.ReadAllText(file));
                var name = string.IsNullOrWhiteSpace(data.CityName) ? Path.GetFileNameWithoutExtension(file) : data.CityName;
                var played = data.SavedAtUtc ?? File.GetLastWriteTimeUtc(file);
                result.Add(new SavedCityInfo(file, name, data.Money, data.Population, data.DateText ?? "", played));
            }
            catch
            {
                // Unreadable file: skip it rather than break the start screen.
            }
        }

        return result.OrderByDescending(c => c.LastPlayedUtc).ToList();
    }

    /// <summary>A file path for a new city that doesn't overwrite another one.</summary>
    public static string NewPathFor(string cityName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(cityName.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        if (safe.Length > 60) safe = safe[..60];
        if (string.IsNullOrWhiteSpace(safe)) safe = "City";

        var path = Path.Combine(SavesFolder, safe + ".json");
        for (var i = 2; File.Exists(path); i++)
            path = Path.Combine(SavesFolder, $"{safe} ({i}).json");
        return path;
    }

    /// <summary>Writes atomically (temp file + rename) so a crash never corrupts a save.</summary>
    public static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    public static void Delete(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>
    /// Brings the single auto-save of older versions into the saves folder as "My City",
    /// then renames the old file so this happens only once.
    /// </summary>
    public static void MigrateLegacyAutoSave()
    {
        try
        {
            if (!File.Exists(LegacyAutoSave)) return;
            var data = SaveData.FromJson(File.ReadAllText(LegacyAutoSave));
            if (string.IsNullOrWhiteSpace(data.CityName)) data.CityName = "My City";
            Write(NewPathFor(data.CityName), data.ToJson());
            File.Move(LegacyAutoSave, LegacyAutoSave + ".migrated", overwrite: true);
        }
        catch
        {
            // Leave the old file alone if anything goes wrong.
        }
    }
}
