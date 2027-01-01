using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of CancelCounts.cs (docs/12679). The selected Sim is on its home lot. "make" sets up, "force" starts, "look" reads (where a Sim has to walk),
    // "clean" takes the test Sims and things away, "result" prints the counters. Real: the game's own Run, Test and callback. Forced, by switch:
    //   epitaphkeep     Cancel is pressed by the check, there is no window.
    //   geniedead       a test ghost is chosen by the check, and the genie's show (lamp, smoke, event) is left out, because it waits.
    //   cancelnoeffect  three parties that exist only for the length of the orders; the target stands where nobody can walk to. The doll has no part in it.
    //   jobback         two former jobs of a neighbour without a job; job and list are put back in the same step.
    //   ditchgrown      a test toddler in the family, and the draw falls on the small one whenever the game would let it.
    public static partial class Fixes
    {
        delegate bool CacRun();
        static readonly List<Sim> sCacSims = new List<Sim>();
        static readonly List<GameObject> sCacThings = new List<GameObject>();
        static InteractionInstance sCacOrder;
        static string sCacText = "";

        static Sim CacSim(CASAgeGenderFlags age, Household home, Vector3 at)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            home.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            sCacSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            CacSpot(s, at);
            return s;
        }

        static void CacSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) return;
            o.SetPosition(pos);
            o.SetForward(fwd);
        }

        static InteractionInstance CacOrder(Type run, IGameObject target, Sim s)
        {
            return ((InteractionDefinition)run.GetField("Singleton", kCacAll).GetValue(null)).CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        // Runs the order's own Run here and now; "True", "False" or the name of the error.
        static string CacDo(InteractionInstance i, string method)
        {
            try { return ((CacRun)Bind(typeof(CacRun), i, i.GetType().GetMethod(method, kInstAll, null, Type.EmptyTypes, null)))().ToString(); }
            catch (ResetException) { throw; }
            catch (Exception ex) { return ex.GetType().Name; }
        }

        static string CacClean()
        {
            int bad = 0;
            sDgForce = 0;
            sEpkPress = false;
            sGdAnswer = null;
            CneEnd();
            if (sCacOrder != null && sCacSims.Count > 0 && !sCacSims[0].HasBeenDestroyed) sCacSims[0].InteractionQueue.CancelAllInteractions();
            sCacOrder = null;
            foreach (GameObject g in sCacThings)
                try { if (!g.HasBeenDestroyed) g.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sCacSims)
                try { SimDescription d = s.SimDescription; if (!s.HasBeenDestroyed) s.Destroy(); if (d != null) d.Dispose(true, false, false); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sCacThings.Clear();
            sCacSims.Clear();
            return "test Sims and things taken away, failed " + bad;
        }

        static Urnstone CacGrave(SimDescription dead, Sim me)
        {
            Urnstone u = Urnstone.CreateGrave(SimDescription.DeathType.OldAge);
            if (u == null) return null;
            sCacThings.Add(u);
            u.SetDeadSimDescription(dead);
            CacSpot(u, me.Position);
            u.AddToWorld();
            return u;
        }

        // ---- epitaphkeep ---------------------------------------------------------------------------------------------------

        static string EpkForce(Sim me)
        {
            Urnstone u = CacGrave(sCacSims[0].SimDescription, me);
            if (u == null) return "no grave could be made; verdict: SETUP";
            const string text = "She kept her word";
            sEpkText.SetValue(u, text);
            InteractionInstance order = CacOrder(sEpkRun, u, me), read = CacOrder(typeof(Urnstone).GetNestedType("ReadEpitaph", kCacAll), u, me);
            bool offered = order.Test(), before = read.Test();
            string ran;
            sEpkPress = true;
            try { ran = CacDo(order, "Run"); } finally { sEpkPress = false; }
            bool kept = (string)sEpkText.GetValue(u) == text, after = read.Test();
            return "Engrave offered " + offered + ", Read Epitaph offered before " + before + "; Cancel pressed, the order ran " + ran + ": text still there " + kept + ", Read Epitaph offered " + after
                + "; verdict: " + (!offered || !before || ran != "True" ? "SETUP" : kept && after ? "FIXED" : !kept && !after ? "BROKEN" : "WRONG");
        }

        // ---- geniedead -----------------------------------------------------------------------------------------------------

        static Urnstone sGdGrave;
        static Sim sGdBy;
        static string sGdRan;  // null: not ordered yet, "": under way

        static string GdForce(Sim me)
        {
            SimDescription d = sCacSims[0].SimDescription;
            sGdRan = null;
            sGdBy = me;
            sGdGrave = CacGrave(d, me);
            if (sGdGrave == null) return "no grave could be made; verdict: SETUP";
            d.SetDeathStyle(SimDescription.DeathType.OldAge, false);
            d.IsGhost = true;
            sCacSims[0].InteractionQueue.CancelAllInteractions();
            return "a ghost is there True";
        }

        // In a task of its own, as the game does it: from the check's own call the chain of calls would be too deep for the script engine.
        static void GdRun()
        {
            sGdAnswer = sGdGrave;
            string ran;
            try { ran = CacDo(CacOrder(typeof(OccultGenie.MakeWish), sCacSims[0], sGdBy), "RessurectSim"); } finally { sGdAnswer = null; }
            Sim now = sGdGrave.MyGhost;
            bool alive = now != null && !now.HasBeenDestroyed && !now.SimDescription.IsGhost;
            sGdRan = "the ghost stands idle True; the wish ran " + ran + ", she lives " + alive + "; verdict: " + (ran == "NullReferenceException" && !alive ? "BROKEN" : ran == "True" && alive ? "FIXED" : "WRONG");
        }

        static string GdLook()
        {
            if (sGdGrave == null) return "nothing was set up; verdict: SETUP";
            if (sGdRan != null) return sGdRan.Length == 0 ? "the wish is under way; verdict: SETUP" : sGdRan;
            Sim ghost = sGdGrave.MyGhost;
            if (!GdIdle(sGdGrave))
            {
                string does = ghost == null || ghost.InteractionQueue == null || ghost.CurrentInteraction == null ? "nothing" : ghost.CurrentInteraction.GetType().Name;
                if (ghost != null && ghost.InteractionQueue != null) ghost.InteractionQueue.CancelAllInteractions();
                return "the ghost is there " + (ghost != null) + " and does " + does + "; verdict: SETUP";
            }
            sGdRan = "";
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(new Sims3.Gameplay.Function(GdRun)));
            return "the ghost stands idle, the wish begins; verdict: SETUP";
        }

        // ---- cancelnoeffect ------------------------------------------------------------------------------------------------

        static readonly List<Situation> sCneParties = new List<Situation>();
        static readonly List<Sim> sCneIn = new List<Sim>();

        static Situation CneParty(Type kind, Sim who, Sim host)
        {
            Situation p = (Situation)FormatterServices.GetUninitializedObject(kind);
            for (Type t = kind; t != null && t != typeof(object); t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType == typeof(Lot)) f.SetValue(p, host.LotHome);
                    else if (f.FieldType == typeof(List<Sim>)) f.SetValue(p, new List<Sim>());
                    else if (f.FieldType == typeof(Sim) && f.Name == "Host") f.SetValue(p, host);
                }
            sCneParties.Add(p);
            sCneIn.Add(who);
            who.Autonomy.SituationComponent.Situations.Insert(0, p);
            return p;
        }

        static void CneEnd()
        {
            for (int i = 0; i < sCneParties.Count; i++)
                if (!sCneIn[i].HasBeenDestroyed) sCneIn[i].Autonomy.SituationComponent.Situations.Remove(sCneParties[i]);
            sCneParties.Clear();
            sCneIn.Clear();
        }

        // A place the Sim cannot walk to.
        static bool CneNoWay(Sim me, out Vector3 spot)
        {
            spot = me.Position;
            for (int i = 0; i < 40; i++)
            {
                double w = i * 0.785398;
                float far = 100f + 60f * (i / 8);
                Vector3 v = new Vector3(me.Position.x + far * (float)Math.Cos(w), 0f, me.Position.z + far * (float)Math.Sin(w));
                v.y = World.GetTerrainHeight(v.x, v.z);
                if (me.CreateRoute().PlanToPointRadialRange(v, 0.3f, 6f).Succeeded()) continue;  // wider than the host calls from
                spot = v;
                return true;
            }
            return false;
        }

        // A dish as the game makes one.
        static GameObject CneDish()
        {
            foreach (Recipe r in Recipe.Recipes)
            {
                if (r == null || string.IsNullOrEmpty(r.SingleServingContainer) || Recipe.Snacks.Contains(r)) continue;
                GameObject f = r.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as GameObject;
                if (f is IFoodContainer) return f;
                if (f != null) f.Destroy();
            }
            return null;
        }

        // The three orders need a Sim who walks, so they run inside an order of the check's own.
        public sealed class CneTryAll : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, CneTryAll>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "cancelnoeffect check"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();

            protected override bool Run()
            {
                sCacText = CneAll(Actor, Target);
                return true;
            }
        }

        static string CneAll(Sim me, Sim guest)
        {
            Sim far = sCacSims[1];
            GameObject dish = sCacThings[0];
            Vector3 spot;
            if (!CneNoWay(me, out spot)) return "every place can be reached; verdict: SETUP";
            far.SetPosition(spot);
            dish.SetPosition(new Vector3(spot.x + 1f, spot.y, spot.z));
            dish.AddToWorld();
            bool here = guest.LotCurrent == me.LotHome && SocialCallback.IsSimValidForLeaving(guest), buff0 = guest.BuffManager.HasElement(BuffNames.CrashedParty);
            string teen, keg, feast, table;
            bool sent, meal;
            try
            {
                CneParty(typeof(JuiceKeggerParty), far, me);
                keg = CacDo(CacOrder(typeof(JuiceKeggerParty.BreakUpParty), far, me), "Run");
                CneEnd();
                me.ClearExitReasons();
                // read at once, and this order first: the teen party sends the guest home too, and one who has left the lot gets no moodlet
                sent = guest.HasBeenDestroyed || guest.BuffManager.HasElement(BuffNames.CrashedParty);
                CneParty(typeof(TeenParty), far, me);
                teen = CacDo(CacOrder(typeof(TeenParty.BreakUpParty), far, me), "Run");
                CneEnd();
                me.ClearExitReasons();
                Situation p = CneParty(typeof(FeastParty), me, me);
                feast = CacDo(CacOrder(typeof(FeastParty.CallPartyToEat), dish, me), "Run");
                meal = (bool)typeof(FeastParty).GetField("mStartedEating", kInstAll).GetValue(p);
                CneEnd();
                me.ClearExitReasons();
                table = CneTable(me, dish);
            }
            finally { CneEnd(); }
            bool all = teen == "True" && keg == "True" && feast == "True", none = teen == "False" && keg == "False" && feast == "False";
            return "a dish with no free place beside it: " + table + "; a guest on the lot " + (here && !buff0) + "; no way to the target: juice kegger order done " + keg + ", guest sent home " + sent + ", teen party order done " + teen + ", feast order done " + feast + ", meal begun " + meal
                + "; verdict: " + (!here || buff0 ? "SETUP" : all && sent && meal ? "BROKEN" : none && !sent && !meal && (table == "True" || table == "none found") ? "FIXED" : "WRONG");
        }

        // The dish on a thing of the home that leaves no place within 1 m, but one in the same room a little further off: the meal has to begin there, switch on or off.
        static string CneTable(Sim me, GameObject dish)
        {
            int tried = 0;
            foreach (GameObject g in me.LotHome.GetObjects<GameObject>())
            {
                if (g == dish || g is Sim || g.InInventory || g.LotCurrent != me.LotHome || g.Level != me.Level) continue;
                if (CneReach(me, g, 1f)) continue;
                if (++tried > 60) break;
                if (!CneReach(me, g, kCneCall)) continue;
                dish.SetPosition(g.Position);
                if (CneReach(me, dish, 1f) || !CneReach(me, dish, kCneCall)) continue;
                Situation p = CneParty(typeof(FeastParty), me, me);
                string ran = CacDo(CacOrder(typeof(FeastParty.CallPartyToEat), dish, me), "Run");
                bool meal = (bool)typeof(FeastParty).GetField("mStartedEating", kInstAll).GetValue(p);
                return ran == "True" && meal ? "True" : "order " + ran + ", meal " + meal + " at " + g.GetType().Name;
            }
            return "none found";
        }

        static string CneForce(Sim me)
        {
            GameObject dish = CneDish();
            if (dish == null) return "no dish could be made; verdict: SETUP";
            sCacThings.Add(dish);
            sCacText = "";
            me.InteractionQueue.CancelAllInteractions();
            bool asked = me.InteractionQueue.Add(CacOrder(typeof(CneTryAll), sCacSims[0], me));
            return "asked " + asked + (asked ? "" : "; verdict: SETUP");
        }

        // ---- jobback -------------------------------------------------------------------------------------------------------

        static string JbForce(Sim me)
        {
            Sim beggar = null, boss = null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == me.Household || h.LotHome == null || h.LotHome.LotId == 0) continue;
                foreach (Sim s in h.Sims)
                {
                    if (!s.IsHuman || s.CareerManager == null || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsGhost) continue;
                    if (s.Occupation == null && s.CareerManager.RetiredCareer == null) { if (beggar == null) beggar = s; }
                    else if (boss == null && s.Occupation is Career && s.Occupation.CareerLoc != null) boss = s;
                }
            }
            if (beggar == null || boss == null) return "a neighbour without a job " + (beggar != null) + ", one with a job " + (boss != null) + "; verdict: SETUP";
            Occupation profession = null;
            foreach (OccupationNames n in new OccupationNames[] { OccupationNames.Stylist, OccupationNames.InteriorDesigner, OccupationNames.PrivateEye, OccupationNames.Firefighter })
            {
                Occupation o = CareerManager.GetStaticOccupation(n);
                if (o == null || o is Career) continue;
                profession = o.Clone();
                break;
            }
            if (profession == null) return "no profession in this game (Ambitions); verdict: SETUP";
            Occupation old = boss.Occupation.Clone();
            old.OwnerDescription = beggar.SimDescription;
            old.Boss = boss.SimDescription;
            profession.OwnerDescription = beggar.SimDescription;
            CareerManager cm = beggar.CareerManager;
            Dictionary<OccupationNames, Occupation> had = cm.QuitCareers;
            string error = "no error";
            bool offered, hired;
            cm.QuitCareers = new Dictionary<OccupationNames, Occupation>();
            try
            {
                cm.QuitCareers.Add(profession.Guid, profession);
                cm.QuitCareers.Add(old.Guid, old);
                GreyedOutTooltipCallback tip = null;
                offered = SocialTest.TestBegForJobBack(beggar, boss, null, false, ref tip);
                try { SocialCallback.BeggedForJobBack(beggar, boss, "Beg For Job Back", null, null); }
                catch (ResetException) { throw; }
                catch (Exception ex) { error = ex.GetType().Name; }
                hired = beggar.Occupation != null && beggar.Occupation.Guid == boss.Occupation.Guid;
                if (beggar.Occupation != null) beggar.Occupation.LeaveJob(false, Career.LeaveJobReason.kTransfered);
            }
            finally { cm.QuitCareers = had; }
            return "a former profession before the old job, the social offered " + offered + "; the boss says yes: " + error + ", has the job " + hired
                + "; verdict: " + (!offered ? "SETUP" : error == "InvalidCastException" && !hired ? "BROKEN" : error == "no error" && hired ? "FIXED" : "WRONG");
        }

        // ---- ditchgrown ----------------------------------------------------------------------------------------------------

        // The teen stands outside near the door and gets the order.
        static bool DgAsk(Sim teen, Door door)
        {
            teen.InteractionQueue.CancelAllInteractions();
            System.Collections.Generic.List<Slot> outside = door.GetRoutingSlotsOnSide(door.GetOutdoorSide() != CommonDoor.tSide.Front ? CommonDoor.tSide.Back : CommonDoor.tSide.Front);
            // Outside only: a stranger who stands in the house counts as a guest, and a guest may not play the prank.
            World.FindGoodLocationParams spot = new World.FindGoodLocationParams(outside.Count > 0 ? door.GetPositionOfSlot(outside[0]) : door.Position);
            spot.RequiredRoomID = 0;
            Vector3 pos, fwd;
            if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(teen, spot, out pos, out fwd)) { teen.SetPosition(pos); teen.SetForward(fwd); }
            teen.RemoveSimGreetedOnLot(door.LotCurrent);
            sDgRan = "not begun";
            sCacOrder = CacOrder(typeof(Door.PrankDoorbellDitch), door, teen);
            return teen.InteractionQueue.Add(sCacOrder);
        }

        // Called when the prank has begun (check only). The test house has a covered porch: the place at its door lies in a room, and a stranger
        // who was not let in may not walk there. The order itself is taken before, as the stranger she is.
        static void DgLetIn()
        {
            Sim teen = sCacSims[0];
            Door door = Sim.ActiveActor.LotHome.FindFrontDoor();
            sDgWhere = "";
            foreach (Slot k in door.GetRoutingSlotsOnSide(door.GetOutdoorSide() != CommonDoor.tSide.Front ? CommonDoor.tSide.Back : CommonDoor.tSide.Front))
            {
                Route r = teen.CreateRoute();
                r.DoRouteFail = false;
                r.PlanToSlot(door, k);
                sDgWhere += " room " + World.GetRoomId(door.LotCurrent.LotId, door.GetPositionOfSlot(k), eRoomDefinition.LightBlocking) + " plan " + r.PlanResult.mType;
            }
            teen.GreetSimOnLot(door.LotCurrent);
        }
        static string sDgWhere = "";

        static string DgWhy(Sim teen)
        {
            InteractionInstanceParameters p = sCacOrder.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult r = sCacOrder.InteractionDefinition.Test(ref p, ref tip);
            return " (" + r + (tip == null ? "" : ", " + tip()) + ", outside " + teen.IsOutside + ", on the lot " + (teen.LotCurrent == sCacOrder.Target.LotCurrent) + ", orders " + teen.InteractionQueue.Count + ")";
        }

        static string DgForce(Sim me)
        {
            Lot lot = me.LotHome;
            Door door = lot.FindFrontDoor();
            if (door == null) return "no front door; verdict: SETUP";
            Sim teen = sCacSims[0], tot = sCacSims[1];
            CacSpot(tot, me.Position);
            lot.LastTimePranked = DateAndTime.Invalid;
            if (teen.IsGreetedOnLot(lot)) return "the test teen counts as a guest; verdict: SETUP";
            if (!tot.IsAtHome) return "the toddler is not at home; verdict: SETUP";
            sCacOrder = CacOrder(typeof(Door.PrankDoorbellDitch), door, teen);
            sDgForce = 2;
            bool alone;
            try { alone = sCacOrder.Test(); } finally { sDgForce = 0; }
            bool all = sCacOrder.Test();
            sCacText = "offered with the family at home " + all + ", with only the toddler at home " + alone;
            sDgForce = 1;
            bool asked = DgAsk(teen, door);
            return "offered " + all + ", asked now " + asked + (asked ? "" : DgWhy(teen)) + (all ? "" : "; verdict: SETUP");  // not let in: the look asks again
        }

        static string DgLook(Sim me)
        {
            Sim teen = sCacSims[0];
            if (sCacOrder == null) return "nothing was set up; verdict: SETUP";
            int[] c = PatchCounters();
            // A test Sim without a home runs away after the prank and is taken out of the town: then the lot and the counters tell.
            bool gone = teen == null || teen.HasBeenDestroyed || teen.InteractionQueue == null;
            if (gone && c[kDg] + c[kDg + 1] == 0) return "the teen left before the draw, the prank's run " + sDgRan + "; verdict: SETUP";
            if (!gone && teen.InteractionQueue.HasInteraction(sCacOrder)) return "the teen is still at it; verdict: SETUP";
            if (c[kDg] + c[kDg + 1] == 0)  // the walk failed or somebody spoke to the teen: once more
            {
                string why = "; the prank ended before the draw, at the door as a stranger:" + sDgWhere + ", its run " + sDgRan + ", why " + teen.ExitReason + ", outside " + teen.IsOutside + ", does " + (teen.CurrentInteraction == null ? "nothing" : teen.CurrentInteraction.GetType().Name);
                Door door = me.LotHome.FindFrontDoor();
                return sCacText + why + ", asked again " + (door != null && DgAsk(teen, door) ? "True" : "False" + DgWhy(teen)) + "; verdict: SETUP";
            }
            sDgForce = 0;
            bool drew = c[kDg] + c[kDg + 1] > 0, mood = !gone && teen.BuffManager.HasElement(BuffNames.SuccessfulPrank), pranked = me.LotHome.LastTimePranked != DateAndTime.Invalid;
            bool alone = sCacText.IndexOf("toddler at home True") >= 0;
            DiagLine("ditchgrown: the door's outer places for a stranger:" + sDgWhere);
            return sCacText + "; the prank got as far as the draw " + drew + ", somebody came " + pranked + ", moodlet for the prank " + (gone ? "not to be seen, the teen has run away" : mood.ToString())
                + "; verdict: " + (!drew ? "SETUP" : alone && !pranked && !mood ? "BROKEN" : !alone && pranked && (mood || gone) ? "FIXED" : "WRONG");
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        static bool CacMake(int slot, Sim me)
        {
            if (slot == kDg)
                return CacSim(CASAgeGenderFlags.Teen, Household.NpcHousehold, me.LotHome.GetRandomPosition(false, true)) != null && CacSim(CASAgeGenderFlags.Toddler, me.Household, me.Position) != null;
            bool ok = slot == kJb || CacSim(CASAgeGenderFlags.Adult, Household.NpcHousehold, me.Position) != null;
            return ok && (slot != kCne || CacSim(CASAgeGenderFlags.Adult, Household.NpcHousehold, me.Position) != null);
        }

        static object CacCheck(string sw, string what, int slot, int sims)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (me != null && me.LotHome != null && (!me.SimDescription.TeenOrAbove || me.LotCurrent != me.LotHome))  // a child can be the selected Sim
                    foreach (Sim s in me.Household.Sims) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == s.LotHome) { me = s; break; }
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += CacClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome || !me.SimDescription.TeenOrAbove) line += "no family Sim, teen or older, at home; verdict: SETUP";
                else if (what == "make")
                {
                    CacClean();
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    bool ok = CacMake(slot, me);
                    line += "ready " + ok + (ok ? "" : "; verdict: SETUP");
                }
                else if (sCacSims.Count < sims) line += "\"make\" comes first; verdict: SETUP";
                else if (what == "look") line += slot == kDg ? DgLook(me) : slot == kGd ? GdLook() : sCacText.Length == 0 ? "the orders are not done yet; verdict: SETUP" : sCacText;
                else if (what != "force") line += "unknown word; verdict: SETUP";
                else line += slot == kEpk ? EpkForce(me) : slot == kGd ? GdForce(me) : slot == kCne ? CneForce(me) : slot == kJb ? JbForce(me) : DgForce(me);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object EpitaphKeepCheck(string what) { return CacCheck("epitaphkeep", what, kEpk, 1); }
        public static object GenieDeadCheck(string what) { return CacCheck("geniedead", what, kGd, 1); }
        public static object CancelNoEffectCheck(string what) { return CacCheck("cancelnoeffect", what, kCne, 2); }
        public static object JobBackCheck(string what) { return CacCheck("jobback", what, kJb, 0); }
        public static object DitchGrownCheck(string what) { return CacCheck("ditchgrown", what, kDg, 2); }
    }
}
