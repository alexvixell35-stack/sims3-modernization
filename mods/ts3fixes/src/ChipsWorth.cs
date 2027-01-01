using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // docs/12730. Four EA bugs, each with its own switch, all ON; the hooks are always in, the switches are read per call.
    //   chipprice   TraitChip.Value hides GameObject.Value, which is not virtual. BotShopRegister reads IGameObject.Value, so every chip counts as its catalogue
    //               price (600) when it is sold, when the chance of a sale is rolled and when a buyer judges the price. While these methods run, the chip's purchase
    //               price is its own value. GetValueOfSale and GetChanceOfSale are entered from EpBatch2Logic.cs, which has swapped them already.
    //   chipworth   TraitChip's ImportContent sets the name and the data but not the value: worth 0 until the next load. EA's InitializeTraitChip follows.
    //   pupilsstay  GameEntryMovingModel.Apply takes every pupil of the target list out of boarding school, also those who live there already. They are left off the
    //               list while it runs; the money is still worked out with the full list, because EA counts heads in it.
    //   singwishes  JobTypeVenueExistsInWorldCheck asks for a venue for a Sing-A-Gram too. None is needed: the wish is fine for a singer who knows that kind.
    public static partial class Fixes
    {
        const int kChwPrice = 124080, kChwTrip = 124090, kChwPupil = 124100, kChwSing = 124110;  // would / done / errors each

        const BindingFlags kChwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sChwPaid = typeof(GameObject).GetField("mPurchasedPrice", kChwAll), sChwMod = typeof(GameObject).GetField("mValueModifier", kChwAll);
        static readonly FieldInfo sChwConsigned = typeof(BotShopRegister).GetField("sConsignedObjects", kChwAll);
        static readonly Type sChwItem = typeof(BotShopRegister).GetNestedType("ConsignedObject", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sChwObj = sChwItem == null ? null : sChwItem.GetField("mObject", kChwAll);
        static readonly FieldInfo sChwList = typeof(GameEntryMovingModel).GetField("mTargetSimList", kChwAll), sChwLot = typeof(GameEntryMovingModel).GetField("mTargetLot", kChwAll);
        static readonly FieldInfo sChwLearn = typeof(SingerCareer).GetField("mLevelToLearn", kChwAll);

        static bool ChwHave(string sw, params FieldInfo[] need)
        {
            foreach (FieldInfo f in need) if (f == null) { AppliedLog().Add(sw + ": a field of the game was not found"); return false; }
            return true;
        }

        static void ApplyChipsWorth()
        {
            if (ChwHave("chipprice", sChwPaid, sChwMod, sChwConsigned, sChwObj))
            {
                Patch(typeof(BotShopRegister), "OnBoughtItem", new Type[] { typeof(Sim), typeof(IGameObject), typeof(int) }, typeof(ChwBuyHook), "BuyHook", "BuyOrig");
                Patch(typeof(BotShopRegister), "OnDailyAlarm", Type.EmptyTypes, typeof(ChwDayHook), "DayHook", "DayOrig");
            }
            Patch(typeof(TraitChip), typeof(IExportableContent).FullName + ".ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(ChwTripHook), "TripHook", "TripOrig");
            if (ChwHave("pupilsstay", sChwList, sChwLot))
            {
                Patch(typeof(GameEntryMovingModel), "Apply", Type.EmptyTypes, typeof(ChwMoveHook), "MoveHook", "MoveOrig");
                Patch(typeof(GameEntryMovingModel), "GetHouseholdFunds", new Type[] { typeof(bool) }, typeof(ChwMoveHook), "FundsHook", "FundsOrig");
            }
            if (ChwHave("singwishes", sChwLearn))
                Patch(typeof(DreamsAndPromisesDelegateFunctions), "JobTypeVenueExistsInWorldCheck", new Type[] { typeof(ActiveDreamNode) }, typeof(ChwSingHook), "SingHook", "SingOrig");
        }

        // ---- chipprice ---------------------------------------------------------------------------------------------------

        // What the chip's price was before its own value was lent to it.
        class ChwLoan { public TraitChip Chip; public int Paid, Mod; }
        // The loans that run now. The hooks keep only a number of it: EA's calls inside them may sleep, and a save made then must not
        // find a class of ours on the stack.
        static readonly List<ChwLoan> sChwLent = new List<ChwLoan>();

        internal static int ChwMark() { return sChwLent.Count; }

        static int ChwWorth(TraitChip t)
        {
            return t.Value > 0 || t.TraitChipStaticData == null ? t.Value : t.TraitChipStaticData.SellValue;  // 0 after a trip (chipworth)
        }

        // Lends nothing for no chip, no difference or the switch off. ChwBack(the mark taken before) ends it.
        static void ChwLend(object o)
        {
            TraitChip t = o as TraitChip;
            if (t == null || sChwPaid == null || sChwMod == null) return;
            int[] c = PatchCounters();
            try
            {
                int worth = ChwWorth(t);
                if (worth <= 0 || ((IGameObject)t).Value == worth) return;
                if (!ShortcutOn("chipprice")) { c[kChwPrice]++; return; }
                ChwLoan l = new ChwLoan();
                l.Chip = t;
                l.Paid = (int)sChwPaid.GetValue(t);
                l.Mod = (int)sChwMod.GetValue(t);
                sChwLent.Add(l);
                sChwPaid.SetValue(t, worth);
                sChwMod.SetValue(t, 0);
                c[kChwPrice + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kChwPrice + 2]++; }
        }

        internal static void ChwBack(int mark)
        {
            for (int i = sChwLent.Count - 1; i >= mark; i--)
            {
                ChwLoan l = sChwLent[i];
                sChwLent.RemoveAt(i);
                sChwPaid.SetValue(l.Chip, l.Paid);
                sChwMod.SetValue(l.Chip, l.Mod);
            }
        }

        // For the two hooks of EpBatch2Logic.cs: item is the register's ConsignedObject.
        internal static void ChwLendItem(object item) { if (item != null && sChwObj != null) ChwLend(sChwObj.GetValue(item)); }

        // The daily sale compares the price it got with IGameObject.Value too (moodlet Made a Good Sale), so the loan lasts for all of it.
        static void ChwLendAll()
        {
            try
            {
                IDictionary all = sChwConsigned.GetValue(null) as IDictionary;
                if (all != null)
                    foreach (object items in all.Values)
                        foreach (object item in (IEnumerable)items) ChwLendItem(item);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kChwPrice + 2]++; }
        }

        public class ChwBuyHook
        {
            public void BuyHook(Sim actor, IGameObject obj, int cost)
            {
                int mark = ChwMark();
                try { ChwLend(obj); BuyOrig(actor, obj, cost); }
                finally { ChwBack(mark); }
            }
            public void BuyOrig(Sim actor, IGameObject obj, int cost) { }
        }

        public class ChwDayHook
        {
            public static void DayHook()
            {
                int mark = ChwMark();
                try { ChwLendAll(); DayOrig(); }
                finally { ChwBack(mark); }
            }
            public static void DayOrig() { }
        }

        // ---- chipworth ---------------------------------------------------------------------------------------------------

        static void ChwUnpacked(TraitChip t)
        {
            int[] c = PatchCounters();
            try
            {
                if (t.TraitChipStaticData == null || t.Value == t.TraitChipStaticData.SellValue) return;
                if (!ShortcutOn("chipworth")) { c[kChwTrip]++; return; }
                t.InitializeTraitChip(t.TraitChipStaticData);
                c[kChwTrip + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kChwTrip + 2]++; }
        }

        public class ChwTripHook
        {
            public bool TripHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool ok = TripOrig(keys, ids, reader);
                if (ok) ChwUnpacked((TraitChip)(object)this);
                return ok;
            }
            public bool TripOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        // ---- pupilsstay --------------------------------------------------------------------------------------------------

        static object sChwModel;  // the model whose list is short now
        static Dictionary<ISimDescription, bool> sChwFull, sChwShort;

        // Pupils on this list who live in that household already.
        static List<ISimDescription> ChwPupils(Dictionary<ISimDescription, bool> list, Household home)
        {
            List<ISimDescription> l = new List<ISimDescription>();
            if (list == null || home == null) return l;
            foreach (ISimDescription i in list.Keys)
            {
                SimDescription d = i as SimDescription;
                if (d != null && d.Household == home && d.IsEnrolledInBoardingSchool()) l.Add(i);
            }
            return l;
        }

        static bool ChwTake(GameEntryMovingModel m)
        {
            int[] c = PatchCounters();
            try
            {
                Dictionary<ISimDescription, bool> full = (Dictionary<ISimDescription, bool>)sChwList.GetValue(m);
                Lot lot = (Lot)sChwLot.GetValue(m);
                List<ISimDescription> pupils = ChwPupils(full, lot == null ? null : lot.Household);
                if (pupils.Count == 0 || pupils.Count == full.Count) return false;  // an empty list means "this family is gone" to EA
                if (!ShortcutOn("pupilsstay")) { c[kChwPupil] += pupils.Count; return false; }
                Dictionary<ISimDescription, bool> rest = new Dictionary<ISimDescription, bool>();
                foreach (KeyValuePair<ISimDescription, bool> k in full) if (!pupils.Contains(k.Key)) rest.Add(k.Key, k.Value);
                sChwFull = full;
                sChwShort = rest;
                sChwModel = m;
                sChwList.SetValue(m, rest);
                c[kChwPupil + 1] += pupils.Count;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kChwPupil + 2]++; return false; }
        }

        static void ChwPut(GameEntryMovingModel m)
        {
            if (sChwModel != (object)m) return;
            if (sChwShort.Count == 0) sChwFull.Clear();  // EA clears its lists at the end
            sChwList.SetValue(m, sChwFull);
            sChwModel = null;
            sChwFull = sChwShort = null;
        }

        public class ChwMoveHook
        {
            public void MoveHook()
            {
                GameEntryMovingModel m = (GameEntryMovingModel)(object)this;
                if (!ChwTake(m)) { MoveOrig(); return; }
                try { MoveOrig(); }
                finally { ChwPut(m); }
            }
            public void MoveOrig() { }

            public int FundsHook(bool isSource)
            {
                if (sChwModel != (object)this) return FundsOrig(isSource);
                sChwList.SetValue(this, sChwFull);
                try { return FundsOrig(isSource); }
                finally { sChwList.SetValue(this, sChwShort); }
            }
            public int FundsOrig(bool isSource) { return 0; }
        }

        // ---- singwishes --------------------------------------------------------------------------------------------------

        // The place of this job in SingerCareer.mLevelToLearn; -1: no Sing-A-Gram.
        internal static int ChwGram(JobId job)
        {
            return job == JobId.SingagramCelebration ? 0 : job == JobId.SingagramCheerUp ? 1 : job == JobId.SingagramRomantic ? 2 : job == JobId.SingagramYouAreSpecial ? 3 : -1;
        }

        // Same rule as EA's SingerEventListener, which brings the jobs.
        static bool ChwSings(Sim s, int gram)
        {
            SingerCareer job = s == null ? null : s.Occupation as SingerCareer;
            int[] levels = job == null ? null : sChwLearn.GetValue(job) as int[];
            return levels != null && gram < levels.Length && job.Level >= levels[gram];
        }

        public class ChwSingHook
        {
            public static ActiveNodeBase.CheckResult SingHook(ActiveDreamNode node)
            {
                ActiveNodeBase.CheckResult r = SingOrig(node);
                int[] c = PatchCounters();
                try
                {
                    int gram = r == ActiveNodeBase.CheckResult.kThrowAway ? ChwGram((JobId)node.Subject.EnumValue) : -1;
                    if (gram < 0 || !ChwSings(node.Owner, gram)) return r;
                    if (!ShortcutOn("singwishes")) { c[kChwSing]++; return r; }
                    c[kChwSing + 1]++;
                    return ActiveNodeBase.CheckResult.kBecomeActive;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kChwSing + 2]++; return r; }
            }
            public static ActiveNodeBase.CheckResult SingOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kThrowAway; }
        }
    }
}
