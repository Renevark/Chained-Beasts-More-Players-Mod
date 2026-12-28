using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace MorePlayers
{
    // The pre-game lobby: one cell, one page and one cursor per player slot.
    internal static class Lobby
    {
        const int Cap = Plugin.Capacity;

        // The stock method stops at four colours and throws when they are all taken.
        internal static bool AssignColour(GameServerLobby lobby, int playerIndex, int preference)
        {
            var ui = lobby.uiState;
            if (ui == null) return false;
            var connected = ui.connected;
            var colour = ui.colorIndex;
            var nav = ui.navColorIndex;
            if (connected == null || colour == null || nav == null || playerIndex < 0 || playerIndex >= colour.Length) return false;

            var lib = Singleton<GameLibrary>.Instance;
            int count = lib != null && lib.playerColors != null ? lib.playerColors.Length : 4;
            var used = new HashSet<int>();
            for (int i = 0; i < connected.Length; i++)
                if (i != playerIndex && connected[i]) used.Add(colour[i]);

            int pick = preference;
            if (pick < 0 || pick >= count || used.Contains(pick))
            {
                pick = -1;
                for (int i = 0; i < count && pick < 0; i++)
                    if (!used.Contains(i)) pick = i;
            }
            if (pick < 0)
            {
                pick = playerIndex % count;
                Plugin.L.LogWarning($"No free colour for player {playerIndex + 1}; sharing colour {pick}.");
            }
            colour[playerIndex] = pick;
            nav[playerIndex] = pick;
            return true;
        }

        const float Forward = 3f, Step = 0.92f;
        static Vector3 _push;

        // The four cells stand on an arc behind a wall with four openings. Slots 5 and 6 continue the arc by one step
        // on each side and stand in front of the wall, where there is no opening.
        internal static void ExtendScene(GameServerLobby lobby)
        {
            var spawns = lobby.characterSpawnPoints;
            if (spawns == null || spawns.Length != 4 || Cap != 6) return;
            Vector3 centre = Centre(spawns[0].position, spawns[1].position, spawns[3].position);
            float step = Mathf.DeltaAngle(Bearing(centre, spawns[0].position), Bearing(centre, spawns[3].position)) / 3f;
            int[] source = { 0, 3 };
            float[] turn = { -step * Step, step * Step };
            var follow = lobby.cameraFollow;
            var look = lobby.cameraLookAt;
            Vector3 back = follow != null && look != null ? follow.transform.position - look.position : Vector3.back;
            back.y = 0f;
            _push = back.normalized * Forward;

            var lights = lobby.characterLights;
            var newSpawns = Grown(spawns);
            var newLights = Grown(lights);
            for (int n = 0; n < source.Length; n++)
            {
                // Spawn and Lights share a cell parent, so the whole cell is cloned.
                Transform cell = spawns[source[n]].parent;
                var copy = Turned(cell.gameObject, centre, turn[n], source[n], 4 + n).transform;
                newSpawns[4 + n] = copy.GetChild(spawns[source[n]].GetSiblingIndex());
                newLights[4 + n] = copy.GetChild(lights[source[n]].transform.GetSiblingIndex()).gameObject;
            }
            lobby.characterSpawnPoints = newSpawns;
            lobby.characterLights = newLights;
            lobby.characterReadyLights = Objects(lobby.characterReadyLights, centre, source, turn);
            lobby.cursedFire1PFX = Objects(lobby.cursedFire1PFX, centre, source, turn);
            lobby.cursedFire2PFX = Objects(lobby.cursedFire2PFX, centre, source, turn);
            lobby.cursedFire3PFX = Objects(lobby.cursedFire3PFX, centre, source, turn);

            var doors = lobby.cellDoors;
            var newDoors = Grown(doors);
            for (int n = 0; n < source.Length; n++)
            {
                var door = Turned(doors[source[n]].gameObject, centre, turn[n], source[n], 4 + n);
                // No opening to close out here: the door keeps working but is not drawn.
                foreach (var r in door.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                newDoors[4 + n] = door.GetComponent<CellDoor>();
            }
            lobby.cellDoors = newDoors;

            Plugin.L.LogInfo($"Lobby scene extended to {Cap} cells (arc centre {centre}, step {step:0.0} degrees).");
        }

        // The patched slot loops read index 4 and 5 of these arrays whatever happened above, so none may stay short.
        internal static void PadScene(GameServerLobby lobby)
        {
            lobby.characterSpawnPoints = Padded(lobby.characterSpawnPoints);
            lobby.characterLights = Padded(lobby.characterLights);
            lobby.characterReadyLights = Padded(lobby.characterReadyLights);
            lobby.cellDoors = Padded(lobby.cellDoors);
            var lib = Singleton<GameLibrary>.Instance;
            if (!_warned && lib != null && lib.playerColors != null && lib.playerColors.Length < Cap)
            {
                _warned = true;
                Plugin.L.LogWarning($"Only {lib.playerColors.Length} colours for {Cap} players: add colours in the More Colors config.");
            }
        }

        internal static void PadUi(UIGameServerLobby ui)
        {
            ui.pages = Padded(ui.pages);
            ui.playerCursors = Padded(ui.playerCursors);
            var pages = ui.pages;
            if (pages == null) return;
            for (int i = 0; i < pages.Length; i++)
                if (pages[i] != null) pages[i].restoreCursorTargets = Padded(pages[i].restoreCursorTargets);
        }

        static bool _warned;

        static Il2CppReferenceArray<T> Padded<T>(Il2CppReferenceArray<T> a) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
        {
            if (a == null || a.Length == 0 || a.Length >= Cap) return a;
            var r = new Il2CppReferenceArray<T>(Cap);
            for (int i = 0; i < Cap; i++) r[i] = a[i < a.Length ? i : a.Length - 1];
            Plugin.L.LogWarning($"A lobby array of {a.Length} was padded to {Cap}; slots past {a.Length} share its last entry.");
            return r;
        }

        static Il2CppReferenceArray<T> Grown<T>(Il2CppReferenceArray<T> a) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
        {
            var r = new Il2CppReferenceArray<T>(Cap);
            for (int i = 0; i < a.Length && i < Cap; i++) r[i] = a[i];
            return r;
        }

        static Il2CppReferenceArray<GameObject> Objects(Il2CppReferenceArray<GameObject> a, Vector3 centre, int[] source, float[] turn)
        {
            if (a == null || a.Length != 4) return a;
            var r = Grown(a);
            for (int n = 0; n < source.Length; n++) r[4 + n] = Turned(a[source[n]], centre, turn[n], source[n], 4 + n);
            return r;
        }

        static GameObject Turned(GameObject original, Vector3 centre, float degrees, int from, int slot)
        {
            var copy = Object.Instantiate(original, original.transform.parent);
            copy.name = original.name.Replace("P" + (from + 1), "P" + (slot + 1));
            copy.transform.RotateAround(centre, Vector3.up, degrees);
            copy.transform.position += _push;
            return copy;
        }

        static float Bearing(Vector3 centre, Vector3 p) => Mathf.Atan2(p.x - centre.x, p.z - centre.z) * Mathf.Rad2Deg;

        // Centre of the circle through three points, on the ground plane.
        static Vector3 Centre(Vector3 a, Vector3 b, Vector3 c)
        {
            float d = 2f * (a.x * (b.z - c.z) + b.x * (c.z - a.z) + c.x * (a.z - b.z));
            if (Mathf.Abs(d) < 1e-4f) return (a + b + c) / 3f;
            float a2 = a.x * a.x + a.z * a.z, b2 = b.x * b.x + b.z * b.z, c2 = c.x * c.x + c.z * c.z;
            float x = (a2 * (b.z - c.z) + b2 * (c.z - a.z) + c2 * (a.z - b.z)) / d;
            float z = (a2 * (c.x - b.x) + b2 * (a.x - c.x) + c2 * (b.x - a.x)) / d;
            return new Vector3(x, 0f, z);
        }

        const float WideFov = 27f;
        static System.IntPtr _lobby;
        static AdjustCameraFOVDueToAspectRatio _fov;
        static float _stockFov;
        static Vector3 _stockScale = Vector3.one;

        // Four cells fill the stock view. The camera widens while slot 5 or 6 is in use, and the pages shrink with it.
        internal static void Tick(GameServerLobby lobby)
        {
            var ui = lobby.uiState;
            var view = lobby.ui;
            if (ui == null || view == null || ui.connected == null) return;
            if (lobby.Pointer != _lobby || _fov == null)
            {
                _lobby = lobby.Pointer;
                var cam = lobby.cinemachineCamera;
                _fov = cam == null ? null : cam.GetComponent<AdjustCameraFOVDueToAspectRatio>();
                _stockFov = _fov == null ? 0f : _fov.widthFOV;
                var first = view.pages != null && view.pages.Length > 0 ? view.pages[0] : null;
                _stockScale = first == null ? Vector3.one : first.transform.localScale;
            }
            if (_fov == null || _stockFov <= 0f) return;
            var connected = ui.connected;
            bool wide = false;
            for (int i = 4; i < connected.Length; i++) wide |= connected[i];
            float target = wide ? WideFov : _stockFov;
            if (Mathf.Abs(_fov.widthFOV - target) < 0.01f) return;

            float now = Mathf.MoveTowards(_fov.widthFOV, target, Time.unscaledDeltaTime * 18f);
            _fov.widthFOV = now;
            float k = Mathf.Tan(_stockFov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(now * 0.5f * Mathf.Deg2Rad);
            var pages = view.pages;
            if (pages == null) return;
            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                if (page == null) continue;
                page.positionDamper = 1f;
                page.transform.localScale = new Vector3(_stockScale.x * k, _stockScale.y * k, _stockScale.z);
            }
        }

        internal static void ExtendUi(UIGameServerLobby ui)
        {
            var pages = ui.pages;
            if (pages != null && pages.Length > 0 && pages.Length < Cap)
            {
                var r = new Il2CppReferenceArray<UIGameServerLobbyPage>(Cap);
                for (int i = 0; i < pages.Length; i++) r[i] = pages[i];
                var last = pages[pages.Length - 1];
                for (int i = pages.Length; i < Cap; i++)
                {
                    var copy = Object.Instantiate(last.gameObject, last.transform.parent);
                    copy.name = last.gameObject.name + "_" + (i + 1);
                    r[i] = copy.GetComponent<UIGameServerLobbyPage>();
                }
                ui.pages = r;
                pages = r;
            }
            if (pages != null)
                for (int i = 0; i < pages.Length; i++) ExtendPage(pages[i]);

            var cursors = ui.playerCursors;
            if (cursors != null && cursors.Length > 0 && cursors.Length < Cap)
            {
                var r = new Il2CppReferenceArray<UIPlayerCursor>(Cap);
                for (int i = 0; i < cursors.Length; i++) r[i] = cursors[i];
                var last = cursors[cursors.Length - 1];
                for (int i = cursors.Length; i < Cap; i++)
                {
                    var copy = Object.Instantiate(last.gameObject, last.transform.parent);
                    copy.name = "P" + (i + 1);
                    r[i] = copy.GetComponent<UIPlayerCursor>();
                }
                ui.playerCursors = r;
            }
        }

        static void ExtendPage(UIGameServerLobbyPage page)
        {
            var targets = page.restoreCursorTargets;
            if (targets == null || targets.Length == 0 || targets.Length >= Cap) return;
            var r = new Il2CppReferenceArray<RectTransform>(Cap);
            for (int i = 0; i < targets.Length; i++) r[i] = targets[i];
            var last = targets[targets.Length - 1];
            for (int i = targets.Length; i < Cap; i++)
            {
                var copy = Object.Instantiate(last.gameObject, last.parent);
                copy.name = "P" + (i + 1);
                r[i] = copy.GetComponent<RectTransform>();
            }
            page.restoreCursorTargets = r;
        }
    }
}
