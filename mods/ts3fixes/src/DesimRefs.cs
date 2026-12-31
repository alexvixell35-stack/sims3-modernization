using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using DH = Ts3Fixes.DesimRefsCore;

namespace Ts3Fixes
{
    // docs/handoff/desim-dead-refs-fix-1213.md. Our code removes NPC bodies (the unload stub's fade, the far take, the T4 demote). EA's
    // Sim.Dispose tells only the situations on Situation.sAllSituations and ends only the alarms its owner index lists. Two holders are
    // outside both and are written to the save with the destroyed Sim object:
    //   1. A situation that has exited. EA's Exit takes it off sAllSituations and clears none of its Sim fields (Wagon, Host, Guests,
    //      OtherHosts, SimsWhoLeftParty, SimsWhoLeftEarly, mForcedInteractions, mSimsWithInteractions); Situation.PostLoad takes an
    //      exited one off the list again after a load. It stays in the save through the script object group it is attached to. Sunset
    //      Valley's world file ships 3 exited WelcomeWagonSituation and 4 exited HouseParty [verified: record flags read from a save].
    //   2. A wish timer alarm with no owner object (Timer.ObjectRef null) whose callback is an ActiveTimerNode with mOwner = the Sim.
    //      AlarmManager.OnDispose walks the owner index, so it never finds it [verified: IL; 40 such timers in a Sunset Valley save].
    // kDesimRefs (desimrefs):
    //   at the fade (before the body goes): the Sim is taken out of every stored situation and its ownerless wish timers are ended
    //     (AlarmManager.RemoveAlarm, what EA's own TimerCallback does for a node with no owner);
    //   after EA's Dispose: the same once more, and for the situations that named the Sim at the fade and have exited since (EA ends
    //     a party whose host goes and leaves Host set). A situation that still runs is never written: desimsitkeep keeps the body;
    //   once per load, in live mode with an active household: destroyed Sim objects are taken out of stored situations and ownerless
    //     wish timers (saves written before this fix).
    // kDesimSitKeep (desimsitkeep): an NPC that a running situation other than a conversation group names keeps its body (UdOdd), so
    //   a de-sim no longer ends an NPC party or a welcome wagon. Needs kCloudedDesimStub.
    // Household, selected and unknown-scope Sims: never cleared. The fade is asked through UdPlayer (IsPlayerSim); a destroyed Sim
    // object through IsPlayerDesc of its description (no description, no household or no active household = unknown = left alone,
    // counted). Nothing is written to a save and nothing new is stored in one.
    // Detection, with desimrefs on or off: after EA's Dispose of a body our code removed, every holder field that still names it
    // writes one "desimrefs: DEADREF fix= scope= state= type= field= n= sim=" line (DesimRefsCore.DeadRefLine; read only).
    // Counters 9345-9354 (cumulative): Sims scrubbed, stored-situation entries cleared at the fade, timer alarms ended, entries
    // cleared after the dispose, entries cleaned at load, household / unknown entries left, bodies kept (desimsitkeep), roster
    // unreadable, errors, census dead (gauge). Harness: CloudedBornCheck("desimrefs") = the census, works with both switches off.
    public static partial class Fixes
    {
        const int kDh = 9345;
        const int kDhSims = 0, kDhFade = 1, kDhTimers = 2, kDhGone = 3, kDhLoad = 4, kDhHh = 5, kDhKept = 6, kDhNoRoster = 7, kDhErrors = 8, kDhDead = 9;
        static readonly int[] sDhN = new int[10];
        static void DhAdd(int i, int n) { if (n == 0) return; sDhN[i] += n; PatchCounters()[kDh + i] += n; }

        static bool DhOn() { return ShortcutOn("desimrefs"); }
        static bool DhKeepOn() { return ShortcutOn("desimsitkeep") && UdOn(); }

        sealed class DhPend { public Sim S; public SimDescription D; public List<Situation> Running; public long T0; }
        static readonly List<DhPend> sDhPending = new List<DhPend>();
        static readonly Dictionary<ulong, bool> sDhKeptIds = new Dictionary<ulong, bool>();
        static bool sDhCleanDue = true;   // once per world load
        static int sDhLines;
        static bool sDhRosterOk;
        static int sDhDeadLines;

