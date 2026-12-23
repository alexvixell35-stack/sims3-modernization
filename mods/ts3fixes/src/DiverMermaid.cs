using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Divers and mermaids (docs/11101). No tuning value changes. [verified, decompiled] unless marked.
    // Counters are would / fixed / errors.
    //
    //   mermaidleaveboat [98030-98032] OFF: a grown mermaid leaves a houseboat at sea by the ladder and swims. The effect of EA's code is
    //                    only inferred: the forced repro shows whether she really cannot leave; the switch stays off until it has run.
    //   divetired        [98033-98035] ON: a tired Sim does not dive of his own free will (EA's rule for pools)
    //   diveagain        [98036-98038] ON: a dive the player ordered goes on after the pause for breath
    public static partial class Fixes
    {
        const int kDvmBoat = 98030, kDvmTired = 98033, kDvmAgain = 98036;
        const BindingFlags kDvmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). DvmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool DvmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void DvmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool DvmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sDvmDef = typeof(ScubaDive).GetNestedType("Definition", kDvmAll), sDvmUp = typeof(ScubaDive).Assembly.GetType("Sims3.Gameplay.Scuba.EndScubaDive");
        static readonly FieldInfo sDvmRetro = typeof(ScubaDive).GetField("mRetroOutfit", kDvmAll), sDvmDiver = typeof(ScubaDiving).GetField("mSim", kDvmAll);

        static void ApplyDiverMermaid()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sDvmDown.Clear(); };  // dives of the game played before
            if (ShortcutOn("mermaidleaveboat"))
                Patch(typeof(SimRoutingComponent), "SimShouldEnterWaterThroughLadder", new Type[] { typeof(Sim) }, typeof(DvmLadderHook), "LadderHook", "LadderOrig");
            if (ShortcutOn("mermaidleaveboat"))
                Patch(typeof(SimRoutingComponent), "ExitHouseboatThroughBoat", new Type[] { typeof(GameObject), typeof(Route), typeof(Lot), typeof(Houseboat), typeof(HouseboatJig) }, typeof(DvmOffHook), "OffHook", "OffOrig");
            if (ShortcutOn("divetired") && DvmHave("divetired", sDvmDef, "ScubaDive.Definition"))
                Patch(sDvmDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DvmTiredHook), "TestHook", "TestOrig");
            if (ShortcutOn("diveagain") && DvmHave("diveagain", sDvmRetro, "ScubaDive.mRetroOutfit") && DvmHave("diveagain", sDvmDiver, "ScubaDiving.mSim"))
                Patch(typeof(ScubaDiving), "StartBubbleEffects", Type.EmptyTypes, typeof(DvmDownHook), "BubbleHook", "BubbleOrig");
            if (ShortcutOn("diveagain") && DvmHave("diveagain", sDvmUp, "EndScubaDive") && DvmHave("diveagain", sDvmDiver, "ScubaDiving.mSim"))
                Patch(typeof(ScubaDiving), "OnExitPosture", Type.EmptyTypes, typeof(DvmUpHook), "ExitHook", "ExitOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // mermaidleaveboat: down the ladder? Only while the boat lies at sea (docked she walks; under way the ladder is no way out).
        internal static bool DvmLadder(bool mermaids, bool onHouseboat, bool stillAtSea, bool toDiveLot) { return mermaids && onHouseboat && stillAtSea && !toDiveLot; }

        // divetired: refuse EA's pass? Only an autonomous choice of a tired Sim who is no grown mermaid.
        internal static bool DvmRefuse(bool eaPass, bool autonomous, bool tired, bool grownMermaid) { return eaPass && autonomous && tired && !grownMermaid; }

        // diveagain: does the order go on? The player's own dive, ended by the air and not by him, no order since, all needs fine, still at the place.
        internal static bool DvmGoOn(bool ordered, bool endedByAir, bool newOrder, bool needsLow, bool there) { return ordered && endedByAir && !newOrder && !needsLow && there; }

        // ---- mermaidleaveboat ----------------------------------------------------------------------------------------------

        // Is this a Sim for whom EA's route options allow neither a boat (grown mermaids swim) nor, off a houseboat, the water?
        static Houseboat DvmStuckOn(Sim s)
        {
            Lot l = s != null && s.IsHuman ? s.LotCurrent : null;
            return l != null && l.IsHouseboatLot() && OccultMermaid.IsEveryOneGroupedWithMeATeenOrAboveMermaid(s) ? l.GetHouseboat() : null;
        }

        // EA's own case: a visit to a dive lot goes by boat (VisitCommunityLot.Run).
        static bool DvmToDiveLot(Sim s)
        {
            VisitCommunityLot v = s.CurrentInteraction as VisitCommunityLot;
            return v != null && v.Target != null && v.Target.IsDivingLot;
        }

        public class DvmLadderHook
        {
            public static bool LadderHook(Sim s)
            {
                bool r = LadderOrig(s);
                if (r) return r;
                try
                {
                    Houseboat h = DvmStuckOn(s);
                    if (!DvmLadder(h != null, h != null, h != null && h.CurrentStatus == Houseboat.Status.StationaryAtSea, h != null && DvmToDiveLot(s)) || !DvmTry("mermaidleaveboat", kDvmBoat)) return r;
                    DvmDone(true, kDvmBoat);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmBoat + 2]++; }
                return r;
            }
            public static bool LadderOrig(Sim s) { return false; }
        }

        public class DvmOffHook
        {
            // Under way there is no ladder: she takes a boat, with the option EA sets for a mermaid on her way to a dive lot.
            public static bool OffHook(GameObject routingObject, Route r, Lot houseboatLot, Houseboat houseboat, HouseboatJig houseboatJig)
            {
                try
                {
                    if (r != null && !r.GetOption2(Route.RouteOption2.EnablePlanningAsBoat) && DvmStuckOn(routingObject as Sim) == houseboat && houseboat != null && DvmTry("mermaidleaveboat", kDvmBoat))
                    {
                        r.SetOption2(Route.RouteOption2.EnablePlanningAsBoat, true);
                        DvmDone(r.GetOption2(Route.RouteOption2.EnablePlanningAsBoat), kDvmBoat);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmBoat + 2]++; }
                return OffOrig(routingObject, r, houseboatLot, houseboat, houseboatJig);
            }
            public static bool OffOrig(GameObject routingObject, Route r, Lot houseboatLot, Houseboat houseboat, HouseboatJig houseboatJig) { return false; }
        }

        // ---- divetired -------------------------------------------------------------------------------------------------------

        static bool DvmIsTired(Sim s) { return s.BuffManager != null && s.BuffManager.HasAnyElement(BuffNames.Fatigued, BuffNames.Exhausted, BuffNames.ExhaustedPet); }  // GetInPool's list

        public class DvmTiredHook
        {
            public bool TestHook(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!r || !isAutonomous || actor == null) return r;
                try
                {
                    if (DvmRefuse(r, isAutonomous, DvmIsTired(actor), actor.SimDescription.IsMatureMermaid) && DvmTry("divetired", kDvmTired)) { DvmDone(true, kDvmTired); return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmTired + 2]++; }
                return r;
            }
            public bool TestOrig(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- diveagain -------------------------------------------------------------------------------------------------------

        class DvmDive { public bool Ordered, Retro; }
        class DvmPause { public Sim Sim; public Lot Lot; public bool Retro; public float LastOrder; public int Looks; }
        static readonly Dictionary<ulong, DvmDive> sDvmDown = new Dictionary<ulong, DvmDive>();  // Sims under water now, how their dive began; of this session only
        static readonly List<DvmPause> sDvmPauses = new List<DvmPause>();

        // ScubaDive.Run calls StartBubbleEffects right after it sets the diving posture.
        public class DvmDownHook
        {
            public void BubbleHook()
            {
                try
                {
                    Sim s = sDvmDiver.GetValue(this) as Sim;
                    ScubaDive i = s != null ? s.CurrentInteraction as ScubaDive : null;
                    if (i != null && s.IsSelectable)
                    {
                        DvmDive d = new DvmDive();
                        d.Ordered = !i.Autonomous;
                        d.Retro = (bool)sDvmRetro.GetValue(i);
                        sDvmDown[s.ObjectId.Value] = d;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmAgain + 2]++; }
                BubbleOrig();
            }
            public void BubbleOrig() { }
        }

        public class DvmUpHook
        {
            public void ExitHook()
            {
                Sim s = null;
                DvmDive d = null;
                bool air = false;
                try
                {
                    s = sDvmDiver.GetValue(this) as Sim;
                    if (s != null && sDvmDown.TryGetValue(s.ObjectId.Value, out d))
                    {
                        sDvmDown.Remove(s.ObjectId.Value);
                        InteractionInstance i = s.CurrentInteraction;
                        // out of air, and not on the player's own "Return to Surface" (the pie menu marks its orders)
                        air = i != null && sDvmUp.IsInstanceOfType(i) && s.BuffManager.HasElement(BuffNames.GaspingForAir) && !i.GetInteractionParameters().UserDirected;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmAgain + 2]++; }
                ExitOrig();
                try { if (d != null && d.Ordered && air) DvmBreathe(s, d.Retro); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmAgain + 2]++; }
            }
            public void ExitOrig() { }
        }

        static void DvmBreathe(Sim s, bool retro)
        {
            BuffInstance pause = s.BuffManager.GetElement(BuffNames.Repressurizing);
            if (pause == null || !s.IsSelectable) return;
            sDvmPauses.RemoveAll(delegate(DvmPause x) { return x.Sim == s; });
            DvmPause p = new DvmPause();
            p.Sim = s; p.Lot = s.LotCurrent; p.Retro = retro; p.LastOrder = s.TimeOfLastUserDirectedAction;
            sDvmPauses.Add(p);
            DvmLookIn(pause.mTimeoutCount);
        }

        static void DvmLookIn(float minutes)
        {
            if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(Math.Max(1f, minutes + 1f), TimeUnit.Minutes, DvmLook, "Ts3Fixes.diveagain", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        // Anything the needs panel shows as bad, or tired. A dive must not start then.
        static bool DvmNeedsLow(Sim s)
        {
            foreach (BuffInstance b in s.BuffManager.Buffs) if (b.mBuff != null && b.mBuff.PermaMoodlet && b.mEffectValue < 0) return true;
            return DvmIsTired(s) || s.Motives.InMotiveDistress;
        }

        // The end of a pause (alarm; also from the forced repro).
        public static void DvmLook()
        {
            foreach (DvmPause p in new List<DvmPause>(sDvmPauses))
            {
                try
                {
                    Sim s = p.Sim;
                    BuffInstance pause = s != null && !s.HasBeenDestroyed ? s.BuffManager.GetElement(BuffNames.Repressurizing) : null;
                    if (pause != null && ++p.Looks < 10) { DvmLookIn(pause.mTimeoutCount); continue; }
                    sDvmPauses.Remove(p);
                    if (s == null || s.HasBeenDestroyed || pause != null || !s.IsSelectable || s.InteractionQueue == null) continue;
                    bool ordered = s.TimeOfLastUserDirectedAction != p.LastOrder;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Autonomous) ordered = true;
                    SwimmingInPool sw = s.Posture as SwimmingInPool;
                    SittingInBoat sb = s.Posture as SittingInBoat;
                    Boat b = sb != null ? sb.Container as Boat : null;
                    bool there = s.LotCurrent == p.Lot && ScubaDiving.ScubaTest(s, p.Lot) && (sw != null && sw.ContainerIsOcean || b != null && b.RoutingComponent != null && !b.RoutingComponent.IsRouting);
                    GreyedOutTooltipCallback why = null;
                    if (!DvmGoOn(true, true, ordered, DvmNeedsLow(s), there && ScubaDiving.ScubaTestTooltips(s, p.Lot, ref why)) || !DvmTry("diveagain", kDvmAgain)) continue;
                    ScubaDive again = (ScubaDive)ScubaDive.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (p.Retro) again.SetRetroOutfit();
                    DvmDone(s.InteractionQueue.Add(again), kDvmAgain);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDvmAgain + 2]++; }
            }
        }
    }
}
