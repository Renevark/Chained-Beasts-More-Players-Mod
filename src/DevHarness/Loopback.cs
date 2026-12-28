using System;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Task = Il2CppSystem.Threading.Tasks.Task;

namespace CbDev
{
    // Host and client on one machine: UnityTransportController over 127.0.0.1 in place of its Relay calls.
    public static class Loopback
    {
        const string Address = "127.0.0.1";
        const ushort Port = 7777;
        static bool _patched;
        static string _name = "Loop";

        static NetworkManagerEx Net => Singleton<NetworkManagerEx>.Instance;

        // call CbDev.Loopback.Use <name>: swap the live transport for the direct one. Main menu only.
        public static string Use(string name)
        {
            if (!string.IsNullOrWhiteSpace(name)) _name = name.Trim();
            var net = Net;
            if (net == null) return "no NetworkManagerEx";
            if (net.transport != null && net.transport.TryCast<UnityTransportController>() != null) return "already direct";
            if (!_patched)
            {
                var h = new Harmony(Plugin.Guid + ".loop");
                h.Patch(AccessTools.Method(typeof(UnityTransportController), nameof(UnityTransportController.CreateOnlineLobby)),
                    prefix: new HarmonyMethod(typeof(Loopback), nameof(HostPre)));
                h.Patch(AccessTools.Method(typeof(UnityTransportController), nameof(UnityTransportController.JoinLobby)),
                    prefix: new HarmonyMethod(typeof(Loopback), nameof(JoinPre)));
                _patched = true;
            }
            // NetworkManagerEx.RebuildTransportAsync (A3ABD0): shutdown of the old controller, then startup of the new one.
            net.transport?.OnApplicationShutdown();
            var direct = new UnityTransportController();
            net.transport = direct.Cast<ITransportController>();
            direct.OnApplicationStartup(net);
            return "direct transport in use as " + _name;
        }

        public static string State(string _)
        {
            var net = Net;
            var direct = net?.transport?.TryCast<UnityTransportController>();
            if (direct == null) return "transport: " + (net?.transport == null ? "none" : net.transport.Cast<Il2CppSystem.Object>().GetIl2CppType().Name);
            var nm = net.manager;
            return $"direct type={direct.connectionType} state={direct.connectionState} open={direct.isLobbyOpen} "
                 + $"host={nm.IsHost} server={nm.IsServer} client={nm.IsConnectedClient} local={nm.LocalClientId} "
                 + $"clients={direct.connectedClients?.Count} flavour={direct.localPayload.buildFlavour}";
        }

        // <CreateOnlineLobby>d__23 (A448B0) without UGSAuth and the Relay allocation.
        static bool HostPre(UnityTransportController __instance, ref Task __result)
        {
            __result = Task.CompletedTask;
            try
            {
                var t = __instance;
                var nm = t.manager.manager;
                if (t.connectionType != ITransportController.eConnectionType.NONE || nm.IsConnectedClient)
                {
                    Plugin.L.LogWarning($"loopback host refused: type {t.connectionType}");
                    return false;
                }
                t.connectionState = ITransportController.eConnectionState.PENDING;
                t.transport.SetConnectionData(Address, Port, Address);
                if (!nm.StartHost())
                {
                    t.connectionState = ITransportController.eConnectionState.ERROR;
                    Plugin.L.LogError("loopback host: StartHost failed");
                    return false;
                }
                t.sessionJoinCode = "LOOPBK";
                t.isLobbyOpen = true;
                Singleton<GameManager>.Instance.SetState((GameManager.eState)2);
                t.connectionType = ITransportController.eConnectionType.ONLINE;
                t.manager.LobbyCreated();
                ClientIdentifier.Reset();
                t.sessionPlayers.Clear();
                var me = ClientIdentifier.Assign(nm.LocalClientId);
                var payload = Named(t);
                me.DisplayName = payload.displayName;
                me.PlayerID = payload.playerID;
                me.platform = (int)Application.platform;
                me.networkPlatform = 2;
                me.xuid = payload.xuid;
                t.clientPayloads.Clear();
                t.clientPayloads.Add(nm.LocalClientId, payload);
                t.connectedClients.Add(me);
                t.manager.ClientConnected(me);
                t.connectionState = ITransportController.eConnectionState.CONNECTED;
                Plugin.L.LogInfo($"loopback host up on {Address}:{Port}");
            }
            catch (Exception e) { Plugin.L.LogError("loopback host: " + e); }
            return false;
        }

        // <JoinLobby>d__30 (A46E10) and <JoinLobbyAsync>d__31 (A46950) without UGSAuth and the Relay join.
        static bool JoinPre(UnityTransportController __instance, string joinCode, ref Task __result)
        {
            __result = Task.CompletedTask;
            try
            {
                var t = __instance;
                var nm = t.manager.manager;
                if (t.connectionType != ITransportController.eConnectionType.NONE || nm.IsConnectedClient)
                {
                    Plugin.L.LogWarning($"loopback join refused: type {t.connectionType}");
                    return false;
                }
                t.connectionState = ITransportController.eConnectionState.PENDING;
                t.sessionJoinCode = joinCode;
                nm.NetworkConfig.ConnectionData = Named(t).ToBytes();
                t.transport.SetConnectionData(Address, Port, null);
                if (!nm.StartClient())
                {
                    t.connectionState = ITransportController.eConnectionState.ERROR;
                    Plugin.L.LogError("loopback join: StartClient failed");
                    return false;
                }
                t.connectionType = ITransportController.eConnectionType.ONLINE;
                Singleton<GameManager>.Instance.SetState((GameManager.eState)2);
                t.manager.LobbyJoined();
                Plugin.L.LogInfo($"loopback client connecting to {Address}:{Port}");
            }
            catch (Exception e) { Plugin.L.LogError("loopback join: " + e); }
            return false;
        }

        static UGSConnectionPayload Named(UnityTransportController t)
        {
            var payload = t.localPayload;
            payload.displayName = _name;
            payload.playerID = "loop-" + _name;
            t.localPayload = payload;
            return payload;
        }
    }
}
