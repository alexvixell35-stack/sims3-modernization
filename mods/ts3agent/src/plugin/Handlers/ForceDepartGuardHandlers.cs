using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using GF = Sims3.Gameplay.Gameflow;

namespace Ts3Agent
{
    // Forced repro for departguard (docs/12309): op trigger | read | undo, and for the real trip op trip_note | trip_away | trip_home.
    // trigger runs EA's own MiniSimDescription.AddMiniSims three times, as a departure does, without a departure:
    //   as the town is; with a parent entry that is nobody in one resident's family tree; with a null parent entry there.
    // It runs on an empty mini Sim list of its own, so no record of the game is touched. After every run the list, both references of
    // every family tree entry in town, the added parent and the game speed are put back, also when a step throws.
    // Not put back: EA writes each Sim's outfit for travel into the travel cache, as in every departure.
    public static partial class Handlers
    {
        static void RegisterForceDepartGuard() { Dispatcher.Register("departguard_force", DgfRun); }

        const BindingFlags kDgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kDgfWould = 116643, kDgfFixed = 116644, kDgfErrors = 116645, kDgfMini = 116646, kDgfBaby = 116647, kDgfTree = 116649, kDgfExport = 116650, kDgfSims = 116651;
        static readonly FieldInfo sDgfList = typeof(MiniSimDescription).GetField("sMiniSims", kDgfAll);
        static readonly FieldInfo sDgfSim = typeof(Genealogy).GetField("mSim", kDgfAll), sDgfMiniOf = typeof(Genealogy).GetField("mMiniSim", kDgfAll);
        static bool sDgfRuns, sDgfStarted, sDgfOn;
        static string sDgfWhy, sDgfWhat, sDgfVerdict;

        // What one run changes. Held only while it runs (or until undo when putting back failed).
        class DgfKept
        {
            public object List;
            public Sims3.SimIFace.Gameflow.GameSpeed Speed;
            public List<Genealogy> Trees = new List<Genealogy>();
            public List<object> Sims = new List<object>(), Minis = new List<object>();
            public List<Genealogy> Parents;  // A's list, with Added at the end
            public Genealogy Added;
            public int At;
        }
        static DgfKept sDgfKept;

