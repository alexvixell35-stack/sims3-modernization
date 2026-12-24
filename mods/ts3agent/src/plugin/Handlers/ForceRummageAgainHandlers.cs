using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Piano = Sims3.Gameplay.Objects.HobbiesSkills.Piano;

namespace Ts3Agent
{
    // Forced repros for docs/12286 (one agent step each; ops setup|trigger|act|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The future rummage takes the active Sim (EA rolls only for the played family), all others are NPCs.
    public static partial class Handlers
    {
        static void RegisterForceRummageAgain()
        {
            Dispatcher.Register("recyclerummagereset_force", delegate (Args a) { return FrmgRun(a, 0); });
            Dispatcher.Register("futurerummagecancel_force", delegate (Args a) { return FrmgRun(a, 1); });
            Dispatcher.Register("homeworkhelpwait_force", delegate (Args a) { return FrmgRun(a, 2); });
            Dispatcher.Register("playlistkeep_force", delegate (Args a) { return FrmgRun(a, 3); });
            Dispatcher.Register("nanitejarleak_force", delegate (Args a) { return FrmgRun(a, 4); });
        }

        static readonly string[] kFrmgSwitch = { "recyclerummagereset", "futurerummagecancel", "homeworkhelp", "playlistkeep", "nanitejarleak" };
        const int kFrmgFirst = 116193;  // would / fixed / errors, three slots for each
        const BindingFlags kFrmgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFrmgBase;
        static bool sFrmgSet, sFrmgActed;
        static Sim sFrmgOne, sFrmgTwo;
        static GameObject sFrmgThing;
        static NaniteTerrarium sFrmgJar;
        static Homework sFrmgWork;
        static float sFrmgDone;
        static InteractionInstance sFrmgOrder, sFrmgWait;
        static bool sFrmgFull, sFrmgFound;  // the find after a rummage that was finished, and after one that was broken off
        static readonly List<GameObject> sFrmgMade = new List<GameObject>(), sFrmgInsects = new List<GameObject>();
        static int sFrmgChance = -1;

        static FieldInfo FrmgChanceField() { return typeof(FutureTrashPile).GetField("kChanceOfObject", kFrmgAll); }

        static readonly List<Sim> sFrmgHeld = new List<Sim>();

        // Only the test's orders until undo: no autonomy, and what he does now ends in setup (an order that cannot be cancelled, by a reset).
        static void FrmgHold(Sim s)
        {
            if (s == null || sFrmgHeld.Contains(s)) return;
            sFrmgHeld.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.InteractionQueue.CancelAllInteractions();
            if (s.CurrentInteraction != null) s.SetObjectToReset();
        }

        static bool FrmgFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && s.Service == null
                && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.LotHome != null && s.Parent == null && s.GetObjectInRightHand() == null;
        }