        static void DhLog(string s) { if (sDhLines++ < 120) { ShortcutLog(s); CbDiag(s); } }
        static void DhReset() { sDhPending.Clear(); sDhKeptIds.Clear(); sDhKeepAt.Clear(); sDhCleanDue = true; sDhLines = 0; sDhDeadLines = 0; sDhOrphans = null; Array.Clear(sDhN, 0, sDhN.Length); PatchCounters()[kDh + kDhDead] = 0; }

        // scope of a Sim object that may be destroyed: true = household, selected or unknown (never cleared)
        static bool DhPlayer(Sim x)
        {
            try
            {
                if (x == null) return true;
                SimDescription d = x.SimDescription;
                if (d == null) return true;
                return x.HasBeenDestroyed ? IsPlayerDesc(d) : IsPlayerSim(x);
            }
            catch (Exception) { return true; }
        }

        // ---- EA's situations: the running list, the script object groups (what a save writes), every Sim's own list ----
        static FieldInfo sDhGroups;
        static PropertyInfo sDhInstance;
        static bool sDhRosterTried;
        static void DhRoster(Dictionary<Situation, bool> into)
        {
            sDhRosterOk = false;
            try
            {
                if (!sDhRosterTried)
                {
                    sDhRosterTried = true;
                    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        Type t = a.GetType("ScriptCore.LoadSaveManager", false);
                        if (t == null) continue;
                        sDhInstance = t.GetProperty("Instance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                        sDhGroups = t.GetField("mObjectGroups", kInstAll);
                    }
                }
                object mgr = sDhInstance == null || sDhGroups == null ? null : sDhInstance.GetValue(null, null);
                IDictionary groups = mgr == null ? null : sDhGroups.GetValue(mgr) as IDictionary;
                if (groups == null) return;
                foreach (object g in groups.Values)
                {
                    if (g == null) continue;
                    FieldInfo f = g.GetType().GetField("mObjects", kInstAll);
                    Hashtable objs = f == null ? null : f.GetValue(g) as Hashtable;
                    if (objs == null) return;
                    foreach (object o in objs.Keys) { Situation x = o as Situation; if (x != null) into[x] = true; }
                }
                sDhRosterOk = true;
            }
            catch (Exception) { }
        }

        static Situation DhRoot(Situation x)
        {
            for (int i = 0; i < 16; i++)
            {
                Situation p = null;
                try
                {
                    FieldInfo f = x.GetType().GetField("Parent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.FlattenHierarchy);   // ChildSituation<T>.Parent: EA's CleanUp leaves it set
                    p = (f == null ? null : f.GetValue(x) as Situation) ?? x.GenericParent;
                }
                catch (Exception) { return null; }   // unreadable: DhStored answers "EA's", so nothing is written
                if (p == null || p == x) return x;
                x = p;
            }
            return null;   // a chain this deep is not EA's shape: unreadable
        }
        static bool DhStored(Situation x)
        {
            try { Situation r = DhRoot(x); return r != null && DH.Stored(!r.SituationExited && Situation.sAllSituations.Contains(r)); }
            catch (Exception) { return false; }   // unreadable: EA's
        }

        // every situation we can reach, with its child chain
        static List<Situation> DhSituations()
        {
            Dictionary<Situation, bool> all = new Dictionary<Situation, bool>();
            try { foreach (Situation x in new List<Situation>(Situation.sAllSituations)) if (x != null) all[x] = true; } catch (Exception) { DhAdd(kDhErrors, 1); }
            DhRoster(all);
            if (!sDhRosterOk) DhAdd(kDhNoRoster, 1);
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    try { if (s != null && !s.HasBeenDestroyed && s.Autonomy != null) foreach (Situation x in s.Autonomy.SituationComponent.Situations) if (x != null) all[x] = true; }
                    catch (Exception) { }
            }
            catch (Exception) { DhAdd(kDhErrors, 1); }
            foreach (Situation x in new List<Situation>(all.Keys))
            {
                Situation c = x;
                for (int i = 0; i < 16 && c != null; i++) { all[c] = true; try { c = c.Child; } catch (Exception) { c = null; } }
                try { Situation r = DhRoot(x); if (r != null) all[r] = true; } catch (Exception) { }
            }
            return new List<Situation>(all.Keys);
        }

