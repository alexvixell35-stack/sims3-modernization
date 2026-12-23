using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three opportunity bugs (docs/12294), all ON by default. Nothing is completed for free, no tuning value changes. [verified, decompiled]
    //
    //   oppturninown [116353-116357] an opportunity that ends (or is refused) takes only its OWN hand-in entry off the building or computer.
    //                would / fixed / errors / entries put back after a load or import / second copies of an entry not added
    //   oppworkmoved [116358-116360] "go to work" counts at the career's current workplace. would / fixed / errors
    //   oppgiverback [116361-116364] a giver or target whose Sim object was made anew and who is already there is found again.
    //                would / target found again / giver found again / errors
    public static partial class Fixes
    {
        const int kOtxOwn = 116353, kOtxWork = 116358, kOtxGiver = 116361;
        const BindingFlags kOtxAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // Set only while EA's Cleanup of this opportunity runs (put back in finally), so it never outlives a world.
        static Opportunity sOtxEnding;

        static readonly Type sOtxPcRun = typeof(Computer).GetNestedType("UseComputerForOpportunity", kOtxAll);
        static readonly Type sOtxPcDef = sOtxPcRun == null ? null : sOtxPcRun.GetNestedType("Definition", kOtxAll);
        static readonly FieldInfo sOtxPcActor = sOtxPcDef == null ? null : sOtxPcDef.GetField("Actor", kOtxAll);
        static readonly FieldInfo sOtxPcOpp = sOtxPcDef == null ? null : sOtxPcDef.GetField("Opportunity", kOtxAll);
        static readonly FieldInfo sOtxSuspended = typeof(Opportunity).GetField("mSuspendedSim", kOtxAll);
        static readonly FieldInfo sOtxCreated = typeof(Opportunity).GetField("mSimCreatedListener", kOtxAll);

        static void ApplyOppOwn()
        {
            if (ShortcutOn("oppturninown"))
            {
                Patch(typeof(Opportunity), "Cleanup", new Type[] { typeof(bool) }, typeof(OtxEndHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(RabbitHole), "RemoveTurnInAtRabbitHoleInteractionForSim", new Type[] { typeof(Sim) }, typeof(OtxBuildingHook), "RemoveHook", "RemoveOrig");
                Patch(typeof(RabbitHole), "AddTurnInAtRabbitHoleInteractionForSim", new Type[] { typeof(Sim), typeof(Opportunity), typeof(string), typeof(float), typeof(float), typeof(float) }, typeof(OtxBuildingHook), "AddHook", "AddOrig");
                Patch(typeof(OpportunityManager), "AcceptOpportunityFromTravel", new Type[] { typeof(OpportunityHistory.OpportunityExportInfo), typeof(Opportunity) }, typeof(OtxImportHook), "AcceptHook", "AcceptOrig");
                if (sOtxPcActor == null || sOtxPcOpp == null) AppliedLog().Add("oppturninown: not found: Computer+UseComputerForOpportunity+Definition, computers are left to EA");
                else Patch(typeof(Computer), "RemoveOpportunityInteractionForSim", new Type[] { typeof(Sim) }, typeof(OtxComputerHook), "RemoveHook", "RemoveOrig");
            }
            if (ShortcutOn("oppturninown")) World.OnWorldLoadFinishedEventHandler += OtxWorldLoaded;
            if (ShortcutOn("oppworkmoved")) Patch(typeof(Career), "StartWorking", Type.EmptyTypes, typeof(OtxWorkHook), "StartHook", "StartOrig");
            if (ShortcutOn("oppgiverback"))
            {
                if (sOtxSuspended == null || sOtxCreated == null) AppliedLog().Add("oppgiverback: not found: Opportunity.mSuspendedSim or mSimCreatedListener");
                else Patch(typeof(Opportunity), "Update", Type.EmptyTypes, typeof(OtxUpdateHook), "UpdateHook", "UpdateOrig");
            }
        }

        // ---- oppturninown ----

        // An entry belongs to the ending opportunity when it holds it, or holds an older copy of it that the Sim no longer has.
        internal static bool OtxOwn(bool same, bool sameGuid, bool heldByActive) { return same || (sameGuid && !heldByActive); }

        static bool OtxIsOwn(Opportunity held, Opportunity ending)
        {
            if (held == null) return false;
            bool same = object.ReferenceEquals(held, ending), guid = held.Guid == ending.Guid;
            if (same || !guid) return same;
            OpportunityManager m = ending.Actor == null ? null : ending.Actor.OpportunityManager;
            return OtxOwn(false, true, m != null && object.ReferenceEquals(m.GetActiveOpportunity(held.OpportunityCategory), held));
        }

        internal static Opportunity OtxHeld(InteractionObjectPair p, Sim actor)
        {
            RabbitHole.TurnInAtRabbitHole.Definition d = p == null ? null : p.InteractionDefinition as RabbitHole.TurnInAtRabbitHole.Definition;
            return d == null || d.Actor != actor ? null : d.Opportunity;
        }

        static Opportunity OtxHeldPc(InteractionObjectPair p, Sim actor)
        {
            object d = p == null ? null : p.InteractionDefinition;
            return d == null || d.GetType() != sOtxPcDef || !object.ReferenceEquals(sOtxPcActor.GetValue(d), actor) ? null : sOtxPcOpp.GetValue(d) as Opportunity;
        }

        // 0 = EA's code removes the right entry (or none), 1 = EA's would take another opportunity's; `own` = what belongs to the ending one.
        static int OtxPick(GameObject at, Sim actor, bool pc, out List<InteractionObjectPair> own)
        {
            own = null;
            Opportunity end = sOtxEnding;
            if (at == null || actor == null || end == null || end.Actor != actor) return 0;
            Opportunity first = null;
            own = new List<InteractionObjectPair>();
            foreach (InteractionObjectPair p in at.Interactions)
            {
                Opportunity held = pc ? OtxHeldPc(p, actor) : OtxHeld(p, actor);
                if (held == null) continue;
                if (first == null) first = held;
                if (OtxIsOwn(held, end)) own.Add(p);
            }
            return first == null || OtxIsOwn(first, end) ? 0 : 1;
        }

        public class OtxEndHook
        {
            public void CleanupHook(bool bSuccess)
            {
                Opportunity before = sOtxEnding;
                sOtxEnding = (Opportunity)(object)this;
                try { CleanupOrig(bSuccess); }
                finally { sOtxEnding = before; }
            }
            public void CleanupOrig(bool bSuccess) { } // receives Opportunity.Cleanup
        }

        public class OtxBuildingHook
        {
            public void RemoveHook(Sim actor)
            {
                try
                {
                    RabbitHole at = (RabbitHole)(object)this;
                    List<InteractionObjectPair> own;
                    if (OtxPick(at, actor, false, out own) == 1)
                    {
                        if (ShortcutOn("oppturninown"))
                        {
                            foreach (InteractionObjectPair p in own) OtxTakeOff(at, actor, p);
                            PatchCounters()[kOtxOwn + 1]++;
                            return;
                        }
                        PatchCounters()[kOtxOwn]++;
                    }
                }
                catch (Exception) { PatchCounters()[kOtxOwn + 2]++; if (ShortcutOn("oppturninown")) return; }
                RemoveOrig(actor);
            }
            public void RemoveOrig(Sim actor) { } // receives RabbitHole.RemoveTurnInAtRabbitHoleInteractionForSim

            public void AddHook(Sim actor, Opportunity o, string interactionName, float timeToWaitInside, float startTime, float endTime)
            {
                try
                {
                    if (ShortcutOn("oppturninown") && o != null && o.Actor == actor && OtxEntries((RabbitHole)(object)this, o) > 0) { PatchCounters()[kOtxOwn + 4]++; return; }
                }
                catch (Exception) { PatchCounters()[kOtxOwn + 2]++; }
                AddOrig(actor, o, interactionName, timeToWaitInside, startTime, endTime);
            }
            public void AddOrig(Sim actor, Opportunity o, string interactionName, float timeToWaitInside, float startTime, float endTime) { } // receives RabbitHole.AddTurnInAtRabbitHoleInteractionForSim
        }

        // EA's own steps for one entry: off the building, its queued order with it, out of the autonomy map.
        static void OtxTakeOff(RabbitHole at, Sim actor, InteractionObjectPair p)
        {
            at.Interactions.Remove(p);
            if (actor.InteractionQueue != null)
                foreach (InteractionInstance i in actor.InteractionQueue.InteractionList)
                    if (i.InteractionDefinition == p.InteractionDefinition) { actor.InteractionQueue.RemoveInteractionByRef(i); break; }
            if (at.CurrentCommodityInteractionMap != null) at.CurrentCommodityInteractionMap.RemoveInteractionForObject(p);
        }

        public class OtxComputerHook
        {
            public void RemoveHook(Sim actor)
            {
                try
                {
                    Computer at = (Computer)(object)this;
                    List<InteractionObjectPair> own;
                    if (OtxPick(at, actor, true, out own) == 1)
                    {
                        if (ShortcutOn("oppturninown"))
                        {
                            foreach (InteractionObjectPair p in own)
                            {
                                at.Interactions.Remove(p);
                                if (at.CurrentCommodityInteractionMap != null) at.CurrentCommodityInteractionMap.RemoveInteractionForObject(p);
                            }
                            PatchCounters()[kOtxOwn + 1]++;
                            return;
                        }
                        PatchCounters()[kOtxOwn]++;
                    }
                }
                catch (Exception) { PatchCounters()[kOtxOwn + 2]++; if (ShortcutOn("oppturninown")) return; }
                RemoveOrig(actor);
            }
            public void RemoveOrig(Sim actor) { } // receives Computer.RemoveOpportunityInteractionForSim
        }

        // EA's import after a trip never makes the entry. EA's world start list names OpportunityManager.PostLoadFixup, which makes it for whoever is
        // imported before it; later imports and those in a running world (free vacation, SimPort) have no such step. AddHook keeps the entry single.
        public class OtxImportHook
        {
            public void AcceptHook(OpportunityHistory.OpportunityExportInfo exportInfo, Opportunity toAdd)
            {
                AcceptOrig(exportInfo, toAdd);
                if (!ShortcutOn("oppturninown")) return;
                try { if (OtxPutBack((OpportunityManager)(object)this, toAdd, false)) PatchCounters()[kOtxOwn + 3]++; }
                catch (Exception) { PatchCounters()[kOtxOwn + 2]++; }
            }
            public void AcceptOrig(OpportunityHistory.OpportunityExportInfo exportInfo, Opportunity toAdd) { } // receives OpportunityManager.AcceptOpportunityFromTravel
        }

        // An accepted opportunity that is to be handed in at a building and has no entry there gets it (EA makes the entry when it is accepted; whether
        // it can be used yet is for EA's own test of the entry). false = nothing missing. Pets only in the pass: their entry has no guard against a second one.
        internal static bool OtxPutBack(OpportunityManager m, Opportunity op, bool pets)
        {
            if (m == null || op == null || op.Actor == null || !object.ReferenceEquals(m.GetActiveOpportunity(op.OpportunityCategory), op)) return false;
            bool pet = op.TargetType == OpportunityTargetTypes.RabbitHoleWithUserChosenPet;
            if (op.TargetType != OpportunityTargetTypes.RabbitHole && op.TargetType != OpportunityTargetTypes.RabbitHoleForGig && !(pet && pets)) return false;
            RabbitHole at = op.TargetObject as RabbitHole;
            if (at == null || at.HasBeenDestroyed || string.IsNullOrEmpty(op.TargetInteractionName)) return false;
            int before = OtxEntries(at, op);
            if (before > 0) return false;
            m.SetupInteractions(op);
            return OtxEntries(at, op) > before;
        }

        // How many entries the building has for this opportunity (used by the forced repro too).
        internal static int OtxEntries(RabbitHole at, Opportunity op)
        {
            int n = 0;
            if (at == null || op == null) return 0;
            foreach (InteractionObjectPair p in at.Interactions)
            {
                if (object.ReferenceEquals(OtxHeld(p, op.Actor), op)) { n++; continue; }
                RabbitHole.VisitRabbitHoleWithPet.Definition d = p.InteractionDefinition as RabbitHole.VisitRabbitHoleWithPet.Definition;
                if (d != null && object.ReferenceEquals(d.Opportunity, op)) n++;
            }
            return n;
        }

        // Once per world load, one Sim minute after it (EA's own PostLoadFixup and imports are through by then). The alarm is never saved.
        static void OtxWorldLoaded(object sender, EventArgs e)
        {
            sOtxEnding = null;
            if (!ShortcutOn("oppturninown")) return;
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, OtxPass, "ts3fixes oppturninown entries", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kOtxOwn + 2]++; }
        }

        static void OtxPass()
        {
            if (!ShortcutOn("oppturninown")) return;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.HasBeenDestroyed || s.OpportunityManager == null || !s.HasOpportunity()) continue;
                foreach (Opportunity op in new List<Opportunity>(s.OpportunityManager.List))
                    try { if (OtxPutBack(s.OpportunityManager, op, true)) PatchCounters()[kOtxOwn + 3]++; }
                    catch (Exception) { PatchCounters()[kOtxOwn + 2]++; }
            }
        }

        // ---- oppworkmoved ----

        // A listener for "went to work" that waits for a building which is no longer the workplace.
        internal static bool OtxMoved(bool completed, bool wentToWork, bool waitsForBuilding, bool sameBuilding) { return !completed && wentToWork && waitsForBuilding && !sameBuilding; }

        static void OtxWorkplace(Career c)
        {
            SimDescription d = c == null ? null : c.OwnerDescription;
            Sim s = d == null ? null : d.CreatedSim;
            RabbitHole now = c == null || c.CareerLoc == null ? null : c.CareerLoc.Owner;
            if (s == null || now == null || s.OpportunityManager == null || s.CareerManager == null) return;
            // EA's own choice of the workplace (OpportunityManager.GetTargetForEvent): school up to teen, the job from young adult on
            Occupation mine = d.TeenOrBelow ? (Occupation)s.School : s.Occupation;
            if (!object.ReferenceEquals(mine, c)) return;
            foreach (Opportunity op in s.OpportunityManager.List)
            {
                foreach (object l in op.GetEventListeners()) OtxPoint(l as EventListener, now);
                OtxPoint(op.CompletionListener, now);
            }
        }

        static void OtxPoint(EventListener l, RabbitHole now)
        {
            if (l == null || !OtxMoved(l.IsCompleted, l.EventId == EventTypeId.kWentToWork, l.TargetObject is RabbitHole, object.ReferenceEquals(l.TargetObject, now))) return;
            if (!ShortcutOn("oppworkmoved")) { PatchCounters()[kOtxWork]++; return; }
            l.SetTargetObject(now);
            PatchCounters()[kOtxWork + 1]++;
        }

        public class OtxWorkHook
        {
            // before EA's body: it sends kWentToWork for this shift, days worked earlier are not counted
            public void StartHook()
            {
                try { OtxWorkplace((Career)(object)this); }
                catch (Exception) { PatchCounters()[kOtxWork + 2]++; }
                StartOrig();
            }
            public void StartOrig() { } // receives Career.StartWorking
        }

        // ---- oppgiverback ----

        // The dead are left to EA (Opportunity.IsTargetDeleted ends the opportunity); a playable ghost counts as there.
        internal static bool OtxHere(bool inWorld, bool died, bool playableGhost) { return inWorld && (!died || playableGhost); }

        static Sim OtxThere(SimDescription d)
        {
            Sim s = d == null ? null : d.CreatedSim;
            return OtxHere(s != null && !s.HasBeenDestroyed, d != null && d.DeathStyle != SimDescription.DeathType.None, d != null && d.IsPlayableGhost) ? s : null;
        }

        // Only Sims in the world are asked: EA's SimDescription.Find also goes through every urn, and this runs at each update while the giver is away.
        static Sim OtxById(ulong id)
        {
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == id) return OtxThere(s.SimDescription);
            return null;
        }

        // The giver now in the world, when the object the opportunity holds is dead (or lost over a save). null = nothing to do.
        static Sim OtxGiver(Opportunity op)
        {
            Sim old = op.SourceObject as Sim;
            if (old != null) return old.HasBeenDestroyed ? OtxThere(old.SimDescription) : null;
            if (op.SourceObject != null || op.CustomSource != null || op.Actor == null || op.Actor.SimDescription == null || op.Actor.SimDescription.OpportunityHistory == null) return null;
            OpportunityHistory.OpportunityExportInfo info = op.Actor.SimDescription.OpportunityHistory.GetCurrentOpportunity(op.OpportunityCategory);
            return info == null || info.Guid != op.Guid || info.SourceSimDescriptionId == 0 ? null : OtxById(info.SourceSimDescriptionId);
        }

        static void OtxFindAgain(Opportunity op)
        {
            SimDescription waits = op.TargetObject == null ? sOtxSuspended.GetValue(op) as SimDescription : null;
            Sim target = OtxThere(waits), giver = OtxGiver(op);
            if (target == null && giver == null) return;
            if (!ShortcutOn("oppgiverback")) { PatchCounters()[kOtxGiver]++; return; }
            if (giver != null) { op.SourceObject = giver; PatchCounters()[kOtxGiver + 2]++; }
            if (target == null) return;
            EventListener l = sOtxCreated.GetValue(op) as EventListener;
            if (!op.TryResumeOpportunity(target)) return;
            if (l != null && !l.IsCompleted) EventTracker.RemoveListener(l);  // EA's own way ends this listener with ListenerAction.Remove
            PatchCounters()[kOtxGiver + 1]++;
        }

        public class OtxUpdateHook
        {
            public void UpdateHook()
            {
                try { OtxFindAgain((Opportunity)(object)this); }
                catch (Exception) { PatchCounters()[kOtxGiver + 3]++; }
                UpdateOrig();
            }
            public void UpdateOrig() { } // receives Opportunity.Update
        }
    }
}