        static int[] DgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDgfSims) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object DgfRun(Args a)
        {
            string op = a.Str("op", "read");
            if (op.StartsWith("trip_")) return DgfTrip(op);
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo")
            {
                if (sDgfRuns) throw new McpException("departguard_force: the run is not over, call undo again");
                r["left_over"] = sDgfKept != null;
                if (sDgfKept != null && !DgfPutBack()) throw new McpException("departguard_force: not everything could be put back: don't save this game");
                sDgfStarted = false;
                return r;
            }
            if (op == "trigger")
            {
                if (sDgfRuns || sDgfKept != null) throw new McpException("departguard_force: an earlier run is not over or not put back: op undo first");
                DgfCounters();
                sDgfWhy = null; sDgfWhat = ""; sDgfVerdict = null; sDgfRuns = true; sDgfStarted = true;
                sDgfOn = ModOn("departguard") == true;
                Simulator.AddObject(new OneShotFunctionTask(DgfTask));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("departguard_force: op trigger|read|undo|trip_note|trip_away|trip_home");
            if (!sDgfStarted) throw new McpException("departguard_force: run op trigger before read");
            r["done"] = !sDgfRuns;
            string head = "departguard force (switch " + (sDgfOn ? "on" : "off") + "): ";
            r["line"] = sDgfRuns ? head + "not finished" : sDgfWhy != null ? head + "not reached: " + sDgfWhy + "; so far" + sDgfWhat : head + "town as it is, empty parent, null parent" + sDgfWhat + "; verdict: " + sDgfVerdict;
            return r;
        }

        static void DgfTask()
        {
            try
            {
                List<SimDescription> town = SimDescription.GetSimDescriptionsInWorld();
                int at = DgfPick(town);
                bool plain = DgfOnce(town, at, 0), empty = DgfOnce(town, at, 1), none = DgfOnce(town, at, 2);
                sDgfVerdict = !plain ? "NOBUG" : empty && none ? (sDgfOn ? "FIXED" : "BROKEN") : "NOBUG";
            }
            catch (ResetException) { sDgfWhy = "the task was reset"; throw; }
            catch (Exception e) { sDgfWhy = e.Message; }
            finally { sDgfRuns = false; }
        }

        // A resident outside the played family with no relatives, who knows somebody. Not in the last quarter: Sims must come after.
        static int DgfPick(List<SimDescription> town)
        {
            if (sDgfList == null || sDgfSim == null || sDgfMiniOf == null) throw new McpException("setup: a field of the game was not found");
            if (GameStates.IsTravelling || GameStates.TravelerIds != null) throw new McpException("setup: a trip is planned or under way");
            if (GF.GameSpeedLocked) throw new McpException("setup: the game speed is locked (a dialog?)");
            int found = -1;
            for (int i = 0; i < town.Count; i++)
            {
                SimDescription d = town[i];
                if (d == null) throw new McpException("setup: the town list has an empty entry");
                if (d.Pregnancy != null && (d.HomeWorld == WorldName.TouristWorld || GameUtils.GetWorldType(d.HomeWorld) == WorldType.Vacation || GameUtils.GetWorldType(d.HomeWorld) == WorldType.University))
                    throw new McpException("setup: a pregnant foreign Sim is in town, EA's loop would let her give birth");
                Genealogy g = d.Genealogy;
                if (found >= 0 || i >= town.Count * 3 / 4 || g == null || g.Parents == null || g.HasAnyGenealogyRelations() || g.Spouse != null) continue;
                if (!d.IsHuman || d.Household == null || d.Household == Household.ActiveHousehold) continue;
                foreach (Relationship rel in Relationship.Get(d)) if (rel.GetOtherSimDescription(d) != null) { found = i; break; }
            }
            if (found < 0) throw new McpException("setup: no resident without relatives who knows somebody");
            return found;
        }

        // One pass of EA's loop. how: 0 = the town as it is, 1 = an empty parent entry, 2 = a null parent entry. True = as this arm expects.
        static bool DgfOnce(List<SimDescription> town, int at, int how)
        {
            int[] c = DgfCounters(), was = (int[])c.Clone();
            SimDescription bad = town[at];
            string threw = null;
            int missing = 0;
            bool whole = true;
            sDgfKept = DgfRemember(town);
            try
            {
                if (how > 0)
                {
                    Genealogy nobody = null;
                    if (how == 1) { nobody = new Genealogy(bad); nobody.ClearSimDescription(); }
                    List<Genealogy> parents = bad.Genealogy.Parents;
                    parents.Add(nobody);
                    sDgfKept.Added = nobody; sDgfKept.At = parents.Count - 1; sDgfKept.Parents = parents;
                }
                sDgfList.SetValue(null, new Dictionary<ulong, MiniSimDescription>());
                try { MiniSimDescription.AddMiniSims(); }
                catch (ResetException) { throw; }
                catch (Exception e) { threw = e.GetType().Name; }
                foreach (SimDescription d in town) if (!MiniSimDescription.IsIdUsed(d.SimDescriptionId)) missing++;
                // a Sim whose new record failed must still be somebody in the family tree
                whole = bad.Genealogy.IMiniSimDescription != null;
            }
            finally { if (!DgfPutBack()) throw new McpException("not everything could be put back: don't save this game"); }
            int seen = c[kDgfSims] - was[kDgfSims], skipped = c[kDgfMini] - was[kDgfMini], would = c[kDgfWould] - was[kDgfWould], fixd = c[kDgfFixed] - was[kDgfFixed],
                err = c[kDgfErrors] - was[kDgfErrors], tree = c[kDgfTree] - was[kDgfTree];
            sDgfWhat += "; " + (how == 0 ? "as it is" : how == 1 ? "empty parent" : "null parent") + ": threw " + (threw ?? "nothing") + ", Sims " + town.Count + ", seen " + seen + ", without record " + missing
                + ", skipped " + skipped + ", would " + would + ", fixed " + fixd + ", empty parents met " + tree + ", errors " + err;
            bool all = threw == null && seen == town.Count && err == 0 && whole;
            if (how == 0) return all && missing == 0 && skipped == 0;
            // simler90's core mod asks in both uncle checks whether that parent is somebody: with it only the null entry stops the loop
            if (!sDgfOn && how == 1 && DgfCoreMod()) { sDgfWhat += " (simler90's core mod passes over it)"; return all && missing == 0 && skipped == 0 && would == 0 && tree > 0; }
            if (!sDgfOn) return threw != null && seen < town.Count && missing > 0 && would > 0 && fixd == 0 && err == 0;
            return how == 1 ? all && missing == 0 && skipped == 0 && tree > 0 : all && skipped > 0 && fixd == skipped && missing == skipped;
        }

        static bool DgfCoreMod()
        {
            foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies()) if (m.GetName().Name == "simler90Extras") return true;
            return false;
        }

        static DgfKept DgfRemember(List<SimDescription> town)
        {
            DgfKept k = new DgfKept();
            k.List = sDgfList.GetValue(null);
            k.Speed = GF.CurrentGameSpeed;
            foreach (SimDescription d in town)
            {
                if (d.Genealogy == null) throw new McpException("setup: a Sim in town has no family tree entry");
                k.Trees.Add(d.Genealogy);
                k.Sims.Add(sDgfSim.GetValue(d.Genealogy));
                k.Minis.Add(sDgfMiniOf.GetValue(d.Genealogy));
            }
            return k;
        }

