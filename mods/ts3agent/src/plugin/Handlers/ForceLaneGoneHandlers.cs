using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro of ts3fixes lanegone / lanegonehh (repro lanegone-force, docs/989): a door lane row left by a destroyed Sim.
    // Test set-up only.
    // lanegone_force {op: "setup", who: "npc"|"hh"}: picks an idle teen+ human asker (npc: non-active household, not
    //   selectable; hh: the active household) and the first door of the active household's lot, snapshots counters.
    // {op: "trigger"}: a temporary adult (Genetics.MakeSim in a temporary household) is made beyond the door, takes the
    //   door's lane with EA's PortalComponent.LockRoutingLane from that side, and is destroyed (its row stays: the bug).
    //   Then EA's private GetFreeRoutingLane runs for the asker from the other side (hooked: lanegone sees it). Any lane the
    //   asker got is freed, a stale row left is cleared with EA's FreeAllRoutingLanes, the temporary household is removed.
    // {op: "run", who}: setup, trigger and read in one command (the repro uses this).
    // {op: "read"}: "line" = "lanegone force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        delegate bool LgFreeLaneFn(Sim s, Vector3 preferredPos, bool checkForSims, Route.RouteOption routeOptions, out PortalComponent.LaneInfo laneInfo, out bool preferredLaneSelected);

        static void RegisterForceLaneGone() { Dispatcher.Register("lanegone_force", ForceLaneGone); }

        static Sim sFlgSim;
        static Door sFlgDoor;
        static int[] sFlgC0;
        static string sFlgWho = "", sFlgFacts = "", sFlgVerdict = "";

        static int[] FlgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7205) throw new McpException("lanegone_force: ts3fixes counters 7200-7205 missing (ts3fixes without lanegone loaded?)");
            return c;
        }

        static object ForceLaneGone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FlgCounters();
            Dictionary<string, object> r = Util.Obj();
            bool run = op == "run";
            if (op == "setup" || run)
            {
                bool hh = a.Str("who", "npc") == "hh";
                Lot lot = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                if (lot == null) throw new McpException("lanegone_force setup: the active household has no home lot");
                Door door = null;
                foreach (Door d in lot.GetObjects<Door>()) if (d.PortalComponent != null && d.InWorld) { door = d; break; }
                if (door == null) throw new McpException("lanegone_force setup: no door on " + lot.Name);
                Sim pick = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                {
                    if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman || !x.SimDescription.TeenOrAbove || x.Household == null) continue;
                    if (hh ? x.Household == Household.ActiveHousehold : BoatGoneNpc(x)) { pick = x; break; }
                }
                if (pick == null) throw new McpException("lanegone_force setup: no teen+ human " + (hh ? "household" : "NPC") + " Sim in the world");
                sFlgSim = pick; sFlgDoor = door; sFlgWho = hh ? "household" : "npc";
                sFlgC0 = (int[])c.Clone(); sFlgFacts = ""; sFlgVerdict = "";
                r["door"] = door.GetType().Name; r["who"] = sFlgWho;
                if (!run) return r;
            }
            if (op == "trigger" || run)
            {
                Sim s = sFlgSim; Door door = sFlgDoor;
                if (s == null || s.HasBeenDestroyed || door == null || door.HasBeenDestroyed) throw new McpException("lanegone_force trigger: run setup first");
                PortalComponent pc = door.PortalComponent;
                FieldInfo fRows = typeof(PortalComponent).GetField("mLockedLaneIndices", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                MethodInfo mFree = typeof(PortalComponent).GetMethod("GetFreeRoutingLane", BindingFlags.Instance | BindingFlags.NonPublic);
                IDictionary rows = fRows != null ? fRows.GetValue(pc) as IDictionary : null;
                if (rows == null || mFree == null) throw new McpException("lanegone_force trigger: PortalComponent lane table or GetFreeRoutingLane not found");
                if (rows.Count > 0) throw new McpException("lanegone_force trigger: the door's lanes are in use (" + rows.Count + " row(s)); run again later");
                Vector3 fwd = door.ForwardVector;
                Vector3 far = door.Position + fwd * 1.5f, near = door.Position - fwd * 1.5f;
                Household th = Household.Create();
                SimDescription td = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                th.Add(td);
                Sim b = td.Instantiate(far);
                if (b == null) { th.Remove(td); td.Dispose(); th.Destroy(); throw new McpException("lanegone_force trigger: the temporary Sim was not made"); }
                bool prefSel;
                bool locked = pc.LockRoutingLane(b, far, false, Route.RouteOption.None, out prefSel);
                b.Destroy();
                bool stale = locked && rows.Contains(b);
                string outcome = "not asked";
                bool gotLane = false;
                if (stale)
                {
                    LgFreeLaneFn free = (LgFreeLaneFn)Delegate.CreateDelegate(typeof(LgFreeLaneFn), pc, mFree);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    PortalComponent.LaneInfo li; bool pref;
                    try { gotLane = free(s, near, false, Route.RouteOption.None, out li, out pref); outcome = gotLane ? "lane given" : "lane refused"; }
                    catch (Exception e) { outcome = "threw " + e.GetType().Name; }
                }
                bool rowLeft = rows.Contains(b);
                sFlgFacts = "asker (" + sFlgWho + ") at " + door.GetType().Name + ": temporary holder lane " + (locked ? "locked" : "NOT locked") + ", destroyed; asker " + outcome
                    + ", destroyed holder's row " + (rowLeft ? "still there" : "freed");
                sFlgVerdict = !stale ? "NOBUG" : (rowLeft && !gotLane) ? "BROKEN" : (!rowLeft && gotLane) ? "FIXED" : "NOBUG";
                // test restore: GetFreeRoutingLane only picks a lane (it locks nothing); clear a left row as a portal reset does
                if (rowLeft) { try { pc.FreeAllRoutingLanes(); } catch (Exception) { } }
                try { th.Remove(td); } catch (Exception) { }
                try { td.Dispose(); } catch (Exception) { }
                try { th.Destroy(); } catch (Exception) { }
                r["facts"] = sFlgFacts;
                if (!run) return r;
            }
            if (sFlgC0 == null) throw new McpException("lanegone_force read: run setup and trigger first");
            int dW = c[7202] - sFlgC0[7202], dF = c[7201] - sFlgC0[7201], dE = c[7205] - sFlgC0[7205], dX = c[7203] - sFlgC0[7203], dR = c[7204] - sFlgC0[7204];
            string verdict = sFlgVerdict.Length == 0 ? "NOBUG" : sFlgVerdict;
            string line = "lanegone force (switch " + (ModOn("lanegone") == true ? "on" : "off") + "): hh " + (ModOn("lanegonehh") == true ? "on" : "off") + ", "
                + (sFlgFacts.Length > 0 ? sFlgFacts : "not triggered") + ", counters would +" + dW + " fixed +" + dF + " exempt +" + dX + " errors +" + dE + " retry ok +" + dR + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line; r["would"] = dW; r["fixed"] = dF; r["exempt"] = dX; r["errors"] = dE;
            return r;
        }
    }
}
