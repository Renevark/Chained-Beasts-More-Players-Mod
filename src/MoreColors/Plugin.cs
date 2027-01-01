using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace MoreColors
{
    [BepInPlugin(Guid, "More Colors", Version)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "chainedbeasts.morecolors";
        public const string Version = "0.2.2";

        internal static ManualLogSource L;
        internal static ConfigEntry<bool> CompressTextures;
        Harmony _harmony;

        public override void Load()
        {
            L = Log;
            var colours = Config.Bind("Colours", "Extra", Palette.Default,
                "Extra beast colours as Name:RRGGBB, comma separated; Name:RRGGBB/RRGGBB gives labels and cursors their own colour. Every player in a lobby needs the same list.");
            CompressTextures = Config.Bind("Textures", "Compress", false,
                "Compress recoloured textures. Saves video memory, costs a little quality and time on first use of a colour.");
            // Moved once per revision, so an earlier default put back by hand stays.
            var revision = Config.Bind("Colours", "ListRevision", 0, "Set by the mod: the default list this file was last moved to.");
            if (revision.Value < Palette.Revision)
            {
                if (Palette.IsEarlierDefault(colours.Value))
                {
                    colours.Value = Palette.Default;
                    L.LogInfo("The colour list was an earlier default and has been updated.");
                }
                revision.Value = Palette.Revision;
            }
            Palette.Load(colours.Value);
            if (Palette.Extra.Length == 0) { L.LogInfo("No extra colours configured; nothing to do."); return; }
            ModShared.CrashReports.Off(Log);

            _harmony = new Harmony(Guid);
            Type model = typeof(AgentModel);
            Patch(typeof(PlatformFileUtility), nameof(PlatformFileUtility.WriteFileSafely), null, nameof(Hooks.WriteFilePre), null);
            Patch(typeof(PersistentData), nameof(PersistentData.MoveCheckpointsToCurrentLayout), null, null, nameof(Hooks.SaveLoadedPost));
            Patch(typeof(PersistentData), nameof(PersistentData.Save), null, nameof(Hooks.SavePre), null);
            Patch(typeof(NetworkSession), nameof(NetworkSession.OnClientConnectedDataRpc), null, nameof(Hooks.NewClientDataPre), null);
            Patch(typeof(NetworkSession), nameof(NetworkSession.SetClientDataRpc), null, nameof(Hooks.ClientDataPre), null);
            Patch(model, nameof(AgentModel.SetBeast), null, nameof(Hooks.ModelPre), nameof(Hooks.ModelPost));
            Patch(model, nameof(AgentModel.SetColor), new[] { typeof(PlayerData) }, nameof(Hooks.ModelPre), nameof(Hooks.ModelPost));
            Patch(model, nameof(AgentModel.SetColor), new[] { typeof(int), typeof(bool) }, nameof(Hooks.ModelPre), nameof(Hooks.ModelPost));
            Patch(model, nameof(AgentModel.RefreshCosmetic), null, nameof(Hooks.ModelPre), nameof(Hooks.ModelPost));
            Patch(model, nameof(AgentModel.RefreshPlayerHair), null, nameof(Hooks.HairPre), null);
            Patch(typeof(AgentModelMask), nameof(AgentModelMask.SetColor), null, nameof(Hooks.MaskPre), null);
            Patch(typeof(UIPlayerCursor), nameof(UIPlayerCursor.SetColor), null, nameof(Hooks.CursorPre), null);
            Patch(typeof(EndRunPlayerModel), nameof(EndRunPlayerModel.ApplyLook), null, nameof(Hooks.EndRunPre), nameof(Hooks.EndRunPost));
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.HandleNavigationColourSelectedRpc), null, nameof(Hooks.ColourSelectedPre), null);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.HandleNavigationRpc), null, nameof(Hooks.NavigationPre), null);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.HandleNavigationColourHoverRpc), null, nameof(Hooks.ColourHoverPre), null);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.AssignPlayerColor), null, nameof(Hooks.AssignColourPre), null);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.OnClientConnected), null, nameof(Hooks.ConnectedPre), nameof(Hooks.ConnectedPost));
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.CommitClientPreferences), null, null, nameof(Hooks.CommitPost));
            Patch(typeof(UIGameServerLobbyPage), nameof(UIGameServerLobbyPage.Initialise), null, nameof(Hooks.PageInitPre), null);

            // Every hook guards one place where an extra index would otherwise fault or reach the save, so it is all or nothing.
            if (_failed > 0)
            {
                _harmony.UnpatchSelf();
                L.LogError($"{_failed} hook(s) could not be installed (game update?). More Colors is off; the game runs unmodified.");
                return;
            }

            ClassInjector.RegisterTypeInIl2Cpp<Ticker>();
            var go = new GameObject("MoreColors");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<Ticker>();

            L.LogInfo($"More Colors {Version}: {Palette.Extra.Length} extra colour(s): {string.Join(", ", Palette.Names)}.");
        }

        int _failed;

        void Patch(Type type, string method, Type[] args, string prefix, string postfix)
        {
            try
            {
                var target = args == null ? AccessTools.Method(type, method) : AccessTools.Method(type, method, args);
                if (target == null) throw new MissingMethodException(type.Name, method);
                _harmony.Patch(target,
                    prefix == null ? null : new HarmonyMethod(typeof(Hooks), prefix),
                    postfix == null ? null : new HarmonyMethod(typeof(Hooks), postfix));
            }
            catch (Exception e)
            {
                _failed++;
                L.LogError($"Patching {type.Name}.{method} failed: {e.Message}");
            }
        }
    }
}
