using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace MoreColors
{
    // Grows the colour-indexed arrays so indices 4+ resolve to recoloured copies of entry 0.
    internal static class Lib
    {
        static IntPtr _done;
        static bool _ready, _off;
        static readonly HashSet<int> _used = new HashSet<int>();

        // True once the game library's colour tables hold every colour. Nothing lets an extra index through before that.
        internal static bool Ensure()
        {
            if (_off) return false;
            var lib = Singleton<GameLibrary>.Instance;
            if (lib == null) return false;
            if (lib.Pointer == _done) return _ready;
            _done = lib.Pointer;
            _ready = false;
            _used.Clear();
            try { _ready = Grow(lib); }
            catch (Exception e) { Plugin.L.LogError("The colour tables could not be extended: " + e); }
            if (_ready) Plugin.L.LogInfo($"Colour table extended to {Palette.Count} entries.");
            else
            {
                _off = true;
                Plugin.L.LogError("Extra colours are off for this session.");
            }
            return _ready;
        }

        static bool Grow(GameLibrary lib)
        {
            var cols = lib.playerColors;
            var dark = lib.playerColorsDark;
            var avatars = lib.playerAvatars;
            var mats = new[] { lib.playerMaterials, lib.playerMaterialsFemale, lib.playerMaterialsTutorial, lib.playerMaterialsFemaleTutorial, lib.shieldMaterials };
            bool stock = cols != null && cols.Length == Palette.Vanilla && dark != null && dark.Length == Palette.Vanilla
                && avatars != null && avatars.Length == Palette.Vanilla;
            foreach (var m in mats) stock &= m != null && m.Length == Palette.Vanilla && m[0] != null;
            if (!stock)
            {
                Plugin.L.LogError($"The game's colour tables do not hold {Palette.Vanilla} colours each.");
                return false;
            }
            if (!Recolor.SetSource(cols[0])) return false;

            lib.playerMaterials = Materials(mats[0]);
            lib.playerMaterialsFemale = Materials(mats[1]);
            lib.playerMaterialsTutorial = Materials(mats[2]);
            lib.playerMaterialsFemaleTutorial = Materials(mats[3]);
            lib.shieldMaterials = Materials(mats[4]);
            lib.playerAvatars = Sprites(avatars, -1);
            lib.playerColorsDark = Colors(dark, false);
            lib.playerColors = Colors(cols, true);
            for (int i = Palette.Vanilla; i < Palette.Count; i++)
            {
                int ci = i;
                Bank.Later(() => Avatar(ci));
            }
            return true;
        }

        static void Avatar(int ci)
        {
            var lib = Singleton<GameLibrary>.Instance;
            if (lib != null && lib.Pointer == _done) Sprites(lib.playerAvatars, ci);
        }

        // First use of a colour: its library materials are recoloured in the background, so variants that are
        // not on screen yet (other gender, unmasked, shield) are ready before they can be shown.
        internal static void UseColour(int ci)
        {
            if (!Palette.IsExtra(ci) || !Ensure() || !_used.Add(ci)) return;
            var lib = Singleton<GameLibrary>.Instance;
            if (lib == null) return;
            foreach (var a in new[] { lib.shieldMaterials, lib.playerMaterials, lib.playerMaterialsFemale, lib.playerMaterialsTutorial, lib.playerMaterialsFemaleTutorial })
                if (a != null && ci < a.Length) Bank.Later(a[ci]);
        }

        internal static void BakeAt(Il2CppReferenceArray<Material> a, int ci)
        {
            if (a != null && ci >= 0 && ci < a.Length) Bank.Bake(a[ci]);
        }

        // A four-entry array comes back with every colour; anything else comes back as it is.
        internal static Il2CppReferenceArray<Material> Materials(Il2CppReferenceArray<Material> a)
        {
            if (a == null || a.Length != Palette.Vanilla) return a;
            var r = new Il2CppReferenceArray<Material>(Palette.Count);
            for (int i = 0; i < Palette.Vanilla; i++) r[i] = a[i];
            if (a[0] != null)
                for (int i = Palette.Vanilla; i < Palette.Count; i++) r[i] = Bank.Clone(a[0], i);
            return r;
        }

        // Extra entries start as entry 0; the entry for `ci` is swapped for its recoloured sprite on demand.
        internal static Il2CppReferenceArray<Sprite> Sprites(Il2CppReferenceArray<Sprite> a, int ci)
        {
            if (a == null || a.Length == 0) return a;
            if (a.Length == Palette.Vanilla)
            {
                var r = new Il2CppReferenceArray<Sprite>(Palette.Count);
                for (int i = 0; i < Palette.Count; i++) r[i] = a[i < Palette.Vanilla ? i : 0];
                a = r;
            }
            if (Palette.IsExtra(ci) && ci < a.Length && a[0] != null) a[ci] = Bank.Sprite(a[0], ci);
            return a;
        }

        static Il2CppStructArray<Color> Colors(Il2CppStructArray<Color> a, bool exact)
        {
            var r = new Il2CppStructArray<Color>(Palette.Count);
            for (int i = 0; i < Palette.Vanilla; i++) r[i] = a[i];
            for (int i = Palette.Vanilla; i < Palette.Count; i++)
            {
                var c = exact ? Palette.Of(i) : Recolor.Map(a[0], Palette.Of(i));
                c.a = a[0].a;
                r[i] = c;
            }
            return r;
        }
    }
}