        // Every part on its own, and read back. True = all as before.
        static bool DgfPutBack()
        {
            DgfKept k = sDgfKept;
            if (k == null) return true;
            bool ok = true;
            try { sDgfList.SetValue(null, k.List); ok = ReferenceEquals(sDgfList.GetValue(null), k.List); } catch (Exception) { ok = false; }
            for (int i = 0; i < k.Trees.Count; i++)
            {
                try
                {
                    sDgfSim.SetValue(k.Trees[i], k.Sims[i]);
                    sDgfMiniOf.SetValue(k.Trees[i], k.Minis[i]);
                    ok &= ReferenceEquals(sDgfSim.GetValue(k.Trees[i]), k.Sims[i]) && ReferenceEquals(sDgfMiniOf.GetValue(k.Trees[i]), k.Minis[i]);
                }
                catch (Exception) { ok = false; }
            }
            // by place and reference: entries of a family tree compare by Sim id
            if (k.Parents != null)
            {
                if (k.At < k.Parents.Count && ReferenceEquals(k.Parents[k.At], k.Added)) { k.Parents.RemoveAt(k.At); k.Parents = null; }
                else ok = false;
            }
            try
            {
                if (GF.GameSpeedLocked) GF.UnlockGameSpeed();  // EA's loop leaves the lock when it throws
                if (GF.CurrentGameSpeed != k.Speed) GF.SetGameSpeed(k.Speed, GF.SetGameSpeedContext.User);
            }
            catch (Exception) { ok = false; }
            if (ok) sDgfKept = null;
            return ok;
        }

        // ---- the real trip: who was in town and in the family before, who is there after. Ids only; a new note replaces the old one.
        static List<ulong> sDgfTown, sDgfFamily, sDgfPets;
        static int[] sDgfTripBase;
        static WorldName sDgfHome;

        // Sims with a home in this town. Service Sims and visitors come and go by themselves and are not counted.
        static List<ulong> DgfResidents()
        {
            List<ulong> ids = new List<ulong>();
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
                if (d != null && d.Household != null && d.Household.LotHome != null && !ids.Contains(d.SimDescriptionId)) ids.Add(d.SimDescriptionId);
            return ids;
        }

        static int DgfMissing(List<ulong> want, List<ulong> have) { int n = 0; foreach (ulong id in want) if (!have.Contains(id)) n++; return n; }

        static object DgfTrip(string op)
        {
            RequireLive();
            Household h = Household.ActiveHousehold;
            if (h == null) throw new McpException("departguard_force: no active household");
            int[] c = DgfCounters();
            List<ulong> bodies = new List<ulong>();
            foreach (SimDescription d in h.AllSimDescriptions) if (d.CreatedSim != null) bodies.Add(d.SimDescriptionId);
            Dictionary<string, object> r = Util.Obj();
            if (op == "trip_note")
            {
                if (GameStates.IsTravelling || GameStates.IsOnVacation) throw new McpException("departguard_force: note the town at home, before the trip");
                sDgfTown = DgfResidents(); sDgfFamily = new List<ulong>(); sDgfPets = new List<ulong>();
                foreach (SimDescription d in h.AllSimDescriptions) (d.IsHuman ? sDgfFamily : sDgfPets).Add(d.SimDescriptionId);  // EA's trip takes no pets
                sDgfTripBase = (int[])c.Clone(); sDgfHome = GameUtils.GetCurrentWorld();
                r["line"] = "departguard trip note: residents " + sDgfTown.Count + ", family " + sDgfFamily.Count + ", pets " + sDgfPets.Count + ", in the world " + bodies.Count;
                r["ready"] = bodies.Count == sDgfFamily.Count + sDgfPets.Count;
                return r;
            }
            if (sDgfTown == null) throw new McpException("departguard_force: run op trip_note before the trip");
            bool home = op == "trip_home";
            if (!home && op != "trip_away") throw new McpException("departguard_force: op trip_note|trip_away|trip_home");
            if (GameStates.IsTravelling || home != (GameUtils.GetCurrentWorld() == sDgfHome)) throw new McpException("departguard_force: " + op + " in the wrong world or during the switch");
            int gone = DgfMissing(sDgfFamily, bodies) + (home ? DgfMissing(sDgfPets, bodies) : 0), seen = c[kDgfSims] - sDgfTripBase[kDgfSims], errors = c[kDgfErrors] - sDgfTripBase[kDgfErrors];
            int skipped = c[kDgfMini] + c[kDgfBaby] - sDgfTripBase[kDgfMini] - sDgfTripBase[kDgfBaby], export = c[kDgfExport] - sDgfTripBase[kDgfExport];
            bool ok = gone == 0 && seen > 0 && skipped == 0 && errors == 0 && export == 0 && ModOn("departguard") == true;
            string town = "";
            if (home)
            {
                List<ulong> now = DgfResidents();
                int lost = DgfMissing(sDgfTown, now), added = DgfMissing(now, sDgfTown);
                town = ", residents before " + sDgfTown.Count + ", after " + now.Count + ", lost " + lost + ", new " + added;
                ok &= lost == 0 && added == 0;
            }
            r["line"] = "departguard trip " + (home ? "home" : "away") + " (switch " + (ModOn("departguard") == true ? "on" : "off") + "): family " + sDgfFamily.Count + ", missing " + gone + town
                + ", Sims seen by the loop " + seen + ", skipped " + skipped + ", export errors " + export + ", errors " + errors + "; verdict: " + (ok ? "PASSED" : "FAILED");
            return r;
        }
    }
}
