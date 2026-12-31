using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem.Collections.Generic;
using Dyn = ArenaChainTogether.ChainToDynamicObjectConnection;
using Fixed = ArenaChainTogether.ChainToStaticConnection;
using Link = ArenaChainTogether.ChainToOtherPlayerConnection;

namespace MorePlayers
{
    // Chain data names spawn indices 0-3; connections for the players above that are derived from it.
    internal static class Chains
    {
        const int Stock = 4;

        // EnemyLevelMakeup.RandomlySelectChainLayout (6B0C60) tests validPlayerCounts[playerCount - 1].
        internal static void GrowValid(ArenaLayout arena)
        {
            var all = arena != null ? arena.chainLayouts : null;
            if (all == null) return;
            for (int i = 0; i < all.Length; i++)
            {
                var layout = all[i];
                if (layout == null) continue;
                var v = layout.validPlayerCounts;
                if (v == null || v.Length != Stock) continue;
                // Whatever three or four players may get; the connections added below cover the players left over.
                bool odd = v[2], even = v[3];
                var r = new Il2CppStructArray<bool>(Plugin.Capacity);
                for (int n = 0; n < Stock; n++) r[n] = v[n];
                for (int n = Stock + 1; n <= Plugin.Capacity; n++)
                    r[n - 1] = odd || even;
                layout.validPlayerCounts = r;
            }
        }

        sealed class Extra
        {
            internal string Name, Base;
            internal string[] AlsoBannedWith = new string[0];
            internal float Difficulty;
            internal int[] Links = new int[0];
            internal int[][] Rings = new int[0][];
        }

        // Layouts for exactly six players. Each is a copy of a stock layout of the same arena, so it keeps that layout's
        // arenas, category and flags; Difficulty is added to the stock layout's difficultyScale.
        static readonly Extra[] Extras =
        {
            new Extra { Name = "ChainedIn4sAnd2s", AlsoBannedWith = new[] { "ChainedIn2s" }, Base = "ChainedInSnake", Difficulty = 0.03f, Links = new[] { 0, 1, 1, 2, 2, 3, 4, 5 } },
            new Extra { Name = "ChainedInTriangles", AlsoBannedWith = new[] { "ChainedInLoop" }, Base = "ChainedInSnake", Difficulty = -0.01f, Links = new[] { 0, 1, 1, 2, 2, 0, 3, 4, 4, 5, 5, 3 } },
            new Extra { Name = "ChainedInH", Base = "ChainedInSnake", Difficulty = -0.03f, Links = new[] { 0, 1, 1, 2, 3, 4, 4, 5, 1, 4 } },
            new Extra { Name = "ChainedIn3s2sWithOtherLoose", AlsoBannedWith = new[] { "ChainedIn2s" }, Base = "ChainedIn3sWithOthersLoose", Difficulty = 0.01f, Links = new[] { 0, 1, 1, 2, 3, 4 } },
            new Extra { Name = "ChainedIn2Stars", Base = "ChainedInStar", Difficulty = 0.02f, Rings = new[] { new[] { 0, 1, 2 }, new[] { 3, 4, 5 } } },
            new Extra { Name = "ChainedInStarOfPairs", AlsoBannedWith = new[] { "ChainedIn2s" }, Base = "ChainedInStar", Difficulty = -0.02f, Links = new[] { 0, 1, 2, 3, 4, 5 }, Rings = new[] { new[] { 0, 2, 4 } } },
        };
        const int ExtraPlayers = 6;
        const int ExtraOccurrence = 1;

        static readonly System.Collections.Generic.HashSet<int> _extended = new System.Collections.Generic.HashSet<int>();
        static UnityEngine.Transform _holder;
        static string _force;
        static bool _bulk;

        static Extra FindExtra(string name)
        {
            for (int i = 0; i < Extras.Length; i++)
                if (Extras[i].Name == name) return Extras[i];
            return null;
        }

