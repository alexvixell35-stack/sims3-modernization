using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12222 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // One NPC of a married couple is lost in each arm of the first three and undo cannot bring him back (never save after them).
    // An object made in this tick is not in Queries.GetObjects yet: tripgravehome only acts in trigger and counts the urns in read. tripdeath_trip: steps of a real trip.
    public static partial class Handlers
    {
        static void RegisterForceTripDeath()
        {
            Dispatcher.Register("tripdeath_trip", FtdhRealTrip);
            Dispatcher.Register("tripgravehome_force", delegate (Args a) { return FtdhRun(a, 0); });
            Dispatcher.Register("tripwidow_force", delegate (Args a) { return FtdhRun(a, 1); });
            Dispatcher.Register("tripdeadjob_force", delegate (Args a) { return FtdhRun(a, 2); });
            Dispatcher.Register("peturnhome_force", delegate (Args a) { return FtdhRun(a, 4); });
        }

        static readonly string[] kFtdhSwitch = { "tripgravehome", "tripwidow", "tripdeadjob", "peturnplace", "peturnhome" };
        static readonly int[] kFtdhWould = { 113000, 113003, 113006, 113009, 113012 };
        const BindingFlags kFtdhAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtdhBase;
        static bool sFtdhSet;
        const ulong kFtdhNobody = 0x7E57000000000002;  // no Sim has this id: "one more traveller", so that not all of them are dead
        delegate void FtdhVoid();
        delegate List<SimDescription> FtdhBack();
        delegate int FtdhPackFn(Household h);
        delegate void FtdhLeave(Household h);
        static SimDescription sFtdhDead, sFtdhOther;
        static Urnstone sFtdhUrn;
        static bool sFtdhBug;
        static string sFtdhWhat;
        static ulong sFtdhAbroad;
        static bool sFtdhHalf;             // the state is neither the one nor the other: no verdict
        static int sFtdhAll;
        static ulong sFtdhTripGround, sFtdhTripPocket, sFtdhTripPet;

        static Delegate FtdhFn(Type d, Type t, string m)
        {
            MethodInfo i = t.GetMethod(m, kFtdhAll);
            if (i == null) throw new McpException(t.Name + "." + m + " not found");
            return Delegate.CreateDelegate(d, i);  // bind-ok: static methods of EA and of our own mod
        }

        // Urns of this Sim, or all urns (id 0).
        static int FtdhUrns(ulong id)
        {
            int n = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u != null && !u.HasBeenDestroyed && (id == 0 || (u.DeadSimsDescription != null && u.DeadSimsDescription.SimDescriptionId == id))) n++;
            return n;
        }

        // One half of a married couple of NPCs that lives in town (with a career on request).
        static SimDescription FtdhCouple(bool career)
        {
            foreach (Household h in Household.GetHouseholdsLivingInWorld())
            {
                if (h.IsActive || h.IsSpecialHousehold || h.LotHome == null) continue;
                foreach (SimDescription d in h.AllSimDescriptions)
                    if (d.IsHuman && d.YoungAdultOrAbove && d.CreatedSim != null && d.DeathStyle == SimDescription.DeathType.None && d.Partner != null && d.Partner.Household == h && d.Partner.CreatedSim != null
                        && !d.IsPregnant && !d.Partner.IsPregnant && Relationship.Get(d, d.Partner, true).LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Marry)
                        && (!career || (d.CareerManager != null && d.CareerManager.OccupationAsCareer != null && d.CareerManager.OccupationAsCareer.CareerLoc != null)))
                        return d;
            }
            throw new McpException("no married NPC couple in town" + (career ? " with a job" : ""));
        }

        // The travel record says dead, as it does after a death abroad.
        static void FtdhRecordDead(SimDescription d)
        {
            MiniSimDescription.AddMiniSim(d);
            MiniSimDescription.Find(d.SimDescriptionId).mDeathStyle = SimDescription.DeathType.Drown;
        }

        static void FtdhStand(Urnstone u)
        {
            if (u == null) throw new McpException("no urn made");
            Vector3 pos = Sim.ActiveActor.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(u, ref pos, ref fwd)) throw new McpException("no room for the test urn");
            u.SetPosition(pos);
            u.AddToWorld();
        }

        // What EA's import does for an urn that comes home in a pocket: the Sim object goes, the urn is his.
        static void FtdhGrave(SimDescription d)
        {
            d.SetDeathStyle(SimDescription.DeathType.Drown, false);
            Urnstone u = Urnstone.CreateGrave(d, false, true);
            FtdhStand(u);
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
        }

        static Urnstone FtdhPetUrn()
        {
            SimDescription p = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Cat);
            if (p == null) throw new McpException("no test pet (Pets is not installed)");
            p.FirstName = "Test";
            p.SetDeathStyle(SimDescription.DeathType.PetOldAgeGood, false);
            Urnstone u = Urnstone.CreateGrave(p, false, true);
            if (u == null) throw new McpException("no urn made");
            u.RemoveFromWorld();
            return u;
        }

        // Runs with the travel data of a trip that is ending.
        static void FtdhTrip(FtdhVoid run, List<ulong> travellers, List<ulong> dead)
        {
            FieldInfo f = typeof(GameStates).GetField("sTravelData", kFtdhAll);
            object old = f.GetValue(null);
            if (old != null) throw new McpException("a trip is running");
            object t = Activator.CreateInstance(f.FieldType, true);
            FieldInfo state = f.FieldType.GetField("mState", kFtdhAll);
            state.SetValue(t, Enum.Parse(state.FieldType, "EndVacation"));
            f.FieldType.GetField("mTravelerIds", kFtdhAll).SetValue(t, travellers);
            f.FieldType.GetField("mDeadSims", kFtdhAll).SetValue(t, dead);
            f.SetValue(null, t);
            try { run(); }
            finally { f.SetValue(null, null); }
        }

        // EA's last step of the way home, with this Sim (0: nobody) as a traveller who did not come back.
        static void FtdhReturn(ulong id, bool allDead)
        {
            List<ulong> t = new List<ulong>(), d = new List<ulong>();
            if (id != 0) { t.Add(id); d.Add(id); }
            if (!allDead) t.Add(kFtdhNobody);
            FtdhBack back = (FtdhBack)FtdhFn(typeof(FtdhBack), typeof(GameStates), "PostTravelingFixUp");
            FtdhTrip(delegate { back(); }, t, d);
        }

        // The step of the fix before the family is packed (the packing itself writes files, so only the step is run).
        static void FtdhPack(Household h)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                ((FtdhPackFn)FtdhFn(typeof(FtdhPackFn), t, "TrdPackGraves"))(h);
                return;
            }
            throw new McpException("ts3fixes is not loaded");
        }

        delegate void FtdhBondFn(SimDescription d);

        // The step of the fix after EA's last step of the way home, for one dead Sim.
        static void FtdhEndBond(SimDescription d)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                ((FtdhBondFn)FtdhFn(typeof(FtdhBondFn), t, "TrdEndBond"))(d);
                return;
            }
            throw new McpException("ts3fixes is not loaded");
        }

        // ---- the real trip (repro tripdeath-trip): start at home, kill abroad, count at home ----

        static object FtdhRealTrip(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "count");
            Sim me = Sim.ActiveActor;
            if (me == null) throw new McpException("no active Sim");
            if (op == "start")
            {
                sFtdhTripGround = 0; sFtdhTripPocket = 0;
                Urnstone u = FtdhPetUrn();
                if (!me.Inventory.TryToAdd(u)) throw new McpException("the pocket did not take the pet's urn");
                sFtdhTripPet = u.DeadSimsDescription.SimDescriptionId;
            }
            else if (op == "kill")
            {
                if (!GameUtils.IsOnVacation()) throw new McpException("not on a trip");
                foreach (Sim s in new List<Sim>(me.Household.AllActors))
                {
                    if (s == me || !s.IsHuman || sFtdhTripPocket != 0) continue;
                    SimDescription d = s.SimDescription;
                    Household h = d.Household;
                    d.SetDeathStyle(SimDescription.DeathType.Drown, false);
                    Urnstone u = Urnstone.CreateGrave(d, false, true);
                    FtdhStand(u);
                    Urnstone.FinalizeSimDeath(d, h, false);
                    u.GhostCleanup(s, true, false);
                    s.Destroy();
                    if (sFtdhTripGround == 0) sFtdhTripGround = d.SimDescriptionId;
                    else
                    {
                        u.RemoveFromWorld();
                        if (!me.Inventory.TryToAdd(u)) throw new McpException("the pocket did not take the second urn");
                        sFtdhTripPocket = d.SimDescriptionId;
                    }
                }
                if (sFtdhTripGround == 0) throw new McpException("nobody but the active Sim is on this trip");
            }
            else if (op != "count") throw new McpException("tripdeath_trip: op start|kill|count");
            r["line"] = "tripdeath " + op + ": urn left on the ground " + FtdhState(sFtdhTripGround) + "; urn in a pocket " + (sFtdhTripPocket == 0 ? "not tested (only two travellers)" : FtdhState(sFtdhTripPocket))
                + "; pet's urns " + FtdhUrns(sFtdhTripPet) + (sFtdhTripPet != 0 && Urnstone.FindGhostsGrave(sFtdhTripPet) != null && me.Inventory.Contains(Urnstone.FindGhostsGrave(sFtdhTripPet)) ? " in the pocket" : " not in the pocket") + "; all urns " + FtdhUrns(0);
            return r;
        }

        static string FtdhState(ulong id)
        {
            SimDescription d = id == 0 ? null : SimDescription.Find(id);
            return "urns " + (id == 0 ? 0 : FtdhUrns(id)) + ", " + (d == null ? "no Sim" : "dead " + (d.DeathStyle != SimDescription.DeathType.None) + ", in the family " + (d.Household != null) + ", walks " + (d.CreatedSim != null)
                + ", partner " + (d.Partner != null) + ", job " + (d.CareerManager != null && d.CareerManager.Occupation != null));
        }

        static object FtdhRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtdhSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtdhUndo(); sFtdhSet = true; FtdhSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtdhSet; FtdhUndo(); return r; }
            if (!sFtdhSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtdhBase = (int[])c.Clone(); FtdhTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtdhBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtdhWould[part];
            int would = c[ws] - sFtdhBase[ws], fixd = c[ws + 1] - sFtdhBase[ws + 1], err = c[ws + 2] - sFtdhBase[ws + 2];
            bool bug;
            string detail = FtdhRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 || sFtdhHalf ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtdhSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtdhSwitch[part];
            switch (sw)
            {
                case "tripgravehome":
                {
                    sFtdhDead = FtdhCouple(false);
                    FtdhRecordDead(sFtdhDead);
                    sFtdhUrn = Urnstone.CreateGrave(SimDescription.DeathType.Drown);
                    FtdhStand(sFtdhUrn);
                    r["urns"] = FtdhUrns(0);
                    break;
                }
                case "tripwidow":
                {
                    sFtdhDead = FtdhCouple(false);
                    sFtdhOther = sFtdhDead.Partner;
                    FtdhRecordDead(sFtdhDead);
                    FtdhGrave(sFtdhDead);
                    break;
                }
                case "tripdeadjob":
                {
                    sFtdhDead = FtdhCouple(true);
                    sFtdhOther = sFtdhDead.Partner;
                    RockBand band = sFtdhDead.SkillManager.AddElement(SkillNames.RockBand) as RockBand;
                    if (band == null) throw new McpException("no band skill (Late Night is not installed)");
                    if (sFtdhOther.SkillManager.AddElement(SkillNames.RockBand) == null) throw new McpException("no band skill for the spouse");
                    band.AddBandMember(sFtdhOther);
                    FtdhRecordDead(sFtdhDead);
                    FtdhGrave(sFtdhDead);
                    break;
                }
                case "peturnhome":
                {
                    sFtdhUrn = FtdhPetUrn();
                    if (!Sim.ActiveActor.Inventory.TryToAdd(sFtdhUrn)) throw new McpException("the pocket did not take the urn");
                    break;
                }
            }
        }

        static void FtdhTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtdhSwitch[part];
            switch (sw)
            {
                case "tripgravehome":
                {
                    sFtdhAbroad = sFtdhUrn.DeadSimsDescription.SimDescriptionId;
                    Sim me = Sim.ActiveActor;
                    sFtdhAll = FtdhUrns(0);
                    FtdhTrip(delegate { FtdhPack(me.Household); FtdhPack(me.Household); }, new List<ulong>(new ulong[] { me.SimDescription.SimDescriptionId, sFtdhAbroad }), new List<ulong>());
                    FtdhReturn(sFtdhDead.SimDescriptionId, true);
                    r["next"] = "op read, in a later tick";
                    break;
                }
                case "tripwidow":
                {
                    // simler90's core ends the marriage in EA's last step itself (docs/12222). So the spouse stays as EA's own body leaves
                    // him without grief, and only our step after it is called.
                    FtdhEndBond(sFtdhDead);
                    bool partner = sFtdhOther.Partner == sFtdhDead, married = Relationship.Get(sFtdhOther, sFtdhDead, true).LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Marry);
                    int n = FtdhUrns(sFtdhDead.SimDescriptionId);
                    sFtdhBug = partner && married;
                    sFtdhWhat = "SIMULATED, a couple as EA leaves it when the urn came home and the travellers' grief is over: spouse at home still has the dead as partner " + partner + ", still married " + married + "; urns of the dead " + n;
                    if (partner != married || n != 1) throw new McpException("half done: " + sFtdhWhat);
                    break;
                }
                case "tripdeadjob":
                {
                    CareerLocation at = sFtdhDead.CareerManager.OccupationAsCareer.CareerLoc;
                    FtdhReturn(sFtdhDead.SimDescriptionId, false);
                    bool job = sFtdhDead.CareerManager.Occupation != null, listed = at.Workers.Contains(sFtdhDead);
                    RockBand mine = sFtdhDead.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
                    bool band = mine != null && mine.IsBandMember(sFtdhDead);
                    int n = FtdhUrns(sFtdhDead.SimDescriptionId);
                    sFtdhBug = job && listed && band;
                    sFtdhWhat = "the urn came home: the dead still has his job " + job + ", is on the list of workers " + listed + ", is in the band " + band + "; urns of the dead " + n;
                    if (job != band || job != listed || n != 1) throw new McpException("half done: " + sFtdhWhat);
                    break;
                }
                case "peturnhome":
                {
                    Household h = Sim.ActiveActor.Household;
                    ((FtdhLeave)FtdhFn(typeof(FtdhLeave), typeof(GameStates), "LeavePetUrnstonesAtHome"))(h);
                    bool put = sFtdhUrn.InWorld;
                    FtdhReturn(0, false);
                    bool lies = sFtdhUrn.InWorld, back = Sim.ActiveActor.Inventory.Contains(sFtdhUrn);
                    int n = FtdhUrns(sFtdhUrn.DeadSimsDescription.SimDescriptionId);
                    sFtdhBug = lies && !back;
                    sFtdhWhat = "put down by the mailbox at the start " + put + "; after the return: on the lot " + lies + ", in the pocket it came from " + back + "; urns of the pet " + n;
                    if (!put || n != 1 || lies == back) throw new McpException("not as expected: " + sFtdhWhat);
                    break;
                }
            }
        }

        static void FtdhReadGrave()
        {
            ulong id = sFtdhDead.SimDescriptionId;
            bool pocket = Sim.ActiveActor.Inventory.Contains(sFtdhUrn);
            int one = FtdhUrns(sFtdhAbroad), home = FtdhUrns(id), now = FtdhUrns(0);
            Urnstone u = Urnstone.FindGhostsGrave(id);
            bool lies = u != null && (u.InWorld || Inventory.ParentInventory(u) != null);
            sFtdhBug = !pocket && home == 0;
            sFtdhWhat = "urn left lying abroad: urns " + one + ", in a survivor's pocket " + pocket + "; a dead traveller nobody brought home: urns at home " + home + "; all urns before " + sFtdhAll + ", after " + now;
            sFtdhHalf = one != 1 || (!sFtdhBug && (!pocket || home != 1 || !lies || now != sFtdhAll + 1 || u.DeadSimsDescription.CreatedSim != null));
            if (sFtdhHalf) sFtdhWhat = "not one urn each (yet): " + sFtdhWhat;
        }

        static string FtdhRead(int part, out bool bug)
        {
            sFtdhHalf = false;
            if (kFtdhSwitch[part] == "tripgravehome") FtdhReadGrave();
            bug = sFtdhBug;
            return sFtdhWhat;
        }

        static void FtdhUndo()
        {
            if (sFtdhUrn != null && !sFtdhUrn.HasBeenDestroyed) sFtdhUrn.Destroy();
            sFtdhDead = null; sFtdhOther = null; sFtdhUrn = null; sFtdhWhat = null; sFtdhBug = false;
            sFtdhSet = false; sFtdhBase = null;
        }
    }
}
