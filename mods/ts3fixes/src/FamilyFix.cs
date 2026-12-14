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
    // relationship]. Rules: FamilyFixCore.cs, tools/selftest/familyfix. No counters, nothing saved; the numbers are statics
    // read by FamilyFixCheck.
    //
    // 1. marrymovefunds: the marriage move keeps Math.Min(FamilyFunds, kMaxMoneyTransferredNormal / Rich) as the NPC
    //    family's base and subtracts EA's transfer from it: a family with 30000 and three members ends with 0. For the
    //    source side of GetHouseholdFunds the hook hands EA's own method the real funds (the field is put back after), so
    //    the transfer is EA's to the coin. hh (default off): the source family is or becomes the player's household; there
    //    the cap is what keeps a rich NPC family's money from the player.
    // 2. movesharegiver: GetHouseholdFunds caps the per-person share at 1 / members of the source household on the source
    //    side and of the target household on the target side, whoever gives. In the two branches where that is the
    //    receiving household, the hook redoes EA's transfer with the giving household's share. The player's household is
    //    in every marriage and ask-to-move-in, so the hh switch does the work here.
    // 3. inlawmarriedonly: Genealogy.IsUncle, IsFatherSideUncle, IsMotherSideUncle and IsSiblingInLaw take any
    //    `sibling.Spouse == x`; Spouse is also the steady (BGFriend) and engaged (Fiance) partner. After EA's answer (true
    //    only) the walk runs again with PartnerType.Marriage on that link. The two side-uncle methods are hooked by
    //    uncleguard (RelAlarmGuard.cs), which calls FfmInLaw.
    // 4. newbornparentltr: only a home birth makes the mother a Friend of the baby (Pregnancy.HaveBabyHome); the hospital
    //    birth and every father get nothing. After EA's CreateNewborns both parents go through EA's
    //    LongTermRelationship.ForceIncreaseState(parent, baby, Friend): raised when below Friend, never lowered.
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
        static int sFfmMarry, sFfmShare, sFfmInLaw, sFfmBirth, sFfmPap, sFfmErrors;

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
            if (src == null || !ShortcutOn("marrymovefunds")) return false;
            int funds = src.FamilyFunds;
            if (!FamilyFixCore.MarryBaseSwap((bool)sFfmMarriage.GetValue(m), (bool)sFfmForeign.GetValue(m), src == Household.NpcHousehold, funds, eaBase)) return false;
            bool player = srcActive || Household.ActiveHousehold == null || src == Household.ActiveHousehold || FfmAnyPlayer(srcList);
            if (!FamilyFixCore.Applies(ShortcutOn("marrymovefunds"), ShortcutOn("marrymovefundshh"), player)) return false;
            real = funds;
            sFfmMarry++;
            return true;
        }

        // After EA's GetHouseholdFunds: the two branches where EA's share counts the receiving household are redone with the
        // giving household's share (EA's transfer arithmetic, EA's caps); every other branch keeps EA's result.
        static int FfmShareFix(object m, bool isSource, int ea, Household src, Lot tgtLot, Dictionary<ISimDescription, bool> srcList,
            Dictionary<ISimDescription, bool> tgtList, int srcFunds, int tgtFunds, bool srcActive)
        {
            if (src == null || srcList == null || tgtList == null || !ShortcutOn("movesharegiver")) return ea;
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
            }
            if (want == eaShare) return ea;
            bool player = srcActive || Household.ActiveHousehold == null || src == Household.ActiveHousehold || (tgt != null && tgt == Household.ActiveHousehold)
                || FfmAnyPlayer(srcList) || FfmAnyPlayer(tgtList);
            if (!FamilyFixCore.Applies(ShortcutOn("movesharegiver"), ShortcutOn("movesharegiverhh"), player)) return ea;
            t = FamilyFixCore.Transfer(moved, want, funds, max, GameEntryMovingModel.kMinMoneyTransferred);
            r = isSource ? srcFunds + t : tgtFunds + t;
            (isSource ? sFfmNewSource : sFfmNewTarget).SetValue(m, r);
            sFfmShare++;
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
                catch (Exception) { sFfmErrors++; swap = false; }
                if (swap) mSourceHouseholdFunds = real;
                try
                {
                    r = FundsOrig(isSource);
                    try { r = FfmShareFix(self, isSource, r, mSourceHousehold, mTargetLot, mSourceSimList, mTargetSimList, mSourceHouseholdFunds, mTargetHouseholdFunds, mSourceHouseholdActive); }
                    catch (Exception) { sFfmErrors++; }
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
            if (!ea || a == null || b == null || !ShortcutOn("inlawmarriedonly")) return ea;
            try
            {
                if (kind == 3 ? FfmSiblingInLaw(a, b) : FfmUncle(a, b, kind)) return true;
                if (!FamilyFixCore.Applies(ShortcutOn("inlawmarriedonly"), ShortcutOn("inlawmarriedonlyhh"), IsPlayerDesc(a.SimDescription) || IsPlayerDesc(b.SimDescription))) return true;
                sFfmInLaw++;
                return false;
            }
            catch (Exception) { sFfmErrors++; return ea; }
        }

        public static class FfmGenealogyHook
        {
            public static bool UncleHook(Genealogy uncle, Genealogy nephew) { return FfmInLaw(UncleOrig(uncle, nephew), uncle, nephew, 0); }
            public static bool UncleOrig(Genealogy uncle, Genealogy nephew) { return false; } // receives Genealogy.IsUncle's original header
            public static bool InLawHook(Genealogy sim1, Genealogy sim2) { return FfmInLaw(InLawOrig(sim1, sim2), sim1, sim2, 3); }
            public static bool InLawOrig(Genealogy sim1, Genealogy sim2) { return false; } // receives Genealogy.IsSiblingInLaw's original header
        }

        // ---- 4. newbornparentltr ---------------------------------------------------------------------------------------
        static void FfmRaise(SimDescription parent, SimDescription baby)
        {
            if (parent == null || baby == null || parent == baby) return;
            Relationship r = Relationship.Get(parent, baby, false);
            int cur = r == null ? (int)LongTermRelationshipTypes.Undefined : (int)r.CurrentLTR;
            if (!FamilyFixCore.RaiseState(cur, (int)LongTermRelationshipTypes.Friend)) return;
            LongTermRelationship.ForceIncreaseState(parent, baby, LongTermRelationshipTypes.Friend);  // EA's: liking from Friend's CAS default range
            sFfmBirth++;
        }

        static void FfmNewborns(Pregnancy p, List<Sim> born)
        {
            if (p == null || born == null || born.Count == 0 || !ShortcutOn("newbornparentltr")) return;
            Sim mom = p.Mom, dad = p.Dad;
            SimDescription momDesc = mom == null || mom.HasBeenDestroyed ? null : mom.SimDescription, dadDesc = null;
            if (dad != null && !dad.HasBeenDestroyed) dadDesc = dad.SimDescription;
            else
            {
                SimDescription d = SimDescription.Find(p.DadDescriptionId);  // a father not in the world; an unpacked MiniSim is gone by now
                if (d != null && d.IsValidDescription && d.Household != null) dadDesc = d;
            }
            bool player = momDesc == null || IsPlayerSim(mom) || (dadDesc != null && IsPlayerDesc(dadDesc));
            foreach (Sim baby in born) if (IsPlayerSim(baby)) player = true;
            if (!FamilyFixCore.Applies(ShortcutOn("newbornparentltr"), ShortcutOn("newbornparentltrhh"), player)) return;
            foreach (Sim baby in born)
            {
                if (baby == null || baby.HasBeenDestroyed || baby.SimDescription == null) continue;
                FfmRaise(momDesc, baby.SimDescription);
                FfmRaise(dadDesc, baby.SimDescription);
            }
        }

        public class FfmBirthHook
        {
            public List<Sim> BirthHook(float bonusMoodPoints, bool interactive, bool homeBirth)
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
            if (!FamilyFixCore.Applies(ShortcutOn("paparazzizeroweight"), ShortcutOn("paparazzizeroweighthh"), IsPlayerSim(sim))) return ea;
            sFfmPap++;
            return choice == FamilyFixCore.kPapStay ? cur : RandomUtil.GetRandomObjectFromList(community);
        }

        public class FfmPapHook
        {
            public Lot PickHook()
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

        // ---- check -----------------------------------------------------------------------------------------------------
        static string FfmSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (8 on a full install, the 2 side-uncle swaps are uncleguard's) and, per fix, how often it
        // acted this session: source-funds calls on the real funds, transfers redone with the giver's share, in-law answers
        // turned false, parent relationships raised to Friend, paparazzo lots kept or moved to a community lot.
        public static string FamilyFixCheck(string op)
        {
            if (op != "status") return "familyfix <status>";
            int hooks = EpSwapCount(typeof(FfmFundsHook)) + EpSwapCount(typeof(FfmGenealogyHook)) + EpSwapCount(typeof(RagUncle))
                + EpSwapCount(typeof(FfmBirthHook)) + EpSwapCount(typeof(FfmPapHook));
            string missing = FfmMissing();
            return "familyfix: status hooks=" + hooks + "/8 marrymovefunds=" + sFfmMarry + " movesharegiver=" + sFfmShare + " inlawmarriedonly=" + sFfmInLaw
                + " newbornparentltr=" + sFfmBirth + " paparazzizeroweight=" + sFfmPap + " errors=" + sFfmErrors
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + FfmSw("marrymovefunds") + FfmSw("movesharegiver") + FfmSw("inlawmarriedonly") + FfmSw("newbornparentltr") + FfmSw("paparazzizeroweight");
        }
    }
}
