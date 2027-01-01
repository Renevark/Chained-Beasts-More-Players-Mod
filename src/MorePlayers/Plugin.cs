using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace MorePlayers
{
    [BepInPlugin(Guid, "More Players", Version)]
    [BepInDependency(MoreColors, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "chainedbeasts.moreplayers";
        public const string Version = "1.0.0";
        public const int Capacity = 6;
        internal const string MoreColors = "chainedbeasts.morecolors";

        internal static ManualLogSource L;
        internal static int BarSlots = 5;
        internal static float BarStretch = 1.25f;
        internal static float Base5 = 3f, Base6 = 3.35f, Factor5 = 1.27f, Factor6 = 1.31f;
        Harmony _harmony;
        int _failed;

        public override void Load()
        {
            L = Log;
            var enabled = Config.Bind("General", "Enabled", false,
                "Raise the player limit to " + Capacity + ". Online, every player needs the same More Players file, the same [Balance] values and the same number of More Colors colours; other games are refused as a version mismatch, in both directions. Turn this off to play with the unmodded game.");
            if (!enabled.Value) { L.LogInfo("More Players is off (General/Enabled)."); return; }
            ModShared.CrashReports.Off(Log);
            BarSlots = Config.Bind("Layout", "PlayerBarSlots", 5, "Slots per row of a page in the bottom player bar above four players; the rest scroll. 7 shows all (smallest), 4 gives the largest icons.").Value;
            BarStretch = UnityEngine.Mathf.Clamp(Config.Bind("Layout", "PlayerBarStretch", 1.25f, "Extra height of the bottom player bar above four players, as a factor on its scale (1 keeps the icons square, 1.25 is a quarter taller).").Value, 1f, 1.6f);
            Base5 = UnityEngine.Mathf.Clamp(Config.Bind("Balance", "EnemyBudgetFive", 3f, "Enemy budget and big boss health base for five players. The game's own values: 1.6 for two players, 2.15 for three, 2.6 for four.").Value, 0.5f, 20f);
            Base6 = UnityEngine.Mathf.Clamp(Config.Bind("Balance", "EnemyBudgetSix", 3.35f, "The same for six players.").Value, 0.5f, 20f);
            Factor5 = UnityEngine.Mathf.Clamp(Config.Bind("Balance", "DifficultyFactorFive", 1.27f, "Second factor on the same two values for five players. The game's own: 1.08, 1.1536, 1.218 for two, three, four.").Value, 0.5f, 20f);
            Factor6 = UnityEngine.Mathf.Clamp(Config.Bind("Balance", "DifficultyFactorSix", 1.31f, "The same for six players.").Value, 0.5f, 20f);
            if (!IL2CPPChainloader.Instance.Plugins.ContainsKey(MoreColors))
            {
                L.LogError("More Players needs More Colors: every player needs a colour of their own. Nothing was changed.");
                return;
            }
            // The byte patches make the game index slots 5 and 6; the hooks grow what those slots index. Both or neither.
            _harmony = new Harmony(Guid);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.AssignPlayerColor), nameof(Hooks.AssignColourPre), null, Priority.Last);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.OnNetworkSpawn), nameof(Hooks.LobbySpawnPre), nameof(Hooks.LobbySpawnPost));
            Patch(typeof(UIGameServerLobby), nameof(UIGameServerLobby.Initialise), nameof(Hooks.LobbyUiPre), null);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.Update), null, nameof(Hooks.LobbyUpdatePost));
            Patch(typeof(GameLevelLobby), nameof(GameLevelLobby.OnNetworkSpawn), nameof(Hooks.HubSpawnPre), null);
            Patch(typeof(Player), nameof(Player.OnNetworkSpawn), nameof(Hooks.PlayerSpawnPre), null);
            Patch(typeof(UIGameHUD), nameof(UIGameHUD.Awake), nameof(Hooks.HudAwakePre), null);
            Patch(typeof(UIAgentHealthBar), nameof(UIAgentHealthBar.Initialise), nameof(Hooks.HealthBarInitPre), null);
            Patch(typeof(UIGroupDialogue), nameof(UIGroupDialogue.Refresh), nameof(Hooks.DialogueRefreshPre), nameof(Hooks.DialogueRefreshPost));
            Patch(typeof(UIGroupReady), nameof(UIGroupReady.Awake), null, nameof(Hooks.ReadyAwakePost));
            Patch(typeof(ArenaLayout), nameof(ArenaLayout.GetSpawnPoints), null, nameof(Hooks.ArenaSpawnsPost));
            Patch(typeof(BossLevelDef), nameof(BossLevelDef.GenerateLevel), nameof(Hooks.BossLevelPre), null);
            Patch(typeof(UIGameResultCrowd), nameof(UIGameResultCrowd.Initialise), null, nameof(Hooks.CrowdPagesPost));
            Patch(typeof(EnemyLevelMakeup), nameof(EnemyLevelMakeup.RandomlySelectChainLayout), nameof(Hooks.ChainChoicePre), nameof(Hooks.ChainChoicePost));
            Patch(typeof(ArenaLayout), nameof(ArenaLayout.OnNetworkSpawn), nameof(Hooks.ArenaPre), null);
            Patch(typeof(ArenaLayout), nameof(ArenaLayout.GetChainLayout), nameof(Hooks.ArenaPre), null);
            Patch(typeof(ArenaLayout), nameof(ArenaLayout.GetSpawnPoints), nameof(Hooks.ArenaPre), null);
            Patch(typeof(EnemyDef), nameof(EnemyDef.IsBannedFromChainLayout), null, nameof(Hooks.BanPost));
            Patch(typeof(ArenaChainTogether), nameof(ArenaChainTogether.OnAllPlayersSpawned), nameof(Hooks.ChainsBaseSpawnPre), null);
            Patch(typeof(ArenaChainTogether), nameof(ArenaChainTogether.SpawnLobbyChainPreview), nameof(Hooks.ChainsPre), null);
            Patch(typeof(ArenaChainTogether), nameof(ArenaChainTogether.BuildWeightChains), nameof(Hooks.WeightChainsPre), nameof(Hooks.WeightChainsPost));
            Patch(typeof(ArenaChainAttachFinalPlayerToBall), nameof(ArenaChainAttachFinalPlayerToBall.OnAllPlayersSpawned), nameof(Hooks.ChainsPre), null);
            Patch(typeof(ArenaChainAttachFinalPlayerToBall), nameof(ArenaChainAttachFinalPlayerToBall.SpawnLobbyChainPreview), nameof(Hooks.ChainsPre), null);
            Patch(typeof(ArenaChainAttachFinalPlayerToGround), nameof(ArenaChainAttachFinalPlayerToGround.OnAllPlayersSpawned), nameof(Hooks.ChainsPre), null);
            Patch(typeof(UIGameLevelLobby), nameof(UIGameLevelLobby.CreateAgentHealthBar), nameof(Hooks.HubUiPre), null);
            Patch(typeof(UIGameLevelLobby), nameof(UIGameLevelLobby.UpdateEquipmentTooltips), nameof(Hooks.HubUiPre), null);
            Patch(typeof(UIInputActionGlyph), nameof(UIInputActionGlyph.SetOutlines), nameof(Hooks.GlyphOutlinePre), null);
            Patch(typeof(UIPlayerInfoBar), nameof(UIPlayerInfoBar.Start), null, nameof(Hooks.InfoBarStartPost));
            Patch(typeof(UIGameLobbyTrainerRpc), nameof(UIGameLobbyTrainerRpc.SetupEnvironment), nameof(Hooks.TrainerSetupPre), null);
            Patch(typeof(UILobbyTrainer), nameof(UILobbyTrainer.HandleStateInitialise), nameof(Hooks.TrainerUiPre), nameof(Hooks.TrainerUiPost));
            Patch(typeof(UILobbyTrainer), nameof(UILobbyTrainer.HandleStateTrainingAdvanced), null, nameof(Hooks.TrainerUiPost));
            Patch(typeof(UIGameLobbyDoctorRpc), nameof(UIGameLobbyDoctorRpc.SetupEnvironment), nameof(Hooks.HealerRoomPre), null);
            Patch(typeof(UILobbyDoctorSelectionPage), nameof(UILobbyDoctorSelectionPage.Initialise), nameof(Hooks.HealerCardPre), null);
            Patch(typeof(UILobbyMissions), nameof(UILobbyMissions.Initialise), nameof(Hooks.MissionUiPre), null);
            Patch(typeof(UILobbyEvilOwner), nameof(UILobbyEvilOwner.Initialise), nameof(Hooks.OwnerUiPre), null);
            Patch(typeof(UILobbyEvilOwnerPage), nameof(UILobbyEvilOwnerPage.Initialise), nameof(Hooks.OwnerPagePre), null);
            Patch(typeof(EvilOwner), nameof(EvilOwner.GenerateOptions), null, nameof(Hooks.OwnerOptionsPost));
            Patch(typeof(UIReveal), nameof(UIReveal.RevealPotion), null, nameof(Hooks.RevealSeenPost));
            Patch(typeof(UIReveal), nameof(UIReveal.RevealInjury), null, nameof(Hooks.RevealSeenPost));
            Patch(typeof(UIReveal), nameof(UIReveal.RevealUpgrade), null, nameof(Hooks.RevealSeenPost));
            Patch(typeof(UIReveal), nameof(UIReveal.RevealSurgery), null, nameof(Hooks.RevealSeenPost));
            Patch(typeof(TimeManager), nameof(TimeManager.Update), null, nameof(Hooks.TimeTickPost));
            Patch(typeof(TimeManager), nameof(TimeManager.CalculateTimeScaleValue), null, nameof(Hooks.TimeScalePost));
            Patch(typeof(UILobbyShop), nameof(UILobbyShop.Initialise), nameof(Hooks.ShopUiPre), null);
            Patch(typeof(UILobbyShop), nameof(UILobbyShop.Build), nameof(Hooks.ShopUiPre), null);
            Patch(typeof(UILobbyShopSelectionPage), nameof(UILobbyShopSelectionPage.Initialise), nameof(Hooks.ShopCardPre), null);
            Patch(typeof(UILobbySurgeon), nameof(UILobbySurgeon.HandleStateInitialise), nameof(Hooks.SurgeonUiPre), nameof(Hooks.SurgeonUiPost));
            Patch(typeof(UIGameLobbySurgeonRpc), nameof(UIGameLobbySurgeonRpc.SetupEnvironment), null, nameof(Hooks.SurgeonRoomPost));
            Patch(typeof(InjuryGenerator), nameof(InjuryGenerator.GeneratePotions), null, nameof(Hooks.PotionsPost));
            Patch(typeof(RunDataManager), nameof(RunDataManager.GenerateOptionsForTrainingRoom), null, nameof(Hooks.DayOptionsPost));
            Patch(typeof(Unity.Netcode.NetworkSceneManager), nameof(Unity.Netcode.NetworkSceneManager.PopulateScenePlacedObjects), nameof(Hooks.ScenePlacedPre), null);
            Patch(typeof(GameLevelLobbyExtras), nameof(GameLevelLobbyExtras.SpawnWeaponRacks), null, nameof(Hooks.RackSpawnPost));
            Patch(typeof(UIGameLevelLobby), nameof(UIGameLevelLobby.SetupPickupTooltips), nameof(Hooks.RackTooltipsPre), null);
            Patch(typeof(UIGameLevelLobby), nameof(UIGameLevelLobby.UpdateWeaponTooltips), nameof(Hooks.RackTooltipsPre), null);
            Patch(typeof(SurgeryGenerator), nameof(SurgeryGenerator.GetSurgeries), null, nameof(Hooks.SurgeriesPost));
            Patch(typeof(RunDataManager), nameof(RunDataManager.PerformSurgeryRpc), nameof(Hooks.SurgeryPre), null, finalizer: nameof(Hooks.SurgeryFinal));
            Patch(typeof(StringManager), nameof(StringManager.GetSurgeryDesc), nameof(Hooks.SurgeryDescPre), null, finalizer: nameof(Hooks.SurgeryDescFinal));
            Patch(typeof(GladiatorConsts), "get_PlayerCountLevelDifficultyMultiplier", null, nameof(Hooks.LevelBudgetPost));
            Patch(typeof(GladiatorConsts), nameof(GladiatorConsts.GetEnemyDayDamageScalingMultiplier), null, nameof(Hooks.DayScalingPost));
            Patch(typeof(GladiatorConsts), "get_CrowdMaxSupportMultiplier", null, nameof(Hooks.CrowdSupportPost));
            Patch(typeof(CrowdManager), nameof(CrowdManager.GetMaxSupportFromEnemy), null, nameof(Hooks.SupportPerHealthPost));
            Patch(typeof(WaveDef), nameof(WaveDef.GenerateWave), nameof(Hooks.WavePre), null);
            Patch(typeof(RunEndPoses), nameof(RunEndPoses.Initialise), null, nameof(Hooks.PodiumPost));
            Patch(typeof(UIGameHUD), nameof(UIGameHUD.InitCrowdMeters), null, nameof(Hooks.CrowdMetersPost));
            Patch(typeof(UIGameResultFinalStats), nameof(UIGameResultFinalStats.Initialise), null, nameof(Hooks.FinalStatsPost));
            Patch(typeof(TutorialManager), nameof(TutorialManager.StartChainFollow), nameof(Hooks.TutorialWaitPre), null);
            Patch(typeof(GameServerLobby), nameof(GameServerLobby.GetRestorePlayerName), null, nameof(Hooks.RestoreNamePost));
            Patch(typeof(PlatformFileUtility), nameof(PlatformFileUtility.WriteFileSafely), nameof(Hooks.SaveWritePre), null, Priority.First);
            Patch(typeof(PersistentData), nameof(PersistentData.MoveCheckpointsToCurrentLayout), nameof(Hooks.SaveLoadedPre), null);
            Patch(typeof(UICodexHistoryPage), nameof(UICodexHistoryPage.Initialise), nameof(Hooks.HistoryPagePre), null);
            // The flavour tag goes in before the network format changes; without it the game stays as it is.
            if (_failed > 0 || !Handshake.Install(_harmony) || !Patcher.Apply(Capacity))
            {
                Handshake.Off();
                _harmony.UnpatchSelf();
                L.LogError("More Players is not active: the game runs with its own four-player limit.");
                return;
            }
            L.LogInfo($"More Players {Version}: up to {Capacity} players, online build flavour {Handshake.Flavour}.");
        }

        void Patch(Type type, string method, string prefix, string postfix, int priority = Priority.Normal, string finalizer = null)
        {
            try
            {
                var target = AccessTools.Method(type, method);
                if (target == null) throw new MissingMethodException(type.Name, method);
                Detours.Check(target);
                _harmony.Patch(target,
                    prefix == null ? null : new HarmonyMethod(typeof(Hooks), prefix) { priority = priority },
                    postfix == null ? null : new HarmonyMethod(typeof(Hooks), postfix) { priority = priority },
                    finalizer: finalizer == null ? null : new HarmonyMethod(typeof(Hooks), finalizer));
            }
            catch (Exception e)
            {
                _failed++;
                L.LogError($"Patching {type.Name}.{method} failed: {e.Message}");
            }
        }
    }
}
