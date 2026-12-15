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
    // Numbers are statics read by FairyFix1215Check.
    public static partial class Fixes
    {
        static readonly FieldInfo sFy15Mood = typeof(FairyHouse).GetField("mSimsMood", kInstAll);
        static float[] sFy15PristineReq, sFy15PristineDem;
        static int sFy15LogFrom = -1, sFy15LogTo = -1;
        static int sFy15Swap, sFy15Restored, sFy15Stored, sFy15Dropped, sFy15Errors;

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
            catch (Exception) { sFy15Errors++; }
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
            sFy15Restored++;
        }

        public static class Fy15GiftHook
        {
            public static void SuccessHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float[] real = null;
                try
                {
                    if (Fy15On("fairygiftweights", "fairygiftweightshh", actor, target) && OccultFairy.kRequestGiftWeights != null)
                    {
                        real = OccultFairy.kRequestGiftWeights;
                        OccultFairy.kRequestGiftWeights = (float[])real.Clone();
                        sFy15Swap++;
                    }
                }
                catch (Exception) { sFy15Errors++; real = null; }
                try { SuccessOrig(actor, target, interaction, topic, i); }
                finally { if (real != null) OccultFairy.kRequestGiftWeights = real; }
            }
            public static void SuccessOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnAskForFairyGiftSuccess's original body

            public static void DemandHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float[] real = null;
                try
                {
                    if (Fy15On("fairygiftweights", "fairygiftweightshh", actor, target) && OccultFairy.kDemandGiftWeights != null)
                    {
                        real = OccultFairy.kDemandGiftWeights;
                        OccultFairy.kDemandGiftWeights = (float[])real.Clone();
                        sFy15Swap++;
                    }
                }
                catch (Exception) { sFy15Errors++; real = null; }
                try { DemandOrig(actor, target, interaction, topic, i); }
                finally { if (real != null) OccultFairy.kDemandGiftWeights = real; }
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
                try
                {
                    if (sim != null && sim.SimDescription != null && sFy15Mood != null && Fy15On("fairypartymood", "fairypartymoodhh", sim, null))
                    {
                        FairyHouse self = (FairyHouse)(object)this;
                        mood = sFy15Mood.GetValue(self) as Dictionary<ulong, int>;
                        if (mood != null)
                        {
                            id = sim.SimDescription.SimDescriptionId;
                            hadEntry = mood.TryGetValue(id, out old);
                            bool guest = self.IsFairyAtParty(sim);
                            mode = FairyFix1215Core.Undo(guest, hadEntry);
                            if (guest && sim.MoodManager != null) { mood[id] = sim.MoodManager.MoodValue; sFy15Stored++; }  // EA never stores the last guest's
                        }
                    }
                }
                catch (Exception) { sFy15Errors++; mood = null; }
                LeaveOrig(sim);
                try
                {
                    if (mood == null || mode == 0) return;
                    if (mode == 1) mood.Remove(id); else mood[id] = old;
                    sFy15Dropped++;
                }
                catch (Exception) { sFy15Errors++; }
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
        public static string FairyFix1215Check(string op)
        {
            if (op != "status") return "fairyfix1215 <status>";
            return "fairyfix1215: status hooks=" + (EpSwapCount(typeof(Fy15GiftHook)) + EpSwapCount(typeof(Fy15PartyHook))) + "/3 missed=" + Fy15Missed()
                + " swaps=" + sFy15Swap + " restored=" + sFy15Restored + " moodstored=" + sFy15Stored + " moodundone=" + sFy15Dropped + " errors=" + sFy15Errors
                + " not-found=" + (sFy15Mood == null ? "field" : "none")
                + " switches=" + (ShortcutOn("fairygiftweights") ? "1" : "0") + (ShortcutOn("fairypartymood") ? "1" : "0");
        }
    }
}
