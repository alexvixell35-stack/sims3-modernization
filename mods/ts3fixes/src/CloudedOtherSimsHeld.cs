// Package C, first half (docs/handoff/clouded-held-c-1228.md): performer, resort staff, reaper, social worker, police.
// Burglar, repo man, tomb mummy and vehicle always hold. Not called until the join adds the calls listed in the handoff.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static readonly Dictionary<string, double> sOsHeldLeft = new Dictionary<string, double>();   // kind + lot: sim-minute of the last exit
        static readonly Dictionary<PoliceSituation, double> sOsPtSince = new Dictionary<PoliceSituation, double>();   // sim-minute of the first unseen ask of a call with a teen
        static readonly Dictionary<ulong, double> sOsPtEnded = new Dictionary<ulong, double>();   // officer and teens of an ended call: sim-minute of the end
        static readonly FieldInfo sOsPrankster = typeof(PoliceSituation).GetField("mPickingUpPrankster", BindingFlags.Instance | BindingFlags.NonPublic);
        internal static void OsHeldReset() { sOsHeldLeft.Clear(); sOsPtSince.Clear(); sOsPtEnded.Clear(); }

        static partial void OsResortFix(ref bool ready);   // the record fix answers; without it resort staff stay

        // one worker's exit must not hold the colleagues of the same resort as "came back"
        static string OsLeftKey(int kind, Sim s, Lot lot)
        {
            return HeldSimsCore.KindName(kind) + "/" + lot.LotId + (kind == HeldSimsCore.kResort ? "/" + s.SimDescription.SimDescriptionId : "");
        }

        // exact types: a class derived from one of these was not read
        static int OsHeldKind(Sim s, ServiceSituation sit)
        {
            if (sit != null)
            {
                Type t = sit.GetType();
                if (t == typeof(PerformerSituation)) return HeldSimsCore.kPerformer;
                if (sit is ResortWorkerSituation) return HeldSimsCore.kResort;   // a derived class has no state name below, so it holds
                if (t == typeof(GrimReaperSituation)) return HeldSimsCore.kReaper;
                if (sit is SocialWorkerSituation) return HeldSimsCore.kSocial;
                if (t == typeof(PoliceSituation)) return HeldSimsCore.kPolice;
                if (sit is BurglarSituation) return HeldSimsCore.kBurglar;
                if (sit is RepomanSituation) return HeldSimsCore.kRepo;
            }
            if (s.SimDescription.IsTombMummy) return HeldSimsCore.kMummy;
            if (s.Parent is Sims3.Gameplay.Objects.Vehicles.Vehicle) return HeldSimsCore.kVehicle;
            return HeldSimsCore.kNone;
        }

        // null = may leave
        static string OsHeldWhy(int kind, Sim s, Lot lot, ServiceSituation sit)
        {
            if (kind == HeldSimsCore.kMummy) return "bound to its sarcophagus";
            if (kind == HeldSimsCore.kVehicle) return "in a vehicle";
            if (kind == HeldSimsCore.kBurglar || kind == HeldSimsCore.kRepo) return "not decided";
            Household active = Household.ActiveHousehold;
            PoliceSituation p = sit as PoliceSituation;
            bool caught = p != null && p.Teens != null && p.Teens.Contains(s);   // a caught teen belongs to the call and is asked too
            if ((sit.Worker != s && !caught) || sit.Lot != lot) return "worker or lot differs";
            string state = sit.Child == null ? null : sit.Child.GetType().Name;
            if (kind == HeldSimsCore.kResort)
            {
                bool ready = false;
                OsResortFix(ref ready);
                bool owns = active == null || lot.EffectiveHousehold == active || active.RealEstateManager.FindProperty(lot) != null;
                return HeldSimsCore.Resort(ready, owns, sit.GetType() == typeof(ResortWorkerSituation) ? state : null);
            }
            if (kind == HeldSimsCore.kPerformer) return HeldSimsCore.Performer(state);
            if (kind == HeldSimsCore.kReaper) return HeldSimsCore.Reaper(state, OsDeathOn(lot));
            if (kind == HeldSimsCore.kSocial)
            {
                Type t = sit.GetType();
                bool known = t == typeof(SocialWorkerAdoptionSituation) || t == typeof(SocialWorkerPetAdoptionSituation) || t == typeof(SocialWorkerPetPutUpSituation);
                return HeldSimsCore.Social(!known, active == null || lot.EffectiveHousehold == active || lot.Household == active, state);
            }
            bool teen = HeldSimsCore.PoliceTeen(p.Teens == null ? 0 : p.Teens.Count, p.IsCurfewSituation, state);
            return HeldSimsCore.Police(teen, teen ? OsPtWhy(p) : null, p.WasBurglarOnLotWhenCalled || OsBurglarOn(lot), state);
        }

        static string OsPtWhy(PoliceSituation p)
        {
            if (sOsPrankster == null || p.Teens == null) return "teen call not readable";
            string hh;
            bool none = p.Teens.Count == 0, household = (none || p.RequestingSim != null) && CqHousehold(p.RequestingSim, out hh);
            bool seen = !TownieUnseen(p.Worker, null), inCar = p.Worker.Parent != null;
            foreach (Sim t in p.Teens)
            {
                if (CqHousehold(t, out hh)) { household = true; break; }   // also a teen that is gone
                if (!TownieUnseen(t, null)) seen = true;
                if (t.Parent != null) inCar = true;
            }
            double now = SimClock.ElapsedTime(TimeUnit.Minutes), since;
            if (household || seen) { sOsPtSince.Remove(p); since = now; }
            else if (!sOsPtSince.TryGetValue(p, out since))
            {
                if (sOsPtSince.Count >= 16) sOsPtSince.Clear();   // ended calls; a live one only waits longer
                sOsPtSince[p] = since = now;
            }
            return HeldSimsCore.PtPlan(household, seen, inCar, now - since, Instantiator.kCloudedOtherSimsServiceLimitMin);
        }

        // a stuck call with teens: what EA's own Leave state gives a caught teen (S:1164598-1164640), EA's clean-up, then EA's go-home.
        // No punishment: EA gives it to selectable Sims only (Sim.CanBePunished, S:317804)
        static bool OsPoliceEnd(PoliceSituation p, Sim s, Lot lot)
        {
            Sim[] teens = p.Teens.ToArray();
            double now = SimClock.ElapsedTime(TimeUnit.Minutes);
            bool topic = p.Child != null && p.Child.GetType().Name == "RoundUpTeens";   // BringTeensHome has added it already
            if (sOsPtEnded.Count >= 64) sOsPtEnded.Clear();
            ulong officer = p.Worker.SimDescription.SimDescriptionId;
            if (!(bool)sOsPrankster.GetValue(p))
                foreach (Sim t in teens)
                {
                    if (topic) ActiveTopic.AddToSim(t, "Caught After Curfew");
                    if (!t.BuffManager.HasElement(kOsCaughtBuff)) t.BuffManager.AddElement(kOsCaughtBuff, kOsCaughtOrigin);
                }
            sOsPtSince.Remove(p);
            p.Exit();
            sOsPtEnded[officer] = now;
            bool ok = true;
            foreach (Sim t in teens)
            {
                if (t.HasBeenDestroyed || !Sim.MakeSimGoHome(t, false)) { ok = false; continue; }
                sOsPtEnded[t.SimDescription.SimDescriptionId] = now;
            }
            if (!ok) OsLog(s, lot, OtherSimsCore.kService, "failed", "police teens", true);
            return ok;
        }
        const BuffNames kOsCaughtBuff = unchecked((BuffNames)0xdf1f0019dfdf1210UL);
        const Origin kOsCaughtOrigin = unchecked((Origin)0x8bfc002118898633UL);

        static bool OsDeathOn(Lot lot)
        {
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (x != null && !x.HasBeenDestroyed && x.LotCurrent == lot && x.InteractionQueue != null && x.InteractionQueue.HasInteractionOfType(Urnstone.KillSim.Singleton)) return true;
            return false;
        }

        static bool OsBurglarOn(Lot lot)
        {
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (x == null || x.HasBeenDestroyed) continue;
                BurglarSituation b = ServiceSituation.FindServiceSituationInvolving(x) as BurglarSituation;
                if (b != null && (b.Lot == lot || x.LotCurrent == lot)) return true;
            }
            return false;
        }

        // false = not one of these kinds, the caller's own rule decides. Read-only; the household question came first (OsAskBody)
        internal static bool OsHeldAsk(Sim s, Lot lot, out OsAnswer a)
        {
            a = OsHold(OtherSimsCore.kService, "unknown");
            ServiceSituation sit = ServiceSituation.FindServiceSituationInvolving(s);
            int kind = OsHeldKind(s, sit);
            if (kind == HeldSimsCore.kNone) return false;
            if (kind == HeldSimsCore.kVehicle) a.Type = OtherSimsCore.kVehicle;
            string name = HeldSimsCore.KindName(kind), why = OsHeldWhy(kind, s, lot, sit);
            double t;
            if (why == null && HeldSimsCore.HeldBack(kind, Instantiator.kCloudedOtherSimsHeldKinds)) why = "held back";
            if (why == null && sOsHeldLeft.TryGetValue(OsLeftKey(kind, s, lot), out t) && HeldSimsCore.CameBack(SimClock.ElapsedTime(TimeUnit.Minutes) - t)) why = "came back";
            if (why == null) a.Act = OtherSimsCore.kLeave;
            a.Why = name + ": " + (why ?? "may leave");
            return true;
        }

        // EA's own exit of the kind. The state is read again here: it can change between the question and the exit
        internal static bool OsHeldLeave(Sim s, Lot lot)
        {
            string hh;
            if (CqHousehold(s, out hh)) return false;
            double ended;   // the call ended this very step with the officer or another teen: this Sim is on its way already
            if (sOsPtEnded.TryGetValue(s.SimDescription.SimDescriptionId, out ended) && ended == SimClock.ElapsedTime(TimeUnit.Minutes)) return true;
            ServiceSituation sit = ServiceSituation.FindServiceSituationInvolving(s);
            int kind = OsHeldKind(s, sit);
            if (sit == null || kind == HeldSimsCore.kNone || HeldSimsCore.HeldBack(kind, Instantiator.kCloudedOtherSimsHeldKinds) || OsHeldWhy(kind, s, lot, sit) != null) return false;
            sOsHeldLeft[OsLeftKey(kind, s, lot)] = SimClock.ElapsedTime(TimeUnit.Minutes);
            PoliceSituation p = sit as PoliceSituation;
            if (p != null && p.Teens != null && p.Teens.Count > 0) return OsPoliceEnd(p, s, lot);
            if (kind == HeldSimsCore.kPerformer) sit.SetToLeave();
            else if (kind == HeldSimsCore.kReaper) sit.EndService();   // only here EndService is EA's leave state (S:1770255)
            else if (kind == HeldSimsCore.kSocial || kind == HeldSimsCore.kPolice) sit.Exit();
            // SetToLeave can sleep (queue insert events): EA's own task, so no method of ours is on that stack
            else if (kind == HeldSimsCore.kResort) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(sit.SetToLeave));
            else return false;
            return true;
        }
    }
}