        // ---- wish timer alarms with no owner object ----
        sealed class DhTimer { public ActiveNodeBase Node; public AlarmHandle Handle; public bool HasOwner; }
        static List<DhTimer> sDhOrphans;
        static long sDhOrphansUs;
        static FieldInfo sDhTimers, sDhCall, sDhRef, sDhHandle;
        // every Global alarm whose callback is a wish node; cached 5 s (a fade burst asks once)
        static List<DhTimer> DhNodeTimers(bool fresh)
        {
            long us = CbNowUs();
            if (!fresh && sDhOrphans != null && us - sDhOrphansUs < 5000000) return sDhOrphans;
            List<DhTimer> r = new List<DhTimer>();
            try
            {
                if (sDhTimers == null) sDhTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
                IDictionary timers = sDhTimers == null || AlarmManager.Global == null ? null : sDhTimers.GetValue(AlarmManager.Global) as IDictionary;
                if (timers != null)
                    foreach (object list in timers.Values)
                    {
                        IList l = list as IList;
                        if (l == null) continue;
                        foreach (object t in l)
                        {
                            if (t == null) continue;
                            if (sDhCall == null) { Type tt = t.GetType(); sDhCall = tt.GetField("CallBack"); sDhRef = tt.GetField("ObjectRef"); sDhHandle = tt.GetField("Handle"); }
                            Delegate cb = sDhCall.GetValue(t) as Delegate;
                            ActiveNodeBase node = cb == null ? null : cb.Target as ActiveNodeBase;
                            if (node == null) continue;
                            DhTimer x = new DhTimer(); x.Node = node; x.Handle = (AlarmHandle)sDhHandle.GetValue(t); x.HasOwner = sDhRef.GetValue(t) != null;
                            r.Add(x);
                        }
                    }
            }
            catch (Exception) { DhAdd(kDhErrors, 1); }
            sDhOrphans = r; sDhOrphansUs = us;
            return r;
        }
        // ends the ownerless wish timers whose node belongs to a Sim decide clears; returns how many
        static int DhTimersEnd(DH.Decide decide, ref int kept)
        {
            int n = 0;
            List<DhTimer> l = DhNodeTimers(false);
            for (int i = l.Count - 1; i >= 0; i--)
            {
                DhTimer t = l[i];
                try
                {
                    Sim o = t.Node.Owner;
                    int a = o == null ? DH.kLeave : decide(o);
                    if (a == DH.kHousehold) { kept++; continue; }
                    if (!DH.OrphanTimer(true, t.HasOwner, a == DH.kClear)) continue;
                    AlarmManager.Global.RemoveAlarm(t.Handle);   // EA's own TimerCallback does this for a node with no owner
                    l.RemoveAt(i);
                    n++;
                }
                catch (Exception) { DhAdd(kDhErrors, 1); }
            }
            return n;
        }

        // ---- the fade: called by every path of ours that removes an NPC body, before the body goes ----
        static void DhScrub(Sim s)
        {
            if (s == null) return;
            try
            {
                if (!DhOn()) { DhPendAdd(s, null); return; }   // off: nothing is read or cleared here; the pass after the dispose only reports (DEADREF)
                bool player = UdPlayer(s);
                if (DH.AtFade(true, player) != DH.kClear) { DhAdd(kDhHh, 1); return; }   // never: the callers refuse these first
                DH.Decide hit = delegate (object o) { return DhGuard(o, DH.AtFade(DhNames(o, s), false)); };
                int stored = 0, kept = 0, none = 0;
                List<Situation> running = new List<Situation>();
                foreach (Situation x in DhSituations())
                {
                    if (DhStored(x)) { DH.Scrub(x, hit, DhOther, true, ref stored, ref kept, null); continue; }
                    int n = 0;
                    DH.Scrub(x, hit, false, ref n, ref none, null);
                    if (n > 0) running.Add(x);
                }
                int timers = DhTimersEnd(hit, ref kept);
                DhAdd(kDhSims, 1); DhAdd(kDhFade, stored); DhAdd(kDhTimers, timers);
                DhPendAdd(s, running);
                if (stored + timers + running.Count > 0)
                    DhLog("desimrefs: scrub sim=" + s.FullName + " at=fade stored=" + stored + " timers=" + timers + " running=" + running.Count + " roster=" + (sDhRosterOk ? "ok" : "no"));
            }
            catch (Exception x) { DhAdd(kDhErrors, 1); DhLog("desimrefs: scrub threw " + x.GetType().Name); }
        }

