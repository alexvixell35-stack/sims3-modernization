using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The social worker and the pets (docs/12799). Builds on FeedingCare.cs (docs/12256). No tuning value changes. [verified, decompiled]. Counters are would / done / errors.
    //
    //   socialneedy    [126230-126232] ON: the social worker takes only the pets that are below the game's own limit when she is there, not every animal because of one
    //   socialwarnall  [126235-126237] ON: while a warning runs, another animal or child that falls below the limit is named once too
    public static partial class Fixes
    {
        const int kNdyTake = 126230, kNdyWarn = 126235;
        delegate void NdyShowFn(Sim actor, CommodityKind failureCommodity);
        static readonly MethodInfo sNdyShow = typeof(Household).GetMethod("ShowSocialWorkerWarningTns", kFedAll, null, new Type[] { typeof(Sim), typeof(CommodityKind) }, null);

        // SocialWorkerChildAbuse is private to the game's own code.
        static readonly PropertyInfo sNdyService = typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse", false) == null ? null
            : typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerChildAbuse").GetProperty("Instance", kFedAll);
        static Service NdyService() { return sNdyService.GetValue(null, null) as Service; }

        static void ApplySocialNeedy()
        {
            if (ShortcutOn("socialneedy") && FedHave("socialneedy", sFedKids, sFedPets, sFedCollect, sFedTakeKids, sFedTakePets, sFedTargeted, sFedIgnore))
            {
                Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "ScoldAdultAndStartGrabbingKids", new Type[] { sFedVisit }, typeof(NdyDoorHook), "DoorHook", "DoorOrig");
                Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "DisplayScoldTNS", new Type[] { typeof(DaycareWorkdaySituation) }, typeof(NdyTellHook), "TellHook", "TellOrig");
                Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "TriggerCollection", new Type[] { typeof(Sim) }, typeof(NdyFarHook), "FarHook", "FarOrig");
            }
            if (!ShortcutOn("socialwarnall") || !FedHave("socialwarnall", sFedWatch, sFedAlarm)) return;
            if (sNdyShow == null || sNdyService == null) { AppliedLog().Add("socialwarnall: not found: the game's warning text or service"); return; }
            Patch(typeof(Household), "SetSocialWorkerTrigger", new Type[] { typeof(Sim), typeof(CommodityKind) }, typeof(NdyWarnHook), "AllHook", "AllOrig");
        }

        // ---- socialneedy ------------------------------------------------------------------------------------------------

        // A foal and its mother.
        static bool NdyFoalOf(Sim foal, Sim mare)
        {
            return foal.IsHorse && mare.IsHorse && foal.SimDescription.ChildOrBelow && mare.IsFemale && foal.Genealogy != null && mare.Genealogy != null && foal.Genealogy.Parents.Contains(mare.Genealogy);
        }

        // Who goes: each pet below EA's limit, the mother of each foal that goes, and every foal of a mare that goes.
        static List<Sim> NdyGoing(List<Sim> pets)
        {
            List<Sim> go = new List<Sim>();
            foreach (Sim p in pets) if (p != null && !p.HasBeenDestroyed && p.IsPetBelowSocialWorkerThresholds()) go.Add(p);
            for (int pass = 0; pass < 2; pass++)  // mothers, then foals
                foreach (Sim p in pets)
                {
                    if (p == null || p.HasBeenDestroyed || !p.IsHorse || go.Contains(p)) continue;
                    foreach (Sim q in go) if (pass == 0 ? NdyFoalOf(q, p) : NdyFoalOf(p, q)) { go.Add(p); break; }
                }
            return go;
        }

        // Takes the pets that are all right off the list and answers how many. Children are not looked at. Left to EA: pick-ups that are no
        // punishment, a home without teens or adults (EA takes everybody there) and a daycare workday on the lot.
        static int NdyPick(SocialWorkerChildAbuseSituation v, bool act)
        {
            if (v == null || v.Lot == null || !(bool)sFedTakePets.GetValue(v) || (bool)sFedTargeted.GetValue(v) || (bool)sFedIgnore.GetValue(v)) return 0;
            Household h = v.Lot.EffectiveHousehold;
            if (h == null || DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(v.Lot) != null) return 0;
            bool grown = false;  // as EA's GetTeenOrAboveSimsFromHousehold
            foreach (Sim s in h.Sims)
                if ((!h.IsActive || s.IsSelectable) && s.SimDescription.TeenOrAbove && (s.SimDescription.DeathStyle == SimDescription.DeathType.None || s.SimDescription.IsPlayableGhost)) { grown = true; break; }
            if (!grown) return 0;
            List<Sim> pets = (List<Sim>)sFedPets.GetValue(v), collect = (List<Sim>)sFedCollect.GetValue(v), going = NdyGoing(pets), stay = new List<Sim>();
            int go = 0;
            foreach (Sim p in pets)
            {
                if (!collect.Contains(p)) continue;
                if (going.Contains(p)) go++; else stay.Add(p);
            }
            if (!act || stay.Count == 0) return stay.Count;
            if (go == 0) sFedTakePets.SetValue(v, false);  // EA reads the first entry of the list while this is true
            FedRelease(stay, collect);
            return stay.Count;
        }

        // True when nobody is left to take and nobody is at home to scold: EA's method would read the first entry of an empty list.
        static bool NdyLook(SocialWorkerChildAbuseSituation v)
        {
            bool on = ShortcutOn("socialneedy");
            try
            {
                if (NdyPick(v, on) == 0) return false;
                PatchCounters()[on ? kNdyTake + 1 : kNdyTake]++;
                if (!on) return false;
                v.VerifyChildren();  // EA's own next step: children who grew up do not count as somebody to take
                return ((List<Sim>)sFedCollect.GetValue(v)).Count == 0 && !FedGrownHere(v.Lot);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNdyTake + 2]++; return false; }
        }

        // At the door.
        public class NdyDoorHook
        {
            public void DoorHook(SocialWorkerChildAbuseSituation parent)
            {
                if (NdyLook(parent)) parent.SetState(new SocialWorkerChildAbuseSituation.Leave(parent));
                else DoorOrig(parent);
            }
            public void DoorOrig(SocialWorkerChildAbuseSituation parent) { }
        }

        // She could not reach the lot three times: EA tells the played family about the pets before it takes them, so the look comes before the message.
        // At the door DoorHook has looked already.
        public class NdyTellHook
        {
            public void TellHook(DaycareWorkdaySituation daycareSituation)
            {
                SocialWorkerChildAbuseSituation v = ((SocialWorkerChildAbuseSituation.RouteToLot)(object)this).Parent;
                if (v != null && v.Worker != null && v.Worker.LotCurrent != v.Lot && ShortcutOn("socialneedy")) NdyLook(v);
                TellOrig(daycareSituation);
            }
            public void TellOrig(DaycareWorkdaySituation daycareSituation) { }
        }

        // The same for a family nobody plays, which gets no message: EA takes them from a distance. With both marks off EA's method does nothing.
        public class NdyFarHook
        {
            public void FarHook(Sim actor)
            {
                NdyLook(((SocialWorkerChildAbuseSituation.RouteToLot)(object)this).Parent);
                FarOrig(actor);
            }
            public void FarOrig(Sim actor) { }
        }

        // ---- socialwarnall ----------------------------------------------------------------------------------------------

        // Who has been named in the running warning of a household. Not saved. The alarm and the time tell another warning or another save apart.
        class NdyWarning { public AlarmHandle Alarm; public DateAndTime At; public readonly List<ulong> Named = new List<ulong>(); }
        static readonly Dictionary<ulong, NdyWarning> sNdyWarnings = new Dictionary<ulong, NdyWarning>();

        static void NdyName(Household h, Sim actor, CommodityKind need, bool was)
        {
            if (actor == null || actor.HasBeenDestroyed || !(bool)sFedWatch.GetValue(h)) return;
            AlarmHandle alarm = (AlarmHandle)sFedAlarm.GetValue(h);
            ulong id = actor.SimDescription.SimDescriptionId;
            NdyWarning w;
            if (!was || !sNdyWarnings.TryGetValue(h.HouseholdId, out w) || !w.Alarm.Equals(alarm) || w.At > SimClock.CurrentTime())
            {
                w = new NdyWarning();
                w.Alarm = alarm; w.At = SimClock.CurrentTime();
                sNdyWarnings[h.HouseholdId] = w;
                if (!was) { w.Named.Add(id); return; }  // EA has just named this one
            }
            if (w.Named.Contains(id) || !h.IsActive || !(actor.IsPet ? actor.IsPetBelowSocialWorkerThresholds() : actor.IsChildBelowSocialWorkerThresholds())) return;
            Service s = NdyService();  // she is on her way already: EA warns nobody then
            if (s == null || s.IsServiceRequested(h.LotHome) || s.IsAnySimAssignedToLot(h.LotHome)) return;
            w.Named.Add(id);
            if (!ShortcutOn("socialwarnall")) { PatchCounters()[kNdyWarn]++; return; }
            ((NdyShowFn)Bind(typeof(NdyShowFn), h, sNdyShow))(actor, need);
            PatchCounters()[kNdyWarn + 1]++;
        }

        // Swapped onto Household.SetSocialWorkerTrigger: `this` is EA's household. EA's alarm and its time are not touched.
        public class NdyWarnHook
        {
            public void AllHook(Sim actor, CommodityKind failureCommodity)
            {
                Household h = (Household)(object)this;
                bool was = (bool)sFedWatch.GetValue(h);
                AllOrig(actor, failureCommodity);
                try { NdyName(h, actor, failureCommodity, was); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNdyWarn + 2]++; }
            }
            public void AllOrig(Sim actor, CommodityKind failureCommodity) { }
        }
    }
}
