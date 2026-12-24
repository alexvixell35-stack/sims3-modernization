using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12295 (ops setup|trigger|read|undo; read has done=true and the verdict line when the orders have ended).
    // The orders are real: the Sim takes the object out of the pocket, works, and the order ends. The active Sim is the one at work, in
    // both arms the same Sim on the same spot; the second Sim is a townie who is brought here and sent back. undo puts everything back.
    public static partial class Handlers
    {
        static void RegisterForceWaitClean()
        {
            Dispatcher.Register("skeletonkeep_force", delegate (Args a) { return FwlcRun(a, 0); });
            Dispatcher.Register("samplekept_force", delegate (Args a) { return FwlcRun(a, 1); });
        }

        static readonly string[] kFwlcSwitch = { "skeletonkeep", "samplekept" };
        static readonly int[] kFwlcWould = { 116383, 116386 };
        const BindingFlags kFwlcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFwlcWait = 90f;  // Sim minutes one step may take before the run is void (our number)
        static readonly List<GameObject> sFwlcMade = new List<GameObject>();
        static int[] sFwlcBase;
        static bool sFwlcSet, sFwlcDone, sFwlcBug, sFwlcSame, sFwlcScience, sFwlcGaveSkill;
        static int sFwlcRunNo;  // an older driver task stops when this changes
        static string sFwlcWhat, sFwlcVoid;
        static Sim sFwlcSim, sFwlcOther;
        static int sFwlcLevel; static float sFwlcPoints;  // the Science of the first Sim before the test
        static ulong sFwlcSimId, sFwlcOtherId;  // from the arm before, so the second arm takes the same Sims
        static Vector3 sFwlcSpot;

        delegate bool FwlcTest();

        sealed class FwlcVoid : Exception { public FwlcVoid(string m) : base(m) { } }

        static object FwlcRun(Args a, int part)
        {
            RequireLive();
            string sw = kFwlcSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFwlcSet; FwlcUndo(); return r; }
            if (op == "setup")
            {
                FwlcUndo();
                sFwlcSet = true;
                try { FwlcSetup(part); }
                catch { FwlcUndo(); throw; }
                r["sameSims"] = sFwlcSame;
                return r;
            }
            if (!sFwlcSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116388) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFwlcBase != null) throw new McpException(sw + "_force: run op setup before the next trigger");
                sFwlcBase = (int[])c.Clone();
                int run = sFwlcRunNo;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { if (part == 0) FwlcSkeleton(run); else FwlcSamples(run); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { if (run == sFwlcRunNo) sFwlcVoid = e is FwlcVoid ? e.Message : e.ToString(); }
                    if (run == sFwlcRunNo) sFwlcDone = true;
                }));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFwlcBase == null) throw new McpException(sw + "_force: run op trigger before read");
            r["done"] = sFwlcDone;
            if (!sFwlcDone) return r;
            int ws = kFwlcWould[part];
            int would = c[ws] - sFwlcBase[ws], fixd = c[ws + 1] - sFwlcBase[ws + 1], err = c[ws + 2] - sFwlcBase[ws + 2];
            // Exactly one of the orders is a broken-off one: more than one count means that a finished analysis was touched too.
            string verdict = sFwlcVoid != null || err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFwlcBug ? "BROKEN" : fixd > 0 && would == 0 && !sFwlcBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + (sFwlcVoid != null ? "setup: " + sFwlcVoid : sFwlcWhat) + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Waits for a state, not for a time; void when it does not come.
        static void FwlcUntil(int run, string what, FwlcTest there)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!there())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > kFwlcWait) throw new FwlcVoid("this did not happen: " + what);
                Simulator.Sleep(0u);
                if (run != sFwlcRunNo) throw new FwlcVoid("a newer run took over");
            }
        }

        static InteractionInstance FwlcOrder(Type t, GameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFwlcAll | BindingFlags.DeclaredOnly).GetValue(null);
            InteractionInstance i = d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!actor.InteractionQueue.Add(i)) throw new FwlcVoid("the order was not taken: " + t.Name + FwlcWhy(i, actor));
            return i;
        }

        static string FwlcWhy(InteractionInstance i, Sim actor)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return " (EA's test: " + i.InteractionDefinition.Test(ref p, ref tip) + (tip == null ? "" : ", " + tip()) + "; Science " + actor.SkillManager.GetSkillLevel(SkillNames.Science) + ")";
        }

        static void FwlcPocket(GameObject o)
        {
            if (!sFwlcSim.Inventory.TryToAddTemporary(o) || !sFwlcSim.Inventory.Contains(o)) throw new McpException("the test object does not go into the pocket");
        }

        static void FwlcSetup(int part)
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotCurrent == null || a.LotCurrent.IsWorldLot || a.Inventory == null || a.InteractionQueue == null) throw new McpException("the active Sim is not on a lot");
            sFwlcSim = a;
            a.InteractionQueue.CancelAllInteractions();
            sFwlcSame = a.SimDescription.SimDescriptionId == sFwlcSimId;
            if (sFwlcSame) a.SetPosition(sFwlcSpot);
            sFwlcSimId = a.SimDescription.SimDescriptionId;
            sFwlcSpot = a.Position;
            // EA's order at the skeleton gives the skill to a Sim who has none: undo puts it back as it was, for the samples test after it too
            Skill science = a.SkillManager.GetElement(SkillNames.Science);
            sFwlcScience = true; sFwlcGaveSkill = science == null;
            if (science != null) { sFwlcLevel = science.SkillLevel; sFwlcPoints = science.SkillPoints; }
            if (part == 0)
            {
                AnatomySkeleton g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DC81, 0x319E4F1D, 0x88000000)) as AnatomySkeleton;  // by its key: the catalogue does not list it
                if (g == null) throw new McpException("no anatomy skeleton by its key (University Life missing?)");
                sFwlcMade.Add(g);
                FwlcPocket(sFwlcMade[0]);
                Sim other = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription.SimDescriptionId == sFwlcOtherId) { other = s; break; }  // the one of the other arm
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost
                        || s.SimDescription.IsRobot || s.SimDescription.IsMummy || s.SimDescription.IsImaginaryFriend || s.Service != null || s.SimDescription.AssignedRole != null || s.IsSleeping || s.Household == null || s.Parent != null
                        || s.RabbitHoleCurrent != null || !(s.Posture is Sim.StandingPosture)) continue;
                    if (other == null || s.SimDescription.SimDescriptionId == sFwlcOtherId) other = s;
                }
                if (other == null) throw new McpException("no standing adult townie");
                sFwlcSame = sFwlcSame && other.SimDescription.SimDescriptionId == sFwlcOtherId;
                sFwlcOtherId = other.SimDescription.SimDescriptionId;
                sFwlcOther = other;
                return;
            }
            TstgHold(a, false);
            for (int n = 0; n < 3; n++)
            {
                ScientificSample s = GlobalFunctions.CreateObjectOutOfWorld("accessoryScienceSample", ProductVersion.EP9, null, new ScientificSample.ScientificSampleInitParameters(new ScientificSample.FishSampleSubject(FishType.Goldfish))) as ScientificSample;
                if (s == null) throw new McpException("no sample (University Life missing?)");
                sFwlcMade.Add(s);
                FwlcPocket(s);
            }
        }

        delegate void FwlcCall();

        // Runs EA's code with another fix of ours switched off for that moment: turnqueued (docs/8303) skips the Cleanup of an order that never began, so
        // in a build that has both, this case never reaches skeletonkeep.
        static void FwlcAlone(string other, FwlcCall call)
        {
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) throw new FwlcVoid("no switch table (the patches step makes it)");
            bool was, had = sw.TryGetValue(other, out was);
            sw[other] = false;
            Util.SwitchesChanged();
            try { call(); }
            finally
            {
                if (had) sw[other] = was; else sw.Remove(other);
                Util.SwitchesChanged();
            }
        }

        // The Sim takes the skeleton out of his pocket; while he works EA's Cleanup of a second Sim's order runs.
        // SIMULATED: the second Sim never stands in line. EA's Cleanup, which clears the mark, is called on his order directly, as the game does when it is called off.
        static void FwlcSkeleton(int run)
        {
            AnatomySkeleton o = (AnatomySkeleton)sFwlcMade[0];
            Type t = typeof(AnatomySkeleton).GetNestedType("BoneUp", kFwlcAll);
            FieldInfo mark = typeof(AnatomySkeleton).GetField("mRunFromInventory", kFwlcAll);
            InteractionInstance work = FwlcOrder(t, o, sFwlcSim);
            FwlcUntil(run, "the Sim takes the skeleton out and is in line for it", delegate { return !o.InInventory && o.InWorld && (bool)mark.GetValue(o) && o.SimLine.MemberCount() == 1; });
            FwlcUntil(run, "the first Sim works with it", delegate { return work.StandardEntryCalled; });
            InteractionInstance waits = ((InteractionDefinition)t.GetField("Singleton", kFwlcAll | BindingFlags.DeclaredOnly).GetValue(null)).CreateInstance(o, sFwlcOther, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool before = (bool)mark.GetValue(o);
            FwlcAlone("turnqueued", waits.Cleanup);
            bool lost = before && !(bool)mark.GetValue(o);
            if (sFwlcSim.CurrentInteraction != work || work.StandardExitCalled) throw new FwlcVoid("the first Sim was done before the second one gave up");
            // studyitemback (docs/8502) puts everything back that a Sim took out of his pocket for this work, with the mark or without it
            FwlcAlone("studyitemback", delegate { FwlcUntil(run, "the first Sim ends", delegate { return !sFwlcSim.InteractionQueue.HasInteraction(work); }); });
            sFwlcBug = !sFwlcSim.Inventory.Contains(o);
            sFwlcWhat = (sFwlcBug ? "the skeleton is left on the lot" : "the skeleton is back in the pocket") + " (mark lost " + lost + ")";
        }

        // SIMULATED: nobody walks to a station or works there. Three prepared orders, each with its sample out of the pocket and begun, get EA's own end:
        // one called off and one finished through EA's DestroyObject (what Run calls last), one finished and reset through EA's Cleanup.
        static void FwlcSamples(int run)
        {
            string[] left = new string[3];
            FieldInfo state = typeof(InteractionInstance).GetField("mInteractionState", kFwlcAll);
            InteractionDefinition d = (InteractionDefinition)typeof(ScientificSample.ResearchSample).GetField("Singleton", kFwlcAll | BindingFlags.DeclaredOnly).GetValue(null);
            for (int n = 0; n < 3; n++)
            {
                ScientificSample s = (ScientificSample)sFwlcMade[n];
                ObjectGuid id = s.ObjectId;
                InteractionInstance work = d.CreateInstance(s, sFwlcSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!sFwlcSim.Inventory.TryToRemove(s)) throw new FwlcVoid("the sample does not come out of the pocket");
                state.SetValue(work, Enum.Parse(state.FieldType, n == 2 ? "StandardEntry" : "StandardExit"));
                sFwlcSim.ClearExitReasons();
                sFwlcSim.AddExitReason(n == 0 ? ExitReason.UserCanceled : ExitReason.StageComplete);
                try { if (n == 2) work.Cleanup(); else work.DestroyObject(s); }
                finally { sFwlcSim.ClearExitReasons(); }
                Simulator.Sleep(0u);
                if (run != sFwlcRunNo) throw new FwlcVoid("a newer run took over");
                GameObject now = GameObject.GetObject(id);
                left[n] = now == null || now.HasBeenDestroyed ? "gone" : sFwlcSim.Inventory.Contains(now) ? "in the pocket" : "lost on the lot";
            }
            sFwlcWhat = "called off: sample " + left[0] + "; finished: " + left[1] + "; finished, then reset: " + left[2];
            if (left[1] != "gone" || left[2] != "gone") throw new FwlcVoid(sFwlcWhat + " (a finished analysis must use up its sample)");
            sFwlcBug = left[0] != "in the pocket";
        }

        static void FwlcUndo()
        {
            sFwlcRunNo++;
            if (sFwlcSim != null && !sFwlcSim.HasBeenDestroyed)
            {
                sFwlcSim.InteractionQueue.CancelAllInteractions();
                Skill science = sFwlcScience ? sFwlcSim.SkillManager.GetElement(SkillNames.Science) : null;
                if (science != null && sFwlcGaveSkill) sFwlcSim.SkillManager.RemoveElement(SkillNames.Science);
                else if (science != null) { science.SkillLevel = sFwlcLevel; science.SkillPoints = sFwlcPoints; }
            }
            TstgBack();
            foreach (GameObject g in sFwlcMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFwlcMade.Clear();
            sFwlcSim = null; sFwlcOther = null; sFwlcWhat = null; sFwlcVoid = null; sFwlcBase = null;
            sFwlcSet = false; sFwlcDone = false; sFwlcBug = false; sFwlcSame = false; sFwlcScience = false; sFwlcGaveSkill = false;
        }
    }
}
