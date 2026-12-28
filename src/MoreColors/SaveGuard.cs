using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace MoreColors
{
    // The save file must stay loadable without the mod. On write, every colour index above 3 is stored as a
    // vanilla index plus an "mc_" field naming the colour, which the game ignores; after a load the real index is put back.
    internal static class SaveGuard
    {
        const string Tag = "mc_";
        const string SaveFile = "SaveData";
        static readonly Regex Rx = new Regex("\"(colorIndex|ColorPreference)\"(\\s*:\\s*)(\\d+)", RegexOptions.Compiled);
        static readonly string[] Checkpoints = { "CheckpointSolo", "CheckpointLocal", "CheckpointOnline" };

        static IntPtr _loaded;
        static bool _pending, _warned, _changed;

        internal static void OnWrite(string fileName, ref Il2CppStructArray<byte> data)
        {
            if (data == null || fileName != SaveFile || !Lib.Ensure()) return;
            byte[] raw = data;
            string text = Encoding.UTF8.GetString(raw);
            _changed = false;
            string safe = Rx.Replace(text, Swap);
            if (_changed) data = new Il2CppStructArray<byte>(Encoding.UTF8.GetBytes(safe));
        }

        static string Swap(Match m)
        {
            if (!int.TryParse(m.Groups[3].Value, out int v) || v < Palette.Vanilla) return m.Value;
            _changed = true;
            string name = m.Groups[1].Value, sep = m.Groups[2].Value;
            string stock = $"\"{name}\"{sep}{v % Palette.Vanilla}";
            return Palette.IsExtra(v) ? $"{stock}, \"{Tag}{name}\"{sep}\"{Palette.Spec(v)}\"" : stock;
        }

        // PersistentData.Initialise calls MoveCheckpointsToCurrentLayout right after it assigns the loaded save.
        internal static void Loaded()
        {
            var d = PersistentData.data;
            _loaded = d == null ? IntPtr.Zero : d.Pointer;
            _pending = d != null;
            _warned = false;
            Sync(false);
        }

        // Puts the real indices back once per loaded save, as soon as the colour table is ready.
        internal static void Sync(bool saving)
        {
            if (!_pending) return;
            var d = PersistentData.data;
            if (d == null || d.Pointer != _loaded) { _pending = false; return; }
            if (!Lib.Ensure())
            {
                if (saving && !_warned)
                {
                    _warned = true;
                    Plugin.L.LogWarning("The game saved before the colour table was ready; extra colours stored in the save fall back to stock colours.");
                }
                return;
            }
            _pending = false;
            try { Restore(d, Path.Combine(PlatformFileUtility.PersistentDataPath, SaveFile)); }
            catch (Exception e) { Plugin.L.LogWarning("Extra colours in the save could not be read: " + e.Message); }
        }

        internal static int Restore(PersistentData.Data d, string path)
        {
            if (!File.Exists(path)) return 0;
            byte[] raw;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                raw = new byte[f.Length];
                int got = 0;
                while (got < raw.Length)
                {
                    int n = f.Read(raw, got, raw.Length - got);
                    if (n <= 0) break;
                    got += n;
                }
            }
            int skip = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF ? 3 : 0;
            using var doc = JsonDocument.Parse(new ReadOnlyMemory<byte>(raw, skip, raw.Length - skip));
            var root = doc.RootElement;
            int restored = 0, unknown = 0;

            if (Tagged(root, "ColorPreference", out int was, out int real, ref unknown) && d.ColorPreference == was)
            {
                d.ColorPreference = real;
                restored++;
            }

            var history = d.HistoryCodexEntries;
            if (history != null && root.TryGetProperty("HistoryCodexEntries", out var runs) && runs.ValueKind == JsonValueKind.Array
                && runs.GetArrayLength() == history.Count)
            {
                for (int i = 0; i < history.Count; i++)
                {
                    var beasts = history[i]?.beastHistoryData;
                    if (beasts == null || runs[i].ValueKind != JsonValueKind.Object
                        || !runs[i].TryGetProperty("beastHistoryData", out var jb) || jb.ValueKind != JsonValueKind.Array
                        || jb.GetArrayLength() != beasts.Length) continue;
                    for (int j = 0; j < beasts.Length; j++)
                        if (beasts[j] != null && Tagged(jb[j], "colorIndex", out was, out real, ref unknown) && beasts[j].colorIndex == was)
                        {
                            beasts[j].colorIndex = real;
                            restored++;
                        }
                }
            }

            var live = new[] { d.CheckpointSolo, d.CheckpointLocal, d.CheckpointOnline };
            for (int c = 0; c < Checkpoints.Length; c++)
            {
                var players = live[c]?.runData?.playerDatas;
                if (players == null || !root.TryGetProperty(Checkpoints[c], out var jc) || jc.ValueKind != JsonValueKind.Object
                    || !jc.TryGetProperty("runData", out var jr) || jr.ValueKind != JsonValueKind.Object
                    || !jr.TryGetProperty("playerDatas", out var jp) || jp.ValueKind != JsonValueKind.Array
                    || jp.GetArrayLength() != players.Length) continue;
                for (int j = 0; j < players.Length; j++)
                    if (players[j] != null && Tagged(jp[j], "colorIndex", out was, out real, ref unknown) && players[j].colorIndex == was)
                    {
                        players[j].colorIndex = real;
                        restored++;
                    }
            }
            if (restored > 0) Plugin.L.LogInfo($"Restored {restored} extra colour value(s) from the save.");
            if (unknown > 0) Plugin.L.LogWarning($"{unknown} colour value(s) in the save name a colour that is not in the colour list; they use a stock colour.");
            return restored;
        }

        static bool Tagged(JsonElement obj, string name, out int stored, out int real, ref int unknown)
        {
            stored = real = 0;
            if (obj.ValueKind != JsonValueKind.Object) return false;
            if (!obj.TryGetProperty(Tag + name, out var t) || t.ValueKind != JsonValueKind.String) return false;
            if (!obj.TryGetProperty(name, out var s) || s.ValueKind != JsonValueKind.Number || !s.TryGetInt32(out stored)) return false;
            real = Palette.Find(t.GetString());
            if (real < 0) unknown++;
            return real >= 0;
        }
    }
}
