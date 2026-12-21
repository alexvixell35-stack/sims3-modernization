using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.UI;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros of the life-stage fixes (docs/2037, LifeStageFix.cs). Each step calls EA's own method, which the fix hooks,
    // on state built with EA's methods (reflection for internal fields, as the fix does). Every step takes
    //   {op: "setup"}   picks the subject and remembers the fix's counters (would / fixed / errors, block 22840-22879);
    //   {op: "trigger"} builds the bug state, calls EA's method, records what came out, and puts the state back in a finally;
    //   {op: "read"}    line "<sw> force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + the counter deltas since setup;
    //   {op: "undo"}    puts back what setup changed (only resurrectmarryable keeps state between ops).
    // Steps: resurrectmarryable_force (an NPC made a playable ghost with EA's Urnstone.SimToPlayableGhost, Marryable and Contactable
    // off as EA's death does, then EA's Urnstone.GhostToSim), twingenderdraw_force (Pregnancy.DetermineGenderOfBaby(Random) with
    // the gender already set), lifefruitextend_force (AgingState.ExtendElderLifeSpan past the elder minimum with a larger stored
    // extension), supervampelder_force (AgingManager.SimIsCloseToAging for a Super Vampire elder past the minimum),
    // petaginground_force (AgingManager.SetAgingLengthFromOptions with a pet option EA rounds), lifespantext_force
    // (AgingManager.GetAverageSimLifespanInDays for a level other than the live one).
    public static partial class Handlers
    {
        static void RegisterForceLifeStage()
        {
            Dispatcher.Register("resurrectmarryable_force", ForceResurrectMarryable);
            Dispatcher.Register("twingenderdraw_force", ForceTwinGenderDraw);
            Dispatcher.Register("lifefruitextend_force", ForceLifeFruitExtend);
            Dispatcher.Register("supervampelder_force", ForceSuperVampElder);
            Dispatcher.Register("petaginground_force", ForcePetAgingRound);
            Dispatcher.Register("lifespantext_force", ForceLifespanText);
        }

        const BindingFlags kLsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kLsNames = { "resurrectmarryable", "npcageoccult", "twingenderdraw", "lifefruitextend", "tripregnancymerge",
            "supervampelder", "petaginground", "lifespantext" };
        static readonly Dictionary<string, int[]> sLsBase = new Dictionary<string, int[]>();
        static readonly Dictionary<string, string> sLsFacts = new Dictionary<string, string>();

        static int LsSlot(string sw) { return 22840 + 3 * Array.IndexOf(kLsNames, sw); }

        static int[] LsCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 22864) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void LsSetup(string sw) { sLsBase[sw] = new int[] { LsCounters()[LsSlot(sw)], LsCounters()[LsSlot(sw) + 1], LsCounters()[LsSlot(sw) + 2] }; sLsFacts.Remove(sw); }

        static int[] LsDelta(string sw)
        {
            int[] b;
            if (!sLsBase.TryGetValue(sw, out b)) throw new McpException(sw + "_force: run op setup first");
            int[] c = LsCounters();
            int s = LsSlot(sw);
            return new int[] { c[s] - b[0], c[s + 1] - b[1], c[s + 2] - b[2] };
        }

        // the read answer; broken / fixed are the observed outcomes, the counters must agree
        static object LsRead(string sw, bool broken, bool fixd)
        {
            string facts;
            if (!sLsFacts.TryGetValue(sw, out facts)) throw new McpException(sw + "_force: run op trigger first");
            int[] d = LsDelta(sw);
            bool? on = ModOn(sw);
            string verdict = d[2] > 0 ? "NOBUG" : broken && d[0] > 0 && d[1] == 0 ? "BROKEN" : fixd && d[1] > 0 && d[0] == 0 ? "FIXED" : "NOBUG";
            int s = LsSlot(sw);
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + facts + "; would " + s + " +" + d[0] + ", fixed " + (s + 1) + " +" + d[1]
                + ", errors " + (s + 2) + " +" + d[2] + "; verdict: " + verdict;
            r["would_" + s] = d[0]; r["fixed_" + (s + 1)] = d[1]; r["errors_" + (s + 2)] = d[2];
            return r;
        }

        static object LsUndone(bool had) { Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }

        static object LsTriggered(string sw, string facts) { sLsFacts[sw] = facts; Dictionary<string, object> t = Util.Obj(); t["facts"] = facts; return t; }

        static FieldInfo LsField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kLsAll);
            if (f == null) throw new McpException("life-stage force: " + t.Name + "." + name + " not found");
            return f;
        }

        static MethodInfo LsMethod(Type t, string name, Type[] args)
        {
            MethodInfo m = t.GetMethod(name, kLsAll, null, args, null);
            if (m == null) throw new McpException("life-stage force: " + t.Name + "." + name + " not found");
            return m;
        }

        // EA's protected/private instance methods the fix swaps, bound like EA's own callers call them (MethodInfo.Invoke with a target
        // throws TargetException on a swapped body); LsInvoke stays for static methods and unswapped ones
        delegate CASAgeGenderFlags LsGenderFn(Random gen);
        delegate bool LsCloseFn(AgingState state, float howCloseInDays);

        static object LsInvoke(MethodInfo m, object target, object[] args)
        {
            try { return m.Invoke(target, args); }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; }
        }

        // an NPC elder human with an aging state, not pregnant, preferably not instantiated (no FullOfLife buff, no live aging)
        static SimDescription LsNpcElder()
        {
            SimDescription live = null;
            if (Household.sHouseholdList != null)
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == Household.ActiveHousehold || h.IsServiceNpcHousehold || h.IsSpecialHousehold) continue;
                    foreach (SimDescription sd in h.SimDescriptions)
                    {
                        if (sd == null || !sd.IsHuman || !sd.Elder || sd.IsDead || sd.IsGhost || sd.IsPregnant || sd.AgingState == null) continue;
                        if (sd.CreatedSim == null) return sd;
                        if (live == null) live = sd;
                    }
                }
            if (live == null) throw new McpException("life-stage force: no human NPC elder in a non-active household");
            return live;
        }

        // ---- resurrectmarryable -----------------------------------------------------------------------------------
        static Sim sLsGhost;
        static Urnstone sLsUrn;
        static bool sLsMarry0, sLsContact0;

        static object ForceResurrectMarryable(Args a)
        {
            RequireLive();
            const string sw = "resurrectmarryable";
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                LsMarryUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    SimDescription sd = s == null ? null : s.SimDescription;
                    if (sd == null || s.HasBeenDestroyed || !s.InWorld || !sd.IsHuman || !sd.YoungAdultOrAbove || sd.IsGhost || sd.IsDead || sd.IsPregnant) continue;
                    if (s.Household == null || s.Household == Household.ActiveHousehold || s.Household.IsServiceNpcHousehold || sd.IsEP11Bot || sd.IsGenie) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("resurrectmarryable_force: no instantiated young adult or older human NPC (run spawn_sims first)");
                sLsGhost = pick; sLsMarry0 = pick.SimDescription.Marryable; sLsContact0 = pick.SimDescription.Contactable;
                LsSetup(sw);
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["marryable"] = sLsMarry0; r["contactable"] = sLsContact0;
                return r;
            }
            if (op == "undo") { bool had = sLsGhost != null; LsMarryUndo(); return LsUndone(had); }
            if (sLsGhost == null) throw new McpException("resurrectmarryable_force: run op setup first");
            SimDescription d = sLsGhost.SimDescription;
            if (op == "trigger")
            {
                // EA's death path: a death type, then (FinalizeSimDeath) Contactable and Marryable off; EA's playable ghost
                d.SetDeathStyle(SimDescription.DeathType.Drown, false);
                Urnstone.SimToPlayableGhost(sLsGhost);
                d.Contactable = false;
                d.Marryable = false;
                sLsUrn = sLsGhost.Inventory == null ? null : sLsGhost.Inventory.Find<Urnstone>();
                if (sLsUrn == null || !d.IsGhost) throw new McpException("resurrectmarryable_force: EA's SimToPlayableGhost made no ghost / urnstone for " + sLsGhost.FullName);
                sLsUrn.GhostToSim(sLsGhost, false, false);  // EA's resurrection (the fix hooks it)
                return LsTriggered(sw, sLsGhost.FullName + " ghost -> GhostToSim: ghost " + d.IsGhost + ", contactable " + d.Contactable + ", marryable " + d.Marryable);
            }
            if (op != "read") throw new McpException("resurrectmarryable_force: op setup|trigger|read|undo");
            return LsRead(sw, !d.IsGhost && d.Contactable && !d.Marryable, !d.IsGhost && d.Marryable);
        }

        static void LsMarryUndo()
        {
            if (sLsUrn != null && !sLsUrn.HasBeenDestroyed)
            {
                if (sLsGhost != null && sLsGhost.Inventory != null) sLsGhost.Inventory.TryToRemove(sLsUrn);
                sLsUrn.Destroy();
            }
            if (sLsGhost != null && sLsGhost.SimDescription != null && !sLsGhost.SimDescription.IsGhost)
            {
                sLsGhost.SimDescription.Marryable = sLsMarry0;
                sLsGhost.SimDescription.Contactable = sLsContact0;
            }
            sLsGhost = null; sLsUrn = null;
        }

        // ---- twingenderdraw ---------------------------------------------------------------------------------------
        static object ForceTwinGenderDraw(Args a)
        {
            RequireLive();
            const string sw = "twingenderdraw";
            string op = a.Str("op", "read");
            if (op == "setup" || op == "undo") { if (op == "setup") LsSetup(sw); return op == "undo" ? LsUndone(false) : (object)Util.Obj(); }
            if (op == "trigger")
            {
                // a pregnancy whose gender the doctor revealed (mGender set from the first draw of the seed), as CreateNewborns
                // calls it for the second baby: EA's DetermineGenderOfBaby(gen) then takes no draw, so the next draw is the first again
                const int seed = 12345;
                Pregnancy p = new Pregnancy();  // EA's empty constructor: no alarms, no Sim state
                LsField(typeof(Pregnancy), "mRandomGenSeed").SetValue(p, seed);
                LsField(typeof(Pregnancy), "mGender").SetValue(p, CASAgeGenderFlags.Female);
                Random gen = new Random(seed);
                MethodInfo det = LsMethod(typeof(Pregnancy), "DetermineGenderOfBaby", new Type[] { typeof(Random) });
                ((LsGenderFn)Delegate.CreateDelegate(typeof(LsGenderFn), p, det))(gen);  // bind-ok: protected non-virtual method of Pregnancy; MethodInfo.Invoke on the swapped body throws TargetException
                double next = gen.NextDouble();
                Random r0 = new Random(seed);
                double first = r0.NextDouble(), second = r0.NextDouble();
                string which = next == first ? "first (the reveal's draw again)" : next == second ? "second" : "other";
                return LsTriggered(sw, "gender set, DetermineGenderOfBaby(Random(" + seed + ")): next draw is the seed's " + which);
            }
            if (op != "read") throw new McpException("twingenderdraw_force: op setup|trigger|read|undo");
            string f;
            sLsFacts.TryGetValue(sw, out f);
            return LsRead(sw, f != null && f.Contains("seed's first"), f != null && f.Contains("seed's second"));
        }

        // ---- lifefruitextend --------------------------------------------------------------------------------------
        static float sLsExtBefore, sLsExtAfter, sLsExtDays;

        static object ForceLifeFruitExtend(Args a)
        {
            RequireLive();
            const string sw = "lifefruitextend";
            string op = a.Str("op", "read");
            if (op == "setup" || op == "undo") { if (op == "setup") LsSetup(sw); return op == "undo" ? LsUndone(false) : (object)Util.Obj(); }
            if (op == "trigger")
            {
                SimDescription sd = LsNpcElder();
                AgingState st = sd.AgingState;
                AgingManager mgr = AgingManager.Singleton;
                FieldInfo ext = LsField(typeof(AgingState), "ElderLifeSpanExtensionInSimDays");
                PropertyInfo years = typeof(AgingState).GetProperty("AgingYearsPassedSinceLastTransition", kLsAll);
                if (mgr == null || years == null) throw new McpException("lifefruitextend_force: AgingManager or AgingState.AgingYearsPassedSinceLastTransition missing");
                float ext0 = (float)ext.GetValue(st), years0 = (float)years.GetValue(st, null);
                try
                {
                    // 2 days past the elder minimum, a stored extension of 50 days (two life fruits eaten earlier), then 1 day more
                    float min = mgr.GetElderMinimumAgeInSimDays(sd.Species);
                    years.SetValue(st, mgr.SimDaysToAgingYears(min + 2f), null);
                    ext.SetValue(st, 50f);
                    sLsExtBefore = 50f; sLsExtDays = 1f;
                    st.ExtendElderLifeSpan(sLsExtDays);  // EA's method (the fix hooks it)
                    sLsExtAfter = (float)ext.GetValue(st);
                }
                finally { ext.SetValue(st, ext0); years.SetValue(st, years0, null); }
                return LsTriggered(sw, sd.FullName + " (elder, 2 days past the minimum): extension " + sLsExtBefore + " + ExtendElderLifeSpan(" + sLsExtDays + ") = " + sLsExtAfter);
            }
            if (op != "read") throw new McpException("lifefruitextend_force: op setup|trigger|read|undo");
            return LsRead(sw, sLsExtAfter < sLsExtBefore + sLsExtDays, sLsExtAfter >= sLsExtBefore + sLsExtDays);
        }

        // ---- supervampelder ---------------------------------------------------------------------------------------
        static int sLsVampCalls, sLsVampClose;

        static object ForceSuperVampElder(Args a)
        {
            RequireLive();
            const string sw = "supervampelder";
            string op = a.Str("op", "read");
            if (op == "setup" || op == "undo") { if (op == "setup") LsSetup(sw); return op == "undo" ? LsUndone(false) : (object)Util.Obj(); }
            if (op == "trigger")
            {
                SimDescription sd = LsNpcElder();
                AgingState st = sd.AgingState;
                AgingManager mgr = AgingManager.Singleton;
                PropertyInfo years = typeof(AgingState).GetProperty("AgingYearsPassedSinceLastTransition", kLsAll);
                if (mgr == null || years == null) throw new McpException("supervampelder_force: AgingManager or AgingState.AgingYearsPassedSinceLastTransition missing");
                MethodInfo close = LsMethod(typeof(AgingManager), "SimIsCloseToAging", new Type[] { typeof(AgingState), typeof(float) });
                LsCloseFn closeFn = (LsCloseFn)Delegate.CreateDelegate(typeof(LsCloseFn), mgr, close);  // bind-ok: private method of AgingManager; MethodInfo.Invoke on the swapped body throws TargetException
                float years0 = (float)years.GetValue(st, null);
                bool added = !sd.TraitManager.HasElement(TraitNames.SuperVampire);
                sLsVampCalls = 0; sLsVampClose = 0;
                try
                {
                    // SuperVampire is a lifetime reward trait (Category RewardMisc, so CasGroup is not None): EA's TraitManager.AddElement
                    // refuses it as hidden (hidden ^ CasGroup == None), which failed p1221d. Rewards add it as a normal trait (hidden false;
                    // the traits-maxed test skips rewards).
                    if (added && !sd.TraitManager.AddElement(TraitNames.SuperVampire, false)) throw new McpException("supervampelder_force: " + sd.FullName + " cannot take the SuperVampire trait");
                    // past the elder minimum: EA's elder branch rolls the daily death chance; called until EA says close (max 400)
                    years.SetValue(st, mgr.SimDaysToAgingYears(st.MinimumElderLifeSpanInSimDays + 1f), null);
                    int[] c = LsCounters();
                    int s = LsSlot(sw), moved0 = c[s] + c[s + 1] + c[s + 2];
                    while (sLsVampCalls < 400)
                    {
                        sLsVampCalls++;
                        if (closeFn(st, 1f)) sLsVampClose++;
                        c = LsCounters();
                        if (c[s] + c[s + 1] + c[s + 2] != moved0) break;
                    }
                }
                finally
                {
                    years.SetValue(st, years0, null);
                    if (added) sd.TraitManager.RemoveElement(TraitNames.SuperVampire);
                }
                return LsTriggered(sw, sd.FullName + " (Super Vampire elder past the minimum): SimIsCloseToAging calls " + sLsVampCalls + ", close (dies of old age) " + sLsVampClose);
            }
            if (op != "read") throw new McpException("supervampelder_force: op setup|trigger|read|undo");
            return LsRead(sw, sLsVampClose > 0, sLsVampClose == 0 && sLsVampCalls > 0);
        }

        // ---- petaginground ----------------------------------------------------------------------------------------
        static float sLsPetExact, sLsPetGot;
        static uint sLsPetDays;

        static object ForcePetAgingRound(Args a)
        {
            RequireLive();
            const string sw = "petaginground";
            string op = a.Str("op", "read");
            if (op == "setup" || op == "undo") { if (op == "setup") LsSetup(sw); return op == "undo" ? LsUndone(false) : (object)Util.Obj(); }
            if (op == "trigger")
            {
                const string key = "AgingStageLengthPuppy";
                AgingManager mgr = AgingManager.Singleton;
                if (mgr == null) throw new McpException("petaginground_force: no AgingManager");
                MethodInfo set = LsMethod(typeof(AgingManager), "SetAgingLengthFromOptions", new Type[] { typeof(string), typeof(CASAgeGenderFlags), typeof(CASAgeGenderFlags), typeof(float) });
                uint opt0 = 0u;
                OptionsModel.GetOptionSetting(key, out opt0);
                float stage0 = mgr.GetAgingStageLengthForSpecies(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child);
                // the first option value from EA's minimum whose aging years EA's Math.Round(.., 1) changes
                sLsPetDays = 0u;
                for (uint d = AgingManager.kMinAgingDays; d < AgingManager.kMinAgingDays + 200u; d++)
                {
                    float y = mgr.SimDaysToAgingYears(d);
                    if ((float)Math.Round(y, 1) != y) { sLsPetDays = d; sLsPetExact = y; break; }
                }
                if (sLsPetDays == 0u) throw new McpException("petaginground_force: no option value EA rounds at " + mgr.SimDaysPerAgingYear + " days per aging year");
                try
                {
                    OptionsModel.SetOptionSetting(key, sLsPetDays);
                    LsInvoke(set, null, new object[] { key, CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child, 1f });  // EA's load step (the fix hooks it)
                    sLsPetGot = mgr.GetAgingStageLengthForSpecies(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child);
                }
                finally
                {
                    OptionsModel.SetOptionSetting(key, opt0);
                    mgr.SetAgingStageLength(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child, stage0);
                }
                return LsTriggered(sw, "puppy option " + sLsPetDays + " days = " + sLsPetExact + " aging years; SetAgingLengthFromOptions set " + sLsPetGot);
            }
            if (op != "read") throw new McpException("petaginground_force: op setup|trigger|read|undo");
            return LsRead(sw, sLsPetGot != sLsPetExact, sLsPetGot == sLsPetExact);
        }

        // ---- lifespantext -----------------------------------------------------------------------------------------
        static float sLsSpanGot, sLsSpanEa;

        static object ForceLifespanText(Args a)
        {
            RequireLive();
            const string sw = "lifespantext";
            string op = a.Str("op", "read");
            if (op == "setup" || op == "undo") { if (op == "setup") LsSetup(sw); return op == "undo" ? LsUndone(false) : (object)Util.Obj(); }
            if (op == "trigger")
            {
                AgingManager mgr = AgingManager.Singleton;
                if (mgr == null) throw new McpException("lifespantext_force: no AgingManager");
                uint live = 2u;
                OptionsModel.GetOptionSetting("AgingInterval", out live);
                string[] chanceNames = { "kChancePerDayElderWillDieShort", "kChancePerDayElderWillDieMedium", "kChancePerDayElderWillDieNormal",
                    "kChancePerDayElderWillDieLong", "kChancePerDayElderWillDieEpic" };
                float liveChance = mgr.GetChancePerDayElderWillDie(CASAgeGenderFlags.Human, false, false);
                MethodInfo minYears = LsMethod(typeof(AgingManager), "GetMinimumSimLifespanInYears", Type.EmptyTypes);
                // EA's answer, its own loop with the live chance: the level's minimum lifespan in days + the loop count
                int n = 0;
                float num = 0f;
                do { num += liveChance * (1f - num); n++; } while (num < 0.5f && n < 100000);
                // the panel asks about every level; the first level whose own death chance differs from the live one
                for (int level = 0; level < chanceNames.Length; level++)
                {
                    if (level == (int)live) continue;
                    float own = (float)LsField(typeof(AgingManager), chanceNames[level]).GetValue(null);
                    if (own == liveChance) continue;
                    sLsSpanEa = (float)LsInvoke(minYears, mgr, null) * AgingManager.GetSimDaysPerAgingYear(level) + n;
                    sLsSpanGot = mgr.GetAverageSimLifespanInDays(level);  // EA's method (the fix hooks it)
                    return LsTriggered(sw, "live level " + live + " (chance " + liveChance + "), asked level " + level + " (chance " + own + "): GetAverageSimLifespanInDays "
                        + sLsSpanGot + ", EA's value " + sLsSpanEa);
                }
                throw new McpException("lifespantext_force: every lifespan level has the live level's elder death chance (nothing to show)");
            }
            if (op != "read") throw new McpException("lifespantext_force: op setup|trigger|read|undo");
            bool same = Math.Abs(sLsSpanGot - sLsSpanEa) < 0.01f;  // the fix moves it by whole days
            return LsRead(sw, same, !same);
        }
    }
}
