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
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12252 (one agent step per switch; ops setup|trigger|read|undo, foreignvisittrip also both; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The party repro calls our step in front of EA's way home, not the way home itself; tripedges_trip has the steps of the save test
    // and the first minute at home.
    public static partial class Handlers
    {
        static void RegisterForceTripEdges()
        {
            Dispatcher.Register("tripedges_trip", FpzTrip);
            Dispatcher.Register("partytripend_force", delegate (Args a) { return FpzRun(a, 0); });
            Dispatcher.Register("foreignvisittrip_force", delegate (Args a) { return FpzRun(a, 1); });
            Dispatcher.Register("svctravelreorder_force", delegate (Args a) { return FpzRun(a, 2); });
        }

        static readonly string[] kFpzSwitch = { "partytripend", "foreignvisittrip", "svctravelreorder" };
        static readonly int[] kFpzWould = { 115250, 115253, 115256 };
        const BindingFlags kFpzAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFpzBase;
        static bool sFpzSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FpzPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T FpzObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sFpzMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sFpzMade = new List<GameObject>();
        static object FpzGet(object o, Type t, string f) { return t.GetField(f, kFpzAll).GetValue(o); }
        static void FpzSet(object o, Type t, string f, object v) { t.GetField(f, kFpzAll).SetValue(o, v); }
        static Delegate FpzFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFpzAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FpzMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFpzAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        delegate void FpzVoidFn();
        static HouseParty sFpzParty;
        static ForeignVisitorsSituation sFpzVisit;
        static bool sFpzOrdered;
        static GameObject sFpzBroken;

        static void FpzMend()
        {
            if (sFpzBroken != null && !sFpzBroken.HasBeenDestroyed && sFpzBroken.Repairable != null) sFpzBroken.Repairable.ForceRepaired(Sim.ActiveActor);
            sFpzBroken = null;
        }

        static Lot FpzHome()
        {
            Household h = Household.ActiveHousehold;
            if (GameUtils.IsAnyTravelBasedWorld()) throw new McpException("not at home");
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("no active household with a home");
            return h.LotHome;
        }

        // A party of the active Sim with one guest on the lot, in EA's own state "happening".
        static void FpzParty()
        {
            Lot lot = FpzLot();
            Sim host = Sim.ActiveActor, g = FpzPick();
            List<SimDescription> guests = new List<SimDescription>();
            guests.Add(g.SimDescription);
            sFpzParty = new HouseParty(lot, host, guests, OutfitCategories.Everyday, SimClock.CurrentTime(), false);
            Vector3 pos = host.Position, fwd = Vector3.UnitZ;
            if (GlobalFunctions.FindGoodLocationNearby(g, ref pos, ref fwd)) g.SetPosition(pos);
            if (g.LotCurrent != lot) throw new McpException("the guest is not on the party lot");
            sFpzParty.Guests.Add(g);
            g.AssignRole(sFpzParty);
            sFpzParty.OnGuestHasArrived(g);
            sFpzParty.SetState(new HouseParty.Happening(sFpzParty));
        }

        static Lot FpzLot()
        {
            FpzHome();
            Lot lot = Sim.ActiveActor.LotCurrent;
            if (lot == null || lot.IsWorldLot) throw new McpException("the active Sim is on no lot");
            return lot;
        }

        static bool FpzResult() { return (bool)typeof(HouseParty).GetField("mbPartyFinishedCalled", kFpzAll).GetValue(sFpzParty); }

        // A visit of a foreign Sim, booked for 9:00 tomorrow as the phone does.
        static void FpzVisit()
        {
            Lot lot = FpzHome();
            MiniSimDescription guest = null;
            System.Collections.IDictionary all = typeof(MiniSimDescription).GetField("sMiniSims", kFpzAll).GetValue(null) as System.Collections.IDictionary;
            if (all != null)
                foreach (MiniSimDescription m in all.Values)
                    if (m != null && !m.IsDead && !m.Instantiated && m.HomeWorld != GameUtils.GetCurrentWorld() && SimDescription.Find(m.SimDescriptionId) == null) { guest = m; break; }
            if (guest == null) throw new McpException("the save knows no Sim from abroad");
            List<MiniSimDescription> guests = new List<MiniSimDescription>();
            guests.Add(guest);
            sFpzVisit = new ForeignVisitorsSituation(lot, Sim.ActiveActor, guests, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, SimClock.HoursUntil(9f) + 24f));
        }

        const string kFpzDup = "foreignvisitdup";  // pull request 1367; may be missing from this build
        delegate bool FpzBoolFn();

        // A booked guest who is in town already, together with foreignvisitdup. SIMULATED: a Sim from town on a throw-away record stands
        // for the friend, and his household counts as EA's tourist household for the one call. EA's step itself is called, with our hooks.
        // ALONE = foreignvisitdup is missing or off: the guest is left out, and EA makes no second copy.
        static object FpzBoth()
        {
            FpzUndo();
            Type fixes = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            // Without our hook EA would make a second copy of the Sim.
            if (ModOn("foreignvisittrip") != true || !(bool)fixes.GetField("sTpeUnpack", kFpzAll).GetValue(null)) throw new McpException("foreignvisittrip has to be on, at load too");
            bool built = fixes.GetNestedType("FvdqHook", kFpzAll) != null, dup = built && ModOn(kFpzDup) == true && (bool)fixes.GetField("sTpeDup", kFpzAll).GetValue(null);
            Lot lot = FpzHome();
            SimDescription friend = FpzPick().SimDescription;
            ConstructorInfo make = typeof(MiniSimDescription).GetConstructor(kFpzAll, null, new Type[] { typeof(ulong), typeof(Genealogy), typeof(bool) }, null);
            if (make == null) throw new McpException("no constructor for the record of a foreign Sim");
            MiniSimDescription card = (MiniSimDescription)make.Invoke(new object[] { friend.SimDescriptionId, null, false });
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115258) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            int errors = c[115255];
            try
            {
                sFpzVisit = new ForeignVisitorsSituation(lot, Sim.ActiveActor, new List<MiniSimDescription>(), SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, SimClock.HoursUntil(9f) + 24f));
                int visitor = FpzComes(friend, card, friend.Household), resident = FpzComes(friend, card, null);
                errors = c[115255] - errors;
                string verdict = errors > 0 || resident != 0 ? "NOBUG" : dup ? (visitor == 1 ? "FIXED" : "CLASH") : visitor == 0 ? "ALONE" : "NOBUG";
                Dictionary<string, object> r = Util.Obj();
                r["line"] = "foreignvisittrip both: foreignvisitdup in the build " + built + ", on " + dup + "; a friend in town as a visitor comes " + (visitor == 1) + ", one who lives here comes " + (resident == 1) + "; errors " + errors + "; verdict: " + verdict;
                return r;
            }
            finally { FpzUndo(); }
        }

        // 1 = the Sim who is in town is the one guest of the visit, 0 = nobody comes, -1 = anything else. Nothing here waits: no record
        // is left for EA's loop in either case.
        static int FpzComes(SimDescription friend, MiniSimDescription card, Household tourists)
        {
            FieldInfo f = typeof(Household).GetField("sTouristHousehold", kFpzAll);
            List<SimDescription> guests = (List<SimDescription>)FpzGet(sFpzVisit, typeof(HostedSituation), "GuestDescriptions");
            FpzBoolFn unpack = (FpzBoolFn)FpzFn(typeof(FpzBoolFn), sFpzVisit, typeof(ForeignVisitorsSituation), "UnpackForeignVisitors");
            object was = f.GetValue(null);
            guests.Clear();
            sFpzVisit.GuestMiniDescriptions.Clear();
            sFpzVisit.GuestMiniDescriptions.Add(card);
            try
            {
                f.SetValue(null, tourists);
                bool any = unpack();
                return any && guests.Count == 1 && guests[0] == friend ? 1 : !any && guests.Count == 0 ? 0 : -1;
            }
            finally
            {
                f.SetValue(null, was);
                guests.Clear();
                sFpzVisit.GuestMiniDescriptions.Clear();
            }
        }

        static int FpzVisits(out string what)
        {
            int n = 0;
            what = "none";
            foreach (ForeignVisitorsSituation v in Situation.GetSituations<ForeignVisitorsSituation>())
            {
                n++;
                what = "in " + (int)SimClock.ElapsedTime(TimeUnit.Hours, SimClock.CurrentTime(), v.StartTime) + " hours, guests " + v.GuestMiniDescriptions.Count + ", host " + (v.Host != null && !v.Host.HasBeenDestroyed) + ", state " + (v.Child == null ? "none" : v.Child.GetType().Name);
            }
            return n;
        }

        static bool FpzOnTheWay()
        {
            foreach (RepairmanSituation s in Situation.GetSituations<RepairmanSituation>()) if (s.Lot == FpzHome()) return true;
            return false;
        }

        // A repairman ordered by EA's own call and made by EA's own assignment step.
        static void FpzOrder()
        {
            Lot lot = FpzHome();
            Repairman r = Repairman.Instance;
            if (r == null) throw new McpException("no repair service in this world");
            if (r.IsAnySimAssignedToLot(lot)) throw new McpException("a repairman is here already");
            if (lot.FindBrokenObject() == null)
            {
                foreach (GameObject g in lot.GetObjects<GameObject>())
                    if (g != null && !(g is Sim) && g.IsRepairable && g.Repairable != null && !g.InUse)
                    {
                        g.Repairable.BreakObject();
                        sFpzBroken = g;
                        if (lot.FindBrokenObject() != null) break;
                        FpzMend();
                    }
                if (sFpzBroken == null) throw new McpException("nothing at home that can break");
            }
            sFpzOrdered = true;
            r.MakeServiceRequest(lot, true, Sim.ActiveActor.ObjectId);
            FpzVoidFn check = (FpzVoidFn)Delegate.CreateDelegate(typeof(FpzVoidFn), r, typeof(Service).GetMethod("CheckForAssignment", kFpzAll));  // bind-ok: EA's concrete method
            for (int i = 0; i < 20 && !FpzOnTheWay(); i++) check();
            if (!FpzOnTheWay()) throw new McpException("the service sent no repairman (its pool may be empty)");
            if (r.IsServiceRequested(lot)) throw new McpException("the order is still open");
        }

        // Steps of the save test, and the first minute at home (tripedges-trip).
        static object FpzTrip(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "count"), what;
            if (op == "book") FpzVisit();
            else if (op == "kill") ForeignVisitorsSituation.ForceKillForeignVisitorsSituation();
            else if (op == "order") FpzOrder();
            else if (op == "home") return FpzAtHome();
            else if (op != "count") throw new McpException("tripedges_trip: op book|kill|order|home|count");
            int n = FpzVisits(out what);
            Household h = Household.ActiveHousehold;
            bool order = h != null && h.LotHome != null && Repairman.Instance != null && (Repairman.Instance.IsServiceRequested(h.LotHome) || Repairman.Instance.IsAnySimAssignedToLot(h.LotHome));
            string moods = "";
            if (h != null) foreach (Sim s in h.AllActors) foreach (BuffNames b in kFpzMoods) if (s.BuffManager != null && s.BuffManager.HasElement(b)) moods += (moods == "" ? "" : ",") + b;
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string k = "";
            for (int i = 0; c != null && c.Length > 115258 && i < 9; i++) k += (i == 0 ? "" : i % 3 == 0 ? " | " : "/") + c[115250 + i];
            r["line"] = "tripedges " + op + ": visits " + n + " (" + what + "), repairman ordered " + order + ", party moodlets " + (moods == "" ? "none" : moods) + "; counters party | visit | order: " + k;
            return r;
        }

        static readonly BuffNames[] kFpzMoods = { BuffNames.ThrewLameParty, BuffNames.ThrewAGreatParty, BuffNames.ThrewAnAmazingParty, BuffNames.ThrewAKillerParty, BuffNames.ThrewARagingParty };

        // SIMULATED, in one command: a party that is on when the trip ends. Our step before the way home, the end EA gives a party whose
        // host goes, the loss of the moodlet with the world, and our step in the first minute at home. Nobody travels.
        static object FpzAtHome()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115258) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            FpzHome();
            FpzUndo();
            Type fixes = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes");
            FpzVoidFn before = (FpzVoidFn)Delegate.CreateDelegate(typeof(FpzVoidFn), fixes.GetMethod("TpeEndParties", kFpzAll));  // bind-ok: our own static method
            FpzVoidFn after = (FpzVoidFn)Delegate.CreateDelegate(typeof(FpzVoidFn), fixes.GetMethod("TpeAtHome", kFpzAll));  // bind-ok: our own static method
            after();  // notes of an earlier test go
            Sim host = Sim.ActiveActor;
            if (FpzMood(host) != BuffNames.Undefined) throw new McpException("the host has a party moodlet already");
            bool on = ModOn("partytripend") == true;
            int[] was = (int[])c.Clone();
            try
            {
                FpzParty();
                sFpzParty.AddBonusPointsToPartyScore(200f);  // certainly a good party, so that a moodlet is due
                before();
                BuffNames due = FpzMood(host);
                if (on && due == BuffNames.Undefined) throw new McpException("EA gave no moodlet at the end of the party");
                if (!sFpzParty.SituationExited) sFpzParty.Exit();
                if (due != BuffNames.Undefined) host.BuffManager.RemoveElement(due);
                if (FpzMood(host) != BuffNames.Undefined) throw new McpException("the moodlet could not be taken away");
                after();
                BuffNames home = FpzMood(host);
                int would = c[115250] - was[115250], fixd = c[115251] - was[115251], err = c[115252] - was[115252];
                string verdict = err > 0 ? "NOBUG" : !on && would == 1 && fixd == 0 && home == BuffNames.Undefined ? "BROKEN" : on && would == 0 && fixd == 1 && home == due ? "FIXED" : "NOBUG";
                Dictionary<string, object> r = Util.Obj();
                r["line"] = "tripedges home (switch " + (on ? "on" : "off") + "): moodlet before the way home " + FpzName(due) + ", at home " + FpzName(home) + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
                return r;
            }
            finally
            {
                foreach (BuffNames b in kFpzMoods) if (host.BuffManager.HasElement(b)) host.BuffManager.RemoveElement(b);
                FpzUndo();
            }
        }

        static string FpzName(BuffNames b) { return b == BuffNames.Undefined ? "none" : b.ToString(); }

        static BuffNames FpzMood(Sim s)
        {
            foreach (BuffNames b in kFpzMoods) if (s.BuffManager.HasElement(b)) return b;
            return BuffNames.Undefined;
        }

        static object FpzRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpzSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpzUndo(); sFpzSet = true; FpzSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFpzSet; FpzUndo(); return r; }
            if (op == "both" && part == 1) return FpzBoth();
            if (!sFpzSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115258) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpzBase = (int[])c.Clone(); FpzTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFpzBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFpzWould[part];
            int would = c[ws] - sFpzBase[ws], fixd = c[ws + 1] - sFpzBase[ws + 1], err = c[ws + 2] - sFpzBase[ws + 2];
            bool bug;
            string detail = FpzRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpzSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFpzSwitch[part];
            switch (sw)
            {
                case "partytripend":
                {
                    FpzParty();
                    break;
                }
                case "foreignvisittrip":
                {
                    FpzVisit();
                    break;
                }
                case "svctravelreorder":
                {
                    FpzOrder();
                    break;
                }
            }
        }

        static void FpzTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFpzSwitch[part];
            switch (sw)
            {
                case "partytripend":
                {
                    MethodInfo m = Type.GetType("Ts3Fixes.Fixes, Ts3Fixes").GetMethod("TpeEndParties", kFpzAll);
                    ((FpzVoidFn)Delegate.CreateDelegate(typeof(FpzVoidFn), m))();  // bind-ok: our own static method
                    if (!sFpzParty.SituationExited) sFpzParty.Exit();  // what EA does when the host's body goes
                    break;
                }
                case "foreignvisittrip":
                {
                    ForeignVisitorsSituation.ForceKillForeignVisitorsSituation();
                    break;
                }
                case "svctravelreorder":
                {
                    Service.DestroyAllServiceSimsBeforeSwitchingWorlds();
                    break;
                }
            }
        }

        static string FpzRead(int part, out bool bug)
        {
            string what = null;
            bug = false;
            switch (kFpzSwitch[part])
            {
                case "partytripend":
                {
                    bug = !FpzResult();
                    what = "the party is over " + sFpzParty.SituationExited + ", got a result " + !bug;
                    break;
                }
                case "foreignvisittrip":
                {
                    string w;
                    int n = FpzVisits(out w);
                    bug = sFpzVisit.SituationExited || n == 0;
                    what = "booked visits " + n + " (" + w + ")";
                    break;
                }
                case "svctravelreorder":
                {
                    bool asked = Repairman.Instance.IsServiceRequested(FpzHome());
                    bug = !asked && !FpzOnTheWay();  // the trigger took every service Sim away: one on the way now is the answer to the new order
                    what = "repairman on the way " + FpzOnTheWay() + ", ordered " + asked;
                    break;
                }
            }
            return what;
        }

        static void FpzUndo()
        {
            if (sFpzParty != null && !sFpzParty.SituationExited) sFpzParty.Exit();
            if (sFpzVisit != null && !sFpzVisit.SituationExited) sFpzVisit.Exit();
            if (sFpzOrdered && Repairman.Instance != null) Repairman.Instance.ClearServiceForLot(FpzHome());
            FpzMend();
            sFpzParty = null; sFpzVisit = null; sFpzOrdered = false;
            sFpzSet = false; sFpzBase = null;
        }
    }
}
