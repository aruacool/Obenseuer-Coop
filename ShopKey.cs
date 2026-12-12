using System;

// Pure: the short wire name of a furniture asset path. Every furniture of the game lives under one folder and ends in
// ".asset", which is 56 of the ~70 characters of each key. With full paths a furniture shop with more than about 25
// pieces in stock went over ShopWire.MaxStock, the host sent "not carried" and every game kept its own random stock
// (One Stop Shop, 12-12).
internal static class ShopKey
{
    internal const string Prefix = "Assets/Content/Prefabs/Building System/Furniture/";
    internal const string Suffix = ".asset";
    internal const char Mark = '~';

    internal static string Compact(string path)
    {
        if (string.IsNullOrEmpty(path)) return path;
        if (path.Length <= Prefix.Length + Suffix.Length) return path;
        if (!path.StartsWith(Prefix, StringComparison.Ordinal) || !path.EndsWith(Suffix, StringComparison.Ordinal)) return path;
        return Mark + path.Substring(Prefix.Length, path.Length - Prefix.Length - Suffix.Length);
    }

    internal static string Expand(string key)
    {
        if (string.IsNullOrEmpty(key) || key[0] != Mark) return key;
        return Prefix + key.Substring(1) + Suffix;
    }
}
