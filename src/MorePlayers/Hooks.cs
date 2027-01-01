using System;

namespace MorePlayers
{
    internal static class Hooks
    {
        static void Fail(string where, Exception e) => Plugin.L.LogError($"{where}: {e}");

        internal static bool AssignColourPre(GameServerLobby __instance, int playerIndex, int colorIndexPreference)
        {
            try { return !Lobby.AssignColour(__instance, playerIndex, colorIndexPreference); }
            catch (Exception e) { Fail(nameof(AssignColourPre), e); return true; }
        }

        // MoreColors rewrites colour indices in the same text at normal priority; the side file keeps the real ones.
        internal static bool SaveWritePre(string fileName, ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> data, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            bool write;
            try { write = SaveGuard.OnWrite(fileName, ref data); }
            catch (Exception e) { Fail(nameof(SaveWritePre), e); write = false; }
            if (!write) __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
            return write;
        }

        internal static void LobbySpawnPost(GameServerLobby __instance) { try { Lobby.PackRestoreNames(__instance); } catch (Exception e) { Fail(nameof(LobbySpawnPost), e); } }
        internal static void RestoreNamePost(GameServerLobby __instance, int slotIndex, ref string __result) { try { Lobby.RestoreName(__instance, slotIndex, ref __result); } catch (Exception e) { Fail(nameof(RestoreNamePost), e); } }
        internal static void TutorialWaitPre(TutorialManager __instance) { try { Hub.WaitSpots(__instance); } catch (Exception e) { Fail(nameof(TutorialWaitPre), e); } }

        internal static void SaveLoadedPre()
        {
            try { SaveGuard.Loaded(); }
            catch (Exception e) { Fail(nameof(SaveLoadedPre), e); }
        }

        internal static void HistoryPagePre(UICodexHistoryPage __instance, PersistentData.CodexHistory codex)
        {
            try { SaveGuard.GrowIcons(__instance, codex); }
            catch (Exception e) { Fail(nameof(HistoryPagePre), e); }
        }

        internal static void LobbySpawnPre(GameServerLobby __instance)
        {
            try { Hub.GrowSession(); }
            catch (Exception e) { Fail(nameof(LobbySpawnPre), e); }
            try { Lobby.ExtendScene(__instance); }
            catch (Exception e) { Fail(nameof(LobbySpawnPre), e); }
            try { Lobby.PadScene(__instance); }
            catch (Exception e) { Fail(nameof(LobbySpawnPre), e); }
        }

        internal static void HubSpawnPre()
        {
            try { Hub.ExtendSpawns(); }
            catch (Exception e) { Fail(nameof(HubSpawnPre), e); }
            try { Screens.GrowPitches(); }
            catch (Exception e) { Fail(nameof(HubSpawnPre), e); }
            try { Chains.ExtendAll(); }
            catch (Exception e) { Fail(nameof(HubSpawnPre), e); }
            try { Racks.Fit(); }
            catch (Exception e) { Fail(nameof(HubSpawnPre), e); }
        }

        internal static void PlayerSpawnPre()
        {
            try { Hud.GrowMarkerLayouts(); }
            catch (Exception e) { Fail(nameof(PlayerSpawnPre), e); }
        }

        internal static void HudAwakePre(UIGameHUD __instance)
        {
            try { Hud.GrowHealthBars(__instance); }
            catch (Exception e) { Fail(nameof(HudAwakePre), e); }
        }

        internal static void HealthBarInitPre(UIAgentHealthBar __instance)
        {
            try { Hud.GrowTargetMarkers(__instance); }
            catch (Exception e) { Fail(nameof(HealthBarInitPre), e); }
        }

        internal static void DialogueRefreshPre(UIGroupDialogue __instance)
        {
            try { Hud.GrowDialogueCursors(__instance); }
            catch (Exception e) { Fail(nameof(DialogueRefreshPre), e); }
        }

        internal static void DialogueRefreshPost(UIGroupDialogue __instance)
        {
            try { Hud.FixStabs(__instance); }
            catch (Exception e) { Fail(nameof(DialogueRefreshPost), e); }
        }

        internal static void ReadyAwakePost(UIGroupReady __instance)
        {
            try { Hud.GrowReadyIndicators(__instance); }
            catch (Exception e) { Fail(nameof(ReadyAwakePost), e); }
        }

