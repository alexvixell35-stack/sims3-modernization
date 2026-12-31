using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness checks of StrayFamily.cs (docs/12663).
    // roommatebin: a family of two made for the test, one of them a roommate by EA's own AddRoommate, is written and read back by the part of EA's library export
    // that stores the family (no package file), once as for the library and once as for a move to another town. All of it in one step, and all of it is removed.
    // ensorcelhome: make = a local with a family of his own. force = EA's moodlet on him, then the step that runs before EA's way home, with him selected and no genie
    // any more (the hard case). Before that the same step on a household of him and a Sim nobody can select: nothing may happen. The way home itself is not started.
    public static partial class Fixes
    {
        delegate string SfmForce(Sim me, string what);
        static Household sSfmOwn;
        static Sim sSfmLocal;

        static object SfmCheck(string sw, string what, int slot, bool hooked, SfmForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (!hooked) line += "the hook is not installed; verdict: SETUP";
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me, what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static Household SfmFamily()
        {
            Household h = Household.Create();
            for (int i = 0; i < 2; i++) h.Add(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult));
            h.Name = h.AllSimDescriptions[0].LastName;
            return h;
        }

        // As EA's Bin.DeleteHousehold.
        static void SfmEnd(Household h)
        {
            if (h == null) return;
            h.CleanupRelationships();
            h.ExterminateHousehold();
            h.Destroy();
        }

        // The family written and read back: members of the copy, and how many of them nobody can ever select. False: nothing came back.
        static bool SfmCopy(Household h, out int members, out int stuck, out int known)
        {
            members = stuck = known = 0;
            ulong id = DownloadContent.GenerateGUID();
            HouseholdContents write = new HouseholdContents(h), read = new HouseholdContents();
            write.ContentId = id;
            if (!DownloadContent.StoreHouseholdContents(write, id)) return false;
            try
            {
                if (!DownloadContent.ImportHouseholdContents(read, id) || read.Household == null) return false;
                foreach (SimDescription d in read.Household.AllSimDescriptions)
                {
                    members++;
                    if (d.IsNeverSelectable) stuck++;
                    if (Household.RoommateManager.IsNPCRoommate(d)) known++;
                }
                return true;
            }
            finally
            {
                SfmEnd(read.Household);
                Household.CleanupOldIdToNewSimDescriptionMap();
                DownloadContent.DeleteHouseholdContents(id);
                foreach (ulong pocket in write.Inventories) if (pocket != 0) DownloadContent.DeleteInventory(pocket);
            }
        }

        static string SfmBinForce(Sim me, string what)
        {
            RoommateManager rm = Household.RoommateManager;
            if (rm == null) return "no roommates in this game; verdict: SETUP";
            Household h = null;
            SimDescription mate = null;
            int max = rm.MaxNumRoommates, all, stuck, known, all2, stuck2, known2;
            bool moving = GameStates.IsMovingWorlds;
            try
            {
                h = SfmFamily();
                SimDescription d = h.AllSimDescriptions[1];
                mate = d;
                if (d.Instantiate(Vector3.OutOfWorld) == null) return "no body for the roommate; verdict: SETUP";  // EA's AddRoommate fails without one
                rm.SetMaxRoommateNumber(99);
                if (!rm.AddRoommate(d, h)) return "the game took no roommate; verdict: SETUP";
                if (!d.IsNeverSelectable || !rm.IsNPCRoommate(d) || h.AllSimDescriptions.Count != 2) return "not a roommate as the game makes them; verdict: SETUP";
                if (!SfmCopy(h, out all, out stuck, out known)) return "the family could not be written and read back; verdict: SETUP";
                GameStates.IsMovingWorlds = true;
                bool wrote = SfmCopy(h, out all2, out stuck2, out known2);
                GameStates.IsMovingWorlds = moving;
                if (!wrote) return "the second copy could not be read back; verdict: SETUP";
                bool kept = d.IsNeverSelectable && rm.IsNPCRoommate(d), rest = kept && all == 2 && all2 == 2 && known == 0 && stuck2 == 1;
                return "library copy: members " + all + ", never selectable " + stuck + ", known as roommates " + known + "; copy for a move: never selectable " + stuck2 + "; the roommate at home still one: " + kept
                    + "; verdict: " + (!rest ? "WRONG" : stuck == 1 ? "BROKEN" : stuck == 0 ? "FIXED" : "WRONG");
            }
            finally
            {
                GameStates.IsMovingWorlds = moving;
                rm.SetMaxRoommateNumber(max);
                if (mate != null)
                {
                    Sim body = mate.CreatedSim;
                    h.Remove(mate);  // EA's own callback takes him off the roommate list then
                    if (body != null) body.Destroy();
                    mate.Dispose();
                }
                SfmEnd(h);
            }
        }

        static void SfmClean()
        {
            Sim s = sSfmLocal;
            Household h = sSfmOwn;
            sSfmLocal = null;
            sSfmOwn = null;
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.BuffManager.HasElement(BuffNames.Ensorcelled)) s.BuffManager.RemoveElement(BuffNames.Ensorcelled);  // back to his family, as in EA
                VisitSituation visit = VisitSituation.FindVisitSituationInvolvingGuest(s);
                if (visit != null) visit.Exit();
                s.Destroy();
            }
            SfmEnd(h);
        }

        // A household of the local and one Sim nobody can select, as an NPC roommate is: he must stay in it. False: the Sim could not be made.
        static bool SfmAloneKept(Household h, Sim s, out bool kept)
        {
            kept = false;
            SimDescription d = s.SimDescription, mate = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult);
            Household two = Household.Create();
            two.Add(mate);
            mate.IsNeverSelectable = true;
            Sim body = null;
            try
            {
                body = mate.Instantiate(Vector3.OutOfWorld);
                if (body == null) return false;
                h.Remove(d);
                two.Add(d);
                SfmGiveBack(two);
                kept = two.Contains(d) && s.BuffManager.HasElement(BuffNames.Ensorcelled);
                return true;
            }
            finally
            {
                if (two.Contains(d)) two.Remove(d);
                if (d.Household == null) h.Add(d);
                if (body != null) body.Destroy();
                SfmEnd(two);
            }
        }

        static string SfmHomeForce(Sim me, string what)
        {
            if (what == "make")
            {
                SfmClean();
                sSfmOwn = SfmFamily();
                sSfmOwn.AllSimDescriptions[0].Marryable = true;  // as EA's residents; the moodlet asks for it
                Vector3 pos = me.Position, fwd = me.ForwardVector;
                sSfmLocal = sSfmOwn.AllSimDescriptions[0].Instantiate(Vector3.OutOfWorld);
                if (sSfmLocal != null && GlobalFunctions.FindGoodLocationNearby(sSfmLocal, ref pos, ref fwd)) { sSfmLocal.SetPosition(pos); sSfmLocal.SetForward(fwd); }
                if (sSfmLocal != null) sSfmLocal.AddToWorld();
                return "local there: " + (sSfmLocal != null);
            }
            Sim s = sSfmLocal;
            BuffEnsorcelled.BuffInstanceEnsorcelled spell = null;
            if (s == null || s.HasBeenDestroyed || sSfmOwn == null) return "no local, make comes first; verdict: SETUP";
            try
            {
                Household h = me.Household;
                SimDescription d = s.SimDescription;
                foreach (Sim other in h.AllActors) if (other.BuffManager.HasElement(BuffNames.Ensorcelled)) return "someone here is ensorcelled already; verdict: SETUP";
                int before = h.AllSimDescriptions.Count;
                s.BuffManager.AddElement(BuffNames.Ensorcelled, Origin.None);
                int under = h.AllSimDescriptions.Count;
                if (!s.BuffManager.HasElement(BuffNames.Ensorcelled) || !h.Contains(d) || sSfmOwn.Contains(d) || under != before + 1)
                    return "the spell did not take (genies need Showtime): family " + before + ", then " + under + "; verdict: SETUP";
                spell = SfmSpell(h, s);
                if (spell == null) return "the moodlet does not know his family; verdict: SETUP";
                bool alone;
                if (!SfmAloneKept(h, s, out alone)) return "no body for the Sim nobody can select; verdict: SETUP";
                if (!alone) return "alone with a roommate the local was taken out: the family would be left without a playable Sim; verdict: WRONG";
                spell.ControllingGenie = null;  // as after her death
                PlumbBob.ForceSelectActor(s);
                if (Sim.ActiveActor != s) return "the local could not be selected; verdict: SETUP";
                SfmGiveBack(Household.ActiveHousehold);
                bool active = Household.ActiveHousehold == h, family = active && Sim.ActiveActor != s;
                int leaving = h.AllSimDescriptions.Count;
                bool back = sSfmOwn.Contains(d) && d.Household == sSfmOwn, ended = !s.BuffManager.HasElement(BuffNames.Ensorcelled);
                return "family " + before + ", under the spell " + under + ", on the way home " + leaving + "; the local is back with his own family: " + back + ", spell ended: " + ended
                    + "; selected Sim is one of the family: " + family + "; alone with a roommate he stayed: " + alone
                    + "; verdict: " + (!active ? "WRONG" : leaving == under && !back && !ended ? "BROKEN" : leaving == before && back && ended && family ? "FIXED" : "WRONG");
            }
            finally
            {
                if (spell != null) spell.ControllingGenie = me;
                if (Sim.ActiveActor != me) PlumbBob.ForceSelectActor(me);
                SfmClean();
            }
        }

        public static object RoommateBinCheck(string what) { return SfmCheck("roommatebin", what, kSfmBin, EpSwapCount(typeof(SfmBinHook)) == 1, SfmBinForce); }
        public static object EnsorcelHomeCheck(string what) { return SfmCheck("ensorcelhome", what, kSfmHome, EpSwapCount(typeof(SfmHomeHook)) == 1, SfmHomeForce); }
    }
}