        static void DhPendAdd(Sim s, List<Situation> running)
        {
            if (sDhPending.Count >= 256) return;   // a bound, never reached by a fade burst
            DhPend p = new DhPend(); p.S = s; p.D = s.SimDescription; p.Running = running; p.T0 = CbNowUs();
            sDhPending.Add(p);
        }

        // read only: what still names the destroyed s, one DEADREF line per holder field (at most 60 lines per load)
        static void DhReport(Sim s, string name, bool fix, bool player, List<Situation> all, List<DhTimer> tm)
        {
            DH.Decide hit = delegate (object o) { return DhNames(o, s) ? DH.kClear : DH.kLeave; };
            Dictionary<string, int> run = new Dictionary<string, int>(), stored = new Dictionary<string, int>(), timer = new Dictionary<string, int>();
            int n = 0, none = 0;
            foreach (Situation x in all) DH.Scrub(x, hit, false, ref n, ref none, DhStored(x) ? stored : run);
            foreach (DhTimer t in tm)
                try { if (ReferenceEquals(t.Node.Owner, s)) { string key = t.Node.GetType().Name + ".mOwner"; int had; timer.TryGetValue(key, out had); timer[key] = had + 1; } }
                catch (Exception) { }
            DhReportLines(fix, player, "running", run, name); DhReportLines(fix, player, "stored", stored, name); DhReportLines(fix, player, "timer", timer, name);
        }
        static void DhReportLines(bool fix, bool player, string state, Dictionary<string, int> where, string name)
        {
            foreach (KeyValuePair<string, int> e in where)
                if (sDhDeadLines++ < 60) { string l = DH.DeadRefLine(fix, player, state, e.Key, e.Value, name); ShortcutLog(l); CbDiag(l); }
        }

        // once a frame (UdTick): the pass after EA's Dispose, and the clean once per load.
        // save (S1, DsBeforeSave after its drain): the same pass for the bodies that save just ended, never the load clean, and only
        // inside DH.SaveStep's budget; what is left stays pending for the frame after the save. No yield, nothing thrown to the save.
        static void DhTick() { DhTick(false); }
        static void DhTick(bool save)
        {
            bool on = DhOn();
            if (!save && on && sDhCleanDue && sCbWorldStarted && Household.ActiveHousehold != null && GameStates.IsLiveState && !GameStates.IsTravelling && !SaveInProgress())
            {
                sDhCleanDue = false;
                try { DhClean(); } catch (Exception x) { DhAdd(kDhErrors, 1); DhLog("desimrefs: load clean threw " + x.GetType().Name); }
            }
            if (sDhPending.Count == 0) return;
            long now = CbNowUs();
            List<Situation> all = null;   // one walk serves every Sim that went this frame
            List<DhTimer> tm = null;      // the alarms too (was one full walk per Sim, fix on or off); read again only after timers were ended
            int done = 0;
            for (int i = sDhPending.Count - 1; i >= 0; i--)
            {
                DhPend p = sDhPending[i];
                int step;
                try { step = DH.GoneStep(p.S.HasBeenDestroyed, p.D != null && p.D.CreatedSim == p.S, (now - p.T0) / 1e6); }
                catch (Exception) { step = DH.kGoneDrop; }
                if (step == DH.kGoneWait) continue;
                if (save && !DH.SaveStep(done, (CbNowUs() - now) / 1000.0)) break;   // S1: the rest waits for the next frame
                sDhPending.RemoveAt(i);
                if (step == DH.kGoneDrop) continue;   // the Sim was never destroyed (its fade ended some other way): nothing is dead
                try
                {
                    Sim s = p.S;
                    done++;
                    bool player = DhPlayer(s);   // the description may be the player's by now (a switch to that family); no active household (S2) = household: reported, never cleared
                    string name = p.D == null ? "?" : p.D.FullName;
                    if (all == null) all = DhSituations();
                    if (on)
                    {
                        DH.Decide hit = delegate (object o) { return DhGuard(o, DH.AtFade(DhNames(o, s), player)); };
                        int n = 0, kept = 0;
                        if (p.Running != null) foreach (Situation x in p.Running) if (DhStored(x)) DH.Scrub(x, hit, DhOther, true, ref n, ref kept, null);   // exited since the fade; one that still runs is never written
                        foreach (Situation x in all) if (DhStored(x)) DH.Scrub(x, hit, DhOther, true, ref n, ref kept, null);
                        int timers = DhTimersEnd(hit, ref kept);
                        if (timers > 0) tm = null;
                        DhAdd(kDhGone, n); DhAdd(kDhTimers, timers); DhAdd(kDhHh, kept);
                        if (n + timers + kept > 0) DhLog("desimrefs: scrub sim=" + name + " at=gone refs=" + n + " timers=" + timers + " household-left=" + kept);
                    }
                    if (tm == null) tm = DhNodeTimers(true);   // one alarm walk per pass
                    DhReport(s, name, on, player, all, tm);
                }
                catch (Exception x) { DhAdd(kDhErrors, 1); DhLog("desimrefs: gone pass threw " + x.GetType().Name); }
            }
        }

