// docs/12392 section 3: staff, tourist, paparazzi, deer, raccoon, genie. Rule slot of package R: this file is that package's alone.
// EA line numbers: 1.69 Sims3GameplaySystems.il.
// People: outside role hours the body fades, the role stays; EA's StartRole alarm makes the body again. Never RemoveSimFromRole
// for them: the role is the job. Deer and raccoon: RemoveSimFromRole sends the body away. The refill takes a pool animal without a
// role and without a body or none (GetNPCAnimalDescription 1778760), it never makes one: no double.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations.Mimics;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        static bool sOsRoleHooked;
        static readonly FieldInfo sOsRoleSim = typeof(Role).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);

        static readonly FieldInfo sOsRoleShot = typeof(Role).GetField("mStartRoleOneShot", BindingFlags.Instance | BindingFlags.NonPublic);
        // Sims this rule sent out, this session only. shortcut: after a load their next start pages the vacant lots in, as every other role start
        static readonly List<ulong> sOsStaffOut = new List<ulong>();
        static int sOsAnimalsOut;

        // Without these the next role start pages vacant clouded lots in (NpcPickHook) and animals pick clouded lots: every type holds.
        static void ApplyOtherSimsRole()
        {
            if (!Instantiator.kCloudedOtherSims) return;   // ApplyTuned calls this: the package tuning is read
            bool score = Patch(typeof(NPCAnimal), "ScoreLot", new Type[] { typeof(Lot) }, typeof(OsAnimalLotHook), "ScoreHook", "ScoreOrig");
            // after ApplyWildLotSkip, so outermost: EA's draw and the wildlotskip redraw both pass it
            bool visit = Patch(typeof(NPCAnimal), "GetRandomLotToVisit", Type.EmptyTypes, typeof(OsAnimalLotHook), "VisitHook", "VisitOrig");
            sOsRoleHooked = sCbNpcPickHooked && score && visit && sOsRoleSim != null && sOsRoleShot != null;
            sOsRhStartSafe = sOsRoleHooked;   // package RH: without it the first manager pass can remove a role
        }

        // package RH answers for a role in its hours and for tourists, never for an animal
        static bool OsRhRole(Sim s, int type)
        {
            Role r = s.SimDescription.AssignedRole;
            return r != null && !(r is NPCAnimal) && (type == OtherSimsCore.kTourist || r.IsActive);
        }

        static bool OsLotOut(Lot l) { return CbIndex(l.LotId) >= 0 || RcIsOut(l.LotId); }

        internal static OsAnswer OsRoleAsk(Sim s, Lot lot, int type)
        {
            if (OsRhRole(s, type)) return OsRhAsk(s, lot, type, sOsRoleHooked);
            if (type == OtherSimsCore.kGenie) return OsHold(type, "genie");
            SimDescription d = s.SimDescription;
            Role role = d.AssignedRole;
            if (role == null) return OsHold(type, "no role");
            string no = role is NPCAnimal ? OtherSimsRoleCore.Animal(sOsRoleHooked, role.IsActive, ScPlayerBusy(s), OsBirthday(s)) : OsStaffWhy(s, d, role);
            if (no != null) return OsHold(type, "role " + role.Type + ": " + no);
            OsAnswer a = new OsAnswer(); a.Type = type; a.Act = OtherSimsCore.kLeave; a.Why = "role " + role.Type;
            return a;
        }

        static string OsStaffWhy(Sim s, SimDescription d, Role role)
        {
            // tourist: EA drops an inactive one at any hour; pianist: its end passes null to the giver; time traveler: its end kills the Sim
            bool kept = role.Type != Role.RoleType.Tourist && role.Type != Role.RoleType.Pianist && role.Type != Role.RoleType.TimeTraveler;
            RoleData data = role.Data;
            if (data == null) return "no role data";
            IRoleGiver giver = role.RoleGivingObject;
            IRoleGiverExtended own = giver as IRoleGiverExtended;
            float now = SimClock.HoursPassedOfDay;
            float[] start = data.StartTime, end = data.EndTime;
            bool inHours = data.IsValidTimeForRole();
            if (own != null)
            {
                float a, b;
                own.GetRoleTimes(out a, out b);
                start = new float[] { a }; end = new float[] { b };
                inHours = inHours || SimClock.IsTimeBetweenTimes(a, b);
            }
            return OtherSimsRoleCore.Staff(kept, sOsRoleHooked, inHours, role.IsActive || role.IsTryingToStartRole,
                OtherSimsRoleCore.StartIn(now, start, end), giver == null || giver.InWorld, OsAgesOut(d, data), !OsOnlyInitialItems(s), ScPlayerBusy(s), OsBirthday(s));
        }

        // A birthday that runs or waits: EA cancels its alarms before the age changes, so an exit now loses it.
        // shortcut: an elder's death alarm is not held; a bodyless elder follows EA's townie rule (no death until it has a body)
        static bool OsBirthday(Sim s)
        {
            if (s.InteractionQueue != null)   // the running interaction is in the list too
                foreach (Sims3.Gameplay.Interactions.InteractionInstance q in s.InteractionQueue.InteractionList)
                    if (q is AgeUp) return true;
            return Ft4AgeUpNamed(s.SimDescription);
        }

        // Sim.AddInitialObjects (S:291858) seeds these into every new body of a Sim that is not selectable; grant tests copied from there.
        // shortcut: state kept on an item (a renamed phone, a gift of the same kind) is not seen; hold on it if a player loses one
        static bool OsOnlyInitialItems(Sim s)
        {
            if (s.Inventory == null) return false;
            if (s.Inventory.IsEmpty) return true;
            List<IGameObject> all = s.Inventory.FindAll<IGameObject>(false);
            if (all == null || all.Count == 0) return false;
            MedicalJournalData journal = null;
            Medical job = s.Occupation as Medical;
            if (job != null) BookData.MedicalJournalDataList.TryGetValue(job.Level, out journal);
            int[] kinds = new int[all.Count];
            for (int i = 0; i < kinds.Length; i++) kinds[i] = OsItemKind(all[i], journal);
            return OtherSimsRoleCore.GivenAgain(kinds, OtherSimsRoleCore.Given(OsItemFacts(s, journal != null)));
        }

        static OtherSimsRoleCore.ItemFacts OsItemFacts(Sim s, bool journal)
        {
            SimDescription d = s.SimDescription;
            OtherSimsRoleCore.ItemFacts f = new OtherSimsRoleCore.ItemFacts();
            f.Pet = s.IsPet; f.Human = d.IsHuman; f.ChildOrBelow = d.ChildOrBelow; f.ChildOrAbove = !d.ToddlerOrBelow;
            f.TeenOrAbove = d.TeenOrAbove; f.TeenOrBelow = d.TeenOrBelow;
            f.Ep3 = GameUtils.IsInstalled((ProductVersion)0x20); f.Ep7 = GameUtils.IsInstalled((ProductVersion)0x4000);
            f.DiplomaEp = GameUtils.IsInstalled((ProductVersion)0x80); f.UfoEp = GameUtils.IsInstalled((ProductVersion)0x8000);
            f.Witch = s.OccultManager != null && s.OccultManager.HasOccultType((OccultTypes)0x200);
            f.Vampire = d.IsVampire; f.Alien = d.IsAlien;
            f.Graduated = f.Human && School.HasGraduated(d);
            f.AxeService = (s.Service != null && (long)s.Service.ServiceType == 0x800) || ((long)d.ServiceHistory & 0x800) != 0;
            f.ComputerTrait = s.HasTrait((TraitNames)0xb82d0015b9294690UL);
            f.StereoTrait = s.HasTrait((TraitNames)0xb82d0015b9294550UL);
            f.OutdoorTrait = s.HasTrait((TraitNames)0x04c800171bd46aa0UL);
            f.PicnicTrait = s.HasTrait((TraitNames)0xb82d0015b9294490UL);
            f.MedicalJob = journal;
            f.FruitCount = VampireFruit.kVampireFruitCountInNpcInventory;
            return f;
        }

        // one kind per item; the exact class, plus EA's object name where the class has more than one model
        static int OsItemKind(IGameObject o, MedicalJournalData journal)
        {
            if (o == null) return OtherSimsRoleCore.kUnknown;
            if (o is IPhone) return OtherSimsRoleCore.kPhone;
            if (o is MagicWand) return OsNamed(o, "magicWandClassic", OtherSimsRoleCore.kWand);
            Type t = o.GetType();
            if (t == typeof(SculptureWallFireAxe)) return OtherSimsRoleCore.kAxe;
            if (t == typeof(Diploma)) return OtherSimsRoleCore.kDiploma;
            if (t == typeof(VampireFruit)) return OtherSimsRoleCore.kFruit;
            if (t == typeof(CarUFO)) return OsNamed(o, "carUfo", OtherSimsRoleCore.kUfo);
            if (t == typeof(ComputerLaptop)) return OsNamed(o, "ComputerLaptop", OtherSimsRoleCore.kLaptop);
            if (t == typeof(StereoCheap)) return OsNamed(o, "StereoCheapContemporary", OtherSimsRoleCore.kStereo);
            if (t == typeof(PicnicBasket)) return OsNamed(o, "PicnicBasket", OtherSimsRoleCore.kBasket);
            MedicalJournal j = o as MedicalJournal;
            if (j != null && journal != null && j.Data == journal) return OtherSimsRoleCore.kJournal;
            return OtherSimsRoleCore.kUnknown;
        }

        static int OsNamed(IGameObject o, string name, int kind)
        {
            GameObject g = o as GameObject;
            return g != null && string.Equals(g.ObjectInstanceName, name, StringComparison.OrdinalIgnoreCase) ? kind : OtherSimsRoleCore.kUnknown;
        }

        // EA's test for a Sim without a body (Role.IsSimGoodForRole 655821-655855), asked while the body is still there.
        // shortcut: a birthday that falls due only after the exit is not seen; compare the days left if a role gets lost that way
        static bool OsAgesOut(SimDescription d, RoleData data)
        {
            if (!d.WillAgeUpOnInstantiation) return false;
            CASAgeGenderFlags next = AgingState.GetNextOlderAge(d.Age, d.Species);
            return (CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(next | d.Species) & data.AvailableAgeSpecies) == 0;
        }

        internal static bool OsRoleLeave(Sim s, Lot lot, int type)
        {
            if (OsRhRole(s, type)) return OsRhLeave(s, lot, type);
            if (OsRoleAsk(s, lot, type).Act != OtherSimsCore.kLeave) return false;   // the clock may have moved since the ask
            NPCAnimal animal = s.SimDescription.AssignedRole as NPCAnimal;
            if (animal != null) { animal.RemoveSimFromRole(); sOsAnimalsOut++; return true; }
            ulong id = s.SimDescription.SimDescriptionId;
            if (!sOsStaffOut.Contains(id)) sOsStaffOut.Add(id);
            s.SetObjectToReset();   // as UdFade: reset, then fade and destroy
            s.FadeOut(false, true);
            return true;
        }

        // NpcPickHook asks first: a lot that is in, for the role start of a Sim this rule sent out; null = the pick goes on as before.
        // Role.StartRole itself is not hooked: it sleeps. This runs inside EA's pick, which does not, so no name of ours is on its stack later.
        internal static Lot OsRolePick(LotManager.LotPredicate predicate)
        {
            if (!Instantiator.kCloudedOtherSims || predicate != null || CbCount() <= 0) return null;   // StartRole asks without a predicate
            try { return OsRoleAsks() ? CbHooks.NpcPickOrig(OsLotIn) : null; }
            catch (ResetException) { throw; }
            catch (Exception x) { DiagLine("other-sims: role pick threw " + x.GetType().Name); return null; }
        }

        static bool OsLotIn(Lot l) { return !OsLotOut(l); }

        static bool OsRoleAsks()
        {
            ObjectGuid me = Simulator.CurrentTask;
            if (sOsAnimalsOut > 0 && Simulator.GetTask(me) is RoleManagerTask)   // the refill starts the new role in its own task, before the role is listed
                foreach (PetPoolType pool in new PetPoolType[] { PetPoolType.NPCDeer, PetPoolType.NPCRaccoon })
                {
                    List<SimDescription> pets = PetPoolManager.GetPetsByType(pool);
                    if (pets == null) continue;
                    foreach (SimDescription d in pets)
                        if (d != null && d.CreatedSim == null && d.AssignedRole is NPCAnimal && !d.AssignedRole.IsActive) { sOsAnimalsOut--; return true; }
                }
            RoleManager rm = RoleManager.sRoleManager;
            if (sOsStaffOut.Count == 0 || rm == null || rm.mRoles == null) return false;
            foreach (List<Role> roles in rm.mRoles.Values)
                foreach (Role role in roles)
                {
                    if (role == null || !role.IsTryingToStartRole || ((Sims3.Gameplay.Abstracts.ScriptObject)sOsRoleShot.GetValue(role)).ObjectId.Value != me.Value) continue;
                    SimDescription d = sOsRoleSim.GetValue(role) as SimDescription;   // the start that runs in this task
                    return d != null && sOsStaffOut.Remove(d.SimDescriptionId) && d.Household != null && d.Household != Household.ActiveHousehold;
                }
            return false;
        }

        // a held animal type keeps EA's own lot choice
        static bool OsAnimalHeld(object role) { return OtherSimsCore.HeldBack(role is Sims3.Gameplay.Roles.Deer ? OtherSimsCore.kDeer : OtherSimsCore.kRaccoon, Instantiator.kCloudedOtherSimsHold); }

        // Deer and Raccoon multiply this base score: 0 keeps a clouded lot out of the draw
        public class OsAnimalLotHook
        {
            public float ScoreHook(Lot lot) { return Instantiator.kCloudedOtherSims && lot != null && !OsAnimalHeld(this) && OsLotOut(lot) ? 0f : ScoreOrig(lot); }
            public float ScoreOrig(Lot lot) { return 0f; } // NPCAnimal.ScoreLot
            // every weight 0: EA's draw returns the first lot of the list (731741). null = no visit, asked again at the next role tick
            public Lot VisitHook() { Lot pick = VisitOrig(); return Instantiator.kCloudedOtherSims && pick != null && !OsAnimalHeld(this) && OsLotOut(pick) ? null : pick; }
            public Lot VisitOrig() { return null; } // NPCAnimal.GetRandomLotToVisit
        }
    }
}
