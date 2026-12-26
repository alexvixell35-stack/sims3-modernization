using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of ts3fixes agingscan / startdup / activeactornull (docs/746, repros agingscan-force, startdup-force,
    // activeactornull-force). Test set-up only. Each step: {op: "setup"} snapshots the counters (8720-8735, 27290-27292),
    // {op: "trigger"} makes the case and runs EA's method (the swapped body when the hook is installed), {op: "read"} returns
    // "line" = "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" and the counter deltas since setup.
    // agingscan_force trigger: with no save lock held, reads Household.IsSomeActiveSimAging twice (the getter EA's
    //   IsEditTownValid calls); off: EA's world-wide cake scan runs (would 27290); on: the first read may be the one verify scan
    //   per world, the next is answered without the scan (8720).
    // startdup_force trigger: makes one EA FireSource out of world, nulls its [Persistable(false)] mReactToFire as a load does
    //   and runs FireSource.OnStartup again (the load-time startup): off, EA's second fire broadcaster stays next to the first
    //   (would 27291); on, the new one is disposed and the field points at the kept one (8726, 8727). Everything made is
    //   disposed in the same step.
    // activeactornull_force trigger: with PlumbBob's selected Sim null for the calls only (the state ForceSelectActor(null)
    //   leaves after the last household Sim dies; put back in a finally, no yield in between), runs EA's
    //   LunarCycleManager.PossiblySpawnZombie, GrimReaperSituation.ShouldDoDeathEvent(an NPC off the active lot) and
    //   Notifications.PlaceNotificationCall: off, EA throws NullReferenceException (would 27292); on, EA's no-Sim answers.
    public static partial class Handlers
    {
        delegate void FecVoidFn();
        delegate bool FecDeathFn(Sim deadSim);
        delegate void FecCallFn(Household subjectHousehold, Sims3.UI.CAS.IMiniSimDescription subjectSimDescription, string answerKey, string missedKey);

        static void RegisterForceEaCaches()
        {
            Dispatcher.Register("agingscan_force", ForceAgingScan);
            Dispatcher.Register("startdup_force", ForceStartDup);
            Dispatcher.Register("activeactornull_force", ForceActiveActorNull);
        }

        const BindingFlags kFecAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFecC0;
        static string sFecSw = "", sFecFacts = "", sFecVerdict = "";
        static Sim sFecNpc;

        static int[] FecCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 27292) throw new McpException("eacaches force: ts3fixes counters 8720-8735 / 27290-27292 missing (ts3fixes of post/eacaches-1209 not loaded?)");
            return c;
        }

        static Dictionary<string, object> FecSetup(string sw)
        {
            sFecSw = sw; sFecFacts = ""; sFecVerdict = "";
            sFecC0 = (int[])FecCounters().Clone();
            Dictionary<string, object> r = Util.Obj();
            r["switch"] = ModOn(sw) == true ? "on" : "off";
            return r;
        }

        static void FecCheckSetup(string sw, string op)
        {
            if (sFecC0 == null || sFecSw != sw) throw new McpException(sw + "_force " + op + ": run setup first");
        }

        // read: "line" with the counter deltas; would / fixed / errors are the slots EaCachesCheck names
        static object FecRead(string sw, int would, int[] fixedSlots, int errors)
        {
            FecCheckSetup(sw, "read");
            int[] c = FecCounters();
            int dWould = c[would] - sFecC0[would], dErr = c[errors] - sFecC0[errors], dFixed = 0;
            foreach (int k in fixedSlots) dFixed += c[k] - sFecC0[k];
            bool on = ModOn(sw) == true;
            string verdict = sFecVerdict.Length == 0 ? "NOBUG" : sFecVerdict;
            if (verdict == "BROKEN" && dWould == 0) verdict = "NOBUG";  // the fix's detection did not see the case
            if (verdict == "FIXED" && dFixed == 0) verdict = "NOBUG";
            string line = sw + " force (switch " + (on ? "on" : "off") + "): " + (sFecFacts.Length > 0 ? sFecFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " errors +" + dErr + "; verdict: " + verdict;
            DiagLine(line);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line; r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            return r;
        }

        static string FecThrew(Exception e)
        {
            TargetInvocationException t = e as TargetInvocationException;
            Exception x = t != null && t.InnerException != null ? t.InnerException : e;
            return "EA threw " + x.GetType().Name;
        }

        // ---- agingscan ----
        static object ForceAgingScan(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup") return FecSetup("agingscan");
            if (op == "read") return FecRead("agingscan", 27290, new int[] { 8720 }, 8724);
            FecCheckSetup("agingscan", "trigger");
            FieldInfo lf = typeof(Sims3.Gameplay.Gameflow).GetField("mSaveGameLocks", kFecAll);
            IList locks = lf != null ? lf.GetValue(Sims3.SimIFace.Gameflow.Singleton) as IList : null;
            if (lf == null) throw new McpException("agingscan_force trigger: Gameflow.mSaveGameLocks not found");
            if (locks != null && locks.Count > 0) throw new McpException("agingscan_force trigger: " + locks.Count + " save lock(s) held (an interaction disabled saving): the case needs none");
            int cakes = Sims3.Gameplay.Queries.GetObjects<ICake>().Length;
            int[] c = FecCounters();
            int w0 = c[27290], f0 = c[8720];
            bool a1 = Household.IsSomeActiveSimAging, a2 = Household.IsSomeActiveSimAging;
            bool scanned = c[27290] > w0, skipped = c[8720] > f0;
            sFecFacts = "IsSomeActiveSimAging read twice with no save lock held (" + cakes + " cake(s) in the world): answers " + a1 + "/" + a2 + ", "
                + (skipped ? "answered without the cake scan" : scanned ? "EA's world-wide cake scan ran each time" : "no counted path");
            sFecVerdict = skipped ? "FIXED" : scanned ? "BROKEN" : "";
            Dictionary<string, object> r = Util.Obj();
            r["facts"] = sFecFacts;
            return r;
        }

        // ---- startdup ----
        static List<ReactionBroadcaster> FecBroadcasters(GameObject o)
        {
            List<ReactionBroadcaster> r = new List<ReactionBroadcaster>();
            Lot lot = o.LotCurrent ?? LotManager.GetWorldLot();  // ReactionBroadcaster.Init: the world lot when off lot
            FieldInfo sd = typeof(Lot).GetField("mSavedData", kFecAll);
            object data = lot != null && sd != null ? sd.GetValue(lot) : null;
            FieldInfo rf = data != null ? data.GetType().GetField("mReactions", kFecAll) : null;
            IList all = rf != null ? rf.GetValue(data) as IList : null;
            if (all == null) throw new McpException("startdup_force: Lot.mSavedData.mReactions not readable");
            foreach (object x in all)
            {
                ReactionBroadcaster b = x as ReactionBroadcaster;
                if (b != null && ReferenceEquals(b.BroadcastingObject, o)) r.Add(b);
            }
            return r;
        }

        static object ForceStartDup(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup") return FecSetup("startdup");
            if (op == "read") return FecRead("startdup", 27291, new int[] { 8725, 8726 }, 8728);
            FecCheckSetup("startdup", "trigger");
            FieldInfo ff = typeof(FireSource).GetField("mReactToFire", kFecAll);
            if (ff == null) throw new McpException("startdup_force trigger: FireSource.mReactToFire not found");
            FireSource fs = GlobalFunctions.CreateObjectOutOfWorld("FireSource") as FireSource;
            if (fs == null) throw new McpException("startdup_force trigger: EA made no FireSource out of world");
            try
            {
                if (ff.GetValue(fs) == null) fs.OnStartup();  // the first startup (the saved broadcaster) if creation did not run it
                int n0 = FecBroadcasters(fs).Count;
                if (n0 != 1 || ff.GetValue(fs) == null) throw new McpException("startdup_force trigger: the first fire broadcaster was not made (" + n0 + " on the lot)");
                ReactionBroadcaster saved = (ReactionBroadcaster)ff.GetValue(fs);
                ff.SetValue(fs, null);  // [Persistable(false)]: null after a load while the saved broadcaster stays on the lot
                fs.OnStartup();         // the load-time startup (ts3fixes' SdFireHook when the hook is installed)
                List<ReactionBroadcaster> now = FecBroadcasters(fs);
                object held = ff.GetValue(fs);
                bool dup = now.Count > 1;
                sFecFacts = "FireSource out of world, mReactToFire nulled as after a load, OnStartup run again: " + now.Count + " fire broadcaster(s) for it on the lot"
                    + (dup ? " (the saved one orphaned)" : "") + ", field " + (ReferenceEquals(held, saved) ? "points at the saved one" : held == null ? "null" : "points at a new one");
                sFecVerdict = dup ? "BROKEN" : now.Count == 1 && ReferenceEquals(held, saved) ? "FIXED" : "";
            }
            finally
            {
                // test cleanup: dispose every broadcaster of the test object, then the object
                try
                {
                    List<ReactionBroadcaster> left = FecBroadcasters(fs);
                    if (ff.GetValue(fs) == null && left.Count > 0) ff.SetValue(fs, left[0]);  // FireSource.Dispose disposes the field's one
                    foreach (ReactionBroadcaster b in left) if (!ReferenceEquals(b, ff.GetValue(fs))) b.Dispose();
                }
                catch (Exception) { }
                try { fs.Destroy(); } catch (Exception) { }
            }
            Dictionary<string, object> r = Util.Obj();
            r["facts"] = sFecFacts;
            return r;
        }

        // ---- activeactornull ----
        static object ForceActiveActorNull(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                {
                    if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || x.Household == null) continue;
                    if (x.Household.IsActive || x.LotCurrent == LotManager.ActiveLot) continue;
                    pick = x; break;
                }
                if (pick == null) throw new McpException("activeactornull_force setup: no NPC Sim off the active lot in the world");
                if (PlumbBob.Singleton == null || PlumbBob.SelectedActor == null) throw new McpException("activeactornull_force setup: no selected Sim to put back");
                sFecNpc = pick;
                Dictionary<string, object> r = FecSetup("activeactornull");
                r["npc"] = pick.FullName;
                return r;
            }
            if (op == "read") return FecRead("activeactornull", 27292, new int[] { 8730, 8731, 8732, 8733, 8735 }, 8734);
            FecCheckSetup("activeactornull", "trigger");
            Sim npc = sFecNpc;
            if (npc == null || npc.HasBeenDestroyed || npc.Household == null) throw new McpException("activeactornull_force trigger: the picked NPC is gone: run setup again");
            Assembly ga = typeof(Household).Assembly;
            Type lunar = ga.GetType("Sims3.Gameplay.Controllers.LunarCycleManager"), reaper = ga.GetType("Sims3.Gameplay.Services.GrimReaperSituation"),
                notif = ga.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            MethodInfo zombie = lunar != null ? lunar.GetMethod("PossiblySpawnZombie", kFecAll, null, Type.EmptyTypes, null) : null;
            MethodInfo death = reaper != null ? reaper.GetMethod("ShouldDoDeathEvent", kFecAll, null, new Type[] { typeof(Sim) }, null) : null;
            MethodInfo call = notif != null ? notif.GetMethod("PlaceNotificationCall", kFecAll, null,
                new Type[] { typeof(Household), typeof(Sims3.UI.CAS.IMiniSimDescription), typeof(string), typeof(string) }, null) : null;
            FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kFecAll);
            if (zombie == null || death == null || call == null || sel == null) throw new McpException("activeactornull_force trigger: EA method or PlumbBob.mSelectedActor not found");
            List<string> facts = new List<string>();
            int threw = 0;
            object saved = sel.GetValue(PlumbBob.Singleton);
            try
            {
                sel.SetValue(PlumbBob.Singleton, null);
                try { ((FecVoidFn)Delegate.CreateDelegate(typeof(FecVoidFn), zombie))(); facts.Add("PossiblySpawnZombie returned"); }  // bind-ok: private static method; MethodInfo.Invoke on the swapped body throws TargetException
                catch (Exception e) { threw++; facts.Add("PossiblySpawnZombie: " + FecThrew(e)); }
                try { facts.Add("ShouldDoDeathEvent(" + npc.FullName + ") = " + ((FecDeathFn)Delegate.CreateDelegate(typeof(FecDeathFn), death))(npc)); }  // bind-ok: public static method; MethodInfo.Invoke on the swapped body throws TargetException
                catch (Exception e) { threw++; facts.Add("ShouldDoDeathEvent: " + FecThrew(e)); }
                try { ((FecCallFn)Delegate.CreateDelegate(typeof(FecCallFn), call))(npc.Household, npc.SimDescription, "", ""); facts.Add("PlaceNotificationCall returned"); }  // bind-ok: private static method; MethodInfo.Invoke on the swapped body throws TargetException
                catch (Exception e) { threw++; facts.Add("PlaceNotificationCall: " + FecThrew(e)); }
            }
            finally { sel.SetValue(PlumbBob.Singleton, saved); }
            sFecFacts = "no selected Sim for the calls: " + string.Join(", ", facts.ToArray());
            sFecVerdict = threw > 0 ? "BROKEN" : "FIXED";
            Dictionary<string, object> res = Util.Obj();
            res["facts"] = sFecFacts;
            return res;
        }
    }
}
