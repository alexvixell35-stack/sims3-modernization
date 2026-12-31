using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of PartyListenLoad.cs (docs/12649). Real: EA's situations with the selected Sim (autograph session, vaccination session, free clinic,
    // slumber party without guests) and EA's event tracker. Forced: listener and cancel entries are taken out as a load does, then the step that runs at load,
    // twice. Every situation ends in the same command.
    public static partial class Fixes
    {
        static bool PtlHas(GameObject o)
        {
            foreach (InteractionObjectPair p in o.Interactions)
                if (p.InteractionDefinition != null && p.InteractionDefinition.GetType() == Sim.CancelAutographSession.Singleton.GetType()) return true;
            return false;
        }

        // "ok" fresh, then the count after the load step (0 = dead, 1 = added once), then whether an ended one stays out.
        static string PtlOne(string name, Situation s, Sim me, RabbitHole hole, ref int dead, ref int alive, ref int wrong)
        {
            if (s.SituationExited) return name + ": ended at once; ";
            EventListener l = PtlOf(s);
            bool fresh = l != null && EventTracker.ContainsListener(l), entries = false;
            int n = 0;
            try
            {
                if (l != null) EventTracker.RemoveListener(l);
                if (hole != null) { hole.RemoveInteractionByType(Sim.CancelAutographSession.Singleton); me.RemoveInteractionByType(Sim.CancelAutographSession.Singleton); }
                PtlLoaded(null, null);
                PtlLoaded(null, null);
                if (hole != null) entries = PtlHas(hole) && PtlHas(me);
                while (l != null && n < 5 && EventTracker.ContainsListener(l)) { EventTracker.RemoveListener(l); n++; }
                if (n > 0) EventTracker.AddListener(l);
                if (hole != null && n > 0)
                {
                    // the listener is there already (another fix was first): the entries come back all the same
                    hole.RemoveInteractionByType(Sim.CancelAutographSession.Singleton); me.RemoveInteractionByType(Sim.CancelAutographSession.Singleton);
                    PtlLoaded(null, null);
                    entries = entries && PtlHas(hole) && PtlHas(me);
                }
            }
            finally { s.Exit(); }
            PtlLoaded(null, null);
            bool ended = l == null || !EventTracker.ContainsListener(l);
            if (!fresh || !ended || n > 1 || (hole != null && entries != (n == 1))) wrong++;
            else if (n == 0) dead++;
            else alive++;
            return name + ": fresh " + fresh + ", after load " + n + (hole != null ? ", cancel entries " + entries : "") + ", ended stays out " + ended + "; ";
        }

        static string PtlForce(Sim me, string what)
        {
            int dead = 0, alive = 0, wrong = 0;
            string line = "";
            try
            {
                if (what == "party")
                    line = PtlOne("slumber", new SlumberParty(me.LotHome, me, new List<SimDescription>(), OutfitCategories.Everyday, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, 20f)), me, null, ref dead, ref alive, ref wrong);
                else
                {
                    RabbitHole hole = null;
                    foreach (RabbitHole r in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) if (r.LotCurrent != null && r.LotCurrent.IsCommunityLot) { hole = r; break; }
                    if (hole == null) return "no building; verdict: SETUP";
                    if (what == "go")
                    {
                        World.FindGoodLocationParams spot = new World.FindGoodLocationParams(hole.Position);
                        me.InteractionQueue.CancelAllInteractions();
                        return "put beside the building: " + GlobalFunctions.PlaceAtGoodLocation(me, spot, false);
                    }
                    if (what == "star")
                    {
                        // from another lot the game sends the star on a trip first, and the session can end in the same step
                        if (me.LotCurrent != hole.LotCurrent) return "the star is not on the building's lot; verdict: SETUP";
                        int bring = AutographSessionSituation.NumSimsToInitiallyBring;
                        AutographSessionSituation.NumSimsToInitiallyBring = 0;
                        try { line = PtlOne("autographs", AutographSessionSituation.Create(me, hole), me, hole, ref dead, ref alive, ref wrong); }
                        finally { AutographSessionSituation.NumSimsToInitiallyBring = bring; }
                    }
                    else
                    {
                        // on the lot she stands on: elsewhere the game cancels the second action of the queue first, which throws when there is none (cancelindexguard, #1553)
                        FieldInfo v = typeof(VaccinationSessionSituation).GetField("kNumSimsToInitiallyBring", BindingFlags.Static | BindingFlags.NonPublic), f = typeof(FreeClinicSessionSituation).GetField("kFreeClinicNumSimsToInitiallyBring", BindingFlags.Static | BindingFlags.NonPublic);
                        if (v == null || f == null || me.LotCurrent == null) return "a field or the lot is missing; verdict: SETUP";
                        object vOld = v.GetValue(null), fOld = f.GetValue(null);
                        try
                        {
                            v.SetValue(null, 0);
                            f.SetValue(null, 0);
                            line = PtlOne("vaccination", VaccinationSessionSituation.Create(me, me.LotCurrent), me, null, ref dead, ref alive, ref wrong);
                            line += PtlOne("clinic", FreeClinicSessionSituation.Create(me, me.LotCurrent), me, null, ref dead, ref alive, ref wrong);
                        }
                        finally { v.SetValue(null, vOld); f.SetValue(null, fOld); }
                    }
                }
            }
            finally { me.InteractionQueue.CancelAllInteractions(); }
            return line + "verdict: " + (wrong > 0 || dead + alive == 0 ? "WRONG" : alive == 0 ? "BROKEN" : dead == 0 ? "FIXED" : "WRONG");
        }

        public static object PartyListenLoadCheck(string what)
        {
            string line = "partylistenload " + what + " (switch " + (ShortcutOn("partylistenload") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kPtlWould + "=" + (c[kPtlWould] > 0 ? 1 : 0) + ", done " + (kPtlWould + 1) + "=" + (c[kPtlWould + 1] > 0 ? 1 : 0) + ", errors " + (kPtlWould + 2) + "=" + c[kPtlWould + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    if (what == "star") for (int i = 0; i < 4; i++) c[kPtlWould + i] = 0;
                    line += PtlForce(me, what);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
