using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of Chores17.cs (docs/12674). "make" puts one or two women of our own beside the selected Sim, "force" comes some seconds later, "clean" takes
    // everything away. Test game only, never saved.
    //   roommatefix   force: a broken dishwasher and EA's own job "fix the broken things" for the woman. look: repaired and job over, or half an hour spent standing there.
    //   gravepick     EA's pick-up and EA's mausoleum step on graves of our own, with EA's Mourn waiting in the woman's queue, first and second (nothing runs within the step).
    //   casequestion  EA's own step that suspends a case, then EA's lists of actions on the other woman. Forced: the case and the trait, for this step.
    //   spinwith      EA's menu test on a bought rink. Forced: the two skaters, for this step.
    public static partial class Fixes
    {
        delegate bool ChoRun();
        delegate bool SpwTest(Sim a, ISkatableObject place, bool autonomous, ref GreyedOutTooltipCallback tip);
        static readonly List<Sim> sChoSims = new List<Sim>();
        static readonly List<GameObject> sChoThings = new List<GameObject>();
        static InteractionInstance sRmfJob;
        static Dishwasher sRmfObject;
        static DateAndTime sRmfSince;

        static bool ChoWoman(Sim near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return false;
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(near.Position);
            if (s == null) return false;
            sChoSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            ChoSpot(s, near.Position);
            return true;
        }

        static void ChoSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) return;
            o.SetPosition(pos);
            o.SetForward(fwd);
        }

        static string ChoClean()
        {
            int n = 0, bad = 0;
            foreach (GameObject g in sChoThings)
                try { if (!g.HasBeenDestroyed) g.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sChoSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            if (sRmfObject != null && !sRmfObject.HasBeenDestroyed && sRmfObject.Repairable.Broken) sRmfObject.Repairable.ForceRepaired(null);
            sRmfObject = null;
            sRmfJob = null;
            sChoThings.Clear();
            sChoSims.Clear();
            return "test Sims and things taken away, failed " + bad;
        }

        static InteractionInstance ChoOrder(Type run, IGameObject target, Sim s)
        {
            return ((InteractionDefinition)run.GetField("Singleton", kChoAll).GetValue(null)).CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // ---- roommatefix ---------------------------------------------------------------------------------------------------

        static string RmfForce(Sim me)
        {
            Sim her = sChoSims[0];
            Dishwasher[] all = me.LotHome.GetObjects<Dishwasher>();
            int other = me.LotHome.GetObjects<IGameObject>(RmfBroken).Count;
            if (all.Length == 0 || other > 0) return "dishwashers " + all.Length + ", broken things at home " + other + "; verdict: SETUP";
            sRmfObject = all[all.Length - 1];
            her.TraitManager.RemoveAllElements();  // a full list refuses the trait without a word
            her.TraitManager.AddElement(TraitNames.Handy);  // no shocks, which are drawn by lot and can kill
            if (!her.HasTrait(TraitNames.Handy)) return "the test Sim did not get the Handy trait; verdict: SETUP";
            sRmfObject.Repairable.BreakObject(null, false);
            typeof(RepairableComponent).GetField("mRepairPercentageRemaining", kInstAll).SetValue(sRmfObject.Repairable, 0.2f);  // four fifths done, so that it is quick
            ChoSpot(her, sRmfObject.Position);
            sRmfJob = RoommateManager.FixObjectsOnLot.Singleton.CreateInstance(me.LotHome, her, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
            sRmfSince = SimClock.CurrentTime();
            bool taken = her.InteractionQueue.Add(sRmfJob);
            return "dishwasher broken " + sRmfObject.Repairable.Broken + ", job taken " + taken + (taken ? "" : "; verdict: SETUP");
        }

        static string RmfLook(Sim me)
        {
            if (sRmfJob == null || sRmfObject == null || sRmfObject.HasBeenDestroyed) return "no job was given; verdict: SETUP";
            Sim her = sChoSims[0];
            if (her.HasBeenDestroyed)  // she has no home: when the job is over the game sends her away. A death would leave the dishwasher broken
            {
                bool still = sRmfObject.Repairable.Broken;
                return "dishwasher repaired " + !still + ", the test Sim has left since; verdict: " + (still ? "WRONG" : "FIXED");
            }
            bool broken = sRmfObject.Repairable.Broken, on = her.InteractionQueue.HasInteraction(sRmfJob);
            float minutes = SimClock.ElapsedTime(TimeUnit.Minutes, sRmfSince);
            InteractionInstance now = her.InteractionQueue.RunningInteraction;
            string line = "dishwasher repaired " + !broken + ", job over " + !on + "; ";
            if (!on) return line + "verdict: " + (broken ? "WRONG" : "FIXED");
            if (broken && now == sRmfJob && minutes >= 30f) return line + "standing there for half an hour; verdict: BROKEN";
            return line + "after " + (int)minutes + " minutes doing " + (now == null ? "nothing" : now.GetType().Name) + "; verdict: SETUP";
        }

        // ---- gravepick -----------------------------------------------------------------------------------------------------

        static Urnstone GpkGrave(Sim me)
        {
            Urnstone u = Urnstone.CreateGrave(SimDescription.DeathType.OldAge);
            if (u == null) return null;
            sChoThings.Add(u);
            ChoSpot(u, me.Position);
            u.AddToWorld();
            return u;
        }

        // Gives the order. True when it waits: first in her queue and not begun, or behind another order.
        static bool GpkMourn(Sim her, Urnstone u, bool first)
        {
            InteractionInstance mourn = ChoOrder(typeof(Urnstone).GetNestedType("Mourn", kChoAll), u, her);
            return her.InteractionQueue.Add(mourn) && u.ReferenceList.Contains(her) && her.CurrentInteraction == null && first == (her.InteractionQueue.GetHeadInteraction() == mourn);
        }

        static string GpkPick(Sim me, Urnstone u, out bool there)
        {
            string error = "no error";
            InteractionInstance pick = ChoOrder(sGpkRun, u, me);
            bool offered = pick.Test();
            try { ((ChoRun)Bind(typeof(ChoRun), pick, sGpkRun.GetMethod("Run", kInstAll)))(); } catch (ResetException) { throw; } catch (Exception ex) { error = ex.GetType().Name; }
            there = me.Inventory.Contains(u);
            string line = "offered " + offered + ", in the pocket " + there + " (" + error + ")";
            if (there) me.Inventory.TryToRemove(u);
            return line;
        }

        static string GpkForce(Sim me)
        {
            Sim her = sChoSims[0];
            IMausoleum[] houses = Sims3.Gameplay.Queries.GetObjects<IMausoleum>();
            Urnstone plain = GpkGrave(me), mourned = GpkGrave(me), second = GpkGrave(me), town = GpkGrave(me);
            bool made = plain != null && mourned != null && second != null && town != null;
            if (houses.Length == 0 || !made) return "mausoleums " + houses.Length + ", graves made " + made + "; verdict: SETUP";
            bool easy, hard, behind, home = false;
            string line = "nobody waits: " + GpkPick(me, plain, out easy);
            bool waits = GpkMourn(her, mourned, true);
            line += "; a mourner's first order waits " + waits + ": " + GpkPick(me, mourned, out hard);
            her.InteractionQueue.PurgeInteractions(mourned);
            bool next = GpkMourn(her, town, true) && GpkMourn(her, second, false);
            line += "; her second order waits " + next + ": " + GpkPick(me, second, out behind);
            her.InteractionQueue.PurgeInteractions(second);
            // the order for the reaper's grave is still her first
            waits &= next && town.ReferenceList.Contains(her);
            string error = "no error";
            try { GrimReaperSituation.AddGraveToRandomMausoleum(town); } catch (ResetException) { throw; } catch (Exception ex) { error = ex.GetType().Name; }
            her.InteractionQueue.PurgeInteractions(town);
            foreach (IMausoleum m in houses) if (m.Inventory != null && m.Inventory.Contains(town)) { home = true; m.Inventory.TryToRemove(town); }
            return line + "; reaper's grave in the mausoleum " + home + " (" + error + "); verdict: " + (!easy || !waits ? "SETUP" : hard && behind && home ? "FIXED" : !hard && !behind && !home ? "BROKEN" : "WRONG");
        }

        // ---- casequestion --------------------------------------------------------------------------------------------------

        static Opportunity CsqCase()
        {
            Opportunity any = null;
            foreach (FieldInfo f in typeof(OpportunityManager).GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (f.FieldType != typeof(Dictionary<OpportunityNames, Opportunity>)) continue;
                Dictionary<OpportunityNames, Opportunity> all = f.GetValue(null) as Dictionary<OpportunityNames, Opportunity>;
                if (all == null) continue;
                foreach (Opportunity o in all.Values)
                {
                    if (string.IsNullOrEmpty(o.SharedData.mTargetInteractionName) || !(o.TargetInteractionLikingToAccept > -100f) || o.TargetInteractionIgnoreTarget) continue;
                    if (o.Guid.ToString().StartsWith("EP2_Case", StringComparison.Ordinal)) return o;
                    if (any == null) any = o;
                }
            }
            return any;
        }

        // How often EA puts this case on this Sim's menu.
        static int CsqCount(Sim me, Sim on, Opportunity op, Type def, FieldInfo field)
        {
            List<InteractionObjectPair> all = new List<InteractionObjectPair>();
            new InteractionObjectPair((InteractionDefinition)def.DeclaringType.GetField("Singleton", kChoAll).GetValue(null), on).AddInteractions(me, all);
            int n = 0;
            foreach (InteractionObjectPair p in all) if (p.InteractionDefinition.GetType() == def && field.GetValue(p.InteractionDefinition) == (object)op) n++;
            return n;
        }

        static string CsqMenu(Sim me, Sim on, Opportunity op, out int n)
        {
            int beat = CsqCount(me, on, op, sCsqBeat, sCsqBeatOp), bribe = CsqCount(me, on, op, sCsqBribe, sCsqBribeOp);
            n = beat + bribe;
            return "beat up " + beat + " bribe " + bribe;
        }

        static string CsqForce(Sim me)
        {
            Opportunity kind = CsqCase();
            if (kind == null || me.OpportunityManager == null) return "no case of this kind in the game; verdict: SETUP";
            Opportunity op = kind.Clone();
            Dictionary<ulong, Opportunity> mine = (Dictionary<ulong, Opportunity>)typeof(OpportunityManager).BaseType.GetField("mValues", kInstAll).GetValue(me.OpportunityManager);
            Dictionary<ulong, Trait> traits = (Dictionary<ulong, Trait>)typeof(TraitManager).BaseType.GetField("mValues", kInstAll).GetValue(me.TraitManager);
            FieldInfo back = typeof(Opportunity).GetField("mSimCreatedListener", kInstAll);
            ulong eye = (ulong)TraitNames.PrivateEye, key = ulong.MaxValue - 12674;
            bool had = traits.ContainsKey(eye);
            Sim wanted = sChoSims[0], other = sChoSims[1];
            try
            {
                if (!had) traits.Add(eye, TraitManager.GetTraitFromDictionary(TraitNames.PrivateEye));
                op.Actor = me;
                op.TargetObject = wanted;
                mine.Add(key, op);
                int own, none, away;
                string line = kind.Guid + ": in town, the Sim of the case: " + CsqMenu(me, wanted, op, out own) + ", another Sim: " + CsqMenu(me, other, op, out none);
                op.Actor = null;  // EA tells the panel about the selected Sim's cases only
                bool gone = ((ChoRun)Bind(typeof(ChoRun), op, typeof(Opportunity).GetMethod("TrySuspendOpportunity", kInstAll)))();
                op.Actor = me;
                gone &= op.TargetObject == null && op.TargetSimDescription == wanted.SimDescription;
                line += "; out of the world " + gone + ", another Sim: " + CsqMenu(me, other, op, out away);
                return line + "; verdict: " + (own == 0 || none != 0 || !gone ? "SETUP" : away == 0 ? "FIXED" : away == own ? "BROKEN" : "WRONG");
            }
            finally
            {
                mine.Remove(key);
                if (!had) traits.Remove(eye);
                EventListener l = back.GetValue(op) as EventListener;
                if (l != null) EventTracker.RemoveListener(l);
            }
        }

        // ---- spinwith ------------------------------------------------------------------------------------------------------

        static string SpwOne(Sim me, SkatingRink rink, out bool offered, out bool told)
        {
            GreyedOutTooltipCallback tip = null;
            object def = SkatingRink.SpinWith.Singleton;
            offered = ((SpwTest)Bind(typeof(SpwTest), def, sSpwDef.GetMethod("SkatableObjectTest", kInstAll)))(me, rink, false, ref tip);
            told = tip != null && tip() == SpwTip(me.IsFemale);
            return "offered " + offered + ", greyed with the game's text " + told + ", partners to choose " + !SpwAlone(def, me, rink);
        }

        static string SpwForce(Sim me)
        {
            Sim her = sChoSims[0];
            SkatingRink[] rinks = Sims3.Gameplay.Queries.GetObjects<SkatingRink>();
            if (rinks.Length == 0 || SkatingRink.SimHasAnyOccultOrIsGhost(her)) return "rinks " + rinks.Length + "; verdict: SETUP";
            SkatingRink rink = rinks[0];
            FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", kInstAll), active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kInstAll),
                state = typeof(SkatingRink.Skate).GetField("mSkateState", kInstAll), skaters = typeof(SkatingRink).GetField("mSkaters", kInstAll);
            Sim[] two = new Sim[] { me, her };
            object[] lists = new object[2], heads = new object[2];
            object was = skaters.GetValue(rink);
            InteractionInstance[] skates = new InteractionInstance[2];
            for (int i = 0; i < 2; i++) { lists[i] = list.GetValue(two[i].InteractionQueue); heads[i] = active.GetValue(two[i].InteractionQueue); }
            rink.AddToUseList(me);
            try
            {
                Dictionary<ulong, SkatingRink.Lane> on = new Dictionary<ulong, SkatingRink.Lane>();
                for (int i = 0; i < 2; i++)
                {
                    skates[i] = SkatingRink.Skate.Singleton.CreateInstance(rink, two[i], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    state.SetValue(skates[i], Enum.Parse(state.FieldType, i == 0 ? "Skating" : "Entering"));
                    List<InteractionInstance> q = new List<InteractionInstance>();
                    q.Add(skates[i]);
                    list.SetValue(two[i].InteractionQueue, q);
                    active.SetValue(two[i].InteractionQueue, true);
                    on[two[i].SimDescription.SimDescriptionId] = SkatingRink.Lane.Outside;
                }
                skaters.SetValue(rink, on);
                bool alone, toldAlone, pair, toldPair;
                string line = "the other puts her skates on: " + SpwOne(me, rink, out alone, out toldAlone);
                state.SetValue(skates[1], Enum.Parse(state.FieldType, "Skating"));
                line += "; the other skates: " + SpwOne(me, rink, out pair, out toldPair);
                return line + "; verdict: " + (!pair ? "SETUP" : alone && !toldAlone ? "BROKEN" : !alone && toldAlone && !toldPair ? "FIXED" : "WRONG");
            }
            finally
            {
                skaters.SetValue(rink, was);
                for (int i = 0; i < 2; i++) { list.SetValue(two[i].InteractionQueue, lists[i]); active.SetValue(two[i].InteractionQueue, heads[i]); }
                rink.RemoveFromUseList(me);
            }
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        static object ChoCheck(string sw, string what, int slot, int sims)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += ChoClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome) line += "no selected Sim on its home lot; verdict: SETUP";
                else if (what == "make")
                {
                    ChoClean();
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    bool ok = true;
                    for (int i = 0; i < sims; i++) ok &= ChoWoman(me);
                    line += "test Sims ready " + ok + (ok ? "" : "; verdict: SETUP");
                }
                else if (sChoSims.Count < sims) line += "\"make\" comes first; verdict: SETUP";
                else if (sChoSims[0].HasBeenDestroyed && !(slot == kRmf && what == "look")) line += "the test Sim is gone; verdict: SETUP";
                else if (what == "look") line += RmfLook(me);
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else line += slot == kRmf ? RmfForce(me) : slot == kGpk ? GpkForce(me) : slot == kCsq ? CsqForce(me) : SpwForce(me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object RoommateFixCheck(string what) { return ChoCheck("roommatefix", what, kRmf, 1); }
        public static object GravePickCheck(string what) { return ChoCheck("gravepick", what, kGpk, 1); }
        public static object CaseQuestionCheck(string what) { return ChoCheck("casequestion", what, kCsq, 2); }
        public static object SpinWithCheck(string what) { return ChoCheck("spinwith", what, kSpw, 1); }
    }
}
