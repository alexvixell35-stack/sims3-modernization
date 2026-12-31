using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Three ends of quests (docs/12667), each ON by default (EA bugs). No tuning change, nothing new in a save.
    // questgonefinal: after a trip EA says that a quest can't be completed because its giver or target is gone, but leaves it in the Sim's history. It is back in
    //   the panel in the next world, is tried again at every arrival, and a quest given once per household stays closed for the others. Here the entry goes as well.
    //   Only when the one that EA missed is really gone: a Sim who is alive, or one that can't be told, keeps the entry (vacimportfix, questsimspawn).
    // questchainwait: a finished step whose next step asks the player is over at once, and EA drops the next step when no window may open just then (a trip is
    //   ordered, a video is recorded, a save runs). Here the next step is kept and EA's own offer runs at the first update that may open a window. The finished step
    //   itself is not held back: a trip does not carry over that it was completed. In memory only: a trip there and back keeps it, leaving the game does not.
    //   EA's window waits, and a Sim whose waiting frames hold a class of ours can't be saved: those frames hold a number (SaveHold) or EA's own types only.
    // powercellroom: "Helping the Time Traveler" is cancelled when one of its 10 power cells finds no place, and the loop goes on: cells stay that nobody may
    //   pick up. Here it starts when at least as many were placed as the quest needs; else EA's cancel runs once, after the loop, and takes them all away.
    // The first two run from the hook of UpdateOpportunities (OppUpdateFast.cs).
    public static partial class Fixes
    {
        const int kQgf = 121610, kQcw = 121620, kPcr = 121630;  // each: would / done / errors; questchainwait also offered again / dropped / refused by the game
        const long kQcwGiveUp = 24;  // sim-hours to wait for a Sim of the finished step who is not in the world yet after a trip: our number

        // A next step that waits. Src and Tgt: the giver and target of the finished step, with what finds them again after a trip.
        class QuestStep
        {
            public Opportunity Done; public ulong SimId, SrcSim, TgtSim; public ObjectGuid SrcObj, TgtObj; public OpportunityNames Next, Last; public OpportunityCategory Slot;
            public List<OpportunityNames> Chain; public OpportunityManager.OpportunityPropagateInfo Src, Tgt; public WorldName World, Started; public long Until;
        }
        static readonly List<QuestStep> sQcwHeld = new List<QuestStep>();
        static readonly FieldInfo sPcrCount = typeof(HelpTimeTravelerOpportunity1).GetField("kNumPowerCellsDroppedWhenTimePortalBroken", kStaticAll),
            sPcrCells = typeof(PowerCell).GetField("sPowerCells", kStaticAll);

        static void ApplyQuestEnd()
        {
            World.OnWorldQuitEventHandler += delegate { if (!GameStates.IsTravelling) sQcwHeld.Clear(); };
            if (sPcrCount == null || sPcrCells == null) { AppliedLog().Add("powercellroom: not found: the number of power cells or their list (EA's code stays)"); return; }
            Patch(typeof(HelpTimeTravelerOpportunity1), "SetUpOpportunityState", Type.EmptyTypes, typeof(PcrHook), "SetHook", "SetOrig");
        }

        // ---- questgonefinal ----

        // Can what this kind of giver or target stands for be a Sim? No only for buildings and lots.
        static bool QgfPlace(OpportunityTargetTypes t)
        {
            return t == OpportunityTargetTypes.RabbitHole || t == OpportunityTargetTypes.RabbitHoleForGig || t == OpportunityTargetTypes.RabbitHoleWithUserChosenPet
                || t == OpportunityTargetTypes.OpportunityLot || t == OpportunityTargetTypes.Venue || t == OpportunityTargetTypes.VenueForGig || t == OpportunityTargetTypes.VenueForGigWithBartender;
        }

        // Does this giver or target belong to this world?
        static bool QgfHere(Opportunity.SourceOrTargetInfo at) { return at != null && at.ObjectId != ObjectGuid.InvalidObjectGuid && at.WorldId == GameUtils.GetCurrentWorld(); }

        // It belongs here: is it really gone? Looked up anew. first: for "the same as in the step before", what it was in the first step.
        static bool QgfGone(Opportunity.SourceOrTargetInfo at, OpportunityTargetTypes type, OpportunityTargetTypes first, ulong simId)
        {
            if (GlobalFunctions.ConvertGuidToObject<GameObject>(at.ObjectId) != null) return false;
            if (simId == 0) return QgfPlace(type == OpportunityTargetTypes.PreviousSource || type == OpportunityTargetTypes.PreviousTarget ? first : type);  // it may be a Sim whose number was not stored
            SimDescription d = SimDescription.Find(simId);
            if (d != null) return d.DeathStyle != SimDescription.DeathType.None;
            // A Sim who lives in another world now is only noted there; none when that world is not installed. The note of a Sim who was taken out of this world
            // (moved away in Edit Town) stays too, and one the game made only for the number has no name: neither of them is anywhere.
            MiniSimDescription away = MiniSimDescription.Find(simId);
            return away == null || away.IsDead || away.HomeWorld == GameUtils.GetCurrentWorld() || string.IsNullOrEmpty(away.FirstName);
        }

        // The one that EA missed. AddOpportunityFromTravel stops at a missing giver, so the target of such a quest was never looked up: only the giver counts.
        static bool QgfOver(Opportunity op, OpportunityHistory.OpportunityExportInfo i)
        {
            if (op.SourceObject == null && op.SourceData != null && QgfHere(op.OriginalSource) && (op.SourceData != "TimeTraveler" || GameUtils.GetCurrentWorld() != WorldName.FutureWorld))
                return QgfGone(op.OriginalSource, op.SourceType, op.OriginalSourceType, i.SourceSimDescriptionId);
            return op.TargetObject == null && QgfHere(op.OriginalTarget) && QgfGone(op.OriginalTarget, op.TargetType, op.OriginalTargetType, i.TargetSimDescriptionId);
        }

        static void QgfEnd(OpportunityManager m, List<Opportunity> gone)
        {
            if (m.Actor == null || m.Actor.SimDescription == null) return;
            OpportunityHistory hist = m.Actor.SimDescription.OpportunityHistory;
            foreach (Opportunity op in gone)
            {
                if (hist == null || op == null || m.GetActiveOpportunity(op.OpportunityCategory) != null || !hist.HasCurrentOpportunity(op.OpportunityCategory, op.Guid)) continue;
                if (!QgfOver(op, hist.GetCurrentOpportunity(op.OpportunityCategory))) continue;
                if (!ShortcutOn("questgonefinal")) { PatchCounters()[kQgf]++; continue; }
                hist.RemoveCurrentOpportunity(op.OpportunityCategory);
                PatchCounters()[kQgf + 1]++;
                OpportunityTrackerModel.FireOpportunitiesChanged();
            }
        }

        // Before EA's update. Returns the finished steps whose next step can't be offered now, as a number of SaveHold (0: none).
        static long QgfBefore(OpportunityManager m)
        {
            List<Opportunity> gone = sOufRemoved.GetValue(m) as List<Opportunity>;
            if (gone != null && gone.Count > 0) QgfEnd(m, gone);
            if (m.Count == 0 || UIUtils.IsOkayToStartModalDialog(true)) return 0;
            List<QuestStep> cut = null;
            foreach (Opportunity op in m.List)
            {
                OpportunityNames next = op.Guid == OpportunityNames.EP11_HelpingTheTimeTraveler01 ? OpportunityNames.EP11_HelpingTheTimeTraveler02 : op.SharedData.mCompletionTriggerOpportunity;
                if (next == OpportunityNames.Undefined || op.TriggerQuietly || op.SharedData.mCompletionWinChance < 100f || !op.IsComplete()) continue;  // below 100 EA rolls whether there is a next step
                Opportunity plan = OpportunityManager.GetStaticOpportunity(next);
                if (plan == null || !QcwWorldFits(m, plan)) continue;  // another world: EA would not offer it here either
                QuestStep h = new QuestStep();
                h.Done = op; h.Next = next; h.Slot = plan.OpportunityCategory; h.Last = m.GetLastOpportunity(h.Slot);
                if (cut == null) cut = new List<QuestStep>();
                cut.Add(h);
            }
            return SaveHold.Put(cut);
        }

        // ---- questchainwait ----

        static ulong QcwSim(GameObject o) { Sim s = o as Sim; return s == null || s.SimDescription == null ? 0 : s.SimDescription.SimDescriptionId; }

        // EA's own test of the world that a quest asks for (Sunset Valley stands for the home world).
        static bool QcwWorldFits(OpportunityManager m, Opportunity plan)
        {
            WorldName want = plan.TargetWorldRequired, here = GameUtils.GetCurrentWorld();
            return want == WorldName.Undefined || (want == WorldName.SunsetValley ? m.Actor.SimDescription.HomeWorld : want) == here;
        }

        // After EA's update: what it dropped is kept.
        static void QcwAfter(OpportunityManager m, long cut)
        {
            List<QuestStep> steps = SaveHold.Get<List<QuestStep>>(cut);
            if (steps == null || m.Actor == null || m.Actor.SimDescription == null) return;
            foreach (QuestStep h in steps) QcwKeep(m, h);
        }

        static void QcwKeep(OpportunityManager m, QuestStep h)
        {
            Opportunity op = h.Done;
            h.Done = null;
            if (m.HasOpportunity(op.Guid) || m.GetActiveOpportunity(h.Slot) != null || m.GetLastOpportunity(h.Slot) != h.Last) return;  // not over, or something else came
            if (!ShortcutOn("questchainwait")) { PatchCounters()[kQcw]++; return; }
            h.SimId = m.Actor.SimDescription.SimDescriptionId;
            h.Src = new OpportunityManager.OpportunityPropagateInfo(op.SourceObject, op.SourceData, op.SourceType, op.CustomSource, op.OriginalSource);  // as EA hands them on
            h.Tgt = new OpportunityManager.OpportunityPropagateInfo(op.TargetObject, op.TargetData, op.TargetType, op.CustomTarget, op.OriginalTarget);
            h.SrcSim = QcwSim(h.Src.Obj); h.TgtSim = QcwSim(h.Tgt.Obj);
            h.SrcObj = h.Src.Obj == null ? ObjectGuid.InvalidObjectGuid : h.Src.Obj.ObjectId;
            h.TgtObj = h.Tgt.Obj == null ? ObjectGuid.InvalidObjectGuid : h.Tgt.Obj.ObjectId;
            h.Chain = new List<OpportunityNames>(op.ParentOpportunities);
            h.Chain.Add(op.Guid);
            h.World = GameUtils.GetCurrentWorld();
            h.Started = op.WorldStartedIn;
            sQcwHeld.Add(h);
            PatchCounters()[kQcw + 1]++;
        }

        // The giver or target as it is now: it may have died or been deleted, and a trip makes every object anew. False: it had one, and it is not here.
        static bool QcwFind(OpportunityManager.OpportunityPropagateInfo i, ulong sim, ObjectGuid obj)
        {
            if (obj == ObjectGuid.InvalidObjectGuid) return true;
            i.Obj = null;
            GameObject now;
            if (sim != 0) { SimDescription d = SimDescription.Find(sim); now = d == null ? null : d.CreatedSim; }
            else now = GlobalFunctions.ConvertGuidToObject<GameObject>(obj);
            if (now == null || now.HasBeenDestroyed || (now is Sim && ((Sim)now).SimDescription == null)) return false;
            i.Obj = now;
            if (i.Info != null && i.Info.ObjectId == obj && now.ObjectId != obj)  // the next trip looks it up by this number
            {
                i.Info = new Opportunity.SourceOrTargetInfo();
                i.Info.ObjectId = now.ObjectId;
                i.Info.WorldId = GameUtils.GetCurrentWorld();
            }
            return true;
        }

        // What to do with a step that waits: 0 wait on, 1 offer it now, 2 drop it.
        static int QcwState(OpportunityManager m, QuestStep h)
        {
            Opportunity next = OpportunityManager.GetStaticOpportunity(h.Next);
            if (next == null) return 2;
            Opportunity.OpportunitySharedData plan = next.SharedData;
            bool needSrc = plan.mSourceType == OpportunityTargetTypes.PreviousSource || plan.mTargetType == OpportunityTargetTypes.PreviousSource;
            bool needTgt = plan.mSourceType == OpportunityTargetTypes.PreviousTarget || plan.mTargetType == OpportunityTargetTypes.PreviousTarget;
            WorldName here = GameUtils.GetCurrentWorld();
            if (here != h.World)
            {
                // Finished at home, now on a trip: wait for home. Finished on a trip, now at home: only when it needs neither that world nor anyone or anything there.
                if (here != m.Actor.SimDescription.HomeWorld || !QcwWorldFits(m, next)) return 0;
                if ((needSrc && h.SrcObj != ObjectGuid.InvalidObjectGuid) || (needTgt && h.TgtObj != ObjectGuid.InvalidObjectGuid)) return 0;
            }
            OpportunityNames last = m.GetLastOpportunity(h.Slot);
            if (m.GetActiveOpportunity(h.Slot) != null || (last != h.Last && last != OpportunityNames.Undefined)) return 2;  // a load can empty the record of the last one
            bool src = QcwFind(h.Src, h.SrcSim, h.SrcObj), tgt = QcwFind(h.Tgt, h.TgtSim, h.TgtObj);
            if ((!needSrc || src) && (!needTgt || tgt)) return 1;
            long now = SimClock.CurrentTime().Ticks;
            if (h.Until == 0) h.Until = now + SimClock.ConvertToTicks(kQcwGiveUp, TimeUnit.Hours);
            return now < h.Until ? 0 : 2;
        }

        // Takes the first step of this Sim that can be offered now off the list, as values that a waiting frame may hold. False: none.
        static bool QcwTake(OpportunityManager m, out OpportunityNames next, out OpportunityCategory slot, out OpportunityManager.OpportunityPropagateInfo src, out OpportunityManager.OpportunityPropagateInfo tgt,
            out List<OpportunityNames> chain, out WorldName started)
        {
            next = OpportunityNames.Undefined; slot = OpportunityCategory.None; src = null; tgt = null; chain = null; started = WorldName.Undefined;
            if (sQcwHeld.Count == 0 || m.Actor == null || m.Actor.SimDescription == null || !UIUtils.IsOkayToStartModalDialog(true)) return false;
            ulong id = m.Actor.SimDescription.SimDescriptionId;
            foreach (QuestStep h in sQcwHeld.ToArray())
            {
                if (h.SimId != id) continue;
                if (!ShortcutOn("questchainwait")) { sQcwHeld.Remove(h); continue; }
                int state = QcwState(m, h);
                if (state == 0) continue;
                sQcwHeld.Remove(h);
                if (state == 2) { PatchCounters()[kQcw + 4]++; continue; }
                next = h.Next; slot = h.Slot; src = h.Src; tgt = h.Tgt; chain = h.Chain;
                started = GameUtils.GetCurrentWorld() == h.World ? h.Started : GameUtils.GetCurrentWorld();
                return true;
            }
            return false;
        }

        // EA's own offer, one step per update. Its window waits: no class of ours in this frame.
        static void QcwOffer(OpportunityManager m)
        {
            OpportunityNames next; OpportunityCategory slot; OpportunityManager.OpportunityPropagateInfo src, tgt; List<OpportunityNames> chain; WorldName started;
            if (sQcwHeld.Count == 0 || !QcwTake(m, out next, out slot, out src, out tgt, out chain, out started)) return;
            Opportunity added;
            if (m.AddOpportunityNow(next, src, tgt, chain, true, out added)) added.WorldStartedIn = started;
            PatchCounters()[added != null || m.GetLastOpportunity(slot) == next ? kQcw + 3 : kQcw + 5]++;  // EA notes a step as given just before it asks
        }

        // ---- powercellroom ----

        // EA's loop without the cancel inside it. placed: right also when a cell throws.
        static void PcrPlace(ITimePortal portal, ref int placed)
        {
            portal.IsBroken = true;
            RandomObjectPlacementParams where = new RandomObjectPlacementParams(false, true);
            where.ValidTypes = TerrainType.LotTerrain;
            int want = (int)sPcrCount.GetValue(null);
            for (int i = 0; i < want; i++)
                if (GlobalFunctions.CreateObjectOnLot("powerCell", ProductVersion.EP11, null, portal.LotCurrent, where, true) is PowerCell) placed++;
            if (placed < want) PatchCounters()[kPcr + 1]++;
        }

        // Too few cells for the quest: EA's cancel, once. It takes the placed ones away too.
        static void PcrEnough(HelpTimeTravelerOpportunity1 op, int placed)
        {
            if (placed >= HelpTimeTravelerOpportunity1.kNumPowerCellsToFixTimePortal || op.Actor.OpportunityManager == null) return;
            op.Actor.OpportunityManager.CancelOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01);
        }

        public class PcrHook
        {
            public void SetHook()
            {
                HelpTimeTravelerOpportunity1 op = (HelpTimeTravelerOpportunity1)(object)this;
                ITimePortal portal = CauseEffectService.OpportunityPortal;
                if (portal == null) { SetOrig(); return; }
                if (!ShortcutOn("powercellroom"))
                {
                    SetOrig();
                    if (op.Actor.OpportunityManager != null && !op.Actor.OpportunityManager.HasOpportunity(OpportunityNames.EP11_HelpingTheTimeTraveler01)) PatchCounters()[kPcr]++;
                    return;
                }
                int placed = 0;
                try { PcrPlace(portal, ref placed); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPcr + 2]++; }
                PcrEnough(op, placed);
            }
            public void SetOrig() { } // receives HelpTimeTravelerOpportunity1.SetUpOpportunityState
        }
    }
}
