using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Harness checks of ChipsWorth.cs (docs/12730). Test game only, never saved. Own Sims, own chips, no register of the town touched.
    //   chipprice   force: EA's OnDailyAlarm with only our chip on the list (the list is put back), rolled until it is sold; the seller is a grown Sim of the family
    //               without the consignment skill, which EA gives him and the check takes away again, as the money. A second chip
    //               whose owner does not exist stays on the list: EA sells nothing of it, so its price fields can be compared after every alarm. Then EA's OnBoughtItem for a Sim of our own.
    //   chipworth   force: EA's own pack and unpack step of a chip, as Inventory uses it on a trip. No trip.
    //   pupilsstay  force: starts EA's GameEntryMovingModel.Apply in a task of its own (it may wait); look: what came of it. Two made households, an empty house.
    //   singwishes  force: EA's own node test, for a made Sim who is a singer for the length of the call, then three Sing-A-Grams for one of the wishes.
    public static partial class Fixes
    {
        delegate void ChwVoid();
        static readonly List<SimDescription> sChwMade = new List<SimDescription>();
        static readonly List<GameObject> sChwThings = new List<GameObject>();
        static Lot sChwHouse;
        static string sChwSaid;  // what the move came to; null while it runs
        static int sChwRun;      // the newest force

        static SimDescription ChwDesc(CASAgeGenderFlags age, Household h)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = "Test";
            d.LastName = "Chips";
            h.Add(d);
            sChwMade.Add(d);
            return d;
        }

        static Sim ChwSim(Household h, Vector3 at)
        {
            SimDescription d = ChwDesc(CASAgeGenderFlags.YoungAdult, h);
            Sim s = d == null ? null : d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static TraitChip ChwChip(TraitChipName name)
        {
            TraitChip t = TraitChipManager.CreateTraitChip(name);
            if (t != null) sChwThings.Add(t);
            return t;
        }

        static string ChwClean()
        {
            int bad = 0;
            List<Household> homes = new List<Household>();
            foreach (SimDescription d in sChwMade)
                try
                {
                    Household h = d.Household;
                    if (h != null && h != Household.NpcHousehold && !homes.Contains(h)) homes.Add(h);
                    if (d.IsEnrolledInBoardingSchool()) d.BoardingSchool.OnRemovedFromSchool();
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            try { if (sChwHouse != null && sChwHouse.Household != null && homes.Contains(sChwHouse.Household)) sChwHouse.MoveOut(sChwHouse.Household); }
            catch (ResetException) { throw; }
            catch (Exception) { bad++; }
            sChwHouse = null;
            foreach (SimDescription d in sChwMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (d.Household == Household.NpcHousehold) d.Household.RemoveSimKeepHousehold(d);
                    else if (d.Household != null) d.Household.Remove(d);
                    if (s != null && !s.HasBeenDestroyed) s.Destroy();
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; DiagLine("chipsworth clean: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace); }
            foreach (GameObject o in sChwThings)
                try { if (!o.HasBeenDestroyed) o.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sChwMade.Clear();
            sChwThings.Clear();
            return "test Sims and things taken away, failed " + bad;
        }

        // ---- chipprice ---------------------------------------------------------------------------------------------------

        // OnBoughtItem uses nothing of its register. A bare one will do: destroying a real one would throw away the stock of the town's shop, which all registers share.
        static BotShopRegister ChwRegister() { return (BotShopRegister)FormatterServices.GetUninitializedObject(typeof(BotShopRegister)); }

        static int sChwKept, sChwLooked;  // chips that came back from EA's code with their old price fields and price, of how many

        static string ChwState(TraitChip t) { return (int)sChwPaid.GetValue(t) + "/" + (int)sChwMod.GetValue(t) + "/" + ((IGameObject)t).Value; }

        // lent: whether the fix did change this chip's price on the way; a chip it never touched proves nothing.
        static void ChwSame(TraitChip t, string was, bool lent)
        {
            string now = ChwState(t);
            sChwLooked++;
            if (now == was && (lent || !ShortcutOn("chipprice"))) sChwKept++;
            else DiagLine("chipprice check: price fields (paid/modifier/price) " + was + " before, " + now + " after, lent " + lent);
        }

        static readonly FieldInfo sChwTries = typeof(BotShopRegister).GetField("sConsignAttempts", kChwAll), sChwAge = sChwItem == null ? null : sChwItem.GetField("mAge", kChwAll),
            sChwEarned = typeof(Consignment).GetField("mTotalAmountOfMoneyMade", kChwAll);

        // One chip sold by EA's daily alarm this many days after it was brought in: the money and whether EA calls it a good sale.
        static string ChwSell(Sim seller, TraitChipName name, int day)
        {
            TraitChip chip = ChwChip(name);
            TraitChip kept = ChwChip(name);
            if (chip == null || kept == null) return "no chip";
            object item = FormatterServices.GetUninitializedObject(sChwItem);
            sChwObj.SetValue(item, chip);
            IList items = (IList)Activator.CreateInstance(sChwConsigned.FieldType.GetGenericArguments()[1]);
            items.Add(item);
            IDictionary only = (IDictionary)Activator.CreateInstance(sChwConsigned.FieldType);
            only.Add(seller.SimDescription.SimDescriptionId, items);
            object keptItem = FormatterServices.GetUninitializedObject(sChwItem);
            sChwObj.SetValue(keptItem, kept);
            IList keptItems = (IList)Activator.CreateInstance(items.GetType());
            keptItems.Add(keptItem);
            ulong nobody = 1;
            while (SimDescription.Find(nobody) != null) nobody++;
            only.Add(nobody, keptItems);
            string keptWas = ChwState(kept), keptBad = null;
            int[] c = PatchCounters();
            bool lent = true;
            object was = sChwConsigned.GetValue(null), tries = sChwTries.GetValue(null);
            Consignment skill = seller.SkillManager.GetSkill<Consignment>(SkillNames.Consignment);
            int before = skill == null ? 0 : (int)sChwEarned.GetValue(skill);
            ChwVoid alarm = (ChwVoid)Bind(typeof(ChwVoid), null, typeof(BotShopRegister).GetMethod("OnDailyAlarm", kStaticAll));
            try
            {
                sChwConsigned.SetValue(null, only);
                sChwTries.SetValue(null, Activator.CreateInstance(sChwTries.FieldType));
                for (int i = 0; i < 300 && items.Count > 0; i++)
                {
                    sChwAge.SetValue(item, day - 1);  // EA's alarm makes it a day older first
                    int done = c[kChwPrice + 1];
                    alarm();
                    if (c[kChwPrice + 1] - done < 2) lent = false;  // both chips of the list
                    if (keptBad == null && ChwState(kept) != keptWas) keptBad = ChwState(kept);
                }
            }
            finally { sChwConsigned.SetValue(null, was); sChwTries.SetValue(null, tries); }
            if (keptBad != null) DiagLine("chipprice check: the chip left on the list was " + keptWas + " and became " + keptBad);
            ChwSame(kept, keptBad == null ? keptWas : "another", lent);
            if (items.Count > 0) return "not sold";
            skill = seller.SkillManager.GetSkill<Consignment>(SkillNames.Consignment);
            bool good = seller.BuffManager.HasElement(BuffNames.MadeGoodSale);
            seller.BuffManager.RemoveElement(BuffNames.MadeGoodSale);
            return ((int)sChwEarned.GetValue(skill) - before) + (good ? " good sale" : "");
        }

        static string ChwBuy(BotShopRegister shop, Sim buyer, TraitChipName name, int cost)
        {
            TraitChip chip = ChwChip(name);
            if (chip == null) return "no chip";
            string was = ChwState(chip);
            int done = PatchCounters()[kChwPrice + 1];
            shop.OnBoughtItem(buyer, chip, cost);
            ChwSame(chip, was, PatchCounters()[kChwPrice + 1] > done);
            string s = buyer.BuffManager.HasElement(BuffNames.GotAGoodDeal) ? "good deal" : buyer.BuffManager.HasElement(BuffNames.GotRippedOff) ? "ripped off" : "nothing";
            buyer.BuffManager.RemoveElement(BuffNames.GotAGoodDeal);
            buyer.BuffManager.RemoveElement(BuffNames.GotRippedOff);
            return s;
        }

        static string ChwPriceForce(Sim me)
        {
            if (!ChwHave("chipprice check", sChwPaid, sChwMod, sChwConsigned, sChwObj, sChwTries, sChwAge, sChwEarned)) return "fields not found; verdict: SETUP";
            TraitChip dear = ChwChip(TraitChipName.Sentience), cheap = ChwChip(TraitChipName.Cleaner);
            BotShopRegister shop = ChwRegister();
            Sim buyer = ChwSim(Household.NpcHousehold, me.Position), seller = null;
            foreach (Sim s in me.Household.Sims)
                if (seller == null && s.SimDescription.YoungAdultOrAbove && s.IsInActiveHousehold && s.SkillManager != null && s.SkillManager.GetElement(SkillNames.Consignment) == null
                    && !s.BuffManager.HasElement(BuffNames.MadeGoodSale) && !s.TraitManager.HasElement(TraitNames.SuaveSeller) && !s.TraitManager.HasElement(TraitNames.BornSalesman)) seller = s;
            if (dear == null || cheap == null || buyer == null || seller == null)
                return "chips " + (dear != null && cheap != null) + ", own buyer " + (buyer != null) + ", grown seller of the family without the consignment skill " + (seller != null) + "; verdict: SETUP";
            buyer.TraitManager.RemoveAllElements();
            string head = "Sentience " + dear.Value + " (catalogue " + ((IGameObject)dear).Value + "), Cleaner " + cheap.Value + " (catalogue " + ((IGameObject)cheap).Value + "); ";
            int a = dear.Value, b = cheap.Value, funds = me.Household.FamilyFunds;
            string s1, s2, s3;
            sChwKept = sChwLooked = 0;
            try
            {
                s1 = ChwSell(seller, TraitChipName.Sentience, 1);
                s2 = ChwSell(seller, TraitChipName.Sentience, 3);
                s3 = ChwSell(seller, TraitChipName.Cleaner, 1);
            }
            finally
            {
                seller.SkillManager.RemoveElement(SkillNames.Consignment);
                me.Household.SetFamilyFunds(funds);
            }
            string b1 = ChwBuy(shop, buyer, TraitChipName.Sentience, a), b2 = ChwBuy(shop, buyer, TraitChipName.Cleaner, b), b3 = ChwBuy(shop, buyer, TraitChipName.Sentience, a * 6 / 10);
            bool clean = sChwLooked == 6 && sChwKept == 6;
            string line = "sold: Sentience day 1 " + s1 + ", day 3 " + s2 + ", Cleaner day 1 " + s3 + "; bought: Sentience at its price " + b1 + ", Cleaner at its price " + b2 + ", Sentience at 60% " + b3;
            bool setup = a <= 700 || b <= 0 || b >= 500 || ((IGameObject)dear).Value != ((IGameObject)cheap).Value || b1 == "no chip" || b2 == "no chip" || b3 == "no chip" || s1 == "no chip" || s2 == "no chip" || s3 == "no chip" || s1 == "not sold" || s2 == "not sold" || s3 == "not sold";
            int cat = ((IGameObject)dear).Value;
            bool ea = ChwPaidFor(s1, cat, 1.7f, true) && ChwPaidFor(s2, cat, 1.1f, false) && ChwPaidFor(s3, cat, 1.7f, true) && b1 == "ripped off" && b2 == "good deal";
            bool ok = ChwPaidFor(s1, a, 1.7f, true) && ChwPaidFor(s2, a, 1.1f, false) && ChwPaidFor(s3, b, 1.7f, true) && b1 == "nothing" && b2 == "nothing" && b3 == "good deal";
            return head + line + "; chips left as they were " + sChwKept + " of " + sChwLooked + "; verdict: " + (setup ? "SETUP" : !clean ? "WRONG" : ea ? "BROKEN" : ok ? "FIXED" : "WRONG");
        }

        static bool ChwPaidFor(string said, int worth, float factor, bool good)
        {
            bool g = said.EndsWith(" good sale", StringComparison.Ordinal);
            int n;
            return g == good && int.TryParse(g ? said.Substring(0, said.Length - 10) : said, out n) && Math.Abs(n - worth * factor) <= 1.5f;
        }

        // ---- chipworth ---------------------------------------------------------------------------------------------------

        static string ChwTripForce(Sim me)
        {
            TraitChip packed = ChwChip(TraitChipName.Sentience);
            TraitChip fresh = packed == null ? null : GlobalFunctions.CreateObjectOutOfWorld(packed.TraitChipStaticData.MedatorName, ProductVersion.EP11) as TraitChip;  // as the game makes it on arrival: no name, no value
            if (fresh != null) sChwThings.Add(fresh);
            if (fresh == null || fresh.Value != 0 || fresh.TraitChipStaticData != null) return "chip " + (packed != null) + ", empty chip " + (fresh != null) + ", worth " + (fresh == null ? -1 : fresh.Value) + "; verdict: SETUP";
            BinaryWriter to = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(to);
            bool packs = ((IGameObject)packed).ExportContent(null, null, w);
            w.Close();
            to.BaseStream.Position = 0L;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(new BinaryReader(to.BaseStream));
            bool unpacks = ((IGameObject)fresh).ImportContent(null, null, r);
            r.Close();
            bool same = fresh.TraitChipName == TraitChipName.Sentience && fresh.TraitChipStaticData == packed.TraitChipStaticData;
            bool well = packs && unpacks && same && packed.Value > 0;
            return "Sentience chip packed " + packs + ", unpacked " + unpacks + ", same kind " + same + "; worth before " + packed.Value + ", after the trip " + fresh.Value
                + "; verdict: " + (!well ? "WRONG" : fresh.Value == 0 ? "BROKEN" : fresh.Value == packed.Value ? "FIXED" : "WRONG");
        }

        // ---- pupilsstay --------------------------------------------------------------------------------------------------

        static string ChwPupilForce(Sim me)
        {
            foreach (Lot l in LotManager.AllLots)
                if (sChwHouse == null && l != null && !l.IsWorldLot && l.IsResidentialLot && !l.IsApartmentLot && l.Household == null && (l.VirtualSlotHouseholds == null || l.VirtualSlotHouseholds.Count == 0)) sChwHouse = l;
            BoardingSchool.BoardingSchoolTypes school = BoardingSchool.BoardingSchoolTypes.None;
            if (BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList != null)
                foreach (object o in Enum.GetValues(typeof(BoardingSchool.BoardingSchoolTypes)))
                {
                    BoardingSchool.BoardingSchoolData data;
                    BoardingSchool.BoardingSchoolTypes t = (BoardingSchool.BoardingSchoolTypes)o;
                    if (t != BoardingSchool.BoardingSchoolTypes.None && BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.TryGetValue(t, out data)) { school = t; break; }
                }
            if (sChwHouse == null || school == BoardingSchool.BoardingSchoolTypes.None || sChwModel != null)
                return "empty house " + (sChwHouse != null) + ", a school " + (school != BoardingSchool.BoardingSchoolTypes.None) + ", no other move " + (sChwModel == null) + "; ready False";
            Household a = Household.Create(), b = Household.Create();
            a.Name = "Test Receiving";
            b.Name = "Test Moving";
            Sim parent = ChwSim(a, me.Position);
            SimDescription pupil = ChwDesc(CASAgeGenderFlags.Teen, a), mover = ChwDesc(CASAgeGenderFlags.YoungAdult, b), stays = ChwDesc(CASAgeGenderFlags.YoungAdult, b);
            if (parent == null || pupil == null || mover == null || stays == null) return "test families could not be made; ready False";
            sChwHouse.MoveIn(a);
            a.SetFamilyFunds(10000);
            b.SetFamilyFunds(20000);
            pupil.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(pupil, school);
            pupil.BoardingSchool.CurrentSchoolType = school;
            bool away = a.LotHome == sChwHouse && pupil.IsEnrolledInBoardingSchool() && pupil.CreatedSim == null && mover.CreatedSim == null && a.SharedFamilyInventory != null && b.SharedFamilyInventory != null;
            if (!away) return "home " + (a.LotHome == sChwHouse) + ", pupil away " + (pupil.CreatedSim == null) + ", family inventories " + (a.SharedFamilyInventory != null) + " " + (b.SharedFamilyInventory != null) + "; ready False";

            // The money when only one of two moves: with the full list and with ours must be the same. Nothing is applied here.
            GameEntryMovingModel part = new GameEntryMovingModel(b);
            part.SetTargetLot(sChwHouse.LotId);
            ChwShift(part, mover);
            int src = part.GetHouseholdFunds(true), dst = part.GetHouseholdFunds(false), src2 = src, dst2 = dst;
            bool listed = part.GetSims(false).ContainsKey(pupil), took = ChwTake(part);
            try { src2 = part.GetHouseholdFunds(true); dst2 = part.GetHouseholdFunds(false); }
            finally { ChwPut(part); }
            bool money = listed && took == ShortcutOn("pupilsstay") && src == src2 && dst == dst2 && src < 20000 && part.GetSims(false).ContainsKey(pupil);
            // A pupil who changes family is no case of ours.
            bool other = ChwPupils(part.GetSims(false), b).Count == 0 && ChwPupils(part.GetSims(false), a).Count == 1;

            GameEntryMovingModel all = new GameEntryMovingModel(b);
            all.SetTargetLot(sChwHouse.LotId);
            ChwShift(all, mover);
            ChwShift(all, stays);
            sChwSaid = null;
            int run = ++sChwRun;
            Simulator.AddObject(new OneShotFunctionTask(delegate { ChwMove(run, all, a, pupil, mover, me, money, other); }));
            return "pupil at school True, money of a part move same " + money + "; ready True";
        }

        static void ChwShift(GameEntryMovingModel m, SimDescription d) { m.GetSims(true).Remove(d); m.GetSims(false).Add(d, true); }  // as the window does it

        static void ChwMove(int run, GameEntryMovingModel m, Household a, SimDescription pupil, SimDescription mover, Sim me, bool money, bool other)
        {
            string s;
            try
            {
                int want = m.GetHouseholdFunds(false);
                FieldInfo from = typeof(GameEntryMovingModel).GetField("mSourceHousehold", kChwAll);
                m.Apply();
                bool done = from.GetValue(m) == null;  // EA's last line; its catch says nothing
                bool came = mover.Household == a && mover.CreatedSim != null, member = pupil.Household == a, funds = a.FamilyFunds == want && want > 20000;
                bool school = pupil.IsEnrolledInBoardingSchool(), home = pupil.CreatedSim != null;
                s = "move finished " + done + ", new member lives there " + came + ", money right " + (funds && money) + ", a pupil who moves is left to the game " + other + "; pupil of the family still hers " + member
                    + ", at school " + school + ", standing in town " + home
                    + "; verdict: " + (!done || !came || !funds || !money || !other || !member ? "WRONG" : !school && home ? "BROKEN" : school && !home ? "FIXED" : "WRONG");
            }
            catch (ResetException) { throw; }
            catch (Exception e) { s = "failed: " + e.GetType().Name + " " + e.Message + " " + e.StackTrace + "; verdict: WRONG"; }
            finally { if (PlumbBob.SelectedActor == null && me != null && !me.HasBeenDestroyed) PlumbBob.ForceSelectActor(me); }
            if (run == sChwRun) sChwSaid = s;
        }

        // ---- singwishes --------------------------------------------------------------------------------------------------

        static ActiveDreamNode ChwWish(Sim s, JobId job)
        {
            SocialNodeInstance i = DreamsAndPromisesManager.CreateOneOffDreamInstance(203586831u, 3, 0f, SocialNodeInstance.SocialAction.kActor);
            if (i == null) return null;
            ActiveNodeBase.NodeSubject about = ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.JobType, (ulong)job);
            ActiveDreamNode n = new ActiveDreamNode(s, i, null, false, about);
            n.IsOneOffNode = true;
            n.SetSubject(about);
            return n;
        }

        // EA's answer for the four kinds: "1" = offered.
        static string ChwOffers(Sim s)
        {
            string l = "";
            foreach (JobId j in new JobId[] { JobId.SingagramCelebration, JobId.SingagramCheerUp, JobId.SingagramRomantic, JobId.SingagramYouAreSpecial })
                l += ChwWish(s, j).Test() == ActiveNodeBase.CheckResult.kBecomeActive ? "1" : "0";
            return l;
        }

        static string ChwSingForce(Sim me)
        {
            Sim s = ChwSim(Household.NpcHousehold, me.Position);
            FieldInfo job = typeof(CareerManager).GetField("mJob", kInstAll), level = typeof(XpBasedCareer).GetField("mLevel", kInstAll);
            if (s == null || s.CareerManager == null || job == null || level == null || sChwLearn == null || ChwWish(s, JobId.SingagramCheerUp) == null)
                return "own Sim " + (s != null) + ", fields " + (job != null && level != null && sChwLearn != null) + ", the wish is known (Showtime) " + (s != null && ChwWish(s, JobId.SingagramCheerUp) != null) + "; verdict: SETUP";
            string none = ChwOffers(s), low, high;
            bool gig = true, counts = false;
            object was = job.GetValue(s.CareerManager), singer = FormatterServices.GetUninitializedObject(typeof(SingerCareer));
            GC.SuppressFinalize(singer);
            sChwLearn.SetValue(singer, new int[] { 1, 1, 2, 3 });  // EA's own start values
            job.SetValue(s.CareerManager, singer);
            try
            {
                level.SetValue(singer, 1);
                low = ChwOffers(s);
                level.SetValue(singer, 3);
                high = ChwOffers(s);
                foreach (JobId j in new JobId[] { JobId.GigBigShow, JobId.GigBistro, JobId.GigHangout, JobId.GigPark, JobId.GigPrivate })
                    if ((ChwWish(s, j).Test() == ActiveNodeBase.CheckResult.kBecomeActive) != PerformanceCareer.VerifyUserHasLotForJobIdType(j)) gig = false;
                ActiveDreamNode n = ChwWish(s, JobId.SingagramCheerUp);
                string steps = "";
                for (int i = 0; i < 3; i++)
                    steps += DreamsAndPromisesManager.RunFeedbackFunction(n, new PerformanceCareerEvent(EventTypeId.kCompletedGig, s, JobId.SingagramCheerUp, Lot.MetaAutonomyType.None, PerformanceMeter.PerformanceResult.Standard), true) ? "1" : "0";
                counts = steps == "001";
            }
            finally { job.SetValue(s.CareerManager, was); }
            string line = "offered (Celebration, Cheer Up, Romantic, You Are Special): no singer " + none + ", singer level 1 " + low + ", level 3 " + high + "; wishes for a gig still ask for the venue " + gig + ", three Cheer Ups fulfil the wish " + counts;
            return line + "; verdict: " + (none != "0000" || !gig || !counts ? "WRONG" : low == "0000" && high == "0000" ? "BROKEN" : low == "1100" && high == "1111" ? "FIXED" : "WRONG");
        }

        // ---- frame -------------------------------------------------------------------------------------------------------

        delegate string ChwForce(Sim me);

        static object ChwCheck(string sw, string what, int slot, ChwForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += ChwClean();
                else if (what == "look") line += sChwSaid ?? "the move is not over; ready False";
                else if (what != "force") line += "unknown word";
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    ChwClean();
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    try { line += force(me); }
                    finally { if (slot != kChwPupil) { string s = ChwClean(); if (!s.EndsWith("failed 0", StringComparison.Ordinal)) line += s + "; "; } }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object ChipPriceCheck(string what) { return ChwCheck("chipprice", what, kChwPrice, ChwPriceForce); }
        public static object ChipWorthCheck(string what) { return ChwCheck("chipworth", what, kChwTrip, ChwTripForce); }
        public static object PupilsStayCheck(string what) { return ChwCheck("pupilsstay", what, kChwPupil, ChwPupilForce); }
        public static object SingWishesCheck(string what) { return ChwCheck("singwishes", what, kChwSing, ChwSingForce); }
    }
}
