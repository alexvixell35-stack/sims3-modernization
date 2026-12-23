using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // A household of eight (docs/12171). All switches ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   curfewwarnall   [112050-112052] the curfew warning names every child or teen who is out, in one notice
    //   dogpaperreader  [112053-112055] the dog brings the paper to somebody who is awake and can read it
    //   curfewmovebreak [112056-112058] a teen who is moving house no longer ends the curfew pass for the teens after him
    //   petpotionowner  [112059-112061] the pet's Young Again potion never goes to a Sim the pet does not know
    //   gardencredit    [112062-112064] a harvest sale counts for one self-employed gardener of the house, not for each
    //   callpetshome    [112065-112067] "Call Everybody Home" also calls the family's pets
    public static partial class Fixes
    {
        const int kFhsWarn = 112050;
        const int kFhsPaper = 112053;
        const int kFhsMove = 112056;
        const int kFhsPotion = 112059;
        const int kFhsGarden = 112062;
        const int kFhsPets = 112065;
        const BindingFlags kFhsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FhsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FhsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FhsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FhsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyFullHouse()
        {
            if (ShortcutOn("curfewwarnall"))
                Patch(typeof(Sim), "CurfewWarning", new Type[] { typeof(CASAgeGenderFlags), typeof(string), typeof(string) }, typeof(FhsWarnHook), "WarnHook", "WarnOrig");
            if (ShortcutOn("dogpaperreader"))
            {
                sFhsBring = typeof(Newspaper).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.BringInNewspaper");
                Type take = typeof(Newspaper).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.PickUpAndPutInInventory");
                if (FhsHave("dogpaperreader", sFhsBring, "BringInNewspaper") && FhsHave("dogpaperreader", take, "PickUpAndPutInInventory"))
                {
                    Patch(sFhsBring, "Run", Type.EmptyTypes, typeof(FhsPaperHook), "RunHook", "RunOrig");
                    Patch(take, "Run", Type.EmptyTypes, typeof(FhsTakeHook), "TakeHook", "TakeOrig");
                    World.OnWorldLoadStartedEventHandler += FhsForgetPaper;
                    World.OnWorldQuitEventHandler += FhsForgetPaper;
                }
            }
            if (ShortcutOn("curfewmovebreak"))
                Patch(typeof(Sim), "EnforceTeenCurfew", Type.EmptyTypes, typeof(FhsMoveHook), "CurfewHook", "CurfewOrig");
            if (ShortcutOn("petpotionowner"))
                Patch(typeof(HudModel), "GiveRewardObjects", new Type[] { typeof(Sim), typeof(TraitNames), typeof(ProductVersion), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(Sim).MakeByRefType() }, typeof(FhsPotionHook), "GiveHook", "GiveOrig");
            if (ShortcutOn("gardencredit"))
            {
                Patch(typeof(GameObject), "NotifySellBase", new Type[] { typeof(Sim), typeof(int) }, typeof(FhsSaleHook), "SaleHook", "SaleOrig");
                Patch(typeof(Skill), "UpdateXpForEarningMoney", new Type[] { typeof(int) }, typeof(FhsCreditHook), "CreditHook", "CreditOrig");
            }
            if (ShortcutOn("callpetshome"))
            {
                Type call = typeof(Phone).GetNestedType("CallEverybodyHome", kFhsAll);
                if (FhsHave("callpetshome", call, "Phone.CallEverybodyHome"))
                    Patch(call, "OnCallFinished", Type.EmptyTypes, typeof(FhsCallHook), "CalledHook", "CalledOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The highest number; the first of equals. NaN stands for "none" and never wins. -1: there is none at all.
        internal static int FhsBest(params float[] liking)
        {
            int best = -1;
            for (int i = 0; i < liking.Length; i++)
                if (!float.IsNaN(liking[i]) && (best < 0 || liking[i] > liking[best])) best = i;
            return best;
        }

        // Which gardener gets the sale? The one EA booked it for (his money from gardening rose). -1 (EA booked it for none of
        // them): EA's way.
        internal static int FhsOwner(int[] before, int[] now)
        {
            for (int i = 0; i < now.Length; i++) if (now[i] > before[i]) return i;
            return -1;
        }

        // ---- curfewwarnall -----------------------------------------------------------------------------------------------

        // EA warns about the first one and stops. One notice with EA's own sentence for each: of several notices at the same
        // moment only the newest opens, and no string of the game holds more than one name.
        public class FhsWarnHook
        {
            public static void WarnHook(CASAgeGenderFlags flags, string title, string messageKey)
            {
                try
                {
                    Sim sel = PlumbBob.SelectedActor, first = null;
                    int n = 0;
                    string text = "";
                    if (sel != null)
                        foreach (SimDescription d in sel.Household.SimDescriptions)
                        {
                            Sim s = d.CreatedSim;
                            if (d.Age != flags || s == null || s.IsSupervised()) continue;
                            if (n++ == 0) first = s; else text += "\n";
                            text += Sim.LocalizeString(s.IsFemale, messageKey, s);
                        }
                    if (n > 1 && FhsTry("curfewwarnall", kFhsWarn))
                    {
                        StyledNotification.Show(new StyledNotification.Format(text, ObjectGuid.InvalidObjectGuid, first.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive), "w_law_enforcement_career");
                        FhsDone(true, kFhsWarn);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhsWarn + 2]++; }
                WarnOrig(flags, title, messageKey);
            }
            public static void WarnOrig(CASAgeGenderFlags flags, string title, string messageKey) { }
        }

        // ---- dogpaperreader ----------------------------------------------------------------------------------------------

        static Type sFhsBring;  // BringInNewspaper (internal)
        static ObjectGuid sFhsGiven = ObjectGuid.InvalidObjectGuid;  // the paper our choice brought to a Sim, until he has it

        static void FhsForgetPaper(object sender, EventArgs e) { sFhsGiven = ObjectGuid.InvalidObjectGuid; }

        // Awake, and of an age for which the game's own tuning offers reading the paper.
        static bool FhsReads(Sim s, InteractionTuning read)
        {
            if (s.IsSleeping) return false;
            return read != null && read.Availability != null ? s.SimDescription.HasSameCASAGSFlags(read.Availability.AgeSpeciesAvailabilityFlags) : s.SimDescription.ChildOrAbove;
        }

        // EA's choice: the human of the house on this lot whom the dog likes best. readers: only those who can take the paper.
        static Sim FhsPaperFor(Sim dog, Newspaper paper, bool readers)
        {
            List<Sim> all = dog.Household.Sims;
            float[] liking = new float[all.Count];
            InteractionTuning read = readers ? new InteractionObjectPair(CheckCurrentEvents.Singleton, paper).Tuning : null;
            for (int i = 0; i < all.Count; i++)
            {
                Sim s = all[i];
                Relationship r = s.IsHuman && s.LotCurrent == dog.LotCurrent && (!readers || FhsReads(s, read)) ? Relationship.Get(dog, s, false) : null;
                liking[i] = r == null ? float.NaN : r.LTR.Liking;
            }
            int best = FhsBest(liking);
            return best < 0 ? null : all[best];
        }

        static float[] FhsPaperTuning(string f)
        {
            object v = sFhsBring.GetField(f, kFhsAll).GetValue(null);
            return v is float ? new float[] { (float)v } : (float[])v;
        }

        // The dog's errand with the other choice. Everything else as EA does it: carried to him, laid down, and he is asked to pick
        // it up behind what he has to do; with nobody to take it, laid down inside the front door. Without a way to him, or when he
        // has too much to do, it stays where the dog laid it, as with EA. "fixed" is counted only when he has it (FhsTakeHook).
        static bool FhsFetch(InteractionInstance i, Sim dog, Newspaper paper)
        {
            SacsEventHandler up = (SacsEventHandler)Bind(typeof(SacsEventHandler), i, sFhsBring.GetMethod("OnNewspaperPickup", kFhsAll));
            SacsEventHandler down = (SacsEventHandler)Bind(typeof(SacsEventHandler), i, sFhsBring.GetMethod("OnNewspaperPutDown", kFhsAll));
            float reach = FhsPaperTuning(dog.IsLittleDog ? "kLittleDogCarryRouteDistance" : "kLargeDogCarryRouteDistance")[0];
            float[] near = FhsPaperTuning("kRouteDistanceToHumanSim");
            if (!PetCarrySystem.PickUp(dog, paper, reach, up, 101u, false, false, null)) return false;
            i.BeginCommodityUpdates();
            Sim to = FhsPaperFor(dog, paper, true);
            bool there;
            if (to != null) there = dog.RouteToDynamicObjectRadius(to, near[0], near[1], null, null);
            else
            {
                Door door = null;
                Route route = null;
                there = dog.LotHome.RouteToFrontDoor(dog, 1f, 3f, ref door, false, ref route, true);
            }
            PetCarrySystem.PutDownOnSpot(dog, Vector3.Invalid, Vector3.Invalid, reach, down, 100u, true, true);
            bool asked = false;
            if (there && to != null)
            {
                InteractionDefinition take = (InteractionDefinition)typeof(Newspaper).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.PickUpAndPutInInventory", true).GetField("FromBringInNewspaperSingleton", kFhsAll).GetValue(null);
                sFhsGiven = paper.ObjectId;
                asked = to.InteractionQueue.AddNextIfPossible(take.CreateInstance(paper, to, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true));
            }
            i.EndCommodityUpdates(there);
            if (!asked) sFhsGiven = ObjectGuid.InvalidObjectGuid;
            ShortcutLog("dogpaperreader: " + (to == null ? "nobody can take the paper, way to the front door " : "brought to a Sim who is awake, way to him ") + there + ", he takes the order " + asked);
            return true;
        }

        // The Sim picks the paper up. Only looks whether he has it afterwards.
        public class FhsTakeHook
        {
            public bool TakeHook()
            {
                bool done = TakeOrig();
                if (sFhsGiven == ObjectGuid.InvalidObjectGuid) return done;
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim s = i.InstanceActor;
                    if (i.Target != null && i.Target.ObjectId == sFhsGiven)
                    {
                        sFhsGiven = ObjectGuid.InvalidObjectGuid;
                        if (done && !s.IsSleeping && s.Inventory.Contains(i.Target)) FhsDone(true, kFhsPaper);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhsPaper + 2]++; }
                return done;
            }
            public bool TakeOrig() { return false; }
        }

        public class FhsPaperHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim dog = null;
                Newspaper paper = null;
                try
                {
                    ulong named = (ulong)sFhsBring.GetField("SimToBringNewspaperTo", kFhsAll).GetValue(i);
                    Sim ea = null;
                    if (named == 0 || SimDescription.Find(named) == null)  // one who asked for the paper gets it
                    {
                        dog = (Sim)i.InstanceActor;
                        paper = (Newspaper)i.Target;
                        ea = FhsPaperFor(dog, paper, false);
                    }
                    if (ea == null || FhsPaperFor(dog, paper, true) == ea || !FhsTry("dogpaperreader", kFhsPaper)) dog = null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhsPaper + 2]++; dog = null; }
                return dog != null ? FhsFetch(i, dog, paper) : RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- curfewmovebreak ---------------------------------------------------------------------------------------------

        // EA's test for a teen whom the curfew concerns, without the move.
        static bool FhsOutLate(Sim s)
        {
            SimDescription d = s.SimDescription;
            return d.Age == CASAgeGenderFlags.Teen && (!d.IsGhost || d.IsPlayableGhost) && s.Service == null && !s.HasTrait(TraitNames.Rebellious)
                && !s.InteractionQueue.HasInteractionOfType(GoHome.Singleton) && !s.IsSupervised();
        }

        public class FhsMoveHook
        {
            public static void CurfewHook()
            {
                CurfewOrig();
                try
                {
                    if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null || GameUtils.IsOnVacation()) return;
                    bool stopped = false;  // EA's pass ended at a teen who is moving
                    foreach (Sim s in new List<Sim>(LotManager.Actors))
                    {
                        if (s == null || s.HasBeenDestroyed || !FhsOutLate(s)) continue;
                        if (MovingSituation.MovingInProgressForSim(s)) { stopped = true; continue; }
                        if (!stopped || s.IsBadTeen() || !FhsTry("curfewmovebreak", kFhsMove)) continue;
                        if (Sim.MakeSimGoHome(s, true, new InteractionPriority(s.IsGoodTeen() ? InteractionPriorityLevel.High : InteractionPriorityLevel.Autonomous))) FhsDone(true, kFhsMove);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhsMove + 2]++; }
            }
            public static void CurfewOrig() { }
        }

        // ---- petpotionowner ----------------------------------------------------------------------------------------------

        delegate bool FhsAddFn(Sims3.Gameplay.Inventory inv, string medator, ProductVersion version);

        public class FhsPotionHook
        {
            public bool GiveHook(Sim activeSim, TraitNames traitAdded, ProductVersion productVersion, ref bool bShowAddToInventoryTNS, ref bool bInHouseholdInventory, ref Sim rewardedSim)
            {
                if (traitAdded == TraitNames.YoungAgainPet)
                {
                    try
                    {
                        List<Sim> all = activeSim.Household.Sims;
                        float[] liking = new float[all.Count];
                        for (int i = 0; i < all.Count; i++)
                        {
                            Relationship r = all[i].GetRelationship(activeSim, false);
                            liking[i] = r == null ? float.NaN : r.LTR.Liking;
                        }
                        // EA keeps the first Sim for good when he does not know the pet; in all other cases its choice is right.
                        int best = FhsBest(liking);
                        if (best > 0 && float.IsNaN(liking[0]) && FhsTry("petpotionowner", kFhsPotion))
                        {
                            FhsAddFn add = (FhsAddFn)Bind(typeof(FhsAddFn), this, typeof(HudModel).GetMethod("AddObjToInventory", kFhsAll, null, new Type[] { typeof(Sims3.Gameplay.Inventory), typeof(string), typeof(ProductVersion) }, null));
                            if (add(all[best].Inventory, "youngAgainPetPotion", productVersion))
                            {
                                bInHouseholdInventory = false;
                                rewardedSim = all[best];
                                FhsDone(true, kFhsPotion);
                                return true;
                            }
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFhsPotion + 2]++; }
                }
                return GiveOrig(activeSim, traitAdded, productVersion, ref bShowAddToInventoryTNS, ref bInHouseholdInventory, ref rewardedSim);
            }
            public bool GiveOrig(Sim activeSim, TraitNames traitAdded, ProductVersion productVersion, ref bool bShowAddToInventoryTNS, ref bool bInHouseholdInventory, ref Sim rewardedSim) { return false; }
        }

        // ---- gardencredit ------------------------------------------------------------------------------------------------

        // The harvest sale that runs now. EA's method runs in full; only its credits to the other gardeners are held back. So other
        // changes to the same method (nectarcredit, #1589; salecredit, #1632) work with this one in any order.
        class FhsSale
        {
            public List<Gardening> Skills = new List<Gardening>();  // of the self-employed gardeners in the house
            public int[] Before;
            public Gardening Owner;
            public bool Asked, Counted, Hold;
        }
        static FhsSale sFhsSale;
        static readonly FieldInfo sFhsMoney = typeof(Gardening).GetField("mMoneyMadeFromGardening", kFhsAll);
        static readonly MethodInfo sFhsHasFlag = typeof(GameObject).GetMethod("HasFlags", kFhsAll);
        delegate bool FhsFlagFn(GameObject.FlagField f);

        // Null: not a harvest, or fewer than two gardeners who could be paid for it.
        static FhsSale FhsSaleOf(GameObject go, Sim seller)
        {
            if (seller == null || seller.Household == null || !((FhsFlagFn)Bind(typeof(FhsFlagFn), go, sFhsHasFlag))(GameObject.FlagField.WasHarvested)) return null;
            FhsSale r = new FhsSale();
            foreach (Sim s in seller.Household.Sims)
            {
                SkillBasedCareer job = s.OccupationAsSkillBasedCareer;
                Gardening g = job != null && job.Guid == OccupationNames.Gardener ? s.SkillManager.GetSkill<Gardening>(SkillNames.Gardening) : null;
                if (g != null) r.Skills.Add(g);
            }
            if (r.Skills.Count < 2) return null;
            r.Before = r.Skills.ConvertAll<int>(FhsMoneyOf).ToArray();
            return r;
        }

        static int FhsMoneyOf(Gardening g) { return (int)sFhsMoney.GetValue(g); }

        // Asked at EA's first credit: by then EA has booked the sale for the seller.
        static bool FhsHoldBack(FhsSale x, Gardening g)
        {
            if (!x.Asked)
            {
                x.Asked = true;
                int o = FhsOwner(x.Before, x.Skills.ConvertAll<int>(FhsMoneyOf).ToArray());
                if (o >= 0) x.Owner = x.Skills[o];
            }
            if (x.Owner == null || ReferenceEquals(x.Owner, g) || !x.Skills.Contains(g)) return false;
            if (!x.Counted)
            {
                x.Counted = true;
                x.Hold = FhsTry("gardencredit", kFhsGarden);
                if (x.Hold) FhsDone(true, kFhsGarden);
            }
            return x.Hold;
        }

        public class FhsSaleHook
        {
            public void SaleHook(Sim seller, int value)
            {
                FhsSale outer = sFhsSale, now = null;
                try { now = FhsSaleOf((GameObject)(object)this, seller); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhsGarden + 2]++; }
                sFhsSale = now;
                try { SaleOrig(seller, value); }
                finally { sFhsSale = outer; }
            }
            public void SaleOrig(Sim seller, int value) { }
        }

        public class FhsCreditHook
        {
            public void CreditHook(int simoleons)
            {
                if (sFhsSale != null)
                {
                    Gardening g = (object)this as Gardening;
                    try { if (g != null && FhsHoldBack(sFhsSale, g)) return; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFhsGarden + 2]++; }
                }
                CreditOrig(simoleons);
            }
            public void CreditOrig(int simoleons) { }
        }

        // ---- callpetshome ------------------------------------------------------------------------------------------------

        // EA's loop asks the humans only. A pet gets the same order with the same priority, behind what the player told it to do.
        // A horse under a rider comes with him; a pet that is carried comes with the one who carries it.
        public class FhsCallHook
        {
            public void CalledHook()
            {
                CalledOrig();
                try
                {
                    Sim caller = ((InteractionInstance)(object)this).InstanceActor as Sim;
                    if (caller == null || caller.Household == null) return;
                    foreach (Sim pet in caller.Household.Pets)
                    {
                        if (pet == null || pet.HasBeenDestroyed || !pet.InWorld || pet.LotCurrent == pet.LotHome || pet.Parent != null || pet.IsInBeingRiddenPosture
                            || pet.InteractionQueue.HasInteractionOfType(GoHome.Singleton) || !FhsTry("callpetshome", kFhsPets)) continue;
                        if (Sim.MakeSimGoHome(pet, false)) FhsDone(true, kFhsPets);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFhsPets + 2]++; }
            }
            public void CalledOrig() { }
        }
    }
}
