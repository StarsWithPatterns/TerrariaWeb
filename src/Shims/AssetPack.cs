using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TerrariaWeb;

/// <summary>Read-only view of the asset archive the page builds from the player's Content folder.</summary>
public sealed class AssetPack
{
    readonly Dictionary<string, (long At, int Length, string Path)> index = new(StringComparer.OrdinalIgnoreCase);
    readonly FileStream data;

    public static AssetPack Current { get; private set; }

    public static void Open(string directory)
    {
        Current = new AssetPack(directory);
        Microsoft.Xna.Framework.TitleContainer.BrowserOpen = Current.TryOpen;
    }

    AssetPack(string directory)
    {
        foreach (var line in File.ReadLines(Path.Combine(directory, "assets.idx")))
        {
            var f = line.Split('\t');
            index[f[2]] = (long.Parse(f[0]), int.Parse(f[1]), f[2]);
        }
        data = new FileStream(Path.Combine(directory, "assets.pak"), FileMode.Open, FileAccess.Read, FileShare.Read, 1);
    }

    static string Normalize(string path)
    {
        path = path.Replace('\\', '/');
        int i = path.LastIndexOf("/Content/", StringComparison.OrdinalIgnoreCase);
        if (i >= 0) path = path.Substring(i + 1);
        return path.StartsWith("./") ? path.Substring(2) : path;
    }

    public Stream TryOpen(string path)
    {
        if (!index.TryGetValue(Normalize(path), out var e)) return null;
        var bytes = new byte[e.Length];
        lock (data) { data.Position = e.At; data.ReadExactly(bytes); }
        return new MemoryStream(bytes, 0, bytes.Length, false, true);
    }

    /// <summary>Stands in for Directory.GetFiles(root, "*.xnb", AllDirectories).</summary>
    public static string[] GetFiles(string root, string pattern, SearchOption option)
    {
        string prefix = Normalize(root).TrimEnd('/') + "/";
        return Current.index.Values.Where(e => e.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(e => e.Path).ToArray();
    }
}
