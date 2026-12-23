using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes sickdaynolochh (docs/968, repro sickdaynoloc-force): a household Sim in an active career (no
    // workplace rabbit hole, Occupation.CareerLoc null) finishes the phone's "Take a fake sick day" call. Test set-up only.
    // sickdaynoloc_force {op: "setup"}: an adult household Sim (young adult / adult) in an active career; one without a job
    //   joins the first active career EA accepts (AcquireOccupation by name, as the career step's join does). Snapshots counters.
    // {op: "trigger"}: Phone.CallToTakeUnpaidTimeOff with EA's own fake-sick-day definition (Definition(1, cooldown, false,
    //   true)) on a phone, and its OnCallFinished (the hooked method, what the call's Run ends with) called once. EA's body
    //   (switch off) throws at CareerLoc.Owner after setting IsFakeSickDay; the flag that would then break every rabbit-hole exit
    //   is cleared again right after the read, so the test leaves no stuck state.
    // {op: "read"}: "line" = "sickdaynolochh force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceSickDay() { Dispatcher.Register("sickdaynoloc_force", ForceSickDay); }

        static Sim sSdfSim;
        static int[] sSdfC0;
        static string sSdfFacts = "", sSdfJoined = "";
        const BindingFlags kSdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] SdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 26301) throw new McpException("sickdaynoloc_force: ts3fixes counters 6960-6965 / 26300-26301 missing (ts3fixes without sickdaynolochh loaded?)");
            return c;
        }

        static bool SdfAdult(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman && x.SimDescription.YoungAdultOrAdult;
        }

        static bool SdfNoWorkplace(Sim x) { return x.Occupation != null && x.Occupation.CareerLoc == null; }

        static object ForceSickDay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = SdfCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Household h = Household.ActiveHousehold;
                if (h == null) throw new McpException("sickdaynoloc_force setup: no active household");
                Sim pick = null, jobless = null;
                foreach (Sim x in new List<Sim>(h.AllActors))
                {
                    if (!SdfAdult(x)) continue;
                    if (SdfNoWorkplace(x)) { pick = x; break; }
                    if (x.Occupation == null && jobless == null) jobless = x;
                }
                sSdfJoined = "";
                if (pick == null && jobless != null)
                {
                    foreach (OccupationNames n in Enum.GetValues(typeof(OccupationNames)))
                    {
                        if (!(CareerManager.GetStaticOccupation(n) is Sims3.Gameplay.ActiveCareer.ActiveCareer)) continue;
                        AcquireOccupationParameters p = new AcquireOccupationParameters(n, false, true);
                        p.CharacterImportRequest = false;
                        bool ok;
                        try { ok = jobless.AcquireOccupation(p); } catch (Exception) { ok = false; }
                        if (ok && SdfNoWorkplace(jobless)) { pick = jobless; sSdfJoined = n.ToString(); break; }
                    }
                }
                if (pick == null) throw new McpException("sickdaynoloc_force setup: no young adult / adult household Sim in an active career, and none without a job that an active career accepts");
                sSdfSim = pick; sSdfFacts = ""; sSdfC0 = (int[])c.Clone();
                r["sim"] = pick.FullName; r["occupation"] = pick.Occupation.GetType().Name; r["joined"] = sSdfJoined;
                return r;
            }
            if (op == "trigger")
            {
                Sim s = sSdfSim;
                if (s == null || sSdfC0 == null || !SdfAdult(s) || !SdfNoWorkplace(s)) throw new McpException("sickdaynoloc_force trigger: run setup first (the Sim is gone or has a workplace now)");
                Type call = typeof(Phone).GetNestedType("CallToTakeUnpaidTimeOff", kSdfAll);
                Type defT = call != null ? call.GetNestedType("Definition", kSdfAll) : null;
                ConstructorInfo ctor = defT != null ? defT.GetConstructor(kSdfAll, null, new Type[] { typeof(int), typeof(int), typeof(bool), typeof(bool) }, null) : null;
                MethodInfo fin = call != null ? call.GetMethod("OnCallFinished", kSdfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) : null;
                if (ctor == null || fin == null) throw new McpException("sickdaynoloc_force trigger: Phone.CallToTakeUnpaidTimeOff, its Definition(int, int, bool, bool) or OnCallFinished not found");
                Phone phone = null;
                foreach (Phone ph in Sims3.Gameplay.Queries.GetObjects<Phone>()) { phone = ph; break; }
                if (phone == null) throw new McpException("sickdaynoloc_force trigger: no phone object in the world");
                InteractionDefinition def = (InteractionDefinition)ctor.Invoke(new object[] { 1, 48, false, true });
                InteractionInstance i = def.CreateInstance(phone, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (i == null) throw new McpException("sickdaynoloc_force trigger: the call made no instance");
                Occupation occ = s.Occupation;
                int timesBefore = occ.TimesCalledInSick;
                s.ClearExitReasons();
                string thrown = "none";
                try { ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), i, fin))(); }  // bind-ok: concrete; hooked, so Invoke would throw
                catch (Exception e) { thrown = e.GetType().Name; }
                bool eaFlag = occ.IsFakeSickDay, calledInSick = (bool)typeof(Occupation).GetField("mCalledInSick", kSdfAll).GetValue(occ);  // CalledInSick has no getter
                if (eaFlag) occ.IsFakeSickDay = false;  // the stuck flag of the bug (every rabbit-hole exit throws): not left behind
                sSdfFacts = s.FullName + " (" + occ.GetType().Name + (sSdfJoined.Length > 0 ? ", joined" : "") + ", no workplace) fake sick call finished: threw " + thrown
                    + ", called in sick " + (calledInSick ? "yes" : "no") + ", EA fake flag " + (eaFlag ? "set" : "clear") + ", times called in sick +" + (occ.TimesCalledInSick - timesBefore);
                r["facts"] = sSdfFacts;
                return r;
            }
            if (sSdfC0 == null) throw new McpException("sickdaynoloc_force read: run setup and trigger first");
            int dW = c[26300] - sSdfC0[26300], dF = c[6960] - sSdfC0[6960], dE = c[6965] - sSdfC0[6965], dK = c[6961] - sSdfC0[6961];
            bool threw = sSdfFacts.IndexOf("threw none", StringComparison.Ordinal) < 0;
            // BROKEN: EA's body ran and threw (would); FIXED: the hook finished the call, no exception, called in sick
            string verdict = sSdfFacts.Length == 0 ? "NOBUG" : dF > 0 && !threw && sSdfFacts.Contains("called in sick yes") ? "FIXED" : dW > 0 && threw ? "BROKEN" : "NOBUG";
            string line = "sickdaynolochh force (switch " + (ModOn("sickdaynolochh") == true ? "on" : "off") + "): " + (sSdfFacts.Length > 0 ? sSdfFacts : "not triggered")
                + ", counters would +" + dW + " fixed +" + dF + " fake +" + dK + " errors +" + dE + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line; r["would"] = dW; r["fixed"] = dF; r["fake"] = dK; r["errors"] = dE;
            return r;
        }
    }
}
