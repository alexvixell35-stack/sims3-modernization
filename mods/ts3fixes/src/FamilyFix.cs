using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Family-tie, moving-money and paparazzi fixes (docs/2030). Five EA defects, each behind a base switch (default on, never
    // a household, selected or unknown-scope Sim, nor the active household's money) and an `...hh` switch that widens it.
    // simler90's core has the same code in every place [verified, decompiled; his MakeSimStuff birth path sets no
    // relationship]. Rules: FamilyFixCore.cs, tools/selftest/familyfix. Nothing saved.
    // Counters (block 22760-22799): per fix a would slot (the bug case seen while the runtime switch is off: EA's answer
    // kept; the detection is read-only and runs the same way on and off) and a fixed slot: [22760/22761] marrymovefunds,
    // [22762/22763] movesharegiver, [22764/22765] inlawmarriedonly, [22766/22767] newbornparentltr, [22768/22769]
    // paparazzizeroweight; [22770] errors of all five. FamilyFixCheck "status" / "result [<switch>]" read them.
    //
    // 1. marrymovefunds: the marriage move keeps Math.Min(FamilyFunds, kMaxMoneyTransferredNormal / Rich) as the NPC
    //    family's base and subtracts EA's transfer from it: a family with 30000 and three members ends with 0. For the
    //    source side of GetHouseholdFunds the hook hands EA's own method the real funds (the field is put back after), so
    //    the transfer is EA's to the coin. EA's target side then adds the share of the capped base again (6000 of a family's
    //    16532 in play): with hh the player's household gains EA's source-side transfer instead, what the family loses.
    //    hh (default on): that target side (the player's household is the target of every marriage), and the source side
    //    when the family is or becomes the player's household.
    // 2. movesharegiver: GetHouseholdFunds caps the per-person share at 1 / members of the source household on the source
    //    side and of the target household on the target side, whoever gives. In the two branches where that is the
    //    receiving household, the hook redoes EA's transfer with the giving household's share. The player's household is
    //    in every marriage and ask-to-move-in, so the hh switch does the work here.
    // 3. inlawmarriedonly: Genealogy.IsUncle, IsFatherSideUncle, IsMotherSideUncle and IsSiblingInLaw take any
    //    `sibling.Spouse == x`; Spouse is also the steady (BGFriend) and engaged (Fiance) partner. After EA's answer (true
    //    only) the walk runs again with PartnerType.Marriage on that link. The two side-uncle methods are hooked by
    //    uncleguard (RelAlarmGuard.cs), which calls FfmInLaw.
    // 4. newbornparentltr: only a home birth makes the mother a Friend of the baby (Pregnancy.HaveBabyHome); the hospital
    //    birth gets nothing. After EA's CreateNewborns the Sim who gives birth (Pregnancy.Mom, whatever the gender) goes
    //    through EA's LongTermRelationship.ForceIncreaseState(mom, baby, Friend): raised when below Friend, never lowered.
    //    The father is never touched (EA sets no father relationship at a human birth).
    // 5. paparazzizeroweight: RolePaparazzi.GetRandomHighCelebrityLevelLot with every lot weight 0 gets the first lot of
    //    LotManager.AllLots from RandomUtil's weighted pick, every 2 hours, for every paparazzo. The weights EA's
    //    CalculateLotCelebrityLevel returns are summed in a hook on it; with a total of 0 the paparazzo keeps its lot, or
    //    goes to a random community lot when it is on none.
    public static partial class Fixes
    {
        static readonly FieldInfo sFfmMarriage = typeof(GameplayMovingModel).GetField("mbForMarriage", kInstAll);
        static readonly FieldInfo sFfmForeign = typeof(GameplayMovingModel).GetField("mbSourceForeignHousehold", kInstAll);
        static readonly FieldInfo sFfmNewSource = typeof(GameplayMovingModel).GetField("mNewSourceFunds", kInstAll);
        static readonly FieldInfo sFfmNewTarget = typeof(GameplayMovingModel).GetField("mNewTargetFunds", kInstAll);
        static bool sFfmPapOn;
        static float sFfmPapSum;
        const int kFfmMarryWould = 22760, kFfmMarry = 22761, kFfmShareWould = 22762, kFfmShare = 22763, kFfmInLawWould = 22764,
            kFfmInLaw = 22765, kFfmBirthWould = 22766, kFfmBirth = 22767, kFfmPapWould = 22768, kFfmPap = 22769, kFfmErrors = 22770;
        static int sFfmErrors;  // errors of the released v0.3.6 bodies kept as *_v036 below (never run by live code)

        static string FfmMissing()
        {
            return (sFfmMarriage == null ? " GameplayMovingModel.mbForMarriage" : "") + (sFfmForeign == null ? " GameplayMovingModel.mbSourceForeignHousehold" : "")
                + (sFfmNewSource == null ? " GameplayMovingModel.mNewSourceFunds" : "") + (sFfmNewTarget == null ? " GameplayMovingModel.mNewTargetFunds" : "");
        }

        static void ApplyFamilyFix()
        {
            Patch(typeof(Genealogy), "IsUncle", new Type[] { typeof(Genealogy), typeof(Genealogy) }, typeof(FfmGenealogyHook), "UncleHook", "UncleOrig");
            Patch(typeof(Genealogy), "IsSiblingInLaw", new Type[] { typeof(Genealogy), typeof(Genealogy) }, typeof(FfmGenealogyHook), "InLawHook", "InLawOrig");
            Patch(typeof(Pregnancy), "CreateNewborns", new Type[] { typeof(float), typeof(bool), typeof(bool) }, typeof(FfmBirthHook), "BirthHook", "BirthOrig");
            Patch(typeof(RolePaparazzi), "GetRandomHighCelebrityLevelLot", Type.EmptyTypes, typeof(FfmPapHook), "PickHook", "PickOrig");
            Patch(typeof(RolePaparazzi), "CalculateLotCelebrityLevel", new Type[] { typeof(Lot) }, typeof(FfmPapHook), "LevelHook", "LevelOrig");
            string missing = FfmMissing();
            if (missing.Length == 0) Patch(typeof(GameplayMovingModel), "GetHouseholdFunds", new Type[] { typeof(bool) }, typeof(FfmFundsHook), "FundsHook", "FundsOrig");
            else AppliedLog().Add("marrymovefunds, movesharegiver: not found:" + missing);
        }

        // ---- 1. marrymovefunds / 2. movesharegiver -------------------------------------------------------------------
        static bool FfmAnyPlayer(Dictionary<ISimDescription, bool> list)
        {
            if (list == null) return false;
            foreach (ISimDescription d in list.Keys)
                if (IsPlayerDesc(d as SimDescription)) return true;
            return false;
        }

        // EA's GameEntryMovingModel.CountSimsIncludingPregnancy(set): a pregnant Sim counts twice.
        static int FfmCount(Dictionary<ISimDescription, bool> list)
        {
            int n = 0;
            foreach (ISimDescription d in list.Keys) n += d.IsPregnant ? 2 : 1;
            return n;
        }

        // EA's GameplayMovingModel.GetMaxMoneyTransferred.
        static int FfmMax(Household h)
        {
            return h != null && h.Sims.Count > 0 && h.Sims[0].IsRich ? GameplayMovingModel.kMaxMoneyTransferredRich : GameplayMovingModel.kMaxMoneyTransferredNormal;
        }

        static bool FfmMarryReal(object m, Household src, Dictionary<ISimDescription, bool> srcList, bool srcActive, int eaBase, out int real)
        {
            real = eaBase;
            if (src == null) return false;
            int funds = src.FamilyFunds;
            if (!FamilyFixCore.MarryBaseSwap((bool)sFfmMarriage.GetValue(m), (bool)sFfmForeign.GetValue(m), src == Household.NpcHousehold, funds, eaBase)) return false;
            if (!ShortcutOn("marrymovefunds")) { PatchCounters()[kFfmMarryWould]++; return false; }  // runtime switch off: EA's capped base kept
            bool player = srcActive || Household.ActiveHousehold == null || src == Household.ActiveHousehold || FfmAnyPlayer(srcList);
            if (!FamilyFixCore.Applies(ShortcutOn("marrymovefunds"), ShortcutOn("marrymovefundshh"), player)) return false;
            real = funds;
            PatchCounters()[kFfmMarry]++;
            return true;
        }

        // After EA's GetHouseholdFunds: the two branches where EA's share counts the receiving household are redone with the
        // giving household's share (EA's transfer arithmetic, EA's caps); every other branch keeps EA's result.
        // marrymovefunds, target side of a marriage where the NPC family gives: the household gains EA's source-side transfer
        // (the giver's share of the family's real funds, EA's cap and floor), what the family loses (section 1 of docs/2030).
        static int FfmShareFix(object m, bool isSource, int ea, Household src, Lot tgtLot, Dictionary<ISimDescription, bool> srcList,
            Dictionary<ISimDescription, bool> tgtList, int srcFunds, int tgtFunds, bool srcActive)
        {
            if (src == null || srcList == null || tgtList == null) return ea;
            bool share = ShortcutOn("movesharegiver"), marry = false;  // read-only detection below runs with it off too (would count)
            if (!(bool)sFfmMarriage.GetValue(m) && src == Household.ActiveHousehold) return ea;  // EA's CalculatePlayerFunds path
            Household tgt = tgtLot == null ? null : tgtLot.Household;
            float k = GameEntryMovingModel.kMovePerPersonPrecentage;
            int srcCount = src.NumActorMembersCountingPregnancy, tgtCount = tgt == null ? 0 : tgt.NumActorMembersCountingPregnancy;
            int moved = 0, funds = 0, max = 0, t = 0, r = 0;
            float eaShare = 0f, want = 0f;
            if (isSource)
            {
                if (srcList.Count == 0) return ea;
                int num2 = FfmCount(tgtList);
                if (num2 == 0 || num2 >= tgtCount) return ea;  // the target gives only below: num2 < num
                eaShare = FamilyFixCore.Share(k, true, srcCount);
                want = FamilyFixCore.Share(k, true, tgtCount);
                moved = tgtCount - num2; funds = tgtFunds; max = FfmMax(tgt);
            }
            else
            {
                if (tgtList.Count == 0) return ea;
                int num7 = FfmCount(srcList);
                if (num7 == 0 || num7 >= srcCount) return ea;  // the source gives only below: num7 < num6
                eaShare = FamilyFixCore.Share(k, tgt != null, tgtCount);
                want = FamilyFixCore.Share(k, true, srcCount);
                moved = srcCount - num7; funds = srcFunds; max = FfmMax(src);
                // the player's household is the target of every marriage: the base switch never acts here, the hh switch does
                marry = FamilyFixCore.MarryTargetReal((bool)sFfmMarriage.GetValue(m), (bool)sFfmForeign.GetValue(m), src == Household.NpcHousehold)
                    && FamilyFixCore.Applies(ShortcutOn("marrymovefunds"), ShortcutOn("marrymovefundshh"), true);
                if (marry) funds = src.FamilyFunds;
            }
            if (!marry && want == eaShare) return ea;
            t = FamilyFixCore.Transfer(moved, want, funds, max, GameEntryMovingModel.kMinMoneyTransferred);
            r = isSource ? srcFunds + t : tgtFunds + t;
            if (r == ea) return ea;
            if (!marry)
            {
                if (!share) { PatchCounters()[kFfmShareWould]++; return ea; }  // runtime switch off: EA's share kept
                bool player = srcActive || Household.ActiveHousehold == null || src == Household.ActiveHousehold || (tgt != null && tgt == Household.ActiveHousehold)
                    || FfmAnyPlayer(srcList) || FfmAnyPlayer(tgtList);
                if (!FamilyFixCore.Applies(share, ShortcutOn("movesharegiverhh"), player)) return ea;
            }
            (isSource ? sFfmNewSource : sFfmNewTarget).SetValue(m, r);
            PatchCounters()[marry ? kFfmMarry : kFfmShare]++;
            return r;
        }

        // Derives from EA's base class for its protected fields; `this` is the GameplayMovingModel.
        public class FfmFundsHook : GameEntryMovingModel
        {
            public int FundsHook(bool isSource)
            {
                object self = this;
                int eaBase = mSourceHouseholdFunds, real = 0, r = 0;
                bool swap = false;
                try { swap = isSource && FfmMarryReal(self, mSourceHousehold, mSourceSimList, mSourceHouseholdActive, eaBase, out real); }
                catch (Exception) { PatchCounters()[kFfmErrors]++; swap = false; }
                if (swap) mSourceHouseholdFunds = real;
                try
                {
                    r = FundsOrig(isSource);
                    try { r = FfmShareFix(self, isSource, r, mSourceHousehold, mTargetLot, mSourceSimList, mTargetSimList, mSourceHouseholdFunds, mTargetHouseholdFunds, mSourceHouseholdActive); }
                    catch (Exception) { PatchCounters()[kFfmErrors]++; }
                    // marrymovehomevalue (MoveFix.cs, docs/2042): the vacated home of the player's household is credited at the lot's
                    // value. Not EA's GetTargetLotCost: it prices mHouseboatSize first, which only MoveDialog.RunWithPickedLot sets;
                    // the marriage model's constructors leave it at 0 (Small, not None = -1), so it gave the Small houseboat's
                    // price (0 without its data: the 12-21b off arm read "vacated home worth 0")
                    try { if (isSource && MvfHomeValueOn(self, mSourceHousehold, mSourceSimList, mTargetSimList, mTargetLot)) r = MvfHomeValueSet(self, r + mTargetLot.Cost); }
                    catch (Exception) { PatchCounters()[kMvfErrors]++; }
                }
                finally { if (swap) mSourceHouseholdFunds = eaBase; }
                return r;
            }

            // FundsHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public int FundsHook_v036(bool isSource)
            {
                object self = this;
                int eaBase = mSourceHouseholdFunds, real = 0, r = 0;
                bool swap = false;
                try { swap = isSource && FfmMarryReal(self, mSourceHousehold, mSourceSimList, mSourceHouseholdActive, eaBase, out real); }
                catch (Exception) { sFfmErrors++; swap = false; }
                if (swap) mSourceHouseholdFunds = real;
                try
                {
                    r = FundsOrig(isSource);
                    try { r = FfmShareFix(self, isSource, r, mSourceHousehold, mTargetLot, mSourceSimList, mTargetSimList, mSourceHouseholdFunds, mTargetHouseholdFunds, mSourceHouseholdActive); }
                    catch (Exception) { sFfmErrors++; }
                    // marrymovehomevalue (MoveFix.cs, docs/2042): the vacated home of the player's household is credited, EA's GetTargetLotCost
                    try { if (isSource && MvfHomeValueOn(self, mSourceHousehold, mSourceSimList, mTargetSimList, mTargetLot)) r = MvfHomeValueSet(self, r + GetTargetLotCost()); }
                    catch (Exception) { sMvfErrors++; }
                }
                finally { if (swap) mSourceHouseholdFunds = eaBase; }
                return r;
            }
            public int FundsOrig(bool isSource) { return 0; } // receives GameplayMovingModel.GetHouseholdFunds's original header
        }

        // ---- 3. inlawmarriedonly ---------------------------------------------------------------------------------------
        // EA's uncle walk (side 0 any parent, 1 father, 2 mother) with the marriage test on the sibling's partner.
        static bool FfmUncle(Genealogy uncle, Genealogy nephew, int side)
        {
            foreach (Genealogy parent in nephew.Parents)
            {
                if (parent == null) continue;
                if (side != 0)
                {
                    IMiniSimDescription d = parent.IMiniSimDescription;
                    if (d == null || d.IsFemale != (side == 2)) continue;
                }
                foreach (Genealogy sibling in parent.GetSiblings())
                    if (sibling != null && FamilyFixCore.InLawLink(sibling == uncle, sibling.Spouse == uncle, sibling.PartnerType == PartnerType.Marriage)) return true;
            }
            return false;
        }

        // EA's IsSiblingInLaw with the marriage test on the sibling's partner (EA tests it on sim1 / sim2 already).
        static bool FfmSiblingInLaw(Genealogy sim1, Genealogy sim2)
        {
            if (sim1.Spouse != null && sim1.PartnerType == PartnerType.Marriage)
                foreach (Genealogy s in sim1.Spouse.GetSiblings())
                    if (s != null && FamilyFixCore.InLawLink(s == sim2, s.Spouse == sim2, s.PartnerType == PartnerType.Marriage)) return true;
            if (sim2.Spouse != null && sim2.PartnerType == PartnerType.Marriage)
                foreach (Genealogy s in sim2.Spouse.GetSiblings())
                    if (s != null && FamilyFixCore.InLawLink(s == sim1, s.Spouse == sim1, s.PartnerType == PartnerType.Marriage)) return true;
            return false;
        }

        // kind 0-2: uncle (FfmUncle side), 3: sibling-in-law. Only EA's true answers are looked at again.
        internal static bool FfmInLaw(bool ea, Genealogy a, Genealogy b, int kind)
        {
            if (!ea || a == null || b == null) return ea;
            try
            {
                if (kind == 3 ? FfmSiblingInLaw(a, b) : FfmUncle(a, b, kind)) return true;
                if (!ShortcutOn("inlawmarriedonly")) { PatchCounters()[kFfmInLawWould]++; return true; }  // runtime switch off: EA's true kept
                if (!FamilyFixCore.Applies(true, ShortcutOn("inlawmarriedonlyhh"), IsPlayerDesc(a.SimDescription) || IsPlayerDesc(b.SimDescription))) return true;
                PatchCounters()[kFfmInLaw]++;
                return false;
            }
            catch (Exception) { PatchCounters()[kFfmErrors]++; return ea; }
        }

        public static class FfmGenealogyHook
        {
            public static bool UncleHook(Genealogy uncle, Genealogy nephew) { return FfmInLaw(UncleOrig(uncle, nephew), uncle, nephew, 0); }
            public static bool UncleOrig(Genealogy uncle, Genealogy nephew) { return false; } // receives Genealogy.IsUncle's original header
            public static bool InLawHook(Genealogy sim1, Genealogy sim2) { return FfmInLaw(InLawOrig(sim1, sim2), sim1, sim2, 3); }
            public static bool InLawOrig(Genealogy sim1, Genealogy sim2) { return false; } // receives Genealogy.IsSiblingInLaw's original header
        }

        // ---- 4. newbornparentltr ---------------------------------------------------------------------------------------
        static void FfmRaise(SimDescription parent, SimDescription baby, bool on)
        {
            if (parent == null || baby == null || parent == baby) return;
            Relationship r = Relationship.Get(parent, baby, false);
            int cur = r == null ? (int)LongTermRelationshipTypes.Undefined : (int)r.CurrentLTR;
            if (!FamilyFixCore.RaiseState(cur, (int)LongTermRelationshipTypes.Friend)) return;
            if (!on) { PatchCounters()[kFfmBirthWould]++; return; }  // runtime switch off: EA's relationship kept
            LongTermRelationship.ForceIncreaseState(parent, baby, LongTermRelationshipTypes.Friend);  // EA's: liking from Friend's CAS default range
            PatchCounters()[kFfmBirth]++;
        }

        static void FfmNewborns(Pregnancy p, List<Sim> born)
        {
            if (p == null || born == null || born.Count == 0) return;
            bool on = ShortcutOn("newbornparentltr");  // read-only detection runs with it off too (would count)
            Sim mom = p.Mom;
            SimDescription momDesc = mom == null || mom.HasBeenDestroyed ? null : mom.SimDescription;
            bool player = momDesc == null || IsPlayerSim(mom);
            foreach (Sim baby in born) if (IsPlayerSim(baby)) player = true;
            if (on && !FamilyFixCore.Applies(true, ShortcutOn("newbornparentltrhh"), player)) return;
            foreach (Sim baby in born)
            {
                if (baby == null || baby.HasBeenDestroyed || baby.SimDescription == null) continue;
                FfmRaise(momDesc, baby.SimDescription, on);
            }
        }

        public class FfmBirthHook
        {
            public List<Sim> BirthHook(float bonusMoodPoints, bool interactive, bool homeBirth)
            {
                List<Sim> born = BirthOrig(bonusMoodPoints, interactive, homeBirth);
                try { FfmNewborns((Pregnancy)(object)this, born); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfmErrors]++; }
                return born;
            }

            // BirthHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public List<Sim> BirthHook_v036(float bonusMoodPoints, bool interactive, bool homeBirth)
            {
                List<Sim> born = BirthOrig(bonusMoodPoints, interactive, homeBirth);
                try { FfmNewborns((Pregnancy)(object)this, born); }
                catch (ResetException) { throw; }
                catch (Exception) { sFfmErrors++; }
                return born;
            }
            public List<Sim> BirthOrig(float bonusMoodPoints, bool interactive, bool homeBirth) { return null; } // receives Pregnancy.CreateNewborns's original header
        }

        // ---- 5. paparazzizeroweight ------------------------------------------------------------------------------------
        static Lot FfmPapLot(RolePaparazzi role, Lot ea, float total)
        {
            Sim sim = role == null ? null : role.SimInRole;
            if (sim == null) return ea;
            Lot cur = sim.LotCurrent;
            bool hasCur = cur != null && !cur.IsWorldLot;
            List<Lot> community = null;
            if (!hasCur && !(total > 0f))
            {
                List<Lot> all = LotManager.GetAllCommunityLots();  // EA's list, null when empty
                if (all != null) foreach (Lot l in all) if (l != null && !l.IsWorldLot) { if (community == null) community = new List<Lot>(); community.Add(l); }
            }
            int choice = FamilyFixCore.PapChoice(total, hasCur, community == null ? 0 : community.Count);
            if (choice == FamilyFixCore.kPapEa) return ea;
            if (!ShortcutOn("paparazzizeroweight")) { PatchCounters()[kFfmPapWould]++; return ea; }  // runtime switch off: EA's first lot kept
            if (!FamilyFixCore.Applies(true, ShortcutOn("paparazzizeroweighthh"), IsPlayerSim(sim))) return ea;
            PatchCounters()[kFfmPap]++;
            return choice == FamilyFixCore.kPapStay ? cur : RandomUtil.GetRandomObjectFromList(community);
        }

        public class FfmPapHook
        {
            public Lot PickHook()
            {
                if (sFfmPapOn) return PickOrig();  // the weight sum runs with the switch off too (would count); every 2 hours per paparazzo
                Lot ea = null;
                float total = 0f;
                sFfmPapOn = true; sFfmPapSum = 0f;
                try { ea = PickOrig(); }
                finally { total = sFfmPapSum; sFfmPapOn = false; }
                try { return FfmPapLot((RolePaparazzi)(object)this, ea, total); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfmErrors]++; return ea; }
            }

            // PickHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released (tools/selftest/hookbodies checks it).
            public Lot PickHook_v036()
            {
                if (sFfmPapOn || !ShortcutOn("paparazzizeroweight")) return PickOrig();
                Lot ea = null;
                float total = 0f;
                sFfmPapOn = true; sFfmPapSum = 0f;
                try { ea = PickOrig(); }
                finally { total = sFfmPapSum; sFfmPapOn = false; }
                try { return FfmPapLot((RolePaparazzi)(object)this, ea, total); } catch (Exception) { sFfmErrors++; return ea; }
            }
            public Lot PickOrig() { return null; } // receives RolePaparazzi.GetRandomHighCelebrityLevelLot's original header

            public float LevelHook(Lot lot)
            {
                float v = LevelOrig(lot);
                if (sFfmPapOn) sFfmPapSum += v;  // the weights in EA's list order, summed as EA's weighted pick sums them
                return v;
            }
            public float LevelOrig(Lot lot) { return 0f; } // receives RolePaparazzi.CalculateLotCelebrityLevel's original header
        }

        // ---- funds probe (read only) -----------------------------------------------------------------------------------
        // EA's own moving models, built as SocialCallback.OnMoveInWith (the marriage, from OnMarried) and
        // OnAskToMoveInAccepted build them (without simler's AskToMoveInAgeUpFix, which may age a Sim up), asked
        // GetHouseholdFunds(true / false) as MoveDialogBase does, with the four money switches off, then on. Read only:
        // with no travel household and no tourist family EA's constructors only read the households and fill the model's
        // own lists (BuildTravelHousehold / BuildForeignHousehold are the two branches that would change the world, both
        // ruled out first), and GetHouseholdFunds writes only the model's mNewSourceFunds / mNewTargetFunds. The models are
        // dropped with OnDialogCancelled (MoveDialog's Cancel) and OnCanceled (its declined confirm). No names in the line.
        static readonly string[] kFfmMoney = { "marrymovefunds", "marrymovefundshh", "movesharegiver", "movesharegiverhh" };

        static void FfmForce(bool on)
        {
            SwTable();
            foreach (string s in kFfmMoney) sSwitches[s] = on;
            SwitchesChanged();
        }

        static bool FfmAdult(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove;
        }

        // An NPC young adult or older of another household with a home lot and 2+ members: the first one whose household has
        // more than kMaxMoneyTransferredNormal (qualified), else the one of the richest such household.
        static Sim FfmNpc(Household act, out bool qualified)
        {
            qualified = false;
            Sim best = null;
            int bestFunds = int.MinValue;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == act || h.IsSpecialHousehold || h.LotHome == null || h.NumMembers < 2) continue;
                Sim pick = null;
                foreach (Sim s in h.Sims) if (FfmAdult(s) && !s.IsSelectable) { pick = s; break; }
                if (pick == null) continue;
                if (h.FamilyFunds > GameplayMovingModel.kMaxMoneyTransferredNormal) { qualified = true; return pick; }
                if (h.FamilyFunds > bestFunds) { best = pick; bestFunds = h.FamilyFunds; }
            }
            return best;
        }

        // EA's new source and target funds of the model after GetHouseholdFunds(true) and (false).
        static void FfmAsk(GameplayMovingModel m, int[] r, int at)
        {
            m.GetHouseholdFunds(true);
            r[at] = (int)sFfmNewSource.GetValue(m);
            m.GetHouseholdFunds(false);
            r[at + 1] = (int)sFfmNewTarget.GetValue(m);
        }

        static string FfmFunds()
        {
            string missing = FfmMissing();
            if (missing.Length > 0) return "familyfix: funds not-found=" + missing.Trim();
            if (EpSwapCount(typeof(FfmFundsHook)) == 0) return "familyfix: funds skipped, GetHouseholdFunds hook not in place";
            Household act = Household.ActiveHousehold;
            if (act == null || act.LotHome == null) return "familyfix: funds skipped, no active household with a home lot";
            if (act.IsTravelHousehold || GameStates.IsOnVacation || GameStates.IsTravelling || GameUtils.IsAnyTravelBasedWorld())
                return "familyfix: funds skipped, travel (EA's constructor would unpack the travel household)";
            Sim actor = null;
            foreach (Sim s in act.Sims) if (FfmAdult(s) && s.IsSelectable) { actor = s; break; }
            if (actor == null) return "familyfix: funds skipped, no selectable young adult or older";
            bool qualified = false;
            Sim npc = FfmNpc(act, out qualified);
            Household src = npc == null ? null : npc.Household;
            if (src == null || src.IsTouristHousehold) return "familyfix: funds skipped, no NPC household with a home lot, 2+ members and a young adult or older";
            int funds = src.FamilyFunds, tgtFunds = act.FamilyFunds;
            int cap = npc.IsRich ? GameplayMovingModel.kMaxMoneyTransferredRich : GameplayMovingModel.kMaxMoneyTransferredNormal;
            int members = src.NumActorMembersCountingPregnancy, tgtMembers = act.NumActorMembersCountingPregnancy;
            int[] r = new int[8];  // marriage ea src, tgt, fix src, tgt; ask-to-move-in the same
            Dictionary<string, bool> saved = new Dictionary<string, bool>();
            GameplayMovingModel marry = null, move = null;
            SwTable();
            foreach (string s in kFfmMoney) { bool v = false; if (sSwitches.TryGetValue(s, out v)) saved[s] = v; }
            try
            {
                marry = new GameplayMovingModel(actor, npc);
                move = new GameplayMovingModel(npc, act);
                FfmForce(false);
                FfmAsk(marry, r, 0);
                FfmAsk(move, r, 4);
                FfmForce(true);
                FfmAsk(marry, r, 2);
                FfmAsk(move, r, 6);
            }
            finally
            {
                SwTable();
                foreach (string s in kFfmMoney) { bool v = false; if (saved.TryGetValue(s, out v)) sSwitches[s] = v; else sSwitches.Remove(s); }
                SwitchesChanged();
                if (marry != null) { marry.OnDialogCancelled(); marry.OnCanceled(); }
                if (move != null) { move.OnDialogCancelled(); move.OnCanceled(); }
            }
            string name = src.Name;
            return "familyfix: funds npc=" + (name == null ? 0 : name.Length) + " pick=" + (qualified ? "qualified" : "richest") + " members=" + members
                + " funds=" + funds + " cap=" + cap + " tgt-members=" + tgtMembers + " tgt-funds=" + tgtFunds
                + " ea-src=" + r[0] + " ea-tgt=" + r[1] + " fix-src=" + r[2] + " fix-tgt=" + r[3] + " ok=" + FamilyFixCore.FundsOk(funds, r[2], tgtFunds, r[3])
                + " | move ea-src=" + r[4] + " ea-tgt=" + r[5] + " fix-src=" + r[6] + " fix-tgt=" + r[7] + " ok=" + FamilyFixCore.FundsOk(funds, r[6], tgtFunds, r[7]);
        }

        // ---- check -----------------------------------------------------------------------------------------------------
        // In counter-slot order: slot kFfmMarryWould + 2 * i is the would slot of kFfmNames[i], the next one its fixed slot.
        static readonly string[] kFfmNames = { "marrymovefunds", "movesharegiver", "inlawmarriedonly", "newbornparentltr", "paparazzizeroweight" };

        static string FfmSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (8 on a full install, the 2 side-uncle swaps are uncleguard's) and, per fix, how often it
        // acted this session: source-funds calls on the real funds, transfers redone with the giver's share, in-law answers
        // turned false, parent relationships raised to Friend, paparazzo lots kept or moved to a community lot.
        // 'funds': the read-only probe above, one line.
        // 'result [<switch>]': per fix "<switch> result (switch on|off): would <slot>=n, fixed <slot>=n, errors 22770=n", also
        // written to ts3native.log (the queue's logRequire reads it there).
        public static string FamilyFixCheck(string op)
        {
            if (op == "funds")
            {
                try { return FfmFunds(); }
                catch (Exception e) { PatchCounters()[kFfmErrors]++; return "familyfix: funds error " + e.GetType().Name; }
            }
            int[] c = PatchCounters();
            if (op == "result" || op.StartsWith("result "))
            {
                string only = op.Length > 7 ? op.Substring(7).Trim() : "", all = "";
                for (int i = 0; i < kFfmNames.Length; i++)
                {
                    if (only.Length > 0 && only != kFfmNames[i]) continue;
                    int w = kFfmMarryWould + 2 * i, f = w + 1;
                    string line = kFfmNames[i] + " result (switch " + (ShortcutOn(kFfmNames[i]) ? "on" : "off") + "): would " + w + "=" + c[w]
                        + ", fixed " + f + "=" + c[f] + ", errors " + kFfmErrors + "=" + c[kFfmErrors];
                    DiagLine(line);
                    all += (all.Length > 0 ? "\n" : "") + line;
                }
                return all.Length > 0 ? all : "familyfix result [" + string.Join("|", kFfmNames) + "]";
            }
            if (op != "status") return "familyfix <status|funds|result [<switch>]>";
            int hooks = EpSwapCount(typeof(FfmFundsHook)) + EpSwapCount(typeof(FfmGenealogyHook)) + EpSwapCount(typeof(RagUncle))
                + EpSwapCount(typeof(FfmBirthHook)) + EpSwapCount(typeof(FfmPapHook));
            string missing = FfmMissing();
            return "familyfix: status hooks=" + hooks + "/8 marrymovefunds=" + c[kFfmMarry] + " movesharegiver=" + c[kFfmShare] + " inlawmarriedonly=" + c[kFfmInLaw]
                + " newbornparentltr=" + c[kFfmBirth] + " paparazzizeroweight=" + c[kFfmPap] + " errors=" + c[kFfmErrors]
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + FfmSw("marrymovefunds") + FfmSw("movesharegiver") + FfmSw("inlawmarriedonly") + FfmSw("newbornparentltr") + FfmSw("paparazzizeroweight");
        }
    }
}
