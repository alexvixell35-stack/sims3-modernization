using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using L1 = Ts3Fixes.FarCareerL1Core;

namespace Ts3Fixes
{
    // far-rh L1 completion (docs/406 §9.6, switch farrhl1, default ON). Extends the far-Sim career step (FarCareer.cs) and
    // reuses its detach / reattach: two calls there (FcL1Strip after its work-day strip, FcL1Rearm after its
    // OnSetupWorkDayAlarms), no second path. Nothing here touches L2: CareerLoc, Workers, locations and lots stay as they are.
    //   Strip (switch on, at the step's detach, same gates: scope Other only, FcPlayer = shared FxDescScope + IsPlayerDesc,
    //   unknown = household): the five ProSports game-day alarms (AlwaysPersisted, ProSports.cs:897-901; their handlers
    //   expect a Sim, census A-class E11/E12/E24/E28), the demotion alarm (AlwaysPersisted, Career.cs:4206; mDemotionImminent
    //   kept), and carpools through EA's public virtual RemoveCarpool (base + ProSports game-day carpools).
    //   Re-arm (at the step's reattach, whenever something was stripped, also with the switch off by then):
    //   game days as EA's SetLevel arms them (same times, days, names, AlwaysPersisted) only when none is armed and a Sim
    //   exists; demotion through EA's AddDemotionAlarm while still imminent (a level change at reattach cleared it);
    //   carpool through EA's ScheduleCarpool under the Career.OnStartup condition; the go-to-work one-shot (stripped by the
    //   step with the work-day alarms, AlwaysPersisted, Occupation.cs:3413) through EA's own two-hours-before handler when
    //   the reattach falls inside that window (the re-armed day alarm only covers the next work day). Each re-arm first
    //   removes a still-armed handle of its kind: no double alarm.
    // Not restored: the ProSports boo broadcaster (not saved; a loaded save has none either).
    // Counters [6490-6497] (docs/registry.md): stripped, game days re-armed, demotion re-armed, go-to-work re-armed,
    // carpools removed, not re-armed (no Sim / job gone), must-be-0 (a player Sim reached a strip or a double was seen), errors.
    public static partial class Fixes
    {
        const int kL1 = 6490;
        const int L1Stripped = 0, L1GameDay = 1, L1Demotion = 2, L1GoToWork = 3, L1Carpool = 4, L1NotRearmed = 5, L1Must0 = 6, L1Errors = 7, kL1N = 8;
        static readonly int[] sL1N = new int[kL1N];
        static readonly Dictionary<ulong, int> sFcL1 = new Dictionary<ulong, int>();      // far id -> stripped kinds
        static readonly Dictionary<ulong, double[]> sFcL1Dem = new Dictionary<ulong, double[]>();   // far id -> {warning hours left, absolute hour} at the detach
        static readonly Dictionary<ulong, string> sFcL1Back = new Dictionary<ulong, string>();   // harness: last re-arm line
        static readonly Dictionary<ulong, int> sFcL1BackM = new Dictionary<ulong, int>();        // harness: kinds stripped before it
        static FieldInfo sL1DemH, sL1DemI, sL1Pool, sL1AmTimers, sL1TimerCb;
        static FieldInfo[] sL1Gd;
        static MethodInfo sL1AddDem, sL1TwoHour, sL1GoToWorkH;
        delegate void L1HandlerFn();
        static MethodInfo[] sL1GdM;
        static FieldInfo sL1GStart, sL1GLen, sL1GDays;
        static int sL1Ref;   // 0 not tried, 1 ok, -1 failed
        static readonly string[] kL1GdF = { "mGameDayEarlyWarningBeforeStartHandle", "mGameDayHourBeforeStartHandle", "mGameDayEndHandle", "mGameDayStartHandle", "mGameDayHourAfterStartHandle" };
        static readonly string[] kL1GdM = { "GameDayEarlyWarningBeforeStartAlarmHandler", "GameDayHourBeforeStartAlarmHandler", "GameDayEndAlarmHandler", "GameDayStartAlarmHandler", "GameDayHourAfterStartAlarmHandler" };