        internal static void ArenaSpawnsPost(ArenaLayout __instance, ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Transform> __result, int chainLayoutIdx, int playerCount)
        {
            try
            {
                var own = __instance.spawnPoints;
                bool layoutsOwn = __result != null && (own == null || own.Pointer != __result.Pointer);
                __result = Hub.ArenaSpawns(__result, playerCount, layoutsOwn ? Chains.SixthBeside(__instance, chainLayoutIdx) : 1);
            }
            catch (Exception e) { Fail(nameof(ArenaSpawnsPost), e); }
        }

        internal static void ChainChoicePre(EnemyLevelMakeup __instance)
        {
            try { Chains.StripAll(__instance.layout); Chains.Extend(__instance.layout, true); }
            catch (Exception e) { Fail(nameof(ChainChoicePre), e); }
        }

        internal static void ChainChoicePost(EnemyLevelMakeup __instance)
        {
            try { Chains.Forced(__instance); }
            catch (Exception e) { Fail(nameof(ChainChoicePost), e); }
        }

        internal static void ArenaPre(ArenaLayout __instance)
        {
            try { Chains.Extend(__instance, false); }
            catch (Exception e) { Fail(nameof(ArenaPre), e); }
        }

        internal static void BanPost(EnemyDef __instance, ArenaChainLayout chainLayout, ref bool __result)
        {
            try { if (!__result) __result = Chains.BannedLikeBase(__instance, chainLayout); }
            catch (Exception e) { Fail(nameof(BanPost), e); }
        }

        internal static void ChainsPre(ArenaChainTogether __instance, Il2CppSystem.Collections.Generic.IList<Player> players)
        {
            try { Chains.Apply(__instance, Chains.Count(players)); }
            catch (Exception e) { Fail(nameof(ChainsPre), e); }
        }

        // The end-ball (66B310) and end-ground (66B600) layouts add their own entry and then call the base method.
        internal static void ChainsBaseSpawnPre(ArenaChainTogether __instance, Il2CppSystem.Collections.Generic.IList<Player> players)
        {
            try { if (!Chains.EndBall(__instance) && !Chains.EndGround(__instance)) Chains.Apply(__instance, Chains.Count(players)); }
            catch (Exception e) { Fail(nameof(ChainsBaseSpawnPre), e); }
        }

        internal static void CrowdPagesPost(UIGameResultCrowd __instance)
        {
            try { Screens.CrowdPages(__instance); }
            catch (Exception e) { Fail(nameof(CrowdPagesPost), e); }
        }

        internal static void WeightChainsPre(UnityEngine.GameObject weight, ArenaChainTogether.PendingWeightChains pending)
        {
            try { Chains.SpreadTiePoints(weight, pending); }
            catch (Exception e) { Fail(nameof(WeightChainsPre), e); }
        }

        internal static void WeightChainsPost()
        {
            try { Chains.RestorePlayers(); }
            catch (Exception e) { Fail(nameof(WeightChainsPost), e); }
        }

        internal static void BossLevelPre(BossLevelDef __instance)
        {
            try { Hub.GrowBossLayouts(__instance); }
            catch (Exception e) { Fail(nameof(BossLevelPre), e); }
        }

        internal static void HubUiPre(UIGameLevelLobby __instance)
        {
            try { Hud.GrowHubUi(__instance); }
            catch (Exception e) { Fail(nameof(HubUiPre), e); }
            try { Racks.GrowTooltips(__instance); }
            catch (Exception e) { Fail(nameof(HubUiPre), e); }
        }

        internal static void GlyphOutlinePre(UIInputActionGlyph __instance, ref int outline)
        {
            try { Hud.GlyphOutline(__instance, ref outline); }
            catch (Exception e) { Fail(nameof(GlyphOutlinePre), e); }
        }

        internal static void InfoBarStartPost(UIPlayerInfoBar __instance)
        {
            try { Hud.FitInfoBar(__instance); }
            catch (Exception e) { Fail(nameof(InfoBarStartPost), e); }
        }

        internal static void TrainerSetupPre(UIGameLobbyTrainerRpc __instance)
        {
            try { Hud.GrowTrainerLayouts(__instance); }
            catch (Exception e) { Fail(nameof(TrainerSetupPre), e); }
        }

