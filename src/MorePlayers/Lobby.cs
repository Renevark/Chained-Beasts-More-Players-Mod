using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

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
        // Height of the name tag line above the floor in the stock view.
        const float HeadLine = 3.4f;
        static Vector3 _push;
        static readonly float[] _shrink = { 1f, 1f };
        static readonly List<Renderer> _blockers = new();
        static readonly List<Renderer> _arches = new();
        static readonly List<Mesh> _cut = new();
        static readonly List<Renderer>[] _doors = { new(), new() };
        static readonly bool[] _doorShown = new bool[2];
        static bool _scaled, _hidden;

        // The four cells stand on an arc behind a wall with four openings. Slots 5 and 6 continue the arc by one step
        // on each side and stand in front of the wall, each in a copy of an end doorway.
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
            // The ready beam runs along its local x; out here no wall hides the part above the doorway.
            for (int n = 0; n < source.Length && lobby.characterReadyLights.Length == Cap; n++)
            {
                var beam = lobby.characterReadyLights[4 + n].transform;
                beam.localScale = Vector3.Scale(beam.localScale, new Vector3(0.3f, 1f, 1f));
            }
            lobby.cursedFire1PFX = Objects(lobby.cursedFire1PFX, centre, source, turn);
            lobby.cursedFire2PFX = Objects(lobby.cursedFire2PFX, centre, source, turn);
            lobby.cursedFire3PFX = Objects(lobby.cursedFire3PFX, centre, source, turn);

            var doors = lobby.cellDoors;
            var newDoors = Grown(doors);
            for (int n = 0; n < source.Length; n++)
            {
                var door = Turned(doors[source[n]].gameObject, centre, turn[n], source[n], 4 + n);
                // A lifted door has no wall to hide behind out here: it is drawn only while it is down.
                _doors[n].Clear();
                _doorShown[n] = false;
                foreach (var r in door.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; _doors[n].Add(r); }
                newDoors[4 + n] = door.GetComponent<CellDoor>();
            }
            lobby.cellDoors = newDoors;

            _blockers.Clear();
            _scaled = _hidden = false;
            Vector3 eye = follow != null ? follow.transform.position : spawns[0].position + back.normalized * 45f;
            Vector3 ahead = -back.normalized;
            float near = Vector3.Dot(spawns[0].position - eye, ahead);
            for (int n = 0; n < source.Length; n++)
            {
                Vector3 at = newSpawns[4 + n].position;
                // A closer beast is drawn larger; this keeps its head on the same screen line as the others.
                float rise = HeadLine + spawns[0].position.y - eye.y;
                _shrink[n] = near > 1f ? Mathf.Clamp((rise * Vector3.Dot(at - eye, ahead) / near + eye.y - at.y) / HeadLine, 0.7f, 1f) : 1f;
                FindBlockers(lobby, eye, at, newSpawns[4 + n].parent);
            }
            _arches.Clear();
            foreach (var old in _cut) if (old != null) Object.Destroy(old);
            _cut.Clear();
            try { AddArches(lobby, centre, step, source, turn, spawns); }
            catch (System.Exception e) { Plugin.L.LogWarning($"No doorways for the new cells: {e.Message}"); }

            Plugin.L.LogInfo($"Lobby scene extended to {Cap} cells (arc centre {centre}, step {step:0.0} degrees).");
        }

        // Small props between the camera and a new cell; they are hidden while slot 5 or 6 is in use.
        static void FindBlockers(GameServerLobby lobby, Vector3 eye, Vector3 at, Transform cell)
        {
            Vector3 side = Vector3.Cross(Vector3.up, at - eye).normalized;
            foreach (var r in lobby.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled || r.TryCast<MeshRenderer>() == null || r.transform.IsChildOf(cell) || _blockers.Contains(r)) continue;
                var b = r.bounds;
                if (Mathf.Max(b.size.x, b.size.z) > 6f) continue;
                bool hit = false;
                for (int h = 0; h < 3 && !hit; h++)
                    for (int w = -1; w <= 1 && !hit; w++)
                    {
                        Vector3 to = at + Vector3.up * (0.4f + h) + side * (0.7f * w) - eye;
                        hit = b.IntersectRay(new Ray(eye, to.normalized), out float d) && d < to.magnitude - 1f;
                    }
                if (!hit) continue;
                _blockers.Add(r);
                Plugin.L.LogInfo($"Lobby prop in front of a new cell: {r.name}.");
            }
        }

        const string ArchWall = "Dungeon_Foreground_Arches";
        const float ArchInner = 0.5f;

        // The four doorways are one unreadable mesh: its buffers are read back and the end doorways' stones are kept.
        static void AddArches(GameServerLobby lobby, Vector3 centre, float step, int[] source, float[] turn, Il2CppReferenceArray<Transform> spawns)
        {
            MeshFilter wall = null;
            foreach (var f in lobby.GetComponentsInChildren<MeshFilter>(false))
                if (f.name == ArchWall) { wall = f; break; }
            var mesh = wall == null ? null : wall.sharedMesh;
            if (mesh == null || mesh.subMeshCount != 1 || mesh.GetTopology(0) != MeshTopology.Triangles
                || mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32
                || mesh.GetVertexAttributeStream(VertexAttribute.Position) != 0)
            {
                Plugin.L.LogWarning($"No doorways for the new cells: {ArchWall} is missing or has another layout.");
                return;
            }

            int streams = mesh.vertexBufferCount;
            var raw = new Il2CppStructArray<byte>[streams];
            for (int i = 0; i < streams; i++) raw[i] = Read(mesh.GetVertexBuffer(i));
            byte[] points = raw[0];
            byte[] index = Read(mesh.GetIndexBuffer());
            int stride = mesh.GetVertexBufferStride(0), at = mesh.GetVertexAttributeOffset(VertexAttribute.Position);
            int wide = mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4;
            int first = (int)mesh.GetIndexStart(0), total = (int)mesh.GetIndexCount(0), basis = (int)mesh.GetBaseVertex(0);
            int count = points.Length / stride;

            // Stones are separate pieces; vertices at the same place are joined so a stone is one group.
            var group = new int[count];
            var local = new Vector3[count];
            var seen = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < count; i++)
            {
                int o = i * stride + at;
                float x = System.BitConverter.ToSingle(points, o), y = System.BitConverter.ToSingle(points, o + 4), z = System.BitConverter.ToSingle(points, o + 8);
                local[i] = new Vector3(x, y, z);
                var key = ((int)System.Math.Round(x * 1000f), (int)System.Math.Round(y * 1000f), (int)System.Math.Round(z * 1000f));
                if (seen.TryGetValue(key, out int same)) group[i] = same;
                else { seen[key] = i; group[i] = i; }
            }
            int Root(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
            var tri = new int[total];
            for (int i = 0; i < total; i++)
            {
                int o = (first + i) * wide;
                tri[i] = (wide == 2 ? System.BitConverter.ToUInt16(index, o) : System.BitConverter.ToInt32(index, o)) + basis;
            }
            for (int i = 0; i + 2 < total; i += 3)
            {
                int a = Root(tri[i]), b = Root(tri[i + 1]), c = Root(tri[i + 2]);
                group[b] = a;
                group[Root(c)] = a;
            }
            var sum = new float[count * 3];
            var size = new int[count];
            for (int i = 0; i < count; i++)
            {
                int r = Root(i);
                sum[r * 3] += local[i].x; sum[r * 3 + 1] += local[i].y; sum[r * 3 + 2] += local[i].z;
                size[r]++;
            }
            var bearing = new float[count];
            for (int i = 0; i < count; i++)
                if (size[i] > 0) bearing[i] = Bearing(centre, wall.transform.TransformPoint(new Vector3(sum[i * 3], sum[i * 3 + 1], sum[i * 3 + 2]) / size[i]));

            for (int n = 0; n < source.Length; n++)
            {
                float mine = Bearing(centre, spawns[source[n]].position);
                float sign = source[n] == 0 ? 1f : -1f;
                var keep = new List<int>();
                for (int i = 0; i + 2 < total; i += 3)
                {
                    int r = Root(tri[i]);
                    // Everything on the outer side of the doorway, and inward as far as the pillar it shares.
                    if (Mathf.DeltaAngle(mine, bearing[r]) * sign * Mathf.Sign(step) > Mathf.Abs(step) * ArchInner) continue;
                    keep.Add(tri[i] - basis); keep.Add(tri[i + 1] - basis); keep.Add(tri[i + 2] - basis);
                }
                if (keep.Count == 0) continue;

                var cut = new Mesh { name = "Arch_P" + (5 + n), indexFormat = mesh.indexFormat };
                _cut.Add(cut);
                cut.SetVertexBufferParams(mesh.vertexCount, mesh.GetVertexAttributes());
                for (int i = 0; i < streams; i++)
                    cut.InternalSetVertexBufferDataFromArray(i, raw[i].Cast<Il2CppSystem.Array>(), 0, 0, raw[i].Length, 1, MeshUpdateFlags.Default);
                cut.SetIndexBufferParams(keep.Count, mesh.indexFormat);
                if (wide == 2)
                {
                    var data = new Il2CppStructArray<ushort>(keep.Count);
                    for (int i = 0; i < keep.Count; i++) data[i] = (ushort)keep[i];
                    cut.InternalSetIndexBufferDataFromArray(data.Cast<Il2CppSystem.Array>(), 0, 0, keep.Count, 2, MeshUpdateFlags.Default);
                }
                else
                {
                    var data = new Il2CppStructArray<int>(keep.Count);
                    for (int i = 0; i < keep.Count; i++) data[i] = keep[i];
                    cut.InternalSetIndexBufferDataFromArray(data.Cast<Il2CppSystem.Array>(), 0, 0, keep.Count, 4, MeshUpdateFlags.Default);
                }
                cut.subMeshCount = 1;
                cut.SetSubMesh(0, new SubMeshDescriptor(0, keep.Count, MeshTopology.Triangles) { baseVertex = basis }, MeshUpdateFlags.Default);
                cut.RecalculateBounds();

                var arch = Turned(wall.gameObject, centre, turn[n], source[n], 4 + n);
                arch.name = "P" + (5 + n) + "_Arch";
                arch.GetComponent<MeshFilter>().sharedMesh = cut;
                foreach (var r in arch.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; _arches.Add(r); }
            }
            Plugin.L.LogInfo($"Lobby doorways added for {_cut.Count} new cells.");
        }

        static Il2CppStructArray<byte> Read(GraphicsBuffer buffer)
        {
            try
            {
                var data = new Il2CppStructArray<byte>(buffer.count * buffer.stride);
                buffer.GetData(data.Cast<Il2CppSystem.Array>());
                return data;
            }
            finally { buffer.Dispose(); }
        }

        static bool ScaleModels(GameServerLobby lobby)
        {
            var slots = lobby.playerSlots;
            if (slots == null || slots.Length < Cap) return false;
            for (int n = 0; n < _shrink.Length; n++)
            {
                var model = slots[4 + n] == null ? null : slots[4 + n].characterModel;
                if (model == null) return false;
                model.transform.localScale = Vector3.one * (lobby.characterScale * _shrink[n]);
            }
            return true;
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

        internal static float Bearing(Vector3 centre, Vector3 p) => Mathf.Atan2(p.x - centre.x, p.z - centre.z) * Mathf.Rad2Deg;

        // Centre of the circle through three points, on the ground plane.
        internal static Vector3 Centre(Vector3 a, Vector3 b, Vector3 c)
        {
            float d = 2f * (a.x * (b.z - c.z) + b.x * (c.z - a.z) + c.x * (a.z - b.z));
            if (Mathf.Abs(d) < 1e-4f) return (a + b + c) / 3f;
            float a2 = a.x * a.x + a.z * a.z, b2 = b.x * b.x + b.z * b.z, c2 = c.x * c.x + c.z * c.z;
            float x = (a2 * (b.z - c.z) + b2 * (c.z - a.z) + c2 * (a.z - b.z)) / d;
            float z = (a2 * (c.x - b.x) + b2 * (a.x - c.x) + c2 * (b.x - a.x)) / d;
            return new Vector3(x, 0f, z);
        }

        const float WideFov = 27f, PageBoost = 1.16f;
        static System.IntPtr _lobby, _view;
        static AdjustCameraFOVDueToAspectRatio _fov;
        static float _stockFov, _tagLine, _laid;
        // AdjustCameraFOVDueToAspectRatio.Update (666B50): lens angle = widthFOV / min(aspect, 16:9).
        const float AspectCap = 16f / 9f;
        static Vector3 _stockScale = Vector3.one;
        static readonly float[] _stockY = new float[Cap];

        // The camera widens while slot 5 or 6 is in use; the pages shrink less and keep the name tag above the heads.
        internal static void Tick(GameServerLobby lobby)
        {
            var ui = lobby.uiState;
            var view = lobby.ui;
            if (ui == null || view == null || ui.connected == null) return;
            var pages = view.pages;
            if (lobby.Pointer != _lobby || _fov == null)
            {
                _lobby = lobby.Pointer;
                var cam = lobby.cinemachineCamera;
                _fov = cam == null ? null : cam.GetComponent<AdjustCameraFOVDueToAspectRatio>();
                _stockFov = _fov == null ? 0f : _fov.widthFOV;
                _laid = -1f;
            }
            if (view.Pointer != _view && pages != null && pages.Length > 0 && pages[0] != null)
            {
                _view = view.Pointer;
                var first = pages[0];
                _stockScale = first.transform.localScale;
                for (int i = 0; i < pages.Length && i < Cap; i++)
                    _stockY[i] = pages[i] == null ? first.transform.localPosition.y : pages[i].transform.localPosition.y;
                var nav = first.navDisplayName;
                var name = nav == null ? null : nav.transform.TryCast<RectTransform>();
                _tagLine = name == null ? 0f : first.transform.InverseTransformPoint(name.TransformPoint(new Vector3(0f, name.rect.yMin, 0f))).y;
            }
            if (!_scaled) _scaled = ScaleModels(lobby);
            if (_fov == null || _stockFov <= 0f) return;
            var connected = ui.connected;
            bool wide = false;
            for (int i = 4; i < connected.Length; i++) wide |= connected[i];
            if (wide != _hidden)
            {
                _hidden = wide;
                foreach (var r in _blockers) if (r != null) r.enabled = !wide;
                foreach (var r in _arches) if (r != null) r.enabled = wide;
            }
            for (int n = 0; n < _doors.Length && 4 + n < connected.Length; n++)
            {
                bool down = wide && !connected[4 + n];
                if (down == _doorShown[n]) continue;
                _doorShown[n] = down;
                foreach (var r in _doors[n]) if (r != null) r.enabled = down;
            }
            float target = wide ? WideFov : _stockFov;
            bool moving = Mathf.Abs(_fov.widthFOV - target) >= 0.01f;
            if (moving) _fov.widthFOV = Mathf.MoveTowards(_fov.widthFOV, target, Time.unscaledDeltaTime * 18f);
            float now = _fov.widthFOV;
            if (now == _laid || pages == null || pages.Length == 0 || pages[0] == null) return;
            _laid = now;

            float lens = 0.5f * Mathf.Deg2Rad / Mathf.Min(Mathf.Max((float)Screen.width / Mathf.Max(Screen.height, 1), 0.1f), AspectCap);
            float k = Mathf.Tan(_stockFov * lens) / Mathf.Tan(now * lens);
            float s = k * Mathf.Lerp(1f, PageBoost, Mathf.InverseLerp(_stockFov, WideFov, now));
            var row = pages[0].transform.parent.TryCast<RectTransform>();
            float mid = row == null ? 0f : row.rect.center.y;
            float tag = _tagLine * _stockScale.y;
            // Arming the damper fades the page in when it runs out, which must not happen once the game is starting.
            bool follow = moving && !lobby.IsGameLaunching;
            for (int i = 0; i < pages.Length && i < Cap; i++)
            {
                var page = pages[i];
                if (page == null) continue;
                if (follow) page.positionDamper = 1f;
                page.transform.localScale = new Vector3(_stockScale.x * s, _stockScale.y * s, _stockScale.z);
                // The view zooms about the screen centre; the tag line follows it and the page hangs below.
                var at = page.transform.localPosition;
                page.transform.localPosition = new Vector3(at.x, mid + k * (_stockY[i] + tag - mid) - tag * s, at.z);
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

        // OnNetworkSpawn (6F2D00) writes saved players 5 and up over the first of four name variables; a pair goes in one as "a\nb".
        internal static void PackRestoreNames(GameServerLobby lobby)
        {
            if (!lobby.IsServer) return;
            var checkpoint = lobby.activeCheckpoint;
            var run = checkpoint == null ? null : checkpoint.runData;
            var datas = run == null ? null : run.playerDatas;
            if (datas == null || run.playerCount <= 4) return;
            int n = System.Math.Min(run.playerCount, datas.Length);
            for (int i = 0; i + 4 < n && i < 4; i++)
            {
                var slot = RestoreNameVar(lobby, i);
                if (slot == null) continue;
                string first = SavedName(datas, i), second = SavedName(datas, i + 4);
                int a = Bytes(first), b = Bytes(second);
                if (a + b > PairBytes)
                {
                    int small = System.Math.Min(System.Math.Min(a, b), PairBytes / 2);
                    if (a > b) { first = Cut(first, PairBytes - small); second = Cut(second, small); }
                    else { second = Cut(second, PairBytes - small); first = Cut(first, small); }
                }
                slot.Value = new Unity.Collections.FixedString64Bytes(first + "\n" + second);
            }
        }

        // GetRestorePlayerName (6E3B80): slots 0-3 return their variable, the rest "P<n>".
        internal static void RestoreName(GameServerLobby lobby, int slot, ref string name)
        {
            if (slot < 0 || slot >= 8) return;
            var packed = RestoreNameVar(lobby, slot % 4);
            if (packed == null) return;
            string text = packed.Value.ToString();
            int cut = text == null ? -1 : text.IndexOf('\n');
            if (cut < 0) return;
            name = slot < 4 ? text.Substring(0, cut) : text.Substring(cut + 1);
        }

        static Unity.Netcode.NetworkVariable<Unity.Collections.FixedString64Bytes> RestoreNameVar(GameServerLobby lobby, int i) =>
            i == 0 ? lobby.restorePlayer0Name : i == 1 ? lobby.restorePlayer1Name : i == 2 ? lobby.restorePlayer2Name : lobby.restorePlayer3Name;

        // A FixedString64Bytes holds 61 bytes of UTF-8.
        const int PairBytes = 60;

        static string SavedName(Il2CppReferenceArray<PlayerData.Checkpoint> datas, int i)
        {
            string name = datas[i] == null ? null : datas[i].playerName;
            return string.IsNullOrEmpty(name) ? "P" + (i + 1) : name.Replace('\n', ' ');
        }

        static int Bytes(string text) => System.Text.Encoding.UTF8.GetByteCount(text);

        static string Cut(string name, int bytes)
        {
            while (name.Length > 0 && Bytes(name) > bytes)
                name = name.Substring(0, name.Length - (name.Length > 1 && char.IsLowSurrogate(name[name.Length - 1]) ? 2 : 1));
            return name;
        }
    }
}
