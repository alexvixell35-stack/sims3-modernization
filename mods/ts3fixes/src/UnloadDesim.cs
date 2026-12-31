using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §42 Sim-blocked unload (all paths). Switch kCloudedDesimStub (shortcut "unloaddesim"), default off. One module
    // for every unload path: born clouding and re-cloud call it now; street cloud and Atlas tile page-out / paging later.
    // Swappable: far-Sims replace ClearArea / BeforeEnter with a far-state hand-off (same two calls).
    //   ClearArea(area): non-household Sims on the area (or heading to it before it unloads) are de-instantiated with EA's own
    //     fade-out-and-destroy (GameObject.FadeOut destroyObject -> Sim.Destroy -> Dispose clears SimDescription.CreatedSim; the
    //     SimDescription and household stay). Unseen: queue cancelled, then destroyed. Seen: queue cancelled, EA Go Here to a
    //     point off the area, destroyed once unseen; the 2 s seen-NPC ceiling falls back to the same EA fade (never a pop).
    //     The area unloads at once (walks in flight do not hold it). A household, selected or unknown-scope Sim refuses.
    //   BeforeEnter(lot): an instantiation for a lot (SimDescription.Instantiate / InstantiateOffScreen) or a go-home pages the
    //     lot in first, synchronously, before EA's body.
    // Counters: none (log lines "clouded-desim: ..." through DiagLine, capped).
    public static partial class Fixes
    {
        static bool UdOn() { return ShortcutOn("unloaddesim") && ShortcutOn("cloudedborn"); }

        sealed class UdWalk { public Sim S; public long T0; public string Area; public Lot Lot; public bool Failed, Fade; }
        static readonly List<UdWalk> sUdWalks = new List<UdWalk>();
        static int sUdLines;

        static void UdLog(string s) { if (sUdLines++ < 200) { ShortcutLog(s); CbDiag(s); } }

        static bool UdPlayer(Sim s) { try { return s == null || s.SimDescription == null || IsPlayerSim(s); } catch (Exception) { return true; } }

        // D7 (docs/370 §42.1): Sims the stub never touches and that keep the area loaded: carried or in a vehicle / on a horse
        // (Parent set), carrying or riding another Sim (carriers), role Sims, sculpture / statue Sims, genies, imaginary friends
        static bool UdOdd(Sim s, Dictionary<Sim, bool> carriers)
        {
            try
            {
                SimDescription d = s.SimDescription;
                return s.Parent != null || carriers.ContainsKey(s) || UdNoReturn(s)
                    || Sim.SculptingTemporarySimDescriptionIDs.Contains(d.SimDescriptionId) || FqOppTie(Household.ActiveHousehold, s) || UdTied(s) || DhKeeps(s);   // accepted opportunity, clouddesimtied, desimsitkeep
            }
            catch (Exception) { return true; }
        }

        // role Sims, genies (but a free one, OsFreeGenie) and imaginary friends: our return and the save never make their body again (UdRsDecide, DrReturnable, DsDecide),
        // so nothing of ours fades one. Unreadable = keeps its body. No save hook (sCbSaveHooked, set in Fixes.Apply before any world): the
        // save makes nobody again, so every Sim. Asked live each time, never remembered: a refusal is not for good
        static bool UdNoReturn(Sim s)
        {
            // mutant: ["unload keeps nobody without the save hook", "if (!sCbSaveHooked) return true;", ""]
            if (!sCbSaveHooked) return true;
            try { SimDescription d = s.SimDescription; return d.AssignedRole != null || (d.IsGenie && !OsFreeGenie(d)) || d.IsImaginaryFriend; }
            catch (Exception) { return true; }
        }

        // a queued interaction of s targets the lot or an object on it
        static bool UdHeading(Sim s, Lot lot)
        {
            try
            {
                if (s.InteractionQueue == null) return false;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                {
                    GameObject t = ii == null ? null : ii.Target as GameObject;
                    if (t != null && (t == lot || t.LotCurrent == lot) && s.LotCurrent != lot) return true;   // a visit-lot interaction targets the Lot
                }
            }
            catch (Exception) { return true; }   // unreadable queue: treat as heading (pages in, the safe side)
            return false;
        }

        // ClearArea's per-Sim action (shared with UdKeepers)
        static int UdAction(Sim s, Lot lot, bool clouded, Dictionary<Sim, bool> carriers)
        {
            bool onLot, resident, heading, player;
            try { onLot = s.LotCurrent == lot; resident = s.LotHome == lot; heading = !onLot && UdHeading(s, lot); bool p = UdPlayer(s); player = UnloadDesimCore.KeepScope(p, onLot, heading, !p && (onLot || heading) && UdOdd(s, carriers)); }
            catch (Exception) { onLot = true; resident = heading = false; player = true; }
            bool seen = onLot || heading ? !TownieUnseen(s, null) : false;
            return UnloadDesimCore.Classify(player, true, onLot, resident, heading, seen, clouded);
        }

        // read-only: a Sim ClearArea would keep on the lot (household, selected, unknown scope, odd) = the lot cannot cloud now (hbdock pick)
        static bool UdKeepers(Lot lot, out string refs)
        {
            refs = "";
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Dictionary<Sim, bool> carriers = new Dictionary<Sim, bool>();
            foreach (Sim s in all) { try { Sim p = s == null ? null : s.Parent as Sim; if (p != null) carriers[p] = true; } catch (Exception) { } }
            foreach (Sim s in all)
            {
                if (s == null || s.HasBeenDestroyed || RkStays(lot.LotId, s)) continue;   // as ClearArea
                if (UdAction(s, lot, false, carriers) == UnloadDesimCore.kKeep) refs += "keep " + s.FullName + "; ";
            }
            return refs.Length > 0;
        }

        // Clear one lot's Sims for an unload. clouded = the lot is already out (born, re-clouded): a Sim heading to it then
        // needs a page-in. Returns true = the lot may stay / go out now; false = keep it loaded (refs says why).
        static bool ClearArea(Lot lot, string reason, bool clouded, out string refs)
        {
            refs = "";
            if (lot == null) { refs = "no lot"; return false; }
            List<int> acts = new List<int>();
            List<Sim> touch = new List<Sim>();
            int keep = 0, pin = 0;
            Sim[] all = Sims3.Gameplay.Queries.GetObjects<Sim>();
            Dictionary<Sim, bool> carriers = new Dictionary<Sim, bool>();
            foreach (Sim s in all) { try { Sim p = s == null ? null : s.Parent as Sim; if (p != null) carriers[p] = true; } catch (Exception) { } }
            foreach (Sim s in all)
            {
                if (s == null || s.HasBeenDestroyed || RkStays(lot.LotId, s)) continue;   // docs/1003: NPCs inside a kept rabbit hole stay inside
                int a = UdAction(s, lot, clouded, carriers);
                if (a == UnloadDesimCore.kIgnore) continue;
                if (a == UnloadDesimCore.kPageIn && TgTripQueued(s, lot)) continue;   // never a household Sim: those answer kKeep
                acts.Add(a);
                if (a == UnloadDesimCore.kKeep) { keep++; UdTieCount(s, lot, carriers); if (keep <= 3) refs += "keep " + s.FullName + "; "; }
                else if (a == UnloadDesimCore.kPageIn) { pin++; UdLog("clouded-desim: pagein-for sim=" + s.FullName + " lot=0x" + lot.LotId.ToString("X16") + " why=heading (" + reason + ")"); }
                else touch.Add(s);
            }
            if (!UnloadDesimCore.LotClear(acts)) { if (pin > 0) refs += "heading " + pin; return false; }
            // the lot is out and an NPC stands on it: this answer pages the lot in, so removing the Sim would only lose it (clouddesimreturn)
            if (clouded && touch.Count > 0 && DrOn()) { refs += "on the clouded lot " + touch.Count; return false; }
            int walk = 0;
            foreach (Sim s in touch)
            {
                if (UdHandOff(s, lot, reason)) walk++;
            }
            if (touch.Count > 0)
                UdLog("clouded-desim: lot=0x" + lot.LotId.ToString("X16") + " sims=" + touch.Count + " walkoff=" + walk + " refs=" + reason);
            // the area is clear only once no Sim we touched is still on it: EA's fade destroys one sim-minute later (alarm),
            // a walker holds until it has left the lot
            int held = 0;
            foreach (UdWalk w in sUdWalks) { try { if (w.Lot == lot && w.S != null && !w.S.HasBeenDestroyed && w.S.LotCurrent == lot) held++; } catch (Exception) { held++; } }
            foreach (CiGhostWait w in sCiGhosts) { try { if (w.G != null && !w.G.HasBeenDestroyed && w.G.LotCurrent == lot) held++; } catch (Exception) { held++; } }   // §65.11 urn ghosts
            if (held > 0) { refs += "desim in flight " + held; return false; }
            int far;   // docs/385: the area unloads only after far-Sim confirms every Sim it took
            if (!FarSurface.UnloadConfirmed(lot.LotId, out far)) { refs += "far in flight " + far; return false; }
            // G1: last here. The re-cloud can still refuse after this answer (routes, objects; cand-review-1213 F-C): the record is
            // then a take with the lot still loaded until the next pass. It must stay before RcObjectsRefusal, which would page a
            // live placeholder out with the lot as a plain object.
            return Ft4UnloadLot(lot, ref refs);
        }

        // docs/385 (unloaddesimfar, default off): far-Sim takes the Sim first (FX-1 v2 TakeForUnload); NotAvailable or Refused
        // (scope, exclusions, age / career, seen) = the stub as before. One Sim is far's or the stub's, never both.
        // Every unload path (born, houseboat units, re-cloud; street cloud and tile page-out when built) reaches it through ClearArea.
        static bool UdHandOff(Sim s, Lot lot, string reason)
        {
            if (!UhOn()) return UdStart(s, lot);
            foreach (UdWalk x in sUdWalks) if (x.S == s) return UdStart(s, lot);   // the stub has it already (scan repeats each second)
            foreach (CiGhostWait g in sCiGhosts) if (g.G == s) return UdStart(s, lot);
            int refuse = 0;
            FarTake t;
            try { t = FarSurface.TakeForUnload(s, lot.LotId, UnloadDesimCore.ReasonCode(reason), out refuse); }
            catch (Exception) { t = FarTake.Refused; }   // the surface never throws; counted as refused if it does
            if (t == FarTake.Taken || t == FarTake.Pending) return false;
            if (t == FarTake.Refused) UdLog("clouded-desim: far-fallback sim=" + s.FullName + " why=" + UnloadDesimCore.RefName(refuse) + (refuse == UnloadDesimCore.kRefExcl ? "/" + TgExclName(s) : "") + " (stub)");
            return UdStart(s, lot);
        }

        // cancel (EA's own CancelAllInteractions), then unseen: EA fade-and-destroy; seen: EA Go Here off the lot, polled by UdTick
        static bool UdStart(Sim s, Lot lot)
        {
            // no save hook: no cancel and no walk-off either (the callers that did not ask UdNoReturn: the resume after a save, a far take past its window)
            // mutant: ["the stub starts without the save hook", "if (!sCbSaveHooked) return false;", ""]
            if (!sCbSaveHooked) return false;
            foreach (UdWalk x in sUdWalks) if (x.S == s) return true;   // already walking off (the scan repeats each second)
            if (CiGhostTake(s)) return true;   // docs/370 §65.11: an urn ghost waits until off screen, then EA cancel + fade (no walk-off)
            try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
            UdWalk w = new UdWalk(); w.S = s; w.T0 = CbNowUs(); w.Area = "0x" + lot.LotId.ToString("X16"); w.Lot = lot;
            bool small; try { small = s.SimDescription.ToddlerOrBelow; } catch (Exception) { small = true; }
            // unseen, or a baby / toddler (cannot take Go Here off a lot; EA's SendSimHome fades them too): EA fade now, held until destroyed
            if (small || TownieUnseen(s, null)) { w.Fade = true; UdFade(s); sUdWalks.Add(w); return false; }
            try
            {
                // [verified, decompiled Service.GetPositionInRandomLot] EA: a footpath or sidewalk off screen near the lot entry (30 m, then 200 m)
                Vector3 p = Service.GetPositionInRandomLot(lot);
                Terrain.GoHere go = Terrain.GoHere.GetSingleton(s, p).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.High), false, true) as Terrain.GoHere;
                if (go == null) w.Failed = true;
                else { go.SetDestination(p, Terrain.GoHere.DestinationType.OnTerrain); w.Failed = !s.InteractionQueue.Add(go); }
            }
            catch (Exception) { w.Failed = true; }
            sUdWalks.Add(w);
            return true;
        }

        static readonly List<SimDescription> sUdGone = new List<SimDescription>();   // de-instantiated this world (harness check only)
        static readonly List<ulong> sUdHomeForced = new List<ulong>();   // homes the desimhome check re-clouded this world (once each)
        static void UdFade(Sim s)
        {
            if (UdPlayer(s)) { CbDiag("clouded-desim: household-touched sim=" + (s == null ? "?" : s.FullName) + " (refused)"); return; }   // never: queue logForbid
            // mutant: ["the fade runs without the save hook", "if (!sCbSaveHooked) { UdLog(", "if (false) { UdLog("]
            if (!sCbSaveHooked) { UdLog("clouded-desim: fade refused sim=" + s.FullName + " why=save hook"); return; }   // the callers refuse before this
            try
            {
                if (s.HasBeenDestroyed) return;
                SimDescription d = s.SimDescription;
                if (!sUdFading.ContainsKey(s)) sUdFading[s] = SimClock.ElapsedTime(TimeUnit.Minutes);   // a second call never moves the ceiling
                DsNote(s);
                DhScrub(s);   // desimrefs: stored situations and ownerless wish timers let go of the Sim before it is destroyed
                int st = UdKeepState(s);
                UdCarOff(s);
                sUdFades++; string kind = d == null ? "?" : d.Species + "/" + d.Age; int kn; sUdKinds.TryGetValue(kind, out kn); sUdKinds[kind] = kn + 1;
                UdLog("clouded-desim: fade sim=" + s.FullName + " kind=" + kind + " stash=" + st);
                s.SetObjectToReset();   // EA DaycareSituation.ForceRemovePerson: reset, then fade-and-destroy
                s.FadeOut(false, true);
                if (d != null && sUdGone.Count < 64) sUdGone.Add(d);
            }
            catch (Exception x) { UdUndo(s, "fade threw " + x.GetType().Name + ": " + x.Message); }
        }

        // R2: the Sims UdFade is fading, all callers (sim-minutes, UnloadDesimCore.FadePass). A far take is not in it.
        static readonly Dictionary<Sim, double> sUdFading = new Dictionary<Sim, double>();
        // test only (CloudedBornCheck "fading"): NPCs whose fade is still running
        static string UdFadingCheck() { int n = 0; foreach (Sim x in sUdFading.Keys) if (!x.HasBeenDestroyed) n++; return "fading " + n; }
        // R2: a Sim we began to remove stays: what the removal took goes back. For any living Sim whose fade, take or demote threw; never
        // throws. Not given back: bed ownership and the references DhScrub cleared (neither is remembered).
        static void UdUndo(Sim s, string why)
        {
            if (s == null) return;
            if (s.HasBeenDestroyed) { sUdFading.Remove(s); UdLog("clouded-desim: fade-undo skipped, Sim destroyed: " + why); return; }
            SimDescription d = s.SimDescription;
            int alarms = 0, items = 0;
            bool ended = UnloadDesimCore.UndoAll(new string[] { "alarm", "opacity", "items", "car", "claim", "route" }, new UnloadDesimCore.UndoStep[] {
                delegate { alarms = UdFadeAlarmOff(s); },   // first: with it live the Sim still goes, and the items with it
                delegate { s.FadeIn(); },
                delegate { if (d != null) items = sUdStash.Back(d.SimDescriptionId, s.Inventory, sUdStashOps, null); },   // no placing: a same-type copy here is the Sim's own
                delegate { if (d != null) UdCarBack(d, s); },
                delegate
                {
                    DsRec r;
                    if (d == null) return;
                    sUdGone.Remove(d);
                    if (!sDs.TryGetValue(d.SimDescriptionId, out r) || r.Old != s) return;
                    sDs.Remove(d.SimDescriptionId);   // else the next save destroys it as "still fading"; DsBuilt keeps the claim of a fading Sim
                    DrBuilt(d);
                },
                delegate { sRcRouteFaded.Remove(s); }   // the re-cloud routes may try it again
            }, 2, delegate(string step, Exception x) { UdLog("clouded-desim: fade-undo step=" + step + " threw " + x.GetType().Name + ": " + x.Message); });
            if (!ended)   // still in sUdFading after a throw in UdFade: the area stays held and the ceiling tries once more
            {
                UdLog("clouded-desim: fade-undo REFUSED sim=" + RcSimName(s) + " alarm not removed, the Sim may still be destroyed: items stay in the family inventory, car and claim kept why=" + why);
                return;
            }
            sUdFading.Remove(s);
            sUdRestored += items;
            UdLog("clouded-desim: fade-undo sim=" + RcSimName(s) + " alarms=" + alarms + " items=" + items + " why=" + why);
        }
        // ends EA's fade-and-destroy alarm of this Sim and no other alarm of it. Known by its callback: AlarmManager.Timer keeps no
        // alarm name [verified, decompiled Timer and GameObject.FadeOut]. Nothing asks for a yield, so it is never a pending one-shot
        static int UdFadeAlarmOff(Sim s)
        {
            AlarmManager m = AlarmManager.Global;
            if (m == null) return 0;
            if (!AcReflect()) throw new MissingFieldException("AlarmManager fields");
            int n = 0;
            foreach (object t in AcTimers(m, s))
            {
                Delegate cb = sCxCb.GetValue(t) as Delegate;
                if (cb != null && cb.Target == (object)s && cb.Method.Name == "DestroyObjectOnFadeOutCallBack") { m.RemoveAlarm((AlarmHandle)sAcHandle.GetValue(t)); n++; }
            }
            return n;
        }

        // F5 (docs/handoff/far-household-1212.md): EA's Sim.Dispose hands the Sim's reserved vehicle to OnReservingSimDisposed. For a Sim
        // with a home, an owned car is parked there or, with no free space (a home that is out has none), sold: SellBase pays the ACTIVE
        // household and destroys the car [verified, EA 1.69 and Steam 1.67 IL: Sim.Dispose, CarOwnable.OnReservingSimDisposed,
        // GameObject.SellBase]. The far take's rule (FarTake.cs, Ft4Demote): the reservation leaves the Sim before the fade and goes to the
        // Sim the description gets next (PosHook). A Sim with no home: EA destroys the car with it and pays nobody, so that stays EA's.
        // Never a household, selected or unknown-scope Sim: UdFade refuses those before this.
        static readonly Dictionary<ulong, Sims3.Gameplay.Objects.Vehicles.Vehicle> sUdCar = new Dictionary<ulong, Sims3.Gameplay.Objects.Vehicles.Vehicle>();
        static int sUdCarsOff, sUdCarsBack;
        static void UdCarOff(Sim s) { UdCarOff(s, false); }
        // homeless: also off a Sim with no home lot (a short body about to be dropped: UdCarBack or the record gives it back)
        static void UdCarOff(Sim s, bool homeless)
        {
            try
            {
                Sims3.Gameplay.Objects.Vehicles.Vehicle car = s.GetReservedVehicle();
                if (!UnloadDesimCore.CarOff(car != null, homeless || s.LotHome != null)) return;
                sUdCar[s.SimDescription.SimDescriptionId] = car;
                s.SetReservedVehicle(null);
                sUdCarsOff++;
                UdLog("clouded-desim: car-off sim=" + s.FullName + " car=" + car.GetType().Name);
            }
            catch (Exception) { }
        }
        static void UdCarBack(SimDescription d, Sim s)
        {
            Sims3.Gameplay.Objects.Vehicles.Vehicle car;
            if (!sUdCar.TryGetValue(d.SimDescriptionId, out car)) return;
            sUdCar.Remove(d.SimDescriptionId);
            try
            {
                if (!FarSimT4Core.CarBack(car != null, car != null && !car.HasBeenDestroyed, s.GetReservedVehicle() != null)) return;
                s.SetReservedVehicle(car);
                sUdCarsBack++;
                UdLog("clouded-desim: car-back sim=" + d.FullName);
            }
            catch (Exception) { }
        }

        // D2 / D13 (docs/370 §42.1): what Sim.Destroy would lose that a resident needs back. Inventory: EA's Inventory.Dispose destroys
        // the items and re-instantiation only re-grants starter objects, so the items go to the household's family inventory (EA's
        // MoveObjectsTo precedent) and come back on the next instantiation (UdRestore), one-for-one replacing a fresh EA grant of the
        // same type. What it puts into the NPC is past EA's NPC purge (TryToAddTemporary), so harvest, fish and gems come back too. Who
        // owns which item: StashBook.cs. Beds: BedData.Owner holds the Sim instance and nothing clears it on destroy, so EA's RelinquishOwnership runs
        // (the page-out drops the dangling owner anyway). Stash lost at world quit: the items then stay in the family inventory.
        static readonly StashBook sUdStash = new StashBook();
        sealed class UdStashOps : IStashOps
        {
            public bool Gone(object o) { GameObject g = o as GameObject; return g == null || g.HasBeenDestroyed; }
            public object Entry(object inv, object o)
            {
                foreach (InventoryItem it in ((Inventory)inv).FindItemListNotInUse(typeof(Sims3.Gameplay.Abstracts.GameObject), null, null)) if (it.Object == o) return it;   // not its type: EA asks the first item of a stack
                return null;
            }
            public bool Take(object inv, object o) { return ((Inventory)inv).TryToRemove((IGameObject)o); }
            public bool Put(object inv, object o) { return ((Inventory)inv).TryToAddTemporary((IGameObject)o); }
            public object Family(object who) { return DvFamily((SimDescription)who); }
            public object Spare() { Household h = Household.NpcHousehold; return h == null || h.SharedFamilyInventory == null ? null : h.SharedFamilyInventory.Inventory; }
            public bool Valid(object who) { return who != null && ((SimDescription)who).IsValidDescription; }
            public void Lost(object who, object o, string why) { UdLog("clouded-desim: item-stays sim=" + ((SimDescription)who).FullName + " item=" + o.GetType().Name + " why=" + why); }
        }
        static readonly UdStashOps sUdStashOps = new UdStashOps();
        // Household.Dispose (Batch588bLogic.cs), before EA destroys the family inventory
        static void UdHouseGone(Household h)
        {
            if (sUdStash.Count > 0 && h != null && h.SharedFamilyInventory != null) sUdStash.HouseGone(h.SharedFamilyInventory.Inventory, sUdStashOps);
        }
        static int sUdFades, sUdStashed, sUdRestored, sUdBeds;
        static readonly Dictionary<string, int> sUdKinds = new Dictionary<string, int>();   // species/age of each fade (D7 coverage)

        // harness "cloudedborn desimstate": what the stub did this world (D2 / D7 / D13 coverage)
        static string UdState()
        {
            string k = "";
            foreach (KeyValuePair<string, int> e in sUdKinds) k += (k.Length > 0 ? "," : "") + e.Key + ":" + e.Value;
            string r = "clouded-desim: state fades=" + sUdFades + " stashed=" + sUdStashed + " restored=" + sUdRestored + " beds=" + sUdBeds + " walks=" + sUdWalks.Count + " kinds=" + (k.Length > 0 ? k : "-") + " tied-lots=" + UdTieState() + " cars-off=" + sUdCarsOff + " cars-back=" + sUdCarsBack;   // appended: older regexes still match
            CbDiag(r);
            return r;
        }
        static int UdKeepState(Sim s) { return UdKeepState(s, true); }
        // beds false: the caller releases them itself, once the body is certain to go (DsBedsOff)
        static int UdKeepState(Sim s, bool beds)
        {
            int n = 0;
            // an urn ghost (docs/370 §65.11): EA's ReturnToGraveCleanup keeps no inventory for it either (vanilla return path)
            try { if (s.SimDescription.IsGhost && !s.SimDescription.IsPlayableGhost) return 0; } catch (Exception) { }
            try
            {
                Inventory fam = s.Household == null || s.Household.SharedFamilyInventory == null ? null : s.Household.SharedFamilyInventory.Inventory;
                Inventory inv = s.Inventory;
                if (fam != null && inv != null)
                {
                    foreach (IGameObject o in inv.FindAll<IGameObject>(false))
                    {
                        if (!DirectSaveCore.ItemStash(DvItemsOn(), DvGranted(inv, s.SimDescription.SimDescriptionId, o))) continue;   // EA's starter copy, unused
                        if (!inv.TryToRemove(o)) { inv.RemoveByForce(o); if (inv.Contains(o)) continue; }   // in use: the Sim is reset next, its interaction ends
                        if (fam.TryToAdd(o)) { n++; sUdStash.Note(s.SimDescription.SimDescriptionId, s.SimDescription, fam, o, sUdStashOps); } else inv.TryToAddTemporary(o);   // not TryToAdd: EA destroys it there
                    }
                    sUdStashed += n;
                }
            }
            catch (Exception) { }
            try { if (beds && s.LotHome != null) foreach (Bed b in s.LotHome.GetObjects<Bed>()) { if (s.Bed == b) sUdBeds++; b.RelinquishOwnership(s, s.Household); } } catch (Exception) { }
            return n;
        }

        static void UdRestore(Sim s)
        {
            try
            {
                if (s == null || s.SimDescription == null || s.Inventory == null) return;
                ulong id = s.SimDescription.SimDescriptionId;
                List<IGameObject> fresh = s.Inventory.FindAll<IGameObject>(true);   // what EA just granted: only these may go
                sUdRestored += sUdStash.Back(id, s.Inventory, sUdStashOps, delegate(object o)
                {
                    foreach (IGameObject x in s.Inventory.FindAllOfType(o.GetType()))
                        if (DirectSaveCore.ItemDropCopy(DvItemsOn(), DvGranted(s.Inventory, id, x), !fresh.Contains(x))) { s.Inventory.TryToRemove(x); x.Destroy(); break; }   // EA's fresh grant of the same item
                });
            }
            catch (Exception) { }
        }

        // docs/386 G2 (rerun-open-1209, CompatResolve CrRm*): NRaas RecoverMissingSimTask.Allowed before the mod's body. olfxjig 1209:
        // ErrorTrap "Recover Missing Logs: Bennett Obi" after clouded-desim faded him; a rebuild on a clouded home is a Sim on a
        // terrain-only lot. true = refuse (the mod's caller then skips the Sim, as for its own placeholder rule).
        static int sUdRecoverRefused;
        static bool UdRecoverRefused(SimDescription d, string mod)
        {
            bool refuse, gap = false, body = false;
            try
            {
                Lot home = d == null ? null : d.LotHome;
                SimDescription held;
                refuse = UnloadDesimCore.RecoverRefused(NraasCompatCore.RecoverGate(UdOn(), ShortcutOn("overwatchshim")), d == null || d.CreatedSim != null, IsPlayerDesc(d),
                    home != null && CbIndex(home.LotId) >= 0, d != null && sFt4Desc.TryGetValue(d.SimDescriptionId, out held) && held == d);
                long until;
                if (!refuse && d != null && sDrRecover.TryGetValue(d.SimDescriptionId, out until))
                {
                    bool gate = NraasCompatCore.RecoverGate(UdOn(), ShortcutOn("overwatchshim")), ow = mod == "NRaasOverwatch", has = d.CreatedSim != null;
                    refuse = gap = UnloadDesimCore.RecoverReturnRefused(gate, DrOn(), IsPlayerDesc(d), ow, has, SimClock.CurrentTicks, until);
                    body = !gap && UnloadDesimCore.RecoverReturnRefused(gate, DrOn(), IsPlayerDesc(d), false, has, SimClock.CurrentTicks, until);
                }
            }
            catch (Exception) { return false; }   // unreadable: the mod's own answer (unknown scope is never refused)
            if (body && sDrRecoverBody++ < 32)
            {
                string l = "clouded-desim: recover-allowed-return sim=" + d.FullName + " by=" + mod + " has-sim=1 n=" + sDrRecoverBody;
                ShortcutLog(l); CbDiag(l);
            }
            if (!refuse) return false;
            if (gap)
            {
                if (sDrRecoverHits++ < 32)   // own cap: UdLog's 200 shared lines may be spent by now
                {
                    string l = "clouded-desim: recover-refused-return sim=" + d.FullName + " by=" + mod + " has-sim=" + (d.CreatedSim != null ? 1 : 0) + " n=" + sDrRecoverHits;
                    ShortcutLog(l); CbDiag(l);
                }
                return true;
            }
            if (sUdRecoverRefused++ < 32) UdLog("clouded-desim: recover-refused sim=" + d.FullName + " by=" + mod + " home=0x" + (d.LotHome == null ? 0UL : d.LotHome.LotId).ToString("X16") + " n=" + sUdRecoverRefused);
            return true;
        }

        // harness "cloudedborn desimhome": a de-instantiated NPC whose home is still out is made for its home lot through EA's
        // SimDescription.Instantiate(Lot) (the destination hook pages the lot in first), then sent home with EA's MakeSimGoHome
        // pos = place it by position at the home's entry point (EA SendSimHome), D4: the base Instantiate hook pages the home in
        static string UdHomeCheck(bool pos)
        {
            foreach (SimDescription d in sUdGone)
            {
                Lot home = d == null ? null : d.LotHome;
                if (home == null || d.CreatedSim != null || CbIndex(home.LotId) < 0) continue;
                Sim s = pos ? d.Instantiate(home.EntryPoint()) : d.Instantiate(home);
                bool paged = CbIndex(home.LotId) < 0;
                bool sent = s != null && Sim.MakeSimGoHome(s, false);
                string r = "clouded-desim: gohome-check sim=" + d.FullName + " lot=0x" + home.LotId.ToString("X16") + " paged=" + paged + " instantiated=" + (s != null) + " gohome=" + sent + " via=" + (pos ? "pos" : "lot");
                CbDiag(r);
                return r;
            }
            // no de-instantiated resident's home is still out: EA already sent a resident home to an out home and the destination
            // hook paged it in (sv-clouded-proxy c1207r1f: Leighton Sekemoto "pagein-for ... why=go home" flushed the re-cloud, so
            // the forced check had nothing left); report that page-in, labelled via=natural
            if (sUdNatHome != null) { CbDiag(sUdNatHome); return sUdNatHome; }
            // forced (docs/TESTING: force, never wait): re-cloud the loaded home of one de-instantiated NPC through the harness op
            // (every re-cloud gate applies); the step polls desimhome, so the next call finds that resident with its home out
            if (sRcJob != null) return "clouded-desim: gohome-wait recloud busy " + sRcJob + " (gone " + sUdGone.Count + ")";
            foreach (SimDescription d in sUdGone)
            {
                Lot home = null;
                int hf;
                try
                {
                    home = d == null ? null : d.LotHome;
                    hf = UnloadDesimCore.HomeForce(d == null || d.CreatedSim != null, IsPlayerDesc(d), home != null && !home.IsWorldLot,
                        home != null && CbIndex(home.LotId) >= 0, home != null && sUdHomeForced.Contains(home.LotId));
                }
                catch (Exception) { hf = UnloadDesimCore.kHfScope; }   // unreadable = unknown scope: untouched
                if (hf != UnloadDesimCore.kHfYes) continue;
                sUdHomeForced.Add(home.LotId);
                string b = RcHarness("recloud:0x" + home.LotId.ToString("X16"));
                string w = "clouded-desim: gohome-wait sim=" + d.FullName + " lot=0x" + home.LotId.ToString("X16") + " " + b + " (gone " + sUdGone.Count + ")";
                CbDiag(w);
                return w;
            }
            string n = "clouded-desim: gohome-check none (gone " + sUdGone.Count + ")";
            CbDiag(n);
            return n;
        }

        // docs/370 §42.4 reinstate at load. A save made while the stub had NPC residents de-instantiated (EA FadeOut -> Sim.Destroy
        // keeps the SimDescription in its household, CreatedSim null) reloads them with no Sim until EA needs one. Once per save
        // load in the home world (a travel load back home included, after EA's own travel-return pass: CbStep waits out
        // IsTravelling; never in a vacation / university / future world), at the first CbStep after EA's world start (its
        // post-world initializers and the round trip's load snapshot) with an active household known, each NPC resident of a
        // loaded (not clouded) home is made at home through EA's resident-at-home path: Household.PrepareToBecomeActiveHousehold's
        // Instantiate(LotHome.EntryPoint()); an apartment resident (VirtualLotHome) Instantiate(Lot), EA's NPC-door placement.
        // Household, selected and unknown-scope Sims are EA's (IsPlayerDesc); clouded homes keep theirs far / de-simmed by design.
        // A failed make is retried once on the next frame (still eligible), then logged. Nothing goes into the save. Exclusions
        // read in EA's Household / SimDescription and cited from NRaas Overwatch RecoverMissingSimTask.Allowed (read only).
        static bool sUdRsPending;
        static readonly List<KeyValuePair<SimDescription, Lot>> sUdRsRetry = new List<KeyValuePair<SimDescription, Lot>>();
        static void UdReinstateArm()
        {
            sUdRsTravel = GameStates.IsTravelling;
            sUdRsPending = UnloadDesimCore.ArmOn(UdOn(), GameStates.IsNewGame, GameUtils.IsOnVacation() || GameUtils.IsUniversityWorld() || GameUtils.IsFutureWorld());
        }
        static bool UdAway(SimDescription d, Lot home)
        {
            if (d.IsEnrolledInBoardingSchool() || ParentsLeavingTownSituation.IsSimOnFreeVacation(d.SimDescriptionId) || d.IsAwayForPassport || d.IsTravelingForPassport) return true;
            if (home == null) return false;
            foreach (Sim.Placeholder p in home.GetObjects<Sim.Placeholder>()) if (p.SimDescription == d) return true;
            return false;
        }
        static int UdRsDecide(SimDescription d, Lot home)
        {
            try
            {
                return UnloadDesimCore.Reinstate(d == null || d.CreatedSim != null, IsPlayerDesc(d), CbIndex(home.LotId) >= 0, UdAway(d, home),
                    !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost), d.AssignedRole != null || (d.IsGenie && !OsFreeGenie(d)) || d.IsImaginaryFriend);
            }
            catch (Exception) { return UnloadDesimCore.kRsScope; }   // unreadable = unknown scope = household: EA's
        }
        // one make; logs it; a failure goes to the retry list while AfterTry says so
        static Sim UdRsInstantiate(SimDescription d, Lot home)
        {
            if (sRpNoRepair && d.SimDescriptionId == sRpTestId) return null;   // test only (RepairLostSimTest): stays lost
            OsPregCount(d);
            Sim s;
            try { Vector3 at; s = d.VirtualLotHome != null ? d.Instantiate(home) : d.Instantiate(FrbAt(d, home.EntryPoint(), true, "return", out at) ? at : home.EntryPoint()); } catch (Exception) { return null; }
            OppResume(d, s);
            return s;
        }
        static bool UdRsMake(SimDescription d, Lot home, int tries)
        {
            Sim s = UdRsInstantiate(d, home);
            int next = UnloadDesimCore.AfterTry(s != null, tries);
            if (next == UnloadDesimCore.kRtRetry) sUdRsRetry.Add(new KeyValuePair<SimDescription, Lot>(d, home));
            UdLog("desim: reinstate sim=" + d.FullName + " lot=0x" + home.LotId.ToString("X16") + " why=load" + (tries > 1 ? " retry" : "") + UnloadDesimCore.TryTail(next));
            return s != null;
        }
        static void UdReinstate()
        {
            int made = 0, failed = 0, held = 0, wait = 0, other = 0;
            int[] skip = new int[8];
            Ft4Orphans(null, "load");   // G1 belt, before UdAway is asked
            foreach (Household h in new List<Household>(Household.sHouseholdList))
            {
                Lot home;
                try { home = h == null ? null : h.LotHome; } catch (Exception) { home = null; }
                if (home == null) continue;
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                {
                    int r = UdRsDecide(d, home);
                    if (sDvHold.Contains(d)) continue;   // DvTick holds it
                    if (r == UnloadDesimCore.kRsClouded && UdRsHoldFar(d, home)) { held++; continue; }   // docs/370 §10.2 + docs/410 S6
                    if (r == UnloadDesimCore.kRsClouded) { UdReinstateLater(d, home); if (!sDs.ContainsKey(d.SimDescriptionId) && !sFt4.Has(d.SimDescriptionId)) { if (sDsEver.Contains(d.SimDescriptionId)) wait++; else other++; } }
                    if (r != UnloadDesimCore.kRsYes) { skip[r]++; continue; }
                    if (UdRsMake(d, home, 1)) made++; else failed++;
                }
            }
            string c = "desim: reinstate count made=" + made + " failed=" + failed + " travel-return=" + sUdRsTravel;
            for (int r = UnloadDesimCore.kRsScope; r <= UnloadDesimCore.kRsOdd; r++) c += " " + UnloadDesimCore.RsName(r) + "=" + skip[r];
            c += " far-held=" + held;   // docs/410 S6, appended so older regexes still match
            ShortcutLog(c); CbDiag(c);
            // left without a Sim by the save itself (an earlier clouding build's): waiting = clouded home, made once it is in; not-by-us = this process never removed it (EA's, or another run's: npc_ledger judges those)
            c = "desimsave: load census simless-by-us " + (wait + failed) + " waiting=" + wait + " failed=" + failed + " not-by-us=" + other;
            ShortcutLog(c); CbDiag(c);
        }
        // docs/370 §10.2 + docs/410 S6 (cloudedsaveloadnpc): a resident with no Sim of an out home (deferred on this save load, or
        // clouded) is held far at home when the far-first gate is open, so it goes live when a viewer comes near instead of staying
        // de-simmed until EA needs it. Scope, away, dead and odd keep their answers (Reinstate with the home taken as loaded).
        static bool UdRsHoldFar(SimDescription d, Lot home)
        {
            try
            {
                int rs = UnloadDesimCore.Reinstate(d.CreatedSim != null, IsPlayerDesc(d), false, UdAway(d, home),
                    !d.IsValidDescription || (d.IsDead && !d.IsPlayableGhost), d.AssignedRole != null || (d.IsGenie && !OsFreeGenie(d)) || d.IsImaginaryFriend);
                if (!UnloadDesimCore.HoldAtLoad(true, rs, ShortcutOn("cloudedsaveloadnpc"), UhOn(), Ft4AgeOk(d) && Ft4CareerOk(d))) return false;
                return UhHoldAtLoad(d, home);
            }
            catch (Exception) { return false; }   // unreadable: de-simmed as before
        }
        static bool sUdRsTravel;   // this load came in as a travel load (return home); log only
        // A resident with no Sim and no far record whose home was clouded at load: nothing else makes it when the home pages in, so
        // it would stay out of the world (its SimDescription is in the save). Made by the same rules once the home is in.
        static readonly List<KeyValuePair<SimDescription, Lot>> sUdRsLater = new List<KeyValuePair<SimDescription, Lot>>();
        static void UdReinstateLater(SimDescription d, Lot home) { if (d != null && home != null) sUdRsLater.Add(new KeyValuePair<SimDescription, Lot>(d, home)); }
        static long sUdRsLaterUs;   // last pass: once a second, CbIndex and the away test are not free
        static void UdReinstateLaterTick()
        {
            long us = CbNowUs();
            if (us - sUdRsLaterUs < 1000000) return;
            sUdRsLaterUs = us;
            // a throw is a failed make: DrFail tries again after kRetRetryS, kRetMaxTries in all
            UnloadDesimCore.LaterPass<SimDescription, Lot>(sUdRsLater, delegate(SimDescription d, Lot home) { return UdRsLaterOne(d, home, us); },
                delegate(SimDescription d, Exception x) { return DrFail(d, us, "threw " + x.GetType().Name + ": " + x.Message); });
        }
        // one entry of the later list: kRetDrop / kRetMake = it leaves the list
        static int UdRsLaterOne(SimDescription d, Lot home, long us)
        {
            long due;
            if (sDrDue.TryGetValue(d.SimDescriptionId, out due) && us < due) return UnloadDesimCore.kRetRate;
            int r = UdRsDecide(d, home);
            if (!UnloadDesimCore.LaterEnds(r)) return UnloadDesimCore.kRetHome;
            ulong hid = home.LotId;
            if (!UnloadDesimCore.LaterReady(CbLive(), SpiPipeline(hid) || RcSlicing(hid), sCbChecks.Exists(k => k.Id == hid))) return UnloadDesimCore.kRetBusy;
            if (r != UnloadDesimCore.kRsYes) return UnloadDesimCore.kRetDrop;
            if (d.VirtualLotHome == null && FrbWaits(d, home.EntryPoint(), true)) return UnloadDesimCore.kRetSeen;
            UdRsMake(d, home, 1);   // no Sim: sUdRsRetry has it now
            return UnloadDesimCore.kRetMake;
        }
        // the next frame after the pass: each failed make once more if still eligible, then one count line. A throw is a failed make:
        // it goes to the later list, which waits for its DrFail time
        static void UdReinstateRetry()
        {
            long us = CbNowUs();
            int made = 0, failed = 0, gone = 0;
            Lot at = null;
            UnloadDesimCore.LaterPass<SimDescription, Lot>(sUdRsRetry, delegate(SimDescription d, Lot home)
            {
                at = home;
                if (UdRsDecide(d, home) != UnloadDesimCore.kRsYes) { gone++; return UnloadDesimCore.kRetDrop; }   // EA made it meanwhile, or it left scope
                if (UdRsMake(d, home, 2)) made++; else failed++;
                return UnloadDesimCore.kRetMake;
            }, delegate(SimDescription d, Exception x)
            {
                return UnloadDesimCore.RetryFail<SimDescription, Lot>(sUdRsRetry, sUdRsLater, d, at, x, delegate(SimDescription f, Exception y)
                {
                    int r = DrFail(f, us, "threw " + y.GetType().Name + ": " + y.Message);
                    UdLog("desim: reinstate retry threw " + y.GetType().Name + ": " + y.Message);   // the line the queues fail on
                    return r;
                });
            });
            string c = "desim: reinstate retry made=" + made + " failed=" + failed + " not-needed=" + gone;
            ShortcutLog(c); CbDiag(c);
        }

        // once a frame (CbStep): walks that turned unseen are destroyed; the ceiling or a failed walk fades (EA's path)
        static void UdTick()
        {
            if (sUdRsRetry.Count > 0 && !sUdRsPending)
                try { UdReinstateRetry(); } catch (Exception x) { UdLog("desim: reinstate retry threw " + x.GetType().Name + ": " + x.Message); }
            if (sUdRsPending && sCbWorldStarted && Household.ActiveHousehold != null && GameStates.IsLiveState)
            {
                sUdRsPending = false;
                try { DvLoad(); } catch (Exception x) { UdLog("directsave: load threw " + x.GetType().Name + ": " + x.Message); }
                try { UdReinstate(); } catch (Exception x) { UdLog("desim: reinstate threw " + x.GetType().Name + ": " + x.Message); }
            }
            if (DrOn())
            {
                if ((sUdRsLater.Count > 0 || sDs.Count > 0 || sDrLast != null) && !sUdRsPending && GameStates.IsLiveState)
                    try { DrTick(); } catch (Exception x) { UdLog("desimreturn: tick threw " + x.GetType().Name + ": " + x.Message); }
            }
            else if (sUdRsLater.Count > 0 && !sUdRsPending && GameStates.IsLiveState)
                try { UdReinstateLaterTick(); } catch (Exception x) { UdLog("desim: reinstate later threw " + x.GetType().Name + ": " + x.Message); }
            try { DhTick(); } catch (Exception x) { UdLog("desimrefs: tick threw " + x.GetType().Name); }   // the pass after EA's Dispose, the clean once per load
            try { DsHouseholdTick(); } catch (Exception x) { UdLog("desimsave: switched-to tick threw " + x.GetType().Name); }   // F9, before UhTick: a take sees the new Sim
            UhTick();   // docs/385 far takes in flight
            if (sUdStash.Loose > 0) try { sUdStash.Settle(sUdStashOps, true); } catch (Exception x) { UdLog("clouded-desim: settle items threw " + x.GetType().Name); }
            try { DvTick(); } catch (Exception x) { UdLog("directsave: tick threw " + x.GetType().Name); }
            HeldBackTick();   // a body made without the hook above
            DsResumeTick();   // after a game save: the far takes resume (DesimSave.cs)
            long fcb = FcbStart(); FcTick(); FcbAdd(kFcbTickUs, fcb);   // farcost census timer; docs/406 §8.8 far-Sim career step (FarCareer.cs, farcareer)
            TgTick();   // docs/370 §136 far visits arrive
            if (sUdFading.Count > 0)
                try
                {
                    UnloadDesimCore.FadePass<Sim>(sUdFading, SimClock.ElapsedTime(TimeUnit.Minutes), delegate(Sim x) { return !x.HasBeenDestroyed; },
                        delegate(Sim x) { UdUndo(x, "still alive " + UnloadDesimCore.kFadeCeilingMin + " sim-minutes after its fade"); });
                }
                catch (Exception x) { UdLog("clouded-desim: fade pass threw " + x.GetType().Name + ": " + x.Message); }
            if (sUdWalks.Count == 0) return;
            long now = CbNowUs();
            for (int i = sUdWalks.Count - 1; i >= 0; i--)
            {
                UdWalk w = sUdWalks[i];
                bool alive = w.S != null && !w.S.HasBeenDestroyed;
                bool player = alive && UdPlayer(w.S);
                if (w.Fade) { if (UnloadDesimCore.FadeHolds(alive, alive && sUdFading.ContainsKey(w.S), (now - w.T0) / 1000.0)) continue; sUdWalks.RemoveAt(i); continue; }   // EA's fade alarm destroys it (one sim-minute); undone = dropped
                if (alive && !player && UdTied(w.S)) player = true;   // clouddesimtied: tied on the way out (a call, an invitation): hands off
                bool unseen = alive && !player && TownieUnseen(w.S, null);
                // desimsitkeep (K2): a situation named it, or it got a role (UdNoReturn), on the way out: hands off. Asked only on the frame the body would go
                // (cand-review-1213 F-B: every frame for every walker was a field walk of up to 64 situations each)
                if (alive && !player && UnloadDesimCore.WalkStep((now - w.T0) / 1000.0, true, false, unseen, w.Failed) != UnloadDesimCore.kWait && (DhKeeps(w.S) || UdNoReturn(w.S))) player = true;
                int r = UnloadDesimCore.WalkStep((now - w.T0) / 1000.0, alive, player, unseen, w.Failed);
                if (r == UnloadDesimCore.kWait) continue;
                if (r == UnloadDesimCore.kDoneDestroy || r == UnloadDesimCore.kDoneFade) UdFade(w.S);
                UdLog("clouded-desim: walkoff sim=" + (alive ? w.S.FullName : "?") + " lot=" + w.Area + " ms=" + (now - w.T0) / 1000 + " result=" + UnloadDesimCore.StepName(r));
                sUdWalks.RemoveAt(i);
            }
        }

        // live scan of a born lot whose first refusal is an NPC-home rule: lift them when every Sim behind them clears
        static int UdLive(Lot lot, CloudedCore.LotFacts f, bool vacant, int r)
        {
            f.DesimClear = CloudedCore.kYes;
            int r2 = CloudedCore.Decide(f, vacant, VnOn());
            if (r2 != CloudedCore.kCloudable) return r2;
            string refs;
            long t0 = sCbInScan ? CbNowUs() : 0;   // docs/1056 step 1: the 1 s scan's ClearArea time (CbScanCost), timing only
            bool clear = ClearArea(lot, "born", true, out refs);
            if (t0 != 0) { sCbScanClearUs += CbNowUs() - t0; sCbScanClears++; }
            return clear ? CloudedCore.kCloudable : r;
        }

        static void UdReset() { UhReset(); DsReset(); DhReset(); DrReset(); FrbReset(); FcReset(); sCiGhosts.Clear(); sUdWalks.Clear(); sUdFading.Clear(); sUdGone.Clear(); sUdHomeForced.Clear(); sUdRecoverRefused = 0; sUdStash.Clear(); sUdCar.Clear(); sUdCarsOff = sUdCarsBack = 0; sDvGranted.Clear(); sUdKinds.Clear(); sUdFades = sUdStashed = sUdRestored = sUdBeds = 0; sUdLines = 0; sUdNatHome = null; sUdRsLater.Clear(); sUdRsPending = false; sUdRsRetry.Clear(); }
        static string sUdNatHome;   // last natural go-home to an out home (harness check only)

        // destination rule: a lot that is out pages in before a Sim is made for it or sent home to it; true = it was out
        static bool BeforeEnter(Lot lot, string why, string who)
        {
            if (lot == null || !UdOn() || CbCount() <= 0 || CbIndex(lot.LotId) < 0) return false;
            UdLog("clouded-desim: pagein-for sim=" + who + " lot=0x" + lot.LotId.ToString("X16") + " why=" + why);
            CbFirst(lot, "desim " + why);
            return true;
        }

        static bool sUdInstOk;   // all three page-in hooks went in: without them a Sim can be made on an out home (RtHomesOn)
        static void ApplyUnloadDesim()
        {
            sUdInstOk = Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Lot), typeof(ResourceKey) }, typeof(UdDescHook), "InstHook", "InstOrig")
                & Patch(typeof(SimDescription), "InstantiateOffScreen", new Type[] { typeof(Lot), typeof(ResourceKey) }, typeof(UdDescHook), "OffHook", "OffOrig")
                & Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Vector3), typeof(ResourceKey), typeof(bool), typeof(bool) }, typeof(UdDescHook), "PosHook", "PosOrig");   // D4: every overload ends here
            Patch(typeof(Sim), "MakeSimGoHome", new Type[] { typeof(Sim), typeof(bool), typeof(InteractionPriority), typeof(Sim.WalkStyle), typeof(Sims3.Gameplay.Autonomy.Callback), typeof(Sims3.Gameplay.Autonomy.Callback), typeof(Sims3.Gameplay.Autonomy.Callback) }, typeof(UdHooks), "GoHomeHook", "GoHomeOrig");   // the overload the shorter two call
        }

        public class UdDescHook
        {
            public Sim InstHook(Lot lot, ResourceKey outfitKey)
            {
                try { CbProxyHome((SimDescription)(object)this); BeforeEnter(lot, "instantiate", ((SimDescription)(object)this).FullName); } catch (Exception x) { ShortcutLog("clouded: pre-instantiate page-in threw " + x.GetType().Name); }
                return InstOrig(lot, outfitKey);
            }
            public Sim InstOrig(Lot lot, ResourceKey outfitKey) { return null; } // receives SimDescription.Instantiate(Lot,ResourceKey)
            // Released v0.3.5 / v0.3.6 InstHook body: a saved frame is matched by checksum (docs/1021); do not edit.
            public Sim InstHook_v035(Lot lot, ResourceKey outfitKey)
            {
                try { CbProxyHome((SimDescription)(object)this); BeforeEnter(lot, "instantiate", ((SimDescription)(object)this).FullName); } catch (Exception) { }
                return InstOrig(lot, outfitKey);
            }
            public Sim OffHook(Lot lot, ResourceKey outfitKey)
            {
                try { CbProxyHome((SimDescription)(object)this); BeforeEnter(lot, "instantiate offscreen", ((SimDescription)(object)this).FullName); } catch (Exception x) { ShortcutLog("clouded: pre-instantiate page-in threw " + x.GetType().Name); }
                return OffOrig(lot, outfitKey);
            }
            public Sim OffOrig(Lot lot, ResourceKey outfitKey) { return null; } // receives SimDescription.InstantiateOffScreen(Lot,ResourceKey)
            // Released v0.3.5 / v0.3.6 OffHook body: a saved frame is matched by checksum (docs/1021); do not edit.
            public Sim OffHook_v035(Lot lot, ResourceKey outfitKey)
            {
                try { CbProxyHome((SimDescription)(object)this); BeforeEnter(lot, "instantiate offscreen", ((SimDescription)(object)this).FullName); } catch (Exception) { }
                return OffOrig(lot, outfitKey);
            }
            // D4: a Sim placed by position on a lot that is out (EA SendSimHome puts it at lotHome.EntryPoint()) pages the lot in
            // first; after EA's body the resident gets its stashed inventory back (UdRestore)
            public Sim PosHook(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate)
            {
                try { CbProxyHome((SimDescription)(object)this); if (UdOn()) BeforeEnter(LotManager.GetLotAtPoint(position), "instantiate at", ((SimDescription)(object)this).FullName); } catch (Exception x) { ShortcutLog("clouded: pre-instantiate page-in threw " + x.GetType().Name); }
                bool had = ((SimDescription)(object)this).CreatedSim != null;
                // every overload ends here, EA's callers too: a new Sim that EA destroys inside its own creation stays our claim
                int claim = DsHold(((SimDescription)(object)this).SimDescriptionId);
                Sim s;
                sDsMaking++;
                try { s = PosOrig(position, outfitKey, addInitialObjects, forceAlwaysAnimate); if (s != null) DsBuilt((SimDescription)(object)this); }
                finally { sDsMaking--; DsRelease((SimDescription)(object)this, claim); }
                // a Sim EA destroyed inside its creation gets nothing: stash and car stay for the next body, the clearnpc fail count stays
                if (s != null && !DsHasSim((SimDescription)(object)this)) had = true;
                else if (s != null && !DsFades((SimDescription)(object)this)) sCn.Good(((SimDescription)(object)this).SimDescriptionId);
                if (s != null && !had) DvGrant((SimDescription)(object)this, s);
                if (s != null && !had && sUdStash.Count > 0 && !sDsStrict.Holds(this)) UdRestore(s);   // a Sim that was there may be fading: its copies are not fresh
                if (s != null && !had && sUdCar.Count > 0 && !sDsStrict.Holds(this)) UdCarBack((SimDescription)(object)this, s);   // F5: never back to the Sim that fades
                if (s != null && sFc.Count > 0) FcGoLive((SimDescription)(object)this);   // docs/406 §8.8: far career reattach next frame
                if (s != null) HeldBackTick();   // HeldRefs.cs: the new body takes over the references kept for it
                return s;
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public Sim PosHook_v036(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate)
            {
                try { CbProxyHome((SimDescription)(object)this); if (UdOn()) UdReleasedCalls.BeforeEnter(LotManager.GetLotAtPoint(position), "instantiate at", ((SimDescription)(object)this).FullName); } catch (Exception) { }
                Sim s = PosOrig(position, outfitKey, addInitialObjects, forceAlwaysAnimate);
                if (s != null && sUdStash.Count > 0) UdRestore(s);
                return s;
            }
            public Sim PosOrig(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate) { return null; } // receives SimDescription.Instantiate(Vector3,ResourceKey,bool,bool)
        }

        // the released bodies called a void BeforeEnter: the same name and return keep the _v036 copies' opcodes (no pop) and the
        // callee oldframes reads. A base class, so only UdHooks binds to it unqualified (InstHook and its copies are unmoved).
        public class UdReleasedCalls
        {
            public static void BeforeEnter(Lot lot, string why, string who) { Fixes.BeforeEnter(lot, why, who); }
        }

        public class UdHooks : UdReleasedCalls
        {
            public static bool GoHomeHook(Sim sim, bool driven, InteractionPriority pri, Sim.WalkStyle ws, Sims3.Gameplay.Autonomy.Callback a, Sims3.Gameplay.Autonomy.Callback b, Sims3.Gameplay.Autonomy.Callback c)
            {
                bool was = false;
                try { if (sim != null) was = Fixes.BeforeEnter(sim.LotHome, "go home", sim.FullName); } catch (Exception) { }
                bool sent = GoHomeOrig(sim, driven, pri, ws, a, b, c);
                if (was) try { Lot h = sim.LotHome; sUdNatHome = "clouded-desim: gohome-check sim=" + sim.FullName + " lot=0x" + h.LotId.ToString("X16") + " paged=" + (CbIndex(h.LotId) < 0) + " instantiated=True gohome=" + sent + " via=natural"; } catch (Exception) { }
                return sent;
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public static bool GoHomeHook_v036(Sim sim, bool driven, InteractionPriority pri, Sim.WalkStyle ws, Sims3.Gameplay.Autonomy.Callback a, Sims3.Gameplay.Autonomy.Callback b, Sims3.Gameplay.Autonomy.Callback c)
            {
                try { if (sim != null) BeforeEnter(sim.LotHome, "go home", sim.FullName); } catch (Exception) { }
                return GoHomeOrig(sim, driven, pri, ws, a, b, c);
            }
            public static bool GoHomeOrig(Sim sim, bool driven, InteractionPriority pri, Sim.WalkStyle ws, Sims3.Gameplay.Autonomy.Callback a, Sims3.Gameplay.Autonomy.Callback b, Sims3.Gameplay.Autonomy.Callback c) { return false; } // receives Sim.MakeSimGoHome (7 args)
        }
    }
}
