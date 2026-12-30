using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using FM = Ts3Fixes.FarSimModel;
using UD = Ts3Fixes.UnloadDesimCore;
using CB = Ts3Fixes.FarCbCensusCore;

namespace Ts3Fixes
{
    // docs/1041 §16 RUN FIRST census for the far take of children and beeper careers. Measuring only: switch farcost
    // (default off, in no shipped ini) turns on the cost timers below and the op "cloudedborn farcbcensus"; nothing here
    // changes what the game does. Counters: 9624 reflect failed (distinct fields), 9651 Ft4Frame us, 9652 FcTick us,
    // 9653 FhsDue us, 9654 FcSettle us (also counted inside FcTick), 9655 settle calls, 9656 measured frames.
    public static partial class Fixes
    {
        const int kFcbReflect = 9624, kFcbFt4Us = 9651, kFcbTickUs = 9652, kFcbDueUs = 9653, kFcbSettleUs = 9654, kFcbSettles = 9655, kFcbFrames = 9656;
        static int sFcbGen = int.MinValue;
        static bool sFcbOn;
        static long sFcbT0 = -1, sFcbHeldSum;
        static int sFcbHeldMax;
        static readonly Dictionary<string, bool> sFcbFailed = new Dictionary<string, bool>();   // no HashSet: System.Core is not referenced
        static readonly Dictionary<ulong, double> sFcbPerf = new Dictionary<ulong, double>();
        static double sFcbDay0 = -1;

        static bool FcbOn() { if (sFcbGen != FarSwGen()) { sFcbGen = FarSwGen(); sFcbOn = ShortcutOn("farcost"); } return sFcbOn; }
        static long FcbStart() { return FcbOn() ? CbNowUs() : -1; }
        static void FcbAdd(int slot, long t0)
        {
            if (t0 < 0) return;
            int[] c = PatchCounters();
            c[slot] = CB.AddSat(c[slot], CbNowUs() - t0);
        }
        // Ft4Frame wrap: one measured frame, the held count, the clock start of the ms/s figures.
        static void FcbFrame(long t0)
        {
            if (t0 < 0) return;
            FcbAdd(kFcbFt4Us, t0);
            if (sFcbT0 < 0) sFcbT0 = t0;
            PatchCounters()[kFcbFrames]++;
            int h = sFt4.Count;
            sFcbHeldSum += h;
            if (h > sFcbHeldMax) sFcbHeldMax = h;
        }

        // Reflect-failed (§16.2): a missing member counts once per "Class.field" per session and logs once.
        static FieldInfo FcbField(Type t, string name)
        {
            FieldInfo f = null;
            try { f = t.GetField(name, kInstAll); } catch (Exception) { }
            if (f == null) FcbFail(t.Name + "." + name);
            return f;
        }
        static void FcbFail(string key)
        {
            if (sFcbFailed.ContainsKey(key)) return;
            sFcbFailed[key] = true;
            PatchCounters()[kFcbReflect]++;
            DiagLine("farcbcensus: reflect failed " + key);
        }
        static bool FcbFlag(FieldInfo f, object o) { try { return f != null && o != null && (bool)f.GetValue(o); } catch (Exception) { return false; } }

