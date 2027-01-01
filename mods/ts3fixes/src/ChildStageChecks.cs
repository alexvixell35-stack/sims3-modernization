using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of ChildStage.cs (docs/12686). "make" puts Sims and things of our own into the town, "clean" takes them away. Test game only, never saved.
    //   childorderseat  make: a table and chair like a real one of the town on an open community lot, and a child who is told to sit there. sat: waits for that.
    //                   force: EA's step that hands the order to a waiter (there is none, so nothing is cooked), then EA's order to wait, as the four orders give it.
    //                   The switch synthwaiter, where the build has it, is off from then until "clean". serve: a meal is put where the waiter puts it.
    //                   look: does the child eat it? Only "look" gives the verdict.
    //   pregnantstage   make: a stage and a woman with a DJ booth and skill on an open community lot. force: EA's menu test and EA's test of the show, for her as she is
    //                   and with the mark "visibly pregnant", which is set for this step only.
    //   childtiehorse   make: a child, a woman and a horse of one household at a bought hitching post. force: EA's menu test and list; the mark "wears a bridle" is set for
    //                   this step only.
    public static partial class Fixes
    {
        delegate bool PgsTest(Sim a, ShowStage target, bool autonomous, ref GreyedOutTooltipCallback tip);
        delegate bool CthTest(Sim a, HitchingPost target, bool autonomous, ref GreyedOutTooltipCallback tip);
        static readonly List<Sim> sCdoSims = new List<Sim>();
        static readonly List<GameObject> sCdoThings = new List<GameObject>();
        static Lot sCdoLot;
        static InteractionInstance sCsoWait;
        static IGameObject sCsoMeal;
        static bool sCsoTaken;
        const string kCsoOther = "synthwaiter";  // another fix of ours (docs/12326), not in every build: it ends a wait at once when no waiter has the order, and here there is none
        static bool sCsoMuted, sCsoOtherSet;     // it was on and is off for this test; its entry in the switch table was there before

        static Sim CdoAdd(SimDescription d, Vector3 at)
        {
            if (d == null) return null;
            Household.NpcHousehold.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            sCdoSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim CdoSim(CASAgeGenderFlags age, Vector3 at) { return CdoAdd(Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), at); }

        // A free place near this point; false when there is none on this lot.
        static bool CdoPut(GameObject o, Vector3 near, Lot lot)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd) || LotManager.GetLotAtPoint(pos) != lot) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        // Puts the thing on the first open community lot with room for it.
        static bool CdoOut(GameObject o)
        {
            sCdoLot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || !l.IsCommunityLot || !l.IsOpenVenue() || !CdoPut(o, l.Position, l)) continue;
                sCdoLot = l;
                return true;
            }
            return false;
        }

        static string CdoClean()
        {
            int bad = 0;
            foreach (Sim s in sCdoSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            if (sCsoMeal != null)
                try { if (!sCsoMeal.HasBeenDestroyed) sCsoMeal.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            for (int i = sCdoThings.Count - 1; i >= 0; i--)
                try { if (!sCdoThings[i].HasBeenDestroyed) sCdoThings[i].Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sCdoSims.Clear();
            sCdoThings.Clear();
            sCdoLot = null;
            sCsoWait = null;
            sCsoMeal = null;
            sCsoTaken = false;
            CsoUnmute();
            return "test Sims and things taken away, failed " + bad;
        }

        // ---- childorderseat ------------------------------------------------------------------------------------------------

        static string CsoMake()
        {
            TableDining like = null;
            ChairDining seat = null;
            Slot place = Slot.None;
            foreach (TableDining t in Sims3.Gameplay.Queries.GetObjects<TableDining>())
            {
                foreach (SlotPair p in t.FoodSlotPairs)
                {
                    ChairDining c = t.GetContainedObject(p.ChairSlot) as ChairDining;
                    if (c == null || c is IChairBarStool) continue;
                    like = t; seat = c; place = p.ChairSlot;
                    break;
                }
                if (like != null) break;
            }
            if (like == null) return "no dining table with a chair in town; verdict: SETUP";
            TableDining table = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as TableDining;
            ChairDining chair = GlobalFunctions.CreateObjectOutOfWorld(seat.GetResourceKey()) as ChairDining;
            if (table != null) sCdoThings.Add(table);
            if (chair != null) sCdoThings.Add(chair);
            if (table == null || chair == null) return "table made " + (table != null) + ", chair made " + (chair != null) + "; verdict: SETUP";
            if (!CdoOut(table)) return "no open community lot with room for a table; verdict: SETUP";
            table.AddToWorld();
            bool at = chair.ParentToSlot(table, place);
            chair.AddToWorld();
            Sim child = CdoSim(CASAgeGenderFlags.Child, table.Position);
            bool near = child != null && CdoPut(child, table.Position, sCdoLot);
            bool told = near && child.InteractionQueue.Add(Sit.Singleton.CreateInstance(chair, child, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            bool ok = at && near && told;
            return "ready " + ok + (ok ? "" : ", chair at the table " + at + ", child beside it " + near + ", told to sit " + told + "; verdict: SETUP");
        }

        static void CsoMute()
        {
            if (!ShortcutOn(kCsoOther)) return;  // also false in a build without it
            sCsoOtherSet = sSwitches.ContainsKey(kCsoOther);
            sCsoMuted = true;
            sSwitches[kCsoOther] = false;
            SwitchesChanged();
        }

        static void CsoUnmute()
        {
            if (!sCsoMuted) return;
            sCsoMuted = false;
            if (sCsoOtherSet) sSwitches[kCsoOther] = true; else sSwitches.Remove(kCsoOther);
            SwitchesChanged();
        }

        static bool CsoSits() { return sCdoSims[0].Posture is SittingPosture && sCdoSims[0].Posture.Container == sCdoThings[1]; }

        static Recipe CsoRecipe()
        {
            Recipe any = null;
            foreach (Recipe r in Recipe.Recipes)
            {
                if (r.IsSnack || r.IsPetFood) continue;
                if (r.Key == "Waffles") return r;
                if (any == null) any = r;
            }
            return any;
        }

        static string CsoForce()
        {
            Sim child = sCdoSims[0];
            TableDining table = (TableDining)sCdoThings[0];
            ChairDining chair = (ChairDining)sCdoThings[1];
            Recipe dish = CsoRecipe();
            Slot place = table.GetFoodSlotInFrontOfChair(chair);
            bool community = table.LotCurrent != null && table.LotCurrent.IsCommunityLot, empty = place != Slot.None && table.GetContainedObject(place) == null;
            if (!CsoSits() || dish == null || !community || !empty)
                return "sits " + CsoSits() + ", dish " + (dish != null) + ", table on a community lot " + community + ", place free " + empty + "; verdict: SETUP";
            FutureFoodSynthesizer.SetupWaiterInteraction(child, table, dish.Key, dish, null, Recipe.MealDestination.SurfaceOnly, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, chair);
            CsoMute();
            sCsoWait = new FutureFoodSynthesizer.WaitForFood.Definition(place).CreateInstance(table, child, new InteractionPriority(InteractionPriorityLevel.High), true, true);
            sCsoTaken = child.InteractionQueue.Add(sCsoWait);
            return "the order to wait is taken " + sCsoTaken + ", " + kCsoOther + " switched off for the test " + sCsoMuted;
        }

        static string CsoServe()
        {
            Sim child = sCdoSims[0];
            TableDining table = (TableDining)sCdoThings[0];
            bool waits = child.CurrentInteraction == sCsoWait;
            if (sCsoWait == null || !CsoSits() || waits != sCsoTaken) return "order given " + (sCsoWait != null) + ", sits " + CsoSits() + ", waits " + waits + "; verdict: SETUP";
            IFoodContainer meal = CsoRecipe().CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Nice);
            sCsoMeal = meal;
            sCsoAte = false;
            child.Motives.SetValue(CommodityKind.Hunger, -50f);  // a full Sim is done with the first bite
            bool down = meal is PreparedFood && meal.ParentToSlot(table, table.GetFoodSlotInFrontOfChair(sCdoThings[1]));
            return "waits " + waits + ", meal on the table " + down + (down ? "" : ", made " + (meal != null) + "; verdict: SETUP");
        }

        static bool sCsoAte;

        static string CsoLook()
        {
            if (sCsoMeal == null) return "\"serve\" comes first; verdict: SETUP";
            InteractionInstance now = sCdoSims[0].CurrentInteraction;
            bool eats = sCsoAte |= (now is Sims3.Gameplay.Objects.CookingObjects.Eat || now is Sims3.Gameplay.Objects.CookingObjects.EatHeldFood) && now.Target == sCsoMeal;  // the order to eat goes over into eating what is on the plate
            string why = "";
            if (!eats)
            {
                Sim child = sCdoSims[0];
                bool gone = ((GameObject)sCsoMeal).HasBeenDestroyed;
                why = "; she does " + (now == null ? "nothing" : now.GetType().Name) + ", hunger " + (int)child.Motives.GetValue(CommodityKind.Hunger) + ", exit reason " + child.ExitReason
                    + ", the meal arrived " + (sCsoWait != null && ((FutureFoodSynthesizer.WaitForFood.Definition)sCsoWait.InteractionDefinition).mFoodArrived) + ", is gone " + gone;
                if (!gone)
                {
                    InteractionInstance eat = Sims3.Gameplay.Objects.CookingObjects.Eat.Singleton.CreateInstance(sCsoMeal, child, new InteractionPriority(InteractionPriorityLevel.High), true, true);
                    GreyedOutTooltipCallback tip = null;
                    InteractionInstanceParameters p = eat.GetInteractionParameters();
                    why += ", in use " + sCsoMeal.InUse + ", on " + (sCsoMeal.Parent == null ? "nothing" : sCsoMeal.Parent.GetType().Name) + ", the game's answer to eating " + eat.InteractionDefinition.Test(ref p, ref tip);
                }
            }
            return "order to wait taken " + sCsoTaken + ", eats the meal " + eats + why + "; verdict: " + (sCsoTaken ? eats ? "FIXED" : "SETUP (not yet)" : eats ? "WRONG" : "BROKEN");
        }

        // ---- pregnantstage -------------------------------------------------------------------------------------------------

        // A thing of Showtime by its number in the game's catalogue.
        static GameObject PgsThing(ulong number)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(number, 0x319E4F1Du, 0x58000000u)) as GameObject;
            if (g != null) sCdoThings.Add(g);
            return g;
        }

        static string PgsMake()
        {
            GameObject stage = PgsThing(0x98D191ul), booth = PgsThing(0x98D1A1ul);
            if (!(stage is ShowStage) || !(booth is DJTurntable)) return "stage made " + (stage == null ? "no" : stage.GetType().Name) + ", DJ booth made " + (booth == null ? "no" : booth.GetType().Name) + "; verdict: SETUP";
            if (!CdoOut(stage)) return "no open community lot with room for a stage; verdict: SETUP";
            stage.AddToWorld();
            Sim her = CdoSim(CASAgeGenderFlags.Adult, stage.Position);
            if (her == null) return "no test Sim; verdict: SETUP";
            bool near = CdoPut(her, stage.Position, sCdoLot), has = her.Inventory.TryToAddTemporary(booth);
            Skill dj = her.SkillManager.AddElement(SkillNames.DJTurntable);
            if (dj != null) dj.ForceSkillLevelUp(DJTurntable.kShowStageAvailable);
            bool ok = near && has && ((ShowStage)stage).SimHasDJTurntable(her) == booth;
            return "ready " + ok + (ok ? "" : ", beside the stage " + near + ", booth in the pocket " + has + ", DJ level " + her.SkillManager.GetSkillLevel(SkillNames.DJTurntable) + "; verdict: SETUP");
        }

        static string PgsOne(Sim her, ShowStage stage, out bool offered, out bool told, out bool show)
        {
            ShowStage.SetupStage.Definition d = new ShowStage.SetupStage.Definition(ShowStage.SetupStage.Definition.eSetupMode.VenueTemplate);
            GreyedOutTooltipCallback tip = null;
            offered = ((PgsTest)Bind(typeof(PgsTest), d, d.GetType().GetMethod("Test", kInstAll, null, new Type[] { typeof(Sim), typeof(ShowStage), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null)))(her, stage, false, ref tip);
            told = tip != null && tip() == Localization.LocalizeString(her.IsFemale, "Gameplay/Actors/Sim:PregnantFailure");
            // as in EA's StartTheShow
            FieldInfo star = typeof(ShowStage).GetField("mPerformingSim", kInstAll);
            object was = star.GetValue(stage);
            bool listed = stage.SimsWithATurntable.ContainsKey(her.SimDescription.SimDescriptionId);
            if (!listed) stage.SimsWithATurntable.Add(her.SimDescription.SimDescriptionId, stage.SimHasDJTurntable(her));
            star.SetValue(stage, her);
            try { show = ((InteractionDefinition)sPgsShowDj.GetField("Singleton", kCdoAll).GetValue(null)).CreateInstance(stage, her, new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, false).Test(); }
            finally
            {
                star.SetValue(stage, was);
                if (!listed) stage.SimsWithATurntable.Remove(her.SimDescription.SimDescriptionId);
            }
            return "Set Up Stage offered " + offered + ", greyed with the game's text " + told + ", the show itself allowed " + show;
        }

        delegate void PgsMark(bool value);

        static string PgsForce()
        {
            Sim her = sCdoSims[0];
            ShowStage stage = (ShowStage)sCdoThings[0];
            bool open = stage.LotCurrent != null && stage.LotCurrent.IsOpenVenue();
            if (her.LotCurrent != stage.LotCurrent || !open || stage.InSimFest || stage.ShowInProgress || stage.SimHasDJTurntable(her) == null)
                return "on the stage's lot " + (her.LotCurrent == stage.LotCurrent) + ", open " + open + ", SimFest " + stage.InSimFest + ", show on " + stage.ShowInProgress + ", DJ booth " + (stage.SimHasDJTurntable(her) != null) + "; verdict: SETUP";
            bool o1, t1, s1, o2, t2, s2;
            string line = "not pregnant: " + PgsOne(her, stage, out o1, out t1, out s1);
            PgsMark mark = (PgsMark)Bind(typeof(PgsMark), her.SimDescription, typeof(SimDescription).GetProperty("IsVisuallyPregnant", kInstAll).GetSetMethod(true));  // another fix swaps it: no Invoke
            mark(true);
            try { line += "; visibly pregnant: " + PgsOne(her, stage, out o2, out t2, out s2); }
            finally { mark(false); }
            return line + "; verdict: " + (!o1 || !s1 || s2 ? "SETUP" : o2 && !t2 ? "BROKEN" : !o2 && t2 ? "FIXED" : "WRONG");
        }

        // ---- childtiehorse -------------------------------------------------------------------------------------------------

        static string CthMake(Sim me)
        {
            HitchingPost[] posts = me.LotHome.GetObjects<HitchingPost>();
            if (posts.Length == 0) return "no hitching post at home; verdict: SETUP";
            Vector3 at = posts[posts.Length - 1].Position;
            Sim child = CdoSim(CASAgeGenderFlags.Child, at), woman = CdoSim(CASAgeGenderFlags.Adult, at);
            Sim horse = CdoAdd(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse), at);
            bool made = child != null && woman != null && horse != null;
            bool near = made && CdoPut(child, at, me.LotHome) && CdoPut(woman, at, me.LotHome) && CdoPut(horse, at, me.LotHome);
            return "ready " + near + (near ? "" : ", Sims and horse made " + made + "; verdict: SETUP");
        }

        static string CthOne(Sim s, HitchingPost post, out bool offered, out bool told, out int choice)
        {
            GreyedOutTooltipCallback tip = null;
            InteractionDefinition d = (InteractionDefinition)sCthTieUp.GetField("Singleton", kCdoAll).GetValue(null);
            offered = ((CthTest)Bind(typeof(CthTest), d, sCthTieUpDef.GetMethod("Test", kInstAll, null, new Type[] { typeof(Sim), typeof(HitchingPost), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null)))(s, post, false, ref tip);
            told = tip != null && tip() == Localization.LocalizeString(s.IsFemale, kCthText, s);
            bool inUse, full;
            choice = HitchingPost.GetHitchableHorses(s, post, out inUse, out full).Count;
            return "offered " + offered + ", greyed with the game's text " + told + ", horses to choose " + choice;
        }

        static string CthForce(Sim me)
        {
            Sim child = sCdoSims[0], woman = sCdoSims[1], horse = sCdoSims[2];
            HitchingPost[] posts = me.LotHome.GetObjects<HitchingPost>();
            if (posts.Length == 0) return "no hitching post at home; verdict: SETUP";
            HitchingPost post = posts[posts.Length - 1];
            bool home = child.LotCurrent == me.LotHome && woman.LotCurrent == me.LotHome && horse.LotCurrent == me.LotHome, bare = horse.CurrentOutfitCategory != OutfitCategories.Bridle;
            InteractionPriority order = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            bool kidMay = Saddle.SaddleHorse.Singleton.CreateInstance(horse, child, order, false, true).Test(), sheMay = Saddle.SaddleHorse.Singleton.CreateInstance(horse, woman, order, false, true).Test();
            if (!home || !bare || kidMay || !sheMay) return "all at home " + home + ", horse without a bridle " + bare + ", putting it on: child may " + kidMay + ", woman may " + sheMay + "; verdict: SETUP";
            bool o1, t1, o2, t2, o3, t3;
            int n1, n2, n3;
            string line = "no bridle, child: " + CthOne(child, post, out o1, out t1, out n1) + "; no bridle, woman: " + CthOne(woman, post, out o2, out t2, out n2);
            FieldInfo looks = typeof(Sim).GetField("mVisibleOutfitInfo", kInstAll);
            object was = looks.GetValue(horse), worn = looks.GetValue(horse);
            looks.FieldType.GetField("Category", kInstAll).SetValue(worn, OutfitCategories.Bridle);
            looks.SetValue(horse, worn);
            bool bridled;
            try
            {
                bridled = horse.CurrentOutfitCategory == OutfitCategories.Bridle;
                line += "; with a bridle, child: " + CthOne(child, post, out o3, out t3, out n3);
            }
            finally { looks.SetValue(horse, was); }
            return line + "; verdict: " + (!bridled || !o2 || n2 != 1 || !o3 || n3 != 1 ? "SETUP" : o1 && !t1 && n1 == 1 ? "BROKEN" : !o1 && t1 && n1 == 0 ? "FIXED" : "WRONG");
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        static object CdoCheck(string sw, string what, int slot, int sims)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += CdoClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make")
                {
                    CdoClean();
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += slot == kCso ? CsoMake() : slot == kPgs ? PgsMake() : CthMake(me);
                }
                else if (sCdoSims.Count < sims) line += "\"make\" comes first; verdict: SETUP";
                else if (sCdoSims[0].HasBeenDestroyed || sCdoSims[sims - 1].HasBeenDestroyed) line += "a test Sim is gone; verdict: SETUP";
                else if (what == "force") line += slot == kCso ? CsoForce() : slot == kPgs ? PgsForce() : CthForce(me);
                else if (slot == kCso && what == "sat") line += "sits at the table " + CsoSits();
                else if (slot == kCso && what == "serve") line += CsoServe();
                else if (slot == kCso && what == "look") line += CsoLook();
                else line += "unknown word; verdict: SETUP";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object ChildOrderSeatCheck(string what) { return CdoCheck("childorderseat", what, kCso, 1); }
        public static object PregnantStageCheck(string what) { return CdoCheck("pregnantstage", what, kPgs, 1); }
        public static object ChildTieHorseCheck(string what) { return CdoCheck("childtiehorse", what, kCth, 3); }
    }
}
