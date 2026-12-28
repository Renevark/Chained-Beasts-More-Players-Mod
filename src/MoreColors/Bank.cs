using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace MoreColors
{
    // Recoloured copies of materials, textures and sprites, one per (source object, colour index).
    // Material copies are cheap and made up front; their textures are recoloured on first use (Bake).
    internal static class Bank
    {
        static readonly Dictionary<(int, int), Material> _mats = new Dictionary<(int, int), Material>();
        static readonly Dictionary<int, int> _pending = new Dictionary<int, int>();
        static readonly Dictionary<(int, int), Texture2D> _texs = new Dictionary<(int, int), Texture2D>();
        static readonly Dictionary<(int, int, bool), Sprite> _sprites = new Dictionary<(int, int, bool), Sprite>();
        static readonly Queue<Action> _later = new Queue<Action>();
        // Only colour maps are recoloured; noise, displacement and other data textures stay shared.
        static readonly string[] ColourProps = { "BaseMap", "MainTex", "ShadowTexture", "ClothesTexture", "ClothesShadowTexture" };

        internal static Material Clone(Material src, int colour)
        {
            var key = (src.GetInstanceID(), colour);
            if (_mats.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(src);
            m.name = src.name + " +" + Palette.NameOf(colour);
            m.hideFlags = HideFlags.HideAndDontSave;
            _mats[key] = m;
            _pending[m.GetInstanceID()] = colour;
            return m;
        }

        internal static void Bake(Material m)
        {
            if (m == null || _pending.Count == 0) return;
            int id = m.GetInstanceID();
            if (!_pending.TryGetValue(id, out int colour)) return;
            _pending.Remove(id);
            try
            {
                var sh = m.shader;
                int n = sh.GetPropertyCount();
                for (int i = 0; i < n; i++)
                {
                    if (sh.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
                    string prop = sh.GetPropertyName(i);
                    if (!IsColourMap(prop)) continue;
                    var t = m.GetTexture(prop);
                    if (t == null) continue;
                    var r = Tex(t, colour);
                    if (r != null) m.SetTexture(prop, r);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning($"Material {m.name} could not be recoloured: {e.Message}"); }
        }

        static bool IsColourMap(string prop)
        {
            foreach (var s in ColourProps) if (prop.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // Background work, one job per Step.
        internal static void Later(Action job) => _later.Enqueue(job);

        internal static void Later(Material m)
        {
            if (m != null && _pending.ContainsKey(m.GetInstanceID())) _later.Enqueue(() => Bake(m));
        }

        internal static void Step()
        {
            if (_later.Count > 0) _later.Dequeue()();
        }

        // Recolours what the renderers under `root` show. Parts switched off inside the model (other masks,
        // other cosmetics) are skipped; whether the model itself is active does not matter.
        internal static void BakeRenderers(Component root)
        {
            if (root == null || _pending.Count == 0) return;
            var top = root.transform;
            var rs = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (r == null || !ShownWithin(r.transform, top)) continue;
                var ms = r.sharedMaterials;
                for (int j = 0; j < ms.Length; j++) Bake(ms[j]);
            }
        }

        static bool ShownWithin(Transform t, Transform top)
        {
            while (t != null && t != top)
            {
                if (!t.gameObject.activeSelf) return false;
                t = t.parent;
            }
            return true;
        }

        internal static Texture2D Tex(Texture src, int colour)
        {
            var t2 = src.TryCast<Texture2D>();
            if (t2 == null) return null;
            var key = (src.GetInstanceID(), colour);
            if (_texs.TryGetValue(key, out var t) && t != null) return t;
            t = Recolor.ReadableCopy(src, new RectInt(0, 0, src.width, src.height), src.mipmapCount > 1);
            Recolor.Apply(t, Palette.Of(colour));
            if (Plugin.CompressTextures.Value && (t.width & 3) == 0 && (t.height & 3) == 0)
            {
                t.Apply(true, false);
                t.Compress(false);
                t.Apply(false, true);
            }
            else t.Apply(true, true);
            t.name = src.name + " +" + Palette.NameOf(colour);
            t.hideFlags = HideFlags.HideAndDontSave;
            _texs[key] = t;
            return t;
        }

        // The copy keeps the source sprite's full rect, pivot and border so it lays out identically.
        internal static Sprite Sprite(Sprite src, int colour, bool body = false)
        {
            if (src == null) return null;
            var key = (src.GetInstanceID(), colour, body);
            if (_sprites.TryGetValue(key, out var s) && s != null) return s;
            try
            {
                if (src.packed && src.packingRotation != SpritePackingRotation.None)
                    throw new NotSupportedException("it is rotated in its atlas");
                var tr = src.textureRect;
                var off = src.textureRectOffset;
                var full = src.rect;
                int w = Mathf.RoundToInt(full.width), h = Mathf.RoundToInt(full.height);
                var region = new RectInt(Mathf.RoundToInt(tr.x), Mathf.RoundToInt(tr.y), Mathf.RoundToInt(tr.width), Mathf.RoundToInt(tr.height));
                var tex = Recolor.ReadableCopy(src.texture, region, false, w, h, Mathf.RoundToInt(off.x), Mathf.RoundToInt(off.y));
                Recolor.Apply(tex, body ? Palette.Of(colour) : Palette.Ui(colour));
                tex.Apply(false, true);
                tex.name = src.name + " +" + Palette.NameOf(colour);
                tex.hideFlags = HideFlags.HideAndDontSave;
                var pivot = new Vector2(src.pivot.x / w, src.pivot.y / h);
                s = UnityEngine.Sprite.Create(tex, new Rect(0, 0, w, h), pivot, src.pixelsPerUnit, 0, SpriteMeshType.FullRect, src.border);
                s.name = tex.name;
                s.hideFlags = HideFlags.HideAndDontSave;
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"Sprite {src.name} could not be recoloured ({e.Message}); using the original.");
                s = src;
            }
            _sprites[key] = s;
            return s;
        }
    }
}
