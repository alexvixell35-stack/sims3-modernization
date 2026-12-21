using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using DnpFunctions = Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions;

namespace Ts3Agent
{
    // Forced cases of the lifetime-wish fixes (LtwFix.cs, docs/2031), one agent step per switch:
    //   ltwcashcount_force      EA's NSimoleonsInCashCountFunction on a cash-LTW node whose target (InternalCount) is above
    //                           InputNumber: EA's text shows InputNumber (BROKEN), the fix shows the target (FIXED).
    //   bsltwguard_force        the graduate window BoardingSchool.RemoveCommon opens (the fix's own statics, set by
    //                           reflection because RemoveCommon itself shows EA's modal no-cancel picker), then EA's
    //                           GetTopMajorDreamMatches / GetAllMajorDreamMatches for a household Sim that has an LTW: EA's
    //                           lists are not empty, so the picker would run again (BROKEN); the fix gives empty lists (FIXED).
    //   ltwcountnull_force      a child Genealogy with no Sim record (EA's private Genealogy(string)) added for the call to
    //                           EA's RaiseNChildrenFromBabyToYoungAdultCountFunction: EA throws (BROKEN), the fix counts
    //                           the other children (FIXED). The child is taken out again.
    //   ltwcareerhighest_force  four quit careers (clones of EA's static careers) left at level 2 after reaching level 6,
    //                           then EA's ReachLevel5In4CareersMajorDreamCheckFunction: EA says not done (BROKEN), the fix
    //                           completes it (FIXED). The Sim's own quit careers are put back.
    // Ops: {op: "setup"} picks a household Sim (young adult or older, with a wish manager) and remembers the counters;
    // {op: "trigger"} runs the case; {op: "read"} gives "line" = "<sw> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"
    // and the counter deltas since setup.
    public static partial class Handlers
    {
        static void RegisterForceLtw()
        {
            Dispatcher.Register("ltwcashcount_force", delegate(Args a) { return ForceLtw("ltwcashcount", a); });
            Dispatcher.Register("bsltwguard_force", delegate(Args a) { return ForceLtw("bsltwguard", a); });
            Dispatcher.Register("ltwcountnull_force", delegate(Args a) { return ForceLtw("ltwcountnull", a); });
            Dispatcher.Register("ltwcareerhighest_force", delegate(Args a) { return ForceLtw("ltwcareerhighest", a); });
        }

        class LtwForce
        {
            public Sim Sim;
            public int[] Base, After;
            public string Facts;
            public bool Broken, Fixed;
        }

        static readonly Dictionary<string, LtwForce> sLtwForce = new Dictionary<string, LtwForce>();
        const uint kLtwCashPrimitive = 3609988628u;  // "*$n simoleons in cash" (LtwFixCore.kCashLtw)

        // would, would hh (-1 none), fixed, errors
        static int[] LtwSlots(string sw)
        {
            if (sw == "ltwcashcount") return new int[] { 22640, -1, 22641, 22642 };
            if (sw == "bsltwguard") return new int[] { 22643, 22644, 22645, 22646 };
            if (sw == "ltwcountnull") return new int[] { 22654, -1, 22655, 22656 };
            return new int[] { 22657, 22658, 22659, 22660 };  // ltwcareerhighest
        }

