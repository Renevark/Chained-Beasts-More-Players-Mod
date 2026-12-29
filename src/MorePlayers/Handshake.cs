using System;
using System.Globalization;
using System.Text;
using HarmonyLib;
using Unity.Netcode;

namespace MorePlayers
{
    // Tags the build flavour, so the game's own version check keeps games with another player limit or other settings out.
    internal static class Handshake
    {
        // Raised with any change to the network format or to what feeds the per-machine level generation.
        const char Protocol = 'a';
        const int StockLobbySize = 4;
        const int StockColours = 4;
        const int PayloadSize = 0x90;   // UGSConnectionPayload.ToBytes
        static string _tagged;
        static bool _on;

        internal static string Flavour => _tagged;

        internal static bool Install(Harmony harmony)
        {
            try
            {
                string stock = GladiatorConsts.BuildFlavour;
                string text = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3:X8}|{4:R}|{5:R}|{6:R}|{7:R}|{8}|{9:N}",
                    Plugin.Version, Protocol, Plugin.Capacity, Patcher.Digest(), Plugin.Base5, Plugin.Base6, Plugin.Factor5, Plugin.Factor6,
                    Colours(), typeof(Plugin).Module.ModuleVersionId);
                _tagged = $"{stock}+{Plugin.Capacity}{Protocol}-{Fnv(Encoding.UTF8.GetBytes(text)) & 0xFFFFFFF:x7}";
                // UGSConnectionPayload.GetUtf8Bytes (A50230) cuts a longer string short without a word.
                if (string.IsNullOrEmpty(stock) || Encoding.UTF8.GetByteCount(_tagged) >= UGSConnectionPayload.BUILD_FLAVOUR_SIZE)
                {
                    Plugin.L.LogError($"Build flavour '{_tagged}' does not fit the connection payload.");
                    return false;
                }
                var self = typeof(Handshake);
                var flavour = AccessTools.PropertyGetter(typeof(GladiatorConsts), nameof(GladiatorConsts.BuildFlavour));
                var start = AccessTools.Method(typeof(NetworkManager), nameof(NetworkManager.StartClient));
                var create = AccessTools.Method(TypeIn("com.rlabrecque.steamworks.net", "Steamworks.SteamMatchmaking"), "CreateLobby");
                if (flavour == null || start == null || create == null) throw new MissingMethodException("a handshake target is missing");
                foreach (var target in new System.Reflection.MethodBase[] { flavour, start, create }) Detours.Check(target);
                harmony.Patch(flavour, postfix: new HarmonyMethod(self, nameof(FlavourPost)));
                harmony.Patch(start, prefix: new HarmonyMethod(self, nameof(StartClientPre)));
                harmony.Patch(create, prefix: new HarmonyMethod(self, nameof(LobbySizePre)));
                _on = true;
                string now = GladiatorConsts.BuildFlavour;
                if (now != _tagged)
                {
                    _on = false;
                    Plugin.L.LogError($"Build flavour reads '{now}', not '{_tagged}'.");
                    return false;
                }
                Plugin.L.LogInfo($"Online build flavour {_tagged} (from {text}).");
                return true;
            }
            catch (Exception e)
            {
                _on = false;
                Plugin.L.LogError("Build flavour tag failed: " + e.Message);
                return false;
            }
        }

        internal static void Off() => _on = false;

        // The host hands out colour indices up to its own table length (Lobby.AssignColour); a client with a shorter table reads past it.
        internal static int Colours()
        {
            if (!BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey(Plugin.MoreColors)) return StockColours;
            return (int)AccessTools.Property(TypeIn("MoreColors", "MoreColors.Palette"), "Count").GetValue(null);
        }

        // AccessTools.TypeByName reads every type of every loaded assembly; this asks the one assembly.
        static Type TypeIn(string assembly, string type)
        {
            foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (loaded.GetName().Name == assembly) return loaded.GetType(type) ?? AccessTools.TypeByName(type);
            try { return System.Reflection.Assembly.Load(assembly).GetType(type) ?? AccessTools.TypeByName(type); }
            catch (Exception) { return AccessTools.TypeByName(type); }
        }

        static uint Fnv(byte[] data)
        {
            uint h = 2166136261;
            foreach (byte b in data) h = (h ^ b) * 16777619;
            return h;
        }

        // GladiatorConsts.get_BuildFlavour (9F1DD0): read for the connection payload, by ConnectionApproval and for the lobby data.
        static void FlavourPost(ref string __result)
        {
            try { if (_on) __result = _tagged; }
            catch (Exception e) { Plugin.L.LogError("Build flavour: " + e.Message); }
        }

        // The payload is built when the transport starts; a client must never go out with the stock flavour.
        static bool StartClientPre(NetworkManager __instance, ref bool __result)
        {
            if (!_on) return true;
            try
            {
                var data = __instance.NetworkConfig?.ConnectionData;
                int at = UGSConnectionPayload.VERSION_SIZE, size = UGSConnectionPayload.BUILD_FLAVOUR_SIZE;
                if (data == null || data.Length != PayloadSize) return true;
                var want = Encoding.UTF8.GetBytes(_tagged);
                bool same = true;
                for (int i = 0; i < size; i++) same &= data[at + i] == (i < want.Length ? want[i] : (byte)0);
                if (same) return true;
                for (int i = 0; i < size; i++) data[at + i] = i < want.Length ? want[i] : (byte)0;
                Plugin.L.LogWarning("Connection payload carried another build flavour; set to " + _tagged + ".");
                return true;
            }
            catch (Exception e)
            {
                Plugin.L.LogError("Connection payload could not be checked, not connecting: " + e.Message);
                __result = false;
                return false;
            }
        }

        // SteamMatchmaking.CreateLobby(type, 4): the type is derived from the same register, so the argument is raised here.
        static void LobbySizePre(ref int __1)
        {
            try { if (_on && __1 == StockLobbySize) __1 = Plugin.Capacity; }
            catch (Exception e) { Plugin.L.LogError("Lobby size: " + e.Message); }
        }
    }
}
