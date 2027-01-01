using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of HomeThings.cs (docs/12677). "make" puts women of our own (and the things) on the home lot, the next steps come some seconds later, "clean" takes
    // everything away. Test game only, never saved.
    //   toystay        EA's two games given to three guests: two are stopped once they play, the third is reset in mid-game. Forced: the pet stone's chance to break is 0 meanwhile.
    //   sellsculpture  EA's order twice: at a free station, and at one in use, where EA's walk ends with "no".
    //   nectartaste    EA's tasting, given to a townie at a rack with one bottle.
    //   foodwaiter     EA's own order step, again and again, with two machines and one waiter. Forced: the waiter's job, in memory only.
    //   rideface       EA's own way to mount and to start a chat; the other woman is put behind the horse.
    //   shylook        EA's own number for every object in the room, as a Shy Sim and as one without traits.
    public static partial class Fixes
    {
        delegate string HthStep(string what, Sim me);
        delegate string HthPiece(Sim actor, Sim target, SculptingSkill.SkillSculptureData sculpture, SculptureComponent.SculptureMaterial material, SculptingSkill skill);
        delegate float HthLook(GameObject candidate, bool behind);

        static readonly List<Sim> sHthSims = new List<Sim>();
        static readonly List<GameObject> sHthThings = new List<GameObject>();
        static readonly FieldInfo sHthStoneJig = sTtyStone == null ? null : sTtyStone.GetField("mJig", kHthAll), sHthRole = typeof(FutureFoodSynthesizer).GetField("mCurrentRole", kHthAll);
        static float sHthDrop = -1f;
        static InteractionInstance sHthOne, sHthTwo, sHthThree;
        static FutureFoodSynthesizer sHthStaffed;
        static string sHthSaid;
        static int sHthWas, sHthStage;  // stage: what "look" waits for

        static string HthWoman(Sim near, bool horse)
        {
            SimDescription d = horse ? GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse)
                : Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return "the game made no " + (horse ? "horse" : "woman");
            Household.NpcHousehold.Add(d);  // the horse too: EA lets a Sim mount only a horse of the own household, or one that was lent
            Sim s = d.Instantiate(near.Position);
            if (s == null) return "the new Sim could not be put into the world";
            sHthSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.GreetSimOnLot(near.LotHome);  // a guest who was let in
            s.Motives.MaxEverything();
            s.Motives.FreezeDecayEverythingExcept();
            return HthSpot(s, near.LotHome.GetRandomPosition(false, true)) ? null : "no room for a Sim on the home lot";
        }

        static bool HthSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        static string HthClean()
        {
            int bad = 0;
            sHthOne = sHthTwo = sHthThree = null;
            if (sHthDrop >= 0f) { PetStone.kPercentChanceDrop = sHthDrop; sHthDrop = -1f; }
            if (sHthStaffed != null && !sHthStaffed.HasBeenDestroyed) sHthRole.SetValue(sHthStaffed, null);
            sHthStaffed = null;
            foreach (GameObject g in sHthThings) try { if (!g.HasBeenDestroyed) g.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sHthSims) try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sHthThings.Clear();
            sHthSims.Clear();
            return "test Sims and things taken away, failed " + bad;
        }

        static bool HthOrder(Sim s, InteractionDefinition d, IGameObject target, bool own, out InteractionInstance i)
        {
            i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), own, true);
            return i != null && s.InteractionQueue.Add(i);
        }

        static bool HthBusy(Sim s, InteractionInstance i) { return i != null && s.InteractionQueue != null && s.InteractionQueue.HasInteraction(i); }

        static object HthCheck(string sw, string what, int slot, HthStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += HthClean();
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome) line += "no selected Sim on its home lot; verdict: SETUP";
                else
                {
                    if (what == "make") { HthClean(); sHthSaid = null; sHthStage = 0; sHthWas = 0; for (int i = 0; i < 4; i++) c[slot + i] = 0; }
                    else if (sHthSims.Count == 0) { line += "no test Sims, run make first; verdict: SETUP"; DiagLine(line); return line; }
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        public static object ToyStayCheck(string what) { return HthCheck("toystay", what, kTty, HthToys); }
        public static object SellSculptureCheck(string what) { return HthCheck("sellsculpture", what, kSsl, HthSale); }
        public static object NectarTasteCheck(string what) { return HthCheck("nectartaste", what, kNts, HthTaste); }
        public static object FoodWaiterCheck(string what) { return HthCheck("foodwaiter", what, kFwa, HthFood); }
        public static object RideFaceCheck(string what) { return HthCheck("rideface", what, kRfc, HthRide); }
        public static object ShyLookCheck(string what) { return HthCheck("shylook", what, kShl, HthShy); }

        // ---- toystay

        static string HthToy(GameObject o, Sim her, Lot home)
        {
            if (o.HasBeenDestroyed) return "gone";
            if (her.Inventory.Contains(o)) return "in her pocket";
            return !o.InInventory && o.LotCurrent == home ? "on the home lot" : "elsewhere";
        }

        static bool HthKicks(Sim her, InteractionInstance i, GameObject sack)
        {
            HackySack.PlayHacky p = i as HackySack.PlayHacky;
            return p != null && HthBusy(her, i) && p.mJig != null && !her.IsRouting && sack.InUse && !sack.InInventory;
        }

        static string HthToys(string what, Sim me)
        {
            if (what == "make")
            {
                string no = HthWoman(me, false) ?? HthWoman(me, false) ?? HthWoman(me, false);
                if (no != null) return no;
                HackySack like = null;
                foreach (HackySack h in me.LotHome.GetObjects<HackySack>()) if (!(h is SoccerBallObject) && !h.InInventory) { like = h; break; }
                if (like == null) return "no hacky sack on the home lot";
                // the looks of the hacky sack for all; the classes are the game's own
                foreach (Type t in new Type[] { typeof(HackySack), typeof(PetStone), typeof(HackySack) })
                {
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey(), t.FullName, null) as GameObject;
                    if (g == null || g.GetType() != t) return "the game made no " + t.Name;
                    sHthThings.Add(g);
                    if (!HthSpot(g, sHthSims[sHthThings.Count - 1].Position)) return "no room for the " + t.Name;
                    g.AddToWorld();
                    g.SetOwnerLot(me.LotHome);
                }
                sHthDrop = PetStone.kPercentChanceDrop;
                PetStone.kPercentChanceDrop = 0f;
                return "ready True";
            }
            Sim a = sHthSims[0], b = sHthSims[1], d = sHthSims[2];
            GameObject sack = sHthThings[0], stone = sHthThings[1], third = sHthThings[2];
            if (what == "start")
            {
                if (sack.LotCurrent != me.LotHome || stone.LotCurrent != me.LotHome || third.LotCurrent != me.LotHome) return "a toy is not on the home lot; verdict: SETUP";
                bool one = HthOrder(a, HackySack.PlayHacky.Singleton, sack, false, out sHthOne), two = HthOrder(b, (InteractionDefinition)sTtyStone.GetField("Singleton", kHthAll).GetValue(null), stone, false, out sHthTwo),
                    three = HthOrder(d, HackySack.PlayHacky.Singleton, third, false, out sHthThree);
                return "all begin " + (one && two && three);
            }
            // the sack is out of the pocket and she no longer walks: she plays. Each is stopped once.
            if ((sHthStage & 1) == 0 && HthKicks(a, sHthOne, sack)) { sHthStage |= 1; a.AddExitReason(ExitReason.UserCanceled); }
            if ((sHthStage & 2) == 0 && HthBusy(b, sHthTwo) && sHthStoneJig.GetValue(sHthTwo) != null && (stone.InUse || b.Inventory.Contains(stone))) { sHthStage |= 2; b.AddExitReason(ExitReason.UserCanceled); }
            if ((sHthStage & 4) == 0 && HthKicks(d, sHthThree, third)) { sHthStage |= 4; d.SetObjectToReset(); return "the third guest is reset in mid-game; verdict: SETUP"; }
            string played = "sack " + ((sHthStage & 1) != 0) + ", stone " + ((sHthStage & 2) != 0) + ", third " + ((sHthStage & 4) != 0);
            if (HthBusy(a, sHthOne) || HthBusy(b, sHthTwo) || HthBusy(d, sHthThree)) return "still at it, played: " + played + "; verdict: SETUP";
            if (sHthStage != 7) return "a game ended before it began, played: " + played + "; verdict: WRONG";
            string s1 = HthToy(sack, a, me.LotHome), s2 = HthToy(stone, b, me.LotHome);
            string s3 = HthToy(third, d, me.LotHome);
            bool ours = third.GetOwnerLot() == me.LotHome;  // where it lies after the reset is up to the animation with the switch off, so that is only part of FIXED
            return "all played, then the hacky sack is " + s1 + ", the pet stone is " + s2 + ", the sack of the guest who was reset is still the household's " + ours + "; it is " + s3
                + "; verdict: " + (s1 == "in her pocket" && s2 == "gone" && !ours ? "BROKEN" : s1 == "on the home lot" && s2 == s1 && s3 == s1 && ours ? "FIXED" : "WRONG");
        }

        // ---- sellsculpture

        static string HthPut(SculptingStation st, Sim artist)
        {
            SculptingSkill k = artist.SkillManager.AddElement(SkillNames.Sculpting) as SculptingSkill ?? artist.SkillManager.GetElement(SkillNames.Sculpting) as SculptingSkill;
            SculptingSkill.SkillSculptureData d = null;
            foreach (SculptingSkill.SkillSculptureData x in SculptingSkill.AllSculptureData) if (!x.RewardOnly && !x.TraitOnly && (x.MaterialsAllowed & SculptureComponent.SculptureMaterial.Clay) != 0) { d = x; break; }
            if (k == null || d == null) return "no sculpting skill or no clay sculpture";
            ((HthPiece)Bind(typeof(HthPiece), st, typeof(SculptingStation).GetMethod("AddSculptureAndMediumToStation", kHthAll)))(artist, null, d, SculptureComponent.SculptureMaterial.Clay, k);
            st.FinishSculpture(null);
            return st.HasFinishedSculpture() ? null : "the sculpture is not finished";
        }

        static string HthSale(string what, Sim me)
        {
            SculptingStation st = null;
            foreach (SculptingStation x in me.LotHome.GetObjects<SculptingStation>()) if (x.InWorld) { st = x; break; }
            if (st == null) return "no sculpting station on the home lot; verdict: SETUP";
            if (what == "make") return HthWoman(me, false) ?? "ready True";
            Sim her = sHthSims[0];
            if (what == "start") return HthSell(st, her, me, false);
            if (HthBusy(me, sHthOne)) return "still selling; verdict: SETUP";
            bool there = st.HasFinishedSculpture(), paid = me.Household.FamilyFunds > sHthWas;
            if (sHthStage == 0)
            {
                // the first order, at a free station, is sold in both arms
                if (there || !paid) return "an order that nothing stops: the piece is there " + there + ", money came " + paid + "; verdict: WRONG";
                sHthStage = 1;
                return "first piece sold, the second: " + HthSell(st, her, me, true) + "; verdict: SETUP";
            }
            st.RemoveFromUseList(her);
            return "first piece sold; the walk for the second failed: the piece is there " + there + ", money came " + paid + "; verdict: " + (!there && paid ? "BROKEN" : there && !paid ? "FIXED" : "WRONG");
        }

        // blocked: someone is at the station, so EA's walk answers "no".
        static string HthSell(SculptingStation st, Sim her, Sim me, bool blocked)
        {
            if (st.HasFinishedSculpture()) return "a piece is there already";
            string no = HthPut(st, her);
            if (no != null) return no;
            if (blocked) st.AddToUseList(her);
            sHthWas = me.Household.FamilyFunds;
            return "order taken " + HthOrder(me, (InteractionDefinition)sSslSell.GetField("Singleton", kHthAll).GetValue(null), st, false, out sHthOne);
        }

        // ---- nectartaste

        static int HthBottles(NectarRack rack)
        {
            int n = 0;
            foreach (IGameObject o in rack.Inventory.FindAll<IGameObject>(false)) if (o is NectarBottle) n++;
            return n;
        }

        static string HthTaste(string what, Sim me)
        {
            NectarRack rack = null;
            foreach (NectarRack x in me.LotHome.GetObjects<NectarRack>()) if (x.InWorld && !(x.Parent is NectarRack)) { rack = x; break; }
            if (rack == null) return "no nectar rack on the home lot; verdict: SETUP";
            if (what == "make")
            {
                string no = HthWoman(me, false);
                if (no != null) return no;
                rack.Tasteable = true;  // first: the game empties the rack and fills it with bottles of its own
                NectarBottle b = GlobalFunctions.CreateObjectOutOfWorld("NectarBottle") as NectarBottle;
                if (b == null) return "the game made no nectar bottle";
                sHthThings.Add(b);
                NectarBottle.NectarBottleGlassInfo info = (NectarBottle.NectarBottleGlassInfo)sNcInfo.GetValue(b);
                if (info.Ingredients == null) info.Ingredients = new List<NectarMaker.IngredientNameCount>();
                if (info.Name == null) info.Name = "";
                sNcInfo.SetValue(b, info);
                return "ready True";  // it goes into the rack a step later, when the game has finished making it
            }
            Sim her = sHthSims[0];
            if (what == "start")
            {
                NectarBottle full = (NectarBottle)sHthThings[0];
                if (full.HasBeenDestroyed) return "the new bottle is gone; verdict: SETUP";
                if (!rack.Inventory.Contains(full) && !rack.Inventory.TryToAdd(full)) return "the rack did not take the bottle; verdict: SETUP";
                if (her.IsSelectable || !rack.Tasteable || HthBottles(rack) < 1) return "townie " + her.IsNPC + ", tasting rack " + rack.Tasteable + ", bottles found " + HthBottles(rack) + ", ours in it " + rack.Inventory.Contains(full) + ", things in it " + rack.Inventory.NumItemsStored + ", counted " + rack.Inventory.AmountIn<NectarBottle>() + ", ours gone " + full.HasBeenDestroyed + ", class " + full.GetType().Name + "; verdict: SETUP";
                sHthWas = me.LotHome.GetObjects<NectarBottle.NectarGlass>().Length;
                return "order taken " + HthOrder(her, NectarRack.TasteNectar.Singleton, rack, false, out sHthOne);
            }
            NectarBottle.NectarGlass[] glasses = me.LotHome.GetObjects<NectarBottle.NectarGlass>();
            bool poured = glasses.Length > sHthWas, held = false;
            foreach (InteractionInstance i in her.InteractionQueue.InteractionList) if (i is NectarRack.TasteNectar || i is NectarBottle.ServeNectar) return "still at it; verdict: SETUP";
            foreach (NectarBottle b in her.Inventory.FindAll<NectarBottle>(false)) held = true;
            if (poured) foreach (NectarBottle.NectarGlass g in glasses) { sHthThings.Add(g); if (g.Parent is BarTray) sHthThings.Add((GameObject)g.Parent); }
            return "nectar poured " + poured + ", a bottle left in her pocket " + held + ", bottles in the rack " + HthBottles(rack) + "; verdict: " + (held ? "WRONG" : poured ? "FIXED" : "BROKEN");
        }

        // ---- foodwaiter

        static string HthFood(string what, Sim me)
        {
            FutureFoodSynthesizer[] all = me.LotHome.GetObjects<FutureFoodSynthesizer>();
            if (all.Length < 2) return "food synthesizers on the home lot " + all.Length + "; verdict: SETUP";
            if (what == "make") return HthWoman(me, false) ?? HthWoman(me, false) ?? "ready True";
            if (what == "look") return sHthSaid ?? "orders are still being given; verdict: SETUP";
            Sim guest = sHthSims[0], waiter = sHthSims[1];
            TableDining table = null;
            ChairDining chair = null;
            foreach (ChairDining x in Sims3.Gameplay.Queries.GetObjects<ChairDining>()) if (x.Parent is TableDining) { chair = x; table = (TableDining)x.Parent; break; }
            if (table == null) return "no dining table with a chair in this world; verdict: SETUP";
            foreach (FutureFoodSynthesizer f in all) if (f.CurrentRole != null) return "a machine has a waiter already; verdict: SETUP";
            Role job = Activator.CreateInstance(typeof(RoleTourist), true) as Role;
            typeof(Role).GetField("mSim", kHthAll).SetValue(job, waiter.SimDescription);
            sHthStaffed = all[0];
            sHthRole.SetValue(sHthStaffed, job);
            if (FutureFoodSynthesizer.IsSynthesizerInUse(sHthStaffed) != waiter || guest.LotCurrent != me.LotHome) return "no waiter at the machine or the guest is not at home; verdict: SETUP";
            Recipe dish = Food.ChooseRecipeRandomly(me.LotHome, guest, true, null, Recipe.MealQuantity.Single);
            if (dish == null) return "no recipe; verdict: SETUP";
            // speaking an order takes its time, so it runs in a task of its own
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try
                {
                    int[] c = PatchCounters();
                    int n = 0, lost = 0;
                    while (n < 24 && c[kFwa] + c[kFwa + 1] == 0)
                    {
                        long before = SimClock.TicksAdvanced;
                        bool r = FutureFoodSynthesizer.SetupWaiterInteraction(guest, table, dish.Key, dish, null, Recipe.MealDestination.SurfaceOnly, Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, chair);
                        n++;
                        if (!r && SimClock.TicksAdvanced == before) lost++;
                        waiter.InteractionQueue.CancelAllInteractions();
                        Simulator.Sleep(0u);
                    }
                    DiagLine("foodwaiter: orders " + n + ", lost " + lost);
                    sHthSaid = "two machines, one waiter: an order lost " + (lost > 0) + ", drawn again and found " + (c[kFwa + 1] > 0) + "; verdict: " + (lost > 0 ? "BROKEN" : c[kFwa + 1] > 0 ? "FIXED" : "WRONG");
                }
                catch (ResetException) { throw; }
                catch (Exception ex) { sHthSaid = "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: WRONG"; }
            }));
            return "orders begin True";
        }

        // ---- rideface

        static string HthRide(string what, Sim me)
        {
            if (what == "make")
            {
                string no = HthWoman(me, false) ?? HthWoman(me, false) ?? HthWoman(me, true);
                if (no != null) return no;
                Relationship r = Relationship.Get(sHthSims[0], sHthSims[2], true);
                r.LTR.SetLiking(80f);
                Relationship.Get(sHthSims[0], sHthSims[1], true).LTR.SetLiking(60f);
                InteractionInstance m = Sim.Mount.Singleton.CreateInstance(sHthSims[2], sHthSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (m == null || !m.Test()) return "the game does not let her mount: same household " + (sHthSims[0].Household == sHthSims[2].Household) + ", liking " + r.CurrentLTRLiking.ToString("0")
                    + ", grown horse " + (sHthSims[2].IsHorse && sHthSims[2].SimDescription.AdultOrAbove) + ", asleep " + sHthSims[2].IsSleeping + ", pregnant " + sHthSims[2].SimDescription.IsPregnant + "; verdict: SETUP";
                return "ready True";
            }
            Sim her = sHthSims[0], other = sHthSims[1], horse = sHthSims[2];
            if (what == "mount")
            {
                InteractionInstance i;
                return "she goes to the horse " + HthOrder(her, Sim.Mount.Singleton, horse, false, out i);
            }
            if (sHthStage == 0)
            {
                if (her.RidingPosture != null && her.CurrentInteraction != null) her.InteractionQueue.CancelAllInteractions();  // somebody spoke to her
                if (her.RidingPosture == null || her.InteractionQueue.Count > 0 || horse.InteractionQueue.Count > 0) return "on the horse " + (her.RidingPosture != null) + ", her orders " + her.InteractionQueue.Count + ", the horse's " + horse.InteractionQueue.Count + ", doing " + (her.CurrentInteraction == null ? "nothing" : her.CurrentInteraction.GetType().Name) + "; verdict: SETUP";
                // another way round at every try: behind her may be a wall of the house
                if (sHthWas++ > 0) { Vector3 f = horse.ForwardVector; horse.SetForward(new Vector3(0.7071f * (f.x - f.z), 0f, 0.7071f * (f.x + f.z))); }
                other.GreetSimOnLot(me.LotHome);
                // Put there now, asked a step later: the game may not know her new room in the same step.
                Vector3 back = horse.Position - 4f * horse.ForwardVector;
                back.y = World.GetTerrainHeight(back.x, back.z);
                other.SetPosition(back);
                Vector3 to = horse.Position - back;  // she faces the rider: looking away she would walk round the horse first, and the rider faced her without any fix
                to.y = 0f;
                other.SetForward(to.Normalize());
                sHthStage = 1;
                return "the other woman was put behind her; verdict: SETUP";
            }
            if (sHthStage == 1)
            {
                sHthStage = 0;  // when something is not right she is put there again at the next look
                if (her.RidingPosture == null || her.InteractionQueue.Count > 0 || horse.InteractionQueue.Count > 0) return "the rider is busy again; verdict: SETUP";
                float far = her.GetDistanceToObject(other);
                bool seen = her.PointIsInVisionCone(other.Position), near = her.CanBeInSameGroupTalkAsMe(other), back2 = other.CanBeInSameGroupTalkAsMe(her);
                if (seen || far > 6f || !near || !back2) return "behind her " + !seen + ", distance " + far.ToString("0.0") + ", the game lets them chat from there " + near + " and " + back2 + ", same room " + (her.RoomId == other.RoomId) + ", the other sees her " + other.PointIsInVisionCone(her.Position) + ", both greeted " + her.IsGreetedOnLot(her.LotCurrent) + "/" + other.IsGreetedOnLot(other.LotCurrent) + "; verdict: SETUP";
                sRfcAsked = 0;
                // the entry a rider gets in the menu
                if (!HthOrder(her, new MountedSocialInteractionA.MountedSocialDefinition("Chat", new string[0], null, false, false), other, false, out sHthOne)) return "the chat was not taken; verdict: SETUP";
                sHthStage = 2;
                return "the other woman stands behind her, chat ordered; verdict: SETUP";
            }
            if (sRfcAsked < 2)
            {
                if (sRfcAsked == 0 && HthBusy(her, sHthOne)) return "the chat has not begun; verdict: SETUP";
                sHthStage = 0;
                return "the chat ended before it began, asked " + sRfcAsked + ", why " + her.ExitReason + ", on the horse " + (her.RidingPosture != null) + ", distance " + her.GetDistanceToObject(other).ToString("0.0")
                    + ", the other does " + (other.CurrentInteraction == null ? "nothing" : other.CurrentInteraction.GetType().Name) + "; verdict: SETUP";
            }
            return "chat agreed from 4 metres behind the horse, she faces the other woman " + (sRfcAsked == 3) + "; verdict: " + (sRfcAsked == 3 ? "FIXED" : "BROKEN");
        }

        // ---- shylook

        static List<float> HthLooks(Sim her, List<GameObject> all, out int worth)
        {
            HthLook ask = (HthLook)Bind(typeof(HthLook), her.LookAtManager, typeof(LookAtManager).GetMethod("LookAtPriority", kHthAll));
            List<float> r = new List<float>();
            worth = 0;
            sShlMgr = null;  // her traits have just changed
            foreach (GameObject o in all)
            {
                float w = o is Sim || o.HasBeenDestroyed ? 0f : ask(o, true);
                if (w > 0f) worth++;
                r.Add(w);
            }
            return r;
        }

        static string HthShy(string what, Sim me)
        {
            if (what == "make") return HthWoman(me, false) ?? "ready True";
            Sim her = sHthSims[0];
            List<GameObject> room = null;
            // the first room of the house with something to look at
            foreach (GameObject o in me.LotHome.GetObjects<GameObject>())
            {
                if (o is Sim || !o.CanBeLookedAt || o.RoomId == 0 || !o.InWorld || !HthSpot(her, o.Position)) continue;
                room = me.LotHome.ObjectsToLookAtInRoom(her.RoomId);
                if (her.RoomId == o.RoomId && room != null && room.Count > 1) break;
                room = null;
            }
            if (room == null) return "no room with things to look at; verdict: SETUP";
            int shy, plain;
            her.TraitManager.RemoveAllElements();
            List<float> want = HthLooks(her, room, out plain);
            her.TraitManager.AddElement(TraitNames.Shy);
            if (!her.HasTrait(TraitNames.Shy)) return "the test Sim did not get the Shy trait; verdict: SETUP";
            List<float> got = HthLooks(her, room, out shy);
            bool same = true;
            for (int i = 0; i < want.Count; i++) if (Math.Abs(want[i] - got[i]) > 0.01f) same = false;
            DiagLine("shylook: in the room " + room.Count + ", worth a look " + plain + ", for the Shy Sim " + shy);
            if (plain == 0) return "nothing in this room is worth a look for anyone; verdict: SETUP";
            return "things worth a look for a Sim without traits True, for a Shy Sim " + (shy > 0) + ", all of the same worth " + same + "; verdict: " + (shy == 0 ? "BROKEN" : same ? "FIXED" : "WRONG");
        }
    }
}
