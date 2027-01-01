using System;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace ModShared
{
    // A modded game's exceptions must not reach the developer's crash report service.
    internal static class CrashReports
    {
        static ManualLogSource _log;
        static UnityAction<Scene, LoadSceneMode> _onScene;
        static bool _failed, _tagged;

        internal static void Off(ManualLogSource log)
        {
            _log = log;
            Set();
            try
            {
                // The engine switches capture on after plugins load.
                _onScene = (Action<Scene, LoadSceneMode>)((scene, mode) => { Set(); Tag(); });
                SceneManager.add_sceneLoaded(_onScene);
            }
            catch (Exception e) { log.LogWarning("Crash report capture is not watched: " + e.Message); }
        }

        // For a per-frame caller: capture coming back on between scene loads.
        internal static void Check() => Set();

        // Marks what the engine's own crash handler still sends.
        static void Tag()
        {
            if (_tagged) return;
            _tagged = true;
            try { Mark(); }
            catch (Exception e) { _log?.LogWarning("Crash reports not marked as modded: " + e.Message); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Mark() => UnityEngine.CrashReportHandler.CrashReportHandler.SetUserMetadata("modded", "true");

        static void Set()
        {
            if (_failed || _log == null) return;
            try { if (Clear()) _log.LogInfo("Crash report capture turned off: the game is modded."); }
            catch (Exception e)
            {
                _failed = true;
                _log.LogWarning("Crash report capture not turned off: " + e.Message);
            }
        }

        // Own method: a missing module fails here, inside the caller's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Clear()
        {
            if (!UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions) return false;
            UnityEngine.CrashReportHandler.CrashReportHandler.enableCaptureExceptions = false;
            return true;
        }
    }
}
