using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Five bugs of the game with Sims who are made without something they need (docs/12747). All on by default; would / done / errors in the first three slots of ten.
    //   robotstylist  [124680-124682] a robot on duty as a salon's stylist gives the paid makeover
    //   mermaidtraits [124690-124692] the mermaids the game makes get traits
    //   straytraits   [124700-124702] stray cats and dogs get traits like those of the shelter
    //   robotbutler   [124710-124712] robot butlers have the chips for cleaning and for babies
    //   botnausea     [124720-124722] a Plumbot who leaves the haunted house shivers instead of throwing up
    public static partial class Fixes
    {
        const int kMdwStylist = 124680, kMdwMermaid = 124690, kMdwStray = 124700, kMdwButler = 124710, kMdwNausea = 124720;
        const BindingFlags kMdwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sMdwEnter = typeof(HauntedHouse).GetNestedType("Enter", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyMadeWithout()
        {
            Patch(typeof(Styling.StylistRole), "StartRole", Type.EmptyTypes, typeof(MdwDutyHook), "StartHook", "StartOrig");
            Patch(typeof(Styling.StylistRole), "EndRole", Type.EmptyTypes, typeof(MdwDutyHook), "EndHook", "EndOrig");
            Patch(typeof(NPCMermaidManager), "RefreshMermaidHousehold", Type.EmptyTypes, typeof(MdwMermaidHook), "NewHook", "NewOrig");
            Patch(typeof(PetPoolPetCreator), "CreatePet", Type.EmptyTypes, typeof(MdwStrayHook), "MakeHook", "MakeOrig");
            Patch(typeof(PetAdoption), "PetAdoptionEnd", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(MdwAdoptHook), "AdoptHook", "AdoptOrig");
            Patch(typeof(Butler), "SetServiceNPCProperties", new Type[] { typeof(SimDescription) }, typeof(MdwButlerHook), "PropsHook", "PropsOrig");
            if (sMdwEnter == null) AppliedLog().Add("botnausea: not found: HauntedHouse.Enter");
            else Patch(sMdwEnter, "RouteOutOfHauntedHouse", new Type[] { typeof(float), typeof(float) }, typeof(MdwExitHook), "OutHook", "OutOrig");
            World.OnWorldLoadFinishedEventHandler -= MdwLoaded;
            World.OnWorldLoadFinishedEventHandler += MdwLoaded;
        }

        static void MdwError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 3) DiagLine(sw + " error: " + e.GetType().Name + " " + e.Message);
        }

        // Those an older save brings along: each part looks only at the game's own shared household, pool or shift.
        static void MdwLoaded(object sender, EventArgs e)
        {
            MdwShifts();
            MdwMermaids();
            MdwStrays();
            MdwButlers();
        }

        // ---- robotstylist. The makeover and the waiting at the station are barred to robots by tuning. A Sim's work motive lifts such a bar for the orders of that work
        // (InteractionDefinition.Test), but only services set one, never a role. Just these two orders count as the stylist's work, so nothing else opens.

        static void MdwOnDuty(Role role)
        {
            try
            {
                Sim s = role != null && role.IsActive ? role.SimInRole : null;
                if (s == null || !s.SimDescription.IsEP11Bot || s.WorkMotive != CommodityKind.None) return;
                if (!ShortcutOn("robotstylist")) { PatchCounters()[kMdwStylist]++; return; }
                s.WorkMotive = CommodityKind.RoleStylist;
                PatchCounters()[kMdwStylist + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("robotstylist", kMdwStylist, e); }
        }

        // Also with the switch off: a robot who went on duty while it was on.
        static void MdwOffDuty(Role role)
        {
            try
            {
                Sim s = role == null ? null : role.SimInRole;
                if (s != null && s.WorkMotive == CommodityKind.RoleStylist) s.WorkMotive = CommodityKind.None;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("robotstylist", kMdwStylist, e); }
        }

        static void MdwShifts() { foreach (Role r in new List<Role>(RoleManager.GetRolesOfType(Role.RoleType.Stylist))) if (r is Styling.StylistRole) MdwOnDuty(r); }

        public class MdwDutyHook
        {
            public void StartHook() { StartOrig(); MdwOnDuty((object)this as Role); }
            public void StartOrig() { }  // Styling.StylistRole.StartRole

            public void EndHook() { MdwOffDuty((object)this as Role); EndOrig(); }  // also when the robot loses the role
            public void EndOrig() { }  // Styling.StylistRole.EndRole
        }

        // ---- mermaidtraits. RefreshMermaidHousehold makes a Sim, gives the tail and a name, and stops there. Roommates and aliens made the same way get traits.

        // The game's draw for townspeople does not ask whether a trait suits the kind of Sim, and Hydrophobic is the one trait of the shipped table that is not for mermaids.
        static bool MdwUnsuited(SimDescription d)
        {
            bool any = false;
            foreach (Trait t in new List<Trait>(d.TraitManager.List))
            {
                if (!t.IsVisible || t.TraitValidForSimOccultType(d)) continue;
                d.TraitManager.RemoveElement(t.Guid);
                any = true;
            }
            return any;
        }

        // Not TraitManager.AddRandomTrait, which does ask: for a mermaid who is in the world it makes all needs anew.
        static void MdwEndow(SimDescription d)
        {
            for (int i = 0; i < 5; i++)
            {
                Genetics.AssignRandomTraits(d);  // fills up what is missing
                if (!MdwUnsuited(d)) return;
                PatchCounters()[kMdwMermaid + 3]++;
            }
        }

        static void MdwMermaids()
        {
            try
            {
                Household h = Household.MermaidHousehold;
                if (h == null) return;
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                {
                    if (d == null || !d.IsMermaid || d.TraitManager == null || d.TraitManager.CountVisibleTraits() != 0) continue;
                    if (!ShortcutOn("mermaidtraits")) { PatchCounters()[kMdwMermaid]++; continue; }
                    MdwEndow(d);
                    if (d.TraitManager.CountVisibleTraits() != 0) PatchCounters()[kMdwMermaid + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("mermaidtraits", kMdwMermaid, e); }
        }

        public class MdwMermaidHook
        {
            public static void NewHook()
            {
                NewOrig();
                MdwMermaids();
                // once more when this call is over: another fix may add a mermaid of its own after EA's
                if (ShortcutOn("mermaidtraits")) Simulator.AddObject(new LoopTask(MdwMermaids));
            }
            public static void NewOrig() { }  // NPCMermaidManager.RefreshMermaidHousehold
        }

        // ---- straytraits. The makers of the shelter's pets, of wild horses and of unicorns each give traits. Those of stray cats and dogs give none, and nothing does later.
        // Deer and raccoons never join a family and stay as they are.

        static void MdwStray(SimDescription d)
        {
            try
            {
                if (d == null || d.TraitManager == null || d.TraitManager.CountVisibleTraits() != 0) return;
                if (!ShortcutOn("straytraits")) { PatchCounters()[kMdwStray]++; return; }
                d.TraitManager.AddRandomTrait(RandomUtil.GetInt(PetAdoption.PetTraitNum[0], PetAdoption.PetTraitNum[1]));
                if (d.TraitManager.CountVisibleTraits() != 0) PatchCounters()[kMdwStray + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("straytraits", kMdwStray, e); }
        }

        static void MdwStrayPool(PetPoolType type)
        {
            List<SimDescription> pets = PetPoolManager.GetPetsByType(type);
            if (pets != null) foreach (SimDescription d in pets) MdwStray(d);
        }

        static void MdwStrays()
        {
            try { MdwStrayPool(PetPoolType.StrayCat); MdwStrayPool(PetPoolType.StrayDog); }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("straytraits", kMdwStray, e); }
        }

        public class MdwStrayHook
        {
            public SimDescription MakeHook()
            {
                SimDescription d = MakeOrig();
                if ((object)this is StrayCatCreator || (object)this is StrayDogCreator) MdwStray(d);
                return d;
            }
            public SimDescription MakeOrig() { return null; }  // PetPoolPetCreator.CreatePet
        }

        // The last moment before the stray joins the family. A pet that is taken in another way is left alone.
        public class MdwAdoptHook
        {
            public static bool AdoptHook(Sim pet, Sim adultToGetPet, bool wasStray)
            {
                if (wasStray && pet != null) MdwStray(pet.SimDescription);
                return AdoptOrig(pet, adultToGetPet, wasStray);
            }
            public static bool AdoptOrig(Sim pet, Sim adultToGetPet, bool wasStray) { return false; }  // PetAdoption.PetAdoptionEnd
        }

        // ---- robotbutler. About 50 cleaning orders ask a robot for the Cleaner chip and as many orders with babies for the Robo-Nanny chip. They count as the maid's and the
        // babysitter's work, so the butler's work motive does not lift that. A service robot gets Ability to Learn and two to four others by chance.

        static bool MdwLacksChip(SimDescription d, TraitChipName name) { return d.TraitChipManager.GetElement(name) == null; }

        static void MdwFit(SimDescription d, TraitChipName name)
        {
            TraitChipManager m = d.TraitChipManager;
            if (m.GetElement(name) != null) return;
            int slot = m.GetOpenTraitChipSlot();
            if (slot < 0)
            {
                m.UpgradeNumTraitChips(m.NumTraitSlots + 1);
                slot = m.GetOpenTraitChipSlot();
            }
            if (slot < 0) return;  // all seven places are taken
            TraitChip chip = TraitChipManager.CreateTraitChip(name);
            if (chip != null && !m.AddTraitChip(chip, slot)) chip.Destroy();
        }

        static void MdwEquip(SimDescription d)
        {
            try
            {
                if (d == null || !d.IsEP11Bot || d.TraitChipManager == null) return;
                if (!MdwLacksChip(d, TraitChipName.Cleaner) && !MdwLacksChip(d, TraitChipName.RoboNanny)) return;
                if (!ShortcutOn("robotbutler")) { PatchCounters()[kMdwButler]++; return; }
                MdwFit(d, TraitChipName.Cleaner);
                MdwFit(d, TraitChipName.RoboNanny);
                if (!MdwLacksChip(d, TraitChipName.Cleaner) && !MdwLacksChip(d, TraitChipName.RoboNanny)) PatchCounters()[kMdwButler + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("robotbutler", kMdwButler, e); }
        }

        static void MdwButlers()
        {
            Butler service = Butler.Instance;
            if (service == null || service.Pool == null) return;
            foreach (SimDescription d in service.Pool) MdwEquip(d);
        }

        public class MdwButlerHook
        {
            public void PropsHook(SimDescription simDescription) { PropsOrig(simDescription); MdwEquip(simDescription); }
            public void PropsOrig(SimDescription simDescription) { }  // Butler.SetServiceNPCProperties
        }

        // ---- botnausea. At the exit the game draws one of four reactions; throwing up is queued right before the walk away from the door. (The accident, another of the four, is never queued for a Plumbot: its tuning bars robots.)
        // For a Plumbot that order is taken out again and the fourth reaction, a shiver, is played where EA plays it: after the walk.

        static InteractionInstance MdwAccident(InteractionInstance visit, Sim bot)
        {
            foreach (InteractionInstance i in bot.InteractionQueue.InteractionList)
            {
                if (i == visit) continue;
                BuffNauseous.ThrowUpOutside sick = i as BuffNauseous.ThrowUpOutside;
                if (sick != null && sick.VomitInPlace) return i;
            }
            return null;
        }

        static bool MdwCalms(InteractionInstance visit)
        {
            try
            {
                Sim bot = visit == null ? null : visit.InstanceActor;
                if (bot == null || !bot.SimDescription.IsEP11Bot) return false;
                InteractionInstance accident = MdwAccident(visit, bot);
                if (accident == null) return false;
                if (!ShortcutOn("botnausea")) { PatchCounters()[kMdwNausea]++; return false; }
                bot.InteractionQueue.RemoveInteractionByRef(accident);
                visit.UnrequestWalkStyle(Sim.WalkStyle.ForceRun);
                PatchCounters()[kMdwNausea + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MdwError("botnausea", kMdwNausea, e); return false; }
        }

        public class MdwExitHook
        {
            public bool OutHook(float exitMinDistance, float exitMaxDistance)
            {
                bool shiver = MdwCalms((object)this as InteractionInstance), walked = OutOrig(exitMinDistance, exitMaxDistance);
                if (shiver) ((InteractionInstance)(object)this).InstanceActor.PlayReaction(ReactionTypes.Shiver, ReactionSpeed.ImmediateWithoutOverlay);
                return walked;
            }
            public bool OutOrig(float exitMinDistance, float exitMaxDistance) { return false; }  // HauntedHouse.Enter.RouteOutOfHauntedHouse
        }
    }
}
