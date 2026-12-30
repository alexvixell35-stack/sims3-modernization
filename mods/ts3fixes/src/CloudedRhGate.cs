using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 159 park-all careers (kCloudedRabbitHoleHold; reader guards of sec. 74 install with it): a job / school whose
    // rabbit hole is out parks for every scope (in the CareerManager, unbound with its owner id; CloudedRabbitHoleHousehold.cs),
    // which ends the old hold (out of the manager) and its losses:
    //   G1 a new job / school while held lost the held one with no LeaveJob, TransferCareerEvent, quit record or pension;
    //   G2 a held NPC who joins the household was jobless until the next scan; G3 a held NPC instantiated (walk-on, T4 rebuild,
    //   far wake) was jobless for frames and forced a page-in each (storm);
    //   G4 active careers (XpBasedCareer) read their ActiveCareerLotID lot any time: pinned for household and instantiated Sims whenever clouding is on (no switch gate);
    //   G5 a re-cloud of a rabbit-hole lot goes through RhRecloudGate (refusal + detach) before CareerLocation.Dispose.
    // The occupation gate runs before every EA occupation change (CloudedRhGateCore): held -> parked, the lot pages in, the career
    // binds when its building is ready, else it is lent for the EA call. Off the sim thread, outside live mode or inside another
    // gate it yields: the career stays parked, never dropped. Sim.OnCreation runs it after EA's body (wake -> FixHook -> gate).
    // No mod data in saves: the parked career is EA's own object with EA's owner id; the record maps live in script statics.
    public static partial class Fixes
    {
        // park needs the hold switch and every reader guard (a guard that did not install: the old hold, fail closed)
        static bool RhParkOn() { return Instantiator.kCloudedRabbitHoleHold && sRhHhReadersOk && RhGateOk(); }

        // owner record: career -> lot of its building (mark record of the owner id at park, or the lot RhHhDetach left)
        static readonly Dictionary<Career, ulong> sRhParkLot = new Dictionary<Career, ulong>();
        static ulong RhRecLot(ObjectGuid g)
        {
            if (g == ObjectGuid.InvalidObjectGuid) return 0;
            try
            {
                int n = (int)CloudedIc.RhRec(-1, 0);
                for (int i = 0; i < n; i++)
                    if ((CloudedIc.RhRec(i, 2) | (ulong)CloudedIc.RhRec(i, 3) << 32) == g.Value)
                        return CloudedIc.RhRec(i, 0) | (ulong)CloudedIc.RhRec(i, 1) << 32;
            }
            catch (Exception) { }
            return 0;
        }

        static SimDescription RhCmOwner(CareerManager cm) { return cm == null || sRhCmDesc == null ? null : sRhCmDesc.GetValue(cm) as SimDescription; }

        // ---- the gate ----
        static bool sRhGating;
        static int sRhGateRuns, sRhGateYields, sRhGateUnholds, sRhGateBinds, sRhGateLends, sRhGateMissed;
        static void RhGateReset() { sRhParkLot.Clear(); sRhGating = false; sRhGateRuns = sRhGateYields = sRhGateUnholds = sRhGateBinds = sRhGateLends = sRhGateMissed = 0; RhLjReset(); }

        static readonly string[] kRhGateNames = { "acquire", "assign job", "assign school", "desc school", "leave job", "level", "household add", "active household", "creation" };

        // returns the SaveHold number of the careers lent for the EA call (RhHhUnlend after it), 0 = nothing lent
        static long RhGate(SimDescription d, int entry, bool targetIsPlayer)
        {
            RhHeld h;
            if (d == null || sRhHeld.Count == 0 || !sRhHeld.TryGetValue(d, out h)) return 0;
            int st = sRhHhParked.ContainsKey(d) ? CloudedRhGateCore.kStParked : CloudedRhGateCore.kStHeld;
            bool need = CloudedRhGateCore.Need(entry, RhScope(d), targetIsPlayer, entry == CloudedRhGateCore.kEnCreation && RhGateWindowDue(h));
            int a = CloudedRhGateCore.Gate(st, GameStates.IsLiveState, OnWorker(), sRhGating, need);
            sRhGateRuns++;
            if ((a & CloudedRhGateCore.kYield) != 0) { sRhGateYields++; return 0; }
            string why = "gate " + (entry >= 0 && entry < kRhGateNames.Length ? kRhGateNames[entry] : "?");
            sRhGating = true;
            try
            {
                if ((a & CloudedRhGateCore.kUnhold) != 0) RhUnhold(d, h);
                if ((a & CloudedRhGateCore.kPageIn) == 0) return 0;
                RhPageOwn(d, h, why);
                if (CloudedRhGateCore.Finish(RhBindable(d)) == CloudedRhGateCore.kBind)
                {
                    sRhHeld.Remove(d);
                    if (RhRebindOne(d, h) > 0) sRhGateBinds++;
                    return 0;
                }
                sRhGateLends++;
                return RhHhLend(d, why);
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhgate threw " + x.GetType().Name + " " + why); return 0; }
            finally { sRhGating = false; }
        }

        // creation of an NPC: is one of its waiting careers in its commute window (CloudedRhLiveCore.Due, unseen rule)?
        static bool RhGateWindowDue(RhHeld h)
        {
            try
            {
                foreach (Occupation o in new Occupation[] { h.Job, h.School })
                {
                    if (o == null) continue;
                    Career c = o as Career;
                    bool known = c != null && c.CurLevel != null;
                    if (CloudedRhLiveCore.Due(CloudedRhLiveCore.kUnseen, known, known && c.IsWorkDay, SimClock.HoursPassedOfDay, known ? c.StartTime : 0, known ? c.CurLevel.DayLength : 0)) return true;
                }
                return false;
            }
            catch (Exception) { return true; }
        }

        // a held job / school goes back into the manager, parked (EA's full fixup at its rebind: Unheld). A slot EA filled meanwhile
        // (only a path the gate does not cover) keeps the held one for RhTick, which logs the drop
        static void RhUnhold(SimDescription d, RhHeld h)
        {
            CareerManager cm = d.CareerManager;
            if (cm == null) return;
            bool any = false;
            foreach (FieldInfo fi in new FieldInfo[] { sRhJob, sRhSchool })
            {
                Occupation o = fi == sRhJob ? h.Job : h.School;
                if (o == null) continue;
                object cur = fi.GetValue(cm);
                if (cur == null) { fi.SetValue(cm, o); any = true; }
                else if (cur == o) any = true;
                else if (++sRhGateMissed <= 5) { string l = "cloudedborn: rhgate missed sim=" + d.FullName + " slot taken " + RhOcc(cur as Occupation) + " held " + RhOcc(o); ShortcutLog(l); DiagLine(l); }
                Career c = o as Career;
                if (c != null && !sRhParkLot.ContainsKey(c)) { ulong id = RhRecLot((ObjectGuid)sRhOwner.GetValue(c)); if (id != 0) sRhParkLot[c] = id; }
            }
            if (!any) return;
            h.Unheld = true;
            sRhHhParked[d] = true;
            sRhGateUnholds++;
        }

        // the lots of this Sim's waiting careers page in now (owner record first, else every out row whose career bits may host it)
        static void RhPageOwn(SimDescription d, RhHeld h, string why)
        {
            CareerManager cm = d.CareerManager;
            foreach (Occupation o in new Occupation[] { cm == null ? null : cm.Occupation, cm == null ? null : cm.School, h.Job, h.School })
            {
                Career c = o as Career;
                if (c == null || sRhLoc.GetValue(c) != null) continue;
                ulong id = RhHhLotOf(c);
                if (id != 0) { Lot lot = CbIndex(id) >= 0 ? LotManager.GetLot(id) : null; if (lot != null) CbFirst(lot, why); }
                else { ulong g = (ulong)c.Guid; RhPageRows(delegate (uint f) { return CloudedRhLiveCore.MayHost(f, g); }, why); }
            }
            sRhAnyOut = CbRhOut();
        }

        // every unbound career of the Sim has its building in the world with its CareerLocation made (RabbitHole.OnLoad ran): EA's
        // bind step can run now; a career without an owner id is EA's to decide
        static bool RhBindable(SimDescription d)
        {
            CareerManager cm = d.CareerManager;
            if (cm == null) return true;
            foreach (Occupation o in new Occupation[] { cm.Occupation, cm.School })
            {
                Career c = o as Career;
                if (c == null || sRhLoc.GetValue(c) != null) continue;
                ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                if (g == ObjectGuid.InvalidObjectGuid) continue;
                RabbitHole rh = GameObject.GetObject(g) as RabbitHole;
                if (rh == null || rh.CareerLocations == null || !rh.CareerLocations.ContainsKey((ulong)c.Guid)) return false;
            }
            return true;
        }

        // AssignJob / AssignSchool: the parked careers the Sim is boss or coworker of, lent without a page-in for the compare
        static readonly FieldInfo sRhBossOf = typeof(CareerManager).GetField("mBossOf", kInstAll), sRhCoworkerAt = typeof(CareerManager).GetField("mCoworkerAt", kInstAll);
        static long RhHhLendPeers(CareerManager cm)
        {
            if (cm == null || sRhHhParked.Count == 0) return 0;
            List<RhHhLent> lent = null;
            try
            {
                foreach (FieldInfo fi in new FieldInfo[] { sRhBossOf, sRhCoworkerAt })
                {
                    IDictionary m = fi == null ? null : fi.GetValue(cm) as IDictionary;
                    if (m == null) continue;
                    foreach (object k in new ArrayList(m.Keys))
                    {
                        Career c = k as Career;
                        if (c == null || !RhHhParkedOcc(c)) continue;
                        ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                        if (g == ObjectGuid.InvalidObjectGuid) continue;
                        RabbitHole rh = GameObject.GetObject(g) as RabbitHole;
                        CareerLocation loc = null;
                        if (rh != null && rh.CareerLocations != null) rh.CareerLocations.TryGetValue((ulong)c.Guid, out loc);
                        if (loc == null) { loc = new CareerLocation(); sRhLocOwnerF.SetValue(loc, rh); loc.Career = c; }
                        sRhLoc.SetValue(c, loc);
                        if (lent == null) lent = new List<RhHhLent>();
                        lent.Add(new RhHhLent(c, loc, g));
                    }
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhgate peers threw " + x.GetType().Name); }
            return SaveHold.Put(lent);
        }

        // ---- gate hooks (before EA's body; creation after it) ----
        static bool sHkGateAcq, sHkGateLeave, sHkGateLevel, sHkGateHh, sHkGateActive, sHkGateCreate, sHkGateLjn;
        static void RhGateInstall()
        {
            sHkGateAcq = Patch(typeof(CareerManager), "AcquireOccupation", new Type[] { typeof(AcquireOccupationParameters) }, typeof(RhGateManagerHook), "AcqHook", "AcqOrig");
            sHkGateLeave = Patch(typeof(Career), "LeaveJob", new Type[] { typeof(bool), typeof(Career.LeaveJobReason) }, typeof(RhGateCareerHook), "LeaveHook", "LeaveOrig");
            sHkGateLevel = Patch(typeof(Career), "PromoteIfShould", Type.EmptyTypes, typeof(RhGateCareerHook), "PromHook", "PromOrig")
                & Patch(typeof(Career), "DemoteSim", Type.EmptyTypes, typeof(RhGateCareerHook), "DemHook", "DemOrig")
                & Patch(typeof(XpBasedCareer), "LevelUp", Type.EmptyTypes, typeof(RhGateXpHook), "XpHook", "XpOrig");
            sHkGateHh = Patch(typeof(Household), "Add", new Type[] { typeof(SimDescription) }, typeof(RhGateHouseholdHook), "AddHook", "AddOrig");
            sHkGateActive = Patch(typeof(PlumbBob), "CheckForChangeInActiveHousehold", new Type[] { typeof(Household), typeof(bool) }, typeof(RhGateStaticHooks), "ActiveHook", "ActiveOrig");
            sHkGateCreate = RhGateCreateInstall();
            sHkGateLjn = RhLjInstall();
            TunedLog("rhgate", RhGateOk(), "occupation gate hooks acquire " + sHkGateAcq + " leave " + sHkGateLeave + " level " + sHkGateLevel + " household " + sHkGateHh + " active " + sHkGateActive + " creation " + sHkGateCreate + " pre-init leave " + sHkGateLjn);
        }
        // Sim.OnCreation post-hook, shared by the §159 gate and the far career hand-back (FarCareer.cs FcOnCreation, docs/406 §9.7):
        // installed once by whichever is on first; each part is inert without its own state (sRhHeld / sFc empty)
        static int sHkCreateTried;
        static bool sHkCreateOk;
        static bool RhGateCreateInstall()
        {
            if (sHkCreateTried++ == 0) sHkCreateOk = Patch(typeof(Sim), "OnCreation", Type.EmptyTypes, typeof(RhGateSimHook), "CreateHook", "CreateOrig");
            return sHkCreateOk;
        }
        // a gate hook that did not install: no career parks (RhParkOn, fail closed: the old hold)
        static bool RhGateOk() { return sHkGateAcq && sHkGateLeave && sHkGateLevel && sHkGateHh && sHkGateActive && sHkGateCreate && sHkGateLjn; }

        public class RhGateManagerHook
        {
            public bool AcqHook(AcquireOccupationParameters p)
            {
                SimDescription od = RhCmOwner((CareerManager)(object)this);
                if (CbCount() > 0 && od != null && RhScope(od) != CloudedRhLiveCore.kHousehold)
                {   // 1209: an NPC's job change (EA / NRaas job search): the careers compare names it; the caller walk is capped
                    string who = "-", by = "-";
                    if (sCkAcqWalks++ < 200) RhLjModCaller(out who, out by);
                    CkDropNote(od, "acquire", who + " via " + by);
                }
                long l = RhGate(od, CloudedRhGateCore.kEnAcquire, false);
                try { return AcqOrig(p); } finally { RhHhUnlend(l); }
            }
            public bool AcqOrig(AcquireOccupationParameters p) { return false; }
        }
        public class RhGateCareerHook
        {
            public void LeaveHook(bool showTNS, Career.LeaveJobReason reason)
            {
                long l = RhLjEnter((Career)(object)this, (int)reason, "leave job", true);   // sec. 159.1: the gate inside
                if (l == kLjSkip) return;
                try { LeaveOrig(showTNS, reason); } finally { RhLjExit(l); }
            }
            public void LeaveOrig(bool showTNS, Career.LeaveJobReason reason) { }
            public bool PromHook()
            {
                long l = RhGate(((Career)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false);
                try { return PromOrig(); } finally { RhHhUnlend(l); }
            }
            public bool PromOrig() { return false; }
            public void DemHook()
            {
                long l = RhGate(((Career)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false);
                try { DemOrig(); } finally { RhHhUnlend(l); }
            }
            public void DemOrig() { }
        }
        public class RhGateXpHook
        {
            public void XpHook()
            {
                long l = RhGate(((Occupation)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false);
                try { XpOrig(); } finally { RhHhUnlend(l); }
            }
            public void XpOrig() { }
        }
        public class RhGateHouseholdHook
        {
            public void AddHook(SimDescription simDescription)
            {
                Household me = (Household)(object)this;
                Household act = Household.ActiveHousehold;
                long l = RhGate(simDescription, CloudedRhGateCore.kEnHouseholdAdd, act == null || act == me);   // no active household = unknown = player
                try { AddOrig(simDescription); } finally { RhHhUnlend(l); }
            }
            public void AddOrig(SimDescription simDescription) { }
        }
        public static class RhGateStaticHooks
        {
            public static void ActiveHook(Household newHousehold, bool bForce)
            {
                long all = RhGateActive(newHousehold);
                try { ActiveOrig(newHousehold, bForce); } finally { RhHhUnlend(all); }
            }
            public static void ActiveOrig(Household newHousehold, bool bForce) { }
        }
        static long RhGateActive(Household newHousehold)   // own method: its enumerator must not be in the hook's saved frame
        {
            long all = 0;
            if (newHousehold != null && sRhHeld.Count > 0)
                foreach (SimDescription d in new List<SimDescription>(newHousehold.AllSimDescriptions))
                    all = RhHhJoin(all, RhGate(d, CloudedRhGateCore.kEnActiveChange, true));
            return all;
        }
        // Sim.OnCreation runs CareerManager.OnLoadFixup (FixHook) itself [verified]: the gate follows it, so a far wake / T4 rebuild
        // goes wake -> FixHook -> gate; nothing reads a lend after the body, so a lend is undone at once
        public class RhGateSimHook
        {
            public void CreateHook()
            {
                CreateOrig();
                Sim s = (Sim)(object)this;
                RhHhUnlend(RhGate(s.SimDescription, CloudedRhGateCore.kEnCreation, false));
                TgBuilt(s.SimDescription);
                FcOnCreation(s.SimDescription);   // far career hand-back (catches its own errors)
                FcL1Repair(s.SimDescription);     // after the hand-back; skips a Sim the hand-back re-arms next frame
                FcbOnCreation(s.SimDescription);   // FarChildBeeper.cs: child / beeper returns, beeper object lost while far (docs/1041 B5)
            }
            public void CreateOrig() { }
        }

        // ---- docs/370 sec. 159.1: leave / relocation of a parked career before its building is initialised ----
        // NRaas Overwatch's load cleanup (Corrections.FixCareer, OnDelayedWorldLoadFinished) reads CareerLoc == null on a parked
        // career and calls LeaveJobNow(kJobBecameInvalid) directly, or moves the job to the closest loaded building of the career
        // (CareerLoc setter) [verified NRaas source, read only]. The LeaveJob gate never saw it and the Career-level lend came too late
        // (rhhh read before init, sv-l1 1208n: a household Sim lost Political:6). Every outermost LeaveJob / LeaveJobNow frame (Career,
        // School, the EA overrides that do their own work after base, Film.LeaveJob) decides once (CloudedRhGateCore.LeaveNow): a mod's
        // invalid-location leave of a parked career is resolved (bind now, skip: the reason is gone) or deferred (skip; RhLjStep after
        // the bind: resolved, or rerun when the career is still without a location); every other leave is gated (page in, bind or
        // lend) and runs as before. A blocked relocation waits the same way (its stray Workers entry is removed when it resolves).
        // Never dropped, nothing saved: a deferred call lives in script statics; the career is EA's object unchanged.
        const long kLjSkip = -1;   // RhLjEnter answer: skip EA's body (deferred / resolved)
        static readonly Dictionary<Career, int> sRhLjLeave = new Dictionary<Career, int>();                 // career -> LeaveJobReason
        static readonly Dictionary<Career, CareerLocation> sRhLjReloc = new Dictionary<Career, CareerLocation>();   // career -> blocked target
        static readonly Dictionary<Type, bool> sRhLjPartialLogged = new Dictionary<Type, bool>();
        static readonly Dictionary<Type, bool> sRhLjHooked = new Dictionary<Type, bool>();
        static int sLjDepth, sRhLjDeferred, sRhLjResolved, sRhLjRerun, sRhLjObsolete, sRhLjRelocs, sRhLjPartial, sRhLjLogged;
        static void RhLjReset() { sRhLjLeave.Clear(); sRhLjReloc.Clear(); sLjDepth = 0; sRhLjDeferred = sRhLjResolved = sRhLjRerun = sRhLjObsolete = sRhLjRelocs = sRhLjPartial = sRhLjLogged = 0; }

        static void RhLjLog(string l) { if (++sRhLjLogged <= 30) { ShortcutLog(l); DiagLine(l); } }

        // the first caller frame outside the leave chain and our hooks: true = a script mod. docs/370 §159.3: the native frame walk
        // (CloudedIc.CallerFrames, Steam 1.67) decides first; the managed StackTrace when native has no answer (EA 1.69, older
        // ts3native, clouding off, no row outside the chain). by = "native" / "managed" / "none" (EA's rule then: gate, then run).
        static bool RhLjModCaller(out string who, out string by)
        {
            who = "?"; by = "none";
            string ours = typeof(Fixes).Assembly.GetName().Name;
            try
            {
                char[] buf = new char[4800];   // 32 rows of at most 3 x 48 chars + 3 separators
                int len = CloudedIc.CallerFrames(buf);
                if (len > 0)
                {
                    string[] a = new string[32], c = new string[32], m = new string[32];
                    int k = CloudedRhGateCore.PickCaller(a, c, m, CloudedRhGateCore.ParseFrames(buf, len, a, c, m), ours, out who);
                    if (k != 0) { by = "native"; return k == 2; }
                }
            }
            catch (Exception) { }
            try
            {
                System.Diagnostics.StackTrace st = new System.Diagnostics.StackTrace(1, false);
                int n = st.FrameCount;
                string[] a = new string[n], c = new string[n], m = new string[n];
                for (int i = 0; i < n; i++)
                {
                    MethodBase f = st.GetFrame(i).GetMethod();
                    if (f == null || f.DeclaringType == null) continue;
                    a[i] = f.DeclaringType.Assembly.GetName().Name; c[i] = f.DeclaringType.Name; m[i] = f.Name;
                }
                int k = CloudedRhGateCore.PickCaller(a, c, m, n, ours, out who);
                if (k != 0) { by = "managed"; return k == 2; }
            }
            catch (Exception) { }
            return false;   // unknown caller: EA's rule (gate, then run)
        }

        static bool RhLocValid(Career c)
        {
            CareerLocation l = c == null ? null : sRhLoc.GetValue(c) as CareerLocation;
            return l != null && l.Owner != null;
        }

        // the outermost leave frame decides; inner frames of the chain only lend (as before). kLjSkip = skip EA's body.
        static long RhLjEnter(Career c, int reason, string why, bool leaveJob)
        {
            SimDescription d = c == null ? null : c.OwnerDescription;
            if (sLjDepth > 0 || d == null) { sLjDepth++; return RhHhParkedOcc(c) ? RhHhLend(d, why) : 0; }
            sLjDepth++;
            long l = 0;
            try
            {
                bool parked = RhHhParkedOcc(c);
                string who = "-", by = "-";
                int a = CloudedRhGateCore.kLnRun;
                if (parked)
                {
                    bool mod = reason == CloudedRhGateCore.kReasonInvalid && RhLjModCaller(out who, out by);
                    bool bindNow = mod && GameStates.IsLiveState && !OnWorker() && RhBindable(d);
                    a = CloudedRhGateCore.LeaveNow(true, d.IsValidDescription, reason, mod, bindNow);
                    CkDropNote(d, "leave-parked", who + " via " + by + " reason " + (Career.LeaveJobReason)reason);
                    RhLjPartialCheck(c);
                    RhHeld hk;   // G-a: a job that is not the held one (the Sim is parked for school) passes the gate unbound
                    if (CbCount() > 0 && sRhHeld.TryGetValue(d, out hk) && hk.Job != c && hk.School != c && CkDropRoom("leave-unbound"))
                        CkDropLog("leave-unbound", c, who + " reason " + (Career.LeaveJobReason)reason);
                }
                else if (CbCount() > 0)
                {   // diag: an unparked leave while lots are clouded (the note is never capped, the log line is)
                    if (CkDropRoom("leave-run")) { RhLjModCaller(out who, out by); CkDropLog("leave-run", c, who + " by=" + by + " reason " + (Career.LeaveJobReason)reason); }
                    CkDropNote(d, "leave-run", who + " via " + by + " reason " + (Career.LeaveJobReason)reason);
                }
                if (a == CloudedRhGateCore.kLnResolve)
                {
                    RhHeld h;
                    if (sRhHeld.TryGetValue(d, out h)) { sRhHeld.Remove(d); RhRebindOne(d, h); }
                    if (RhLocValid(c)) { sRhLjResolved++; RhLjLog("cloudedborn: rhleave resolved sim=" + d.FullName + " job " + RhOcc(c) + " by " + who + " by=" + by); sLjDepth--; return kLjSkip; }
                    a = CloudedRhGateCore.kLnDefer;   // the bind left it without a location: wait for RhLjStep (rerun there)
                }
                if (a == CloudedRhGateCore.kLnDefer)
                {
                    sRhLjLeave[c] = reason;
                    sRhLjDeferred++;
                    RhLjLog("cloudedborn: rhleave deferred sim=" + d.FullName + " job " + RhOcc(c) + " reason " + (Career.LeaveJobReason)reason + " by " + who + " by=" + by + " scope " + RhScope(d));
                    sLjDepth--;
                    return kLjSkip;
                }
                if (a == CloudedRhGateCore.kLnGate || leaveJob) l = RhGate(d, CloudedRhGateCore.kEnLeave, false);
                if (RhHhParkedOcc(c)) l = RhHhJoin(l, RhHhLend(d, why));
            }
            catch (Exception x) { ShortcutLog("cloudedborn: rhleave threw " + x.GetType().Name + " " + why); if (l == 0 && RhHhParkedOcc(c)) l = RhHhLend(d, why); }
            return l;
        }
        static void RhLjExit(long l)
        {
            List<RhHhLent> lent = SaveHold.Get<List<RhHhLent>>(l);
            if (l != 0 && lent == null) return;   // a frame saved before the load: its depth and its lend were that session's
            if (sLjDepth > 0) sLjDepth--;
            RhLjOrphanLeave(lent);
            RhHhUnlend(l);
        }

        // docs/370 §199: a leave that ran on a stand-in without its building (rhhh read before init: Urnstone.WorldBuilderDeathProcessSim
        // -> CareerManager.LeaveAllJobs(kDied), sv-careers-park-all 1209) iterated no CareerLoc.Workers; EA's per-worker step of
        // Career.LeaveJobNow runs here on vanilla's Workers of that building (the other waiting careers, parked or held), any scope.
        static void RhLjOrphanLeave(List<RhHhLent> l)
        {
            if (l == null) return;
            foreach (RhHhLent x in l)
            {
                try
                {
                    SimDescription dead = x.C.OwnerDescription;
                    CareerManager cm = dead == null ? null : dead.CareerManager;
                    bool inMgr = cm != null && (cm.Occupation == x.C || cm.School == x.C);
                    if (dead == null || !CloudedRhGateCore.OrphanLeaveOwed(x.L.Owner == null, inMgr)) continue;
                    List<SimDescription> ws = new List<SimDescription>(sRhHhParked.Keys);
                    foreach (SimDescription w in sRhHeld.Keys) if (!sRhHhParked.ContainsKey(w)) ws.Add(w);
                    int cw = 0, boss = 0;
                    foreach (SimDescription w in ws)
                    {
                        CareerManager wm = w == null ? null : w.CareerManager;
                        RhHeld h; sRhHeld.TryGetValue(w, out h);
                        List<Career> seen = new List<Career>();
                        foreach (Occupation o in new Occupation[] { wm == null ? null : wm.Occupation, wm == null ? null : wm.School, h == null ? null : h.Job, h == null ? null : h.School })
                        {
                            Career c = o as Career;
                            if (c == null || seen.Contains(c)) continue;
                            seen.Add(c);
                            if (!CloudedRhGateCore.SameWorkplace(w == dead, (ulong)c.Guid, (ulong)x.C.Guid, ((ObjectGuid)sRhOwner.GetValue(c)).Value, x.G.Value)) continue;
                            if (c.Coworkers.Contains(dead)) cw++;
                            c.RemoveCoworker(dead);
                            if (c.Boss == dead) { c.SetBoss(null); boss++; }
                        }
                    }
                    RhLjLog("cloudedborn: rhleave orphan cleanup sim=" + dead.FullName + " job " + RhOcc(x.C) + " coworkers " + cw + " bosses " + boss);
                }
                catch (Exception e) { ShortcutLog("cloudedborn: rhleave orphan cleanup threw " + e.GetType().Name); }
            }
        }

        // a mod career type with its own LeaveJobNow / LeaveJob override we did not hook: its own code ran before our frame (logged once)
        static void RhLjPartialCheck(Career c)
        {
            Type t = c.GetType();
            if (sRhLjHooked.ContainsKey(t) || sRhLjPartialLogged.ContainsKey(t)) return;
            Type own = CloudedRhGateCore.UnhookedOwn(t, typeof(Career), "LeaveJobNow", new Type[] { typeof(Career.LeaveJobReason) }, sRhLjHooked.Keys);   // §191
            if (own == null) { sRhLjHooked[t] = true; return; }
            sRhLjPartialLogged[t] = true; sRhLjPartial++;
            RhLjLog("cloudedborn: rhleave partial type=" + t.FullName + " own=" + own.FullName + " (its own LeaveJobNow ran before the gate)");
        }

        // Career.CareerLoc setter: a parked career moved to another building by a caller outside our bind / gate waits like a leave
        static bool RhLjBlockReloc(Career c, CareerLocation value)
        {
            if (sRhHhParked.Count == 0 || c == null) return false;
            if (!RhHhParkedOcc(c)) return false;
            ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
            // a new career EA is assigning (AssignJob: no owner id yet) or one under FixHook's mask is not a parked job
            if (g == ObjectGuid.InvalidObjectGuid) return false;
            bool same = value != null && value.Owner != null && value.Owner.ObjectId == g;
            if (!CloudedRhGateCore.BlockReloc(true, value == null, same, sRhGating || sRhRebind)) return false;
            sRhLjReloc[c] = value;
            sRhLjRelocs++;
            string who, by; RhLjModCaller(out who, out by);
            RhLjLog("cloudedborn: rhleave relocation deferred sim=" + c.OwnerDescription.FullName + " job " + RhOcc(c) + " by " + who + " by=" + by);
            return true;
        }

        // RhTick, every frame: each deferred leave / relocation once its career is no longer parked
        static void RhLjStep()
        {
            if (sRhLjLeave.Count == 0 && sRhLjReloc.Count == 0) return;
            foreach (Career c in new List<Career>(sRhLjLeave.Keys)) RhLjStepOne(c, true);
            foreach (Career c in new List<Career>(sRhLjReloc.Keys)) RhLjStepOne(c, false);
        }
        static void RhLjStepOne(Career c, bool leave)
        {
            try
            {
                SimDescription d = c.OwnerDescription;
                CareerManager cm = d == null ? null : d.CareerManager;
                RhHeld h = null;
                bool held = d != null && sRhHeld.TryGetValue(d, out h) && h != null && (h.Job == c || h.School == c);
                bool current = held || (cm != null && (cm.Occupation == c || cm.School == c));
                bool parked = held || RhHhParkedOcc(c);
                int s = CloudedRhGateCore.DeferStep(d != null && d.IsValidDescription, current, parked, RhLocValid(c));
                if (s == CloudedRhGateCore.kDsWait) return;
                int reason = 0; CareerLocation to = null;
                if (leave) { reason = sRhLjLeave[c]; sRhLjLeave.Remove(c); } else { to = sRhLjReloc[c]; sRhLjReloc.Remove(c); }
                string name = d == null ? "?" : d.FullName;
                if (s == CloudedRhGateCore.kDsRerun)
                {
                    sRhLjRerun++;
                    RhLjLog("cloudedborn: rhleave rerun sim=" + name + " job " + RhOcc(c) + (leave ? " reason " + (Career.LeaveJobReason)reason : " relocation"));
                    if (leave)
                    {
                        MethodInfo m = c.GetType().GetMethod("LeaveJobNow", kInstAll, null, new Type[] { typeof(Career.LeaveJobReason) }, null);
                        ((Action<Career.LeaveJobReason>)Bind(typeof(Action<Career.LeaveJobReason>), c, m))((Career.LeaveJobReason)reason);
                    }
                    else c.CareerLoc = to;   // the mod's own Workers.Add stays (vanilla with the mod)
                    return;
                }
                if (s == CloudedRhGateCore.kDsResolved) sRhLjResolved++; else sRhLjObsolete++;
                if (!leave && to != null && to.Workers != null && d != null && sRhLoc.GetValue(c) != to) to.Workers.Remove(d);   // the mod's stray Workers.Add
                RhLjLog("cloudedborn: rhleave " + (s == CloudedRhGateCore.kDsResolved ? "resolved" : "obsolete") + " sim=" + name + " job " + RhOcc(c) + (leave ? "" : " relocation"));
            }
            catch (Exception x) { sRhLjLeave.Remove(c); sRhLjReloc.Remove(c); ShortcutLog("cloudedborn: rhleave step threw " + x.GetType().Name); }
        }

        // docs/370 sec. 159.2: every override of a gated virtual entry, in every loaded script assembly (EA and mods alike), gets a
        // pool slot hook (CloudedRhGateSlots.cs), so the gate runs in the outermost frame of each override. Career / School /
        // XpBasedCareer's own declarations keep their named hooks. A type left without a hook (pool full, swap refused) keeps the
        // `rhleave partial` ceiling log.
        static readonly Dictionary<IntPtr, string> sRhLjHookedMethods = new Dictionary<IntPtr, string>();
        static int sRhLjHookTypes, sRhLjHookMethods, sRhLjHookFull, sRhLjHookFailed;
        static bool RhLjInstall()
        {
            sRhLjHooked[typeof(Career)] = true; sRhLjHooked[typeof(School)] = true;   // Career / School: CloudedRabbitHoleHousehold.cs
            List<Type> types = new List<Type>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { types.AddRange(a.GetTypes()); }
                catch (ReflectionTypeLoadException x) { foreach (Type t in x.Types) if (t != null) types.Add(t); }
                catch (Exception) { }
            }
            Type lr = typeof(Career.LeaveJobReason);
            Dictionary<Type, bool> seen = new Dictionary<Type, bool>();
            bool ok = true;
            ok &= RhLjHookAll(types, typeof(Career), "LeaveJobNow", new Type[] { lr }, new Type[] { typeof(School) }, kRhSlotsLjn, seen);
            ok &= RhLjHookAll(types, typeof(Career), "LeaveJob", new Type[] { typeof(bool), lr }, null, kRhSlotsLj, seen);
            ok &= RhLjHookAll(types, typeof(Career), "PromoteIfShould", Type.EmptyTypes, null, kRhSlotsProm, seen);
            ok &= RhLjHookAll(types, typeof(Career), "DemoteSim", Type.EmptyTypes, null, kRhSlotsDem, seen);
            ok &= RhLjHookAll(types, typeof(XpBasedCareer), "LevelUp", Type.EmptyTypes, null, kRhSlotsLvl, seen);
            sRhLjHookTypes = seen.Count;
            string sum = "cloudedborn: rhleave hooks types=" + sRhLjHookTypes + " methods=" + sRhLjHookMethods + " pool-full=" + sRhLjHookFull + " failed=" + sRhLjHookFailed;
            ShortcutLog(sum); DiagLine(sum);
            ok &= Patch(typeof(Career), "set_CareerLoc", new Type[] { typeof(CareerLocation) }, typeof(RhLjLocHook), "SetHook", "SetOrig");
            return ok;
        }
        // one entry: the overrides found, each on the next free slot of its pool; false = an EA override left without a hook
        static bool RhLjHookAll(List<Type> types, Type root, string name, Type[] args, Type[] skip, Type[] pool, Dictionary<Type, bool> seen)
        {
            bool ok = true;
            int next = 0;
            foreach (MethodInfo m in CloudedRhGateCore.Overrides(types, root, name, args, skip))
            {
                Type t = m.DeclaringType;
                bool ea = CloudedRhGateCore.FrameKind(t.Assembly.GetName().Name) == 1;
                bool done = next < pool.Length && Patch(t, name, args, pool[next], "H", "O");
                string l;
                if (done)
                {
                    next++; sRhLjHookMethods++; seen[t] = true;
                    if (name == "LeaveJobNow") sRhLjHooked[t] = true;
                    sRhLjHookedMethods[m.MethodHandle.Value] = t.FullName + "." + name;
                    l = "cloudedborn: rhleave hooked type=" + t.FullName + " method=" + name + " slot=" + pool[next - 1].Name + (ea ? " ea" : " mod");
                }
                else
                {
                    if (next >= pool.Length) sRhLjHookFull++; else sRhLjHookFailed++;
                    if (ea) ok = false;   // an EA override must be covered (fail closed); a mod one keeps the partial ceiling
                    l = "cloudedborn: rhleave unhooked type=" + t.FullName + " method=" + name + (next >= pool.Length ? " pool full" : " swap refused");
                }
                ShortcutLog(l); DiagLine(l);
            }
            return ok;
        }
        // a harness stand-in for a mod career type that overrides LeaveJobNow (EA's Medical underneath): the load scan must hook it
        // like any other override (harness op rhleave-hooks: harness True). Never instantiated by the game.
        public class RhHarnessModCareer : Medical
        {
            public static int sBodies;
            protected override void LeaveJobNow(Career.LeaveJobReason reason) { sBodies++; base.LeaveJobNow(reason); }
        }
        public class RhLjLocHook
        {
            public void SetHook(CareerLocation value) { if (RhLjBlockReloc((Career)(object)this, value)) return; SetOrig(value); }
            public void SetOrig(CareerLocation value) { }
        }

        // ---- G4 active careers: the ActiveCareerLotID lot of a household or instantiated Sim stays in (CbScan) ----
        static readonly Dictionary<ulong, string> sAcLots = new Dictionary<ulong, string>();
        static readonly Dictionary<ulong, bool> sAcLogged = new Dictionary<ulong, bool>();
        static void AcScanBegin()
        {
            sAcLots.Clear();
            try
            {
                List<SimDescription> ds = new List<SimDescription>();
                foreach (Sim s in LotManager.Actors) if (s != null && s.SimDescription != null) ds.Add(s.SimDescription);
                Household act = Household.ActiveHousehold;
                if (act != null) ds.AddRange(act.AllSimDescriptions);
                foreach (SimDescription d in ds)
                {
                    Occupation o = d.CareerManager == null ? null : d.CareerManager.Occupation;
                    if (o == null || !o.IsActive) continue;
                    ulong id = o.ActiveCareerLotID;
                    if (id != 0) sAcLots[id] = o.Guid.ToString();
                }
            }
            catch (Exception x) { ShortcutLog("cloudedborn: active career scan threw " + x.GetType().Name); }
        }
        static int AcMust(ulong id)
        {
            string g;
            if (!sAcLots.TryGetValue(id, out g)) return CloudedCore.kCloudable;
            if (!sAcLogged.ContainsKey(id)) { sAcLogged[id] = true; CbDiag("cloudedborn: active career lot=0x" + id.ToString("X16") + " career=" + g + " pinned"); }
            return CloudedCore.kPinned;
        }

        // ---- harness ops (docs/370 sec. 159 repros) ----
        // switch: a loaded building of another career; transfer: a loaded building of the same career other than the Sim's own
        static CareerLocation RhGateTarget(string kase, Occupation old)
        {
            if (old == null) return null;
            ObjectGuid oldOwner = old is Career ? (ObjectGuid)sRhOwner.GetValue(old) : ObjectGuid.InvalidObjectGuid;
            RabbitHole[] loaded;
            tRhqPass = true;   // loaded rabbit holes only: the query must not page the old building in (the case is "old job out")
            try { loaded = Sims3.Gameplay.Queries.GetObjects<RabbitHole>(); } finally { tRhqPass = false; }
            foreach (RabbitHole rh in loaded)
                if (rh != null && rh.CareerLocations != null && rh.ObjectId != oldOwner)
                    foreach (CareerLocation l in rh.CareerLocations.Values)
                        if (l != null && l.Career != null && (kase == "switch" ? l.Career.Guid != old.Guid : l.Career.Guid == old.Guid)) return l;
            return null;
        }
        //   rhgate: counters + parked / held by scope; rhgate-<case>[:hh|npc]: one EA entry on a Sim whose career waits, then its state
        static string RhGateCheck(string op)
        {
            int hh = 0, inst = 0, unseen = 0, held = 0;
            foreach (KeyValuePair<SimDescription, RhHeld> kv in sRhHeld)
            {
                if (!sRhHhParked.ContainsKey(kv.Key)) { held++; continue; }
                int sc = RhScope(kv.Key);
                if (sc == CloudedRhLiveCore.kHousehold) hh++; else if (sc == CloudedRhLiveCore.kInstantiated) inst++; else unseen++;
            }
            string counts = " parked hh " + hh + " inst " + inst + " unseen " + unseen + " held " + held + " runs " + sRhGateRuns + " yields " + sRhGateYields
                + " unholds " + sRhGateUnholds + " binds " + sRhGateBinds + " lends " + sRhGateLends + " missed " + sRhGateMissed + " ok " + RhGateOk() + " park " + RhParkOn()
                + " leave deferred " + sRhLjDeferred + " resolved " + sRhLjResolved + " rerun " + sRhLjRerun + " obsolete " + sRhLjObsolete + " reloc " + sRhLjRelocs + " pending " + (sRhLjLeave.Count + sRhLjReloc.Count) + " partial " + sRhLjPartial;
            if (op == "rhgate") return "cloudedborn: rhgate" + counts;
            if (op == "rhgate-hooks")   // sec. 159.2: the load scan of overrides (EA + mods), the harness stand-in included
            {
                MethodInfo hm = typeof(RhHarnessModCareer).GetMethod("LeaveJobNow", kInstAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Career.LeaveJobReason) }, null);
                return "cloudedborn: rhgate hooks types " + sRhLjHookTypes + " methods " + sRhLjHookMethods + " pool-full " + sRhLjHookFull + " failed " + sRhLjHookFailed
                    + " partial " + sRhLjPartial + " harness " + (hm != null && sRhLjHookedMethods.ContainsKey(hm.MethodHandle.Value)) + " ok " + RhGateOk();
            }
            if (op == "rhunseen" || op == "rhunseen:advance")
            {   // 12-10 (docs/401): pick an unseen NPC worker whose job is at a rabbit hole, camera away; :advance sets the clock one hour before its start (EA AddOneHour)
                int cand = 0, camNear = 0;
                SimDescription pick = null; Career pc = null; RabbitHole prh = null;
                Vector3 cam = CameraController.GetTarget();
                foreach (SimDescription k in Household.EveryHumanSimDescription())
                {
                    try
                    {
                        if (k == null || RhScope(k) != CloudedRhLiveCore.kUnseen || !k.YoungAdultOrAbove || k.CareerManager == null) continue;   // household, selected and unknown scope never (RhScope)
                        RhHeld hk;
                        Career c = (sRhHeld.TryGetValue(k, out hk) ? hk.Job : k.CareerManager.Occupation) as Career;
                        if (c == null || c.CurLevel == null || !c.IsWorkDay || c.CurLevel.DayLength <= 0) continue;
                        RabbitHole rh = c.CareerLoc == null ? null : c.CareerLoc.Owner as RabbitHole;
                        if (rh == null) continue;
                        Vector3 d3 = rh.Position - cam;
                        if (d3.x * d3.x + d3.z * d3.z < 150f * 150f) { camNear++; continue; }   // camera away from the building
                        cand++;
                        if (pick == null) { pick = k; pc = c; prh = rh; }
                    }
                    catch (Exception) { }
                }
                if (pick == null) return "cloudedborn: rhunseen none cand 0 camnear " + camNear + counts;
                float start = pc.StartTime;
                if (op == "rhunseen:advance")
                {
                    int hr = ((int)Math.Floor(start) + 23) % 24, n = 0;
                    while (SimClock.Hours24 != hr && n++ < 24) SimClock.AddOneHour();
                }
                return "cloudedborn: rhunseen pick sim=" + pick.FullName + " rh=" + prh.GetType().Name + " start " + start.ToString("0.0") + " hour " + SimClock.Hours24
                    + " cand " + cand + " camnear " + camNear + " unseen " + (pick.CreatedSim == null) + " held " + sRhHeld.ContainsKey(pick) + counts;
            }
            if (op == "rhactive")
            {
                int n = 0, outN = 0;
                foreach (KeyValuePair<ulong, string> kv in sAcLots) { n++; if (CbIndex(kv.Key) >= 0) outN++; }
                return "cloudedborn: rhactive lots " + n + " out " + outN;
            }
            if (op.StartsWith("rhjoin:"))   // a household adult takes this career (newspaper path, no UI); active careers report their lot
            {
                Household act = Household.ActiveHousehold;
                SimDescription who = null;
                if (act != null) foreach (SimDescription k in act.AllSimDescriptions) if (k != null && k.YoungAdultOrAbove && k.CareerManager != null) { who = k; break; }
                if (who == null) return "cloudedborn: rhjoin no household adult" + counts;
                string jr;
                try
                {
                    OccupationNames n = (OccupationNames)Enum.Parse(typeof(OccupationNames), op.Substring(7));
                    // a rabbit-hole Career needs a location (EA Career.SetAttributesForNewJob: location.Workers.Add, NRE on null)
                    Career rc = CareerManager.GetStaticCareer(n);
                    CareerLocation at = rc != null && rc.Locations != null && rc.Locations.Count > 0 ? rc.Locations[0] : null;
                    if (rc != null && at == null) return "cloudedborn: rhjoin " + op.Substring(7) + " sim=" + who.FullName + " no location" + counts;
                    AcquireOccupationParameters ap = at != null ? new AcquireOccupationParameters(at, false, false) : new AcquireOccupationParameters(n, false, false);
                    ap.ForceAutomaticChange = true;   // no leave-old-job dialog for the selectable Sim
                    CkNotePicks(sCbPickSeen);   // the job it leaves: its EA boss / coworker picks stay out of the careers compare
                    bool ok = who.CareerManager.AcquireOccupation(ap);
                    Occupation o = who.CareerManager.Occupation;
                    ulong lot = o != null && o.IsActive ? o.ActiveCareerLotID : 0;
                    jr = " acquired " + ok + " job " + RhOcc(o) + " active " + (o != null && o.IsActive) + " lot 0x" + lot.ToString("X16") + " out " + (lot != 0 && CbIndex(lot) >= 0);
                }
                catch (Exception x) { jr = " threw " + x.GetType().Name + ": " + x.Message; }
                return "cloudedborn: rhjoin " + op.Substring(7) + " sim=" + who.FullName + jr + counts;
            }
            string kase = op.Substring("rhgate-".Length), want = "any";
            int colon = kase.IndexOf(':');
            if (colon >= 0) { want = kase.Substring(colon + 1); kase = kase.Substring(0, colon); }
            SimDescription d = null;
            foreach (SimDescription k in sRhHeld.Keys)
            {
                bool player = RhScope(k) == CloudedRhLiveCore.kHousehold;
                if ((want == "hh" && !player) || (want == "npc" && player) || k.CareerManager == null) continue;
                if (kase != "ageup" && !k.YoungAdultOrAbove) continue;
                if (kase == "t4" && k.CreatedSim != null) continue;
                if (kase == "marry" && (Household.ActiveHousehold == null || k.Household == Household.ActiveHousehold)) continue;
                if (kase == "ageup" ? k.CareerManager.School == null && sRhHeld[k].School == null : k.CareerManager.Occupation == null && sRhHeld[k].Job == null) continue;
                // switch / transfer: a Sim whose job has a loaded target (transfer = same career, another building; Bridgeport has several)
                if ((kase == "switch" || kase == "transfer") && RhGateTarget(kase, sRhHeld[k].Job ?? k.CareerManager.Occupation) == null) continue;
                // sec. 159.1: a parked (in the manager, unbound) job; reloc also needs another loaded building of the career
                if ((kase == "leaveinvalid" || kase == "reloc") && !RhHhParkedOcc(k.CareerManager.Occupation)) continue;
                if (kase == "reloc" && RhGateTarget("transfer", k.CareerManager.Occupation) == null) continue;
                d = k; break;
            }
            if (d == null) return "cloudedborn: rhgate " + kase + " no waiting Sim (" + want + ")" + counts;
            CareerManager cm = d.CareerManager;
            Occupation old = sRhHeld[d].Job ?? cm.Occupation;
            string before = RhOcc(old), r;
            CkNotePicks(sCbPickSeen);   // the job it changes: its EA boss / coworker picks stay out of the careers compare
            try
            {
                if (kase == "switch" || kase == "transfer")
                {
                    CareerLocation to = RhGateTarget(kase, old);
                    if (to == null) return "cloudedborn: rhgate " + kase + " no target location" + counts;
                    AcquireOccupationParameters ap = new AcquireOccupationParameters(to, false, false);
                    ap.ForceAutomaticChange = true;
                    bool ok = cm.AcquireOccupation(ap);
                    r = " acquired " + ok + " now " + RhOcc(cm.Occupation) + " quit " + cm.QuitCareers.ContainsKey(old.Guid);
                }
                else if (kase == "quit" || kase == "fire" || kase == "retire")
                {
                    Occupation now = cm.Occupation ?? old;   // a held job: Career.LeaveJob's gate puts it back first
                    if (kase == "quit") now.LeaveJob(false, Career.LeaveJobReason.kQuit);
                    else if (kase == "fire") now.FireSim(false);
                    else now.RetireNoConfirmation();
                    r = " now " + RhOcc(cm.Occupation) + " quit " + cm.QuitCareers.ContainsKey(old.Guid) + " retired " + (cm.RetiredCareer != null);
                }
                else if (kase == "ageup")
                {
                    School s0 = (School)(sRhHeld[d].School ?? cm.School);
                    before = RhOcc(s0);
                    bool ok = d.AssignSchool(false);
                    r = " assigned " + ok + " school " + RhOcc(cm.School) + " same " + (cm.School == s0);
                }
                else if (kase == "marry")
                {
                    Household act = Household.ActiveHousehold;
                    if (act == null || d.Household == act) return "cloudedborn: rhgate marry no NPC / no active household" + counts;
                    if (d.Household != null) d.Household.Remove(d);
                    act.Add(d);
                    r = " joined job " + RhOcc(cm.Occupation) + " same " + (cm.Occupation == old);
                }
                else if (kase == "t4")
                {
                    if (d.CreatedSim != null) return "cloudedborn: rhgate t4 already instantiated" + counts;
                    Household act = Household.ActiveHousehold;
                    Lot home = act == null ? null : act.LotHome;
                    Sim s = home == null ? null : d.Instantiate(home.Position);
                    r = " sim " + (s != null) + " job " + RhOcc(cm.Occupation) + " same " + (cm.Occupation == old);
                }
                else if (kase == "leaveinvalid" || kase == "reloc")
                {
                    // sec. 159.1: what NRaas Corrections.FixCareer does to a career with no location, called from outside EA (the agent)
                    Career c = cm.Occupation as Career;
                    int d0 = sRhLjDeferred, r0 = sRhLjResolved, l0 = sRhLjRelocs;
                    if (kase == "leaveinvalid")
                    {
                        MethodInfo m = c.GetType().GetMethod("LeaveJobNow", kInstAll, null, new Type[] { typeof(Career.LeaveJobReason) }, null);
                        ((Action<Career.LeaveJobReason>)Bind(typeof(Action<Career.LeaveJobReason>), c, m))(Career.LeaveJobReason.kJobBecameInvalid);
                    }
                    else
                    {
                        CareerLocation to = RhGateTarget("transfer", c);
                        c.CareerLoc = to;
                        if (!to.Workers.Contains(d)) to.Workers.Add(d);
                    }
                    r = " job " + RhOcc(cm.Occupation) + " kept " + (cm.Occupation == c) + " deferred " + (sRhLjDeferred - d0) + " resolved " + (sRhLjResolved - r0)
                        + " reloc " + (sRhLjRelocs - l0) + " unmoved " + (sRhLoc.GetValue(c) == null || RhLocValid(c) && ((CareerLocation)sRhLoc.GetValue(c)).Owner.ObjectId == (ObjectGuid)sRhOwner.GetValue(c));
                }
                else return "cloudedborn: rhgate unknown case " + kase;
            }
            catch (Exception x) { r = " threw " + x.GetType().Name + ": " + x.Message; }
            return "cloudedborn: rhgate " + kase + " sim=" + d.FullName + " was " + before + r + " waiting " + sRhHeld.ContainsKey(d) + counts;
        }
    }
}
