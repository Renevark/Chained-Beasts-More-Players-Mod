using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Unity.Netcode;
using Effects = Il2CppSystem.Collections.Generic.List<SurgerySpecialEffect>;
using Injuries = Il2CppSystem.Collections.Generic.Dictionary<InjuryType, int>;
using Players = Il2CppSystem.Collections.Generic.List<PlayerData>;
using Surgeries = Il2CppSystem.Collections.Generic.List<Surgery>;

namespace MorePlayers
{
    // Kidney and lung donation to players the game's DonateKidneyToP0..P3 / DonateLungToP0..P3 values cannot name.
    internal static unsafe class Organs
    {
        const int Stock = 4;
        const int Execute = 1;
        // SurgerySpecialEffect values of the mod: base + recipient slot.
        const int KidneyTo = 100, LungTo = 200;
        const int StockKidney = (int)SurgerySpecialEffect.DonateKidneyToP0, StockLung = (int)SurgerySpecialEffect.DonateLungToP0;

        static int _stageOffset;
        static RunDataManager _heldRun;
        static Players _heldPlayers;
        static Effects _heldEffects;
        static int _heldValue;
        static bool _held;

        static bool Kidney(Surgery s) => s.surgeryType == SurgeryType.DonateAKidney;
        static bool Donation(Surgery s) => s != null && (s.surgeryType == SurgeryType.DonateAKidney || s.surgeryType == SurgeryType.DonateALung);

        // Recipient slot of a mod value, or -1.
        static int Slot(Surgery s)
        {
            var fx = s.specialEffects;
            if (fx == null || fx.Count == 0) return -1;
            int v = (int)fx[0] - (Kidney(s) ? KidneyTo : LungTo);
            return v >= Stock && v < Plugin.Capacity ? v : -1;
        }

        // SurgeryGenerator.GetSurgeries (8C3C50) writes the recipient only for slots 0-3 (switch at 8C6566 and 8C6B46).
        internal static void Offered(PlayerData donor, RunDataManager run, Surgeries list)
        {
            Restore();
            var all = run?.playerDatas;
            if (donor == null || all == null || list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (!Donation(s) || s.specialEffects == null || s.specialEffects.Count > 0) continue;
                var to = Recipient(donor, all, Kidney(s));
                if (to == null || to.playerID < Stock || to.playerID >= Plugin.Capacity || Stage(run) == null)
                {
                    Plugin.L.LogWarning($"{s.surgeryType} of player {donor.playerID + 1} cannot be given to its recipient; removed.");
                    list.RemoveAt(i--);
                    continue;
                }
                s.specialEffects.Add((SurgerySpecialEffect)((Kidney(s) ? KidneyTo : LungTo) + to.playerID));
            }
        }

