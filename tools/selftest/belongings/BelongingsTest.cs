// Items of NPCs without a body (StashBook.cs, docs/handoff/far-belongings-review-1213.md): played through with a small model of EA's
// inventories: a new entry at each add, the NPC purge of TryToAdd, Household.Dispose destroying what is left.
using System;
using System.Collections.Generic;
using System.Linq;
using Ts3Fixes;

static class BelongingsTest
{
    class Obj { public string N; public bool Dead; public Inv In; }
    class TwoInvs : Exception { public TwoInvs(string m) : base(m) { } }   // the model's own check: one item in two inventories
    class Ent { public Obj O; public bool InUse; }
    class Inv
    {
        public string N; public int Room = 99; public List<Ent> L = new List<Ent>();
        public bool Add(Obj o) { if (L.Count >= Room) return false; if (o.In != null) throw new TwoInvs(o.N + " is in two inventories"); L.Add(new Ent { O = o }); o.In = this; return true; }
        public bool Remove(Obj o) { Ent e = L.Find(x => x.O == o); if (e == null || e.InUse) return false; L.Remove(e); o.In = null; return true; }
        public void Dispose() { foreach (Ent e in L) e.O.Dead = true; L.Clear(); }
        public string Names { get { return string.Join(",", L.Select(e => e.O.N).OrderBy(x => x, StringComparer.Ordinal).ToArray()); } }
    }
    class Who { public string N; public Inv Family; public bool Valid = true; }
    class Ops : IStashOps
    {
        public Inv SpareInv = new Inv { N = "npcs" }; public int LostN; public string Why = "";
        public bool Gone(object o) { return ((Obj)o).Dead; }
        public object Entry(object inv, object o) { return ((Inv)inv).L.Find(e => e.O == o && !e.InUse); }
        public bool Take(object inv, object o) { return ((Inv)inv).Remove((Obj)o); }
        public bool Put(object inv, object o) { return ((Inv)inv).Add((Obj)o); }
        public object Family(object who) { return ((Who)who).Family; }
        public object Spare() { return SpareInv; }
        public bool Valid(object who) { return ((Who)who).Valid; }
        public void Lost(object who, object o, string why) { LostN++; Why = why; }
    }

    static int bad;
    static void Is<T>(T got, T want, string what) { if (!Equals(got, want)) { bad++; Console.WriteLine("FAIL " + what + ": got " + got + ", want " + want); } }

    static StashBook B; static Ops P;
    static void New() { B = new StashBook(); P = new Ops(); }
    static Inv Body(params string[] items) { Inv i = new Inv { N = "sim" }; foreach (string n in items) i.Add(new Obj { N = n }); return i; }
    // what UdKeepState does
    static void Take(ulong id, Who w, Inv body)
    {
        foreach (Ent e in body.L.ToArray()) { body.Remove(e.O); w.Family.Add(e.O); B.Note(id, w, w.Family, e.O, P); }
        body.Dispose();
    }

    // the model's own check stops the play: a FAIL line and exit 1 (any other throw stays a crash, never a kill)
    static int Main() { try { return Play(); } catch (TwoInvs x) { Console.WriteLine("FAIL " + x.Message); return 1; } }

