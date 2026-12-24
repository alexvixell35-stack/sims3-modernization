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
            string stations = "";
            foreach (GameObject g in sFwlcMade) if (g is ScienceResearchStation) stations += (g.LotCurrent == actor.LotCurrent ? " on his lot" : " on another lot") + (g.Repairable != null && g.Repairable.Broken ? ", broken" : "");
            return " (EA's test: " + i.InteractionDefinition.Test(ref p, ref tip) + (tip == null ? "" : ", " + tip()) + "; Science " + actor.SkillManager.GetSkillLevel(SkillNames.Science) + ", station" + (stations == "" ? " none" : stations) + ")";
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
            GameObject st = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98DB1F, 0x319E4F1D, 0x88000000)) as ScienceResearchStation;
            if (st == null) throw new McpException("no research station (University Life missing?)");
            sFwlcMade.Add(st);
            // EA's order asks for a whole station on the lot the Sim stands on
            TstgHold(a, false);
            TstgPlace(st, a.LotCurrent);
            st.AddToWorld();
            TstgBeside(a, st, 6f);
            if (science == null) science = a.SkillManager.AddElement(SkillNames.Science);
            if (science.SkillLevel < 1 && !science.ForceSkillLevelUp(1)) throw new McpException("setup: the active Sim does not reach Science level 1");
            for (int n = 0; n < 3; n++)
            {
                ScientificSample s = GlobalFunctions.CreateObjectOutOfWorld("accessoryScienceSample", ProductVersion.EP9, null, new ScientificSample.ScientificSampleInitParameters(new ScientificSample.FishSampleSubject(FishType.Goldfish))) as ScientificSample;
                if (s == null) throw new McpException("no sample (University Life missing?)");
                sFwlcMade.Add(s);
                FwlcPocket(s);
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
            waits.Cleanup();
            if (sFwlcSim.CurrentInteraction != work || work.StandardExitCalled) throw new FwlcVoid("the first Sim was done before the second one gave up");
            FwlcUntil(run, "the first Sim ends", delegate { return !sFwlcSim.InteractionQueue.HasInteraction(work); });
            sFwlcBug = !sFwlcSim.Inventory.Contains(o);
            sFwlcWhat = sFwlcBug ? "the skeleton is left on the lot" : "the skeleton is back in the pocket";
        }

        // Three real orders: one called off, one that ends by itself, one that has ended and is reset before the Sim has put things away.
        static void FwlcSamples(int run)
        {
            string[] left = new string[3];
            for (int n = 0; n < 3; n++)
            {
                ScientificSample s = (ScientificSample)sFwlcMade[n + 1];
                ObjectGuid id = s.ObjectId;
                InteractionInstance work = FwlcOrder(typeof(ScientificSample.ResearchSample), s, sFwlcSim);
                FwlcUntil(run, "the analysis begins", delegate { return work.StandardEntryCalled && !s.InInventory && work.ActiveStage != null; });
                DateAndTime from = SimClock.CurrentTime();
                FwlcUntil(run, "a minute of work", delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= 1f; });
                if (sFwlcSim.CurrentInteraction != work || work.StandardExitCalled || sFwlcSim.HasExitReason(ExitReason.Default)) throw new FwlcVoid("the analysis ended by itself");
                if (n == 0) sFwlcSim.InteractionQueue.CancelInteraction(work, false);
                else sFwlcSim.AddExitReason(ExitReason.StageComplete);  // what EA's loop sets when the time is up; saves four hours
                if (n == 2) sFwlcSim.SetObjectToReset();
                FwlcUntil(run, "the order ends", delegate { return !sFwlcSim.InteractionQueue.HasInteraction(work); });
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