        // The game's choice (SurgeryGenerator.c:1040-1075): first player with the amputation, or with failure 2+ when the
        // donor has a spare organ; a later player replaces them when both levels are at least as high.
        static PlayerData Recipient(PlayerData donor, Players all, bool kidney)
        {
            var gone = kidney ? InjuryType.Amputation_Kidney : InjuryType.Amputation_Lung;
            var failing = kidney ? InjuryType.KidneyFailure : InjuryType.PuncturedLung;
            bool spare = donor.HasSkill(kidney ? SkillType.ThirdKidney : SkillType.ThirdLung) > 0;
            PlayerData to = null;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Pointer == donor.Pointer) continue;
                if (to == null)
                {
                    if (p.HasInjuryInData(gone) > 0 || (spare && p.HasInjuryInData(failing) > 1)) to = p;
                }
                else if (p.HasInjuryInData(gone) >= to.HasInjuryInData(gone) && p.HasInjuryInData(failing) >= to.HasInjuryInData(failing))
                    to = p;
            }
            return to;
        }

        // PerformSurgeryRpc (801100) runs its body only in the Execute stage; it cures slots 0-3 at 801A40 and 801AF7.
        // Returns the recipient slot of a mod value (lung: + LungTo), or -1.
        internal static int PerformPre(RunDataManager run, int playerIndex, int surgeryIndex)
        {
            Restore();
            int* stage = Stage(run);
            if (stage == null || *stage != Execute) return -1;
            var all = run.playerDatas;
            if (all == null || playerIndex < 0 || playerIndex >= all.Count) return -1;
            var options = all[playerIndex]?.surgeryOptions;
            if (options == null || surgeryIndex < 0 || surgeryIndex >= options.Count) return -1;
            var s = options[surgeryIndex];
            if (!Donation(s)) return -1;
            int slot = Slot(s);
            return slot < 0 || Kidney(s) ? slot : slot + LungTo;
        }

        internal static void PerformDone(RunDataManager run, int captured)
        {
            if (captured < 0) return;
            bool kidney = captured < LungTo;
            int slot = kidney ? captured : captured - LungTo;
            var all = run.playerDatas;
            if (all == null || slot >= all.Count) return;
            var to = all[slot];
            if (to == null) return;
            var gone = kidney ? InjuryType.Amputation_Kidney : InjuryType.Amputation_Lung;
            var failing = kidney ? InjuryType.KidneyFailure : InjuryType.PuncturedLung;
            if (to.HasInjuryInData(gone) > 0) to.RemoveInjury(gone, 3);
            else if (to.HasInjuryInData(failing) > 0) to.RemoveInjury(failing, 3);
            else to.AddSkill(kidney ? SkillType.ThirdKidney : SkillType.ThirdLung, 1);
            Plugin.L.LogInfo($"Organ donated to player {slot + 1}.");
        }

        // StringManager.GetSurgeryDesc (8BF750) reads NetworkSession.runDataManager.playerDatas[n] and existingInjuries[n]
        // for n = specialEffects[0] - 8 (or 12), 0-3 only. For its call it gets copies of both in which the recipient
        // stands in a stock slot that is not the donor's. False: the text cannot be written.
        internal static bool DescPre(Surgery surgery, ref Il2CppReferenceArray<Injuries> existingInjuries, int playerIndex)
        {
            Restore();
            if (!Donation(surgery)) return true;
            int slot = Slot(surgery);
            if (slot < 0) return true;
            var run = NetworkSingleton<NetworkSession>.Instance?.runDataManager;
            var all = run?.playerDatas;
            if (all == null || slot >= all.Count || existingInjuries == null || existingInjuries.Length <= slot) return false;
            int stand = playerIndex == 0 ? 1 : 0;

            var players = new Players();
            for (int i = 0; i < all.Count; i++) players.Add(all[i]);
            players[stand] = all[slot];
            var injuries = new Il2CppReferenceArray<Injuries>(existingInjuries.Length);
            for (int i = 0; i < injuries.Length; i++) injuries[i] = existingInjuries[i];
            injuries[stand] = existingInjuries[slot];

            _heldRun = run;
            _heldPlayers = all;
            _heldEffects = surgery.specialEffects;
            _heldValue = (int)_heldEffects[0];
            _held = true;
            run.playerDatas = players;
            _heldEffects[0] = (SurgerySpecialEffect)((Kidney(surgery) ? StockKidney : StockLung) + stand);
            existingInjuries = injuries;
            return true;
        }

        internal static void Restore()
        {
            if (!_held) return;
            _held = false;
            try { _heldRun.playerDatas = _heldPlayers; }
            catch (Exception e) { Plugin.L.LogError($"Organs.Restore players: {e}"); }
            try { _heldEffects[0] = (SurgerySpecialEffect)_heldValue; }
            catch (Exception e) { Plugin.L.LogError($"Organs.Restore effect: {e}"); }
            _heldRun = null;
            _heldPlayers = null;
            _heldEffects = null;
        }

        static int* Stage(NetworkBehaviour nb)
        {
            if (_stageOffset == 0)
            {
                IntPtr f = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<NetworkBehaviour>.NativeClassPtr, "__rpc_exec_stage");
                _stageOffset = f == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(f);
                if (_stageOffset <= 0) Plugin.L.LogError("NetworkBehaviour.__rpc_exec_stage not found; organs cannot be donated to players 5 and 6.");
            }
            return _stageOffset <= 0 ? null : (int*)(nb.Pointer + _stageOffset);
        }
    }
}
