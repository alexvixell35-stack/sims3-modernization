using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // earlyconsign (tuning kEarlyConsign, default on; docs/12308). Crash guard, the household's trip home.
    //
    // A Sim who leaves a trip before the others (drop-out at university, "return home" for one Sim on a holiday) is taken out
    // of the household and kept on GameStates' early list; he is put back only after GameStates.PreReturnHome has run
    // [verified, decompiled]. The PreReturnHome handler of all four consignment registers finds him (SimDescription.Find looks
    // through the early list, and through the urns of the dead) and reads his household's family inventory before it looks at
    // any item: null, exception, even when nothing is on sale any more. ReturnFromVacationWorld doesn't catch it, so the rest of the way
    // home (early leavers put back, move-out, world switch) is skipped; EA's next try at midnight meets the same entry.
    // Fix 1 (EcnBefore, called by the four hooks of ConsignReturn.cs): entries whose Sim has no family inventory are settled
    // before EA's handler: each item goes to the Sim himself (he is put back before the export, so it comes home with him),
    // else to the family's inventory, and the entry is taken off the list. TryToAddTemporary, not TryToAdd: he is no
    // household Sim at that moment, and EA's TryToAdd destroys most items given to such a Sim and still says true.
    // Fix 2 (EcnHook): while ReturnFromVacationWorld runs, EA's event is raised handler by handler, so one that fails
    // (these or any other) no longer takes the rest of the trip with it. Every failure is counted and logged.
    // Counters: [116633] entries of a Sim with no family inventory, [116634] would (off), [116635] items to the Sim himself,
    // [116636] to the family, [116637] items no inventory took, [116638] our errors, [116639] handlers that failed and were
    // stepped over, [116640] trip-home events raised by us; earlyrelic: [116641] relics kept, [116642] would (off).
    //
    // earlyrelic (tuning kEarlyRelic, default on; docs/12308 section 3a). UniqueObject.MoveToInventory, on the same event, gives a relic
    // that lies on the lot or in the family's inventory to the Sim who claimed it. When he left early he is no household Sim, so
    // ForceAdd destroys it, and the household's "already found" mark stays: it can never be found again [verified, decompiled].
    // Fix (EcnRelicHook): in the family's hands it stays where it is, from the lot it goes to the family's inventory. Not to the
    // Sim: the relic's own "added" handler writes to his household, which he doesn't have.
    public static partial class Fixes
    {
        static GameStates.TravelCallback sEcnEa;   // EA's own handler list while our stand-in is in its place (one ReturnFromVacationWorld call)
        static FieldInfo sEcnEvent;
        static FieldInfo sEcnClaimant;
        static string sEcnRan = "";

        static void ApplyEarlyConsign()
        {
            sEcnEvent = typeof(GameStates).GetField("PreReturnHome", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Patch(typeof(GameStates), "ReturnFromVacationWorld", typeof(EcnHook), "ReturnHook", "ReturnOrig");
            sEcnClaimant = typeof(UniqueObject).GetField("mClaimantId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Patch(typeof(UniqueObject), "MoveToInventory", typeof(EcnRelicHook), "MoveHook", "MoveOrig");
        }

        static Inventory EcnFamily(Household h)
        {
            return h != null && h.SharedFamilyInventory != null ? h.SharedFamilyInventory.Inventory : null;
        }

        static void EcnBefore(Type register, object owner, string field)
        {
            int[] c = PatchCounters();
            try
            {
                IDictionary d = CnrList(register, owner, field);
                if (d == null || d.Count == 0) return;
                List<ulong> stuck = null;
                foreach (object k in d.Keys)
                {
                    SimDescription sd = SimDescription.Find((ulong)k);
                    if (sd == null || EcnFamily(sd.Household) != null) continue;   // EA's handler deals with these
                    if (stuck == null) stuck = new List<ulong>();
                    stuck.Add((ulong)k);
                }
                if (stuck == null) return;
                c[116633] += stuck.Count;
                if (!ShortcutOn("earlyconsign")) { c[116634] += stuck.Count; return; }
                Inventory family = EcnFamily(Household.ActiveHousehold ?? GameStates.sOldActiveHousehold);
                foreach (ulong id in stuck)
                {
                    try { EcnSettle(register, d, id, family); }   // one entry that fails doesn't keep the others
                    catch (Exception ex) { c[116638]++; DiagLine("earlyconsign: error " + ex.GetType().Name + " " + ex.Message + ", an entry was left to EA"); }
                }
            }
            catch (Exception ex) { c[116638]++; DiagLine("earlyconsign: error " + ex.GetType().Name + " " + ex.Message); }
        }

        static void EcnSettle(Type register, IDictionary d, ulong id, Inventory family)
        {
            int[] c = PatchCounters();
            Sim s = SimDescription.Find(id).CreatedSim;
            Inventory own = s != null && !s.HasBeenDestroyed ? s.Inventory : null;
            int toOwn = 0, toFamily = 0, noPlace = 0;
            List<IGameObject> objects = new List<IGameObject>();
            IEnumerable items = d[id] as IEnumerable;
            if (items != null) foreach (object co in items)
            {
                if (co == null) continue;
                PropertyInfo p = co.GetType().GetProperty("Object", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p == null) throw new InvalidOperationException("no Object property on " + co.GetType().Name);   // before anything is moved: never drop an entry we can't read
                IGameObject o = p.GetValue(co, null) as IGameObject;
                if (o != null && !o.HasBeenDestroyed) objects.Add(o);
            }
            foreach (IGameObject o in objects)
            {
                if (EcnGive(own, o)) toOwn++;
                else if (EcnGive(family, o)) toFamily++;
                else noPlace++;
            }
            d.Remove(id);
            c[116635] += toOwn; c[116636] += toFamily; c[116637] += noPlace;
            DiagLine("earlyconsign: " + register.Name + ": a Sim without a household had an entry; items to the Sim " + toOwn + ", to the family " + toFamily + ", no place " + noPlace);
        }

        // true: the item is in this inventory. An event listener that fails after EA stored the item doesn't make us store it twice.
        static bool EcnGive(Inventory inv, IGameObject o)
        {
            if (inv == null) return false;
            try { if (inv.Contains(o)) return true; inv.TryToAddTemporary(o); }
            catch (Exception ex) { PatchCounters()[116638]++; DiagLine("earlyconsign: error " + ex.GetType().Name + " while an item was given back"); }
            return inv.Contains(o);
        }

        // Puts our stand-in in the place of EA's handler list. False: nothing to do, or already in place (a call within the call).
        static bool EcnArm()
        {
            if (sEcnEvent == null || sEcnEa != null || !ShortcutOn("earlyconsign")) return false;
            GameStates.TravelCallback ea = sEcnEvent.GetValue(null) as GameStates.TravelCallback;
            if (ea == null) return false;
            sEcnEa = ea;
            sEcnEvent.SetValue(null, new GameStates.TravelCallback(EcnRaise));
            return true;
        }

        // EA's list back in place, with whatever subscribed in between (one tick); returns EA's part only: the raise that called our
        // stand-in runs the others itself right after it, so raising them here too ran them twice (r30-big01). An object destroyed in between took itself off
        // our stand-in, not off EA's list: it is taken off here, or the static list would keep it for good.
        static GameStates.TravelCallback EcnRestore()
        {
            GameStates.TravelCallback ea = sEcnEa;
            sEcnEa = null;
            if (ea == null) return null;
            Delegate added = Delegate.Remove(sEcnEvent.GetValue(null) as Delegate, new GameStates.TravelCallback(EcnRaise));
            Delegate mine = ea;
            foreach (Delegate h in ea.GetInvocationList())
            {
                GameObject g = h.Target as GameObject;
                if (g != null && g.HasBeenDestroyed) mine = Delegate.Remove(mine, h);
            }
            sEcnEvent.SetValue(null, Delegate.Combine(mine, added));
            return mine as GameStates.TravelCallback;
        }

        // Called by EA's `PreReturnHome()`. The list goes back first: many handlers unsubscribe themselves.
        static void EcnRaise()
        {
            GameStates.TravelCallback ea = EcnRestore();
            if (ea == null) return;
            int[] c = PatchCounters();
            c[116640]++;
            foreach (Delegate h in ea.GetInvocationList())
            {
                try { ((GameStates.TravelCallback)h)(); }
                catch (ResetException) { throw; }
                catch (Exception ex)
                {
                    c[116639]++;
                    DiagLine("earlyconsign: trip-home handler of " + (h.Method != null && h.Method.DeclaringType != null ? h.Method.DeclaringType.Name : "?") + " failed, the trip goes on: " + ex);
                }
            }
        }

        // true: dealt with here, EA's MoveToInventory must not run.
        static bool EcnRelic(UniqueObject u)
        {
            int[] c = PatchCounters();
            try
            {
                if (u == null || u.HasBeenDestroyed || u.Unclaimed || u.Household != null) return false;
                // a claimant nobody knows (another family's relic): EA's
                if (sEcnClaimant == null || SimDescription.Find((ulong)sEcnClaimant.GetValue(u)) == null) return false;
                Inventory at = u.InInventory && u.ItemComp != null ? u.ItemComp.InventoryParent : null;
                object holder = at != null ? at.Owner : null;
                Sim hs = holder as Sim;
                SharedFamilyInventory hf = holder as SharedFamilyInventory;
                if (holder != null && hs == null && hf == null) return false;   // a chest: EA leaves it there
                if (hs != null && hs.Household == null) return false;           // on the early leaver himself: EA leaves it there
                if (!ShortcutOn("earlyrelic")) { c[116642]++; return false; }
                Household h = Household.ActiveHousehold ?? GameStates.sOldActiveHousehold;
                if (h != null && (hs != null && hs.Household == h || hf != null && hf.OwnerHousehold == h)) { c[116641]++; return true; }
                Inventory family = EcnFamily(h);
                bool kept = false;
                if (family != null && family.CanAdd(u))
                {
                    if (at != null) at.TryToRemove(u);
                    kept = EcnGive(family, u);
                }
                c[kept ? 116641 : 116637]++;
                DiagLine("earlyrelic: " + u.GetType().Name + " of a Sim without a household: " + (kept ? "to the family" : "no place, left where it is"));
                return true;
            }
            catch (Exception ex) { c[116638]++; DiagLine("earlyrelic: error " + ex.GetType().Name + " " + ex.Message); return false; }
        }

        static void EcnTest1() { sEcnRan += "1"; throw new InvalidOperationException("earlyconsign test handler"); }
        static void EcnTest2() { sEcnRan += "2"; }
        static void EcnTest3() { sEcnRan += "3"; }
        static void EcnTest4() { sEcnRan += "4"; }

        // Agent check (repro earlyconsign-forced): fix 2 on a list of four test handlers in the event's own field; the first one
        // throws, the last one subscribes after our stand-in is in place. The event is raised as EA raises it, but
        // ReturnFromVacationWorld itself is not called (it starts the world switch). EA's list is put back.
        public static string EcnGuardCheck()
        {
            if (sEcnEvent == null || sEcnEa != null) return "setup: event field not found or a trip home is running";
            object saved = sEcnEvent.GetValue(null);
            bool armed = false;
            string threw = "none";
            int left = 0;
            sEcnRan = "";
            try
            {
                sEcnEvent.SetValue(null, Delegate.Combine(new Delegate[] { new GameStates.TravelCallback(EcnTest1), new GameStates.TravelCallback(EcnTest2), new GameStates.TravelCallback(EcnTest3) }));
                armed = EcnArm();
                sEcnEvent.SetValue(null, Delegate.Combine(sEcnEvent.GetValue(null) as Delegate, new GameStates.TravelCallback(EcnTest4)));
                try { ((GameStates.TravelCallback)sEcnEvent.GetValue(null))(); }
                catch (Exception ex) { threw = ex.GetType().Name; }
                left = (sEcnEvent.GetValue(null) as Delegate).GetInvocationList().Length;
            }
            finally
            {
                if (armed) EcnRestore();
                sEcnEvent.SetValue(null, saved);
            }
            return "ran=" + sEcnRan + " threw=" + threw + " left=" + left;
        }

        // Swapped onto UniqueObject.MoveToInventory: `this` is EA's relic. Its other caller (a household merge) has a claimant
        // with a household and goes straight to EA's.
        public class EcnRelicHook
        {
            public void MoveHook() { if (!EcnRelic((object)this as UniqueObject)) MoveOrig(); }
            public void MoveOrig() { } // receives UniqueObject.MoveToInventory
        }

        // Swapped onto GameStates.ReturnFromVacationWorld (static; it sleeps one tick behind the loading screen).
        public class EcnHook
        {
            public static void ReturnHook()
            {
                bool armed = EcnArm();
                try { ReturnOrig(); }
                finally { if (armed) EcnRestore(); }
            }
            public static void ReturnOrig() { } // receives GameStates.ReturnFromVacationWorld
        }
    }
}
