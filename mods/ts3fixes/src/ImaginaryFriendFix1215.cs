using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Fixes
{
    // docs/2057, one EA imaginary friend bug, default on, with a ...hh twin on (EA bug: household Sims too).
    // Rules in ImaginaryFriendFix1215Core.cs; EA's code stays EA's, the hook wraps it. Verified against the decompile.
    //  cuddledollload  BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll.DescriptionParameter3 is mDoll.GetLocalizedName().
    //                  PrePlayWith sets mDoll, but the buff writes nothing (no ExportContent override; sibling BuffHeartBroken
    //                  exports its MissedSim), so after a load mDoll is null and the moodlet tooltip throws NullReferenceException.
    //                  The hook answers mDoll's name when set (EA's path); otherwise it looks for the ImaginaryDoll whose owner is
    //                  the Sim holding this very buff instance, remembers it with EA's own SetDoll, and returns its name; no
    //                  doll found: an empty string.
    // Counters (block 23840-23879): [23840] would (mDoll null, cuddledollload off: EA's throw), [23841] would hh (household owner,
    // cuddledollloadhh off: EA's throw), [23842] fixed (doll found, EA's SetDoll), [23843] fixed (no doll: empty string),
    // [23844] errors. The would detection is the same read-only mDoll read as the on path. Check: ImaginaryFriendFix1215Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sI15Doll = typeof(BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll).GetField("mDoll", kInstAll);
        static int sI15LogFrom = -1, sI15LogTo = -1;
        const int kI15Would = 23840, kI15WouldHh = 23841, kI15Found = 23842, kI15Empty = 23843, kI15Errors = 23844;

        static void ApplyImaginaryFriendFix1215()
        {
            sI15LogFrom = AppliedLog().Count;
            Patch(typeof(BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll), "get_DescriptionParameter3", Type.EmptyTypes, typeof(I15DollHook), "NameHook", "NameOrig");
            sI15LogTo = AppliedLog().Count;
        }

        public class I15DollHook
        {
            public object NameHook()
            {
                BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll self = (BuffCuddleTimeImaginaryDoll.BuffInstanceCuddleTimeImaginaryDoll)(object)this;
                IImaginaryDoll doll = null;
                bool need = false, done = false;
                string answer = string.Empty;
                int[] c = PatchCounters();
                try
                {
                    doll = sI15Doll == null ? null : sI15Doll.GetValue(self) as IImaginaryDoll;
                    bool lost = doll == null && sI15Doll != null;  // mDoll set: EA's path
                    if (lost && !ShortcutOn("cuddledollload")) c[kI15Would]++;  // switch off: EA's throw
                    need = lost && ShortcutOn("cuddledollload");
                    if (need)
                    {
                        SimDescription owner = null;
                        doll = I15FindDoll(self, out owner);
                        if (doll == null) { done = true; c[kI15Empty]++; }
                        else if (ShortcutOn("cuddledollloadhh") || !IsPlayerDesc(owner))
                        {
                            answer = ImaginaryFriendFix1215Core.Name(true, doll.GetLocalizedName());
                            self.SetDoll(doll);
                            done = true; c[kI15Found]++;
                        }
                        else c[kI15WouldHh]++;  // household Sim with hh off: EA's throw
                    }
                }
                catch (Exception) { c[kI15Errors]++; done = need; answer = string.Empty; }
                return done ? answer : NameOrig();  // outside the try: EA's own NullReferenceException must reach the caller
            }
            public object NameOrig() { return null; } // receives BuffInstanceCuddleTimeImaginaryDoll.get_DescriptionParameter3's original body
        }

        // the doll owned by the Sim whose BuffManager holds this very buff instance
        static IImaginaryDoll I15FindDoll(BuffInstance buff, out SimDescription owner)
        {
            owner = null;
            foreach (ImaginaryDoll d in Sims3.Gameplay.Queries.GetObjects<ImaginaryDoll>())
            {
                if (d == null) continue;
                SimDescription sd = SimDescription.Find(d.GetOwnerSimDescriptionId());
                Sim s = sd == null ? null : sd.CreatedSim;
                if (s == null || s.BuffManager == null) continue;
                if (!object.ReferenceEquals(s.BuffManager.GetElement(BuffNames.CuddleTimeImaginaryDoll), buff)) continue;
                owner = sd;
                return d;
            }
            return null;
        }

        static string I15Missed()
        {
            if (sI15LogFrom < 0 || sI15LogTo < sI15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sI15LogFrom; i < sI15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (1 on a full install), refused ones, how often the fix answered this session
        // 'result': one line "cuddledollload result (switch on|off): would 23840=, would hh 23841=, fixed 23842=, fixed empty 23843=,
        //           errors 23844=" (also to ts3native.log for the queue's logRequire)
        public static string ImaginaryFriendFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string line = "cuddledollload result (switch " + (ShortcutOn("cuddledollload") ? "on" : "off") + "): would " + kI15Would + "=" + c[kI15Would]
                    + ", would hh " + kI15WouldHh + "=" + c[kI15WouldHh] + ", fixed " + kI15Found + "=" + c[kI15Found]
                    + ", fixed empty " + kI15Empty + "=" + c[kI15Empty] + ", errors " + kI15Errors + "=" + c[kI15Errors];
                DiagLine(line);
                return line;
            }
            if (op != "status") return "imaginaryfriendfix1215 <status|result>";
            return "imaginaryfriendfix1215: status hooks=" + EpSwapCount(typeof(I15DollHook)) + "/1 missed=" + I15Missed()
                + " found=" + c[kI15Found] + " empty=" + c[kI15Empty] + " errors=" + c[kI15Errors] + " would=" + c[kI15Would] + " would_hh=" + c[kI15WouldHh]
                + " not-found=" + (sI15Doll == null ? "field" : "none")
                + " switches=" + (ShortcutOn("cuddledollload") ? "1" : "0");
        }
    }
}
