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
            Dispatcher.Register("tripdeath_trip", FtdRealTrip);
            Dispatcher.Register("tripgravehome_force", delegate (Args a) { return FtdRun(a, 0); });
            Dispatcher.Register("tripwidow_force", delegate (Args a) { return FtdRun(a, 1); });
            Dispatcher.Register("tripdeadjob_force", delegate (Args a) { return FtdRun(a, 2); });
            Dispatcher.Register("peturnplace_force", delegate (Args a) { return FtdRun(a, 3); });
            Dispatcher.Register("peturnhome_force", delegate (Args a) { return FtdRun(a, 4); });
        }

        static readonly string[] kFtdSwitch = { "tripgravehome", "tripwidow", "tripdeadjob", "peturnplace", "peturnhome" };
        static readonly int[] kFtdWould = { 113000, 113003, 113006, 113009, 113012 };
        const BindingFlags kFtdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtdBase;
        static bool sFtdSet;
        const ulong kFtdNobody = 0x7E57000000000002;  // no Sim has this id: "one more traveller", so that not all of them are dead
        delegate void FtdVoid();
        delegate List<SimDescription> FtdBack();
        delegate int FtdPackFn(Household h);
        delegate void FtdLeave(Household h);
        delegate void FtdPlace(Urnstone u, Inventory i, string s, ref Vector3 pos, ref Vector3 fwd);
        static SimDescription sFtdDead, sFtdOther;
        static Urnstone sFtdUrn;
        static bool sFtdBug;
        static string sFtdWhat;
        static ulong sFtdAbroad;
        static bool sFtdHalf;             // the state is neither the one nor the other: no verdict
        static int sFtdAll;
        static bool sFtdFull;             // peturnplace: a place without room was found; both arms use the same one
        static Vector3 sFtdFullAt;
        const int kFtdGrid = 24;          // our number: points asked per side of the map
        static ulong sFtdTripGround, sFtdTripPocket, sFtdTripPet;

        static Delegate FtdFn(Type d, Type t, string m)
        {
            MethodInfo i = t.GetMethod(m, kFtdAll);
            if (i == null) throw new McpException(t.Name + "." + m + " not found");
            return Delegate.CreateDelegate(d, i);  // bind-ok: static methods of EA and of our own mod
        }

        // Urns of this Sim, or all urns (id 0).
        static int FtdUrns(ulong id)
        {
            int n = 0;
            foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (u != null && !u.HasBeenDestroyed && (id == 0 || (u.DeadSimsDescription != null && u.DeadSimsDescription.SimDescriptionId == id))) n++;
            return n;
        }

        // One half of a married couple of NPCs that lives in town (with a career on request).
        static SimDescription FtdCouple(bool career)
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
        static void FtdRecordDead(SimDescription d)
        {
            MiniSimDescription.AddMiniSim(d);
            MiniSimDescription.Find(d.SimDescriptionId).mDeathStyle = SimDescription.DeathType.Drown;
        }

        static void FtdStand(Urnstone u)
        {
            if (u == null) throw new McpException("no urn made");
            Vector3 pos = Sim.ActiveActor.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(u, ref pos, ref fwd)) throw new McpException("no room for the test urn");
            u.SetPosition(pos);
            u.AddToWorld();
        }

        // What EA's import does for an urn that comes home in a pocket: the Sim object goes, the urn is his.
        static void FtdGrave(SimDescription d)
        {
            d.SetDeathStyle(SimDescription.DeathType.Drown, false);
            Urnstone u = Urnstone.CreateGrave(d, false, true);
            FtdStand(u);
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
        }

        static Urnstone FtdPetUrn()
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
        static void FtdTrip(FtdVoid run, List<ulong> travellers, List<ulong> dead)
        {
            FieldInfo f = typeof(GameStates).GetField("sTravelData", kFtdAll);
            object old = f.GetValue(null);
            if (old != null) throw new McpException("a trip is running");
            object t = Activator.CreateInstance(f.FieldType, true);
            FieldInfo state = f.FieldType.GetField("mState", kFtdAll);
            state.SetValue(t, Enum.Parse(state.FieldType, "EndVacation"));
            f.FieldType.GetField("mTravelerIds", kFtdAll).SetValue(t, travellers);
            f.FieldType.GetField("mDeadSims", kFtdAll).SetValue(t, dead);
            f.SetValue(null, t);
            try { run(); }
            finally { f.SetValue(null, null); }
        }

        // EA's last step of the way home, with this Sim (0: nobody) as a traveller who did not come back.
        static void FtdReturn(ulong id, bool allDead)
        {
            List<ulong> t = new List<ulong>(), d = new List<ulong>();
            if (id != 0) { t.Add(id); d.Add(id); }
            if (!allDead) t.Add(kFtdNobody);
            FtdBack back = (FtdBack)FtdFn(typeof(FtdBack), typeof(GameStates), "PostTravelingFixUp");
            FtdTrip(delegate { back(); }, t, d);
        }

        // The step of the fix before the family is packed (the packing itself writes files, so only the step is run).
        static void FtdPack(Household h)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t == null) continue;
                ((FtdPackFn)FtdFn(typeof(FtdPackFn), t, "TrdPackGraves"))(h);
                return;
            }
            throw new McpException("ts3fixes is not loaded");
        }

        // ---- the real trip (repro tripdeath-trip): start at home, kill abroad, count at home ----

        static object FtdRealTrip(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "count");
            Sim me = Sim.ActiveActor;
            if (me == null) throw new McpException("no active Sim");
            if (op == "start")
            {
                sFtdTripGround = 0; sFtdTripPocket = 0;
                Urnstone u = FtdPetUrn();
                if (!me.Inventory.TryToAdd(u)) throw new McpException("the pocket did not take the pet's urn");
                sFtdTripPet = u.DeadSimsDescription.SimDescriptionId;
            }
            else if (op == "kill")
            {
                if (!GameUtils.IsOnVacation()) throw new McpException("not on a trip");
                foreach (Sim s in new List<Sim>(me.Household.AllActors))
                {
                    if (s == me || !s.IsHuman || sFtdTripPocket != 0) continue;
                    SimDescription d = s.SimDescription;
                    Household h = d.Household;
                    d.SetDeathStyle(SimDescription.DeathType.Drown, false);
                    Urnstone u = Urnstone.CreateGrave(d, false, true);
                    FtdStand(u);
                    Urnstone.FinalizeSimDeath(d, h, false);
                    u.GhostCleanup(s, true, false);
                    s.Destroy();
                    if (sFtdTripGround == 0) sFtdTripGround = d.SimDescriptionId;
                    else
                    {
                        u.RemoveFromWorld();
                        if (!me.Inventory.TryToAdd(u)) throw new McpException("the pocket did not take the second urn");
                        sFtdTripPocket = d.SimDescriptionId;
                    }
                }
                if (sFtdTripGround == 0) throw new McpException("nobody but the active Sim is on this trip");
            }
            else if (op != "count") throw new McpException("tripdeath_trip: op start|kill|count");
            r["line"] = "tripdeath " + op + ": urn left on the ground " + FtdState(sFtdTripGround) + "; urn in a pocket " + (sFtdTripPocket == 0 ? "not tested (only two travellers)" : FtdState(sFtdTripPocket))
                + "; pet's urns " + FtdUrns(sFtdTripPet) + (sFtdTripPet != 0 && Urnstone.FindGhostsGrave(sFtdTripPet) != null && me.Inventory.Contains(Urnstone.FindGhostsGrave(sFtdTripPet)) ? " in the pocket" : " not in the pocket") + "; all urns " + FtdUrns(0);
            return r;
        }

        static string FtdState(ulong id)
        {
            SimDescription d = id == 0 ? null : SimDescription.Find(id);
            return "urns " + (id == 0 ? 0 : FtdUrns(id)) + ", " + (d == null ? "no Sim" : "dead " + (d.DeathStyle != SimDescription.DeathType.None) + ", in the family " + (d.Household != null) + ", walks " + (d.CreatedSim != null)
                + ", partner " + (d.Partner != null) + ", job " + (d.CareerManager != null && d.CareerManager.Occupation != null));
        }

        static object FtdRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtdSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtdUndo(); sFtdSet = true; FtdSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtdSet; FtdUndo(); return r; }
            if (!sFtdSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 113014) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtdBase = (int[])c.Clone(); FtdTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFtdBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtdWould[part];
            int would = c[ws] - sFtdBase[ws], fixd = c[ws + 1] - sFtdBase[ws + 1], err = c[ws + 2] - sFtdBase[ws + 2];
            bool bug;
            string detail = FtdRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 || sFtdHalf ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtdSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFtdSwitch[part];
            switch (sw)
            {
                case "tripgravehome":
                {
                    sFtdDead = FtdCouple(false);
                    FtdRecordDead(sFtdDead);
                    sFtdUrn = Urnstone.CreateGrave(SimDescription.DeathType.Drown);
                    FtdStand(sFtdUrn);
                    r["urns"] = FtdUrns(0);
                    break;
                }
                case "tripwidow":
                {
                    sFtdDead = FtdCouple(false);
                    sFtdOther = sFtdDead.Partner;
                    FtdRecordDead(sFtdDead);
                    FtdGrave(sFtdDead);
                    break;
                }
                case "tripdeadjob":
                {
                    sFtdDead = FtdCouple(true);
                    sFtdOther = sFtdDead.Partner;
                    RockBand band = sFtdDead.SkillManager.AddElement(SkillNames.RockBand) as RockBand;
                    if (band == null) throw new McpException("no band skill (Late Night is not installed)");
                    if (sFtdOther.SkillManager.AddElement(SkillNames.RockBand) == null) throw new McpException("no band skill for the spouse");
                    band.AddBandMember(sFtdOther);
                    FtdRecordDead(sFtdDead);
                    FtdGrave(sFtdDead);
                    break;
                }
                case "peturnplace":
                {
                    sFtdUrn = FtdPetUrn();
                    FtdFindFull(sFtdUrn);
                    r["place"] = "no room at " + (int)sFtdFullAt.x + "," + (int)sFtdFullAt.z;
                    if (!Sim.ActiveActor.Inventory.TryToAdd(sFtdUrn)) throw new McpException("the pocket did not take the urn");
                    break;
                }
                case "peturnhome":
                {
                    sFtdUrn = FtdPetUrn();
                    if (!Sim.ActiveActor.Inventory.TryToAdd(sFtdUrn)) throw new McpException("the pocket did not take the urn");
                    break;
                }
            }
        }

        static void FtdTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFtdSwitch[part];
            switch (sw)
            {
                case "tripgravehome":
                {
                    sFtdAbroad = sFtdUrn.DeadSimsDescription.SimDescriptionId;
                    Sim me = Sim.ActiveActor;
                    sFtdAll = FtdUrns(0);
                    FtdTrip(delegate { FtdPack(me.Household); FtdPack(me.Household); }, new List<ulong>(new ulong[] { me.SimDescription.SimDescriptionId, sFtdAbroad }), new List<ulong>());
                    FtdReturn(sFtdDead.SimDescriptionId, true);
                    r["next"] = "op read, in a later tick";
                    break;
                }
                case "tripwidow":
                {
                    FtdReturn(sFtdDead.SimDescriptionId, false);
                    bool partner = sFtdOther.Partner == sFtdDead, married = Relationship.Get(sFtdOther, sFtdDead, true).LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Marry);
                    int n = FtdUrns(sFtdDead.SimDescriptionId);
                    sFtdBug = partner && married;
                    sFtdWhat = "the urn came home, the travellers' grief is over: spouse at home still has the dead as partner " + partner + ", still married " + married + "; urns of the dead " + n;
                    if (partner != married || n != 1) throw new McpException("half done: " + sFtdWhat);
                    break;
                }
                case "tripdeadjob":
                {
                    CareerLocation at = sFtdDead.CareerManager.OccupationAsCareer.CareerLoc;
                    FtdReturn(sFtdDead.SimDescriptionId, false);
                    bool job = sFtdDead.CareerManager.Occupation != null, listed = at.Workers.Contains(sFtdDead);
                    RockBand mine = sFtdDead.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
                    bool band = mine != null && mine.IsBandMember(sFtdDead);
                    int n = FtdUrns(sFtdDead.SimDescriptionId);
                    sFtdBug = job && listed && band;
                    sFtdWhat = "the urn came home: the dead still has his job " + job + ", is on the list of workers " + listed + ", is in the band " + band + "; urns of the dead " + n;
                    if (job != band || job != listed || n != 1) throw new McpException("half done: " + sFtdWhat);
                    break;
                }
                case "peturnplace":
                {
                    Inventory pocket = Sim.ActiveActor.Inventory, family = Sim.ActiveActor.Household.SharedFamilyInventory.Inventory;
                    Vector3 pos = sFtdFullAt, fwd = Vector3.UnitZ;
                    FtdPlace place = (FtdPlace)FtdFn(typeof(FtdPlace), typeof(GameStates), "PlaceUrnstoneAtHome");
                    place(sFtdUrn, pocket, "", ref pos, ref fwd);
                    if (sFtdUrn.InWorld) throw new McpException("EA found room at a place where it found none in setup");
                    bool inFamily = family.Contains(sFtdUrn), inPocket = pocket.Contains(sFtdUrn);
                    int n = FtdUrns(sFtdUrn.DeadSimsDescription.SimDescriptionId);
                    sFtdBug = !inFamily && !inPocket;
                    sFtdWhat = "no room for a pet's urn: on the lot False, in the family inventory " + inFamily + ", in the pocket " + inPocket + "; urns of the pet " + n;
                    if (n != 1 || inPocket) throw new McpException("not one urn: " + sFtdWhat);
                    break;
                }
                case "peturnhome":
                {
                    Household h = Sim.ActiveActor.Household;
                    ((FtdLeave)FtdFn(typeof(FtdLeave), typeof(GameStates), "LeavePetUrnstonesAtHome"))(h);
                    bool put = sFtdUrn.InWorld;
                    FtdReturn(0, false);
                    bool lies = sFtdUrn.InWorld, back = Sim.ActiveActor.Inventory.Contains(sFtdUrn);
                    int n = FtdUrns(sFtdUrn.DeadSimsDescription.SimDescriptionId);
                    sFtdBug = lies && !back;
                    sFtdWhat = "put down by the mailbox at the start " + put + "; after the return: on the lot " + lies + ", in the pocket it came from " + back + "; urns of the pet " + n;
                    if (!put || n != 1 || lies == back) throw new McpException("not as expected: " + sFtdWhat);
                    break;
                }
            }
        }

        static bool FtdNoRoom(Urnstone u, Vector3 at)
        {
            Vector3 fwd = Vector3.UnitZ;
            return !GlobalFunctions.FindGoodLocationNearby(u, ref at, ref fwd);
        }

        // A place on this map for which EA's own search, asked as PlaceUrnstoneAtHome asks it, finds no room for the urn.
        static void FtdFindFull(Urnstone u)
        {
            if (sFtdFull && FtdNoRoom(u, sFtdFullAt)) return;
            sFtdFull = false;
            Rect e = World.GetTerrainExtents();
            for (int i = 0; i <= kFtdGrid; i++)
                for (int k = 0; k <= kFtdGrid; k++)
                {
                    Vector3 at = new Vector3(e.TopLeft.x + (e.BottomRight.x - e.TopLeft.x) * i / kFtdGrid, 0f, e.TopLeft.y + (e.BottomRight.y - e.TopLeft.y) * k / kFtdGrid);
                    at.y = World.GetTerrainHeight(at.x, at.z);
                    if (!FtdNoRoom(u, at)) continue;
                    sFtdFullAt = at; sFtdFull = true;
                    return;
                }
            throw new McpException("no place without room on this map: EA found room at all " + (kFtdGrid + 1) * (kFtdGrid + 1) + " points asked");
        }

        static void FtdReadGrave()
        {
            ulong id = sFtdDead.SimDescriptionId;
            bool pocket = Sim.ActiveActor.Inventory.Contains(sFtdUrn);
            int one = FtdUrns(sFtdAbroad), home = FtdUrns(id), now = FtdUrns(0);
            Urnstone u = Urnstone.FindGhostsGrave(id);
            bool lies = u != null && (u.InWorld || Inventory.ParentInventory(u) != null);
            sFtdBug = !pocket && home == 0;
            sFtdWhat = "urn left lying abroad: urns " + one + ", in a survivor's pocket " + pocket + "; a dead traveller nobody brought home: urns at home " + home + "; all urns before " + sFtdAll + ", after " + now;
            sFtdHalf = one != 1 || (!sFtdBug && (!pocket || home != 1 || !lies || now != sFtdAll + 1 || u.DeadSimsDescription.CreatedSim != null));
            if (sFtdHalf) sFtdWhat = "not one urn each (yet): " + sFtdWhat;
        }

        static string FtdRead(int part, out bool bug)
        {
            sFtdHalf = false;
            if (kFtdSwitch[part] == "tripgravehome") FtdReadGrave();
            bug = sFtdBug;
            return sFtdWhat;
        }

        static void FtdUndo()
        {
            if (sFtdUrn != null && !sFtdUrn.HasBeenDestroyed) sFtdUrn.Destroy();
            sFtdDead = null; sFtdOther = null; sFtdUrn = null; sFtdWhat = null; sFtdBug = false;
            sFtdSet = false; sFtdBase = null;
        }
    }
}
