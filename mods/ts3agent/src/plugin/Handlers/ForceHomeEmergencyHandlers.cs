using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Controllers;

namespace Ts3Agent
{
    // Forced repros for docs/12190 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Parties and burglars are made without their constructor for one call and never run. All in one step, nothing waits.
    public static partial class Handlers
    {
        static void RegisterForceHomeEmergency()
        {
            Dispatcher.Register("partybreak_force", delegate (Args a) { return FheRun(a, 0); });
            Dispatcher.Register("malepregsafe_force", delegate (Args a) { return FheRun(a, 1); });
            Dispatcher.Register("stuffback_force", delegate (Args a) { return FheRun(a, 2); });
            Dispatcher.Register("stolenputback_force", delegate (Args a) { return FheRun(a, 3); });
            Dispatcher.Register("puddlestep_force", delegate (Args a) { return FheRun(a, 4); });
        }

        static readonly string[] kFheSwitch = { "partybreak", "malepregsafe", "stuffback", "stolenputback", "puddlestep" };
        static readonly int[] kFheWould = { 112200, 112203, 112206, 112209, 112212 };
        const BindingFlags kFheAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFheBase;
        static bool sFheSet;
        delegate int FheInt();
        delegate bool FhePuddle(ulong lotId, LotLocation location, CompassDirection origin, ref int depth, float timeout, ref LotLocation made, ushort mask);
        static readonly List<GameObject> sFheMade = new List<GameObject>();
        static readonly List<LotLocation> sFheTile = new List<LotLocation>();
        static Sim sFheSim;
        static RepairableComponent sFheRep;
        static object sFheTime, sFheBreaks;
        static bool sFheMoved, sFheBug;
        static Vector3 sFheFrom;
        static GameObject sFheFloor, sFheTop, sFheBlock, sFheTable;
        static Slot sFheSlot;
        static string sFheWhat;