        // o names s: the Sim itself, or an interaction of a situation's list whose actor or target it is
        static bool DhNames(object o, Sim s)
        {
            if (ReferenceEquals(o, s)) return true;
            InteractionInstance ii = o as InteractionInstance;
            return ii != null && (ReferenceEquals(ii.InstanceActor, s) || ReferenceEquals(ii.Target, s));
        }
        // the other side of an entry, or the other party of an interaction: kHousehold = a household, selected or unknown-scope Sim
        // (the entry then stays and is counted)
        static int DhOther(object o)
        {
            Sim x = o as Sim;
            if (x != null) return DhPlayer(x) ? DH.kHousehold : DH.kLeave;
            InteractionInstance ii = o as InteractionInstance;
            if (ii == null) return DH.kLeave;
            Sim a = ii.InstanceActor, t = ii.Target as Sim;
            return (a != null && DhPlayer(a)) || (t != null && DhPlayer(t)) ? DH.kHousehold : DH.kLeave;
        }
        // an interaction that is to be cleared stays when its actor or target is a household, selected or unknown-scope Sim
        static int DhGuard(object o, int a) { return a == DH.kClear && o is InteractionInstance ? DH.WithOther(a, o, DhOther) : a; }
        static int DhDeadSim(Sim x) { return x == null || !x.HasBeenDestroyed ? DH.kLeave : DH.AtClean(true, DhPlayer(x)); }
        static int DhDead(object o)
        {
            Sim x = o as Sim;
            if (x != null) return DhDeadSim(x);
            InteractionInstance ii = o as InteractionInstance;
            if (ii == null) return DH.kLeave;
            int a = DhDeadSim(ii.InstanceActor);
            return DhGuard(ii, a != DH.kLeave ? a : DhDeadSim(ii.Target as Sim));
        }

        // destroyed Sim objects an older build (or EA) left in stored situations and ownerless wish timers
        static void DhClean()
        {
            int n = 0, kept = 0, stored = 0;
            List<Situation> all = DhSituations();
            foreach (Situation x in all) if (DhStored(x)) { stored++; DH.Scrub(x, DhDead, DhOther, true, ref n, ref kept, null); }
            sDhOrphans = null;
            int timers = DhTimersEnd(DhDead, ref kept);
            DhAdd(kDhLoad, n); DhAdd(kDhTimers, timers); DhAdd(kDhHh, kept);
            string l = "desimrefs: load clean refs=" + n + " timers=" + timers + " household-left=" + kept + " situations=" + all.Count + " stored=" + stored + " roster=" + (sDhRosterOk ? "ok" : "no");
            ShortcutLog(l); CbDiag(l);
        }

