using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Newtonsoft.Json;

namespace MorePlayers
{
    // Runs and history entries of more than four players break the stock game; they are cut from the save text into a side file.
    internal static class SaveGuard
    {
        internal const int Stock = 4;
        const float HistoryFit = 4.6f;
        const string SaveFile = "SaveData";
        const string SideFile = "SaveData.moreplayers";
        static readonly string[] Slots = { "CheckpointSolo", "CheckpointLocal", "CheckpointOnline" };

        struct Cut { public int From, To; public string With; }

        sealed class Plan
        {
            public readonly List<Cut> Cuts = new List<Cut>();
            public readonly List<KeyValuePair<string, string>> Checkpoints = new List<KeyValuePair<string, string>>();
            public readonly List<string> History = new List<string>();
        }

        static string SidePath => Path.Combine(PlatformFileUtility.PersistentDataPath, SideFile);

        // Kept data that could not be put back after the load stays in the side file.
        static readonly List<KeyValuePair<string, string>> _carryRuns = new List<KeyValuePair<string, string>>();
        static readonly List<string> _carryHistory = new List<string>();
        static bool _unread;

        // False: the save text could not be made safe and the write must not happen.
        internal static bool OnWrite(string fileName, ref Il2CppStructArray<byte> data)
        {
            if (data == null || fileName != SaveFile) return true;
            byte[] safe;
            Plan plan;
            try
            {
                byte[] raw = data;
                plan = Scan(raw);
                safe = plan.Cuts.Count == 0 ? null : Apply(raw, plan.Cuts);
            }
            catch (Exception e)
            {
                bool risky = Risky();
                Plugin.L.LogError($"Save guard could not read the save text{(risky ? "; this save is not written" : "")}: {e}");
                return !risky;
            }
            try { WriteSide(plan); }
            catch (Exception e) { Plugin.L.LogError("Save guard could not write " + SideFile + "; runs of more than four players are not kept: " + e.Message); }
            if (safe != null) data = new Il2CppStructArray<byte>(safe);
            return true;
        }

        static bool Risky()
        {
            try
            {
                var d = PersistentData.data;
                if (d == null) return false;
                foreach (var cp in new[] { d.CheckpointSolo, d.CheckpointLocal, d.CheckpointOnline })
                {
                    var run = cp?.runData;
                    if (run != null && (run.playerCount > Stock || (run.playerDatas != null && run.playerDatas.Length > Stock))) return true;
                }
                var history = d.HistoryCodexEntries;
                if (history != null)
                    for (int i = 0; i < history.Count; i++)
                    {
                        var beasts = history[i]?.beastHistoryData;
                        if (beasts != null && beasts.Length > Stock) return true;
                    }
                return false;
            }
            catch { return true; }
        }

        static Plan Scan(byte[] raw)
        {
            var plan = new Plan();
            int skip = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF ? 3 : 0;
            var r = new Utf8JsonReader(new ReadOnlySpan<byte>(raw, skip, raw.Length - skip));
            if (!r.Read() || r.TokenType != JsonTokenType.StartObject) throw new InvalidDataException("save is not a JSON object");
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                string name = r.GetString();
                r.Read();
                int from = skip + (int)r.TokenStartIndex;
                if (r.TokenType == JsonTokenType.StartObject && Array.IndexOf(Slots, name) >= 0)
                {
                    r.Skip();
                    int to = skip + (int)r.BytesConsumed;
                    if (Players(raw, from, to) <= Stock) continue;
                    plan.Cuts.Add(new Cut { From = from, To = to, With = "null" });
                    plan.Checkpoints.Add(new KeyValuePair<string, string>(name, Encoding.UTF8.GetString(raw, from, to - from)));
                }
                else if (r.TokenType == JsonTokenType.StartArray && name == "HistoryCodexEntries") History(ref r, raw, skip, plan);
                else r.Skip();
            }
            if (r.TokenType != JsonTokenType.EndObject) throw new InvalidDataException("save text ended early");
            return plan;
        }

