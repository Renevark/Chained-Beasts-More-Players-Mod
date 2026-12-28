using System.Collections.Generic;
using System.IO;
using System.Linq;
using Il2CppMissions = Il2CppSystem.Collections.Generic.List<MissionType>;

namespace MorePlayers
{
    // Test aid: "call MorePlayers.ChainSample.Run <runs>" generates that many runs of levels with the game's own
    // generator (GameLibrary.GetRandomLevelDef 9EBB70) for the players now in the session and counts the chain layouts.
    internal static class ChainSample
    {
        static readonly Dictionary<string, int> _tally = new Dictionary<string, int>();
        static int _runs;

        internal static string Run(string arg)
        {
            int runs = int.TryParse(arg, out int n) && n > 0 ? n : 10;
            var library = GameLibrary.Instance;
            var run = UnityEngine.Object.FindObjectOfType<RunDataManager>();
            if (library == null || run == null) return "no run";
            int players = PlayerManager.Instance.PlayerCount;
            int kept = run.completedLevels;
            try
            {
                for (int r = 0; r < runs; r++)
                {
                    var category = (ChainCategory)(-1);
                    var miniBoss = (EnemyType)(-1);
                    var spice = (EnemyType)(-1);
                    string arena = null;
                    var missions = new Il2CppMissions();
                    for (int day = 0; day < 60 && (int)GladiatorConsts.GetAct(day) >= 0; day++)
                    {
                        // RandomlySelectChainLayout (6B0C60) reads the run's own completedLevels for its first-level rule.
                        run.completedLevels = day;
                        var level = library.GetRandomLevelDef(day, category, miniBoss, spice, missions, (EvilOwnerType)(-1), arena);
                        if (level == null) continue;
                        var layout = level.chainLayout;
                        string kind = level.isBigBossLevel ? "boss" : GladiatorConsts.GetAct(day).ToString();
                        Count(kind + "\t" + (layout == null ? "(none)" : layout.name) + "\t" + (layout == null ? "" : layout.chainCategory.ToString()));
                        if (level.isBigBossLevel) continue;
                        if (layout != null) category = layout.chainCategory;
                        spice = level.spiceEnemy;
                        if (level.layout != null) arena = level.layout.name;
                    }
                }
            }
            finally { run.completedLevels = kept; }
            _runs += runs;
            string file = Path.Combine(Path.GetTempPath(), "cb-picker-sample.txt");
            File.WriteAllLines(file, _tally.OrderBy(p => p.Key).Select(p => p.Key + "\t" + p.Value));
            return $"{_runs} runs, {_tally.Values.Sum()} levels, {players} players, difficulty {run.runDifficulty}, written to {file}";
        }

        static void Count(string key)
        {
            _tally.TryGetValue(key, out int c);
            _tally[key] = c + 1;
        }
    }
}
