using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness check of WildPets.cs (docs/12777). "make" makes animals and things of its own, "force" calls the game's own step, "clean" takes all away.
    // Stand-ins: no walk of the stray to the gnome, no genie, no old age; the question whether to take the pet gets a No because the game's windows are off for that
    // call; for the two checks of a full group the group holds our own animal only and its limit is one or two, for the length of the call.
    public static partial class Fixes
    {
        delegate void WptStep();
        delegate void WptDone(Sim sim, float x);
        delegate void WptKill(SimDescription target, SimDescription.DeathType style);
        delegate string WptSay();

        const string kWptName = "Wptwild";
        static readonly List<SimDescription> sWptMade = new List<SimDescription>();
        static readonly List<ulong> sWptNumbers = new List<ulong>();  // of the same animals, also when the step has disposed them
        static readonly List<Role> sWptRoles = new List<Role>();
        static Household sWptFamily;
        static StrayCatGnome sWptGnome;
        static string sWptSaid = "", sWptAsked = "", sWptCleanKey;
        static bool sWptBusy;
        static int sWptThere, sWptElse, sWptSeen, sWptFar, sWptNone;

        static SimDescription WptNamed(SimDescription d, string first)
        {
            d.FirstName = first;
            d.LastName = kWptName;
            sWptMade.Add(d);
            sWptNumbers.Add(d.SimDescriptionId);
            return d;
        }

        // An animal of nobody, as the game keeps strays, herds and deer; it is in no group's list.
        static SimDescription WptWild(SimDescription d, string first)
        {
            WptNamed(d, first);
            Household.PetHousehold.AddSilent(d);
            d.OnHouseholdChanged(Household.PetHousehold, false);
            return d;
        }

        static SimDescription WptPet(CASAgeGenderFlags species) { return GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species); }

        static Sim WptBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static bool WptPut(GameObject o, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int i = 0; i < 9; i++)
            {
                Vector3 near = i == 0 ? lot.EntryPoint() : lot.Corners[(i - 1) % 4], fwd = Vector3.UnitZ;
                float part = i == 0 ? 0.2f : i < 5 ? 0.5f : 0.8f;
                float x = near.x + (mid.x - near.x) * part, z = near.z + (mid.z - near.z) * part;
                Vector3 pos = new Vector3(x, World.GetTerrainHeight(x, z), z);
                if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot || !World.IsPositionOutside(pos)) continue;
                o.SetPosition(pos);
                o.SetForward(fwd);
                if (LotManager.GetLotAtPoint(o.Position) == lot) return true;
            }
            return false;
        }

        static string WptVerdict(string sw, bool sound, bool broken, bool good)
        {
            return "; verdict: " + (!sound ? "SETUP" : good ? ShortcutOn(sw) ? "FIXED" : "NOBUG" : broken ? "BROKEN" : "WRONG");
        }

        static Lot WptHomeLot() { return Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome; }

        // ---- gnomeclock ----------------------------------------------------------------------------------------------------
        static string WptGnomeMake()
        {
            Lot home = WptHomeLot();
            if (home == null) return "the played family has no home; ready False";
            sWptGnome = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x000000000098AA62ul, 0x319E4F1Du, 0x48000000u)) as StrayCatGnome;  // the stray cat gnome of Pets
            if (sWptGnome == null) return "the product of the stray cat gnome made nothing (Pets installed?); ready False";
            sWptGnome.AddToWorld();
            bool put = WptPut(sWptGnome, home);
            sWptGnome.AllowStrays = false;
            Sim cat = WptBorn(WptWild(WptPet(CASAgeGenderFlags.Cat), "Minka"), home.EntryPoint()), dog = WptBorn(WptWild(WptPet(CASAgeGenderFlags.Dog), "Bello"), home.EntryPoint());
            return "cat gnome on the home lot " + put + ", cat " + (cat != null) + ", dog " + (dog != null) + "; ready " + (put && cat != null && dog != null);
        }

        static int WptHours() { return (int)Math.Round(SimClock.ElapsedTime(TimeUnit.Hours, StrayPets.sLastActiveHouseholdVisit)); }

        static int WptArrive(Sim animal, Lot home, Type order)
        {
            InteractionDefinition def = order.GetField("Singleton", kStaticAll).GetValue(null) as InteractionDefinition;
            InteractionInstance ia = def.CreateInstance(home, animal, new InteractionPriority(InteractionPriorityLevel.High), true, false);
            StrayPets.sLastActiveHouseholdVisit = new DateAndTime(SimClock.CurrentTicks - SimClock.ConvertToTicks(100f, TimeUnit.Hours));
            ((WptDone)Bind(typeof(WptDone), ia, WptOf(order, "OnGoToLotSuccess", typeof(Sim), typeof(float))))(animal, 0f);
            int hours = WptHours();
            animal.InteractionQueue.CancelAllInteractions();
            return hours;
        }

        static string WptGnomeForce()
        {
            Lot home = WptHomeLot();
            Sim cat = sWptMade.Count > 1 ? sWptMade[0].CreatedSim : null, dog = sWptMade.Count > 1 ? sWptMade[1].CreatedSim : null;
            Type order = typeof(Urnstone).Assembly.GetType("Sims3.Gameplay.PetSystems.StrayGoToLot");
            if (home == null || cat == null || dog == null || order == null) return "home " + (home != null) + ", cat " + (cat != null) + ", dog " + (dog != null) + ", order " + (order != null) + "; verdict: SETUP";
            StrayCatGnome[] cats = home.GetObjects<StrayCatGnome>();
            StrayDogGnome[] dogs = home.GetObjects<StrayDogGnome>();
            foreach (StrayDogGnome g in dogs) if (!g.AllowStrays) return "a dog gnome of the family forbids dogs, no control; verdict: SETUP";
            bool gnome = cats.Length > 0 && !cats[0].AllowStrays;
            DateAndTime was = StrayPets.sLastActiveHouseholdVisit;
            int away, stays, limit = Convert.ToInt32(typeof(StrayPets).GetField("kActiveHouseholdMaxTimeBetweenVisists", kStaticAll).GetValue(null));
            try { away = WptArrive(cat, home, order); stays = WptArrive(dog, home, order); }
            finally { StrayPets.sLastActiveHouseholdVisit = was; }
            return "the first cat gnome of the home forbids strays " + gnome + "; last visit 100 h ago, limit " + limit + " h; after a dog that may stay " + stays + " h, after a cat the gnome sends away " + away
                + " h; the next look sends one home again " + (away >= limit) + WptVerdict("gnomeclock", gnome && stays == 0 && limit <= 100, away == 100, away == 0);
        }

        // ---- wildstart -----------------------------------------------------------------------------------------------------
        static Deer WptDeer(string first)
        {
            SimDescription d = WptWild(new DeerCreator().CreatePet(), first);
            Deer role = new Deer(RoleData.GetDataForCurrentWorld(Role.RoleType.Deer, true), d, null);
            sWptRoles.Add(role);
            ((WptStep)Bind(typeof(WptStep), role, WptOf(typeof(Role), "RemoveAlarms")))();  // else its role begins or ends by itself when the hour comes during the check
            return role;
        }

        static void WptStart(Deer role) { ((WptStep)Bind(typeof(WptStep), role, WptOf(typeof(Deer), "StartRole")))(); }

        static void WptOneStart(int i)
        {
            Deer role = WptDeer("Start" + i);
            int done = PatchCounters()[kWptStart + 1], seen = PatchCounters()[kWptStart + 3];
            ulong herd = Deer.sDesiredFulFillingLotId;
            Deer.sDesiredFulFillingLotId = 0uL;  // deerherd would give every round the lot of the real deer that are out
            try { WptStart(role); }
            finally { Deer.sDesiredFulFillingLotId = herd; }
            Sim s = role.SimInRole;
            Lot goal = role.FulFillingLot;
            if (s == null || goal == null) { sWptNone++; DiagLine("wildstart round " + i + ": Sim " + (s != null) + ", lot " + (goal != null)); return; }
            s.Autonomy.IncrementAutonomyDisabled();
            float far = (s.Position - goal.EntryPoint()).Length();
            string why = "";
            if (far < 80f) sWptThere++;  // the game looks for a place on the street within 30 m of the entry first
            else if (PatchCounters()[kWptStart + 3] > seen) { sWptSeen++; why = ", left to the game: the lot is in view or unfit"; }
            else if (PatchCounters()[kWptStart + 1] > done && !WptStreetNear(goal)) { sWptFar++; why = ", made by the fix; no place on the street out of view within 30 m of the entry, so the game's wider search chose it"; }
            else { sWptElse++; if (ShortcutOn("wildstart")) why = ", made by the fix " + (PatchCounters()[kWptStart + 1] > done) + ", no reason found"; }
            DiagLine("wildstart round " + i + ": made on " + (s.LotCurrent == null ? "no lot" : s.LotCurrent.IsWorldLot ? "the street" : s.LotCurrent.Name) + ", going to " + goal.Name + ", " + (int)far + " m from its entry, active " + role.IsActive + why);
        }

        // The first search of Service.GetPositionInRandomLot. When it finds nothing the game takes a street within 200 m, for strays and wild horses too.
        static bool WptStreetNear(Lot lot)
        {
            Vector3[] at;
            Quaternion[] turn;
            return World.FindPlaceOnRoadOffScreen(null, lot.EntryPoint(), FindPlaceOnRoadOption.FootpathOrSidewalk, 30f, out at, out turn) && at != null && at.Length > 0;
        }

        static string WptStartForce()
        {
            if (Household.PetHousehold == null) return "no Pets in this game; verdict: SETUP";
            sWptThere = sWptElse = sWptSeen = sWptFar = sWptNone = 0;
            ulong was = Deer.sDesiredFulFillingLotId;
            try { for (int i = 0; i < 12 && sWptThere + sWptElse < 3; i++) WptOneStart(i); }
            finally { Deer.sDesiredFulFillingLotId = was; }
            string line = "deer that began: beside the lot they were going to " + sWptThere + ", elsewhere in town " + sWptElse;
            line += "; not judged: lot in view or unfit " + sWptSeen + ", no street near the entry " + sWptFar + ", no animal or lot " + sWptNone;
            return line + WptVerdict("wildstart", sWptThere + sWptElse > 0, sWptElse > 0, sWptThere > 0 && sWptElse == 0);
        }

        // ---- deerherd ------------------------------------------------------------------------------------------------------
        // An order that waits in the queue is no CurrentInteraction yet: in the first run the walk to the first lot began a moment after such a look.
        static bool WptIdle(Role r)
        {
            Sim s = r.SimInRole;
            return s != null && !s.IsRouting && s.CurrentInteraction == null && s.InteractionQueue.GetHeadInteraction() == null;
        }

        static bool WptOn(Role r, ulong lot) { return lot == 0uL || (r.SimInRole != null && r.SimInRole.LotCurrent != null && r.SimInRole.LotCurrent.LotId == lot); }

        // Takes back the orders of both deer until they stand, on the lots a and b when these are given: a walk ends a moment after it is cancelled, and the game notes the lot of a Sim a moment later.
        static bool WptRest(ulong a, ulong b)
        {
            for (int i = 0; i < 400; i++)
            {
                if (WptIdle(sWptRoles[0]) && WptIdle(sWptRoles[1]) && WptOn(sWptRoles[0], a) && WptOn(sWptRoles[1], b)) return true;
                for (int k = 0; k < 2; k++) if (sWptRoles[k].SimInRole != null) sWptRoles[k].SimInRole.InteractionQueue.CancelAllInteractions();
                Simulator.Sleep(5u);
            }
            return false;
        }

        static string WptDoes(Role r)
        {
            Sim s = r.SimInRole;
            if (s == null) return "a deer without a body, in its role " + r.IsActive;
            List<InteractionInstance> orders = new List<InteractionInstance>(s.InteractionQueue.InteractionList);
            return s.FirstName + " in its role " + r.IsActive + ", walking " + s.IsRouting + ", orders " + orders.Count + (orders.Count > 0 ? " (" + orders[0].GetType().Name + ")" : "") + ", on " + (s.LotCurrent == null ? "no lot" : s.LotCurrent.IsWorldLot ? "the street" : s.LotCurrent.Name);
        }

        static string WptNoRest(string what) { return what + ": " + WptDoes(sWptRoles[0]) + "; " + WptDoes(sWptRoles[1]) + "; verdict: SETUP"; }

        static void WptGive(Deer role, Lot lot)
        {
            role.UpdateFulfillingLot(lot.LotId);
            sWptStay.SetValue(role, 100000f);
        }

        // The first two plain community lots both deer may go to and can stand on.
        static ulong sWptX, sWptY;

        static bool WptTwoLots()
        {
            Deer a = sWptRoles[0] as Deer, b = sWptRoles[1] as Deer;
            Lot x = null;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || l.LotType == LotType.Tutorial || l == LotManager.ActiveLot || l.IsHouseboatLot() || l.IsPortLot() || l.IsDivingLot) continue;
                if (((WptScore)Bind(typeof(WptScore), a, WptOf(typeof(Deer), "ScoreLot", typeof(Lot))))(l) <= 0f || ((WptScore)Bind(typeof(WptScore), b, WptOf(typeof(Deer), "ScoreLot", typeof(Lot))))(l) <= 0f) continue;
                if (!WptPut((x == null ? a : b).SimInRole, l)) continue;
                if (x == null) { x = l; sWptX = l.LotId; }
                else { sWptY = l.LotId; return true; }
            }
            return false;
        }

        static string WptHerdForce()
        {
            if (Household.PetHousehold == null) return "no Pets in this game; verdict: SETUP";
            ulong was = Deer.sDesiredFulFillingLotId;
            bool still = false;
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    WptStart(WptDeer(i == 0 ? "Grazer" : "Walker"));
                    if (sWptRoles[i].SimInRole != null) sWptRoles[i].SimInRole.Autonomy.IncrementAutonomyDisabled();
                }
                still = WptRest(0uL, 0uL);
            }
            finally { Deer.sDesiredFulFillingLotId = was; }
            if (!still) return WptNoRest("the deer do not stand still");
            if (!WptTwoLots()) return "no two community lots for the deer; verdict: SETUP";
            if (!WptRest(sWptX, sWptY)) return WptNoRest("the deer do not stand still on their two lots");
            return WptHerdAlone();
        }

        // For the looks the two are the town's only deer in the list of their kind: a deer that is in no group would be sent home (straycap). Nothing sleeps in here.
        static string WptHerdAlone()
        {
            PetPool pool = null;
            List<Role> real = new List<Role>(RoleManager.GetRolesOfType(Role.RoleType.Deer));
            foreach (Role r in real) RoleManager.sRoleManager.RemoveRole(r);
            try
            {
                pool = WptLend(PetPoolType.NPCDeer, sWptMade[0], 3);
                if (pool == null) return "no group of deer in this town; verdict: SETUP";
                pool.SimDescriptionIds.Add(sWptMade[1].SimDescriptionId);
                foreach (Role r in sWptRoles) RoleManager.sRoleManager.AddRole(r);
                return WptHerdLooks(sWptRoles[0] as Deer, sWptRoles[1] as Deer);
            }
            finally
            {
                foreach (Role r in sWptRoles) RoleManager.sRoleManager.RemoveRole(r);
                foreach (Role r in real) RoleManager.sRoleManager.AddRole(r);
                WptGiveBack(PetPoolType.NPCDeer, pool);
            }
        }

        static readonly FieldInfo sWptShooed = typeof(NPCAnimal).GetField("mLotsShooedFrom", kInstAll);

        static string WptHerdLooks(Deer a, Deer b)
        {
            Lot x = LotManager.GetLot(sWptX), y = LotManager.GetLot(sWptY);
            if (!WptIdle(a) || !WptIdle(b) || !a.IsActive || !b.IsActive || a.SimInRole.LotCurrent != x || b.SimInRole.LotCurrent != y) return WptNoRest("the deer do not stand still in their role on " + x.Name + " and " + y.Name);
            a.SimInRole.ClearExitReasons();  // a failed walk from before would send the deer on when the looks take its orders back
            b.SimInRole.ClearExitReasons();
            ulong was = Deer.sDesiredFulFillingLotId;
            int came = 0, stayed = 0, moved = 0, kept = 0;
            try
            {
                for (int i = 0; i < 10; i++)
                {
                    WptGive(a, x);
                    WptGive(b, y);
                    Deer.sDesiredFulFillingLotId = x.LotId;
                    b.SimulateRole(30f);
                    if (b.FulFillingLot == x) came++;
                    a.SimulateRole(30f);
                    if (a.FulFillingLot == x) stayed++;
                    a.SimInRole.InteractionQueue.CancelAllInteractions();
                    b.SimInRole.InteractionQueue.CancelAllInteractions();
                }
                for (int i = 0; i < 10; i++)  // parks and fishing spots take most draws, so the game can draw the same lot twice by chance
                {
                    WptGive(a, x);
                    sWptShooed.SetValue(a, null);
                    Deer.sDesiredFulFillingLotId = x.LotId;
                    a.OnShooed(x);
                    a.SimInRole.InteractionQueue.CancelAllInteractions();
                    Lot first = a.FulFillingLot;
                    sWptStay.SetValue(a, 100000f);
                    if (first != null && first != x) moved++;
                    a.SimulateRole(30f);
                    if (a.FulFillingLot == first) kept++;
                    a.SimInRole.InteractionQueue.CancelAllInteractions();
                }
            }
            finally { Deer.sDesiredFulFillingLotId = was; }
            return "10 looks: the deer away from the herd went to it " + came + ", the grazing deer stayed " + stayed + "; shooed away 10 times it got another lot " + moved + " and kept it at the next look " + kept
                + WptVerdict("deerherd", moved == 10, came < 10 && stayed < 10 && kept < 10, came == 10 && stayed == 10 && kept == 10);
        }

        // ---- a group of our own for the length of a call -------------------------------------------------------------------
        static List<ulong> sWptIds;
        static int[] sWptLimits;

        static int[] WptRange(PetPoolConfig cfg, string name) { return (int[])typeof(PetPoolConfig).GetField(name, kInstAll).GetValue(cfg); }

        static PetPool WptLend(PetPoolType type, SimDescription only, int max)
        {
            PetPool pool;
            PetPoolManager.AddPet(type, null);  // makes the group when the town has none yet, adds nothing
            PetPoolConfig cfg = PetPoolManager.GetPetPoolConfig(type);
            if (cfg == null || !PetPoolManager.TryGetPetPool(type, out pool)) return null;
            int[] a = WptRange(cfg, "mEP5Range"), b = WptRange(cfg, "mOtherWorldRange");
            sWptLimits = new int[] { a[0], a[1], a[2], b[0], b[1], b[2] };
            sWptIds = pool.SimDescriptionIds;
            List<ulong> ids = new List<ulong>();
            ids.Add(only.SimDescriptionId);
            sPpgIds.SetValue(pool, ids);
            for (int i = 1; i < 3; i++) a[i] = b[i] = max;
            return pool;
        }

        static void WptGiveBack(PetPoolType type, PetPool pool)
        {
            if (pool == null) return;
            sPpgIds.SetValue(pool, sWptIds);
            int[] a = WptRange(PetPoolManager.GetPetPoolConfig(type), "mEP5Range"), b = WptRange(PetPoolManager.GetPetPoolConfig(type), "mOtherWorldRange");
            for (int i = 0; i < 3; i++) { a[i] = sWptLimits[i]; b[i] = sWptLimits[3 + i]; }
            sWptIds = null;
        }

        // ---- petbackhome -----------------------------------------------------------------------------------------------------
        static string WptBackMake()
        {
            Lot home = WptHomeLot();
            if (home == null) return "the played family has no home; ready False";
            sWptFamily = Household.Create();
            sWptFamily.Name = kWptName;
            sWptFamily.Add(WptNamed(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Berta"));
            sWptFamily.Add(WptNamed(WptPet(CASAgeGenderFlags.Dog), "Rex"));
            sWptFamily.Add(WptNamed(WptPet(CASAgeGenderFlags.Dog), "Lonely"));
            WptWild(WptPet(CASAgeGenderFlags.Dog), "Stray");
            Sim a = WptBorn(sWptMade[1], home.EntryPoint()), b = WptBorn(sWptMade[2], home.EntryPoint());
            return "two dogs of a neighbour " + (a != null && b != null) + "; ready " + (a != null && b != null);
        }

        static string WptWhere(SimDescription d)
        {
            return d.Household == null ? "nobody" : d.Household == sWptFamily ? "its family" : d.Household.IsPetHousehold ? "the strays" : d.Household == Household.ActiveHousehold ? "the played family" : "others";
        }

        static void WptRevive(SimDescription d, bool familyGone)
        {
            d.SetDeathStyle(SimDescription.DeathType.PetOldAgeGood, false);
            Urnstone grave = Urnstone.CreateGrave(d, false, true);
            grave.SetPosition(d.CreatedSim.Position);
            if (familyGone) grave.mOriginalHouseholdId = 0uL;
            bool windows = ModalDialog.EnableModalDialogs;
            ModalDialog.EnableModalDialogs = false;  // the question of the game gets a No
            try { grave.GhostToSim(d.CreatedSim, true, true); }
            finally { ModalDialog.EnableModalDialogs = windows; }
            d.CreatedSim.InteractionQueue.CancelAllInteractions();  // as the wish of the genie does
        }

        static bool WptLeaves(Sim dog)
        {
            foreach (InteractionInstance ia in dog.InteractionQueue.InteractionList) if (ia is Sim.GoToVirtualHome || ia is GoHome) return true;
            return false;
        }

        static string WptBackForce()
        {
            if (sWptMade.Count < 4 || sWptMade[1].CreatedSim == null || sWptMade[2].CreatedSim == null) return "\"make\" comes first; verdict: SETUP";
            SimDescription rex = sWptMade[1], lone = sWptMade[2], stray = sWptMade[3];
            bool room = Household.ActiveHousehold.CanAddSimDescriptionToHousehold(rex);
            if (!room) return "the played family has no room, so the game asks nothing; verdict: SETUP";
            string first, second;
            int size;
            PetPool pool = null;
            try { pool = WptLend(PetPoolType.StrayDog, stray, 2); if (pool == null) return "no group of stray dogs in this town; verdict: SETUP"; WptRevive(rex, false); first = WptWhere(rex); }
            finally { WptGiveBack(PetPoolType.StrayDog, pool); }
            pool = null;
            Simulator.Sleep(0u);
            Simulator.Sleep(0u);
            Sim dog = rex.CreatedSim;
            DiagLine("petbackhome: the neighbour's dog " + (dog == null || dog.HasBeenDestroyed ? "has left already" : "has the order to go home " + WptLeaves(dog)));
            try { pool = WptLend(PetPoolType.StrayDog, stray, 1); WptRevive(lone, true); second = WptWhere(lone); size = pool.GetPoolSize(); }
            finally { WptGiveBack(PetPoolType.StrayDog, pool); }
            return "the played family has room and says No: the neighbour's dog belongs to " + first + "; without a family and with the group of strays full the dog belongs to " + second + ", strays " + size + " of 1"
                + WptVerdict("petbackhome", rex.DeathStyle == SimDescription.DeathType.None && lone.DeathStyle == SimDescription.DeathType.None, first == "the strays" && second == "nobody", first == "its family" && second == "the strays" && size == 1);
        }

        // ---- poolrefill --------------------------------------------------------------------------------------------------------
        static string WptPoolMake()
        {
            if (Household.PetHousehold == null) return "no Pets in this game; ready False";
            WptWild(WptPet(CASAgeGenderFlags.Cat), "Oldie");
            WptWild(WptPet(CASAgeGenderFlags.Horse), "Leader");
            WptWild(WptPet(CASAgeGenderFlags.Horse), "Follower");
            return "an old stray cat and two wild horses True; ready True";
        }

        static void WptDie(SimDescription d)
        {
            Type kill = typeof(Urnstone).Assembly.GetType("Sims3.Gameplay.StoryProgression.KillSim");
            ((WptKill)Delegate.CreateDelegate(typeof(WptKill), WptOf(kill, "KillSimExecute", typeof(SimDescription), typeof(SimDescription.DeathType))))(d, SimDescription.DeathType.PetOldAgeGood);
        }

        // A herd of two of our own: the lead horse dies. Judged by the stored number, because herdleadgender (docs/2623) repairs a dead one inside GetLeadHorse, also
        // when poolrefill is off; the game is asked for the new lead only when the number is gone. Then a dead number as in an old save, and the step after a load.
        static string WptHerdLead(SimDescription first, SimDescription second, out bool led, out bool keeps, out bool leads, out bool cleared)
        {
            led = keeps = leads = cleared = false;
            ulong dead = first.SimDescriptionId;
            PetPool pool = null;
            ulong real = 0uL;
            WildHorsePool herd = null;
            try
            {
                pool = WptLend(PetPoolType.WildHorse, first, 3);
                herd = pool as WildHorsePool;
                if (herd == null) return "no herd of wild horses in this town";
                real = (ulong)sWptLead.GetValue(herd);
                pool.SimDescriptionIds.Add(second.SimDescriptionId);
                herd.LeadHorse = first;
                led = herd.GetLeadHorse() == first;
                WptDie(first);
                keeps = (ulong)sWptLead.GetValue(herd) == dead;
                leads = !keeps && herd.GetLeadHorse() == second;
                sWptLead.SetValue(herd, dead);
                WptLoadHerd();
                cleared = (ulong)sWptLead.GetValue(herd) != dead;
            }
            finally
            {
                if (herd != null) sWptLead.SetValue(herd, real);
                WptGiveBack(PetPoolType.WildHorse, pool);
            }
            return "the lead horse of a herd was ours " + led + ", after its death the herd keeps its number " + keeps + ", the other one leads " + leads + "; a dead number from an old save is cleared " + cleared;
        }

        static string WptPoolForce()
        {
            if (sWptMade.Count < 3 || sWptMade[0].Household != Household.PetHousehold || sWptMade[1].Household != Household.PetHousehold) return "\"make\" comes first; verdict: SETUP";
            SimDescription cat = sWptMade[0];
            ulong id = cat.SimDescriptionId;
            PetPool pool = null;
            bool before, after, gone, alarm;
            try
            {
                pool = WptLend(PetPoolType.StrayCat, cat, 1);
                if (pool == null) return "no group of stray cats in this town; verdict: SETUP";
                before = pool.IsFull();
                WptDie(cat);
                gone = Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(id) == null;
                after = pool.IsFull();
                alarm = StoredPoolAlarm() != AlarmHandle.kInvalidHandle;
            }
            finally { WptGiveBack(PetPoolType.StrayCat, pool); }
            bool led, keeps, leads, cleared;
            string herd = WptHerdLead(sWptMade[1], sWptMade[2], out led, out keeps, out leads, out cleared);
            DiagLine("poolrefill: the game's alarm for new animals runs " + alarm);
            return "a group of one stray cat is full " + before + "; the cat died of old age " + gone + ", the group still counts as full " + after + "; " + herd + WptVerdict("poolrefill", before && gone && led, after && keeps && !cleared, !after && !keeps && leads && cleared && (alarm || !ShortcutOn("poolrefill")));
        }

        // ---- clean and the calls -------------------------------------------------------------------------------------------
        static string WptClean()
        {
            int bad = 0, n = sWptMade.Count;
            foreach (Role r in new List<Role>(sWptRoles))
                try { r.RemoveSimFromRole(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("wildpets clean, role: " + e.GetType().Name + " " + e.Message); }
            for (int i = sWptMade.Count - 1; i >= 0; i--)
                try { WptAway(sWptMade[i]); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("wildpets clean: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            foreach (ulong id in sWptNumbers)
                try { MiniSimDescription.RemoveMSD(id); }  // a death leaves a short record of the animal
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("wildpets clean, record: " + e.GetType().Name + " " + e.Message); }
            sWptNumbers.Clear();
            if (sWptGnome != null && !sWptGnome.HasBeenDestroyed) sWptGnome.Destroy();
            sWptGnome = null;
            sWptRoles.Clear();
            sWptMade.Clear();
            sWptFamily = null;
            sWptSaid = "";
            sWptAsked = "";
            return "cleaned " + n + " test animals and people, failed " + bad;
        }

        static void WptAway(SimDescription d)
        {
            if (!d.IsValidDescription) return;  // the step has taken it away itself
            Sim s = d.CreatedSim;
            MovedSims().Remove(d.FirstName + " " + d.LastName);
            if (s != null && !s.HasBeenDestroyed) s.Destroy();
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose();
        }

        // "make", "force" and "clean" run in a task of their own; ask again until the answer is there. A "clean" asked for while another step runs is done at its end.
        static object WptCheck(string sw, string what, int slot, WptSay make, WptSay force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sWptBusy)
            {
                if (what == "clean" && sWptAsked != key) sWptCleanKey = key;
                return head + "running";
            }
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sWptSaid.Length > 0 && sWptAsked == key) return head + sWptSaid;
            sWptBusy = true;
            sWptCleanKey = null;
            sWptAsked = key;
            sWptSaid = "";
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    WptRun(head, key, what, slot, what == "make" ? make : force);
                    if (sWptCleanKey != null) WptRun("wildpets clean at the end of the step: ", sWptCleanKey, "clean", slot, null);
                }
                finally { sWptBusy = false; }
            }));
            return head + "running";
        }

        static void WptRun(string head, string key, string what, int slot, WptSay step)
        {
            string r;
            try
            {
                if (what == "clean") r = WptClean();
                else
                {
                    if (what == "make") WptClean();
                    else { int[] c = PatchCounters(); c[slot] = c[slot + 1] = c[slot + 2] = 0; }
                    r = step();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sWptSaid = r;
            sWptAsked = key;
            DiagLine(head + r);
        }

        static string WptStartMake() { return "nothing to make; ready True"; }

        public static object GnomeClockCheck(string what) { return WptCheck("gnomeclock", what, kWptClock, WptGnomeMake, WptGnomeForce); }
        public static object WildStartCheck(string what) { return WptCheck("wildstart", what, kWptStart, WptStartMake, WptStartForce); }
        public static object DeerHerdCheck(string what) { return WptCheck("deerherd", what, kWptHerd, WptStartMake, WptHerdForce); }
        public static object PetBackHomeCheck(string what) { return WptCheck("petbackhome", what, kWptBack, WptBackMake, WptBackForce); }
        public static object PoolRefillCheck(string what) { return WptCheck("poolrefill", what, kWptPool, WptPoolMake, WptPoolForce); }
    }
}
