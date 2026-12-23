using System;
using System.Collections.Generic;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12111: the text of an error that a fix only counted. The caller has already counted it and goes on as before; this
    // writes one line to ts3native.log (UserDiag.cs) per switch, exception type and first stack frame.
    public static partial class Fixes
    {
        static readonly Dictionary<string, int> sErrTextSeen = new Dictionary<string, int>();  // Sim thread only; bounded by ErrTextCore

        static void ErrText(string sw, Exception e)
        {
            if (e == null || e is ResetException) return;
            ErrTextLine(sw, OwnBugsCore.Brief(e.GetType().Name, e.StackTrace), e.Message);
        }

        // what: "<type> at <first frame>", also the key. A worker thread writes nothing (AutShadow.cs carries its text to AutFinish).
        static void ErrTextLine(string sw, string what, string message)
        {
            if (what == null || OnWorker()) return;
            try
            {
                if (ErrTextCore.First(sErrTextSeen, sw, what)) DiagLine(ErrTextCore.Line(sw, what, message));
            }
            catch (ResetException) { throw; }
            catch (Exception) { }  // the log line is optional, the caller's own fallback is not
        }
    }
}