        internal static void TrainerUiPre(UILobbyTrainer __instance)
        {
            try { Hud.GrowTrainerUi(__instance); }
            catch (Exception e) { Fail(nameof(TrainerUiPre), e); }
        }

        internal static void LobbyUpdatePost(GameServerLobby __instance)
        {
            try { Lobby.Tick(__instance); }
            catch (Exception e) { Fail(nameof(LobbyUpdatePost), e); }
        }

        // InjuryGenerator.GeneratePotions (AEFD90) has cases for one to four players and throws above that.
        internal static void PotionsPost(RunDataManager runDataManager, int playerCount, int seed, Il2CppSystem.Collections.Generic.List<Potion> __result)
        {
            try { Screens.MorePotions(runDataManager, playerCount, seed, __result); }
            catch (Exception e) { Fail(nameof(PotionsPost), e); }
        }

        internal static void HealerRoomPre(UIGameLobbyDoctorRpc __instance)
        {
            try { Screens.HealerRoom(__instance); }
            catch (Exception e) { Fail(nameof(HealerRoomPre), e); }
        }

        internal static void HealerCardPre(UILobbyDoctorSelectionPage __instance)
        {
            try { Screens.HealerCard(__instance); }
            catch (Exception e) { Fail(nameof(HealerCardPre), e); }
        }

        internal static void MissionUiPre(UILobbyMissions __instance)
        {
            try { Screens.MissionUi(__instance); }
            catch (Exception e) { Fail(nameof(MissionUiPre), e); }
        }

        internal static void OwnerUiPre(UILobbyEvilOwner __instance)
        {
            try { Screens.OwnerUi(__instance); }
            catch (Exception e) { Fail(nameof(OwnerUiPre), e); }
        }

        internal static void OwnerOptionsPost(Il2CppSystem.Collections.Generic.List<EvilOwner.Option> __result, int clientCount)
        {
            try { Screens.OwnerOptions(__result, clientCount); }
            catch (Exception e) { Fail(nameof(OwnerOptionsPost), e); }
        }

        internal static void OwnerPagePre(UILobbyEvilOwnerPage __instance)
        {
            try { Screens.OwnerPage(__instance); }
            catch (Exception e) { Fail(nameof(OwnerPagePre), e); }
        }

        internal static void ShopUiPre(UILobbyShop __instance)
        {
            try { Screens.ShopUi(__instance); }
            catch (Exception e) { Fail(nameof(ShopUiPre), e); }
        }

        internal static void ShopCardPre(UILobbyShopSelectionPage __instance)
        {
            try { Screens.ShopCard(__instance); }
            catch (Exception e) { Fail(nameof(ShopCardPre), e); }
        }

        internal static void SurgeonUiPre(UILobbySurgeon __instance)
        {
            try { Screens.SurgeonUi(__instance); }
            catch (Exception e) { Fail(nameof(SurgeonUiPre), e); }
        }

        internal static void SurgeonUiPost(UILobbySurgeon __instance)
        {
            try { Screens.SurgeonPages(__instance); }
            catch (Exception e) { Fail(nameof(SurgeonUiPost), e); }
        }

        internal static void SurgeonRoomPost(UIGameLobbySurgeonRpc __instance)
        {
            try { Screens.SurgeonRoom(__instance); }
            catch (Exception e) { Fail(nameof(SurgeonRoomPost), e); }
        }

        internal static void TrainerUiPost(UILobbyTrainer __instance)
        {
            try { Screens.TrainerRows(__instance); }
            catch (Exception e) { Fail(nameof(TrainerUiPost), e); }
        }

        internal static void SurgeriesPost(PlayerData playerData, RunDataManager runDataManager, Il2CppSystem.Collections.Generic.List<Surgery> __result)
        {
            try { Organs.Offered(playerData, runDataManager, __result); }
            catch (Exception e) { Fail(nameof(SurgeriesPost), e); }
        }

        internal static void SurgeryPre(RunDataManager __instance, int playerIndex, int surgeryIndex, out int __state)
        {
            __state = -1;
            try { __state = Organs.PerformPre(__instance, playerIndex, surgeryIndex); }
            catch (Exception e) { Fail(nameof(SurgeryPre), e); }
        }

        internal static Exception SurgeryFinal(RunDataManager __instance, int __state, Exception __exception)
        {
            try { Organs.PerformDone(__instance, __state); }
            catch (Exception e) { Fail(nameof(SurgeryFinal), e); }
            return __exception;
        }

