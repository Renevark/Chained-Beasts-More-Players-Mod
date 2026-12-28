using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace MoreColors
{
    // Host side: the lobby's colour handlers are hardcoded to four colours, so the extra range is handled here.
    // UI side: each lobby page gets one more colour button per extra colour.
    internal static unsafe class Lobby
    {
        const int Execute = 1, Send = 0;
        const int Up = 1, Down = 2, Left = 4, Right = 8;
        static int _stageOffset;

        const float GridHeight = 84f, StockWidth = 256f;
        internal static int Rows => Palette.Count <= Palette.Vanilla ? 1 : 2;
        internal static int Columns => (Palette.Count + Rows - 1) / Rows;

        static int* Stage(NetworkBehaviour nb)
        {
            if (_stageOffset == 0)
            {
                IntPtr f = IL2CPP.GetIl2CppField(Il2CppClassPointerStore<NetworkBehaviour>.NativeClassPtr, "__rpc_exec_stage");
                _stageOffset = f == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(f);
                if (_stageOffset <= 0) Plugin.L.LogError("NetworkBehaviour.__rpc_exec_stage not found; extra colours cannot be selected.");
            }
            return _stageOffset <= 0 ? null : (int*)(nb.Pointer + _stageOffset);
        }

        // HandleNavigationColourSelectedRpc rejects indices above 3; this runs its body for the extra range.
        internal static bool Selected(GameServerLobby lobby, ClientIdentifier clientID, int colourIndex)
        {
            if (!Palette.IsExtra(colourIndex) || clientID == null || !Lib.Ensure()) return true;
            int* stage = Stage(lobby);
            if (stage == null || *stage != Execute) return true;
            var ui = lobby.uiState;
            int p = (int)clientID.playerIndex;
            var nav = ui?.navColorIndex;
            if (nav == null || p < 0 || p >= nav.Length) return true;
            *stage = Send;
            try
            {
                ui.SetState(p, GameServerLobby.eState.COLOUR_SELECT);
                nav[p] = colourIndex;
                lobby.HandleSubmitRpc(clientID);
            }
            catch (Exception e) { Hooks.Fail(nameof(Selected), e); }
            return false;
        }

        static int Limit => Lib.Ensure() ? Palette.Count : Palette.Vanilla;

        // The stock handlers accept any index from a client; anything outside this host's table is refused.
        internal static bool Hover(GameServerLobby lobby, int colourIndex)
        {
            if (colourIndex >= 0 && colourIndex < Limit) return true;
            int* stage = Stage(lobby);
            if (stage == null || *stage != Execute) return true;
            *stage = Send;
            return false;
        }

        internal static int Preference(int colourIndex) => colourIndex >= 0 && colourIndex < Limit ? colourIndex : 0;

        // A remote client reports its colour preference as index % 4 (Hooks.ClientDataPre), so on the way back from a run
        // the host would hand out the stock stand-in. The host keeps the extra colour each client started the run with.
        static readonly Dictionary<(ulong, ulong), int> _played = new Dictionary<(ulong, ulong), int>();
        internal static ClientIdentifier Connecting;

        static (ulong, ulong) Key(ClientIdentifier c) => (c.networkID, c.localID);

        internal static string Played() => string.Join(", ", _played.Select(e => $"{e.Key.Item1}/{e.Key.Item2}={e.Value}"));

        // CommitClientPreferences (6E2E90) runs on every machine when the run starts.
        internal static void Remember(GameServerLobby lobby)
        {
            if (!lobby.IsServer) return;
            var ui = lobby.uiState;
            var all = ClientIdentifier.clients;
            if (ui == null || all == null) return;
            var connected = ui.connected;
            var colour = ui.colorIndex;
            if (connected == null || colour == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c.playerIndex >= (ulong)connected.Length || c.playerIndex >= (ulong)colour.Length) continue;
                int slot = (int)c.playerIndex;
                if (!connected[slot]) continue;
                if (Palette.IsExtra(colour[slot])) _played[Key(c)] = colour[slot]; else _played.Remove(Key(c));
            }
        }

        // A new connection may reuse a network id from an earlier session.
        internal static void Forget(ClientIdentifier client)
        {
            if (client != null) _played.Remove(Key(client));
        }

        // The preference for the client now connecting; an extra colour only while the colour table holds it.
        internal static int Connected(int preference)
        {
            var client = Connecting;
            Connecting = null;
            int was = Restore(client, preference);
            return Preference(was >= 0 && was < Limit ? was : preference);
        }

        // A reconnect during a run keeps its entry; any other new connection may reuse a network id.
        internal static bool InRun
        {
            get
            {
                var root = UnityEngine.Object.FindObjectOfType<NetworkSceneRoot>();
                return root != null && root.TryCast<GameServerLobby>() == null;
            }
        }

        internal static int Restore(ClientIdentifier client, int preference)
        {
            if (client == null || preference < 0 || preference >= Palette.Vanilla) return preference;
            return _played.TryGetValue(Key(client), out int was) && Palette.IsExtra(was) && was % Palette.Vanilla == preference
                ? was : preference;
        }

        // HandleNavigationRpc clamps the colour cursor to 0-3 on one row; this moves it over the whole grid.
        internal static bool Navigate(GameServerLobby lobby, ClientIdentifier clientID, int navigation)
        {
            if (clientID == null) return true;
            if (navigation != Up && navigation != Down && navigation != Left && navigation != Right) return true;
            int* stage = Stage(lobby);
            if (stage == null || *stage != Execute || !Lib.Ensure()) return true;
            var ui = lobby.uiState;
            if (ui == null || ui.gameStarting || ui.allReady) return true;
            int p = (int)clientID.playerIndex;
            var nav = ui.navColorIndex;
            if (nav == null || p < 0 || p >= nav.Length) return true;
            if (ui.GetState(p) != GameServerLobby.eState.COLOUR_SELECT) return true;

            *stage = Send;
            int cur = Mathf.Clamp(nav[p], 0, Palette.Count - 1), next = cur, cols = Columns;
            switch (navigation)
            {
                case Right: next = Math.Min(cur + 1, Palette.Count - 1); break;
                case Left: next = Math.Max(cur - 1, 0); break;
                case Up: if (cur - cols >= 0) next = cur - cols; break;
                case Down: next = Math.Min(cur + cols, Palette.Count - 1); if (next / cols == cur / cols) next = cur; break;
            }
            if (next == cur && (navigation == Up || navigation == Down)) return false;
            try
            {
                nav[p] = next;
                ui.SetState(p, GameServerLobby.eState.COLOUR_SELECT);
                lobby.BroadcastStateUpdateRpc(ui);
            }
            catch (Exception e) { Hooks.Fail(nameof(Navigate), e); }
            return false;
        }

        internal static void ExtendPage(UIGameServerLobbyPage page)
        {
            if (!Lib.Ensure()) return;
            var opts = page.colourOptions;
            if (opts == null || opts.Length != Palette.Vanilla || opts[0] == null) return;
            var first = opts[0];
            var parent = first.transform.parent;
            if (parent == null) return;
            var made = new List<GameObject>();
            try
            {
                var grown = new Il2CppReferenceArray<UIGameServerLobbyColour>(Palette.Count);
                for (int i = 0; i < Palette.Vanilla; i++) grown[i] = opts[i];
                for (int i = Palette.Vanilla; i < Palette.Count; i++)
                {
                    var go = UnityEngine.Object.Instantiate(first.gameObject, parent);
                    made.Add(go);
                    go.name = "Colour " + Palette.NameOf(i);
                    var button = go.GetComponent<UIGameServerLobbyColour>();
                    if (button == null) throw new InvalidOperationException("the colour button has no UIGameServerLobbyColour");
                    var image = button.colourImage;
                    if (image != null) image.sprite = Bank.Sprite(image.sprite, i, true);
                    grown[i] = button;
                }
                page.colourOptions = grown;
            }
            catch
            {
                foreach (var go in made) if (go != null) UnityEngine.Object.Destroy(go);
                throw;
            }
            Arrange(parent);
        }

        // The stock row holds four buttons; the buttons are scaled down into a grid of the same width.
        static void Arrange(Transform parent)
        {
            var rect = parent.TryCast<RectTransform>();
            var row = parent.GetComponent<HorizontalLayoutGroup>();
            if (rect == null || row == null) return;
            float spacing = row.spacing;
            var alignment = row.childAlignment;
            float width = rect.rect.width;
            if (width < 1f) width = rect.sizeDelta.x;
            if (width < 1f) width = StockWidth;
            float cellWas = (width - spacing * (Palette.Vanilla - 1)) / Palette.Vanilla;
            UnityEngine.Object.DestroyImmediate(row);

            int cols = Columns;
            float gap = Mathf.Min(spacing, 6f);
            float cell = Mathf.Min(cellWas, Mathf.Floor((width - gap * (cols - 1)) / cols));
            cell = Mathf.Max(8f, Mathf.Min(cell, Mathf.Floor((GridHeight - gap * (Rows - 1)) / Rows)));
            var grid = parent.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(cell, cell);
            grid.spacing = new Vector2(gap, gap);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = cols;
            grid.childAlignment = alignment;
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
        }
    }
}
