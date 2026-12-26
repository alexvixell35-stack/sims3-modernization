using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // docs/2059, two EA fairy bugs, default on, each with a ...hh twin on (EA bugs: household Sims too).
    // Rules in FairyFix1215Core.cs; EA's code stays EA's, the hooks wrap it. Verified against the decompile.
    //  fairygiftweights SocialCallback.OnAskForFairyGiftSuccess / ...DemandFailure take the static tunable arrays
    //                   OccultFairy.kRequestGiftWeights / kDemandGiftWeights and write 0 into them for level gates, so one ask of a
    //                   low-level fairy zeroes Golden Toad / Inner Beauty for the whole session. Each callback runs on a clone of the
    //                   array (the static field swapped for the call, put back in a finally). The first Apply of the process keeps
    //                   a pristine copy; later Applies (world loads) write it back when the live array differs.
    //  fairypartymood   FairyHouse.LeaveParty stores the leaving Sim's mood in mSimsMood in the else branch even when it was no guest
    //                   (any fairy leaving by FairyHousePosture.OnExitPosture), and the last guest's mood is never stored before
    //                   PartyWasGreat averages. Pre: a guest's mood is stored first. Post: the entry EA added for a non-guest goes.
    // Counters (PatchCounters, block 23880-23919): giftweights [23880] would (switch off: EA changed the static weights),
    // [23881] fixed (callback run on a clone), [23882] fixed (zeroed weights put back at load), [23883] errors; partymood [23884] would
    // (switch off: a non-guest leaving, EA stores its mood), [23885] fixed (guest's mood stored first), [23886] fixed (non-guest's entry
    // undone), [23887] errors. The off-path detection is read-only (a 3-float copy / a list lookup) and runs on and off alike.
    // FairyFix1215Check: status / result.
    public static partial class Fixes
    {
        static readonly FieldInfo sFy15Mood = typeof(FairyHouse).GetField("mSimsMood", kInstAll);
        static float[] sFy15PristineReq, sFy15PristineDem;
        static int sFy15LogFrom = -1, sFy15LogTo = -1;
        const int kFy15GWould = 23880, kFy15GSwap = 23881, kFy15GRestored = 23882, kFy15GErr = 23883;
        const int kFy15PWould = 23884, kFy15PStored = 23885, kFy15PDropped = 23886, kFy15PErr = 23887;

        static bool Fy15On(string sw, string hh, Sim a, Sim b)
        {
            if (!ShortcutOn(sw)) return false;
            return ShortcutOn(hh) || !((a != null && IsPlayerDesc(a.SimDescription)) || (b != null && IsPlayerDesc(b.SimDescription)));
        }

        static void ApplyFairyFix1215()
        {
            sFy15LogFrom = AppliedLog().Count;
            try
            {
                if (sFy15PristineReq == null && OccultFairy.kRequestGiftWeights != null) sFy15PristineReq = (float[])OccultFairy.kRequestGiftWeights.Clone();
                if (sFy15PristineDem == null && OccultFairy.kDemandGiftWeights != null) sFy15PristineDem = (float[])OccultFairy.kDemandGiftWeights.Clone();
                Fy15Repair(OccultFairy.kRequestGiftWeights, sFy15PristineReq);
                Fy15Repair(OccultFairy.kDemandGiftWeights, sFy15PristineDem);
            }
            catch (Exception) { PatchCounters()[kFy15GErr]++; }
            Patch(typeof(SocialCallback), "OnAskForFairyGiftSuccess", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(Fy15GiftHook), "SuccessHook", "SuccessOrig");
            Patch(typeof(SocialCallback), "OnAskForFairyGiftDemandFailure", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(Fy15GiftHook), "DemandHook", "DemandOrig");
            Patch(typeof(FairyHouse), "LeaveParty", new Type[] { typeof(Sim) }, typeof(Fy15PartyHook), "LeaveHook", "LeaveOrig");
            sFy15LogTo = AppliedLog().Count;
        }

        // a zero written earlier this session (switch was off): put the load-time values back
        static void Fy15Repair(float[] live, float[] pristine)
        {
            if (!ShortcutOn("fairygiftweights") || !FairyFix1215Core.Differs(live, pristine)) return;
            Array.Copy(pristine, live, live.Length);
            PatchCounters()[kFy15GRestored]++;
        }

        public static class Fy15GiftHook
        {
            public static void SuccessHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                int[] c = PatchCounters();
                float[] real = null, seen = null;
                try
                {
                    if (OccultFairy.kRequestGiftWeights != null)
                    {
                        if (!Fy15On("fairygiftweights", "fairygiftweightshh", actor, target)) seen = (float[])OccultFairy.kRequestGiftWeights.Clone(); // off: EA's write is only counted
                        else
                        {
                            real = OccultFairy.kRequestGiftWeights;
                            OccultFairy.kRequestGiftWeights = (float[])real.Clone();
                            c[kFy15GSwap]++;
                        }
                    }
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { c[kFy15GErr]++; real = null; seen = null; }
                try { SuccessOrig(actor, target, interaction, topic, i); }
                finally
                {
                    if (real != null) OccultFairy.kRequestGiftWeights = real;
                    if (seen != null && FairyFix1215Core.Differs(OccultFairy.kRequestGiftWeights, seen)) c[kFy15GWould]++;
                }
            }
            public static void SuccessOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnAskForFairyGiftSuccess's original body

            public static void DemandHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                int[] c = PatchCounters();
                float[] real = null, seen = null;
                try
                {
                    if (OccultFairy.kDemandGiftWeights != null)
                    {
                        if (!Fy15On("fairygiftweights", "fairygiftweightshh", actor, target)) seen = (float[])OccultFairy.kDemandGiftWeights.Clone(); // off: EA's write is only counted
                        else
                        {
                            real = OccultFairy.kDemandGiftWeights;
                            OccultFairy.kDemandGiftWeights = (float[])real.Clone();
                            c[kFy15GSwap]++;
                        }
                    }
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { c[kFy15GErr]++; real = null; seen = null; }
                try { DemandOrig(actor, target, interaction, topic, i); }
                finally
                {
                    if (real != null) OccultFairy.kDemandGiftWeights = real;
                    if (seen != null && FairyFix1215Core.Differs(OccultFairy.kDemandGiftWeights, seen)) c[kFy15GWould]++;
                }
            }
            public static void DemandOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnAskForFairyGiftDemandFailure's original body
        }

        public class Fy15PartyHook
        {
            public void LeaveHook(Sim sim)
            {
                Dictionary<ulong, int> mood = null;
                ulong id = 0;
                int old = 0, mode = 0;
                bool hadEntry = false;
                int[] c = PatchCounters();
                try
                {
                    if (sim != null && sim.SimDescription != null && sFy15Mood != null)
                    {
                        FairyHouse self = (FairyHouse)(object)this;
                        bool guest = self.IsFairyAtParty(sim);
                        if (!Fy15On("fairypartymood", "fairypartymoodhh", sim, null)) { if (!guest) c[kFy15PWould]++; } // off: EA stores a non-guest's mood
                        else
                        {
                            mood = sFy15Mood.GetValue(self) as Dictionary<ulong, int>;
                            if (mood != null)
                            {
                                id = sim.SimDescription.SimDescriptionId;
                                hadEntry = mood.TryGetValue(id, out old);
                                mode = FairyFix1215Core.Undo(guest, hadEntry);
                                if (guest && sim.MoodManager != null) { mood[id] = sim.MoodManager.MoodValue; c[kFy15PStored]++; }  // EA never stores the last guest's
                            }
                        }
                    }
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { c[kFy15PErr]++; mood = null; }
                LeaveOrig(sim);
                try
                {
                    if (mood == null || mode == 0) return;
                    if (mode == 1) mood.Remove(id); else mood[id] = old;
                    c[kFy15PDropped]++;
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception) { c[kFy15PErr]++; }
            }
            public void LeaveOrig(Sim sim) { } // receives FairyHouse.LeaveParty's original body
        }

        static string Fy15Missed()
        {
            if (sFy15LogFrom < 0 || sFy15LogTo < sFy15LogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sFy15LogFrom; i < sFy15LogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often each fix changed EA's result this session
        // 'result': two lines (also to ts3native.log), one per switch:
        //   "fairygiftweights result (switch on|off): would 23880=, fixed 23881=, restored 23882=, errors 23883="
        //   "fairypartymood result (switch on|off): would 23884=, fixed 23885=, fixed undone 23886=, errors 23887="
        public static string FairyFix1215Check(string op)
        {
            int[] c = PatchCounters();
            if (op == "result")
            {
                string g = "fairygiftweights result (switch " + (ShortcutOn("fairygiftweights") ? "on" : "off") + "): would 23880=" + c[kFy15GWould]
                    + ", fixed 23881=" + c[kFy15GSwap] + ", restored 23882=" + c[kFy15GRestored] + ", errors 23883=" + c[kFy15GErr];
                string m = "fairypartymood result (switch " + (ShortcutOn("fairypartymood") ? "on" : "off") + "): would 23884=" + c[kFy15PWould]
                    + ", fixed 23885=" + c[kFy15PStored] + ", fixed undone 23886=" + c[kFy15PDropped] + ", errors 23887=" + c[kFy15PErr];
                DiagLine(g);
                DiagLine(m);
                return g + "\n" + m;
            }
            if (op != "status") return "fairyfix1215 <status|result>";
            return "fairyfix1215: status hooks=" + (EpSwapCount(typeof(Fy15GiftHook)) + EpSwapCount(typeof(Fy15PartyHook))) + "/3 missed=" + Fy15Missed()
                + " swaps=" + c[kFy15GSwap] + " restored=" + c[kFy15GRestored] + " moodstored=" + c[kFy15PStored] + " moodundone=" + c[kFy15PDropped] + " errors=" + (c[kFy15GErr] + c[kFy15PErr])
                + " not-found=" + (sFy15Mood == null ? "field" : "none")
                + " switches=" + (ShortcutOn("fairygiftweights") ? "1" : "0") + (ShortcutOn("fairypartymood") ? "1" : "0");
        }
    }
}
