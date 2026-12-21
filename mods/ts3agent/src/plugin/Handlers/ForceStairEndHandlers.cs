using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro of ts3fixes stairend / stairendhh (repro stairend-force, docs/999): EA's lane-start pick of a straight
    // flight asked for a Sim standing one level above the flight's bottom end. Test set-up only; nothing moves.
    // stairend_force {op: "setup", who: "npc"|"hh"}: picks a human Sim (npc: not in the active household, not selectable;
    //   hh: the active household) and a straight flight in the world whose two ends are on different levels and for which
    //   EA's 3D pick, at preferredPos = the bottom end raised to the top end's level and 0.5 m further out, is the bottom end
    //   (the other level); snapshots the counters. Throws when no such flight exists.
    // {op: "trigger"}: calls Stairs.StairsPortalComponent.GetStartSlotsForApproachingSim (the hooked EA method, as
    //   PortalComponent.GetFreeRoutingLane / LockRoutingLane do) with that Sim and preferredPos.
    // {op: "read"}: "line" = "stairend force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas
    //   (BROKEN: the list starts at the bottom end, the other level; FIXED: at the top end, the Sim's level).
    public static partial class Handlers
    {
        static void RegisterForceStairEnd() { Dispatcher.Register("stairend_force", ForceStairEnd); }

        static Sim sFseSim;
        static Stairs sFseStairs;
        static Vector3 sFsePos;
        static int[] sFseC0;
        static string sFseWho = "", sFseFacts = "", sFseVerdict = "";

        static int[] FseCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7724) throw new McpException("stairend_force: ts3fixes counters 7720-7724 missing (ts3fixes without stairend loaded?)");
            return c;
        }

        static object ForceStairEnd(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FseCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                bool hh = a.Str("who", "npc") == "hh";
                Sim pick = null;
                foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman || !x.SimDescription.TeenOrAbove || x.Household == null) continue;
                    bool inHh = x.Household == Household.ActiveHousehold;
                    if (hh ? inHh : (!inHh && !x.IsSelectable)) { pick = x; break; }
                }
                if (pick == null) throw new McpException("stairend_force setup: no teen+ human " + (hh ? "household" : "NPC") + " Sim in the world");
                CASAgeGenderFlags ags = pick.SimDescription.AgeGenderSpecies;
                Stairs st = null;
                Vector3 pos = Vector3.Zero, b = Vector3.Zero, t = Vector3.Zero;
                foreach (Stairs o in Sims3.Gameplay.Queries.GetObjects<Stairs>())
                {
                    if (o == null || o.HasBeenDestroyed || !o.InWorld || !(o.PortalComponent is Stairs.StairsPortalComponent)) continue;
                    b = o.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Bottom0, ags, false);
                    t = o.GetPositionOfSlot(Stairs.RoutingSlots.Stairs_Top0, ags, false);
                    if (t.y - b.y < 2f) continue;  // not a full level flight
                    Vector3 d = new Vector3(b.x - t.x, 0f, b.z - t.z);
                    float h = (float)Math.Sqrt(d.x * d.x + d.z * d.z);
                    if (h < 0.1f) continue;
                    Vector3 p = new Vector3(b.x + d.x / h * 0.5f, t.y, b.z + d.z / h * 0.5f);
                    if ((p - b).LengthSqr() <= (p - t).LengthSqr()) { st = o; pos = p; break; }  // EA's own test picks the bottom end
                }
                if (st == null) throw new McpException("stairend_force setup: no straight flight in the world where EA's 3D pick takes the other-level end");
                sFseSim = pick; sFseStairs = st; sFsePos = pos; sFseWho = hh ? "household" : "npc";
                sFseC0 = (int[])c.Clone(); sFseFacts = ""; sFseVerdict = "";
                r["sim"] = pick.FullName; r["who"] = sFseWho; r["stairs"] = st.ObjectId.Value;
                r["bottom_y"] = b.y; r["top_y"] = t.y; r["pos_y"] = pos.y;
                return r;
            }
            if (op == "trigger")
            {
                if (sFseSim == null || sFseStairs == null || sFseStairs.HasBeenDestroyed || sFseSim.HasBeenDestroyed) throw new McpException("stairend_force trigger: run setup first (Sim or flight gone)");
                Stairs.StairsPortalComponent pc = sFseStairs.PortalComponent as Stairs.StairsPortalComponent;
                bool preferred = false;
                List<Slot> l = pc.GetStartSlotsForApproachingSim(sFseSim, sFsePos, ref preferred);
                if (l == null || l.Count == 0) throw new McpException("stairend_force trigger: no start slots came back");
                bool top = l[0] == Stairs.RoutingSlots.Stairs_Top0, bottom = l[0] == Stairs.RoutingSlots.Stairs_Bottom0;
                sFseFacts = sFseSim.FullName + " (" + sFseWho + ") one level up over the bottom end of flight " + sFseStairs.ObjectId.Value + ": start " + (top ? "top end (own level)" : bottom ? "bottom end (other level)" : "slot " + (uint)l[0]) + ", lanes " + l.Count;
                sFseVerdict = top ? "FIXED" : bottom ? "BROKEN" : "NOBUG";
                r["facts"] = sFseFacts;
                return r;
            }
            if (sFseC0 == null) throw new McpException("stairend_force read: run setup and trigger first");
            int dWould = c[7721] - sFseC0[7721], dFixed = c[7720] - sFseC0[7720], dExempt = c[7722] - sFseC0[7722], dAsks = c[7723] - sFseC0[7723], dErr = c[7724] - sFseC0[7724];
            bool on = ModOn("stairend") == true;
            string verdict = sFseVerdict.Length == 0 || dAsks == 0 ? "NOBUG" : sFseVerdict;
            string line = "stairend force (switch " + (on ? "on" : "off") + "): hh " + (ModOn("stairendhh") == true ? "on" : "off") + ", " + (sFseFacts.Length > 0 ? sFseFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " exempt +" + dExempt + " asks +" + dAsks + " errors +" + dErr + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["exempt"] = dExempt; r["errors"] = dErr;
            return r;
        }
    }
}
