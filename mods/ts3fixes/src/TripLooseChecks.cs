using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of TripLoose.cs and of the world quit of BirthRoute.cs (docs/12692). No trip and no load is made. Real: EA's wishes, checks,
    // update, gift alarm and delivery, and our quit handler. Forced: who is abroad, the name of the world, the travel data, the birth on record.
    // Each check makes, reads and puts back everything in one call. Test game only.
    public static partial class Fixes
    {
        delegate string TlpForce(Sim me);

        const BindingFlags kTlpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const ulong kTlpMiniId = 0x7E57A11FFEED0001;

        static FieldInfo TlpField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kTlpAll);
            if (f == null) throw new InvalidOperationException("no field " + t.Name + "." + name);
            return f;
        }

        // A grown human of the household, one with a partner first.
        static Sim TlpWho()
        {
            Sim a = Sim.ActiveActor, any = null;
            if (a == null || a.Household == null) return null;
            foreach (Sim s in a.Household.Sims)
            {
                if (s == null || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove) continue;
                if (s.Partner != null) return s;
                if (any == null) any = s;
            }
            return any;
        }

        static object TlpCheck(string sw, string head, string what, int slot, TlpForce force)
        {
            string line = head + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = TlpWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no grown Sim in the selected household; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static Sim TlpMake(Sim near, CASAgeGenderFlags age)
        {
            Service s = PizzaDelivery.Instance;
            SimDescription d = s == null ? null : Service.CreateSimDescription(s, age, CASAgeGenderFlags.Female);
            return d == null ? null : s.CreateNpcSim(d, near.Position);
        }

        static void TlpUnmake(Sim s)
        {
            if (s == null) return;
            SimDescription d = s.SimDescription;
            s.Destroy();
            if (d != null) d.Dispose();
        }

        // ---- localwish ----

        static ActiveNodeBase.CheckResult TlpBad(ActiveDreamNode n) { throw new InvalidOperationException("a check that fails"); }
        static ActiveNodeBase.CheckResult TlpBadReset(ActiveDreamNode n) { throw new ResetException(); }

        static bool sTlpReached;
        static ActiveNodeBase.CheckResult TlpProbe(ActiveDreamNode n) { sTlpReached = true; return ActiveNodeBase.CheckResult.kBecomeActive; }

        // Does the game ask this wish's check at all, and keep its answer? Wishes of a mood swing, a midlife crisis or a holiday only do with the moodlet.
        static bool TlpReaches(ActiveDreamNode n, FieldInfo check)
        {
            DreamNodePrimitive p = n.NodeInstance.Primitive;
            object was = check.GetValue(p);
            try
            {
                sTlpReached = false;
                check.SetValue(p, new DreamsAndPromisesCheckFunctionDelegate(TlpProbe));
                return n.Test() == ActiveNodeBase.CheckResult.kBecomeActive && sTlpReached;
            }
            finally { check.SetValue(p, was); }
        }

        // A wish of the shipped trees with this check that reaches it for this owner and target.
        static ActiveDreamNode TlpWish(Sim owner, string check, MiniSimDescription about)
        {
            FieldInfo fn = TlpField(typeof(DreamNodePrimitive), "mCheckFunction");
            IDictionary trees = (IDictionary)TlpField(typeof(DreamsAndPromisesManager), "sDreamTrees").GetValue(null);
            foreach (object v in trees.Values)
                foreach (DreamNodeInstanceBase b in ((DreamTree)v).Nodes)
                {
                    DreamNodeInstance d = b as DreamNodeInstance;
                    if (d == null || d.Primitive == null || d.CheckFunction == null || d.SubjectType != DreamNodePrimitive.InputSubjectType.Sim || d.CheckFunction.Method.Name != check) continue;
                    ActiveDreamNode n = ActiveDreamNode.CreateNodeForPotentialStartTesting(owner, d);
                    n.SetSubject(ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, about));
                    if (TlpReaches(n, fn)) return n;
                }
            return null;
        }

        static string TlpAsk(ActiveDreamNode n)
        {
            try { return n.Test().ToString().Substring(1); }
            catch (Exception e) { return e.GetType().Name; }
        }

        static string TlpWishForce(Sim me)
        {
            if (me.SimDescription.HomeWorld != GameUtils.GetCurrentWorld()) return me.FullName + " is at home in " + me.SimDescription.HomeWorld + ", this is " + GameUtils.GetCurrentWorld() + "; verdict: SETUP";
            FieldInfo age = TlpField(typeof(MiniSimDescription), "mAgeGenderFlags"), status = TlpField(typeof(MiniSimDescription), "mStatusFlags"), famous = TlpField(typeof(MiniSimDescription), "mCelebrityLevel"),
                minis = TlpField(typeof(MiniSimDescription), "sMiniSims"), flag = TlpField(typeof(DreamsAndPromisesManager), "mSouldRetestVisibleNodes"), full = TlpField(typeof(DreamsAndPromisesManager), "mFullUpdate"),
                promises = TlpField(typeof(DreamsAndPromisesManager), "mPromiseNodes"), check = TlpField(typeof(DreamNodePrimitive), "mCheckFunction");
            Dictionary<ulong, MiniSimDescription> all = (Dictionary<ulong, MiniSimDescription>)minis.GetValue(null);
            if (all == null) minis.SetValue(null, all = new Dictionary<ulong, MiniSimDescription>());
            ConstructorInfo make = typeof(MiniSimDescription).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(ulong), typeof(Genealogy), typeof(bool) }, null);
            if (make == null) return "no way to make a mini Sim; verdict: SETUP";
            MiniSimDescription local = (MiniSimDescription)make.Invoke(new object[] { kTlpMiniId, null, false });
            TlpField(typeof(MiniSimDescription), "mFirstName").SetValue(local, "Trip");
            TlpField(typeof(MiniSimDescription), "mLastName").SetValue(local, "Local");
            const CASAgeGenderFlags kin = CASAgeGenderFlags.Human | CASAgeGenderFlags.Female;
            age.SetValue(local, kin | CASAgeGenderFlags.YoungAdult);
            status.SetValue(local, Enum.ToObject(status.FieldType, 4u));  // Contactable
            famous.SetValue(local, 3u);
            Sim teen = null;
            try
            {
                ActiveNodeBase.NodeSubject.PruneCache();  // EA keeps one subject per Sim id with its description: the other arm's would come back
                all[kTlpMiniId] = local;
                teen = TlpMake(me, CASAgeGenderFlags.Teen);
                if (teen == null || !teen.SimDescription.Teen) return "no teen could be made; verdict: SETUP";
                ActiveDreamNode what = TlpWish(me, kTlpWhatFor, local), snub = TlpWish(teen, kTlpSnub, local), star = TlpWish(me, kTlpCeleb, local), other = TlpWish(me, kTlpWhatFor, local);
                if (what == null || snub == null || star == null || other == null)
                    return "a wish that reaches its check: 'give what for' " + (what != null && other != null) + ", 'start snubbing' " + (snub != null) + ", 'celebrity in a romantic talk' " + (star != null) + "; verdict: SETUP";
                bool mini = SimDescription.Find(kTlpMiniId) == null && what.Subject.SimDescription == local;
                // the neighbour: promised too, about its own owner, so EA's retest has to throw it away
                other.SetSubject(me.SimDescription);
                string self = TlpAsk(other);
                if (!mini || self != "ThrowAway") return "the target is only a mini Sim " + mini + ", the neighbour wish answers " + self + "; verdict: SETUP";

                DreamsAndPromisesManager m = W86TestManager(me);
                ActiveDreamNode[] slots = (ActiveDreamNode[])promises.GetValue(m);
                what.mPromised = other.mPromised = true;
                slots[1] = what;
                slots[2] = other;
                flag.SetValue(m, true);
                full.SetValue(m, true);
                string update = "went through";  // dnpupdateguard (WishListenerFixes.cs), when on, hides the exception here but not what it leaves undone
                try { m.Update(); }
                catch (Exception e) { update = e.GetType().Name; }
                bool waits = (bool)flag.GetValue(m), kept = slots[1] == what, looked = slots[2] == null;

                string answers = "adult " + TlpAsk(what);
                age.SetValue(local, kin | CASAgeGenderFlags.Child);
                answers += ", child " + TlpAsk(what) + "; snub child " + TlpAsk(snub);
                age.SetValue(local, kin | CASAgeGenderFlags.Teen);
                answers += ", teen " + TlpAsk(snub);
                age.SetValue(local, kin | CASAgeGenderFlags.YoungAdult);
                answers += ", adult " + TlpAsk(snub) + "; star " + TlpAsk(star);
                bool right = answers == "adult BecomeActive, child BecomeActiveButNonVisible; snub child BecomeActiveButNonVisible, teen BecomeActive, adult ThrowAway; star BecomeActive";

                // any other check that throws: the promised wish stays, a new one is not offered, a reset of the script goes on
                DreamNodePrimitive p = what.NodeInstance.Primitive;
                object was = check.GetValue(p);
                string fails;
                try
                {
                    check.SetValue(p, new DreamsAndPromisesCheckFunctionDelegate(TlpBad));
                    what.mPromised = true;
                    fails = "promised " + TlpAsk(what);
                    what.mPromised = false;
                    fails += ", new " + TlpAsk(what);
                    check.SetValue(p, new DreamsAndPromisesCheckFunctionDelegate(TlpBadReset));
                    fails += ", reset " + TlpAsk(what);
                }
                finally { check.SetValue(p, was); }
                bool safe = fails == "promised BecomeActive, new ThrowAway, reset ResetException";
                return "update " + update + ", retest still due " + waits + ", wish kept " + kept + ", neighbour looked after " + looked + "; " + answers + "; other check fails: " + fails + "; verdict: "
                    + ((update == "NullReferenceException" || ShortcutOn("dnpupdateguard")) && waits && !looked ? "BROKEN" : update == "went through" && !waits && kept && looked && right && safe ? "FIXED" : "WRONG");
            }
            finally
            {
                all.Remove(kTlpMiniId);
                TlpUnmake(teen);
                ActiveNodeBase.NodeSubject.PruneCache();
            }
        }

        public static object LocalwishCheck(string what) { return TlpCheck("localwish", "localwish", what, kTlpWish, TlpWishForce); }

        // ---- gifttravel ----

        static List<WeddingGift> TlpParcels(Mailbox box)
        {
            List<WeddingGift> r = new List<WeddingGift>();
            foreach (WeddingGift g in box.Inventory.FindAll<WeddingGift>(false)) r.Add(g);
            if (box.InvisibleObjectList != null)
                foreach (IGameObject o in box.InvisibleObjectList) { WeddingGift g = o as WeddingGift; if (g != null && !r.Contains(g)) r.Add(g); }
            return r;
        }

        // The 4:00 alarm of the wedding in this world: how many mornings are noted after it.
        static int TlpMorning(WorldName world, SimDescription who, List<ulong> away)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            try
            {
                GameStates.SimsToOwedWeddingGifts = null;
                GameUtils.CheatOverrideCurrentWorld = world;
                BuffJustMarried.BuffInstanceJustMarried b = new BuffJustMarried.BuffInstanceJustMarried();
                b.SetTargetSim(who);
                TlpField(typeof(BuffJustMarried.BuffInstanceJustMarried), "mSimsWhoHaveGivenGifts").SetValue(b, new List<ulong>(away));  // nobody from home is there
                b.OnSendWeddingGiftAlarmCallback();
            }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
            PairedListDictionary<ulong, int> owed = GameStates.SimsToOwedWeddingGifts;
            return owed != null && owed.ContainsKey(who.SimDescriptionId) ? owed[who.SimDescriptionId] : 0;
        }

        static void TlpAway(SimDescription d, List<ulong> away)
        {
            foreach (Relationship r in Relationship.Get(d))
            {
                SimDescription o = r == null ? null : r.GetOtherSimDescription(d);
                if (o != null) away.Add(o.SimDescriptionId);
            }
        }

        static string TlpGiftForce(Sim me)
        {
            SimDescription who = me.SimDescription;
            Mailbox box = Mailbox.GetMailboxOnHomeLot(me);
            if (box == null) return "no mailbox at home; verdict: SETUP";
            if (GameStates.HasTravelData) return "a trip is going on; verdict: SETUP";
            FieldInfo travel = TlpField(typeof(GameStates), "sTravelData"), partner = TlpField(typeof(SimDescription), "mPartner");
            MethodInfo deliver = typeof(GameStates).GetMethod("GiveWeddingGiftsIfOwed", kTlpAll);
            if (deliver == null) return "the delivery was not found; verdict: SETUP";
            object had = partner.GetValue(who);
            List<WeddingGift> before = TlpParcels(box);
            Sim friend = null, spouse = null;
            try
            {
                friend = TlpMake(me, CASAgeGenderFlags.YoungAdult);
                if (friend == null) return "no friend could be made; verdict: SETUP";
                if (had == null)
                {
                    spouse = TlpMake(me, CASAgeGenderFlags.YoungAdult);
                    if (spouse == null) return "no spouse could be made; verdict: SETUP";
                    partner.SetValue(who, spouse.SimDescription);
                }
                Relationship r = Relationship.Get(who, friend.SimDescription, true);
                r.LTR.SetLiking(70f);
                bool likes = r.CurrentLTRLiking >= WeddingGift.kMinLTRToGiveGift;
                List<ulong> away = new List<ulong>();
                TlpAway(who, away);
                TlpAway(who.Partner, away);
                travel.SetValue(null, Activator.CreateInstance(travel.FieldType, true));
                int egypt = TlpMorning(WorldName.Egypt, who, away);
                // a friend who lives in the other world gives there, at once, as EA means it
                List<ulong> local = new List<ulong>(away);
                while (local.Remove(friend.SimDescription.SimDescriptionId)) { }
                int start = TlpParcels(box).Count, localFuture = TlpMorning(WorldName.FutureWorld, who, local), gaveFuture = TlpParcels(box).Count - start,
                    localUni = TlpMorning(WorldName.University, who, local), gaveUni = TlpParcels(box).Count - start - gaveFuture;
                // the spouse stayed at home: EA throws the partner out of the data of the other world
                object with = partner.GetValue(who);
                int alone = 0;
                string error = "none";
                partner.SetValue(who, null);
                try { alone = TlpMorning(WorldName.FutureWorld, who, away); }
                catch (ResetException) { throw; }
                catch (Exception e) { error = e.GetType().Name; }
                finally { partner.SetValue(who, with); }
                start = TlpParcels(box).Count;
                int future = TlpMorning(WorldName.FutureWorld, who, away), uni = TlpMorning(WorldName.University, who, away);
                int abroad = TlpParcels(box).Count - start;
                deliver.Invoke(null, null);
                int home = TlpParcels(box).Count - start;
                string line = "friend likes enough " + likes + "; friend lives there: parcels future " + gaveFuture + ", university " + gaveUni + ", mornings noted " + (localFuture + localUni) + "; spouse left at home: morning noted " + alone + ", error " + error + "; friend at home: mornings noted Egypt " + egypt + ", future " + future + ", university " + uni + "; parcels abroad " + abroad + ", back home " + home + "; verdict: ";
                if (!likes || egypt != 1 || abroad != 0) return line + "SETUP";
                if (gaveFuture != 1 || gaveUni != 1 || localFuture != 0 || localUni != 0) return line + "WRONG";
                return line + (future == 0 && uni == 0 && home == 0 && alone == 0 ? "BROKEN" : future == 1 && uni == 1 && home == 1 && alone == 1 && error == "none" ? "FIXED" : "WRONG");
            }
            finally
            {
                travel.SetValue(null, null);
                partner.SetValue(who, had);
                foreach (WeddingGift g in TlpParcels(box))
                    if (!before.Contains(g))
                    {
                        if (box.InvisibleObjectList != null) box.InvisibleObjectList.Remove(g);
                        box.Inventory.TryToRemove(g);
                        g.Destroy();
                    }
                TlpUnmake(friend);
                TlpUnmake(spouse);
            }
        }

        public static object GifttravelCheck(string what) { return TlpCheck("gifttravel", "gifttravel", what, kTlpGift, TlpGiftForce); }

        // ---- birthroute at a world quit (BirthRoute.cs) ----

        static void TlpNothing() { }

        // What a mother with this record does on her next birth: wait, then which kind (0 = the game's own choice, 1 = hospital).
        static string TlpBirth(ulong id)
        {
            BrState st;
            int n = sBr.TryGetValue(id, out st) ? st.Attempts : 0;
            return "attempts " + n + ", waits " + (n > 0 ? BirthRetryWaitMin(true, true, n) : 0f) + " min, kind " + BirthKind(true, true, n, n > 0 ? st.LastKind : 0, true, true);
        }

        static string TlpQuitForce(Sim me)
        {
            bool heard = false;
            Delegate quit = TlpField(typeof(World), "sOnWorldQuitEventHandler").GetValue(null) as Delegate;
            if (quit != null) foreach (Delegate d in quit.GetInvocationList()) if (d.Method.Name == "BrWorldQuit") heard = true;
            FieldInfo trip = TlpField(typeof(GameStates), "sIsChangingWorlds");
            object was = trip.GetValue(null);
            if (!heard || (bool)was || GameStates.IsEditingOtherTown) return "called at a world quit " + heard + ", on a trip now " + was + "; verdict: SETUP";
            FieldInfo town = TlpField(typeof(GameStates), "sEditOtherWorldData");
            object machine = sBrMachine.GetValue(sBrGame.GetValue(null)), status = TlpField(typeof(StateMachine), "mStatus").GetValue(machine);
            FieldInfo state = TlpField(status.GetType(), "mCurState");
            object inWorld = state.GetValue(status);
            Dictionary<ulong, BrState> br = new Dictionary<ulong, BrState>(sBr);
            Dictionary<ulong, int> fails = new Dictionary<ulong, int>(sBirthFails);
            ulong id = me.SimDescription.SimDescriptionId;
            AlarmHandle dog = me.AddAlarm(600f, TimeUnit.Minutes, TlpNothing, "birthquit check", AlarmType.NeverPersisted);
            try
            {
                sBr.Clear();
                sBirthFails.Clear();
                BrState st = new BrState();
                st.Attempts = 3; st.LastKind = 2; st.Last = SimClock.CurrentTicks; st.Watch = dog;
                sBr[id] = st;
                sBirthFails[id] = 1;
                string now = TlpBirth(id);
                trip.SetValue(null, true);
                BrWorldQuit(null, null);
                string away = TlpBirth(id);
                trip.SetValue(null, was);
                // Edit Town: on the way to the other town, then a quit to the menu from there (EA's town data is still set)
                town.SetValue(null, new GameStates.EditOtherWorldData());
                state.SetValue(status, new EditOtherWorldState());
                BrWorldQuit(null, null);
                string other = TlpBirth(id);
                state.SetValue(status, new LeaveInWorldState());
                bool menu = BrToMenu();
                BrWorldQuit(null, null);
                string there = TlpBirth(id);
                town.SetValue(null, null);
                state.SetValue(status, inWorld);
                sBr[id] = st;
                sBirthFails[id] = 1;
                BrWorldQuit(null, null);
                string after = TlpBirth(id);
                int left = sBr.Count + sBirthFails.Count;
                bool lives = AlarmManager.Global.GetTimeLeft(dog, TimeUnit.Minutes) > 0f;
                const string carried = "attempts 3, waits 60 min, kind 1", none = "attempts 0, waits 0 min, kind 0";
                return "three tries on record: " + now + "; after a trip's quit " + (away == now ? "the same" : away) + "; after a switch to another town " + (other == now ? "the same" : other) + "; after a quit to the menu from there " + there + "; after a quit to the menu from home " + after + ", records " + left + "; watchdog alarm untouched " + lives + "; verdict: "
                    + (now != carried || away != now || other != now || !menu || !lives ? "WRONG" : there == carried && after == carried && left == 2 ? "BROKEN" : there == none && after == none && left == 0 ? "FIXED" : "WRONG");
            }
            finally
            {
                trip.SetValue(null, was);
                town.SetValue(null, null);
                state.SetValue(status, inWorld);
                me.RemoveAlarm(dog);
                sBr.Clear();
                foreach (KeyValuePair<ulong, BrState> k in br) sBr[k.Key] = k.Value;
                sBirthFails.Clear();
                foreach (KeyValuePair<ulong, int> k in fails) sBirthFails[k.Key] = k.Value;
            }
        }

        public static object BirthQuitCheck(string what) { return TlpCheck("birthroute", "birthquit", what, kBrQuit, TlpQuitForce); }
    }
}
