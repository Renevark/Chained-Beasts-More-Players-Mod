namespace MorePlayers
{
    // The game's player-count tables end at four and use the one-player entry above that.
    internal static class Balance
    {
        const int Stock = 4;
        // Elite chance bonus per extra player (GladiatorConsts +0x100) is linear; above four it keeps the four-player total.
        static float _stockElite = -1f;

        static int Players => PlayerManager.Instance != null ? PlayerManager.Instance.PlayerCount : 0;
        static float Base(int n) => n == 5 ? Plugin.Base5 : Plugin.Base6;
        static float Factor(int n) => n == 5 ? Plugin.Factor5 : Plugin.Factor6;

        // GetPlayerCountMultiplier (8E5360) cannot take a hook (Detours): above four it gives playerCount1P * 0.99, at four playerCount4P * 1.218.
        static float CountScale(int n)
        {
            var config = GladiatorConsts.DifficultyMultipliers;
            float stock = config != null ? config.playerCount1P * 0.99f : 0f;
            return stock > 0f ? config.playerCount4P * Factor(n) / stock : 1f;
        }

        // get_PlayerCountLevelDifficultyMultiplier (9F2200): base table 1.6 / 2.15 / 2.6, else 1.0, times the count factor.
        internal static void LevelBudget(ref float result)
        {
            int n = Players;
            if (n > Stock) result *= CountScale(n) * Base(n);
        }

        // GetEnemyDayDamageScalingMultiplier (9EFDC0): big boss health is a product of the count factor and its own base table.
        internal static void DayScaling(EnemyTier tier, bool health, ref float result)
        {
            if (!health || tier != EnemyTier.BigBoss) return;
            int n = Players;
            if (n > Stock) result *= CountScale(n) * Base(n);
        }

        // get_CrowdMaxSupportMultiplier (9F1E00) returns crowdMaxSupport1P above four.
        internal static void CrowdSupport(ref float result)
        {
            var config = GladiatorConsts.DifficultyMultipliers;
            if (Players > Stock && config != null) result = config.crowdMaxSupport4P;
        }

        // CrowdManager.GetMaxSupportFromEnemy (BA1410) holds support per health 4.173 at four players, 3.861 otherwise.
        internal static void SupportPerHealth(ref float result)
        {
            if (Players > Stock) result *= 4.173f / 3.861f;
        }

        internal static void EliteBonus()
        {
            if (_stockElite < 0f) _stockElite = GladiatorConsts.EliteUpgradePercPerExtraPlayer;
            int n = Players;
            float want = n > Stock ? _stockElite * (Stock - 1) / (n - 1) : _stockElite;
            if (GladiatorConsts.EliteUpgradePercPerExtraPlayer != want) GladiatorConsts.EliteUpgradePercPerExtraPlayer = want;
        }
    }
}
