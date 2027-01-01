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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Divers and mermaids (docs/11101). No tuning value changes. [verified, decompiled] unless marked.
    // Counters are would / fixed / errors. 98030-98032 are spare (mermaidleaveboat, removed 2026-12-25).
    //
    //   divetired        [98033-98035] ON: a tired Sim does not dive of his own free will (EA's rule for pools)
    //   diveagain        [98036-98038] ON: a dive the player ordered goes on after the pause for breath
    public static partial class Fixes
    {
        const int kDvmTired = 98033, kDvmAgain = 98036;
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
            if (ShortcutOn("divetired") && DvmHave("divetired", sDvmDef, "ScubaDive.Definition"))
                Patch(sDvmDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(DvmTiredHook), "TestHook", "TestOrig");
            if (ShortcutOn("diveagain") && DvmHave("diveagain", sDvmRetro, "ScubaDive.mRetroOutfit") && DvmHave("diveagain", sDvmDiver, "ScubaDiving.mSim"))
                Patch(typeof(ScubaDiving), "StartBubbleEffects", Type.EmptyTypes, typeof(DvmDownHook), "BubbleHook", "BubbleOrig");
            if (ShortcutOn("diveagain") && DvmHave("diveagain", sDvmUp, "EndScubaDive") && DvmHave("diveagain", sDvmDiver, "ScubaDiving.mSim"))
                Patch(typeof(ScubaDiving), "OnExitPosture", Type.EmptyTypes, typeof(DvmUpHook), "ExitHook", "ExitOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // divetired: refuse EA's pass? Only an autonomous choice of a tired Sim who is no grown mermaid.
        internal static bool DvmRefuse(bool eaPass, bool autonomous, bool tired, bool grownMermaid) { return eaPass && autonomous && tired && !grownMermaid; }

        // diveagain: does the order go on? The player's own dive, ended by the air and not by him, no order since, all needs fine, still at the place.
        internal static bool DvmGoOn(bool ordered, bool endedByAir, bool newOrder, bool needsLow, bool there) { return ordered && endedByAir && !newOrder && !needsLow && there; }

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

        // An order of the player? EA's flag UserDirected is on all he picks in a pie menu and on what follows from it. The home button and
        // a yes to an invitation lack it, but have the level UserDirected. The reactions of EA have neither, though they are not
        // autonomous. A talk that another Sim begins gives him the other half of it, of the same level.
        internal static bool DvmPlayers(bool autonomous, bool flag, bool level, bool otherHalf) { return !autonomous && (flag || level && !otherHalf); }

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
                    bool ordered = s.TimeOfLastUserDirectedAction != p.LastOrder, other = false;
                    foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    {
                        if (i == null || i.Autonomous) continue;
                        if (DvmPlayers(false, i.GetInteractionParameters().UserDirected, i.GetPriority().Level == InteractionPriorityLevel.UserDirected, i is SocialInteractionB)) ordered = true;
                        else other = true;
                    }
                    if (other && !ordered && ++p.Looks < 10) { sDvmPauses.Add(p); DvmLookIn(0f); continue; }  // a reaction: it only has to end first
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
