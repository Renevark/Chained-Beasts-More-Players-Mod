using System;
using System.Text;

namespace MorePlayers
{
    // Test aid: "call MorePlayers.AfflictAid.Give <slot>:<InjuryType>:<levels>,..." adds injuries through the game's own
    // ApplyAddPlayerInjury (7EF800), also those PlayerData.AddInjury (7AD010) refuses in the current mode.
    // "call MorePlayers.AfflictAid.Modes x" lists every injury's offer flags.
    internal static class AfflictAid
    {
        // "Mult c <count>" and "Mult d <count>": the game's count factor and downed speed-up for one player count.
        internal static string Mult(string arg)
        {
            var p = arg.Split(' ');
            int n = int.Parse(p[1]);
            if (p[0] == "d") return "downed " + n + " = " + GladiatorConsts.DownedPlayerWaveSpeedUp(n);
            var config = GladiatorConsts.DifficultyMultipliers;
            return config == null ? "no config" : "count " + n + " = " + config.GetPlayerCountMultiplier(n);
        }

        // "Racks x": every hub variant's weapon racks and spare racks with their network state.
        internal static string Racks(string arg)
        {
            var sb = new StringBuilder();
            foreach (var extras in UnityEngine.Object.FindObjectsOfType<GameLevelLobbyExtras>(true))
            {
                sb.Append(extras.name).Append(extras.gameObject.activeInHierarchy ? " on" : " off");
                var racks = extras.weaponRackNetworkObjects;
                sb.Append(" racks=").Append(racks == null ? 0 : racks.Length).Append(" shieldSpots=").Append(extras.shieldSpawnPositions == null ? 0 : extras.shieldSpawnPositions.Length).Append('\n');
                foreach (var no in extras.GetComponentsInChildren<Unity.Netcode.NetworkObject>(true))
                    sb.Append("  ").Append(no.transform.parent.name).Append('/').Append(no.name)
                      .Append(no.gameObject.activeInHierarchy ? " on" : " off")
                      .Append(" spawned=").Append(no.IsSpawned).Append(" id=").Append(no.NetworkObjectId)
                      .Append(" hash=").Append(no.GlobalObjectIdHash).Append('\n');
            }
            var any = UnityEngine.Object.FindObjectOfType<GameLevelLobbyExtras>(true);
            var run = any == null ? null : any.RunDataManager;
            if (run != null)
            {
                sb.Append("count=").Append(run.weaponSpawnCount).Append(" shields=").Append(run.shieldSpawnCount).Append(" types=");
                var t = run.weaponSpawnTypes;
                for (int i = 0; t != null && i < t.Length; i++) sb.Append(t[i]).Append(' ');
            }
            return sb.ToString();
        }

        // "Safe <Type> <method>": whether a hook can go on that game method.
        internal static string Safe(string arg)
        {
            var p = arg.Split(' ');
            var method = HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName(p[0]), p[1]);
            return method == null ? "no such method" : Detours.Unsafe(method) ?? "safe";
        }

        // "Peek <rva> <bytes>": live code bytes, to see what a detour replaced.
        internal static string Peek(string arg)
        {
            var p = arg.Split(' ');
            long rva = Convert.ToInt64(p[0], 16);
            int n = int.Parse(p[1]);
            foreach (System.Diagnostics.ProcessModule m in System.Diagnostics.Process.GetCurrentProcess().Modules)
            {
                if (!string.Equals(m.ModuleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase)) continue;
                var sb = new StringBuilder();
                for (int i = 0; i < n; i++) sb.Append(System.Runtime.InteropServices.Marshal.ReadByte(m.BaseAddress, (int)rva + i).ToString("X2")).Append(' ');
                return sb.ToString();
            }
            return "no GameAssembly";
        }

        internal static string Give(string arg)
        {
            var run = UnityEngine.Object.FindObjectOfType<RunDataManager>();
            var library = GameLibrary.Instance;
            if (run == null || library == null) return "no run";
            var sb = new StringBuilder();
            foreach (string item in arg.Split(','))
            {
                string[] p = item.Split(':');
                if (p.Length != 3 || !int.TryParse(p[0], out int slot) || !Enum.TryParse(p[1], out InjuryType type) || !int.TryParse(p[2], out int levels))
                {
                    sb.Append(item).Append(" ?  ");
                    continue;
                }
                var def = library.GetInjuryDefinition(type);
                if (def == null || slot < 0 || slot >= run.playerDatas.Count) { sb.Append(item).Append(" none  "); continue; }
                var flags = def.offerModifiers;
                def.offerModifiers = 0;
                try { run.ApplyAddPlayerInjury(slot, type, levels, true); }
                finally { def.offerModifiers = flags; }
                int has = run.playerDatas[slot].HasInjuryInData(type);
                sb.Append($"P{slot + 1} {type} {has} ({flags})  ");
                if (has == 0) sb.Append($"[max {def.maxLevel}, {def.releaseStatus}, offerable {def.MaxLevelOfferable}, in mode {def.IsAvailableInMode}, in build {def.IsAvailableInBuild}]  ");
            }
            return sb.ToString();
        }