        static int IndexOf(Il2CppReferenceArray<ArenaChainLayout> all, string name)
        {
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].name == name) return i;
            return -1;
        }

        // GameLevel.get_ChainLayout (6C5A30) indexes chainLayouts itself, so every arena is extended before it is used.
        internal static void ExtendAll()
        {
            var arenas = UnityEngine.Resources.FindObjectsOfTypeAll<ArenaLayout>();
            int before = _extended.Count, added = 0;
            _bulk = true;
            try { for (int i = 0; i < arenas.Length; i++) added += Extend(arenas[i], true); }
            finally { _bulk = false; }
            if (_extended.Count != before)
                Plugin.L.LogInfo($"Chain layouts: {_extended.Count - before} arenas read, {added} six-player layouts added.");
        }

        // RandomlySelectChainLayout (EnemyLevelMakeup.c:882-906) takes index 1, 2 or 9 on a run's first level with no
        // other test than index < Length, so an arena with fewer stock layouts than that gets no extra ones.
        const int FixedIndexReach = 10;

        // asset: a spawned arena is a copy of its asset as the last build left it, so only assets show stock data.
        internal static int Extend(ArenaLayout arena, bool asset)
        {
            var all = arena == null ? null : arena.chainLayouts;
            if (all == null || all.Length == 0) return 0;
            int id = arena.GetInstanceID();
            if (_extended.Contains(id) && Grown(all)) return 0;
            bool first = asset && !_extended.Contains(id);
            GrowValid(arena);
            var made = new System.Collections.Generic.List<ArenaChainLayout>();
            for (int i = 0; first && i < all.Length; i++)
            {
                var t = all[i] == null ? null : all[i].TryCast<ArenaChainTogether>();
                if (t != null && FindExtra(t.name) == null && !StockShaped(t))
                    Plugin.L.LogWarning($"Chains: {arena.name}/{t.name} names a player above {Stock} or a weight for {Stock} without player 1; its data will be misread.");
            }
            for (int i = 0; Plugin.Capacity >= ExtraPlayers && all.Length >= FixedIndexReach && i < Extras.Length; i++)
            {
                var e = Extras[i];
                if (IndexOf(all, e.Name) >= 0) continue;
                int at = IndexOf(all, e.Base);
                var from = at < 0 ? null : all[at].TryCast<ArenaChainTogether>();
                var valid = from == null ? null : from.validPlayerCounts;
                if (valid == null || valid.Length < ExtraPlayers || !valid[ExtraPlayers - 1]) continue;
                var copy = Make(e, from);
                if (copy != null) made.Add(copy);
            }
            if (made.Count > 0)
            {
                var grown = new Il2CppReferenceArray<ArenaChainLayout>(all.Length + made.Count);
                for (int i = 0; i < all.Length; i++) grown[i] = all[i];
                for (int i = 0; i < made.Count; i++) grown[all.Length + i] = made[i];
                arena.chainLayouts = grown;
                if (!_bulk) Plugin.L.LogInfo($"Chain layouts: {arena.name} got {made.Count} six-player layouts of its own.");
            }
            _extended.Add(id);
            return made.Count;
        }

        static bool Grown(Il2CppReferenceArray<ArenaChainLayout> all)
        {
            for (int i = 0; i < all.Length; i++)
            {
                var v = all[i] == null ? null : all[i].validPlayerCounts;
                if (v != null) return v.Length != Stock;
            }
            return true;
        }

        static ArenaChainTogether Make(Extra e, ArenaChainTogether from)
        {
            var stockWeights = from.dynamicChainConnections;
            if (e.Rings.Length > 0 && (stockWeights == null || stockWeights.Count == 0)) return null;
            // A subclass adds entries of its own on every build, and spawn points or static objects belong to the stock layout.
            if (Loop(from) || EndBall(from) || EndGround(from)) return null;
            if (from.overrideSpawnPoints != null && from.overrideSpawnPoints.Length > 0) return null;
            if (from.staticObjectsToSpawn != null && from.staticObjectsToSpawn.Count > 0) return null;
            if (from.staticChainConnections != null && from.staticChainConnections.Count > 0) return null;
            if (_holder == null)
            {
                var holder = new UnityEngine.GameObject("MorePlayers chain layouts");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
                _holder = holder.transform;
            }
            var go = UnityEngine.Object.Instantiate(from.gameObject, _holder);
            go.name = e.Name;
            var t = go.GetComponent<ArenaChainTogether>();
            var stockLinks = from.playerChainConnections;
            var like = stockLinks != null && stockLinks.Count > 0 ? stockLinks[0] : null;
            var links = new List<Link>();
            for (int i = 0; i + 1 < e.Links.Length; i += 2) links.Add(NewLink(e.Links[i], e.Links[i + 1], like));
            var weights = new List<Dyn>();
            for (int i = 0; i < e.Rings.Length; i++)
            {
                var who = new List<int>();
                for (int k = 0; k < e.Rings[i].Length; k++) who.Add(e.Rings[i][k]);
                var c = new Dyn();
                c.connectedPlayers = who;
                c.objectPrefab = stockWeights[0].objectPrefab;
                c.spawnAtZero = false;
                weights.Add(c);
            }
            t.playerChainConnections = links;
            t.dynamicChainConnections = weights;
            t.staticChainConnections = new List<Fixed>();
            var only = new Il2CppStructArray<bool>(Plugin.Capacity);
            only[ExtraPlayers - 1] = true;
            t.validPlayerCounts = only;
            t.occurrenceMultiplier = ExtraOccurrence;
            t.difficultyScale = UnityEngine.Mathf.Clamp(from.difficultyScale + e.Difficulty, 0.3f, 1f);
            return t;
        }

        // EnemyDef.IsBannedFromChainLayout (9DE210) matches the layout's name against ChainLayout names.
        internal static bool BannedLikeBase(EnemyDef enemy, ArenaChainLayout layout)
        {
            var e = enemy == null || layout == null ? null : FindExtra(layout.name);
            var banned = e == null ? null : enemy.bannedChainLayouts;
            for (int i = 0; banned != null && i < banned.Count; i++)
            {
                string name = banned[i].ToString();
                if (name == e.Base || System.Array.IndexOf(e.AlsoBannedWith, name) >= 0) return true;
            }
            return false;
        }

        // Test aid: "call MorePlayers.Chains.Force <layout name>" makes the next levels use that layout where the arena has it.
        internal static string Force(string name)
        {
            _force = string.IsNullOrEmpty(name) || name == "none" ? null : name.Trim();
            return "forced layout: " + (_force ?? "none");
        }

        internal static void Forced(EnemyLevelMakeup makeup)
        {
            if (_force == null || makeup == null || makeup.layout == null) return;
            var all = makeup.layout.chainLayouts;
            int at = all == null ? -1 : IndexOf(all, _force);
            if (at < 0) { Plugin.L.LogInfo($"Forced layout {_force} is not in {makeup.layout.name}."); return; }
            makeup.chainLayout = all[at];
            makeup.chainLayoutIndex = at;
            Plugin.L.LogInfo($"Forced layout {_force} in {makeup.layout.name} (index {at}).");
        }

        // PlayerManager.get_PlayersInSpawnOrder (7D6030) builds a List<Player>; anything else is left to the game.
        internal static int Count(IList<Player> players)
        {
            var list = players != null ? players.TryCast<List<Player>>() : null;
            if (list == null) Plugin.L.LogWarning("Chains: player list of an unknown kind, layout left as stock.");
            return list != null ? list.Count : 0;
        }

        internal static bool Loop(ArenaChainTogether t) => t.TryCast<ArenaChainPlayersInLoop>() != null;
        internal static bool EndBall(ArenaChainTogether t) => t.TryCast<ArenaChainAttachFinalPlayerToBall>() != null;
        internal static bool EndGround(ArenaChainTogether t) => t.TryCast<ArenaChainAttachFinalPlayerToGround>() != null;

        // ArenaChainPlayersInLoop (66B7B0) clears and rebuilds its lists for any count.
        internal static void Apply(ArenaChainTogether t, int players)
        {
            RestorePlayers();
            if (t == null || players <= 0 || Loop(t)) return;
            if (FindExtra(t.name) != null)
            {
                Plugin.L.LogInfo($"Chains {t.name} for {players}: six-player layout.");
                return;
            }
            var links = t.playerChainConnections;
            var anchors = t.staticChainConnections;
            var weights = t.dynamicChainConnections;
            Strip(links, anchors, weights);
            if (players <= Stock) return;

            bool snake = Snake(links);
            int addedLinks = 0, addedAnchors = 0, addedWeights = 0;
            // A player whose partner's seat is empty, where the stock four are all in groups: joins one, or gets a ball.
            int way = -1;
            var alone = new System.Collections.Generic.List<int>();
            var tied = new System.Collections.Generic.HashSet<int>();
            if (links != null)
            {
                if (snake || Threes(t))
                {
                    for (int p = Stock; p < players; p++) { links.Add(NewLink(p - 1, p, links[0])); addedLinks++; }
                }
                else
                {
                    int stock = links.Count;
                    bool grouped = AllLinked(links);
                    for (int i = 0; i < stock; i++)
                    {
                        var l = links[i];
                        int a = l.player0SpawnIndex + Stock, b = l.player1SpawnIndex + Stock;
                        if (a < players && b < players) { links.Add(NewLink(a, b, l)); addedLinks++; continue; }
                        int odd = a < players ? a : b < players ? b : -1;
                        // With a weight of their own (BallPlayerPlayer) the odd one keeps it, as the third of three does in stock.
                        bool weighted = odd >= 0 && weights != null && Held(weights, odd - Stock);
                        if (!grouped || odd < 0 || weighted || !tied.Add(odd)) continue;
                        if (way < 0) way = Way(weights != null);
                        if ((way & 1) == 1) { alone.Add(odd); continue; }
                        links.Add(NewLink(links[(way >> 1) % stock].player1SpawnIndex, odd, l));
                        addedLinks++;
                    }
                }
            }
            if (anchors != null && !snake)
            {
                int stock = anchors.Count;
                for (int i = 0; i < stock; i++)
                {
                    var s = anchors[i];
                    int p = s.playerSpawnIndex + Stock;
                    if (p >= players) continue;
                    var c = new Fixed();
                    c.playerSpawnIndex = p;
                    c.staticObjectIndex = s.staticObjectIndex;
                    c.staticObjectConnectionIndex = s.staticObjectConnectionIndex;
                    anchors.Add(c);
                    addedAnchors++;
                }
            }
            if (weights != null)
            {
                int stock = weights.Count;
                bool shared = !snake && SharedByAll(weights, stock);
                for (int i = 0; i < stock; i++)
                {
                    var w = weights[i];
                    var who = w.connectedPlayers;
                    if (who == null || who.Count == 0) continue;
                    if (who.Count >= Stock)
                    {
                        // BuildWeightChains (66C780) takes attach point i % count, so a weight made for four holds more.
                        for (int p = Stock; p < players; p++) who.Add(p);
                        addedWeights++;
                        continue;
                    }
                    if (snake) continue;
                    bool ballOfThree = stock == 1 && who.Count == 3;
                    int shift = ballOfThree ? 3 : Stock;
                    var moved = new List<int>();
                    bool whole = true;
                    for (int k = 0; k < who.Count; k++)
                    {
                        int p = who[k] + shift;
                        if (p >= players) whole = false; else moved.Add(p);
                    }
                    if (!whole && shared && !ballOfThree)
                    {
                        if (moved.Count == 0) continue;
                        if (way < 0) way = Way(true);
                        if ((way & 1) == 1) { for (int k = 0; k < moved.Count; k++) alone.Add(moved[k]); continue; }
                        // BuildWeightChains (66C780) takes tie point i % count, so the weight for two holds a third.
                        var held = weights[(way >> 1) % stock].connectedPlayers;
                        for (int k = 0; k < moved.Count; k++) held.Add(moved[k]);
                        addedWeights++;
                        continue;
                    }
                    if (!whole && !(ballOfThree && moved.Count == 2)) continue;
                    var c = new Dyn();
                    c.connectedPlayers = moved;
                    c.objectPrefab = w.objectPrefab;
                    c.spawnAtZero = w.spawnAtZero;
                    weights.Add(c);
                    addedWeights++;
                }
                for (int k = 0; k < alone.Count; k++)
                {
                    var one = new List<int>();
                    one.Add(alone[k]);
                    var c = new Dyn();
                    c.connectedPlayers = one;
                    c.objectPrefab = Ball();
                    c.spawnAtZero = false;
                    weights.Add(c);
                    addedWeights++;
                }
                // A player left without a link or a weight takes what the loose player two below has.
                for (int p = Stock; p < players; p++)
                {
                    if (Linked(links, p) || Held(weights, p) || Anchored(anchors, p)) continue;
                    for (int i = 0; i < stock; i++)
                    {
                        var w = weights[i];
                        var who = w.connectedPlayers;
                        if (who == null || who.Count != 1 || who[0] != p - 2) continue;
                        var one = new List<int>();
                        one.Add(p);
                        var c = new Dyn();
                        c.connectedPlayers = one;
                        c.objectPrefab = w.objectPrefab;
                        c.spawnAtZero = w.spawnAtZero;
                        weights.Add(c);
                        addedWeights++;
                    }
                }
            }
            string spare = way < 0 ? "" : (way & 1) == 1 ? " Odd player: own ball." : $" Odd player: with group {(way >> 1) + 1}.";
            Plugin.L.LogInfo($"Chains {t.name} for {players}: +{addedLinks} links, +{addedAnchors} anchors, +{addedWeights} weights.{spare}");
        }

        static int _join = -1;
        static UnityEngine.GameObject _ball;

        // Test aid: "call MorePlayers.Chains.Join <0-3|none>": 0 and 2 join the first and second group, 1 and 3 give a ball.
        internal static string Join(string way)
        {
            _join = int.TryParse(way, out int n) && n >= 0 ? n : -1;
            return "odd player: " + (_join < 0 ? "from the run's seed" : "way " + (_join & 3));
        }

        // Even: join group way / 2. Odd: a ball of their own. One in three each, the same on every peer: the run's seed and finished levels.
        static int Way(bool weights)
        {
            bool ball = weights && Ball() != null;
            if (_join >= 0) return ball ? _join & 3 : _join & 2;
            var run = NetworkSingleton<NetworkSession>.Instance?.runDataManager;
            if (run == null) run = UnityEngine.Object.FindObjectOfType<RunDataManager>();
            if (run == null) Plugin.L.LogWarning("Chains: no run data, the odd player's tie is picked without the run's seed.");
            uint x = run == null ? 0u : unchecked((uint)(run.runSeed * 31 + run.completedLevels));
            x = unchecked(x * 2654435761u);
            x ^= x >> 15;
            x = unchecked(x * 2246822519u);
            x ^= x >> 13;
            int pick = (int)(x % (ball ? 3u : 2u));
            return pick == 2 ? 1 : pick << 1;
        }

        // The stock ball for one player (BallAndChain).
        static UnityEngine.GameObject Ball()
        {
            if (_ball != null) return _ball;
            var all = UnityEngine.Resources.FindObjectsOfTypeAll<ArenaChainTogether>();
            for (int i = 0; i < all.Length; i++)
            {
                var weights = all[i] == null ? null : all[i].dynamicChainConnections;
                for (int k = 0; weights != null && k < weights.Count; k++)
                {
                    var w = weights[k];
                    var who = w == null ? null : w.connectedPlayers;
                    if (who == null || who.Count != 1 || w.objectPrefab == null || w.objectPrefab.name != "ChainWeight") continue;
                    return _ball = w.objectPrefab;
                }
            }
            return null;
        }

        static bool AllLinked(List<Link> links)
        {
            for (int p = 0; p < Stock; p++)
                if (!Linked(links, p)) return false;
            return true;
        }

        // Every stock player hangs on a weight shared with another, and no weight holds them all.
        static bool SharedByAll(List<Dyn> weights, int stock)
        {
            int held = 0;
            for (int i = 0; i < stock; i++)
            {
                var who = weights[i].connectedPlayers;
                if (who == null || who.Count < 2 || who.Count >= Stock) return false;
                for (int k = 0; k < who.Count; k++)
                    if (who[k] < Stock) held++;
            }
            return held == Stock;
        }

        static readonly System.Collections.Generic.Dictionary<int, int> _spread = new System.Collections.Generic.Dictionary<int, int>();
        static List<int> _swapped;
        static int _swappedAt;

        // BuildWeightChains (66C780) ties list position i to tie point i % count, in hierarchy order, so with four tie
        // points positions 4 and 5 double the arms of positions 0 and 1. The second tie point changes places with the
        // one opposite the first, and the same two list positions change places for the call, so players 0-3 keep
        // their arms and the doubled arms are opposite. The opposite point is read from the prefab: live points move.
        internal static void SpreadTiePoints(UnityEngine.GameObject weight, ArenaChainTogether.PendingWeightChains pending)
        {
            RestorePlayers();
            var link = weight == null || pending == null ? null : pending.connection;
            var who = link == null ? null : link.connectedPlayers;
            if (who == null || who.Count < Stock + 2) return;
            int id = weight.GetInstanceID();
            if (!_spread.TryGetValue(id, out int far))
            {
                far = Opposite(link.objectPrefab);
                var points = far > 1 ? weight.GetComponentsInChildren<ChainAttachmentPoint>() : null;
                if (points == null || points.Length != Stock || points[1].transform.parent != points[far].transform.parent) far = 0;
                if (far > 1)
                {
                    var near = points[1].transform;
                    var opposite = points[far].transform;
                    int a = near.GetSiblingIndex(), b = opposite.GetSiblingIndex();
                    opposite.SetSiblingIndex(a);
                    near.SetSiblingIndex(b);
                }
                _spread[id] = far;
            }
            if (far <= 1) return;
            Swap(who, 1, far);
            _swapped = who;
            _swappedAt = far;
        }

        // Which stock spawn point the sixth player stands beside: the one whose arm they share, else the second.
        internal static int SixthBeside(ArenaLayout arena, int layoutIndex)
        {
            var all = arena == null ? null : arena.chainLayouts;
            var t = all == null || layoutIndex < 0 || layoutIndex >= all.Length || all[layoutIndex] == null ? null : all[layoutIndex].TryCast<ArenaChainTogether>();
            var weights = t == null ? null : t.dynamicChainConnections;
            for (int i = 0; weights != null && i < weights.Count; i++)
            {
                var who = weights[i].connectedPlayers;
                if (who == null || who.Count < Stock) continue;
                int far = Opposite(weights[i].objectPrefab);
                return far > 1 ? far : 1;
            }
            return 1;
        }

        internal static void RestorePlayers()
        {
            if (_swapped == null) return;
            if (_swapped.Count > _swappedAt) Swap(_swapped, 1, _swappedAt);
            _swapped = null;
        }

        static void Swap(List<int> list, int a, int b)
        {
            int v = list[a];
            list[a] = list[b];
            list[b] = v;
        }

        static int Opposite(UnityEngine.GameObject prefab)
        {
            var points = prefab == null ? null : prefab.GetComponentsInChildren<ChainAttachmentPoint>(true);
            if (points == null || points.Length != Stock) return 0;
            var first = points[0].transform;
            int far = 0;
            float best = -1f;
            for (int i = 1; i < Stock; i++)
            {
                var t = points[i].transform;
                if (t.parent != first.parent) return 0;
                float d = (t.localPosition - first.localPosition).sqrMagnitude;
                if (d > best + 1e-4f) { best = d; far = i; }
            }
            return far;
        }

        static bool Has(List<Link> links, int a, int b)
        {
            for (int i = 0; i < links.Count; i++)
                if (links[i].player0SpawnIndex == a && links[i].player1SpawnIndex == b) return true;
            return false;
        }

        static bool Linked(List<Link> links, int p)
        {
            for (int i = 0; links != null && i < links.Count; i++)
                if (links[i].player0SpawnIndex == p || links[i].player1SpawnIndex == p) return true;
            return false;
        }

        static bool Anchored(List<Fixed> anchors, int p)
        {
            for (int i = 0; anchors != null && i < anchors.Count; i++)
                if (anchors[i].playerSpawnIndex == p) return true;
            return false;
        }

        static bool Held(List<Dyn> weights, int p)
        {
            for (int i = 0; i < weights.Count; i++)
            {
                var who = weights[i].connectedPlayers;
                for (int k = 0; who != null && k < who.Count; k++)
                    if (who[k] == p) return true;
            }
            return false;
        }

        // What Strip relies on to tell stock entries from derived ones.
        static bool StockShaped(ArenaChainTogether t)
        {
            var links = t.playerChainConnections;
            for (int i = 0; links != null && i < links.Count; i++)
                if (links[i].player0SpawnIndex >= Stock || links[i].player1SpawnIndex >= Stock) return false;
            var anchors = t.staticChainConnections;
            for (int i = 0; anchors != null && i < anchors.Count; i++)
                if (anchors[i].playerSpawnIndex >= Stock) return false;
            var weights = t.dynamicChainConnections;
            for (int i = 0; weights != null && i < weights.Count; i++)
            {
                var who = weights[i].connectedPlayers;
                bool first = false;
                for (int k = 0; who != null && k < who.Count; k++)
                {
                    if (who[k] >= Stock) return false;
                    if (who[k] == 0) first = true;
                }
                if (who != null && who.Count >= Stock && !first) return false;
            }
            return true;
        }

        static bool Snake(List<Link> links) => links != null && Has(links, 0, 1) && Has(links, 1, 2) && Has(links, 2, 3);

        static bool Threes(ArenaChainTogether t)
        {
            var links = t != null ? t.playerChainConnections : null;
            if (links == null || Snake(links)) return false;
            int stock = 0;
            for (int i = 0; i < links.Count; i++)
                if (links[i].player0SpawnIndex < Stock && links[i].player1SpawnIndex < Stock) stock++;
            return stock == 2 && Has(links, 0, 1) && Has(links, 1, 2);
        }

        static Link NewLink(int a, int b, Link like)
        {
            var c = new Link();
            c.player0SpawnIndex = a;
            c.player1SpawnIndex = b;
            if (like != null) c.offsetCenter = like.offsetCenter;
            return c;
        }

        // RandomlySelectChainLayout reads SlowsPlayersDown (66FDA0: any weight with a prefab), so it must see stock data.
        internal static void StripAll(ArenaLayout arena)
        {
            var all = arena == null ? null : arena.chainLayouts;
            for (int i = 0; all != null && i < all.Length; i++)
            {
                var t = all[i] == null ? null : all[i].TryCast<ArenaChainTogether>();
                if (t == null || Loop(t) || FindExtra(t.name) != null) continue;
                Strip(t.playerChainConnections, t.staticChainConnections, t.dynamicChainConnections);
            }
        }

        // Added links, anchors and weight players are the ones above the stock four.
        static void Strip(List<Link> links, List<Fixed> anchors, List<Dyn> weights)
        {
            if (links != null)
                for (int i = links.Count - 1; i >= 0; i--)
                    if (links[i].player0SpawnIndex >= Stock || links[i].player1SpawnIndex >= Stock) links.RemoveAt(i);
            if (anchors != null)
                for (int i = anchors.Count - 1; i >= 0; i--)
                    if (anchors[i].playerSpawnIndex >= Stock) anchors.RemoveAt(i);
            if (weights == null) return;
            for (int i = weights.Count - 1; i >= 0; i--)
            {
                var who = weights[i].connectedPlayers;
                if (who == null) continue;
                bool extra = false, first = false;
                int stock = 0;
                for (int k = 0; k < who.Count; k++)
                {
                    if (who[k] >= Stock) extra = true; else stock++;
                    if (who[k] == 0) first = true;
                }
                if (!extra) continue;
                // A stock entry that took extra players holds player 0 or two stock players; (3 4 5) is a copy of (0 1 2).
                if (!first && stock < 2) { weights.RemoveAt(i); continue; }
                for (int k = who.Count - 1; k >= 0; k--)
                    if (who[k] >= Stock) who.RemoveAt(k);
            }
        }
    }
}
