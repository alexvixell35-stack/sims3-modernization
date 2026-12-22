using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Trips through the time portal (docs/11401). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   tripquestlater     [101060-101062] the quests a trip ends are cancelled when it takes place, for every traveller, not before
    //   futurehomefallback [101063-101065] the family comes home from the future also when no portal brings it
    //   ridemodecarry      [101066-101068] a hoverboard or jetpack that is in use stays in use over a trip
    //   portalcells        [101069-101071] a Sim told to collect a power cell goes on until the portal can be repaired
    //   portalon           [101072-101074] "Travel" works on a portal that is switched off: the Sim switches it on first
    public static partial class Fixes
    {
        const int kFtpQuest = 101060, kFtpHome = 101063, kFtpRide = 101066, kFtpCells = 101069, kFtpOn = 101072;
        const BindingFlags kFtpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FtpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FtpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FtpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FtpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sFtpTravel = typeof(TimePortal).GetNestedType("Travel", kFtpAll), sFtpWith = typeof(TimePortal).GetNestedType("TravelWith", kFtpAll), sFtpArrive = typeof(TimePortal).GetNestedType("Arrive", kFtpAll);
        static readonly FieldInfo sFtpBanned = typeof(TimePortal).GetField("kBannedOpportunities", kFtpAll), sFtpState = typeof(TimePortal).GetField("mCurState", kFtpAll),
            sFtpFrom = typeof(ReturnHomeBehaviorInHomeWorld).GetField("mReturningFromWorld", kFtpAll), sFtpBack = typeof(ReturnHomeBehaviorInHomeWorld).GetField("mCarTravelers", kFtpAll),
            sFtpAlways = typeof(Hoverboard).GetField("mUsingHoverboardAlways", kFtpAll), sFtpOnLot = typeof(Hoverboard).GetField("mUsingHoverboardOnLot", kFtpAll), sFtpJet = typeof(Jetpack).GetField("mUsingJetpack", kFtpAll),
            sFtpCells = typeof(PowerCell).GetField("sPowerCells", kFtpAll);

        static readonly object sFtpActive = sFtpState == null ? null : Enum.Parse(sFtpState.FieldType, "Active");

        static void ApplyFutureTrips()
        {
            bool trips = FtpHave("tripquestlater, portalon", sFtpTravel, "TimePortal.Travel") && FtpHave("tripquestlater, portalon", sFtpWith, "TimePortal.TravelWith");
            if (trips && ShortcutOn("tripquestlater") && FtpHave("tripquestlater", sFtpBanned, "TimePortal.kBannedOpportunities"))
            {
                Patch(typeof(OpportunityManager), "CancelOpportunity", new Type[] { typeof(OpportunityNames) }, typeof(FtpCancelHook), "CancelHook", "CancelOrig");  // for tripquestlater
                Patch(typeof(TravelUtil), "FinalBoardingCall", new Type[] { typeof(Household), typeof(List<Sim>), typeof(WorldName), typeof(bool) }, typeof(FtpBoardHook), "BoardHook", "BoardOrig");
                Patch(typeof(GameStates), "ReturnFromVacationWorld", Type.EmptyTypes, typeof(FtpReturnHook), "ReturnHook", "ReturnOrig");
                Patch(sFtpWith, "CheckOpportunities", new Type[] { typeof(List<Sim>) }, typeof(FtpCheckHook), "CheckHook", "CheckOrig");
            }
            if (trips && (ShortcutOn("tripquestlater") || ShortcutOn("portalon")))
            {
                Patch(sFtpTravel, "Run", Type.EmptyTypes, typeof(FtpTravelRun), "RunHook", "RunOrig");  // for tripquestlater
                Patch(sFtpWith, "Run", Type.EmptyTypes, typeof(FtpWithRun), "RunHook", "RunOrig");  // for tripquestlater
            }
            Type a = trips ? sFtpTravel.GetNestedType("Definition", kFtpAll) : null, b = trips ? sFtpWith.GetNestedType("Definition", kFtpAll) : null;
            if (ShortcutOn("portalon") && FtpHave("portalon", sFtpState, "TimePortal.mCurState") && FtpHave("portalon", a, "TimePortal.Travel.Definition") && FtpHave("portalon", b, "TimePortal.TravelWith.Definition"))
            {
                Type[] ask = { typeof(Sim), typeof(TimePortal), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(a, "Test", ask, typeof(FtpTravelTest), "TestHook", "TestOrig");  // for portalon
                Patch(b, "Test", ask, typeof(FtpWithTest), "TestHook", "TestOrig");
            }
            if (ShortcutOn("futurehomefallback") && FtpHave("futurehomefallback", sFtpFrom, "ReturnHomeBehaviorInHomeWorld.mReturningFromWorld") && FtpHave("futurehomefallback", sFtpBack, "ReturnHomeBehaviorInHomeWorld.mCarTravelers")
                && FtpHave("futurehomefallback", sFtpArrive, "TimePortal.Arrive"))
                Patch(typeof(ReturnHomeBehaviorInHomeWorld), "SetupReturnHomeInteractions", Type.EmptyTypes, typeof(FtpHomeHook), "HomeHook", "HomeOrig");  // for futurehomefallback
            if (ShortcutOn("ridemodecarry") && FtpHave("ridemodecarry", sFtpAlways, "Hoverboard.mUsingHoverboardAlways") && FtpHave("ridemodecarry", sFtpOnLot, "Hoverboard.mUsingHoverboardOnLot") && FtpHave("ridemodecarry", sFtpJet, "Jetpack.mUsingJetpack"))
            {
                Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(FtpCarryHook), "ExportHook", "ExportOrig");  // for ridemodecarry
                Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(FtpCarryHook), "ImportHook", "ImportOrig");
                Type[] put = { typeof(IGameObject), typeof(Inventory) };
                Patch(typeof(Hoverboard), "StopUsingHoverboard", put, typeof(FtpBoardIn), "InHook", "InOrig");
                Patch(typeof(Jetpack), "OnAddToInventoryEvent", put, typeof(FtpJetIn), "InHook", "InOrig");
            }
            if (ShortcutOn("portalcells") && FtpHave("portalcells", sFtpCells, "PowerCell.sPowerCells"))
                Patch(typeof(PowerCell.CollectPowerCell), "Run", Type.EmptyTypes, typeof(FtpCellRun), "RunHook", "RunOrig");  // for portalcells
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The use mode of a ride as one number, and back: 1 = hoverboard on lots, 2 = hoverboard always, 4 = jetpack.
        internal static int FtpMode(bool onLot, bool always, bool jet) { return (onLot ? 1 : 0) | (always ? 2 : 0) | (jet ? 4 : 0); }

        // Does the Sim fetch another power cell? missing: how many the repair still needs.
        internal static bool FtpMore(bool got, bool order, int missing, bool cancelled, bool need, bool othersWait) { return got && order && missing > 0 && !cancelled && !need && !othersWait; }

        // ---- tripquestlater ----------------------------------------------------------------------------------------------

        // One trip that is being made. Held: the quests EA wanted to cancel before the walk to the portal.
        public sealed class FtpTrip
        {
            public ObjectGuid Task;
            public Sim Who;
            public TimePortal Portal;
            public List<OpportunityManager> Held = new List<OpportunityManager>();
            public List<OpportunityNames> Names = new List<OpportunityNames>();
            public int Lost;     // cancelled at once (switch off)
            public bool Going;   // nothing can stop the trip any more
        }

        static readonly List<FtpTrip> sFtpTrips = new List<FtpTrip>();

        public static FtpTrip FtpIn(Sim who, TimePortal portal)
        {
            FtpTrip t = new FtpTrip();
            t.Task = Simulator.CurrentTask; t.Who = who; t.Portal = portal;
            if (sFtpTrips.Count > 8) sFtpTrips.Clear();  // Sims that were destroyed on the way
            sFtpTrips.Add(t);
            return t;
        }

        public static void FtpOut(FtpTrip t)
        {
            sFtpTrips.Remove(t);
            if (t.Going) return;
            if (t.Held.Count > 0) FtpDone(t.Held[0].HasOpportunity(t.Names[0]), kFtpQuest);  // nobody left: the quests stay
            else if (t.Lost > 0) PatchCounters()[kFtpQuest]++;
        }

        static FtpTrip FtpNow()
        {
            if (sFtpTrips.Count == 0) return null;
            ObjectGuid task = Simulator.CurrentTask;
            foreach (FtpTrip t in sFtpTrips) if (t.Task == task) return t;
            return null;
        }

        // The trip takes place: the quests end now, for everybody who goes along.
        static void FtpGo(IEnumerable<Sim> others, bool home)
        {
            FtpTrip t = FtpNow();
            if (t == null || t.Going) return;
            t.Going = true;
            try
            {
                if (!ShortcutOn("tripquestlater")) return;
                for (int i = 0; i < t.Held.Count; i++) t.Held[i].CancelOpportunity(t.Names[i]);
                List<Sim> all = new List<Sim>(others);
                if (!all.Contains(t.Who)) all.Add(t.Who);
                if (t.Portal != null) t.Portal.RemoveBannedOpportunities(all);  // EA's list; it takes only the first quest of each Sim before
                if (home) foreach (Sim s in all) if (s.OpportunityManager != null && s.OpportunityManager.HasOpportunity(OpportunityNames.EP11_RecalibrateDefenseGrid)) s.OpportunityManager.CancelOpportunity(OpportunityNames.EP11_RecalibrateDefenseGrid);
                if (t.Held.Count > 0) FtpDone(!t.Held[0].HasOpportunity(t.Names[0]), kFtpQuest);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFtpQuest + 2]++; }
        }

        public class FtpCancelHook
        {
            public bool CancelHook(OpportunityNames guid)
            {
                FtpTrip t = FtpNow();
                if (t == null || t.Going) return CancelOrig(guid);
                if (!ShortcutOn("tripquestlater")) { t.Lost++; return CancelOrig(guid); }
                t.Held.Add((OpportunityManager)(object)this);
                t.Names.Add(guid);
                return true;
            }
            public bool CancelOrig(OpportunityNames guid) { return false; }
        }

        public class FtpBoardHook
        {
            // EA's last check before it leaves for the future
            public static bool BoardHook(Household h, List<Sim> all, WorldName world, bool move)
            {
                bool r = BoardOrig(h, all, world, move);
                if (r && FtpNow() != null) FtpGo(all, false);
                return r;
            }
            public static bool BoardOrig(Household h, List<Sim> all, WorldName world, bool move) { return false; }
        }

        public class FtpReturnHook
        {
            // the way home: the whole household goes
            public static void ReturnHook()
            {
                FtpTrip t = FtpNow();
                if (t != null && t.Who != null && t.Who.Household != null) FtpGo(t.Who.Household.Sims, true);
                ReturnOrig();
            }
            public static void ReturnOrig() { }
        }

        public class FtpCheckHook
        {
            // EA adds a second quest of the same Sim under the same key, and the trip ends in an error. The first one stands for both.
            private Dictionary<Sim, OpportunityNames> CheckHook(List<Sim> sims)
            {
                bool twice = false;
                Dictionary<Sim, OpportunityNames> d = new Dictionary<Sim, OpportunityNames>();
                try
                {
                    List<Sim> all = new List<Sim>(sims);
                    all.Add(((InteractionInstance)(object)this).InstanceActor);
                    foreach (Sim s in all)
                        foreach (OpportunityNames o in (OpportunityNames[])sFtpBanned.GetValue(null))
                        {
                            if (s.OpportunityManager == null || !s.OpportunityManager.HasOpportunity(o)) continue;
                            if (d.ContainsKey(s)) twice = true;
                            else d.Add(s, o);
                        }
                    if (twice && FtpTry("tripquestlater", kFtpQuest)) { PatchCounters()[kFtpQuest + 1]++; return d; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFtpQuest + 2]++; }
                return CheckOrig(sims);
            }
            private Dictionary<Sim, OpportunityNames> CheckOrig(List<Sim> sims) { return null; }
        }

        // The start of a trip; null = it does not take place.
        static FtpTrip FtpStart(object self)
        {
            InteractionInstance i = (InteractionInstance)self;
            TimePortal p = i.Target as TimePortal;
            return p != null && !p.Active && !FtpSwitchOn(p, i) ? null : FtpIn(i.InstanceActor, p);
        }

        public class FtpTravelRun
        {
            public bool RunHook()
            {
                FtpTrip t = FtpStart(this);
                if (t == null) return false;
                try { return RunOrig(); }
                finally { FtpOut(t); }
            }
            public bool RunOrig() { return false; }
        }

        public class FtpWithRun
        {
            public bool RunHook()
            {
                FtpTrip t = FtpStart(this);
                if (t == null) return false;
                try { return RunOrig(); }
                finally { FtpOut(t); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- portalon ----------------------------------------------------------------------------------------------------

        // The Sim switches the portal on, as "Inspect" does. False: the trip is off (no way, cancelled, broken meanwhile).
        static bool FtpSwitchOn(TimePortal p, InteractionInstance i)
        {
            if (!ShortcutOn("portalon")) return true;  // EA's Run goes on as before
            p.OpenPortalIfNotActive(p, i.InstanceActor);
            FtpDone(p.Active || i.InstanceActor.HasExitReason(ExitReason.Default), kFtpOn);
            return p.Active;
        }

        // EA's test, asked as if the portal were on. Only for an order.
        static bool FtpAskOn(TimePortal p, bool isAutonomous)
        {
            return !isAutonomous && p != null && !p.Active && !p.InUse;
        }

        public class FtpTravelTest
        {
            protected bool TestHook(Sim a, TimePortal target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!FtpAskOn(target, isAutonomous)) return TestOrig(a, target, isAutonomous, ref tip);
                object was = sFtpState.GetValue(target);
                bool r;
                sFtpState.SetValue(target, sFtpActive);  // no effects: only the field, and only inside this call
                try { r = TestOrig(a, target, isAutonomous, ref tip); }
                finally { sFtpState.SetValue(target, was); }
                return r && FtpTry("portalon", kFtpOn);
            }
            protected bool TestOrig(Sim a, TimePortal target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class FtpWithTest
        {
            protected bool TestHook(Sim a, TimePortal target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!FtpAskOn(target, isAutonomous)) return TestOrig(a, target, isAutonomous, ref tip);
                object was = sFtpState.GetValue(target);
                bool r;
                sFtpState.SetValue(target, sFtpActive);
                try { r = TestOrig(a, target, isAutonomous, ref tip); }
                finally { sFtpState.SetValue(target, was); }
                return r && FtpTry("portalon", kFtpOn);
            }
            protected bool TestOrig(Sim a, TimePortal target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- futurehomefallback ------------------------------------------------------------------------------------------

        public class FtpHomeHook
        {
            // For a return from the future EA asks the departure portal and then leaves in every case.
            private static void HomeHook()
            {
                List<SimDescription> back = null;
                try { if ((WorldType)sFtpFrom.GetValue(null) == WorldType.Future) back = sFtpBack.GetValue(null) as List<SimDescription>; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFtpHome + 2]++; }
                HomeOrig();
                if (back != null) FtpBring(back);
            }
            private static void HomeOrig() { }
        }

        // Nobody was told to arrive: the family appears at home, as EA does it on the way out when there is no portal.
        public static void FtpBring(List<SimDescription> back)
        {
            try
            {
                List<Sim> l = new List<Sim>();
                foreach (SimDescription d in back) if (d != null && d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) l.Add(d.CreatedSim);
                foreach (Sim s in l)
                    if (s.CurrentInteraction != null && s.CurrentInteraction.GetType() == sFtpArrive || s.InteractionQueue != null && s.InteractionQueue.HasInteractionOfType(sFtpArrive)) return;
                if (l.Count == 0 || !FtpTry("futurehomefallback", kFtpHome)) return;
                foreach (Sim s in l)
                {
                    if (s.LotHome != null && s.LotCurrent != s.LotHome) s.AttemptToPutInSafeLocation(true);
                    VisualEffect v = VisualEffect.Create("repoTeleport");
                    v.SetPosAndOrient(s.Position, s.ForwardVector, s.UpVector);
                    v.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
                    s.FadeIn();
                }
                PatchCounters()[kFtpHome + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFtpHome + 2]++; }
        }

        // ---- ridemodecarry -----------------------------------------------------------------------------------------------

        const uint kFtpKeyRide = 0x71F0B001u;  // our own key; EA's readers skip unknown ones
        static readonly Dictionary<ulong, int> sFtpRides = new Dictionary<ulong, int>();  // object that came in with a mode -> the mode, until it is in the inventory

        static int FtpRide(object o)
        {
            if (o is Hoverboard) return FtpMode((bool)sFtpOnLot.GetValue(o), (bool)sFtpAlways.GetValue(o), false);
            return o is Jetpack ? FtpMode(false, false, (bool)sFtpJet.GetValue(o)) : 0;
        }

        public class FtpCarryHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w)
            {
                bool ok = ExportOrig(keys, ids, w);
                object o = this;
                if (!(o is Hoverboard) && !(o is Jetpack)) return ok;
                try
                {
                    int m = ((GameObject)o).InInventory ? FtpRide(o) : 0;
                    if (m != 0 && FtpTry("ridemodecarry", kFtpRide)) w.WriteInt32(kFtpKeyRide, m);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFtpRide + 2]++; }
                return ok;
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter w) { return false; }

            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r)
            {
                bool ok = ImportOrig(keys, ids, r);
                object o = this;
                if (!(o is Hoverboard) && !(o is Jetpack) || !ShortcutOn("ridemodecarry")) return ok;
                try
                {
                    int m;
                    if (!r.ReadInt32(kFtpKeyRide, out m, 0) || m == 0) return ok;
                    if (sFtpRides.Count > 64) sFtpRides.Clear();
                    sFtpRides[((GameObject)o).ObjectId.Value] = m;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFtpRide + 2]++; }
                return ok;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader r) { return false; }
        }

        // EA switches the mode off when an object comes into an inventory; the one that was carried over comes back once.
        static void FtpPutBack(object o)
        {
            if (sFtpRides.Count == 0) return;
            try
            {
                int m;
                ulong id = ((GameObject)o).ObjectId.Value;
                if (!sFtpRides.TryGetValue(id, out m)) return;
                sFtpRides.Remove(id);
                if (o is Hoverboard) { sFtpOnLot.SetValue(o, (m & 1) != 0); sFtpAlways.SetValue(o, (m & 2) != 0); }
                else sFtpJet.SetValue(o, (m & 4) != 0);
                FtpDone(FtpRide(o) == m, kFtpRide);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFtpRide + 2]++; }
        }

        public class FtpBoardIn
        {
            private void InHook(IGameObject o, Inventory inv) { InOrig(o, inv); FtpPutBack(this); }
            private void InOrig(IGameObject o, Inventory inv) { }
        }

        public class FtpJetIn
        {
            private void InHook(IGameObject o, Inventory inv) { InOrig(o, inv); FtpPutBack(this); }
            private void InOrig(IGameObject o, Inventory inv) { }
        }

        // ---- portalcells -------------------------------------------------------------------------------------------------

        public class FtpCellRun
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim s = i.InstanceActor;
                    int missing = HelpTimeTravelerOpportunity1.kNumPowerCellsToFixTimePortal - PowerCell.CollectPowerCell.PowerCellsCollected;
                    if (!FtpMore(r, !i.Autonomous, missing, i.Cancelled || (s.ExitReason & ExitReason.Canceled) != ExitReason.None, UrgentNeed(s), s.InteractionQueue.Count > 1)) return r;
                    PowerCell best = null;
                    float near = float.MaxValue;
                    foreach (PowerCell c in (List<PowerCell>)sFtpCells.GetValue(null))
                    {
                        if (c == null || c == i.Target || c.HasBeenDestroyed || !c.InWorld || c.InUse || c.InInventory || c.LotCurrent != s.LotCurrent) continue;
                        float d = c.GetDistanceToObject(s);
                        if (d < near) { near = d; best = c; }
                    }
                    InteractionInstance n = best != null ? PowerCell.CollectPowerCell.PickUpSingleton.CreateInstance(best, s, i.GetPriority(), false, true) : null;
                    if (n != null && n.Test() && FtpTry("portalcells", kFtpCells)) FtpDone(s.InteractionQueue.AddNext(n), kFtpCells);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFtpCells + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
