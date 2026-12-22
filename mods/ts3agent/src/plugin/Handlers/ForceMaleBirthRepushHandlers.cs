using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // malebirthrepush_force (repro malebirthrepush-force, docs/5002): a male alien pregnancy whose birth interaction is lost
    // is never born (EA deletes it in HaveBabyHome.Cleanup, or leaves the buff paused for good).
    //   {op: "setup"}    picks an NPC man (young adult or older, not selectable, not in the active household, with a home
    //                    lot, no MalePregnancy yet) and gives him EA's MalePregnancy buff (BuffManager.AddElement).
    //   {op: "cancel"}   case (a): sets the buff's timeout to 0.5 and calls EA's own OnTimeOutUpdated, which pauses the buff
    //                    and AddNexts MaleHaveBabyHome; then cancels that queued birth (InteractionQueue.CancelInteraction,
    //                    which runs EA's Cleanup). Notes whether the buff survived.
    //   {op: "pause"}    case (b): a birth lost without Cleanup: the buff paused at timeout 1 and no birth queued.
    //                    The next step calls ts3fixes' hourly pass (Fixes.MaleBirthRepushPassNow) through reflect_call.
    //   {op: "read"}     line "malebirthrepush force (switch off|on): ...; verdict: BROKEN|FIXED|NOCASE".
    //                    BROKEN = (a) the buff removed (pregnancy deleted) and would up; FIXED = (a) the buff kept and
    //                    unpaused, (b) unpaused, fixed up by 2.
    //   {op: "undo"}     removes the buff first (so the hook leaves EA's Cleanup alone), then cancels any queued birth.
    public static partial class Handlers
    {
        static void RegisterForceMaleBirthRepush() { Dispatcher.Register("malebirthrepush_force", ForceMaleBirthRepush); }

        const int kMbfFixed = 43620, kMbfWould = 43621, kMbfErr = 43622;
        static Sim sMbfMan;
        static int[] sMbfBase;
        static string sMbfA = "not run";

        static int[] MbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMbfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string MbfState()
        {
            BuffInstance bi = sMbfMan.BuffManager.GetElement(BuffNames.MalePregnancy);
            return bi == null ? "removed" : bi.mTimeoutPaused ? "paused" : "running";
        }

        static object ForceMaleBirthRepush(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                MbfUndo();
                sMbfMan = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || !s.IsMale || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.YoungAdultOrAbove || s.LotHome == null || s.BuffManager == null || s.InteractionQueue == null) continue;
                    if (s.Household == null || s.Household == Household.ActiveHousehold || s.BuffManager.HasElement(BuffNames.MalePregnancy)) continue;
                    sMbfMan = s; break;
                }
                if (sMbfMan == null) throw new McpException("malebirthrepush_force: no NPC man with a home lot in the world");
                sMbfMan.BuffManager.AddElement(BuffNames.MalePregnancy, Origin.None);
                if (!sMbfMan.BuffManager.HasElement(BuffNames.MalePregnancy)) throw new McpException("malebirthrepush_force: EA refused the MalePregnancy buff");
                sMbfBase = (int[])MbfCounters().Clone();
                sMbfA = "not run";
                Dictionary<string, object> r = Util.Obj(); r["man"] = sMbfMan.FullName; return r;
            }
            if (op == "undo") { bool had = MbfUndo(); Dictionary<string, object> u = Util.Obj(); u["removed"] = had; return u; }
            if (sMbfMan == null || sMbfBase == null) throw new McpException("malebirthrepush_force: run op setup first");
            BuffInstance b = sMbfMan.BuffManager.GetElement(BuffNames.MalePregnancy);
            if (op == "cancel")
            {
                if (b == null) throw new McpException("malebirthrepush_force: the buff is gone before the case");
                b.mTimeoutCount = 0.5f;
                b.OnTimeOutUpdated();  // EA: pause the buff, AddNext MaleHaveBabyHome
                InteractionInstance birth = null;
                foreach (InteractionInstance ii in sMbfMan.InteractionQueue.InteractionList)
                    if (ii is Pregnancy.HaveBabyHome) birth = ii;
                if (birth == null) throw new McpException("malebirthrepush_force: EA's OnTimeOutUpdated queued no birth");
                sMbfMan.InteractionQueue.CancelInteraction(birth, false);  // EA's Cleanup runs
                sMbfA = "birth cancelled, buff " + MbfState();
                Dictionary<string, object> t = Util.Obj(); t["a"] = sMbfA; return t;
            }
            if (op == "pause")
            {
                if (b == null) { sMbfMan.BuffManager.AddElement(BuffNames.MalePregnancy, Origin.None); b = sMbfMan.BuffManager.GetElement(BuffNames.MalePregnancy); }
                if (b == null) throw new McpException("malebirthrepush_force: no MalePregnancy buff for case (b)");
                sMbfMan.InteractionQueue.CancelAllInteractionsByType(AlienUtils.MaleHaveBabyHome.MaleHaveBabyHomeSingleton);
                b = sMbfMan.BuffManager.GetElement(BuffNames.MalePregnancy);
                b.mTimeoutCount = 1f;
                sMbfMan.BuffManager.PauseBuff(BuffNames.MalePregnancy);  // the state OnTimeOutUpdated leaves when the push is lost
                Dictionary<string, object> p = Util.Obj(); p["b"] = "buff " + MbfState() + ", no birth queued"; return p;
            }
            if (op != "read") throw new McpException("malebirthrepush_force: op setup|cancel|pause|read|undo");
            int[] c = MbfCounters();
            int would = c[kMbfWould] - sMbfBase[kMbfWould], fixd = c[kMbfFixed] - sMbfBase[kMbfFixed], err = c[kMbfErr] - sMbfBase[kMbfErr];
            string bState = MbfState();
            bool? on = ModOn("malebirthrepush");
            bool aLost = sMbfA.EndsWith("removed"), aKept = sMbfA.EndsWith("running");
            string verdict = err > 0 ? "NOCASE" : aLost && would >= 2 && fixd == 0 && bState == "paused" ? "BROKEN"
                : aKept && fixd >= 2 && would == 0 && bState == "running" ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "malebirthrepush force (switch " + (on == true ? "on" : "off") + "): " + sMbfMan.FullName + "; (a) " + sMbfA + "; (b) after the hourly pass buff "
                + bState + "; lost births seen " + would + ", recovered " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43621"] = would; res["fixed_43620"] = fixd; res["errors_43622"] = err;
            return res;
        }

        static bool MbfUndo()
        {
            if (sMbfMan == null || sMbfMan.HasBeenDestroyed || sMbfMan.BuffManager == null) return false;
            bool had = sMbfMan.BuffManager.HasElement(BuffNames.MalePregnancy);
            sMbfMan.BuffManager.RemoveElement(BuffNames.MalePregnancy);
            sMbfMan.InteractionQueue.CancelAllInteractionsByType(AlienUtils.MaleHaveBabyHome.MaleHaveBabyHomeSingleton);
            return had;
        }
    }
}
