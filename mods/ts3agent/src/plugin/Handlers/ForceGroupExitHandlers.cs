using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // groupexit_check: a measurement, no fix. Free NPCs begin a group activity by EA's own orders, it is broken one way, and up to
    // 60 Sim minutes later everybody who was in it is looked at. A line "groupexit <activity> <break>: OK|STUCK|setup: ..." per case.
    // "setup" = no verdict: the activity did not run with everybody on the lot, or a test Sim got a role, went to work or vanished.
    // STUCK is a lead to read EA's code for, not proof of a bug. Roles instead of names: A = host, leader or first player.
    // {op: start, activity, brk} starts a task and answers at once; {op: status} says done; {op: read} gives the line; {op: undo} stops and tidies up.
    public static partial class Handlers
    {
        static void RegisterForceGroupExit() { Dispatcher.Register("groupexit_check", FgexCheck); }

        const BindingFlags kFgexAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFgexSetupMin = 60f, kFgexWatchMin = 60f, kFgexLookMin = 5f, kFgexOrderMin = 10f, kFgexNewOrderMin = 30f, kFgexWorkH = 7f, kFgexLeaveH = 24f, kFgexFreeMin = 30f;  // Sim minutes; 60 and 10 are the task; 30 for the new order is our own number: EA waits up to 15 for Sims pushed off the exit side of a hot tub, then he still has to climb out's, the others our own
        // kFgexWorkH: a case is at most 4.5 hours long (a party), a group 3 hours, and EA ends a group 4 hours before work (kNumHoursBeforeWorkToLeaveGroup).
        const float kFgexBeginMin = 40f, kFgexHostMin = 160f, kFgexEndMin = 30f;  // our own: a case "begin" waits this long; a party whose host left is watched this long and has this long after EA's earliest end
        const int kFgexTries = 2, kFgexGives = 4;  // our own: failed beginnings after which an activity is skipped; endings of one order before the case gives up
        const int kFgexCaseMs = 360000;  // real time of one case without its tidying up
        static readonly string[] kFgexActs = { "group", "date", "foosball", "pool", "hottub", "dance", "firepit", "jam", "waterfight", "party", "chat" };
        static readonly string[] kFgexBreaks = { "begin", "cancel", "leavegroup", "reset", "leave", "remove", "leader" };

        // One case; everything it changes is in here, so tidying up needs nothing else.
        class FgexRun
        {
            public string Act, Brk, Line, Stage = "setup";
            public bool Stop, Done, Tidy;
            public int Start = System.Environment.TickCount, Need = 1;  // Need: with fewer Sims the activity cannot go on
            public Lot Place;
            public Sim Left;     // the Sim the break was done to
            public readonly List<Sim> Sims = new List<Sim>();
            public readonly List<Vector3> From = new List<Vector3>();
            public readonly List<GameObject> Things = new List<GameObject>();
            public readonly List<bool> Held = new List<bool>();  // autonomy is off, for the setup only
            public readonly List<Dictionary<CommodityKind, bool>> Froze = new List<Dictionary<CommodityKind, bool>>();
            public readonly List<Sim.WalkStyle> Walk = new List<Sim.WalkStyle>();
            public InteractionInstance[] Then;  // what each did when it was broken
            public GameObject[] Hand;
            public Situation Sit;
            public string How = "";              // what the break was, in words
            public InteractionInstance Cut, Home;  // the canceled order; the order to go home (or out)
            public bool HomeRan;
            public string Refused;               // EA does not allow this break: nothing was done
            public string Slow = "";             // who needed more than kFgexOrderMin for the new order
            public readonly List<FgexOrder> Orders = new List<FgexOrder>();
            public readonly List<string> Log = new List<string>();  // orders that ended by themselves, Sims put back on the lot
            public readonly List<SimDescription> Desc = new List<SimDescription>();
            public readonly List<FgexStep> Steps = new List<FgexStep>();
            public int Walkers, PutBack, Cleared;
            public bool Began, HomeDone, WasAway;  // the activity ran; the go-home order ended; he was off the lot after the break
            public string HomeEnd = "";          // where he was when it ended
            public Vector3 Spot, LeftAt;         // free ground of the case; where the break found the one who broke it
            public string Role(int i) { return ((char)('A' + i)).ToString(); }
        }
        class FgexOrder { public Sim Who; public InteractionDefinition Def; public IGameObject Target; public InteractionInstance Now; public int Times; }
        // What the last look saw of a Sim, to tell one who walks on from one who hangs.
        class FgexStep { public string Last = "never seen"; public InteractionInstance Cur; public Vector3 Goal, At; public float Dist; public bool Nearer; }
        class FgexSetup : Exception { public FgexSetup(string m) : base(m) { } }
        static FgexRun sFgexNow;
        static readonly List<ulong> sFgexUsed = new List<ulong>(), sFgexBad = new List<ulong>();  // used before (taken again when no other is free); not free after a case (never taken again)
        static readonly Dictionary<string, int> sFgexFails = new Dictionary<string, int>();  // failed beginnings per activity; -1 = it did begin
        static readonly Dictionary<string, string> sFgexWhyNot = new Dictionary<string, string>();

        static object FgexCheck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "status");
            Dictionary<string, object> r = Util.Obj();
            if (op == "start")
            {
                string act = a.Str("activity", ""), brk = a.Str("brk", "");
                if (Array.IndexOf(kFgexActs, act) < 0 || Array.IndexOf(kFgexBreaks, brk) < 0) throw new McpException("groupexit_check: activity " + string.Join("|", kFgexActs) + ", brk " + string.Join("|", kFgexBreaks));
                FgexStop();
                FgexRun run = new FgexRun();
                run.Act = act; run.Brk = brk;
                sFgexNow = run;
                Simulator.AddObject(new OneShotFunctionTask(delegate { FgexTask(run); }));
                r["started"] = act + " " + brk;
                return r;
            }
            if (op == "undo") { r["undone"] = sFgexNow != null; FgexStop(); sFgexNow = null; sFgexFails.Clear(); sFgexWhyNot.Clear(); return r; }
            FgexRun now = sFgexNow;
            if (now == null) throw new McpException("groupexit_check: no case started");
            r["done"] = now.Done;
            r["stage"] = now.Act + " " + now.Brk + ": " + now.Stage;
            if (op == "read") r["line"] = "groupexit " + now.Act + " " + now.Brk + ": " + (now.Done ? now.Line : "setup: not finished, stopped at " + now.Stage);
            else if (op != "status") throw new McpException("groupexit_check: op start|status|read|undo");
            return r;
        }

        static void FgexStop()
        {
            FgexRun old = sFgexNow;
            if (old == null) return;
            old.Stop = true;
            FgexTidy(old);
        }

        static void FgexTask(FgexRun r)
        {
            int fails = sFgexFails.ContainsKey(r.Act) ? sFgexFails[r.Act] : 0;
            if (r.Brk == "begin" && fails < 0) { r.Line = "OK | it began in the try before"; r.Done = true; return; }
            if (fails >= kFgexTries) { r.Line = "setup: skipped, the activity did not begin " + fails + " times, last: " + sFgexWhyNot[r.Act] + " (no verdict)"; r.Done = true; return; }
            try { r.Line = FgexCase(r); }
            catch (FgexSetup e)
            {
                r.Line = "setup: " + e.Message + " (no verdict)";
                if (!r.Began && !r.Stop && fails >= 0) { sFgexFails[r.Act] = fails + 1; sFgexWhyNot[r.Act] = e.Message.Length > 300 ? e.Message.Substring(0, 300) + "..." : e.Message; }
            }
            catch (Exception e) { r.Line = "setup: error during " + r.Stage + ": " + e.GetType().Name + " " + e.Message + " (no verdict)"; }
            r.Stage = "tidying up";
            FgexTidy(r);
            string held = r.Stop ? "" : FgexFree(r);
            if (held.Length > 0) r.Line = "STUCK: not free after the tidying up: " + held + " | the case itself: " + r.Line;
            r.Done = true;
        }

        static bool FgexGoes(Sim s) { InteractionInstance i = s.CurrentInteraction; return i is GoHome || i is Sim.GoToVirtualHome || i is GoToCommunityLot; }

        // Before anything is reset: everybody still on the lot is sent home by EA's own order and has to leave or be walking there.
        static void FgexFarewell(FgexRun r, List<string> bad)
        {
            r.Stage = "sending everybody home";
            HouseParty p = r.Sit as HouseParty;
            bool party = p != null && Situation.sAllSituations.Contains(p);
            List<int> open = new List<int>();
            for (int i = 0; i < r.Sims.Count; i++)
            {
                Sim s = r.Sims[i];
                if (!FgexOk(s) || !FgexHere(r, s) || s.LotHome == r.Place) continue;  // a host is at home already
                open.Add(i);
                if (FgexGoes(s)) continue;
                if (party && p.Guests.Contains(s)) p.MakeGuestGoHome(s);
                else if (!Sim.MakeSimGoHome(s, false, new InteractionPriority(InteractionPriorityLevel.High))) bad.Add(FgexRole(r, s) + " does not take the order to go home after the case");
            }
            DateAndTime t0 = SimClock.CurrentTime();
            while (open.Count > 0)
            {
                FgexPause(r);
                for (int k = open.Count - 1; k >= 0; k--)
                {
                    Sim s = r.Sims[open[k]];
                    if (!FgexOk(s) || !FgexHere(r, s) || (FgexGoes(s) && s.IsRouting)) open.RemoveAt(k);
                }
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) > kFgexFreeMin) break;
            }
            foreach (int i in open)
            {
                sFgexBad.Add(r.Desc[i].SimDescriptionId);
                bad.Add(FgexRole(r, r.Sims[i]) + " is not free: told to go home, " + (int)kFgexFreeMin + " Sim minutes later still on the lot, " + FgexTell(r, i, true));
            }
        }

        // What still holds a guest after the tidying up; null = he can be used again.
        static string FgexHeld(FgexRun r, int i)
        {
            Sim s = r.Sims[i];
            if (!FgexOk(s)) return null;
            if (r.Held[i]) return "his autonomy is still off";
            if (r.Sit != null && s.Autonomy.SituationComponent.Situations.Contains(r.Sit)) return "still in the " + FgexName(r.Sit) + " of the case";
            GameObject box = s.Posture == null ? null : s.Posture.Container as GameObject, aim = s.CurrentInteraction == null ? null : s.CurrentInteraction.Target as GameObject;
            if (box != null && box.HasBeenDestroyed) return "in posture " + FgexName(s.Posture) + " of an object that is gone";
            if (aim != null && aim.HasBeenDestroyed) return "in the order " + FgexName(s.CurrentInteraction) + " on an object that is gone";
            if (r.Place != null && FgexHere(r, s) && s.LotHome != r.Place && !FgexGoes(s)) return "still on the lot and not on his way home, order " + FgexName(s.CurrentInteraction);
            return null;
        }

        static string FgexFree(FgexRun r)
        {
            DateAndTime t0 = SimClock.CurrentTime();
            int real = System.Environment.TickCount;
            string t;
            for (;;)
            {
                Simulator.Sleep(10u);
                t = "";
                List<ulong> who = new List<ulong>();
                for (int i = 0; i < r.Sims.Count; i++)
                {
                    string h = FgexHeld(r, i);
                    if (h == null) continue;
                    t += (t.Length == 0 ? "" : ", ") + FgexRole(r, r.Sims[i]) + " " + h;
                    who.Add(r.Desc[i].SimDescriptionId);
                }
                if (t.Length == 0 || r.Stop) return "";
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) <= kFgexOrderMin && System.Environment.TickCount - real < 60000) continue;
                sFgexBad.AddRange(who);
                return t;
            }
        }

        static string FgexCase(FgexRun r)
        {
            FgexBegin(r);
            r.Stage = "waiting for the activity";
            DateAndTime t0 = SimClock.CurrentTime(), since = t0;
            bool ran = false;
            for (;;)  // it has to run for a whole Sim minute with everybody on the lot
            {
                bool runs = FgexRuns(r);
                if (runs && !ran) since = SimClock.CurrentTime();
                ran = runs;
                if (runs && SimClock.ElapsedTime(TimeUnit.Minutes, since) >= 1f) break;
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) > (r.Brk == "begin" ? kFgexBeginMin : kFgexSetupMin)) throw new FgexSetup("the activity did not run with everybody on the lot; " + FgexAll(r, true) + FgexLog(r));
                if (!runs) FgexKeep(r);
                FgexPause(r);
            }
            r.Began = true;
            sFgexFails[r.Act] = -1;
            if (r.Brk == "begin") return "OK | it began after " + (int)SimClock.ElapsedTime(TimeUnit.Minutes, t0) + " Sim minutes: " + FgexAll(r, false) + FgexLog(r);
            foreach (Sim s in r.Sims)
            {
                string busy = FgexBusy(s);
                if (busy != null) throw new FgexSetup(FgexRole(r, s) + " " + busy + " before the break");
                s.Motives.MaxEverything();
            }
            FgexBreak(r);
            if (r.Refused != null)
            {
                List<string> late = new List<string>();
                string all = FgexAll(r, false);
                try { FgexFarewell(r, late); }
                catch (FgexSetup e) { all += "; sending everybody home was not finished: " + e.Message; }
                return (late.Count == 0 ? "OK" : "STUCK: " + string.Join("; ", late.ToArray())) + " | " + r.Refused + " | " + all + FgexLog(r);
            }
            r.Stage = "watching";
            t0 = SimClock.CurrentTime();
            Dictionary<string, string> last = null, now = null;
            float next = kFgexLookMin, past = 0f;
            float watch = r.Act == "party" && r.Brk == "leader" ? kFgexHostMin : kFgexWatchMin;  // EA ends a party no earlier than two hours after its start
            while (past < watch)
            {
                FgexPause(r);
                past = SimClock.ElapsedTime(TimeUnit.Minutes, t0);
                if (past < next) continue;
                next = past + kFgexLookMin;
                last = now;
                now = FgexLook(r);
                if (past >= 15f && last != null && last.Count == 0 && now.Count == 0 && r.Walkers == 0 && !FgexHostless(r)) break;  // twice clean: nothing left to wait for
            }
            List<string> bad = new List<string>();
            if (now != null && last != null) foreach (KeyValuePair<string, string> k in now) if (last.ContainsKey(k.Key)) bad.Add(k.Value);  // only what lasts from one look to the next
            string state = FgexAll(r, bad.Count > 0);
            r.Stage = "a new order for each";
            int before = bad.Count;
            try { FgexOrders(r, bad); }
            catch (FgexSetup e) { state += "; the test with a new order was not finished: " + e.Message; }
            if (before == 0 && bad.Count > 0) state += "; after the new order: " + FgexAll(r, true);
            try { FgexFarewell(r, bad); }
            catch (FgexSetup e) { state += "; sending everybody home was not finished: " + e.Message; }
            return (bad.Count == 0 ? "OK" : "STUCK: " + string.Join("; ", bad.ToArray())) + " | " + r.How + " | after " + (int)past + " Sim minutes: " + state + r.Slow + FgexLog(r) + (bad.Count == 0 ? "" : " (a lead, not proof)");
        }

        static string FgexLog(FgexRun r) { return (r.Cleared == 0 ? "" : "; other orders taken out: " + r.Cleared) + (r.Log.Count == 0 ? "" : "; before the break: " + string.Join(", ", r.Log.ToArray())); }

        // The party still runs, its host is off the lot and guests are in it.
        static bool FgexHostless(FgexRun r)
        {
            HouseParty p = r.Sit as HouseParty;
            return p != null && Situation.sAllSituations.Contains(p) && p.Guests.Count > 0 && (!FgexOk(p.Host) || !FgexHere(r, p.Host));
        }

        // On the lot of the case by where he stands. EA's LotCurrent can lag behind after a move by script (docs/253), so it is no proof.
        static bool FgexHere(FgexRun r, Sim s) { return s.InWorld && LotManager.GetLotAtPoint(s.Position) == r.Place; }

        // How many places at the object he can walk to: what a RouteFailed means.
        static string FgexReach(Sim s, IGameObject o)
        {
            if (o == null || o is Sim) return "";
            Slot[] slots = Slots.GetRoutingSlotNames(o.ObjectId);
            if (slots == null || slots.Length == 0) return "";
            int ok = 0;
            string why = "";
            foreach (Slot k in slots)
            {
                Route w = s.CreateRoute();
                w.DoRouteFail = false;
                RoutePlanResult p = w.PlanToSlot(o, k);
                if (p.Succeeded()) ok++; else why = " " + p.mType;
            }
            return ", he can walk to " + ok + " of " + slots.Length + " places at it" + (ok == slots.Length ? "" : "," + why);
        }

        // Before the activity runs nothing else may: orders of the Sims' own (reactions, reading, going home) are taken out.
        static void FgexClear(FgexRun r)
        {
            if (r.Act == "party") return;  // the party gives such orders itself
            foreach (Sim s in r.Sims)
                if (!FgexIn(r, s))
                    foreach (InteractionInstance i in new List<InteractionInstance>(s.InteractionQueue.InteractionList))
                    {
                        if (i == null || i is Terrain.TeleportMeHere || i.CancelledReason != ExitReason.None) continue;
                        bool ours = false;
                        foreach (FgexOrder o in r.Orders) if (o.Now == i || i.Target == o.Target || i.LinkedInteractionInstance == o.Now) ours = true;
                        InteractionPriorityLevel lv = i.GetPriority().Level;
                        if (ours || !(i is GoHome || lv == InteractionPriorityLevel.Autonomous || lv == InteractionPriorityLevel.NonCriticalNPCBehavior)) continue;
                        r.Cleared++;
                        s.InteractionQueue.CancelInteraction(i.Id, ExitReason.CanceledByScript);
                    }
        }

        // Before the break only: an order that ended by itself is given again, a Sim who stands idle off the lot is put back.
        static void FgexKeep(FgexRun r)
        {
            FgexClear(r);
            foreach (FgexOrder o in r.Orders)
            {
                if (FgexIn(r, o.Who) || o.Who.InteractionQueue.HasInteraction(o.Now) || o.Who.InteractionQueue.Count > 0) continue;
                r.Log.Add(FgexRole(r, o.Who) + "'s order " + FgexName(o.Now) + " ended by itself (canceled " + o.Now.CancelledReason + ", exit " + o.Who.ExitReason + FgexReach(o.Who, o.Target) + ")");
                if (++o.Times >= kFgexGives) throw new FgexSetup("the activity did not begin, an order ended by itself " + kFgexGives + " times; " + FgexAll(r, true) + FgexLog(r));
                FgexStand(r, o.Who, ++r.PutBack);  // from another side
                o.Now = FgexAdd(r, o.Who, o.Def, o.Target);
            }
            foreach (Sim s in r.Sims)
                if (!FgexHere(r, s) && s.InteractionQueue.Count == 0 && r.PutBack < 8)
                {
                    r.Log.Add(FgexRole(r, s) + " stood off the lot and was put back");
                    FgexStand(r, s, ++r.PutBack);
                }
        }

        // One short wait; ends the case when it was stopped or took too long in real time.
        static void FgexPause(FgexRun r)
        {
            Simulator.Sleep(10u);
            if (r.Stop) throw new FgexSetup("stopped during " + r.Stage);
            if (System.Environment.TickCount - r.Start > kFgexCaseMs) throw new FgexSetup("the time limit of the case came during " + r.Stage + "; " + FgexAll(r, true) + FgexLog(r));
            FgexGuard(r);
        }

        // Something from outside that takes a test Sim away ends the case without a verdict.
        static void FgexGuard(FgexRun r)
        {
            for (int i = 0; i < r.Sims.Count; i++)
            {
                Sim s = r.Sims[i];
                if (!FgexOk(s))
                {
                    if (s == r.Left && (r.Brk == "leave" || r.Brk == "leader")) continue;  // he was sent away
                    Sim body = r.Desc[i] == null ? null : r.Desc[i].CreatedSim;
                    throw new FgexSetup(FgexRole(r, s) + " vanished during " + r.Stage + " (" + (s == null ? "null" : s.HasBeenDestroyed ? "destroyed" : "without a description") + "), last seen: " + r.Steps[i].Last + "; his person " + (r.Desc[i] == null || !r.Desc[i].IsValidDescription ? "is gone too" : body != null && body != s ? "has a new body" : "lives on without a body") + (r.How.Length == 0 ? "" : "; " + r.How));
                }
                InteractionInstance cur = s.CurrentInteraction;
                r.Steps[i].Last = "order " + FgexName(cur) + (FgexHere(r, s) ? " on the lot" : " off the lot");
                if (s.SimDescription.AssignedRole != null) throw new FgexSetup(FgexRole(r, s) + " was given the role " + s.SimDescription.AssignedRole.Type + " during " + r.Stage);
                if (cur is Sims3.Gameplay.Careers.ICountsAsWorking) throw new FgexSetup(FgexRole(r, s) + " went to work during " + r.Stage);
            }
            if (r.Left == null || !FgexOk(r.Left) || (r.Brk != "leave" && r.Brk != "leader")) return;
            if (r.Home == null)
                foreach (InteractionInstance i in r.Left.InteractionQueue.InteractionList)
                    if (i is GoHome || i is Sim.GoToVirtualHome || i is GoToCommunityLot) { r.Home = i; break; }
            if (!FgexHere(r, r.Left)) r.WasAway = true;
            if (r.Home == null || r.HomeDone) return;
            if (r.Left.CurrentInteraction == r.Home) { r.HomeRan = true; return; }
            if (!r.HomeRan || r.Left.InteractionQueue.HasInteraction(r.Home)) return;
            r.HomeDone = true;
            r.HomeEnd = ", it ended " + (FgexHere(r, r.Left) ? "on the lot of the case" : LotManager.GetLotAtPoint(r.Left.Position) == r.Left.LotHome ? "at his home" : "on the way") + ", " + (int)(r.Left.Position - r.LeftAt).Length() + " m from where he began, exit " + r.Left.ExitReason;
        }

        // Where the order to go home is: waiting, running, done or lost.
        static string FgexHome(FgexRun r)
        {
            if (r.Home == null) return "no go-home order was seen in his queue";
            string n = "go-home order " + FgexName(r.Home);
            if (r.Left.CurrentInteraction == r.Home) return n + " runs";
            int at = 0;
            foreach (InteractionInstance i in r.Left.InteractionQueue.InteractionList) { if (i == r.Home) return n + " waits as number " + (at + 1) + " behind " + FgexName(r.Left.CurrentInteraction); at++; }
            return n + (r.HomeRan ? " ran and ended" + r.HomeEnd : " is gone from the queue and was never seen running") + " (canceled " + r.Home.CancelledReason + ")";
        }

        static bool FgexOk(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null; }

        static string FgexName(object o)
        {
            if (o == null) return "none";
            Type t = o.GetType();
            return t.DeclaringType == null ? t.Name : t.DeclaringType.Name + "." + t.Name;
        }

        static string FgexRole(FgexRun r, Sim s) { int i = r.Sims.IndexOf(s); return i < 0 ? "another Sim" : ((char)('A' + i)) + (s == r.Left ? " (the one who broke it)" : ""); }

        static string FgexAll(FgexRun r, bool full)
        {
            string t = "";
            for (int i = 0; i < r.Sims.Count; i++) t += (i == 0 ? "" : ", ") + FgexTell(r, i, full);
            return t;
        }

        static string FgexTell(FgexRun r, int i, bool full)
        {
            Sim s = r.Sims[i];
            if (!FgexOk(s)) return FgexRole(r, s) + " gone";
            string t = FgexRole(r, s) + " order " + FgexName(s.CurrentInteraction) + " posture " + FgexName(s.Posture) + (r.Place == null ? "" : (FgexHere(r, s) ? "" : " off the lot") + (FgexHere(r, s) == (s.LotCurrent == r.Place) ? "" : " (EA's LotCurrent says otherwise)"));
            FgexStep st = r.Steps[i];
            if (s.IsRouting || st.Nearer) t += " walking, " + (int)st.Dist + " m to go at the last look" + (st.Nearer ? " and getting nearer" : "");
            bool away = s == r.Left && (r.Brk == "leave" || r.Brk == "leader");
            if (!full) return t + (away ? " (" + FgexHome(r) + ")" : "");
            string q = "";
            foreach (InteractionInstance k in s.InteractionQueue.InteractionList)
                q += (q.Length == 0 ? "" : " > ") + FgexName(k) + " " + k.GetPriority().Level + (k.CancelledReason == ExitReason.None ? "" : " canceled " + k.CancelledReason);
            t += " {queue: " + (q.Length == 0 ? "empty" : q) + "; exit " + s.ExitReason;
            if (away) t += "; " + FgexHome(r);
            if (s.SimDescription.AssignedRole != null) t += "; role " + s.SimDescription.AssignedRole.Type + (s.SimDescription.HasActiveRole ? " active" : "");
            List<CommodityKind> cold = FgexCold(r, i);
            if (cold.Count > 0) t += "; frozen needs " + FgexKinds(cold) + ", held by " + (FgexHolder(s, cold) ?? "nobody found; " + FgexAround(s));
            return t + "}";
        }

        // Needs that do not fall now and did before the case.
        static List<CommodityKind> FgexCold(FgexRun r, int i)
        {
            List<CommodityKind> l = new List<CommodityKind>();
            if (i < r.Froze.Count) foreach (Motive m in r.Sims[i].Motives.AllMotives) if (!m.HasDecay && !r.Froze[i].ContainsKey(m.Commodity)) l.Add(m.Commodity);
            return l;
        }

        static string FgexKinds(List<CommodityKind> l) { string t = ""; foreach (CommodityKind k in l) t += (t.Length == 0 ? "" : ",") + k; return t; }

        // Who rightly holds these needs still, from the places in EA's code that freeze them; null = nobody known.
        static string FgexHolder(Sim s, List<CommodityKind> cold)
        {
            if (s.SimDescription.HasActiveRole) return "the role " + s.SimDescription.AssignedRole.Type;
            InteractionInstance cur = s.CurrentInteraction;
            bool one = cold.Count == 1;
            if (one && cold[0] == CommodityKind.Fun && (cur is SocialInteractionA || cur is SocialInteractionB)) return "his order " + FgexName(cur);
            if (one && cold[0] == CommodityKind.Hygiene && FgexName(s.Posture).IndexOf("Swimming") >= 0) return "the posture " + FgexName(s.Posture);
            if (cur != null && cur.Target is RabbitHole) return "his order " + FgexName(cur) + " in a building";
            Sims3.Gameplay.Autonomy.MetaAutonomyTuning venue = s.LotCurrent == null || s.IsSelectable ? null : MetaAutonomyManager.GetTuning(s.LotCurrent.GetMetaAutonomyVenueType());
            bool locked = venue != null && venue.HasSpecialMotiveLockForNpcs;  // Sim.FreezeVenueSpecificMotivesForNpcs, given back when he leaves the venue
            foreach (CommodityKind k in cold) if (Array.IndexOf(MetaAutonomyManager.kMotiveLockForNpcAtVenuesMotives, k) < 0) locked = false;
            if (locked) return "the venue he is on (EA's lock for NPCs)";
            foreach (BuffInstance b in s.BuffManager.Buffs)
            {
                string n = b.Guid.ToString();
                if (n == "FrozenSolid" || n == "HeartOfGold" || (n == "Stuffed" && one && cold[0] == CommodityKind.Hunger)) return "the moodlet " + n;
            }
            return null;
        }

        static string FgexAround(Sim s)
        {
            string t = "";
            foreach (BuffInstance b in s.BuffManager.Buffs) t += (t.Length == 0 ? "moodlets " : ",") + b.Guid;
            string u = "";
            foreach (Situation x in s.Autonomy.SituationComponent.Situations) u += (u.Length == 0 ? " situations " : ",") + FgexName(x);
            return t + u;
        }

        // Job, role or school that can call him away during the case; null = none.
        static string FgexBusy(Sim s)
        {
            SimDescription d = s.SimDescription;
            if (d.AssignedRole != null) return "has a role";
            if (d.CareerManager != null && d.CareerManager.School != null) return "goes to school";
            Sims3.Gameplay.Careers.Occupation job = d.Occupation;
            if (job == null) return null;
            if (d.OccupationAsAcademicCareer != null) return "goes to university";
            if (job.IsAtWork || job.HoursUntilWork <= kFgexWorkH) return "works within " + (int)kFgexWorkH + " hours";
            return null;
        }

        // Null = he can be taken; "" = never a candidate; otherwise what keeps him busy.
        static string FgexNot(Sim s)
        {
            if (!(FgexOk(s) && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsVampire && !s.SimDescription.IsGhost
                && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsFrankenstein && !s.SimDescription.IsImaginaryFriend && s.Service == null
                && s.Household != null && !s.Household.IsServiceNpcHousehold && s.LotHome != null && !s.HasTrait(TraitNames.Hydrophobic) && !s.HasTrait(TraitNames.Loner))) return "";
            string busy = FgexBusy(s);
            if (busy != null) return busy;
            if (s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Parent != null) return "on the way";
            if (s.IsSleeping) return "asleep";
            if (s.CurrentInteraction is GoInsideAtStart) return "goes inside at the start";
            if (s.CurrentInteraction is Sims3.Gameplay.Careers.ICountsAsWorking) return "at work";
            if (sFgexBad.Contains(s.SimDescription.SimDescriptionId)) return "not free after an earlier case";
            if (GroupingSituation.DoesGroupingSituationExistForFamily(s)) return "a housemate leads a group";  // EA then refuses a group of his own
            if (s.GetSituationOfType<GroupingSituation>() != null || Party.IsInvolvedInAnyTypeOfParty(s)) return "in a group or party";
            return null;
        }

        // Free NPCs of different households with a home. First those not used before who have a job later on (EA gives roles only to
        // the jobless) and are at home, then the others.
        static void FgexPick(FgexRun r, int n)
        {
            Dictionary<string, int> no = new Dictionary<string, int>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())  // EA's own unpaid leave: nobody in town leaves for work in the next day, and all keep their jobs
                if (FgexOk(s) && s.IsHuman && !s.IsSelectable && s.Occupation != null && s.SimDescription.OccupationAsAcademicCareer == null && !s.Occupation.IsAtWork && s.Occupation.HoursUntilWork <= kFgexLeaveH) s.Occupation.TakeUnpaidTimeOff(2, 0);  // not EnsureVacationDays: it never ends for a doctor or police officer on call
            for (int turn = 0; turn < 4 && r.Sims.Count < n; turn++)
            {
                if (turn == 3) sFgexUsed.Clear();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (r.Sims.Count >= n) break;
                    string why = FgexNot(s);
                    if (turn == 0 && !string.IsNullOrEmpty(why)) no[why] = (no.ContainsKey(why) ? no[why] : 0) + 1;
                    if (why != null || sFgexUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    if ((turn == 0 && s.SimDescription.Occupation == null) || (turn < 2 && s.LotCurrent != s.LotHome)) continue;
                    bool same = false;
                    foreach (Sim o in r.Sims) if (o.Household == s.Household) same = true;
                    if (same) continue;
                    r.Desc.Add(s.SimDescription);
                    r.Steps.Add(new FgexStep());
                    r.From.Add(s.Position);
                    r.Held.Add(true);
                    r.Sims.Add(s);
                    s.Autonomy.IncrementAutonomyDisabled();
                    sFgexUsed.Add(s.SimDescription.SimDescriptionId);
                }
            }
            if (r.Sims.Count >= n) return;
            string t = "";
            foreach (KeyValuePair<string, int> k in no) t += (t.Length == 0 ? "" : ", ") + k.Value + " " + k.Key;
            throw new FgexSetup("only " + r.Sims.Count + " of " + n + " free NPCs with a home in town; refused: " + (t.Length == 0 ? "none" : t));
        }

        // Always on the lot of the case: the spot asked for, then others spread over the lot.
        static void FgexPut(FgexRun r, GameObject g, Vector3 near)
        {
            Vector3 mid = r.Place.GetCenterPosition();
            for (int i = -1; i < 13; i++)
            {
                Vector3 from = near;
                if (i >= 0)
                {
                    Vector3 c = r.Place.Corners[i % 4];
                    float part = i < 4 ? 0.3f : i < 8 ? 0.6f : 0.85f;
                    from = i == 12 ? mid : new Vector3(mid.x + (c.x - mid.x) * part, 0f, mid.z + (c.z - mid.z) * part);
                    from.y = World.GetTerrainHeight(from.x, from.z);
                }
                Vector3 at, to;
                if (!World.FindGoodLocation(g.ObjectId, new World.FindGoodLocationParams(from), out at, out to) || LotManager.GetLotAtPoint(at) != r.Place) continue;
                g.SetPosition(at);
                g.SetForward(to);
                if (!g.InWorld) g.AddToWorld();  // CreateObjectOutOfWorld leaves it outside, without its footprint
                return;
            }
            throw new FgexSetup("no room on the lot for " + FgexName(g));
        }

        // A real one from the catalogue (it needs its slots), on the lot of the case.
        static T FgexBuy<T>(FgexRun r, Vector3 near, params string[] hints) where T : GameObject
        {
            foreach (string hint in hints)
                foreach (BuildBuyProduct p in Catalog())
                {
                    if (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().Replace(" ", "").IndexOf(hint) < 0) continue;
                    GameObject o = null;
                    try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                    if (o == null) continue;
                    if (!(o is T)) { o.Destroy(); continue; }
                    r.Things.Add(o);
                    FgexPut(r, o, near);
                    if (o.LotCurrent != r.Place) { FgexPause(r); if (o.LotCurrent != r.Place) throw new FgexSetup(FgexName(o) + " does not stand on the lot"); }
                    return (T)o;
                }
            throw new FgexSetup("no " + typeof(T).Name + " in the catalogue (pack missing?)");
        }

        // Free ground: a square of (2 * half + 1) grid points, 2 m apart, all outside, level and empty by EA's own search; the one nearest to `near`.
        static bool FgexGround(FgexRun r, Lot l, Sim probe, Vector3 near, int half, out Vector3 spot)
        {
            spot = Vector3.Invalid;
            if (l == null || l.Corners == null) return false;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            for (int i = 0; i < 4; i++) { Vector3 c = l.Corners[i]; x0 = Math.Min(x0, c.x); x1 = Math.Max(x1, c.x); z0 = Math.Min(z0, c.z); z1 = Math.Max(z1, c.z); }
            int nx = Math.Min(40, (int)((x1 - x0) / 2f)), nz = Math.Min(40, (int)((z1 - z0) / 2f));
            float[,] h = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++)
            {
                for (int k = 0; k <= nz; k++)
                {
                    Vector3 p = new Vector3(x0 + 1f + i * 2f, 0f, z0 + 1f + k * 2f), at, to;
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    h[i, k] = float.NaN;
                    if (LotManager.GetLotAtPoint(p) != l || !World.IsPositionOutside(p) || (World.GetTerrainType(p) & (TerrainType.WorldSea | TerrainType.WorldPond | TerrainType.LotPool | TerrainType.LotPond)) != 0) continue;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(p, FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement);
                    f.MaximumSearchRadius = 1f;
                    if (World.FindGoodLocation(probe.ObjectId, f, out at, out to) && Math.Abs(at.x - p.x) < 0.8f && Math.Abs(at.z - p.z) < 0.8f && Math.Abs(at.y - p.y) < 0.5f) h[i, k] = p.y;
                }
                if (i % 4 == 3) FgexPause(r);
            }
            float best = float.MaxValue;
            for (int i = half; i <= nx - half; i++)
                for (int k = half; k <= nz - half; k++)
                {
                    bool free = true;
                    for (int u = i - half; u <= i + half && free; u++) for (int v = k - half; v <= k + half && free; v++) free = Math.Abs(h[u, v] - h[i, k]) < 0.3f;  // false for NaN
                    Vector3 p = new Vector3(x0 + 1f + i * 2f, h[i, k], z0 + 1f + k * 2f);
                    float d = (p.x - near.x) * (p.x - near.x) + (p.z - near.z) * (p.z - near.z);
                    if (free && d < best) { best = d; spot = p; }
                }
            return best < float.MaxValue;
        }

        static void FgexOpen(FgexRun r, Lot l)
        {
            Sims3.Gameplay.Core.Camera.FocusOnLot(l.LotId, 0f);  // in view, so it is loaded in full
            l.EnsureLotObjects();
            for (int k = 0; k < 3; k++) FgexPause(r);
        }

        static ulong sFgexLotId;
        static Vector3 sFgexSpot;

        // A community lot with room: parks and beaches first, big ones before small ones, at most 8; the played household's home last.
        static void FgexFindLot(FgexRun r)
        {
            Lot had = LotManager.GetLot(sFgexLotId);
            if (had != null && LotManager.GetLotAtPoint(sFgexSpot) == had) { r.Place = had; r.Spot = sFgexSpot; FgexOpen(r, had); return; }
            List<KeyValuePair<float, Lot>> all = new List<KeyValuePair<float, Lot>>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.Corners == null || l.IsDivingLot) continue;
                CommercialLotSubType k = l.CommercialLotSubType;
                bool park = k == CommercialLotSubType.kBigPark || k == CommercialLotSubType.kSmallPark || k == CommercialLotSubType.kBeach;
                all.Add(new KeyValuePair<float, Lot>((park ? 100000f : 0f) + (l.Corners[2] - l.Corners[0]).LengthSqr() - 2f * l.GetObjects<GameObject>().Length, l));
            }
            all.Sort(delegate(KeyValuePair<float, Lot> a, KeyValuePair<float, Lot> b) { return b.Key.CompareTo(a.Key); });
            if (all.Count > 8) all.RemoveRange(8, all.Count - 8);
            if (Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null) all.Add(new KeyValuePair<float, Lot>(0f, Household.ActiveHousehold.LotHome));
            for (int half = 3; half >= 2; half--)  // 12 m of free ground, else 8 m
                foreach (KeyValuePair<float, Lot> c in all)
                {
                    r.Stage = "looking for free ground";
                    FgexOpen(r, c.Value);
                    if (!FgexGround(r, c.Value, r.Sims[0], c.Value.GetCenterPosition(), half, out r.Spot)) continue;
                    r.Place = c.Value; sFgexLotId = c.Value.LotId; sFgexSpot = r.Spot;
                    return;
                }
            throw new FgexSetup("no free ground of 8 m on " + all.Count + " lots");
        }

        // The host is the first of the three with free ground at home (many live in flats).
        static void FgexFindHost(FgexRun r)
        {
            for (int i = 0; i < r.Sims.Count; i++)
            {
                r.Stage = "looking for a host with free ground";
                Lot l = r.Sims[i].LotHome;
                FgexOpen(r, l);
                if (!FgexGround(r, l, r.Sims[i], l.EntryPoint(), 1, out r.Spot)) continue;
                r.Place = l;
                if (i == 0) return;
                FgexSwap(r.Sims, i); FgexSwap(r.Desc, i); FgexSwap(r.Steps, i); FgexSwap(r.From, i); FgexSwap(r.Held, i);
                return;
            }
            throw new FgexSetup("none of the " + r.Sims.Count + " has free ground of 4 m at home");
        }

        static void FgexSwap<T>(List<T> l, int i) { T x = l[0]; l[0] = l[i]; l[i] = x; }

        // Beside the free ground, facing it, by EA's own teleport; `turn` picks the side.
        static void FgexStand(FgexRun r, Sim s, int turn)
        {
            float far = r.Act == "party" ? 1.5f : r.Things.Count > 0 || r.Act == "foosball" || r.Act == "pool" || r.Act == "hottub" ? 4f : 1.5f;  // our own
            double w = (r.Sims.IndexOf(s) + turn * 0.37) * 2.0 * Math.PI / r.Sims.Count;
            Vector3 p = new Vector3(r.Spot.x + far * (float)Math.Cos(w), 0f, r.Spot.z + far * (float)Math.Sin(w)), at, to;
            p.y = World.GetTerrainHeight(p.x, p.z);
            if (!World.FindGoodLocation(s.ObjectId, new World.FindGoodLocationParams(p), out at, out to) || LotManager.GetLotAtPoint(at) != r.Place) at = r.Spot;
            for (int k = 0; k < 2; k++)
            {
                // a talk somebody else began with him goes on without looking at his queue: it ends first, the second time by a reset
                if (s.CurrentInteraction != null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (k > 0) s.SetObjectToReset();
                    for (int n = 0; n < 30 && s.CurrentInteraction != null; n++) FgexPause(r);
                }
                TerrainInteraction tp = new Terrain.TeleportMeHere.Definition(false).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as TerrainInteraction;
                typeof(TerrainInteraction).GetField("Destination", kFgexAll).SetValue(tp, at);
                if (!s.InteractionQueue.Add(tp)) throw new FgexSetup(FgexRole(r, s) + " did not take EA's teleport" + FgexWhy(tp, s));
                for (int n = 0; n < 30 && s.InteractionQueue.HasInteraction(tp); n++) FgexPause(r);
                if (FgexHere(r, s) && (s.Position - at).Length() < 2f) return;
            }
            throw new FgexSetup(FgexRole(r, s) + " could not be put on the lot, he stands " + (int)(s.Position - at).Length() + " m away, order " + FgexName(s.CurrentInteraction));
        }

        // Why EA refuses an order: its own test and its own words.
        static string FgexWhy(InteractionInstance i, Sim s)
        {
            try
            {
                InteractionInstanceParameters ps = i.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                string t = " (EA's test: " + i.InteractionDefinition.Test(ref ps, ref tip);
                return t + (tip == null ? ", no text" : ", " + tip()) + ", orders " + s.InteractionQueue.Count + ")";
            }
            catch (Exception e) { return " (EA's test threw " + e.GetType().Name + ")"; }
        }

        static InteractionDefinition FgexDef(Type t, params string[] path)
        {
            for (Type b = t; b != null; b = b.BaseType)
            {
                Type n = b.GetNestedType(path[0], kFgexAll);
                FieldInfo f = n == null ? null : n.GetField(path.Length > 1 ? path[1] : "Singleton", kFgexAll);
                if (f != null) return (InteractionDefinition)f.GetValue(null);
            }
            throw new FgexSetup(t.Name + "." + path[0] + " has no definition");
        }

        static InteractionInstance FgexAdd(FgexRun r, Sim s, InteractionDefinition d, IGameObject target)
        {
            InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new FgexSetup(FgexRole(r, s) + " did not take the order " + FgexName(i) + (i == null ? "" : FgexWhy(i, s)));
            return i;
        }

        // An order that begins the activity; FgexKeep gives it again when it ends too early.
        static void FgexGive(FgexRun r, Sim s, InteractionDefinition d, IGameObject target)
        {
            FgexOrder o = new FgexOrder();
            o.Who = s; o.Def = d; o.Target = target;
            o.Now = FgexAdd(r, s, d, target);
            r.Orders.Add(o);
        }

        // EA's own reason to refuse a group; it looks at the one who is asked (b) for work and energy.
        static string FgexRefusal(Sim a, Sim b)
        {
            MethodInfo m = typeof(GroupingSituation).GetMethod("GetSoftRejectReasons", kFgexAll);
            string t = "soft reason " + (m == null ? "not readable" : "" + m.Invoke(null, new object[] { a, b })) + ", hard refusal (enemies) " + GroupingSituation.ShouldHardReject(a, b);
            if (a.Household == b.Household) t += ", same household";
            GroupingSituation g = a.GetSituationOfType<GroupingSituation>();
            if (g != null) t += ", the asker is already in a group" + (g.RomanticGrouping ? " on a date" : "") + (g.IsSimInGroup(b) ? " with him" : "");
            foreach (Sim x in a.Household.Sims) if (x != a && x != b && x.GetSituationOfType<GroupingSituation>() != null && x.GetSituationOfType<GroupingSituation>().Leader == x) t += ", another Sim of the asker's household leads a group";
            foreach (Sim s in new Sim[] { a, b })
                t += (s == a ? ", asker" : ", asked") + " role " + (s.SimDescription.AssignedRole == null ? "none" : "" + s.SimDescription.AssignedRole.Type) + " hours to work " + (s.Occupation == null ? "no job" : "" + (int)s.Occupation.HoursUntilWork) + " energy " + (int)s.Motives.GetValue(CommodityKind.Energy);
            return t;
        }

        static void FgexLike(Sim a, Sim b)
        {
            Relationship rel = Relationship.Get(a, b, true);
            if (rel.LTR.Liking < 60f) rel.LTR.UpdateLiking(60f - rel.LTR.Liking);
            rel.STC.Update(a, b, CommodityTypes.Friendly, 60f);
        }

        static void FgexBegin(FgexRun r)
        {
            bool party = r.Act == "party", two = r.Act == "date" || r.Act == "dance" || r.Act == "chat" || r.Act == "jam";
            if (r.Brk == "leavegroup" && r.Act != "group" && r.Act != "date") throw new FgexSetup("there is no group to leave");
            if (r.Brk == "remove" && (r.Act == "group" || r.Act == "date" || r.Act == "party" || r.Act == "chat" || r.Act == "waterfight")) throw new FgexSetup("this activity has no object that can be sold");
            FgexPick(r, two ? 2 : 3);
            if (party) FgexFindHost(r); else FgexFindLot(r);
            r.Stage = "making the Sims ready";
            Vector3 mid = r.Spot;
            foreach (Sim s in r.Sims)
            {
                s.InteractionQueue.CancelAllInteractions();
                s.SetObjectToReset();
            }
            for (int k = 0; k < 5; k++) FgexPause(r);
            foreach (Sim s in r.Sims)
            {
                if (!FgexOk(s)) throw new FgexSetup("a test Sim was removed while he was made ready");
                if (!r.Place.IsCommunityLot) s.GreetSimOnLot(r.Place);
                FgexStand(r, s, 0);
                s.Motives.MaxEverything();
                Dictionary<CommodityKind, bool> f = new Dictionary<CommodityKind, bool>();
                foreach (Motive m in s.Motives.AllMotives) if (!m.HasDecay) f[m.Commodity] = true;
                r.Froze.Add(f);
                r.Walk.Add(s.SimWalkStyle);
            }
            for (int i = 0; i < r.Sims.Count; i++) for (int k = i + 1; k < r.Sims.Count; k++) FgexLike(r.Sims[i], r.Sims[k]);
            for (int k = 0; k < 3; k++) FgexPause(r);
            Sim a = r.Sims[0], b = r.Sims[1];
            switch (r.Act)
            {
                case "group":
                case "date":
                    r.Need = 2;
                    GroupingSituation g = GroupingSituation.StartGroupingSituation(a, b, r.Act == "date");
                    if (g == null) throw new FgexSetup("EA refuses the group: " + FgexRefusal(a, b));
                    if (r.Sims.Count > 2 && GroupingSituation.StartGroupingSituation(a, r.Sims[2], false) == null) throw new FgexSetup("EA refuses the third Sim in the group: " + FgexRefusal(a, r.Sims[2]));
                    r.Sit = g;
                    break;
                case "foosball":
                    FoosballTable foos = FgexBuy<FoosballTable>(r, mid, "foosball");
                    foreach (Sim s in r.Sims) FgexGive(r, s, FoosballTable.PlayFoosballInteraction.Singleton, foos);
                    break;
                case "pool":
                    PoolTable pool = FgexBuy<PoolTable>(r, mid, "pooltable", "billiard", "pool");
                    foreach (Sim s in r.Sims) FgexGive(r, s, FgexDef(typeof(PoolTable), "PlayPool"), pool);
                    break;
                case "hottub":
                    HotTubBase tub = FgexBuy<HotTubBase>(r, mid, "hottub");
                    foreach (Sim s in r.Sims) FgexGive(r, s, HotTubBase.GetIn.Singleton, tub);
                    break;
                case "dance":
                    r.Need = 2;
                    Stereo music = FgexBuy<Stereo>(r, mid, "stereo");
                    music.TurnOn();
                    FgexGive(r, a, new Stereo.DanceTogetherA.Definition("", new string[0], Stereo.DanceTogetherA.DanceType.Dance, music), b);
                    break;
                case "firepit":
                    FirePit pit = FgexBuy<FirePit>(r, mid, "firepit");
                    foreach (Sim s in r.Sims) FgexGive(r, s, FgexDef(typeof(FirePit), "CreateChairAndSit"), pit);
                    FgexAdd(r, a, FirePit.LightFirePit.Singleton, pit);  // ends by itself
                    break;
                case "jam":
                    Drums drums = FgexBuy<Drums>(r, mid, "drum");
                    BassGuitar bass = FgexBuy<BassGuitar>(r, drums.Position, "bass");
                    FgexGive(r, a, FgexDef(typeof(Drums), "Jam"), drums);
                    FgexGive(r, b, FgexDef(typeof(BassGuitar), "Jam"), bass);
                    break;
                case "waterfight":
                    r.Need = 2;
                    SnowWaterFight fight = SnowWaterFight.CreateAndPlaceFightArea(mid, SnowWaterFight.BallFightType.Waterballoon);
                    if (fight == null) throw new FgexSetup("no room for the balloon fight (or pack missing)");
                    r.Things.Add(fight);
                    foreach (Sim s in r.Sims) FgexGive(r, s, SnowWaterFight.SnowWaterFightWait.JoinSingleton, fight);
                    break;
                case "party":
                    r.Need = 2;
                    List<SimDescription> asked = new List<SimDescription>();
                    for (int i = 1; i < r.Sims.Count; i++) asked.Add(r.Sims[i].SimDescription);
                    HouseParty p = new HouseParty(r.Place, a, asked, OutfitCategories.Everyday, SimClock.CurrentTime(), false);
                    r.Sit = p;
                    for (int i = 1; i < r.Sims.Count; i++) if (!p.Guests.Contains(r.Sims[i])) p.Guests.Add(r.Sims[i]);
                    p.SetState(new HouseParty.Start(p));  // begins it at once when it knows of a guest who is there
                    if (!(p.Child is HouseParty.Happening)) p.SetState(new HouseParty.Happening(p));
                    break;
                case "chat":
                    r.Need = 2;
                    FgexGive(r, a, new SocialInteractionA.Definition("Chat", new string[0], null, false), b);
                    break;
            }
        }

        static bool FgexLinked(Sim a, Sim b)
        {
            InteractionInstance i = a.CurrentInteraction, k = b.CurrentInteraction;
            return i != null && k != null && (i.LinkedInteractionInstance == k || k.LinkedInteractionInstance == i);
        }

        // Is this Sim in the activity right now?
        static bool FgexIn(FgexRun r, Sim s)
        {
            if (!FgexOk(s)) return false;
            InteractionInstance i = s.CurrentInteraction;
            GameObject o = r.Things.Count > 0 ? r.Things[0] : null, box = s.Posture == null ? null : s.Posture.Container as GameObject;
            switch (r.Act)
            {
                case "group": case "date": { GroupingSituation g = r.Sit as GroupingSituation; return g != null && s.GetSituationOfType<GroupingSituation>() == g; }
                case "party": { HouseParty p = r.Sit as HouseParty; return p != null && (p.Host == s || p.Guests.Contains(s)) && FgexHere(r, s); }
                case "foosball": return i is FoosballTable.PlayFoosballInteraction && Array.IndexOf(((FoosballTable)o).Players, s) >= 0;
                case "pool": return FgexHas(o, "mPlayers", s);
                case "hottub": return s.Posture is HotTubPosture && box == o;
                case "firepit": return box != null && box.Parent == o;
                case "jam": return i != null && i.GetType().Name.StartsWith("Jam") && i.Target is BandInstrument && ((BandInstrument)i.Target).JamController != null && ((BandInstrument)i.Target).JamController.NumJammers > 1;
                case "waterfight": return i != null && i.Target == o && FgexHas(o, "PlayerSlots", s);
                default: return FgexLinked(r.Sims[0], r.Sims[1]);
            }
        }

        static bool FgexRuns(FgexRun r)
        {
            foreach (Sim s in r.Sims) if (!FgexIn(r, s) || !FgexHere(r, s)) return false;
            if (r.Act == "dance" || r.Act == "chat") return r.Sims[0].SynchronizationLevel >= Sim.SyncLevel.Routed && r.Sims[1].SynchronizationLevel >= Sim.SyncLevel.Routed;  // no longer on the way to each other
            HouseParty p = r.Sit as HouseParty;
            return p == null || p.Child is HouseParty.Happening;
        }

        static object FgexField(object o, string name)
        {
            for (Type t = o == null ? null : o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kFgexAll | BindingFlags.DeclaredOnly);
                if (f != null) return f.GetValue(o);
            }
            return null;
        }

        static bool FgexHas(object o, string field, Sim s)
        {
            IEnumerable l = FgexField(o, field) as IEnumerable;
            if (l != null) foreach (object x in l) if (x == s) return true;
            return false;
        }

        // The order of the activity itself that he runs now, never another one.
        static InteractionInstance FgexOwn(FgexRun r, Sim s)
        {
            InteractionInstance i = s.CurrentInteraction;
            if (i == null) return null;
            if (r.Act == "chat" || r.Act == "dance") return FgexLinked(r.Sims[0], r.Sims[1]) ? i : null;
            GameObject aim = i.Target as GameObject;
            foreach (GameObject o in r.Things) if (aim != null && (aim == o || aim.Parent == o)) return i;
            return null;
        }

        // The group's own order: the leader walks across the lot and the other gets EA's Follow Leader.
        static InteractionInstance FgexFollow(FgexRun r, Sim lead, Sim one)
        {
            r.Stage = "waiting for Follow Leader";
            Vector3 mid = r.Place.GetCenterPosition(), best = lead.Position;
            for (int k = 0; k < 4; k++)
            {
                Vector3 c = r.Place.Corners[k], at = new Vector3((mid.x + c.x) / 2f, 0f, (mid.z + c.z) / 2f), to = lead.ForwardVector;
                at.y = World.GetTerrainHeight(at.x, at.z);
                if (GlobalFunctions.FindGoodLocationNearby(lead, ref at, ref to) && LotManager.GetLotAtPoint(at) == r.Place && (at - lead.Position).Length() > (best - lead.Position).Length()) best = at;
            }
            if ((best - lead.Position).Length() < 5f) throw new FgexSetup("no place on the lot for the leader to walk to");
            if (FgexWalk(lead, best) == null) throw new FgexSetup("the leader did not take the order to walk");
            DateAndTime t0 = SimClock.CurrentTime();
            InteractionInstance f = null;
            for (;;)
            {
                if (f == null && lead.IsRouting) f = FgexAdd(r, one, FgexDef(typeof(GroupingSituation), "FollowLeader"), lead);
                if (f != null && one.CurrentInteraction == f && one.IsRouting) return f;
                if (f != null && !one.InteractionQueue.HasInteraction(f)) throw new FgexSetup("Follow Leader ended before it could be canceled; " + FgexAll(r, true));
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) > kFgexOrderMin) throw new FgexSetup("Follow Leader did not begin; " + FgexAll(r, true));
                FgexPause(r);
            }
        }

        static void FgexBreak(FgexRun r)
        {
            bool group = r.Act == "group" || r.Act == "date";
            Sim one = r.Sims[r.Brk == "leader" || (r.Brk == "leavegroup" && r.Act == "date") ? 0 : 1];  // a group of two ends by its leader's menu only
            if (group && r.Brk == "cancel") r.Cut = FgexFollow(r, r.Sims[0], one);
            r.Stage = "breaking it";
            int n = r.Sims.Count;
            r.Then = new InteractionInstance[n];
            r.Hand = new GameObject[n];
            for (int i = 0; i < n; i++)
            {
                r.Then[i] = r.Sims[i].CurrentInteraction;
                r.Hand[i] = r.Sims[i].GetObjectInRightHand() as GameObject;
                FgexLoose(r, i);
            }
            if (r.Brk != "remove") { r.Left = one; r.LeftAt = one.Position; }
            string who = r.Role(r.Sims.IndexOf(one));
            switch (r.Brk)
            {
                case "cancel":
                    if (!group) r.Cut = FgexOwn(r, one);
                    bool sits = !group && one.Posture != null && r.Things.Count > 0 && one.Posture.Container != one && (one.Posture.Container == r.Things[0] || (one.Posture.Container is GameObject && ((GameObject)one.Posture.Container).Parent == r.Things[0]));
                    if (r.Cut == null && !sits) throw new FgexSetup("he has no order of the activity to cancel, his order is " + FgexName(one.CurrentInteraction));
                    r.How = who + "'s order " + (r.Cut == null ? "" : FgexName(r.Cut) + " ") + (sits ? "and posture " + FgexName(one.Posture) + " " : "") + "canceled";
                    if (r.Cut != null) one.InteractionQueue.CancelInteraction(r.Cut.Id, ExitReason.UserCanceled);
                    if (sits && one.Posture != null && one.Posture.Container != one) one.Posture.CancelPosture(one);  // the player's click on the posture
                    break;
                case "leavegroup":
                    bool date = r.Act == "date";
                    r.How = (date ? "End Date" : "Leave Group") + " given to " + who;
                    if (!one.InteractionQueue.Add((date ? GroupingSituation.DisbandGroup.Singleton : GroupingSituation.QuitGroup.Singleton).CreateInstance(one, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new FgexSetup(r.How + " was not taken");
                    break;
                case "reset": r.How = who + " reset"; one.SetObjectToReset(); break;
                case "remove":
                    GameObject o = r.Things[r.Act == "jam" ? 1 : 0];
                    r.How = FgexName(o) + " sold";
                    if (!o.CanBeSold()) throw new FgexSetup("EA does not let " + FgexName(o) + " be sold");
                    // Buy mode asks the same (HandToolAllowUserPickupBase): a player cannot take away what somebody uses
                    if (!o.IsSafeToDelete()) { r.How = FgexName(o) + " not sold"; r.Refused = "EA does not let an occupied " + FgexName(o) + " be sold"; break; }
                    int funds = Household.ActiveHousehold == null ? 0 : Household.ActiveHousehold.FamilyFunds;
                    o.SellBase();  // pays, and takes it away by a task of its own
                    if (Household.ActiveHousehold != null) Household.ActiveHousehold.ModifyFamilyFunds(funds - Household.ActiveHousehold.FamilyFunds);
                    break;
                default:
                    HouseParty p = r.Sit as HouseParty;
                    r.How = who + " sent " + (one.LotHome == r.Place ? "out" : "home");
                    if (p != null && one != p.Host) p.MakeGuestGoHome(one);
                    else if (one.LotHome == r.Place) FgexSend(r, one);
                    else if (!Sim.MakeSimGoHome(one, false, new InteractionPriority(InteractionPriorityLevel.High))) throw new FgexSetup("the go-home order was not taken");
                    break;
            }
            FgexGuard(r);  // finds the go-home order at once, before it can run
        }

        static Lot FgexPark(FgexRun r)
        {
            Lot best = null;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l != r.Place && !l.IsWorldLot && l.IsCommunityLot && !World.LotIsEmpty(l.LotId) && !l.IsDivingLot && (best == null || (l.Position - r.Place.Position).LengthSqr() < (best.Position - r.Place.Position).LengthSqr())) best = l;
            if (best == null) throw new FgexSetup("no other community lot in this town");
            return best;
        }

        // The host lives here: he goes to the nearest community lot instead.
        static void FgexSend(FgexRun r, Sim s)
        {
            InteractionInstance i = GoToCommunityLot.Singleton.CreateInstance(FgexPark(r), s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new FgexSetup("the host did not take the order to go out");
        }

        static void FgexLoose(FgexRun r, int i)
        {
            if (!r.Held[i]) return;
            r.Held[i] = false;
            if (FgexOk(r.Sims[i]) && r.Sims[i].Autonomy != null) r.Sims[i].Autonomy.DecrementAutonomyDisabled();
        }

        // Does he walk or ride on with the same order, nearer to his goal than at the last look?
        static void FgexGo(FgexRun r, int i)
        {
            Sim s = r.Sims[i];
            FgexStep st = r.Steps[i];
            InteractionInstance cur = s.CurrentInteraction;
            Vector3 goal = Vector3.Invalid;
            if (s.IsRouting) { if (!s.SimRoutingComponent.GetDestination(out goal)) goal = Vector3.Invalid; }
            else if (cur != null && FgexName(s.Posture).StartsWith("SittingIn") && cur.Target is Lot) goal = ((Lot)cur.Target).EntryPoint();
            bool known = goal != Vector3.Invalid;
            float d = known ? (goal - s.Position).Length() : 0f;
            st.Nearer = known && cur != null && cur == st.Cur && ((goal - st.Goal).Length() < 1f ? d < st.Dist - 0.5f : (s.Position - st.At).Length() > 1f);
            st.Cur = known ? cur : null;
            st.Goal = goal; st.Dist = d; st.At = s.Position;
            if (st.Nearer) r.Walkers++;
        }

        // What is wrong now. The key stays the same from look to look, the text may tell more.
        static Dictionary<string, string> FgexLook(FgexRun r)
        {
            Dictionary<string, string> bad = new Dictionary<string, string>();
            int still = 0;
            r.Walkers = 0;
            foreach (Sim s in r.Sims) if (FgexIn(r, s)) still++;
            bool away = r.Brk == "leave" || r.Brk == "leader";
            for (int i = 0; i < r.Sims.Count; i++)
            {
                Sim s = r.Sims[i];
                if (!FgexOk(s)) continue;
                FgexGo(r, i);
                string who = FgexRole(r, s) + " ", id = r.Role(i) + " ";
                InteractionInstance cur = s.CurrentInteraction;
                string order = FgexName(cur);
                bool same = cur != null && cur == r.Then[i];
                if (!r.Steps[i].Nearer)  // one who walks on is not stuck in his order
                {
                    if (away && s == r.Left && FgexHere(r, s) && !r.WasAway) bad[id + "lot"] = who + "has not left the lot, order " + order + ", " + FgexHome(r);
                    if (cur != null && cur == r.Cut) bad[id + "canceled"] = who + "still runs the canceled order " + order;
                    else if (same && r.Brk == "reset" && s == r.Left) bad[id + "reset"] = who + "still runs the reset order " + order;
                    else if (same && r.Need > 1 && still < r.Need && r.Sit == null) bad[id + "alone"] = who + "still in the order " + order + " without enough partners";
                    Sim other = cur == null ? null : cur.GetSyncTarget();
                    if (other != null && other != s && (!FgexOk(other) || (!FgexLinked(s, other) && other.SynchronizationTarget != s)))
                        bad[id + "partner " + cur.Id] = who + "in " + order + " waits for a partner who " + (FgexOk(other) ? "does " + FgexName(other.CurrentInteraction) : "is gone");
                }
                GameObject aim = cur == null ? null : cur.Target as GameObject;
                if (aim != null && aim.HasBeenDestroyed) bad[id + "aim"] = who + "still in the order " + order + " on an object that is gone";
                GameObject box = s.Posture == null ? null : s.Posture.Container as GameObject;
                if (box != null && box != s && !(box is Sim) && !(box is Lot))
                {
                    if (box.HasBeenDestroyed) bad[id + "posture"] = who + "in posture " + FgexName(s.Posture) + " of an object that is gone";
                    else if (!box.IsActorUsingMe(s)) bad[id + "posture"] = who + "in posture " + FgexName(s.Posture) + " of " + FgexName(box) + " that does not have him in its use list";
                }
                if (!FgexIn(r, s) && !same)
                {
                    List<CommodityKind> cold = FgexCold(r, i);
                    if (cold.Count > 0 && FgexHolder(s, cold) == null) bad[id + "needs"] = who + "has frozen needs " + FgexKinds(cold) + " in order " + order + ", nobody found who holds them";
                    GameObject hand = s.GetObjectInRightHand() as GameObject;
                    if (hand != null && hand == r.Hand[i]) bad[id + "hand"] = who + "still carries " + FgexName(hand);
                    Sim.WalkStyle w = s.SimWalkStyle;
                    if (w != r.Walk[i] && w != Sim.WalkStyle.Walk && w != Sim.WalkStyle.AutoSelect && cur == null) bad[id + "walk"] = who + "keeps the walk style " + w + " without an order";
                }
                GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                if (g != null)
                {
                    if (r.Brk == "leavegroup" && s == r.Left && g == r.Sit) bad[id + "left"] = who + "still in the group after " + r.How;
                    int n = 0;
                    bool lead = false;
                    foreach (Sim x in g.Participants) { n++; if (x == g.Leader) lead = true; }
                    if (n < 2) bad[id + "group"] = who + "still in a GroupingSituation of " + n;
                    else if (!lead) bad[id + "group"] = who + "still in a GroupingSituation whose leader is not in it";
                }
            }
            HouseParty p = r.Sit as HouseParty;
            if (p != null && Situation.sAllSituations.Contains(p))
            {
                if (!FgexOk(p.Host) || !FgexHere(r, p.Host)) { if (p.Guests.Count > 0 && SimClock.ElapsedTime(TimeUnit.Minutes, p.EarliestPossibleEndTime, SimClock.CurrentTime()) > kFgexEndMin) bad["party"] = p.Guests.Count + " guests still in a HouseParty (" + FgexName(p.Child) + ") whose host is away"; }
                else if (p.Guests.Count == 0) bad["party"] = "A (host) still in a HouseParty (" + FgexName(p.Child) + ") without a guest";
            }
            if (r.Brk == "remove" && !r.Things[r.Act == "jam" ? 1 : 0].HasBeenDestroyed) bad["sold"] = "the sold object is still there";
            foreach (GameObject o in r.Things) if (o != null && !o.HasBeenDestroyed) FgexPlaces(r, o, bad);
            return bad;
        }

        static bool FgexAt(Sim s, GameObject o)
        {
            GameObject box = s.Posture == null ? null : s.Posture.Container as GameObject;
            if (box != null && (box == o || box.Parent == o)) return true;
            InteractionInstance i = s.CurrentInteraction;
            return i != null && i.Target == o;
        }

        // Use list and player places held by a Sim who is not at the object any more.
        static void FgexPlaces(FgexRun r, GameObject o, Dictionary<string, string> bad)
        {
            foreach (Sim u in new List<Sim>(o.ActorsUsingMe))
                if (!FgexOk(u)) bad["use gone"] = "use list of " + FgexName(o) + " holds a Sim who is gone";
                else if (!FgexAt(u, o) && !(r.Act == "dance" && FgexIn(r, u))) bad["use " + FgexName(o) + FgexRole(r, u)] = "use list of " + FgexName(o) + " still holds " + FgexRole(r, u) + ", who does " + FgexName(u.CurrentInteraction);
            foreach (string field in new string[] { "Players", "mPlayers", "PlayerSlots", "LockedPlayers" })
            {
                IEnumerable l = FgexField(o, field) as IEnumerable;
                if (l == null) continue;
                foreach (object x in l)
                {
                    Sim u = x as Sim;
                    // LockedPlayers only means "busy, don't pair now": left over it does no harm, unless he still plays (in PlayerSlots) and neither throws nor catches
                    if (field == "LockedPlayers")
                    {
                        if (u != null && FgexOk(u) && FgexHas(o, "PlayerSlots", u) && !(u.CurrentInteraction is SnowWaterFight.SnowWaterFightThrow) && !(u.CurrentInteraction is SnowWaterFight.SnowWaterFightCatch))
                            bad["place locked" + FgexRole(r, u)] = FgexRole(r, u) + " still plays at " + FgexName(o) + " and stays locked (LockedPlayers), he does " + FgexName(u.CurrentInteraction);
                        continue;
                    }
                    if (u != null && (!FgexOk(u) || !FgexAt(u, o))) bad["place " + field + (FgexOk(u) ? FgexRole(r, u) : "gone")] = "player place (" + field + ") of " + FgexName(o) + " still held by " + (FgexOk(u) ? FgexRole(r, u) + ", who does " + FgexName(u.CurrentInteraction) : "a Sim who is gone");
                }
            }
            FoosballTable foos = o as FoosballTable;
            if (foos == null || foos.NumSimsRoutingToTable <= 0) return;
            foreach (Sim s in r.Sims) if (FgexOk(s) && s.CurrentInteraction is FoosballTable.PlayFoosballInteraction && !FgexIn(r, s)) return;
            bad["routing"] = "FoosballTable counts " + foos.NumSimsRoutingToTable + " Sims on their way, and there is none";
        }

        static InteractionInstance FgexWalk(Sim s, Vector3 at)
        {
            InteractionInstance i = Terrain.GoHere.GetSingleton(s, at).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = i as Terrain.GoHere;
            if (gh != null) gh.SetDestination(at, false);
            SetClickHit(i, at);
            return s.InteractionQueue.Add(i) ? i : null;
        }

        // Each one's orders are canceled, as a player does it, and he is told to walk a few steps.
        static void FgexOrders(FgexRun r, List<string> bad)
        {
            int n = r.Sims.Count;
            InteractionInstance[] go = new InteractionInstance[n];
            string[] was = new string[n];
            for (int i = 0; i < n; i++)
            {
                Sim s = r.Sims[i];
                if (!FgexOk(s) || !s.InWorld || (s == r.Left && (r.Brk == "leave" || r.Brk == "leader")) || !FgexHere(r, s)) continue;
                was[i] = "order " + FgexName(s.CurrentInteraction) + " posture " + FgexName(s.Posture);
                s.InteractionQueue.CancelAllInteractions();
                Vector3 at = s.Position + s.ForwardVector * 4f, to = s.ForwardVector;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref at, ref to)) at = s.Position;
                go[i] = FgexWalk(s, at);
                FgexGo(r, i);
                if (go[i] == null) bad.Add(FgexRole(r, s) + " does not take the order to go here (" + was[i] + ")");
            }
            DateAndTime t0 = SimClock.CurrentTime();
            for (;;)
            {
                bool open = false;
                for (int i = 0; i < n; i++)
                {
                    if (go[i] == null) continue;
                    Sim s = r.Sims[i];
                    if (!FgexOk(s) || s.CurrentInteraction == go[i] || !s.InteractionQueue.HasInteraction(go[i]))  // runs, or has run
                    {
                        go[i] = null;
                        float took = SimClock.ElapsedTime(TimeUnit.Minutes, t0);
                        if (took > kFgexOrderMin) r.Slow += "; " + FgexRole(r, s) + " began to go here only after " + (int)took + " Sim minutes";
                    }
                    else open = true;
                }
                if (!open) return;
                if (SimClock.ElapsedTime(TimeUnit.Minutes, t0) > kFgexNewOrderMin) break;
                FgexPause(r);
            }
            for (int i = 0; i < n; i++)
                if (go[i] != null)
                {
                    FgexGo(r, i);
                    if (!r.Steps[i].Nearer) bad.Add(FgexRole(r, r.Sims[i]) + " did not begin to go here within " + (int)kFgexNewOrderMin + " Sim minutes: before " + was[i] + ", now order " + FgexName(r.Sims[i].CurrentInteraction) + " posture " + FgexName(r.Sims[i].Posture) + ", transition " + FgexName(r.Sims[i].InteractionQueue.TransitionInteraction) + (FgexHolds(r, r.Sims[i]) ? ", NOT free of it" : ", free of it"));
                }
        }

        static bool FgexHolds(FgexRun r, Sim s) { foreach (GameObject o in r.Things) if (o != null && !o.HasBeenDestroyed && (FgexAt(s, o) || o.ActorsUsingMe.Contains(s))) return true; return false; }

        // Each step on its own: one that throws must not keep the next from being done.
        static void FgexTidy(FgexRun r)
        {
            if (r.Tidy) return;
            r.Tidy = true;
            try { if (r.Sit != null && Situation.sAllSituations.Contains(r.Sit)) r.Sit.Exit(); } catch (Exception) { }
            for (int i = 0; i < r.Sims.Count; i++)
            {
                Sim s = r.Sims[i];
                try { FgexLoose(r, i); } catch (Exception) { }
                if (!FgexOk(s)) continue;
                try { GroupingSituation.RemoveSimFromGroupSituation(s); } catch (Exception) { }
                try { s.InteractionQueue.CancelAllInteractions(); s.SetObjectToReset(); } catch (Exception) { }
            }
            foreach (GameObject o in r.Things) try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (Exception) { }
            r.Things.Clear();
            for (int i = 0; i < r.Sims.Count; i++)
                try { if (FgexOk(r.Sims[i])) {
                    Sim s = r.Sims[i];
                    s.SimRoutingComponent.DisableDynamicFootprint();
                    s.SetPosition(r.From[i]);
                    s.SimRoutingComponent.EnableDynamicFootprint();
                    if (LotManager.GetLotAtPoint(r.From[i]) != s.LotHome) Sim.MakeSimGoHome(s, false);
                } } catch (Exception) { }
        }
    }
}
