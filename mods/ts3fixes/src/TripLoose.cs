using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Two things a trip leaves loose (docs/12692). Both ON by default, EA bug fixes, for every Sim.
    //
    // localwish: back home, a Sim met abroad exists only as a MiniSimDescription. ActiveDreamNode.RunCheckFunction lets such a target
    //   through, but CanGiveWhatForCheckFunction and StartSnubCheckFunction cast it to SimDescription and read its age without a null test.
    //   The exception leaves DreamsAndPromisesManager.Update in the middle: the retest flag stays set and no wish of this Sim runs out, wakes
    //   up or is refreshed (dnpupdateguard, when on, only keeps the exception from the sender of the game event).
    //   CelebrityIsInRomanticStcCheckFunction reads CreatedSim of a SimDescription.Find that found nothing; its one wish in the shipped trees
    //   is never shown, so it breaks the choice of a next wish, not the retest. RunCheckFunction is the one door to every check, so the answer
    //   is given there: for the three known checks the one EA's own code would give, read through IMiniSimDescription; for any other check
    //   that throws, a wish that is promised or shown stays as it is and is asked again next time (the player can cancel it), and a new
    //   candidate is not offered. One line in the log per check.
    // gifttravel: BuffInstanceJustMarried.OnSendWeddingGiftAlarmCallback notes a missed morning only when GameUtils.IsOnVacation(), which is
    //   false at university and in the future. There it looks for friends at once. Locals and fellow travellers are found, and their parcel goes
    //   to the mailbox of the household's home there; the friends left at home are not, and a morning without a parcel is lost. So EA's code runs
    //   first, and only a morning that brought no parcel is noted in GameStates.SimsToOwedWeddingGifts as EA does on vacation. EA's
    //   GiveWeddingGiftsIfOwed delivers at home and does not ask for the kind of trip. Givers drawn for a parcel that found no mailbox are
    //   taken off the list of those who have given.
    // Counters: localwish [122700-122703] would / fixed / errors / checks other than the three, gifttravel [122710-122712] would / fixed / errors.
    public static partial class Fixes
    {
        const int kTlpWish = 122700, kTlpGift = 122710;
        static readonly FieldInfo sTlpShown = typeof(DreamsAndPromisesManager).GetField("mDreamNodes", kInstAll),
            sTlpTarget = typeof(BuffJustMarried.BuffInstanceJustMarried).GetField("mTargetSimID", kInstAll),
            sTlpGiven = typeof(BuffJustMarried.BuffInstanceJustMarried).GetField("mSimsWhoHaveGivenGifts", kInstAll);
        static readonly Dictionary<string, bool> sTlpLogged = new Dictionary<string, bool>();

        static void ApplyTripLoose()
        {
            if (sTlpShown == null) AppliedLog().Add("localwish: not found: DreamsAndPromisesManager.mDreamNodes");
            else Patch(typeof(ActiveDreamNode), "RunCheckFunction", Type.EmptyTypes, typeof(TlpCheckHook), "CheckHook", "CheckOrig");
            if (sTlpTarget == null || sTlpGiven == null) AppliedLog().Add("gifttravel: not found: BuffInstanceJustMarried.mTargetSimID or mSimsWhoHaveGivenGifts");
            else Patch(typeof(BuffJustMarried.BuffInstanceJustMarried), "OnSendWeddingGiftAlarmCallback", Type.EmptyTypes, typeof(TlpGiftHook), "AlarmHook", "AlarmOrig");
        }

        // ---- localwish ----

        internal const string kTlpWhatFor = "CanGiveWhatForCheckFunction", kTlpSnub = "StartSnubCheckFunction", kTlpCeleb = "CelebrityIsInRomanticStcCheckFunction";

        // What EA's check says about this target when its age is read from the kind of description there is. False: not one of the three.
        // Their tests of the wish's owner come first in EA's code and have been passed when the cast throws.
        internal static bool TlpKnown(string check, IMiniSimDescription who, out ActiveNodeBase.CheckResult r)
        {
            r = ActiveNodeBase.CheckResult.kBecomeActive;
            if (who == null) return false;
            if (check == kTlpWhatFor)
            {
                if (who.ChildOrBelow) r = ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;
                return true;
            }
            if (check == kTlpSnub)
            {
                // Whether she is snubbed already is kept between Sims who are both here; somebody who is away is not.
                if (!who.Teen) r = who.TeenOrBelow ? ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible : ActiveNodeBase.CheckResult.kThrowAway;
                return true;
            }
            return check == kTlpCeleb;  // not here, so not in a romantic talk: EA's last answer
        }

        // The two late rules of RunCheckFunction that turn "active" into "active but not shown", lost with the exception.
        static bool TlpHidden(ActiveDreamNode n, IMiniSimDescription who)
        {
            if (GameUtils.IsAnyTravelBasedWorld() && !(who is SimDescription) && n.NodeInstance.SubjectType != DreamNodePrimitive.InputSubjectType.OutOfWorldSim) return true;
            return !n.NodeInstance.Primitive.IsValidInVacationWorld && GameUtils.IsOnVacation();
        }

        static bool TlpHeld(ActiveDreamNode n)
        {
            if (n.IsPromised) return true;
            DreamsAndPromisesManager m = n.Owner == null ? null : n.Owner.DreamsAndPromisesManager;
            List<ActiveDreamNode> shown = m == null ? null : sTlpShown.GetValue(m) as List<ActiveDreamNode>;
            return shown != null && shown.Contains(n);
        }

        static ActiveNodeBase.CheckResult TlpAnswer(ActiveDreamNode n, Exception why)
        {
            int[] c = PatchCounters();
            try
            {
                string check = n.NodeInstance.CheckFunction == null ? "none" : n.NodeInstance.CheckFunction.Method.Name;
                IMiniSimDescription who = n.Subject == null ? null : n.Subject.SimDescription;
                ActiveNodeBase.CheckResult r;
                if (TlpKnown(check, who, out r))
                {
                    if (r == ActiveNodeBase.CheckResult.kBecomeActive && TlpHidden(n, who)) r = ActiveNodeBase.CheckResult.kBecomeActiveButNonVisible;
                }
                else
                {
                    r = TlpHeld(n) ? ActiveNodeBase.CheckResult.kBecomeActive : ActiveNodeBase.CheckResult.kThrowAway;
                    c[kTlpWish + 3]++;
                }
                c[kTlpWish + 1]++;
                if (!sTlpLogged.ContainsKey(check))
                {
                    sTlpLogged[check] = true;
                    DiagLine("localwish: wish " + n.NodeInstance.PrimitiveId + ", " + check + " threw " + why.GetType().Name + "; answer " + r);
                }
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTlpWish + 2]++; return ActiveNodeBase.CheckResult.kBecomeActive; }  // keeps the wish
        }

        public class TlpCheckHook
        {
            public ActiveNodeBase.CheckResult CheckHook()
            {
                try { return CheckOrig(); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    if (!ShortcutOn("localwish")) { PatchCounters()[kTlpWish]++; throw; }
                    return TlpAnswer((ActiveDreamNode)(object)this, e);
                }
            }
            public ActiveNodeBase.CheckResult CheckOrig() { return ActiveNodeBase.CheckResult.kThrowAway; } // receives ActiveDreamNode.RunCheckFunction's original body
        }

        // ---- gifttravel ----

        // EA's own note of a missed morning, for a world it does not ask about.
        static void TlpNote(ulong id)
        {
            PairedListDictionary<ulong, int> owed = GameStates.SimsToOwedWeddingGifts;
            if (owed == null) GameStates.SimsToOwedWeddingGifts = owed = new PairedListDictionary<ulong, int>();
            if (owed.ContainsKey(id)) owed[id]++;
            else owed.Add(id, 1);
        }

        // The mail EA puts a wedding parcel into (Gift.SetGiftParametersAndPutInMailbox); null: no home or no mailbox, EA destroys the parcel.
        static List<IGameObject> TlpMail(SimDescription who)
        {
            Mailbox box = who.LotHome == null ? null : who.LotHome.FindMailbox();
            return box == null ? null : box.InvisibleObjectList;
        }

        public class TlpGiftHook
        {
            public void AlarmHook()
            {
                SimDescription who = null;
                List<IGameObject> mail = null;
                int parcels = 0, given = 0;
                try
                {
                    if (GameUtils.IsAnyTravelBasedWorld() && !GameUtils.IsOnVacation() && GameStates.HasTravelData)
                    {
                        who = SimDescription.Find((ulong)sTlpTarget.GetValue(this));
                        mail = who == null ? null : TlpMail(who);
                        if (mail != null) parcels = mail.Count;
                        List<ulong> list = (List<ulong>)sTlpGiven.GetValue(this);
                        if (list != null) given = list.Count;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTlpGift + 2]++; who = null; }
                try { AlarmOrig(); }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    // The spouse stayed at home and has no body of data here: EA reads the friends of a partner who is null. The morning is lost just the same.
                    if (who == null) throw;
                    if (!ShortcutOn("gifttravel")) { PatchCounters()[kTlpGift]++; throw; }
                }
                if (who == null) return;
                try
                {
                    if (mail != null && mail.Count > parcels) return;  // somebody in this world gave: this morning is not lost
                    if (!ShortcutOn("gifttravel")) { PatchCounters()[kTlpGift]++; return; }
                    List<ulong> list = (List<ulong>)sTlpGiven.GetValue(this);
                    if (list != null && list.Count > given) list.RemoveRange(given, list.Count - given);  // drawn, but the parcel found no mailbox
                    TlpNote(who.SimDescriptionId);
                    PatchCounters()[kTlpGift + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTlpGift + 2]++; }
            }
            public void AlarmOrig() { } // receives BuffInstanceJustMarried.OnSendWeddingGiftAlarmCallback's original body
        }
    }
}
