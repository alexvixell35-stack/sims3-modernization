using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12221 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A family is made for the test in an empty house, and everything is removed again. No Sim of the save is touched.
    public static partial class Handlers
    {
        static void RegisterForceLastSimUrns()
        {
            Dispatcher.Register("lasturnkeep_force", delegate (Args a) { return FluRun(a, 0); });
            Dispatcher.Register("swurnkeep_force", delegate (Args a) { return FluRun(a, 1); });
            Dispatcher.Register("lastsimhomelot_force", delegate (Args a) { return FluRun(a, 2); });
            Dispatcher.Register("swabsentkids_force", delegate (Args a) { return FluRun(a, 3); });
            Dispatcher.Register("swkin_force", delegate (Args a) { return FluRun(a, 4); });
        }

        static readonly string[] kFluSwitch = { "lasturnkeep", "swurnkeep", "lastsimhomelot", "swabsentkids", "swkin" };
        static readonly int[] kFluWould = { 112700, 112703, 112706, 112709, 112712 };
        const BindingFlags kFluAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFluBase;
        static bool sFluSet;
        delegate void FluShift(List<Sim> l, bool adults);
        delegate void FluKid(SimDescription d);
        delegate void FluEnd(GrimReaperSituation s);
        static Household sFluHouse;
        static Lot sFluLot, sFluAway;
        static readonly List<SimDescription> sFluKids = new List<SimDescription>();
        static readonly List<ulong> sFluDead = new List<ulong>();   // the dead Sims in the test urns
        static readonly List<Urnstone> sFluUrns = new List<Urnstone>();
        static readonly GameObject[] sFluMarks = new GameObject[2];
        static Urnstone sFluGrave;
        static List<ulong> sFluAll;  // every dead Sim with an urn when "count" ran
        static int sFluCount;
        static bool sFluBug;
        static string sFluWhat;

        static Delegate FluFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFluAll)); }  // bind-ok: EA's concrete methods
        static void FluSet(object o, Type t, string f, object v)
        {
            FieldInfo i = t.GetField(f, kFluAll);
            if (i == null) throw new McpException("no field " + f);
            i.SetValue(o, v);
        }

        static void FluFamily(bool home)
        {
            sFluLot = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && l.IsResidentialLot && !l.IsWorldLot && l.Household == null && l.FindMailbox() != null) { sFluLot = l; break; }
            if (sFluLot == null) throw new McpException("no empty house with a mailbox");
            sFluHouse = Household.Create();
            sFluHouse.Name = "Urntest";
        }

        static SimDescription FluMake(CASAgeGenderFlags age, string name)
        {
            SimDescription d = Genetics.MakeSim(age);
            if (d == null) throw new McpException("no test Sim made");
            d.FirstName = name;
            d.LastName = "Urntest";
            return d;
        }

        static void FluMember(CASAgeGenderFlags age, bool there)
        {
            SimDescription d = FluMake(age, "Living" + sFluKids.Count);
            sFluHouse.Add(d);
            sFluKids.Add(d);
            if (sFluKids.Count == 1) sFluLot.MoveIn(sFluHouse);
            if (there && d.CreatedSim == null) d.Instantiate(sFluLot);
            if (there != (d.CreatedSim != null)) throw new McpException("test Sim in the world: " + (d.CreatedSim != null));
            if (there) d.CreatedSim.InteractionQueue.CancelAllInteractions();
        }

        static Urnstone FluGraveOf(SimDescription d)
        {
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            Urnstone u = Urnstone.CreateGrave(d, false, true);
            if (u == null) throw new McpException("no urn made");
            return u;
        }

        static void FluUrn(Inventory into)
        {
            SimDescription d = FluMake(CASAgeGenderFlags.Elder, "Dead" + sFluUrns.Count);
            Urnstone u = FluGraveOf(d);
            sFluUrns.Add(u);
            sFluDead.Add(d.SimDescriptionId);
            if (!into.TryToAdd(u)) throw new McpException("the inventory did not take the urn");
        }

        static GameObject FluMark(Lot l)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (g == null) throw new McpException("no chair");
            if (!GlobalFunctions.PlaceAtGoodLocation(g, new World.FindGoodLocationParams(l.EntryPoint()), false) || g.LotCurrent != l) { g.Destroy(); throw new McpException("no place for a chair on the lot"); }
            g.Charred = true;
            return g;
        }

        // EA's end of the last Sim, as the reaper runs it when he leaves.
        static void FluLast(Lot death)
        {
            Sim s = sFluKids[0].CreatedSim;
            sFluGrave = FluGraveOf(sFluKids[0]);
            Vector3 door = sFluLot.EntryPoint();  // in the world, as EA's grave is: one that is nowhere is not saved
            if (!GlobalFunctions.PlaceAtGoodLocation(sFluGrave, new World.FindGoodLocationParams(door), false)) sFluGrave.SetPosition(door);
            sFluGrave.AddToWorld();
            GrimReaperSituation g = new GrimReaperSituation();
            FluSet(g, typeof(Sims3.Gameplay.Autonomy.RootSituation), "mLot", death);
            g.LastSimOfHousehold = s;
            g.LastGraveCreated = sFluGrave;
            FieldInfo why = typeof(ServiceSituation).GetField("sGotoFamilySelectionReason", kFluAll);
            object was = why.GetValue(null);
            try { ((FluEnd)FluFn(typeof(FluEnd), null, typeof(GrimReaperSituation), "LastSimCleanup"))(g); }
            finally { why.SetValue(null, was); }
        }

        static SocialWorkerChildAbuseSituation FluVisit()
        {
            SocialWorkerChildAbuseSituation s = (SocialWorkerChildAbuseSituation)Activator.CreateInstance(typeof(SocialWorkerChildAbuseSituation), true);
            FluSet(s, typeof(Sims3.Gameplay.Autonomy.RootSituation), "mLot", sFluLot);
            return s;
        }

        static void FluTake(SimDescription d) { ((FluKid)FluFn(typeof(FluKid), FluVisit(), typeof(SocialWorkerChildAbuseSituation), "MoveSimDescriptionToNewHousehold"))(d); }

        static int FluLost()
        {
            int n = 0;
            for (int i = 0; i < sFluDead.Count; i++)
            {
                int found = 0;
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                    if (u != null && !u.HasBeenDestroyed && u.DeadSimsDescription != null && u.DeadSimsDescription.SimDescriptionId == sFluDead[i]) found++;
                if (found > 1) throw new McpException("one dead Sim has " + found + " urns");
                if (found == 0) n++;
            }
            return n;
        }

        static string FluWhere()
        {
            int graveyard = 0, ground = 0, other = 0;
            foreach (Urnstone u in sFluUrns)
            {
                if (u == null || u.HasBeenDestroyed) continue;
                if (!u.InInventory) ground++;
                else if (u.ItemComp.InventoryParent.Owner is Sims3.Gameplay.Interfaces.IMausoleum) graveyard++;
                else other++;
            }
            return "urns lost " + FluLost() + ", in a graveyard " + graveyard + ", on the ground " + ground + ", elsewhere " + other;
        }

        static List<ulong> FluEvery(out int urns)
        {
            List<ulong> l = new List<ulong>();
            urns = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u != null && !u.HasBeenDestroyed && u.DeadSimsDescription != null)
                {
                    urns++;
                    if (!l.Contains(u.DeadSimsDescription.SimDescriptionId)) l.Add(u.DeadSimsDescription.SimDescriptionId);
                }
            return l;
        }

        // The same death in a town whose mausoleums take nothing: the way out onto the ground. Their inventories are only closed for
        // this call; the end is the same as without a mausoleum, because EA's method then leaves the urn where it is.
        static void FluGround(Dictionary<string, object> r)
        {
            List<Inventory> shut = new List<Inventory>();
            List<int> room = new List<int>();
            try
            {
                foreach (Sims3.Gameplay.Interfaces.IMausoleum m in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Interfaces.IMausoleum>())
                    if (m.Inventory != null) { shut.Add(m.Inventory); room.Add(m.Inventory.mMaxInventoryCapacity); m.Inventory.mMaxInventoryCapacity = -1; }
                FluLast(sFluLot);
            }
            finally { for (int i = 0; i < shut.Count; i++) shut[i].mMaxInventoryCapacity = room[i]; }
            int home = 0;
            foreach (Urnstone u in sFluUrns) if (u != null && !u.HasBeenDestroyed && u.InWorld && !u.InInventory && u.LotCurrent == sFluLot) home++;
            r["mausoleums"] = shut.Count; r["where"] = FluWhere(); r["on_home_lot"] = home;
            r["all_on_ground"] = home == sFluUrns.Count && FluLost() == 0;
        }

        // Save test: "count" before the save, "after" once the save is loaded.
        static object FluDo(string what, Dictionary<string, object> r)
        {
            if (what == "ground") { FluGround(r); return r; }
            if (what == "merge") { FluUndo(); sFluSet = true; FluMerge(r); return r; }
            if (what == "merged") { FluMerged(r); return r; }
            int urns;
            List<ulong> now = FluEvery(out urns);
            r["urns"] = urns; r["dead"] = now.Count; r["test_lost"] = FluLost(); r["test_urns"] = sFluDead.Count;
            if (what == "count") { sFluAll = now; sFluCount = urns; return r; }
            if (what != "after" || sFluAll == null) throw new McpException("do count, save and load, do after");
            // the objects of the world before the load are gone; only the numbers count from here on
            sFluHouse = null; sFluGrave = null; sFluLot = null; sFluAway = null;
            sFluKids.Clear(); sFluUrns.Clear();
            sFluMarks[0] = null; sFluMarks[1] = null;
            int gone = 0;
            foreach (ulong id in sFluAll) if (!now.Contains(id)) gone++;
            r["before"] = sFluCount; r["gone"] = gone;
            r["same"] = gone == 0 && urns == sFluCount && now.Count == sFluAll.Count && sFluDead.Count > 0 && FluLost() == 0;
            return r;
        }

        // A marriage or merge empties the family: its last member is in the second one, and marrymoveinventory's note of the move names
        // both, as during GameplayMovingModel.Apply. Then EA's end of the household runs. SIMULATED: no dialog, nobody walks.
        static void FluMerge(Dictionary<string, object> r)
        {
            Type fixes = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) { fixes = a.GetType("Ts3Fixes.Fixes", false); if (fixes != null) break; }
            FieldInfo ctx = fixes == null ? null : fixes.GetField("sMvfCtx", kFluAll);
            if (ctx == null) throw new McpException("marrymoveinventory's note of the move not found");
            FluFamily(true);
            FluMember(CASAgeGenderFlags.Adult, true);
            FluUrn(sFluHouse.SharedFamilyInventory.Inventory);
            Household second = Household.Create();
            second.Name = "Urntest2";
            sFluHouse.RemoveSimKeepHousehold(sFluKids[0]);
            second.Add(sFluKids[0]);
            object move = Activator.CreateInstance(ctx.FieldType, true);
            FluSet(move, ctx.FieldType, "Src", sFluHouse);
            FluSet(move, ctx.FieldType, "Pre", second);
            FluSet(move, ctx.FieldType, "Recv", second);
            object was = ctx.GetValue(null);
            try { ctx.SetValue(null, move); sFluHouse.HandleLastSimsDeath(); }
            finally { ctx.SetValue(null, was); }
            r["simulated"] = true;
        }

        // Read some seconds later, when the emptied household is really gone.
        static void FluMerged(Dictionary<string, object> r)
        {
            if (sFluUrns.Count != 1 || sFluKids.Count != 1 || sFluKids[0].Household == null) throw new McpException("do merge first");
            Urnstone u = sFluUrns[0];
            bool with = u != null && !u.HasBeenDestroyed && u.InInventory && u.ItemComp.InventoryParent == sFluKids[0].Household.SharedFamilyInventory.Inventory;
            r["line"] = "lasturnkeep merge: the urn is with the second family " + with + ", " + FluWhere();
        }

        static void FluClear(Household h)
        {
            if (h == null || h.HasBeenDestroyed || h == Household.ActiveHousehold) return;
            foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
            {
                if (d.CreatedSim != null) d.CreatedSim.Destroy();
                h.Remove(d);
                d.Dispose();
            }
        }

        static object FluRun(Args a, int part)
        {
            RequireLive();
            string sw = kFluSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FluUndo(); sFluSet = true; FluSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFluSet; FluUndo(); return r; }
            if (!sFluSet && !(op == "do" && a.Str("what") == "merge")) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 112714) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFluBase = (int[])c.Clone(); FluTrigger(part, r); return r; }
            if (op == "do") return FluDo(a.Str("what"), r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFluBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFluWould[part];
            int would = c[ws] - sFluBase[ws], fixd = c[ws + 1] - sFluBase[ws + 1], err = c[ws + 2] - sFluBase[ws + 2];
            bool bug;
            string detail = FluRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FluSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFluSwitch[part];
            switch (sw)
            {
                case "lasturnkeep":
                {
                    FluFamily(true);
                    FluMember(CASAgeGenderFlags.Adult, true);
                    FluUrn(sFluKids[0].CreatedSim.Inventory);
                    FluUrn(sFluHouse.SharedFamilyInventory.Inventory);
                    break;
                }
                case "swurnkeep":
                {
                    FluFamily(true);
                    FluMember(CASAgeGenderFlags.Child, true);
                    FluUrn(sFluKids[0].CreatedSim.Inventory);
                    break;
                }
                case "lastsimhomelot":
                {
                    FluFamily(true);
                    FluMember(CASAgeGenderFlags.Adult, true);
                    sFluAway = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && l.IsCommunityLot && !l.IsWorldLot && l != sFluLot) { sFluAway = l; break; }
                    if (sFluAway == null) throw new McpException("no community lot");
                    sFluMarks[0] = FluMark(sFluLot);
                    sFluMarks[1] = FluMark(sFluAway);
                    break;
                }
                case "swabsentkids":
                {
                    FluFamily(true);
                    FluMember(CASAgeGenderFlags.Child, true);
                    FluMember(CASAgeGenderFlags.Toddler, false);
                    break;
                }
                case "swkin":
                {
                    FluFamily(true);
                    FluMember(CASAgeGenderFlags.Child, true);
                    FluMember(CASAgeGenderFlags.Toddler, false);
                    break;
                }
            }
        }

        static void FluTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFluSwitch[part];
            switch (sw)
            {
                case "lasturnkeep":
                {
                    FluLast(sFluLot);
                    sFluWhat = "the last Sim of a family dies with one urn in his pocket and one in the family inventory: ";
                    break;
                }
                case "swurnkeep":
                {
                    SimDescription kid = sFluKids[0];
                    FluTake(kid);
                    if (kid.CreatedSim != null) kid.CreatedSim.Destroy();
                    sFluWhat = "the social worker takes the last child, who has an urn in his pocket: ";
                    break;
                }
                case "lastsimhomelot":
                {
                    FluLast(sFluAway);
                    bool home = !sFluMarks[0].Charred, away = !sFluMarks[1].Charred;
                    if (home == away) throw new McpException("tidied: home " + home + ", place of death " + away);
                    sFluBug = away;
                    sFluWhat = "the last Sim dies away from home, a burnt thing on both lots: tidied home " + home + ", place of death " + away;
                    break;
                }
                case "swabsentkids":
                {
                    SocialWorkerChildAbuseSituation s = FluVisit();
                    FluSet(s, typeof(SocialWorkerChildAbuseSituation), "mTakeHousholdKids", true);
                    SocialWorkerChildAbuseSituation.RouteToLot r2 = (SocialWorkerChildAbuseSituation.RouteToLot)Activator.CreateInstance(typeof(SocialWorkerChildAbuseSituation.RouteToLot), true);
                    FluSet(r2, typeof(SocialWorkerChildAbuseSituation.RouteToLot).BaseType, "Parent", s);
                    List<Sim> there = new List<Sim>();
                    there.Add(sFluKids[0].CreatedSim);
                    ((FluShift)FluFn(typeof(FluShift), r2, typeof(SocialWorkerChildAbuseSituation.RouteToLot), "ShiftKidsToNewHouseholds"))(there, false);
                    bool child = sFluKids[0].Household != sFluHouse, toddler = sFluKids[1].Household != sFluHouse;
                    if (!child) throw new McpException("EA did not move the child that is there");
                    sFluBug = !toddler;
                    sFluWhat = "the family ends with a child at home and a toddler who is not in the world: child has a new family " + child + ", toddler " + toddler;
                    break;
                }
                case "swkin":
                {
                    FluTake(sFluKids[0]);
                    FluTake(sFluKids[1]);
                    Household a = sFluKids[0].Household, b = sFluKids[1].Household;
                    if (a == null || b == null || a == sFluHouse || b == sFluHouse) throw new McpException("EA did not move both");
                    if (a.NumMembers > 8) throw new McpException("too many in the new family: " + a.NumMembers);
                    sFluBug = a != b;
                    sFluWhat = "the social worker takes a brother and a sister: same new family " + (a == b);
                    break;
                }
            }
        }

        static string FluRead(int part, out bool bug)
        {
            if (part < 2)  // Destroy only asks for the end: the engine disposes the owner a tick later, and his things a tick after that
            {
                bug = FluLost() > 0;
                return sFluWhat + FluWhere();
            }
            bug = sFluBug;
            return sFluWhat;
        }

        static void FluUndo()
        {
            foreach (GameObject g in sFluMarks) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFluMarks[0] = null; sFluMarks[1] = null;
            foreach (SimDescription d in sFluKids) if (d != null && d.Household != null && d.Household != sFluHouse) FluClear(d.Household);
            FluClear(sFluHouse);
            if (sFluGrave != null && !sFluGrave.HasBeenDestroyed) sFluGrave.Destroy();
            foreach (Urnstone u in sFluUrns) if (u != null && !u.HasBeenDestroyed) u.Destroy();
            sFluUrns.Clear(); sFluDead.Clear(); sFluKids.Clear();
            sFluGrave = null; sFluHouse = null; sFluLot = null; sFluAway = null; sFluWhat = null; sFluBug = false;
            sFluSet = false; sFluBase = null;
        }
    }
}
