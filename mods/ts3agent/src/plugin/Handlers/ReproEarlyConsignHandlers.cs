using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros earlyconsign-forced and earlyrelic-forced (docs/12308). repro_earlyconsign {op}: every op sets up, triggers
    // and puts back within this one call, so no other code sees the state in between. No trip is made and no register is placed.
    // The early leaver: the last Sim of the household who isn't selected, taken out with EA's own RemoveTemporary, on the early list
    // of a TravelData made for the call (at home there is none). Back with AddTemporary, which puts him last in the household (he keeps his place unless the selected Sim is the last).
    // {op: "item"} / {op: "empty"}: for each of the three gameplay registers an entry of that Sim, with one item consigned by EA's
    //   OnConsignedItem or with none, then EA's OnPreReturnHome alone (the event's other handlers don't run).
    // {op: "guard"}: Ts3Fixes.Fixes.EcnGuardCheck, four test handlers in the event's field, the first one throws.
    // {op: "relic"} / {op: "relicfamily"}: a relic claimed by that Sim, in no inventory / in the family's, then EA's
    //   UniqueObject.MoveToInventory (its event handler does nothing outside a travel world, so it isn't used).
    // {op: "relicread"}, a later call: is the relic still there? The verdict is given here, and the relic is taken away.
    //   A destroyed object is still found until the call is over (r27-big01: destroyed was false in every arm).
    // Answer: verdict BROKEN (EA's bug seen), FIXED, ODD (neither) or "setup: ..." (no verdict).
    public static partial class Handlers
    {
        delegate void EcnCall();

        static void RegisterReproEarlyConsign() { Dispatcher.Register("repro_earlyconsign", ReproEarlyConsign); }

        const BindingFlags kEcnAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static FieldInfo EcnField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kEcnAll);
            if (f == null) throw new McpException("setup: " + t.Name + "." + name + " not found");
            return f;
        }

        static EcnCall EcnBind(Type t, string name, object target)
        {
            MethodInfo m = t.GetMethod(name, kEcnAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("setup: " + t.Name + "." + name + " not found");
            return target == null
                ? (EcnCall)Delegate.CreateDelegate(typeof(EcnCall), m)            // bind-ok: concrete static method
                : (EcnCall)Delegate.CreateDelegate(typeof(EcnCall), target, m);   // bind-ok: concrete, non-virtual method
        }

        // How often the item lies in an inventory of these Sims or of the family (counted item by item, not with Contains).
        static int EcnCopies(List<Sim> sims, Inventory family, IGameObject o)
        {
            List<Inventory> all = new List<Inventory>();
            foreach (Sim s in sims) if (s != null && s.Inventory != null) all.Add(s.Inventory);
            if (family != null) all.Add(family);
            int n = 0;
            foreach (Inventory inv in all)
                foreach (IGameObject x in inv.FindAll<IGameObject>(false))
                    if (object.ReferenceEquals(x, o)) n++;
            return n;
        }

        static UniqueObject sEcnRelic;             // between op relic / relicfamily and op relicread
        static Household sEcnRelicOf;
        static UniqueObjectKey sEcnRelicMarks;     // claiming and destroying a relic both write the household's marks
        static string sEcnRelicThrew;
        static int sEcnRelicCopies;
        static bool sEcnRelicInFamily;

        static void EcnRelicAway()
        {
            UniqueObject u = sEcnRelic;
            Household h = sEcnRelicOf;
            sEcnRelic = null; sEcnRelicOf = null;
            if (u == null) return;
            EcnDrop(u);
            if (h != null && !h.HasBeenDestroyed) h.UniqueObjectsObtained = sEcnRelicMarks;
        }

        static object EcnRelicRead(Dictionary<string, object> r)
        {
            if (sEcnRelic == null) { r["verdict"] = "setup: no relic is out, run op relic or relicfamily first"; return r; }
            bool destroyed = sEcnRelic.HasBeenDestroyed;
            r["threw"] = sEcnRelicThrew;
            r["destroyed"] = destroyed;
            r["in_inventories"] = sEcnRelicCopies;
            r["in_family_inventory"] = sEcnRelicInFamily;
            EcnRelicAway();
            r["verdict"] = sEcnRelicThrew != "none" ? "ODD" : destroyed ? "BROKEN" : sEcnRelicCopies == 1 && sEcnRelicInFamily ? "FIXED" : "ODD";
            return r;
        }

        static void EcnDrop(GameObject g)
        {
            if (g == null || g.HasBeenDestroyed) return;
            if (g.InInventory && g.ItemComp != null && g.ItemComp.InventoryParent != null) g.ItemComp.InventoryParent.TryToRemove(g);
            g.Destroy();
        }

        static GameObject EcnItem(Sim a, Inventory family)
        {
            int tried = 0;
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                if (++tried > 400) break;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (g.ItemComp != null && !(g is INonPurgeableFromNPCInventory) && a.Inventory.CanAdd(g) && family.CanAdd(g)) return g;
                g.Destroy();
            }
            return null;
        }

        static object ReproEarlyConsign(Args args)
        {
            RequireLive();
            string op = args.Str("op", "item");
            Dictionary<string, object> r = Util.Obj();
            r["op"] = op;
            if (op == "guard")
            {
                Type fx = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { fx = asm.GetType("Ts3Fixes.Fixes", false); if (fx != null) break; }
                MethodInfo m = fx != null ? fx.GetMethod("EcnGuardCheck", BindingFlags.Static | BindingFlags.Public) : null;
                string line = m != null ? (string)m.Invoke(null, new object[0]) : "setup: Ts3Fixes.Fixes.EcnGuardCheck not found";
                r["guard"] = line;
                r["verdict"] = line.StartsWith("setup:") ? line : line == "ran=1234 threw=none left=4" ? "FIXED" : line == "ran=1 threw=InvalidOperationException left=4" ? "BROKEN" : "ODD";
                return r;
            }
            if (op == "relicread") return EcnRelicRead(r);
            EcnRelicAway();
            bool relic = op == "relic" || op == "relicfamily";
            if (!relic && op != "item" && op != "empty") throw new McpException("repro_earlyconsign: op must be item, empty, guard, relic, relicfamily or relicread");

            Household h = Household.ActiveHousehold;
            Sim a = null;
            if (h != null) foreach (SimDescription sd in h.AllSimDescriptions)
                if (sd.IsHuman && sd.CreatedSim != null && sd.CreatedSim.Inventory != null && sd.CreatedSim != PlumbBob.SelectedActor) a = sd.CreatedSim;
            if (a == null || h.SharedFamilyInventory == null)
            {
                r["verdict"] = "setup: no second Sim in the household";
                return r;
            }
            List<Sim> sims = new List<Sim>();
            foreach (SimDescription sd in h.AllSimDescriptions) if (sd.CreatedSim != null) sims.Add(sd.CreatedSim);
            if (!relic)
            {
                string all = null;
                foreach (Type t in new Type[] { typeof(ConsignmentRegister), typeof(PotionShopConsignmentRegister), typeof(BotShopRegister) })
                {
                    Dictionary<string, object> one = Util.Obj();
                    string v = EcnRegisterArm(t, op == "item", h, a, sims, one);
                    one["result"] = v;
                    r[t.Name] = one;
                    all = all == null || all == v ? v : v.StartsWith("setup:") || all.StartsWith("setup:") ? "setup: " + t.Name + " differs" : "ODD";
                }
                r["verdict"] = all;
            }
            else r["verdict"] = EcnRelicArm(op == "relicfamily", h, a, sims, r);
            return r;
        }

        // Takes the Sim out, runs EA's method, puts him and the travel data back. Returns the exception's name or "none".
        static string EcnAsEarlyLeaver(Household h, Sim a, EcnCall ea, EcnCall look)
        {
            FieldInfo tf = EcnField(typeof(GameStates), "sTravelData");
            object before = tf.GetValue(null);
            object travel = Activator.CreateInstance(tf.FieldType, true);
            FieldInfo state = EcnField(tf.FieldType, "mState");
            state.SetValue(travel, Enum.Parse(state.FieldType, "OnVacation"));
            List<Sim> early = new List<Sim>();
            early.Add(a);
            EcnField(tf.FieldType, "mEarlyDepartures").SetValue(travel, early);
            string threw = "none";
            try
            {
                tf.SetValue(null, travel);
                h.RemoveTemporary(a.SimDescription);
                try { ea(); }
                catch (Exception ex) { threw = ex.GetType().Name; }
                look();
            }
            finally
            {
                if (a.Household == null) h.AddTemporary(a.SimDescription);
                tf.SetValue(null, before);
            }
            return threw;
        }

        static string EcnRegisterArm(Type t, bool withItem, Household h, Sim a, List<Sim> sims, Dictionary<string, object> r)
        {
            Inventory family = h.SharedFamilyInventory.Inventory;
            FieldInfo lf = EcnField(t, "sConsignedObjects"), af = EcnField(t, "sConsignAttempts");
            FieldInfo cf = EcnField(t, "sItemsWereConsigned"), wf = EcnField(t, "sShouldShowAttemptsWarning");
            EcnCall ea = EcnBind(t, "OnPreReturnHome", null);
            MethodInfo consign = t.GetMethod("OnConsignedItem", kEcnAll);
            if (consign == null) return "setup: OnConsignedItem not found";
            GameObject g = withItem ? EcnItem(a, family) : null;
            if (withItem && g == null) return "setup: no catalogue object that fits an inventory";
            object list = lf.GetValue(null), consigned = cf.GetValue(null), warn = wf.GetValue(null);
            string threw = "none";
            int listed = 0, copies = 0;
            bool own = false, cleared = false, destroyed = false, usable = false;
            try
            {
                IDictionary mine = (IDictionary)Activator.CreateInstance(lf.FieldType);
                lf.SetValue(null, mine);
                if (withItem) consign.Invoke(null, new object[] { a, g });
                else mine[a.SimDescription.SimDescriptionId] = Activator.CreateInstance(lf.FieldType.GetGenericArguments()[1]);
                if (mine.Count != 1) return "setup: no entry";
                threw = EcnAsEarlyLeaver(h, a, ea, delegate
                {
                    IDictionary now = lf.GetValue(null) as IDictionary;
                    cleared = now == null;
                    if (now != null) foreach (object v in now.Values) listed += ((ICollection)v).Count;
                    if (g == null) return;
                    destroyed = g.HasBeenDestroyed;
                    copies = destroyed ? 0 : EcnCopies(sims, family, g);
                    own = !destroyed && a.Inventory.Contains(g);
                    usable = !destroyed && !g.InteractionsAreDisabled(InteractionsDisabledType.All);
                });
            }
            finally
            {
                lf.SetValue(null, list);
                cf.SetValue(null, consigned);
                wf.SetValue(null, warn);
                if (g != null)
                {
                    IDictionary attempts = af.GetValue(null) as IDictionary;
                    if (attempts != null) attempts.Remove(g.ObjectId);
                    EcnDrop(g);
                }
            }
            r["threw"] = threw;
            r["list_cleared"] = cleared;
            r["still_listed"] = listed;
            r["in_inventories"] = copies;
            r["in_own_inventory"] = own;
            r["destroyed"] = destroyed;
            r["usable"] = usable;
            if (a.Household != h) return "setup: the Sim was not put back";   // the item is destroyed when this call is over
            if (threw == "NullReferenceException" && !cleared && copies == 0 && listed == (withItem ? 1 : 0)) return "BROKEN";
            if (threw == "none" && cleared && (!withItem || copies == 1 && own && !destroyed && usable)) return "FIXED";
            return "ODD";
        }

        static string EcnRelicArm(bool inFamily, Household h, Sim a, List<Sim> sims, Dictionary<string, object> r)
        {
            Inventory family = h.SharedFamilyInventory.Inventory;
            UniqueObject u = null;
            try { u = GlobalFunctions.CreateObjectOutOfWorld("PanguAxe") as UniqueObject; } catch (Exception) { }
            if (u == null) return "setup: no relic could be made (World Adventures needed)";
            sEcnRelic = u; sEcnRelicOf = h; sEcnRelicMarks = h.UniqueObjectsObtained;
            bool done = false;
            try
            {
                if (inFamily && (!family.TryToAdd(u) || !family.Contains(u))) return "setup: the family's inventory didn't take the relic";
                EcnField(typeof(UniqueObject), "mClaimantId").SetValue(u, a.SimDescription.SimDescriptionId);
                EcnField(typeof(UniqueObject), "mClaimant").SetValue(u, a);
                sEcnRelicThrew = EcnAsEarlyLeaver(h, a, EcnBind(typeof(UniqueObject), "MoveToInventory", u), delegate
                {
                    sEcnRelicCopies = EcnCopies(sims, family, u);
                    sEcnRelicInFamily = family.Contains(u);
                });
                if (a.Household != h) return "setup: the Sim was not put back";
                done = true;
            }
            finally { if (!done) EcnRelicAway(); }
            return "MOVED";
        }
    }
}
