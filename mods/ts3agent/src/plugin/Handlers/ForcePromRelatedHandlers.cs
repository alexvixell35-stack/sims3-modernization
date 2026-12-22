using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // promrelated_force (repro promrelated-force, docs/3601): the ask-to-prom branch of Phone.FindCallParticipants throws on
    // a teen caller who is not instantiated (Sim.IsRelated(null)).
    //   {op: "setup"}   takes a teen of the active household; none there: one is made (EA's Genetics.MakeSim) and put in the
    //                   household beside the active Sim ("undo" removes it again). If no prom exists, a bare
    //                   prom record is put in PromSituation.sInstance (no alarms, no notice; only its date list, which
    //                   IsGoingToProm and HasPromDate read; "undo" takes it out). Picks a teen who is not instantiated, outside
    //                   the active household, and raises the liking with the household teen to 50 so EA's
    //                   GetAppropriateCallers lists them ("undo" restores it). Remembers the counters.
    //   {op: "trigger"} EA's FindCallParticipants(kLTRThresholdForSimToBeCalledChatMin -25, kAskToProm), the call
    //                   ConsiderGeneratingPhoneCall makes; an exception is caught here and noted.
    //   {op: "read"}    line "promrelated force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = it threw and would counted; FIXED = no throw and the uninstantiated teen was tested.
    //   {op: "undo"}    restores the liking and takes out a prom record setup put in.
    public static partial class Handlers
    {
        static void RegisterForcePromRelated() { Dispatcher.Register("promrelated_force", ForcePromRelated); }

        static Sim sPrfTeen;
        static SimDescription sPrfCaller;
        static float sPrfOldLiking = float.NaN;
        static bool sPrfNewRel, sPrfFakeProm, sPrfThrew, sPrfFound;
        static string sPrfPick;
        static int[] sPrfBase, sPrfAfter;
        const int kPrfWould = 35210, kPrfFixed = 35211, kPrfRuns = 35212, kPrfErr = 35213;
        const BindingFlags kPrfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] PrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForcePromRelated(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                PrfUndo();
                Sim active = Sim.ActiveActor;
                if (active == null || active.Household == null) throw new McpException("promrelated_force: no active household");
                foreach (Sim s in active.Household.Sims) if (s != null && s.SimDescription != null && s.SimDescription.Teen) { sPrfTeen = s; break; }
                if (sPrfTeen == null) sPrfTeen = PrfMakeTeen(active);
                FieldInfo inst = typeof(PromSituation).GetField("sInstance", kPrfAll);
                if (inst == null) throw new McpException("promrelated_force: PromSituation.sInstance not found");
                if (inst.GetValue(null) == null)
                {
                    object prom = FormatterServices.GetUninitializedObject(typeof(PromSituation));
                    FieldInfo dates = typeof(PromSituation).GetField("mDates", kPrfAll);
                    dates.SetValue(prom, Activator.CreateInstance(dates.FieldType));
                    inst.SetValue(null, prom);
                    sPrfFakeProm = true;
                }
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == active.Household || h.IsPreviousTravelerHousehold || h.SimDescriptions == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                        if (d != null && d.Teen && d.CreatedSim == null && d.IsValidDescription && !d.IsDead && !d.IsEnrolledInBoardingSchool()) { sPrfCaller = d; break; }
                    if (sPrfCaller != null) break;
                }
                if (sPrfCaller == null) throw new McpException("promrelated_force: no teen outside the active household is uninstantiated in this world");
                Relationship r = Relationship.Get(sPrfCaller, sPrfTeen.SimDescription, false);
                sPrfNewRel = r == null;
                if (r == null) r = Relationship.Get(sPrfCaller, sPrfTeen.SimDescription, true);
                sPrfOldLiking = r.LTR.Liking;
                if (r.LTR.Liking < 50f) r.LTR.SetLiking(50f);
                sPrfBase = null; sPrfAfter = null;
                Dictionary<string, object> res = Util.Obj();
                res["teen"] = sPrfTeen.FullName; res["caller"] = sPrfCaller.FullName; res["fake_prom"] = sPrfFakeProm; res["teen_made"] = sPrfMade != null;
                return res;
            }
            if (op == "undo") { PrfUndo(); PrfDropTeen(); Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sPrfTeen == null || sPrfCaller == null) throw new McpException("promrelated_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo find = typeof(Phone).GetMethod("FindCallParticipants", kPrfAll);
                Type rct = typeof(Phone).GetNestedType("RandomCallType", kPrfAll);
                if (find == null || rct == null) throw new McpException("promrelated_force: Phone.FindCallParticipants / RandomCallType not found");
                // While the fix's hook sits on the method, reflection sees the hook's signature: an int for EA's private enum. This Mono does not
                // turn an enum into an int for Invoke (ArgumentException "parameters", 12-22 load), so the value takes the type that is asked for.
                Type kind = find.GetParameters()[3].ParameterType;
                object[] args = new object[] { -25f, null, null, kind.IsEnum ? Enum.ToObject(kind, 4) : (object)4 };
                sPrfBase = (int[])PrfCounters().Clone();
                sPrfThrew = false; sPrfFound = false; sPrfPick = "";
                try
                {
                    sPrfFound = (bool)find.Invoke(null, args);
                    SimDescription who = args[2] as SimDescription;
                    sPrfPick = who == null ? "" : who.FullName;
                }
                catch (TargetInvocationException e) { sPrfThrew = true; sPrfPick = e.InnerException == null ? "?" : e.InnerException.GetType().Name; }
                sPrfAfter = (int[])PrfCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["threw"] = sPrfThrew; t["found"] = sPrfFound; t["pick"] = sPrfPick; return t;
            }
            if (op != "read") throw new McpException("promrelated_force: op setup|trigger|read|undo");
            if (sPrfAfter == null) throw new McpException("promrelated_force: run op trigger before read");
            int[] c = sPrfAfter;
            int would = c[kPrfWould] - sPrfBase[kPrfWould], fix = c[kPrfFixed] - sPrfBase[kPrfFixed], err = c[kPrfErr] - sPrfBase[kPrfErr];
            bool? on = ModOn("promrelated");
            string verdict = err > 0 ? "NOBUG" : sPrfThrew && would > 0 ? "BROKEN" : !sPrfThrew && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> rr = Util.Obj();
            rr["line"] = "promrelated force (switch " + (on == true ? "on" : "off") + "): household teen " + sPrfTeen.FullName + ", uninstantiated teen "
                + sPrfCaller.FullName + (sPrfFakeProm ? " (prom record added)" : "") + "; FindCallParticipants(kAskToProm) " + (sPrfThrew ? "threw " + sPrfPick
                : "returned " + sPrfFound + (sPrfPick.Length > 0 ? " (" + sPrfPick + ")" : "")) + "; would " + would + ", tested instead of throwing " + fix
                + ", errors " + err + "; verdict: " + verdict;
            rr["would_35210"] = would; rr["fixed_35211"] = fix; rr["errors_35213"] = err; rr["runs_35212"] = c[kPrfRuns] - sPrfBase[kPrfRuns];
            return rr;
        }

        static SimDescription sPrfMade;  // the household teen setup made; kept over both arms, removed by "undo"

        static Sim PrfMakeTeen(Sim active)
        {
            if (!active.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("promrelated_force: no teen in the active household and no room to add one");
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("promrelated_force: EA's Genetics.MakeSim made no teen");
            d.FirstName = "Prom"; d.LastName = active.SimDescription.LastName;
            active.Household.Add(d);
            sPrfMade = d;
            Sim s = d.Instantiate(active.Position);
            if (s == null) { PrfDropTeen(); throw new McpException("promrelated_force: the made teen could not be placed beside " + active.FullName); }
            return s;
        }

        static void PrfDropTeen()
        {
            SimDescription d = sPrfMade;
            sPrfMade = null;
            if (d == null) return;
            if (d.CreatedSim != null && d.CreatedSim == Sim.ActiveActor) return;  // never the Sim being played
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose(true, false, true);  // as remove_sims
        }

        static void PrfUndo()
        {
            try
            {
                if (sPrfCaller != null && sPrfTeen != null && sPrfTeen.SimDescription != null)
                {
                    Relationship r = Relationship.Get(sPrfCaller, sPrfTeen.SimDescription, false);
                    if (r != null && sPrfNewRel) Relationship.RemoveRelationship(r);
                    else if (r != null && !float.IsNaN(sPrfOldLiking)) r.LTR.SetLiking(sPrfOldLiking);
                }
                if (sPrfFakeProm) { FieldInfo inst = typeof(PromSituation).GetField("sInstance", kPrfAll); if (inst != null) inst.SetValue(null, null); }
            }
            catch (Exception) { }
            sPrfFakeProm = false; sPrfNewRel = false; sPrfOldLiking = float.NaN; sPrfCaller = null; sPrfTeen = null;
        }
    }
}
