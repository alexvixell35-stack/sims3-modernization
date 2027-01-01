using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Meals outside the bistro, spa coupons and the fund for the future (docs/9704). Four switches, all ON by default.
    // No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   eatoutsideevents  [84120-84122] a meal at the tables of the bistro counts for each companion, and not as company when alone
    //   spacoupontravel   [84123-84125] a day spa coupon survives a trip
    //   spacouponfree     [84126-84128] a free spa treatment in the resort does not use up a coupon
    //   donatecancel      [84129-84131] a cancelled donation to the fund for the future is not paid
    public static partial class Fixes
    {
        const int kSpmMeal = 84120, kSpmTrip = 84123, kSpmFree = 84126, kSpmGive = 84129;
        const uint kSpmIndex = 122127240u, kSpmLevel = 122127244u, kSpmLeft = 122124919u;  // EA's keys of a coupon in an exported inventory
        const BindingFlags kSpmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SpmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SpmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SpmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SpmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void SpmSeatFn(Sim s, TableDining t);
        delegate List<TableDining> SpmTablesFn(int n);
        static readonly Type sSpmOut = typeof(Bistro).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatOutside"), sSpmDonate = typeof(CityHall.DonateToPlanTheFutureFund).GetNestedType("Definition", kSpmAll);
        static readonly MethodInfo sSpmSeat = sSpmOut == null ? null : sSpmOut.GetMethod("SitAndEatAtTable", kSpmAll), sSpmTables = sSpmOut == null ? null : sSpmOut.GetMethod("GetTablesToEatAt", kSpmAll);
        static readonly FieldInfo sSpmKinds = typeof(DaySpa).GetField("kRelaxationInteractions", kSpmAll), sSpmDef = typeof(DaySpaCoupon).GetField("mDiscountedInteraction", kSpmAll), sSpmKind = typeof(Coupon).GetField("mCoupType", kSpmAll),
            sSpmAlarm = typeof(Coupon).GetField("mExpirationAlarmHandle", kSpmAll);

        static void ApplySpaMeals()
        {
            if (ShortcutOn("eatoutsideevents") && SpmHave("eatoutsideevents", sSpmSeat, "EatOutside.SitAndEatAtTable") && SpmHave("eatoutsideevents", sSpmTables, "EatOutside.GetTablesToEatAt"))
                Patch(sSpmOut, "SitAndEatAtTables", new Type[] { typeof(List<Sim>) }, typeof(SpmMealHook), "MealHook", "MealOrig");
            if (ShortcutOn("spacoupontravel") && SpmHave("spacoupontravel", sSpmKinds, "DaySpa.kRelaxationInteractions") && SpmHave("spacoupontravel", sSpmDef, "DaySpaCoupon.mDiscountedInteraction") && SpmHave("spacoupontravel", sSpmKind, "Coupon.mCoupType")
                && SpmHave("spacoupontravel", sSpmAlarm, "Coupon.mExpirationAlarmHandle"))
            {
                Patch(typeof(DaySpa), "GetExportData", new Type[] { typeof(InteractionDefinition), typeof(int).MakeByRefType(), typeof(int).MakeByRefType() }, typeof(SpmDataHook), "DataHook", "DataOrig");
                Patch(typeof(DaySpaCoupon), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(SpmTripHook), "OutHook", "OutOrig");
                Patch(typeof(DaySpaCoupon), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(SpmTripHook), "InHook", "InOrig");
            }
            if (ShortcutOn("spacouponfree"))
                Patch(typeof(DaySpa.RelaxationInteraction), "InRabbitHole", Type.EmptyTypes, typeof(SpmFreeHook), "InHook", "InOrig");
            if (ShortcutOn("donatecancel"))
                Patch(typeof(CityHall.DonateToPlanTheFutureFund), "InRabbitHole", Type.EmptyTypes, typeof(SpmGiveHook), "GiveHook", "GiveOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Which table a guest gets: guests fill the tables in order. seats: places per table; -1: no place left.
        internal static int SpmTable(int guest, int[] seats)
        {
            for (int i = 0; i < seats.Length; i++) { if (guest < seats[i]) return i; guest -= seats[i]; }
            return -1;
        }

        internal static bool SpmCancelled(ExitReason r) { return (r & ExitReason.StageComplete) == 0 && (r & (ExitReason.Canceled | ExitReason.HigherPriorityNext)) != 0; }

        // ---- eatoutsideevents ----------------------------------------------------------------------------------------------

        public class SpmMealHook
        {
            // EA's method with the events of a meal inside: the party is full, the leader is the last of the list.
            public bool MealHook(List<Sim> party)
            {
                if (!SpmTry("eatoutsideevents", kSpmMeal)) return MealOrig(party);
                InteractionInstance i = (InteractionInstance)(object)this;
                List<TableDining> tables = ((SpmTablesFn)Bind(typeof(SpmTablesFn), this, sSpmTables))(party.Count);
                if (tables.Count == 0) return false;
                int[] seats = new int[tables.Count];
                for (int n = 0; n < seats.Length; n++) seats[n] = tables[n].FoodSlotPairs.Length;
                SpmSeatFn seat = (SpmSeatFn)Bind(typeof(SpmSeatFn), this, sSpmSeat);
                List<Sim> seated = new List<Sim>();
                for (int n = 0; n < party.Count; n++)
                {
                    int t = SpmTable(n, seats);
                    if (t < 0) break;
                    seat(party[n], tables[t]);
                    seated.Add(party[n]);
                }
                try
                {
                    Sim me = i.InstanceActor;
                    if (seated.Contains(me)) EventTracker.SendEvent(EventTypeId.kAteAtRestaurant, me, i.Target);
                    foreach (Sim s in seated)
                    {
                        if (s == me) continue;
                        EventTracker.SendEvent(EventTypeId.kAteAtRestaurant, s, i.Target);
                        if (!seated.Contains(me)) continue;
                        EventTracker.SendEvent(EventTypeId.kAteAtRestaurantWithOthers, me, i.Target);
                        EventTracker.SendEvent(EventTypeId.kAteAtRestaurantWithSim, me, s);
                    }
                    SpmDone(true, kSpmMeal);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSpmMeal + 2]++; }
                return seated.Count == party.Count;
            }
            public bool MealOrig(List<Sim> party) { return false; }
        }

        // ---- spacoupontravel -----------------------------------------------------------------------------------------------

        // EA compares two objects made by "new", so it never finds the treatment. Same class and level is the same treatment.
        static bool SpmTreatment(InteractionDefinition d, out int index, out int level)
        {
            index = level = -1;
            DaySpa.IRelaxationInteractionDefinition r = d as DaySpa.IRelaxationInteractionDefinition;
            IList kinds = (IList)sSpmKinds.GetValue(null);
            if (r == null || kinds == null) return false;
            for (int i = 0; i < kinds.Count; i++) if (kinds[i] != null && kinds[i].GetType() == d.GetType()) { index = i; level = r.Level; return true; }
            return false;
        }

        public class SpmDataHook
        {
            public void DataHook(InteractionDefinition d, out int index, out int level)
            {
                DataOrig(d, out index, out level);
                try
                {
                    int i, l;
                    if (index >= 0 || !SpmTreatment(d, out i, out l) || !SpmTry("spacoupontravel", kSpmTrip)) return;
                    index = i;
                    level = l;
                    SpmDone(true, kSpmTrip);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSpmTrip + 2]++; }
            }
            public void DataOrig(InteractionDefinition d, out int index, out int level) { index = level = -1; }
        }

        public class SpmTripHook
        {
            public bool OutHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(keys, ids, writer);
                try
                {
                    // on the way home from a world without a spa: EA stops before it writes the treatment
                    int i, l;
                    DaySpaCoupon c = (DaySpaCoupon)(object)this;
                    if (r || c.Location is IDaySpa || !SpmTreatment(c.DiscountedInteraction, out i, out l) || !SpmTry("spacoupontravel", kSpmTrip)) return r;
                    writer.WriteInt32(kSpmIndex, i);
                    writer.WriteInt32(kSpmLevel, l);
                    SpmDone(true, kSpmTrip);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSpmTrip + 2]++; }
                return r;
            }
            public bool OutOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; }

            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool r = InOrig(keys, ids, reader);
                try
                {
                    // EA gives up because a spa is no shop, or because this world has no spa
                    DaySpaCoupon c = (DaySpaCoupon)(object)this;
                    if (r || (Coupon.CouponType)sSpmKind.GetValue(c) != Coupon.CouponType.Spa) return r;
                    int i, l;
                    float left;
                    reader.ReadInt32(kSpmIndex, out i, -1);
                    reader.ReadInt32(kSpmLevel, out l, -1);
                    reader.ReadFloat(kSpmLeft, out left, 0f);
                    IList kinds = (IList)sSpmKinds.GetValue(null);
                    if (left <= 0f || i < 0 || l < 0 || kinds == null || i >= kinds.Count || !SpmTry("spacoupontravel", kSpmTrip)) return r;
                    InteractionDefinition d = ((DaySpa.IRelaxationInteractionDefinition)kinds[i]).GetLeveledRelaxationInteraction(l);
                    if (d == null) return r;
                    sSpmDef.SetValue(c, d);
                    c.SetNewAlarmTime((AlarmHandle)sSpmAlarm.GetValue(c), left, TimeUnit.Minutes);
                    SpmDone(true, kSpmTrip);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSpmTrip + 2]++; }
                return r;
            }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        // ---- spacouponfree -------------------------------------------------------------------------------------------------

        public class SpmFreeHook
        {
            public bool InHook()
            {
                List<DaySpaCoupon> held = null;
                InteractionInstance i = (InteractionInstance)(object)this;
                try
                {
                    IRelaxationHole h = i.Target as IRelaxationHole;
                    DaySpa.IRelaxationInteractionDefinition d = i.InteractionDefinition as DaySpa.IRelaxationInteractionDefinition;
                    if (h != null && h.ServicesAreFree && d != null && d.Coupon == null && d.SearchForCoupon(i.InstanceActor) != null && SpmTry("spacouponfree", kSpmFree))
                    {
                        // EA's search leaves out coupons that are in use
                        held = new List<DaySpaCoupon>(i.InstanceActor.Inventory.FindAll<DaySpaCoupon>(true));
                        foreach (DaySpaCoupon c in held) c.AddToUseList(i.InstanceActor);
                        SpmDone(d.SearchForCoupon(i.InstanceActor) == null, kSpmFree);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSpmFree + 2]++; }
                try { return InOrig(); }
                finally { if (held != null) foreach (DaySpaCoupon c in held) if (c != null && !c.HasBeenDestroyed) c.RemoveFromUseList(i.InstanceActor); }
            }
            public bool InOrig() { return false; }
        }

        // ---- donatecancel --------------------------------------------------------------------------------------------------

        public class SpmGiveHook
        {
            public bool GiveHook()
            {
                Interaction<Sim, CityHall> i = (Interaction<Sim, CityHall>)(object)this;
                if (!ShortcutOn("donatecancel"))
                {
                    bool r = GiveOrig();
                    if (SpmCancelled(i.InstanceActor.ExitReason)) PatchCounters()[kSpmGive]++;
                    return r;
                }
                // EA's stay, before EA pays. Cancelled: no money is taken and no event sent, so nothing has to be given back.
                i.BeginCommodityUpdates();
                i.StartStages();
                if (i.DoLoop(ExitReason.Default) || !SpmCancelled(i.InstanceActor.ExitReason))
                    return GiveOrig();  // the exit reason is still set, so EA's own stay ends at once, then EA pays and counts
                i.EndCommodityUpdates(false);
                SpmDone(true, kSpmGive);
                return true;
            }
            public bool GiveOrig() { return false; }
        }
    }
}