        static bool L1On() { return ShortcutOn("farrhl1"); }

        static void L1Count(int i, long by)
        {
            long v = sL1N[i] + by;
            sL1N[i] = v > int.MaxValue ? int.MaxValue : (int)v;
            int[] k = PatchCounters();
            for (int j = 0; j < kL1N; j++) k[kL1 + j] = sL1N[j];
        }

        static bool L1Reflect()
        {
            if (sL1Ref != 0) return sL1Ref > 0;
            sL1Ref = -1;
            const BindingFlags I = BindingFlags.Instance | BindingFlags.NonPublic, S = BindingFlags.Static | BindingFlags.NonPublic;
            sL1DemH = typeof(Career).GetField("mDemotionHandle", I);
            sL1DemI = typeof(Career).GetField("mDemotionImminent", I);
            sL1Pool = typeof(Occupation).GetField("mbCarpoolEnabled", I);
            sL1AddDem = typeof(Career).GetMethod("AddDemotionAlarm", I, null, Type.EmptyTypes, null);
            sL1TwoHour = typeof(Occupation).GetMethod("RegularWorkDayTwoHourBeforeStartAlarmHandler", I, null, Type.EmptyTypes, null);
            sL1GoToWorkH = typeof(Occupation).GetMethod("RegularWorkDayGoToWorkHandle", I, null, Type.EmptyTypes, null);
            sL1GStart = typeof(ProSports).GetField("kGameStartTime", S);
            sL1GLen = typeof(ProSports).GetField("kGameLength", S);
            sL1GDays = typeof(ProSports).GetField("kDaysToPlayGame", S);
            Type timer = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
            sL1AmTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
            sL1TimerCb = timer == null ? null : timer.GetField("CallBack", kInstAll);
            bool ok = sL1DemH != null && sL1DemI != null && sL1Pool != null && sL1AddDem != null && sL1TwoHour != null && sL1GoToWorkH != null
                && sL1GStart != null && sL1GLen != null && sL1GDays != null;
            sL1Gd = new FieldInfo[kL1GdF.Length]; sL1GdM = new MethodInfo[kL1GdM.Length];
            for (int i = 0; i < kL1GdF.Length; i++)
            {
                sL1Gd[i] = typeof(ProSports).GetField(kL1GdF[i], I);
                sL1GdM[i] = typeof(ProSports).GetMethod(kL1GdM[i], I, null, Type.EmptyTypes, null);
                ok &= sL1Gd[i] != null && sL1Gd[i].FieldType == typeof(AlarmHandle) && sL1GdM[i] != null;
            }
            if (!ok) { L1Count(L1Errors, 1); FcLog("l1: reflection lookup failed; strip stays off"); return false; }
            sL1Ref = 1;
            return true;
        }

        static bool L1Valid(AlarmHandle h) { return h != AlarmHandle.kInvalidHandle; }

