using System;
using System.Runtime.InteropServices;

namespace MorePlayers
{
    // Rewrites the player-count literals listed in sites.txt. Every site is checked first; one mismatch leaves the game untouched.
    internal static unsafe partial class Patcher
    {
        internal readonly struct Site
        {
            internal readonly uint Rva; internal readonly byte[] Raw; internal readonly int Imm; internal readonly char Kind;
            internal Site(uint rva, byte[] raw, int imm, char kind) { Rva = rva; Raw = raw; Imm = imm; Kind = kind; }
        }

        internal readonly struct Cave
        {
            internal readonly uint Rva; internal readonly byte[] Raw; internal readonly byte[] Head; internal readonly uint Taken;
            internal Cave(uint rva, byte[] raw, byte[] head, uint taken) { Rva = rva; Raw = raw; Head = head; Taken = taken; }
        }

        const uint ReadWriteExecute = 0x40, ExecuteRead = 0x20, CommitReserve = 0x3000, Release = 0x8000;
        const int CaveSize = 16;
        static bool _applied;

        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32")] static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect, out uint old);
        [DllImport("kernel32")] static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32")] static extern bool VirtualFree(IntPtr address, UIntPtr size, uint type);
        [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32")] static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);

        internal static bool Apply(int capacity)
        {
            if (_applied) return true;
            byte* image = (byte*)GetModuleHandleW("GameAssembly.dll");
            if (image == null) { Plugin.L.LogError("GameAssembly.dll is not loaded."); return false; }
            // PE header: e_lfanew at 0x3C, SizeOfImage at optional header + 0x38.
            uint size = *(uint*)(image + *(int*)(image + 0x3C) + 0x18 + 0x38);

            int bad = 0;
            foreach (var s in Sites) bad += Check(image, size, s.Rva, s.Raw);
            foreach (var c in Caves) bad += Check(image, size, c.Rva, c.Raw);
            if (bad > 0)
            {
                Plugin.L.LogError($"{bad} of {Sites.Length + Caves.Length} code sites do not match this game version. Nothing was changed.");
                return false;
            }

            byte* cave = Caves.Length == 0 ? null : AllocNear(image, Caves.Length * CaveSize);
            if (Caves.Length > 0 && cave == null) { Plugin.L.LogError("No memory near the game code. Nothing was changed."); return false; }

            // Every page is made writable before the first byte changes, so a refusal leaves the game whole.
            var old = new uint[Sites.Length + Caves.Length];
            int open = 0;
            for (; open < old.Length; open++)
                if (!VirtualProtect((IntPtr)At(image, open), (UIntPtr)Length(open), ReadWriteExecute, out old[open])) break;
            if (open < old.Length)
            {
                for (int i = open - 1; i >= 0; i--) VirtualProtect((IntPtr)At(image, i), (UIntPtr)Length(i), old[i], out _);
                if (cave != null) VirtualFree((IntPtr)cave, UIntPtr.Zero, Release);
                Plugin.L.LogError("The game code could not be made writable. Nothing was changed.");
                return false;
            }

            foreach (var s in Sites)
            {
                if (s.Kind == 'X') { for (int i = 0; i < s.Raw.Length; i++) image[s.Rva + i] = 0x90; continue; }
                image[s.Rva + s.Imm] = (byte)(s.Kind == 'N' ? capacity : s.Kind == 'M' ? capacity - 1 : s.Kind == 'R' ? capacity - 3 : capacity * 3);
            }
            for (int i = 0; i < Caves.Length; i++)
            {
                var c = Caves[i];
                byte* at = cave + i * CaveSize, site = image + c.Rva;
                int n = 0;
                foreach (byte b in c.Head) at[n++] = b;
                at[n++] = (byte)(capacity - 1);
                at[n++] = 0x0F; at[n++] = 0x87;
                *(int*)(at + n) = (int)(image + c.Taken - (at + n + 4)); n += 4;
                at[n++] = 0xE9;
                *(int*)(at + n) = (int)(site + c.Raw.Length - (at + n + 4));
                site[0] = 0xE9;
                *(int*)(site + 1) = (int)(at - (site + 5));
            }

            // Sites share pages: the first one opened holds the page's own protection, so it goes back last.
            for (int i = old.Length - 1; i >= 0; i--)
            {
                VirtualProtect((IntPtr)At(image, i), (UIntPtr)Length(i), old[i], out _);
                FlushInstructionCache(GetCurrentProcess(), (IntPtr)At(image, i), (UIntPtr)Length(i));
            }
            if (cave != null) VirtualProtect((IntPtr)cave, (UIntPtr)(Caves.Length * CaveSize), ExecuteRead, out _);
            _applied = true;
            Plugin.L.LogInfo($"{Sites.Length + Caves.Length} code sites set for {capacity} players.");
            return true;
        }

        // Identifies the game build and the set of sites; part of the online build flavour.
        internal static uint Digest()
        {
            uint h = 2166136261;
            void Add(uint v) { for (int i = 0; i < 4; i++) { h = (h ^ (byte)(v >> (8 * i))) * 16777619; } }
            foreach (var s in Sites) { Add(s.Rva); Add(s.Kind); Add((uint)s.Imm); foreach (byte b in s.Raw) Add(b); }
            foreach (var c in Caves) { Add(c.Rva); Add(c.Taken); foreach (byte b in c.Raw) Add(b); }
            return h;
        }

        static byte* At(byte* image, int i) => image + (i < Sites.Length ? Sites[i].Rva : Caves[i - Sites.Length].Rva);

        static int Length(int i) => i < Sites.Length ? Sites[i].Raw.Length : Caves[i - Sites.Length].Raw.Length;

        static int Check(byte* image, uint size, uint rva, byte[] raw)
        {
            if (rva + (uint)raw.Length > size) { Plugin.L.LogWarning($"Site {rva:X} is outside the module."); return 1; }
            for (int i = 0; i < raw.Length; i++)
                if (image[rva + i] != raw[i]) { Plugin.L.LogWarning($"Site {rva:X} differs."); return 1; }
            return 0;
        }

        // A rel32 jump reaches 2 GB, so the cave has to sit close to the module.
        static byte* AllocNear(byte* image, int size)
        {
            for (long step = 1; step < 0x6000; step++)
            {
                long want = (long)image - step * 0x10000;
                if (want <= 0x10000) break;
                var p = VirtualAlloc((IntPtr)want, (UIntPtr)size, CommitReserve, ReadWriteExecute);
                if (p != IntPtr.Zero) return (byte*)p;
            }
            return null;
        }
    }
}
