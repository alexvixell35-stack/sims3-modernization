using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // photopose (tuning kPhotoPose, default off; docs/2086). Two EA bugs in Photography+Pose ("Pose for Photo") [verified,
    // decompiled]:
    // 1. Run: for every Sim who already poses for the same photographer, EA builds the joining route with that other Sim's
    //    CreateRoute (routing context and start = where the other poser stands), plans it, and then has the joining Sim
    //    (Actor) walk it. The joining Sim follows a path that does not start where it stands.
    //    Fix: when another poser is there, Run builds the same two radial destinations (EA's kPoseTogether* tuning, same
    //    route options) on the joining Sim's own route. Nothing else in Run changes. With nobody else posing, EA's Run
    //    runs unchanged.
    // 2. LoopDel: GoToState sets mCountdown (idle: kMinIdleTime-kMaxIdleTime, pose: the PoseData's MinTime-MaxTime), and
    //    LoopDel counts it down but advances the pose state on every tick anyway. On top of that, GoToState(SetPose) calls
    //    GoToState(Posing), which zeroes the pose time it has just set.
    //    Fix: LoopDel advances only when the countdown has run out, and otherwise keeps EA's exit and facing checks.
    //    Entering a pose, the PoseData is picked here as EA picks it (Test, then RandomUtil.GetWeightedRandomObjectFromList
    //    over sPoseData) and handed to EA through Definition.ChosenPose for that one call. EA's code then shows it, and its
    //    MinTime-MaxTime (EA's Gaussian draw) becomes the hold time.
    // Every Sim (EA bug fix; no teleport, fake or save change). Counters [9965] own route (on), [9966] would (off),
    // [9967] ticks held (on), [9968] errors, [9969] ticks EA advanced early (off).
    public static partial class Fixes
    {
        const BindingFlags kPpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sPpState = typeof(Photography.Pose).GetField("mCurrentState", kPpAll);
        static readonly FieldInfo sPpCountdown = typeof(Photography.Pose).GetField("mCountdown", kPpAll);
        static readonly FieldInfo sPpPoseData = typeof(Photography.Pose).GetField("sPoseData", kPpAll);
        static readonly FieldInfo sPpChosen = typeof(Photography.Pose.Definition).GetField("ChosenPose", kPpAll);
        static readonly MethodInfo sPpFacing = typeof(Photography.Pose).GetMethod("CheckFacing", kPpAll, null, new Type[0], null);
        static readonly MethodInfo sPpGoTo = typeof(Photography.Pose).GetMethod("GoToState", kPpAll);
        static readonly MethodInfo sPpLoop = typeof(Photography.Pose).GetMethod("LoopDel", kPpAll);
        const int kPpIdling = 0, kPpPosing = 2;  // Pose.State: Idling, SetPose, Posing

        static void ApplyPhotoPose()
        {
            Patch(typeof(Photography.Pose), "Run", new Type[0], typeof(PpPoseHook), "RunHook", "RunOrig");
            Patch(typeof(Photography.Pose), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PpPoseHook), "LoopHook", "LoopOrig");
        }

        static bool PpReady()
        {
            return sPpState != null && sPpCountdown != null && sPpPoseData != null && sPpChosen != null && sPpFacing != null && sPpGoTo != null && sPpLoop != null;
        }

        // The other Sims already posing for `photographer` (EA's own query and test in Run).
        static List<Sim> PpOtherPosers(Sim actor, Sim photographer)
        {
            List<Sim> list = new List<Sim>();
            foreach (Sim sim in Sims3.Gameplay.Queries.GetObjects<Sim>(photographer.Position, Photography.Pose.kMaxWaitDistance))
            {
                Photography.Pose pose = sim != actor ? sim.CurrentInteraction as Photography.Pose : null;
                if (pose != null && pose.mPosingForSim == photographer) list.Add(sim);
            }
            return list;
        }

        static RadialRangeDestination PpBeside(Sim other, float side)
        {
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = other.Position + other.SideVector * (0.1f * side);
            d.mConeVector = other.SideVector * side;
            d.mfConeAngle = Photography.Pose.kPoseTogetherConeAngle;
            d.mfMinRadius = Photography.Pose.kPoseTogetherMinRadius;
            d.mfMaxRadius = Photography.Pose.kPoseTogetherMaxRadius;
            d.mfPreferredRadius = Photography.Pose.kPoseTogetherBestRadius;
            d.mfPreferredSpacing = 0.1f;
            d.ScoreFunctionWeights[2] = 10f;
            return d;
        }

        // EA's pose pick (PoseData.Test = no trait, or the Sim has it; weighted random), done here so its time is known.
        static IWeightable PpPickPose(Sim actor)
        {
            System.Collections.IList all = sPpPoseData.GetValue(null) as System.Collections.IList;
            if (all == null || all.Count == 0) return null;
            FieldInfo trait = all[0].GetType().GetField("Trait");
            List<IWeightable> ok = new List<IWeightable>();
            foreach (object o in all)
            {
                TraitNames t = (TraitNames)trait.GetValue(o);
                if (t == TraitNames.Unknown || actor.TraitManager.HasElement(t)) ok.Add((IWeightable)o);
            }
            return ok.Count == 0 ? null : RandomUtil.GetWeightedRandomObjectFromList(ok.ToArray());
        }

        // Agent check (repro photopose-check): hooks in place, members found, switch and counters. The live case needs a
        // photographer and two Sims posing for them (docs/2086 §3).
        public static string PhotoPoseCheck(string what)
        {
            int[] c = PatchCounters();
            return "photopose " + what + ": hooks=" + EpSwapCount(typeof(PpPoseHook)) + "/2 members=" + (PpReady() ? 1 : 0)
                + " switch=" + (ShortcutOn("photopose") ? 1 : 0) + " ownroute=" + c[9965] + " would=" + c[9966]
                + " held=" + c[9967] + " early=" + c[9969] + " errors=" + c[9968];
        }

        public abstract class PpPoseHook : Photography.Pose
        {
            public bool RunHook()
            {
                Photography.Pose.Definition def = InteractionDefinition as Photography.Pose.Definition;
                Sim photographer = def != null ? def.PosingForSim : null;
                List<Sim> others = null;
                try { if (photographer != null && PpReady()) others = PpOtherPosers(Actor, photographer); }
                catch (Exception) { PatchCounters()[9968]++; others = null; }
                int v = PhotoPoseCore.DecideJoin(others != null && others.Count > 0, ShortcutOn("photopose"));
                if (v == PhotoPoseCore.kWould) PatchCounters()[9966]++;
                if (v != PhotoPoseCore.kOwnRoute) return RunOrig();
                PatchCounters()[9965]++;
                mPosingForSim = photographer;
                foreach (Sim other in others)
                {
                    Route route = Actor.CreateRoute();  // the joining Sim's own route (EA: other.CreateRoute())
                    route.AddDestination(PpBeside(other, -1f));
                    route.AddDestination(PpBeside(other, 1f));
                    route.SetOption(Route.RouteOption.PushSimsAtDestination, false);
                    route.SetOption(Route.RouteOption.AddPenaltyForSimsAtDestination, false);
                    route.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, false);
                    route.SetOption(Route.RouteOption.ReplanToFindObstacleWhenPathPlanFails, false);
                    route.Plan();
                    Actor.DoRoute(route);
                    sPpFacing.Invoke(this, null);
                }
                // EA's Run from here on
                AcquireStateMachine("PoseForPhoto");
                SetActorAndEnter("x", Actor, sPpState.GetValue(this).ToString());
                StandardEntry();
                BeginCommodityUpdates();
                LowerPriority();
                InteractionInstance.InsideLoopFunction loop = (InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), this, sPpLoop);
                bool flag = DoLoop(ExitReason.Default, loop, null);
                EndCommodityUpdates(flag);
                sPpGoTo.Invoke(this, new object[] { Enum.ToObject(sPpState.FieldType, kPpIdling) });
                StandardExit();
                return flag;
            }
            public bool RunOrig() { return false; } // receives Photography+Pose.Run

            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                int v;
                try { v = PpReady() ? PhotoPoseCore.DecideTick((float)sPpCountdown.GetValue(this) - data.mDeltaTime, ShortcutOn("photopose")) : PhotoPoseCore.kAdvance; }
                catch (Exception) { PatchCounters()[9968]++; v = PhotoPoseCore.kAdvance; }
                if (v == PhotoPoseCore.kWouldHold) PatchCounters()[9969]++;
                if (v == PhotoPoseCore.kHold)
                {
                    PatchCounters()[9967]++;
                    sPpCountdown.SetValue(this, (float)sPpCountdown.GetValue(this) - data.mDeltaTime);
                    if (data.mLifeTime > Photography.Pose.kMaxWaitTime || (Actor.Position - mPosingForSim.Position).Length() > Photography.Pose.kMaxWaitDistance)
                        Actor.AddExitReason(ExitReason.Finished);  // EA's end test, kept on held ticks
                    sPpFacing.Invoke(this, null);
                    return;
                }
                if (v != PhotoPoseCore.kAdvance || !ShortcutOn("photopose") || Convert.ToInt32(sPpState.GetValue(this)) != kPpIdling)
                {
                    LoopOrig(smc, data);
                    return;
                }
                // Idling -> SetPose -> Posing: EA zeroes the pose time; pick the pose as EA does, let EA show it, keep its time.
                Photography.Pose.Definition def = InteractionDefinition as Photography.Pose.Definition;
                IWeightable pick = null;
                bool lent = false;
                try
                {
                    object chosen = def != null ? sPpChosen.GetValue(def) : null;
                    pick = chosen as IWeightable;
                    if (pick == null && def != null) { pick = PpPickPose(Actor); if (pick != null) { sPpChosen.SetValue(def, pick); lent = true; } }
                }
                catch (Exception) { PatchCounters()[9968]++; }
                try { LoopOrig(smc, data); }
                finally { if (lent) sPpChosen.SetValue(def, null); }
                try
                {
                    if (pick != null && Convert.ToInt32(sPpState.GetValue(this)) == kPpPosing)
                    {
                        Type pt = pick.GetType();
                        float min = (float)pt.GetField("MinTime").GetValue(pick), max = (float)pt.GetField("MaxTime").GetValue(pick);
                        sPpCountdown.SetValue(this, RandomUtil.RandomFloatGaussianDistribution(min, max));
                    }
                }
                catch (Exception) { PatchCounters()[9968]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { } // receives Photography+Pose.LoopDel
        }
    }
}
