using System;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12318: every step of Apply / ApplyTuned runs in its own try/catch (tools/setup/step-guard.ts writes it into the
    // compiled copy of Fixes.cs), so one step that throws costs its own fix and not all the ones after it.
    public static partial class Fixes
    {
        // The catch of one step: a line in the log the test tools read (agent `patches` .applied). True = throw on: a task reset
        // is EA's, not ours to swallow. Must not throw itself.
        static bool StepFailed(string step, int line, Exception e)
        {
            if (e is ResetException) return true;
            try
            {
                string s = "Fixes." + step + ": step failed (Fixes.cs line " + line + ", the later steps ran): ";
                try { s += StepText(e); } catch (Exception) { s += e.GetType().Name; }
                AppliedLog().Add(s);
            }
            catch (Exception) { }
            return false;
        }

        // "Type: message at <first frame>", then the exceptions inside it (a type initializer or an invoke hides the real one)
        static string StepText(Exception e)
        {
            string s = "";
            for (int depth = 0; e != null && depth < 4; e = e.InnerException, depth++)
            {
                string at = e.StackTrace;
                if (at != null) { at = at.Trim(); int nl = at.IndexOf('\n'); if (nl > 0) at = at.Substring(0, nl).Trim(); }
                s += (depth > 0 ? " <- " : "") + e.GetType().Name + ": " + e.Message + (string.IsNullOrEmpty(at) ? "" : " " + at);
            }
            s = s.Replace('\r', ' ').Replace('\n', ' ');
            return s.Length > 600 ? s.Substring(0, 600) : s;
        }
    }
}
