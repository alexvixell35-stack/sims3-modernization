using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // placeleak (tuning kPlaceLeak, off by default; docs/990 §5, docs/192 #1). EA bug fix in IPlaceableObject_Place.
    //
    // [verified, decompiled Sims3.Gameplay.Abstracts.IPlaceableObject_Place] Run adds this instance's OnGameStateChanging to
    // Responder.Instance.GameStateChanging and its OnMapViewEnabled to the static CameraController.OnCameraMapViewEnabledCallback
    // before it opens the hand tool, and nothing in the class ever removes them (Cleanup only destroys the fake clone). Every
    // placement of a placeable object (sleeping bag, tent, fire pit, hopscotch court...) stays on both events for the rest of
    // the session: the interaction, its Sim and the item are never freed, and every later map-view toggle or game-state change
    // runs Cancel on all past placements (UserToolUtils.OnClose closes whatever placement tool is open; a placement that
    // succeeded keeps mbLockedActiveLot and unlocks the active lot again). Found by robust-walker SUBNOREMOVE (docs/990 §3).
    // Fix: Run runs inside try/finally; afterwards both handlers of this instance are removed (EA's own -= with the same
    // handler: target and method). While Run is open they stay, so a toggle during placement cancels it as before.
    //
    // Counters: [5842] runs whose handlers were removed (fixed), [5843] errors, [26120] would: a placement finished with the
    // switch off and its handlers stayed (EA's code ran). Check: PlaceLeakCheck (result: the would/fixed/errors log line).
    public static partial class Fixes
    {
        const BindingFlags kPlInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly MethodInfo sPlMapView = typeof(IPlaceableObject_Place).GetMethod("OnMapViewEnabled", kPlInst);
        static readonly MethodInfo sPlState = typeof(IPlaceableObject_Place).GetMethod("OnGameStateChanging", kPlInst);
        static readonly FieldInfo sPlCamEvent = typeof(CameraController).GetField("OnCameraMapViewEnabledCallback", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static int sPlMarkCam = -1, sPlMarkState = -1, sPlMarkRemoved, sPlMarkWould;

        static void ApplyPlaceLeak()
        {
            if (sPlMapView == null || sPlState == null)
            {
                AppliedLog().Add("placeleak: IPlaceableObject_Place.OnMapViewEnabled / OnGameStateChanging not found, not patched");
                return;
            }
            Patch(typeof(IPlaceableObject_Place), "Run", typeof(PlHook), "RunHook", "RunOrig");
        }

        // Handler counts of the two events (-1 = not readable).
        static int PlCamCount()
        {
            Delegate d = sPlCamEvent == null ? null : sPlCamEvent.GetValue(null) as Delegate;
            return sPlCamEvent == null ? -1 : d == null ? 0 : d.GetInvocationList().Length;
        }

        static int PlStateCount()
        {
            Sims3.Gameplay.UI.Responder r = Sims3.Gameplay.UI.Responder.Instance;
            FieldInfo f = typeof(Sims3.Gameplay.UI.Responder).GetField("GameStateChanging", kPlInst);
            if (r == null || f == null) return -1;
            Delegate d = f.GetValue(r) as Delegate;
            return d == null ? 0 : d.GetInvocationList().Length;
        }

        // Pure: the growth a repro allows. Off: each finished placement leaves +1 on each event; on: none.
        internal static bool PlLeaked(int before, int after, int runs)
        {
            return before >= 0 && after >= 0 && runs > 0 && after - before >= runs;
        }

        public class PlHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                finally
                {
                    if (!ShortcutOn("placeleak")) PatchCounters()[26120]++;  // would: EA leaves both handlers on
                    else
                    {
                        try
                        {
                            object me = this;
                            CameraController.OnCameraMapViewEnabledCallback -= (CameraController.CameraMapViewEnabledHandler)Fixes.Bind(typeof(CameraController.CameraMapViewEnabledHandler), me, sPlMapView);
                            if (Sims3.Gameplay.UI.Responder.Instance != null)
                                Sims3.Gameplay.UI.Responder.Instance.GameStateChanging -= (Sims3.UI.GameStateChangingDelegate)Fixes.Bind(typeof(Sims3.UI.GameStateChangingDelegate), me, sPlState);
                            PatchCounters()[5842]++;
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[5843]++; }
                    }
                }
            }
            public bool RunOrig() { return false; } // receives IPlaceableObject_Place.Run's original body
        }

        // "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors <slot>=<n>", returned and written to
        // ts3native.log (DiagLine adds "ts3fixes: "); the forced repros of docs/990 §5 read it with logRequire.
        internal static string RobustResult(string sw, int would, int fixd, int err)
        {
            int[] c = PatchCounters();
            string s = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd] + ", errors " + err + "=" + c[err];
            DiagLine(s);
            return s;
        }

        // PlaceLeakCheck mark: note both handler counts. result <runs>: throws when either event grew by the runs since the mark
        // (the leak, placeleak off), else the counts; result alone: the would/fixed/errors line; read <n>: the forced-repro verdict line. run: the pure rule with controls.
        public static object PlaceLeakCheck(string what)
        {
            string[] w = (what ?? "result").Split(' ');
            int[] c = PatchCounters();
            if (w[0] == "mark")
            {
                sPlMarkCam = PlCamCount(); sPlMarkState = PlStateCount(); sPlMarkRemoved = c[5842]; sPlMarkWould = c[26120];
                return "PlaceLeakCheck mark: camera " + sPlMarkCam + ", game state " + sPlMarkState + ", switch placeleak " + (ShortcutOn("placeleak") ? "on" : "off");
            }
            if (w[0] == "result" && w.Length == 1) return RobustResult("placeleak", 26120, 5842, 5843);
            if (w[0] == "read")
            {
                // force read (repro placeleak-force): after mark + n placements, BROKEN when either event grew by n, FIXED when
                // it did not and this arm removed handlers, else NOBUG. Never throws, so the off arm can be judged.
                int n = w.Length > 1 ? int.Parse(w[1]) : 1;
                int cam2 = PlCamCount(), st2 = PlStateCount();
                bool leak = PlLeaked(sPlMarkCam, cam2, n) || PlLeaked(sPlMarkState, st2, n);
                int removed = c[5842] - sPlMarkRemoved, would = c[26120] - sPlMarkWould;
                return "placeleak force (switch " + (ShortcutOn("placeleak") ? "on" : "off") + "): camera " + sPlMarkCam + " -> " + cam2 + ", game state " + sPlMarkState + " -> " + st2
                    + " over " + n + " placements; would +" + would + ", fixed +" + removed + ", errors " + c[5843] + "; verdict: " + (leak ? "BROKEN" : removed > 0 ? "FIXED" : "NOBUG");
            }
            if (w[0] == "run")
            {
                bool ok = PlLeaked(3, 13, 10) && !PlLeaked(3, 3, 10) && !PlLeaked(-1, 13, 10) && !PlLeaked(3, 12, 10) && !PlLeaked(3, 13, 0);
                return "PlaceLeakCheck run: rules " + (ok ? "ok" : "WRONG");
            }
            int runs = w.Length > 1 ? int.Parse(w[1]) : 1;
            int cam = PlCamCount(), st = PlStateCount();
            string s = "camera " + sPlMarkCam + " -> " + cam + ", game state " + sPlMarkState + " -> " + st + " over " + runs + " placements; removed " + c[5842] + ", errors " + c[5843]
                + ", switch placeleak " + (ShortcutOn("placeleak") ? "on" : "off");
            if (PlLeaked(sPlMarkCam, cam, runs) || PlLeaked(sPlMarkState, st, runs)) throw new InvalidOperationException("PlaceLeakCheck LEAK: " + s);
            return "PlaceLeakCheck result: no leak: " + s;
        }
    }
}
