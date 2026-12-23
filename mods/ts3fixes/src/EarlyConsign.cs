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
    // stepped over, [116640] trip-home events raised by us. 116641-116642 spare.
    public static partial class Fixes
    {
        static GameStates.TravelCallback sEcnEa;   // EA's own handler list while our stand-in is in its place (one ReturnFromVacationWorld call)
        static FieldInfo sEcnEvent;

        static void ApplyEarlyConsign()
        {
            sEcnEvent = typeof(GameStates).GetField("PreReturnHome", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Patch(typeof(GameStates), "ReturnFromVacationWorld", typeof(EcnHook), "ReturnHook", "ReturnOrig");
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
                    Sim s = SimDescription.Find(id).CreatedSim;
                    Inventory own = s != null && !s.HasBeenDestroyed ? s.Inventory : null;
                    int toOwn = 0, toFamily = 0, noPlace = 0;
                    IEnumerable items = d[id] as IEnumerable;
                    if (items != null) foreach (object co in items)
                    {
                        PropertyInfo p = co != null ? co.GetType().GetProperty("Object", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
                        IGameObject o = p != null ? p.GetValue(co, null) as IGameObject : null;
                        if (o == null || o.HasBeenDestroyed) continue;
                        if (EcnGive(own, o)) toOwn++;
                        else if (EcnGive(family, o)) toFamily++;
                        else noPlace++;
                    }
                    d.Remove(id);
                    c[116635] += toOwn; c[116636] += toFamily; c[116637] += noPlace;
                    DiagLine("earlyconsign: " + register.Name + ": a Sim without a household had an entry; items to the Sim " + toOwn + ", to the family " + toFamily + ", no place " + noPlace);
                }
            }
            catch (Exception ex) { c[116638]++; DiagLine("earlyconsign: error " + ex.GetType().Name + " " + ex.Message); }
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

        // EA's list back in place, with whatever subscribed in between.
        static GameStates.TravelCallback EcnRestore()
        {
            GameStates.TravelCallback ea = sEcnEa;
            sEcnEa = null;
            if (ea == null) return null;
            Delegate added = Delegate.Remove(sEcnEvent.GetValue(null) as Delegate, new GameStates.TravelCallback(EcnRaise));
            sEcnEvent.SetValue(null, Delegate.Combine(ea, added));
            return ea;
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