        // "call MorePlayers.AfflictAid.Surgeries x": every player's surgery options with their special effects and text.
        internal static string Surgeries(string arg)
        {
            var run = UnityEngine.Object.FindObjectOfType<RunDataManager>();
            if (run == null) return "no run";
            var sb = new StringBuilder();
            var all = run.playerDatas;
            var before = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Collections.Generic.Dictionary<InjuryType, int>>(all.Count);
            for (int i = 0; i < all.Count; i++) before[i] = all[i].injuries;
            for (int i = 0; i < all.Count; i++)
            {
                var options = all[i].surgeryOptions;
                sb.Append($"P{i + 1}:");
                for (int k = 0; options != null && k < options.Count; k++)
                {
                    var s = options[k];
                    sb.Append($" {k}={s.surgeryType}[");
                    for (int e = 0; e < s.specialEffects.Count; e++) sb.Append((int)s.specialEffects[e]).Append(' ');
                    sb.Append(']');
                    if (s.isDonation) sb.Append(" \"" + StringManager.GetSurgeryDesc(s, null, before, i, false).Replace("\n", " / ") + "\"");
                }
                sb.Append(" | ");
            }
            return sb.ToString();
        }

        // "call MorePlayers.AfflictAid.Injuries x": every player's injuries and skills with their levels.
        internal static string Injuries(string arg)
        {
            var run = UnityEngine.Object.FindObjectOfType<RunDataManager>();
            if (run == null) return "no run";
            var sb = new StringBuilder();
            var all = run.playerDatas;
            for (int i = 0; i < all.Count; i++)
            {
                sb.Append($"P{i + 1}:");
                foreach (InjuryType t in Enum.GetValues(typeof(InjuryType)))
                    if ((int)t >= 0 && all[i].HasInjuryInData(t) > 0) sb.Append($" {t} {all[i].HasInjuryInData(t)}");
                foreach (SkillType t in Enum.GetValues(typeof(SkillType)))
                    if ((int)t >= 0 && all[i].HasSkill(t) > 0) sb.Append($" +{t} {all[i].HasSkill(t)}");
                sb.Append(" | ");
            }
            return sb.ToString();
        }

        // "call MorePlayers.AfflictAid.Fight x": the player-count multipliers and every live enemy with its health.
        internal static string Fight(string arg)
        {
            var sb = new StringBuilder();
            int n = PlayerManager.Instance.PlayerCount;
            sb.Append($"players {n} | budget {GladiatorConsts.PlayerCountLevelDifficultyMultiplier:0.###} | boss health {GladiatorConsts.GetEnemyDayDamageScalingMultiplier(EnemyTier.BigBoss, true):0.###}");
            sb.Append($" | pleb health {GladiatorConsts.GetEnemyDayDamageScalingMultiplier(EnemyTier.Pleb, true):0.###} damage {GladiatorConsts.GetEnemyDayDamageScalingMultiplier(EnemyTier.Pleb, false):0.###}");
            sb.Append($" | downed speed-up {GladiatorConsts.DownedPlayerWaveSpeedUp(n):0.##} | crowd {GladiatorConsts.CrowdMaxSupportMultiplier:0.###} | elite per player {GladiatorConsts.EliteUpgradePercPerExtraPlayer:0.###} | max enemies {GladiatorConsts.MaxEnemies}");
            var manager = UnityEngine.Object.FindObjectOfType<EnemyManager>();
            if (manager == null) return sb.ToString();
            sb.Append($" | wave {manager.currentWave.Value} | enemies {manager.currentEnemies.Count}:");
            for (int i = 0; i < manager.currentEnemies.Count; i++)
            {
                var e = manager.currentEnemies[i];
                if (e != null) sb.Append($" {e.name.Replace("(Clone)", "")} {e.health.Value}/{e.MaxHealth}");
            }
            return sb.ToString();
        }

        // "call MorePlayers.AfflictAid.Hurt <percent>": damages every big boss by that share of its full health.
        internal static string Hurt(string arg)
        {
            var manager = UnityEngine.Object.FindObjectOfType<EnemyManager>();
            if (manager == null) return "no fight";
            ulong source = PlayerManager.Instance.players[0].NetworkObjectId;
            var sb = new StringBuilder();
            var bosses = manager.currentBigBosses;
            for (int i = 0; i < bosses.Count; i++)
            {
                var e = bosses[i];
                if (e == null) continue;
                int damage = (int)(e.MaxHealth * float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture) / 100f);
                e.TakeDamageRpc(damage, source, false, DamageType.Slash, false, false, false, false, new Unity.Netcode.RpcParams());
                sb.Append($"{e.name.Replace("(Clone)", "")} -{damage} -> {e.health.Value}/{e.MaxHealth} ");
            }
            return sb.Length == 0 ? "no big boss" : sb.ToString();
        }

        // "call MorePlayers.AfflictAid.Stuns x": which players show the stunned effect right now.
        internal static string Stuns(string arg)
        {
            var sb = new StringBuilder();
            var players = PlayerManager.Instance.players;
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                bool stunned = p.stunnedPFX != null && p.stunnedPFX.isPlaying;
                sb.Append($"P{p.PlayerIndex + 1}:{(stunned ? "stunned" : "-")} ");
            }
            return sb.ToString();
        }

        internal static string Modes(string arg)
        {
            var library = GameLibrary.Instance;
            if (library == null) return "no library";
            var sb = new StringBuilder();
            var all = library.allInjuries;
            for (int i = 0; i < all.Count; i++)
            {
                var d = all[i];
                if (d == null) continue;
                if (d.maxLevel < 1) sb.Append($"{d.injuryType}=no levels; ");
                else if (d.offerModifiers != 0) sb.Append($"{d.injuryType}={d.offerModifiers}; ");
            }
            return sb.ToString();
        }
    }
}
