using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness checks of HandKeep.cs (docs/12678). "make" puts women of our own, who are not played, beside the selected Sim; "force" comes some seconds later;
    // "clean" takes everything away. Test game only, never saved.
    //   paperread      EA's ReadSomethingInInventory for two women. look: who holds and reads a paper. stop: one reading is cancelled, the other woman is reset, and with the switch on one paper
    //                  is put in a pocket that no action uses, which only our own look takes away. end: papers left.
    //   saleeat        EA's PurchaseAutonomously at a bought table with a seller and pastries of ours. look: the pastry sold and whether she eats it. stop: the meal is cancelled and, with the switch on, one pastry is put in her pocket
    //                  that no action uses. end: none left.
    //   jailpockets    EA's GoToJail.Cleanup, with three candy bars it has taken from her. The 6 hours in jail are left out.
    //   rawpick        EA's EatCandyBar and HorticultureExperiment on a bar and an apple on the floor of the house. again, reset: a second apple, and she is reset while it is on the station.
    //   sculptworth    EA's item test out of the real opportunity, on two things with a worth of 50 and 3500.
    //   springbubbles  EA's OnStartup of a spring of ours, the second time with a number and no alarm, as after a load.
    public static partial class Fixes
    {
        static readonly List<Sim> sHktSims = new List<Sim>();
        static readonly List<GameObject> sHktThings = new List<GameObject>();
        static readonly List<GameObject> sPprPapers = new List<GameObject>();
        static readonly List<EventListener> sHktEars = new List<EventListener>();
        static float sPprChance = -1f, sRpkEpic = -1f, sRpkLoop = -1f;
        static int sPprSeen, sSleLent, sRpkBarSeen;
        static bool sSleAte, sRpkHit;
        static GameObject sSleSold, sRpkApple, sRpkSecond, sRpkEaten, sHktLeft;

        static FieldInfo HktField(Type t, string name) { return t.GetField(name, BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }

        static bool HktWomen(Vector3 near, int count)
        {
            for (int i = 0; i < count; i++)
            {
                SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                if (d == null) return false;
                Household.NpcHousehold.Add(d);
                Sim s = d.Instantiate(near);
                if (s == null) return false;
                sHktSims.Add(s);
                s.Autonomy.IncrementAutonomyDisabled();
                HktSpot(s, near);
            }
            return true;
        }

        static void HktSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) return;
            o.SetPosition(pos);
            o.SetForward(fwd);
            o.AddToWorld();
        }

        static bool HktOrder(InteractionDefinition what, IGameObject target, Sim s, bool auto)
        {
            InteractionInstance i = what.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), auto, true);
            return i != null && s.InteractionQueue.Add(i);
        }

        static InteractionDefinition HktDef(Type run) { return (InteractionDefinition)HktField(run, "Singleton").GetValue(null); }

        static string HktDoing(Sim s)
        {
            if (s.HasBeenDestroyed) return "gone";
            InteractionInstance i = s.InteractionQueue.RunningInteraction;
            return i == null ? "nothing" : i.GetType().Name;
        }

        // A thing we have kept, in her pocket, and no action that will ever use it: the game leaves it there. Not counted as kept.
        static bool HktLeave(int slot, Sim s, GameObject o)
        {
            if (o == null) return false;
            sHktThings.Add(o);
            if (s.HasBeenDestroyed || !s.Inventory.TryToAddTemporary(o)) return false;
            sHktLeft = o;
            sHkp.Add(HkpNew(slot, s, o));
            HkpWake();
            return true;
        }

        static bool HktLeftGone(int slot) { return sHktLeft != null && sHktLeft.HasBeenDestroyed && PatchCounters()[slot + 3] > 0; }

        static string HktVerdict(bool broken, bool good) { return "; verdict: " + (broken ? "BROKEN" : good ? "FIXED" : "WRONG"); }

        static string HktClean()
        {
            int bad = 0;
            foreach (EventListener l in sHktEars) EventTracker.RemoveListener(l);
            sHktEars.Clear();
            if (sPprChance >= 0f) HktField(typeof(Sim), "kChanceOfReadingBookRatherThanNewsaperWhenReadingOutdoors").SetValue(null, sPprChance);
            if (sRpkEpic >= 0f) HktField(typeof(HorticultureExperiment), "kEpicChance").SetValue(null, sRpkEpic);
            if (sRpkLoop >= 0f) HktField(typeof(HorticultureExperiment), "kExperimentLoopDuration").SetValue(null, sRpkLoop);
            if (sSleLent != 0) Household.NpcHousehold.ModifyFamilyFunds(-sSleLent);
            sPprChance = sRpkEpic = sRpkLoop = -1f;
            sSleLent = 0;
            sHktThings.AddRange(sPprPapers);
            foreach (GameObject g in sHktThings)
                try { if (g != null && !g.HasBeenDestroyed) { g.UnParent(); g.Destroy(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sHktSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; s.Destroy(); d.Dispose(); } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sHktThings.Clear();
            sHktSims.Clear();
            sPprPapers.Clear();
            sSleSold = sRpkApple = sRpkSecond = sRpkEaten = sHktLeft = null;
            sSleAte = sRpkHit = false;
            sPprSeen = sRpkBarSeen = 0;
            return "test Sims and things taken away, failed " + bad;
        }

        // ---- paperread

        static string PprStep(Sim me, string what)
        {
            if (what == "make") return "ready " + HktWomen(me.Position, 2);
            if (sHktSims.Count < 2) return "no test Sims; verdict: SETUP";
            if (what == "force")
            {
                if (sHktSims[0].IsSelectable || sHktSims[1].IsSelectable) return "a test Sim is played; verdict: SETUP";
                FieldInfo f = HktField(typeof(Sim), "kChanceOfReadingBookRatherThanNewsaperWhenReadingOutdoors");
                if (sPprChance < 0f) sPprChance = (float)f.GetValue(null);
                f.SetValue(null, 0f);  // never the book
                foreach (Sim s in sHktSims) { s.GreetSimOnLot(me.LotHome); s.Motives.SetValue(Sims3.Gameplay.Autonomy.CommodityKind.Fun, 0f); }  // uninvited guests may not, and nobody reads who has fun enough
                int n = 0;
                foreach (Sim s in sHktSims) if (HktOrder((InteractionDefinition)Sim.ReadSomethingInInventory.Singleton, s, s, true)) n++;
                return "orders taken " + n + (n == 2 ? "" : ", on the world lot " + sHktSims[0].LotCurrent.IsWorldLot + ", at home " + (sHktSims[0].LotCurrent == me.LotHome) + ", guest " + sHktSims[0].IsGreetedOnLot(me.LotHome) + ", outside " + sHktSims[0].IsOutside + " (rain also refuses); verdict: SETUP");
            }
            int[] c = PatchCounters();
            if (what == "look")
            {
                int reading = 0;
                foreach (Sim s in sHktSims)
                {
                    InteractionInstance i = s.HasBeenDestroyed ? null : s.InteractionQueue.RunningInteraction;
                    Newspaper p = i == null ? null : i.Target as Newspaper;
                    if (p == null || p.HasBeenDestroyed || p.LatestNews == null || !(i is CheckCurrentEvents) || !i.StandardEntryCalled) continue;
                    reading++;
                    if (!sPprPapers.Contains(p)) sPprPapers.Add(p);
                }
                if (reading > sPprSeen) sPprSeen = reading;
                int took = c[kPpr] + c[kPpr + 1];
                string line = "papers taken out " + took + ", women reading a paper that is there " + reading;
                bool lost = c[kPpr] == 2 && reading == 0;
                return line + (took < 2 || !lost && reading < 2 ? " (doing " + HktDoing(sHktSims[0]) + " and " + HktDoing(sHktSims[1]) + "); verdict: SETUP" : HktVerdict(lost, c[kPpr + 1] == 2));
            }
            if (what == "stop")
            {
                if (!sHktSims[0].HasBeenDestroyed) sHktSims[0].InteractionQueue.CancelAllInteractions();
                if (!sHktSims[1].HasBeenDestroyed) sHktSims[1].SetObjectToReset();
                bool put = !ShortcutOn("paperread") || HktLeave(kPpr, sHktSims[0], GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as Newspaper);
                return "broken off " + put + (put ? "" : " (no paper could be put in the pocket); verdict: SETUP");
            }
            int left = 0, pocket = 0;
            foreach (GameObject p in sPprPapers) if (!p.HasBeenDestroyed) left++;
            foreach (Sim s in sHktSims) if (!s.HasBeenDestroyed) pocket += s.Inventory.FindAll<Newspaper>(false).Count;
            bool gone = HktLeftGone(kPpr);
            return "papers read " + sPprSeen + ", left after the readings were broken off " + left + ", in the pockets " + pocket + ", a forgotten one was taken away " + gone
                + (sPprSeen > 0 && (left + pocket > 0 || !gone) ? " (counted " + c[kPpr + 3] + "); verdict: SETUP" : HktVerdict(sPprSeen == 0, sPprSeen == 2 && gone));
        }

        // ---- saleeat

        static ListenerAction SleHear(Event e)
        {
            if (sSleSold == null && sHktSims.Count > 1 && ReferenceEquals(e.Actor, sHktSims[1])) sSleSold = e.TargetObject as GameObject;
            return ListenerAction.Keep;
        }

        static GameObject SleFood(Recipe.MealQuantity size) { return ((Recipe)((IList)Recipe.BakeSaleRecipes)[0]).CreateFinishedFood(size, Quality.Great) as GameObject; }

        static string SleStep(Sim me, string what)
        {
            BakeSaleTable[] all = me.LotHome.GetObjects<BakeSaleTable>();
            if (all.Length == 0) return "no bake sale table at home; verdict: SETUP";
            BakeSaleTable table = all[all.Length - 1];
            if (what == "make")
            {
                int plates = 0;
                foreach (Slot x in BakeSaleTable.kPlateContainmentSlots)
                {
                    if (plates == 3 || table.GetContainedObject(x) != null) continue;
                    GameObject food = SleFood(Recipe.MealQuantity.Single);
                    if (food == null) continue;
                    sHktThings.Add(food);
                    if (food.ParentToSlot(table, x)) plates++;
                }
                return "ready " + HktWomen(table.Position, 2) + ", plates " + plates + (plates == 3 ? "" : "; verdict: SETUP");
            }
            if (sHktSims.Count < 2) return "no test Sims; verdict: SETUP";
            Sim her = sHktSims[0];
            if (what == "force")
            {
                table.VanillaPrice = table.ChocolatePrice = table.OtherPrice = 1;
                if (her.FamilyFunds < 10) { Household.NpcHousehold.ModifyFamilyFunds(100); sSleLent = 100; }
                table.SetSeller(sHktSims[1]);
                sHktEars.Add(EventTracker.AddListener(EventTypeId.kBakeSaleTableItemSold, SleHear));
                bool sent = HktOrder(HktDef(typeof(BakeSaleTable).GetNestedType("PurchaseAutonomously", kInstAll)), table, her, true);
                return "customer sent " + sent + ", asked in " + her.IsGreetedOnLot(me.LotHome) + ", her money " + (her.FamilyFunds >= 10) + ", played " + her.IsSelectable + (sent ? "" : ", stocked " + table.CurrentlyStocked() + "; verdict: SETUP");
            }
            int[] c = PatchCounters();
            if (what == "look")
            {
                if (sSleSold == null) return "nothing sold yet, customer doing " + HktDoing(her) + ", seller " + HktDoing(sHktSims[1]) + "; verdict: SETUP";
                if (her.HasBeenDestroyed) return "the customer has left; verdict: SETUP";
                InteractionInstance i = her.InteractionQueue.RunningInteraction;
                if (i is EatHeldFood && ReferenceEquals(i.Target, sSleSold) && !sSleSold.HasBeenDestroyed) sSleAte = true;
                bool lost = sSleSold.HasBeenDestroyed && !sSleAte;
                string line = "sold 1, the pastry is there " + !lost + ", she eats it " + sSleAte;
                return line + (lost || sSleAte ? HktVerdict(lost && c[kSle] > 0, sSleAte && c[kSle + 1] > 0) : " (doing " + HktDoing(her) + "); verdict: SETUP");
            }
            if (what == "stop")
            {
                if (!her.HasBeenDestroyed) her.InteractionQueue.CancelAllInteractions();
                table.SetSeller(null);
                bool put = !ShortcutOn("saleeat") || HktLeave(kSle, her, SleFood(Recipe.MealQuantity.Single));
                return "broken off " + put + (put ? "" : " (customer there " + !her.HasBeenDestroyed + ", no pastry could be put in the pocket); verdict: SETUP");
            }
            int pocket = her.HasBeenDestroyed ? 0 : her.Inventory.FindAll<PreparedFood>(false).Count;
            bool gone = HktLeftGone(kSle);
            return "she ate " + sSleAte + ", food in her pocket " + pocket + ", a forgotten one was taken away " + gone
                + (pocket > 0 || sSleAte && !gone ? " (counted " + c[kSle + 3] + "); verdict: SETUP" : HktVerdict(!sSleAte, sSleAte && gone));
        }

        // ---- jailpockets

        static string JpkStep(Sim me, string what)
        {
            if (what == "make") return "ready " + HktWomen(me.Position, 1);
            if (sHktSims.Count < 1) return "no test Sim; verdict: SETUP";
            Sim her = sHktSims[0];
            PoliceStation[] police = Sims3.Gameplay.Queries.GetObjects<PoliceStation>();
            if (police.Length == 0 || her.IsSelectable) return "police stations " + police.Length + ", played " + her.IsSelectable + "; verdict: SETUP";
            InteractionInstance run = HktDef(sJpkRun).CreateInstance(police[0], her, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
            List<GameObject> taken = (List<GameObject>)sJpkList.GetValue(run), bars = new List<GameObject>();
            for (int i = 0; i < 3; i++)
            {
                GameObject bar = CandyBar.CreateCandyBar(CandyBar.CandyBarType.CarmelCrunch);
                if (bar == null) return "no candy bar could be made; verdict: SETUP";
                sHktThings.Add(bar);
                bars.Add(bar);
                taken.Add(bar);
            }
            run.Cleanup();
            int back = 0;
            foreach (GameObject b in bars) if (her.Inventory.Contains(b)) back++;
            return "things taken from her 3, given back " + back + HktVerdict(back == 0, back == 3);
        }

        // ---- rawpick

        static ListenerAction RpkHear(Event e)
        {
            if (sHktSims.Count > 0 && ReferenceEquals(e.Actor, sHktSims[0])) sRpkBarSeen = e.TargetObject != null && !((GameObject)e.TargetObject).HasBeenDestroyed ? 1 : 2;
            return ListenerAction.Keep;
        }

        static bool RpkHome(GameObject o, Lot home) { return !o.HasBeenDestroyed && !o.InInventory && o.InWorld && !(o.Parent is ScienceResearchStation) && o.LotCurrent == home && o.GetOwnerLot() == home; }

        static string RpkStep(Sim me, string what)
        {
            if (what == "make")
            {
                IngredientData data;
                if (!IngredientData.NameToDataMap.TryGetValue("Apple", out data)) return "no apple in the game's list; verdict: SETUP";
                sRpkApple = Ingredient.Create(data);
                sRpkEaten = CandyBar.CreateCandyBar(CandyBar.CandyBarType.CarmelCrunch);
                if (sRpkApple == null || sRpkEaten == null) return "apple " + (sRpkApple != null) + ", candy bar " + (sRpkEaten != null) + "; verdict: SETUP";
                foreach (GameObject g in new GameObject[] { sRpkApple, sRpkEaten })
                {
                    sHktThings.Add(g);
                    HktSpot(g, me.Position);
                    g.SetOwnerLot(me.LotHome);
                }
                return "ready " + HktWomen(me.Position, 2) + ", grows on a plant " + (sRpkApple.Plantable != null);
            }
            if (sHktSims.Count < 2 || sRpkApple == null) return "no test Sims; verdict: SETUP";
            if (what == "force")
            {
                int stations = me.LotHome.GetObjects<ScienceResearchStation>().Length;
                bool home = sRpkApple.LotCurrent == me.LotHome && sRpkEaten.LotCurrent == me.LotHome && !sHktSims[0].IsSelectable && !sHktSims[1].IsSelectable;
                Skill skill = sHktSims[1].SkillManager.AddElement(SkillNames.Science);
                if (stations == 0 || !home || skill == null) return "science stations " + stations + ", both things at home and nobody played " + home + ", skill " + (skill != null) + "; verdict: SETUP";
                skill.ForceSkillLevelUp(5);
                FieldInfo f = HktField(typeof(HorticultureExperiment), "kEpicChance");
                if (sRpkEpic < 0f) sRpkEpic = (float)f.GetValue(null);
                f.SetValue(null, 0f);  // the rare outcomes use the sample up
                sHktEars.Add(EventTracker.AddListener(EventTypeId.kEatCandyBar, RpkHear));
                bool a = HktOrder(HktDef(sRpkBar), sRpkEaten, sHktSims[0], false), b = HktOrder(HorticultureExperiment.Singleton, sRpkApple, sHktSims[1], false);
                return "orders taken " + a + " " + b + (a && b ? "" : "; verdict: SETUP");
            }
            int[] c = PatchCounters();
            int took = c[kRpk] + c[kRpk + 1];
            if (what == "again")
            {
                FieldInfo f = HktField(typeof(HorticultureExperiment), "kExperimentLoopDuration");
                if (sRpkLoop < 0f) sRpkLoop = (float)f.GetValue(null);
                f.SetValue(null, 60f);  // minutes: long enough for a look while the apple is on the station
                IngredientData data;
                if (IngredientData.NameToDataMap.TryGetValue("Apple", out data)) sRpkSecond = Ingredient.Create(data);  // new: the family tidies up what lies about for hours
                sHktThings.Add(sRpkSecond);
                HktSpot(sRpkSecond, me.Position);
                sRpkSecond.SetOwnerLot(me.LotHome);
                bool there = RpkHome(sRpkSecond, me.LotHome), sent = there && HktOrder(HorticultureExperiment.Singleton, sRpkSecond, sHktSims[1], false);
                return "second order taken " + sent + (sent ? "" : ", second apple at home " + there + "; verdict: SETUP");
            }
            if (what == "reset") return RpkReset(me, sHktSims[1], c);
            bool lost = sRpkApple.HasBeenDestroyed, back = took > 1 && RpkHome(sRpkApple, me.LotHome);
            string line = "things picked up " + took + ", the candy bar is there while she eats " + (sRpkBarSeen == 1) + ", the sample is back in the house " + back;
            if (took < 2 || !lost && !(back && sRpkBarSeen != 0)) return line + " (doing " + HktDoing(sHktSims[0]) + " and " + HktDoing(sHktSims[1]) + "); verdict: SETUP";
            return line + HktVerdict(lost && sRpkBarSeen != 1 && c[kRpk] == 2, back && sRpkBarSeen == 1 && c[kRpk + 1] == 2);
        }

        // Asked again and again: waits until the second apple is on the station, resets her once, then waits for the apple.
        static string RpkReset(Sim me, Sim she, int[] c)
        {
            InteractionInstance i = she.HasBeenDestroyed ? null : she.InteractionQueue.RunningInteraction;
            if (!sRpkHit && !sRpkSecond.HasBeenDestroyed && i is HorticultureExperiment && i.StandardEntryCalled && !sRpkSecond.InInventory && sRpkSecond.Parent is ScienceResearchStation)
            {
                sRpkHit = true;
                she.SetObjectToReset();
                return "she is reset now; verdict: SETUP";
            }
            bool lost = sRpkSecond.HasBeenDestroyed, back = sRpkHit && RpkHome(sRpkSecond, me.LotHome);
            string line = "she was reset with the second sample on the station " + sRpkHit + ", it is back in the house " + back + (c[kRpk] + c[kRpk + 1] == 3 ? "" : ", pick-ups counted " + (c[kRpk] + c[kRpk + 1]));  // others in town pick things up too
            return line + (lost || back ? HktVerdict(lost && !sRpkHit && c[kRpk] >= 3, back && c[kRpk + 1] >= 3) : " (doing " + HktDoing(she) + ", in a pocket " + sRpkSecond.InInventory + "); verdict: SETUP");
        }

        // ---- sculptworth

        static string SwtStep(Sim me, string what)
        {
            IDictionary all = (IDictionary)HktField(typeof(OpportunityManager), "sSkillOpportunityList").GetValue(null);
            Opportunity opp = all == null ? null : all[OpportunityNames.EP2_SkillSculpting_GoodSculpture] as Opportunity;
            if (opp == null) return "the request is not in the game (Ambitions); verdict: SETUP";
            Opportunity.OpportunitySharedData shared = (Opportunity.OpportunitySharedData)HktField(typeof(Opportunity), "mSharedData").GetValue(opp);
            Opportunity.OpportunitySharedData.RequiredItem ask = shared.mRequiredItems[0];
            if (ask.mTargetInteractionItemTestFn == null) return "the request has no test; verdict: SETUP";
            int[] worth = { 50, 3500 };
            bool[] yes = new bool[2];
            string line = "the request asks for " + ask.mTargetInteractionItemData;
            for (int i = 0; i < 2; i++)
            {
                GameObject o = (GameObject)GlobalFunctions.CreateObjectOutOfWorld("Newspaper");
                sHktThings.Add(o);
                o.AddComponent<SculptureComponent>(new object[0]);
                o.SculptureComponent.SetSculptureInfo(null, SculptureComponent.SculptureMaterial.Wood, worth[i], SculptingSkill.SculptureQuality.Normal, null);
                yes[i] = ask.mTargetInteractionItemTestFn(o, new Pair<Opportunity, Opportunity.OpportunitySharedData.RequiredItem>(opp, ask));
                line += ", worth " + o.SculptureComponent.Value + " taken " + yes[i];
            }
            return line + HktVerdict(yes[0] && yes[1], !yes[0] && yes[1]);
        }

        // ---- springbubbles

        static string SpbStep(Sim me, string what)
        {
            BubblingSprings b = GlobalFunctions.CreateObjectOutOfWorld("Newspaper", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.Environment.BubblingSprings", null) as BubblingSprings;
            if (b == null) return "no spring could be made; verdict: SETUP";
            sHktThings.Add(b);
            b.SetPosition(me.Position);
            b.AddToWorld();
            if (b.GetTimeLeft(b.mBubblesToggleAlarm, TimeUnit.Hours) <= 0f)  // started while it had no lot: its alarm is in the town's list
            {
                AlarmManager.Global.RemoveAlarm(b.mBubblesToggleAlarm);
                b.mBubblesToggleAlarm = AlarmHandle.kInvalidHandle;
                b.OnStartup();
            }
            AlarmHandle old = b.mBubblesToggleAlarm;
            float first = b.GetTimeLeft(old, TimeUnit.Hours);
            b.RemoveAlarm(old);  // what a load does: the alarm is never saved, its number is
            float none = b.GetTimeLeft(b.mBubblesToggleAlarm, TimeUnit.Hours);
            if (first <= 0f || none > 0f || b.mBubblesToggleAlarm == AlarmHandle.kInvalidHandle) return "alarm of a new spring " + (first > 0f) + ", gone after removing " + (none <= 0f) + "; verdict: SETUP";
            b.OnStartup();
            bool set = b.GetTimeLeft(b.mBubblesToggleAlarm, TimeUnit.Hours) > 0f;
            return "a new spring has its alarm True, after a load " + set + HktVerdict(!set, set);
        }

        delegate string HktStep(Sim me, string what);

        // make sets the counters to 0; a check of one step has no make and does it itself.
        static object HktCheck(string sw, string what, int slot, HktStep step, string first)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += HktClean();
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome) line += "the selected Sim is not at home; verdict: SETUP";
                else
                {
                    if (what == first)
                    {
                        HktClean();
                        for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    }
                    line += step(me, what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        public static object PaperReadCheck(string what) { return HktCheck("paperread", what, kPpr, PprStep, "make"); }
        public static object SaleEatCheck(string what) { return HktCheck("saleeat", what, kSle, SleStep, "make"); }
        public static object JailPocketsCheck(string what) { return HktCheck("jailpockets", what, kJpk, JpkStep, "make"); }
        public static object RawPickCheck(string what) { return HktCheck("rawpick", what, kRpk, RpkStep, "make"); }
        public static object SculptWorthCheck(string what) { return HktCheck("sculptworth", what, kSwt, SwtStep, "force"); }
        public static object SpringBubblesCheck(string what) { return HktCheck("springbubbles", what, kSpb, SpbStep, "force"); }
    }
}
