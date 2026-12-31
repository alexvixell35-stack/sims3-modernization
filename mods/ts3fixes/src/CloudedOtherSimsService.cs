// docs/12392 section 4: service Sims on duty. Rule slot of package V: this file is that package's alone.
// The exit is EA's own SetToLeave: LeaveLot (pizza: Leave), Exit, CleanUp fades the worker, OnAssignmentFinished queues DestroyMyself.
// Never EndService (the worker stays and socializes) and never Service.EndService (drops the Sim from the pool).
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        internal static OsAnswer OsServiceAsk(Sim s, Lot lot)
        {
            if (OsBuIs(s)) return OsBuAsk(s, lot);
            OsAnswer v; if (OsVisitorAsk(s, lot, out v)) return v;   // burglar, repo man, police for a burglar
            OsAnswer h; if (OsHeldAsk(s, lot, out h)) return h;
            ServiceSituation ss = ServiceSituation.FindServiceSituationInvolving(s);
            if (OsFvIs(ss)) return OsFvAsk(s, lot);
            OtherServiceFacts f = OsServiceFacts(s, lot, ss);
            string hold = OtherServiceCore.Hold(f), name = OtherServiceCore.KindName(f.Kind);
            if (hold != null) return OsHold(OtherSimsCore.kService, name + ": " + hold);
            OsAnswer a = new OsAnswer(); a.Type = OtherSimsCore.kService; a.Act = OtherSimsCore.kLeave; a.Why = name + ": SetToLeave"; return a;
        }

        // asked again right before the exit: an earlier exit of the same round can have changed the lot
        internal static bool OsServiceLeave(Sim s, Lot lot)
        {
            if (OsBuIs(s)) return OsBuLeave(s, lot);
            OsAnswer v; if (OsVisitorAsk(s, lot, out v)) return false;
            OsAnswer h; if (OsHeldAsk(s, lot, out h)) return OsHeldLeave(s, lot);
            if (OsFvIs(ServiceSituation.FindServiceSituationInvolving(s))) return OsFvLeave(s, lot);
            if (OsServiceAsk(s, lot).Act != OtherSimsCore.kLeave) return false;
            // may sleep; runs only under CbTask, a plain Task no save writes (checked by selftest othersims-service)
            ServiceSituation.FindServiceSituationInvolving(s).SetToLeave();
            return true;
        }

        // the exact class: a subclass (butler, a scenario, a mod) has its own exit and holds
        static int OsServiceKind(ServiceSituation ss)
        {
            System.Type t = ss == null ? null : ss.GetType();
            return t == typeof(MaidSituation) ? OtherServiceCore.kMaid : t == typeof(RepairmanSituation) ? OtherServiceCore.kRepairman
                 : t == typeof(PizzaDeliverySituation) ? OtherServiceCore.kPizza : t == typeof(BabysitterSituation) ? OtherServiceCore.kBabysitter
                 : t == typeof(FirefighterSituation) ? OtherServiceCore.kFirefighter : OtherServiceCore.kOther;
        }

        // a second SetToLeave would start the walk again (pizza: count the autonomy lock down twice)
        static bool OsServiceLeaving(ServiceSituation ss)
        {
            object c = ss.Child;
            return c is ServiceSituation.LeaveLot<MaidSituation> || c is ServiceSituation.LeaveLot<RepairmanSituation> || c is PizzaDeliverySituation.Leave
                || c is ServiceSituation.LeaveLot<BabysitterSituationBase> || c is ServiceSituation.LeaveLot<FirefighterSituation> || ss.SituationExited;
        }

        static OtherServiceFacts OsServiceFacts(Sim s, Lot lot, ServiceSituation ss)
        {
            OtherServiceFacts f = new OtherServiceFacts();
            f.Kind = OsServiceKind(ss);
            if (f.Kind == OtherServiceCore.kOther) return f;
            Service v = ss.Service;
            f.Body = ss.Worker == s && !s.HasBeenDestroyed && s.Motives != null && s.Autonomy != null && s.InteractionQueue != null && v != null;
            if (!f.Body) return f;
            f.Npc = s.Household != null && s.Household == Household.NpcHousehold;
            f.Alive = s.SimDescription.DeathStyle == SimDescription.DeathType.None;
            f.Here = ss.Lot == lot && s.LotCurrent == lot;
            if (!f.Here) return f;
            f.Socializing = ss.IsSocializing;
            f.Leaving = OsServiceLeaving(ss);
            Household h = lot.EffectiveHousehold;   // EA charges and shows its message only for the active household (or when none is active)
            f.PlayerLot = h != null && (Household.ActiveHousehold == null || h == Household.ActiveHousehold);
            f.Scenario = lot.MoveInScenario != null;
            f.Requested = v.IsServiceRequested(lot);
            f.Workers = v.NumSimsAssignedToLot(lot);
            if (f.Kind == OtherServiceCore.kBabysitter)
                foreach (Sim c in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (c != null && !c.HasBeenDestroyed && c.LotCurrent == lot && (c.SimDescription == null || c.SimDescription.ChildOrBelow)) { f.ChildHere = true; break; }
            if (f.Kind == OtherServiceCore.kFirefighter)
            {
                Firefighter.FirefighterInformation i = null;
                f.Fire = lot.FireManager == null || lot.FireManager.FireCount > 0 || FirefighterSituation.DoesFireExistOnLot(lot);
                // the call stays open until its last listed firefighter leaves (ChargeForService in LeaveLot clears it)
                f.FireAsked = Firefighter.sFirefighterDictionary == null || (Firefighter.sFirefighterDictionary.TryGetValue(lot.LotId, out i) && i.HasBeenRequestedOnce && !i.FirefightersActiveOnLot.Contains(s));
            }
            PizzaDeliverySituation p = ss as PizzaDeliverySituation;
            f.BoxGone = p != null && !p.DeliveredPizza && (p.PizzaBox == null || p.PizzaBox.HasBeenDestroyed);
            return f;
        }
    }
}
