using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // moveinpartner (tuning kMoveInPartner, on by default since 2026-11-15; docs/563 §3). EA bug fix; NPC households only: EA's action
    // already skips the active household, and MipExempt (IsPlayerDesc on both Sims; counter 1046) leaves any household, selected or unknown-scope Sim to EA.
    //
    // StoryProgression MoveInWithPartner [verified, decompiled]: NotLivingWithPartner accepts a couple when either way
    // works: (Sim can leave and the partner's household has room for it) OR (partner can leave and the Sim's household has
    // room). The constructor then picks the mover by "can leave" only: the Sim whenever CanRemoveSimFromHousehold(Sim),
    // without the room test. IsValid re-runs NotLivingWithPartner, which passes on the other branch, and Execute adds the
    // Sim to a household that has no room (Household.CanAddSimDescriptionToHousehold: 8 Sims, 6 pets, 10 in all), so
    // story progression grows NPC households past the cap (the cap every other path, the player's included, keeps).
    // Fix: before EA's Execute, when the partner's household has no room for the chosen Sim, the partner moves instead if
    // that is the valid way (partner can leave and the Sim's household has room); otherwise the move is skipped.
    // Teens (docs/563 §5): "Partner" is the going-steady LTR (EA socializing data: SetsPartner 1 for Partner, Fiancee,
    // Spouse; Prom "seal the deal" also calls SetPartner), and neither NotLivingWithPartner nor SelectRandomSimDescription
    // filters by age, so this action moves a teen out of the parents' home into the steady's family (or takes the steady
    // in). The player's own Ask to Move In needs a young adult. Fix: the move is skipped when either Sim is a teen or
    // younger.
    // Counters: [2510] mover swapped to the partner, [2511] moves skipped, [2512] errors, [2516] teen moves skipped.
    // Check: MoveInPartnerChecks.cs.
    //
    // petsmovealong, childrenmovealong (docs/12455, both ON by default, NPC households only like the above). Who may leave is
    // decided by CanRemoveSimFromHousehold, which counts humans only and takes a teen for a carer; Execute moves one Sim. So a
    // Sim alone with a dog leaves the dog behind, and a parent leaves small children with a teen. Now: pets go along when no
    // living human of teen age or older stays, own children under age when no grown-up stays with a small child. If they do
    // not all fit into the partner's household, or a small child who is not the Sim's own would stay without a grown-up, this
    // Sim may not leave: EA then tries it the other way round (the partner moves), else nobody moves.
    // simler90's core has its own rule in these methods: neither switch is patched or run beside it.
    // Counters: [120101-120103] petsmovealong would / moves with pets / errors, [120104-120106] childrenmovealong the same,
    // [120116] moves refused at Execute because the household changed since EA's test.
    public static partial class Fixes
    {
        static readonly Type sMipType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveInWithPartner");
        static readonly FieldInfo sMipSim = sMipType == null ? null : sMipType.GetField("mSim", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sMipCanRemove = sMipType == null ? null : sMipType.GetMethod("CanRemoveSimFromHousehold", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);  // swapinvoke-ok: only the kept released body invokes it

        static void ApplyMoveInPartner()
        {
            if (sMipSim == null || sMipCanRemove == null) { AppliedLog().Add("moveinpartner: MoveInWithPartner members not found, not patched"); return; }
            Patch(sMipType, "Execute", typeof(MipHook), "ExecuteHook", "ExecuteOrig");
            if (CoreModStory()) AppliedLog().Add("petsmovealong, childrenmovealong: simler90's core has its own rule: not patched");
            else sMipFamily = Patch(sMipType, "CanRemoveSimFromHousehold", null, typeof(MipHook), "LeaveHook", "LeaveOrig");
        }

        const int kMipPets = 120101, kMipKids = 120104, kMipRefused = 120116;
        static bool sMipFamily;  // CanRemoveSimFromHousehold carries our hook
        delegate bool MipLeaveCall(SimDescription sim);

        // Does this game run simler90's core (his gameplay assembly references his own library)?
        static bool CoreModStory()
        {
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        // EA's private test, by delegate: MethodInfo.Invoke throws on a method we swapped.
        static bool MipMayLeave(object action, SimDescription sim) { return ((MipLeaveCall)Bind(typeof(MipLeaveCall), action, sMipCanRemove))(sim); }

        // Pure: do these fit beside those? The limits of EA's CanAddSpeciesToHousehold, which can ask for one species only.
        internal static bool MipFits(int sims, int pets, int moreSims, int morePets) { return sims + moreSims <= 8 && pets + morePets <= 6 && sims + pets + moreSims + morePets <= 10; }

        // Pure: 0 = the children are no question, 1 = the own ones go along, 2 = this Sim may not leave.
        internal static int MipKidsPlan(bool on, bool grownUpStays, bool smallOwn, bool smallOther)
        {
            if (!on || grownUpStays || !smallOwn && !smallOther) return 0;
            return smallOther ? 2 : 1;
        }

        static bool MipOwnChild(SimDescription kid, SimDescription parent)
        {
            if (kid.Genealogy != null) foreach (Genealogy g in kid.Genealogy.Parents) if (g != null && g.SimDescription == parent) return true;
            return false;
        }

        // Who goes with this Sim; may = false when he may not leave. Only looks.
        internal static List<SimDescription> MipFamily(SimDescription sim, bool pets, bool kids, out bool may)
        {
            List<SimDescription> go = new List<SimDescription>(), own = new List<SimDescription>(), carers = new List<SimDescription>();
            bool grown = false, smallOwn = false, smallOther = false;
            foreach (SimDescription sd in sim.Household.SimDescriptions)
            {
                if (sd == sim) continue;
                bool mine = sd.TeenOrBelow && MipOwnChild(sd, sim);
                if (mine) own.Add(sd);
                if (sd.ChildOrBelow) { if (mine) smallOwn = true; else smallOther = true; }
                else if (sd.DeathStyle == SimDescription.DeathType.None || sd.IsPlayableGhost) { carers.Add(sd); grown |= sd.YoungAdultOrAbove; }  // EA's test for one who may stay
            }
            int plan = MipKidsPlan(kids, grown, smallOwn, smallOther);
            may = plan != 2;
            if (plan == 1) foreach (SimDescription sd in own) { go.Add(sd); carers.Remove(sd); }
            if (pets && carers.Count == 0) foreach (SimDescription sd in sim.Household.AllSimDescriptions) if (sd.IsPet) go.Add(sd);
            return go;
        }

        static bool MipRoom(SimDescription sim, List<SimDescription> go)
        {
            int sims, pets, morePets = 0;
            sim.Partner.Household.GetNumberOfSimsAndPets(true, out sims, out pets);
            foreach (SimDescription sd in go) if (sd.IsPet) morePets++;
            return MipFits(sims, pets, go.Count - morePets + 1, morePets);
        }

        static bool MipHumans(List<SimDescription> l) { foreach (SimDescription sd in l) if (!sd.IsPet) return true; return false; }
        static bool MipPets(List<SimDescription> l) { foreach (SimDescription sd in l) if (sd.IsPet) return true; return false; }

        static bool MipOurs(SimDescription sim)
        {
            return sim != null && sim.IsHuman && sim.Household != null && sim.Partner != null && sim.Partner.Household != null && sim.Partner.Household != sim.Household
                && !MipExempt(IsPlayerDesc(sim), IsPlayerDesc(sim.Partner));
        }

        // May this Sim leave? ea = EA's answer, which stays whenever nobody has to go along.
        internal static bool MipLeave(SimDescription sim, bool ea)
        {
            bool pets = ShortcutOn("petsmovealong"), kids = ShortcutOn("childrenmovealong");
            if (!pets && !kids) return ea;
            try
            {
                if (!MipOurs(sim)) return ea;
                bool may;
                List<SimDescription> go = MipFamily(sim, pets, kids, out may);
                if (!may) return false;
                if (go.Count == 0 || !ea && !MipHumans(go)) return ea;  // EA's no is about small children: only taking them along lifts it
                return MipRoom(sim, go);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[(kids ? kMipKids : kMipPets) + 2]++; return ea; }
        }

        // Right before EA's Execute, with the Sim who really moves: the family goes first, so EA's own Remove closes the empty
        // household. False = the move does not happen.
        static bool MipTakeFamily(ulong id)
        {
            if (!sMipFamily) return true;
            int[] c = PatchCounters();
            SimDescription sim = null;
            List<SimDescription> go = null;
            Household from = null, to = null;
            bool pets = false, kids = false;
            try
            {
                sim = SimDescription.Find(id);
                if (!MipOurs(sim)) return true;
                pets = ShortcutOn("petsmovealong"); kids = ShortcutOn("childrenmovealong");
                bool may;
                if (!pets || !kids)
                {
                    List<SimDescription> all = MipFamily(sim, true, true, out may);
                    if (!pets && MipPets(all)) c[kMipPets]++;
                    if (!kids && (!may || MipHumans(all))) c[kMipKids]++;
                }
                go = MipFamily(sim, pets, kids, out may);
                if (!may || go.Count > 0 && !MipRoom(sim, go)) { c[kMipRefused]++; return false; }
                from = sim.Household; to = sim.Partner.Household;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[(kids ? kMipKids : kMipPets) + 2]++; return true; }
            foreach (SimDescription sd in go)
            {
                try
                {
                    from.Remove(sd);
                    to.Add(sd);
                    sd.SendSimHome();  // as EA's Execute does for the Sim himself
                }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    c[(sd.IsPet ? kMipPets : kMipKids) + 2]++;
                    if (sd.Household == null) to.Add(sd);  // never without a household
                }
            }
            if (MipPets(go)) c[kMipPets + 1]++;
            if (MipHumans(go)) c[kMipKids + 1]++;
            return true;
        }

        // The decision (also used by the check): 0 = EA's move, 1 = move the partner instead, 2 = skip the move.
        internal static int MipAction(bool on, bool roomForSim, bool partnerCanMove)
        {
            if (!on || roomForSim) return 0;
            return partnerCanMove ? 1 : 2;
        }

        // Household rule (CLAUDE.md): a move-in that touches a household, selected or unknown-scope Sim (IsPlayerDesc) is left to EA.
        internal static bool MipExempt(bool simPlayer, bool partnerPlayer)
        {
            return simPlayer || partnerPlayer;
        }

        // Teens: skip the story move when either Sim is a teen or younger.
        internal static bool MipTeenSkip(bool on, bool teenOrBelow)
        {
            return on && teenOrBelow;
        }

        public class MipHook
        {
            public void ExecuteHook()
            {
                if (ShortcutOn("moveinpartner"))
                {
                    try
                    {
                        object a = this;
                        SimDescription sd = SimDescription.Find((ulong)sMipSim.GetValue(a));
                        SimDescription partner = sd == null ? null : sd.Partner;
                        if (partner != null && MipExempt(IsPlayerDesc(sd), IsPlayerDesc(partner))) PatchCounters()[1046]++;  // EA's move, untouched
                        else if (partner != null && MipTeenSkip(true, sd.TeenOrBelow || partner.TeenOrBelow)) { PatchCounters()[2516]++; return; }
                        else if (partner != null && partner.Household != null && sd.Household != null)
                        {
                            bool room = partner.Household.CanAddSimDescriptionToHousehold(sd);
                            bool other = !room && MipMayLeave(a, partner) && sd.Household.CanAddSimDescriptionToHousehold(partner);
                            int act = MipAction(true, room, other);
                            if (act == 1) { sMipSim.SetValue(a, partner.SimDescriptionId); PatchCounters()[2510]++; }
                            else if (act == 2) { PatchCounters()[2511]++; return; }
                        }
                    }
                    catch (Exception) { PatchCounters()[2512]++; }
                }
                if (MipTakeFamily((ulong)sMipSim.GetValue(this))) ExecuteOrig();
            }
            public void ExecuteHook_v036()  // released body, kept for saved stacks
            {
                if (ShortcutOn("moveinpartner"))
                {
                    try
                    {
                        object a = this;
                        SimDescription sd = SimDescription.Find((ulong)sMipSim.GetValue(a));
                        SimDescription partner = sd == null ? null : sd.Partner;
                        if (partner != null && MipExempt(IsPlayerDesc(sd), IsPlayerDesc(partner))) PatchCounters()[1046]++;  // EA's move, untouched
                        else if (partner != null && MipTeenSkip(true, sd.TeenOrBelow || partner.TeenOrBelow)) { PatchCounters()[2516]++; return; }
                        else if (partner != null && partner.Household != null && sd.Household != null)
                        {
                            bool room = partner.Household.CanAddSimDescriptionToHousehold(sd);
                            bool other = !room && (bool)sMipCanRemove.Invoke(a, new object[] { partner }) && sd.Household.CanAddSimDescriptionToHousehold(partner);
                            int act = MipAction(true, room, other);
                            if (act == 1) { sMipSim.SetValue(a, partner.SimDescriptionId); PatchCounters()[2510]++; }
                            else if (act == 2) { PatchCounters()[2511]++; return; }
                        }
                    }
                    catch (Exception) { PatchCounters()[2512]++; }
                }
                ExecuteOrig();
            }
            public void ExecuteOrig() { } // receives MoveInWithPartner.Execute's original body

            public bool LeaveHook(SimDescription sim) { return MipLeave(sim, LeaveOrig(sim)); }
            public bool LeaveOrig(SimDescription sim) { return false; } // receives CanRemoveSimFromHousehold's original body
        }
    }
}
