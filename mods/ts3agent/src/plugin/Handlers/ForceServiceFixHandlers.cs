using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced cases for ServiceFix.cs (docs/2040), one step per switch, each {op: "setup"|"trigger"|"read"}. Each builds the
    // case on objects made without their constructors (as ghosthunterscan_force does), calls EA's hooked method once
    // (synchronous), then puts back what it touched. "read" returns line "<sw> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" and the counter deltas around the call (ServiceFix.cs slots 23000-23031).
    //   carpoolreset_force: a MaidSituation (worker an NPC Sim) runs EA's OnStartCleaning twice, as a second maid's arrival
    //     does. BROKEN = the second call armed a new finish alarm while the first still runs; FIXED = the first one kept.
    //   maidactiveonly_force: a maid request on the home of a household not being played, not assigned for days, at maid
    //     hours (clock 10-21); EA's Maid.NeedsAssignment. BROKEN = true (she would go); FIXED = false, the request kept.
    //   firefightercharge1_force: a FirefighterSituation (worker an NPC Sim, cost 0, no fire on the lot, the only active
    //     firefighter, not a valid request = a false alarm); EA's ChargeForService with a counting callback. BROKEN = the
    //     callback ran twice; FIXED = once.
    //   butlerweeklyactive_force: a ButlerSituation (cost 700, last paid a week ago) on the home of a household not being
    //     played; EA's ChargeForServiceWhileActive. Funds are given back after. BROKEN = the would count rose (EA's weekly
    //     notice shown); FIXED = charged with the notice left out.
    //   burglarcriminal_force: a burglar request on the home of a household not being played that has a Criminal (an existing
    //     one, else an adult NPC joins the Criminal career; quit again at the end); EA's Burglar.NeedsAssignment. BROKEN = true
    //     (a burglar is assigned, EA's new-burglar fallback skips the Criminal test); FIXED = false and the request cleared.
    public static partial class Handlers
    {
        static void RegisterForceServiceFix()
        {
            Dispatcher.Register("carpoolreset_force", a => SvfForce("carpoolreset", a));
            Dispatcher.Register("maidactiveonly_force", a => SvfForce("maidactiveonly", a));
            Dispatcher.Register("firefightercharge1_force", a => SvfForce("firefightercharge1", a));
            Dispatcher.Register("butlerweeklyactive_force", a => SvfForce("butlerweeklyactive", a));
            Dispatcher.Register("burglarcriminal_force", a => SvfForce("burglarcriminal", a));
        }

        const BindingFlags kSvfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        // EA's protected/private hooked methods called like the game calls them, so the swapped hook runs (MethodInfo.Invoke on it throws TargetException)
        delegate void SvfVoidFn();
        delegate bool SvfLotFn(Lot lot);

        class SvfCase
        {
            public string Sw; public Sim W; public Lot L; public Household H; public bool Done, Joined;
            public int[] Base, After; public string Facts = ""; public int Would, Fixed, Err; public string Verdict = "NOBUG";
        }
        static readonly Dictionary<string, SvfCase> sSvfCases = new Dictionary<string, SvfCase>();

        static int SvfSlot(string sw)
        {
            switch (sw)
            {
                case "burglarcriminal": return 23008;
                case "maidactiveonly": return 23012;
                case "butlerweeklyactive": return 23020;
                case "carpoolreset": return 23023;
                default: return 23029;  // firefightercharge1
            }
        }

        static int[] SvfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static FieldInfo SvfField(Type t, string name)
        {
            for (Type x = t; x != null; x = x.BaseType)
            {
                FieldInfo f = x.GetField(name, kSvfAll | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            throw new McpException("servicefix force: field " + t.Name + "." + name + " not found");
        }

        static MethodInfo SvfMethod(Type t, string name, Type[] args)
        {
            MethodInfo m = t.GetMethod(name, kSvfAll, null, args, null);
            if (m == null) throw new McpException("servicefix force: method " + t.Name + "." + name + " not found");
            return m;
        }

        // An instantiated NPC Sim: not selectable, not in the active household.
        static Sim SvfNpc(Predicate<Sim> more)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || s == PlumbBob.SelectedActor) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                if (more != null && !more(s)) continue;
                return s;
            }
            return null;
        }

        // The home lot of a household that is not being played (not the active lot).
        static Lot SvfNpcHome(Predicate<Lot> more)
        {
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null || l.IsWorldLot || l.Household == null || l.Household == Household.ActiveHousehold || l == LotManager.ActiveLot) continue;
                if (l.MoveInScenario != null) continue;
                if (more != null && !more(l)) continue;
                return l;
            }
            return null;
        }

        static object SvfMake(Type t, Sim w, Lot l)
        {
            object o = FormatterServices.GetUninitializedObject(t);
            SvfField(t, "Worker").SetValue(o, w);   // ServiceSituation.Worker (readonly)
            SvfField(t, "mLot").SetValue(o, l);     // RootSituation.mLot
            return o;
        }

        // Puts a service request for the lot in place (EA's ServiceRequest struct); returns the old entry or null.
        static object SvfRequest(Service svc, Lot lot, out bool had)
        {
            IDictionary req = (IDictionary)SvfField(typeof(Service), "mLotsRequested").GetValue(svc);
            had = req.Contains(lot.LotId);
            object old = had ? req[lot.LotId] : null;
            Type rt = typeof(Service).GetNestedType("ServiceRequest", BindingFlags.NonPublic | BindingFlags.Public);
            if (rt == null) throw new McpException("servicefix force: Service.ServiceRequest not found");
            object r = Activator.CreateInstance(rt);
            rt.GetField("mbRequested").SetValue(r, true);
            rt.GetField("mRequestingSim").SetValue(r, ObjectGuid.InvalidObjectGuid);
            rt.GetField("mNumSims").SetValue(r, 1);
            req[lot.LotId] = r;
            return old;
        }

        static void SvfUnrequest(Service svc, Lot lot, bool had, object old)
        {
            IDictionary req = (IDictionary)SvfField(typeof(Service), "mLotsRequested").GetValue(svc);
            if (had) req[lot.LotId] = old; else req.Remove(lot.LotId);
        }

        static object SvfForce(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            SvfCase k;
            if (op == "setup")
            {
                k = new SvfCase(); k.Sw = sw;
                if (sw == "maidactiveonly" || sw == "butlerweeklyactive")
                {
                    k.L = SvfNpcHome(l => sw != "butlerweeklyactive" || l.Household.FamilyFunds >= 700);
                    if (k.L == null) throw new McpException(sw + "_force: no home of a household not being played" + (sw == "butlerweeklyactive" ? " with 700 funds" : ""));
                    if (sw == "maidactiveonly")
                    {
                        if (Maid.Instance == null) throw new McpException("maidactiveonly_force: no Maid service");
                        if (Maid.Instance.IsAnySimAssignedToLot(k.L)) throw new McpException("maidactiveonly_force: a maid is assigned to " + k.L.Name);
                        int h = SimClock.Hours24;
                        if (h < 10 || h > 21) throw new McpException("maidactiveonly_force: clock " + h + " is outside maid hours 10-21 (set clock_hour first)");
                    }
                }
                else if (sw == "burglarcriminal")
                {
                    Sim crim = SvfNpc(s => s.Occupation is Criminal && s.Household != null && s.Household.LotHome != null);
                    if (crim == null)
                    {
                        crim = SvfNpc(s => s.SimDescription.Adult && s.Occupation == null && s.Household != null && s.Household.LotHome != null
                            && s.Household.LotHome != LotManager.ActiveLot);
                        if (crim == null) throw new McpException("burglarcriminal_force: no Criminal and no jobless adult NPC with a home");
                        CareerLocation loc = Career.FindClosestCareerLocation(crim, OccupationNames.Criminal);
                        if (loc == null) throw new McpException("burglarcriminal_force: no Criminal workplace in this world");
                        AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                        p.CharacterImportRequest = false;
                        if (!crim.AcquireOccupation(p) || !(crim.Occupation is Criminal)) throw new McpException("burglarcriminal_force: " + crim.FullName + " could not join the Criminal career");
                        k.Joined = true;
                    }
                    k.W = crim; k.H = crim.Household; k.L = crim.Household.LotHome;
                    if (k.L == LotManager.ActiveLot) throw new McpException("burglarcriminal_force: the Criminal's home is the active lot");
                }
                if (k.W == null)
                {
                    k.W = SvfNpc(s => s.Household == null || s.Household.LotHome != k.L);
                    if (k.W == null) throw new McpException(sw + "_force: no NPC Sim in the world");
                }
                if (k.L == null)
                {
                    k.L = SvfNpcHome(l => !Sims3.Gameplay.Services.FirefighterSituation.DoesFireExistOnLot(l)
                        && (Firefighter.sFirefighterDictionary == null || !Firefighter.sFirefighterDictionary.ContainsKey(l.LotId)));
                    if (k.L == null) throw new McpException(sw + "_force: no lot without a fire or a firefighter entry");
                    if (Firefighter.sFirefighterDictionary == null && sw == "firefightercharge1") throw new McpException("firefightercharge1_force: Firefighter.sFirefighterDictionary is null");
                }
                sSvfCases[sw] = k;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = k.W.FullName; r["lot"] = k.L.Name + " " + k.L.LotId;
                return r;
            }
            if (!sSvfCases.TryGetValue(sw, out k)) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                k.Base = SvfCounters();
                try { SvfTrigger(k); }
                finally { k.After = SvfCounters(); k.Done = true; }
                int b = SvfSlot(sw);
                bool hh = sw == "burglarcriminal" || sw == "maidactiveonly";
                k.Would = k.After[b] - k.Base[b];
                k.Fixed = k.After[b + 1] - k.Base[b + 1] + (hh ? k.After[b + 2] - k.Base[b + 2] : 0);
                k.Err = k.After[b + (hh ? 3 : 2)] - k.Base[b + (hh ? 3 : 2)];
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = k.Facts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read");
            if (!k.Done) throw new McpException(sw + "_force: run op trigger before read");
            bool? on = ModOn(sw);
            string verdict = k.Err > 0 ? "NOBUG" : k.Verdict;
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + k.Facts + "; would " + k.Would + ", fixed " + k.Fixed
                + ", errors " + k.Err + "; verdict: " + verdict;
            res["would"] = k.Would; res["fixed"] = k.Fixed; res["errors"] = k.Err;
            return res;
        }

        static void SvfTrigger(SvfCase k)
        {
            if (k.Sw == "carpoolreset")
            {
                MaidSituation m = (MaidSituation)SvfMake(typeof(MaidSituation), k.W, k.L);
                FieldInfo fin = SvfField(typeof(MaidSituation), "mTimeToFinishHandle");
                MethodInfo start = SvfMethod(typeof(MaidSituation), "OnStartCleaning", Type.EmptyTypes);
                fin.SetValue(m, AlarmHandle.kInvalidHandle);
                AlarmHandle h1 = AlarmHandle.kInvalidHandle, h2 = AlarmHandle.kInvalidHandle;
                try
                {
                    SvfVoidFn startFn = (SvfVoidFn)Delegate.CreateDelegate(typeof(SvfVoidFn), m, start);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                    startFn();  // the first maid's StartCleaning
                    h1 = (AlarmHandle)fin.GetValue(m);
                    startFn();  // the second maid's arrival moves her to StartCleaning again
                    h2 = (AlarmHandle)fin.GetValue(m);
                    bool same = h1.Equals(h2);
                    float left1 = AlarmManager.Global.GetTimeLeft(h1, TimeUnit.Minutes);
                    k.Facts = "maid " + k.W.FullName + ", OnStartCleaning twice: finish alarm " + (same ? "kept" : "replaced") + ", first alarm "
                        + (left1 > 0f ? "still live (" + (int)left1 + " min)" : "gone");
                    k.Verdict = !same && left1 > 0f ? "BROKEN" : same && left1 > 0f ? "FIXED" : "NOBUG";
                }
                finally
                {
                    AlarmManager.Global.RemoveAlarm(h1);
                    if (!h2.Equals(h1)) AlarmManager.Global.RemoveAlarm(h2);
                }
                return;
            }
            if (k.Sw == "maidactiveonly" || k.Sw == "burglarcriminal")
            {
                Service svc = k.Sw == "maidactiveonly" ? (Service)Maid.Instance
                    : (Service)typeof(Service).Assembly.GetType("Sims3.Gameplay.Services.Burglar").GetField("sBurglar", kSvfAll).GetValue(null);
                if (svc == null) throw new McpException(k.Sw + "_force: no " + (k.Sw == "maidactiveonly" ? "Maid" : "Burglar") + " service");
                IDictionary last = (IDictionary)SvfField(typeof(Service), "mWhenLastAssignedToLot").GetValue(svc);
                FieldInfo another = SvfField(typeof(Service), "mAssignAnotherWorker");
                bool hadLast = last.Contains(k.L.LotId);
                object oldLast = hadLast ? last[k.L.LotId] : null;
                object oldAnother = another.GetValue(svc);
                bool had;
                object old = SvfRequest(svc, k.L, out had);
                try
                {
                    last.Remove(k.L.LotId);  // never assigned: more than a day ago
                    // Maid's / Burglar's own override (DeclaredOnly on the concrete class). No DeclaringType test: on a method ts3fixes
                    // swapped it does not name the class (run q1221a refused both repros on it)
                    MethodInfo needs = svc.GetType().GetMethod("NeedsAssignment", kSvfAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Lot) }, null);
                    if (needs == null || needs.IsAbstract) throw new McpException(k.Sw + "_force: NeedsAssignment override not on " + svc.GetType().Name);
                    bool r = ((SvfLotFn)Delegate.CreateDelegate(typeof(SvfLotFn), svc, needs))(k.L);  // bind-ok: the concrete Maid/Burglar override; MethodInfo.Invoke on the swapped body throws TargetException
                    bool kept = svc.IsServiceRequested(k.L);
                    k.Facts = (k.Sw == "maidactiveonly" ? "maid" : "burglar") + " request on " + k.L.Name + " (" + k.L.Household.Name + ", not played"
                        + (k.Sw == "burglarcriminal" ? ", Criminal " + k.W.FullName : "") + "): NeedsAssignment " + r + ", request " + (kept ? "kept" : "cleared");
                    if (k.Sw == "maidactiveonly") k.Verdict = r ? "BROKEN" : kept ? "FIXED" : "NOBUG";
                    else k.Verdict = r ? "BROKEN" : !kept ? "FIXED" : "NOBUG";
                }
                finally
                {
                    SvfUnrequest(svc, k.L, had, old);
                    if (hadLast) last[k.L.LotId] = oldLast;
                    another.SetValue(svc, oldAnother);
                    if (k.Joined && k.W.Occupation != null) { try { k.W.Occupation.LeaveJob(Career.LeaveJobReason.kQuit); } catch (Exception) { } k.Joined = false; }
                }
                return;
            }
            if (k.Sw == "firefightercharge1")
            {
                FirefighterSituation f = (FirefighterSituation)SvfMake(typeof(FirefighterSituation), k.W, k.L);
                Firefighter.FirefighterInformation info = (Firefighter.FirefighterInformation)Activator.CreateInstance(typeof(Firefighter.FirefighterInformation), true);
                info.FirefightersActiveOnLot.Add(k.W);  // the last firefighter on the lot, a false alarm (ValidFirefighterRequest false)
                Firefighter.sFirefighterDictionary[k.L.LotId] = info;
                int calls = 0;
                try
                {
                    f.ChargeForService(delegate(Sim s, float x) { calls++; });
                    k.Facts = "false alarm on " + k.L.Name + ", firefighter " + k.W.FullName + ": completion callback ran " + calls + " time(s)";
                    k.Verdict = calls == 2 ? "BROKEN" : calls == 1 ? "FIXED" : "NOBUG";
                }
                finally { Firefighter.sFirefighterDictionary.Remove(k.L.LotId); }
                return;
            }
            // butlerweeklyactive
            ButlerSituation bs = (ButlerSituation)SvfMake(typeof(ButlerSituation), k.W, k.L);
            SvfField(typeof(ButlerSituation), "Cost").SetValue(bs, 700);
            SvfField(typeof(ButlerSituation), "mDateLastPaid").SetValue(bs, SimClock.ElapsedCalendarDays() - 7);
            Household hh = k.L.Household;
            int before = hh.FamilyFunds;
            bool ok = false;
            try
            {
                ok = bs.ChargeForServiceWhileActive();  // direct call: MethodInfo.Invoke on the swapped body throws TargetException
            }
            finally
            {
                int paid = before - hh.FamilyFunds;
                if (paid != 0) hh.ModifyFamilyFunds(paid);  // given back
                k.Facts = "weekly butler charge on " + k.L.Name + " (" + hh.Name + ", not played): returned " + ok + ", charged " + paid + " (given back)";
                int[] c = SvfCounters();
                k.Verdict = paid > 0 ? (c[23020] > k.Base[23020] ? "BROKEN" : c[23021] > k.Base[23021] ? "FIXED" : "NOBUG") : "NOBUG";
            }
        }
    }
}
