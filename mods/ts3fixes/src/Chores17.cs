using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Four small bugs of the game around orders (docs/12674). All ON by default. No tuning change, nothing new in a save. Counters: would / fixed / errors.
    //   roommatefix   [121820-121822] a roommate asked to fix the broken things repairs the dishwasher, hot tub and the like too, and stops when nothing is left to repair
    //   gravepick     [121830-121832] a grave a Sim waits to mourn at is picked up at the first click, and reaches the mausoleum
    //   casequestion  [121840-121842] Beat Up / Bribe for information only on the Sim of the case, also while that Sim is out of the world
    //   spinwith      [121850-121852] Spin With is greyed out when nobody can be chosen
    public static partial class Fixes
    {
        const int kRmf = 121820, kGpk = 121830, kCsq = 121840, kSpw = 121850;
        const BindingFlags kChoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Assembly sChoGame = typeof(Opportunity).Assembly;
        static readonly Type sGpkRun = typeof(Urnstone).GetNestedType("PickUpGrave", kChoAll),
            sCsqBeat = sChoGame.GetType("Sims3.Gameplay.Opportunities.BeatUpSimForInformation+Definition", false),
            sCsqBribe = sChoGame.GetType("Sims3.Gameplay.Opportunities.BribeSimForInformation+Definition", false),
            sSpwDef = typeof(SkatingRink.SpinWith).GetNestedType("Definition", kChoAll);
        static readonly FieldInfo sRmfLong = typeof(RoommateManager).GetField("kRoommateFixObjectsDuration", kChoAll),
            sCsqBeatOp = sCsqBeat == null ? null : sCsqBeat.GetField("Opportunity", kChoAll), sCsqBribeOp = sCsqBribe == null ? null : sCsqBribe.GetField("Opportunity", kChoAll);
        static readonly FieldInfo sGpkLocked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kChoAll);
        static readonly MethodInfo sSpwList = sSpwDef == null ? null : sSpwDef.GetMethod("GetValidSimsToSpinWith", kChoAll);
        static readonly List<Type> sRmfKinds = new List<Type>();

        static void ApplyChores17()
        {
            Type[] kinds = new Type[] { typeof(Dishwasher), typeof(AllInOneBathroom), typeof(HotTubBase), typeof(WallMountedSpeaker), typeof(FortuneCookieMaker), typeof(NectarMaker), typeof(Teleporter),
                typeof(ElectroDanceSphere), typeof(TimeMachine), typeof(VendingMachine), typeof(TattooChairReal), typeof(TattooChairAdvanced), typeof(Helm) };
            string[] repairs = new string[] { "RepairDishwasher", "RepairAllInOneBathroom", "RepairHotTub", "RepairSpeaker", "Repair", "Repair", "Repair",
                "RepairEDS", "Repair", "RepairVendingMachine", "Repair", "Repair", "RepairHelm" };
            for (int i = 0; i < kinds.Length; i++)
            {
                Type run = kinds[i].GetNestedType(repairs[i], kChoAll), def = run == null ? null : run.GetNestedType("Definition", kChoAll);
                if (def == null) AppliedLog().Add("roommatefix: not found: " + kinds[i].Name + "." + repairs[i] + ".Definition");
                else sRmfKinds.Add(def);
            }
            if (sRmfLong == null) AppliedLog().Add("roommatefix: not found: RoommateManager.kRoommateFixObjectsDuration");
            else Patch(typeof(RoommateManager.FixObjectsOnLot), "Loop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(RmfHook), "LoopHook", "LoopOrig");

            if (sGpkRun == null || sGpkLocked == null) AppliedLog().Add("gravepick: not found: Urnstone.PickUpGrave or InteractionQueue.mIsHeadInteractionLocked");
            else
            {
                Patch(sGpkRun, "Run", Type.EmptyTypes, typeof(GpkHook), "RunHook", "RunOrig");
                Patch(typeof(GrimReaperSituation), "AddGraveToRandomMausoleum", new Type[] { typeof(Urnstone) }, typeof(GpkReaperHook), "AddHook", "AddOrig");
            }

            Type[] add = new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(Sim), typeof(List<InteractionObjectPair>) };
            if (sCsqBeatOp == null || sCsqBribeOp == null) AppliedLog().Add("casequestion: not found: BeatUpSimForInformation or BribeSimForInformation");
            else
            {
                Patch(sCsqBeat, "AddInteractions", add, typeof(CsqBeatHook), "AddHook", "AddOrig");
                Patch(sCsqBribe, "AddInteractions", add, typeof(CsqBribeHook), "AddHook", "AddOrig");
            }

            if (sSpwList == null) AppliedLog().Add("spinwith: not found: SkatingRink.SpinWith.Definition.GetValidSimsToSpinWith");
            else Patch(sSpwDef, "SkatableObjectTest", new Type[] { typeof(Sim), typeof(ISkatableObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(SpwHook), "TestHook", "TestOrig");
        }

        // ---- roommatefix ---------------------------------------------------------------------------------------------------
        // EA's round draws one broken object of the lot and runs the repair whose Definition carries EA's mark. Thirteen repairs lack it (at the dishwasher the
        // mark sits on the wrong class). Such a draw does nothing, and the round never says that it is over: the roommate stands there for four hours.

        static bool RmfBroken(IGameObject o) { return o.IsRepairable && o.Repairable.Broken; }

        // EA's rule: a second shock kills. EA takes that risk for its marked objects; the ones added here wait until the moodlet is gone.
        static bool RmfDeadly(Sim s, IGameObject o)
        {
            return o.Repairable.ObjectRepairableType == RepairableComponent.RepairableType.Electrical && s.BuffManager.HasElement(BuffNames.SingedElectricity)
                && !s.HasTrait(TraitNames.Handy) && !s.BuffManager.HasElement(BuffNames.InstantHandiness);
        }

        // The repair this Sim would do at the object. marked: EA's round finds it by itself.
        static InteractionInstance RmfRepair(InteractionInstance job, IGameObject o, out bool marked)
        {
            marked = false;
            Sim s = job.InstanceActor;
            InteractionInstance mine = null;
            foreach (InteractionObjectPair p in o.GetAllInteractionsForActor(s))
            {
                InteractionDefinition d = p.InteractionDefinition;
                bool ea = d is RepairableComponent.IRepairingInteractionDefinition;
                if (!ea && (mine != null || !sRmfKinds.Contains(d.GetType()) || RmfDeadly(s, o))) continue;
                InteractionInstance i = d.CreateInstance(o, s, job.GetPriority(), job.Autonomous, job.CancellableByPlayer);
                if (i == null || (!ea && !i.Test())) continue;
                if (ea) { marked = true; return i; }
                mine = i;
            }
            return mine;
        }

        // False: EA's own round is right. True with a repair: do that one. True without: nothing is left that can be repaired.
        static bool RmfPick(InteractionInstance job, Lot lot, float spent, out InteractionInstance repair)
        {
            repair = null;
            if (lot == null || spent > (float)Convert.ToDouble(sRmfLong.GetValue(null))) return false;
            List<IGameObject> broken = lot.GetObjects<IGameObject>(RmfBroken);
            if (broken.Count == 0) return false;
            List<InteractionInstance> all = new List<InteractionInstance>();
            int ea = 0;
            foreach (IGameObject o in broken)
            {
                bool marked;
                InteractionInstance i = RmfRepair(job, o, out marked);
                if (i != null) all.Add(i);
                if (marked) ea++;
            }
            if (ea == broken.Count) return false;
            if (all.Count > 0) repair = RandomUtil.GetRandomObjectFromList(all);
            return true;
        }

        public class RmfHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                Interaction<Sim, Lot> job = (Interaction<Sim, Lot>)(object)this;
                InteractionInstance repair = null;
                bool ours = false;
                int[] c = PatchCounters();
                try
                {
                    ours = RmfPick(job, job.Target, data.mLifeTime, out repair);
                    if (ours && !ShortcutOn("roommatefix")) { c[kRmf]++; ours = false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRmf + 2]++; ours = false; }
                if (!ours) { LoopOrig(smc, data); return; }
                c[kRmf + 1]++;
                if (repair == null) { job.Actor.AddExitReason(ExitReason.Finished); return; }
                // as EA's round does
                repair.ConfigureInteraction();
                repair.RunInteraction();
                job.Actor.RemoveExitReason(~ExitReason.CausesBlocking);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { } // receives RoommateManager.FixObjectsOnLot.Loop
        }

        // ---- gravepick -----------------------------------------------------------------------------------------------------
        // EA walks the grave's list of Sims with an order for it, and takes those orders back. That shortens the same list: the walk ends in an error. Here the
        // orders are taken back over a copy first; EA's walk then finds only begun ones, which stay in the list.

        // Does PurgeInteractions take an order for this grave out of the Sim's queue? Only a begun order stays: it is first (or running) and the queue is locked. IsRunning(i, true)
        // alone is not enough, it also says yes to a first order that has not begun.
        static bool GpkWaits(InteractionQueue q, Urnstone u)
        {
            bool locked = (bool)sGpkLocked.GetValue(q);
            foreach (InteractionInstance i in q.InteractionList) if (i.Target == u && !(locked && q.IsRunning(i, true))) return true;
            return false;
        }

        static void GpkClear(Urnstone u)
        {
            int[] c = PatchCounters();
            try
            {
                if (u == null || u.ReferenceList == null || u.ReferenceList.Count == 0) return;
                bool waits = false;
                List<Sim> sims = u.GetUniqueReferenceList();
                foreach (Sim s in sims) if (s != null && s.InteractionQueue != null && GpkWaits(s.InteractionQueue, u)) { waits = true; break; }
                if (!waits) return;
                if (!ShortcutOn("gravepick")) { c[kGpk]++; return; }
                foreach (Sim s in sims) if (s != null && s.InteractionQueue != null) s.InteractionQueue.PurgeInteractions(u);
                c[kGpk + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGpk + 2]++; }
        }

        public class GpkHook
        {
            public bool RunHook()
            {
                GpkClear(((Interaction<Sim, Urnstone>)(object)this).Target);
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Urnstone.PickUpGrave.Run
        }

        public static class GpkReaperHook
        {
            public static void AddHook(Urnstone urn)
            {
                // without a mausoleum EA leaves the grave and its mourners alone
                if (urn != null && urn.ReferenceList.Count > 0 && Sims3.Gameplay.Queries.GetObjects<IMausoleum>().Length > 0) GpkClear(urn);
                AddOrig(urn);
            }
            public static void AddOrig(Urnstone urn) { } // receives GrimReaperSituation.AddGraveToRandomMausoleum
        }

        // ---- casequestion --------------------------------------------------------------------------------------------------
        // A case whose Sim leaves the world has no target object until that Sim is back, only the Sim's description. EA's third action of this kind
        // (DeliverOpportunity) looks at both, these two only at the object, and take its absence for "anyone will do".

        static bool CsqAway(Opportunity o) { return o != null && o.TargetObject == null && o.TargetSimDescription != null && !o.TargetInteractionIgnoreTarget; }

        static void CsqTrim(List<InteractionObjectPair> all, int before, Type def, FieldInfo op)
        {
            int[] c = PatchCounters();
            try
            {
                if (all == null) return;
                for (int i = all.Count - 1; i >= before; i--)
                {
                    InteractionDefinition d = all[i].InteractionDefinition;
                    if (d == null || d.GetType() != def || !CsqAway((Opportunity)op.GetValue(d))) continue;
                    if (!ShortcutOn("casequestion")) { c[kCsq]++; continue; }
                    all.RemoveAt(i);
                    c[kCsq + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCsq + 2]++; }
        }

        public class CsqBeatHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                int n = results == null ? 0 : results.Count;
                AddOrig(iop, actor, target, results);
                CsqTrim(results, n, sCsqBeat, sCsqBeatOp);
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { }
        }

        public class CsqBribeHook
        {
            public void AddHook(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results)
            {
                int n = results == null ? 0 : results.Count;
                AddOrig(iop, actor, target, results);
                CsqTrim(results, n, sCsqBribe, sCsqBribeOp);
            }
            public void AddOrig(InteractionObjectPair iop, Sim actor, Sim target, List<InteractionObjectPair> results) { }
        }

        // ---- spinwith ------------------------------------------------------------------------------------------------------
        // EA's test only counts the skaters. Its list of partners leaves out occult Sims, ghosts and those still putting their skates on.

        delegate List<Sim> SpwPartners(Sim actor, ISkatableObject place);

        static bool SpwAlone(object def, Sim a, ISkatableObject place)
        {
            List<Sim> all = ((SpwPartners)Bind(typeof(SpwPartners), def, sSpwList))(a, place);
            if (all != null) foreach (Sim s in all) if (s != a) return false;
            return true;
        }

        static string SpwTip(bool female) { return Localization.LocalizeString(female, "Gameplay/Objects/Environment/SkatingRink:NeedSimToSpinWith"); }

        public class SpwHook
        {
            public bool TestHook(Sim a, ISkatableObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!TestOrig(a, target, isAutonomous, ref tip)) return false;
                int[] c = PatchCounters();
                try
                {
                    if (!SpwAlone(this, a, target)) return true;
                    if (!ShortcutOn("spinwith")) { c[kSpw]++; return true; }
                    tip = InteractionInstance.CreateTooltipCallback(SpwTip(a.IsFemale));
                    c[kSpw + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSpw + 2]++; }
                return true;
            }
            public bool TestOrig(Sim a, ISkatableObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}
