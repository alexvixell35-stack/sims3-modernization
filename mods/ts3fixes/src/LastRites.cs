using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three EA bugs (docs/12731), all Sims, ON. Checks: LastRitesChecks.cs.
    //   funeralwish [124120-124122] a lot remembers only the last Sim who died on it (Lot.LastDiedSim), so a wished-for funeral of another one never counts,
    //                               and the phone offers a funeral for somebody who lives again. Phone's HaveParty and the Funeral made in it read that field:
    //                               the right Sim stands in it while HaveParty runs.
    //   boothheir   [124130-124132] taking a DJ booth out of a pocket writes that Sim as its owner; while his body exists the heir may not take it, and
    //                               Inventory.MoveObjectsTo destroys what is refused. The booth is handed over before, as nobody's. The family inventory takes
    //                               it, but as the dead Sim's: nobody could pocket it while his ghost is out. There it becomes nobody's as well.
    //   duelonce    [124140-124142] a duel leaves both Sims on the other lists of the SimFest, and the host takes the next one without asking whether he has
    //                               performed. A second duel of one Sim makes the judge take the wrong opponent. A duel without any result throws at the end.
    public static partial class Fixes
    {
        const int kLriFuneral = 124120, kLriBooth = 124130, kLriDuel = 124140;
        const BindingFlags kLriAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sLriWrapUp = typeof(ShowStage).GetNestedType("EmceeAwardCeremonyWrapUp", kLriAll);

        static void ApplyLastRites()
        {
            Patch(typeof(Phone.CallThrowParty), "HaveParty", new Type[] { typeof(Lot), typeof(bool) }, typeof(LriPartyHook), "PartyHook", "PartyOrig");
            Patch(typeof(Sims3.Gameplay.Inventory), "MoveObjectsTo", new Type[] { typeof(Sims3.Gameplay.Inventory) }, typeof(LriMoveHook), "MoveHook", "MoveOrig");
            Patch(typeof(Proprietor), "GetNextContestantAndRemoveFromList", Type.EmptyTypes, typeof(LriHostHook), "NextHook", "NextOrig");
            Patch(typeof(Proprietor), "AddPerformanceDuelToSimFest", new Type[] { typeof(Sim), typeof(Sim) }, typeof(LriHostHook), "DuelHook", "DuelOrig");
            Patch(typeof(PerformanceCareer), "CanChallengeSimToPerformanceDuel", new Type[] { typeof(Sim) }, typeof(LriAskHook), "AskHook", "AskOrig");
            if (sLriWrapUp == null) AppliedLog().Add("duelonce: ShowStage.EmceeAwardCeremonyWrapUp not found");
            else Patch(sLriWrapUp, "Run", Type.EmptyTypes, typeof(LriEndHook), "RunHook", "RunOrig");
        }

        static void LriError(string sw, int slot, Exception e)
        {
            PatchCounters()[slot + 2]++;
            DiagLine(sw + ": " + e.GetType().Name + " " + e.Message);
        }

        // True: act. False: the switch is off and EA's way goes on, counted.
        static bool LriCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // ---- funeralwish ------------------------------------------------------------------------------------------------------------------

        // The dead whose funeral this Sim has promised himself. A ghost who lives in a family is none of them, as in EA's own test of the wish.
        static void LriWished(Sim s, List<SimDescription> found)
        {
            if (s == null || s.DreamsAndPromisesManager == null) return;
            ActiveDreamNode[] promised = s.DreamsAndPromisesManager.GetPromisedNodes();
            if (promised == null) return;
            foreach (ActiveDreamNode n in promised)
            {
                if (n == null || n.NodeInstance == null || n.NodeInstance.PrimitiveId != (uint)DreamNames.have_a_funeral_for_var_sim || n.Subject == null) continue;
                SimDescription d = n.Subject.SimDescription as SimDescription;
                if (d != null && d.IsDead && !d.IsPlayableGhost && !found.Contains(d)) found.Add(d);
            }
        }

        static bool LriPlanned(SimDescription d)
        {
            foreach (Situation s in Situation.sAllSituations)
            {
                Funeral f = s as Funeral;
                if (f != null && f.WhoDied == d) return true;
            }
            return false;
        }

        // Whom a funeral arranged now is for: EA's Sim if the caller wishes for his funeral, else another one the caller wishes for (one whose funeral is
        // arranged already last), else EA's Sim if he is still dead. null: nobody. Other members' wishes do not count: EA's wish listens only to the Sim
        // who throws the party (no SatisfiableByThirdParty in the data, ActiveDreamNode.ResetListener).
        internal static SimDescription LriForWhom(Lot lot, Sim caller)
        {
            SimDescription last = lot.LastDiedSim;
            List<SimDescription> wished = new List<SimDescription>();
            LriWished(caller, wished);
            if (last != null && wished.Contains(last) && !LriPlanned(last)) return last;
            foreach (SimDescription d in wished) if (!LriPlanned(d)) return d;
            if (wished.Count > 0) return last != null && wished.Contains(last) ? last : wished[0];
            return last != null && last.IsDead && !last.IsPlayableGhost ? last : null;
        }

        // Puts the right Sim into the field both readers use. True: lent, give it back with LriGiveBack.
        static bool LriLend(Lot lot, Sim caller, out SimDescription was, out SimDescription lent)
        {
            was = null; lent = null;
            try
            {
                if (lot == null || caller == null) return false;
                was = lot.LastDiedSim;
                lent = LriForWhom(lot, caller);
                if (lent == was || !LriCase("funeralwish", kLriFuneral)) return false;
                lot.LastDiedSim = lent;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LriError("funeralwish", kLriFuneral, e); return false; }
        }

        // Somebody who died there in the meantime stays.
        static void LriGiveBack(Lot lot, SimDescription was, SimDescription lent) { if (lot.LastDiedSim == lent) lot.LastDiedSim = was; }

        public class LriPartyHook
        {
            public Phone.Call.ConversationBehavior PartyHook(Lot partyVenue, bool hasExclusiveAccess)
            {
                SimDescription was, lent;
                bool given = LriLend(partyVenue, ((InteractionInstance)(object)this).InstanceActor as Sim, out was, out lent);
                try { return PartyOrig(partyVenue, hasExclusiveAccess); }
                finally { if (given) LriGiveBack(partyVenue, was, lent); }
            }
            public Phone.Call.ConversationBehavior PartyOrig(Lot partyVenue, bool hasExclusiveAccess) { return Phone.Call.ConversationBehavior.JustHangUp; } // receives Phone.CallThrowParty.HaveParty's original body
        }

        // ---- boothheir --------------------------------------------------------------------------------------------------------------------

        static void LriHandOver(Sims3.Gameplay.Inventory from, Sims3.Gameplay.Inventory to)
        {
            Sim giver = from.Owner as Sim, heir = to == null ? null : to.Owner as Sim;
            if (giver == null || giver.SimDescription == null || heir == null || heir == giver || to.IgnoreInventoryValidation) return;
            foreach (DJTurntable b in from.FindAll<DJTurntable>(false))
            {
                // as EA's CanAddToInventory will see it once the booth is out of the pocket
                SimDescription owner = b.SimOwner ?? giver.SimDescription;
                bool young = heir.SimDescription.ChildOrBelow || heir.IsPet;
                if (!young && (owner.CreatedSim == null || owner.CreatedSim == heir)) continue;
                if (!LriCase("boothheir", kLriBooth)) continue;
                if (!from.TryToRemove(b)) continue;
                if (owner != giver.SimDescription && owner.CreatedSim != null && !owner.CreatedSim.IsNPC && owner.CreatedSim.Inventory.TryToAdd(b)) continue;  // it was only lent
                b.SimOwner = null;
                if (!young && to.TryToAdd(b)) continue;
                Household h = heir.Household;
                if (h != null && h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory.TryToAdd(b)) continue;
                if (!from.TryToAdd(b)) b.Destroy();  // no room anywhere: back to EA's way
            }
        }

        // The booths that will lie in the family inventory as the giver's own. null: none, or the target is another one.
        static List<DJTurntable> LriForFamily(Sims3.Gameplay.Inventory from, Sims3.Gameplay.Inventory to)
        {
            Sim giver = from.Owner as Sim;
            if (giver == null || giver.SimDescription == null || to == null || to.Owner is Sim || !to.IgnoreInventoryValidation) return null;
            List<DJTurntable> own = null;
            foreach (DJTurntable b in from.FindAll<DJTurntable>(false))
            {
                if (b.SimOwner != null && b.SimOwner != giver.SimDescription) continue;  // only lent
                if (own == null) own = new List<DJTurntable>();
                own.Add(b);
            }
            return own;
        }

        static void LriNobodys(List<DJTurntable> own, Sims3.Gameplay.Inventory family)
        {
            foreach (DJTurntable b in own)
                if (!b.HasBeenDestroyed && b.SimOwner != null && family.Contains(b) && LriCase("boothheir", kLriBooth)) b.SimOwner = null;
        }

        public class LriMoveHook
        {
            public void MoveHook(Sims3.Gameplay.Inventory inventory)
            {
                List<DJTurntable> own = null;
                try
                {
                    LriHandOver((Sims3.Gameplay.Inventory)(object)this, inventory);
                    own = LriForFamily((Sims3.Gameplay.Inventory)(object)this, inventory);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LriError("boothheir", kLriBooth, e); }
                MoveOrig(inventory);
                if (own == null) return;
                try { LriNobodys(own, inventory); }
                catch (ResetException) { throw; }
                catch (Exception e) { LriError("boothheir", kLriBooth, e); }
            }
            public void MoveOrig(Sims3.Gameplay.Inventory inventory) { } // receives Inventory.MoveObjectsTo's original body
        }

        // ---- duelonce ---------------------------------------------------------------------------------------------------------------------

        static bool LriInDuel(Proprietor host, Sim a)
        {
            foreach (Proprietor.SimFestPerformanceDuel d in host.GetPerformanceDuels())
                if (d != null && (d.mChallenger == a || d.mChallengee == a)) return true;
            return false;
        }

        // The host of the SimFest on this lot, if one runs.
        static bool LriInDuelOn(Lot lot, Sim a, Sim b)
        {
            if (lot == null) return false;
            foreach (IShowController stage in lot.GetObjects<IShowController>())
            {
                if (!stage.InSimFest || stage.OwnerProprietor == null) continue;
                Proprietor host = stage.OwnerProprietor.SimDescription.AssignedRole as Proprietor;
                if (host != null && (LriInDuel(host, a) || LriInDuel(host, b))) return true;
            }
            return false;
        }

        // The judge finds nobody for a duel in which neither Sim finished a show, and EA's last order reads his name.
        static void LriDropEmpty(Proprietor host)
        {
            List<Proprietor.SimFestPerformanceDuel> duels = host.GetPerformanceDuels();
            for (int i = duels.Count - 1; i >= 0; i--)
            {
                Proprietor.SimFestPerformanceDuel d = duels[i];
                if (d != null && d.mChallenger != null && d.mChallengee != null && (host.DidSimAlreadyCompete(d.mChallenger) || host.DidSimAlreadyCompete(d.mChallengee))) continue;
                if (LriCase("duelonce", kLriDuel)) duels.RemoveAt(i);
            }
        }

        public class LriHostHook
        {
            public Sim NextHook()
            {
                Sim s = NextOrig();
                try
                {
                    Proprietor host = (Proprietor)(object)this;
                    while (s != null && host.DidSimAlreadyCompete(s) && LriCase("duelonce", kLriDuel)) s = NextOrig();  // each call takes one off a list
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LriError("duelonce", kLriDuel, e); }
                return s;
            }
            public Sim NextOrig() { return null; } // receives Proprietor.GetNextContestantAndRemoveFromList's original body

            // The menus refuse it already; this is for a Sim called by phone who arrives after another duel was agreed.
            public void DuelHook(Sim challenger, Sim challengee)
            {
                bool second = false;
                try
                {
                    Proprietor host = (Proprietor)(object)this;
                    second = (LriInDuel(host, challenger) || LriInDuel(host, challengee)) && LriCase("duelonce", kLriDuel);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LriError("duelonce", kLriDuel, e); }
                if (!second) DuelOrig(challenger, challengee);
            }
            public void DuelOrig(Sim challenger, Sim challengee) { } // receives Proprietor.AddPerformanceDuelToSimFest's original body
        }

        public class LriAskHook
        {
            public bool AskHook(Sim otherSim)
            {
                bool may = AskOrig(otherSim);
                try
                {
                    if (!may || !ShortcutOn("duelonce")) return may;
                    SimDescription me = ((PerformanceCareer)(object)this).OwnerDescription;
                    Sim a = me == null ? null : me.CreatedSim;
                    if (a != null && LriInDuelOn(a.LotCurrent, a, otherSim)) return false;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LriError("duelonce", kLriDuel, e); }
                return may;
            }
            public bool AskOrig(Sim otherSim) { return false; } // receives PerformanceCareer.CanChallengeSimToPerformanceDuel's original body
        }

        public class LriEndHook
        {
            public bool RunHook()
            {
                try
                {
                    Sim host = ((InteractionInstance)(object)this).InstanceActor as Sim;
                    Proprietor role = host == null ? null : host.SimDescription.AssignedRole as Proprietor;
                    if (role != null) LriDropEmpty(role);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LriError("duelonce", kLriDuel, e); }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives ShowStage.EmceeAwardCeremonyWrapUp.Run's original body
        }
    }
}
