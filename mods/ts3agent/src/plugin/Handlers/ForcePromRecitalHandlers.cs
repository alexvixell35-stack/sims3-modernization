using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12269, one agent step per switch; ops setup|trigger|read|undo. read prints "<switch> force
    // (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counters since trigger. promlimoaddress_force has count too: where
    // the limousine of the prom starts, before and after a load (repro promlimoaddress-save).
    public static partial class Handlers
    {
        static readonly string[] kFrlSwitch = { "promlimoaddress", "recitalalone", "recitalfamily" };
        const BindingFlags kFrlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrlBase1960;
        static CarpoolManager.CarpoolData sFrlRide;
        static DateAndTime sFrlLast;
        static readonly List<SimDescription> sFrlMade = new List<SimDescription>();
        static Sim sFrlStar;
        static SchoolRabbitHole sFrlSchool;
        static InteractionInstance sFrlOrder;
        static bool sFrlSmall, sFrlAlone;
        static object sFrlProm, sFrlPromBefore;  // the prom of the test and the one this save had announced

        static void RegisterForcePromRecital()
        {
            Dispatcher.Register("promlimoaddress_force", delegate (Args a) { return FrlRun(a, 0); });
            Dispatcher.Register("recitalalone_force", delegate (Args a) { return FrlRun(a, 1); });
            Dispatcher.Register("recitalfamily_force", delegate (Args a) { return FrlRun(a, 2); });
        }

        static object FrlRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrlSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FrlUndo(); r["undone"] = true; return r; }
            if (op == "count" && part == 0) { r["line"] = FrlCount(); return r; }
            if (op == "setup")
            {
                FrlUndo();
                if (part == 0) FrlProm(); else FrlFamily(part == 2);
                r["ready"] = true;
                return r;
            }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115711) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (part == 0 ? sFrlRide == null : sFrlStar == null) throw new McpException("setup: run op setup first");
                // the game takes a Sim nobody plays away within seconds: a new family, used in the same command
                if (part != 0) { FrlUndo(); FrlFamily(part == 2); }
                sFrlBase1960 = (int[])c.Clone();
                if (part == 0) sFrlRide.DoPickup(); else FrlAttend(part == 1);  // SIMULATED: the order is made, nobody walks
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFrlBase1960 == null) throw new McpException("setup: run op trigger first");
            int w = 115703 + 3 * part, would = c[w] - sFrlBase1960[w], fixd = c[w + 1] - sFrlBase1960[w + 1], err = c[w + 2] - sFrlBase1960[w + 2];
            bool bug;
            string what;
            if (part == 0)
            {
                bug = sFrlRide.StartLotId != Household.ActiveHousehold.LotHome.LotId;
                what = "the family moved after the announcement: the limousine drives to the old address " + bug + " (limousine sent " + (sFrlRide.Car != null) + ")";
            }
            else if (part == 1)
            {
                bug = sFrlAlone;
                what = "a teen who lives alone is told to attend the recital: the order has an empty list of guests, at which EA's Run gives up " + bug;
            }
            else { bug = sFrlSmall; what = "a recital in a family with a toddler: the toddler is called to the school " + bug; }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + what + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }

        // EA announces the prom; then the start of the ride is another house, as it is when the family lived there on that day.
        static void FrlProm()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) throw new McpException("setup: no played family with a home");
            FieldInfo inst = typeof(PromSituation).GetField("sInstance", kFrlAll), last = typeof(PromSituation).GetField("sLastScheduledTime", kFrlAll);
            bool teen = false;
            foreach (Sim s in h.LotHome.GetSims()) teen |= s.SimDescription.Teen;
            if (!teen)
            {
                // a teen of the family is at school by day: a new one, who has no time to leave before the pickup
                SimDescription d = Sims3.Gameplay.CAS.Genetics.MakeSim(CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) throw new McpException("setup: the game made no teen");
                d.FirstName = "Promgoer"; d.LastName = h.Name;
                sFrlMade.Add(d);
                h.Add(d);
                Sim s = d.Instantiate(h.LotHome.EntryPoint());
                if (s == null) throw new McpException("setup: the teen did not appear");
                s.Autonomy.IncrementAutonomyDisabled();
                if (!Sims3.Gameplay.GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(h.LotHome.GetRandomPosition(true, true)), false) || s.LotCurrent != h.LotHome) throw new McpException("setup: the new teen does not stand on the home lot");
            }
            Lot old = null;
            foreach (Lot l in LotManager.AllLots) if (l != h.LotHome && l.IsResidentialLot && !l.IsWorldLot && l.HasValidStreetParking()) { old = l; break; }
            if (old == null) throw new McpException("setup: no other house with street parking");
            sFrlLast = (DateAndTime)last.GetValue(null);
            sFrlPromBefore = inst.GetValue(null);  // set aside, not touched; FrlUndo puts it back
            inst.SetValue(null, null);
            object prom;
            try { PromSituation.Create(); }
            finally { prom = sFrlProm = inst.GetValue(null); if (prom == null) inst.SetValue(null, sFrlPromBefore); }
            if (prom == null) throw new McpException("setup: the town has no place for a prom");
            sFrlRide = (CarpoolManager.CarpoolData)typeof(PromSituation).GetField("mCarpool", kFrlAll).GetValue(prom);
            typeof(CarpoolManager.CarpoolData).GetField("mStartLotId", kFrlAll).SetValue(sFrlRide, old.LotId);
        }

        // Reads EA's own list of scheduled rides, so that it works after a load.
        static string FrlCount()
        {
            int rides = 0, home = 0;
            foreach (CarpoolManager.CarpoolData d in CarpoolManager.sScheduledCarpools)
                if (d.RiderDelegate != null && d.RiderDelegate.Method.DeclaringType == typeof(PromSituation))
                {
                    rides++;
                    if (Household.ActiveHousehold != null && Household.ActiveHousehold.LotHome != null && d.StartLotId == Household.ActiveHousehold.LotHome.LotId) home++;
                }
            return "prom rides ordered " + rides + ", of these from the home of the family " + home;
        }

        // A teen in a household of his own at the school, with EA's recital opportunity for it; for recitalfamily an adult and a toddler too.
        static void FrlFamily(bool family)
        {
            foreach (SchoolRabbitHole s in Sims3.Gameplay.Queries.GetObjects<SchoolRabbitHole>()) if (s != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot) sFrlSchool = s;
            if (sFrlSchool == null) throw new McpException("setup: the town has no school building");
            IDictionary all = (IDictionary)FrlField(typeof(OpportunityManager), "sDictionary").GetValue(null);
            object recital = all[(ulong)OpportunityNames.EP4_Activity_TeenRecital];
            if (recital == null) throw new McpException("setup: no recital (Generations is not installed)");
            Household h = Household.Create();
            h.SetName("Recital");
            foreach (CASAgeGenderFlags age in family ? new CASAgeGenderFlags[] { CASAgeGenderFlags.Teen, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Toddler } : new CASAgeGenderFlags[] { CASAgeGenderFlags.Teen })
            {
                SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                spec.Age = age;
                spec.Gender = CASAgeGenderFlags.Female;
                spec.Normalize();
                SimDescription d = spec.Instantiate();
                sFrlMade.Add(d);
                h.Add(d);
                Sim s = d.Instantiate(sFrlSchool.LotCurrent);
                if (s == null) throw new McpException("setup: the game made no " + age);
                if (age == CASAgeGenderFlags.Teen) sFrlStar = s;
            }
            FrlChance();
        }

        // EA's recital opportunity for the teen. Given again right before the order: the game takes it from a Sim nobody plays within seconds.
        static void FrlChance()
        {
            Opportunity recital = (Opportunity)((IDictionary)FrlField(typeof(OpportunityManager), "sDictionary").GetValue(null))[(ulong)OpportunityNames.EP4_Activity_TeenRecital];
            if (sFrlStar.OpportunityManager == null) typeof(Sim).GetField("mOpportunityManager", kFrlAll).SetValue(sFrlStar, new OpportunityManager(sFrlStar));
            Opportunity o = recital.Clone();
            o.Actor = sFrlStar;
            o.TargetObject = sFrlSchool;
            ((IDictionary)FrlField(typeof(OpportunityManager), "mValues").GetValue(sFrlStar.OpportunityManager))[(ulong)OpportunityCategory.Special] = o;
        }

        static FieldInfo FrlField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kFrlAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException("setup: no field " + name);
        }

        // EA's own order, made as the menu makes it. Only its list of who is called along is read, in the same step: the game takes a test
        // Sim nobody plays away within seconds.
        static void FrlAttend(bool alone)
        {
            if (sFrlStar.HasBeenDestroyed) throw new McpException("setup: the game has taken the test teen away");
            FrlChance();
            Type t = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", kFrlAll);
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFrlAll).GetValue(null);
            sFrlOrder = d.CreateInstance(sFrlSchool, sFrlStar, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<ulong> called = (List<ulong>)FrlField(t, "mFollowerSimDescriptions").GetValue(sFrlOrder);
            if (alone) { sFrlAlone = called.Count == 0; return; }
            if (!called.Contains(sFrlMade[1].SimDescriptionId)) throw new McpException("control: the adult is not called to the recital");
            sFrlSmall = called.Contains(sFrlMade[2].SimDescriptionId);
        }

        static void FrlUndo()
        {
            if (sFrlRide != null)
            {
                FieldInfo inst = typeof(PromSituation).GetField("sInstance", kFrlAll);
                RootSituation prom = inst.GetValue(null) == sFrlProm ? sFrlProm as RootSituation : null;
                CarpoolManager.sScheduledCarpools.Remove(sFrlRide);
                sFrlRide.Dispose();
                if (prom != null) prom.Exit();
                if (sFrlPromBefore != null && inst.GetValue(null) == null) inst.SetValue(null, sFrlPromBefore);
                typeof(PromSituation).GetField("sLastScheduledTime", kFrlAll).SetValue(null, sFrlLast);
            }
            foreach (SimDescription d in sFrlMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Destroy(); }
                if (d.Household != null && d.Household == Household.ActiveHousehold) d.Household.RemoveSimKeepHousehold(d);
                d.Dispose();
            }
            sFrlMade.Clear();
            sFrlProm = sFrlPromBefore = null;
            sFrlRide = null; sFrlStar = null; sFrlSchool = null; sFrlOrder = null; sFrlSmall = sFrlAlone = false; sFrlBase1960 = null;
        }
    }
}
