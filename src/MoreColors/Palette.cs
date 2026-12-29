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
            "Red:FF5252, Orange:FF9838, Green:4FE36A, Blue:4D8DFF, White:F4F4F4, Iron:393B44/7E828F, Lime:C3F53B, Brown:B5743C";

        internal const int Revision = 2;

        // Defaults of released versions: a config still holding one is moved to the current default.
        static readonly string[] EarlierDefaults =
        {
            "Red:FF5252, Orange:FF9838, Green:4FE36A, Blue:4D8DFF, White:F4F4F4, Grey:A3A7B8, Lime:C3F53B, Brown:B5743C",
            "Red:FF5252, Orange:FF9838, Green:4FE36A, Blue:4D8DFF, White:F4F4F4, Iron:393B44/B8BCC8, Lime:C3F53B, Brown:B5743C",
        };

        // A saved colour that an earlier default named, and the default colour that took its place.
        static readonly (string Hex, string Name, string Now, string NowHex)[] Replaced = { ("A3A7B8", "Grey", "Iron", "393B44") };

        internal static bool IsEarlierDefault(string spec)
        {
            string flat = Flat(spec);
            return Array.Exists(EarlierDefaults, d => Flat(d) == flat);
        }

        static string Flat(string spec) => (spec ?? "").Replace(" ", "").ToUpperInvariant();

        internal static Color[] Extra = Array.Empty<Color>();
        static Color[] _ui = Array.Empty<Color>();
        internal static string[] Names = Array.Empty<string>();
        static string[] _hex = Array.Empty<string>();

        internal static int Count => Vanilla + Extra.Length;
        internal static bool IsExtra(int i) => i >= Vanilla && i < Count;
        internal static Color Of(int i) => Extra[i - Vanilla];
        // Labels, bars and cursors; the body colour unless the entry gives a second value.
        internal static Color Ui(int i) => _ui[i - Vanilla];
        internal static string NameOf(int i) => Names[i - Vanilla];
        internal static string Spec(int i) => Names[i - Vanilla] + ":" + _hex[i - Vanilla];

        // Colour index of a saved "Name:RRGGBB": by name and colour, then colour, then name; -1 when the list has neither.
        internal static int Find(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return -1;
            int sep = spec.LastIndexOf(':');
            string name = sep > 0 ? spec.Substring(0, sep) : "", hex = sep >= 0 ? spec.Substring(sep + 1) : spec;
            int at = -1;
            for (int i = 0; i < _hex.Length && at < 0; i++)
                if (string.Equals(_hex[i], hex, StringComparison.OrdinalIgnoreCase) && string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase)) at = i;
            if (at < 0) at = Array.FindIndex(_hex, h => string.Equals(h, hex, StringComparison.OrdinalIgnoreCase));
            if (at < 0 && name.Length > 0) at = Array.FindIndex(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
                foreach (var r in Replaced)
                    if (string.Equals(r.Hex, hex, StringComparison.OrdinalIgnoreCase) && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        for (int i = 0; i < Names.Length && at < 0; i++)
                            if (string.Equals(Names[i], r.Now, StringComparison.OrdinalIgnoreCase) && string.Equals(_hex[i], r.NowHex, StringComparison.OrdinalIgnoreCase)) at = i;
                        break;
                    }
            return at < 0 ? -1 : Vanilla + at;
        }

        internal static void Load(string spec)
        {
            var cols = new List<Color>();
            var uis = new List<Color>();
            var names = new List<string>();
            var hexes = new List<string>();
            foreach (var raw in (spec ?? "").Split(','))
            {
                var item = raw.Trim();
                if (item.Length == 0) continue;
                int sep = item.LastIndexOf(':');
                string name = sep > 0 ? Clean(item.Substring(0, sep)) : "";
                if (name.Length == 0) name = "Colour " + (Vanilla + cols.Count + 1);
                string value = (sep >= 0 ? item.Substring(sep + 1) : item).Trim();
                int slash = value.IndexOf('/');
                string hex = (slash >= 0 ? value.Substring(0, slash) : value).Trim().TrimStart('#');
                string uiHex = slash >= 0 ? value.Substring(slash + 1).Trim().TrimStart('#') : hex;
                if (!Parse(hex, out Color body) || !Parse(uiHex, out Color ui))
                {
                    Plugin.L.LogWarning($"Colour '{item}' is not Name:RRGGBB or Name:RRGGBB/RRGGBB, skipped.");
                    continue;
                }
                if (cols.Count == MaxExtra) { Plugin.L.LogWarning($"Only the first {MaxExtra} extra colours are used."); break; }
                cols.Add(body);
                uis.Add(ui);
                names.Add(name);
                hexes.Add(hex.ToUpperInvariant());
            }
            Extra = cols.ToArray();
            _ui = uis.ToArray();
            Names = names.ToArray();
            _hex = hexes.ToArray();
        }

        static bool Parse(string hex, out Color c)
        {
            c = default;
            if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return false;
            c = new Color(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f, 1f);
            return true;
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