        static int Players(byte[] raw, int from, int to)
        {
            using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(raw, from, to - from));
            if (!doc.RootElement.TryGetProperty("runData", out var run) || run.ValueKind != JsonValueKind.Object) return 0;
            int count = run.TryGetProperty("playerCount", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out int n) ? n : 0;
            int datas = run.TryGetProperty("playerDatas", out var p) && p.ValueKind == JsonValueKind.Array ? p.GetArrayLength() : 0;
            return Math.Max(count, datas);
        }

        static void History(ref Utf8JsonReader r, byte[] raw, int skip, Plan plan)
        {
            int list = r.CurrentDepth;
            while (r.Read() && !(r.TokenType == JsonTokenType.EndArray && r.CurrentDepth == list))
            {
                if (r.TokenType != JsonTokenType.StartObject) { r.Skip(); continue; }
                int entry = r.CurrentDepth, from = skip + (int)r.TokenStartIndex;
                int count = 0, keep = -1, end = -1;
                while (r.Read() && !(r.TokenType == JsonTokenType.EndObject && r.CurrentDepth == entry))
                {
                    string name = r.GetString();
                    r.Read();
                    if (r.TokenType != JsonTokenType.StartArray || name != "beastHistoryData") { r.Skip(); continue; }
                    int beasts = r.CurrentDepth;
                    while (r.Read() && !(r.TokenType == JsonTokenType.EndArray && r.CurrentDepth == beasts))
                    {
                        r.Skip();
                        if (++count == Stock) keep = skip + (int)r.BytesConsumed;
                    }
                    end = skip + (int)r.BytesConsumed;
                }
                if (count <= Stock) continue;
                plan.Cuts.Add(new Cut { From = keep, To = end, With = "]" });
                plan.History.Add(Encoding.UTF8.GetString(raw, from, skip + (int)r.BytesConsumed - from));
            }
        }

        static byte[] Apply(byte[] raw, List<Cut> cuts)
        {
            using var ms = new MemoryStream(raw.Length);
            int at = 0;
            foreach (var c in cuts)
            {
                if (c.From < at || c.To < c.From || c.To > raw.Length) throw new InvalidDataException("save guard cuts overlap");
                ms.Write(raw, at, c.From - at);
                byte[] with = Encoding.UTF8.GetBytes(c.With);
                ms.Write(with, 0, with.Length);
                at = c.To;
            }
            ms.Write(raw, at, raw.Length - at);
            byte[] safe = ms.ToArray();
            var check = Scan(safe);
            if (check.Cuts.Count != 0) throw new InvalidDataException("save text still holds more than four players after the cut");
            return safe;
        }

        static void WriteSide(Plan plan)
        {
            string path = SidePath;
            if (_unread)
            {
                using var doc = Open(path);
                if (doc != null) Collect(doc.RootElement);
                else if (File.Exists(path))
                {
                    File.Move(path, path + ".unread", true);
                    Plugin.L.LogWarning(SideFile + " is set aside as " + SideFile + ".unread");
                }
                _unread = false;
            }
            Carry(plan);
            if (plan.Checkpoints.Count == 0 && plan.History.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            var sb = new StringBuilder("{\"version\":1,\"checkpoints\":{");
            for (int i = 0; i < plan.Checkpoints.Count; i++)
                sb.Append(i > 0 ? "," : "").Append('"').Append(plan.Checkpoints[i].Key).Append("\":").Append(plan.Checkpoints[i].Value);
            sb.Append("},\"history\":[").Append(string.Join(",", plan.History)).Append("]}");
            string temp = path + ".tmp";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            File.Move(temp, path, true);
        }

        // Null when the file is unreadable or of another version.
        static JsonDocument Open(string path)
        {
            try
            {
                var doc = JsonDocument.Parse(File.ReadAllBytes(path));
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("version", out var v)
                    && v.ValueKind == JsonValueKind.Number && v.GetInt32() == 1) return doc;
                doc.Dispose();
            }
            catch (Exception e) { Plugin.L.LogWarning(SideFile + " could not be read: " + e.Message); }
            return null;
        }

        static void Collect(JsonElement root)
        {
            if (root.TryGetProperty("checkpoints", out var cps) && cps.ValueKind == JsonValueKind.Object)
                foreach (var p in cps.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.Object) _carryRuns.Add(new KeyValuePair<string, string>(p.Name, p.Value.GetRawText()));
            if (root.TryGetProperty("history", out var kept) && kept.ValueKind == JsonValueKind.Array)
                foreach (var j in kept.EnumerateArray())
                    if (j.ValueKind == JsonValueKind.Object) _carryHistory.Add(j.GetRawText());
        }

        static bool Times(string raw, out int start, out int end)
        {
            start = end = 0;
            using var doc = JsonDocument.Parse(raw);
            var j = doc.RootElement;
            return j.ValueKind == JsonValueKind.Object && j.TryGetProperty("runStartTime", out var a) && a.TryGetInt32(out start)
                && j.TryGetProperty("runEndTime", out var b) && b.TryGetInt32(out end);
        }

        static PersistentData.CodexHistory Entry(PersistentData.Data d, int start, int end)
        {
            var history = d?.HistoryCodexEntries;
            for (int i = 0; history != null && i < history.Count; i++)
            {
                var h = history[i];
                if (h != null && h.runStartTime == start && h.runEndTime == end && h.beastHistoryData != null && h.beastHistoryData.Length == Stock) return h;
            }
            return null;
        }

        // A carried run stays while its slot is empty, a carried history entry while its four-beast entry exists.
        static void Carry(Plan plan)
        {
            var d = PersistentData.data;
            for (int i = _carryRuns.Count - 1; i >= 0; i--)
            {
                string slot = _carryRuns[i].Key;
                int s = Array.IndexOf(Slots, slot);
                var live = d == null || s < 0 ? null : s == 0 ? d.CheckpointSolo : s == 1 ? d.CheckpointLocal : d.CheckpointOnline;
                if (s < 0 || d == null || live != null || plan.Checkpoints.Exists(c => c.Key == slot)) { _carryRuns.RemoveAt(i); continue; }
                plan.Checkpoints.Add(_carryRuns[i]);
            }
            for (int i = _carryHistory.Count - 1; i >= 0; i--)
            {
                if (!Times(_carryHistory[i], out int start, out int end) || Entry(d, start, end) == null) { _carryHistory.RemoveAt(i); continue; }
                plan.History.Add(_carryHistory[i]);
            }
        }

        // Before PersistentData.MoveCheckpointsToCurrentLayout, which Initialise calls right after it assigns the loaded save.
        internal static void Loaded()
        {
            _carryRuns.Clear();
            _carryHistory.Clear();
            _unread = false;
            var d = PersistentData.data;
            if (d == null) return;
            string path = SidePath;
            if (!File.Exists(path)) return;
            using var doc = Open(path);
            if (doc == null) { _unread = true; return; }
            var root = doc.RootElement;
            int colours = Handshake.Colours(), runs = 0, entries = 0;

            if (root.TryGetProperty("checkpoints", out var cps) && cps.ValueKind == JsonValueKind.Object)
                for (int s = 0; s < Slots.Length; s++)
                {
                    if (!cps.TryGetProperty(Slots[s], out var j) || j.ValueKind != JsonValueKind.Object) continue;
                    var live = s == 0 ? d.CheckpointSolo : s == 1 ? d.CheckpointLocal : d.CheckpointOnline;
                    if (live != null) { Plugin.L.LogInfo($"{Slots[s]}: the save has its own run; the kept run of more than four players is dropped."); continue; }
                    try
                    {
                        var cp = JsonConvert.DeserializeObject(j.GetRawText(), Il2CppType.Of<NetworkSession.Checkpoint>())?.Cast<NetworkSession.Checkpoint>();
                        var players = cp?.runData?.playerDatas;
                        if (players == null) continue;
                        cp.Validate();
                        foreach (var p in players)
                            if (p != null && (p.colorIndex < 0 || p.colorIndex >= colours)) p.colorIndex = ((p.colorIndex % Stock) + Stock) % Stock;
                        if (s == 0) d.CheckpointSolo = cp; else if (s == 1) d.CheckpointLocal = cp; else d.CheckpointOnline = cp;
                        runs++;
                    }
                    catch (Exception e)
                    {
                        _carryRuns.Add(new KeyValuePair<string, string>(Slots[s], j.GetRawText()));
                        Plugin.L.LogWarning($"{Slots[s]}: the kept run could not be read and stays in {SideFile}: {e.Message}");
                    }
                }

            var history = d.HistoryCodexEntries;
            if (history != null && root.TryGetProperty("history", out var kept) && kept.ValueKind == JsonValueKind.Array)
                foreach (var j in kept.EnumerateArray())
                {
                    try
                    {
                        if (j.ValueKind != JsonValueKind.Object || !j.TryGetProperty("runStartTime", out var a) || !a.TryGetInt32(out int start)
                            || !j.TryGetProperty("runEndTime", out var b) || !b.TryGetInt32(out int end)) continue;
                        var live = Entry(d, start, end);
                        if (live == null) continue;
                        var full = JsonConvert.DeserializeObject(j.GetRawText(), Il2CppType.Of<PersistentData.CodexHistory>())?.Cast<PersistentData.CodexHistory>();
                        var beasts = full?.beastHistoryData;
                        if (beasts == null || beasts.Length <= Stock) continue;
                        foreach (var beast in beasts)
                            if (beast != null && (beast.colorIndex < 0 || beast.colorIndex >= colours)) beast.colorIndex = ((beast.colorIndex % Stock) + Stock) % Stock;
                        live.beastHistoryData = beasts;
                        entries++;
                    }
                    catch (Exception e)
                    {
                        if (j.ValueKind == JsonValueKind.Object) _carryHistory.Add(j.GetRawText());
                        Plugin.L.LogWarning("A kept history entry could not be read and stays in " + SideFile + ": " + e.Message);
                    }
                }
            if (runs + entries > 0) Plugin.L.LogInfo($"Save guard put back {runs} run(s) and {entries} history entr{(entries == 1 ? "y" : "ies")} of more than four players.");
        }

        // UICodexHistoryPage.Initialise (900180) indexes listBeastIcons by beast.
        internal static void GrowIcons(UICodexHistoryPage page, PersistentData.CodexHistory codex)
        {
            var beasts = codex?.beastHistoryData;
            var icons = page.listBeastIcons;
            if (beasts == null || icons == null || icons.Count == 0) return;
            while (icons.Count < beasts.Length)
            {
                var last = icons[icons.Count - 1];
                var copy = UnityEngine.Object.Instantiate(last.gameObject, last.transform.parent);
                copy.name = last.gameObject.name + "+";
                icons.Add(copy.GetComponent<UnityEngine.UI.Image>());
            }
            if (beasts.Length <= Stock) return;
            var row = page.listBeastIconGroup;
            if (row != null)
            {
                float width = row.GetComponent<UnityEngine.RectTransform>().rect.width, icon = icons[0].rectTransform.rect.width;
                if (width > 0f && icon > 0f) row.spacing = Math.Min(row.spacing, (width - beasts.Length * icon) / (beasts.Length - 1));
            }
            var info = page.expandedPlayerInfoGroup;
            var box = info == null ? null : info.GetComponent<UnityEngine.RectTransform>();
            if (box == null) return;
            var pivot = box.pivot;
            if (pivot.x != 0f)
            {
                box.pivot = new UnityEngine.Vector2(0f, pivot.y);
                box.anchoredPosition -= new UnityEngine.Vector2(pivot.x * box.rect.width, 0f);
            }
            box.localScale = UnityEngine.Vector3.one * (HistoryFit / beasts.Length);
        }
    }
}
