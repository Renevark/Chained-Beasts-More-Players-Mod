using System.Globalization;
using System.Text;
using UnityEngine;

namespace MorePlayers
{
    // Test aid for the pre-game lobby: "call MorePlayers.LobbyAid.Ui off|on", "Bounds <name part>",
    // "Move <slot> <dx,dy,dz> [yaw]", "Where x", "Show <name part> on|off", "Clone ...".
    internal static class LobbyAid
    {
        internal static string Ui(string arg)
        {
            var ui = Object.FindObjectOfType<UIGameServerLobby>();
            if (ui == null) return "no lobby ui";
            var group = ui.GetComponent<CanvasGroup>();
            if (group == null) group = ui.gameObject.AddComponent<CanvasGroup>();
            group.alpha = arg.Trim() == "off" ? 0f : 1f;
            return "ui alpha " + group.alpha;
        }

        internal static string Bounds(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            var sb = new StringBuilder();
            foreach (var r in lobby.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.name.Contains(arg.Trim()) && !(r.transform.parent != null && r.transform.parent.name.Contains(arg.Trim()))) continue;
                var b = r.bounds;
                sb.Append($"{r.transform.parent?.name}/{r.name} {(r.enabled && r.gameObject.activeInHierarchy ? "on" : "off")} x {b.min.x:0.0}..{b.max.x:0.0} y {b.min.y:0.0}..{b.max.y:0.0} z {b.min.z:0.0}..{b.max.z:0.0}\n");
            }
            return sb.Length == 0 ? "none" : sb.ToString();
        }

        internal static string Where(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            var sb = new StringBuilder();
            var spawns = lobby.characterSpawnPoints;
            var cam = Camera.main;
            for (int i = 0; i < spawns.Length; i++)
            {
                var p = spawns[i].position;
                var s = cam.WorldToScreenPoint(p);
                var h = cam.WorldToScreenPoint(p + Vector3.up * 3f);
                sb.Append($"P{i + 1} ({p.x:0.00},{p.y:0.00},{p.z:0.00}) yaw {spawns[i].eulerAngles.y:0} screen x {s.x / Screen.width:0.000} feet y {s.y / Screen.height:0.000} 3m y {h.y / Screen.height:0.000}\n");
            }
            sb.Append($"camera ({cam.transform.position.x:0.00},{cam.transform.position.y:0.00},{cam.transform.position.z:0.00}) fov {cam.fieldOfView:0.0} aspect {cam.aspect:0.00}");
            return sb.ToString();
        }

        internal static string Move(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            string[] p = arg.Trim().Split(' ');
            if (p.Length < 2 || !int.TryParse(p[0], out int slot)) return "Move <slot> <dx,dy,dz> [yaw]";
            string[] v = p[1].Split(',');
            var by = new Vector3(F(v[0]), F(v[1]), F(v[2]));
            float yaw = p.Length > 2 ? F(p[2]) : 0f;
            var spawn = lobby.characterSpawnPoints[slot];
            Vector3 pivot = spawn.position;
            void Shift(Transform t)
            {
                if (t == null) return;
                t.RotateAround(pivot, Vector3.up, yaw);
                t.position += by;
            }
            Shift(spawn.parent);
            Shift(lobby.characterReadyLights[slot]?.transform);
            Shift(lobby.cellDoors[slot]?.transform);
            Shift(lobby.cursedFire1PFX[slot]?.transform);
            Shift(lobby.cursedFire2PFX[slot]?.transform);
            Shift(lobby.cursedFire3PFX[slot]?.transform);
            var slots = lobby.playerSlots;
            var model = slots != null && slot < slots.Length && slots[slot] != null ? slots[slot].characterModel : null;
            if (model != null && !model.transform.IsChildOf(spawn.parent)) Shift(model.transform);
            var pages = lobby.ui?.pages;
            if (pages != null) foreach (var page in pages) if (page != null) page.positionDamper = 1f;
            var q = spawn.position;
            return $"P{slot + 1} at ({q.x:0.00},{q.y:0.00},{q.z:0.00}) yaw {spawn.eulerAngles.y:0}";
        }

        // "Show <name part> on|off": renderers of every object under the lobby root whose name contains the part.
        internal static string Show(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            string[] p = arg.Trim().Split(' ');
            bool on = p.Length > 1 && p[1] == "on";
            int n = 0;
            foreach (var r in lobby.GetComponentsInChildren<Renderer>(true))
                if (r.name.Contains(p[0])) { r.enabled = on; n++; }
            return $"{n} renderers {(on ? "on" : "off")}";
        }

        // "Clone <name> <new name> <degrees about cx,cz> <cx,cz> <dx,dy,dz>": copy of the first object with that exact name.
        internal static string Clone(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            string[] p = arg.Trim().Split(' ');
            if (p.Length < 5) return "Clone <name> <new name> <degrees> <cx,cz> <dx,dy,dz>";
            Transform found = null;
            foreach (var t in lobby.GetComponentsInChildren<Transform>(true))
                if (t.name == p[0]) { found = t; break; }
            if (found == null) return "not found";
            foreach (var t in lobby.GetComponentsInChildren<Transform>(true))
                if (t.name == p[1]) Object.Destroy(t.gameObject);
            string[] c = p[3].Split(','), d = p[4].Split(',');
            var copy = Object.Instantiate(found.gameObject, found.parent);
            copy.name = p[1];
            copy.transform.RotateAround(new Vector3(F(c[0]), 0f, F(c[1])), Vector3.up, F(p[2]));
            copy.transform.position += new Vector3(F(d[0]), F(d[1]), F(d[2]));
            return $"{p[1]} at {copy.transform.position}";
        }

        // "Mesh <name>": readability and, when readable, triangle counts per 5 degrees of bearing about the cell arc.
        internal static string Mesh(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            var sb = new StringBuilder();
            foreach (var f in lobby.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.name != arg.Trim()) continue;
                var m = f.sharedMesh;
                if (m == null) { sb.Append("no mesh\n"); continue; }
                sb.Append($"{f.transform.parent?.name}/{f.name} mesh {m.name} readable {m.isReadable} vertices {m.vertexCount} submeshes {m.subMeshCount} bounds {m.bounds.size}\n");
                if (!m.isReadable) continue;
                var spawns = lobby.characterSpawnPoints;
                Vector3 centre = Lobby.Centre(spawns[0].position, spawns[1].position, spawns[3].position);
                for (int i = 0; i < 4; i++) sb.Append($"spawn {i} bearing {Lobby.Bearing(centre, spawns[i].position):0.0}\n");
                var v = m.vertices;
                var t = m.triangles;
                var bins = new int[72];
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 c = f.transform.TransformPoint((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f);
                    int bin = Mathf.Clamp(Mathf.FloorToInt((Lobby.Bearing(centre, c) + 180f) / 5f), 0, 71);
                    bins[bin]++;
                }
                for (int i = 0; i < 72; i++) if (bins[i] > 0) sb.Append($"{i * 5 - 180}:{bins[i]} ");
                sb.Append('\n');
            }
            return sb.Length == 0 ? "not found" : sb.ToString();
        }

        // "Scale <name> <x,y,z>": local scale of every object with that exact name.
        internal static string Scale(string arg)
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            string[] p = arg.Trim().Split(' ');
            string[] v = p[1].Split(',');
            int n = 0;
            foreach (var t in lobby.GetComponentsInChildren<Transform>(true))
                if (t.name == p[0]) { t.localScale = new Vector3(F(v[0]), F(v[1]), F(v[2])); n++; }
            return n + " scaled";
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    }
}
