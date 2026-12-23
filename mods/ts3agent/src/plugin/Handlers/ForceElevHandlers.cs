using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros of ts3fixes elevgone / elevgonehh and elevcancelkeep / elevcancelkeephh (docs/996). Test set-up only.
    // elevgone_force {op: "setup", who: "npc"|"hh"}: picks elevator doors (a car behind them) and an idle teen+ human asker
    //   (npc: not selectable, not the active household; hh: the active household), snapshots counters.
    //   {op: "trigger"}: a temporary adult (Genetics.MakeSim, temporary household) takes the doors' only lane with EA's
    //   LockRoutingLane and is destroyed (its row stays: OnReset/destroy never reach the portal's lane table). EA's private
    //   GetFreeRoutingLane then runs for the asker (hooked: elevgone looks before EA searches). A left row is removed as the
    //   fix does (OnLaneUnlocked, row out), the temporary household is removed.
    // elevcancelkeep_force {op: "setup", who}: doors, asker and a second Sim as the line's head, snapshot.
    //   {op: "trigger"}: the head's and then the asker's record are put in the doors' line (EA's QueueRecord), the asker gets
    //   UserCanceled (the cancel that arrives in the line), then EA's SimQueue.WaitForTurn runs as WaitInLine calls it
    //   (hooked; the asker is not at the head, so it answers no at once), then EA's WaitInLine step after a refusal with no
    //   timeout and no mid-route push (ClearExitReasons), then the lane search AcquireLane runs next (GetFreeRoutingLane,
    //   hooked: elevcancelkeep puts the cancel back). The records and the cancel are removed afterwards.
    // {op: "read"}: "line" = "<sw> force (switch off|on): hh on|off, <facts>, counters ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceElev()
        {
            Dispatcher.Register("elevgone_force", ForceElevGone);
            Dispatcher.Register("elevcancelkeep_force", ForceElevCancelKeep);
        }

        static Sim sFelSim, sFelHead;
        static ElevatorDoors sFelDoors;
        static int[] sFelC0;
        static string sFelWho = "", sFelFacts = "", sFelVerdict = "";

        const SimQueue.WaitBehavior kFelBehavior = SimQueue.WaitBehavior.DontPlayRouteFail | SimQueue.WaitBehavior.OrderByProximity;

        static int[] FelCounters(string step)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7372) throw new McpException(step + ": ts3fixes counters 7360-7372 missing (ts3fixes without elevgone loaded?)");
            return c;
        }

        static bool FelPick(Sim x, bool hh, Sim not)
        {
            if (x == null || x == not || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman || !x.SimDescription.TeenOrAbove || x.Household == null) return false;
            return hh ? x.Household == Household.ActiveHousehold : BoatGoneNpc(x);
        }

        // Shared setup: doors with a car (ground floor first), the asker, a fresh counter snapshot.
        static Dictionary<string, object> FelSetup(Args a, string step, bool head)
        {
            bool hh = a.Str("who", "npc") == "hh";
            ElevatorDoors doors = null;
            foreach (ElevatorDoors d in Sims3.Gameplay.Queries.GetObjects<ElevatorDoors>())
            {
                if (d == null || !d.InWorld || d.InteriorObj == null || !(d.PortalComponent is ElevatorDoors.ElevatorDoorsPortalComponent)) continue;
                if (doors == null || d.Level < doors.Level) doors = d;
            }
            if (doors == null) throw new McpException(step + " setup: no elevator doors with a car in this world (use a Bridgeport save)");
            Sim pick = null, other = null;
            foreach (Sim x in new List<Sim>(LotManager.Actors)) if (FelPick(x, hh, null)) { pick = x; break; }
            if (pick == null) throw new McpException(step + " setup: no teen+ human " + (hh ? "household" : "NPC") + " Sim in the world");
            if (head)
            {
                foreach (Sim x in new List<Sim>(LotManager.Actors)) if (FelPick(x, false, pick)) { other = x; break; }
                if (other == null) throw new McpException(step + " setup: no second teen+ human NPC for the line's head");
            }
            sFelSim = pick; sFelHead = other; sFelDoors = doors; sFelWho = hh ? "household" : "npc";
            sFelC0 = (int[])FelCounters(step).Clone(); sFelFacts = ""; sFelVerdict = "";
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = pick.FullName; r["doors"] = "ElevatorDoors 0x" + doors.ObjectId.Value.ToString("X") + " level " + doors.Level; r["who"] = sFelWho;
            if (other != null) r["head"] = other.FullName;
            return r;
        }

        delegate bool FelLaneFn(Sim s, Vector3 pos, bool checkForSims, Route.RouteOption options, out PortalComponent.LaneInfo info, out bool preferred);

        static bool FelFreeLane(PortalComponent pc, Sim s, Vector3 pos, out string outcome)
        {
            MethodInfo mFree = typeof(PortalComponent).GetMethod("GetFreeRoutingLane", BindingFlags.Instance | BindingFlags.NonPublic);
            if (mFree == null) throw new McpException("elevator force: PortalComponent.GetFreeRoutingLane not found");
            FelLaneFn free = (FelLaneFn)Delegate.CreateDelegate(typeof(FelLaneFn), pc, mFree);  // bind-ok: concrete; hooked, so Invoke would throw
            PortalComponent.LaneInfo info; bool preferred;
            try { bool got = free(s, pos, false, Route.RouteOption.None, out info, out preferred); outcome = got ? "lane given" : "lane refused"; return got; }
            catch (Exception e) { outcome = "threw " + e.GetType().Name; return false; }
        }

        static string FelCounterText(int[] c, int would, int fixd, int exempt, out int dW, out int dF, out int dX, out int dE)
        {
            dW = c[would] - sFelC0[would]; dF = c[fixd] - sFelC0[fixd]; dX = c[exempt] - sFelC0[exempt]; dE = c[7366] - sFelC0[7366];
            return "counters would +" + dW + " fixed +" + dF + " exempt +" + dX + " errors +" + dE;
        }

        static object FelRead(string sw, int would, int fixd, int exempt)
        {
            if (sFelC0 == null) throw new McpException(sw + "_force read: run setup and trigger first");
            int[] c = FelCounters(sw + "_force");
            int dW, dF, dX, dE;
            string counters = FelCounterText(c, would, fixd, exempt, out dW, out dF, out dX, out dE);
            string verdict = sFelVerdict.Length == 0 ? "NOBUG" : sFelVerdict;
            string line = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): hh " + (ModOn(sw + "hh") == true ? "on" : "off") + ", "
                + (sFelFacts.Length > 0 ? sFelFacts : "not triggered") + ", " + counters + "; verdict: " + verdict;
            DiagLine(line);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line; r["would"] = dW; r["fixed"] = dF; r["exempt"] = dX; r["errors"] = dE;
            return r;
        }

        static object ForceElevGone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup") return FelSetup(a, "elevgone_force", false);
            if (op != "trigger") return FelRead("elevgone", 7364, 7362, 7365);
            Sim s = sFelSim; ElevatorDoors doors = sFelDoors;
            if (s == null || s.HasBeenDestroyed || doors == null || doors.HasBeenDestroyed || sFelC0 == null) throw new McpException("elevgone_force trigger: run setup first");
            PortalComponent pc = doors.PortalComponent;
            FieldInfo fRows = typeof(PortalComponent).GetField("mLockedLaneIndices", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            IDictionary rows = fRows != null ? fRows.GetValue(pc) as IDictionary : null;
            if (rows == null) throw new McpException("elevgone_force trigger: PortalComponent lane table not found");
            if (rows.Count > 0) throw new McpException("elevgone_force trigger: the doors' lane is in use (" + rows.Count + " row(s)); run again later");
            Vector3 at = doors.Position + doors.ForwardVector * 1.5f;
            Household th = Household.Create();
            SimDescription td = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            th.Add(td);
            Sim b = td.Instantiate(at);
            string cleanup = "";
            try
            {
                if (b == null) throw new McpException("elevgone_force trigger: the temporary Sim was not made");
                bool prefSel;
                bool locked = pc.LockRoutingLane(b, at, false, Route.RouteOption.None, out prefSel);
                if (!locked) { b.Destroy(); throw new McpException("elevgone_force trigger: the temporary Sim did not get the doors' lane (obstructed?); run again later"); }
                PortalComponent.LaneInfo li = (PortalComponent.LaneInfo)rows[b];
                b.Destroy();
                if (!rows.Contains(b)) throw new McpException("elevgone_force trigger: the destroyed Sim's lane row was removed by the game (no bug state)");
                string outcome;
                bool got = FelFreeLane(pc, s, at, out outcome);
                bool rowLeft = rows.Contains(b);
                sFelFacts = s.FullName + " (" + sFelWho + ") at ElevatorDoors level " + doors.Level + ": temporary holder lane locked, destroyed; asker " + outcome
                    + ", destroyed holder's row " + (rowLeft ? "still there" : "freed");
                sFelVerdict = rowLeft && !got ? "BROKEN" : !rowLeft ? "FIXED" : "NOBUG";
                // test restore: the fix's own removal of a destroyed holder's row (OnLaneUnlocked, then the row out)
                if (rowLeft)
                {
                    try { pc.OnLaneUnlocked(b, li); }
                    catch (Exception e) { cleanup = "; cleanup OnLaneUnlocked threw " + e.GetType().Name; }
                    finally { rows.Remove(b); }
                }
            }
            finally
            {
                try { th.Remove(td); td.Dispose(); th.Destroy(); }
                catch (Exception e) { cleanup += "; temporary household cleanup threw " + e.GetType().Name; }
            }
            sFelFacts += cleanup;
            Dictionary<string, object> r = Util.Obj();
            r["facts"] = sFelFacts;
            return r;
        }

        static object ForceElevCancelKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup") return FelSetup(a, "elevcancelkeep_force", true);
            if (op != "trigger") return FelRead("elevcancelkeep", 7370, 7369, 7371);
            Sim s = sFelSim, h = sFelHead; ElevatorDoors doors = sFelDoors;
            if (s == null || s.HasBeenDestroyed || h == null || h.HasBeenDestroyed || doors == null || doors.HasBeenDestroyed || sFelC0 == null)
                throw new McpException("elevcancelkeep_force trigger: run setup first");
            SimQueue line = doors.Line;
            FieldInfo fQ = typeof(SimQueue).GetField("mQueue", BindingFlags.Instance | BindingFlags.NonPublic);
            Type tRec = typeof(SimQueue).GetNestedType("QueueRecord", BindingFlags.NonPublic | BindingFlags.Public);
            IList q = fQ != null && line != null ? fQ.GetValue(line) as IList : null;
            if (q == null || tRec == null) throw new McpException("elevcancelkeep_force trigger: the doors' line (SimQueue.mQueue / QueueRecord) not found");
            if (q.Count > 0) throw new McpException("elevcancelkeep_force trigger: the doors' line has " + q.Count + " record(s); run again later");
            Vector3 at = doors.Position + doors.ForwardVector * 1.5f;
            InteractionInstance ii = Terrain.GoHere.GetSingleton(s, at).CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ii == null) throw new McpException("elevcancelkeep_force trigger: no interaction for the asker");
            float timeout = SimClock.ElapsedTime(TimeUnit.Minutes) + 60f;
            object rHead = Activator.CreateInstance(tRec, new object[] { h, timeout, kFelBehavior });
            object rAsker = Activator.CreateInstance(tRec, new object[] { s, timeout, kFelBehavior });
            q.Add(rHead); q.Add(rAsker);
            bool hadCancel = s.HasExitReason(ExitReason.UserCanceled);
            string cleanup = "";
            try
            {
                s.AddExitReason(ExitReason.UserCanceled);
                bool got = line.WaitForTurn(ii, doors, kFelBehavior, ExitReason.Default | ExitReason.MidRoutePushRequested, ElevatorInterior.ElevatorSimQueueWaitBeforeTeleportSkipTime);
                if (got) { sFelFacts = s.FullName + " (" + sFelWho + "): the line answered yes (no refusal)"; sFelVerdict = "NOBUG"; }
                else
                {
                    s.ClearExitReasons();  // EA's WaitInLine after a refusal without TimedOut / MidRoutePushRequested
                    string outcome;
                    FelFreeLane(doors.PortalComponent, s, at, out outcome);  // AcquireLane's lane search, same tick
                    bool kept = s.HasExitReason(ExitReason.UserCanceled);
                    sFelFacts = s.FullName + " (" + sFelWho + ") at ElevatorDoors level " + doors.Level + ": line refused behind " + h.FullName
                        + ", UserCanceled set in the line, after ClearExitReasons and the lane search (" + outcome + "): cancel " + (kept ? "kept" : "lost");
                    sFelVerdict = kept ? "FIXED" : "BROKEN";
                }
            }
            finally
            {
                try { q.Remove(rHead); q.Remove(rAsker); if (!hadCancel) s.RemoveExitReason(ExitReason.UserCanceled); }
                catch (Exception e) { cleanup = "; cleanup threw " + e.GetType().Name; }
            }
            sFelFacts += cleanup;
            Dictionary<string, object> r = Util.Obj();
            r["facts"] = sFelFacts;
            return r;
        }
    }
}
