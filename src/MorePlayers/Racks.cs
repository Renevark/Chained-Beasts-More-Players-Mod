using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MorePlayers
{
    // First room: weapon racks, rack types and shields for players 5 and 6.
    internal static class Racks
    {
        const int Cap = Plugin.Capacity;
        const float ShieldStep = 1.25f;

        // PopulateScenePlacedObjects (308CB90) registers only active network objects; the hub's spare racks are inactive.
        internal static void Wake(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                foreach (var extras in roots[i].GetComponentsInChildren<GameLevelLobbyExtras>(true))
                {
                    try { AddRacks(extras); }
                    catch (System.Exception e) { Plugin.L.LogError("Racks.AddRacks: " + e); }
                    try { AddShieldSpot(extras); }
                    catch (System.Exception e) { Plugin.L.LogError("Racks.AddShieldSpot: " + e); }
                }
        }

        static void AddRacks(GameLevelLobbyExtras extras)
        {
            var racks = extras.weaponRackNetworkObjects;
            var swords = extras.weaponRackPositionsSword;
            if (racks == null || swords == null || racks.Length == 0 || racks.Length >= Cap || swords.Length != racks.Length) return;
            for (int i = 0; i < racks.Length; i++) if (racks[i] == null || swords[i] == null) return;

            var home = swords[0].transform.parent.parent;
            var spares = new List<NetworkObject>();
            for (int i = 0; i < home.childCount; i++)
            {
                var child = home.GetChild(i);
                if (child.gameObject.activeSelf) continue;
                var rack = child.GetComponentInChildren<NetworkObject>(true);
                if (rack == null || rack.transform.parent != child || rack.GetComponent<WeaponEmbedTarget>() == null) continue;
                if (!rack.gameObject.activeSelf || !rack.enabled) continue;
                bool used = false;
                for (int k = 0; k < racks.Length; k++) used |= racks[k].Pointer == rack.Pointer;
                if (!used) spares.Add(rack);
            }
            spares.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));
            int add = System.Math.Min(spares.Count, Cap - racks.Length);
            if (add == 0) return;

            var templates = new int[add];
            for (int k = 0; k < add; k++) templates[k] = Template(swords, spares[k].transform.parent);

            for (int k = 0; k < add; k++) Dress(spares[k], racks[templates[k]]);
            var sword = Points(swords, spares, templates, add);
            if (sword.Length != racks.Length + add) return;
            extras.weaponRackPositionsSword = sword;
            extras.weaponRackPositionsSpear = Points(extras.weaponRackPositionsSpear, spares, templates, add);
            extras.weaponRackPositionsFlail = Points(extras.weaponRackPositionsFlail, spares, templates, add);
            extras.weaponRackPositionsMace = Points(extras.weaponRackPositionsMace, spares, templates, add);
            extras.weaponRackPositionsAxe = Points(extras.weaponRackPositionsAxe, spares, templates, add);
            extras.weaponRackPositionsBow = Points(extras.weaponRackPositionsBow, spares, templates, add);
            extras.weaponRackPositionsGreatSword = Points(extras.weaponRackPositionsGreatSword, spares, templates, add);
            extras.weaponRackPositionsCrossbow = Points(extras.weaponRackPositionsCrossbow, spares, templates, add);

            var grown = new Il2CppReferenceArray<NetworkObject>(racks.Length + add);
            for (int i = 0; i < racks.Length; i++) grown[i] = racks[i];
            for (int k = 0; k < add; k++) grown[racks.Length + k] = spares[k];
            extras.weaponRackNetworkObjects = grown;
            for (int k = 0; k < add; k++) spares[k].transform.parent.gameObject.SetActive(true);
        }

        // The rack on the same wall (same facing) that is nearest.
        static int Template(Il2CppReferenceArray<GameObject> swords, Transform spareRoot)
        {
            int best = 0;
            float bestScore = float.MaxValue;
            for (int i = 0; i < swords.Length; i++)
            {
                var root = swords[i].transform.parent;
                float score = Quaternion.Angle(root.rotation, spareRoot.rotation) * 10f + Vector3.Distance(root.position, spareRoot.position);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        // The spare has blockout meshes beside it and only one of the themed rack meshes.
        static void Dress(NetworkObject spare, NetworkObject template)
        {
            var root = spare.transform.parent;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child != spare.transform && child.GetComponent<MeshRenderer>() != null) child.gameObject.SetActive(false);
            }
            var from = template.transform;
            var to = spare.transform;
            to.localPosition = from.localPosition;
            to.localRotation = from.localRotation;
            to.localScale = from.localScale;
            for (int i = 0; i < from.childCount; i++)
            {
                var mesh = from.GetChild(i);
                if (mesh.GetComponent<MeshRenderer>() == null) continue;
                var own = to.Find(mesh.name);
                if (own == null)
                {
                    own = Object.Instantiate(mesh.gameObject, to).transform;
                    own.name = mesh.name;
                    own.localPosition = mesh.localPosition;
                    own.localRotation = mesh.localRotation;
                    own.localScale = mesh.localScale;
                }
                own.gameObject.SetActive(mesh.gameObject.activeSelf);
            }
        }

        static Il2CppReferenceArray<GameObject> Points(Il2CppReferenceArray<GameObject> points, List<NetworkObject> spares, int[] templates, int add)
        {
            if (points == null) return points;
            for (int k = 0; k < add; k++)
                if (templates[k] >= points.Length || points[templates[k]] == null) return points;
            var grown = new Il2CppReferenceArray<GameObject>(points.Length + add);
            for (int i = 0; i < points.Length; i++) grown[i] = points[i];
            for (int k = 0; k < add; k++)
            {
                var from = points[templates[k]];
                var copy = new GameObject(from.name);
                copy.transform.SetParent(spares[k].transform.parent, false);
                copy.transform.localPosition = from.transform.localPosition;
                copy.transform.localRotation = from.transform.localRotation;
                grown[points.Length + k] = copy;
            }
            return grown;
        }

        // SpawnShields (6CAAB0) stops at the number of spots; three shields are wanted at five and six.
        static void AddShieldSpot(GameLevelLobbyExtras extras)
        {
            var spots = extras.shieldSpawnPositions;
            int want = Cap / 2;
            if (spots == null || spots.Length == 0 || spots.Length >= want || spots[0] == null) return;
            var grown = new Il2CppReferenceArray<Transform>(want);
            for (int i = 0; i < spots.Length; i++) grown[i] = spots[i];
            for (int i = spots.Length; i < want; i++)
            {
                var from = spots[(i - spots.Length) % spots.Length];
                var copy = Object.Instantiate(from.gameObject, from.parent).transform;
                copy.name = from.name + " (slot " + (i + 1) + ")";
                var p = from.localPosition;
                p.x += p.x < 0f ? -ShieldStep : ShieldStep;
                copy.localPosition = p;
                copy.localRotation = from.localRotation;
                grown[i] = copy;
            }
            extras.shieldSpawnPositions = grown;
        }

        // GenerateOptionsForTrainingRoom (7F5AA0) fills four rack types and sets the count to max(2, players).
        internal static void Fill(RunDataManager run)
        {
            var types = run.weaponSpawnTypes;
            if (types == null) return;
            int stock = types.Length < Cap ? types.Length : 4;
            if (types.Length < Cap)
            {
                var grown = new Il2CppStructArray<PickupType>(Cap);
                for (int i = 0; i < Cap; i++) grown[i] = i < types.Length ? types[i] : (PickupType)(-1);
                run.weaponSpawnTypes = types = grown;
            }
            int players = run.playerDatas == null ? 0 : run.playerDatas.Count;
            int want = System.Math.Min(System.Math.Max(2, players), Cap);
            if (want > stock)
            {
                var pool = Choices(run);
                var left = new List<PickupType>(pool);
                for (int i = 0; i < stock; i++) left.Remove(types[i]);
                var random = new System.Random(unchecked(run.runSeed * 31 + run.completedLevels));
                for (int i = stock; i < Cap; i++)
                {
                    if (i >= want || pool.Count == 0) { types[i] = (PickupType)(-1); continue; }
                    if (left.Count == 0) left.AddRange(pool);
                    int pick = random.Next(left.Count);
                    types[i] = left[pick];
                    left.RemoveAt(pick);
                }
            }
            else
                for (int i = stock; i < Cap; i++) types[i] = (PickupType)(-1);
            run.weaponSpawnCount = System.Math.Min(want, RackCount());
        }

        static List<PickupType> Choices(RunDataManager run)
        {
            var result = new List<PickupType>();
            var choices = run.GenerateWeaponPickupChoices();
            for (int i = 0; choices != null && i < choices.Count; i++) result.Add(choices[i]);
            return result;
        }

        // The racks of the hub in the scene; the count must not pass them (SpawnWeaponRacks 6CADF0, PickupDistanceToRack 6D3C30).
        static int RackCount()
        {
            var racks = CurrentRacks();
            return racks == null ? Cap : racks.Length;
        }

        static Il2CppReferenceArray<NetworkObject> CurrentRacks()
        {
            try
            {
                var lobby = Object.FindObjectOfType<GameLobby>();
                var extras = lobby == null ? null : lobby.currentLobbyExtras;
                return extras == null ? null : extras.weaponRackNetworkObjects;
            }
            catch (System.Exception) { return null; }
        }

        internal static void Fit()
        {
            var lobby = Object.FindObjectOfType<GameLobby>();
            var extras = lobby == null ? null : lobby.currentLobbyExtras;
            var run = extras == null ? null : extras.RunDataManager;
            var racks = extras == null ? null : extras.weaponRackNetworkObjects;
            if (run != null && racks != null && run.weaponSpawnCount > racks.Length) run.weaponSpawnCount = racks.Length;
        }

        // A hub without spare racks: the host lays the remaining weapons in front of its racks.
        internal static void Loose(GameLevelLobbyExtras extras)
        {
            var run = extras.RunDataManager;
            var racks = extras.weaponRackNetworkObjects;
            var types = run == null ? null : run.weaponSpawnTypes;
            var pickups = PickupManager.Instance;
            var library = GameLibrary.Instance;
            if (types == null || racks == null || racks.Length == 0 || pickups == null || library == null || run.playerDatas == null) return;
            int want = System.Math.Min(System.Math.Max(2, run.playerDatas.Count), types.Length);
            for (int i = racks.Length; i < want; i++)
            {
                if ((int)types[i] < 0 || !library.PickupDict.ContainsKey(types[i])) continue;
                var def = library.PickupDict[types[i]];
                var rack = racks[(i - racks.Length) % racks.Length];
                if (def == null || rack == null) continue;
                var at = rack.transform.position;
                bool left = at.x < 0f;
                at += new Vector3(left ? 1f : -1f, 0.35f, 0f);
                pickups.CreatePickupRpc(at, Quaternion.Euler(0f, left ? 90f : 270f, 90f), types[i], def.startingDurability,
                    def.startingSpecialDurability, (EnemyType)0, 0, Vector3.zero, Vector3.zero, 0UL, -1, false);
            }
        }

        // PickupTooltip (949830) and SetupPickupTooltips (949E00) index pickupTooltips by rack.
        internal static void GrowTooltips(UIGameLevelLobby ui)
        {
            var tips = ui.pickupTooltips;
            if (tips == null || tips.Length < 2 || tips.Length >= Cap) return;
            for (int i = 0; i < tips.Length; i++) if (tips[i] == null) return;
            var grown = new Il2CppReferenceArray<UIGameLevelLobbyWeaponTooltip>(Cap);
            for (int i = 0; i < tips.Length; i++) grown[i] = tips[i];
            for (int i = tips.Length; i < Cap; i++)
            {
                var from = grown[i - 2];
                var copy = Object.Instantiate(from.gameObject, from.transform.parent);
                copy.name = from.gameObject.name + " (rack " + (i + 1) + ")";
                grown[i] = copy.GetComponent<UIGameLevelLobbyWeaponTooltip>();
            }
            ui.pickupTooltips = grown;
        }
    }
}
