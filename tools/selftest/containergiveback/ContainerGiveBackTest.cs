using System;
using System.Collections.Generic;
using Sims3.Gameplay;

public class ResetException : Exception { }
public interface IGameObject { bool HasBeenDestroyed { get; } bool InInventory { get; } void Destroy(); }
public class Obj : IGameObject
{
    public bool Dead, Listed; public Exception OnDestroy;
    public bool HasBeenDestroyed { get { return Dead; } }
    public bool InInventory { get { return Listed; } }
    public void Destroy() { if (OnDestroy != null) throw OnDestroy; Dead = true; }
}
public class CraftedToyBoxToy : Obj { }

namespace Sims3.Gameplay
{
    public class InventoryItem { public IGameObject Object; public bool InUse; }
    public class InventoryStack { public List<InventoryItem> List = new List<InventoryItem>(); }
    // The order of steps is the game's: listed or unlisted first, listeners after.
    public class Inventory
    {
        public Dictionary<uint, InventoryStack> InventoryItems = new Dictionary<uint, InventoryStack>();
        public IGameObject Bad; public string At = ""; public Inventory Other; uint next = 1;
        void Hit(string step, IGameObject o)
        {
            if (o != Bad) return;
            if (At == step || (At.StartsWith("both") && step == "before-add")) { if (At.EndsWith("-reset")) throw new ResetException(); throw new Exception(step); }
            if (At == step + "-reset") throw new ResetException();
            if (At == "unflagged-" + step) throw new Exception(step);
        }
        public uint Put(IGameObject o, bool inUse, uint stack = 0)
        {
            if (stack == 0) { stack = next++; InventoryItems[stack] = new InventoryStack(); }
            InventoryItems[stack].List.Add(new InventoryItem { Object = o, InUse = inUse });
            ((Obj)o).Listed = true;
            return stack;
        }
        void Unlist(IGameObject o)
        {
            foreach (uint k in new List<uint>(InventoryItems.Keys))
            {
                if (InventoryItems[k].List == null) continue;
                InventoryItems[k].List.RemoveAll(i => i.Object == o);
                if (InventoryItems[k].List.Count == 0) InventoryItems.Remove(k);
            }
            ((Obj)o).Listed = false;
        }
        // A StacksWith that says no: the public remove finds nothing, except in the force-remove case.
        public void RemoveByForce(IGameObject o) { if (At == "force-remove") Unlist(o); }
        private void RemoveInternal(InventoryItem item, bool fromDispose, InventoryStack stack)
        {
            IGameObject o = item.Object;
            if (o == Bad && At == "force-remove") throw new Exception(At);
            Hit("before-remove", o);
            Unlist(o);
            Hit("after-remove", o);
            if (o == Bad && At == "moved") Other.Put(o, false);
            if (o != Bad && (At == "taken" || At == "dropped") && InInventory(Bad)) { Unlist(Bad); if (At == "taken") Other.Put(Bad, false); }
        }
        bool InInventory(IGameObject o) { foreach (InventoryStack s in InventoryItems.Values) if (s.List != null) foreach (InventoryItem i in s.List) if (i.Object == o) return true; return false; }
        public bool TryToAdd(IGameObject o)
        {
            if (o == Bad && At.StartsWith("refuse")) return false;
            if (o == Bad && At == "add-moved") { Other.Put(o, false); throw new Exception(At); }
            Hit("before-add", o); Put(o, false); Hit("after-add", o); return true;
        }
        public uint CreateNewStack(IGameObject o) { if (At.StartsWith("both")) Hit("before-add", o); return Put(o, false); }
    }
}

public static partial class T
{
    static int Main()
    {
        int bad = 0;
        // where the second toy ends: family, box, dead, other, or nowhere (dropped, or Destroy threw)
        string[] cases = {
            ":family", "before-remove:box", "after-remove:family", "after-remove-reset:family",
            "before-add:family", "before-add-reset:family", "after-add:family", "after-add-reset:family",
            "refuse:dead", "both:dead", "both-reset:dead", "refuse-destroy:nowhere", "refuse-destroy-reset:nowhere",
            "moved:other", "unflagged-before-remove:box", "taken:other", "dropped:nowhere", "add-moved:other", "force-remove:family", "null-stack:family" };
        foreach (int what in new[] { 1, 2 })
        foreach (string c in cases)
        {
            string at = c.Split(':')[0], end = c.Split(':')[1];
            Inventory box = new Inventory(), family = new Inventory(), other = new Inventory();
            Obj[] toys = { new CraftedToyBoxToy(), new CraftedToyBoxToy(), new CraftedToyBoxToy() };
            Obj stock = new Obj();
            uint stack = 0;
            foreach (Obj t in toys) stack = box.Put(t, t == toys[2], stack); // one stack of three, the last one in use
            box.Put(stock, false);
            if (at == "null-stack") box.InventoryItems[99] = new InventoryStack { List = null };
            if (at.StartsWith("unflagged")) toys[1].Listed = false; // listed, InInventory not set
            box.Bad = family.Bad = toys[1]; box.At = family.At = at; box.Other = family.Other = other;
            if (at.StartsWith("refuse-destroy")) toys[1].OnDestroy = at.EndsWith("-reset") ? (Exception)new ResetException() : new Exception(at);
            bool reset = false; int moved = -1; int[] errors = new int[3];
            try { moved = CgbMove(box, what, family, errors); } catch (ResetException) { reset = true; }
            catch (Exception e) { Console.WriteLine(e.GetType().Name); }
            bool stockMoves = what == 1;
            bool ok = reset == at.EndsWith("-reset") && CgbHolds(box, stock) == !stockMoves && CgbHolds(family, stock) == stockMoves && !stock.Dead;
            for (int i = 0; i < 3; i++)
            {
                string e = i == 1 ? end : "family";
                ok &= CgbHolds(family, toys[i]) == (e == "family") && CgbHolds(box, toys[i]) == (e == "box")
                    && CgbHolds(other, toys[i]) == (e == "other") && toys[i].Dead == (e == "dead");
            }
            int arrived = (end == "family" ? 3 : 2) + (stockMoves ? 1 : 0);
            ok &= (reset || moved == arrived) && errors[1] == 1 && errors[2] == arrived;
            if (at == "" || at == "moved" || at == "taken" || at == "dropped" || at == "refuse" || at == "null-stack") ok &= errors[0] == 0;
            else if (!at.EndsWith("-reset")) ok &= errors[0] > 0;
            Console.WriteLine((ok ? "ok   " : "FAIL ") + "what=" + what + " " + (at == "" ? "plain" : at));
            if (!ok) bad++;
        }
        // nothing given back (every add refused): the container is not counted
        Inventory b = new Inventory(), f = new Inventory(); Obj only = new CraftedToyBoxToy();
        b.Put(only, false); f.Bad = only; f.At = "refuse";
        int[] n = new int[3];
        bool none = CgbMove(b, 1, f, n) == 0 && n[1] == 0 && n[2] == 0;
        Console.WriteLine((none ? "ok   " : "FAIL ") + "nothing given back");
        if (!none) bad++;
        return bad;
    }
}