        // from FcTryDetach, after the step removed the work-day alarms (same gates already passed)
        static void FcL1Strip(ulong id, SimDescription d, Career c)
        {
            if (!L1On()) return;
            try
            {
                if (!L1Reflect()) return;
                if (FcPlayer(d) || (d.Household != null && d.Household == Household.ActiveHousehold)) { L1Count(L1Must0, 1); return; }
                ProSports ps = c as ProSports;
                bool gd = ps != null && L1Valid((AlarmHandle)sL1Gd[2].GetValue(ps));
                bool dem = (bool)sL1DemI.GetValue(c) && L1Valid((AlarmHandle)sL1DemH.GetValue(c));
                bool pool = c.PickUpCarpool != null || c.TakeHomeCarpool != null || (ps != null && (ps.GameDayPickupCarpool != null || ps.GameDayTakeHomeCarpool != null));
                int m = L1.StripMask(false, gd, dem, pool);
                if (dem) sFcL1Dem[id] = new double[] { AlarmManager.Global.GetTimeLeft((AlarmHandle)sL1DemH.GetValue(c), TimeUnit.Hours), FcNowH() };
                int had; if (m != 0) sFcL1[id] = sFcL1.TryGetValue(id, out had) ? m | had : m;   // before the first removal: a throw below still leaves the re-arm its record
                if (gd)
                    for (int i = 0; i < sL1Gd.Length; i++) { AlarmManager.Global.RemoveAlarm((AlarmHandle)sL1Gd[i].GetValue(ps)); sL1Gd[i].SetValue(ps, AlarmHandle.kInvalidHandle); }
                if (dem) { AlarmManager.Global.RemoveAlarm((AlarmHandle)sL1DemH.GetValue(c)); sL1DemH.SetValue(c, AlarmHandle.kInvalidHandle); }   // imminent flag kept
                if (pool) { c.RemoveCarpool(); L1Count(L1Carpool, 1); }
                if (m == 0) return;
                L1Count(L1Stripped, 1);
                FcLog("l1 strip sim=" + d.FullName + " job=" + c.GetType().Name + " kinds=" + L1.MaskName(m));
            }
            catch (Exception e) { L1Count(L1Errors, 1); FcLog("l1 strip threw " + e.GetType().Name + ": " + e.Message); }
        }

        // from FcReattach, after the step's OnSetupWorkDayAlarms (armed = that ran: CareerLoc set, same job)
        static void FcL1Rearm(ulong id, SimDescription d, Career c, bool armed)
        {
            int m;
            if (!sFcL1.TryGetValue(id, out m)) m = 0;
            sFcL1.Remove(id);
            double[] dem0; sFcL1Dem.TryGetValue(id, out dem0); sFcL1Dem.Remove(id);
            if (!armed) { if (m != 0) L1Count(L1NotRearmed, 1); return; }
            try
            {
                if (!L1Reflect()) return;
                bool sim = d.CreatedSim != null;
                string done = "";
                ProSports ps = c as ProSports;
                if (ps != null && L1.GameDayRearm(m, ps.HasWinLossRecordMetric(), L1Valid((AlarmHandle)sL1Gd[2].GetValue(ps)), sim))
                {
                    L1ArmGameDays(ps); L1Count(L1GameDay, 1); done += " gameday";
                    // reattach after today's hour-before alarm, game not over: EA's own handler sends the Sim (counted as go-to-work)
                    if (L1.GameDayPushDue(m, FcNowH(), (float)sL1GStart.GetValue(null), (float)sL1GLen.GetValue(null), L1GameDaysMask(), sim))
                    { sL1GdM[1].Invoke(ps, null); L1Count(L1GoToWork, 1); done += " gamepush"; }
                }
                else if ((m & L1.KGameDay) != 0) L1Count(L1NotRearmed, 1);
                if (L1.DemotionRearm(m, (bool)sL1DemI.GetValue(c)))
                {
                    L1ArmDemotion(c, dem0);
                    L1Count(L1Demotion, 1); done += " demotion";
                }
                if (L1.CarpoolRearm(m, c.CurLevel != null && c.CurLevel.HasCarpool, (bool)sL1Pool.GetValue(c), c.PickUpCarpool == null))
                {
                    c.ScheduleCarpool(false); done += " carpool";
                }
                // go-to-work one-shot: AlwaysPersisted, stripped by the step's CleanUpAlarmHandles whatever farrhl1 says
                if (L1On() && !GameUtils.IsOnVacation() && L1.GoToWorkDue(FcNowH(), c.StartTime, (int)c.DaysOfWeekToWork & 0x7F, sim, c.IsAtWork))
                {
                    L1RemoveByCallback(c, sL1GoToWorkH.Name);
                    // a delegate on the job's own override, not MethodInfo.Invoke: seasonfix1214 swaps School's (EaFixes.cs PrefRemoveFn)
                    ((L1HandlerFn)Bind(typeof(L1HandlerFn), c, BodyOn(c.GetType(), sL1TwoHour)))();   // EA's virtual handler: holiday day off, ProSports game day, carpool, else CreateGoToWorkHandle
                    L1Count(L1GoToWork, 1); done += " gotowork";
                }
                string line = "l1 rearm sim=" + d.FullName + " kinds=" + L1.MaskName(m) + " did=" + (done.Length == 0 ? "none" : done.Substring(1).Replace(' ', '+'));
                sFcL1Back[id] = line; sFcL1BackM[id] = m;
                if (m != 0 || done.Length > 0) FcLog(line);
            }
            catch (Exception e) { L1Count(L1Errors, 1); FcLog("l1 rearm threw " + e.GetType().Name + ": " + e.Message); }
        }

