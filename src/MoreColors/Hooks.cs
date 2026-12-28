using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace MoreColors
{
    // Harmony entry points. Each one swallows its own errors so a fault here never breaks the game's call.
    internal static class Hooks
    {
        static readonly Dictionary<string, int> _fails = new Dictionary<string, int>();

        internal static void Fail(string where, Exception e)
        {
            _fails.TryGetValue(where, out int n);
            _fails[where] = n + 1;
            if (n < 3) Plugin.L.LogError($"{where}: {e}");
        }

        // The patched model methods call each other; only the outermost call does the work.
        internal static int ModelDepth;

        internal static void ModelPre(AgentModel __instance)
        {
            try { if (ModelDepth++ == 0) Models.Prepare(__instance); }
            catch (Exception e) { Fail(nameof(ModelPre), e); }
        }

        internal static void ModelPost(AgentModel __instance)
        {
            try
            {
                if (ModelDepth > 0) ModelDepth--;
                if (ModelDepth == 0) Models.Finish(__instance);
            }
            catch (Exception e) { Fail(nameof(ModelPost), e); }
        }

        // Hair objects exist per vanilla colour only; extra colours wear colour 0's.
        internal static void HairPre(ref int colourIndex)
        {
            try { if (colourIndex >= Palette.Vanilla && Lib.Ensure()) colourIndex = 0; }
            catch (Exception e) { Fail(nameof(HairPre), e); }
        }

        internal static void MaskPre(AgentModelMask __instance, int colourIndex)
        {
            try
            {
                if (!Lib.Ensure()) return;
                var mats = __instance.materials;
                if (mats == null) return;
                if (mats.Length == Palette.Vanilla)
                {
                    mats = Lib.Materials(mats);
                    __instance.materials = mats;
                }
                if (Palette.IsExtra(colourIndex)) Lib.BakeAt(mats, colourIndex);
            }
            catch (Exception e) { Fail(nameof(MaskPre), e); }
        }

        internal static void CursorPre(UIPlayerCursor __instance, int colourIndex)
        {
            try
            {
                if (!Lib.Ensure()) return;
                var a = __instance.pointerHands;
                var grown = Lib.Sprites(a, colourIndex);
                if (grown != a) __instance.pointerHands = grown;
                a = __instance.readyHands;
                grown = Lib.Sprites(a, colourIndex);
                if (grown != a) __instance.readyHands = grown;
            }
            catch (Exception e) { Fail(nameof(CursorPre), e); }
        }

        internal static void EndRunPre(EndRunPlayerModel __instance, int colourIndex)
        {
            try
            {
                if (!Lib.Ensure()) return;
                var mats = __instance.crownPlayerMaterials;
                if (mats == null) return;
                if (mats.Length == Palette.Vanilla)
                {
                    mats = Lib.Materials(mats);
                    __instance.crownPlayerMaterials = mats;
                }
                if (Palette.IsExtra(colourIndex)) Lib.BakeAt(mats, colourIndex);
            }
            catch (Exception e) { Fail(nameof(EndRunPre), e); }
        }

        // ApplyLook shows hair i only when colourIndex == i, which never matches an extra colour.
        internal static void EndRunPost(EndRunPlayerModel __instance, Gender gender, int colourIndex, bool hideMask)
        {
            try
            {
                if (!hideMask || !Palette.IsExtra(colourIndex) || !Lib.Ensure()) return;
                var hair = gender == Gender.M ? __instance.hairMale : __instance.hairFemale;
                if (hair != null && hair.Length > 0 && hair[0] != null) hair[0].SetActive(true);
            }
            catch (Exception e) { Fail(nameof(EndRunPost), e); }
        }

        internal static bool ColourSelectedPre(GameServerLobby __instance, ClientIdentifier clientID, int colourIndex)
        {
            try { return Lobby.Selected(__instance, clientID, colourIndex); }
            catch (Exception e) { Fail(nameof(ColourSelectedPre), e); return true; }
        }

        internal static bool NavigationPre(GameServerLobby __instance, ClientIdentifier clientID, int navigationIdx)
        {
            try { return Lobby.Navigate(__instance, clientID, navigationIdx); }
            catch (Exception e) { Fail(nameof(NavigationPre), e); return true; }
        }

        internal static bool ColourHoverPre(GameServerLobby __instance, int colourIndex)
        {
            try { return Lobby.Hover(__instance, colourIndex); }
            catch (Exception e) { Fail(nameof(ColourHoverPre), e); return true; }
        }

        internal static void AssignColourPre(ref int colorIndexPreference)
        {
            try { colorIndexPreference = Lobby.Connected(colorIndexPreference); }
            catch (Exception e) { Fail(nameof(AssignColourPre), e); }
        }

        // AssignPlayerColor is only called from OnClientConnected (6F19E0), which knows the client.
        internal static void ConnectedPre(ClientIdentifier clientID) => Lobby.Connecting = clientID;

        internal static void ConnectedPost() => Lobby.Connecting = null;

        internal static void CommitPost(GameServerLobby __instance)
        {
            try { Lobby.Remember(__instance); }
            catch (Exception e) { Fail(nameof(CommitPost), e); }
        }

        // OnClientConnectedDataRpc reaches the host once per new connection.
        internal static void NewClientDataPre(NetworkSession __instance, ClientIdentifier clientID, NetworkSession.ClientData data)
        {
            try { if (__instance.IsServer && !Lobby.InRun) Lobby.Forget(clientID); }
            catch (Exception e) { Fail(nameof(NewClientDataPre), e); }
            ClientDataPre(__instance, data);
        }

        // A client does not send an extra index as its colour preference: the host may not have the mod.
        internal static void ClientDataPre(NetworkSession __instance, NetworkSession.ClientData data)
        {
            try
            {
                if (data == null || data.ColorPreference < Palette.Vanilla || __instance.IsServer) return;
                data.ColorPreference %= Palette.Vanilla;
            }
            catch (Exception e) { Fail(nameof(ClientDataPre), e); }
        }

        internal static void SaveLoadedPost()
        {
            try { SaveGuard.Loaded(); }
            catch (Exception e) { Fail(nameof(SaveLoadedPost), e); }
        }

        internal static void SavePre()
        {
            try { SaveGuard.Sync(true); }
            catch (Exception e) { Fail(nameof(SavePre), e); }
        }

        internal static void PageInitPre(UIGameServerLobbyPage __instance)
        {
            try { Lobby.ExtendPage(__instance); }
            catch (Exception e) { Fail(nameof(PageInitPre), e); }
        }

        internal static void WriteFilePre(string fileName, ref Il2CppStructArray<byte> data)
        {
            try { SaveGuard.OnWrite(fileName, ref data); }
            catch (Exception e) { Fail(nameof(WriteFilePre), e); }
        }
    }
}
