using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of LooseEnds.cs (docs/12733). Real: a whole game of dominoes and one of juice pong, from the order to the end.
    // Forced: the Sims (made for the test, in the family, taken away again), the last stone, the score before the last throw, a place without room,
    // the age of a teen, the marks of the diving spots and, within one step, what kind of lot the home is.
    public static partial class Fixes
    {
        delegate string LsnStep(string what, Sim me);
        delegate void LsnDo();
        delegate bool LsnAsk();

        static readonly List<SimDescription> sLsnMade = new List<SimDescription>();
        static string sLsnSaid, sLsnSaidFor;  // a verdict once given is given again until the next other word

        static object LsnCheck(string sw, string what, int slot, LsnStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (sLsnSaid != null && sLsnSaidFor == sw + what) return sLsnSaid;
                else
                {
                    sLsnSaid = null;
                    line += step(what, me);
                    if (what.EndsWith("look", StringComparison.Ordinal) && line.IndexOf("verdict: SETUP", StringComparison.Ordinal) < 0) { sLsnSaid = line; sLsnSaidFor = sw + what; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void LsnZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }

        static string LsnVerdict(string sw, int slot, int least, bool bad, bool good)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : bad && !ShortcutOn(sw) && c[slot] == least && c[slot + 1] == 0 ? "BROKEN"
                : good && ShortcutOn(sw) && c[slot + 1] == least && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        // A free place outside on the home lot.
        static bool LsnPlace(IGameObject s, Lot home)
        {
            Vector3 from = home.EntryPoint(), pos, fwd;
            for (int r = 0; r <= 40; r += 4)
                for (int k = 0; k < (r == 0 ? 1 : 8); k++)
                {
                    Vector3 p = from + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4));
                    if (LotManager.GetLotAtPoint(p) != home) continue;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(p);
                    f.RequiredRoomID = 0;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != home) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            return false;
        }

        // Into the family, so that the lot is its home; no free will, so that only the test gives orders.
        static Sim LsnMake(Sim me, CASAgeGenderFlags age, string name)
        {
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = name; d.LastName = "Loose";
            me.Household.Add(d);
            sLsnMade.Add(d);
            Sim s = d.Instantiate(me.LotHome.EntryPoint());
            if (s == null || !LsnPlace(s, me.LotHome)) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return s;
        }

        static void LsnAway()
        {
            foreach (SimDescription d in sLsnMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (s.Punishment != null) { s.Punishment.Cleanup(); s.Punishment = null; }  // its alarms and listeners
                    s.UnParent();
                    s.Destroy();
                }
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, false);  // ends the friendships and the aging too
            }
            sLsnMade.Clear();
        }

        static bool LsnThere(Sim s, Sim me) { return s != null && !s.HasBeenDestroyed && s.LotCurrent == me.LotHome; }
        static InteractionPriority LsnOrder() { return new InteractionPriority(InteractionPriorityLevel.UserDirected); }

        // ---- dominowins: make, chairs, start (dominoes), look, pong, ponglook, clean ---------------------------------------

        static Sim sLsnA, sLsnB;
        static DominoTable sLsnTable;
        static readonly List<GameObject> sLsnChairs = new List<GameObject>();
        static PingPongTable.PlayJuicePong sLsnGame;
        static readonly List<EventListener> sLsnEars = new List<EventListener>();
        static readonly List<string> sLsnHeard = new List<string>();
        static string sLsnWinner;  // the winner EA's own code names
        static bool sLsnOver;
        static float sLsnChance = -1f;
        static readonly FieldInfo sLsnChanceOf = typeof(PingPongTable).GetField("kChanceOfJuicePongSuccess", kIuAll);

        static string LsnWho(object o) { return o != null && o == (object)sLsnA ? "A" : o != null && o == (object)sLsnB ? "B" : o == null ? "-" : "?"; }

        static ListenerAction LsnHear(Event e)
        {
            string w = LsnWho(e.Actor);
            if (w == "A" || w == "B") sLsnHeard.Add(e.Id + " " + w + LsnWho(e.TargetObject));
            return ListenerAction.Keep;
        }

        static void LsnDeaf()
        {
            foreach (EventListener l in sLsnEars) EventTracker.RemoveListener(l);
            sLsnEars.Clear();
            sLsnHeard.Clear();
            if (sLsnChance >= 0f) sLsnChanceOf.SetValue(null, sLsnChance);
            sLsnChance = -1f;
            sLsnWinner = null; sLsnOver = false;
        }

        static void LsnListen()
        {
            LsnDeaf();
            foreach (EventTypeId id in new EventTypeId[] { EventTypeId.kGamePlayed, EventTypeId.kGameWon, EventTypeId.kGameLost, EventTypeId.kWonGameAgainstSim })
                sLsnEars.Add(EventTracker.AddListener(id, LsnHear));
            LsnZero(kLsnWins);
        }

        static int LsnTimes(string what) { return sLsnHeard.FindAll(delegate (string h) { return h == what; }).Count; }

        // Each Sim played once with the other, the right one won once, the other lost once, and nothing else.
        static string LsnHeardLine(string game)
        {
            string w = sLsnWinner, l = w == "A" ? "B" : "A";
            bool all = LsnTimes(EventTypeId.kGamePlayed + " AB") == 1 && LsnTimes(EventTypeId.kGamePlayed + " BA") == 1 && LsnTimes(EventTypeId.kGameWon + " " + w + "-") == 1
                && LsnTimes(EventTypeId.kWonGameAgainstSim + " " + w + l) == 1 && LsnTimes(EventTypeId.kGameLost + " " + l + w) == 1 && sLsnHeard.Count == 5;
            string others = all || sLsnHeard.Count == 0 ? "" : " (heard: " + string.Join(", ", sLsnHeard.ToArray()) + ")";
            return "a game of " + game + " played to its end True; counted as played, won and lost by the right Sims " + all + ", messages " + sLsnHeard.Count + others + LsnVerdict("dominowins", kLsnWins, 1, sLsnHeard.Count == 0, all);
        }

        static string LsnWinsForce(string what, Sim me)
        {
            if (what == "clean" || what == "make")
            {
                LsnDeaf();
                LsnAway();
                foreach (GameObject c in sLsnChairs) if (!c.HasBeenDestroyed) { c.UnParent(); c.Destroy(); }
                sLsnChairs.Clear();
                sLsnA = sLsnB = null; sLsnTable = null; sLsnGame = null;
                if (what == "clean") return "taken away";
                sLsnA = LsnMake(me, CASAgeGenderFlags.YoungAdult, "Ada");
                sLsnB = LsnMake(me, CASAgeGenderFlags.YoungAdult, "Bea");
                foreach (DominoTable t in me.LotHome.GetObjects<DominoTable>()) if (t.InWorld && !t.IsSomeonePlaying()) sLsnTable = t;
                // A chair like a real one, from the home lot if there is one; without any a plain garden chair of the base game.
                ChairDining like = null;
                foreach (ChairDining h in me.LotHome.GetObjects<ChairDining>()) { like = h; break; }
                if (sLsnTable != null)
                    foreach (Slot slot in new Slot[] { Slot.ContainmentSlot_0, Slot.ContainmentSlot_1, Slot.ContainmentSlot_2, Slot.ContainmentSlot_3 })
                    {
                        if (sLsnTable.GetContainedObject(slot) != null) continue;
                        GameObject chair = (like != null ? GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) : GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic")) as GameObject;
                        if (chair == null) continue;
                        chair.SetPosition(sLsnTable.Position);
                        chair.AddToWorld();
                        if (chair.ParentToSlot(sLsnTable, slot)) sLsnChairs.Add(chair); else chair.Destroy();
                    }
                return "two Sims ready " + (sLsnA != null && sLsnB != null) + ", domino table with chairs ready " + (sLsnTable != null && sLsnChairs.Count >= 2);
            }
            if (!LsnThere(sLsnA, me) || !LsnThere(sLsnB, me)) return "the two Sims are not on the home lot; verdict: SETUP";
            if (what == "start")
            {
                if (sLsnTable == null || sLsnTable.HasBeenDestroyed) return "no domino table; verdict: SETUP";
                LsnListen();
                InteractionInstance with = DominoTable.PlayDominoesWith.Singleton.CreateInstance(sLsnTable, sLsnA, LsnOrder(), false, true);
                with.SelectedObjects = new List<object>(new object[] { sLsnB });
                return "dominoes ordered " + sLsnA.InteractionQueue.Add(with);
            }
            if (what == "look")
            {
                if (sLsnTable == null) return "no domino table; verdict: SETUP";
                if (sLsnTable.GameState == DominoTable.DominoGameState.InGame && sLsnTable.GetCurrentPlayers()[1] != null)
                {
                    // The last stone is put down at once. Who wins was drawn by EA's own code at the start of the game.
                    sLsnWinner = null;
                    FieldInfo won = typeof(DominoTable).GetNestedType("DominoPlayerInfo", kIuAll).GetField("WinsGame", kIuAll), who = won.DeclaringType.GetField("Player", kIuAll);
                    foreach (object p in (Array)typeof(DominoTable).GetField("mDominoPlayers", kIuAll).GetValue(sLsnTable)) if ((bool)won.GetValue(p)) sLsnWinner = LsnWho(who.GetValue(p));
                    sLsnTable.CurrentGeometryState = 12;
                    typeof(DominoTable).GetField("mTimeForNextMove", kIuAll).SetValue(sLsnTable, 0f);
                    return "the last stone, " + (sLsnWinner ?? "nobody") + " will win; verdict: SETUP";
                }
                if (sLsnWinner == null) return "the game has not begun, state " + sLsnTable.GameState + "; verdict: SETUP";
                if (LsnBusy(sLsnA, sLsnTable) || LsnBusy(sLsnB, sLsnTable)) return "the game goes on, state " + sLsnTable.GameState + "; verdict: SETUP";
                Dominoes sa = sLsnA.SkillManager.GetSkill<Dominoes>(SkillNames.Dominoes), sb = sLsnB.SkillManager.GetSkill<Dominoes>(SkillNames.Dominoes);
                int wa = sa == null ? -1 : sa.NumberOfWins, wb = sb == null ? -1 : sb.NumberOfWins;
                if ((sLsnWinner == "A" ? wa : wb) != 1 || (sLsnWinner == "A" ? wb : wa) != 0) return "the game did not end well: wins in the skill " + wa + "/" + wb + ", winner " + sLsnWinner + "; verdict: SETUP";
                return LsnHeardLine("dominoes");
            }
            PingPongTable table = sLsnGame != null ? sLsnGame.Target : null;
            if (what == "pong")
            {
                foreach (PingPongTable t in me.LotHome.GetObjects<PingPongTable>()) if (t.InWorld && !t.InUse) table = t;
                if (table == null || sLsnChanceOf == null) return "no free table for juice pong; verdict: SETUP";
                sLsnA.InteractionQueue.CancelAllInteractions();
                sLsnB.InteractionQueue.CancelAllInteractions();
                LsnListen();
                sLsnChance = (float)sLsnChanceOf.GetValue(null);
                sLsnChanceOf.SetValue(null, 2f);  // every throw hits
                sLsnGame = (PingPongTable.PlayJuicePong)PingPongTable.PlayJuicePong.Singleton.CreateInstance(table, sLsnA, LsnOrder(), false, true);
                sLsnGame.SelectedObjects = new List<object>(new object[] { sLsnB });
                return "juice pong ordered " + sLsnA.InteractionQueue.Add(sLsnGame);
            }
            if (sLsnGame == null) return "no juice pong; verdict: SETUP";
            if (sLsnWinner == null)
            {
                if (!LsnBusy(sLsnA, table)) return "the game was not played; verdict: SETUP";
                if (sLsnGame.mCurrentStateMachine == null || sLsnGame.ScoreX + sLsnGame.ScoreY == 0) return "no throw yet; verdict: SETUP";
                // The guest needs one more hit and the host five, so the guest wins: the game in which EA lets the wrong one celebrate.
                sLsnGame.ScoreX = 0;
                sLsnGame.ScoreY = 5;
                sLsnWinner = "B";
                return "the last throws, B will win; verdict: SETUP";
            }
            if (LsnBusy(sLsnA, table) || LsnBusy(sLsnB, table)) return "the game goes on, " + sLsnGame.ScoreX + " to " + sLsnGame.ScoreY + "; verdict: SETUP";
            if (sLsnGame.ScoreX < 6 && sLsnGame.ScoreY < 6) return "the game broke off at " + sLsnGame.ScoreX + " to " + sLsnGame.ScoreY + "; verdict: SETUP";
            return LsnHeardLine("juice pong");
        }

        static bool LsnBusy(Sim s, IGameObject at)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == at) return true;
            return false;
        }

        public static object DominoWinsCheck(string what) { return LsnCheck("dominowins", what, kLsnWins, LsnWinsForce); }

        // ---- jarfree: make (a Sim with a jar), force, clean ----------------------------------------------------------------

        static Sim sLsnEater;
        static Terrarium sLsnJarOf;

        // EA's order from the pocket, for a Sim who stands where no free spot is. It comes back before anything that waits.
        static bool LsnEat()
        {
            InteractionInstance eat = Terrarium.EatBug.Singleton.CreateInstance(sLsnJarOf, sLsnEater, LsnOrder(), false, true);
            try { return ((LsnAsk)Bind(typeof(LsnAsk), eat, typeof(Terrarium.EatBug).GetMethod("RunFromInventory", kInstAll)))(); }  // bind-ok
            finally { eat.Cleanup(); }
        }

        // EA's own questions in RouteToAndPlaceJig, asked before: no room right here. Then either no spot near, no way to it, or a short walk.
        // The walk is given by the test's task and not by the Sim's own, and RoutingComponent.DoRoute refuses that at once: an order cut off
        // on the way. Only a walk too short for EA's lead-in animation, which would wait.
        static bool LsnNoRoom(IGameObject jig, out string how)
        {
            how = "";
            Vector3 pos = sLsnEater.Position, fwd = sLsnEater.ForwardVector;
            if (World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, pos)) return false;
            if (!GlobalFunctions.FindGoodLocationInSameRoom(jig, ref pos, ref fwd, true)) { how = "no free spot"; return true; }
            Route way = sLsnEater.CreateRoute();
            if (!way.PlanToPoint(pos).Succeeded()) { how = "no way to the free spot"; return true; }
            if (way.ExecutionFromNonSimTaskIsSafe || Simulator.CurrentTask == sLsnEater.ObjectId || way.GetDistanceRemaining() >= Sims3.Gameplay.TuningValues.TraitTuning.RouteDistanceForIdle) return false;
            how = "the walk to the free spot is cut off";
            return true;
        }

        // A place where she can't eat at once: on a thing of her lot, else in the sea. She stays there.
        static bool LsnToSea(IGameObject jig, out int tried, out string how)
        {
            tried = 0; how = "";
            Lot lot = sLsnEater.LotCurrent;
            if (lot != null && !lot.IsWorldLot)
                foreach (GameObject thing in lot.GetObjects<GameObject>())
                {
                    if (tried >= 60) break;
                    if (thing == null || thing is Sim || thing.HasBeenDestroyed || !thing.InWorld || thing.Parent != null) continue;
                    tried++;
                    sLsnEater.SetPosition(thing.Position);
                    if (LsnNoRoom(jig, out how)) return true;
                }
            for (float x = 32f; x < 2048f && tried < 100; x += 96f)
                for (float z = 32f; z < 2048f && tried < 100; z += 96f)
                {
                    Vector3 at = new Vector3(x, World.GetTerrainHeight(x, z), z);
                    if (World.GetTerrainType(at) != TerrainType.WorldSea) continue;
                    tried++;
                    sLsnEater.SetPosition(at);
                    if (LsnNoRoom(jig, out how)) return true;
                }
            return false;
        }

        static string LsnJarForce(string what, Sim me)
        {
            if (what == "clean" || what == "make")
            {
                if (sLsnJarOf != null && !sLsnJarOf.HasBeenDestroyed)
                {
                    if (sLsnEater != null && !sLsnEater.HasBeenDestroyed && sLsnEater.Inventory.Contains(sLsnJarOf)) sLsnEater.Inventory.RemoveByForce(sLsnJarOf);
                    sLsnJarOf.Destroy();
                }
                LsnAway();
                sLsnEater = null; sLsnJarOf = null;
                if (what == "clean") return "taken away";
                sLsnEater = LsnMake(me, CASAgeGenderFlags.YoungAdult, "Cleo");
                sLsnJarOf = Terrarium.Create(InsectType.ButterflyMoth);
                return "Sim with a jar ready " + (sLsnEater != null && sLsnJarOf != null && sLsnEater.Inventory.TryToAddTemporary(sLsnJarOf));
            }
            if (!LsnThere(sLsnEater, me) || sLsnJarOf == null || !sLsnEater.Inventory.Contains(sLsnJarOf)) return "no Sim with a jar; verdict: SETUP";
            Inventory pocket = sLsnEater.Inventory;
            pocket.SetNotInUse(sLsnJarOf);
            Vector3 home = sLsnEater.Position;
            int tried;
            string how;
            IGameObject jig = GlobalFunctions.CreateObjectOutOfWorld("performer_jig"), insect = sLsnJarOf.MakeInsect();
            bool room, moth = insect is Insect, before = pocket.GetInUse(sLsnJarOf), ate = false, grey, other;
            try
            {
                room = !LsnToSea(jig, out tried, out how);
                if (room || !moth || before) return "a place where she can't eat at once " + !room + " (" + tried + " tried), insect made " + moth + ", jar in use before " + before + "; verdict: SETUP";
                LsnZero(kLsnJar);
                ate = LsnEat();
                grey = pocket.GetInUse(sLsnJarOf);
                // The mark of another order must stay.
                pocket.SetInUse(sLsnJarOf);
                ate |= LsnEat();
                other = pocket.GetInUse(sLsnJarOf);
                pocket.SetNotInUse(sLsnJarOf);
            }
            finally
            {
                sLsnEater.SetPosition(home);
                if (jig != null) jig.Destroy();
                if (insect != null) insect.Destroy();
            }
            return "no room to eat True (" + how + "), eaten " + ate + "; the jar stays in use " + grey + "; the mark of another order stays " + other + LsnVerdict("jarfree", kLsnJar, 1, !ate && grey && other, !ate && !grey && other);
        }

        public static object JarFreeCheck(string what) { return LsnCheck("jarfree", what, kLsnJar, LsnJarForce); }

        // ---- grownpunished: make (a teen), force, clean ----------------------------------------------------------------------

        static Sim sLsnTeen;

        static int LsnMoodlets(Sim s)
        {
            int n = 0;
            foreach (BuffNames b in new BuffNames[] { BuffNames.GotInTrouble, BuffNames.PrivilegeRevoked, BuffNames.Grounded }) if (s.BuffManager.HasElement(b)) n++;
            return n;
        }

        static string LsnGrownForce(string what, Sim me)
        {
            if (what == "clean" || what == "make")
            {
                LsnAway();
                sLsnTeen = null;
                if (what == "clean") return "taken away";
                sLsnTeen = LsnMake(me, CASAgeGenderFlags.Teen, "Dora");
                return "teen ready " + (sLsnTeen != null);
            }
            if (!LsnThere(sLsnTeen, me) || !sLsnTeen.CanBePunished) return "no teen who can be punished (Generations); verdict: SETUP";
            // EA ends the punishment itself at the end of AgeUp.Run when the birthday Sim is the selected one. The bug is there only for another one.
            if (PlumbBob.SelectedActor == null || PlumbBob.SelectedActor == sLsnTeen) return "another Sim is selected False; verdict: SETUP";
            Punishment.ApplyTroublePointsToSim(sLsnTeen, 100f);
            Punishment.ApplyPunishmentToSim(sLsnTeen, me);
            int had = LsnMoodlets(sLsnTeen);
            if (had < 2 || sLsnTeen.Punishment == null) return "punishment moodlets " + had + "; verdict: SETUP";
            InteractionInstance birthday = AgeUp.Singleton.CreateInstance(sLsnTeen, sLsnTeen, LsnOrder(), false, true);
            LsnDo moodlets = (LsnDo)Bind(typeof(LsnDo), birthday, typeof(AgeUp).GetMethod("FixupBuffsOnAging", kInstAll));  // bind-ok
            LsnZero(kLsnGrown);
            moodlets();  // the birthday from child to teen: she is a teen now
            bool teen = LsnMoodlets(sLsnTeen) == had && sLsnTeen.Punishment != null;
            int left;
            bool gone;
            try
            {
                sLsnTeen.SimDescription.Age = CASAgeGenderFlags.YoungAdult;
                moodlets();
                left = LsnMoodlets(sLsnTeen);
                gone = sLsnTeen.Punishment == null;
            }
            finally { sLsnTeen.SimDescription.Age = CASAgeGenderFlags.Teen; }
            return "another Sim is selected True, punished True; still punished as a new teen " + teen + "; as a new young adult free of it " + (left == 0) + ", punishment ended " + gone
                + LsnVerdict("grownpunished", kLsnGrown, 1, teen && left == had && !gone, teen && left == 0 && gone);
        }

        public static object GrownPunishedCheck(string what) { return LsnCheck("grownpunished", what, kLsnGrown, LsnGrownForce); }

        // ---- diveglow: force --------------------------------------------------------------------------------------------------

        static void LsnMark(Sim me, float hoursAgo)
        {
            ulong id = me.SimDescription.SimDescriptionId;
            Household.AddHighlightedDivingSpot(id, me.LotHome.LotId);
            DivingLotMapTag.DiveLotMapTagData mark;
            if (Household.sHighlightedDiveLots.TryGetValue(id, out mark)) mark.StartTime = SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Hours, hoursAgo);
        }

        static string LsnGlowForce(string what, Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP10)) return "Island Paradise is not installed; verdict: SETUP";
            Lot home = me.LotHome;
            FieldInfo kind = typeof(Lot).GetField("mCommercialSubType", kInstAll);
            if (kind == null) return "Lot.mCommercialSubType not found; verdict: SETUP";
            PairedListDictionary<ulong, DivingLotMapTag.DiveLotMapTagData> mine = Household.sHighlightedDiveLots;
            object was = kind.GetValue(home);
            bool marked, glows, old, asked, twice;
            try
            {
                Household.sHighlightedDiveLots = null;
                DivingLotMapTag tag = new DivingLotMapTag(home, me);  // the picture on the map asks this tag
                LsnMark(me, 1f);
                marked = tag.ShowDiveLotGlow;
                LsnMark(me, 7f);
                if (!marked || tag.ShowDiveLotGlow) return "a new mark glows " + marked + ", one of 7 hours ago glows " + tag.ShowDiveLotGlow + "; verdict: SETUP";
                LsnZero(kLsnGlow);
                Household.CleanupHighlightedDiveLotDictionary();  // the first line of Lot.MagicallyCleanUp
                old = Household.sHighlightedDiveLots == null || Household.sHighlightedDiveLots.Count == 0;
                LsnMark(me, 1f);
                Household.CleanupHighlightedDiveLotDictionary();
                glows = tag.ShowDiveLotGlow;

                kind.SetValue(home, CommercialLotSubType.kEP10_Diving);
                List<Lot> dives = LotManager.GetCommercialLots(CommercialLotSubType.kEP10_Diving);
                // With a real diving spot the clerk would mark that one in both arms, as the home lot counts as less deep.
                if (dives == null || !dives.Contains(home)) return "the home lot does not pass for a diving lot; verdict: SETUP";
                if (dives.Count > 1) return "the town has " + (dives.Count - 1) + " diving lots of its own; verdict: SETUP";
                // The home lot has no buoy, so its level is -1 and every Sim may dive there.
                Household.sHighlightedDiveLots = null;
                LsnMark(me, 7f);
                ResortFrontDesk.AskAboutDivingSpots ask = (ResortFrontDesk.AskAboutDivingSpots)ResortFrontDesk.AskAboutDivingSpots.Singleton.CreateInstance(me, me, LsnOrder(), false, true);
                ask.OnPostAnimate();
                DivingLotMapTag.DiveLotMapTagData now;
                asked = Household.sHighlightedDiveLots != null && Household.sHighlightedDiveLots.TryGetValue(me.SimDescription.SimDescriptionId, out now)
                    && SimClock.ElapsedTime(TimeUnit.Hours, now.StartTime, SimClock.CurrentTime()) < 1f;
                // A mark that still glows is not made anew.
                Household.sHighlightedDiveLots = null;
                LsnMark(me, 3f);
                ask.OnPostAnimate();
                twice = Household.sHighlightedDiveLots.TryGetValue(me.SimDescription.SimDescriptionId, out now)
                    && SimClock.ElapsedTime(TimeUnit.Hours, now.StartTime, SimClock.CurrentTime()) > 2f;
            }
            finally
            {
                kind.SetValue(home, was);
                Household.sHighlightedDiveLots = mine;
            }
            return "after a lot was cleaned the spot still glows " + glows + ", a mark of 7 hours ago is gone " + old + "; asked again after 7 hours, marked again " + asked + ", a live mark stays as it is " + twice
                + LsnVerdict("diveglow", kLsnGlow, 2, !glows && old && !asked && twice, glows && old && asked && twice);
        }

        public static object DiveGlowCheck(string what) { return LsnCheck("diveglow", what, kLsnGlow, LsnGlowForce); }
    }
}
