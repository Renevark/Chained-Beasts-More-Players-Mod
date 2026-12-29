using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace MorePlayers
{
    internal static class Hub
    {
        const int Cap = Plugin.Capacity;
        const float Ring = 1.5f;

        // PersistentData.sessionData is built before the plugin loads, so its arrays have the stock length.
        internal static void GrowSession()
        {
            var old = PersistentData.sessionData;
            if (old == null || old.SeatSelected == null || old.SeatSelected.Length >= Cap) return;
            var s = new PersistentData.SessionData();
            if (s.SeatSelected == null || s.SeatSelected.Length < Cap)
            {
                Plugin.L.LogWarning("Session data could not be grown.");
                return;
            }
            Copy(old.SeatSelected, s.SeatSelected);
            Copy(old.BeastsSelected, s.BeastsSelected);
            Copy(old.BeastVariantsSelected, s.BeastVariantsSelected);
            Copy(old.GendersSelected, s.GendersSelected);
            Copy(old.CosmeticsSelected, s.CosmeticsSelected);
            Copy(old.ColourSelected, s.ColourSelected);
            PersistentData.sessionData = s;
        }

        static void Copy<T>(Il2CppStructArray<T> from, Il2CppStructArray<T> to) where T : unmanaged
        {
            if (from == null || to == null) return;
            for (int i = 0; i < from.Length && i < to.Length; i++) to[i] = from[i];
        }

        // GameLevelLobby.OnNetworkSpawn (6CCA80) spawns each player at spawnPositions[playerIndex].
        internal static void ExtendSpawns()
        {
            var all = Object.FindObjectsByType<GameLevelLobbyExtras>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) all[i].spawnPositions = Spawns(all[i].spawnPositions);
        }

        static Il2CppReferenceArray<Transform> Spawns(Il2CppReferenceArray<Transform> a)
        {
            if (a == null || a.Length == 0 || a.Length >= Cap) return a;
            var r = new Il2CppReferenceArray<Transform>(Cap);
            for (int i = 0; i < Cap; i++) r[i] = a[i < a.Length ? i : a.Length - 1];
            if (a.Length != 4 || Cap != 6 || a[0] == null || a[1] == null || a[2] == null || a[3] == null) return r;

            // Slots 5 and 6 go outside the two longer sides of the stock rectangle, on a ring through its corners.
            Vector3 centre = (a[0].position + a[1].position + a[2].position + a[3].position) / 4f;
            float radius = (a[0].position - centre).magnitude * Ring;
            Vector3 side = (a[0].position + a[2].position) / 2f - centre, other = (a[0].position + a[1].position) / 2f - centre;
            int far = 2;
            if (other.sqrMagnitude > side.sqrMagnitude) { side = other; far = 1; }
            if (side.sqrMagnitude < 0.0001f) return r;
            side = side.normalized * radius;
            r[4] = Point(a[0], centre + side, 5);
            r[5] = Point(a[3], centre - side, 6);
            Plugin.L.LogInfo($"Hub spawn points extended to {Cap} (beside slots 1 and {far + 1}, and across).");
            return r;
        }

        // GameLevel.OnStateChanged (6C0470) spawns client i at GetSpawnPoints(...)[spawn order]; arenas have four points.
        // Player 5 stands beside spawn 1; sixthBeside is the stock spawn whose capstan arm player 6 shares (Chains.SixthBeside).
        internal static Il2CppReferenceArray<Transform> ArenaSpawns(Il2CppReferenceArray<Transform> a, int playerCount, int sixthBeside)
        {
            if (a == null || a.Length == 0 || a.Length >= playerCount) return a;
            if (_arena.TryGetValue(a.Pointer, out var made) && made.Length >= playerCount && made[made.Length - 1] != null) return made;
            Vector3 centre = Vector3.zero;
            for (int i = 0; i < a.Length; i++) centre += a[i].position;
            centre /= a.Length;
            var r = new Il2CppReferenceArray<Transform>(playerCount);
            for (int i = 0; i < a.Length; i++) r[i] = a[i];
            for (int i = a.Length; i < playerCount; i++)
            {
                var near = a[(i == a.Length + 1 && sixthBeside < a.Length ? sixthBeside : i - a.Length) % a.Length];
                Vector3 inward = centre - near.position;
                inward.y = 0f;
                Vector3 step = inward.sqrMagnitude < 0.01f ? near.right * Beside : inward.normalized * Beside;
                r[i] = Point(near, near.position + step, i + 1);
            }
            _arena[a.Pointer] = r;
            return r;
        }

        const float Beside = 1.5f;
        static readonly System.Collections.Generic.Dictionary<System.IntPtr, Il2CppReferenceArray<Transform>> _arena =
            new System.Collections.Generic.Dictionary<System.IntPtr, Il2CppReferenceArray<Transform>>();

        // BossLevelDef.GenerateLevel (672A20) reads chainLayoutsPerPlayerCount[playerCount - 1].
        internal static void GrowBossLayouts(BossLevelDef def)
        {
            var a = def.chainLayoutsPerPlayerCount;
            if (a == null || a.Length == 0 || a.Length >= Cap) return;
            var r = new Il2CppStructArray<int>(Cap);
            for (int i = 0; i < Cap; i++) r[i] = a[i < a.Length ? i : a.Length - 1];
            def.chainLayoutsPerPlayerCount = r;
        }

        // TutorialManager.StartChainFollow (8D90B0) reads tutorialLevel.playerWaitTransforms[playerIndex]; the scene has four.
        // Players 5 and 6 wait behind the two middle spots, away from the enemy rally point.
        internal static void WaitSpots(TutorialManager manager)
        {
            var level = manager.tutorialLevel;
            var list = level == null ? null : level.playerWaitTransforms;
            int n = PlayerManager.Instance.PlayerCount;
            if (list == null || list.Count == 0 || list.Count >= n) return;
            int stock = list.Count;
            Vector3 centre = Vector3.zero;
            for (int i = 0; i < stock; i++) centre += list[i].position;
            centre /= stock;
            Vector3 back = level.enemyRallyTransform == null ? Vector3.left : centre - level.enemyRallyTransform.position;
            back.y = 0f;
            back = back.sqrMagnitude < 0.01f ? Vector3.left : back.normalized;
            for (int i = stock; i < n; i++)
            {
                var near = list[Mathf.Min(stock - 1, 1 + (i - stock) % Mathf.Max(1, stock - 2))];
                list.Add(Point(near, near.position + back * WaitRow * (1 + (i - stock) / Mathf.Max(1, stock - 2)), i + 1));
            }
        }

        const float WaitRow = 2f;

        static Transform Point(Transform original, Vector3 position, int slot)
        {
            var copy = Object.Instantiate(original.gameObject, original.parent);
            copy.name = original.name + " (slot " + slot + ")";
            copy.transform.SetPositionAndRotation(position, original.rotation);
            return copy.transform;
        }
    }
}
