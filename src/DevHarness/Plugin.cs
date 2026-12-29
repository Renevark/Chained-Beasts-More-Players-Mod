using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace CbDev
{
    [BepInPlugin(Guid, "CB Dev Harness", "0.1.0")]
    public class Plugin : BasePlugin
    {
        public const string Guid = "cb.devharness";
        internal static ManualLogSource L;
        internal static int WinX, WinY, WinW = 1280, WinH = 720;
        internal static bool HasWindowRect;

        public override void Load()
        {
            L = Log;
            if (Environment.GetEnvironmentVariable("CB_DEV") != "1") { L.LogInfo("CB_DEV not set, idle."); return; }

            var rect = Environment.GetEnvironmentVariable("CB_DEV_WINDOW");
            if (!string.IsNullOrEmpty(rect))
            {
                var p = rect.Split(',');
                if (p.Length == 4 && int.TryParse(p[0], out WinX) && int.TryParse(p[1], out WinY)
                    && int.TryParse(p[2], out WinW) && int.TryParse(p[3], out WinH)) HasWindowRect = true;
            }

            var log = Environment.GetEnvironmentVariable("CB_DEV_LOG");
            try { if (!string.IsNullOrEmpty(log)) BepInEx.Logging.Logger.Listeners.Add(new FileLog(log)); }
            catch (Exception e) { L.LogWarning("log copy not written: " + e.Message); }
            Application.runInBackground = true;
            NoCrashReports();
            try { AudioListener.volume = 0f; } catch (Exception e) { L.LogWarning("early mute failed: " + e.Message); }
            var harmony = new Harmony(Guid);
            PatchScreen(harmony);
            if (int.TryParse(Environment.GetEnvironmentVariable("CB_DEV_FPS"), out _fps) && _fps > 0) CapFrames(harmony);
            var sandbox = Environment.GetEnvironmentVariable("CB_DEV_SAVEDIR");
            bool sandboxed = !string.IsNullOrEmpty(sandbox);
            if (sandboxed ? !RedirectSaves(harmony, sandbox) : Environment.GetEnvironmentVariable("CB_DEV_NOSAVE") != "0") BlockSaves(harmony);
            BlockSteamStats(harmony);
            KeepHints(harmony);

            ClassInjector.RegisterTypeInIl2Cpp<DevDriver>();
            var go = new GameObject("CbDevHarness");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<DevDriver>();
            L.LogInfo($"dev harness active, window {(HasWindowRect ? $"{WinX},{WinY} {WinW}x{WinH}" : "unplaced")}");
        }

        // Exceptions from a test run must not reach the developer's crash report service.
        static void NoCrashReports()
        {
            try
            {
                UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions = false;
                L.LogInfo("crash report capture " + (UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions ? "STILL ON" : "off"));
            }
            catch (Exception e) { L.LogWarning("crash report capture not turned off: " + e.Message); }
        }

        // BepInEx keeps five LogOutput files and names them by start order; each dev instance gets its own copy.
        sealed class FileLog : BepInEx.Logging.ILogListener
        {
            readonly System.IO.StreamWriter _out;
            internal FileLog(string path) { _out = new System.IO.StreamWriter(path, false) { AutoFlush = true }; }
            public BepInEx.Logging.LogLevel LogLevelFilter => BepInEx.Logging.LogLevel.All;
            public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e) { lock (_out) _out.WriteLine(Stamp ? $"{SinceStart(),6} {e}" : e.ToString()); }
            public void Dispose() => _out.Dispose();
        }

        static void PatchScreen(Harmony h)
        {
            var prefix = new HarmonyMethod(typeof(Plugin).GetMethod(nameof(ForceWindowed), BindingFlags.Static | BindingFlags.NonPublic));
            foreach (var m in typeof(Screen).GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (m.Name != "SetResolution" && m.Name != "set_fullScreen" && m.Name != "set_fullScreenMode") continue;
                try { h.Patch(m, prefix: prefix); }
                catch (Exception e) { L.LogWarning($"screen patch {m} failed: {e.Message}"); }
            }
        }

        // CB_DEV_STAMP=1: every line of the log copy starts with the milliseconds since the process started.
        internal static readonly bool Stamp = Environment.GetEnvironmentVariable("CB_DEV_STAMP") == "1";
        static readonly DateTime Started = System.Diagnostics.Process.GetCurrentProcess().StartTime;
        internal static long SinceStart() => (long)(DateTime.Now - Started).TotalMilliseconds;

        static int _fps;

        // The game's settings turn vSync on, which overrides targetFrameRate.
        static void CapFrames(Harmony h)
        {
            try
            {
                h.Patch(typeof(QualitySettings).GetProperty(nameof(QualitySettings.vSyncCount)).GetSetMethod(),
                    prefix: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(NoVSync), BindingFlags.Static | BindingFlags.NonPublic)));
                h.Patch(typeof(Application).GetProperty(nameof(Application.targetFrameRate)).GetSetMethod(),
                    prefix: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(FixedRate), BindingFlags.Static | BindingFlags.NonPublic)));
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = _fps;
                L.LogInfo($"frame rate capped at {_fps}");
            }
            catch (Exception e) { L.LogWarning("frame cap failed: " + e.Message); }
        }

        static void NoVSync(ref int value) { value = 0; }
        static void FixedRate(ref int value) { value = _fps; }

        // Test runs must not touch the player's save unless CB_DEV_NOSAVE=0.
        static void BlockSaves(Harmony h)
        {
            var save = Type.GetType("PersistentData, Assembly-CSharp")?.GetMethod("Save", BindingFlags.Public | BindingFlags.Static);
            if (save == null) { L.LogWarning("PersistentData.Save not found, saves are NOT blocked"); return; }
            h.Patch(save, prefix: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(SkipSave), BindingFlags.Static | BindingFlags.NonPublic)));
            _savesBlocked = true;
            L.LogInfo("save writes blocked");
        }

        static bool _savesBlocked, _savesRedirected, _statsBlocked;

        // What cb.ps1 start reports; the BepInEx log is not there for every instance (five log files at most).
        internal static string Guards() =>
            $"stats={(_statsBlocked ? "blocked" : "OPEN")} saves={(_savesRedirected ? "redirected" : _savesBlocked ? "blocked" : "OPEN")}";

        static bool SkipSave() => false;

        static string _saveDir;

        // Every save read and write asks PlatformFileUtility.PersistentDataPath for its folder (10 call sites, 0xA43590).
        static bool RedirectSaves(Harmony h, string dir)
        {
            try
            {
                var getter = Type.GetType("PlatformFileUtility, Assembly-CSharp")?.GetProperty("PersistentDataPath", BindingFlags.Public | BindingFlags.Static)?.GetGetMethod();
                if (getter == null) throw new MissingMethodException("PlatformFileUtility.PersistentDataPath");
                _saveDir = System.IO.Path.GetFullPath(dir);
                System.IO.Directory.CreateDirectory(_saveDir);
                h.Patch(getter, postfix: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(UseSaveDir), BindingFlags.Static | BindingFlags.NonPublic)));
                string now = (string)getter.Invoke(null, null);
                if (!string.Equals(now, _saveDir, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("the game still reports " + now);
                _savesRedirected = true;
                L.LogInfo("save folder redirected to " + _saveDir);
                return true;
            }
            catch (Exception e)
            {
                L.LogError("save folder redirect failed, saves stay blocked: " + e.Message);
                return false;
            }
        }

        static void UseSaveDir(ref string __result) => __result = _saveDir;

        // Test runs must never reach the player's Steam achievements or stats.
        static void BlockSteamStats(Harmony h)
        {
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            var skip = new HarmonyMethod(typeof(Plugin).GetMethod(nameof(SkipSave), BindingFlags.Static | BindingFlags.NonPublic));
            var skipTrue = new HarmonyMethod(typeof(Plugin).GetMethod(nameof(SkipTrue), BindingFlags.Static | BindingFlags.NonPublic));
            int n = 0;
            foreach (var name in new[] { "Platforms.Steam", "Platforms.Standalone" })
                foreach (var m in Type.GetType(name + ", Assembly-CSharp")?.GetMethods(any) ?? Array.Empty<MethodInfo>())
                    if (m.Name == "UpdateAchievement") n += Try(h, m, skip);
            var writers = new[] { "SetAchievement", "ClearAchievement", "SetStat", "StoreStats", "IndicateAchievementProgress", "ResetAllStats" };
            foreach (var m in Type.GetType("Steamworks.SteamUserStats, com.rlabrecque.steamworks.net")?.GetMethods(any) ?? Array.Empty<MethodInfo>())
                if (Array.IndexOf(writers, m.Name) >= 0 && m.ReturnType == typeof(bool)) n += Try(h, m, skipTrue);
            _statsBlocked = n >= 8;
            if (n < 8) L.LogError($"only {n} Steam stats writer(s) blocked; achievements may NOT be safe");
            else L.LogInfo($"Steam achievements and stats blocked ({n} methods)");
        }

        // With no input device UIGameHint.PickHint (943B40) throws and CoverWipe (A18EE0) never starts, so the scene change hangs.
        static void KeepHints(Harmony h)
        {
            try
            {
                h.Patch(AccessTools.Method(typeof(UIGameHint), nameof(UIGameHint.Show)),
                    finalizer: new HarmonyMethod(typeof(Plugin).GetMethod(nameof(HintFault), BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception e) { L.LogWarning("hint guard not installed: " + e.Message); }
        }

        static Exception HintFault(Exception __exception)
        {
            try { if (__exception != null) L.LogWarning("loading hint skipped: " + __exception.Message.Split('\n')[0]); }
            catch { }
            return null;
        }

        static int Try(Harmony h, MethodBase m, HarmonyMethod prefix)
        {
            try { h.Patch(m, prefix: prefix); return 1; }
            catch (Exception e) { L.LogError($"patch {m.DeclaringType?.Name}.{m.Name} failed: {e.Message}"); return 0; }
        }

        static bool SkipTrue(ref bool __result) { __result = true; return false; }

        static void ForceWindowed(MethodBase __originalMethod, object[] __args)
        {
            var ps = __originalMethod.GetParameters();
            for (int i = 0; i < ps.Length; i++)
            {
                var t = ps[i].ParameterType;
                if (t == typeof(bool)) __args[i] = false;
                else if (t == typeof(FullScreenMode)) __args[i] = FullScreenMode.Windowed;
                else if (t == typeof(int) && i == 0) __args[i] = WinW;
                else if (t == typeof(int) && i == 1) __args[i] = WinH;
            }
        }
    }
}
