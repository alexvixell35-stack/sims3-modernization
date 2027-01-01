using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.TombObjects.AdventureRewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of ChipsStay.cs (docs/12701). Test game only, never saved. force: everything in one step, counters set to 0 first. result: the counters.
    public static partial class Fixes
    {
        delegate string ChstForce(Sim me);
        delegate void SrlcTrigger(Household from, Household to, List<Sim> movers, bool merge);
        delegate void SrlcDone();
        delegate void StktPay(bool draw, Sim winner, Sim loser);
        delegate bool ClstAsk();

        static object ChstCheck(string sw, string what, int slot, ChstForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else if (what == "make") line += ChstMake(me);
                else if (what == "clean") line += ChstClean();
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

        // ---- chipsstay -----------------------------------------------------------------------------------------------
        static Sim sChstBot;  // made one step before force

        static SimDescription ChstDesc(string name)
        {
            SimDescription d = OccultRobot.MakeRobot(OccultRobot.GetRobotRandomOutfitName(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, RobotForms.Humanoid));
            d.FirstName = name;
            return d;
        }

        static string ChstMake(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP11)) return "Into the Future is not installed; verdict: SETUP";
            SimDescription d = ChstDesc("Home");
            Household.NpcHousehold.Add(d);
            sChstBot = d.Instantiate(me.Position);
            if (sChstBot != null) sChstBot.Autonomy.IncrementAutonomyDisabled();
            return "ready " + (sChstBot != null);
        }

        static string ChstClean()
        {
            Sim s = sChstBot;
            sChstBot = null;
            if (s == null || s.HasBeenDestroyed) return "Plumbot taken away False";
            SimDescription d = s.SimDescription;
            s.Destroy();
            d.Dispose();
            return "Plumbot taken away True";
        }

        static bool ChstChip(SimDescription d, TraitChipName chip, int slot)
        {
            TraitChip t = TraitChipManager.CreateTraitChip(chip);
            return t != null && d.TraitChipManager.AddTraitChip(t, slot);
        }

        static bool ChstWorks(SimDescription d, TraitChipName chip)
        {
            TraitNames t = TraitChipManager.GetStaticElement(chip).HiddenTraitName;
            return t != TraitNames.Unknown && d.TraitManager.HasElement(t);
        }

        static ActiveDreamNode ChstWish(Sim s) { return WcSlot0(s.DreamsAndPromisesManager); }

        // What the three chips give. Each part on its own, for the line.
        static string ChstHas(Sim s, out int n)
        {
            SimDescription d = s.SimDescription;
            bool clean = ChstWorks(d, TraitChipName.Cleaner), sense = d.TraitManager.HasElement(TraitNames.SentienceChip),
                skill = d.SkillManager.GetSkillLevel(SkillNames.Cooking) > 0, wish = ChstWish(s) != null, name = d.FirstName == "Renamed";
            n = (clean ? 1 : 0) + (sense ? 1 : 0) + (skill ? 1 : 0) + (wish ? 1 : 0) + (name ? 1 : 0);
            return "cleaning " + clean + ", sentience " + sense + ", learned skill " + skill + ", wish " + wish + ", name " + name;
        }

        static string ChstForceRun(Sim me)
        {
            Sim s = sChstBot;
            if (s == null || s.HasBeenDestroyed || sWcPromise == null) return "no Plumbot from the step before; verdict: SETUP";
            SimDescription home = s.SimDescription;
            if (home.TraitChipManager == null) return "no chip manager at home; verdict: SETUP";
            home.TraitChipManager.UpgradeNumTraitChips(3);
            bool chips = ChstChip(home, TraitChipName.Cleaner, 0) && ChstChip(home, TraitChipName.AbilityToLearn, 1) && ChstChip(home, TraitChipName.Sentience, 2);
            Skill k = home.SkillManager.AddElement(SkillNames.Cooking);
            if (k != null) k.ForceGainPointsForLevelUp();
            DreamsAndPromisesManager.CreateAndIntitForSim(s);
            foreach (KeyValuePair<uint, DreamNodeInstance> w in DreamsAndPromisesManager.sMajorWishes)
            {
                home.LifetimeWish = w.Key;
                s.DreamsAndPromisesManager.TryAddLifetimeWish();
                if (ChstWish(s) != null) break;
            }
            home.FirstName = "Renamed";  // a name given after the Sentience chip
            int n;
            string before = ChstHas(s, out n);
            if (!chips || n != 5) return "before: chips " + chips + ", " + before + "; verdict: SETUP";

            // The travelling copy: the same number, in no household any more, three chips of its own that were put in while the Plumbot at home was there to be found.
            SimDescription trip = ChstDesc("Trip");
            trip.SimDescriptionId = home.SimDescriptionId;
            trip.TraitChipManager.ResetOwnerSimDescription(home.SimDescriptionId);
            trip.TraitChipManager.UpgradeNumTraitChips(3);
            bool copy = ChstChip(trip, TraitChipName.Cleaner, 0) && ChstChip(trip, TraitChipName.AbilityToLearn, 1) && ChstChip(trip, TraitChipName.Sentience, 2);
            bool same = object.ReferenceEquals(trip.TraitChipManager.Owner, home);
            if (!copy || !same) { trip.DisposeTravelImportedSimDesc(); return "copy: chips " + copy + ", finds the Plumbot at home " + same + "; verdict: SETUP"; }
            TraitChip one = trip.TraitChipManager.GetInstalledTraitChips()[0];
            trip.DisposeTravelImportedSimDesc();
            string after = ChstHas(s, out n);
            int inside = home.TraitChipManager.GetInstalledTraitChips().Count;
            bool thrown = trip.TraitChipManager == null && one.TraitChipSlot == -1;

            // An older save: his wish was ended, his chips and the wish's number are still there. Then the step after loading.
            uint number = home.LifetimeWish;
            s.DreamsAndPromisesManager.RemoveExistingLifetimeWish();
            if (!ChstWishLost(s) || !LotManager.Actors.Contains(s)) return "older save: wish lost " + ChstWishLost(s) + ", in the list of Sims " + LotManager.Actors.Contains(s) + "; verdict: SETUP";
            ChstLoaded(null, null);
            ActiveDreamNode again = ChstWish(s);
            bool back = again != null && home.LifetimeWish == number && again.NodeInstance.PrimitiveId == number;

            // Control: a manager thrown away with its own Plumbot takes the effects along, as before. Without the chip no wish is given back.
            home.TraitChipManager.Dispose();
            ChstLoaded(null, null);
            bool bare = ChstWish(s) != null;
            bool own = !ChstWorks(home, TraitChipName.Cleaner) && !home.TraitManager.HasElement(TraitNames.SentienceChip);
            string verdict = inside != 3 || !thrown || !own || bare ? "WRONG" : n == 5 && back ? "FIXED" : n == 0 && !back ? "BROKEN" : "WRONG";
            return "after the copy is gone: chips inside " + inside + ", " + after + "; copy's chips gone " + thrown + ", own removal still works " + own + "; older save: same wish back after loading " + back + ", without the chip " + bare + "; verdict: " + verdict;
        }

        public static object ChipsStayCheck(string what) { return ChstCheck("chipsstay", what, kChst, ChstForceRun); }

        // ---- splitrelic ----------------------------------------------------------------------------------------------
        static string SrlcForceRun(Sim me)
        {
            Household from = me.Household, to = null;
            foreach (Household h in Household.sHouseholdList) if (h != from && !h.IsSpecialHousehold && !h.HasObtained(UniqueObjectKey.PanguAxe)) { to = h; break; }
            Sim mover = null;
            foreach (Sim x in from.Sims) if (x.SimDescription.YoungAdultOrAbove) mover = x;
            if (to == null || mover == null || from.Sims.Count < 2 || sSrlcClaim == null) return "another household " + (to != null) + ", grown Sim " + (mover != null) + ", Sims " + from.Sims.Count + "; verdict: SETUP";
            SrlcTrigger split = (SrlcTrigger)Bind(typeof(SrlcTrigger), null, typeof(GameEntryMovingModel).GetMethod("TriggerSplitMergeHouseholdsCallback", kStaticAll));
            SrlcDone done = (SrlcDone)Bind(typeof(SrlcDone), null, typeof(GameEntryMovingModel).GetMethod("TriggerSplitMergeHouseholdsCompleteCallback", kStaticAll));
            UniqueObjectKey was = from.UniqueObjectsObtained;
            PanguAxe axe = GlobalFunctions.CreateObjectOutOfWorld("PanguAxe", ProductVersion.EP1) as PanguAxe;
            if (axe == null) return "no axe; verdict: SETUP";
            try
            {
                axe.SetPosition(me.Position);
                sSrlcClaim.Invoke(axe, new object[] { mover });
                if (axe.InInventory || axe.Household != from || !from.HasObtained(UniqueObjectKey.PanguAxe)) return "axe in an inventory " + axe.InInventory + ", owned by the family " + (axe.Household == from) + "; verdict: SETUP";
                List<Sim> movers = new List<Sim>();
                movers.Add(mover);
                string end = "goes on";
                try { split(from, to, movers, false); }
                catch (ResetException) { throw; }
                catch (Exception ex) { end = "breaks off: " + ex.GetType().Name; }
                bool mark = from.HasObtained(UniqueObjectKey.PanguAxe), stays = axe.Claimant != null && !movers.Contains(axe.Claimant) && axe.Claimant.Household == from, there = !axe.HasBeenDestroyed && !axe.InInventory;

                // Control: the axe in the pocket of the one who moves out goes to the family inventory, as before.
                string pocket = "goes on";
                bool put = mover.Inventory.TryToAdd(axe), kept = false;
                try { split(from, to, movers, false); done(); kept = from.SharedFamilyInventory.Inventory.Contains(axe) && from.HasObtained(UniqueObjectKey.PanguAxe); }
                catch (ResetException) { throw; }
                catch (Exception ex) { pocket = "breaks off: " + ex.GetType().Name; }
                string verdict = !put || !kept || pocket != "goes on" || !there ? "WRONG" : end == "goes on" && mark && stays ? "FIXED" : end == "breaks off: NullReferenceException" ? "BROKEN" : "WRONG";
                return "axe in the world, its owner moves out: the move " + end + ", family still has it " + (mark && stays) + ", axe still there " + there
                    + "; axe in the pocket: put " + put + ", " + pocket + ", to the family inventory " + kept + "; verdict: " + verdict;
            }
            finally { axe.Destroy(); from.UniqueObjectsObtained = was; }
        }

        public static object SplitRelicCheck(string what) { return ChstCheck("splitrelic", what, kSrlc, SrlcForceRun); }

        // ---- soccertickets -------------------------------------------------------------------------------------------
        static readonly Type sStktTicket = typeof(SoccerGoal).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.FestivalTicket");
        static readonly FieldInfo sStktNumber = sStktTicket == null ? null : sStktTicket.GetField("mNumTickets", kInstAll);

        static List<GameObject> StktTickets(Sim s)
        {
            List<GameObject> all = new List<GameObject>();
            foreach (GameObject o in s.Inventory.FindAll<GameObject>(false)) if (sStktTicket.IsInstanceOfType(o)) all.Add(o);
            return all;
        }

        static int StktCount(Sim s)
        {
            int n = 0;
            foreach (GameObject t in StktTickets(s)) n += (int)sStktNumber.GetValue(t);
            return n;
        }

        // The end of a match at this score, with the call that EA's Run makes for it. Gives "a/b", the tickets each got.
        static string StktMatch(SoccerGoal goal, Sim a, Sim b, int mine, int theirs)
        {
            InteractionDefinition def = (InteractionDefinition)sStktRun.GetField("Singleton", kStaticAll).GetValue(null);
            InteractionInstance i = def.CreateInstance(goal, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sStktRun.GetField("mOpponent", kInstAll).SetValue(i, b);
            sStktMine.SetValue(i, mine);
            sStktTheirs.SetValue(i, theirs);
            StktPay pay = (StktPay)Bind(typeof(StktPay), i, sStktRun.GetMethod("CheckForGiveFestivalTickets", kInstAll));
            int x = StktCount(a), y = StktCount(b);
            if (mine > theirs) pay(false, a, b);
            else if (mine == theirs) pay(true, a, b);
            else pay(false, b, a);
            return (StktCount(a) - x) + "/" + (StktCount(b) - y);
        }

        static string StktForceRun(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) return "Seasons is not installed; verdict: SETUP";
            SoccerGoal goal = null;
            foreach (SoccerGoal g in Sims3.Gameplay.Queries.GetObjects<SoccerGoal>()) if (g.LotCurrent != null && !g.LotCurrent.IsWorldLot && g.InWorld) { goal = g; break; }
            bool away = goal == null;  // bought but not put down: it only has to count as standing on a lot
            if (away) foreach (SoccerGoal g in Sims3.Gameplay.Queries.GetObjects<SoccerGoal>()) if (!g.HasBeenDestroyed) { goal = g; break; }
            FieldInfo on = typeof(GameObject).GetField("mLotCurrent", kInstAll);
            Sim a = null, b = null;
            foreach (Sim s in me.Household.Sims) if (s.IsSelectable && s.Inventory != null) { if (a == null) a = s; else if (b == null) b = s; }
            FieldInfo type = typeof(Lot).GetField("mMetaAutonomyType", kInstAll);
            if (sStktNumber == null) return "no ticket class; verdict: SETUP";
            if (goal == null || b == null || type == null || sStktKicks == null || on == null || away && goal.Parent != null) return "goal " + (goal != null) + ", two Sims " + (b != null) + ", lot type " + (type != null) + "; verdict: SETUP";
            object onWas = on.GetValue(goal);
            if (away) on.SetValue(goal, me.LotHome);
            Lot lot = goal.LotCurrent;
            object was = type.GetValue(lot);
            int k = (int)sStktKicks.GetValue(null), x0 = StktCount(a), y0 = StktCount(b);
            try
            {
                type.SetValue(lot, Lot.MetaAutonomyType.FestivalLot);
                if (lot.GetMetaAutonomyType != Lot.MetaAutonomyType.FestivalLot) return "the lot is no festival lot; verdict: SETUP";
                string none = StktMatch(goal, a, b, 0, 0), led = StktMatch(goal, a, b, 1, 0), draw = StktMatch(goal, a, b, k, k), won = StktMatch(goal, a, b, k + 1, k - 1);
                string verdict = draw == "0/0" || won == "0/0" ? "WRONG" : none == "0/0" && led == "0/0" ? "FIXED" : none == draw && led == won ? "BROKEN" : "WRONG";
                return "tickets: broken off before the first kick " + none + ", at 1:0 " + led + "; full match " + k + ":" + k + " " + draw + ", " + (k + 1) + ":" + (k - 1) + " " + won + "; verdict: " + verdict;
            }
            finally
            {
                type.SetValue(lot, was);
                if (away) on.SetValue(goal, onWas);
                StktBack(a, x0);
                StktBack(b, y0);
            }
        }

        // Takes the tickets of this check away again.
        static void StktBack(Sim s, int had)
        {
            List<GameObject> all = StktTickets(s);
            for (int i = all.Count - 1; i >= 0 && StktCount(s) > had; i--) if (s.Inventory.TryToRemove(all[i])) all[i].Destroy();
        }

        public static object SoccerTicketsCheck(string what) { return ChstCheck("soccertickets", what, kStkt, StktForceRun); }

        // ---- contestlist ---------------------------------------------------------------------------------------------
        static void ClstClock(float hour)
        {
            float d = hour - SimClock.HoursPassedOfDay;
            if (d < 0f) d += 24f;
            SimClock.TicksAdvanced += SimClock.ConvertToTicks(d, TimeUnit.Hours);
        }

        static bool ClstListed(ClstKind k, object hole, Sim s)
        {
            foreach (object x in (IEnumerable)k.List.GetValue(hole)) if ((Sim)k.Who.GetValue(x) == s) return true;
            return false;
        }

        // EA's list sorts by itself: the higher score comes first.
        static void ClstEnter(ClstKind k, object hole, Sim s, float score)
        {
            object x = Activator.CreateInstance(k.Contestant, new object[] { s, score });
            k.List.FieldType.GetMethod("Add", kInstAll).Invoke(k.List.GetValue(hole), new object[] { x });
        }

        static readonly FieldInfo sClstState = typeof(InteractionInstance).GetField("mInteractionState", kInstAll), sClstExit = typeof(Sim).GetField("mExitReason", kInstAll);

        // The contest as first order of this Sim. Its state is set by hand: nobody walks in this check.
        static InteractionInstance ClstOrder(ClstKind k, GameObject hole, Sim s)
        {
            InteractionDefinition def = (InteractionDefinition)k.Order.GetField("Singleton", kStaticAll).GetValue(null);
            InteractionInstance i = def.CreateInstance(hole, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ClstQueue(s).Insert(0, i);
            ClstState(i, "StandardEntry");
            return i;
        }

        static List<InteractionInstance> ClstQueue(Sim s) { return (List<InteractionInstance>)typeof(InteractionQueue).GetField("mInteractionList", kInstAll).GetValue(s.InteractionQueue); }
        static void ClstState(InteractionInstance i, string state) { sClstState.SetValue(i, Enum.Parse(sClstState.FieldType, state)); }

        static int ClstPlace(ClstKind k, object hole, Sim s)
        {
            return k == sClstArb ? (int)k.Building.GetMethod("GetCompetitionWinningPlacement", kInstAll).Invoke(hole, new object[] { s }) : 0;
        }

        // Two Sims of the family are on the list; one is in the contest, the other was cancelled and has left. Then the contest closes while the cancelled one still has
        // the order: once with the cancel just given, once walking out. Then the one who finished walks out, and then it is the next day, with nobody inside.
        // good / bad: read as fixed / as in EA's game.
        static string ClstCase(ClstKind k, GameObject hole, string ask, Sim gone, Sim stays, ref int good, ref int bad)
        {
            long ticks = SimClock.TicksAdvanced;
            object goneExit = sClstExit.GetValue(gone), staysExit = sClstExit.GetValue(stays);
            InteractionInstance order = null, late = null;
            try
            {
                sClstExit.SetValue(gone, ExitReason.None);
                sClstExit.SetValue(stays, ExitReason.None);
                ClstAsk open = (ClstAsk)Bind(typeof(ClstAsk), hole, k.Building.GetMethod(ask, kInstAll));
                float start = (float)k.Building.GetField("kCompetitionStartHour", kStaticAll).GetValue(null), hours = (float)k.Building.GetField("kCompetitionDuration", kStaticAll).GetValue(null);
                ClstClock(start + 0.25f);
                if (!open()) return "no contest at its hour";
                order = ClstOrder(k, hole, stays);
                if (!order.StandardEntryCalled || order.StandardExitCalled || stays.InteractionQueue.GetHeadInteraction() != order) return "the order is not the first one or not inside";
                ClstEnter(k, hole, gone, 50f);
                ClstEnter(k, hole, stays, 5f);
                open();  // the look that the loop of the one inside takes all the time
                bool left = ClstListed(k, hole, gone), inside = ClstListed(k, hole, stays);
                int place = ClstPlace(k, hole, stays);

                ClstClock(start + hours + 0.05f);
                late = ClstOrder(k, hole, gone);
                bool[] at = new bool[2];
                int[] places = new int[2];
                for (int i = 0; i < 2; i++)
                {
                    if (!ClstListed(k, hole, gone)) ClstEnter(k, hole, gone, 50f);
                    if (i == 0) sClstExit.SetValue(gone, ExitReason.UserCanceled);
                    else { sClstExit.SetValue(gone, ExitReason.None); ClstState(late, "StandardExitDoNotValidateUseList"); }
                    k.Open.SetValue(hole, true);
                    if (open()) return "the contest does not close at its hour";
                    at[i] = ClstListed(k, hole, gone);
                    places[i] = ClstPlace(k, hole, stays);
                }
                ClstState(order, "StandardExitDoNotValidateUseList");
                open();  // a later look: who finished stays on the list, so that the places count him
                bool counted = ClstListed(k, hole, stays);

                ClstQueue(stays).Remove(order);
                ClstQueue(gone).Remove(late);
                k.Open.SetValue(hole, true);  // a contest that nobody saw closing: EA empties the list only after such a look
                SimClock.TicksAdvanced += SimClock.ConvertToTicks(24f - hours, TimeUnit.Hours);
                bool next = open() && !ClstListed(k, hole, gone) && !ClstListed(k, hole, stays);
                bool first = place < 2 && places[0] < 2 && places[1] < 2, second = place != 1 && places[0] != 1 && places[1] != 1;
                if (inside && counted && !left && !at[0] && !at[1] && next && first) good++;
                if (inside && counted && left && at[0] && at[1] && !next && second) bad++;
                bool arb = k == sClstArb;
                return "cancelled Sim still listed " + left + ", the other listed " + inside + (arb ? " in place " + place : "")
                    + ", at the closing just cancelled " + at[0] + (arb ? " place " + places[0] : "") + ", walking out " + at[1] + (arb ? " place " + places[1] : "")
                    + ", who finished is counted " + counted + ", next day both free to enter " + next;
            }
            finally
            {
                if (order != null) ClstQueue(stays).Remove(order);
                if (late != null) ClstQueue(gone).Remove(late);
                sClstExit.SetValue(gone, goneExit);
                sClstExit.SetValue(stays, staysExit);
                SimClock.TicksAdvanced = ticks;
            }
        }

        static string ClstForceRun(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP7)) return "Supernatural is not installed; verdict: SETUP";
            Sim a = null, b = null;
            foreach (Sim s in me.Household.Sims) if (s.InteractionQueue != null && !s.HasBeenDestroyed) { if (a == null) a = s; else if (b == null) b = s; }
            if (b == null || !sClstArb.Ready || !sClstVault.Ready) return "two Sims " + (b != null) + ", names found " + (sClstArb.Ready && sClstVault.Ready) + "; verdict: SETUP";
            if (sClstState == null || sClstExit == null) return "order state " + (sClstState != null) + ", exit reason " + (sClstExit != null) + "; verdict: SETUP";
            int good = 0, bad = 0;
            // Buildings of the check's own, in no world: the lists of real ones are not touched.
            string arb = ClstCase(sClstArb, new Arboretum(), "IsAGardeningCompetitionInProgressAndIfNecessaryStartOne", a, b, ref good, ref bad);
            string vault = ClstCase(sClstVault, new VaultOfAntiquity(), "IsACompetitionInProgressAndIfNecessaryStartOne", a, b, ref good, ref bad);
            return "arboretum: " + arb + "; vault: " + vault + "; verdict: " + (good == 2 ? "FIXED" : bad == 2 ? "BROKEN" : "WRONG");
        }

        public static object ContestListCheck(string what) { return ChstCheck("contestlist", what, kClst, ClstForceRun); }
    }
}
