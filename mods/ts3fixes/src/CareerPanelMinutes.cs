using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The career panels (docs/11604). Two switches, both ON by default. Only the interface; nothing is saved. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   careerminutestack [103120-103122] the panel of a profession listens to the game minute once, and not at all when it is closed
    //   careerarrows      [103123-103125] the "going down" arrow is hidden with the other three
    public static partial class Fixes
    {
        const int kCpmMinute = 103120, kCpmArrow = 103123;

        const BindingFlags kCpmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CpmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CpmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CpmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CpmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sCpmActive = typeof(WindowBase).Assembly.GetType("Sims3.UI.Hud.ActiveCareerPanel"), sCpmPanel = typeof(WindowBase).Assembly.GetType("Sims3.UI.Hud.CareerPanel");  // internal classes
        static readonly FieldInfo sCpmEvent = typeof(HudModel).GetField("MinuteChanged", kCpmAll), sCpmModel = CpmField(sCpmActive, "mHudModel"), sCpmDownA = CpmField(sCpmActive, "mProgressDownArrow"), sCpmDownB = CpmField(sCpmPanel, "mProgressDownArrow");

        static FieldInfo CpmField(Type t, string name) { return t != null ? t.GetField(name, kCpmAll) : null; }

        static void ApplyCareerPanelMinutes()
        {
            if (ShortcutOn("careerminutestack") && CpmHave("careerminutestack", sCpmEvent, "HudModel.MinuteChanged") && CpmHave("careerminutestack", sCpmModel, "ActiveCareerPanel.mHudModel"))
            {
                Patch(sCpmActive, "FillInInfo", Type.EmptyTypes, typeof(CpmFillHook), "FillHook", "FillOrig");  // for careerminutestack
                Patch(sCpmActive, "OnVisibilityChange", new Type[] { typeof(WindowBase), typeof(UIVisibilityChangeEventArgs) }, typeof(CpmShowHook), "ShowHook", "ShowOrig");
                Patch(sCpmActive, "Dispose", Type.EmptyTypes, typeof(CpmEndHook), "EndHook", "EndOrig");  // for careerminutestack
            }
            if (ShortcutOn("careerarrows") && CpmHave("careerarrows", sCpmDownA, "ActiveCareerPanel.mProgressDownArrow") && CpmHave("careerarrows", sCpmDownB, "CareerPanel.mProgressDownArrow"))
            {
                Patch(sCpmActive, "ResetArrows", Type.EmptyTypes, typeof(CpmArrowHook), "ArrowHook", "ArrowOrig");  // for careerarrows
                Patch(sCpmPanel, "ResetArrows", Type.EmptyTypes, typeof(CpmArrow2Hook), "ArrowHook", "ArrowOrig");  // for careerarrows
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // How often does this panel listen too much?
        internal static int CpmTooMany(int listening, bool open) { return Math.Max(0, listening - (open ? 1 : 0)); }

        // ---- careerminutestack ------------------------------------------------------------------------------------------

        // Counts how often the panel is on the list of the game minute, and takes it off (all of them) when asked to.
        static int CpmMinutes(object panel, bool off)
        {
            object model = sCpmModel.GetValue(panel);
            Delegate all = model is HudModel ? sCpmEvent.GetValue(model) as Delegate : null;
            if (all == null) return 0;
            int n = 0;
            foreach (Delegate d in all.GetInvocationList())
                if (d.Target == panel) { n++; if (off) all = Delegate.Remove(all, d); }
            if (n > 0 && off) sCpmEvent.SetValue(model, all);
            return n;
        }

        // With the switch on the panel is taken off before EA puts it on again. Off: what EA would leave is counted.
        static int CpmClear(object panel)
        {
            try { return CpmMinutes(panel, ShortcutOn("careerminutestack")); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCpmMinute + 2]++; }
            return 0;
        }

        static void CpmAfter(object panel, int before, bool open)
        {
            try
            {
                int now = CpmMinutes(panel, false);
                if (!ShortcutOn("careerminutestack")) { if (CpmTooMany(now, open) > 0) PatchCounters()[kCpmMinute]++; }
                else if (CpmTooMany(before + (open ? 1 : 0), open) > 0) CpmDone(CpmTooMany(now, open) == 0, kCpmMinute);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCpmMinute + 2]++; }
        }

        public class CpmFillHook
        {
            public void FillHook()
            {
                int n = CpmClear(this);
                FillOrig();
                CpmAfter(this, n, true);
            }
            public void FillOrig() { }
        }

        public class CpmShowHook
        {
            public void ShowHook(WindowBase sender, UIVisibilityChangeEventArgs eventArgs)
            {
                ShowOrig(sender, eventArgs);  // takes one off when the panel is closed
                if (eventArgs == null || eventArgs.Visible) return;
                int n = CpmClear(this);
                CpmAfter(this, n, false);
            }
            public void ShowOrig(WindowBase sender, UIVisibilityChangeEventArgs eventArgs) { }
        }

        public class CpmEndHook
        {
            public void EndHook()
            {
                int n = CpmClear(this);
                CpmAfter(this, n, false);
                EndOrig();
            }
            public void EndOrig() { }
        }

        // ---- careerarrows -----------------------------------------------------------------------------------------------

        static void CpmHide(object panel, FieldInfo arrow)
        {
            try
            {
                WindowBase w = arrow.GetValue(panel) as WindowBase;
                if (w == null || !w.Visible || !CpmTry("careerarrows", kCpmArrow)) return;
                w.Visible = false;
                CpmDone(!w.Visible, kCpmArrow);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCpmArrow + 2]++; }
        }

        public class CpmArrowHook
        {
            public void ArrowHook()
            {
                ArrowOrig();
                CpmHide(this, sCpmDownA);
            }
            public void ArrowOrig() { }
        }

        public class CpmArrow2Hook
        {
            public void ArrowHook()
            {
                ArrowOrig();
                CpmHide(this, sCpmDownB);
            }
            public void ArrowOrig() { }
        }
    }
}
