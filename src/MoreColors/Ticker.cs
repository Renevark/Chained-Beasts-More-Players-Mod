using System;
using UnityEngine;

namespace MoreColors
{
    // Extends the colour table as soon as the game library exists and runs the background recolouring.
    public class Ticker : MonoBehaviour
    {
        public Ticker(IntPtr p) : base(p) { }

        int _frame;

        void Update()
        {
            if ((++_frame & 7) != 0) return;
            Hooks.ModelDepth = 0;
            ModShared.CrashReports.Check();
            try { SaveGuard.Sync(false); }
            catch (Exception e) { Hooks.Fail("Ticker save", e); }
            try { if (Lib.Ensure()) Bank.Step(); }
            catch (Exception e) { Hooks.Fail("Ticker", e); }
        }
    }
}
