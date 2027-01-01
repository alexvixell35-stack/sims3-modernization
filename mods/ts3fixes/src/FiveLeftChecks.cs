using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of FiveLeft.cs (docs/12724). "make" makes Sims and objects of our own, "force" does everything in one step, "clean" takes them away. Nobody else can order or choose our objects. Never saved.
    //   triphouses        EA's two lists, at home and on a trip. Forced: the world the game believes to be in (EA's own override), for this step; the owned house.
    //   machinebaby       EA's alarm step with a real machine on the home lot. Forced: the homes of our two test families, for this step.
    //   arcadewatchers    EA's cancel of a second Play order, and EA's Cleanup of a refused one, at both kinds of machine. Forced: who plays and who watches.
    //   hopscotchleave    EA's way out of the game and EA's end of a turn. Forced: who has hopped and who made it.
    //   lastparentpupil   EA's question. Forced: the mark "dead", the roommate's place in the list, the school.
    public static partial class Fixes
    {
        delegate void FvqVoid();
        delegate void FvqLeave(Sim s);
        delegate string FvqStep(Sim me);
        static readonly List<Sim> sFvqSims = new List<Sim>();
        static readonly List<Household> sFvqHomes = new List<Household>();
        static Lot sFvqLot;  // the home lot, kept until clean
        static TimeMachine sFvqMachine;  // these four are ours, on the home lot
        static ArcadeMachineBase sFvqUpright;
        static CocktailTableArcadeMachine sFvqTable;
        static HopscotchCourt sFvqCourt;

        static Sim FvqPerson(Household h, CASAgeGenderFlags age, CASAgeGenderFlags gender, Vector3 near)
        {
            SimDescription d = Genetics.MakeSim(age, gender, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            h.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) return null;
            sFvqSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();
            Vector3 pos, fwd;
            if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out pos, out fwd)) { s.SetPosition(pos); s.SetForward(fwd); }
            return s;
        }

        // name: the game's own name of the model. Null when the pack is missing.
        static T FvqThing<T>(string name, ProductVersion pack) where T : GameObject
        {
            IGameObject made = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(name, pack);
            T o = made as T;
            if (o == null) { if (made != null) made.Destroy(); return null; }
            FvqHold(o);
            Vector3 near = sFvqLot.EntryPoint(), pos, fwd;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) { pos = near; fwd = Vector3.UnitZ; }
            o.SetPosition(pos);
            o.SetForward(fwd);
            o.AddToWorld();
            return o;
        }

        // Without orders on it nobody of the family can use it. Once more before "force", should the game have added them later.
        static void FvqHold(GameObject o) { o.RemoveAllInteractions(); }

        static bool FvqFree(GameObject o)
        {
            if (o == null || o.HasBeenDestroyed) return false;
            FvqHold(o);
            return !o.InUse && o.ReferenceList.Count == 0;
        }

        static string FvqThings(string sw)
        {
            if (sw == "machinebaby")
            {
                if (sFvqMachine == null) sFvqMachine = FvqThing<TimeMachine>("timeMachine", ProductVersion.EP2);
                return ", time machine ready " + (sFvqMachine != null);
            }
            if (sw == "arcadewatchers")
            {
                if (sFvqUpright == null) sFvqUpright = FvqThing<ArcadeMachineBase>("arcadeMachineUFO", ProductVersion.EP9);
                if (sFvqTable == null) sFvqTable = FvqThing<CocktailTableArcadeMachine>("arcadeTableVintage", ProductVersion.EP9);
                return ", arcade machine ready " + (sFvqUpright != null) + ", arcade table ready " + (sFvqTable != null);
            }
            if (sw == "hopscotchleave")
            {
                if (sFvqCourt == null) sFvqCourt = FvqThing<HopscotchCourt>("rugHopscotchTraditional", ProductVersion.EP4);
                return ", hopscotch court ready " + (sFvqCourt != null);
            }
            return "";
        }

        // May a family move in now? The game refuses while the Grim Reaper is at the selected family's home, e.g. for a Sim of an earlier test.
        static string FvqTownOpen()
        {
            Household h = Household.ActiveHousehold;
            string why = null;
            bool open = h == null || h.LotHome == null || Sims3.Gameplay.InWorldSubState.IsEditTownValid(h.LotHome, ref why);
            return "a family can move in " + open + (open ? "" : ", refused: " + why);
        }

        // Two families: A (man), B (woman), C (teen) and D (woman). The same answer until clean.
        // inTown: in the game's list of households, which the constructor does; only there SimDescription.Find sees them.
        static string FvqMake(Sim me, bool inTown)
        {
            if (sFvqSims.Count == 0)
            {
                sFvqLot = me.LotHome;
                Vector3 near = sFvqLot.EntryPoint();
                Household one = Household.Create(inTown), two = Household.Create(inTown);
                sFvqHomes.Add(one);
                sFvqHomes.Add(two);
                FvqPerson(one, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, near);
                FvqPerson(one, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, near);
                FvqPerson(one, CASAgeGenderFlags.Teen, CASAgeGenderFlags.Female, near);
                FvqPerson(two, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, near);
            }
            return "test Sims ready " + (sFvqSims.Count == 4);
        }

        static string FvqClean()
        {
            int bad = 0;
            foreach (Sim s in sFvqSims)
                try { FvqAway(s); }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            foreach (Household h in sFvqHomes)  // whoever came in since, a child for instance
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                    try { FvqAwayDesc(d); }
                    catch (ResetException) { throw; }
                    catch (Exception) { bad++; }
            foreach (Household h in sFvqHomes)  // MoveOut: the game may have given them a townie's home
                try { h.MoveOut(); if (h.AllSimDescriptions.Count == 0) h.Destroy(); else bad++; }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            foreach (GameObject o in new GameObject[] { sFvqMachine, sFvqUpright, sFvqTable, sFvqCourt })
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sFvqMachine = null;
            sFvqUpright = null;
            sFvqTable = null;
            sFvqCourt = null;
            sFvqSims.Clear();
            sFvqHomes.Clear();
            sFvqLot = null;
            return "test Sims and things taken away, failed " + bad;
        }

        static void FvqAwayDesc(SimDescription d)
        {
            if (d.CreatedSim != null) { FvqAway(d.CreatedSim); return; }
            if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
            d.Dispose();
        }

        static void FvqAway(Sim s)
        {
            SimDescription d = s.SimDescription;
            if (d == null) return;
            if (!s.HasBeenDestroyed) s.Destroy();
            if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
            d.Dispose();
        }

        static object FvqCheck(string sw, string what, int slot, FvqStep force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += FvqClean();
                else if (what == "ready") line += FvqTownOpen();
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make") line += FvqMake(me, sw == "machinebaby") + FvqThings(sw);
                else if (sw != "triphouses" && sFvqSims.Count != 4) line += "no test Sims, \"make\" comes first; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string FvqVerdict(bool rest, bool bad, bool good) { return "; verdict: " + (!rest ? "WRONG" : bad ? "BROKEN" : good ? "FIXED" : "WRONG"); }

        // ---- triphouses

        static void FvtCount(out int houses, out int others)
        {
            houses = others = 0;
            foreach (IForSalePropertyData p in RealEstateModel.Instance.GetPropertiesForSale())
            {
                if (p.PropertyType == RealEstatePropertyType.PrivateLot) houses++; else others++;
            }
        }

        // One owned house in the world the game believes to be in; no event, no lesson.
        static int FvtMoves(RealEstateManager m, IList owned, Lot lot)
        {
            PropertyData p = new PropertyData.PrivateLot(lot, m);
            GC.SuppressFinalize(p);  // its finalizer would change the kind of that lot, some time later
            owned.Add(p);
            try { return m.GetPrivateLotMoveToLots().Count; }
            finally { owned.Remove(p); }
        }

        static string FvtForce(Sim me)
        {
            RealEstateManager m = me.Household.RealEstateManager;
            IList owned = (IList)typeof(RealEstateManager).GetField("mAllProperties", kInstAll).GetValue(m);
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots) if (l != me.LotHome && RealEstateData.IsPurchaseablePrivateLot(l) && m.FindProperty(l) == null) { lot = l; break; }
            if (lot == null) return "no free house or lot in this town; verdict: SETUP";
            if (GameUtils.IsAnyTravelBasedWorld()) return "the family is on a trip already; verdict: SETUP";
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            int h0, o0, m0 = FvtMoves(m, owned, lot) - m.GetPrivateLotMoveToLots().Count, h1, o1, m1;
            FvtCount(out h0, out o0);
            bool trip, away;
            GameUtils.CheatOverrideCurrentWorld = WorldName.FutureWorld;
            try
            {
                trip = GameUtils.IsAnyTravelBasedWorld();
                away = FvtAway(me.Household);
                m1 = FvtMoves(m, owned, lot);
                FvtCount(out h1, out o1);
            }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
            string line = "at home: houses for sale " + h0 + ", other places " + o0 + ", owned house to move to " + m0 + "; on a trip " + trip + ", family from elsewhere " + away
                + ": houses for sale " + h1 + ", other places " + o1 + ", owned house to move to " + m1;
            if (!trip || !away) return line + "; verdict: SETUP";
            return line + FvqVerdict(h0 > 0 && m0 == 1 && o1 == o0, h1 == h0 && m1 == 1, h1 == 0 && m1 == 0);
        }

        // ---- machinebaby

        static string FvmForce(Sim me)
        {
            int free = 0;
            foreach (TimeMachine m in sFvqLot.GetObjects<TimeMachine>()) if (!m.InUse) free++;
            if (free == 0) return "no time machine on the home lot, or each is in use; verdict: SETUP";
            Lot hers = null;
            foreach (Lot l in LotManager.AllLots) if (l != sFvqLot && !l.IsWorldLot && l.IsResidentialLot && l.Household == null && l.GetObjects<TimeMachine>().Length == 0) { hers = l; break; }
            if (hers == null) return "no free lot for the mother; verdict: SETUP";
            FieldInfo home = typeof(Household).GetField("mLotHome", kInstAll), list = typeof(TimeMachine).GetField("sTryForBabyAlarms", kInstAll | BindingFlags.Static);
            Household his = sFvqSims[0].Household, her = sFvqSims[3].Household;
            ulong dad = sFvqSims[0].SimDescription.SimDescriptionId, mum = sFvqSims[3].SimDescription.SimDescriptionId;
            object hisWas = home.GetValue(his), herWas = home.GetValue(her);
            List<SimDescription> before = new List<SimDescription>(her.SimDescriptions), born = new List<SimDescription>();
            bool dadFound, mumFound, herHome, room, waiting = false;
            object alarm = null;
            string age = "";
            // EA dresses a child of the past in old clothes and waits for them, which a check may not: no such clothes, so no wait
            FieldInfo skins = typeof(TimeMachine).GetField("kPostTravelSkinsPast", kInstAll | BindingFlags.Static);
            object skinsWas = skins.GetValue(null);
            try
            {
                skins.SetValue(null, new string[] { "Ts3FixesNoSuchSkin" });
                home.SetValue(his, sFvqLot);
                home.SetValue(her, hers);
                dadFound = SimDescription.Find(dad) == sFvqSims[0].SimDescription;
                mumFound = SimDescription.Find(mum) == sFvqSims[3].SimDescription;
                herHome = sFvqSims[3].SimDescription.LotHome == hers && sFvqSims[0].SimDescription.LotHome == sFvqLot;
                room = her.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human);
                // EA's own alarm, of the kind "the past", as AddTryForBabyAlarm makes it; its time is not waited for
                alarm = sFvmAlarm.GetConstructor(kInstAll, null, new Type[] { typeof(ulong), typeof(ulong), typeof(TimeMachine).GetNestedType("TravelTimePeriod", kInstAll) }, null)
                    .Invoke(new object[] { dad, mum, Enum.Parse(typeof(TimeMachine).GetNestedType("TravelTimePeriod", kInstAll), "Past") });
                IList alarms = (IList)list.GetValue(null);
                if (alarms == null) list.SetValue(null, alarms = (IList)Activator.CreateInstance(list.FieldType));
                alarms.Add(alarm);
                ((FvqVoid)Bind(typeof(FvqVoid), alarm, sFvmAlarm.GetMethod("AlarmCallback", kInstAll)))();
            }
            finally
            {
                IList left = (IList)list.GetValue(null);
                waiting = alarm != null && left != null && left.Contains(alarm);
                if (waiting)
                {
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)sFvmAlarm.GetField("AlarmHandle", kInstAll).GetValue(alarm));
                    left.Remove(alarm);
                }
                skins.SetValue(null, skinsWas);
                foreach (SimDescription d in new List<SimDescription>(her.SimDescriptions)) if (!before.Contains(d)) born.Add(d);
                home.SetValue(his, hisWas);
                home.SetValue(her, herWas);
                foreach (SimDescription d in born)
                {
                    age += " " + d.TeenOrAbove;
                    FvqAwayDesc(d);
                }
            }
            // who may get a child: the family that was played at the try, and any family that is not played
            int had = sFvmTries.Count;
            FvmNote(1, 2, 77);
            string who = FvmTheirs(1, 2, 77, 77) + " " + FvmTheirs(1, 2, 88, 88) + " " + FvmTheirs(1, 3, 88, 88) + " " + FvmTheirs(1, 3, 88, 77);
            if (sFvmTries.Count > had) sFvmTries.RemoveAt(sFvmTries.Count - 1);
            string line = "the game finds the father " + dadFound + ", the mother " + mumFound + "; a machine only at the father's " + herHome + ", room in her family " + room + "; children " + born.Count + ", teen or older" + (age.Length == 0 ? " -" : age) + ", alarm still waits " + waiting
                + "; child for: played at the try, another family played now, try not known, not played: " + who;
            if (!dadFound || !mumFound || !herHome || !room) return line + "; verdict: SETUP";
            return line + FvqVerdict(!waiting && who == "True False False True", born.Count == 0, born.Count == 1);
        }

        // ---- arcadewatchers

        static InteractionInstance FvqOrder(Type t, IGameObject target, Sim a)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kInstAll | BindingFlags.Static).GetValue(null);
            return d.CreateInstance(target, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static bool FvaPaused(Sim a)
        {
            BuffInstance b = a.BuffManager.GetElement(BuffNames.AntiTV);
            return b != null && b.mTimeoutPaused;
        }

        static bool FvaSent(Sim w)
        {
            bool sent = w.HasExitReason(ExitReason.Finished);
            w.RemoveExitReason(ExitReason.Finished);
            return sent;
        }

        // A plays, W watches. 1: A's second order is cancelled. 2: an order of B is refused. 3: A's game is over, his next order is refused because B plays. 4: B's game is over.
        static string FvaOne(string name, GameObject machine, Type play, Type watch, FieldInfo on, FieldInfo skill, FieldInfo buff, ref int bad, ref int good, ref int wrong)
        {
            Sim a = sFvqSims[0], w = sFvqSims[1], b = sFvqSims[3];
            InteractionInstance game = FvqOrder(play, machine, a), look = FvqOrder(watch, machine, w), his = FvqOrder(play, machine, b);
            IList queue = (IList)typeof(InteractionQueue).GetField("mInteractionList", kInstAll).GetValue(a.InteractionQueue);
            Stack<InteractionInstance> ra = FvaRuns(a), rb = FvaRuns(b), rw = FvaRuns(w);
            bool waits = false, kept1, sent1, kept2, sent2, before3, kept3, sent3, sent4;
            skill.SetValue(game, a.SkillManager.AddElement(SkillNames.ArcadeMachine));
            FvaSent(w);
            try
            {
                machine.AddToReferenceList(a);
                machine.AddToReferenceList(w);
                queue.Insert(0, game);
                ra.Push(game);
                rw.Push(look);
                a.BuffManager.AddElementPaused(BuffNames.AntiTV, Origin.FromArcadeMachine);
                if (!FvaPaused(a)) return name + ": no paused moodlet; ";

                InteractionInstance second = FvqOrder(play, machine, a);
                queue.Insert(1, second);  // not by Add: its menu test wants chairs at the table and money in the machine
                machine.AddToReferenceList(a);  // one entry for each order, as in EA's queue
                a.InteractionQueue.CancelNthInteraction(1);
                waits = !queue.Contains(second);
                sent1 = FvaSent(w);
                kept1 = FvaPaused(a);

                FvqOrder(play, machine, b).Cleanup();  // refused on the way: Run ended before the game
                sent2 = FvaSent(w);
                kept2 = FvaPaused(a);

                on.SetValue(game, true);  // as EA's Run does when it pushes the next order
                game.Cleanup();
                queue.Remove(game);
                ra.Pop();
                skill.SetValue(his, b.SkillManager.AddElement(SkillNames.ArcadeMachine));
                machine.AddToReferenceList(b);
                rb.Push(his);
                a.BuffManager.PauseBuff(BuffNames.AntiTV);  // with the switch off the cancelled order has let it run
                before3 = FvaPaused(a) && !FvaSent(w);
                InteractionInstance next = FvqOrder(play, machine, a);
                buff.SetValue(next, true);
                next.Cleanup();
                sent3 = FvaSent(w);
                kept3 = FvaPaused(a);

                his.Cleanup();
                sent4 = FvaSent(w);
            }
            finally
            {
                queue.Remove(game);
                if (ra.Count > 0 && ra.Peek() == game) ra.Pop();
                if (rb.Count > 0 && rb.Peek() == his) rb.Pop();
                if (rw.Count > 0 && rw.Peek() == look) rw.Pop();
                foreach (Sim s in new Sim[] { a, b, w }) while (machine.ReferenceList.Remove(s)) { }
                a.BuffManager.RemoveElement(BuffNames.AntiTV);
            }
            if (!waits || !before3 || kept3 || !sent4) wrong++;
            else if (sent1 && !kept1 && sent2 && sent3) bad++;
            else if (!sent1 && kept1 && !sent2 && kept2 && !sent3) good++;
            else wrong++;
            return name + ": second order cancelled " + waits + ", watcher sent away " + sent1 + ", moodlet paused " + kept1 + "; another Sim refused, watcher sent away " + sent2
                + "; the other Sim plays " + before3 + " and the first one's next order is refused, watcher sent away " + sent3 + ", moodlet paused " + kept3 + "; game over, sent away " + sent4 + "; ";
        }

        static string FvaForce(Sim me)
        {
            if (!FvqFree(sFvqUpright)) return "our upright arcade machine is missing or in use; verdict: SETUP";
            if (!FvqFree(sFvqTable)) return "our arcade table is missing or in use; verdict: SETUP";
            int bad = 0, good = 0, wrong = 0;
            string line = FvaOne("upright", sFvqUpright, sFvaPlay, sFvaWatch, sFvaPlayOn, sFvaPlaySkill, sFvaPlayBuff, ref bad, ref good, ref wrong)
                + FvaOne("table", sFvqTable, sFvaTable, sFvaTableWatch, sFvaTableOn, sFvaTableSkill, sFvaTableBuff, ref bad, ref good, ref wrong);
            if (bad + good + wrong != 2) return line + "verdict: SETUP";
            return line + "verdict: " + (bad == 2 ? "BROKEN" : good == 2 ? "FIXED" : "WRONG");
        }

        // ---- hopscotchleave

        static string FvxNames(IEnumerable<Sim> list)
        {
            string line = "";
            foreach (Sim s in list) { int i = sFvqSims.IndexOf(s); line += i < 0 ? "?" : "ABCD".Substring(i, 1); }
            return line.Length == 0 ? "-" : line;
        }

        static List<Sim> FvxList(string who)
        {
            List<Sim> list = new List<Sim>();
            foreach (char ch in who) list.Add(sFvqSims["ABCD".IndexOf(ch)]);
            return list;
        }

        // queue: who plays; leaves: who goes by EA's own way; last: whose turn ends now.
        static string FvxRound(HopscotchCourt court, string queue, string leaves, string hopped, string won, char last)
        {
            FieldInfo over = typeof(HopscotchCourt).GetField("mGameOver", kInstAll);
            Type turn = typeof(HopscotchCourt).GetNestedType("TakeTurn", kInstAll);
            Queue<Sim> q = (Queue<Sim>)sFvxQueue.GetValue(court);
            List<Sim> h = (List<Sim>)sFvxHopped.GetValue(court), w = (List<Sim>)sFvxWon.GetValue(court);
            q.Clear(); h.Clear(); w.Clear();
            over.SetValue(court, false);
            try
            {
                foreach (Sim s in FvxList(queue)) q.Enqueue(s);
                h.AddRange(FvxList(hopped));
                w.AddRange(FvxList(won));
                FvqLeave leave = (FvqLeave)Bind(typeof(FvqLeave), court, typeof(HopscotchCourt).GetMethod("RemoveSimFromQueue", kInstAll));
                foreach (Sim s in FvxList(leaves)) leave(s);
                ((FvqVoid)Bind(typeof(FvqVoid), FvqOrder(turn, court, FvxList(last.ToString())[0]), turn.GetMethod("DoEndOfTurnChecks", kInstAll)))();
                return ((bool)over.GetValue(court) ? "over" : "goes on") + " hopped " + FvxNames(h) + " won " + FvxNames(w);
            }
            finally
            {
                q.Clear(); h.Clear(); w.Clear();
                over.SetValue(court, false);
            }
        }

        static string FvxForce(Sim me)
        {
            HopscotchCourt court = sFvqCourt;
            if (!FvqFree(court) || ((Queue<Sim>)sFvxQueue.GetValue(court)).Count != 0) return "our hopscotch court is missing or in use; verdict: SETUP";
            string all = FvxRound(court, "ABC", "", "ABC", "B", 'C'), late = FvxRound(court, "ABC", "A", "ABC", "AB", 'C'), early = FvxRound(court, "ABC", "A", "AB", "A", 'B'), alone = FvxRound(court, "ABC", "AC", "BAB", "B", 'B');
            foreach (Sim s in sFvqSims) s.InteractionQueue.CancelAllInteractions();  // cheers and tears of the end
            string line = "nobody leaves: " + all + "; A leaves after his hop, C is last: " + late + "; A leaves, C has not hopped: " + early + "; only B is left: " + alone;
            return line + FvqVerdict(all == "over hopped ABC won B", late == "goes on hopped ABC won AB" && early == "over hopped AB won A" && alone == "goes on hopped BAB won B",
                late == "over hopped BC won B" && early == "goes on hopped B won -" && alone == "goes on hopped - won -");
        }

        // ---- lastparentpupil

        static string FvpForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP4)) return "Generations is not installed; verdict: SETUP";
            SimDescription a = sFvqSims[0].SimDescription, r = sFvqSims[1].SimDescription, t = sFvqSims[2].SimDescription;
            Household h = a.Household;
            FieldInfo dead = typeof(SimDescription).GetField("mDeathStyle", kInstAll);
            List<ulong> mates = (List<ulong>)typeof(RoommateManager).GetField("mRoommates", kInstAll).GetValue(Household.RoommateManager);
            BoardingSchool.BoardingSchoolInfo was = t.BoardingSchool;
            object deadWas = dead.GetValue(a);
            FieldInfo body = typeof(SimDescription).GetField("mSim", kInstAll);
            Sim pupil = t.CreatedSim;
            int people = h.Sims.Count;
            bool alive, other, last, school, car;
            try
            {
                t.BoardingSchool = new BoardingSchool.BoardingSchoolInfo(t, BoardingSchool.BoardingSchoolTypes.Prep);
                t.BoardingSchool.CurrentSchoolType = BoardingSchool.BoardingSchoolTypes.Prep;  // that constructor keeps only the pupil
                school = t.IsEnrolledInBoardingSchool();
                mates.Add(r.SimDescriptionId);
                body.SetValue(t, null);  // away at school
                alive = BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool(h);
                dead.SetValue(a, SimDescription.DeathType.OldAge);
                last = BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool(h);
                body.SetValue(t, pupil);
                car = BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool(h);
                body.SetValue(t, null);
                mates.Remove(r.SimDescriptionId);
                other = BoardingSchool.ShouldSimsBeRemovedFromBoardingSchool(h);
            }
            finally
            {
                body.SetValue(t, pupil);
                mates.Remove(r.SimDescriptionId);
                dead.SetValue(a, deadWas);
                t.BoardingSchool = was;
            }
            string line = "pupil at boarding school " + school + ", people of the family " + people + "; comes home: parent alive " + alive + ", parent dead and a roommate left " + last + ", parent dead and another grown-up of the family left " + other + "; parent dead and the pupil still in the school car " + car;
            if (!school || people != 3 || pupil == null) return line + "; verdict: SETUP";
            return line + FvqVerdict(!alive && !other && !car, !last, last);
        }

        public static object TripHousesCheck(string what) { return FvqCheck("triphouses", what, kFvt, FvtForce); }
        public static object MachineBabyCheck(string what) { return FvqCheck("machinebaby", what, kFvm, FvmForce); }
        public static object ArcadeWatchersCheck(string what) { return FvqCheck("arcadewatchers", what, kFva, FvaForce); }
        public static object HopscotchLeaveCheck(string what) { return FvqCheck("hopscotchleave", what, kFvx, FvxForce); }
        public static object LastParentPupilCheck(string what) { return FvqCheck("lastparentpupil", what, kFvp, FvpForce); }
    }
}