        // desimsitkeep: a running situation other than a conversation group names this NPC. Asked by every path of ours that removes
        // an NPC body (K2, docs/51 sec. 852): UdOdd (the unload scan, the NPC car drop), the walk-off's end, the re-cloud's route
        // fade, the frozen page-out's user fade, the urn ghost, the far take (unload, arrival guard, teleport gate) and the T4 demote.
        // Cost of one ask: a read-only field walk of each running situation that could keep a body, at most DH.kKeepRootCap of them
        // (at the cap the Sim keeps its body); a "keeps" answer is reused for DH.kKeepMemoS seconds, "not named" never.
        static readonly Dictionary<Sim, long> sDhKeepAt = new Dictionary<Sim, long>();
        static bool DhKeeps(Sim s)
        {
            if (!DhKeepOn()) return false;
            try
            {
                long now = CbNowUs(), at;
                if (DH.KeepMemo(sDhKeepAt.TryGetValue(s, out at), (now - at) / 1e6)) return true;
                DH.Decide hit = delegate (object o) { return DhNames(o, s) ? DH.kClear : DH.kLeave; };
                int scanned = 0;
                foreach (Situation root in new List<Situation>(Situation.sAllSituations))
                {
                    if (root == null || !DH.KeepsBody(true, false, !root.SituationExited, root is GroupInteractionSituation, true)) continue;   // can keep nobody: not read
                    if (DH.KeepCapHit(scanned++)) return DhKept(s, now, "cap" + DH.kKeepRootCap);   // too many to read in one ask: the body stays
                    int n = 0, none = 0;
                    Situation c = root;
                    for (int i = 0; i < 16 && c != null && n == 0; i++) { DH.Scrub(c, hit, false, ref n, ref none, null); c = c.Child; }
                    if (!DH.KeepsBody(true, false, !root.SituationExited, root is GroupInteractionSituation, n > 0)) continue;
                    if (OsSitMayGo(root, s)) continue;   // cloudedossituations, off: always false
                    return DhKept(s, now, root.GetType().Name);
                }
                return false;
            }
            catch (Exception) { DhAdd(kDhErrors, 1); return true; }   // unreadable: keeps its body (the safe side, as UdOdd)
        }
        static bool DhKept(Sim s, long now, string what)
        {
            if (sDhKeepAt.Count >= 256) sDhKeepAt.Clear();   // a bound; a cleared entry only costs one more read
            sDhKeepAt[s] = now;
            ulong id = s.SimDescription.SimDescriptionId;
            if (!sDhKeptIds.ContainsKey(id)) { sDhKeptIds[id] = true; DhAdd(kDhKept, 1); DhLog("desimrefs: kept sim=" + s.FullName + " situation=" + what + " lot=0x" + (s.LotCurrent == null ? 0UL : s.LotCurrent.LotId).ToString("X") + " home=" + (s.LotCurrent != null && s.LotCurrent == s.LotHome ? 1 : 0)); }
            return true;
        }

        // harness "cloudedborn desimrefs": destroyed Sim objects still named by a situation (running or stored) or a wish timer alarm.
        // Read only; works with both switches off (the control and the repro arm use it). dead = what a save would write now.
        static string DhCensus()
        {
            int stored = 0, running = 0, kept = 0, nStored = 0, timers = 0;
            Dictionary<string, int> where = new Dictionary<string, int>();
            List<Situation> all = DhSituations();
            foreach (Situation x in all)
            {
                if (DhStored(x)) { nStored++; DH.Scrub(x, DhDead, false, ref stored, ref kept, where); }
                else DH.Scrub(x, DhDead, false, ref running, ref kept, where);
            }
            foreach (DhTimer t in DhNodeTimers(true))
                try
                {
                    Sim o = t.Node.Owner;
                    int a = o == null ? DH.kLeave : DhDead(o);
                    if (a == DH.kLeave) continue;
                    if (a == DH.kHousehold) kept++; else timers++;
                    string key = "ActiveTimerNode.mOwner" + (t.HasOwner ? "" : "(no alarm owner)"); int had; where.TryGetValue(key, out had); where[key] = had + 1;
                }
                catch (Exception) { }
            int dead = stored + running + timers;
            PatchCounters()[kDh + kDhDead] = dead + kept;
            string r = "desimrefs: census dead=" + dead + " household-left=" + kept + " stored-refs=" + stored + " running-refs=" + running + " timers=" + timers
                + " situations=" + all.Count + " stored=" + nStored + " roster=" + (sDhRosterOk ? "ok" : "no") + " where=" + DH.Where(where, 8)
                + " | sims=" + sDhN[kDhSims] + " fade=" + sDhN[kDhFade] + " timer-ends=" + sDhN[kDhTimers] + " gone=" + sDhN[kDhGone] + " load=" + sDhN[kDhLoad]
                + " kept-bodies=" + sDhN[kDhKept] + " errors=" + sDhN[kDhErrors] + " pending=" + sDhPending.Count + " on=" + (DhOn() ? 1 : 0) + " keep=" + (DhKeepOn() ? 1 : 0);
            ShortcutLog(r); CbDiag(r);
            return r;
        }
    }
}
