using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using GF = Sims3.Gameplay.Gameflow;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Agent
{
    // meteor_lot (docs/1036, TEST ONLY, never in a release package): EA's own random meteor draw limited to one safe loaded lot plus
    // born (clouded) decoy lots, so ts3fixes kCloudedMeteorSkip is really passed. NO IMPACT, EVER: the blast spread is unbounded
    // (REA 1.67), so the meteor is destroyed in the same call that made it (zero sim ticks, first lightning is >= 3 sim min away).
    // It tests the random lot draw, not the landing. Constants and pure rules: MeteorTargetCore.cs.
    //   {op: pick}                                    read only: target and decoys, or "hollow: <reason>"
    //   {op: fire, lot: "0x<16 hex>", decoys: 8, switch: on|off}   checks, narrows the draw, calls MeteorShower.SpawnMeteorShowerOnRandomLot
    //            once, destroys the meteor at once; switch off turns kCloudedMeteorSkip off for the call only; impact:true is refused
    //   {op: status}                                  state, evidence     {op: abort}  destroys our meteor if one is left
    // Household, selected-Sim and unknown-scope Sims are never on the target or a decoy lot; unreadable counts as unsafe.
    // Throwaway game only: never save (persisted alarms after a save are inferred).
    public static partial class Handlers
    {
        static void RegisterMeteorLot() { Dispatcher.Register("meteor_lot", MeteorLotCmd); }

        sealed class MlState
        {
            public string State = "idle", Reason = "", Verdict = "", Evidence = "";
            public ulong Target; public List<ulong> Decoys = new List<ulong>(); public ulong Drawn;
            public bool Probe, SwitchOn = true, Destroyed;
            public string RestoreFail = "", SpawnError = "";
            public int CounterBefore, CounterAfter, HookCalls, Made, DestroyErrors, Left; public float ElapsedMin; public Vector3 Pos;
        }
        static MlState sMl = new MlState();
        static Dictionary<ulong, bool> sMlSet; static bool sMlArmed;   // the narrowed draw: set of allowed lots, armed only inside fire
        static bool sMlSurvivor;   // a meteor survived our destroy: every later fire is refused as FAIL, the game is paused and must end unsaved
        static bool sMlSpawn; static int sMlHookCalls; static ulong sMlLastDrawn;   // draws made during the spawn call (the hook's own call site)

        // ts3fixes helpers, bound at run time: an unbound helper refuses the pick
        static MethodInfo MlFix(string m) { Type f = FindType("Ts3Fixes.Fixes"); return f == null ? null : f.GetMethod(m, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); }
        static bool MlBorn(ulong id) { MethodInfo m = MlFix("CbIndex"); if (m == null) throw new McpException("no Ts3Fixes.Fixes.CbIndex"); return (int)m.Invoke(null, new object[] { id }) >= 0; }
        static bool MlOut(ulong id) { MethodInfo m = MlFix("HpClouded"); if (m == null) throw new McpException("no Ts3Fixes.Fixes.HpClouded"); return (bool)m.Invoke(null, new object[] { id }); }
        static int MlCounter() { MethodInfo m = MlFix("PatchCounters"); if (m == null) throw new McpException("no Ts3Fixes.Fixes.PatchCounters"); int[] c = m.Invoke(null, null) as int[]; if (c == null) throw new McpException("PatchCounters not int[]"); return c[6014]; }

        static bool MlOwnedOrHome(Lot l)
        {
            Household h = Household.ActiveHousehold;
            if (h == null) return true;
            return l.Household == h || h.LotHome == l || (l.Household != null && l.Household.IsActive);
        }

        // "" = safe; else the reason. Any Sim on the lot refuses it (household, selected and unknown scope are all Sims here). A decoy
        // (born) lot passes the same household, ownership and Sim rules, only "not loaded" is reversed.
        static string MlUnsafe(Lot lot, bool decoy)
        {
            try
            {
                if (lot == null) return "no lot";
                if (Household.ActiveHousehold == null) return "no active household";
                if (lot.IsWorldLot) return "world lot";
                if (lot.Household != null) return "lot has a household";
                if (MlOwnedOrHome(lot)) return "household home or owned";
                if (lot.IsActive || lot == LotManager.ActiveLot) return "active lot";
                if (lot.IsApartmentLot || lot.IsDormitoryLot) return "apartment or dormitory lot";
                if (decoy) { if (!MlBorn(lot.LotId)) return "decoy not born"; }
                else if (MlOut(lot.LotId) || MlBorn(lot.LotId)) return "not loaded";
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    if (s.LotCurrent == lot) return "Sim on the lot";
                }
                return "";
            }
            catch (McpException) { throw; }
            catch (Exception e) { return "unreadable: " + e.GetType().Name; }
        }

        static List<Lot> MlTargets(out List<Lot> born, out string why)
        {
            List<Lot> ok = new List<Lot>(); born = new List<Lot>(); why = "";
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot) continue;
                try
                {
                    if (MlBorn(l.LotId)) { if (MlUnsafe(l, true) == "") born.Add(l); continue; }
                    if (MlUnsafe(l, false) == "") ok.Add(l);
                }
                catch (McpException) { throw; }
                catch (Exception) { }
            }
            if (ok.Count == 0) why = "no safe loaded lot";
            else if (born.Count == 0) why = "no born decoy lot";
            return ok;
        }

        static object MeteorLotCmd(Args a)
        {
            string op = a.Str("op", "status");
            if (op == "status") return MlStatus();
            RequireLive();
            if (op == "pick") return MlPick();
            if (op == "abort") { MlDestroyAllCmd(); return MlStatus(); }
            if (op == "fire") return MlFire(a);
            throw new McpException("op: pick, fire, status or abort");
        }

        static object MlPick()
        {
            List<Lot> born; string why; List<Lot> ok = MlTargets(out born, out why);
            Dictionary<string, object> r = Util.Obj();
            if (why != "") { r["hollow"] = "hollow: " + why; r["safe"] = ok.Count; r["born"] = born.Count; return r; }
            r["target"] = "0x" + ok[0].LotId.ToString("X16"); r["safe"] = ok.Count; r["born"] = born.Count;
            return r;
        }

        // the narrowed draw: EA's SelectRandomLot (no world lot, caller's predicate, uniform) plus the set. Swapped in only inside fire.
        // Draws made during the spawn call are recorded: they are the hook's own call (or EA's body when the switch is off).
        public static Lot MlSelectRandomLot(LotManager.LotPredicate predicate)
        {
            List<Lot> list = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
                if (!l.IsWorldLot && MeteorTargetCore.FilterPass(sMlArmed, sMlSet != null && sMlSet.ContainsKey(l.LotId)) && (predicate == null || predicate(l))) list.Add(l);
            Lot r = list.Count > 0 ? RandomUtil.GetRandomObjectFromList(list) : null;
            if (sMlSpawn) { sMlHookCalls++; sMlLastDrawn = r != null ? r.LotId : 0; }
            return r;
        }

        static object MlFire(Args a)
        {
            MlState st = new MlState(); sMl = st;
            string refusal = MeteorTargetCore.ImpactRefusal(a.Bool("impact", false));
            if (refusal != "") return MlRefuse(st, refusal);
            string sw = a.Str("switch", "on"); st.SwitchOn = sw != "off";
            if (a.Str("lot", "") == "") throw new McpException("fire needs lot (from pick)");
            st.Target = Convert.ToUInt64(a.Str("lot").Replace("0x", ""), 16);
            int decoys = (int)Math.Min(a.Long("decoys", MeteorTargetCore.DecoysDefault), MeteorTargetCore.DecoysMax);
            if (sMlSurvivor) return MlFail(st, "an earlier meteor survived destroy: end the game without saving");
            if (MlCount() != 0) return MlRefuse(st, "a MeteorShower already exists");
            Lot target = LotManager.GetLot(st.Target);
            List<Lot> born; string why; List<Lot> ok = MlTargets(out born, out why);
            if (target == null || !ok.Contains(target)) return MlRefuse(st, "target not safe now: " + MlUnsafe(target, false));
            if (born.Count == 0) return MlRefuse(st, "no born decoy lot");
            sMlSet = new Dictionary<ulong, bool>(); sMlSet[st.Target] = true;
            for (int i = 0; i < born.Count && i < decoys; i++) { sMlSet[born[i].LotId] = true; st.Decoys.Add(born[i].LotId); }
            MethodInfo sel = typeof(LotManager).GetMethod("SelectRandomLot", BindingFlags.Static | BindingFlags.Public, null, new Type[] { typeof(LotManager.LotPredicate) }, null);
            MethodInfo mine = typeof(Handlers).GetMethod("MlSelectRandomLot", BindingFlags.Static | BindingFlags.Public);
            FieldInfo skip = FindType("Ts3Fixes.Instantiator") != null ? FindType("Ts3Fixes.Instantiator").GetField("kCloudedMeteorSkip") : null;
            if (sel == null || mine == null || skip == null) return MlRefuse(st, "hollow: draw or switch field not found");
            bool skipWas = (bool)skip.GetValue(null);
            byte[] saved = SwapMethod(sel, mine);
            float t0 = 0f;
            string restoreFail = ""; bool notLive = false;
            try
            {
                sMlArmed = true;
                st.Probe = true;
                for (int i = 0; i < MeteorTargetCore.ProbeDraws && st.Probe; i++)
                {
                    Lot p = LotManager.SelectRandomLot(null);
                    if (p != null && !sMlSet.ContainsKey(p.LotId)) st.Probe = false;
                }
                if (!st.Probe) notLive = true;   // no return here: the restores below must be read before the answer is built
                else {
                skip.SetValue(null, st.SwitchOn);
                st.CounterBefore = MlCounter();
                sMlHookCalls = 0; sMlLastDrawn = 0; sMlSpawn = true;
                t0 = SimClock.ElapsedTime(TimeUnit.Minutes);
                try { MeteorShower.SpawnMeteorShowerOnRandomLot(); }
                catch (Exception e) { st.SpawnError = e.GetType().Name; }
                finally
                {
                    sMlSpawn = false;
                    // no sim tick has run since the call began: destroy every MeteorShower now, before any alarm can fire. Destroy comes first and
                    // each meteor is isolated, so nothing read here can skip a destroy (a throw in a finally would also hide the restore below)
                    st.Made = MlCount();
                    st.Left = MlDestroyAll(out st.DestroyErrors, out st.Pos);
                    try { st.ElapsedMin = SimClock.ElapsedTime(TimeUnit.Minutes) - t0; } catch (Exception) { st.ElapsedMin = -1f; }
                }
                }
            }
            finally
            {
                sMlArmed = false; sMlSpawn = false; sMlSet = null;
                // each restore on its own, one retry; a failed one is a FAIL
                for (int k = 0; k < 2; k++)
                {
                    try { RestoreMethod(sel, saved); break; }
                    catch (Exception) { if (k == 1) restoreFail += "method;"; }
                }
                for (int k = 0; k < 2; k++)
                {
                    try { skip.SetValue(null, skipWas); break; }
                    catch (Exception) { if (k == 1) restoreFail += "switch field;"; }
                }
                st.RestoreFail = restoreFail;
            }
            if (notLive && st.RestoreFail == "") return MlRefuse(st, "hollow: filter not live (a lot outside the set was drawn)");
            if (notLive) return MlFail(st, "restore failed: " + st.RestoreFail);
            try { st.CounterAfter = MlCounter(); } catch (Exception) { st.CounterAfter = st.CounterBefore; }
            st.HookCalls = sMlHookCalls; st.Drawn = sMlLastDrawn;
            int left = MlCount();
            if (left != 0) { sMlSurvivor = true; MlPause(); }
            st.Destroyed = MeteorTargetCore.DestroyedEarly(left, st.ElapsedMin);
            string drawn = st.Drawn == st.Target ? "target" : (st.Decoys.Contains(st.Drawn) ? "decoy" : "none");
            st.Evidence = "counter " + st.CounterBefore + "->" + st.CounterAfter + " switch=" + (st.SwitchOn ? "on" : "off") + " hookdraws=" + st.HookCalls
                + " made=" + st.Made + " left=" + left + " elapsed_min=" + st.ElapsedMin.ToString("0.000") + " landing not tested";
            string fail = MeteorTargetCore.FailReason(left, st.RestoreFail);
            if (fail != "") st.Evidence += " destroy_errors=" + st.DestroyErrors;
            st.Verdict = MeteorTargetCore.Verdict(true, st.Probe, st.HookCalls, drawn, st.SwitchOn, st.CounterAfter - st.CounterBefore, st.Destroyed, fail);
            if (st.SpawnError != "" && fail == "") st.Verdict = "HOLLOW spawn threw " + st.SpawnError;
            st.State = fail != "" ? "failed" : "done"; st.Reason = fail != "" ? fail : "draw only, meteor destroyed at once";
            return MlStatus();
        }

        static object MlRefuse(MlState st, string why)
        {
            st.State = "refused"; st.Reason = why; st.Verdict = "HOLLOW " + why;
            return MlStatus();
        }

        // -1 = unreadable (fail closed: counts as a survivor)
        static int MlCount()
        {
            try { return Sims3.Gameplay.Queries.GetObjects<MeteorShower>().Length; } catch (Exception) { return -1; }
        }

        // every meteor on its own, three passes; returns what is left (-1 unreadable). errors counts the swallowed throws, recorded in the answer
        static int MlDestroyAll(out int errors, out Vector3 pos)
        {
            errors = 0; pos = new Vector3();
            for (int pass = 0; pass < 3; pass++)
            {
                MeteorShower[] all;
                try { all = Sims3.Gameplay.Queries.GetObjects<MeteorShower>(); } catch (Exception) { errors++; continue; }
                if (all.Length == 0) return 0;
                foreach (MeteorShower m in all)
                {
                    if (m == null) continue;
                    try { pos = m.Position; } catch (Exception) { errors++; }
                    try { m.RemoveFromWorld(); } catch (Exception) { errors++; }
                    try { m.Destroy(); } catch (Exception) { errors++; }
                }
            }
            return MlCount();
        }

        // a survivor must not reach its first lightning (>= 3 sim min): pause at once; the autopilot target goes to none so it cannot undo it
        static void MlPause()
        {
            try { ApCfg()["speed"] = "none"; } catch (Exception) { }
            try { if (GF.CurrentGameSpeed != GameSpeed.Pause) GF.SetGameSpeed(GameSpeed.Pause, GF.SetGameSpeedContext.User); } catch (Exception) { }
        }

        static object MlFail(MlState st, string why)
        {
            st.State = "failed"; st.Reason = why; st.Verdict = "FAIL " + why;
            return MlStatus();
        }

        static void MlDestroyAllCmd()
        {
            int e; Vector3 p; int left = MlDestroyAll(out e, out p);
            MlState s = sMl; s.DestroyErrors += e; s.Left = left;
            if (left != 0) { sMlSurvivor = true; MlPause(); s.State = "failed"; s.Reason = "meteor survived destroy (" + left + " left)"; s.Verdict = "FAIL " + s.Reason; }
        }

        static object MlStatus()
        {
            MlState s = sMl; Dictionary<string, object> r = Util.Obj();
            r["state"] = s.State; r["reason"] = s.Reason; r["verdict"] = s.Verdict; r["evidence"] = s.Evidence;
            r["target"] = s.Target == 0 ? "" : "0x" + s.Target.ToString("X16"); r["drawn"] = s.Drawn == 0 ? "" : "0x" + s.Drawn.ToString("X16");
            r["decoys"] = s.Decoys.Count; r["probe"] = s.Probe; r["hook_draws"] = s.HookCalls; r["destroyed_early"] = s.Destroyed;
            r["failed"] = s.State == "failed"; r["survivor"] = sMlSurvivor; r["restore_fail"] = s.RestoreFail; r["spawn_error"] = s.SpawnError; r["destroy_errors"] = s.DestroyErrors; r["left"] = s.Left;
            r["counter_before"] = s.CounterBefore; r["counter_after"] = s.CounterAfter; r["switch_on"] = s.SwitchOn;
            return r;
        }
    }
}
