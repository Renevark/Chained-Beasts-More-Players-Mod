using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MoreColors
{
    // Colour indices 0-3 are the game's own; 4 and up are the configured extras.
    internal static class Palette
    {
        internal const int Vanilla = 4;
        internal const int MaxExtra = 12;
        internal const string Default =
            "Red:FF5252, Orange:FF9838, Green:4FE36A, Blue:4D8DFF, White:F4F4F4, Grey:A3A7B8, Lime:C3F53B, Brown:B5743C";

        internal static Color[] Extra = Array.Empty<Color>();
        internal static string[] Names = Array.Empty<string>();
        static string[] _hex = Array.Empty<string>();

        internal static int Count => Vanilla + Extra.Length;
        internal static bool IsExtra(int i) => i >= Vanilla && i < Count;
        internal static Color Of(int i) => Extra[i - Vanilla];
        internal static string NameOf(int i) => Names[i - Vanilla];
        internal static string Spec(int i) => Names[i - Vanilla] + ":" + _hex[i - Vanilla];

        // Colour index of a saved "Name:RRGGBB": by colour first, by name second, -1 when the list has neither.
        internal static int Find(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return -1;
            int sep = spec.LastIndexOf(':');
            string name = sep > 0 ? spec.Substring(0, sep) : "", hex = sep >= 0 ? spec.Substring(sep + 1) : spec;
            int at = Array.FindIndex(_hex, h => string.Equals(h, hex, StringComparison.OrdinalIgnoreCase));
            if (at < 0 && name.Length > 0) at = Array.FindIndex(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            return at < 0 ? -1 : Vanilla + at;
        }

        internal static void Load(string spec)
        {
            var cols = new List<Color>();
            var names = new List<string>();
            var hexes = new List<string>();
            foreach (var raw in (spec ?? "").Split(','))
            {
                var item = raw.Trim();
                if (item.Length == 0) continue;
                int sep = item.LastIndexOf(':');
                string name = sep > 0 ? Clean(item.Substring(0, sep)) : "";
                if (name.Length == 0) name = "Colour " + (Vanilla + cols.Count + 1);
                string hex = (sep >= 0 ? item.Substring(sep + 1) : item).Trim().TrimStart('#');
                if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
                {
                    Plugin.L.LogWarning($"Colour '{item}' is not Name:RRGGBB, skipped.");
                    continue;
                }
                if (cols.Count == MaxExtra) { Plugin.L.LogWarning($"Only the first {MaxExtra} extra colours are used."); break; }
                cols.Add(new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f));
                names.Add(name);
                hexes.Add(hex.ToUpperInvariant());
            }
            Extra = cols.ToArray();
            Names = names.ToArray();
            _hex = hexes.ToArray();
        }

        // Names are written into the save file as plain JSON text.
        static string Clean(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in name.Trim())
                if (c >= ' ' && c != '"' && c != '\\' && c != ':') sb.Append(c);
            return sb.ToString().Trim();
        }
    }
}
