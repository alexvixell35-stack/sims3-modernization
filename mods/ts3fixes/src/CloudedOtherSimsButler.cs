// Package BU (docs/handoff/clouded-butler-1228.md): the butler leaves a far unseen lot of another household by EA's own exit, and
// EA's own service request brings him back. Nothing of ours stays on a stack a save writes: every method here returns at once.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        const BindingFlags kOsBuFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly FieldInfo sOsBuPaid = typeof(ButlerSituation).GetField("mDateLastPaid", kOsBuFlags);
        static readonly FieldInfo sOsBuAlarm = typeof(ButlerSituation).GetField("mPayButlerAlarm", kOsBuFlags);
        static readonly MethodInfo sOsBuUnbed = typeof(ButlerSituation).GetMethod("UnsetButlerBed", kOsBuFlags, null, Type.EmptyTypes, null);
        static readonly Dictionary<ulong, string> sOsBuSaid = new Dictionary<ulong, string>();
        static long sOsBuNext;
        static bool sOsBuHooked;

        static void OsBuReset() { sOsBuSaid.Clear(); sOsBuNext = 0; }

        // without both hooks and all three members he stays: EA could assign to the lot while it is out
        static void OsBuPatch()
        {
            bool need = Patch(typeof(Butler), "NeedsAssignment", new Type[] { typeof(Lot) }, typeof(OsBuHook), "NeedsHook", "NeedsOrig");
            // same butler again; a failure here only means another butler
            Patch(typeof(Service), "get_AlwaysTryToSendSameSim", Type.EmptyTypes, typeof(OsBuHook), "SameHook", "SameOrig");
            sOsBuHooked = need && sOsBuPaid != null && sOsBuAlarm != null && sOsBuUnbed != null;
        }

        public class OsBuHook
        {
            public bool NeedsHook(Lot lot) { return OsBuMayAssign(lot) && NeedsOrig(lot); }
            public bool NeedsOrig(Lot lot) { return false; }
            public bool SameHook() { return OsBuWaits((object)this) || SameOrig(); }
            public bool SameOrig() { return false; }
        }

        static bool OsBuLoaded(ulong id) { return !(CbIndex(id) >= 0 || RcIsOut(id) || PlHeld(id)); }

        static bool OsBuMayAssign(Lot lot)
        {
            try
            {
                if (lot == null) return true;
                ulong id = lot.LotId;
                bool loaded = OsBuLoaded(id);
                ulong[] v;
                // a row that can not be read counts as a row; rows not read yet count only with the feature on
                RowState st = loaded ? RowState.Missing : OsBuRead(id, out v);
                bool hasRow = st != RowState.Missing && (st != RowState.NotReady || Instantiator.kCloudedOtherSims);
                return ButlerCore.AssignAllowed(hasRow, loaded, OsLeavingHolds(id));
            }
            catch (Exception) { return true; }   // EA's own test then
        }

        static bool OsBuWaits(object service)
        {
            try
            {
                if (!(service is Butler)) return false;
                List<ulong> keys = RowKeys(kOsBuOwner);
                return keys != null && keys.Count > 0;
            }
            catch (Exception) { return false; }
        }

        internal static bool OsBuIs(Sim s) { return ServiceSituation.FindServiceSituationInvolving(s) is ButlerSituation; }

        static bool OsBuArrived(ButlerSituation b) { return !object.Equals(sOsBuAlarm.GetValue(b), AlarmHandle.kInvalidHandle); }

        // null = may leave. Unknown counts as household
        static string OsBuHoldWhy(Sim s, Lot lot, ButlerSituation b, bool rowOk)
        {
            string why;
            if (b == null || b.Worker != s || b.Lot != lot) return "not this lot's butler";
            Household family = lot.Household, own = s.Household, active = Household.ActiveHousehold;
            bool household = CqHousehold(s, out why) || family == null || active == null || family == active || own == null || !own.IsServiceNpcHousehold;
            bool home = false;
            if (family != null) foreach (Sim m in family.AllActors) if (m != null && m.LotCurrent == lot) home = true;
            why = ButlerCore.LeaveHold(household, home, !TownieUnseen(s, null) || RtSeen(lot), s.Parent != null, OsBuArrived(b), rowOk);
            if (why != null) return why;
            // with a virtual home EA keeps the body (ServiceSituation.CleanUp): he would go home alive
            return s.SimDescription.VirtualLotHome != null ? "keeps his body" : null;
        }

        internal static OsAnswer OsBuAsk(Sim s, Lot lot)
        {
            if (!sOsBuHooked) return OsHold(OtherSimsCore.kService, "hooks missing");
            ulong[] v;
            // a waiting row is not overwritten: it holds the bed and the days owed
            bool free = RowsReady() && RowKeys(kOsBuOwner) != null && OsBuRead(lot.LotId, out v) == RowState.Missing;
            string why = OsBuHoldWhy(s, lot, ServiceSituation.FindServiceSituationInvolving(s) as ButlerSituation, free);
            if (why != null) return OsHold(OtherSimsCore.kService, why);
            OsAnswer a = new OsAnswer(); a.Type = OtherSimsCore.kService; a.Act = OtherSimsCore.kLeave; a.Why = "butler";
            return a;
        }

        // row, bed, Exit, request: MakeServiceRequest does nothing while a butler is assigned
        internal static bool OsBuLeave(Sim s, Lot lot)
        {
            ButlerSituation b = ServiceSituation.FindServiceSituationInvolving(s) as ButlerSituation;
            if (OsBuAsk(s, lot).Act != OtherSimsCore.kLeave) return false;
            GameObject bed = s.Bed as GameObject;
            ulong bedId = bed != null && bed.LotCurrent == lot ? bed.ObjectId.Value : 0;
            int owed = ButlerCore.OwedDays(SimClock.ElapsedCalendarDays(), (int)sOsBuPaid.GetValue(b));
            ulong family = lot.Household.HouseholdId;
            if (!OsBuWrite(lot.LotId, family, s.SimDescription.SimDescriptionId, bedId, owed)) return false;
            // from here the row stays whatever throws: the return step puts bed and pay date back
            sOsBuUnbed.Invoke(b, null);
            Service service = Butler.Instance;
            Dictionary<ulong, SimDescription> preferred = sPrefNpc == null ? null : sPrefNpc.GetValue(service) as Dictionary<ulong, SimDescription>;
            if (preferred != null) preferred[family] = s.SimDescription;
            b.Exit();
            OsBuRequest(service, lot);   // not yet unassigned: the return step asks again
            return true;
        }

        static void OsBuRequest(Service service, Lot lot)
        {
            if (ButlerCore.AddRequest(service.IsServiceRequested(lot), service.IsAnySimAssignedToLot(lot)))
                service.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid);
        }

        // sim step, also with the feature switch off: a butler who left must come back
        static void OsBuStep()
        {
            try
            {
                long now = CbNowUs();
                if (now < sOsBuNext) return;
                sOsBuNext = now + kOsRoundUs;
                if (!RowsReady()) return;
                List<ulong> keys = RowKeys(kOsBuOwner);
                if (keys == null) return;
                foreach (ulong id in keys)
                {
                    try { OsBuReturn(id); }
                    catch (Exception x) { OsBuSay(id, "failed", "threw " + x.GetType().Name); }
                }
            }
            catch (Exception x) { DiagLine("other-sims-butler: step threw " + x.GetType().Name); }
        }

        static void OsBuReturn(ulong id)
        {
            ulong[] v;
            if (OsLeavingHolds(id) || OsBuRead(id, out v) != RowState.Ok) return;
            Lot lot = LotManager.GetLot(id);
            bool loaded = lot != null && OsBuLoaded(id);
            // the family of a lot that is out is not judged
            bool same = !loaded || (lot.Household != null && lot.Household.HouseholdId == v[0]);
            Service service = Butler.Instance;
            ButlerSituation b = null;
            bool requested = false;
            if (loaded)
            {
                List<Sim> assigned = service.GetSimsAssignedToLot(lot);
                if (assigned != null)
                    foreach (Sim s in assigned)
                    {
                        ButlerSituation x = ServiceSituation.FindServiceSituationInvolving(s) as ButlerSituation;
                        if (x != null && x.Lot == lot) b = x;
                    }
                requested = service.IsServiceRequested(lot);
            }
            int step = ButlerCore.Return(true, same, loaded, b != null, b != null && OsBuArrived(b), requested);
            if (step == ButlerCore.kDrop) { RowRemove(kOsBuOwner, id); OsBuSay(id, "drop", "family moved"); }
            else if (step == ButlerCore.kRepair) { OsBuRequest(service, lot); OsBuSay(id, "repair", "no request"); }
            else if (step == ButlerCore.kPair) OsBuPair(id, b, v);
        }

        static void OsBuPair(ulong id, ButlerSituation b, ulong[] v)
        {
            Sim s = b.Worker;
            Bed bed = v[2] == 0 ? null : GameObject.GetObject(new ObjectGuid(v[2])) as Bed;
            string got = "no bed";
            if (bed != null && s != null && bed.LotCurrent == b.Lot)
            {
                BedData first = null; bool owned = false;
                foreach (BedData p in bed.PartComp.PartDataList.Values) { if (first == null) first = p; if (p.Owner != null) owned = true; }
                if (first != null && !owned) { bed.ClaimOwnership(s, first); got = "bed claimed"; }
                else got = "bed taken";
            }
            sOsBuPaid.SetValue(b, ButlerCore.NewPaidDate((int)sOsBuPaid.GetValue(b), SimClock.ElapsedCalendarDays(), (int)v[3]));
            RowRemove(kOsBuOwner, id);
            OsBuSay(id, "back", got);
        }

        // one line per lot and change
        static void OsBuSay(ulong id, string act, string why)
        {
            string now = act + " why=" + why, last;
            if (sOsBuSaid.TryGetValue(id, out last) && last == now) return;
            sOsBuSaid[id] = now;
            DiagLine("other-sims: type=service.butler lot=" + id.ToString("X") + " act=" + now);
        }
    }
}
