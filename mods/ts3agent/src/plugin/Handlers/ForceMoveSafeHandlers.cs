using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Agent
{
    // Forced repros of MoveSafe.cs (docs/12485). SIMULATED: nobody moves, no lot is bulldozed, moved or placed, nothing is exported.
    //   {op: "trigger"} sets up, calls and undoes in one command; {op: "read"} the verdict line; {op: "undo"} what is left is removed.
    // movegravewarn_check only reads: would "Pack" of a move take a grave along?
    // movesafe_move and movesafe_arrive (repro movesafe-worldmove) are the exception: they really move the played family of a scratch save.
    // moveboardpockets and moveroommate make test Sims named "Made Msf"; run it on a save that is not kept.
    public static partial class Handlers
    {
        static void RegisterForceMoveSafe()
        {
            Dispatcher.Register("moveboardpockets_force", ForceMoveBoardPockets);
            Dispatcher.Register("moveroommate_force", ForceMoveRoommate);
            Dispatcher.Register("moveownedlot_force", ForceMoveOwnedLot);
            Dispatcher.Register("evictbulldozecheck_force", ForceEvictBulldozeCheck);
            Dispatcher.Register("cancelplacetype_force", ForceCancelPlaceType);
            Dispatcher.Register("canceldormmove_force", ForceCancelDormMove);
            Dispatcher.Register("movegravewarn_force", ForceMoveGraveWarn);
            Dispatcher.Register("movegravewarn_check", MoveGraveWarnCheck);
            Dispatcher.Register("movesafe_move", MoveSafeMove);
            Dispatcher.Register("movesafe_arrive", MoveSafeArrive);
        }

        static object ForceMoveBoardPockets(Args a) { RequireLive(); return MsftRun(a, "moveboardpockets", 120231, MsftPockets); }
        static object ForceMoveRoommate(Args a) { RequireLive(); return MsftRun(a, "moveroommate", 120281, MsftRoommate); }
        static object ForceMoveGraveWarn(Args a) { RequireLive(); return MsftRun(a, "movegravewarn", 120284, MsftGrave); }
        static object ForceMoveOwnedLot(Args a) { RequireLive(); return MsftRun(a, "moveownedlot", 120241, MsftOwned); }
        static object ForceEvictBulldozeCheck(Args a) { RequireLive(); return MsftRun(a, "evictbulldozecheck", 120251, MsftDying); }
        static object ForceCancelPlaceType(Args a) { RequireLive(); return MsftRun(a, "cancelplacetype", 120261, MsftPlaceType); }
        static object ForceCancelDormMove(Args a) { RequireLive(); return MsftRun(a, "canceldormmove", 120271, MsftDormMove); }

        const BindingFlags kMsftAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Dictionary<string, string> sMsftLines = new Dictionary<string, string>();
        static readonly List<SimDescription> sMsftSims = new List<SimDescription>();
        static ulong[] sMsftStored;  // stored pockets of the test family

        // The text of a trigger: what happened, whether the control held, and the verdict.
        delegate string MsftBody(out bool control, out bool good, out bool bad);

        static object MsftRun(Args a, string name, int wouldAt, MsftBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { MsftUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sMsftLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            sMsftLines.Remove(name);  // a trigger that throws leaves no old verdict
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120290) throw new McpException("setup: ts3fixes counters missing or too short");
            int w0 = c[wouldAt], f0 = c[wouldAt + 1], e0 = c[wouldAt + 2];
            bool control, good, bad, on = (bool)MsftFix("ShortcutOn", name);
            string text;
            try { text = body(out control, out good, out bad); }
            finally { MsftUndo(); }
            int would = c[wouldAt] - w0, done = c[wouldAt + 1] - f0, errors = c[wouldAt + 2] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "): control " + (control ? "ok" : "failed") + "; " + text + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sMsftLines[name] = line;
            res["line"] = line;
            return res;
        }

        static Type MsftFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return t;
            }
            throw new McpException("setup: Ts3Fixes.Fixes not found");
        }

        static object MsftFix(string method, params object[] args)
        {
            MethodInfo m = MsftFixes().GetMethod(method, kMsftAll);
            if (m == null) throw new McpException("setup: Ts3Fixes.Fixes." + method + " not found");
            return m.Invoke(null, args);
        }

        static void MsftUndo()
        {
            if (sMsftStored != null)
                foreach (ulong id in sMsftStored) if (id != 0) try { DownloadContent.DeleteInventory(id); } catch (Exception) { }
            sMsftStored = null;
            foreach (SimDescription d in sMsftSims)
            {
                ulong id = d.SimDescriptionId;
                if (!d.IsValidDescription) continue;
                try { if (d.IsEnrolledInBoardingSchool()) d.BoardingSchool.OnRemovedFromSchool(); } catch (Exception) { }  // its alarm too
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }  // before the body goes: EA's Remove asks the body for its lot
                try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
                try { MiniSimDescription.RemoveMSD(id); } catch (Exception) { }
            }
            sMsftSims.Clear();
        }

        // ---- moveboardpockets ----

        static SimDescription MsftMake(CASAgeGenderFlags age)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = CASAgeGenderFlags.Female;
            s.GivenName = "Made" + sMsftSims.Count; s.FamilyName = "Msf";
            SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sMsftSims.Add(d);
            return d;
        }

        // A body with a guitar in the pocket.
        static void MsftBodyWithGuitar(SimDescription d)
        {
            Sim sim = d.InstantiateOffScreen(null);
            if (sim == null || sim.Inventory == null) throw new McpException("setup: no body");
            MsftGuitarFor(sim);
        }

        static void MsftGuitarFor(Sim sim)
        {
            IGameObject guitar = GlobalFunctions.CreateObjectOutOfWorld("musicalInstrumentGuitar", ProductVersion.BaseGame);
            if (guitar == null || !sim.Inventory.TryToAdd(guitar)) throw new McpException("setup: no guitar in the pocket");
        }

        static int MsftGuitars(Inventory inv)
        {
            int n = 0;
            foreach (GameObject o in inv.FindAll<GameObject>(false)) if (o.GetType().Name.IndexOf("Guitar", StringComparison.Ordinal) >= 0) n++;
            return n;
        }

        // The kinds of the things in a pocket, so that a missing one can be named.
        static string MsftKinds(Inventory inv)
        {
            string s = "";
            foreach (GameObject o in inv.FindAll<GameObject>(false)) s += (s.Length == 0 ? "" : " ") + o.GetType().Name;
            return " (" + s + ")";
        }

        static string MsftPockets(out bool control, out bool good, out bool bad)
        {
            Sim player = Sim.ActiveActor;
            if (player == null) throw new McpException("setup: no played Sim");
            BoardingSchool.BoardingSchoolData school = null;
            if (BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList != null)
                foreach (BoardingSchool.BoardingSchoolData s in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Values) { school = s; break; }
            if (school == null) throw new McpException("setup: no boarding schools (Generations missing?)");
            SimDescription parent = MsftMake(CASAgeGenderFlags.Adult), pupil = MsftMake(CASAgeGenderFlags.Teen);
            if (!parent.IsValidDescription || !pupil.IsValidDescription) throw new McpException("setup: the game disposed a test Sim");
            Household h = Household.Create();
            h.Name = "Msf";
            h.Add(parent); h.Add(pupil);
            FieldInfo record = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mInventoryItems", kMsftAll);
            if (record == null) throw new McpException("setup: BoardingSchoolInfo.mInventoryItems not found");
            MsftBodyWithGuitar(parent);
            // At school as after EA's pick-up: no body, the things in the school record. A destroyed body is gone only at the game's next
            // step, so the pupil never gets one: the guitar for the record comes out of the parent's pocket in EA's own form.
            pupil.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(pupil, school);
            record.SetValue(pupil.BoardingSchool, parent.CreatedSim.Inventory.DestroyInventoryAndStoreInList());
            MsftGuitarFor(parent.CreatedSim);
            if (pupil.CreatedSim != null || !pupil.IsEnrolledInBoardingSchool()) throw new McpException("setup: the pupil is not away at school");
            int members = h.AllSimDescriptions.Count;
            // a move that EA calls off ends here, before our step: a traveller of another household
            List<Sim> travellers = new List<Sim>();
            travellers.Add(player);
            bool calledOff = !TravelUtil.FinalBoardingCall(h, travellers, "none", true);
            bool untouched = pupil.CreatedSim == null && pupil.IsEnrolledInBoardingSchool();
            MsftFix("MbpFetch", h);  // our step at the start of GameStates.MoveToNewWorld
            HouseholdContents stored = new HouseholdContents(h);  // what EA's export stores
            sMsftStored = stored.Inventories;
            int at = h.AllSimDescriptions.IndexOf(pupil), atParent = h.AllSimDescriptions.IndexOf(parent);
            bool parents = sMsftStored[atParent] != 0;
            Inventory pocket = parent.CreatedSim.Inventory;
            int before = MsftGuitars(pocket);
            pocket.DestroyItems();
            if (sMsftStored[at] != 0) DownloadContent.ImportInventory(sMsftStored[at], pocket);  // unpacked as in the new town
            int came = MsftGuitars(pocket);
            control = calledOff && untouched && parents && before == 1 && h.AllSimDescriptions.Count == members;
            good = came == 1 && !pupil.IsEnrolledInBoardingSchool();
            bad = came == 0;
            return "things of the pupil in the stored family " + came + " of 1, still enrolled " + pupil.IsEnrolledInBoardingSchool() + "; called-off move changed nothing " + (calledOff && untouched)
                + ", parent's pocket stored " + parents + ", members " + members + " -> " + h.AllSimDescriptions.Count;
        }

        // ---- moveroommate ----

        static string MsftRoommate(out bool control, out bool good, out bool bad)
        {
            SimDescription owner = MsftMake(CASAgeGenderFlags.Adult), mate = MsftMake(CASAgeGenderFlags.Adult);
            if (!owner.IsValidDescription || !mate.IsValidDescription) throw new McpException("setup: the game disposed a test Sim");
            RoommateManager m = Household.RoommateManager;
            FieldInfo accepting = typeof(RoommateManager).GetField("mAcceptingRoommates", kMsftAll), max = typeof(RoommateManager).GetField("mMaxNumRoommates", kMsftAll),
                pool = typeof(RoommateManager).GetField("mLastHouseholdId", kMsftAll);
            MethodInfo alarm = typeof(RoommateManager).GetMethod("StartAlarm", kMsftAll);
            if (accepting == null || max == null || pool == null || alarm == null) throw new McpException("setup: fields of RoommateManager not found");
            Household h = Household.Create(), from = Household.Create();
            h.Name = from.Name = "Msf";
            h.Add(owner);
            from.Add(mate);  // EA's Instantiate reads the household of the Sim; AddRoommate takes her out of it, and it goes with her
            object wasAccepting = accepting.GetValue(m), wasMax = max.GetValue(m), wasPool = pool.GetValue(null);
            try
            {
                m.SetMaxRoommateNumber(100);
                if (mate.InstantiateOffScreen(null) == null) throw new McpException("setup: the roommate has no body");  // EA's Household.OnMemberChanged needs one
                if (!m.AddRoommate(mate, h) || mate.Household != h || !m.IsNPCRoommate(mate)) throw new McpException("setup: EA did not take the test Sim as a roommate");
                int before = new List<SimDescription>(h.CurrentMembers.AllSimDescriptionList).Count;
                MsftFix("MrmLetGo", h);  // our step at the start of GameStates.MoveToNewWorld
                List<SimDescription> stored = new List<SimDescription>(h.CurrentMembers.AllSimDescriptionList);  // the list Household's export writes
                bool goes = stored.Contains(mate), locked = mate.IsNeverSelectable;
                control = before == 2 && stored.Contains(owner);
                good = !goes && stored.Count == 1 && !m.IsNPCRoommate(mate) && !locked && mate.Household != null;
                bad = goes && locked;
                return "roommate in the list the export writes " + goes + ", marked as never selectable " + locked + "; members " + before + " -> " + stored.Count + ", owner stays " + stored.Contains(owner);
            }
            finally
            {
                if (m.IsNPCRoommate(mate)) m.KickRoommate(mate);
                max.SetValue(m, wasMax);
                accepting.SetValue(m, wasAccepting);
                pool.SetValue(null, wasPool);
                if ((bool)wasAccepting) alarm.Invoke(m, null);  // does nothing while the alarm is there
            }
        }

        // ---- the real move: movesafe_move {op: setup | go | read | last}, movesafe_arrive {op: ready | place} -------------------------------------------------
        // setup prepares the played family, go calls EA's GameStates.MoveToNewWorld. EA exports the family into one Library package, loads the
        // other town and shows its family picker with that package chosen. place buys a lot as the picker's Play does, and EA deletes the package.
        // The import gives every Sim a new id, so read finds them by the names setup gave or noted. These stay in memory over loads and moves.
        const string kMsftLast = "Msfmove";
        static readonly List<string> sMsftFamily = new List<string>();  // everybody but the two test Sims
        static int sMsftFamilyGuitars;
        static string sMsftTown;
        static readonly Dictionary<string, string> sMsftReads = new Dictionary<string, string>();  // "switch|when" -> line, of the last move

        static object MoveSafeMove(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Household h = Household.ActiveHousehold;
            if (h == null) throw new McpException("setup: no played family");
            Dictionary<string, object> res = Util.Obj();
            if (op == "setup") res["line"] = MsftMoveSetup(h);
            else if (op == "go") res["line"] = MsftMoveGo(h, a.Str("world"));
            else if (op == "read") res["line"] = MsftMoveRead(h, a.Str("switch"), a.Str("when", "arrived"));
            else if (op == "last")  // an earlier reading again, so that a test can judge it at its end
            {
                string line, key = a.Str("switch") + "|" + a.Str("when", "arrived");
                if (!sMsftReads.TryGetValue(key, out line)) throw new McpException("setup: no such reading: " + key);
                res["line"] = line;
            }
            else throw new McpException("setup: op setup | go | read | last");
            return res;
        }

        static string MsftKey(SimDescription d) { return d.FirstName + "|" + d.LastName; }
        static SimDescription MsftNamed(Household h, string first)
        {
            foreach (SimDescription d in h.AllSimDescriptions) if (d.FirstName == first && d.LastName == kMsftLast) return d;
            return null;
        }

        static string MsftMoveSetup(Household h)
        {
            if (h.LotHome == null || h.LotHome.IsApartmentLot) throw new McpException("setup: the family needs a house of its own");
            if (h.SharedFamilyInventory == null) throw new McpException("setup: no family inventory");
            if (h.AllSimDescriptions.Count > 6) throw new McpException("setup: no room for two more in the family");
            if (MsftNamed(h, "Pupil") != null) throw new McpException("setup: the test Sims are there already");
            BoardingSchool.BoardingSchoolData school = null;
            if (BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList != null)
                foreach (BoardingSchool.BoardingSchoolData s in BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.Values) { school = s; break; }
            if (school == null) throw new McpException("setup: no boarding schools (Generations missing?)");
            sMsftFamily.Clear(); sMsftTown = null;
            foreach (SimDescription d in h.AllSimDescriptions) sMsftFamily.Add(MsftKey(d));
            SimDescription pupil = MsftMake(CASAgeGenderFlags.Teen), mate = MsftMake(CASAgeGenderFlags.Adult);
            if (!pupil.IsValidDescription || !mate.IsValidDescription) throw new McpException("setup: the game disposed a test Sim");
            sMsftSims.Clear();  // they stay: the scratch save needs them
            pupil.FirstName = "Pupil"; pupil.LastName = kMsftLast;
            mate.FirstName = "Mate"; mate.LastName = kMsftLast;
            h.Add(pupil);
            MsftBodyWithGuitar(pupil);
            // sent away as EA's pick-up does: the pocket goes into the school record, the body goes
            pupil.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(pupil, school);
            pupil.BoardingSchool.RemoveInventoryItems();
            pupil.CreatedSim.Destroy();
            RoommateManager m = Household.RoommateManager;
            m.SetMaxRoommateNumber(100);
            Household from = Household.Create();
            from.Name = kMsftLast;
            from.Add(mate);  // EA's Instantiate reads the household of the Sim; AddRoommate takes her out of it
            if (mate.Instantiate(Util.ActiveSim().Position) == null) throw new McpException("setup: the roommate has no body");  // first: EA's Household.OnMemberChanged needs it
            if (!m.AddRoommate(mate, h) || mate.Household != h || !m.IsNPCRoommate(mate)) throw new McpException("setup: EA did not take the test Sim as a roommate");
            IGameObject guitar = GlobalFunctions.CreateObjectOutOfWorld("musicalInstrumentGuitar", ProductVersion.BaseGame);
            if (guitar == null || !h.SharedFamilyInventory.Inventory.TryToAdd(guitar)) throw new McpException("setup: no guitar in the family inventory");
            sMsftFamilyGuitars = MsftGuitars(h.SharedFamilyInventory.Inventory);
            return "movesafe move setup SIMULATED: family " + sMsftFamily.Count + ", a pupil at boarding school with a guitar, an NPC roommate, guitars in the family inventory " + sMsftFamilyGuitars + "; ready";
        }

        // The things in the pupil's school record, which EA gives back when he comes home.
        static string MsftStored(SimDescription pupil)
        {
            FieldInfo record = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mInventoryItems", kMsftAll);
            if (record == null) return "not readable";
            List<InventoryItem> items = pupil.BoardingSchool == null ? null : record.GetValue(pupil.BoardingSchool) as List<InventoryItem>;
            if (items == null) return "none";
            int valid = 0, guitars = 0;
            foreach (InventoryItem i in items)
            {
                GameObject o = i == null ? null : i.Object as GameObject;
                if (o == null || o.HasBeenDestroyed) continue;
                valid++;
                if (o.GetType().Name.IndexOf("Guitar", StringComparison.Ordinal) >= 0) guitars++;
            }
            return items.Count + " (valid objects " + valid + ", guitars " + guitars + ")";
        }

        // The household in the order EA's export numbers the pockets.
        static string MsftOrder(Household h)
        {
            string s = "";
            foreach (SimDescription d in h.CurrentMembers.AllSimDescriptionList)
            {
                Inventory pocket = d.CreatedSim == null ? null : d.CreatedSim.Inventory;
                s += (s.Length == 0 ? "" : ", ") + (d.LastName != kMsftLast ? "family" : d.FirstName == "Pupil" ? "pupil" : "roommate")
                    + (d.CreatedSim == null ? " no body" : pocket == null ? " no pocket" : " " + pocket.NumItemsStored + " things " + MsftGuitars(pocket) + " guitars" + (d.FirstName == "Pupil" && d.LastName == kMsftLast ? MsftKinds(pocket) : ""));  // the log cuts long lines
            }
            return s;
        }

        // Follows the pockets from the call of the move to EA's export, one look per game step. Only changes are logged: the last line is
        // the state just before the export.
        static void MsftWatchExport(Household h)
        {
            string last = null;
            for (int step = 0; step < 200; step++)
            {
                ulong id = GameStates.MovingBinID;
                if (id != 0 && id != ulong.MaxValue) break;  // exported
                string now;
                try { now = MsftOrder(h); }
                catch (ResetException) { throw; }
                catch (Exception e) { now = "not readable, " + e.GetType().Name; }
                if (now != last) DiagLine("movesafe move before the export, step " + step + ": " + now);
                sMsftBefore = last = now;
                Simulator.Sleep(0u);
            }
        }

        static string sMsftBefore;  // the pockets just before the export, to compare after the arrival
        static bool sMsftArrived;  // the first reading in the other town was made: the watch ends

        static int sMsftCame;  // most guitars seen in the pupil's pocket while the family arrived

        // The pupil's own guitar while he plays it: EA takes it out of his pocket and puts it back afterwards.
        static int MsftPlayed(Sim pupil)
        {
            int n = 0;
            foreach (Sims3.Gameplay.Objects.HobbiesSkills.Guitar g in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.HobbiesSkills.Guitar>())
                if (!g.InInventory && !g.HasBeenDestroyed && g.WasPlayedFromInventory
                    && (g.Parent == pupil || (pupil.CurrentInteraction != null && pupil.CurrentInteraction.Target == g))) n++;
            return n;
        }

        // Guitars that are in no inventory (a Sim takes his own out to play it), and what the pupil does.
        static string MsftLoose(Household h)
        {
            int loose = 0, held = 0, home = 0, taken = 0;
            foreach (Sims3.Gameplay.Objects.HobbiesSkills.Guitar g in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.HobbiesSkills.Guitar>())
            {
                if (g.InInventory || g.HasBeenDestroyed) continue;
                loose++;
                Sim by = g.Parent as Sim;
                if (by != null && by.Household == h) held++;
                if (h.LotHome != null && g.LotCurrent == h.LotHome) home++;
                if (g.WasPlayedFromInventory) taken++;
            }
            SimDescription pupil = MsftNamed(h, "Pupil");
            Sim body = pupil == null ? null : pupil.CreatedSim;
            return "guitars in no inventory " + loose + " (held by the family " + held + ", on the home lot " + home + ", played from a pocket " + taken + "); pupil does "
                + (body == null ? "no body" : body.CurrentInteraction == null ? "nothing" : body.CurrentInteraction.GetType().FullName);
        }

        // What came out of the package: which places of the stored list hold a pocket (members in order, fridge, family inventory), and
        // whether EA's index map knows the ids of the family it places.
        static string MsftBin(ExportBinContents bin)
        {
            HouseholdContents c = bin.HouseholdContents;
            string s = "";
            if (c.Inventories == null) s = "none";
            else foreach (ulong id in c.Inventories) s += (s.Length == 0 ? "" : " ") + (id != 0 ? "full" : "0");
            int known = 0, count = c.Household == null ? 0 : c.Household.AllSimDescriptions.Count;
            if (bin.IndexMap != null && c.Household != null) foreach (SimDescription d in c.Household.AllSimDescriptions) if (bin.IndexMap.Contains(d.SimDescriptionId)) known++;
            return "stored pockets [" + s + "], members " + count + ", index map " + (bin.IndexMap == null ? "none" : bin.IndexMap.Count + " ids, " + known + " of them in the family");
        }

        // Follows the pockets from the placing to the first reading. Only changes are logged.
        static void MsftWatchArrival(ExportBinContents bin)
        {
            Household h = null;
            string last = null;
            for (int step = 0, lines = 0; step < 20000 && lines < 40 && !sMsftArrived; step++)
            {
                try
                {
                    if (h == null && bin.HouseholdContents != null && bin.HouseholdContents.Household != null)
                    {
                        h = bin.HouseholdContents.Household;
                        DiagLine("movesafe move arrival, step " + step + ": " + MsftBin(bin));
                    }
                    if (h != null && (bin.HouseholdContents != null || step % 10 == 0))  // each step while EA places them
                    {
                        string now = MsftOrder(h);
                        SimDescription pupil = MsftNamed(h, "Pupil");
                        if (pupil != null && pupil.CreatedSim != null) sMsftCame = Math.Max(sMsftCame, MsftGuitars(pupil.CreatedSim.Inventory));
                        if (now != last) { lines++; DiagLine("movesafe move arrival, step " + step + ": " + now + "; " + MsftLoose(h)); }
                        last = now;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { lines++; DiagLine("movesafe move arrival, step " + step + ": not readable, " + e.GetType().Name); }
                Simulator.Sleep(0u);
            }
        }

        static string MsftMoveGo(Household h, string world)
        {
            SimDescription pupil = MsftNamed(h, "Pupil"), mate = MsftNamed(h, "Mate");
            if (pupil == null || mate == null || sMsftFamily.Count == 0) throw new McpException("setup: the test Sims are not in the loaded game");
            if (sMsftTown != null && World.GetWorldFileName() != sMsftTown) throw new McpException("setup: the loaded save is not from before the move: it is in the other town");
            if (!pupil.IsEnrolledInBoardingSchool() || pupil.CreatedSim != null) throw new McpException("setup: the pupil is not away at school after the load");
            if (!Household.RoommateManager.IsNPCRoommate(mate)) throw new McpException("setup: the test Sim is no roommate after the load");
            WorldFileMetadata info = new WorldFileMetadata();
            info.mWorldFile = world;
            if (!Sims3.Gameplay.UI.Responder.Instance.MainMenuModel.GetWorldFileDetails(ref info)) throw new McpException("setup: unknown world file " + world);
            sMsftTown = World.GetWorldFileName();
            sMsftReads.Clear();
            sMsftBefore = null;
            sMsftCame = 0;
            string stored = MsftStored(pupil);
            List<ulong> who = new List<ulong>();
            foreach (SimDescription d in h.AllSimDescriptions) if (d.CreatedSim != null) who.Add(d.SimDescriptionId);
            // the end of MovingWorldUtil.SitInCarToTriggerMove.TriggerMoveToNewWorld, without the taxi ride; furniture is sold, not packed
            RunAsync("movesafe_move", delegate
            {
                ForeignVisitorsSituation.ForceKillForeignVisitorsSituation();
                HolographicProjectionSituation.ForceKillHolographicVisitorsSituation();
                GameStates.MoveToNewWorld(world, who, false, false);
                MsftWatchExport(h);
            });
            return "movesafe move go: pupil at school, roommate in the family, " + who.Count + " Sims with a body, things in the pupil's school record " + stored + "; MoveToNewWorld called";
        }

        static string MsftMoveRead(Household h, string name, string when)
        {
            if (name != "moveboardpockets" && name != "moveroommate") throw new McpException("setup: switch moveboardpockets | moveroommate");
            if (sMsftFamily.Count == 0 || sMsftTown == null) throw new McpException("setup: no move was made");
            List<string> here = new List<string>();
            foreach (SimDescription d in h.AllSimDescriptions) here.Add(MsftKey(d));
            int family = 0;
            foreach (string s in sMsftFamily) if (here.Remove(s)) family++;
            SimDescription pupil = MsftNamed(h, "Pupil"), mate = MsftNamed(h, "Mate");
            bool on = (bool)MsftFix("ShortcutOn", name), town = World.GetWorldFileName() != sMsftTown, body = pupil != null && pupil.CreatedSim != null;
            int shared = h.SharedFamilyInventory == null ? 0 : MsftGuitars(h.SharedFamilyInventory.Inventory);
            // Control, the same in both arms: another town, the whole family and the pupil are there, and so is the thing in the family inventory.
            bool control = town && family == sMsftFamily.Count && body && shared >= sMsftFamilyGuitars, good, bad;
            string seen;
            if (name == "moveboardpockets")
            {
                int pocket = body ? MsftGuitars(pupil.CreatedSim.Inventory) : 0;
                int played = body ? MsftPlayed(pupil.CreatedSim) : 0;
                good = pocket + played == 1 && !pupil.IsEnrolledInBoardingSchool();
                bad = pocket + played == 0;
                seen = "guitars in the pupil's pocket " + pocket + " of 1, his own being played " + played + ", in the pocket while arriving " + sMsftCame + ", still enrolled " + (pupil != null && pupil.IsEnrolledInBoardingSchool());
            }
            else
            {
                bool locked = mate != null && mate.IsNeverSelectable, known = mate != null && Household.RoommateManager.IsNPCRoommate(mate);
                good = mate == null;
                bad = locked && !known;
                seen = "roommate still a member " + (mate != null) + ", never selectable " + locked + ", known to EA as a roommate " + known;
            }
            string line = name + " real move " + when + " (switch " + (on ? "on" : "off") + "): " + seen + "; other town " + town + ", family " + family + " of " + sMsftFamily.Count + ", pupil with a body " + body
                + ", guitars in the family inventory " + shared + " of " + sMsftFamilyGuitars + "; control " + (control ? "ok" : "failed")
                + "; verdict: " + (!control ? "BAD" : !on && bad ? "BROKEN" : on && good ? "FIXED" : "NOBUG");
            sMsftReads[name + "|" + when] = line;
            DiagLine(line);
            if (name == "moveboardpockets")
            {
                sMsftArrived = true;
                DiagLine("movesafe move pockets before the export: " + (sMsftBefore ?? "not seen"));
                DiagLine("movesafe move pockets " + when + ": " + MsftOrder(h) + "; " + MsftLoose(h));
            }
            return line;
        }

        static string sMsftSaveAs;  // the name for EA's "Please Save Your Game", entered by the harness's dialog handler (HarnessHandlers.cs)

        // Runs in the family picker, where nobody is played yet.
        static object MoveSafeArrive(Args a)
        {
            string op = a.Str("op", "ready");
            PlayFlowController c = PlayFlowController.Singleton;
            PlayFlowModel m = PlayFlowModel.Singleton;
            ulong id = GameStates.MovingBinID;
            IExportBinContents moved = null;
            if (id != 0 && id != ulong.MaxValue)
                foreach (IExportBinContents b in Sims3.UI.Responder.Instance.BinModel.ExportBinContents) if (b != null && b.ContentId == id) moved = b;
            bool ready = c != null && m != null && m.IsInitialized && moved != null && m.SelectedBinContentId == id;  // EA chose the moved family itself
            Dictionary<string, object> res = Util.Obj();
            res["ready"] = ready;
            res["exported"] = moved != null;
            if (op == "ready") return res;
            if (op != "place") throw new McpException("setup: op ready | place");
            if (!ready) throw new McpException("setup: the picker does not show the moved family");
            Lot best = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l.LotType != LotType.Residential || l.Household != null || l.IsHouseboatLot() || l.IsApartmentLot || l.ResidentialLotSubType != ResidentialLotSubType.kResidentialUndefined) continue;
                if (m.GetLotValidity(l.LotId) != LotValidity.Valid || best != null && l.LotId > best.LotId) continue;
                int bare = 0, furnished = 0;
                if (m.GetLotPrice(l.LotId, ref bare, ref furnished) && bare <= moved.HouseholdFunds) best = l;
            }
            if (best == null) throw new McpException("setup: no free lot the family can buy");
            sMsftSaveAs = a.Str("saveas", "");
            if (!sMsftSaveAs.StartsWith("Repro-")) { sMsftSaveAs = null; throw new McpException("setup: saveas must be a Repro-* name"); }
            sMsftArrived = false;
            ExportBinContents bin = moved as ExportBinContents;
            if (bin != null) RunAsync("movesafe_arrival_watch", delegate { MsftWatchArrival(bin); });
            RunAsync("movesafe_arrive", delegate { m.PlayBinHousehold(moved, best.LotId, false); });
            res["placing"] = true;
            return res;
        }

        // ---- moveownedlot ----

        static bool MsftHasOwner(Lot lot)
        {
            foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds()) if (p.LotId == lot.LotId) return true;
            return false;
        }

        // Two community lots nobody owns, with a type of their own.
        static Lot[] MsftLots()
        {
            List<Lot> found = new List<Lot>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot.LotType != LotType.Commercial || MsftHasOwner(lot)) continue;
                CommercialLotSubType t = lot.CommercialLotSubType;
                if (t == CommercialLotSubType.kCommercialUndefined || t == CommercialLotSubType.kMisc_NoVisitors || t == CommercialLotSubType.kEP10_Resort || t == CommercialLotSubType.kEP9_Dormitory) continue;
                found.Add(lot);
                if (found.Count == 2) return found.ToArray();
            }
            throw new McpException("setup: fewer than two community lots without an owner");
        }

        static string MsftOwned(out bool control, out bool good, out bool bad)
        {
            Lot[] lots = MsftLots();
            Household h = Household.Create();
            h.Name = "Msf";
            RealEstateManager manager = h.RealEstateManager;
            FieldInfo list = typeof(RealEstateManager).GetField("mAllProperties", kMsftAll);
            IList all = manager == null || list == null ? null : list.GetValue(manager) as IList;
            if (all == null) throw new McpException("setup: the test household has no property list");
            PropertyData venue = new PropertyData.Venue(lots[0], manager);
            all.Add(venue);  // the list directly: AddToProperties tells the player's screens
            try
            {
                bool refused = (bool)MsftFix("MolRefuse", lots[0].LotId), other = (bool)MsftFix("MolRefuse", lots[1].LotId);
                if (!refused) RealEstateManager.OnLotBulldozed(lots[0]);  // what the end of the move does to the property; no lot is bulldozed
                bool kept = all.Contains(venue);
                control = !other;
                good = refused && kept;
                bad = !refused && !kept;
                return "owned lot refused " + refused + ", property still there " + kept + "; lot without an owner refused " + other;
            }
            finally { all.Remove(venue); try { h.Destroy(); } catch (Exception) { } }  // the empty test household
        }

        // ---- evictbulldozecheck ----

        static string MsftDying(out bool control, out bool good, out bool bad)
        {
            FieldInfo death = typeof(SimDescription).GetField("mDeathStyle", kMsftAll);
            if (death == null) throw new McpException("setup: SimDescription.mDeathStyle not found");
            IEditTownModel town = Responder.Instance.EditTownModel;
            bool dialogs = ModalDialog.EnableModalDialogs;
            ModalDialog.EnableModalDialogs = false;  // EA's check would wait for a click
            SimDescription dying = null;
            object was = null;
            try
            {
                UIBinInfo info = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h.IsActive || h.IsSpecialHousehold || h.LotHome == null || h.SimDescriptions.Count == 0) continue;
                    UIBinInfo one = new UIBinInfo(0, 0, 0, ExportBinType.Household, 0, "", h.HouseholdId, 0, null, 0, "", h.LotHome.LotId, "", "", "", "", "", "", 0, 0f, 0f, false);
                    if (!town.CanModifyHousehold(one)) continue;
                    info = one; dying = h.SimDescriptions[0];
                    break;
                }
                if (info == null) throw new McpException("setup: no townie family at home that EA lets the player evict");
                bool healthy = (bool)MsftFix("EbcStop", info);
                was = death.GetValue(dying);
                death.SetValue(dying, SimDescription.DeathType.Burn);
                bool ea = !town.CanModifyHousehold(info), stopped = (bool)MsftFix("EbcStop", info);
                control = !healthy && ea;
                good = stopped;
                bad = !stopped;
                return "family with a dying Sim: Evict refuses " + ea + ", Evict and bulldoze stopped " + stopped + "; same family in good health stopped " + healthy;
            }
            finally
            {
                if (was != null) death.SetValue(dying, was);
                ModalDialog.EnableModalDialogs = dialogs;
            }
        }

        // ---- cancelplacetype, canceldormmove ----

        static string MsftPlaceType(out bool control, out bool good, out bool bad) { return MsftType("cancelplacetype", 120261, false, out control, out good, out bad); }
        static string MsftDormMove(out bool control, out bool good, out bool bad) { return MsftType("canceldormmove", 120271, true, out control, out good, out bad); }

        // The type changes EA makes to the target lot, without placing or bulldozing anything; then our step after EA's cancel.
        static string MsftType(string name, int wouldAt, bool dorm, out bool control, out bool good, out bool bad)
        {
            Lot[] lots = MsftLots();
            Lot lot = lots[0], other = lots[1];
            CommercialLotSubType was = lot.CommercialLotSubType, otherWas = other.CommercialLotSubType;
            Type remember = MsftFixes().GetNestedType("MsfWas", kMsftAll);
            MethodInfo of = remember == null ? null : remember.GetMethod("Of", kMsftAll);
            if (of == null) throw new McpException("setup: Ts3Fixes.Fixes.MsfWas not found");
            object before = of.Invoke(null, new object[] { lot }), otherBefore = of.Invoke(null, new object[] { other });
            try
            {
                if (dorm) lot.CommercialLotSubType = CommercialLotSubType.kEP9_Dormitory;  // BeginMoveRotateLotContents
                lot.CommercialLotSubType = CommercialLotSubType.kMisc_NoVisitors;  // Lot.Bulldoze, called by both cancels
                if (lot.CommercialLotSubType != CommercialLotSubType.kMisc_NoVisitors) throw new McpException("setup: the type of the lot did not change");
                MsftFix("MsfPutBack", before, name, wouldAt);
                bool untouched = !(bool)MsftFix("MsfPutBack", otherBefore, name, wouldAt) && other.CommercialLotSubType == otherWas;
                control = untouched;
                good = lot.CommercialLotSubType == was;
                bad = lot.CommercialLotSubType == CommercialLotSubType.kMisc_NoVisitors;
                return "type before " + was + ", after the cancel " + lot.CommercialLotSubType + "; lot with an unchanged type left alone " + untouched;
            }
            finally { lot.CommercialLotSubType = was; }
        }

        // ---- movegravewarn: our step after EA's "yes", with the answer given by the test ----

        static string MsftGrave(out bool control, out bool good, out bool bad)
        {
            FieldInfo answer = MsftFixes().GetField("sMgwAnswer", kMsftAll);
            if (answer == null) throw new McpException("setup: Ts3Fixes.Fixes.sMgwAnswer not found");
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots)
                if (l.LotType == LotType.Residential && l.Household == null && l.FindMailbox() != null && l.GetObjects<Urnstone>().Length == 0) { lot = l; break; }
            if (lot == null) throw new McpException("setup: no empty house without graves in town");
            SimDescription dead = MsftMake(CASAgeGenderFlags.Elder);
            if (!dead.IsValidDescription) throw new McpException("setup: the game disposed a test Sim");
            dead.SetDeathStyle(SimDescription.DeathType.Drown, false);
            Urnstone grave = null;
            try
            {
                answer.SetValue(null, 0);  // every question is answered with No: a move that goes on was not asked about
                bool none = (bool)MsftFix("MgwAllow", lot);
                grave = GlobalFunctions.CreateObjectOutOfWorld("UrnstoneHuman") as Urnstone;
                if (grave == null) throw new McpException("setup: the game made no grave");
                grave.SetPosition(lot.GetCenterPosition());  // the mailbox stands at the road, which can count as the world lot
                grave.AddToWorld();
                for (int i = 0; i < 60 && Array.IndexOf(lot.GetObjects<Urnstone>(), grave) < 0; i++) Simulator.Sleep(0u);  // the game notes the new lot in a later step
                if (Array.IndexOf(lot.GetObjects<Urnstone>(), grave) < 0)
                    throw new McpException("setup: the grave does not stand on the lot (own lot known " + (grave.LotCurrent != null) + ", world lot " + (grave.LotCurrent != null && grave.LotCurrent.IsWorldLot) + ", in world " + grave.InWorld + ")");
                bool empty = (bool)MsftFix("MgwAllow", lot);
                grave.SetDeadSimDescription(dead);
                bool no = (bool)MsftFix("MgwAllow", lot);
                answer.SetValue(null, 1);
                bool yes = (bool)MsftFix("MgwAllow", lot);
                answer.SetValue(null, 0);
                grave.RemoveFromWorld();  // EA's PickUpGrave, before the grave goes into the pocket
                bool taken = (bool)MsftFix("MgwAllow", lot);
                control = none && empty && taken && yes;
                good = !no;
                bad = no;
                return "a grave on the home lot, answer No: move goes on " + no + ", answer Yes: " + yes + "; not asked: no grave " + none + ", a grave without a Sim " + empty + ", the grave picked up " + taken;
            }
            finally
            {
                answer.SetValue(null, -1);
                if (grave != null) { grave.DeadSimsDescription = null; grave.Destroy(); }
            }
        }

        // ---- movegravewarn_check: reads only ----

        static bool MsftPacked(Urnstone u, out string text)
        {
            uint build, buy;
            ulong sub, sub2;
            bool product = u.GetBuildBuyCategoryFlags(out build, out buy, out sub, out sub2), packed = Lot.CanObjBePackedOrSold(u, false);  // GameplayMovingModel.PackFurniture's test
            text = "product " + product + ", build 0x" + build.ToString("X") + ", buy 0x" + buy.ToString("X") + ", packed " + packed;
            return packed;
        }

        static object MoveGraveWarnCheck(Args a)
        {
            RequireLive();
            int packed = 0, stays = 0;
            string text = "", one;
            foreach (string model in new string[] { "UrnstoneHumanPoor", "UrnstoneHuman", "UrnstoneHumanWealthy" })
            {
                IGameObject o = GlobalFunctions.CreateObjectOutOfWorld(model);
                try
                {
                    Urnstone u = o as Urnstone;
                    if (u == null) { text += model + " not made; "; continue; }
                    if (MsftPacked(u, out one)) packed++; else stays++;
                    text += model + ": " + one + "; ";
                }
                finally { if (o != null) o.Destroy(); }
            }
            if (packed + stays == 0) throw new McpException("setup: the game made no grave");
            int inTown = 0, townPacked = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
            {
                if (u.InInventory) continue;
                inTown++;
                if (MsftPacked(u, out one)) townPacked++;
            }
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "movegravewarn check: " + text + "graves standing in town " + inTown + ", of these packed " + townPacked + "; verdict: " + (stays == 0 ? "PACKED" : packed == 0 ? "LEFT BEHIND" : "MIXED");
            return res;
        }
    }
}