        internal static bool SurgeryDescPre(Surgery surgery, ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Collections.Generic.Dictionary<InjuryType, int>> existingInjuries, int playerIndex, ref string __result)
        {
            try
            {
                if (Organs.DescPre(surgery, ref existingInjuries, playerIndex)) return true;
            }
            catch (Exception e) { Fail(nameof(SurgeryDescPre), e); Organs.Restore(); }
            __result = "";
            return false;
        }

        internal static Exception SurgeryDescFinal(Exception __exception)
        {
            Organs.Restore();
            return __exception;
        }

        internal static void FinalStatsPost(UIGameResultFinalStats __instance)
        {
            try { Screens.FinalStatsPages(__instance); }
            catch (Exception e) { Fail(nameof(FinalStatsPost), e); }
        }

        internal static void CrowdMetersPost(UIGameHUD __instance)
        {
            try { Screens.CrowdMeters(__instance); }
            catch (Exception e) { Fail(nameof(CrowdMetersPost), e); }
        }

        internal static void PodiumPost(RunEndPoses __instance)
        {
            try { Podium.Arrange(__instance); }
            catch (Exception e) { Fail(nameof(PodiumPost), e); }
        }

        internal static void RevealSeenPost(UIReveal __instance)
        {
            try { Pace.Seen(__instance); }
            catch (Exception e) { Fail(nameof(RevealSeenPost), e); }
        }

        internal static void TimeTickPost(TimeManager __instance)
        {
            try { Pace.Tick(__instance); }
            catch (Exception e) { Fail(nameof(TimeTickPost), e); }
            if ((UnityEngine.Time.frameCount & 15) == 0) ModShared.CrashReports.Check();
        }

        internal static void TimeScalePost(ref float __result)
        {
            try { Pace.Scale(ref __result); }
            catch (Exception e) { Fail(nameof(TimeScalePost), e); }
        }

        internal static void LevelBudgetPost(ref float __result)
        {
            try { Balance.LevelBudget(ref __result); }
            catch (Exception e) { Fail(nameof(LevelBudgetPost), e); }
        }

        internal static void DayScalingPost(EnemyTier tier, bool isHealthNotDamage, ref float __result)
        {
            try { Balance.DayScaling(tier, isHealthNotDamage, ref __result); }
            catch (Exception e) { Fail(nameof(DayScalingPost), e); }
        }

        internal static void CrowdSupportPost(ref float __result)
        {
            try { Balance.CrowdSupport(ref __result); }
            catch (Exception e) { Fail(nameof(CrowdSupportPost), e); }
        }

        internal static void SupportPerHealthPost(ref float __result)
        {
            try { Balance.SupportPerHealth(ref __result); }
            catch (Exception e) { Fail(nameof(SupportPerHealthPost), e); }
        }

        internal static void WavePre()
        {
            try { Balance.EliteBonus(); }
            catch (Exception e) { Fail(nameof(WavePre), e); }
        }

        internal static void DayOptionsPost(RunDataManager __instance)
        {
            try { Racks.Fill(__instance); }
            catch (Exception e)
            {
                Fail(nameof(DayOptionsPost), e);
                try { if (__instance.weaponSpawnCount > 4) __instance.weaponSpawnCount = 4; } catch (Exception) { }
            }
        }

        internal static void ScenePlacedPre(UnityEngine.SceneManagement.Scene sceneToFilterBy) { try { Racks.Wake(sceneToFilterBy); } catch (Exception e) { Fail(nameof(ScenePlacedPre), e); } }
        internal static void RackSpawnPost(GameLevelLobbyExtras __instance) { try { Racks.Loose(__instance); } catch (Exception e) { Fail(nameof(RackSpawnPost), e); } }
        internal static void RackTooltipsPre(UIGameLevelLobby __instance) { try { Racks.GrowTooltips(__instance); } catch (Exception e) { Fail(nameof(RackTooltipsPre), e); } }

        internal static void LobbyUiPre(UIGameServerLobby __instance)
        {
            try { Lobby.ExtendUi(__instance); }
            catch (Exception e) { Fail(nameof(LobbyUiPre), e); }
            try { Lobby.PadUi(__instance); }
            catch (Exception e) { Fail(nameof(LobbyUiPre), e); }
        }
    }
}
