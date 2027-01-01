using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Five bugs of the game (docs/12722), each ON by default. No tuning change, no type of ours in a save.
    //   portalmoves     the time portal stays behind when the family moves to another town, and "it has come already" moves along: the new town never gets one. Here EA's own arrival is
    //                   set up again, when no portal is in the world, in a pocket (also of a Sim who is away) or in a family chest. Once per family: see PtmMark.
    //   portfoliokept   Sim.Dispose cuts the link between a stylist's or architect's career and the portfolio; the parents' free vacation makes the Sims again and never links them.
    //   robotbirthday   the robot form of a Bot Fan never ends by itself and EA's birthday refuses a transformed Sim. It is taken off when nothing else stands in the way of the birthday.
    //   waxhair         HasBodyHair looks at the wolf outfit too; the removal (RemoveBodyTypeFromAllOutfits) leaves it alone.
    //   dollfuture      a friend who came to life in Oasis Landing does not exist at home. The doll then makes him there, as EA does after a move, instead of belonging to nobody: when live mode begins after the trip,
    //                   because the pockets are unpacked Sim by Sim and the child may still have the age it left with.
    public static partial class Fixes
    {
        const int kPtm = 123750;  // towns left without a portal (off) / arrival set up (on) / errors / family marked as looked after
        const int kPfk = 123760;  // portfolios left without their career (off) / linked (on) / errors
        const int kRbd = 123770;  // birthdays refused for the robot form (off) / form taken off (on) / errors
        const int kWxh = 123780;  // waxing offered for the wolf outfit alone (off) / not offered (on) / errors
        const int kDfu = 123790;  // dolls that lose their child (off) / friends made at home (on) / errors
        const BindingFlags kPtmStat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sPtmDone = typeof(TimePortal).GetField("sPortalIntroCompleted", kPtmStat), sPtmMoving = typeof(GameStates).GetField("sMovingWorldData", kPtmStat),
            sPtmPrior = typeof(GameStates).GetField("sPriorWorldTicksPlayed", kPtmStat);
        static readonly Type sPfkBack = typeof(ParentsLeavingTownSituation).GetNestedType("ParentsAreBack", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sDfuState = typeof(ImaginaryDoll).GetField("mOwnershipState", kInstAll), sDfuFriend = typeof(ImaginaryDoll).GetField("mLiveStateSimDescId", kInstAll),
            sDfuOwner = typeof(ImaginaryDoll).GetField("mOwner", kInstAll), sDfuMet = typeof(ImaginaryDoll).GetField("mHasSuccessfullyTurnedLiveBefore", kInstAll);
        static readonly MethodInfo sDfuMake = typeof(ImaginaryDoll).GetMethod("CreateLiveStateForm", kInstAll);
        static bool sPtmLooked;                 // portals: once per load
        static bool sPfkLooked;                 // portfolios: once per load
        static readonly FieldInfo sPtmSchool = typeof(BoardingSchool.BoardingSchoolInfo).GetField("mInventoryItems", kInstAll);
        static readonly List<ImaginaryDoll> sDfuWait = new List<ImaginaryDoll>();  // dolls whose friend is made when live mode begins
        static List<TimePortal> sPtmIgnore;     // only the check fills it: portals that were there before it began

        delegate SimDescription DfuMakeFn();
        delegate void DfuResetFn();

        static void ApplyPortalMoves()
        {
            World.OnWorldQuitEventHandler += delegate { sPtmLooked = false; sPfkLooked = false; sDfuWait.Clear(); };
            if (sPtmDone == null || sPtmMoving == null || sPtmPrior == null) AppliedLog().Add("portalmoves: a static of TimePortal or GameStates not found");
            // LiveModeState.Startup calls it each time live mode begins: after a move the family is placed by then, after a load everybody is in the world.
            Patch(typeof(GameStates), "SetupPostMoveData", Type.EmptyTypes, typeof(PtmLiveHook), "LiveHook", "LiveOrig");
            if (sPfkBack == null) AppliedLog().Add("portfoliokept: ParentsAreBack not found");
            else Patch(sPfkBack, "BringAdultsBackToWorld", Type.EmptyTypes, typeof(PfkBackHook), "BackHook", "BackOrig");
            Patch(typeof(AgeUp), "Execute", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(VoidEventHandler) }, typeof(RbdHook), "AgeHook", "AgeOrig");
            Patch(typeof(OutfitUtils), "HasBodyHair", new Type[] { typeof(Sim) }, typeof(WxhHook), "HairHook", "HairOrig");
            if (sDfuState == null || sDfuFriend == null || sDfuOwner == null || sDfuMet == null || sDfuMake == null) AppliedLog().Add("dollfuture: a member of ImaginaryDoll not found");
            else Patch(typeof(ImaginaryDoll), "InformImaginaryFriendOfNewDollObjectGuid", Type.EmptyTypes, typeof(DfuHook), "InformHook", "InformOrig");
        }

        public class PtmLiveHook
        {
            public static void LiveHook()
            {
                bool moved = false;
                try { moved = sPtmMoving != null && sPtmMoving.GetValue(null) != null; }
                catch (Exception) { PatchCounters()[kPtm + 2]++; }
                LiveOrig();
                PtmLive(moved);
                PfkLive();
                DfuLive();
            }
            public static void LiveOrig() { } // receives GameStates.SetupPostMoveData
        }

        // ---- portalmoves -------------------------------------------------------------------------------------------------

        // "Looked after" without anything new in the save: EA keeps the time played in the towns before this one, always whole days (give or take the rounding of its hours).
        // Less than an hour on top of them is the mark. EA shows that number in days and weeks only.
        const long kPtmMarkTicks = 2000;
        internal static bool PtmMarked(long prior, long day) { long r = prior % day; return r > kPtmMarkTicks / 2 && r < kPtmMarkTicks * 3 / 2; }

        static void PtmMark()
        {
            long prior = (long)sPtmPrior.GetValue(null);
            if (prior <= 0 || PtmMarked(prior, SimClock.ConvertToTicks(1f, TimeUnit.Days))) return;
            sPtmPrior.SetValue(null, prior + kPtmMarkTicks);
            PatchCounters()[kPtm + 3]++;
        }

        static bool PtmCounts(TimePortal p) { return p != null && !p.HasBeenDestroyed && (sPtmIgnore == null || !sPtmIgnore.Contains(p)); }

        static bool PtmIn(Inventory i)
        {
            if (i == null) return false;
            foreach (TimePortal p in i.FindAll<TimePortal>(false)) if (PtmCounts(p)) return true;
            return false;
        }

        // What the game keeps for a Sim who is away.
        static bool PtmStored(List<InventoryItem> l)
        {
            if (l == null) return false;
            foreach (InventoryItem i in l) if (i != null && PtmCounts(i.Object as TimePortal)) return true;
            return false;
        }

        // A portal in the world, in a pocket or in a family chest, whoever it belongs to. Parents on the free vacation, Sims at boarding school and Sims abroad by passport have left their pockets here.
        static bool PtmAny()
        {
            foreach (TimePortal p in Sims3.Gameplay.Queries.GetObjects<TimePortal>()) if (PtmCounts(p)) return true;
            foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && PtmIn(s.Inventory)) return true;
            foreach (Household h in Household.sHouseholdList) if (h != null && h.SharedFamilyInventory != null && PtmIn(h.SharedFamilyInventory.Inventory)) return true;
            if (ParentsLeavingTownSituation.sAdultsInventories != null)
                foreach (List<InventoryItem> l in ParentsLeavingTownSituation.sAdultsInventories.Values) if (PtmStored(l)) return true;
            foreach (SimDescription d in Household.EverySimDescription())
                if (d != null && (PtmStored(d.mInventoryItemsWhileInPassport) || (d.BoardingSchool != null && sPtmSchool != null && PtmStored(sPtmSchool.GetValue(d.BoardingSchool) as List<InventoryItem>)))) return true;
            return false;
        }

        static void PtmLive(bool moved)
        {
            try
            {
                if ((sPtmLooked && !moved) || sPtmDone == null || sPtmPrior == null || !GameUtils.IsInstalled(ProductVersion.EP11) || GameUtils.IsAnyTravelBasedWorld()) return;
                Household family = Household.ActiveHousehold;
                if (family == null || family.LotHome == null) return;
                sPtmLooked = true;
                long prior = (long)sPtmPrior.GetValue(null);
                if (!moved && (prior <= 0 || PtmMarked(prior, SimClock.ConvertToTicks(1f, TimeUnit.Days)))) return;  // never moved, or looked after before
                bool lost = TimePortal.IntroCompleted && !PtmAny();
                if (!ShortcutOn("portalmoves")) { if (lost) PatchCounters()[kPtm]++; return; }
                if (lost)
                {
                    sPtmDone.SetValue(null, false);   // saved: a save before it lands arms it again after loading
                    TimePortal.PostWorldInit();       // EA's own: the arrival at noon, or at once when that is over
                    PatchCounters()[kPtm + 1]++;
                }
                PtmMark();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPtm + 2]++; }
        }

        // ---- portfoliokept -----------------------------------------------------------------------------------------------

        static PortfolioActiveCareer PfkCareer(Sim s, PortfolioDigital item)
        {
            CareerManager m = s.CareerManager;
            if (m == null) return null;
            List<Occupation> all = new List<Occupation>();
            if (m.Occupation != null) all.Add(m.Occupation);
            if (m.QuitCareers != null) all.AddRange(m.QuitCareers.Values);
            foreach (Occupation o in all)
                if ((item is PortfolioStylist && o is Stylist) || (item is PortfolioInteriorDesigner && o is InteriorDesigner)) return (PortfolioActiveCareer)o;
            return null;
        }

        // Every portfolio in a pocket whose link is cut, and whose owner has a career of that kind without one.
        static void PfkLinkAll()
        {
            try
            {
                if (GameUtils.IsOnVacation() || GameUtils.IsFutureWorld()) return;  // there EA leaves them apart on purpose (PortfolioDigital.ImportContent) and links them at home
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || s.Inventory == null || s.CareerManager == null) continue;
                    foreach (PortfolioDigital item in s.Inventory.FindAll<PortfolioDigital>(false))
                    {
                        if (item == null || item.PortfolioCareer != null) continue;
                        PortfolioActiveCareer career = PfkCareer(s, item);
                        if (career == null || career.Portfolio != null) continue;
                        if (!ShortcutOn("portfoliokept")) { PatchCounters()[kPfk]++; continue; }
                        item.PortfolioCareer = career;
                        career.Portfolio = item;
                        PatchCounters()[kPfk + 1]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPfk + 2]++; }
        }

        static void PfkLive()
        {
            if (sPfkLooked) return;
            sPfkLooked = true;
            PfkLinkAll();
        }

        public class PfkBackHook
        {
            public void BackHook()
            {
                BackOrig();
                PfkLinkAll();
            }
            public void BackOrig() { } // receives ParentsAreBack.BringAdultsBackToWorld
        }

        // ---- robotbirthday -----------------------------------------------------------------------------------------------

        // Everything EA asks before the birthday except the transformation says yes.
        static bool RbdOnlyForm(SimDescription d)
        {
            Sim s = d == null ? null : d.CreatedSim;
            if (s == null || s.HasBeenDestroyed || d.IsPregnant || s.BuffManager == null || s.BuffManager.TransformBuff == null || s.BuffManager.TransformBuff.Guid != (ulong)BuffNames.RobotForm) return false;
            if (Sims3.Gameplay.Visa.TravelUtil.PlayerMadeTravelRequest || s.Autonomy == null || s.Autonomy.SituationComponent == null) return false;
            foreach (Situation i in s.Autonomy.SituationComponent.Situations) if (!i.CanSimAgeUp(s)) return false;
            return true;
        }

        public class RbdHook
        {
            public static void AgeHook(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion)
            {
                try
                {
                    if (RbdOnlyForm(simDescription))
                    {
                        if (!ShortcutOn("robotbirthday")) PatchCounters()[kRbd]++;
                        else
                        {
                            simDescription.CreatedSim.BuffManager.RemoveElement(BuffNames.RobotForm);  // as the shower and the time portal do
                            PatchCounters()[kRbd + 1]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRbd + 2]++; }
                AgeOrig(simDescription, triggeredByCake, allowNpcToAgeViaInteraction, callbackOnCompletion);
            }
            public static void AgeOrig(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion) { }
        }

        // ---- waxhair -----------------------------------------------------------------------------------------------------

        // Body hair parts in the outfits waxing reaches (own = true), or in the supernatural ones (own = false).
        static int WxhParts(Sim s, bool own)
        {
            int n = 0;
            foreach (DictionaryEntry e in s.SimDescription.Outfits)
            {
                OutfitCategories k = (OutfitCategories)e.Key;
                if (k == OutfitCategories.Special || (k != OutfitCategories.Supernatural) != own) continue;
                ArrayList l = e.Value as ArrayList;
                if (l == null) continue;
                foreach (object o in l)
                {
                    SimOutfit outfit = o as SimOutfit;
                    if (outfit == null) continue;
                    foreach (CASPart p in outfit.Parts) if (OutfitUtils.IsBodyHairPart(p)) n++;
                }
            }
            return n;
        }

        public class WxhHook
        {
            public static bool HairHook(Sim sim)
            {
                bool hair = HairOrig(sim);
                if (!hair) return false;
                try
                {
                    if (WxhParts(sim, true) > 0) return true;
                    if (!ShortcutOn("waxhair")) { PatchCounters()[kWxh]++; return true; }
                    PatchCounters()[kWxh + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWxh + 2]++; }
                return hair;
            }
            public static bool HairOrig(Sim sim) { return false; } // receives OutfitUtils.HasBodyHair
        }

        // ---- dollfuture --------------------------------------------------------------------------------------------------

        // The doll belongs to somebody, its friend is alive, but nobody of that number is in this world.
        static bool DfuLost(ImaginaryDoll d)
        {
            return sDfuState.GetValue(d).ToString() == "Live" && sDfuOwner.GetValue(d) != null && SimDescription.Find((ulong)sDfuFriend.GetValue(d)) == null && !GameUtils.IsAnyTravelBasedWorld();
        }

        static bool DfuMakeFriend(ImaginaryDoll d)
        {
            ulong was = (ulong)sDfuFriend.GetValue(d);
            SimDescription friend = ((DfuMakeFn)Bind(typeof(DfuMakeFn), d, sDfuMake))();  // sets the number of the friend itself
            if (friend == null) { sDfuFriend.SetValue(d, was); return false; }
            if ((bool)sDfuMet.GetValue(d))  // they have met: EA's fallback when it makes a friend anew after a move
            {
                Relationship r = Relationship.Get(friend, (SimDescription)sDfuOwner.GetValue(d), true);
                if (r != null) r.LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Friend);
            }
            return true;
        }

        // EA unpacks a pocket right after its Sim has come home: a parent who carries the doll comes before the child has got its new age. The friend takes the age of the child.
        static bool DfuTooEarly(ImaginaryDoll d) { return GameStates.IsTravelling || ((SimDescription)sDfuOwner.GetValue(d)).ToddlerOrBelow; }

        // Live mode begins: everybody is home with the right age.
        static void DfuLive()
        {
            if (sDfuWait.Count == 0) return;
            List<ImaginaryDoll> all = new List<ImaginaryDoll>(sDfuWait);
            sDfuWait.Clear();
            foreach (ImaginaryDoll d in all)
                try
                {
                    if (d == null || d.HasBeenDestroyed || !DfuLost(d)) continue;
                    if (!DfuMakeFriend(d))  // as EA's ImportContent does without a friend
                    {
                        PatchCounters()[kDfu + 2]++;
                        ((DfuResetFn)Bind(typeof(DfuResetFn), d, typeof(ImaginaryDoll).GetMethod("ResetOwnership", kInstAll)))();
                        continue;
                    }
                    PatchCounters()[kDfu + 1]++;
                    Sim owner = ((SimDescription)sDfuOwner.GetValue(d)).CreatedSim;
                    if (owner != null && owner.IsSelectable) d.OnOwnerBecameSelectable();  // EA's step at the return, which came before there was a friend
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDfu + 2]++; }
        }

        public class DfuHook
        {
            // False makes EA's ImportContent take the doll away from its child.
            public bool InformHook()
            {
                bool known = InformOrig();
                if (known) return true;
                try
                {
                    ImaginaryDoll d = (ImaginaryDoll)(object)this;
                    if (!DfuLost(d)) return false;
                    if (!ShortcutOn("dollfuture")) { PatchCounters()[kDfu]++; return false; }
                    if (DfuTooEarly(d)) { sDfuWait.Add(d); return true; }
                    if (!DfuMakeFriend(d)) { PatchCounters()[kDfu + 2]++; return false; }
                    PatchCounters()[kDfu + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDfu + 2]++; }
                return false;
            }
            public bool InformOrig() { return true; } // receives ImaginaryDoll.InformImaginaryFriendOfNewDollObjectGuid
        }
    }
}
