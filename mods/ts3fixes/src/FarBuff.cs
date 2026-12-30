using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FB = Ts3Fixes.FarBuffCore;

namespace Ts3Fixes
{
    // farsimbuffs (default off): a Sim whose timed moodlets only run down may go far. EA drops every moodlet when a Sim is destroyed
    // (Sim.Dispose) and keeps none in the description, so the remaining minutes are held in memory and put back through EA's own
    // travel path (SimDescription.TravelBuffs, not persisted, and BuffManager.LoadBuffsFromTravel) when the FS-16 record ends.
    // A moodlet whose class does something at its end, or cannot be read, still refuses the Sim (FarBuffCore.One).
    // Scope is FsExcl's own order: household, selected and unknown scope are refused before a moodlet is looked at.
    // shortcut: untimed moodlets are lost at the take, as before; carry them when a census shows they matter.
    // Counters [9324-9329]: takes the rule saves (switch off: would save) / still refused, end effect / still refused, other /
    // moodlets put back / run out while away / errors.
    public static partial class Fixes
    {
        const int kFb = 9324;
        sealed class FbRec { public BuffInstance B; public float Left, At; }
        static readonly Dictionary<ulong, List<FbRec>> sFbHeld = new Dictionary<ulong, List<FbRec>>();
        static readonly Dictionary<Type, int> sFbOver = new Dictionary<Type, int>();   // 0 plain, 1 end effect, 2 other, 4 unreadable
        static FieldInfo sFbLastTime;

        static bool FbOverrides(Type t, Type root, string name, params Type[] args)
        {
            return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public, null, args, null).DeclaringType != root;
        }

        static int FbOver(Type t, bool buff)
        {
            int r;
            if (sFbOver.TryGetValue(t, out r)) return r;
            try
            {
                if (buff)
                    r = (FbOverrides(t, typeof(Buff), "OnTimeout", typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons))
                            || FbOverrides(t, typeof(Buff), "OnRemoval", typeof(BuffManager), typeof(BuffInstance)) ? 1 : 0)
                        | (FbOverrides(t, typeof(Buff), "OnAddition", typeof(BuffManager), typeof(BuffInstance), typeof(bool))
                            || FbOverrides(t, typeof(Buff), "OnPostAddition", typeof(BuffManager), typeof(BuffInstance)) ? 2 : 0);
                else r = FbOverrides(t, typeof(BuffInstance), "OnTimeOutUpdated") || FbOverrides(t, typeof(BuffInstance), "Dispose", typeof(BuffManager)) ? 2 : 0;
            }
            catch (Exception) { r = 4; PatchCounters()[kFb + 5]++; }
            sFbOver[t] = r;
            return r;
        }

        static int FbClass(Sim s)
        {
            int worst = FB.kNone;
            if (s.BuffManager == null) return worst;
            foreach (BuffInstance b in s.BuffManager.Buffs)
            {
                if (b == null) continue;
                int o = b.mBuff == null ? 4 : FbOver(b.mBuff.GetType(), true) | FbOver(b.GetType(), false);
                // the put-back would search an auto-solve action and queue it on the Sim (BuffManager.AddBuff), also inside the save flush
                if (b.mBuff != null && b.mBuff.AttemptAutoSolve && b.mBuff.SolveCommodity != CommodityKind.None) o |= 2;
                worst = Math.Max(worst, FB.One(b.TimeoutCount, (o & 4) == 0, (o & 1) != 0, (o & 2) != 0));
            }
            return worst;
        }

        static int sFbAs = -1;   // farcensus only (read-only): the rule asked as off (0) or on (1) for one call; -1 = the switch
        static bool FbRefuse(Sim s) { return FB.Refuse(FbClass(s), sFbAs >= 0 ? sFbAs == 1 : ShortcutOn("farsimbuffs")); }

        static void FbCount(Sim s)
        {
            int c = FbClass(s);
            if (c != FB.kNone) PatchCounters()[kFb + c - 1]++;   // kCarry, kOther, kEnd
        }

        // just before the Sim goes; null = nothing to carry
        static List<FbRec> FbTake(Sim s)
        {
            if (!ShortcutOn("farsimbuffs")) return null;
            List<FbRec> l = null;
            try
            {
                if (s.BuffManager == null) return null;
                if (sFbLastTime == null) sFbLastTime = typeof(Sims3.Gameplay.Autonomy.Autonomy).GetField("mLastTime", BindingFlags.Instance | BindingFlags.NonPublic);
                float now = SimClock.ElapsedTime(TimeUnit.Minutes), last = sFbLastTime != null && s.Autonomy != null ? (float)sFbLastTime.GetValue(s.Autonomy) : 0f;
                foreach (BuffInstance b in s.BuffManager.Buffs)
                {
                    if (b == null || b.TimeoutCount <= 0f) continue;
                    FbRec r = new FbRec();
                    r.B = b; r.At = now; r.Left = FB.LeftAtTake(b.TimeoutCount, b.mTimeoutPaused, last > 0f ? now - last : 0f);
                    if (l == null) l = new List<FbRec>();
                    l.Add(r);
                }
            }
            catch (Exception) { PatchCounters()[kFb + 5]++; }
            return l;
        }

        // the description has a Sim again, by our rebuild or by any EA path
        static float sFbLogAt = -1f;
        static void FbBack(SimDescription d, List<FbRec> l)
        {
            Sim s = d != null ? d.CreatedSim : null;
            if (l == null || s == null || s.HasBeenDestroyed || s.BuffManager == null) return;
            int[] k = PatchCounters();
            try
            {
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                List<BuffInstance> back = new List<BuffInstance>();
                foreach (FbRec r in l)
                {
                    float left = FB.LeftAtBack(r.Left, now - r.At);
                    if (left <= 0f) { k[kFb + 4]++; continue; }
                    if (s.BuffManager.HasElement(r.B.Guid)) continue;   // the new Sim got it already: EA's is newer
                    r.B.mTimeoutCount = left;
                    r.B.mTimeoutPaused = false;   // whatever paused it stayed behind
                    back.Add(r.B);
                }
                if (back.Count == 0) return;
                d.TravelBuffs = back;
                s.BuffManager.LoadBuffsFromTravel(d);
                k[kFb + 3] += back.Count;
                if (FB.LogDue(now, sFbLogAt)) { sFbLogAt = now; DiagLine(FB.AppliedLine(k[kFb + 3])); }
            }
            catch (Exception) { d.TravelBuffs = null; k[kFb + 5]++; }
        }

        static void FbForget(ulong id, SimDescription d)
        {
            List<FbRec> l;
            if (!sFbHeld.TryGetValue(id, out l)) return;
            sFbHeld.Remove(id);
            FbBack(d, l);
        }

        // mutant: ["record kept after the put-back", "sFbHeld.Remove(id);", ""]
        // mutant: ["moodlet the Sim has already added again", "if (s.BuffManager.HasElement(r.B.Guid)) continue;", ""]
        // mutant: ["failed read counts as plain", "r = 4; Patch", "r = 0; Patch"]
        // mutant: ["no class counts as plain", "b.mBuff == null ? 4", "b.mBuff == null ? 0"]
        // mutant: ["auto-solve moodlet carried", "None) o |= 2;", "None) o |= 0;"]
        // mutant: ["carried with the switch off", "if (!ShortcutOn(\"farsimbuffs\")) return null;", ""]
    }
}
