using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace MorePlayers
{
    // Per-player reveals run one after another; above four players they run at players / 4, so a row takes as long as with four.
    internal static class Pace
    {
        const int Stock = 4;
        static UIReveal _reveal;
        static bool _live;
        static float _factor = 1f, _since;
        static readonly List<string> _spans = new List<string>();

        // PlayerManager.get_PlayerCount (7D5D50) throws without a session.
        static int Players
        {
            get
            {
                try { return PlayerManager.Instance != null ? PlayerManager.Instance.PlayerCount : 0; }
                catch (System.Exception) { return 0; }
            }
        }

        // Called for the per-player reveals only; the victory banner and the unlock reveals use the same overlay type.
        internal static void Seen(UIReveal reveal) => _reveal = reveal;

        // TimeManager.Update (81CA70) runs every frame; the scale itself is only recalculated on request (81C790).
        internal static void Tick(TimeManager time)
        {
            var r = _reveal;
            if (r == null)
            {
                _reveal = null;
                if (!_live) return;
            }
            // UIManager.Close (A6A9C0) destroys the overlay after the row; waitForInput (+0x48C) holds it for a button.
            bool live = r != null && r.isActiveAndEnabled && !r.waitForInput;
            if (live == _live) return;
            _live = live;
            if (live)
            {
                int n = Players;
                _factor = n > Stock ? n / (float)Stock : 1f;
                _since = Time.realtimeSinceStartup;
            }
            else
            {
                _factor = 1f;
                Note(Time.realtimeSinceStartup - _since);
            }
            time.ForceTimeScaleUpdate();
        }

        // CalculateTimeScaleValue (81C450) returns 0 while paused.
        internal static void Scale(ref float result)
        {
            if (_factor > 1f && result > 0f) result *= _factor;
        }

        static void Note(float seconds)
        {
            if (_spans.Count >= 32) _spans.RemoveAt(0);
            _spans.Add(seconds.ToString("0.0", CultureInfo.InvariantCulture));
        }

        // Test aid: real seconds each paced overlay was up, oldest first, then the live state.
        public static string Spans(string _)
            => $"players={Players} live={_live} factor={_factor.ToString("0.##", CultureInfo.InvariantCulture)} scale={Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture)} spans={string.Join(" ", _spans)}";
    }
}