    static int Play()
    {
        Who a = new Who { N = "A1" }; Inv famA, famB, body, back; Obj own;

        // F2: played A, now B plays; every save rebuilds A's Sim and takes it again; then back to A. Harvest is purgeable for an NPC
        New(); a.Family = famA = new Inv { N = "A" }; own = new Obj { N = "player" }; famA.Add(own);
        body = Body("fish", "harvest", "phone");
        for (int save = 0; save < 3; save++)
        {
            Take(1, a, body); Is(famA.Names, "fish,harvest,phone,player", "away: in the family inventory");
            body = Body(); Is(B.Back(1, body, P, null), 3, "save " + save + ": all back");
            Is(body.Names, "fish,harvest,phone", "save " + save + ": the Sim has its items"); Is(famA.Names, "player", "save " + save + ": the player's own item stays");
        }
        Is(B.Has(1), false, "nothing noted once back"); Is(B.Back(1, Body(), P, null), 0, "exactly once"); Is(P.LostN, 0, "nothing lost");

        // the player took one out and put it back, sold another, one is in use: none of these goes into the Sim
        New(); a.Family = famA = new Inv(); body = Body("gem", "fish", "book", "potion"); Obj[] o = body.L.Select(e => e.O).ToArray();
        Take(1, a, body); famA.Remove(o[0]); famA.Add(o[0]); famA.Remove(o[1]); o[1].Dead = true; famA.L.Find(e => e.O == o[2]).InUse = true;
        back = Body(); Is(B.Back(1, back, P, null), 1, "only the untouched one"); Is(back.Names, "potion", "untouched item back");
        Is(famA.Names, "book,gem", "touched items stay with the family"); Is(P.LostN, 2, "both logged");

        // a body with no room: back to the family inventory, logged
        New(); a.Family = famA = new Inv(); Take(1, a, Body("x", "y")); back = new Inv { Room = 1 };
        Is(B.Back(1, back, P, null), 1, "room for one"); Is(back.L.Count + famA.L.Count, 2, "no item between inventories"); Is(P.Why, "no room", "no room logged");

        // F3: the Sim changed household while away; the old one still exists
        New(); a.Family = famA = new Inv(); famB = new Inv(); Take(1, a, Body("harvest", "phone")); a.Family = famB;
        back = Body(); Is(B.Back(1, back, P, null), 2, "moved: all back"); Is(back.Names + "/" + famA.Names + "/" + famB.Names, "harvest,phone//", "moved: out of the old family inventory");

        // F3: the old household goes: last member out (no household for a moment), EA disposes it, then the Sim joins the new one
        New(); a.Family = famA = new Inv(); famB = new Inv(); Take(1, a, Body("harvest", "phone")); famA.Add(new Obj { N = "old" });
        a.Family = null; B.HouseGone(famA, P); Is(famA.Names, "old", "only its items leave"); famA.Dispose(); Is(B.Loose, 2, "waiting");
        a.Family = famB; B.Settle(P, true); Is(famB.Names, "harvest,phone", "in the household of now"); Is(B.Loose, 0, "none waiting"); B.Settle(P, true); Is(famB.L.Count, 2, "once");
        back = Body(); Is(B.Back(1, back, P, null), 2, "dissolved: all back"); Is(famB.Names, "", "dissolved: none left behind");
        // made in the same frame, before the settle
        New(); a.Family = famA = new Inv(); Take(1, a, Body("phone")); a.Family = null; B.HouseGone(famA, P); famA.Dispose();
        back = Body(); Is(B.Back(1, back, P, null), 1, "waiting item back"); Is(B.Loose, 0, "count follows");
        // already in the new household when the old one goes
        New(); a.Family = famA = new Inv(); famB = new Inv(); Take(1, a, Body("phone")); a.Family = famB; B.HouseGone(famA, P); famA.Dispose(); Is(famB.Names, "phone", "moved at once");
        // EA's merge moved the family inventory before
        New(); a.Family = famA = new Inv(); famB = new Inv(); Take(1, a, Body("phone")); a.Family = famB; foreach (Ent e in famA.L.ToArray()) { famA.Remove(e.O); famB.Add(e.O); }
        B.HouseGone(famA, P); famA.Dispose(); back = Body(); Is(B.Back(1, back, P, null), 1, "merged household: back");
        // the player handled it before the household went: it is the household's
        New(); a.Family = famA = new Inv(); famB = new Inv(); body = Body("phone"); own = body.L[0].O; Take(1, a, body); famA.Remove(own); famA.Add(own); a.Family = famB; B.HouseGone(famA, P); Is(famA.Names, "phone", "touched item goes with its household");
        // no household in time: the NPC household keeps it, and the Sim still gets it
        New(); a.Family = famA = new Inv(); Take(1, a, Body("phone")); a.Family = null; B.HouseGone(famA, P); famA.Dispose(); B.Settle(P, false); Is(B.Loose, 1, "not yet"); B.Settle(P, true);
        Is(P.SpareInv.Names, "phone", "kept"); Is(P.Why, "no household", "kept: logged"); back = Body(); Is(B.Back(1, back, P, null), 1, "kept item back");
        // members that go with the household, and Sims that no longer exist, are EA's
        New(); a.Family = famA = new Inv(); Take(1, a, Body("phone")); B.HouseGone(famA, P); Is(famA.Names, "phone", "a member goes with it");
        Who gone = new Who { N = "gone", Family = famA = new Inv() }; Take(2, gone, Body("pen")); gone.Family = null; gone.Valid = false; B.HouseGone(famA, P); Is(B.Loose, 0, "a deleted Sim's items are EA's");

        // a second take before the first note was used adds to it
        New(); a.Family = famA = new Inv(); Take(1, a, Body("x")); Take(1, a, Body("y")); back = Body(); B.Back(1, back, P, null); Is(back.Names, "x,y", "two takes, both back");

        // F7: Sims that never return do not push out the living
        New(); famA = new Inv { Room = 9999 };
        for (ulong i = 0; i < 600; i++) { Who w = new Who { Family = famA, Valid = i >= 500 }; Take(i + 10, w, Body("i" + i)); }
        Is(B.Has(609), true, "the 600th is noted"); Is(B.Has(510), true, "a living one stays"); Is(B.Has(10), false, "a gone one is dropped"); Is(B.Count, 100, "only the living");
        New(); for (ulong i = 0; i < 513; i++) Take(i, new Who { Family = famA }, Body("k" + i)); Is(B.Count, 513, "513 living Sims, none refused");

        Console.WriteLine(bad == 0 ? "belongings: all cases pass" : "belongings: " + bad + " FAIL");
        return bad == 0 ? 0 : 1;
    }
}
