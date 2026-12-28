#if PROBE
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace MoreColors
{
    // Read-only dumps for the dev harness: cb.ps1 cmd "call MoreColors.Probe.<Method>"
    internal static class Probe
    {
        static string Library()
        {
            var lib = Singleton<GameLibrary>.Instance;
            var sb = new StringBuilder();
            if (lib == null) return "GameLibrary instance is null";
            Try(sb, () => sb.AppendLine("PlayerColourCount " + lib.PlayerColourCount));
            Try(sb, () => Colors(sb, "playerColors", lib.playerColors));
            Try(sb, () => Colors(sb, "playerColorsDark", lib.playerColorsDark));
            Try(sb, () => Colors(sb, "deadAgentColor", lib.deadAgentColor));
            Try(sb, () => Colors(sb, "fadedBloodColor", lib.fadedBloodColor));
            Try(sb, () => Mats(sb, "playerMaterials", lib.playerMaterials));
            Try(sb, () => Mats(sb, "playerMaterialsFemale", lib.playerMaterialsFemale));
            Try(sb, () => Mats(sb, "playerMaterialsTutorial", lib.playerMaterialsTutorial));
            Try(sb, () => Mats(sb, "playerMaterialsFemaleTutorial", lib.playerMaterialsFemaleTutorial));
            Try(sb, () => Mats(sb, "shieldMaterials", lib.shieldMaterials));
            Try(sb, () => { var av = lib.playerAvatars; sb.AppendLine("playerAvatars " + (av == null ? -1 : av.Length)); if (av != null) foreach (var s in av) sb.AppendLine("  " + Sprite(s)); });
            return sb.ToString();
        }

        static void Try(StringBuilder sb, System.Action a)
        {
            try { a(); } catch (System.Exception e) { sb.AppendLine("  !! " + e.GetType().Name + ": " + e.Message + " @ " + e.StackTrace?.Split('\n')[0].Trim()); }
        }

        static string Sprite(Sprite s) => s == null ? "null" : $"{s.name} tex={s.texture?.name} rect={s.rect}";

        static void Colors(StringBuilder sb, string name, Il2CppStructArray<Color> a)
        {
            sb.Append(name).Append(' ').Append(a == null ? -1 : a.Length).Append(':');
            if (a != null) foreach (var c in a) sb.Append(" #").Append(ColorUtility.ToHtmlStringRGBA(c));
            sb.AppendLine();
        }

        static void Mats(StringBuilder sb, string name, Il2CppReferenceArray<Material> a)
        {
            sb.AppendLine(name + " " + (a == null ? -1 : a.Length));
            if (a == null) return;
            foreach (var m in a) Mat(sb, m);
        }

        internal static void Mat(StringBuilder sb, Material m)
        {
            if (m == null) { sb.AppendLine("  null"); return; }
            var sh = m.shader;
            sb.AppendLine($"  {m.name}  shader={sh.name}");
            int n = sh.GetPropertyCount();
            for (int i = 0; i < n; i++)
            {
                string p = sh.GetPropertyName(i);
                switch (sh.GetPropertyType(i))
                {
                    case ShaderPropertyType.Color: sb.AppendLine($"      {p} = #{ColorUtility.ToHtmlStringRGBA(m.GetColor(p))}"); break;
                    case ShaderPropertyType.Texture:
                        var t = m.GetTexture(p);
                        if (t != null) sb.AppendLine($"      {p} = tex {t.name} {t.width}x{t.height} readable={t.isReadable}");
                        break;
                }
            }
        }

        // Pick "<player> <colour>": selects a lobby colour the way a click on its button does
        static string Pick(string arg)
        {
            var p = arg.Split(' ');
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            var client = Client(int.Parse(p[0]));
            if (lobby == null || client == null) return $"lobby={(lobby != null)} client={(client != null)}";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            lobby.HandleNavigationColourSelectedRpc(client, int.Parse(p[1]));
            return $"{sw.ElapsedMilliseconds} ms\n" + State();
        }

        // Nav "<player> <1 up|2 down|4 left|8 right>"
        static string Nav(string arg)
        {
            var p = arg.Split(' ');
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            var client = Client(int.Parse(p[0]));
            if (lobby == null || client == null) return $"lobby={(lobby != null)} client={(client != null)}";
            lobby.HandleNavigationRpc(client, int.Parse(p[1]));
            return State();
        }

        // Rpc "<method> <player>": any GameServerLobby method that takes just the client
        static string Rpc(string arg)
        {
            var p = arg.Split(' ');
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            var client = Client(int.Parse(p[1]));
            if (lobby == null || client == null) return $"lobby={(lobby != null)} client={(client != null)}";
            var m = typeof(GameServerLobby).GetMethod(p[0], new[] { typeof(ClientIdentifier) });
            if (m == null) return "no such method";
            m.Invoke(lobby, new object[] { client });
            return State();
        }

        // Opt "<method>": a parameterless method of the game's own debug options (SROptions)
        // Bar <player> [fill <n> | hold | Left | Right | Up | Down]: the bottom bar page of a player in a run.
        // hold: Update sets isActive from the input each frame; without clientNavigation it leaves the flag alone.
        static string Bar(string arg)
        {
            var p = (arg ?? "").Split(' ');
            int player = int.Parse(p[0]);
            UIPlayerInfoPage page = null;
            foreach (var bar in Object.FindObjectsOfType<UIPlayerInfoBar>())
                if (bar.isActiveAndEnabled && (page = bar.GetPlayerInfoPage(player)) != null) break;
            if (page == null) return "no page for player " + player;
            if (p.Length > 2 && p[1] == "fill")
            {
                var data = page.playerData;
                int n = int.Parse(p[2]), added = 0;
                foreach (InjuryType t in System.Enum.GetValues(typeof(InjuryType)))
                {
                    if (added >= n) break;
                    string name = t.ToString();
                    if ((int)t <= (int)InjuryType.None || name.StartsWith("EmptySlot") || name.StartsWith("Random") || data.HasInjuryInData(t) > 0) continue;
                    data.AddInjury(t, 1); added++;
                }
                added = 0;
                foreach (SkillType t in System.Enum.GetValues(typeof(SkillType)))
                {
                    if (added >= n) break;
                    string name = t.ToString();
                    if (t == SkillType.None || name.StartsWith("Beast_") || name.StartsWith("EmptySlot") || data.HasSkill(t) > 0) continue;
                    data.AddSkill(t, 1); added++;
                }
                page.Rebuild();
                page.Refresh();
            }
            else if (p.Length > 1 && p[1] == "hold") { page.clientNavigation = null; page.SetActive(true); }
            else if (p.Length > 1) page.HandleNavigation(page.ClientID, (eNavigation)System.Enum.Parse(typeof(eNavigation), p[1]));
            return $"active={page.isActive} list={page.activeListType} tattoo={page.tattooFocusIndex} slots={page.injurySlots.Length} select={page.selectIndex} window={page.visualIndexBegin}..{page.visualIndexEnd} "
                 + $"injuries={page.playerData.GetInjuriesSorted(true).Count} skills={page.playerData.GetSkillsSorted().Count} "
                 + $"left={page.injuryOverflowLeft}/{page.skillOverflowLeft} right={page.injuryOverflowRight}/{page.skillOverflowRight}";
        }

        static string Opt(string method)
        {
            var o = SROptions.Current;
            var m = typeof(SROptions).GetMethod(method, System.Type.EmptyTypes);
            if (o == null || m == null) return $"options={(o != null)} method={(m != null)}";
            m.Invoke(o, null);
            return "called " + method;
        }

        // RestoreTest "<file>": writes the guarded save text, resets every extra colour in memory to its
        // vanilla stand-in, then restores from the file and reports how many values came back
        static string RestoreTest(string file)
        {
            string wrote = Save(file);
            var d = PersistentData.data;
            int reset = 0;
            if (d.ColorPreference >= 4) { d.ColorPreference %= 4; reset++; }
            var h = d.HistoryCodexEntries;
            for (int i = 0; i < h.Count; i++)
                foreach (var b in h[i].beastHistoryData)
                    if (b.colorIndex >= 4) { b.colorIndex %= 4; reset++; }
            foreach (var c in new[] { d.CheckpointSolo, d.CheckpointLocal, d.CheckpointOnline })
            {
                var ps = c?.runData?.playerDatas;
                if (ps == null) continue;
                foreach (var pd in ps) if (pd.colorIndex >= 4) { pd.colorIndex %= 4; reset++; }
            }
            int back = SaveGuard.Restore(d, file);
            return $"{wrote}; reset {reset}, restored {back}, preference now {d.ColorPreference}";
        }

        // Unmask "<colour>": shows the lobby model of player one without its mask in that colour
        static string Unmask(string arg)
        {
            foreach (var m in Object.FindObjectsOfType<AgentModel>())
            {
                if (!m.gameObject.activeInHierarchy || m.name != "EN2_PlayerModel(Clone)") continue;
                m.SetColor(int.Parse(arg), true);
                return "unmasked " + Path(m.transform);
            }
            return "no model";
        }

        // Cell size of the colour grid on every lobby page, shown or not.
        static string Grids()
        {
            var sb = new StringBuilder();
            foreach (var p in Resources.FindObjectsOfTypeAll<UIGameServerLobbyPage>())
            {
                var opts = p.colourOptions;
                var parent = opts != null && opts.Length > 0 && opts[0] != null ? opts[0].transform.parent : null;
                var grid = parent == null ? null : parent.GetComponent<UnityEngine.UI.GridLayoutGroup>();
                sb.AppendLine($"{Path(p.transform)} active={p.gameObject.activeInHierarchy} options={opts?.Length} children={parent?.childCount} "
                    + (grid == null ? "no grid" : $"cell={grid.cellSize} gap={grid.spacing} cols={grid.constraintCount}"));
            }
            return sb.ToString();
        }

        // What the save holds in memory, and what a client would send a host.
        static string Pref()
        {
            var d = PersistentData.data;
            if (d == null) return "no save data";
            var sent = new NetworkSession.ClientData(d);
            int extras = 0;
            var h = d.HistoryCodexEntries;
            if (h != null) for (int i = 0; i < h.Count; i++) { var bs = h[i]?.beastHistoryData; if (bs != null) foreach (var x in bs) if (x != null && x.colorIndex >= Palette.Vanilla) extras++; }
            return $"ColorPreference={d.ColorPreference} clientData={sent.ColorPreference} historyRuns={h?.Count} historyExtras={extras} dir={PlatformFileUtility.PersistentDataPath}";
        }

        // The game's own save call. Only writes when the dev instance runs with a sandboxed save folder.
        static string GameSave()
        {
            PersistentData.Save();
            return "PersistentData.Save called; dir=" + PlatformFileUtility.PersistentDataPath;
        }

        // SetState "<player> <state>": puts a lobby slot into a menu state, e.g. COLOUR_SELECT
        static string SetState(string arg)
        {
            var p = arg.Split(' ');
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            lobby.uiState.SetState(int.Parse(p[0]), (GameServerLobby.eState)System.Enum.Parse(typeof(GameServerLobby.eState), p[1]));
            lobby.BroadcastStateUpdateRpc(lobby.uiState);
            return State();
        }

        // Menu "<Type> <method> [args]": calls a method of a loaded screen object; a ClientIdentifier argument is given as a player index.
        static string Menu(string arg)
        {
            var p = (arg ?? "").Split(' ');
            if (p.Length < 2) return "usage: Menu <Type> <method> [args]";
            var type = typeof(GameServerLobby).Assembly.GetType(p[0]);
            if (type == null) return "no type " + p[0];
            var found = Object.FindObjectOfType(Il2CppInterop.Runtime.Il2CppType.From(type));
            if (found == null) return "no " + p[0] + " loaded";
            var target = System.Activator.CreateInstance(type, found.Pointer);
            foreach (var m in type.GetMethods())
            {
                var ps = m.GetParameters();
                if (m.Name != p[1] || ps.Length != p.Length - 2) continue;
                var args = new object[ps.Length];
                for (int i = 0; i < ps.Length; i++)
                {
                    var t = ps[i].ParameterType;
                    args[i] = t == typeof(ClientIdentifier) ? Client(int.Parse(p[i + 2]))
                        : t.IsEnum ? System.Enum.Parse(t, p[i + 2])
                        : System.Convert.ChangeType(p[i + 2], t, System.Globalization.CultureInfo.InvariantCulture);
                }
                var r = m.Invoke(target, args);
                return p[1] + " -> " + (r ?? "ok");
            }
            return "no method " + p[1] + " with " + (p.Length - 2) + " arguments";
        }

        static ClientIdentifier Client(int playerIndex)
        {
            var all = ClientIdentifier.clients;
            if (all != null)
                for (int i = 0; i < all.Count; i++) if (all[i] != null && (int)all[i].playerIndex == playerIndex) return all[i];
            // A remote client has no entry in the static table; the synced list has every player.
            var session = Object.FindObjectOfType<NetworkSession>();
            return session == null ? null : session.GetClientByPlayerIndex((ulong)playerIndex);
        }

        // Fake "<player> <colour>": gives another lobby slot a colour, to test swaps without a second player.
        static string Fake(string arg)
        {
            var p = arg.Split(' ');
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            var ui = lobby.uiState;
            int i = int.Parse(p[0]), c = int.Parse(p[1]);
            ui.colorIndex[i] = c;
            ui.navColorIndex[i] = c;
            return State();
        }

        // Session "<slot> <colour>": the preference the host reads for a local co-op player on the way back to the lobby.
        static string Session(string arg)
        {
            var p = (arg ?? "").Split(' ');
            var s = PersistentData.sessionData;
            if (s == null) return "no session data";
            if (p.Length == 2) s.ColourSelected[int.Parse(p[0])] = int.Parse(p[1]);
            var sb = new StringBuilder("session colours:");
            for (int i = 0; i < s.ColourSelected.Length; i++) sb.Append(' ').Append(s.ColourSelected[i]);
            return sb.Append("\nremembered: ").Append(MoreColors.Lobby.Played()).ToString();
        }

        static string State()
        {
            var lobby = Object.FindObjectOfType<GameServerLobby>();
            if (lobby == null) return "no lobby";
            var ui = lobby.uiState;
            var sb = new StringBuilder();
            for (int i = 0; i < ui.connected.Length; i++)
                sb.AppendLine($"player {i}: connected={ui.connected[i]} state={ui.GetState(i)} nav={ui.navColorIndex[i]} colour={ui.colorIndex[i]}");
            sb.AppendLine($"allReady={ui.allReady} gameStarting={ui.gameStarting} clients={ClientIdentifier.clients?.Count}");
            return sb.ToString();
        }

        // Models: live models with their colour and what their renderers show
        static string Models()
        {
            var sb = new StringBuilder();
            foreach (var m in Object.FindObjectsOfType<AgentModel>())
            {
                sb.AppendLine($"{Path(m.transform)} colour={m.colourIndex} gender={m.gender} cosmetic={m.cosmeticType}");
                foreach (var r in m.GetComponentsInChildren<Renderer>(false))
                {
                    var mat = r.sharedMaterial;
                    if (mat == null) continue;
                    string tex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap")?.name : null;
                    sb.AppendLine($"    {r.name}: {mat.name} / {tex}");
                }
            }
            return sb.ToString();
        }

        // Save "<file>": the save text as it would be written now, to check the vanilla-safe rewrite
        static string Save(string file)
        {
            var settings = PersistentData.SaveSettings;
            string json = Newtonsoft.Json.JsonConvert.SerializeObject(PersistentData.data, settings);
            Il2CppStructArray<byte> data = new Il2CppStructArray<byte>(Encoding.UTF8.GetBytes(json));
            SaveGuard.OnWrite("SaveData", ref data);
            byte[] raw = data;
            System.IO.File.WriteAllBytes(file, raw);
            return $"{json.Length} chars serialised, {raw.Length} bytes written";
        }

        static string Arrays()
        {
            var sb = new StringBuilder();
            foreach (var c in Resources.FindObjectsOfTypeAll<UIPlayerCursor>())
                sb.AppendLine($"UIPlayerCursor {c.name}: pointerHands {c.pointerHands?.Length} readyHands {c.readyHands?.Length}");
            foreach (var c in Resources.FindObjectsOfTypeAll<EndRunPlayerModel>())
                sb.AppendLine($"EndRunPlayerModel {c.name}: headMaterials {c.headMaterials?.Length} crownPlayerMaterials {c.crownPlayerMaterials?.Length}");
            foreach (var c in Resources.FindObjectsOfTypeAll<PlayerIndicatorSwap>())
                sb.AppendLine($"PlayerIndicatorSwap {c.name}: sprites {c.sprites?.Length}");
            foreach (var c in Resources.FindObjectsOfTypeAll<UICrowdMeterMember>())
                sb.AppendLine($"UICrowdMeterMember {c.name}: sprites {c.sprites?.Length}");
            foreach (var c in Resources.FindObjectsOfTypeAll<UIPlayerColourise>())
                sb.AppendLine($"UIPlayerColourise {c.name}: images {c.primaryColourImages?.Length} text {c.primaryColourText?.Length}");
            foreach (var c in Resources.FindObjectsOfTypeAll<AgentModelMask>())
                sb.AppendLine($"AgentModelMask {c.name}: materials {c.materials?.Length}");
            foreach (var c in Resources.FindObjectsOfTypeAll<AgentModel>())
            {
                sb.Append($"AgentModel {c.name}: main {c.mainRenderers?.Length} masks {c.masks?.Length} cosmetics");
                var defs = c.cosmeticDefs;
                if (defs != null) foreach (var d in defs) sb.Append($" [{d.cosmeticType} m{d.maleMaterials?.Length} f{d.femaleMaterials?.Length}]");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        static string Lobby()
        {
            var sb = new StringBuilder();
            foreach (var p in Resources.FindObjectsOfTypeAll<UIGameServerLobbyPage>())
            {
                sb.AppendLine($"page {Path(p.transform)} active={p.gameObject.activeInHierarchy} colourOptions={p.colourOptions?.Length}");
                var opts = p.colourOptions;
                if (opts == null) continue;
                foreach (var o in opts)
                {
                    var rt = o.GetComponent<RectTransform>();
                    sb.AppendLine($"   {o.name} parent={o.transform.parent.name} pos={rt.anchoredPosition} size={rt.sizeDelta} anchors={rt.anchorMin}-{rt.anchorMax} pivot={rt.pivot} img={o.colourImage?.name} imgColor=#{ColorUtility.ToHtmlStringRGBA(o.colourImage.color)} sprite={o.colourImage.sprite?.name}");
                }
                var parent = opts[0].transform.parent;
                sb.Append("   parent comps:");
                foreach (var c in parent.GetComponents<Component>()) sb.Append(' ').Append(c.GetIl2CppType().Name);
                var prt = parent.GetComponent<RectTransform>();
                sb.AppendLine($"  pos={prt.anchoredPosition} size={prt.sizeDelta} rect={prt.rect}");
                break;
            }
            return sb.ToString();
        }

        internal static string Path(Transform t)
        {
            string s = t.name;
            while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
            return s;
        }
    }
}
#endif
