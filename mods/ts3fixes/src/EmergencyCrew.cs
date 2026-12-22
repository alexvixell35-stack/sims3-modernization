using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Fire department, police and burglar (docs/9400). Five switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   emergencyfirst    [81000-81002] a call to the fire department or the police is the next service in the round
    //   firecrew          [81003-81005] every firefighter the fire needs is sent at once, up to four in one engine
    //   burglarwaitcop    [81006-81008] a beaten burglar waits for the officer who is on the way
    //   firefighterwalk   [81009-81011] a firefighter stops running when the fire is out, and does not run off duty
    //   firefinetwice     [81012-81014] the fine for a false call is one step, not two
    public static partial class Fixes
    {
        const int kEcrFirst = 81000, kEcrCrew = 81003, kEcrWait = 81006, kEcrWalk = 81009, kEcrFine = 81012;
        const BindingFlags kEcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). EcrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool EcrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void EcrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool EcrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sEcrRound = typeof(Services).GetField("mServiceIndex", kEcrAll), sEcrRoundOf = typeof(Services).GetField("sInstance", kEcrAll),
            sEcrTiles = typeof(Firefighter).GetField("kNumTilesPerFirefighter", kEcrAll);
        static readonly Type sEcrMeta = typeof(Firefighter).Assembly.GetType("Sims3.Gameplay.Services.FakeMetaAutonomy");
        static readonly MethodInfo sEcrMax = typeof(Service).GetMethod("GetMaxNumNPCsInPool", kEcrAll, null, Type.EmptyTypes, null),
            sEcrOut = typeof(Lot).GetMethod("RemoveAllFires", kEcrAll, null, Type.EmptyTypes, null), sEcrCharge = typeof(ServiceSituation).GetMethod("ChargeForService", kEcrAll, null, new Type[] { typeof(Callback) }, null);
        delegate int EcrIntFn();
        delegate void EcrVoidFn();
        delegate void EcrChargeFn(Callback done);
        static Sim sEcrDriver;       // the firefighter who drives the engine that is being manned
        static long sEcrTick;        // when he got the order; the others join only in that same tick, before he starts
        static bool sEcrWorld;
        static AlarmHandle sEcrLook = AlarmHandle.kInvalidHandle;

        static void ApplyEmergencyCrew()
        {
            if (ShortcutOn("emergencyfirst") && EcrHave("emergencyfirst", sEcrRound, "Services.mServiceIndex") && EcrHave("emergencyfirst", sEcrRoundOf, "Services.sInstance"))
                Patch(typeof(Service), "MakeServiceRequest", new Type[] { typeof(Lot), typeof(bool), typeof(ObjectGuid), typeof(bool), typeof(int) }, typeof(EcrFirstHook), "AskHook", "AskOrig");
            if (ShortcutOn("firecrew") && EcrHave("firecrew", sEcrTiles, "Firefighter.kNumTilesPerFirefighter") && EcrHave("firecrew", sEcrMax, "Service.GetMaxNumNPCsInPool"))
            {
                Patch(typeof(Firefighter), "InternalCreateSituation", new Type[] { typeof(Lot), typeof(Sim), typeof(int), typeof(ObjectGuid) }, typeof(EcrCrewHook), "MakeHook", "MakeOrig");
                Patch(typeof(ServiceSituation), "DoRouteToLot", new Type[] { typeof(Callback), typeof(Callback), typeof(Callback), typeof(float) }, typeof(EcrCrewHook), "RouteHook", "RouteOrig");
                Patch(typeof(FirefighterSituation), "CleanUp", Type.EmptyTypes, typeof(EcrCrewHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("burglarwaitcop"))
            {
                Patch(typeof(BurglarSituation), "SetToLeavingUnsuccessfulState", new Type[] { typeof(Sim) }, typeof(EcrWaitHook), "FleeHook", "FleeOrig");
                if (!sEcrWorld)
                {
                    sEcrWorld = true;
                    World.OnWorldLoadFinishedEventHandler += delegate
                    {
                        try { sEcrLook = AlarmHandle.kInvalidHandle; EcrWatch(); }  // a burglar who waited when the game was saved
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kEcrWait + 2]++; }
                    };
                }
            }
            if (ShortcutOn("firefighterwalk") && EcrHave("firefighterwalk", sEcrMeta, "FakeMetaAutonomy"))
            {
                Patch(sEcrMeta, "UpdateCreatedSim", new Type[] { typeof(Sim) }, typeof(EcrOffDutyHook), "UpdateHook", "UpdateOrig");
                Patch(typeof(FirefighterSituation.HangAroundBeforeLeaving), "Init", new Type[] { typeof(FirefighterSituation) }, typeof(EcrDoneHook), "InitHook", "InitOrig");
                Patch(typeof(FirefighterSituation), "SetToLeave", Type.EmptyTypes, typeof(EcrLeaveHook), "LeaveHook", "LeaveOrig");
            }
            if (ShortcutOn("firefinetwice") && EcrHave("firefinetwice", sEcrCharge, "ServiceSituation.ChargeForService") && EcrHave("firefinetwice", sEcrOut, "Lot.RemoveAllFires"))
                Patch(typeof(FirefighterSituation), "ChargeForService", new Type[] { typeof(Callback) }, typeof(EcrFineHook), "ChargeHook", "ChargeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is one more firefighter needed after "sent" of them? EA's own number: one for every "tiles" burning tiles.
        internal static bool EcrMore(int fires, int tiles, int sent, int max) { return tiles > 0 && sent < max && sent < (int)Math.Ceiling((double)fires / tiles); }

        // Where the round stands after the service at "from" was moved to be the next one (round = the next index before).
        internal static int EcrRoundAfter(int from, int round) { return from < round ? round - 1 : round; }

        // ---- emergencyfirst --------------------------------------------------------------------------------------------------

        // The round asks one service per step. The called service is moved to the place of the next one; no other is left out.
        static void EcrNext(Service s)
        {
            object round = sEcrRoundOf.GetValue(null);
            List<Service> all = Services.AllServices;
            int from = all.IndexOf(s), next = round == null ? -1 : (int)sEcrRound.GetValue(round);
            if (from < 0 || next < 0 || next > all.Count || from == next || next == all.Count && from == 0 || !EcrTry("emergencyfirst", kEcrFirst)) return;
            next = EcrRoundAfter(from, next);
            all.RemoveAt(from);
            all.Insert(next, s);
            sEcrRound.SetValue(round, next);
            EcrDone(all[(int)sEcrRound.GetValue(round)] == s, kEcrFirst);
        }

        public class EcrFirstHook
        {
            public void AskHook(Lot lot, bool active, ObjectGuid simRequestingService, bool bImmediate, int numSimsToRequest)
            {
                Service s = (Service)(object)this;
                bool call = false;
                try { call = active && s.IsEmergencyService && !s.IsServiceRequested(lot); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrFirst + 2]++; }
                AskOrig(lot, active, simRequestingService, bImmediate, numSimsToRequest);
                try { if (call && s.IsServiceRequested(lot)) EcrNext(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrFirst + 2]++; }
            }
            public void AskOrig(Lot lot, bool active, ObjectGuid simRequestingService, bool bImmediate, int numSimsToRequest) { }
        }

        // ---- firecrew --------------------------------------------------------------------------------------------------------

        static DriveToLotInServiceCar.Definition EcrDrive(Sim s)
        {
            InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
            return i == null ? null : i.InteractionDefinition as DriveToLotInServiceCar.Definition;
        }

        // A seat in the engine that was called this very moment. EA leaves a third worker at the corner of the lot without an order.
        static bool EcrRide(FirefighterSituation f)
        {
            Sim a = sEcrDriver, w = f.Worker;
            if (a == null || a == w || sEcrTick != SimClock.CurrentTicks || a.HasBeenDestroyed || f.Immediate || w.SimDescription.VirtualLotHome != null || !ShortcutOn("firecrew")) return false;
            FirefighterSituation lead = ServiceSituation.FindServiceSituationInvolving(a) as FirefighterSituation;
            DriveToLotInServiceCar.Definition d = lead == null || lead.Lot != f.Lot ? null : EcrDrive(a);
            if (d == null || !d.StartOffscreen || d.Car == null || d.Workers != null && d.Workers.Count > d.Car.GetPassengerSlots().Length) return false;
            if (w.LotCurrent == f.Lot) w.SetPosition(Service.GetPositionInRandomLot(f.Lot));  // still hidden: EA's start place for workers, off the lot, or he would not get in
            if (d.Workers == null) { d.Workers = new List<Sim>(); d.Workers.Add(a); }
            d.Workers.Add(w);
            return true;
        }

        // The driver gave up for good: one of the others starts EA's own way with all who are left.
        static void EcrNewDriver(FirefighterSituation gone, Lot lot)
        {
            if (lot == null || gone.Service == null || !ShortcutOn("firecrew") || !GameStates.IsLiveState || !Simulator.CheckYieldingContext(false)) return;
            FirefighterSituation next = null;
            foreach (Sim s in gone.Service.GetSimsAssignedToLot(lot))
            {
                if (s == gone.Worker || s.HasBeenDestroyed) continue;
                FirefighterSituation f = ServiceSituation.FindServiceSituationInvolving(s) as FirefighterSituation;
                if (f == null || !(f.Child is ServiceSituation.RouteToLot<FirefighterSituation, FirefighterSituation.StartBusinessOrChargeFine>) || EcrDrive(s) != null) return;  // somebody is there or drives
                if (next == null) next = f;
            }
            if (next != null) next.SetState(new ServiceSituation.RouteToLot<FirefighterSituation, FirefighterSituation.StartBusinessOrChargeFine>(next));
        }

        public class EcrCrewHook
        {
            public ServiceSituation MakeHook(Lot assignedLot, Sim createdSim, int cost, ObjectGuid requestingSim)
            {
                Service s = (Service)(object)this;
                ServiceSituation r = MakeOrig(assignedLot, createdSim, cost, requestingSim);
                try
                {
                    if (r is FirefighterSituation && !s.AssignAnother
                        && EcrMore(assignedLot.FireManager.FireCount, (int)sEcrTiles.GetValue(null), s.NumSimsAssignedToLot(assignedLot) + 1, ((EcrIntFn)Bind(typeof(EcrIntFn), s, sEcrMax))())
                        && EcrTry("firecrew", kEcrCrew))
                    {
                        s.AssignAnother = true;  // EA's own way to send a second maid; the next one asks again
                        EcrDone(s.AssignAnother, kEcrCrew);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrCrew + 2]++; }
                return r;
            }
            public ServiceSituation MakeOrig(Lot assignedLot, Sim createdSim, int cost, ObjectGuid requestingSim) { return null; }

            public void RouteHook(Callback callbackOnStart, Callback callbackOnCompletion, Callback callbackOnFailure, float routeTime)
            {
                FirefighterSituation f = (object)this as FirefighterSituation;
                try { if (f != null && EcrRide(f)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrCrew + 2]++; }
                RouteOrig(callbackOnStart, callbackOnCompletion, callbackOnFailure, routeTime);
                if (f == null) return;
                sEcrDriver = f.Worker;
                sEcrTick = SimClock.CurrentTicks;
            }
            public void RouteOrig(Callback callbackOnStart, Callback callbackOnCompletion, Callback callbackOnFailure, float routeTime) { }

            public void EndHook()
            {
                FirefighterSituation f = (FirefighterSituation)(object)this;
                Lot lot = f.Lot;
                EndOrig();
                if (sEcrDriver == f.Worker) sEcrDriver = null;
                try { EcrNewDriver(f, lot); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrCrew + 2]++; }
            }
            public void EndOrig() { }
        }

        // ---- burglarwaitcop --------------------------------------------------------------------------------------------------

        // Is an officer on the way to this lot, or there and not leaving?
        static bool EcrCop(Lot lot, bool onTheWay)
        {
            Police p = Police.Instance;
            if (p == null || lot == null) return false;
            foreach (Sim s in p.GetSimsAssignedToLot(lot))
            {
                PoliceSituation c = ServiceSituation.FindServiceSituationInvolving(s) as PoliceSituation;
                if (c != null && !(c.Child is PoliceSituation.Leave) && (!onTheWay || s.LotCurrent != lot)) return true;
            }
            return false;
        }

        static Service EcrOf(ServiceType type)  // for the services that are internal to the game
        {
            foreach (Service s in Services.AllServices) if (s != null && s.ServiceType == type) return s;
            return null;
        }

        static List<BurglarSituation> EcrWaiting()
        {
            List<BurglarSituation> r = new List<BurglarSituation>();
            Service all = EcrOf(ServiceType.Burglar);
            if (all == null) return r;
            foreach (SimDescription d in all.Pool)
            {
                BurglarSituation b = d == null || d.CreatedSim == null ? null : ServiceSituation.FindServiceSituationInvolving(d.CreatedSim) as BurglarSituation;
                if (b != null && b.Child is BurglarSituation.WaitToBeApprehended) r.Add(b);
            }
            return r;
        }

        // The state has no way out of its own; its sibling "wait to be fought" looks every half hour whether an officer still comes.
        static void EcrWatch()
        {
            if (sEcrLook != AlarmHandle.kInvalidHandle || EcrWaiting().Count == 0) return;
            sEcrLook = AlarmManager.Global.AddAlarmRepeating(0.5f, TimeUnit.Hours, EcrLook, 0.5f, TimeUnit.Hours, "Ts3Fixes.burglarwaitcop", AlarmType.NeverPersisted, null);
        }

        public static void EcrLook()
        {
            try
            {
                List<BurglarSituation> all = EcrWaiting();
                bool more = false;
                foreach (BurglarSituation b in all)
                {
                    if (EcrCop(b.Lot, false)) more = true;
                    else b.SetToLeave();  // beaten, so without the goods
                }
                if (more) return;
                AlarmManager.Global.RemoveAlarm(sEcrLook);
                sEcrLook = AlarmHandle.kInvalidHandle;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kEcrWait + 2]++; }
        }

        public class EcrWaitHook
        {
            public static void FleeHook(Sim actor)
            {
                try
                {
                    BurglarSituation b = ServiceSituation.FindServiceSituationInvolving(actor) as BurglarSituation;
                    // EA has just told him to wait; an officer who is on the lot arrests him at once and never comes here
                    if (b != null && b.HasBeenDefeated && b.Child is BurglarSituation.WaitToBeApprehended && EcrCop(b.Lot, true) && EcrTry("burglarwaitcop", kEcrWait))
                    {
                        EcrWatch();
                        EcrDone(sEcrLook != AlarmHandle.kInvalidHandle, kEcrWait);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrWait + 2]++; }
                FleeOrig(actor);
            }
            public static void FleeOrig(Sim actor) { }
        }

        // ---- firefighterwalk -------------------------------------------------------------------------------------------------

        // Gives back the run that Firefighter.UpdateCreatedSim asks for. Between two states nothing else holds it.
        static void EcrWalk(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SimRoutingComponent == null || !s.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.FastRun) || !EcrTry("firefighterwalk", kEcrWalk)) return;
            s.UnrequestWalkStyle(Sim.WalkStyle.FastRun);
            EcrDone(!s.SimRoutingComponent.IsWalkStyleRequested(Sim.WalkStyle.FastRun), kEcrWalk);
        }

        public class EcrOffDutyHook
        {
            public void UpdateHook(Sim sim)
            {
                UpdateOrig(sim);
                try { if (sim != null && sim.SimDescription.CreatedByService is Firefighter) EcrWalk(sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrWalk + 2]++; }
            }
            public void UpdateOrig(Sim sim) { }
        }

        public class EcrDoneHook
        {
            public void InitHook(FirefighterSituation parent)
            {
                try { EcrWalk(parent.Worker); }  // when the fire starts again EA's fire states ask for the run themselves
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrWalk + 2]++; }
                InitOrig(parent);
            }
            public void InitOrig(FirefighterSituation parent) { }
        }

        public class EcrLeaveHook
        {
            public void LeaveHook()
            {
                LeaveOrig();
                try
                {
                    FirefighterSituation f = (FirefighterSituation)(object)this;
                    if (!(f.Child is FirefighterSituation.ExtinguishSim) && !(f.Child is FirefighterSituation.ExtinguishFire)) EcrWalk(f.Worker);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrWalk + 2]++; }
            }
            public void LeaveOrig() { }
        }

        // ---- firefinetwice ---------------------------------------------------------------------------------------------------

        public class EcrFineHook
        {
            public void ChargeHook(Callback callbackOnCompletion)
            {
                FirefighterSituation f = (FirefighterSituation)(object)this;
                Firefighter.FirefighterInformation v = null;
                bool fine = false;
                try
                {
                    // EA's own test for "the last firefighter of a false call"
                    fine = callbackOnCompletion != null && f.Lot != null && Firefighter.sFirefighterDictionary != null && Firefighter.sFirefighterDictionary.TryGetValue(f.Lot.LotId, out v)
                        && !v.ValidFirefighterRequest && v.FirefightersActiveOnLot.Count == 1 && v.FirefightersActiveOnLot.Contains(f.Worker)
                        && (v.KnownUnreachableFiresLeftOnLot || !FirefighterSituation.DoesFireExistOnLot(f.Lot)) && EcrTry("firefinetwice", kEcrFine);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEcrFine + 2]++; }
                if (!fine) { ChargeOrig(callbackOnCompletion); return; }
                v.FirefightersActiveOnLot.Remove(f.Worker);
                v.HasBeenRequestedOnce = false;
                if (v.KnownUnreachableFiresLeftOnLot)
                {
                    ((EcrVoidFn)Bind(typeof(EcrVoidFn), f.Lot, sEcrOut))();
                    v.KnownUnreachableFiresLeftOnLot = false;
                }
                EcrDone(v.FirefightersActiveOnLot.Count == 0, kEcrFine);
                ((EcrChargeFn)Bind(typeof(EcrChargeFn), f, sEcrCharge))(callbackOnCompletion);  // the base step reports "done" once, also after taking an object
            }
            public void ChargeOrig(Callback callbackOnCompletion) { }
        }
    }
}
