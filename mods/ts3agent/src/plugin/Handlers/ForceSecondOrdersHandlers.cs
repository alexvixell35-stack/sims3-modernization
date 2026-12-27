using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12373. For the length of one call, without a pause, a lot is made to look like the played family's second home (no household,
    // not their LotHome, on their list of properties), EA's own orders are asked or run there, and the lot is put back. Never save afterwards.
    // "setup:" errors say nothing about the fix, "control failed" ends the run.
    public static partial class Handlers
    {
        static void RegisterForceSecondOrders()
        {
            Dispatcher.Register("secondhomeorders_force", SorfOrdersCmd);
            Dispatcher.Register("secondhomesleep_force", SorfSleepCmd);
        }

        const BindingFlags kSorfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        enum SorfAs { Home, Second, Stranger, Community }
        delegate int SorfTest(Sim s, Lot home, out string text);  // -1: as in EA's game, 1: right, 0: neither
        delegate T SorfAsk<T>();

        // Part of the order's full name, and what the report calls it.
        static readonly string[] kSorfRows = {
            "SetBedOwnership", "ResetBedOwnership", "AlarmClock+SetAlarmClock", "AlarmClock+UnsetAlarmClock", "CommonDoor+LockDoor", "PetGoToSideOfDoor", "PetLetThroughDoor",
            "NectarRack+Open", "NectarRack+ServeFromRack", "NectarRack+TakeAllNectar", "NectarRack+StockWithNectar", "Bookshelf_OpenInventory", "Bookshelf_AddFamilyInventoryBooks",
            "MetalMineralPotionDisplayCase+OpenInventory", "PutAwayMetals", "PutAwayGems", "PutAwayPotions", "TerrariumDisplayCase_OpenInventory", "TerrariumDisplayCase_AddAllInsects",
            "InsectTerrariumDisplayCabinet+OpenStorage", "ToggleGlassCover", "WashingMachine+", "Dryer+", "ScrapPainting", "ScrapSculpture", "SculptingStation+Sell" };

        static object SorfOrdersCmd(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            if (op == "home") return SorfHome();
            if (op == "back") return SorfBack();
            SorfTest t = op == "rows" ? SorfRows : op == "bed" ? SorfBed : op == "alarm" ? SorfAlarm : op == "lock" ? SorfLock : op == "sale" ? (SorfTest)SorfSale : null;
            if (t == null) throw new McpException("setup: op rows, bed, alarm, lock or sale");
            return SorfRun("secondhomeorders", op, 118731, t);
        }

        static object SorfSleepCmd(Args a) { RequireLive(); string op = a.Str("op", ""); if (op == "home") return SorfHome(); if (op == "back") return SorfBack(); return SorfRun("secondhomesleep", "score", 118734, SorfSleep); }

        // ---- one step before every run, op home: a teen or older of the played household stands in the open on the home lot, with nothing to do. In a load with
        // many tests he can have gone out since the test before. Op back: the place and the played Sim as before.
        static Sim sSorfWho, sSorfPlayed; static Vector3 sSorfFrom;
        static object SorfHome()
        {
            SorfBack();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || h.LotHome.LotType != LotType.Residential) throw new McpException("setup: the played household needs a home, a house");
            Sim s = Sim.ActiveActor;
            if (s == null || !s.IsHuman || !s.SimDescription.TeenOrAbove)
            {
                s = null;
                foreach (Sim x in h.Sims) if (x.IsHuman && x.SimDescription.TeenOrAbove) { s = x; break; }
                if (s == null) throw new McpException("setup: no teen or older of the played household is in this town");
                sSorfPlayed = Sim.ActiveActor;
                Util.SelectGuard(s, new Args(new Dictionary<string, object>())); PlumbBob.SelectActor(s);
            }
            sSorfWho = s; sSorfFrom = s.Position;
            bool was = s.LotCurrent == h.LotHome;
            if (!was)
            {
                s.InteractionQueue.CancelAllInteractions();
                TstgPlace(s, h.LotHome);
                s.SetObjectToReset();
            }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "the played Sim " + (was ? "was at home" : "was put on the home lot");
            return r;
        }

        static object SorfBack()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sSorfWho == null ? 0 : 1;
            if (sSorfWho != null && !sSorfWho.HasBeenDestroyed && (sSorfWho.Position - sSorfFrom).Length() > 5f) sSorfWho.SetPosition(sSorfFrom);
            if (sSorfPlayed != null && !sSorfPlayed.HasBeenDestroyed) { Util.SelectGuard(sSorfPlayed, new Args(new Dictionary<string, object>())); PlumbBob.SelectActor(sSorfPlayed); }
            sSorfWho = null; sSorfPlayed = null;
            return r;
        }

        static object SorfRun(string sw, string op, int slot, SorfTest test)
        {
            Household h = Household.ActiveHousehold;
            Sim s = Sim.ActiveActor;
            if (h == null || s == null || !s.SimDescription.TeenOrAbove || h.LotHome == null || s.LotCurrent != h.LotHome || h.LotHome.LotType != LotType.Residential)
                throw new McpException("setup: the played Sim must be a teen or older and stand on the home lot, a house");
            bool on = ModOn(sw) == true;
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int w = c[slot], f = c[slot + 1], e = c[118733];
            string text;
            int v = test(s, h.LotHome, out text);
            w = c[slot] - w; f = c[slot + 1] - f; e = c[118733] - e;
            string verdict = v < 0 && !on && w > 0 && f == 0 && e == 0 ? "BROKEN" : v > 0 && on && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " " + op + " (switch " + (on ? "on" : "off") + "): " + text + "; controls ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static FieldInfo SorfField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kSorfAll); if (f != null) return f; }
            throw new McpException("setup: no field " + name);
        }

        static void SorfControl(bool ok, string text) { if (!ok) throw new McpException("control failed: " + text); }

        static Lot SorfOther(Lot lot)
        {
            foreach (Lot l in LotManager.AllLots) if (l != lot && l.IsResidentialLot && !l.IsWorldLot && l.GetObjects<Bed>().Length > 0) return l;
            throw new McpException("setup: no second house with a bed in this world");
        }

        // Asks while this lot is the family's home, their second home, a house that is not theirs, or a community lot on their list.
        static T SorfWhile<T>(Household h, Lot lot, SorfAs kind, SorfAsk<T> ask)
        {
            FieldInfo fh = SorfField(typeof(Lot), "mHousehold"), fl = SorfField(typeof(Household), "mLotHome"), ft = SorfField(typeof(Lot), "mLotType");
            List<PropertyData> list = (List<PropertyData>)SorfField(typeof(RealEstateManager), "mAllProperties").GetValue(h.RealEstateManager);
            Lot other = kind == SorfAs.Home ? lot : SorfOther(lot);
            object wh = fh.GetValue(lot), wl = fl.GetValue(h), wt = ft.GetValue(lot);
            PropertyData p = kind == SorfAs.Second || kind == SorfAs.Community ? new PropertyData.PrivateLot(lot, h.RealEstateManager) : null;
            try
            {
                fh.SetValue(lot, kind == SorfAs.Home ? h : null); fl.SetValue(h, other); ft.SetValue(lot, kind == SorfAs.Community ? LotType.Commercial : LotType.Residential);
                if (p != null) list.Add(p);
                return ask();
            }
            finally
            {
                if (p != null) list.Remove(p);
                ft.SetValue(lot, wt); fl.SetValue(h, wl); fh.SetValue(lot, wh);
            }
        }

        // The orders on the object's own list; a door's are on one list for all doors (CommonDoor.sInteractionDefinitions).
        static List<InteractionObjectPair> SorfPairs(GameObject o)
        {
            List<InteractionObjectPair> l = new List<InteractionObjectPair>(o.Interactions);
            if (o is CommonDoor)
                foreach (InteractionDefinition d in (InteractionDefinition[])SorfField(typeof(CommonDoor), "sInteractionDefinitions").GetValue(null)) l.Add(new InteractionObjectPair(d, o));
            return l;
        }

        // The orders of this kind the object offers this Sim now, through EA's own menu step and its whole test.
        static List<InteractionObjectPair> SorfOffers(Sim s, GameObject o, string kind)
        {
            List<InteractionObjectPair> pass = new List<InteractionObjectPair>();
            foreach (InteractionObjectPair iop in SorfPairs(o))
            {
                if (iop.InteractionDefinition.GetType().FullName.IndexOf(kind) < 0) continue;
                List<InteractionObjectPair> all = new List<InteractionObjectPair>();
                iop.InteractionDefinition.AddInteractions(iop, s, all);
                foreach (InteractionObjectPair one in all)
                {
                    InteractionInstanceParameters p = new InteractionInstanceParameters(one, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback tip = null;
                    if (one.InteractionDefinition.Test(ref p, ref tip) == InteractionTestResult.Pass) pass.Add(one);
                }
            }
            return pass;
        }

        static int SorfCount(Sim s, GameObject o, string kind, Lot lot, SorfAs way)
        {
            return SorfWhile<int>(Household.ActiveHousehold, lot, way, delegate { return SorfOffers(s, o, kind).Count; });
        }

        // Runs EA's order itself, made by its own definition.
        static bool SorfDo(Sim s, InteractionObjectPair iop, Sim chosen)
        {
            InteractionInstance i = iop.InteractionDefinition.CreateInstance(iop.Target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null) throw new McpException("setup: no order was made");
            if (chosen != null) { List<object> l = new List<object>(); l.Add(chosen); i.SelectedObjects = l; }
            return i.RunInteraction();
        }

        static Sim SorfGuest(Household h)
        {
            foreach (Sim x in LotManager.Actors)
                if (x.Household != null && x.Household != h && x.SimDescription.IsHuman && x.SimDescription.TeenOrAbove && x.LotHome != null) return x;
            throw new McpException("setup: no Sim of another family in the world");
        }

        // Every row is asked on a thing anywhere in the world that offers it when its lot is the home; so the thing needs no buying.
        static int SorfRows(Sim s, Lot home, out string text)
        {
            Household h = s.Household;
            Sim guest = SorfGuest(h);
            List<string> yes = new List<string>(), no = new List<string>(), none = new List<string>();
            GameObject[] all = Sims3.Gameplay.Queries.GetObjects<GameObject>();
            foreach (string k in kSorfRows)
            {
                GameObject o = null;
                int tried = 0;
                foreach (GameObject x in all)
                {
                    if (x.LotCurrent == null || x.LotCurrent.IsWorldLot || x.InUse || x.Interactions == null) continue;
                    bool has = false;
                    foreach (InteractionObjectPair iop in SorfPairs(x)) if (iop.InteractionDefinition.GetType().FullName.IndexOf(k) >= 0) { has = true; break; }
                    if (!has) continue;
                    // some orders of a machine ask for no home at all: only those count that a house of others refuses
                    if (SorfCount(s, x, k, x.LotCurrent, SorfAs.Home) > SorfCount(s, x, k, x.LotCurrent, SorfAs.Stranger)) { o = x; break; }
                    if (++tried == 40) break;
                }
                string name = k.Substring(k.IndexOf('+') + 1);
                if (name == "") name = k.TrimEnd('+');
                if (o == null) { none.Add(name); continue; }
                Lot lot = o.LotCurrent;
                int others = SorfCount(s, o, k, lot, SorfAs.Stranger);
                SorfControl(SorfCount(s, o, k, lot, SorfAs.Community) <= others, name + " is offered on a community lot");
                SorfControl(SorfCount(guest, o, k, lot, SorfAs.Second) == SorfCount(guest, o, k, lot, SorfAs.Stranger), name + ": the guest's answer changed");
                if (SorfCount(s, o, k, lot, SorfAs.Second) > others) yes.Add(name); else no.Add(name);
            }
            text = "offered in the second home: " + (yes.Count == 0 ? "none" : string.Join(" ", yes.ToArray())) + "; refused there: " + (no.Count == 0 ? "none" : string.Join(" ", no.ToArray()))
                + "; nothing in this world offers it at home: " + (none.Count == 0 ? "none" : string.Join(" ", none.ToArray()));
            if (yes.Count + no.Count == 0) throw new McpException("setup: no row can be asked in this world");
            return yes.Count == 0 ? -1 : no.Count == 0 ? 1 : 0;
        }

        static BedData SorfFreeSide(Bed b)
        {
            BedData one = null;
            foreach (BedData d in b.PartComponent.PartDataList.Values) { if (d.Owner != null) return null; if (one == null) one = d; }
            return one;
        }

        // The Sim's own bed stands in another house, which is the home for the length of the call. Every owner is put back.
        static int SorfWithBeds(Sim s, Lot home, SorfAsk<int> ask)
        {
            Bed there = SorfOther(home).GetObjects<Bed>()[0];
            Dictionary<BedData, Sim> was = new Dictionary<BedData, Sim>();
            Dictionary<Sim, IGameObject> beds = new Dictionary<Sim, IGameObject>();
            foreach (Sim x in s.Household.Sims) beds[x] = x.Bed;
            List<Bed> all = new List<Bed>(home.GetObjects<Bed>());
            all.Add(there);
            foreach (Bed b in all) foreach (BedData d in b.PartComponent.PartDataList.Values) was[d] = d.Owner;
            try
            {
                foreach (Bed b in all) foreach (BedData d in b.PartComponent.PartDataList.Values) d.Owner = null;
                foreach (BedData d in there.PartComponent.PartDataList.Values) { d.Owner = s; break; }
                s.Bed = there;
                return SorfWhile<int>(s.Household, home, SorfAs.Second, ask);
            }
            finally
            {
                foreach (KeyValuePair<BedData, Sim> d in was) d.Key.Owner = d.Value;
                foreach (KeyValuePair<Sim, IGameObject> x in beds) x.Key.Bed = x.Value;
            }
        }

        static Bed SorfBedHere(Lot home)
        {
            foreach (Bed b in home.GetObjects<Bed>()) if (b.InWorld && b.CanBeUsedAsBed && !b.InUse && b.PartComponent != null) return b;
            throw new McpException("setup: no usable bed at home");
        }

        static bool SorfOwns(Bed b, Sim s) { return b.BedOwners().Contains(s); }

        static int SorfBed(Sim s, Lot home, out string text)
        {
            string t = "";
            Bed bed = SorfBedHere(home);
            int v = SorfWithBeds(s, home, delegate
            {
                Bed old = (Bed)s.Bed;
                InteractionObjectPair iop = new InteractionObjectPair(SetBedOwnership_Def(bed), bed);
                SorfField(iop.InteractionDefinition.GetType(), "mPart").SetValue(iop.InteractionDefinition, SorfFreeSide(bed));
                SorfDo(s, iop, s);
                bool mine = SorfOwns(bed, s), kept = SorfOwns(old, s) && s.Bed == old;
                float score = BedSleep.BedSleepScoringFunction(s, new InteractionObjectPair(BedSleep.Singleton, bed));
                bed.RelinquishOwnership(s);
                bool still = SorfOwns(old, s) && s.Bed == old;
                t = "bed in the second home is his " + mine + ", bed at home still his " + kept + ", he would go to bed there " + (mine && score > 0f) + ", home bed kept after giving the other back " + still;
                return mine && kept && still && score > 0f ? 1 : !mine ? -1 : 0;
            });
            text = t;
            return v;
        }

        // The order's definition is private: taken from the bed's own list.
        static InteractionDefinition SetBedOwnership_Def(Bed bed)
        {
            foreach (InteractionObjectPair p in bed.Interactions) if (p.InteractionDefinition.GetType().FullName.IndexOf("Beds.SetBedOwnership") >= 0) return p.InteractionDefinition;
            throw new McpException("setup: the bed has no order for its owner");
        }

        static int SorfSleep(Sim s, Lot home, out string text)
        {
            Bed bed = SorfBedHere(home);
            Sim mate = null;
            foreach (Sim x in s.Household.Sims) if (x != s && x.SimDescription != s.Partner && x.SimDescription.TeenOrAbove && x.SimDescription.IsHuman) mate = x;
            InteractionObjectPair iop = new InteractionObjectPair(BedSleep.Singleton, bed);
            float free = 0f, taken = 0f, relax = 0f;
            int v = SorfWithBeds(s, home, delegate
            {
                free = BedSleep.BedSleepScoringFunction(s, iop);
                relax = BedSleep.BedSleepScoringFunction(s, new InteractionObjectPair(BedRelax.Singleton, bed));
                if (mate != null) { foreach (BedData d in bed.PartComponent.PartDataList.Values) { d.Owner = mate; break; } taken = BedSleep.BedSleepScoringFunction(s, iop); }
                return free > 0f ? 1 : -1;
            });
            SorfControl(taken == 0f, "a bed with somebody else's side scores " + taken);
            SorfControl(relax == 0f, "relaxing scores " + relax);
            float strange = 0f;
            Bed there = SorfOther(home).GetObjects<Bed>()[0];
            IGameObject was = s.Bed;
            try { s.Bed = there; strange = SorfWhile<float>(s.Household, home, SorfAs.Stranger, delegate { return BedSleep.BedSleepScoringFunction(s, iop); }); } finally { s.Bed = was; }
            SorfControl(strange == 0f, "a bed in a house that is not theirs scores " + strange);
            text = "score of a free bed in the second home " + free + ", of a bed with somebody else's side " + (mate == null ? "not tested (nobody else in the family)" : taken.ToString()) + ", in a house that is not theirs " + strange;
            return v;
        }

        static int SorfAlarm(Sim s, Lot home, out string text)
        {
            if (s.WakeupAlarmClocks.Count > 0) throw new McpException("setup: this Sim has an alarm clock set already");
            AlarmClock clock = null;
            foreach (AlarmClock c in Sims3.Gameplay.Queries.GetObjects<AlarmClock>()) if (c.LotCurrent != null && !c.LotCurrent.IsWorldLot && SorfCount(s, c, "+SetAlarmClock", c.LotCurrent, SorfAs.Home) > 0) { clock = c; break; }
            if (clock == null) throw new McpException("setup: no free alarm clock in this world");
            Type wake = typeof(AlarmClock).GetNestedType("SetAlarmClock", kSorfAll).GetNestedType("AlarmWakeUp", kSorfAll);
            bool set = false, kept = false, armed = false;
            try
            {
                SorfWhile<int>(s.Household, clock.LotCurrent, SorfAs.Home, delegate { SorfDo(s, SorfOffers(s, clock, "+SetAlarmClock")[0], s); return 0; });
                set = s.WakeupAlarmClocks.Contains(clock);
                AlarmTimerCallback ring = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), Activator.CreateInstance(wake, new object[] { s }), "AlarmWakeUpCallback");  // bind-ok: closed delegate on an object of ours, the way EA makes it
                AlarmHandle first = s.WakeupAlarm;
                SorfWhile<int>(s.Household, clock.LotCurrent, SorfAs.Second, delegate { ring(); return 0; });
                kept = s.WakeupAlarmClocks.Contains(clock);
                armed = s.WakeupAlarm != AlarmHandle.kInvalidHandle && s.WakeupAlarm != first;
                if (armed) s.RemoveAlarm(first);  // called by hand here, so the first one is still waiting
            }
            finally { clock.RemoveSim(s); }
            if (!set) throw new McpException("setup: the clock was not set");
            text = "after the ring in the second home the clock is still set " + kept + ", tomorrow's alarm is set " + armed;
            return kept && armed ? 1 : !kept && !armed ? -1 : 0;
        }

        // EA refuses to lock some doors of the own home too (public rooms, doors for NPCs): only those that offer the order at home.
        static CommonDoor[] SorfDoors(Sim s, Lot home)
        {
            List<CommonDoor> l = new List<CommonDoor>();
            foreach (CommonDoor d in home.GetObjects<CommonDoor>()) if (d is Door && d.LockType == CommonDoor.tLock.Anybody && SorfCount(s, d, "CommonDoor+LockDoor", home, SorfAs.Home) > 0) l.Add(d);
            if (l.Count < 2) throw new McpException("setup: fewer than two unlocked doors at home that offer the lock order");
            return l.ToArray();
        }

        // EA's own listeners of this door among those of the family.
        static List<Household.HouseholdSimsChangedCallback> SorfEars(Household h, CommonDoor d)
        {
            List<Household.HouseholdSimsChangedCallback> l = new List<Household.HouseholdSimsChangedCallback>();
            Delegate all = SorfField(typeof(Household), "HouseholdSimsChanged").GetValue(h) as Delegate;
            if (all != null) foreach (Delegate x in all.GetInvocationList()) if (x.Target == d) l.Add((Household.HouseholdSimsChangedCallback)x);
            return l;
        }

        static int SorfLock(Sim s, Lot home, out string text)
        {
            CommonDoor door = SorfDoors(s, home)[0];
            Household h = s.Household;
            bool ran = false, left = false;
            int ears = 0, offers = 0;
            try
            {
                SorfWhile<int>(h, home, SorfAs.Second, delegate
                {
                    List<InteractionObjectPair> now = SorfOffers(s, door, "CommonDoor+LockDoor");
                    offers = now.Count;
                    foreach (InteractionObjectPair p in now)
                        if ((CommonDoor.tLock)SorfField(p.InteractionDefinition.GetType(), "mLockType").GetValue(p.InteractionDefinition) == CommonDoor.tLock.SelectedActor) { SorfDo(s, p, null); break; }
                    ran = door.LockType == CommonDoor.tLock.SelectedActor && door.LockOwner == s.SimDescription;
                    List<SimDescription> names = new List<SimDescription>();
                    names.Add(s.SimDescription);
                    door.SetLockTypeOwnerList(names);  // what the order does after its dialog
                    List<Household.HouseholdSimsChangedCallback> l = SorfEars(h, door);
                    ears = l.Count;
                    foreach (Household.HouseholdSimsChangedCallback x in l) x(HouseholdEvent.kSimRemoved, s, h);
                    left = !door.OwnerList.Contains(s.SimDescription.SimDescriptionId);
                    door.SetLockType(CommonDoor.tLock.Anybody);
                    return 0;
                });
            }
            finally { if (door.LockType != CommonDoor.tLock.Anybody) door.SetLockType(CommonDoor.tLock.Anybody); }
            SorfControl(SorfEars(h, door).Count == 0, "the door still listens after its lock is gone");
            text = "lock orders offered " + offers + ", order locked the door for him alone " + ran + "; a list lock hears who leaves the family " + (ears > 0) + ", takes the name off " + left;
            return ran && ears == 1 && left ? 1 : !ran && ears == 0 && !left ? -1 : 0;
        }

        static int SorfSale(Sim s, Lot home, out string text)
        {
            CommonDoor[] doors = SorfDoors(s, home);
            CommonDoor ours = doors[0], theirs = doors[1];
            Household h = s.Household;
            SimDescription stranger = SorfGuest(h).SimDescription;
            Bed bed = SorfBedHere(home);
            int funds = h.FamilyFunds;
            object sub = home.ResidentialLotSubType;
            bool unlocked = false, unowned = false, kept = false, homeBed = false;
            try
            {
                SorfWithBeds(s, home, delegate
                {
                    IGameObject old = s.Bed;
                    foreach (BedData d in bed.PartComponent.PartDataList.Values) { d.Owner = s; break; }
                    ours.SetLockTypeAndOwner(CommonDoor.tLock.SelectedActor, s.SimDescription);
                    theirs.SetLockTypeAndOwner(CommonDoor.tLock.SelectedActor, stranger);
                    h.RealEstateManager.SellProperty(h.RealEstateManager.FindProperty(home), false);
                    unlocked = ours.LockType == CommonDoor.tLock.Anybody;
                    unowned = !SorfOwns(bed, s);
                    kept = theirs.LockType == CommonDoor.tLock.SelectedActor && theirs.LockOwner == stranger;
                    homeBed = s.Bed == old && SorfOwns((Bed)old, s);
                    return 0;
                });
            }
            finally
            {
                home.ResidentialLotSubType = (ResidentialLotSubType)sub;
                h.SetFamilyFunds(funds);
                ours.SetLockType(CommonDoor.tLock.Anybody);
                theirs.SetLockType(CommonDoor.tLock.Anybody);
            }
            SorfControl(kept, "a stranger's lock was taken off");
            SorfControl(homeBed, "the bed at home was lost by the sale");
            text = "after the sale the family's lock is gone " + unlocked + ", their bed is free " + unowned + ", a stranger's lock stays " + kept;
            return unlocked && unowned ? 1 : !unlocked && !unowned ? -1 : 0;
        }
    }
}
