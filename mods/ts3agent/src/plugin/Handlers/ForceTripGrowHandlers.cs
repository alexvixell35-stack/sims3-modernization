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
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12248 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // A test Sim of our own joins the active household and is removed by undo; the way home is EA's own last step (PostTravelingFixUp)
    // with the test Sim in its list of those who grew. tripgrow_trip: steps of a real trip and of the save test.
    public static partial class Handlers
    {
        static void RegisterForceTripGrow()
        {
            Dispatcher.Register("tripgrow_trip", FtgRealTrip);
            Dispatcher.Register("tripgrowwish_force", delegate (Args a) { return FtgRun(a, 0); });
            Dispatcher.Register("tripgrowpreg_force", delegate (Args a) { return FtgRun(a, 1); });
            Dispatcher.Register("tripgrowbed_force", delegate (Args a) { return FtgRun(a, 2); });
        }

        static readonly string[] kFtgSwitch = { "tripgrowwish", "tripgrowpreg", "tripgrowbed" };
        static readonly int[] kFtgWould = { 115140, 115143, 115146 };
        const BindingFlags kFtgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtgBase1938;
        static bool sFtgSet;
        delegate List<SimDescription> FtgBack();
        delegate void FtgAdd(ActiveNodeBase n);
        static bool sFtgBug;
        static string sFtgWhat, sFtgMerge;
        static ulong sFtgId;
        static Bed sFtgBed;
        static readonly List<Sim> sFtgOwners = new List<Sim>();
        const ulong kFtgNobody = 0x7E57000000000003;  // no Sim has this id: a second traveller
        const int kFtgHours = 5;

        static SimDescription FtgDesc()
        {
            SimDescription d = sFtgId == 0 ? null : SimDescription.Find(sFtgId);
            if (d == null) throw new McpException("the test Sim is gone");
            return d;
        }

        static int FtgHumans(Household h)
        {
            int n = 0;
            foreach (SimDescription d in h.AllSimDescriptions) if (d.IsHuman) n++;
            return n;
        }

        // A young woman of our own in the active household, so that no Sim of the save loses her body.
        static void FtgMake()
        {
            Household h = Household.ActiveHousehold;
            if (GameUtils.IsAnyTravelBasedWorld()) throw new McpException("not at home");
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("no active household with a home");
            if (FtgHumans(h) >= 8) throw new McpException("the household has no room for the test Sim");
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Test";
            d.LastName = "Trip";
            h.Add(d);
            sFtgId = d.SimDescriptionId;
            Vector3 pos = Sim.ActiveActor.Position, fwd = Vector3.UnitZ;
            Sim s = d.Instantiate(pos);
            if (s == null) throw new McpException("the test Sim got no body");
            if (GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) s.SetPosition(pos);
            if (s.DreamsAndPromisesManager == null) s.OnBecameSelectable();
            if (s.DreamsAndPromisesManager == null) throw new McpException("the test Sim has no wishes");
        }

        static int FtgPromised(Sim s)
        {
            int n = 0;
            ActiveDreamNode[] p = s == null || s.DreamsAndPromisesManager == null ? null : s.DreamsAndPromisesManager.GetPromisedNodes();
            for (int i = 1; p != null && i < p.Length; i++) if (p[i] != null) n++;  // 0 is the lifetime wish
            return n;
        }

        // Two wishes that name no Sim and no object are promised, through EA's own PromiseDream.
        static void FtgPromise()
        {
            Sim s = FtgDesc().CreatedSim;
            DreamsAndPromisesManager m = s.DreamsAndPromisesManager;
            FtgAdd add = (FtgAdd)Delegate.CreateDelegate(typeof(FtgAdd), m, typeof(DreamsAndPromisesManager).GetMethod("AddActiveNode", kFtgAll, null, new Type[] { typeof(ActiveNodeBase) }, null));  // bind-ok: EA's concrete method
            System.Collections.IDictionary trees = (System.Collections.IDictionary)typeof(DreamsAndPromisesManager).GetField("sDreamTrees", kFtgAll).GetValue(null);
            foreach (object o in trees.Values)
            {
                DreamTree t = o as DreamTree;
                if (t == null || t.Root == null) continue;
                List<DreamNodeInstanceBase> todo = new List<DreamNodeInstanceBase>();
                Dictionary<uint, bool> seen = new Dictionary<uint, bool>();
                todo.Add(t.Root);
                while (todo.Count > 0)
                {
                    DreamNodeInstanceBase b = todo[todo.Count - 1];
                    todo.RemoveAt(todo.Count - 1);
                    if (b == null || seen.ContainsKey(b.NodeId)) continue;
                    seen[b.NodeId] = true;
                    foreach (DreamNodeInstanceBase c in b.Children) todo.Add(c);
                    DreamNodeInstance i = b as DreamNodeInstance;
                    if (i == null || !i.IsVisible || i.SubjectType != DreamNodePrimitive.InputSubjectType.None) continue;
                    ActiveDreamNode n = i.CreateNode(s, null, false) as ActiveDreamNode;
                    if (n == null || n.IsMajorWish) continue;
                    add(n);
                    m.PromiseDream(n, false);
                    if (FtgPromised(s) >= 2) return;
                    break;  // the second one from another tree
                }
            }
            throw new McpException("no two wishes to promise: " + FtgPromised(s));
        }

        static List<BedData> FtgParts(Bed b)
        {
            List<BedData> r = new List<BedData>();
            if (b.PartComp != null) foreach (BedData p in b.PartComp.PartDataList.Values) if (p != null) r.Add(p);
            return r;
        }

        // A bed of the home lot is hers, through EA's own ClaimOwnership; a single bed if there is one.
        static void FtgClaim()
        {
            Bed found = null;
            foreach (Bed b in Household.ActiveHousehold.LotHome.GetObjects<Bed>())
                if (b != null && !b.IsTent && !b.InUse && FtgParts(b).Count > 0 && (found == null || (b is BedSingle && !(found is BedSingle)))) found = b;
            if (found == null) throw new McpException("no free bed on the home lot");
            sFtgBed = found;
            sFtgOwners.Clear();
            foreach (BedData p in FtgParts(found)) { sFtgOwners.Add(p.Owner); p.Owner = null; }
            Sim s = FtgDesc().CreatedSim;
            found.ClaimOwnership(s, FtgParts(found)[0]);
            if (found.GetPartOwnedBy(s) == null) throw new McpException("ClaimOwnership did not take");
        }

        static Pregnancy FtgPregnancy()
        {
            Pregnancy p = new Pregnancy();
            typeof(Pregnancy).GetField("mHourOfPregnancy", kFtgAll).SetValue(p, kFtgHours);
            return p;
        }

        static object FtgMom(Pregnancy p) { return typeof(Pregnancy).GetField("mMom", kFtgAll).GetValue(p); }
        static object FtgHour(Pregnancy p) { return p == null ? "none" : typeof(Pregnancy).GetField("mHourOfPregnancy", kFtgAll).GetValue(p); }

        // The way home of a Sim whose age changed, as in EA's ImportTravellingHousehold: the wishes are on the description, the body
        // at home goes, the pregnancy is merged without a body. Then EA's own last step, which makes the new body.
        static void FtgReturn(bool pregnant)
        {
            FieldInfo f = typeof(GameStates).GetField("sTravelData", kFtgAll), changing = typeof(GameStates).GetField("sIsChangingWorlds", kFtgAll);
            if (f.GetValue(null) != null) throw new McpException("a trip is running");
            MethodInfo mi = typeof(GameStates).GetMethod("PostTravelingFixUp", kFtgAll);
            FtgBack back = (FtgBack)Delegate.CreateDelegate(typeof(FtgBack), mi);  // bind-ok: static
            SimDescription d = FtgDesc();
            Sim body = d.CreatedSim;
            // stands for the traveller who comes home; EA disposes it at the end
            SimDescription trip = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (pregnant) trip.Pregnancy = FtgPregnancy();
            object t = Activator.CreateInstance(f.FieldType, true);
            FieldInfo state = f.FieldType.GetField("mState", kFtgAll);
            state.SetValue(t, Enum.Parse(state.FieldType, "EndVacation"));
            f.FieldType.GetField("mTravelerIds", kFtgAll).SetValue(t, new List<ulong>(new ulong[] { d.SimDescriptionId, kFtgNobody }));
            f.FieldType.GetField("mDeadSims", kFtgAll).SetValue(t, new List<ulong>());
            List<GameStates.SimRefreshData> grown = new List<GameStates.SimRefreshData>();
            grown.Add(new GameStates.SimRefreshData(d, trip, 0, body.Position, false));
            f.FieldType.GetField("mSimDescriptionAgedUpFixUp", kFtgAll).SetValue(t, grown);
            f.SetValue(null, t);
            changing.SetValue(null, true);
            try
            {
                d.DnPExportData = new DnPExportData(d);
                body.Destroy();
                d.CreatedSim = null;
                sFtgMerge = "went through";
                try { d.MergePregnancyInformation(trip); }
                catch (Exception e) { sFtgMerge = "threw " + e.GetType().Name; }
                back();
            }
            finally { f.SetValue(null, null); changing.SetValue(null, false); }
        }

        static string FtgBedState(out bool bug)
        {
            Sim s = FtgDesc().CreatedSim, owner = null;
            bool free = false;
            foreach (BedData p in FtgParts(sFtgBed))
            {
                if (owner == null) owner = p.Owner;
                free |= p.Owner == null || p.Owner == s;  // the test in EA's autonomous BedSleep
            }
            bug = s == null || owner != s;
            return "owner " + (owner == null ? "nobody" : owner == s ? "the Sim" : owner.HasBeenDestroyed ? "a body that is gone" : "somebody else") + ", may sleep there on her own " + free
                + ", knows it as her bed " + (s != null && s.Bed == sFtgBed);
        }

        // Steps of the real trip and of the save test (repros tripgrow-trip, tripgrow-save, tripgrow-saveoff).
        static object FtgRealTrip(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "count");
            if (op == "start") { FtgUndo(); FtgMake(); FtgPromise(); FtgClaim(); }
            else if (op == "return") FtgReturn(true);
            else if (op == "grow")
            {
                if (!GameUtils.IsAnyTravelBasedWorld()) throw new McpException("not on a trip");
                Sim s = FtgDesc().CreatedSim;
                if (s == null) throw new McpException("the test Sim did not come along");
                AgingManager.Singleton.AgeTransitionWithoutCake(s);
            }
            else if (op == "pregnant")
            {
                SimDescription d = FtgDesc();
                if (!GameUtils.IsAnyTravelBasedWorld() || !d.Adult) throw new McpException("not on a trip, or she did not grow older");
                SimDescription dad = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsHuman && s.SimDescription.IsMale && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder) { dad = s.SimDescription; break; }
                if (dad == null || !Pregnancy.Start(d.CreatedSim, dad)) throw new McpException("the pregnancy did not start");
            }
            else if (op != "count") throw new McpException("tripgrow_trip: op start|return|grow|pregnant|count");
            SimDescription me = FtgDesc();
            string bed = "not here";
            if (!GameUtils.IsAnyTravelBasedWorld())
            {
                // looked up again: after a load the bed is another object
                Sim s = me.CreatedSim;
                Bed mine = null, dead = null;
                foreach (Bed b in Household.ActiveHousehold.LotHome.GetObjects<Bed>())
                    foreach (BedData p in FtgParts(b))
                    {
                        if (p.Owner == null) continue;
                        if (p.Owner == s) mine = b;
                        else if (p.Owner.HasBeenDestroyed) dead = b;
                    }
                bed = (mine != null ? "hers" : "not hers") + ", beds of a body that is gone " + (dead != null ? "yes" : "no");
            }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string k = "";
            for (int i = 0; c != null && c.Length > 115148 && i < 9; i++) k += (i == 0 ? "" : i % 3 == 0 ? " | " : "/") + c[115140 + i];
            r["line"] = "tripgrow " + op + ": adult " + me.Adult + ", walks " + (me.CreatedSim != null) + ", promised wishes " + FtgPromised(me.CreatedSim) + ", pregnant " + (me.Pregnancy != null)
                + " (hour " + FtgHour(me.Pregnancy) + "), bed " + bed + "; counters wish | pregnancy | bed: " + k;
            return r;
        }

        static object FtgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtgUndo(); sFtgSet = true; FtgSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtgSet; FtgUndo(); return r; }
            if (!sFtgSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115148) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtgBase1938 = (int[])c.Clone(); FtgTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtgBase1938 == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtgWould[part];
            int would = c[ws] - sFtgBase1938[ws], fixd = c[ws + 1] - sFtgBase1938[ws + 1], err = c[ws + 2] - sFtgBase1938[ws + 2];
            bool bug;
            string detail = FtgRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtgSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtgSwitch[part];
            switch (sw)
            {
                case "tripgrowwish":
                {
                    FtgMake();
                    FtgPromise();
                    break;
                }
                case "tripgrowpreg":
                {
                    FtgMake();
                    break;
                }
                case "tripgrowbed":
                {
                    FtgMake();
                    FtgClaim();
                    break;
                }
            }
        }

        static void FtgTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtgSwitch[part];
            switch (sw)
            {
                case "tripgrowwish":
                {
                    FtgReturn(false);
                    break;
                }
                case "tripgrowpreg":
                {
                    FtgReturn(true);
                    break;
                }
                case "tripgrowbed":
                {
                    FtgReturn(false);
                    break;
                }
            }
        }

        static string FtgRead(int part, out bool bug)
        {
            switch (kFtgSwitch[part])
            {
                case "tripgrowwish":
                {
                    int n = FtgPromised(FtgDesc().CreatedSim);
                    if (FtgDesc().CreatedSim == null) throw new McpException("the test Sim has no new body");
                    sFtgBug = n == 0;
                    sFtgWhat = "2 promised wishes on the trip, " + n + " at home";
                    if (n == 1) throw new McpException("only one of two wishes came home");
                    break;
                }
                case "tripgrowpreg":
                {
                    SimDescription d = FtgDesc();
                    if (d.CreatedSim == null) throw new McpException("the test Sim has no new body");
                    sFtgBug = d.Pregnancy == null;
                    sFtgWhat = "EA's merge " + sFtgMerge + "; pregnant at home " + (d.Pregnancy != null) + ", hour " + FtgHour(d.Pregnancy) + " (on the trip " + kFtgHours + "), the new body carries it on " + (d.Pregnancy != null && FtgMom(d.Pregnancy) == (object)d.CreatedSim);
                    if (d.Pregnancy != null && (FtgMom(d.Pregnancy) != (object)d.CreatedSim || (int)FtgHour(d.Pregnancy) < kFtgHours)) throw new McpException("the pregnancy is not whole: " + sFtgWhat);
                    break;
                }
                case "tripgrowbed":
                {
                    if (FtgDesc().CreatedSim == null) throw new McpException("the test Sim has no new body");
                    bool b;
                    string t = FtgBedState(out b);
                    sFtgBug = b;
                    sFtgWhat = (sFtgBed is BedSingle ? "single bed: " : "double bed: ") + t;
                    break;
                }
            }
            bug = sFtgBug;
            return sFtgWhat;
        }

        static void FtgUndo()
        {
            if (sFtgBed != null && !sFtgBed.HasBeenDestroyed)
            {
                List<BedData> parts = FtgParts(sFtgBed);
                for (int i = 0; i < parts.Count && i < sFtgOwners.Count; i++)
                {
                    parts[i].Owner = sFtgOwners[i];
                    if (sFtgOwners[i] != null) sFtgOwners[i].Bed = sFtgBed;
                }
            }
            sFtgBed = null;
            sFtgOwners.Clear();
            SimDescription d = sFtgId == 0 ? null : SimDescription.Find(sFtgId);
            if (d != null)
            {
                d.Pregnancy = null;
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose();
            }
            sFtgId = 0; sFtgBug = false; sFtgWhat = null; sFtgMerge = null;
            sFtgSet = false; sFtgBase1938 = null;
        }
    }
}
