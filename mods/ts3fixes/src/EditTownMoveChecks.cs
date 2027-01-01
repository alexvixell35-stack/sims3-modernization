using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // Harness checks of EditTownMove.cs (docs/12693). "force" starts a task, because EA's move waits in between; "look" reads its line. Test game only, never saved.
    // Real: EA's own Begin, Rotate, End and Cancel of EditTownModel on the family's home, in the order of Edit Town's tool, outside Edit Town's screen.
    //   edittownmail  the home is built again on its own lot, then a move to an empty lot is cancelled, then the step before a move to another world
    //   edittownmaid  the home is moved to an empty lot and back. Forced: the maid is asked for
    //   edittowncar   the same, and nobody is selected on the way back. Forced: the job of an athlete on a level with matches
    public static partial class Fixes
    {
        delegate string EtmRunFn(Household h, Lot home, IEditTownModel town);
        static string sEtmSaid, sEtmStep;
        static bool sEtmBusy;

        static object EtmCheck(string sw, string what, int slot, EtmRunFn run)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            int[] c = PatchCounters();
            if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            else if (what == "look") line += sEtmSaid ?? "at " + sEtmStep;
            else if (what != "force") line += "<force|look|result>";
            else if (sEtmBusy) line += "ready False, the last run is at " + sEtmStep + "; verdict: SETUP";
            else
            {
                Household h = Household.ActiveHousehold;
                Lot home = h == null ? null : h.LotHome;
                IEditTownModel town = Sims3.UI.Responder.Instance.EditTownModel;
                if (home == null || town == null || home.IsApartmentLot || home.IsHouseboatLot() || home.FindMailbox() == null)
                    line += "ready False: family with a home " + (home != null) + ", Edit Town " + (town != null) + ", a house with a mailbox " + (home != null && !home.IsApartmentLot && !home.IsHouseboatLot() && home.FindMailbox() != null) + "; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 5; i++) c[slot + i] = 0;
                    sEtmSaid = null;
                    sEtmStep = "start";
                    sEtmBusy = true;
                    Simulator.AddObject(new LoopTask(delegate
                    {
                        string said = "stopped at ";
                        try { said = run(h, home, town); }
                        catch (ResetException) { said = "reset at " + sEtmStep + "; verdict: SETUP"; throw; }
                        catch (Exception ex) { said = "failed at " + sEtmStep + ": " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
                        finally { sEtmBusy = false; sEtmSaid = said; DiagLine(sw + " ran: " + said); }
                    }));
                    line += "ready True";
                }
            }
            DiagLine(line);
            return line;
        }

        public static object EditTownMailCheck(string what) { return EtmCheck("edittownmail", what, kEtmMail, EtmMailRun); }
        public static object EditTownMaidCheck(string what) { return EtmCheck("edittownmaid", what, kEtmMaid, EtmMaidRun); }
        public static object EditTownCarCheck(string what) { return EtmCheck("edittowncar", what, kEtmCar, EtmCarRun); }

        // A lot of the same size that nobody owns or lives on, best without a house: the home has to fit on the way back too.
        static Lot EtmEmpty(Lot home)
        {
            Lot second = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == home || !l.IsResidentialLot || l.IsApartmentLot || l.IsHouseboatLot() || l.Household != null || l.EffectiveHousehold != null || l.VirtualSlotsFilled > 0 || !EtmSameSize(l, home)) continue;
                if (World.LotIsEmpty(l.LotId)) return l;
                second = l;
            }
            return second;
        }

        static bool EtmSameSize(Lot a, Lot b)
        {
            float ax = (a.Corners[1] - a.Corners[0]).Length(), ay = (a.Corners[2] - a.Corners[1]).Length(), bx = (b.Corners[1] - b.Corners[0]).Length(), by = (b.Corners[2] - b.Corners[1]).Length();
            return Math.Abs(Math.Min(ax, ay) - Math.Min(bx, by)) < 0.6f && Math.Abs(Math.Max(ax, ay) - Math.Max(bx, by)) < 0.6f;
        }

        // Edit Town's tool: begin, build there, end or cancel. turned: the same lot needs a real angle, "auto" builds nothing there.
        static bool EtmMoveTo(IEditTownModel town, Lot from, Lot to, bool cancel)
        {
            sEtmStep = (from == to ? "the turn" : cancel ? "the cancelled move" : "the move") + " of lot " + from.LotId.ToString("X");
            UIBinInfo info = town.FindHouseholdBinInfo(from.LotId);
            int turns;
            if (info == null || !town.BeginMoveRotateLotContents(info, to.LotId, out turns)) return false;
            LotRotationAngle angle = from == to ? LotRotationAngle.kLotRotateNone : LotRotationAngle.kLotRotateAuto;
            LotPosition place = LotPosition.kLotPositionCenter;
            bool built = false;
            Exception failed = null;
            // the tool is always closed, but not in a finally: it waits for the screen, and the game refuses to wait there
            try { built = town.RotateLotContents(ref angle, ref place); }
            catch (ResetException) { throw; }
            catch (Exception ex) { failed = ex; }
            if (cancel) town.CancelMoveRotateLotContents(); else town.EndMoveRotateLotContents();
            if (failed != null) throw failed;
            return built;
        }

        // ---- edittownmail ------------------------------------------------------------------------------------------------

        static int EtmTimes(List<IGameObject> list, IGameObject o) { int n = 0; foreach (IGameObject x in list) if (x == o) n++; return n; }

        static int EtmPapers(Mailbox b) { int n = 0; foreach (IGameObject o in b.Inventory.FindAll<IGameObject>(false)) if (o is Newspaper) n++; return n; }

        // on its way / on show / newspapers on show in all (a copy counts here)
        static string EtmSee(Lot home, IGameObject shown, IGameObject hidden)
        {
            Mailbox b = home.FindMailbox();
            return b == null ? "no mailbox" : EtmTimes(b.InvisibleObjectList, hidden) + "/" + EtmTimes(b.Inventory.FindAll<IGameObject>(false), shown) + "/" + EtmPapers(b);
        }

        static string EtmMailRun(Household h, Lot home, IEditTownModel town)
        {
            UIBinInfo info = town.FindHouseholdBinInfo(home.LotId);
            Lot empty = info == null ? null : EtmEmpty(home);
            Sim taker = EtmTaker(h);
            Mailbox first = home.FindMailbox();
            GameObject a = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as GameObject, b = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as GameObject;
            Bill bill = GlobalFunctions.CreateObjectOutOfWorld("Bill") as Bill;
            try
            {
                bool things = a is Newspaper && b is Newspaper && bill != null;
                if (info == null || empty == null || taker == null || !things || EtmPapers(first) > 0)
                    return "the house in the list " + (info != null) + ", a free lot of this size " + (empty != null) + ", a Sim for the mail " + (taker != null) + ", things " + things + ", newspapers there before " + EtmPapers(first) + "; verdict: SETUP";
                first.AddMail(a, true);
                first.AddMail(b, false);
                string before = EtmSee(home, a, b);
                if (before != "1/1/1") return "before " + before + "; verdict: SETUP";

                bool built = EtmMoveTo(town, home, home, false), other = home.FindMailbox() != first;
                string turned = EtmSee(home, a, b);
                string line = "before " + before + ", turned " + turned;
                if (!built || !other) return line + ", built anew " + built + ", another mailbox " + other + "; verdict: SETUP";

                // as at first, whatever the turn has lost
                Mailbox box = home.FindMailbox();
                EtmSweep(box, a, b);
                if (EtmTimes(box.Inventory.FindAll<IGameObject>(false), a) == 0) 
                {
                    if (!a.HasBeenDestroyed) a.Destroy();  // it went with the old mailbox
                    a = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as GameObject;
                    box.AddMail(a, true);
                }
                if (!box.InvisibleObjectList.Contains(b)) box.AddMail(b, false);
                bool there = EtmMoveTo(town, home, empty, true);
                string cancelled = EtmSee(home, a, b);
                line += ", cancelled " + cancelled;
                if (!there || h.LotHome != home) return line + ", built there " + there + ", still at home " + (h.LotHome == home) + "; verdict: SETUP";

                sEtmStep = "the step before another world";
                bill.Amount = 1;
                bill.OriginatingHousehold = h;
                box = home.FindMailbox();
                box.AddMail(bill, false);
                EtmWorld(h);
                bool pocketA = taker.Inventory.Contains(a), pocketB = taker.Inventory.Contains(b), left = box.InvisibleObjectList.Contains(bill);
                line += ", before another world in the pocket " + pocketA + "/" + pocketB + ", mailbox " + EtmSee(home, a, b) + ", bill still in it " + left;
                bool good = cancelled == "1/1/1" && left;
                return line + "; verdict: " + (good && turned == "1/1/1" && pocketA && pocketB && EtmSee(home, a, b) == "0/0/0" ? "FIXED" : good && turned.StartsWith("0/0/") && !pocketA && !pocketB ? "BROKEN" : "WRONG");
            }
            finally
            {
                Mailbox box = home.FindMailbox();
                if (box != null) EtmSweep(box, null, null);
                EtmDrop(h, box, a);
                EtmDrop(h, box, b);
                EtmDrop(h, box, bill);
            }
        }

        static void EtmSweep(Mailbox box, IGameObject keepA, IGameObject keepB)
        {
            foreach (IGameObject o in box.Inventory.FindAll<IGameObject>(false)) if (o is Newspaper && o != keepA && o != keepB) { box.Inventory.RemoveByForce(o); ((GameObject)o).Destroy(); }
        }

        static void EtmDrop(Household h, Mailbox box, GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return;
            if (box != null) { box.InvisibleObjectList.Remove(o); if (box.Inventory.Contains(o)) box.Inventory.RemoveByForce(o); }
            foreach (Sim s in h.Sims) if (s != null && s.Inventory != null && s.Inventory.Contains(o)) s.Inventory.RemoveByForce(o);
            o.Destroy();
        }

        // ---- the house there and back ------------------------------------------------------------------------------------

        // What read says on the new lot; null: the move did not happen (why). alone: nobody is selected on the way back, as when Edit Town is opened from the choice of a household.
        static string EtmThereAndBack(Household h, Lot home, IEditTownModel town, EtmReadFn read, bool alone, out string why)
        {
            Sim chosen = Sim.ActiveActor;
            why = null;
            UIBinInfo info = town.FindHouseholdBinInfo(home.LotId);
            Lot empty = info == null ? null : EtmEmpty(home);
            if (empty == null) { why = "the house in the list " + (info != null) + ", a free lot of this size False"; return null; }
            string said = null;
            bool there = false, back;
            Exception failed = null;
            // home again whatever happened, but not in a finally: the move waits
            try
            {
                there = EtmMoveTo(town, home, empty, false) && h.LotHome == empty && home.Household == null;
                if (there) said = read(home, empty);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { failed = ex; }
            try
            {
                if (alone && there) PlumbBob.ForceSelectActor(null);
                if (h.LotHome == empty) EtmMoveTo(town, empty, home, false);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { if (failed == null) failed = ex; }
            if (alone && chosen != null && Sim.ActiveActor == null) PlumbBob.ForceSelectActor(chosen);
            if (failed != null) throw failed;
            back = h.LotHome == home && empty.Household == null && home.FindMailbox() != null;
            if (there && back) return said;
            why = "moved " + there + ", home again " + back + " (" + said + ")";
            return null;
        }
        delegate string EtmReadFn(Lot old, Lot now);

        // ---- edittownmaid ------------------------------------------------------------------------------------------------

        static string EtmMaidRun(Household h, Lot home, IEditTownModel town)
        {
            Maid maid = Maid.Instance;
            bool had = maid != null && maid.IsServiceRequested(home);
            List<Service> others = EtmAsked(home);  // mail and newspaper must not count
            int more = others == null ? 0 : others.Count - (had ? 1 : 0);
            if (maid != null && !had) maid.MakeServiceRequest(home, true, ObjectGuid.InvalidObjectGuid);
            if (maid == null || !maid.IsRecurrent() || !maid.IsServiceRequested(home))
                return "a maid " + (maid != null) + ", comes again and again " + (maid != null && maid.IsRecurrent()) + ", asked for at home " + (maid != null && maid.IsServiceRequested(home)) + "; verdict: SETUP";
            bool oldAsked = false, newAsked = false;
            Lot other = null;
            string why;
            try
            {
                string said = EtmThereAndBack(h, home, town, delegate(Lot old, Lot now)
                {
                    other = now;
                    oldAsked = maid.IsServiceRequested(old);
                    newAsked = maid.IsServiceRequested(now);
                    return "asked for at the new lot " + newAsked;
                }, false, out why);
                if (said == null) return why + "; verdict: SETUP";
                bool home2 = maid.IsServiceRequested(home), other2 = maid.IsServiceRequested(other);
                // off, the old lot stays asked for, or maidmoveoutreq has cleared it: either way the family has no maid
                return said + ", at the old lot " + oldAsked + "; after the way back at home " + home2 + ", at the other lot " + other2 + "; other repeated services asked for " + more
                    + "; verdict: " + (newAsked && !oldAsked && home2 && !other2 ? "FIXED" : !newAsked ? "BROKEN" : "WRONG");
            }
            finally
            {
                if (other != null) maid.ClearServiceForLot(other);
                if (!had) maid.ClearServiceForLot(home);
                else if (!maid.IsServiceRequested(home)) maid.MakeServiceRequest(home, true, ObjectGuid.InvalidObjectGuid);
            }
        }

        // ---- edittowncar -------------------------------------------------------------------------------------------------

        static string EtmCarRun(Household h, Lot home, IEditTownModel town)
        {
            FieldInfo jobField = typeof(CareerManager).GetField("mJob", kInstAll), levelField = typeof(Career).GetField("mCurLevel", kInstAll);
            Sim me = null;
            foreach (Sim s in h.Sims) if (s != null && s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && (me == null || s.Occupation == null)) me = s;
            Career sport = CareerManager.GetStaticCareer(OccupationNames.ProfessionalSports);
            if (me == null || sport == null || sport.Locations.Count == 0 || jobField == null || levelField == null)
                return "a grown Sim " + (me != null) + ", the job " + (sport != null) + ", a stadium " + (sport != null && sport.Locations.Count > 0) + ", fields " + (jobField != null && levelField != null) + "; verdict: SETUP";
            CareerManager cm = me.CareerManager;
            object before = jobField.GetValue(cm);
            ProSports job = null;
            try
            {
                sEtmStep = "the job";
                jobField.SetValue(cm, null);  // his own job is put by, not quit
                AcquireOccupationParameters ask = new AcquireOccupationParameters(sport.Guid, sport.Locations[0], false, false);
                ask.ForceAutomaticChange = true;
                me.AcquireOccupation(ask);
                job = me.Occupation as ProSports;
                if (job == null) return "athlete False; verdict: SETUP";
                CareerLevel level = null;
                foreach (Dictionary<int, CareerLevel> branch in job.CareerLevels.Values)
                    foreach (CareerLevel l in branch.Values)
                        if (level == null && l.HasCarpool) { levelField.SetValue(job, l); if (job.HasWinLossRecordMetric()) level = l; }
                if (level == null) return "athlete True, a level with matches and a car False; verdict: SETUP";
                job.RescheduleCarpool();
                bool cars = job.GameDayPickupCarpool != null && job.GameDayTakeHomeCarpool != null && job.GameDayPickupCarpool.StartLotId == home.LotId && job.GameDayTakeHomeCarpool.DestLotId == home.LotId;
                if (!cars) return "athlete True, match cars for the home False; verdict: SETUP";
                string why, go = null, ride = null;
                bool again = false;
                ulong otherId = 0UL;
                string said = EtmThereAndBack(h, home, town, delegate(Lot old, Lot now)
                {
                    CarAt at = new CarAt(old, now);
                    go = at.Say(job.GameDayPickupCarpool == null ? 0UL : job.GameDayPickupCarpool.StartLotId);
                    ride = at.Say(job.GameDayTakeHomeCarpool == null ? 0UL : job.GameDayTakeHomeCarpool.DestLotId);
                    string work = at.Say(job.PickUpCarpool == null ? 0UL : job.PickUpCarpool.StartLotId);
                    job.RescheduleCarpool();  // for the way back the cars belong here, also with the switch off
                    again = EtmOldCar(job, now);
                    otherId = now.LotId;
                    return "on a match day: the car starts at the " + go + ", the ride home ends at the " + ride + "; on another day it starts at the " + work;
                }, true, out why);
                if (said == null) return why + "; verdict: SETUP";
                if (!again || !me.IsSelectable) return said + "; cars for the way back " + again + ", selected again " + me.IsSelectable + "; verdict: SETUP";
                CarAt back = new CarAt(otherId, home.LotId);
                string go2 = back.Say(job.GameDayPickupCarpool == null ? 0UL : job.GameDayPickupCarpool.StartLotId), ride2 = back.Say(job.GameDayTakeHomeCarpool == null ? 0UL : job.GameDayTakeHomeCarpool.DestLotId);
                bool good = go == "new lot" && ride == "new lot" && go2 == "new lot" && ride2 == "new lot", bad = go == "old lot" && ride == "old lot" && go2 == "old lot" && ride2 == "old lot";
                return said + "; after a way back with nobody selected: " + go2 + ", " + ride2 + "; verdict: " + (good ? "FIXED" : bad ? "BROKEN" : "WRONG");
            }
            finally
            {
                if (job != null) { job.RemoveCarpool(); job.LeaveJob(false, Career.LeaveJobReason.kNone); }
                jobField.SetValue(cm, before);
                Occupation own = before as Occupation;
                if (own != null) own.RescheduleCarpool();
            }
        }

        sealed class CarAt
        {
            readonly ulong mOld, mNew;
            public CarAt(Lot old, Lot now) : this(old.LotId, now.LotId) { }
            public CarAt(ulong old, ulong now) { mOld = old; mNew = now; }
            public string Say(ulong id) { return id == mNew ? "new lot" : id == mOld ? "old lot" : id == 0UL ? "(no car)" : "wrong lot"; }
        }
    }
}
