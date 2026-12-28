using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Iced.Intel;
using Il2CppInterop.Common;

namespace MorePlayers
{
    // The loader's detour moves a function's first six bytes; a relative branch among them then goes wrong (8E5360, `je` at +3).
    internal static class Detours
    {
        const int Covered = 6;

        // Null when a hook can go on the method, else why not.
        internal static string Unsafe(MethodBase method)
        {
            var field = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(method);
            if (field == null) return "no game method behind it";
            IntPtr info = (IntPtr)field.GetValue(null);
            IntPtr code = info == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(info);
            if (code == IntPtr.Zero) return "no game code behind it";
            var bytes = new byte[Covered + 15];
            Marshal.Copy(code, bytes, 0, bytes.Length);
            if (bytes[0] == 0xFF && bytes[1] == 0x25) return null;   // already detoured
            var decoder = Decoder.Create(64, new ByteArrayCodeReader(bytes));
            decoder.IP = (ulong)code.ToInt64();
            while ((long)decoder.IP - code.ToInt64() < Covered)
            {
                long at = (long)decoder.IP - code.ToInt64();
                decoder.Decode(out var ins);
                if (ins.IsInvalid) return $"bytes at +{at} do not decode";
                if (ins.FlowControl != FlowControl.Next) return $"`{ins}` at +{at} is inside the detour";
            }
            return null;
        }

        internal static void Check(MethodBase method)
        {
            string why = Unsafe(method);
            if (why != null) throw new InvalidOperationException(why);
        }
    }
}
