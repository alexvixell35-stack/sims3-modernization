using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // fanaskbusy_force (repro fanaskbusy-force, docs/2093). The active Sim is a five-star celebrity, the player has sent them to a
    // pie eating contest at home, and a fan who can only ask for an autograph sees them.
    //   {op: "setup"}  level 5, the stand, EA's own ParticipateInContest at UserDirected
    //   {op: "ask"}    the fan stands beside them; EA's Celebrity.DoPositiveReaction(fan, true)
    //   {op: "read"}   "fanaskbusy force (switch off|on): ...": BROKEN = the contest order is gone, FIXED = it still runs
    //   {op: "free"}   control: the order is cancelled, the fan is asked to react again: a free celebrity is still asked
    //   {op: "undo"}   everything back
    public static partial class Handlers
    {
        const BindingFlags kFabf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FabfReact(Sim fan, bool ep3);
        static Sim sFabfStar, sFabfFan;
        static GameObject sFabfStand;
        static InteractionInstance sFabfOrder;
        static uint sFabfLevel;
        static float[] sFabfWeights;
        static object sFabfWait;
        static bool sFabfAsked;
        static Sim sFabfStill;  // autonomy held

        static void RegisterForceFanAskBusy() { Dispatcher.Register("fanaskbusy_force", ForceFanAskBusy); }

        static FieldInfo FabfWaitField() { return sFabfStand.GetType().BaseType.GetField("kTimeToWaitForOthers", kFabf); }

        static bool FabfHas(Sim s, InteractionInstance i) { return i != null && s.InteractionQueue.HasInteraction(i); }

        static bool FabfAsks() { return sFabfFan.InteractionQueue.HasInteractionOfType(typeof(AskForAutograph)); }

        static string FabfQueue(Sim s)
        {
            string q = "";
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null) q += " " + i.GetType().Name + "/" + i.GetPriority().Level + (i.Autonomous ? "/auto" : "");
            return q;
        }

        static void FabfReactNow()
        {
            object c = typeof(Sim).GetField("mCelebrity", kFabf).GetValue(sFabfStar);
            if (c == null) throw new McpException("fanaskbusy_force: the Sim has no Celebrity object yet");
            Sims3.Gameplay.Socializing.Relationship rel = Sims3.Gameplay.Socializing.Relationship.Get(sFabfFan, sFabfStar, false);
            if (rel != null) rel.WhenLastTriedToAskAutograph = new Sims3.Gameplay.Utilities.DateAndTime(0L);  // EA lets a fan ask once an hour; the other arm asked just now
            ((FabfReact)Delegate.CreateDelegate(typeof(FabfReact), c, typeof(Celebrity).GetMethod("DoPositiveReaction", kFabf)))(sFabfFan, true);  // bind-ok: EA's method, swapped or not
        }

        static void FabfUndo()
        {
            if (sFabfWeights != null) CelebrityManager.kReactionToCelebrityRelativeWeights = sFabfWeights;
            if (sFabfWait != null && sFabfStand != null) FabfWaitField().SetValue(null, sFabfWait);
            if (sFabfFan != null && !sFabfFan.HasBeenDestroyed) sFabfFan.InteractionQueue.CancelAllInteractions();
            if (sFabfStar != null && !sFabfStar.HasBeenDestroyed) { sFabfStar.InteractionQueue.CancelAllInteractions(); sFabfStar.CelebrityManager.ForceSetLevel(sFabfLevel); }
            if (sFabfStand != null && !sFabfStand.HasBeenDestroyed) sFabfStand.Destroy();
            if (sFabfStill != null && !sFabfStill.HasBeenDestroyed) sFabfStill.Autonomy.DecrementAutonomyDisabled();
            sFabfStill = null; sFabfWeights = null; sFabfWait = null; sFabfFan = null; sFabfStar = null; sFabfStand = null; sFabfOrder = null; sFabfAsked = false;
        }

        static object ForceFanAskBusy(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FabfUndo(); r["undone"] = true; return r; }
            if (op == "setup")
            {
                if (sFabfStand != null) FabfUndo();
                Sim s = Sim.ActiveActor;
                if (s == null || !s.SimDescription.CanBeCelebrity) throw new McpException("fanaskbusy_force: the active Sim cannot be a celebrity");
                if (s.InteractionQueue.GetCurrentInteraction() != null)
                {
                    if (sFabfStill == null) { s.Autonomy.IncrementAutonomyDisabled(); sFabfStill = s; }
                    s.InteractionQueue.CancelAllInteractions();
                    throw new McpException("fanaskbusy_force: the Sim is not free yet");
                }
                s.ClearExitReasons();
                Vector3 at, to;
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(s.LotHome.EntryPoint());  // the front lawn
                p.BooleanConstraints = FindGoodLocationBooleans.LocatorMustBeOnGrass | FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable;
                sFabfStand = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98B058, 0x319E4F1D, 0x78000000)) as GameObject;  // PieEatingContestStand
                if (sFabfStand == null || sFabfStand.GetType().Name != "PieEatingContestStand") throw new McpException("fanaskbusy_force: no eating contest stand (Seasons)");
                if (!GlobalFunctions.FindGoodLocation(sFabfStand, p, out at, out to)) { FabfUndo(); throw new McpException("fanaskbusy_force: no room for the stand"); }
                sFabfStand.SetPosition(at); sFabfStand.SetForward(to); sFabfStand.AddToWorld();
                s.SetPosition(at + to * 2f);
                sFabfStar = s; sFabfLevel = s.CelebrityManager.Level;
                s.CelebrityManager.ForceSetLevel(CelebrityManager.HighestLevel);
                sFabfWait = FabfWaitField().GetValue(null); FabfWaitField().SetValue(null, 600f);  // one contestant waits this long
                s.BuffManager.RemoveAllElements();
                InteractionDefinition d = (InteractionDefinition)sFabfStand.GetType().BaseType.GetNestedType("ParticipateInContest", kFabf).GetField("Singleton", kFabf).GetValue(null);
                sFabfOrder = d.CreateInstance(sFabfStand, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!s.InteractionQueue.Add(sFabfOrder)) { FabfUndo(); throw new McpException("fanaskbusy_force: the contest refused the Sim"); }
                r["celebrity"] = s.FullName; r["level"] = s.CelebrityManager.Level; return r;
            }
            if (sFabfStar == null) throw new McpException("fanaskbusy_force: op setup first");
            if (op == "ask")
            {
                if (sFabfStar.InteractionQueue.RunningInteraction != sFabfOrder) throw new McpException("fanaskbusy_force: the Sim does not stand at the contest yet (" + (FabfHas(sFabfStar, sFabfOrder) ? "on the way" : "order gone") + ")");
                if (sFabfFan == null)
                {
                    foreach (Sim n in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (n == null || n.HasBeenDestroyed || !n.IsHuman || n.SimDescription.TeenOrBelow || n.Household == sFabfStar.Household || n.SimDescription.HasActiveRole || n.IsPerformingAService
                            || n.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Shy) || n.SimDescription.IsCelebrity) continue;
                        Sims3.Gameplay.Socializing.Relationship rel = Sims3.Gameplay.Socializing.Relationship.Get(n, sFabfStar, false);
                        if (rel != null && rel.AreFriendsOrRomantic()) continue;
                        sFabfFan = n; break;
                    }
                    if (sFabfFan == null) throw new McpException("fanaskbusy_force: no stranger in the world");
                    Vector3 at, to;
                    if (!GlobalFunctions.FindGoodLocation(sFabfFan, new World.FindGoodLocationParams(sFabfStar.Position), out at, out to)) at = sFabfStar.Position;
                    SetupSimsAt(new List<Sim>(new Sim[] { sFabfFan }), sFabfStar.LotCurrent, at, true, true, false, false);
                    throw new McpException("fanaskbusy_force: the fan is not there yet");
                }
                if (sFabfFan.GetDistanceToObject(sFabfStar) > 8f) throw new McpException("fanaskbusy_force: the fan is not there yet");
                if (sFabfWeights == null) sFabfWeights = CelebrityManager.kReactionToCelebrityRelativeWeights;
                CelebrityManager.kReactionToCelebrityRelativeWeights = new float[] { 1f, 0f, 0f, 0f };
                FabfReactNow();
                sFabfAsked = FabfAsks();
                r["fan"] = sFabfFan.FullName; r["asks"] = sFabfAsked; return r;
            }
            string on = "(switch " + (ModOn("fanaskbusy") == true ? "on" : "off") + "): ";
            if (op == "read")
            {
                bool still = FabfHas(sFabfStar, sFabfOrder);
                if (still && FabfAsks()) throw new McpException("fanaskbusy_force: the fan has not reached the celebrity yet");
                r["line"] = "fanaskbusy force " + on + "the fan asks for an autograph " + sFabfAsked + "; the celebrity is still at the contest the player sent them to " + still + "; verdict: " + (still ? "FIXED" : "BROKEN");
                return r;
            }
            if (op == "free")
            {
                string q = FabfQueue(sFabfStar);
                if (q.Length > 0) { sFabfStar.InteractionQueue.CancelAllInteractions(); throw new McpException("fanaskbusy_force: the celebrity is not free yet:" + q); }
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                int held = c == null ? 0 : c[56058];
                FabfReactNow();
                bool asks = FabfAsks();
                r["line"] = "fanaskbusy control result " + on.Replace("(switch", "(with the switch") + "a celebrity without an order is asked " + asks;
                if (!asks)
                {
                    GreyedOutTooltipCallback why = null;
                    InteractionInstanceParameters ps = new InteractionInstanceParameters(new InteractionObjectPair(AskForAutograph.SingletonForBroadcaster, sFabfStar), sFabfFan, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                    r["held"] = c == null ? -1 : c[56058] - held; r["test"] = AskForAutograph.SingletonForBroadcaster.Test(ref ps, ref why).ToString();
                    r["level"] = sFabfStar.CelebrityManager.Level; r["fanDoes"] = FabfQueue(sFabfFan); r["weight"] = CelebrityManager.kReactionToCelebrityRelativeWeights[0];
                }
                return r;
            }
            throw new McpException("fanaskbusy_force: op setup, ask, read, free or undo");
        }
    }
}
