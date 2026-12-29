using System;
using HarmonyLib;

namespace CbDev
{
    // The member limit that reaches Steam's CreateLobby, read at NativeMethods (C419A0) with the call itself blocked.
    public static class SteamCheck
    {
        static Harmony _h;
        static int _seen = -1, _type = -1, _calls;

        // call CbDev.SteamCheck.Block on|off: no Steam lobby is created while on; the game sees an invalid call handle.
        public static string Block(string arg)
        {
            var native = AccessTools.Method(AccessTools.TypeByName("Steamworks.NativeMethods"), "ISteamMatchmaking_CreateLobby");
            if (native == null) return "no NativeMethods.ISteamMatchmaking_CreateLobby";
            if (arg.Trim() == "off")
            {
                _h?.Unpatch(native, HarmonyPatchType.Prefix, _h.Id);
                _h = null;
                return "block off";
            }
            if (_h != null) return "block already on";
            _h = new Harmony(Plugin.Guid + ".steamcheck");
            _h.Patch(native, prefix: new HarmonyMethod(typeof(SteamCheck), nameof(NativePre)));
            _seen = _type = -1; _calls = 0;
            return "block on";
        }

        // call CbDev.SteamCheck.Seen x: what the blocked call was given.
        public static string Seen(string _) => _h == null ? "block is off" : $"calls={_calls} type={_type} members={_seen}";

        // call CbDev.SteamCheck.Ask <members>: SteamMatchmaking.CreateLobby(Private, members) with the block on.
        public static string Ask(string arg)
        {
            if (_h == null) return "block is off: not calling";
            var type = AccessTools.TypeByName("Steamworks.SteamMatchmaking");
            var create = AccessTools.Method(type, "CreateLobby");
            if (create == null) return "no SteamMatchmaking.CreateLobby";
            int asked = int.Parse(arg.Trim());
            create.Invoke(null, new object[] { Enum.ToObject(create.GetParameters()[0].ParameterType, 0), asked });
            return $"asked {asked}: " + Seen(null);
        }

        static bool NativePre(int __1, int __2, ref ulong __result)
        {
            _calls++; _type = __1; _seen = __2;
            __result = 0;
            return false;
        }
    }
}
