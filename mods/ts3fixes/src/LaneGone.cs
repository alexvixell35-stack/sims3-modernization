using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lanegone / lanegonehh (docs/989, default off). EA bug: PortalComponent.mLockedLaneIndices keeps one row per Sim
    // holding a lane; the only removals are FreeRoutingLane (the Sim's OnRouteActionsFinished) and FreeAllRoutingLanes
    // (portal reset). [verified, ilspycmd PortalComponent] A Sim object destroyed while it holds a lane leaves its row for
    // good, and GetFreeRoutingLane refuses the lane to every Sim that starts at the other end (mLaneSlots[0] != nearestSlot):
    // each of them walks to the waiting spot, asks for 20 sim-minutes and gives up. Logs: 63 such waits at two house front
    // doors (1,396 sim-minutes, every one "gave up", holder "(gone)") in 2 of 204 route storms with sharelanes on.
    // Fix as EA wrote it elsewhere: ElevatorPortalComponent.OnLaneUnlocked already handles a holder whose object is not
    // valid (Objects.IsValid(s.ObjectId)). When the game refuses a lane and the table holds rows of Sims whose native
    // object no longer exists, those rows are freed as FreeRoutingLane frees them (OnLaneUnlocked, which closes a door
    // leaf; row out; use list), and the game's own search runs once more. No Sim is moved, no lane rule is relaxed.
    // Exact portal types only (ShlKind: stairs, door, gate, ladder, spiral stairs, pool ladder).
    // Scope: every asking Sim, household and selected too (ShlScope, docs/1024: an EA bug fix without teleport, faked result
    // or save change has no household exemption). lanegonehh is only printed, it decides nothing; exempt stays 0.
    // Counters 7200-7205: refusals with stale rows / rows freed / would (off) / exempt / the game's second search gave a
    // lane / errors. Check: the ShareLanesCheck result line ends with them; LaneGoneCheck result logs "lanegone result (switch
    // on|off): would 7202=n, fixed 7201=n, errors 7205=n, ...". Forced repro lanegone-force.
    public static partial class Fixes
    {
        const int kLgnRefusals = 7200, kLgnFreed = 7201, kLgnWould = 7202, kLgnExempt = 7203, kLgnRetryOk = 7204, kLgnErrors = 7205;
        static string sLgnLast = "";

        // Called by ShlLaneHook.FreeLaneHook after the game refused `asker` a lane of `pc`. True: rows were freed, ask again.
        static bool LgnFree(PortalComponent pc, Sim asker)
        {
            int[] c = PatchCounters();
            try
            {
                IDictionary d = sShlLocked == null || pc == null ? null : sShlLocked.GetValue(pc) as IDictionary;
                if (d == null || d.Count == 0 || asker == null) return false;
                List<Sim> stale = null;
                foreach (DictionaryEntry e in d)
                {
                    Sim o = e.Key as Sim;
                    if (!LaneGoneCore.Stale(o != null, o == asker, o != null && Sims3.SimIFace.Objects.IsValid(o.ObjectId))) continue;
                    if (stale == null) stale = new List<Sim>();
                    stale.Add(o);
                }
                int dec = LaneGoneCore.Decide(stale == null ? 0 : stale.Count, ShortcutOn("lanegone"), ShlScope(asker, ShortcutOn("lanegonehh")));
                if (dec == LaneGoneCore.kKeep) return false;
                c[kLgnRefusals]++;
                if (dec == LaneGoneCore.kWould) { c[kLgnWould]++; return false; }
                if (dec == LaneGoneCore.kExempt) { c[kLgnExempt]++; return false; }
                foreach (Sim o in stale)
                {
                    PortalComponent.LaneInfo li = (PortalComponent.LaneInfo)d[o];
                    try { pc.OnLaneUnlocked(o, li); }   // the game's order: unlock hook first (a door closes its leaf), then the row
                    catch (ResetException) { throw; }
                    catch (Exception e) { LgnError(e); }
                    finally { d.Remove(o); }
                    try { if (pc.Owner != null && pc.Owner.IsActorUsingMe(o)) pc.Owner.RemoveFromUseList(o); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LgnError(e); }
                    c[kLgnFreed]++;
                }
                sLgnLast = "lanegone: " + asker.FullName + " " + ShlWho(asker) + ": freed " + stale.Count + " lane row(s) of destroyed Sims at "
                    + (pc.Owner == null ? "?" : pc.Owner.GetType().Name + " 0x" + pc.Owner.ObjectId.Value.ToString("X"));
                if (c[kLgnFreed] <= 8 || ShortcutOn("lanewaitlog")) DiagLine(sLgnLast);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LgnError(e); }
            return false;
        }

        static void LgnError(Exception e)
        {
            int[] c = PatchCounters();
            c[kLgnErrors]++;
            if (c[kLgnErrors] <= 3) DiagLine("lanegone: error: " + e.GetType().Name + ": " + e.Message);
        }

        static string LgnCheck()
        {
            int[] c = PatchCounters();
            return "lanegone " + (ShortcutOn("lanegone") ? "on" : "off") + (ShortcutOn("lanegonehh") ? " (+hh)" : "")
                + ": refusals with rows of destroyed Sims " + c[kLgnRefusals] + ", rows freed " + c[kLgnFreed] + ", second search ok " + c[kLgnRetryOk]
                + ", would " + c[kLgnWould] + ", exempt " + c[kLgnExempt] + ", errors " + c[kLgnErrors]
                + (sLgnLast.Length > 0 ? "; last: " + sLgnLast : "");
        }

        // LaneGoneCheck run|result (docs/989): result also writes the line to the log (queue logRequire reads ts3native.log).
        public static object LaneGoneCheck(string what)
        {
            int[] c = PatchCounters();
            string line = "lanegone result (switch " + (ShortcutOn("lanegone") ? "on" : "off") + "): would " + kLgnWould + "=" + c[kLgnWould]
                + ", fixed " + kLgnFreed + "=" + c[kLgnFreed] + ", errors " + kLgnErrors + "=" + c[kLgnErrors] + ", exempt " + kLgnExempt + "=" + c[kLgnExempt]
                + ", refusals " + kLgnRefusals + "=" + c[kLgnRefusals] + ", retry ok " + kLgnRetryOk + "=" + c[kLgnRetryOk] + "; hh " + (ShortcutOn("lanegonehh") ? "on" : "off");
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "lanegone <run|result>";
            return LgnCheck();
        }
    }
}