        static object FheGet(object o, Type t, string f) { return t.GetField(f, kFheAll).GetValue(o); }
        static void FheSet(object o, Type t, string f, object v) { t.GetField(f, kFheAll).SetValue(o, v); }
        static Delegate FheFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFheAll)); }  // bind-ok: EA's concrete method

        static Sim FheActive()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null) throw new McpException("no active Sim with a home");
            return a;
        }

        static bool FheMan(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsMale && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsFrankenstein && s.LotCurrent != null
                && !s.IsSleeping && s.Parent == null && !s.BuffManager.HasElement(BuffNames.MalePregnancy);
        }

        // A situation of this class on the home lot of the active Sim, without its constructor: it starts nothing.
        static object FheBare(Type t)
        {
            object o = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(t);
            FheSet(o, typeof(RootSituation), "mLot", sFheSim.LotHome);
            return o;
        }

        // One use of the object past its unbreakable hours, as if new. True = it broke; it is repaired again.
        static bool FheUse()
        {
            FheSet(sFheRep, typeof(RepairableComponent), "mCanBeBrokenTime", new DateAndTime(0L));
            FheSet(sFheRep, typeof(RepairableComponent), "mNumberOfBreaks", 0);
            bool broke = sFheRep.UpdateBreakage(0, sFheSim);
            if (sFheRep.Broken) sFheRep.ForceRepaired(null);
            return broke;
        }

        static GameObject FheThing(string name)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject;
            if (g == null) throw new McpException("could not make " + name);
            sFheMade.Add(g);
            return g;
        }

        static bool sFheThrew;
        static GameObject sFheGone;  // stuffback: the stolen thing that no longer exists

        static Sims3.Gameplay.Services.BurglarSituation FheBurglar()
        {
            Sims3.Gameplay.Services.BurglarSituation b = (Sims3.Gameplay.Services.BurglarSituation)FheBare(typeof(Sims3.Gameplay.Services.BurglarSituation));
            b.StolenObjects = new List<GameObject>();
            return b;
        }

        // The way EA's burglar takes a thing.
        static void FheSteal(Sims3.Gameplay.Services.BurglarSituation b, GameObject g)
        {
            g.UnParent();
            g.RemoveFromWorld();
            b.StolenObjects.Add(g);
        }

        static bool FheStock(GameObject g) { return sFheSim.Household.SharedFamilyInventory.Inventory.Contains(g); }

        // The goods come back. True = the moodlet of this origin is still there; it is taken off again.
        // gone: a thing that was destroyed a step earlier. Destroy ends only after the call, so in the same call it would still count as there.
        static bool FheReturn(Origin origin, GameObject gone)
        {
            Sims3.Gameplay.Services.BurglarSituation b = FheBurglar();
            b.StolenObjects.Add(FheThing("musicalInstrumentGuitar"));
            if (gone != null) b.StolenObjects.Add(gone);
            sFheSim.BuffManager.AddElement(BuffNames.StuffTaken, origin);
            if (!sFheSim.BuffManager.HasElement(BuffNames.StuffTaken)) throw new McpException("the moodlet was refused");
            try { b.ReturnStolenGoods(); }
            catch (Exception) { if (gone == null) throw; sFheThrew = true; }  // EA's own step may not take a thing that no longer exists
            Inventory stock = sFheSim.Household.SharedFamilyInventory.Inventory;
            if (gone != null && stock.Contains(gone)) stock.RemoveByForce(gone);
            bool left = sFheSim.BuffManager.HasElement(BuffNames.StuffTaken);
            sFheSim.BuffManager.RemoveElement(BuffNames.StuffTaken);
            return left;
        }

        static LotLocation FheStep(LotLocation l, int i)
        {
            if (i == 0) l.mZ++; else if (i == 1) l.mZ--; else if (i == 2) l.mX++; else l.mX--;
            return l;
        }

        // The tiles beside this one that can take a puddle, by EA's own tests.
        static List<LotLocation> FheGood(ulong lot, LotLocation at)
        {
            List<LotLocation> good = new List<LotLocation>();
            for (int i = 0; i < 4; i++)
            {
                LotLocation n = FheStep(at, i);
                if (World.GetRoomId(lot, n) == n.mRoom && !World.HasPuddle(lot, n) && !World.WallExistsBetween(lot, at, n) && Sims3.Gameplay.Controllers.PuddleManager.IsValidPuddleLocation(lot, n)) good.Add(n);
            }
            return good;
        }

        // Indoor tiles at home under an object, dry two tiles around.
        static void FheTiles()
        {
            Lot home = sFheSim.LotHome;
            foreach (GameObject o in home.GetObjects<GameObject>())
            {
                LotLocation at = LotLocation.Invalid;
                if (!o.InWorld || o is Sim || World.GetLotLocation(o.Position, ref at) != home.LotId || at.mRoom == 0 || sFheTile.Contains(at)) continue;
                if (World.HasPuddle(home.LotId, at) || Sims3.Gameplay.Controllers.PuddleManager.IsValidPuddleLocation(home.LotId, at)) continue;
                bool wet = false;
                for (int i = 0; i < 4; i++)
                    for (int k = 0; k < 4; k++) wet |= World.HasPuddle(home.LotId, FheStep(at, i)) || World.HasPuddle(home.LotId, FheStep(FheStep(at, i), k));
                if (!wet && FheGood(home.LotId, at).Count >= 2) sFheTile.Add(at);
            }
        }

        static Sims3.Gameplay.Services.BurglarSituation sFheLate;  // stolenputback: its one thing stood on a table that no longer exists
        static GameObject sFheHigh, sFheLost;
        static float sFheUp;

        // A second table of the same kind with a laptop on it; the laptop is stolen, then the table is destroyed. Destroy ends only after the
        // call, so this belongs in setup: at the trigger the table is really gone.
        static void FheLoseTable()
        {
            sFheLost = GlobalFunctions.CreateObjectOutOfWorld(sFheTable.GetResourceKey()) as GameObject;
            if (sFheLost == null) throw new McpException("setup: no second " + sFheTable.GetType().Name + " could be made");
            sFheMade.Add(sFheLost);
            Vector3 pos = sFheTable.Position, fwd = sFheTable.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(sFheLost, ref pos, ref fwd)) throw new McpException("setup: no room at home for a second table");
            sFheLost.SetPosition(pos);
            sFheLost.SetForward(fwd);
            sFheLost.AddToWorld();
            sFheHigh = FheThing("ComputerLaptop");
            if (!sFheHigh.ParentToSlot(sFheLost, sFheSlot)) throw new McpException("setup: the laptop did not fit on the second table");
            sFheHigh.AddToWorld();
            if (sFheHigh.LotCurrent != sFheSim.LotHome) throw new McpException("setup: the second table is not on the home lot");
            sFheLate = FheBurglar();
            FheSteal(sFheLate, sFheHigh);
            sFheUp = sFheHigh.Position.y - World.SnapToFloor(sFheHigh.Position).y;
            if (sFheUp <= 0.2f) throw new McpException("setup: the place on the table is only " + sFheUp.ToString("0.00") + " m above the floor");
            sFheLost.Destroy();
        }

        static object FheRun(Args a, int part)
        {
            RequireLive();
            string sw = kFheSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FheUndo(); sFheSet = true; FheSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFheSet; FheUndo(); return r; }
            if (!sFheSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112214) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFheBase = (int[])c.Clone(); FheTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFheBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFheWould[part];
            int would = c[ws] - sFheBase[ws], fixd = c[ws + 1] - sFheBase[ws + 1], err = c[ws + 2] - sFheBase[ws + 2];
            bool bug;
            string detail = FheRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FheSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFheSwitch[part];
            switch (sw)
            {
                case "partybreak":
                {
                    sFheSim = FheActive();
                    if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("University Life is not installed");
                    if (sFheSim.BuffManager.HasLuckyBuff() || sFheSim.BuffManager.HasUnluckyBuff() || sFheSim.LotHome.IsDormitoryLot) throw new McpException("a lucky or unlucky moodlet, or a dormitory, changes the chance");
                    foreach (GameObject o in sFheSim.LotHome.GetObjects<GameObject>())
                    {
                        RepairableComponent c = o.Repairable;
                        if (c == null || c.Broken || o.InUse || !o.InWorld || o.Upgradable != null && o.Upgradable.Unbreakable || (bool)FheGet(c, typeof(RepairableComponent), "mNeverBreakAgain")) continue;
                        int n = ((FheInt)FheFn(typeof(FheInt), c, typeof(RepairableComponent), "ChanceOfBreak"))();
                        if (n < 1 || n > 12) continue;
                        sFheRep = c;
                        sFheTime = FheGet(c, typeof(RepairableComponent), "mCanBeBrokenTime");
                        sFheBreaks = FheGet(c, typeof(RepairableComponent), "mNumberOfBreaks");
                        r["object"] = o.GetType().Name;
                        return;
                    }
                    throw new McpException("no breakable object at home");
                    break;
                }
                case "malepregsafe":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (FheMan(s) && s.CanBeKilled()) { sFheSim = s; break; }
                    if (sFheSim == null)
                    {
                        Sim a = FheActive();
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        {
                            if (!FheMan(s) || s.IsSelectable || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                            Vector3 pos = a.Position, fwd = a.ForwardVector;
                            if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) throw new McpException("no room beside the active Sim");
                            sFheSim = s;
                            sFheFrom = s.Position;
                            sFheMoved = true;
                            s.InteractionQueue.CancelAllInteractions();
                            s.SetPosition(pos);
                            break;
                        }
                    }
                    if (sFheSim == null) throw new McpException("no adult man in town");
                    r["moved"] = sFheMoved;
                    break;
                }
                case "stuffback":
                {
                    sFheSim = FheActive();
                    if (sFheSim.BuffManager.HasElement(BuffNames.StuffTaken)) throw new McpException("the active Sim has the moodlet already");
                    sFheGone = FheThing("musicalInstrumentGuitar");
                    sFheGone.Destroy();
                    break;
                }
                case "stolenputback":
                {
                    sFheSim = FheActive();
                    Lot lot = sFheSim.LotHome;
                    sFheFloor = FheThing("musicalInstrumentGuitar");
                    sFheTop = FheThing("ComputerLaptop");
                    sFheBlock = FheThing("ComputerLaptop");
                    foreach (GameObject o in lot.GetObjects<GameObject>())
                    {
                        if (!(o is ISurface) || !o.InWorld || o.InUse) continue;
                        Slot[] slots = o.GetContainmentSlots();
                        if (slots == null) continue;
                        foreach (Slot s in slots)
                        {
                            if (o.GetContainedObject(s) != null || !sFheTop.ParentToSlot(o, s)) continue;
                            sFheTable = o;
                            sFheSlot = s;
                            break;
                        }
                        if (sFheTable != null) break;
                    }
                    if (sFheTable == null) throw new McpException("no table or counter with a free place at home");
                    sFheTop.AddToWorld();
                    Vector3 pos = sFheTable.Position, fwd = sFheTable.ForwardVector;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFheFloor, ref pos, ref fwd)) throw new McpException("no free floor at home");
                    sFheFloor.SetPosition(pos);
                    sFheFloor.SetForward(fwd);
                    sFheFloor.AddToWorld();
                    FheLoseTable();
                    r["table"] = sFheTable.GetType().Name;
                    break;
                }
                case "puddlestep":
                {
                    sFheSim = FheActive();
                    FheTiles();
                    if (sFheTile.Count == 0) throw new McpException("no blocked tile at home with two free tiles beside it");
                    r["tiles"] = sFheTile.Count;
                    break;
                }
            }
        }

        static void FheTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFheSwitch[part];
            switch (sw)
            {
                case "partybreak":
                {
                    int first = 0, second = 0;
                    for (int i = 0; i < 30; i++)
                    {
                        Sims3.Gameplay.Situations.JuiceKeggerParty p = (Sims3.Gameplay.Situations.JuiceKeggerParty)FheBare(typeof(Sims3.Gameplay.Situations.JuiceKeggerParty));
                        Situation.sAllSituations.Add(p);
                        try
                        {
                            if (FheUse()) first++;
                            if (FheUse()) second++;
                        }
                        finally { Situation.sAllSituations.Remove(p); }
                    }
                    if (first < 3) throw new McpException("only " + first + " of 30 broke at the first use, about 12 or all 30 expected");
                    sFheBug = first > 22;
                    sFheWhat = "one object at 30 keggers: broke at the first use " + first + " of 30, at the second use " + second + " of 30";
                    break;
                }
                case "malepregsafe":
                {
                    if (!sFheSim.CanBeKilled()) throw new McpException("this man cannot be killed before the test either");
                    CommodityKind k = sFheSim.SimDescription.IsVampire ? CommodityKind.VampireThirst : CommodityKind.Hunger;
                    string hunger = "not asked";
                    bool after, low = false;
                    sFheSim.BuffManager.AddElement(BuffNames.MalePregnancy, Origin.None);
                    try
                    {
                        if (!sFheSim.BuffManager.HasElement(BuffNames.MalePregnancy)) throw new McpException("the pregnancy moodlet was refused");
                        after = sFheSim.CanBeKilled();
                        // Only when he is safe: with the bug this call would kill him.
                        if (!after && ModOn(sw) == true)
                        {
                            float old = sFheSim.Motives.GetValue(k), min = (float)typeof(Motive).GetField("kHungerMinValueSimWhoCantStarve", kFheAll).GetValue(null);
                            sFheSim.Motives.SetValue(k, -100f);
                            sFheSim.Motives.GetMotive(k).MotiveDistress(sFheSim, k);
                            float now = sFheSim.Motives.GetValue(k);
                            low = Math.Abs(now - min) > 0.5f;
                            hunger = "back at " + now;
                            sFheSim.Motives.SetValue(k, old);
                        }
                    }
                    finally { sFheSim.BuffManager.RemoveElement(BuffNames.MalePregnancy); }
                    sFheBug = after || low;
                    sFheWhat = "a man who carries a baby: can be killed " + after + ", hunger at the end " + hunger;
                    break;
                }
                case "stuffback":
                {
                    if (!sFheGone.HasBeenDestroyed) throw new McpException("setup: the missing thing is still there");
                    bool left = FheReturn(Origin.FromBurglar, null), other = FheReturn(Origin.FromTheft, null), missing = FheReturn(Origin.FromBurglar, sFheGone);
                    if (!other || !missing) throw new McpException("a moodlet went that must stay: other thief stays " + other + ", one thing missing stays " + missing);
                    sFheBug = left;
                    sFheWhat = "everything the burglar took is back: moodlet still there " + left + "; another thief: stays " + other + "; one thing is missing: stays " + missing + (sFheThrew ? " (EA's return ended in an error)" : "");
                    break;
                }
                case "stolenputback":
                {
                    if (sFheFloor.LotCurrent != sFheSim.LotHome || sFheTop.LotCurrent != sFheSim.LotHome) throw new McpException("a test object is not on the home lot");
                    Vector3 floorPos = sFheFloor.Position;
                    Sims3.Gameplay.Services.BurglarSituation b = FheBurglar();
                    FheSteal(b, sFheFloor);
                    FheSteal(b, sFheTop);
                    b.ReturnStolenGoods();
                    bool floor = sFheFloor.InWorld && (sFheFloor.Position - floorPos).LengthSqr() < 0.01f, top = sFheTop.InWorld && sFheTop.Parent == sFheTable;
                    bool stock = FheStock(sFheFloor) && FheStock(sFheTop);
                    string blocked = "not tried";
                    bool wrong = false;
                    if (top)
                    {
                        FheSteal(b, sFheTop);
                        if (!sFheBlock.ParentToSlot(sFheTable, sFheSlot)) throw new McpException("the second object did not fit the place");
                        sFheBlock.AddToWorld();
                        b.ReturnStolenGoods();
                        wrong = !FheStock(sFheTop);
                        blocked = wrong ? "NOT in the family inventory" : "family inventory";
                    }
                    if (!sFheLost.HasBeenDestroyed) throw new McpException("setup: the second table is still there");
                    sFheLate.ReturnStolenGoods();
                    bool kept = FheStock(sFheHigh) && !sFheHigh.InWorld;
                    if (!stock && !(floor && top)) throw new McpException("only one of the two is back: floor " + floor + ", table " + top);
                    sFheBug = stock || wrong || !kept;
                    sFheWhat = "goods are returned: on the floor again " + floor + ", on the table again " + top + ", in the family inventory " + stock + "; place taken meanwhile: " + blocked
                        + "; table gone, the thing had stood " + sFheUp.ToString("0.00") + " m up: " + (kept ? "family inventory" : "NOT in the family inventory");
                    break;
                }
                case "puddlestep":
                {
                    ulong lot = sFheSim.LotHome.LotId;
                    Type t = typeof(Sims3.Gameplay.Controllers.PuddleManager);
                    FhePuddle add = (FhePuddle)Delegate.CreateDelegate(typeof(FhePuddle), t.GetMethod("AddPuddle", kFheAll, null, new Type[] { typeof(ulong), typeof(LotLocation), typeof(CompassDirection), typeof(int).MakeByRefType(), typeof(float), typeof(LotLocation).MakeByRefType(), typeof(ushort) }, null));  // bind-ok: static
                    int last = Math.Min((int)t.GetField("kMaxPuddleRadius", kFheAll).GetValue(null), (int)t.GetField("sMaxRecursionDepth", kFheAll).GetValue(null)) - 1;
                    int none = 0, aside = 0;
                    for (int i = 0; i < 40; i++)
                    {
                        LotLocation at = sFheTile[i % sFheTile.Count];
                        List<LotLocation> good = FheGood(lot, at);
                        if (good.Count < 2) throw new McpException("a tile is no longer free");
                        LotLocation wet = good[(i / sFheTile.Count) % good.Count], made = LotLocation.Invalid;
                        World.SetPuddle(lot, wet, true, false, ushort.MaxValue);
                        try
                        {
                            int depth = last;  // one step from the blocked tile, no further
                            if (!add(lot, at, CompassDirection.None, ref depth, 60f, ref made, ushort.MaxValue)) none++;
                            else
                            {
                                if (made == wet || !good.Contains(made)) aside++;
                                Sims3.Gameplay.Controllers.PuddleManager.RemovePuddle(lot, made);
                            }
                        }
                        finally { World.SetPuddle(lot, wet, false); }
                    }
                    sFheBug = none + aside > 0;
                    sFheWhat = "40 leaks on a blocked tile, one tile beside it wet, another free: no puddle " + none + ", puddle in a wrong place " + aside;
                    break;
                }
            }
        }

        static string FheRead(int part, out bool bug)
        {
            bug = sFheBug;
            return sFheWhat;
        }

        static void FheUndo()
        {
            foreach (GameObject g in sFheMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFheMade.Clear();
            sFheTile.Clear();
            if (sFheRep != null)
            {
                if (sFheRep.Broken) sFheRep.ForceRepaired(null);
                FheSet(sFheRep, typeof(RepairableComponent), "mCanBeBrokenTime", sFheTime);
                FheSet(sFheRep, typeof(RepairableComponent), "mNumberOfBreaks", sFheBreaks);
            }
            if (sFheMoved && sFheSim != null && !sFheSim.HasBeenDestroyed) sFheSim.SetPosition(sFheFrom);
            sFheSim = null; sFheRep = null; sFheTime = null; sFheBreaks = null; sFheMoved = false; sFheBug = false; sFheWhat = null;
            sFheThrew = false; sFheGone = null; sFheFloor = null; sFheTop = null; sFheBlock = null; sFheTable = null;
            sFheLate = null; sFheHigh = null; sFheLost = null; sFheUp = 0f;
            sFheSet = false; sFheBase = null;
        }
    }
}