        static int[] LtwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22660) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceLtw(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAbove) continue;
                    if (s.Household == null || s.Household != Household.ActiveHousehold || s.DreamsAndPromisesManager == null || s.CareerManager == null || s.Genealogy == null) continue;
                    if (sw == "bsltwguard" && !s.SimDescription.HasLifetimeWish) continue;
                    if (sw == "ltwcountnull" && GameUtils.GetCurrentWorld() != s.SimDescription.HomeWorld) continue;
                    pick = s;
                    break;
                }
                if (pick == null) throw new McpException(sw + "_force: need a young adult or older human of the active household with a wish manager" + (sw == "bsltwguard" ? " and a lifetime wish" : ""));
                LtwForce f = new LtwForce();
                f.Sim = pick;
                f.Base = (int[])LtwCounters().Clone();
                sLtwForce[sw] = f;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName;
                return r;
            }
            LtwForce st;
            if (!sLtwForce.TryGetValue(sw, out st) || st.Sim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                st.Base = (int[])LtwCounters().Clone();
                st.Broken = st.Fixed = false;
                if (sw == "ltwcashcount") LtwForceCash(st);
                else if (sw == "bsltwguard") LtwForceBs(st);
                else if (sw == "ltwcountnull") LtwForceChildren(st);
                else LtwForceCareers(st);
                st.After = (int[])LtwCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = st.Facts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read");
            if (st.After == null) throw new McpException(sw + "_force: run op trigger before read");
            int[] k = LtwSlots(sw);
            int would = st.After[k[0]] - st.Base[k[0]] + (k[1] < 0 ? 0 : st.After[k[1]] - st.Base[k[1]]);
            int fixedN = st.After[k[2]] - st.Base[k[2]], err = st.After[k[3]] - st.Base[k[3]];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : st.Broken && would > 0 && fixedN == 0 ? "BROKEN" : st.Fixed && fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + st.Sim.FullName + ", " + st.Facts
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_" + k[0]] = would; res["fixed_" + k[2]] = fixedN; res["errors_" + k[3]] = err;
            return res;
        }

        static ActiveDreamNode LtwForceNode(Sim sim)
        {
            DreamNodeInstance inst = DreamsAndPromisesManager.GetMajorDream(kLtwCashPrimitive) as DreamNodeInstance;
            if (inst == null) throw new McpException("ltw force: EA's cash LTW " + kLtwCashPrimitive + " is not in sMajorWishes");
            ActiveDreamNode n = inst.CreateDebugNodeForTesting(sim, null) as ActiveDreamNode;
            if (n == null || n.NodeInstance == null || n.Owner == null) throw new McpException("ltw force: EA's CreateDebugNodeForTesting gave no node");
            return n;
        }

        // EA's private delegate function (swapped by the fix, so the call runs the hook); an exception comes back unwrapped
        static object LtwDnp(string name, ActiveDreamNode n)
        {
            MethodInfo m = typeof(DnpFunctions).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (m == null) throw new McpException("ltw force: DreamsAndPromisesDelegateFunctions." + name + " not found");
            try { return m.Invoke(null, new object[] { n }); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }

        static void LtwForceCash(LtwForce st)
        {
            ActiveDreamNode n = LtwForceNode(st.Sim);
            int input = n.NodeInstance.InputNumber, target = input + 54321;
            n.InternalCount = target;
            const string key = "Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:MoneyProgressText";
            string ea = Localization.LocalizeString(key, st.Sim.FamilyFunds, input), fix = Localization.LocalizeString(key, st.Sim.FamilyFunds, target);
            string text = LtwDnp("NSimoleonsInCashCountFunction", n) as string;
            st.Broken = text == ea && ea != fix;
            st.Fixed = text == fix && ea != fix;
            st.Facts = "cash LTW input " + input + ", target " + target + ", text '" + text + "' (" + (st.Fixed ? "target" : st.Broken ? "input" : "other") + ")";
        }

        static void LtwForceBs(LtwForce st)
        {
            Type fx = FindType("Ts3Fixes.Fixes");
            BindingFlags bf = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo fStudent = fx == null ? null : fx.GetField("sLtwBsStudent", bf), fHad = fx == null ? null : fx.GetField("sLtwBsHad", bf), fSkip = fx == null ? null : fx.GetField("sLtwBsSkip", bf);
            if (fStudent == null || fHad == null || fSkip == null) throw new McpException("bsltwguard_force: Ts3Fixes.Fixes.sLtwBsStudent / sLtwBsHad / sLtwBsSkip not found");
            MethodInfo top = typeof(DreamsAndPromisesManager).GetMethod("GetTopMajorDreamMatches", bf, null, new Type[] { typeof(SimDescription) }, null);
            MethodInfo all = typeof(DreamsAndPromisesManager).GetMethod("GetAllMajorDreamMatches", bf, null, new Type[] { typeof(SimDescription) }, null);
            if (top == null || all == null) throw new McpException("bsltwguard_force: DreamsAndPromisesManager.GetTop/GetAllMajorDreamMatches not found");
            SimDescription d = st.Sim.SimDescription;
            int nTop, nAll;
            try
            {
                // what RemoveHook sets for a young adult graduate before EA's RemoveCommon runs
                fStudent.SetValue(null, d); fHad.SetValue(null, d.HasLifetimeWish); fSkip.SetValue(null, false);
                System.Collections.ICollection lt = top.Invoke(null, new object[] { d }) as System.Collections.ICollection;
                System.Collections.ICollection la = all.Invoke(null, new object[] { d }) as System.Collections.ICollection;
                nTop = lt == null ? -1 : lt.Count; nAll = la == null ? -1 : la.Count;
            }
            finally { fStudent.SetValue(null, null); fHad.SetValue(null, false); fSkip.SetValue(null, false); }
            st.Broken = nTop > 0;
            st.Fixed = nTop == 0 && nAll == 0;
            st.Facts = "graduate with an LTW, EA's pick lists top " + nTop + ", all " + nAll + (st.Broken ? " (the no-cancel picker would ask again)" : "");
        }

        static void LtwForceChildren(LtwForce st)
        {
            ConstructorInfo ctor = typeof(Genealogy).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
            if (ctor == null) throw new McpException("ltwcountnull_force: EA's Genealogy(string) not found");
            Genealogy ghost = (Genealogy)ctor.Invoke(new object[] { "ltwcountnull ghost child" });
            if (ghost.IMiniSimDescription != null) throw new McpException("ltwcountnull_force: the record-less child has a description");
            List<Genealogy> kids = st.Sim.Genealogy.Children;
            ActiveDreamNode n = LtwForceNode(st.Sim);
            string text = null, threw = null;
            kids.Add(ghost);
            try { text = LtwDnp("RaiseNChildrenFromBabyToYoungAdultCountFunction", n) as string; }
            catch (Exception e) { threw = e.GetType().Name; }
            finally { kids.Remove(ghost); }
            st.Broken = threw == "NullReferenceException";
            st.Fixed = threw == null && !string.IsNullOrEmpty(text);
            st.Facts = (kids.Count + 1) + " children incl. one with no record, raise-children text " + (threw != null ? "threw " + threw : "'" + text + "'");
        }

        static void LtwForceCareers(LtwForce st)
        {
            CareerManager cm = st.Sim.CareerManager;
            OccupationNames cur = st.Sim.Occupation == null ? OccupationNames.Undefined : st.Sim.Occupation.Guid;
            FieldInfo fLevel = typeof(Career).GetField("mCurLevelVal", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo fHigh = typeof(Occupation).GetField("mHighestLevelAchievedVal", BindingFlags.Instance | BindingFlags.NonPublic);
            if (fLevel == null || fHigh == null) throw new McpException("ltwcareerhighest_force: Career.mCurLevelVal / Occupation.mHighestLevelAchievedVal not found");
            Dictionary<OccupationNames, Occupation> quit = new Dictionary<OccupationNames, Occupation>();
            foreach (Occupation o in CareerManager.OccupationList)
            {
                Career k = o as Career;
                if (k == null || k.Guid == cur || quit.ContainsKey(k.Guid)) continue;
                Career c;
                try { c = k.Clone() as Career; }
                catch (Exception) { continue; }
                if (c == null) continue;
                fLevel.SetValue(c, 2);
                fHigh.SetValue(c, 6);
                quit[k.Guid] = c;
                if (quit.Count == 4) break;
            }
            if (quit.Count < 4) throw new McpException("ltwcareerhighest_force: fewer than 4 of EA's careers could be cloned");
            ActiveDreamNode n = LtwForceNode(st.Sim);
            Dictionary<OccupationNames, Occupation> old = cm.QuitCareers;
            object res;
            cm.QuitCareers = quit;
            try { res = LtwDnp("ReachLevel5In4CareersMajorDreamCheckFunction", n); }
            finally { cm.QuitCareers = old; }
            bool done = res is ActiveNodeBase.CheckResult && (ActiveNodeBase.CheckResult)res == ActiveNodeBase.CheckResult.kMajorDreamComplete;
            st.Broken = !done;
            st.Fixed = done;
            st.Facts = "4 quit careers at level 2 after level 6, 4-careers check " + res;
        }
    }
}
