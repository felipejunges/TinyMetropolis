using System;
using System.Collections.Generic;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.ViewModels;

/// <summary>Item pictures from Assets/Images/Items/{Code}.png, loaded once and cached.</summary>
public static class ItemImages
{
    private static readonly Dictionary<string, Bitmap?> Cache = new();

    public static Bitmap? Get(IItem? item)
    {
        if (item == null) return null;
        if (Cache.TryGetValue(item.Code, out var bitmap)) return bitmap;

        var uri = new Uri($"avares://TinyMetropolis/Assets/Images/Items/{item.Code}.png");
        try
        {
            bitmap = AssetLoader.Exists(uri) ? new Bitmap(AssetLoader.Open(uri)) : null;
        }
        catch (Exception)
        {
            bitmap = null;
        }

        Cache[item.Code] = bitmap;
        return bitmap;
    }
}