        static void L1ArmDemotion(Career c, double[] dem0)
        {
            AlarmManager.Global.RemoveAlarm((AlarmHandle)sL1DemH.GetValue(c));
            sL1AddDem.Invoke(c, null);   // EA's AddDemotionAlarm: kDemotionWarningHours from now ...
            if (dem0 != null) AlarmManager.Global.SetNewAlarmTime((AlarmHandle)sL1DemH.GetValue(c), (float)L1.DemotionLeftH(dem0[0], dem0[1], FcNowH()), TimeUnit.Hours);   // ... cut to what was left
        }

        // EA's write (CloudedSaveBarrier.cs, every save path): the alarms stripped from far Sims are in the file, then off again.
        // No household exemption: this puts EA's own state back, also for a Sim that joined the household since the strip.
        static uint FcL1SaveWrite(SaveBarrierCore.Write write)
        {
            if (sFcL1.Count == 0) return write();
            Dictionary<ulong, int> put = new Dictionary<ulong, int>();
            return L1.SaveWrite(delegate { L1SaveBack(put); }, delegate { return write(); }, delegate { L1SaveStrip(put); });
        }

        static void L1SaveBack(Dictionary<ulong, int> put)
        {
            foreach (KeyValuePair<ulong, int> kv in sFcL1)
                try
                {
                    SimDescription d; Career c;
                    if (!sFcDesc.TryGetValue(kv.Key, out d) || !sFcJob.TryGetValue(kv.Key, out c) || d == null || c == null || d.Occupation != c || c.CurLevel == null) continue;
                    ProSports ps = c as ProSports;
                    int m = L1.SaveMask(kv.Value, ps != null && ps.HasWinLossRecordMetric(), ps != null && L1Valid((AlarmHandle)sL1Gd[2].GetValue(ps)),
                        (bool)sL1DemI.GetValue(c), L1Valid((AlarmHandle)sL1DemH.GetValue(c)));
                    if (m == 0) continue;
                    put[kv.Key] = m;   // before the first add: a throw below is still stripped
                    if ((m & L1.KGameDay) != 0) L1ArmGameDays(ps);
                    double[] dem0; sFcL1Dem.TryGetValue(kv.Key, out dem0);
                    if ((m & L1.KDemotion) != 0) L1ArmDemotion(c, dem0);
                }
                catch (Exception e) { L1Count(L1Errors, 1); FcLog("l1 save back threw " + e.GetType().Name + ": " + e.Message); }
        }

        static void L1SaveStrip(Dictionary<ulong, int> put)
        {
            int n = 0;
            foreach (KeyValuePair<ulong, int> kv in put)
                try
                {
                    Career c;
                    if (!sFcL1.ContainsKey(kv.Key) || !sFcJob.TryGetValue(kv.Key, out c)) continue;   // re-armed for good or the world is gone
                    AlarmManager g = AlarmManager.Global;
                    if ((kv.Value & L1.KGameDay) != 0)
                        foreach (FieldInfo f in sL1Gd) { g.RemoveAlarm((AlarmHandle)f.GetValue(c)); f.SetValue(c, AlarmHandle.kInvalidHandle); }
                    if ((kv.Value & L1.KDemotion) != 0) { g.RemoveAlarm((AlarmHandle)sL1DemH.GetValue(c)); sL1DemH.SetValue(c, AlarmHandle.kInvalidHandle); }
                    n++;
                }
                catch (Exception e) { L1Count(L1Errors, 1); FcLog("l1 save strip threw " + e.GetType().Name + ": " + e.Message); }
            if (put.Count > 0) FcLog("l1 save: put back=" + put.Count + " stripped again=" + n);
        }