        static Sim FrmgGrown(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != not && FrmgFree(s) && s.SimDescription.YoungAdultOrAbove) { s.InteractionQueue.CancelAllInteractions(); return s; }
            throw new McpException("setup: no idle grown NPC on a lot");
        }

        // Two grown NPCs on one lot
        static void FrmgPair()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FrmgFree(s) || !s.SimDescription.YoungAdultOrAbove) continue;
                foreach (Sim h in s.LotCurrent.GetSims())
                    if (h != s && FrmgFree(h) && h.SimDescription.YoungAdultOrAbove)
                    {
                        sFrmgOne = s; sFrmgTwo = h;
                        s.InteractionQueue.CancelAllInteractions();
                        h.InteractionQueue.CancelAllInteractions();
                        return;
                    }
            }
            throw new McpException("setup: no two idle grown NPCs on one lot");
        }

        static bool FrmgPlaying(InteractionInstance i)
        {
            for (Type t = i.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField("mPlaying", kFrmgAll | BindingFlags.DeclaredOnly);
                if (f != null) return (bool)f.GetValue(i);
            }
            throw new McpException("setup: mPlaying not found");
        }

        // The moment in which two can set out: the second order passes its test while the first Sim is not on the list
        static void FrmgJoin()
        {
            if (sFrmgTwo.InteractionQueue.RunningInteraction != sFrmgWait || !FrmgPlaying(sFrmgWait) || !sFrmgThing.IsActorUsingMe(sFrmgTwo))
                throw new McpException("setup: the first Sim does not play " + (sFrmgTwo.InteractionQueue.HasInteraction(sFrmgWait) ? "yet" : "and has dropped the order") + ", he does " + FrmgDoes(sFrmgTwo) + ", exit reason " + sFrmgTwo.ExitReason + FrspWhy(sFrmgWait, sFrmgTwo));
            if ((sFrmgOne.Position - sFrmgThing.Position).Length() < 6f) throw new McpException("setup: the second Sim stands too near to be caught on the walk");
            while (sFrmgThing.IsActorUsingMe(sFrmgTwo)) sFrmgThing.RemoveFromUseList(sFrmgTwo);
            sFrmgOne.InteractionQueue.CancelAllInteractions();
            FrmgAdd(sFrmgOne, sFrmgOrder = FrmgMake(typeof(Piano), "Play", sFrmgThing, sFrmgOne));
        }

        // A child or teen NPC with a school, at home with a grown NPC
        static void FrmgPupil()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FrmgFree(s) || !(s.SimDescription.Child || s.SimDescription.Teen) || s.School == null || s.LotHome == null) continue;
                foreach (Sim h in s.Household.Sims)
                    if (h != s && FrmgFree(h) && h.SimDescription.YoungAdultOrAbove)
                    {
                        sFrmgOne = s; sFrmgTwo = h;  // wherever they are: both are brought home
                        TstgHold(s, true); TstgHold(h, true);  // in the open and some steps apart: EA needs a free way and room for two
                        TstgPlace(s, s.LotHome);
                        TstgBeside(h, s, 6f);
                        return;
                    }
            }
            throw new McpException("setup: no awake pupil out in the town or at home with a grown NPC of his family");
        }

        // The first object of this type among all products of the game, also those that are not in the shop
        static GameObject FrmgReal(Type t, string part, Vector3 at)
        {
            foreach (object x in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = x as BuildBuyProduct;
                if (p == null || (p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(part) < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!t.IsInstanceOfType(o) || o is KeyBoard) { o.Destroy(); continue; }
                sFrmgMade.Add(o);
                if (o is Piano) return o;  // placed by the caller
                if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(at), false)) throw new McpException("setup: no room for the " + t.Name + " near the test Sim");
                if (Sims3.Gameplay.Controllers.TombRoomManager.IsObjectInAFoggedRoom(o))
                {
                    // EA refuses every order in a fogged room: into the open, and the test Sims with it
                    TstgPlace(o, o.LotCurrent);
                    foreach (Sim s in new Sim[] { sFrmgOne, sFrmgTwo }) if (s != null) { TstgHold(s, false); TstgBeside(s, o, 6f); }
                }
                return o;
            }
            throw new McpException("setup: no " + t.Name + " among the game's products");
        }

        // The trash pile of Oasis Landing (Into the Future): the game does not list it among its products
        static readonly ResourceKey kFrmgPile = new ResourceKey(0x98DE97UL, 0x319E4F1Du, 0xA0000000u);

        // The pile in the world, and the Sim brought to it
        static GameObject FrmgPile(Sim one)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(kFrmgPile) as GameObject;
            if (!(o is FutureTrashPile)) { if (o != null) o.Destroy(); throw new McpException("setup: the game makes no FutureTrashPile (pack missing?)"); }
            sFrmgMade.Add(o);
            FrspPlace(o, one.Position, true);
            FrspStand(one, o.Position);
            return o;
        }

        static InteractionInstance FrmgMake(Type owner, string name, IGameObject target, Sim actor)
        {
            Type t = owner.GetNestedType(name, kFrmgAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kFrmgAll);
            if (f == null) throw new McpException(owner.Name + "+" + name + ".Singleton not found");
            return ((InteractionDefinition)f.GetValue(null)).CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }

        static string FrmgDoes(Sim s) { return s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name; }

        static void FrmgAdd(Sim s, InteractionInstance i) { if (!s.InteractionQueue.Add(i)) throw new McpException("setup: the order was not taken" + FrspWhy(i, s)); }

        static object FrmgRun(Args a, int part)
        {
            RequireLive();
            string sw = kFrmgSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FrmgUndo();
                sFrmgSet = true;
                if (part == 1)
                {
                    sFrmgOne = PlumbBob.SelectedActor;
                    if (sFrmgOne == null || !sFrmgOne.IsHuman) throw new McpException("setup: the active Sim must be a human");
                }
                else if (part == 2) FrmgPupil();
                else { if (part == 3) FrmgPair(); else sFrmgOne = FrmgGrown(null); }
                if (part > 1) { FrmgHold(sFrmgOne); FrmgHold(sFrmgTwo); }
                return r;
            }
            if (op == "undo") { r["undone"] = sFrmgSet; FrmgUndo(); return r; }
            if (!sFrmgSet) throw new McpException(sw + ": run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFrmgFirst + 14) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFrmgBase = (int[])c.Clone(); sFrmgActed = false; FrmgTrigger(part); sFrmgActed = part == 1; return r; }
            if (sFrmgBase == null) throw new McpException(sw + ": run op trigger first");
            if (op == "wait" && part == 2)
            {
                // seen: the result is kept, so a test Sim whom EA takes out of the town afterwards plays no part
                r["done"] = sFrmgSeen != null;
                if (sFrmgSeen == null && (sFrmgOne.HasBeenDestroyed || sFrmgTwo.HasBeenDestroyed))
                    r["failed"] = "setup: EA has taken the " + (sFrmgOne.HasBeenDestroyed ? "pupil" : "helper") + " out of the town before the help began";
                else if (sFrmgSeen == null) r["line"] = "he does " + FrmgDoes(sFrmgOne) + ", helper does " + FrmgDoes(sFrmgTwo) + " " + (sFrmgOne.Position - sFrmgTwo.Position).Length() + " m away";
                return r;
            }
            if (part != 2 || sFrmgSeen == null)
                foreach (Sim s in new Sim[] { sFrmgOne, sFrmgTwo })
                    if (s != null && s.HasBeenDestroyed) throw new McpException("setup: a test Sim has left the town");
            if (op == "join" && part == 3) { FrmgJoin(); return r; }
            if (op == "act") { FrmgAct(part); sFrmgActed = true; return r; }
            if (op != "read") throw new McpException(sw + ": op setup|trigger|wait|join|act|read|undo");
            if (!sFrmgActed) throw new McpException(sw + ": run op act before read");
            bool bad;
            string line = FrmgRead(part, out bad);
            int ws = kFrmgFirst + 3 * part;
            int would = c[ws] - sFrmgBase[ws], fixd = c[ws + 1] - sFrmgBase[ws + 1], err = c[ws + 2] - sFrmgBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool FrmgWay(Sim s)
        {
            Route way = s.CreateRoute();
            return way.PlanToSlot(sFrmgThing, (Slot[])typeof(Piano).GetField("kRoutingSlots", kFrmgAll).GetValue(null)).Succeeded();
        }

        // SIMULATED: the two lines at the end of EA's FutureTrashPile.Rummage.Run, one after the other as there: EndCommodityUpdates(finished), then
        // the roll. The order counts as the Sim's running one just for them; nobody walks, waits or gets an object.
        static bool FrmgRoll(Sim one, InteractionInstance rummage, bool finished)
        {
            one.InteractionQueue.PushRunningInteraction(rummage);
            try
            {
                rummage.EndCommodityUpdates(finished);
                return one.IsSelectable && RandomUtil.RandomChance(FutureTrashPile.ChanceOfObject);
            }
            finally { one.InteractionQueue.PopRunningInteraction(rummage); }
        }

        static void FrmgTrigger(int part)
        {
            Sim one = sFrmgOne;
            if (part == 0)
            {
                sFrmgThing = FrmgReal(typeof(TrashcanOutside).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.RecycleBinOutdoor"), "recycl", one.Position);
                ((IOutdoorAcceptsGarbage)sFrmgThing).HasBeenRummagedByPlayer = true;  // as EA's order sets it
            }
            else if (part == 1)
            {
                GameObject pile = GlobalFunctions.CreateObjectOutOfWorld(kFrmgPile) as GameObject;
                if (!(pile is FutureTrashPile)) { if (pile != null) pile.Destroy(); throw new McpException("setup: the game makes no FutureTrashPile (pack missing?)"); }
                sFrmgMade.Add(pile);
                FieldInfo f = FrmgChanceField();
                sFrmgChance = (int)f.GetValue(null);
                f.SetValue(null, 100);  // EA's roll hits for certain, so one try is enough
                InteractionInstance rummage = FrmgMake(typeof(FutureTrashPile), "Rummage", pile, one);
                sFrmgFull = FrmgRoll(one, rummage, true);
                if (!sFrmgFull) throw new McpException("control: a finished rummage finds nothing");
                sFrmgFound = FrmgRoll(one, rummage, false);
            }
            else if (part == 2)
            {
                // EA sends somebody at home to the mailbox by a clock of its own, with an order the player cannot cancel: homework ordered now would wait behind it
                foreach (Sim s in new Sim[] { one, sFrmgTwo })
                    if (s.CurrentInteraction != null || s.InteractionQueue.Count > 0)
                    {
                        string does = FrmgDoes(s);
                        s.InteractionQueue.CancelAllInteractions();
                        if (s.CurrentInteraction != null) s.SetObjectToReset();
                        throw new McpException("setup: a test Sim still does something else (" + does + ")");
                    }
                sFrmgWork = one.School.OwnersHomework;
                if (sFrmgWork == null)
                {
                    sFrmgWork = GlobalFunctions.CreateObjectOutOfWorld("Homework") as Homework;
                    sFrmgWork.OwningSimDescription = one.SimDescription;
                    one.School.OwnersHomework = sFrmgWork;
                    if (!one.Inventory.TryToAddTemporary(sFrmgWork)) throw new McpException("setup: the homework does not fit into the pocket");
                    sFrmgMade.Add(sFrmgWork);
                }
                sFrmgDone = sFrmgWork.PercentComplete;
                sFrmgWork.PercentComplete = 0f;
                sFrmgOrder = FrmgMake(typeof(Homework), "GetHelpWithHomework", sFrmgWork, one);
                sFrmgWait = FrmgMake(typeof(Homework), "GetHelpWithHomework", sFrmgWork, one);
                ((Homework.GetHelpWithHomework)sFrmgOrder).SetHelper(sFrmgTwo);
                ((Homework.GetHelpWithHomework)sFrmgWait).SetHelper(sFrmgTwo);
                FrmgAdd(one, sFrmgOrder);
                FrmgAdd(one, sFrmgWait);
                sFrmgSeen = null;
                Simulator.AddObject(new OneShotFunctionTask(FrmgHelpWatch));
            }
            else if (part == 3)
            {
                sFrmgThing = FrmgReal(typeof(Piano), "piano", one.Position);
                // in the open: EA refuses every order in a fogged room
                Lot lot = one.LotCurrent != null && !one.LotCurrent.IsWorldLot ? one.LotCurrent : one.LotHome;
                TstgHold(one, false); TstgHold(sFrmgTwo, false);
                // a place where EA's own route planner brings both to the stool: a free place is not always one
                bool ways = false;
                for (int n = 0; n < kTstgTries && !ways; n++)
                {
                    if (n == 0) TstgPlace(sFrmgThing, lot); else if (!TstgTry(sFrmgThing, lot.GetRandomPosition(false, true), lot, float.MaxValue)) continue;
                    try { TstgBeside(sFrmgTwo, sFrmgThing, 6f); TstgBeside(one, sFrmgThing, 6f); } catch (McpException) { continue; }
                    // the second one far enough away to be caught on the walk
                    for (int k = 0; k < kTstgTries && (one.Position - sFrmgThing.Position).Length() < 9f; k++) TstgTry(one, lot.GetRandomPosition(false, true), lot, float.MaxValue);
                    ways = FrmgWay(sFrmgTwo) && FrmgWay(one);
                }
                if (!ways) throw new McpException("setup: no place on the test lot where both Sims have a way to the piano");
                one.SkillManager.AddElement(((Piano)sFrmgThing).SkillName);
                sFrmgTwo.SkillManager.AddElement(((Piano)sFrmgThing).SkillName);
                FrmgAdd(sFrmgTwo, sFrmgWait = FrmgMake(typeof(Piano), "Play", sFrmgThing, sFrmgTwo));
            }
            else
            {
                sFrmgThing = FrmgPile(one);
                foreach (InsectJig j in Sims3.Gameplay.Queries.GetObjects<InsectJig>()) sFrmgInsects.Add(j);
                sFrmgJar = Terrarium.Create(NaniteData.UncommonNanites[0]) as NaniteTerrarium;
                if (sFrmgJar == null) throw new McpException("setup: no nanite terrarium");
                sFrmgMade.Add(sFrmgJar);
                if (!one.Inventory.TryToAddTemporary(sFrmgJar) || !one.Inventory.Contains(sFrmgJar)) throw new McpException("setup: the terrarium does not fit into the pocket");
                sFrmgOrder = FrmgMake(typeof(FutureTrashPile), "CleanWithNanites", sFrmgThing, one);
                sFrmgOrder.SelectedObjects = new List<object>(new object[] { sFrmgJar });
                FrmgAdd(one, sFrmgOrder);
            }
        }

        // The waiting order is taken away in the first moment in which EA's running order has its meeting place and the homework in use, as a
        // click then does it, and looked at once: how long the help lasts plays no part.
        static string sFrmgSeen;
        static bool sFrmgSpoilt;
        static void FrmgHelpWatch()
        {
            InteractionInstance order = sFrmgOrder, wait = sFrmgWait;
            Sim one = sFrmgOne;
            Homework work = sFrmgWork;
            DateAndTime start = SimClock.CurrentTime();
            while (sFrmgOrder == order && !one.HasBeenDestroyed && SimClock.ElapsedTime(TimeUnit.Hours, start) < 2f)  // our number
            {
                if (one.InteractionQueue.RunningInteraction == order && work.HomeworkTwoPersonJig != null && work.IsActorUsingMe(one) && one.InteractionQueue.HasInteraction(wait))
                {
                    one.InteractionQueue.CancelInteraction(wait.Id);
                    if (one.InteractionQueue.HasInteraction(wait)) return;
                    bool jig = work.HomeworkTwoPersonJig != null, use = work.IsActorUsingMe(one);
                    sFrmgSpoilt = !jig || !use;
                    sFrmgSeen = "waiting order taken away: running help disturbed " + sFrmgSpoilt + " (meeting place there " + jig + ", homework in use by him " + use + ")";
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        static void FrmgAct(int part)
        {
            Sim one = sFrmgOne;
            if (part == 2)
            {
                if (sFrmgSeen == null)
                    throw new McpException("setup: the help has not begun, he does " + FrmgDoes(one) + ", exit reason " + one.ExitReason + ", homework gone " + sFrmgWork.HasBeenDestroyed + ", helper does " + FrmgDoes(sFrmgTwo) + " " + (one.Position - sFrmgTwo.Position).Length() + " m away");
                return;
            }
            if (part == 0)
            {
                // the clock goes to 0:00, then the alarm runs by itself
                for (int n = 0; n < 24 && (n == 0 || SimClock.Hours24 != 0); n++) SimClock.AddOneHour();
                return;
            }
            if (part == 1 || part == 4) return;
            if (one.InteractionQueue.RunningInteraction != sFrmgOrder) throw new McpException("setup: his order does not run, he does " + FrmgDoes(one));
            if (FrmgPlaying(sFrmgOrder) || !sFrmgThing.IsActorUsingMe(one)) throw new McpException("setup: he is not on the walk");
            sFrmgThing.AddToUseList(sFrmgTwo);  // both on the list now; then the walk of one is broken off
            one.InteractionQueue.CancelInteraction(sFrmgOrder.Id);
        }

        static string FrmgRead(int part, out bool bad)
        {
            Sim one = sFrmgOne;
            if (part == 0)
            {
                bad = ((IOutdoorAcceptsGarbage)sFrmgThing).HasBeenRummagedByPlayer;
                return "the next day the recycling bin still counts as rummaged " + bad;
            }
            if (part == 2)
            {
                if (sFrmgSeen == null) throw new McpException("setup: op act has not run");
                bad = sFrmgSpoilt;
                return sFrmgSeen;
            }
            if (part == 1)
            {
                bad = sFrmgFound;
                return "rummage broken off: found something " + bad + " (after a finished one " + sFrmgFull + ")";
            }
            if (one.InteractionQueue.HasInteraction(sFrmgOrder)) throw new McpException("setup: the order is still on the list, he does " + FrmgDoes(one));
            if (part == 3)
            {
                if (sFrmgTwo.InteractionQueue.RunningInteraction != sFrmgWait || !FrmgPlaying(sFrmgWait)) throw new McpException("setup: the first Sim has stopped playing, he does " + FrmgDoes(sFrmgTwo));
                bad = !sFrmgThing.InUse;
                return "walk of one Sim failed: the piano counts as free while the other one plays " + bad + " (he himself on it " + sFrmgThing.IsActorUsingMe(one) + ")";
            }
            if (!sFrmgThing.HasBeenDestroyed) throw new McpException("setup: the trash pile has not been cleaned");
            bad = !sFrmgJar.HasBeenDestroyed;
            return "nanites used: empty terrarium left in the game " + bad;
        }

        static void FrmgUndo()
        {
            TstgBack();
            if (sFrmgChance >= 0) FrmgChanceField().SetValue(null, sFrmgChance);
            foreach (Sim s in new Sim[] { sFrmgOne, sFrmgTwo })
                if (s != null && !s.HasBeenDestroyed)
                {
                    if (sFrmgOrder != null || sFrmgWait != null) s.InteractionQueue.CancelAllInteractions();
                    if (sFrmgThing != null && !sFrmgThing.HasBeenDestroyed) while (sFrmgThing.IsActorUsingMe(s)) sFrmgThing.RemoveFromUseList(s);
                }
            if (sFrmgJar != null)
                foreach (InsectJig j in Sims3.Gameplay.Queries.GetObjects<InsectJig>())  // the nanite EA put where the pile was
                    if (!sFrmgInsects.Contains(j) && (j.Position - sFrmgThing.Position).Length() < 2f) j.Destroy();
            if (sFrmgWork != null && !sFrmgWork.HasBeenDestroyed) sFrmgWork.PercentComplete = sFrmgDone;
            foreach (Sim s in sFrmgHeld) if (s != null && !s.HasBeenDestroyed) s.Autonomy.DecrementAutonomyDisabled();
            sFrmgHeld.Clear();
            FrspBack();
            foreach (GameObject o in sFrmgMade)
                if (o != null && !o.HasBeenDestroyed)
                {
                    if (o == sFrmgWork && sFrmgOne != null && sFrmgOne.School != null && sFrmgOne.School.OwnersHomework == sFrmgWork) sFrmgOne.School.OwnersHomework = null;
                    o.Destroy();
                }
            sFrmgMade.Clear(); sFrmgInsects.Clear();
            sFrmgOne = sFrmgTwo = null;
            sFrmgThing = null; sFrmgJar = null; sFrmgWork = null; sFrmgOrder = sFrmgWait = null; sFrmgBase = null; sFrmgFull = sFrmgFound = false;
            sFrmgChance = -1;
            sFrmgSet = sFrmgActed = false;
        }
    }
}
