using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for dropoutfail (docs/12307): op home | setup | trigger | read | undo.
    // home: in the home world, two test Sims join the active household (then travel_university takes both to the university town).
    // setup..undo: in the university town. One of them drops out while the other's term runs, so only she leaves and the game stays in
    // the town. Forced: EA's van order is made by hand, with a meeting point outside the world that nobody can walk to.
    // For a scratch save only: once she has left, nothing puts her back.
    public static partial class Handlers
    {
        const int kFueVanWould = 116609;
        const float kFueVanRun = 60f, kFueVanOff = 30f, kFueVanOn = 120f;  // sim minutes, our own: longest first order, look with the switch off, longest look with it on
        const string kFueVanMate = "Classmate";
        static int[] sFueVanBase;
        static Sim sFueVanSim;
        static bool sFueVanRuns, sFueVanStop, sFueVanMark, sFueVanTown, sFueVanLeft;
        static string sFueVanWhy;

        static SimDescription FueVanFind(string first)
        {
            Household h = Household.ActiveHousehold;
            if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (d.FirstName == first && d.LastName == kFueLast) return d;
            return null;
        }

        static void FueVanJoin()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) throw new McpException("home: University Life is not installed");
            if (GameUtils.IsUniversityWorld()) throw new McpException("home: this op is for the home world");
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || Sim.ActiveActor == null) throw new McpException("home: no active household with a home");
            int humans = 0;
            foreach (SimDescription x in h.AllSimDescriptions) if (x.IsHuman) humans++;
            if (humans > 6) throw new McpException("home: the household has no room for two test Sims");
            foreach (string first in new string[] { kFueFirst, kFueVanMate })
            {
                if (FueVanFind(first) != null) continue;
                SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("home: no test Sim");
                d.FirstName = first;
                d.LastName = kFueLast;
                h.Add(d);
                Vector3 pos = Sim.ActiveActor.Position, fwd = Vector3.UnitZ;
                Sim s = d.Instantiate(pos);
                if (s == null) throw new McpException("home: the test Sim got no body");
                if (GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            }
            if (h.FamilyFunds < 20000) h.SetFamilyFunds(20000);  // our number: enough for two tuitions
        }

        static void FueVanSetup()
        {
            if (!GameUtils.IsUniversityWorld()) throw new McpException("setup: not in the university town");
            SimDescription a = FueVanFind(kFueFirst), b = FueVanFind(kFueVanMate);
            if (a == null || a.CreatedSim == null || b == null || b.CreatedSim == null) throw new McpException("setup: the two test Sims are not both here");
            if (b.CreatedSim.OccupationAsAcademicCareer == null) throw new McpException("setup: the other student's term does not run, everybody would go home");
            sFueVanSim = a.CreatedSim;
            sFueVanSim.InteractionQueue.CancelAllInteractions();
            a.IsDroppingOut = false;
        }

        static void FueVanWatch()
        {
            try
            {
                Sim s = sFueVanSim;
                ulong id = s.SimDescription.SimDescriptionId;
                AcademicDegreeManager.DropOut(s);
                if (s.OccupationAsAcademicCareer != null || !s.SimDescription.IsDroppingOut) throw new McpException("the test Sim did not drop out");
                Lot lot = LotManager.GetFarthestLot(s.LotCurrent) ?? LotManager.GetWorldLot();
                TravelUtil.SitInMovingVanToTriggerTravelHome o = TravelUtil.SitInMovingVanToTriggerTravelHome.Singleton.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false) as TravelUtil.SitInMovingVanToTriggerTravelHome;
                o.TravelingSims = new List<Sim>();
                o.TravelingSimsGuids = new List<ulong>();
                o.TravelingSimsGuids.Add(id);
                o.GatherLocation = new Vector3(-5000f, 0f, -5000f);  // outside every world
                if (!s.InteractionQueue.AddNext(o)) throw new McpException("the queue refused EA's order");
                bool ran = false;
                DateAndTime since = SimClock.CurrentTime();
                while (!s.HasBeenDestroyed && new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(o))
                {
                    ran |= s.InteractionQueue.GetCurrentInteraction() == o;
                    FueVanTick(since, kFueVanRun, "the first order did not end");
                }
                if (!ran) throw new McpException("the first order never ran");
                if (GameStates.IsEarlyDepartureSim(id)) throw new McpException("the first order did not fail");
                bool on = ModOn("dropoutfail") == true;
                since = SimClock.CurrentTime();
                while (!GameStates.IsEarlyDepartureSim(id) && SimClock.ElapsedTime(TimeUnit.Minutes, since) < (on ? kFueVanOn : kFueVanOff)) FueVanTick(since, 1000f, "");
                Simulator.Sleep(30u);  // our order's last lines
                sFueVanLeft = GameStates.IsEarlyDepartureSim(id);
                SimDescription d = s.SimDescription ?? SimDescription.Find(id);
                sFueVanMark = d != null && d.IsDroppingOut;
                sFueVanTown = !s.HasBeenDestroyed && s.InWorld;
            }
            catch (ResetException) { sFueVanWhy = "the watcher was reset"; throw; }
            catch (Exception e) { sFueVanWhy = e.Message; }
            finally { sFueVanRuns = false; }
        }

        static void FueVanTick(DateAndTime since, float most, string why)
        {
            if (sFueVanStop) throw new McpException("stopped by undo");
            if (SimClock.ElapsedTime(TimeUnit.Minutes, since) > most) throw new McpException(why);
            Simulator.Sleep(1u);
        }

        static object FueVanRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "home") { FueVanJoin(); r["joined"] = 2; return r; }
            if (op == "undo")
            {
                if (sFueVanRuns) { sFueVanStop = true; throw new McpException("the watcher still runs and has been told to stop: call undo again"); }
                if (sFueVanSim != null && !sFueVanSim.HasBeenDestroyed && !sFueVanLeft) sFueVanSim.SimDescription.IsDroppingOut = false;
                sFueVanSim = null; sFueVanBase = null;
                r["undone"] = true;
                return r;
            }
            if (sFueVanRuns && op != "read") throw new McpException("dropoutfail_force: a watcher still runs");
            if (op == "setup") { FueVanSetup(); r["setup"] = "dropoutfail"; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFueVanWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFueVanSim == null || sFueVanSim.HasBeenDestroyed) throw new McpException("dropoutfail_force: run op setup first");
                sFueVanBase = (int[])c.Clone();
                sFueVanWhy = null; sFueVanStop = false; sFueVanMark = false; sFueVanTown = false; sFueVanLeft = false; sFueVanRuns = true;
                Simulator.AddObject(new OneShotFunctionTask(FueVanWatch));
                r["started"] = true;
                return r;
            }
            if (op != "read") throw new McpException("dropoutfail_force: op home|setup|trigger|read|undo");
            if (sFueVanBase == null) throw new McpException("dropoutfail_force: run op trigger before read");
            r["done"] = !sFueVanRuns;
            string head = "dropoutfail force (switch " + (ModOn("dropoutfail") == true ? "on" : "off") + "): ";
            if (sFueVanRuns) { r["line"] = head + "not finished"; return r; }
            if (sFueVanWhy != null) { r["line"] = head + "not reached: " + sFueVanWhy; return r; }
            int w = kFueVanWould, would = c[w] - sFueVanBase[w], fixd = c[w + 1] - sFueVanBase[w + 1], err = c[w + 2] - sFueVanBase[w + 2];
            string verdict = err > 0 ? "NOBUG" : would == 1 && fixd == 0 && sFueVanMark && sFueVanTown && !sFueVanLeft ? "BROKEN" : fixd == 1 && would == 0 && !sFueVanMark && sFueVanLeft ? "FIXED" : "NOBUG";
            r["line"] = head + "the way to the van failed; afterwards marked as leaving " + sFueVanMark + ", still in town " + sFueVanTown + ", on her way home " + sFueVanLeft
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }
    }
}