        // Saves written while stripped lack these alarms and EA's load does not re-arm them (Career.OnLoadFixup: work-day alarms only).
        // Once per world before the first detach (CbStep), and at each creation (RhGateSimHook) for an NPC that had no Sim then.
        // Not behind farrhl1, like the re-arm: it undoes our own damage. Household, selected, unknown scope: never (FcPlayer).
        static bool sL1Repaired;
        static void FcL1LoadRepair()
        {
            if (sL1Repaired || !sCbWorldStarted || SaveInProgress() || FarHubPaused()) return;
            sL1Repaired = true;
            try { foreach (SimDescription d in new List<SimDescription>(Household.EverySimDescription())) FcL1Repair(d); }
            catch (Exception e) { L1Count(L1Errors, 1); FcLog("l1 repair threw " + e.GetType().Name + ": " + e.Message); }
        }

        static void FcL1Repair(SimDescription d)
        {
            try
            {
                Career c = d == null ? null : d.Occupation as Career;
                if (c == null || c.CurLevel == null || AlarmManager.Global == null || sFcL1.ContainsKey(d.SimDescriptionId) || !L1Reflect() || sL1AmTimers == null || sL1TimerCb == null) return;
                ProSports ps = c as ProSports;
                bool win = ps != null && ps.HasWinLossRecordMetric(), gdH = win && L1Valid((AlarmHandle)sL1Gd[2].GetValue(ps));
                bool imm = (bool)sL1DemI.GetValue(c), demH = L1Valid((AlarmHandle)sL1DemH.GetValue(c));
                bool player = FcPlayer(d), sim = d.CreatedSim != null;
                if (L1.RepairMask(player, sim, win, gdH, 0, imm, demH, 0) == 0) return;   // no timer walk for a healthy career
                int gdN = 0, demN;
                Dictionary<string, int> n = L1CountByCallback(c, null, null);
                foreach (string k in kL1GdM) { int v; if (n.TryGetValue(k, out v)) gdN += v; }
                n.TryGetValue("DemotionAlarmCallback", out demN);
                int m = L1.RepairMask(player, sim, win, gdH, gdN, imm, demH, demN);
                if ((m & L1.KGameDay) != 0) { L1ArmGameDays(ps); L1Count(L1GameDay, 1); }
                if ((m & L1.KDemotion) != 0) { L1ArmDemotion(c, null); L1Count(L1Demotion, 1); }
                if (m != 0) FcLog("l1 repair sim=" + d.FullName + " kinds=" + L1.MaskName(m));
            }
            catch (Exception e) { L1Count(L1Errors, 1); FcLog("l1 repair threw " + e.GetType().Name + ": " + e.Message); }
        }

        static int L1GameDaysMask()
        {
            int days = 0;
            foreach (DaysOfTheWeek x in (DaysOfTheWeek[])sL1GDays.GetValue(null)) days |= (int)x;
            return days & 0x7F;
        }

        // as ProSports.SetLevel arms them (ProSports.cs:888-901); the boo broadcaster is not re-made (not saved by EA either)
        static void L1ArmGameDays(ProSports ps)
        {
            AlarmManager g = AlarmManager.Global;
            for (int i = 0; i < sL1Gd.Length; i++) { g.RemoveAlarm((AlarmHandle)sL1Gd[i].GetValue(ps)); sL1Gd[i].SetValue(ps, AlarmHandle.kInvalidHandle); }
            DaysOfTheWeek days = DaysOfTheWeek.None;
            foreach (DaysOfTheWeek x in (DaysOfTheWeek[])sL1GDays.GetValue(null)) days |= x;
            float st = (float)sL1GStart.GetValue(null), len = (float)sL1GLen.GetValue(null);
            float[] at = { st - 6f, st - 1f, st + len, st, st + 1f };
            string[] nm = { "Career: Two hours before regular starting time", "Career: hour before regular starting time", "Pro Sports: Game ending time",
                "Pro Sports: Game start time", "Pro Sports: Hour after game start time" };
            for (int i = 0; i < sL1Gd.Length; i++)
            {
                AlarmTimerCallback cb = (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), ps, sL1GdM[i]);
                sL1Gd[i].SetValue(ps, g.AddAlarmDay(at[i], days, cb, nm[i], AlarmType.AlwaysPersisted, ps.OwnerDescription));
            }
        }

