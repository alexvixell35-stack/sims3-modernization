using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Five bugs of the game around strays, deer and pets (docs/12777), all ON.
    // - gnomeclock: StrayGoToLot.OnGoToLotSuccess returns in the branch of the gnome that forbids strays before it notes the visit. The hourly look (StrayPetHelper)
    //   then finds the last visit more than 96 hours ago for ever and sends a stray to the played home every hour. The visit is noted there too.
    // - wildstart: Role.StartRole makes a deer or raccoon on any lot, and NPCAnimal.StartRole then sends it on foot to another one across town. The lot is drawn first
    //   and the animal made on the street beside it, out of view (Service.GetPositionInRandomLot), as the game does with strays and wild horses. Nothing is moved: only an animal without a body, and only on a lot out of view.
    //   Independent of petlonghome, which covers the walks of wild horses and owned pets.
    // - deerherd: Deer.SimulateRole drops the lot of a deer that is not on the herd's lot, and the next draw over all lots becomes the new goal of every deer.
    //   Such a deer goes to the herd's lot. NPCAnimal.OnShooed draws a new lot without telling the herd, so the shooed deer left it again at the next look.
    // - petbackhome: after a No for the played home, Urnstone.GhostToSim never tries the pet's own family, and it ignores a refusal of a full stray or herd group.
    // - poolrefill: KillSim.KillSimExecute leaves the animal's number in its pool, which counts as full until the next load. The number of a dead lead horse stays even then, so the herd has no lead;
    //   it is forgotten at the death, and once after each load for a herd that lost its lead horse earlier.
    public static partial class Fixes
    {
        const int kWptClock = 125610, kWptStart = 125620, kWptHerd = 125630, kWptBack = 125640, kWptPool = 125650;  // would / done / errors each

        delegate Lot WptDraw();
        delegate void WptLotStep(Lot lot);
        delegate float WptScore(Lot lot);
        delegate void WptAlarm(bool isGameStart);

        static readonly FieldInfo sWptSim = typeof(Role).GetField("mSim", kInstAll);
        static readonly FieldInfo sWptLot = typeof(Role).GetField("mFulfillingLotId", kInstAll);
        static readonly FieldInfo sWptStay = typeof(NPCAnimal).GetField("mLengthToStayOnCurrentLot", kInstAll);
        static readonly FieldInfo sWptLead = typeof(WildHorsePool).GetField("mLeadHorseId", kInstAll);
        static readonly Dictionary<ulong, ulong> sWptPlan = new Dictionary<ulong, ulong>();  // animal -> the lot drawn before it is made, for the length of its StartRole

        static MethodInfo WptOf(Type t, string name, params Type[] args)
        {
            return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, args, null);
        }

        static void ApplyWildPets()
        {
            World.OnWorldLoadFinishedEventHandler -= WptLoaded;  // not behind the switch: WptLoadHerd asks for it at each load
            World.OnWorldLoadFinishedEventHandler += WptLoaded;
            Assembly g = typeof(Urnstone).Assembly;
            Type stray = g.GetType("Sims3.Gameplay.PetSystems.StrayGoToLot"), kill = g.GetType("Sims3.Gameplay.StoryProgression.KillSim");
            if (stray == null) AppliedLog().Add("gnomeclock: StrayGoToLot not found, off");
            else
                Patch(stray, "OnGoToLotSuccess", new Type[] { typeof(Sim), typeof(float) }, typeof(WptGnomeHook), "SuccessHook", "SuccessOrig");
            if (sWptSim == null || sWptLot == null || sWptStay == null || WptOf(typeof(NPCAnimal), "GetRandomLotToVisit") == null || WptOf(typeof(NPCAnimal), "PushGoToLotInteraction", typeof(Lot)) == null)
                AppliedLog().Add("wildstart, deerherd: a member of NPCAnimal not found, off");
            else
            {
                Patch(typeof(NPCAnimal), "ChooseAndVisitNewRandomLot", Type.EmptyTypes, typeof(WptChooseHook), "ChooseHook", "ChooseOrig");
                Patch(typeof(NPCAnimal), "StartRole", Type.EmptyTypes, typeof(WptStartHook), "StartHook", "StartOrig");
            }
            Patch(typeof(Urnstone), "GhostToSim", new Type[] { typeof(Sim), typeof(bool), typeof(bool) }, typeof(WptGhostHook), "BackHook", "BackOrig");
            if (kill == null || WptOf(typeof(PetPoolManager), "StartAlarm", typeof(bool)) == null) AppliedLog().Add("poolrefill: KillSim or the pool alarm not found, off");
            else
                Patch(kill, "KillSimExecute", new Type[] { typeof(SimDescription), typeof(SimDescription.DeathType) }, typeof(WptKillHook), "KillHook", "KillOrig");
        }

        // ---- gnomeclock ----------------------------------------------------------------------------------------------------
        public class WptGnomeHook
        {
            public void SuccessHook(Sim sim, float x)
            {
                SuccessOrig(sim, x);
                WptVisit(((Interaction<Sim, Lot>)(object)this).Target);
            }
            public void SuccessOrig(Sim sim, float x) { } // receives StrayGoToLot.OnGoToLotSuccess's original header
        }

        // The game notes every visit to the played home but the one a gnome sends away: only then is the time not now.
        static void WptVisit(Lot lot)
        {
            int[] c = PatchCounters();
            try
            {
                if (lot == null || Household.ActiveHousehold == null || lot != Household.ActiveHousehold.LotHome) return;
                DateAndTime now = SimClock.CurrentTime();
                if (StrayPets.sLastActiveHouseholdVisit.Ticks == now.Ticks) return;
                if (!ShortcutOn("gnomeclock")) { c[kWptClock]++; return; }
                StrayPets.sLastActiveHouseholdVisit = now;
                c[kWptClock + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWptClock + 2]++; }
        }

        // ---- wildstart and deerherd ------------------------------------------------------------------------------------------
        public class WptStartHook
        {
            public void StartHook()
            {
                WptBegin((NPCAnimal)(object)this);
                StartOrig();
                WptForget((NPCAnimal)(object)this);
            }
            public void StartOrig() { } // receives NPCAnimal.StartRole's original header
        }

        public class WptChooseHook
        {
            public void ChooseHook()
            {
                if (WptSend((NPCAnimal)(object)this)) return;
                ChooseOrig();
                WptShare((NPCAnimal)(object)this);
            }
            public void ChooseOrig() { } // receives NPCAnimal.ChooseAndVisitNewRandomLot's original header
        }

        static SimDescription WptWho(Role role) { return sWptSim.GetValue(role) as SimDescription; }

        static void WptForget(NPCAnimal role)
        {
            SimDescription d = WptWho(role);
            if (d != null) sWptPlan.Remove(d.SimDescriptionId);
        }

        // A lot beside which an animal may appear: a plain one, not the played home, and nobody can see it (the rules of petlonghome).
        static bool WptHidden(Lot lot)
        {
            if (lot == null || lot.IsWorldLot || lot.LotType == LotType.Tutorial || lot == Household.ActiveHouseholdLot || lot.IsReservedForPlayer || lot.IsApartmentLot || lot.IsDormitoryLot) return false;
            if (!HouseboatOk(lot) || lot.BuildableShells.Length > 0 || lot.CommercialLotSubType == CommercialLotSubType.kEP10_Resort || lot.CommercialLotSubType == CommercialLotSubType.kEP10_Diving) return false;
            Vector3 entry = lot.EntryPoint();
            return FarFromViewers(lot.Position) && FarFromViewers(entry) && UfGoalUnseen(entry);
        }

        // Before the game makes the animal. Nothing happens when it has a body already or its role does not begin now.
        static void WptBegin(NPCAnimal role)
        {
            bool start = ShortcutOn("wildstart");
            int[] c = PatchCounters();
            try
            {
                SimDescription d = WptWho(role);
                if (d == null) return;
                sWptPlan.Remove(d.SimDescriptionId);
                if (role.IsActive || !d.IsValidDescription) return;
                bool body = d.CreatedSim != null || d.Household == null || d.Household == Household.ActiveHousehold;
                if (!body && !start) c[kWptStart]++;
                Lot lot = ShortcutOn("deerherd") ? WptHerdLot(role as Deer, true) : null;
                if (lot != null) PatchCounters()[kWptHerd + 1]++;
                else if (start && !body) lot = WptDrawLot(role, d.SimDescriptionId);
                if (lot == null) return;  // the game does it all, with its own draw
                sWptPlan[d.SimDescriptionId] = lot.LotId;  // the game's own draw is not repeated: the lot of this animal is known now
                if (!start || body) return;
                if (!WptHidden(lot)) { c[kWptStart + 3]++; return; }  // somebody could see it appear: made somewhere else by the game, and it walks
                d.Instantiate(lot);
                if (d.CreatedSim != null) c[kWptStart + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWptStart + 2]++; }
        }

        // The game's own draw. wildlotskip passes over a lot the animal could not get to a while ago only when the animal has a body, so that is asked here.
        // null after a few such lots: the game makes the animal elsewhere, and its draw then knows the remembered lots.
        static Lot WptDrawLot(NPCAnimal role, ulong id)
        {
            WptDraw draw = (WptDraw)Bind(typeof(WptDraw), role, WptOf(typeof(NPCAnimal), "GetRandomLotToVisit"));
            bool skips = ShortcutOn("wildlotskip");
            for (int i = 0; i < 6; i++)
            {
                Lot lot = draw();
                if (lot == null || !skips || !WlsSkips(id, false, lot, SimClock.CurrentTicks, WlsSpan())) return lot;
            }
            return null;
        }

        // The lot of the other deer that are out, when this one may go there; null = the game draws.
        static Lot WptHerdLot(Deer deer, bool start)
        {
            ulong id = Deer.sDesiredFulFillingLotId;
            if (deer == null || id == 0 || (!start && (ulong)sWptLot.GetValue(deer) == id)) return null;
            bool out2 = false;
            foreach (Role r in RoleManager.GetRolesOfType(Role.RoleType.Deer)) if (r != null && r != deer && r.IsActive && r.SimInRole != null) { out2 = true; break; }
            Lot lot = out2 ? LotManager.GetLot(id) : null;
            if (lot == null || lot.IsWorldLot) return null;
            SimDescription d = WptWho(deer);
            if (ShortcutOn("wildlotskip") && WlsSkips(d.SimDescriptionId, false, lot, SimClock.CurrentTicks, WlsSpan())) return null;  // it could not get there a while ago
            WptScore score = (WptScore)Bind(typeof(WptScore), deer, WptOf(typeof(Deer), "ScoreLot", typeof(Lot)));
            return score(lot) > 0f ? lot : null;  // 0: shooed away there, or a gnome forbids it
        }

        // true: the animal is on its way to the lot drawn at its start, or to the herd. false: the game draws.
        static bool WptSend(NPCAnimal role)
        {
            int[] c = PatchCounters();
            int slot = kWptStart;
            try
            {
                SimDescription d = WptWho(role);
                if (d == null) return false;
                ulong id;
                Lot lot = null;
                if (sWptPlan.TryGetValue(d.SimDescriptionId, out id)) { sWptPlan.Remove(d.SimDescriptionId); lot = LotManager.GetLot(id); }
                else
                {
                    slot = kWptHerd;
                    lot = WptHerdLot(role as Deer, false);
                    if (lot == null) return false;
                    if (!ShortcutOn("deerherd")) { c[kWptHerd]++; return false; }
                    c[kWptHerd + 1]++;
                }
                if (lot == null) return false;
                role.UpdateFulfillingLot(lot.LotId);
                float[] stay = role.NPCAnimalTuning.StayOnLotLength;
                sWptStay.SetValue(role, RandomUtil.GetFloat(stay[0], stay[1]));
                ((WptLotStep)Bind(typeof(WptLotStep), role, WptOf(typeof(NPCAnimal), "PushGoToLotInteraction", typeof(Lot))))(lot);
                WptShare(role);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[slot + 2]++; return false; }
        }

        // The lot a deer has just got is the herd's from now on, also after a shoo and at the first start of the evening.
        static void WptShare(NPCAnimal role)
        {
            if (!(role is Deer) || !ShortcutOn("deerherd")) return;
            ulong id = (ulong)sWptLot.GetValue(role);
            if (id != 0) Deer.sDesiredFulFillingLotId = id;
        }

        // ---- petbackhome -----------------------------------------------------------------------------------------------------
        public class WptGhostHook
        {
            public void BackHook(Sim sim, bool bResetAge, bool modifyHousehold)
            {
                ulong family = ((Urnstone)(object)this).mOriginalHouseholdId;  // the grave is gone afterwards
                BackOrig(sim, bResetAge, modifyHousehold);
                if (modifyHousehold) WptHome(sim, family);
            }
            public void BackOrig(Sim sim, bool bResetAge, bool modifyHousehold) { } // receives Urnstone.GhostToSim's original header
        }

        static PetPoolType WptGroup(SimDescription d)
        {
            if (d.IsHorse) return PetPoolType.WildHorse;
            if (d.IsCat) return PetPoolType.StrayCat;
            return d.IsADogSpecies ? PetPoolType.StrayDog : PetPoolType.None;
        }

        static void WptHome(Sim sim, ulong family)
        {
            int[] c = PatchCounters();
            try
            {
                SimDescription d = sim == null || sim.HasBeenDestroyed ? null : sim.SimDescription;
                PetPoolType group = d == null ? PetPoolType.None : WptGroup(d);
                if (group == PetPoolType.None || (d.Household != null && !d.Household.IsPetHousehold)) return;  // a person, or somebody has taken it
                Household own = family == 0 ? null : Household.Find(family);
                bool home = own != null && own != Household.ActiveHousehold && !own.IsSpecialHousehold && own.CanAddSimDescriptionToHousehold(d);
                if (!home && d.Household != null) return;  // no family to go to, and the strays or the herd took it
                if (!ShortcutOn("petbackhome")) { c[kWptBack]++; return; }
                if (home) WptToFamily(sim, d, own, group);
                else WptToGroup(d, group);
                c[kWptBack + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWptBack + 2]++; }
        }

        static void WptToFamily(Sim sim, SimDescription d, Household own, PetPoolType group)
        {
            if (d.Household != null && !PetPoolManager.RemovePet(group, d)) d.Household.RemoveTemporary(d);
            own.AddSim(sim);
            List<InteractionInstance> old = new List<InteractionInstance>();  // the game has sent it off as a stray: out of the town
            foreach (InteractionInstance ia in sim.InteractionQueue.InteractionList) if (ia is Sim.GoToVirtualHome || ia is GoHome) old.Add(ia);
            foreach (InteractionInstance ia in old) sim.InteractionQueue.CancelInteraction(ia, false);
            Simulator.AddObject(new LoopTask(delegate { WptSendHome(sim, d, own); }));  // the wish of a genie cancels all orders of the pet right after this call
        }

        static void WptSendHome(Sim sim, SimDescription d, Household own)
        {
            try
            {
                if (sim.HasBeenDestroyed || sim.InteractionQueue == null || d.Household != own || own == Household.ActiveHousehold) return;
                Sim.MakeSimGoHome(sim, false, new InteractionPriority(InteractionPriorityLevel.High));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWptBack + 2]++; }
        }

        // The numbers of animals that are gone leave the group, as at the next load. When the lead horse of the herd is one of them the game picks a new one
        // the next time it asks; with the old number it finds none for ever, the herd no longer moves and gets no foals.
        static void WptTidy(PetPool pool, Household pets)
        {
            if (pool.SimDescriptionIds != null)
                foreach (ulong id in new List<ulong>(pool.SimDescriptionIds)) if (pets.CurrentMembers.GetSimDescriptionFromId(id) == null) pool.RemoveId(id);
            WildHorsePool herd = pool as WildHorsePool;
            if (herd == null || sWptLead == null) return;
            ulong lead = (ulong)sWptLead.GetValue(herd);
            if (lead != 0 && pets.CurrentMembers.GetSimDescriptionFromId(lead) == null) sWptLead.SetValue(herd, 0uL);
        }

        // A herd that lost its lead horse in an earlier session. The game's own cleaning at load takes the number off the list only. A minute later, when that is done.
        static void WptLoaded(object sender, EventArgs e)
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, WptLoadHerd, "Ts3Fixes.PoolRefill", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWptPool + 2]++; }
        }

        public static void WptLoadHerd()
        {
            int[] c = PatchCounters();
            try
            {
                PetPool pool;
                Household pets = Household.PetHousehold;
                if (pets == null || sWptLead == null || !PetPoolManager.TryGetPetPool(PetPoolType.WildHorse, out pool) || !(pool is WildHorsePool)) return;
                ulong lead = (ulong)sWptLead.GetValue(pool);
                if (lead == 0 || pets.CurrentMembers.GetSimDescriptionFromId(lead) != null) return;  // none yet, or a living one
                if (!ShortcutOn("poolrefill")) { c[kWptPool]++; return; }
                WptTidy(pool, pets);
                c[kWptPool + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWptPool + 2]++; }
        }

        // Numbers of animals that are gone make room first, then an animal without a body that nobody of the played family knows. Only when there is none of these
        // the group has one more than the game allows, until one leaves it: the game makes no new one meanwhile.
        static void WptToGroup(SimDescription d, PetPoolType group)
        {
            PetPool pool;
            Household pets = Household.PetHousehold;
            if (pets == null || !PetPoolManager.TryGetPetPool(group, out pool)) return;
            WptTidy(pool, pets);
            if (pool.IsFull())
            {
                SimDescription out1 = null;
                foreach (ulong id in pool.SimDescriptionIds)
                {
                    SimDescription x = pets.CurrentMembers.GetSimDescriptionFromId(id);
                    if (x == null || x.CreatedSim != null || x.AssignedRole != null || x.IsPregnant || WptKnown(x)) continue;
                    out1 = x;
                    break;
                }
                if (out1 != null && pool.RemovePet(out1)) out1.Dispose(true, false, true);
            }
            if (!pool.IsFull()) { PetPoolManager.AddPet(group, d); return; }
            pool.SimDescriptionIds.Add(d.SimDescriptionId);
            pets.AddSilent(d);
            d.OnHouseholdChanged(pets, false);
        }

        static bool WptKnown(SimDescription x)
        {
            if (Household.ActiveHousehold != null)
                foreach (SimDescription me in Household.ActiveHousehold.AllSimDescriptions) if (Relationship.Get(me, x, false) != null) return true;
            return false;
        }

        // ---- poolrefill --------------------------------------------------------------------------------------------------------
        public class WptKillHook
        {
            public static void KillHook(SimDescription target, SimDescription.DeathType deathStyle)
            {
                ulong id = target != null && target.Household != null && target.Household.IsPetHousehold ? target.SimDescriptionId : 0uL;
                KillOrig(target, deathStyle);
                if (id != 0uL) WptRefill(id);
            }
            public static void KillOrig(SimDescription target, SimDescription.DeathType deathStyle) { } // receives KillSim.KillSimExecute's original header
        }

        // What PetPoolManager.PostWorldLoadStartup does at the next load: the number leaves the pool and the pool's alarm runs, which stops when every pool is full.
        static void WptRefill(ulong id)
        {
            int[] c = PatchCounters();
            try
            {
                if (Household.PetHousehold == null || Household.PetHousehold.CurrentMembers.GetSimDescriptionFromId(id) != null) return;
                PetPool left = null;
                foreach (PetPoolType t in Enum.GetValues(typeof(PetPoolType)))
                {
                    PetPool pool;
                    if (t != PetPoolType.None && PetPoolManager.TryGetPetPool(t, out pool, false) && pool.SimDescriptionIds.Contains(id)) left = pool;
                }
                if (left == null) return;
                if (!ShortcutOn("poolrefill")) { c[kWptPool]++; return; }
                WptTidy(left, Household.PetHousehold);
                ((WptAlarm)Delegate.CreateDelegate(typeof(WptAlarm), WptOf(typeof(PetPoolManager), "StartAlarm", typeof(bool))))(false);
                c[kWptPool + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWptPool + 2]++; }
        }
    }
}
