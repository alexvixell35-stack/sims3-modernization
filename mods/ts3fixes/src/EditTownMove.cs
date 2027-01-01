using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // A family's house is moved or turned in Edit Town (docs/12693). Three switches, all ON by default (EA bugs). No tuning change, nothing new in a save.
    // EA's order [verified, decompiled EditTownModel, EditTownMoveRotateTool]: BeginMoveRotateLotContents stores the lot, RotateLotContents tears the target
    // down and builds it from the store (again for each turn), then EndMoveRotateLotContents or CancelMoveRotateLotContents. The end of End is the moment at
    // which EA is done: family on the new lot, old lot torn down, selected Sim back. Quitting and saving wait until then.
    //
    //   edittownmail  [122740-122744] mail still on its way and everything on show but the bills is taken out before the lot is stored and comes back after
    //                 End or Cancel; on a move to another world the family gets it in a pocket before the export (+ things put back / things handed over)
    //   edittownmaid  [122750-122752] a repeated service (the maid) is asked for at the new lot and no longer at the empty old one
    //   edittowncar   [122760-122762] the match-day cars of an athlete are ordered anew when they still go to the old lot
    public static partial class Fixes
    {
        const int kEtmMail = 122740, kEtmMaid = 122750, kEtmCar = 122760;

        static readonly Type sEtmTown = typeof(Lot).Assembly.GetType("Sims3.Gameplay.EditTownModel");  // not public
        static readonly FieldInfo sEtmTarget = sEtmTown == null ? null : sEtmTown.GetField("mPlacementLot", kInstAll), sEtmInfo = sEtmTown == null ? null : sEtmTown.GetField("mPlacementInfo", kInstAll),
            sEtmLast = typeof(Service).GetField("mWhenLastAssignedToLot", kInstAll), sEtmRequests = typeof(Service).GetField("mLotsRequested", kInstAll),
            sEtmPickup = typeof(ProSports).GetField("mGameDayPickupCarpool", kInstAll), sEtmTakeHome = typeof(ProSports).GetField("mGameDayTakeHomeCarpool", kInstAll);

        static void ApplyEditTownMove()
        {
            // ShortcutOn("edittownmail"), ShortcutOn("edittownmaid"), ShortcutOn("edittowncar"): read when the lot is moved
            Patch(typeof(GameStates), "MoveToNewWorld", new Type[] { typeof(string), typeof(List<ulong>), typeof(bool), typeof(bool) }, typeof(EtmWorldHook), "TakeHook", "TakeOrig");
            if (sEtmTown == null || sEtmTarget == null || sEtmInfo == null) { AppliedLog().Add("edittownmail, edittownmaid, edittowncar: EditTownModel not found"); return; }
            Patch(sEtmTown, "BeginMoveRotateLotContents", new Type[] { typeof(UIBinInfo), typeof(ulong), typeof(int).MakeByRefType() }, typeof(EtmHook), "StoreHook", "StoreOrig");
            Patch(sEtmTown, "CancelMoveRotateLotContents", Type.EmptyTypes, typeof(EtmHook), "UndoHook", "UndoOrig");
            Patch(sEtmTown, "EndMoveRotateLotContents", Type.EmptyTypes, typeof(EtmHook), "DoneHook", "DoneOrig");
        }

        // ---- edittownmail ------------------------------------------------------------------------------------------------

        sealed class EtmMail
        {
            public Household Family;
            public Mailbox Box;
            public bool On;  // the switch when the lot was stored: only then the things on show are out of the box
            public List<IGameObject> Hidden, Shown = new List<IGameObject>();
        }
        static EtmMail sEtmMail;  // from the store until End or Cancel

        static bool EtmGoes(IGameObject o) { return o != null && !o.HasBeenDestroyed && !(o is Bill); }

        // The list of mail on its way is no part of a stored lot. What is on show is, but as a copy that has forgotten who sent a gift or what a letter pays.
        static void EtmTake(Lot lot)
        {
            int[] c = PatchCounters();
            try
            {
                if (sEtmMail != null) EtmBack();  // the last move broke off
                if (lot == null || lot.Household == null) return;
                Mailbox box = lot.FindMailbox();
                if (box == null || box.Inventory == null) return;
                EtmMail m = new EtmMail();
                m.Family = lot.Household;
                m.Box = box;
                m.On = ShortcutOn("edittownmail");
                m.Hidden = box.InvisibleObjectList.FindAll(EtmGoes);
                sEtmMail = m;
                if (!m.On) return;
                foreach (IGameObject o in box.Inventory.FindAll<IGameObject>(false))
                {
                    if (!EtmGoes(o) || !box.Inventory.TryToRemove(o)) continue;
                    m.Shown.Add(o);
                    o.RemoveFromWorld();  // as AddMail does: not a thing of the lot
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEtmMail + 2]++; }
        }

        static bool EtmIn(Mailbox b, IGameObject o) { return b.InvisibleObjectList.Contains(o) || b.Inventory.Contains(o); }

        static void EtmBack()
        {
            EtmMail m = sEtmMail;
            sEtmMail = null;
            if (m == null) return;
            int[] c = PatchCounters();
            try
            {
                Lot home = m.Family.LotHome;
                Mailbox to = home == null ? null : home.FindMailbox();
                if (!m.On)
                {
                    foreach (IGameObject o in m.Hidden) if (EtmGoes(o) && (to == null || !EtmIn(to, o))) { c[kEtmMail]++; break; }
                    return;
                }
                if (home != null && to == null && m.Hidden.Count + m.Shown.Count > 0) { home.EnsureLotObjects(); to = home.FindMailbox(); }  // EA's own step that gives a home its mailbox
                int n = 0, lost = 0;
                List<IGameObject> rest = new List<IGameObject>();
                foreach (IGameObject o in m.Hidden)
                {
                    if (!EtmGoes(o) || to != null && EtmIn(to, o)) continue;  // the box was not torn down
                    if (to == null) { rest.Add(o); continue; }
                    m.Box.InvisibleObjectList.Remove(o);
                    to.InvisibleObjectList.Add(o);
                    n++;
                }
                foreach (IGameObject o in m.Shown)
                {
                    if (!EtmGoes(o) || to != null && EtmIn(to, o)) continue;
                    if (to == null) { rest.Add(o); continue; }
                    if (!to.Inventory.TryToAdd(o)) to.InvisibleObjectList.Add(o);  // the carrier brings it once more
                    n++;
                }
                if (rest.Count > 0)
                {
                    int given = EtmHand(EtmTaker(m.Family), rest, m.Hidden);
                    lost = rest.Count - given;
                    n += given;
                }
                if (to != null && m.Family == Household.ActiveHousehold && GameUtils.IsAnyTravelBasedWorld())
                {
                    to.StopListenToReturnFromWorld();  // the old box gave its mail to the traveller before the trip home
                    to.ListenToReturnFromWorld();
                }
                c[kEtmMail + 3] += n;
                if (n > 0) c[kEtmMail + 1]++;
                if (lost > 0) c[kEtmMail + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEtmMail + 2]++; }
        }

        // Who gets the mail: the selected Sim, else the oldest of the family. Roommates do not move along.
        static Sim EtmTaker(Household h)
        {
            Sim best = null;
            foreach (Sim s in h.Sims)
            {
                if (s == null || s.HasBeenDestroyed || s.Inventory == null || s.SimDescription.ToddlerOrBelow || Household.RoommateManager != null && Household.RoommateManager.IsNPCRoommate(s.SimDescription)) continue;
                if (s == Sim.ActiveActor) return s;
                if (best == null || s.SimDescription.Age > best.SimDescription.Age) best = s;
            }
            return best;
        }

        // As if he had fetched it (EA's GrabMail): a gift is opened, a doll goes to its owner. EA's calls come after the pocket has taken the thing.
        // A Sim who is not selectable (another family, or nobody is selected) takes it with TryToAddTemporary: TryToAdd destroys what such a Sim gets.
        static int EtmHand(Sim who, List<IGameObject> things, List<IGameObject> hidden)
        {
            if (who == null) return 0;
            bool played = who.IsSelectable;
            int n = 0;
            List<IAmPutInMailbox> got = new List<IAmPutInMailbox>();
            foreach (IGameObject o in things)
            {
                if (!(played ? who.Inventory.TryToAdd(o) : who.Inventory.TryToAddTemporary(o))) continue;
                n++;
                IAmPutInMailbox mail = o as IAmPutInMailbox;
                if (mail == null || !played && o is ImaginaryDoll) continue;  // EA gives a doll on with TryToAdd: it stays in this pocket
                got.Add(mail);
                try
                {
                    if (hidden.Contains(o)) mail.OnEnteringMailbox();  // the step the carrier would have made
                    mail.OnRemovalFromMailbox(who);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEtmMail + 2]++; }
            }
            foreach (IAmPutInMailbox mail in got)  // after all of them, as EA does it: one message for several gems
                try { mail.OnTransferComplete(who); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEtmMail + 2]++; }
            PatchCounters()[kEtmMail + 4] += n;
            return n;
        }

        // A move to another world exports the Sims with their pockets, never the mailbox. Love letters are left out, as EA does before the trip home.
        static void EtmWorld(Household h)
        {
            int[] c = PatchCounters();
            try
            {
                Mailbox box = h == null || h.LotHome == null ? null : h.LotHome.FindMailbox();
                if (box == null || box.Inventory == null) return;
                List<IGameObject> hidden = box.InvisibleObjectList.FindAll(EtmGoes), all = new List<IGameObject>(hidden);
                all.AddRange(box.Inventory.FindAll<IGameObject>(false).FindAll(EtmGoes));
                all.RemoveAll(EtmLetter);
                if (all.Count == 0) return;
                if (!ShortcutOn("edittownmail")) { c[kEtmMail]++; return; }
                Sim who = EtmTaker(h);
                List<IGameObject> mine = new List<IGameObject>();
                if (who != null)
                    foreach (IGameObject o in all) if (hidden.Contains(o) ? box.InvisibleObjectList.Remove(o) : box.Inventory.TryToRemove(o)) mine.Add(o);
                int n = EtmHand(who, mine, hidden);
                c[n == all.Count ? kEtmMail + 1 : kEtmMail + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEtmMail + 2]++; }
        }

        static bool EtmLetter(IGameObject o) { return o is LoveLetter; }

        // ---- edittownmaid ------------------------------------------------------------------------------------------------

        // The repeated services the lot itself has asked for: mail and newspaper count as asked for on every lot, without an entry. Read before EA's end of the move: maidmoveoutreq can take them away in it.
        static List<Service> EtmAsked(Lot lot)
        {
            List<Service> list = null;
            foreach (Service s in Services.AllServices)
                try
                {
                    IDictionary asked = s == null || sEtmRequests == null ? null : sEtmRequests.GetValue(s) as IDictionary;
                    if (asked == null || !asked.Contains(lot.LotId) || !s.IsServiceRequested(lot) || !s.IsRecurrent() || s.IsServiceRequested(null)) continue;  // asked for by default (the newspaper, also when it was stopped and ordered again)
                    if (list == null) list = new List<Service>();
                    list.Add(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kEtmMaid + 2]++; }
            return list;
        }

        static void EtmMaid(List<Service> asked, Lot old, Lot now)
        {
            int[] c = PatchCounters();
            try
            {
                if (asked == null) return;
                if (!ShortcutOn("edittownmaid")) { c[kEtmMaid]++; return; }
                // a property of the played family may have its own maid
                bool empty = old.Household == null && old.VirtualSlotsFilled == 0 && old.EffectiveHousehold == null;
                bool all = true;
                foreach (Service s in asked)
                {
                    s.MakeServiceRequest(now, true, ObjectGuid.InvalidObjectGuid);
                    IDictionary last = sEtmLast == null ? null : sEtmLast.GetValue(s) as IDictionary;
                    if (last != null && last.Contains(old.LotId)) last[now.LotId] = last[old.LotId];  // she has been there today: not a second time
                    if (empty) s.ClearServiceForLot(old);
                    if (!s.IsServiceRequested(now) && !s.IsAnySimAssignedToLot(now)) all = false;
                }
                c[all ? kEtmMaid + 1 : kEtmMaid + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEtmMaid + 2]++; }
        }

        // ---- edittowncar -------------------------------------------------------------------------------------------------

        static bool EtmOldCar(ProSports job, Lot old)
        {
            return job.GameDayPickupCarpool != null && job.GameDayPickupCarpool.StartLotId == old.LotId || job.GameDayTakeHomeCarpool != null && job.GameDayTakeHomeCarpool.DestLotId == old.LotId;
        }

        // Selecting the Sim again renews the cars of every other work day, but these two only when there are none.
        // Nobody is selected when Edit Town was opened from the choice of a household: EA orders no car then, so the two are taken away and the next selection makes them.
        static void EtmNoCars(ProSports job)
        {
            if (CarpoolManager.Singleton == null || sEtmPickup == null || sEtmTakeHome == null) return;
            CarpoolManager.Singleton.RemoveCarpool(job.GameDayPickupCarpool, job);
            sEtmPickup.SetValue(job, null);
            CarpoolManager.Singleton.RemoveCarpool(job.GameDayTakeHomeCarpool, job);
            sEtmTakeHome.SetValue(job, null);
        }

        static void EtmCars(Household h, Lot old)
        {
            int[] c = PatchCounters();
            try
            {
                foreach (SimDescription d in h.SimDescriptions)
                {
                    ProSports job = d.Occupation as ProSports;
                    if (job == null || !EtmOldCar(job, old)) continue;
                    if (!ShortcutOn("edittowncar")) { c[kEtmCar]++; continue; }
                    if (d.CreatedSim != null && d.CreatedSim.IsSelectable) job.RescheduleCarpool();  // EA's step after a move by phone
                    else EtmNoCars(job);
                    c[EtmOldCar(job, old) ? kEtmCar + 2 : kEtmCar + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kEtmCar + 2]++; }
        }

        // ---- hooks -------------------------------------------------------------------------------------------------------

        public class EtmHook
        {
            public bool StoreHook(UIBinInfo info, ulong lotId, out int rotationCount)
            {
                EtmTake(info == null ? null : LotManager.GetLot(info.LotId));
                bool ok = false;
                try { ok = StoreOrig(info, lotId, out rotationCount); }
                finally { if (!ok) EtmBack(); }
                return ok;
            }
            public bool StoreOrig(UIBinInfo info, ulong lotId, out int rotationCount) { rotationCount = 0; return false; } // receives EditTownModel.BeginMoveRotateLotContents

            // Only a move to another lot can be cancelled: the house was never touched, the box still stands.
            public void UndoHook()
            {
                try { UndoOrig(); }
                finally { EtmBack(); }
            }
            public void UndoOrig() { } // receives EditTownModel.CancelMoveRotateLotContents

            public void DoneHook()
            {
                Lot old = null, now = null;
                Household h = null;
                List<Service> asked = null;
                UIBinInfo info = sEtmInfo.GetValue(this) as UIBinInfo;
                if (info != null)
                {
                    old = LotManager.GetLot(info.LotId);
                    now = sEtmTarget.GetValue(this) as Lot;
                    if (old != null && old != now && old.Household != null) { h = old.Household; asked = EtmAsked(old); }
                }
                try { DoneOrig(); }
                finally { EtmBack(); }
                if (h == null || h.LotHome != now) return;
                EtmMaid(asked, old, now);
                EtmCars(h, old);
            }
            public void DoneOrig() { } // receives EditTownModel.EndMoveRotateLotContents
        }

        public class EtmWorldHook
        {
            public static void TakeHook(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture)
            {
                EtmWorld(Household.ActiveHousehold);  // the household EA exports
                TakeOrig(newWorldName, travelerIds, wasGameSaved, packFurniture);
            }
            public static void TakeOrig(string newWorldName, List<ulong> travelerIds, bool wasGameSaved, bool packFurniture) { } // receives GameStates.MoveToNewWorld
        }
    }
}
