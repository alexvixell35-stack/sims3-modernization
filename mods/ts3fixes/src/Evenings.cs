using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Two things around the evening wash (docs/12272). Both ON by default. No tuning value changes, no numbers of our own.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   selfemployedwash  [115793-115795] a Sim whose job has no start time is not put into career clothes after an evening wash
    //   bathwaiting       [115796-115798] a bath the Sim chose himself ends once he is clean and work or an order waits behind it
    public static partial class Fixes
    {
        const int kEvngWash = 115793, kEvngBath = 115796;

        static void ApplyEvenings()
        {
            if (ShortcutOn("selfemployedwash"))
                Patch(typeof(Sim), "GetOutfitForClothingChange", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType() }, typeof(EvngOutfitHook), "OutfitHook", "OutfitOrig");
            if (ShortcutOn("bathwaiting"))
                Patch(typeof(Bathtub.TakeBath), "DuringBath", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(EvngBathHook), "DuringHook", "DuringOrig");
        }

        static bool EvngTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has the job no start time? EA's own test in Occupation.WakeupTime; the "no time" value is -1.
        internal static bool EvngNoStart(float start) { return start < 0f || start >= 24f; }

        // Does the bath end now? Never one the player ordered, never before the Sim is clean, only when something waits.
        internal static bool EvngEnds(bool ownChoice, bool clean, bool waits) { return ownChoice && clean && waits; }

        // Does this one count as waiting? Work, school, a ride and the player's orders all have this rank and are not a Sim's own choice.
        internal static bool EvngCounts(bool ownChoice, InteractionPriorityLevel rank) { return !ownChoice && rank >= InteractionPriorityLevel.UserDirected; }

        // ---- selfemployedwash ----------------------------------------------------------------------------------------------
        // EA asks "less than three hours until work?". Without a start time the answer counts down to 23:00.

        public class EvngOutfitHook
        {
            public bool OutfitHook(Sim.ClothesChangeReason reason, out OutfitCategories category)
            {
                bool r = OutfitOrig(reason, out category);
                if (reason != Sim.ClothesChangeReason.GettingOutOfBath || category != OutfitCategories.Career) return r;
                try
                {
                    Sim s = (Sim)(object)this;
                    Occupation job = s.CareerManager != null ? s.CareerManager.Occupation : null;
                    if (job == null || !EvngNoStart(job.StartTime)) return r;
                    // EA's two other reasons for career clothes after a wash: the butler and the Explorer role
                    if (s.Service != null && s.Service.ServiceType == ServiceType.Butler) return r;
                    if (s.SimDescription.AssignedRole != null && s.SimDescription.AssignedRole.Type == Role.RoleType.Explorer) return r;
                    if (!EvngTry("selfemployedwash", kEvngWash)) return r;
                    OutfitCategories party = s.GetPartyClothing();  // EA's next step after the question about work
                    category = party != OutfitCategories.None ? party : OutfitCategories.Everyday;
                    PatchCounters()[kEvngWash + 1]++;
                    return category != s.CurrentOutfitCategory;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvngWash + 2]++; return r; }
            }
            public bool OutfitOrig(Sim.ClothesChangeReason reason, out OutfitCategories category) { category = OutfitCategories.None; return false; }
        }

        // ---- bathwaiting ---------------------------------------------------------------------------------------------------
        // The bubble bath calls this body from its own. The scuba bath is never a Sim's own choice.

        static bool EvngWaits(Sim s, InteractionInstance now)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i != now && !i.Cancelled && EvngCounts(i.Autonomous, i.GetPriority().Level)) return true;
            return false;
        }

        public class EvngBathHook
        {
            public void DuringHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                DuringOrig(smc, loopData);
                try
                {
                    Bathtub.TakeBath bath = (Bathtub.TakeBath)(object)this;
                    if (!bath.Autonomous) return;  // stays true after EA has raised the rank
                    Sim s = bath.Actor;
                    // "clean" is EA's own test in Shower.TakeShower.DuringShower
                    bool clean = s.Motives.IsMax(s.SimDescription.IsMatureMermaid ? CommodityKind.MermaidDermalHydration : CommodityKind.Hygiene);
                    if (!clean || s.HasExitReason(ExitReason.Finished) || !EvngEnds(true, clean, EvngWaits(s, bath)) || !EvngTry("bathwaiting", kEvngBath)) return;
                    // EA gives Tranquil at every good end of a bubble bath whose Tranquil stage is the active one. That stage is not through
                    // here, so the first stage ("until clean") takes its place and the moodlet is not given for nothing.
                    IList<Stage> stages = bath.GetStages();
                    if (bath.ActiveStage is BuffTimedStage && stages != null && stages.Count > 0) bath.ActiveStage = stages[0];
                    s.AddExitReason(ExitReason.Finished);
                    PatchCounters()[kEvngBath + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEvngBath + 2]++; }
            }
            public void DuringOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }
    }
}