        // every global timer whose callback is a method of this career, by method name (harness and the no-double guard)
        static Dictionary<string, int> L1CountByCallback(object career, List<AlarmHandle> hits, string only)
        {
            Dictionary<string, int> n = new Dictionary<string, int>();
            IDictionary timers = sL1AmTimers == null ? null : sL1AmTimers.GetValue(AlarmManager.Global) as IDictionary;
            if (timers == null) return n;
            foreach (DictionaryEntry e in timers)
            {
                IList ts = e.Value as IList;
                if (ts == null) continue;
                foreach (object t in ts)
                {
                    Delegate cb = sL1TimerCb.GetValue(t) as Delegate;
                    if (cb == null || !ReferenceEquals(cb.Target, career)) continue;
                    string k = cb.Method.Name;
                    if (only != null && k != only) continue;
                    int v; n.TryGetValue(k, out v); n[k] = v + 1;
                    if (hits != null) hits.Add((AlarmHandle)e.Key);
                }
            }
            return n;
        }

        static void L1RemoveByCallback(object career, string method)
        {
            List<AlarmHandle> hits = new List<AlarmHandle>();
            L1CountByCallback(career, hits, method);
            foreach (AlarmHandle h in hits) AlarmManager.Global.RemoveAlarm(h);
        }

        static void FcL1Reset() { sFcL1.Clear(); sFcL1Dem.Clear(); sFcL1Back.Clear(); sFcL1BackM.Clear(); sL1Repaired = false; }

        // ---- harness (reflect_call Ts3Fixes.Fixes.FarRhL1Check) ----
        static readonly string[] kL1Kinds = { "RegularWorkDayGoToWorkHandle", "RegularWorkDayTwoHourBeforeStartAlarmHandler", "RegularWorkDayStartAlarmHandler",
            "RegularWorkDayEndAlarmHandler", "RegularWorkDayHourAfterStartAlarmHandler", "RegularWorkDayFastWalkAlarmHandler", "RegularWorkDayRunAlarmHandler",
            "DemotionAlarmCallback" };

        public static string FarRhL1Check(string what)
        {
            string r;
            try { r = L1Check(what ?? ""); }
            catch (Exception e) { r = "error " + e.GetType().Name + ": " + e.Message; }
            DiagLine("farrhl1 check: " + r + " (" + what + ")");
            return r;
        }

        static string L1Tail()
        {
            return " stripped=" + sL1N[L1Stripped] + " gameday=" + sL1N[L1GameDay] + " demotion=" + sL1N[L1Demotion] + " gotowork=" + sL1N[L1GoToWork]
                + " carpools=" + sL1N[L1Carpool] + " notrearmed=" + sL1N[L1NotRearmed] + " must0=" + sL1N[L1Must0] + " errors=" + sL1N[L1Errors];
        }

        static string L1Alarms(Career c, out int gameDay, out int max)
        {
            Dictionary<string, int> n = L1CountByCallback(c, null, null);
            gameDay = 0; max = 0;
            string s = "";
            foreach (KeyValuePair<string, int> kv in n)
            {
                bool gd = Array.IndexOf(kL1GdM, kv.Key) >= 0;
                if (!gd && Array.IndexOf(kL1Kinds, kv.Key) < 0) continue;
                if (gd) gameDay += kv.Value;
                if (kv.Value > max) max = kv.Value;
                s += " " + kv.Key.Replace("AlarmHandler", "").Replace("RegularWorkDay", "") + "=" + kv.Value;
            }
            return s.Length == 0 ? " none" : s;
        }