        static string FcbCensus()
        {
            if (!FcbOn()) return "farcbcensus: REFUSED farcost off";
            if (sFs == null) return "farcbcensus: none (no far driver)";
            // §16.2 lookups, checked at census time
            FieldInfo special = FcbField(typeof(Occupation), "mIsSpecialWorkTime");
            FieldInfo medPun = FcbField(typeof(Medical), "mPunishForMissingWork"), lawPun = FcbField(typeof(LawEnforcement), "mPunishForMissingWork");
            FcbField(typeof(Medical), "mBeeper"); FcbField(typeof(LawEnforcement), "mBeeper"); FcbField(typeof(Medical), "mMedicalEmergencyAlarm");
            if (Ft4DescField() == null) FcbFail("Placeholder.mSimDescription");
            string[] fhsN = { "mTimerQueue", "mItems", "mCount", "mKey", "mValue", "ObjectRef", "CallBack", "mTimers" };
            object[] fhsF = { sFhsQ, sFhsItems, sFhsCount, sFhsKey, sFhsVal, sFhsRef, sFhsCb, sFhsTimers };
            for (int i = 0; i < fhsN.Length; i++) if (fhsF[i] == null) FcbFail("AlarmManager." + fhsN[i]);
            if (sFhsCleared == null) FcbFail("AlarmManager.Timer.Cleared");

            bool daycare = false;
            Household ah = Household.ActiveHousehold;
            if (ah != null) foreach (SimDescription a in ah.AllSimDescriptions) if (a != null && a.Occupation is Daycare) daycare = true;

            int child = 0, classmate = 0, modded = 0, dayc = 0, svc = 0, med = 0, law = 0, page = 0;
            Dictionary<object, bool> cand = new Dictionary<object, bool>();   // candidate SimDescription and its Sim
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.LotHome == null || h.IsServiceNpcHousehold || h.IsSpecialHousehold) continue;
                bool homeNear = !UD.HoldStays(FsDistCm(h.LotHome.EntryPoint()), sFs.C.FarRadiusCm, kFt4GapCm);
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    if (d == null || d.Household != h || d.IsDead || d.IsEnrolledInBoardingSchool() || IsPlayerDesc(d) || sFt4.Has(d.SimDescriptionId)) continue;
                    Sim s = d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) continue;
                    int x = LgTakeExcl(s, d);
                    string xn = x >= 0 && x < FM.kExclName.Length ? FM.kExclName[x] : "excl" + x;
                    bool seen = !TownieUnseen(s, null), near = !UhHoldStays(s);
                    string w = UD.CensusWhy(x, xn, Ft4AgeOk(d), Ft4CareerOk(d), seen, near, homeNear);
                    if (w == "age" && d.IsHuman && d.Age == CASAgeGenderFlags.Child)
                    {
                        if (UD.CensusWhy(x, xn, FwOccultOk(d), true, seen, near, homeNear) != "eligible") continue;
                        child++; cand[d] = true; cand[s] = true;
                        School sc = d.CareerManager == null ? null : d.CareerManager.School;
                        if (sc != null && sc.GetType().Assembly != typeof(School).Assembly) modded++;   // a School type from another assembly (NRaas home school)
                        if (FcbClassmate(d, sc)) classmate++;
                        if (daycare) dayc++;
                        foreach (Service v in Services.AllServices) if (v != null && v.IsAnySimActiveOnLot(h.LotHome)) { svc++; break; }
                    }
                    else if (w == "career")
                    {
                        if (UD.CensusWhy(x, xn, Ft4AgeOk(d), true, seen, near, homeNear) != "eligible") continue;
                        cand[d] = true; cand[s] = true;
                        if (d.Occupation is Medical) med++; else law++;
                        if (FcbFlag(special, d.Occupation) || FcbFlag(d.Occupation is Medical ? medPun : lawPun, d.Occupation)) page++;
                    }
                }
            }

            // C4 wake estimate: household children with a School (one FriendsAfterSchool per school day each) and the far-eligible
            // classmate friends in their pools.
            int hhKids = 0, pool = 0;
            if (ah != null)
                foreach (SimDescription k in ah.AllSimDescriptions)
                {
                    School sc = k == null || k.CareerManager == null ? null : k.CareerManager.School;
                    if (sc == null) continue;
                    hhKids++;
                    if (sc.Coworkers != null) foreach (SimDescription c in sc.Coworkers) if (c != null && cand.ContainsKey(c) && FcbFriends(k, c)) pool++;
                }

            // due alarms of every candidate in the next 24 sim hours, by callback, fire-without-Sim list or wake
            int noSim = 0, wake = 0;
            SortedDictionary<string, int> names = new SortedDictionary<string, int>(StringComparer.Ordinal);
            if (sFhsRead && sFhsCb != null)
            {
                object q = sFhsQ.GetValue(AlarmManager.Global);
                Array items = sFhsItems.GetValue(q) as Array;
                int n = (int)sFhsCount.GetValue(q);
                long now = SimClock.CurrentTicks, end = now + SimClock.ConvertToTicks(24f, TimeUnit.Hours);
                for (int i = 0; i < n && items != null; i++)
                {
                    object it = items.GetValue(i);
                    object t = sFhsVal.GetValue(it);
                    if (t == null || (bool)sFhsCleared.GetValue(t, null) || (long)sFhsKey.GetValue(it) > end) continue;
                    Delegate dg = sFhsCb.GetValue(t) as Delegate;
                    object o = sFhsRef.GetValue(t);
                    Occupation oc = (dg == null ? null : dg.Target as Occupation) ?? o as Occupation;
                    if (!(o != null && cand.ContainsKey(o)) && !(oc != null && oc.OwnerDescription != null && cand.ContainsKey(oc.OwnerDescription))) continue;
                    string cb = FhsCbName(t);
                    if (CB.NoSim(cb, dg != null && dg.Target is School)) noSim++; else wake++;
                    int m; names.TryGetValue(cb, out m); names[cb] = m + 1;
                }
            }
            List<KeyValuePair<string, int>> top = new List<KeyValuePair<string, int>>(names);
            top.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key); });

            // grade drift of live NPC children with a School: first call stores, later calls compare
            double day = SimClock.ElapsedTime(TimeUnit.Days);
            bool first = sFcbDay0 < 0;
            if (first) sFcbDay0 = day;
            CB.DriftSum ds = new CB.DriftSum();
            int graded = 0;
            foreach (Sim s in LotManager.Actors)
            {
                SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                School sc = d == null || d.Age != CASAgeGenderFlags.Child || IsPlayerDesc(d) || d.CareerManager == null ? null : d.CareerManager.School;
                if (sc == null) continue;
                graded++;
                double p0;
                if (first) sFcbPerf[d.SimDescriptionId] = sc.Performance;
                else if (sFcbPerf.TryGetValue(d.SimDescriptionId, out p0)) CB.Drift(p0, sFcbDay0, sc.Performance, day, ref ds);
            }

            int[] k2 = PatchCounters();
            long el = sFcbT0 < 0 ? 0 : CbNowUs() - sFcbT0;
            int fr = k2[kFcbFrames];
            string head = "farcbcensus: child=" + child + " classmate=" + classmate + " schoolModded=" + modded + " daycare=" + dayc + " service=" + svc
                + " | career medical=" + med + " law=" + law + " pageRunning=" + page
                + " | wake hhKids=" + hhKids + " classmatePool=" + pool + " homeSchoolDaily=" + modded
                + " | alarms24h noSim=" + noSim + " wake=" + wake + (sFhsRead ? "" : " (queue unread)") + " top";
            List<string> topN = new List<string>();
            for (int i = 0; i < top.Count && i < 8; i++) topN.Add(top[i].Key + "=" + top[i].Value);
            string tail = " | grade children=" + graded + (first ? " stored" : " n=" + ds.N + " perDay=" + CB.Mean(ds.Signed, ds.N).ToString("0.000") + " absPerDay=" + CB.Mean(ds.Abs, ds.N).ToString("0.000") + " days=" + (day - sFcbDay0).ToString("0.00"))
                + " | cost frames=" + fr + " ft4=" + CB.MsPerS(k2[kFcbFt4Us], el).ToString("0.000") + " fctick=" + CB.MsPerS(k2[kFcbTickUs], el).ToString("0.000")
                + " fhsdue=" + CB.MsPerS(k2[kFcbDueUs], el).ToString("0.000") + " settle(in fctick)=" + CB.MsPerS(k2[kFcbSettleUs], el).ToString("0.000") + " ms/s settles=" + k2[kFcbSettles]
                + " held mean=" + CB.Mean(sFcbHeldSum, fr).ToString("0.0") + " max=" + sFcbHeldMax + " | reflect failed=" + k2[kFcbReflect];
            string l = head;
            foreach (string t in topN) l += " " + t;
            l += tail;
            foreach (string x in CB.LogLines(head, tail, topN)) DiagLine(x);   // DiagLine keeps 470 characters: the names go on their own lines
            return l;
        }

        static bool FcbFriends(SimDescription a, SimDescription b)
        {
            try { Relationship r = Relationship.Get(a, b, false); return r != null && r.AreFriends(); }
            catch (Exception) { return false; }
        }
        // C4: a household child among the classmates who is a friend
        static bool FcbClassmate(SimDescription d, School sc)
        {
            if (sc == null || sc.Coworkers == null) return false;
            foreach (SimDescription c in sc.Coworkers) if (c != null && IsPlayerDesc(c) && FcbFriends(d, c)) return true;
            return false;
        }
    }
}
