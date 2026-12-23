using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // After a death on a trip, and the pets' urns at a trip's start and end (docs/12222). Five switches, all ON by default. No
    // tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   tripgravehome  [113000-113002] a Sim who died on a trip has a grave at home even if nobody pocketed the urn
    //   tripwidow      [113003-113005] his spouse at home becomes a widow or widower
    //   tripdeadjob    [113006-113008] he leaves his job, school and band at home
    //   peturnplace    [113009-113011] a pet's urn that finds no room by the mailbox at a trip's start goes to the family inventory
    //   peturnhome     [113012-113014] pets' urns go back into the pocket or family inventory they were taken from
    //
    // simler90's core replaces GameStates.PostTravelingFixUp. Its body also ends the marriage and also keeps a dead Sim who has a
    // grave, so the wrap works around either body: tripwidow acts only on what the body underneath left undone (nothing there).
    public static partial class Fixes
    {
        const int kTrdGrave = 113000, kTrdWidow = 113003, kTrdJob = 113006, kTrdPlace = 113009, kTrdHome = 113012;
        const BindingFlags kTrdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TrdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TrdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TrdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TrdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // One pet's urn that EA took out of an inventory at the start of the trip. In memory only: after a save and a restart
        // abroad the urns stay by the mailbox, as EA leaves them.
        class TrdPetUrn { public ulong Pet, Owner; public Vector3 Pos; }  // Owner 0: the family inventory
        static readonly List<TrdPetUrn> sTrdPets = new List<TrdPetUrn>();
        static ulong sTrdPetHousehold;

        static void ApplyTripDeath()
        {
            if (ShortcutOn("tripgravehome"))
                Patch(typeof(Bin), "ExportHouseholdForTravel", new Type[] { typeof(Household) }, typeof(TrdExportHook), "ExportHook", "ExportOrig");
            if (ShortcutOn("tripgravehome") || ShortcutOn("tripwidow") || ShortcutOn("tripdeadjob") || ShortcutOn("peturnhome"))
                Patch(typeof(GameStates), "PostTravelingFixUp", Type.EmptyTypes, typeof(TrdBackHook), "BackHook", "BackOrig");
            if (ShortcutOn("peturnplace"))
                Patch(typeof(GameStates), "PlaceUrnstoneAtHome", new Type[] { typeof(Urnstone), typeof(Inventory), typeof(string), typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() }, typeof(TrdPlaceHook), "PlaceHook", "PlaceOrig");
            if (ShortcutOn("peturnhome"))
                Patch(typeof(GameStates), "LeavePetUrnstonesAtHome", new Type[] { typeof(Household) }, typeof(TrdLeaveHook), "LeaveHook", "LeaveOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Pocket the urn abroad? Only of a traveller who is dead and no longer in the family (a ghost who came back to it keeps his).
        internal static bool TrdPack(bool traveller, bool dead, bool inFamily, bool withFamily) { return traveller && dead && !inFamily && !withFamily; }

        // Make a grave at home? Not for a Sim lost by a failed import or given away: his travel record does not say dead.
        internal static bool TrdMake(bool recordDead, bool hasGrave, bool hasPlace) { return recordDead && !hasGrave && hasPlace; }

        // ---- shared --------------------------------------------------------------------------------------------------------

        // A field of GameStates.sTravelData (a private class), null without a trip.
        static object TrdTravel(string field)
        {
            FieldInfo f = typeof(GameStates).GetField("sTravelData", kTrdAll);
            object d = f == null ? null : f.GetValue(null);
            FieldInfo g = d == null ? null : d.GetType().GetField(field, kTrdAll);
            return g == null ? null : g.GetValue(d);
        }

        static bool TrdReturning()
        {
            object s = TrdTravel("mState");
            return s != null && s.ToString() == "EndVacation";
        }

        // By a mailbox, by the test EA uses for urns there. False: no room.
        static bool TrdByMailbox(Urnstone u, Lot lot)
        {
            Mailbox box = lot.FindMailbox();
            Vector3 pos = box != null ? box.Position : lot.Position, fwd = box != null ? box.ForwardVector : lot.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(u, ref pos, ref fwd)) return false;
            u.SetPosition(pos);
            u.SetForward(fwd);
            u.AddToWorld();
            u.OnHandToolMovement();
            return true;
        }

        static Inventory TrdFamily(Household h) { return h == null || h.SharedFamilyInventory == null ? null : h.SharedFamilyInventory.Inventory; }

        // ---- tripgravehome, abroad ---------------------------------------------------------------------------------------

        // Before the family is packed for the way home: graves of travellers who died here go into a survivor's pocket, as "Pick Up"
        // does. EA's import then gives the urn to the dead Sim at home. Returns the number of urns (pocketed, or would be).
        public static int TrdPackGraves(Household h)
        {
            List<ulong> ids = GameStates.TravelerIds;
            if (h == null || ids == null) return 0;
            Sim keeper = null;
            foreach (Sim s in h.AllActors)
                if (s != null && s.IsHuman && s.Inventory != null && ids.Contains(s.SimDescription.SimDescriptionId) && (keeper == null || (!keeper.SimDescription.TeenOrAbove && s.SimDescription.TeenOrAbove))) keeper = s;
            if (keeper == null) return 0;  // nobody goes home: the grave is made there
            int n = 0;
            foreach (ulong id in new List<ulong>(ids))
            {
                Urnstone u = Urnstone.FindGhostsGrave(id);
                if (u == null) continue;
                Inventory at = Inventory.ParentInventory(u);
                bool with = at != null && (at == TrdFamily(h) || (at.Owner is Sim && ((Sim)at.Owner).Household == h));
                if (!TrdPack(true, u.DeadSimsDescription.DeathStyle != SimDescription.DeathType.None, h.FindMember(id) != null, with)) continue;
                n++;
                if (!TrdTry("tripgravehome", kTrdGrave)) continue;
                try
                {
                    foreach (Sim s in new List<Sim>(u.ReferenceList)) s.InteractionQueue.PurgeInteractions(u);
                    Sim ghost = u.MyGhost;
                    if (ghost != null)
                    {
                        u.GhostCleanup(ghost, true);
                        ghost.Destroy();
                    }
                    if (at != null) at.RemoveByForce(u);
                    else u.RemoveFromWorld();
                    u.PlayerMoveable = true;
                    bool there = keeper.Inventory.TryToAdd(u);
                    if (!there && (at == null || !at.TryToAdd(u))) u.AddToWorld();
                    TrdDone(there, kTrdGrave);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdGrave + 2]++; }
            }
            return n;
        }

        public class TrdExportHook
        {
            public static void ExportHook(Household household)
            {
                try { if (TrdReturning()) TrdPackGraves(household); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdGrave + 2]++; }
                ExportOrig(household);
            }
            public static void ExportOrig(Household household) { }
        }

        // ---- at home -----------------------------------------------------------------------------------------------------

        // The dead travellers whose urn did not come along get a grave here, before EA would remove them for having none.
        static void TrdMakeGrave(SimDescription d)
        {
            MiniSimDescription m = MiniSimDescription.Find(d.SimDescriptionId);
            Household h = d.Household;
            Lot lot = h == null ? null : h.LotHome;
            IMausoleum[] halls = Sims3.Gameplay.Queries.GetObjects<IMausoleum>();
            if (!TrdMake(m != null && m.IsDead, Urnstone.FindGhostsGrave(d) != null, lot != null || halls.Length > 0) || !TrdTry("tripgravehome", kTrdGrave)) return;
            List<ulong> dead = (List<ulong>)TrdTravel("mDeadSims");
            bool family = false;
            foreach (SimDescription o in h == null ? new List<SimDescription>() : h.AllSimDescriptions) if (!dead.Contains(o.SimDescriptionId)) family = true;
            d.SetDeathStyle(m.mDeathStyle, false);
            Urnstone u = Urnstone.CreateGrave(d, false, true);
            if (u == null)
            {
                d.SetDeathStyle(SimDescription.DeathType.None, false);
                TrdDone(false, kTrdGrave);
                return;
            }
            u.MinuteOfDeath = (int)Math.Floor(SimClock.ConvertFromTicks(SimClock.CurrentTime().Ticks, TimeUnit.Minutes)) % 60;  // as EA for a grave without a death
            u.RemoveFromWorld();
            // A family at home: by its mailbox. Nobody left: a mausoleum, where EA puts such graves abroad.
            bool there = family && lot != null && TrdByMailbox(u, lot);
            if (!there && family && TrdFamily(h) != null) there = TrdFamily(h).TryToAdd(u);
            if (!there)
            {
                GrimReaperSituation.AddGraveToRandomMausoleum(u);
                there = Inventory.ParentInventory(u) != null || (lot != null && TrdByMailbox(u, lot));
            }
            if (!there && lot != null)
            {
                u.SetPosition(lot.Position);  // no room anywhere: rather in the way than lost
                u.AddToWorld();
                there = true;
            }
            TrdDone(there, kTrdGrave);
        }

        // The rest for a Sim whose grave was made above: the living Sim object goes, his ghost comes at night.
        static void TrdFinishGrave(SimDescription d, Urnstone u)
        {
            if (d.Household != null) return;  // EA stopped before it took him out of the family
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            MiniSimDescription m = MiniSimDescription.Find(d.SimDescriptionId);
            if (m != null) m.Instantiated = true;
            u.CreateAlarmSpawnGhost();
        }

        // The end of a marriage, engagement or relationship by death: the second half of EA's FinalizeSimDeathRelationships, which it
        // skips here together with the grief.
        static void TrdEndBond(SimDescription d)
        {
            SimDescription other = d.Partner;
            Relationship r = other == null ? null : Relationship.Get(d, other, false);
            if (r == null || !TrdTry("tripwidow", kTrdWidow)) return;
            LongTermRelationship l = r.LTR;
            if (l.HasInteractionBit(LongTermRelationship.InteractionBits.Marry))
            {
                l.RemoveInteractionBit(LongTermRelationship.InteractionBits.Marry);
                l.AddInteractionBit(LongTermRelationship.InteractionBits.Divorce);
                if (r.WeddingAnniversary != null)
                {
                    AlarmManager.Global.RemoveAlarm(r.WeddingAnniversary.AnniversaryAlarm);
                    r.WeddingAnniversary = null;
                }
                SocialCallback.BreakUpDescriptionsShared(d, other);
            }
            else if (l.HasInteractionBit(LongTermRelationship.InteractionBits.Propose))
            {
                l.RemoveInteractionBit(LongTermRelationship.InteractionBits.Propose);
                l.AddInteractionBit(LongTermRelationship.InteractionBits.BreakUp);
            }
            else if (l.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment))
            {
                l.RemoveInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment);
                l.AddInteractionBit(LongTermRelationship.InteractionBits.BreakUp);
            }
            d.ClearPartner();
            TrdDone(d.Partner == null && other.Partner != d, kTrdWidow);
        }

        static RockBand TrdBand(SimDescription d)
        {
            RockBand b = d.SkillManager == null ? null : d.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
            return b != null && b.IsBandMember(d) ? b : null;
        }

        static bool TrdWorks(SimDescription d) { return d.CareerManager != null && (d.CareerManager.Occupation != null || d.CareerManager.School != null); }

        // What EA's FinalizeSimDeath does for a death at home and the way home leaves out.
        static void TrdLeaveJob(SimDescription d)
        {
            RockBand band = TrdBand(d);
            if (!TrdWorks(d) && band == null || !TrdTry("tripdeadjob", kTrdJob)) return;
            if (d.CareerManager != null) d.CareerManager.LeaveAllJobs(Career.LeaveJobReason.kDied);
            if (band != null) band.BandMemberDied();
            d.Contactable = false;
            d.Marryable = false;
            TrdDone(!TrdWorks(d) && TrdBand(d) == null, kTrdJob);
        }

        public class TrdBackHook
        {
            public static List<SimDescription> BackHook()
            {
                List<SimDescription> dead = new List<SimDescription>();
                Dictionary<SimDescription, bool> had = new Dictionary<SimDescription, bool>();
                bool back = false;
                try
                {
                    back = TrdReturning();
                    List<ulong> ids = back ? TrdTravel("mDeadSims") as List<ulong> : null;
                    if (ids != null)
                        foreach (ulong id in new List<ulong>(ids))
                        {
                            SimDescription d = SimDescription.Find(id);
                            if (d == null) continue;
                            dead.Add(d);
                            had[d] = Urnstone.FindGhostsGrave(d) != null;
                            if (!had[d]) TrdMakeGrave(d);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdGrave + 2]++; }
                List<SimDescription> r = BackOrig();
                foreach (SimDescription d in dead)
                {
                    Urnstone u = null;
                    try
                    {
                        u = d.IsValidDescription ? Urnstone.FindGhostsGrave(d) : null;
                        if (u != null && !had[d]) TrdFinishGrave(d, u);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTrdGrave + 2]++; }
                    if (u == null || d.Household != null) continue;  // removed by EA, or not dead
                    try { TrdEndBond(d); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTrdWidow + 2]++; }
                    try { TrdLeaveJob(d); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTrdJob + 2]++; }
                }
                try { if (back) TrdPetsBack(Household.ActiveHousehold); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdHome + 2]++; }
                return r;
            }
            public static List<SimDescription> BackOrig() { return null; }
        }

        // ---- the pets' urns ----------------------------------------------------------------------------------------------

        public class TrdPlaceHook
        {
            public static void PlaceHook(Urnstone urn, Inventory inventory, string failMessage, ref Vector3 pos, ref Vector3 fwd)
            {
                PlaceOrig(urn, inventory, failMessage, ref pos, ref fwd);
                try
                {
                    if (urn.InWorld || Inventory.ParentInventory(urn) != null || !TrdTry("peturnplace", kTrdPlace)) return;
                    Inventory f = TrdFamily(Household.ActiveHousehold);
                    TrdDone((f != null && f.TryToAdd(urn)) || inventory.TryToAdd(urn), kTrdPlace);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdPlace + 2]++; }
            }
            public static void PlaceOrig(Urnstone urn, Inventory inventory, string failMessage, ref Vector3 pos, ref Vector3 fwd) { }
        }

        static bool TrdIsPetUrn(Urnstone u) { return u != null && u.DeadSimsDescription != null && u.DeadSimsDescription.IsPet; }

        public class TrdLeaveHook
        {
            public static void LeaveHook(Household household)
            {
                Dictionary<Urnstone, ulong> was = new Dictionary<Urnstone, ulong>();
                try
                {
                    sTrdPets.Clear();
                    sTrdPetHousehold = household.HouseholdId;
                    if (TrdFamily(household) != null)
                        foreach (Urnstone u in TrdFamily(household).FindAll<Urnstone>(false)) if (TrdIsPetUrn(u)) was[u] = 0;
                    foreach (Sim s in household.AllActors)
                        if (s.IsHuman)
                            foreach (Urnstone u in s.Inventory.FindAll<Urnstone>(false)) if (TrdIsPetUrn(u)) was[u] = s.SimDescription.SimDescriptionId;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdHome + 2]++; }
                LeaveOrig(household);
                try
                {
                    foreach (KeyValuePair<Urnstone, ulong> p in was)
                        if (p.Key.InWorld)
                        {
                            TrdPetUrn t = new TrdPetUrn();
                            t.Pet = p.Key.DeadSimsDescription.SimDescriptionId;
                            t.Owner = p.Value;
                            t.Pos = p.Key.Position;
                            sTrdPets.Add(t);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTrdHome + 2]++; }
            }
            public static void LeaveOrig(Household household) { }
        }

        // At the return: an urn that still stands where the trip's start put it goes back to where it was taken from. No room, a
        // ghost that is out, a Sim beside it, or its keeper gone: it stays by the mailbox.
        static void TrdPetsBack(Household h)
        {
            List<TrdPetUrn> list = new List<TrdPetUrn>(sTrdPets);
            sTrdPets.Clear();
            if (h == null || h.HouseholdId != sTrdPetHousehold) return;
            foreach (TrdPetUrn t in list)
            {
                Urnstone u = Urnstone.FindGhostsGrave(t.Pet);
                if (!TrdIsPetUrn(u) || !u.InWorld || u.UseCount != 0 || u.MyGhost != null || (u.Position - t.Pos).Length() > 0.1f) continue;
                Inventory to = TrdFamily(h);
                if (t.Owner != 0)
                {
                    SimDescription o = h.FindMember(t.Owner);
                    to = o == null || o.CreatedSim == null ? null : o.CreatedSim.Inventory;
                }
                if (to == null || !to.CanAdd(u) || !TrdTry("peturnhome", kTrdHome)) continue;
                foreach (Sim s in new List<Sim>(u.ReferenceList)) s.InteractionQueue.PurgeInteractions(u);
                u.RemoveFromWorld();
                bool there = to.TryToAdd(u);
                if (!there) u.AddToWorld();
                TrdDone(there, kTrdHome);
            }
        }
    }
}
