using System;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace MoreColors
{
    // Each pixel is read as a mix of the source player colour, the shared shadow purple and white;
    // only the source-colour share is swapped for the new colour, so shading and neutral details stay.
    internal static class Recolor
    {
        static readonly Vector3 Shadow = new Vector3(0x34 / 255f, 0x20 / 255f, 0x50 / 255f);
        static Vector3 _src, _k;

        internal static bool SetSource(Color c)
        {
            var src = new Vector3(c.r, c.g, c.b);
            var n = Vector3.Cross(Shadow, Vector3.one);
            float det = Vector3.Dot(src, n);
            if (Mathf.Abs(det) < 1e-4f)
            {
                Plugin.L.LogError("The game's first player colour cannot be told apart from its shadow colour.");
                return false;
            }
            _src = src;
            _k = n / det;
            return true;
        }

        internal static Color Map(Color c, Color to)
        {
            float a = Mathf.Max(0f, c.r * _k.x + c.g * _k.y + c.b * _k.z);
            return new Color(
                Mathf.Clamp01(c.r + a * (to.r - _src.x)),
                Mathf.Clamp01(c.g + a * (to.g - _src.y)),
                Mathf.Clamp01(c.b + a * (to.b - _src.z)), c.a);
        }

        // CPU-readable RGBA32 copy of a texture region, in the texture's own colour encoding.
        // With a larger destination the region lands at (dstX, dstY) on a transparent background.
        internal static Texture2D ReadableCopy(Texture src, RectInt region, bool mips, int dstW = 0, int dstH = 0, int dstX = 0, int dstY = 0)
        {
            if (dstW <= 0) dstW = region.width;
            if (dstH <= 0) dstH = region.height;
            bool srgb = GraphicsFormatUtility.IsSRGBFormat(src.graphicsFormat);
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32,
                srgb ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            Texture2D copy;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                copy = new Texture2D(dstW, dstH, TextureFormat.RGBA32, mips, !srgb);
                if (dstW != region.width || dstH != region.height)
                    copy.SetPixels32(new Il2CppStructArray<Color32>((long)dstW * dstH), 0);
                copy.ReadPixels(new Rect(region.x, region.y, region.width, region.height), dstX, dstY, false);
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
            copy.wrapMode = src.wrapMode;
            copy.filterMode = src.filterMode;
            copy.anisoLevel = src.anisoLevel;
            return copy;
        }

        internal static unsafe void Apply(Texture2D tex, Color to)
        {
            var px = tex.GetPixels32(0);
            int n = px.Length;
            // il2cpp array payload starts after klass, monitor, bounds, max_length
            IntPtr data = IntPtr.Add(px.Pointer, 4 * IntPtr.Size);
            float kr = _k.x / 255f, kg = _k.y / 255f, kb = _k.z / 255f;
            float dr = (to.r - _src.x) * 255f, dg = (to.g - _src.y) * 255f, db = (to.b - _src.z) * 255f;
            const int Chunk = 1 << 16;
            Parallel.For(0, (n + Chunk - 1) / Chunk, c =>
            {
                byte* p = (byte*)data.ToPointer() + (long)c * Chunk * 4;
                int count = Math.Min(Chunk, n - c * Chunk);
                for (int i = 0; i < count; i++, p += 4)
                {
                    float a = p[0] * kr + p[1] * kg + p[2] * kb;
                    if (a <= 0.004f) continue;
                    p[0] = Clamp(p[0] + a * dr);
                    p[1] = Clamp(p[1] + a * dg);
                    p[2] = Clamp(p[2] + a * db);
                }
            });
            tex.SetPixels32(px, 0);
        }

        static byte Clamp(float v) => v <= 0f ? (byte)0 : v >= 255f ? (byte)255 : (byte)(v + 0.5f);
    }
}
