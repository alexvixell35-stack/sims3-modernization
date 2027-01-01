using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of KeepAlive.cs (docs/12728). Test game only, never saved. Every "force" can be asked again.
    // A hook that is not in place or a member that is not found makes the verdict WRONG in both arms.
    //   keeptimers   EA's SetObjectToReset on a bought fish bowl and on the stadium and the school, whichever of the two nobody uses; counts their timers before and
    //                after. Waits (SETUP) until the bowl and at least one of the two are free. Deleted timers are added again in the same step.
    //   newpetname   EA's last step of a unicorn's invitation, and EA's last step of an adoption with a neighbour's pet. The purchase of a horse needs two windows of
    //                the player: only our own step after them is called.
    //   botdoctor    EA's test of the four talks for a Plumbot with the chip, one without it, and a human.
    public static partial class Fixes
    {
        delegate string KtmForce(Sim me);
        static Household sKtmHome, sKtmWild;
        static readonly List<Sim> sKtmSims = new List<Sim>();
        static FishBowlBase sKtmFish;
        static List<FishBowlBase> sKtmOldBowls;  // at home before one is bought
        static string sKtmSaid, sKtmSaidArm;     // the verdict of this arm: asked again, the same answer

        public static object KeepTimersCheck(string what) { return KtmCheck("keeptimers", what, kKtm, null, KtmForceReset); }
        public static object NewPetNameCheck(string what) { return KtmCheck("newpetname", what, kNpn, NpnMake, NpnForce); }
        public static object BotDoctorCheck(string what) { return KtmCheck("botdoctor", what, kBtd, BtdMake, BtdForce); }

        static object KtmCheck(string sw, string what, int slot, KtmForce make, KtmForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = sw == "botdoctor" ? EpLive(null, 0, "mActorTraitsRequired", sBtdNeeds, typeof(List<TraitNames>)) : CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += KtmClean(false);
                else if (what == "end") line += KtmClean(sw == "keeptimers" && !ShortcutOn(sw));  // the bought bowl is needed in the second arm too
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make") { KtmClean(false); line += make == null ? "ready True" : make(me); }
                else if (what == "before")
                {
                    sKtmOldBowls = new List<FishBowlBase>(me.LotHome.GetObjects<FishBowlBase>());
                    line += "fish bowls at home counted";
                }
                else if (live.Length > 0) line += "not in place: " + live + "; verdict: WRONG";
                else if (sw == "keeptimers" && sKtmSaid != null && sKtmSaidArm == (ShortcutOn(sw) ? "on" : "off")) line += sKtmSaid;  // with the counters of that time
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static Household KtmHouse(ref Household h)
        {
            if (h == null) h = Household.Create(false);
            return h;
        }

        static Sim KtmAdd(SimDescription d, Household h, string first, string last, Vector3 near)
        {
            if (d == null) return null;
            d.FirstName = first;
            d.LastName = last;
            h.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) return null;
            sKtmSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim KtmHuman(Household h, string first, string last, Vector3 near)
        {
            return KtmAdd(Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), h, first, last, near);
        }

        // A test household without members stays in the simulator until it is destroyed.
        static int KtmHouseAway(Household h)
        {
            if (h == null || h.HasBeenDestroyed) return 0;
            try { h.Destroy(); return 0; }
            catch (ResetException) { throw; }
            catch (Exception) { return 1; }
        }

        static string KtmClean(bool keepBowl)
        {
            int bad = 0, n = sKtmSims.Count;
            // The switch is on by default but still off when a check stopped half way: the talks go back to what the game started with, uncounted.
            if (sBtdNeeds != null)
            {
                int[] c = PatchCounters();
                int w = c[kBtd], f = c[kBtd + 1], e = c[kBtd + 2];
                BtdPass(true);
                c[kBtd] = w; c[kBtd + 1] = f; c[kBtd + 2] = e;
            }
            foreach (Sim s in sKtmSims)
                try
                {
                    SimDescription d = s.SimDescription;
                    if (d == null) continue;
                    if (!s.HasBeenDestroyed) s.Destroy();
                    if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sKtmSims.Clear();
            bad += KtmHouseAway(sKtmHome) + KtmHouseAway(sKtmWild);
            sKtmHome = sKtmWild = null;
            sNpnUnicorn = sNpnLitter = sNpnHorse = sNpnOwn = sNpnStays = null;
            sBtdDoctor = sBtdPlain = sBtdHuman = sBtdSick = null;
            sKtmSaid = sKtmSaidArm = null;
            if (keepBowl) return n + " test Sims taken away, failed " + bad;
            try { if (sKtmFish != null && !sKtmFish.HasBeenDestroyed) sKtmFish.Destroy(); }
            catch (ResetException) { throw; }
            catch (Exception) { bad++; }
            sKtmFish = null;
            sKtmOldBowls = null;
            return n + " test Sims taken away, failed " + bad;
        }

        // ---- keeptimers ------------------------------------------------------------------------------------------------
        // The timers of this object in its lot's manager that a reset deletes: on the list / its look changes (EA adds those again itself).
        // entries: how often their handles are in the owner index, once per timer in EA's code.
        static List<object> KtmTimers(GameObject o, out int looks, out int entries)
        {
            looks = entries = 0;
            List<object> l = new List<object>();
            AlarmManager m = o.LotCurrent.AlarmManager;
            string[] names = KtmNames(o);
            List<AlarmHandle> seen = new List<AlarmHandle>();
            IDictionary idx = (IDictionary)sSraIndex.GetValue(m), tm = (IDictionary)sSraTimers.GetValue(m);
            if (names == null || !idx.Contains(o)) return l;
            foreach (AlarmHandle h in (IEnumerable)idx[o])
            {
                if (!tm.Contains(h)) continue;
                if (KtmListed(tm[h], names) > 0) entries++;
                if (seen.Contains(h)) continue;
                seen.Add(h);
                foreach (object t in (IEnumerable)tm[h])
                {
                    Delegate cb = (Delegate)sSraCallBack.GetValue(t);
                    if (cb == null || (AlarmType)sSraType.GetValue(t, null) == AlarmType.AlwaysPersisted) continue;
                    if (Array.IndexOf(names, cb.Method.Name) >= 0) l.Add(t);
                    else if (cb.Method.Name == "ChangeVisualState") looks++;
                }
            }
            return l;
        }

        static object KtmOf(object timer, string field)
        {
            Type t = timer.GetType();
            if (t.GetField(field, kInstAll) != null) return t.GetField(field, kInstAll).GetValue(timer);
            return t.GetProperty(field, kInstAll).GetValue(timer, null);
        }

        // Why this object can't be reset for the test now; null when it can. An idle one without timers can: that is the bug itself, or a broken test.
        static string KtmBusy(GameObject o)
        {
            if (o == null) return "none";
            if (o.LotCurrent == null || o.LotCurrent.AlarmManager == null) return "on no lot";
            if (o.ActorsUsingMe.Count + o.ReferenceList.Count > 0) return "in use";
            int looks, entries;
            foreach (object t in KtmTimers(o, out looks, out entries))
            {
                string cb = ((Delegate)sSraCallBack.GetValue(t)).Method.Name;
                if (cb == "GameScoreUpdate" || cb == "StartConcert" || cb == "StopConcert") return "a show is on";
            }
            return null;
        }

        static string KtmOne(string name, GameObject o, ref int lost, ref int kept, ref int wrong)
        {
            int looks, looksAfter, entries, entriesAfter;
            List<object> before = KtmTimers(o, out looks, out entries);
            if (before.Count == 0) { wrong++; return name + ": nobody is there and its daily timers are gone already; "; }
            // EA empties a deleted timer, so what is needed to add it again is read first
            List<object[]> copy = new List<object[]>();
            foreach (object t in before)
            {
                long ticks = ((DateAndTime)KtmOf(t, "AlarmDateAndTime")).Ticks - SimClock.CurrentTime().Ticks;
                copy.Add(new object[] { sSraCallBack.GetValue(t), SimClock.ConvertFromTicks(ticks, TimeUnit.Minutes), KtmOf(t, "RepeatLength"), KtmOf(t, "UnitOfTime"), sSraType.GetValue(t, null) });
            }
            int[] c = PatchCounters();
            int seen = c[kKtm] + c[kKtm + 1];
            o.SetObjectToReset();
            seen = c[kKtm] + c[kKtm + 1] - seen;
            int after = KtmTimers(o, out looksAfter, out entriesAfter).Count;
            if (after == 0)
            {
                lost++;
                foreach (object[] a in copy)
                    o.LotCurrent.AlarmManager.AddAlarmRepeating(Math.Max(0f, (float)a[1]), TimeUnit.Minutes, (AlarmTimerCallback)a[0], (float)a[2], (TimeUnit)a[3], "put back by the check", (AlarmType)a[4], o);
            }
            else if (after == before.Count) kept++;
            else wrong++;
            string odd = "";
            if (looksAfter > looks) odd += " (look changes doubled)";
            if (seen != before.Count) odd += " (the reset asked for " + seen + " timers)";  // else "kept" would also be said when no reset ran
            if (entries != before.Count || entriesAfter != after) odd += " (owner index " + entries + " to " + entriesAfter + ")";
            if (odd.Length > 0) wrong++;
            return name + ": timers " + before.Count + " to " + after + ", look changes " + looks + " to " + looksAfter + odd + "; ";
        }

        static T KtmFirst<T>() where T : GameObject
        {
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (!o.HasBeenDestroyed && o.LotCurrent != null) return o;
            return null;
        }

        static string KtmForceReset(Sim me)
        {
            if (sKtmFish == null || sKtmFish.HasBeenDestroyed)
            {
                sKtmFish = null;
                // the one bought for this check: not there before, the newest at home
                foreach (FishBowlBase b in me.LotHome.GetObjects<FishBowlBase>())
                    if (!b.HasBeenDestroyed && (sKtmOldBowls == null || !sKtmOldBowls.Contains(b)) && (sKtmFish == null || b.ObjectId.Value > sKtmFish.ObjectId.Value)) sKtmFish = b;
            }
            Stadium stadium = KtmFirst<Stadium>();
            SchoolRabbitHole school = KtmFirst<SchoolRabbitHole>();
            string noStadium = KtmBusy(stadium), noSchool = KtmBusy(school), noBowl = KtmBusy(sKtmFish);
            if (noBowl != null || noStadium != null && noSchool != null)  // nothing is reset yet
                return "fish bowl: " + (noBowl ?? "free") + "; stadium: " + (noStadium ?? "free") + "; school: " + (noSchool ?? "free") + "; needed: the bowl and one building; verdict: SETUP";
            int lost = 0, kept = 0, wrong = 0;
            string line = (noStadium == null ? KtmOne("stadium", stadium, ref lost, ref kept, ref wrong) : "stadium: " + noStadium + ", not tested; ")
                + (noSchool == null ? KtmOne("school", school, ref lost, ref kept, ref wrong) : "school: " + noSchool + ", not tested; ")
                + KtmOne("fish bowl", sKtmFish, ref lost, ref kept, ref wrong);
            sKtmSaidArm = ShortcutOn("keeptimers") ? "on" : "off";
            return sKtmSaid = line + "tested:" + (noStadium == null ? " stadium" : "") + (noSchool == null ? " school" : "") + " bowl; verdict: "
                + (wrong > 0 || lost > 0 && kept > 0 ? "WRONG" : lost > 0 ? "BROKEN" : "FIXED");
        }

        // ---- newpetname ------------------------------------------------------------------------------------------------
        static Sim sNpnUnicorn, sNpnLitter, sNpnHorse, sNpnOwn, sNpnStays;

        static Sim NpnPet(CASAgeGenderFlags species, bool unicorn, string first, Vector3 near)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d != null && unicorn) d.OccultManager.AddOccultType(OccultTypes.Unicorn, true, false, false);
            return KtmAdd(d, KtmHouse(ref sKtmWild), first, "Stranger", near);
        }

        static string NpnMake(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
            Vector3 at = me.LotHome.EntryPoint();
            KtmHouse(ref sKtmHome);
            Sim a = KtmHuman(sKtmHome, "Ann", "Family", at), b = KtmHuman(sKtmHome, "Bea", "Partner", at);
            sNpnUnicorn = NpnPet(CASAgeGenderFlags.Horse, true, "Uni", at);
            sNpnLitter = NpnPet(CASAgeGenderFlags.Cat, false, "Kit", at);
            sNpnHorse = NpnPet(CASAgeGenderFlags.Horse, false, "Hop", at);
            sNpnOwn = NpnPet(CASAgeGenderFlags.Cat, false, "Own", at);
            sNpnStays = NpnPet(CASAgeGenderFlags.Cat, false, "Sta", at);
            return "ready " + (a != null && b != null && sNpnUnicorn != null && sNpnLitter != null && sNpnHorse != null && sNpnOwn != null && sNpnStays != null);
        }

        static void NpnTo(Sim pet, Household h, string last)
        {
            SimDescription d = pet.SimDescription;
            if (last != null) d.LastName = last;
            if (object.ReferenceEquals(d.Household, h)) return;
            if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
            if (h != null) h.Add(d);
        }

        static string NpnForce(Sim me)
        {
            if (sKtmSims.Count != 7 || sNpnUnicorn == null) return "the test family is not there; verdict: SETUP";
            foreach (Sim s in sKtmSims) if (s.HasBeenDestroyed || s.SimDescription == null) return "a test Sim is gone; verdict: SETUP";
            Sim ann = sKtmSims[0];
            foreach (Sim p in new Sim[] { sNpnUnicorn, sNpnLitter, sNpnHorse, sNpnOwn, sNpnStays }) NpnTo(p, sKtmWild, "Stranger");
            sNpnOwn.SimDescription.LastName = "Partner";
            bool can = sNpnUnicorn.IsUnicorn && ann.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Horse);
            if (!can) return "is a unicorn " + sNpnUnicorn.IsUnicorn + ", room in the family " + ann.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Horse) + "; verdict: SETUP";
            NpnTo(sNpnUnicorn, null, null);  // a wild unicorn leaves its pool's household just before
            SocialCallback.OnUnicornInviteAccept(ann, sNpnUnicorn, null, null, null);
            bool joined = object.ReferenceEquals(sNpnUnicorn.Household, ann.Household);
            NpnTo(sNpnLitter, ann.Household, null);
            bool ended = PetAdoption.PetAdoptionEnd(sNpnLitter, ann, false);
            NpnName(ann, sNpnHorse.SimDescription);
            NpnTo(sNpnOwn, ann.Household, null);
            PetAdoption.PetAdoptionEnd(sNpnOwn, ann, false);
            PetAdoption.PetAdoptionEnd(sNpnStays, ann, false);  // did not join
            string u = sNpnUnicorn.SimDescription.LastName, l = sNpnLitter.SimDescription.LastName, h = sNpnHorse.SimDescription.LastName, o = sNpnOwn.SimDescription.LastName, n = sNpnStays.SimDescription.LastName;
            string line = "Ann Family: unicorn joined " + joined + ", surname " + u + "; neighbour's pet joined " + ended + ", surname " + l + "; our step after a purchase (not the purchase): " + h
                + "; pet with the partner's surname: " + o + "; pet that did not join: " + n + "; verdict: ";
            if (!joined || !ended) return line + "SETUP";
            bool control = o == "Partner" && n == "Stranger";
            return line + (control && u == "Stranger" && l == "Stranger" && h == "Stranger" ? "BROKEN" : control && u == "Family" && l == "Family" && h == "Family" ? "FIXED" : "WRONG");
        }

        // ---- botdoctor -------------------------------------------------------------------------------------------------
        static Sim sBtdDoctor, sBtdPlain, sBtdHuman, sBtdSick;

        static string BtdMake(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP11) || !GameUtils.IsInstalled(ProductVersion.EP2)) return "Into the Future or Ambitions is not installed; verdict: SETUP";
            Vector3 at = me.LotHome.EntryPoint();
            // On the game's list of households: a chip looks for its Plumbot there (SimDescription.Find), and without him it gives no trait and says nothing.
            if (sKtmHome == null) { sKtmHome = Household.Create(); sKtmHome.Name = "Testdoctor"; }
            sBtdDoctor = KtmAdd(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid), sKtmHome, "Doc", "", at);
            sBtdPlain = KtmAdd(OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid), sKtmHome, "Plain", "", at);
            sBtdHuman = KtmHuman(sKtmHome, "Hanna", "Human", at);
            sBtdSick = KtmHuman(sKtmHome, "Sick", "Human", at);
            if (sBtdDoctor == null || sBtdPlain == null || sBtdHuman == null || sBtdSick == null) return "ready False: Plumbot doctor " + (sBtdDoctor != null) + ", other Plumbot " + (sBtdPlain != null) + ", human " + (sBtdHuman != null) + ", patient " + (sBtdSick != null);
            TraitChip chip = TraitChipManager.CreateTraitChip(TraitChipName.Professional);
            bool put = chip != null && sBtdDoctor.SimDescription.TraitChipManager.AddTraitChip(chip, 0);
            bool owner = sBtdDoctor.SimDescription.TraitChipManager.Owner == sBtdDoctor.SimDescription;
            bool has = sBtdDoctor.HasTrait(TraitNames.ProfessionalChip), bot = sBtdDoctor.HasTrait(TraitNames.RobotHiddenTrait), bot2 = sBtdPlain.HasTrait(TraitNames.RobotHiddenTrait), none = !sBtdPlain.HasTrait(TraitNames.ProfessionalChip);
            return "ready " + (put && owner && has && bot && bot2 && none) + ": chip made " + (chip != null) + ", put in " + put + ", the chip finds its Plumbot " + owner + ", he has its trait " + has
                + ", both are Plumbots " + (bot && bot2) + ", the other has no such trait " + none;
        }

        static InteractionTestResult BtdAsk(ActionData a, Sim doctor)
        {
            GreyedOutTooltipCallback tip = null;
            return a.Test(doctor, sBtdSick, false, null, ref tip);
        }

        static string BtdForce(Sim me)
        {
            foreach (Sim s in new Sim[] { sBtdDoctor, sBtdPlain, sBtdHuman, sBtdSick }) if (s == null || s.HasBeenDestroyed || s.SimDescription == null) return "a test Sim is gone; verdict: SETUP";
            if (!sBtdDoctor.HasTrait(TraitNames.ProfessionalChip) || !sBtdPlain.HasTrait(TraitNames.RobotHiddenTrait)) return "the Plumbots have not the right chips; verdict: SETUP";
            BtdUndo();
            InteractionTestResult[] human = new InteractionTestResult[sBtdTalks.Length];
            for (int i = 0; i < sBtdTalks.Length; i++)
            {
                ActionData a = ActionData.Get(sBtdTalks[i]);
                if (a == null) return "no talk " + sBtdTalks[i] + "; verdict: SETUP";
                if (a.ActorTraitsRequired != null && a.ActorTraitsRequired.Count > 0) return sBtdTalks[i] + " lists traits already (tuning mod); verdict: SETUP";
                human[i] = BtdAsk(a, sBtdHuman);
            }
            BtdPass();  // the step after a load
            int refused = 0, same = 0, wrong = 0;
            string line = "";
            for (int i = 0; i < sBtdTalks.Length; i++)
            {
                ActionData a = ActionData.Get(sBtdTalks[i]);
                InteractionTestResult doc = BtdAsk(a, sBtdDoctor), plain = BtdAsk(a, sBtdPlain), now = BtdAsk(a, sBtdHuman);
                if (now != human[i] || now == InteractionTestResult.Social_AD_MissingTrait || plain != InteractionTestResult.Social_AD_MissingTrait) wrong++;
                else if (doc == InteractionTestResult.Social_AD_MissingTrait) refused++;
                else if (doc == now) same++;
                else wrong++;
                line += sBtdTalks[i] + ": Plumbot with the chip " + doc + ", without " + plain + ", human " + now + "; ";
            }
            return line + "verdict: " + (wrong > 0 || refused > 0 && same > 0 ? "WRONG" : refused > 0 ? "BROKEN" : "FIXED");
        }
    }
}
