using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // motivetrigflip (tuning kMotiveTrigFlip, default ON; docs/5200).
    // [verified, decompiled Motive.UpdateMotiveBuffs] EA walks every BuffTrigger of the motive's tuning and runs each one whose
    // inclusive [start, end] holds the int motive value; there is no "first match wins". [verified, shipped motive tuning]
    // Two pairs of triggers overlap on a value where the earlier one adds a moodlet the later one removes:
    //   VampireThirst  [-100,-81] adds MadlyThirsty, [-81,-61] adds VeryThirsty and removes MadlyThirsty  (value -81)
    //   AuraPower      [-51,0] adds FairyAuraDrain, [-99,-50] adds FairyAuraCritical and removes FairyAuraDrain  (-51, -50)
    // On those values every motive update adds the moodlet (a real add: OnAddition, BuffsChanged, mood effect) and removes it
    // again in the same call. Madly Thirsty is a BuffStarving: each add removes Hungry / Very Hungry / Stuffed, queues a
    // distress idle and looks for an evil Sim to laugh. The end state is always the later trigger's.
    // Fix (code only, EA's tuning untouched): while EA's UpdateMotiveBuffs runs on such a value and the Sim does not have the
    // moodlet yet, EA's AddElement(moodlet, Origin.None) for it is skipped, because a later matching trigger removes it in the
    // same call anyway. Only when the LAST matching trigger that touches the moodlet removes it (so the add can never stick).
    // EA's end state and every other step of the method (the other triggers, custom classes, the pet / child tail) are kept.
    // Counters: [44800] would (switch off at runtime: EA's add went through and was undone), [44801] fixed (add skipped),
    // [44802] errors, [44803] calls on a conflicting value (either arm). 44804-44809 spare. Check: MotiveTrigFlipCheck.
    public static partial class Fixes
    {
        const int kMtfWould = 44800, kMtfFixed = 44801, kMtfErrors = 44802, kMtfSeen = 44803;
        static readonly int kSwMtf = SwSlot("motivetrigflip");

        // Per tuning: the (value range, moodlet) spans where an earlier trigger adds what a later matching trigger removes.
        // MotiveTuning objects live for the session (parsed once); null = no conflict in this tuning (almost all).
        sealed class MtfSpan { public int Lo, Hi; public BuffNames Buff; }
        static readonly Dictionary<MotiveTuning, MtfSpan[]> sMtfSpans = new Dictionary<MotiveTuning, MtfSpan[]>();

        // Scope of one UpdateMotiveBuffs call on a conflicting value (no yield inside: set and cleared around EA's body).
        static BuffManager sMtfBm;
        static BuffNames sMtfBuff;
        static bool sMtfSkip;

        static void ApplyMotiveTrigFlip()
        {
            if (!ShortcutOn("motivetrigflip")) return;
            if (Patch(typeof(Motive), "UpdateMotiveBuffs", new Type[] { typeof(Sim), typeof(CommodityKind), typeof(int) }, typeof(MtfHook), "BuffsHook", "BuffsOrig"))
                Patch(typeof(BuffManager), "AddElement", new Type[] { typeof(BuffNames), typeof(Origin) }, typeof(MtfAddHook), "AddHook", "AddOrig");
        }

        // Pure: does EA's inclusive trigger test (floats, either order) hold v?
        internal static bool MtfIn(float start, float end, int v)
        {
            return v <= Math.Max(start, end) && v >= Math.Min(start, end);
        }

        // Pure: the int values both [s1,e1] and [s2,e2] hold, as lo..hi (lo > hi = none).
        internal static void MtfOverlap(float s1, float e1, float s2, float e2, out int lo, out int hi)
        {
            lo = (int)Math.Ceiling(Math.Max(Math.Min(s1, e1), Math.Min(s2, e2)));
            hi = (int)Math.Floor(Math.Min(Math.Max(s1, e1), Math.Max(s2, e2)));
        }

        static MtfSpan[] MtfSpansFor(MotiveTuning t)
        {
            MtfSpan[] r;
            if (sMtfSpans.TryGetValue(t, out r)) return r;
            List<MtfSpan> found = null;
            List<MotiveTuning.MotiveBuffTrigger> trs = t.BuffTriggers;
            if (trs != null)
                for (int i = 0; i < trs.Count; i++)
                {
                    MotiveTuning.MotiveBuffTrigger a = trs[i];
                    if (a == null || a.mAddBuff == BuffNames.Undefined) continue;
                    for (int j = i + 1; j < trs.Count; j++)
                    {
                        MotiveTuning.MotiveBuffTrigger b = trs[j];
                        if (b == null || b.mRemoveBuff == null || !b.mRemoveBuff.Contains(a.mAddBuff)) continue;
                        int lo, hi;
                        MtfOverlap(a.mTriggerValueStart, a.mTriggerValueEnd, b.mTriggerValueStart, b.mTriggerValueEnd, out lo, out hi);
                        if (lo > hi) continue;
                        if (found == null) found = new List<MtfSpan>();
                        MtfSpan s = new MtfSpan();
                        s.Lo = lo; s.Hi = hi; s.Buff = a.mAddBuff;
                        found.Add(s);
                    }
                }
            r = found == null ? null : found.ToArray();
            sMtfSpans[t] = r;
            return r;
        }

        // Pure over the trigger list: on value v, is the last matching trigger that touches `buff` a removal of it? Then every
        // add of `buff` in this call is undone before the call ends.
        internal static bool MtfLastRemoves(List<MotiveTuning.MotiveBuffTrigger> trs, int v, BuffNames buff)
        {
            bool removed = false;
            foreach (MotiveTuning.MotiveBuffTrigger tr in trs)
            {
                if (tr == null || !MtfIn(tr.mTriggerValueStart, tr.mTriggerValueEnd, v)) continue;
                if (tr.mRemoveBuff != null && tr.mRemoveBuff.Contains(buff)) removed = true;
                if (tr.mAddBuff == buff) removed = false;
            }
            return removed;
        }

        // The moodlet whose add this call would undo, or Undefined. Sim lacking it at entry only (else EA adds nothing).
        static BuffNames MtfConflict(Sim sim, CommodityKind commodity, int v)
        {
            MotiveTuning t = sim.GetMotiveTuning(commodity);
            if (t == null) return BuffNames.Undefined;
            MtfSpan[] spans = MtfSpansFor(t);
            if (spans == null) return BuffNames.Undefined;
            foreach (MtfSpan s in spans)
            {
                if (v < s.Lo || v > s.Hi) continue;
                if (sim.BuffManager.HasElement(s.Buff)) continue;
                if (MtfLastRemoves(t.BuffTriggers, v, s.Buff)) return s.Buff;
            }
            return BuffNames.Undefined;
        }

        public class MtfHook
        {
            public void BuffsHook(Sim sim, CommodityKind commodity, int currentValue)
            {
                BuffNames x = BuffNames.Undefined;
                int[] c = PatchCounters();
                try
                {
                    if (sim != null && sim.BuffManager != null && sMtfBm == null) x = MtfConflict(sim, commodity, currentValue);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMtfErrors]++; x = BuffNames.Undefined; }
                if (x == BuffNames.Undefined) { BuffsOrig(sim, commodity, currentValue); return; }
                c[kMtfSeen]++;
                sMtfBm = sim.BuffManager;
                sMtfBuff = x;
                sMtfSkip = SwOn(kSwMtf);
                try { BuffsOrig(sim, commodity, currentValue); }
                finally { sMtfBm = null; sMtfBuff = BuffNames.Undefined; sMtfSkip = false; }
            }
            public void BuffsOrig(Sim sim, CommodityKind commodity, int currentValue) { } // receives Motive.UpdateMotiveBuffs's body
        }

        public class MtfAddHook
        {
            public bool AddHook(BuffNames guid, Origin origin)
            {
                if (sMtfBm != null && guid == sMtfBuff && origin == Origin.None && ReferenceEquals(sMtfBm, this))
                {
                    if (sMtfSkip) { PatchCounters()[kMtfFixed]++; return false; } // a later trigger in this call removes it again
                    PatchCounters()[kMtfWould]++;
                }
                return AddOrig(guid, origin);
            }
            public bool AddOrig(BuffNames guid, Origin origin) { return false; } // receives BuffManager.AddElement(BuffNames, Origin)'s body
        }

        // MotiveTrigFlipCheck (repro motivetrigflip-force, docs/5200):
        //   run     pure rows (EA's inclusive test, the overlap, last-trigger rule) and the live tuning scan: the conflicting
        //           spans of the VampireThirst and AuraPower tunings EA loaded (expected -81 MadlyThirsty, -51..-50 FairyAuraDrain)
        //   force   EA's Motive.UpdateMotiveBuffs on an NPC human (not selectable, not in the active household), commodity
        //           VampireThirst, value -81 (EA picks the vampire tuning for every human). The NPC's Madly / Very Thirsty
        //           moodlets are cleared first and put back as they were after. Line "motivetrigflip force (switch on|off): <sim>,
        //           seen +<s>, would +<w>, fixed +<f>, errors +<e>, end VeryThirsty <b> MadlyThirsty <b>; verdict:
        //           BROKEN|FIXED|NOBUG". BROKEN (off) = EA's add of Madly Thirsty went through and was undone (would +1);
        //           FIXED (on) = it was skipped (fixed +1). The end state is Very Thirsty, no Madly Thirsty, in both arms.
        //   result  "motivetrigflip result (switch on|off): would 44800=, fixed 44801=, errors 44802=, seen 44803=" (also to
        //           ts3native.log)
        public static object MotiveTrigFlipCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("motivetrigflip");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 44800=" + c[kMtfWould] + ", fixed 44801=" + c[kMtfFixed] + ", errors 44802=" + c[kMtfErrors] + ", seen 44803=" + c[kMtfSeen];
            if (what == "result") { string line = "motivetrigflip result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                int lo, hi, lo2, hi2;
                MtfOverlap(-100f, -81f, -81f, -61f, out lo, out hi);
                MtfOverlap(-51f, 0f, -99f, -50f, out lo2, out hi2);
                bool rows = MtfIn(-81f, -100f, -81) && !MtfIn(-81f, -61f, -82) && lo == -81 && hi == -81 && lo2 == -51 && hi2 == -50;
                string spans = MtfSpanText(CommodityKind.VampireThirst) + "; " + MtfSpanText(CommodityKind.AuraPower);
                return "motivetrigflip check " + sw + ": rows=" + rows + "; spans " + spans + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "motivetrigflip <run|force|result>";
            Sim npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                    || s.SimDescription.IsVampire || s.Motives == null || s.BuffManager == null) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                if (s.GetMotiveTuning(CommodityKind.VampireThirst) == null || s.Motives.GetMotive(CommodityKind.Hunger) == null) continue;
                npc = s;
                break;
            }
            if (npc == null) return "motivetrigflip force " + sw + ": no NPC human with the VampireThirst tuning in the world; verdict: NOBUG";
            BuffManager bm = npc.BuffManager;
            bool hadVery = bm.HasElement(BuffNames.VeryThirsty), hadMadly = bm.HasElement(BuffNames.MadlyThirsty);
            bm.RemoveElement(BuffNames.MadlyThirsty);
            bm.RemoveElement(BuffNames.VeryThirsty);
            int s0 = c[kMtfSeen], w0 = c[kMtfWould], f0 = c[kMtfFixed], e0 = c[kMtfErrors];
            // EA's method on one of the NPC's own motives: the trigger walk reads the tuning of the commodity argument
            npc.Motives.GetMotive(CommodityKind.Hunger).UpdateMotiveBuffs(npc, CommodityKind.VampireThirst, -81);
            int ds = c[kMtfSeen] - s0, dw = c[kMtfWould] - w0, df = c[kMtfFixed] - f0, de = c[kMtfErrors] - e0;
            bool endVery = bm.HasElement(BuffNames.VeryThirsty), endMadly = bm.HasElement(BuffNames.MadlyThirsty);
            if (!hadVery) bm.RemoveElement(BuffNames.VeryThirsty);
            if (!hadMadly) bm.RemoveElement(BuffNames.MadlyThirsty);
            else bm.AddElement(BuffNames.MadlyThirsty, Origin.None);
            if (hadVery && !bm.HasElement(BuffNames.VeryThirsty)) bm.AddElement(BuffNames.VeryThirsty, Origin.None);
            bool endOk = endVery && !endMadly;
            string v = de > 0 || !endOk || ds != 1 ? "NOBUG" : !on && dw == 1 && df == 0 ? "BROKEN" : on && df == 1 && dw == 0 ? "FIXED" : "NOBUG";
            return "motivetrigflip force " + sw + ": " + npc.FullName + ", seen +" + ds + ", would +" + dw + ", fixed +" + df + ", errors +" + de
                + ", end VeryThirsty " + endVery + " MadlyThirsty " + endMadly + "; verdict: " + v;
        }

        static string MtfSpanText(CommodityKind k)
        {
            MotiveTuning t = MotiveTuning.GetTuning(k);
            if (t == null) return k + " none";
            MtfSpan[] spans = MtfSpansFor(t);
            if (spans == null) return k + " no conflict";
            string r = k.ToString();
            foreach (MtfSpan s in spans) r += " " + s.Lo + ".." + s.Hi + " " + s.Buff;
            return r;
        }
    }
}