        static string L1Check(string what)
        {
            if (what == "state") return "farrhl1: state on=" + L1On() + " far=" + sFc.Count + L1Tail();
            if (!L1Reflect()) return "farrhl1: WRONG reflection failed" + L1Tail();
            if (what == "pick")
            {
                sFcDue = true; FcTick();
                ulong best = 0; bool bestPs = false;
                foreach (ulong id in sFc.Keys)
                {
                    SimDescription d = sFcDesc[id];
                    if (d.LotHome == null || d.Household == null || FcPlayer(d)) continue;   // test tooling: never a household, selectable or unknown-scope Sim
                    ProSports ps = sFcJob[id] as ProSports;
                    bool isPs = ps != null && ps.HasWinLossRecordMetric();
                    if (best == 0 || (isPs && !bestPs)) { best = id; bestPs = isPs; }
                }
                if (best == 0) return "farrhl1: no employed far NPC (detached far Sims with a job, a home and scope Other: 0, far=" + sFc.Count + ")";
                if (!bestPs) return "farrhl1: no ProSports far NPC (far=" + sFc.Count + ", employed non-household far Sims all have another job; no hollow pass)";
                SimDescription b = sFcDesc[best];
                int m; sFcL1.TryGetValue(best, out m);
                sFcPick = best; sFcPickLevel = sFcJob[best].CurLevel.Level; sFcPickFunds = b.Household.FamilyFunds;   // the step's back / household ops read these
                return "farrhl1: pick sim=" + b.FullName + " job=" + (bestPs ? "ProSports" : sFcJob[best].GetType().Name) + " kinds=" + L1.MaskName(m)
                    + " level=" + sFcPickLevel + " perf=" + sFc[best].Perf.ToString("0.0") + " funds=" + sFcPickFunds;
            }
            if (sFcPick == 0) return "farrhl1: N/A, nothing picked (hollow)";
            if (what == "strip")
            {
                if (!sFcJob.ContainsKey(sFcPick)) return "farrhl1: WRONG picked Sim is no longer far";
                Career c = sFcJob[sFcPick];
                ProSports ps = c as ProSports;
                int gd, max;
                string al = L1Alarms(c, out gd, out max);
                bool pool = c.PickUpCarpool != null || c.TakeHomeCarpool != null || (ps != null && (ps.GameDayPickupCarpool != null || ps.GameDayTakeHomeCarpool != null));
                bool ok = al == " none" && !pool && sL1N[L1Must0] == 0 && sL1N[L1Errors] == 0;
                int m; sFcL1.TryGetValue(sFcPick, out m);
                return "farrhl1: strip ok=" + ok + " kinds=" + L1.MaskName(m) + " alarms=" + al.Substring(1) + " carpool=" + pool + L1Tail();
            }
            if (what == "rearm")
            {
                string line;
                if (!sFcL1Back.TryGetValue(sFcPick, out line)) return "farrhl1: WRONG not re-armed yet" + L1Tail();
                SimDescription d = null;
                foreach (SimDescription x in Household.EverySimDescription()) if (x.SimDescriptionId == sFcPick) d = x;
                Career c = d == null ? null : d.Occupation as Career;
                if (c == null) return "farrhl1: WRONG job gone " + line + L1Tail();
                ProSports ps = c as ProSports;
                int gd, max;
                string al = L1Alarms(c, out gd, out max);
                int m = sFcL1BackM[sFcPick], dem;
                L1CountByCallback(c, null, "DemotionAlarmCallback").TryGetValue("DemotionAlarmCallback", out dem);
                bool ok = L1.RearmOk(m, d.CreatedSim != null, ps != null && ps.HasWinLossRecordMetric(), (bool)sL1DemI.GetValue(c), gd, dem, max)
                    && sL1N[L1Must0] == 0 && sL1N[L1Errors] == 0;
                if (max > 1) L1Count(L1Must0, 1);
                return "farrhl1: rearm ok=" + ok + " doubles=" + (max > 1 ? max - 1 : 0) + " alarms=" + al.Substring(1) + " " + line + L1Tail();
            }
            return "farrhl1: unknown mode";
        }
    }
}
