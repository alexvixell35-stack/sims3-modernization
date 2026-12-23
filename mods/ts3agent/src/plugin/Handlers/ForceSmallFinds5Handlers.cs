using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.SimIFace;
using Sims3.UI.Hud;
using System.Collections.Generic;
using System.Collections;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12337, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSmallFinds5()
        {
            Dispatcher.Register("robotclapend_force", SfvfClap);
            Dispatcher.Register("devicedoorstep_force", SfvfDoor);
            Dispatcher.Register("sciencefairprize_force", SfvfPrize);
        }

        const BindingFlags kSfvfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SfvfCond();
        delegate bool SfvfWant(Sim s);
        delegate void SfvfBack();
        static IEnumerator<string> sSfvfRun;
        static string sSfvfSwitch, sSfvfState, sSfvfError, sSfvfWhat;
        static bool sSfvfDone, sSfvfBug, sSfvfGood;
        static int[] sSfvfBase;
        static int sSfvfWould, sSfvfFixed;
        static readonly List<SfvfBack> sSfvfBack = new List<SfvfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSfvfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SfvfClap(Args a)
        {
            RequireLive();
            return SfvfOp(a, "robotclapend");
        }

        static object SfvfDoor(Args a)
        {
            RequireLive();
            return SfvfOp(a, "devicedoorstep");
        }

        static object SfvfPrize(Args a)
        {
            RequireLive();
            return SfvfOp(a, "sciencefairprize");
        }

        static object SfvfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SfvfUndo(); return r; }
            if (op == "start")
            {
                SfvfUndo();
                sSfvfSwitch = sw;
                sSfvfRun = SfvfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSfvfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSfvfRun != null)
                {
                    try
                    {
                        if (sSfvfRun.MoveNext()) sSfvfState = sSfvfRun.Current;
                        else { sSfvfRun = null; sSfvfDone = true; sSfvfState = "done"; }
                    }
                    catch (Exception e) { sSfvfRun = null; sSfvfError = sSfvfState + ": " + e.Message; }
                }
                r["done"] = sSfvfDone; r["state"] = sSfvfState;
                if (sSfvfError != null) r["error"] = sSfvfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSfvfDone) throw new McpException(sw + "_force: the run is not finished: " + (sSfvfError ?? sSfvfState));
            string verdict = sSfvfBug && !sSfvfGood && sSfvfWould > 0 && sSfvfFixed == 0 ? "BROKEN" : sSfvfGood && !sSfvfBug && sSfvfFixed > 0 && sSfvfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSfvfWhat + "; controls ok; would " + sSfvfWould + ", fixed " + sSfvfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SfvfRunOf(string sw)
        {
            switch (sw)
            {
                case "robotclapend": return SfvfClapRun();
                case "devicedoorstep": return SfvfDoorRun();
                default: return SfvfPrizeRun();
            }
        }

        static int SfvfUndo()
        {
            int n = sSfvfBack.Count;
            sSfvfRun = null; sSfvfSwitch = null; sSfvfState = null; sSfvfError = null; sSfvfWhat = null; sSfvfBase = null;
            sSfvfDone = sSfvfBug = sSfvfGood = false; sSfvfWould = sSfvfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSfvfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("small finds 5 undo: " + e.Message); }
            sSfvfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] SfvfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117509) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SfvfMark() { sSfvfBase = (int[])SfvfCounters().Clone(); }

        static int SfvfMoved(int which)
        {
            string sw = sSfvfSwitch;
            int slot = (sw == "robotclapend" ? 117501 : sw == "devicedoorstep" ? 117504 : 117507) + which;
            return SfvfCounters()[slot] - sSfvfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SfvfTake()
        {
            sSfvfWould = SfvfMoved(0); sSfvfFixed = SfvfMoved(1);
            if (SfvfMoved(2) != 0) throw new McpException("errors counted: " + SfvfMoved(2));
        }

        static void SfvfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SfvfMoved(0) != 0 || SfvfMoved(1) != 0 || SfvfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SfvfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object SfvfGet(object o, Type t, string f) { return t.GetField(f, kSfvfAll).GetValue(o); }

        static IEnumerable<string> SfvfUntil(string what, float minutes, SfvfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance SfvfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("setup: the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SfvfPick(SfvfWant want)
        {
            if (sSfvfPicked.Count == 0) sSfvfBack.Add(delegate { sSfvfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSfvfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSfvfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSfvfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("setup: no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void SfvfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("setup: no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void SfvfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // An order of EA's that tells how it ended: true = done, false = not done, null = still going.
        sealed class SfvfEnd { public InteractionInstance Order; public bool? Done; }

        static SfvfEnd SfvfTold(InteractionDefinition def, GameObject target, Sim s)
        {
            SfvfEnd e = new SfvfEnd();
            e.Order = def.CreateInstanceWithCallbacks(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, null, delegate { e.Done = true; }, delegate { e.Done = false; });
            if (e.Order == null || !s.InteractionQueue.Add(e.Order)) throw new McpException("setup: the queue refused EA's order");
            return e;
        }

        static string SfvfSay(bool? done) { return done == null ? "still going" : done.Value ? "done" : "not done"; }

        static GameObject SfvfMailbox(Sim s)
        {
            GameObject box = s.LotHome.FindMailbox();
            if (box == null) throw new McpException("setup: no mailbox at the resident's home");
            return box;
        }

        // ---- robotclapend --------------------------------------------------------------------------------------------------

        static Sim SfvfBot(Sim owner)
        {
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null || !d.IsEP11Bot) throw new McpException("setup: EA made no Plumbot (Into the Future not installed?)");
            owner.Household.Add(d);
            sSfvfBack.Add(delegate { if (d.IsValidDescription) { if (d.Household != null) d.Household.Remove(d); d.Dispose(); } });
            Sim b = Genetics.InstantiateRobotAndGrantPhone(d, owner.Position);
            if (b == null) throw new McpException("setup: the bot was not placed");
            b.Autonomy.IncrementAutonomyDisabled();
            return b;
        }

        static IEnumerable<string> SfvfClapRun()
        {
            Sim s = SfvfPick(delegate (Sim x) { return x.LotHome.FindMailbox() != null; });
            SfvfStand(s, SfvfMailbox(s), 5f);
            Sim bot = SfvfBot(s);
            SfvfStand(bot, s, 3f);
            foreach (string w in SfvfRest("the Plumbot arrives", 3)) yield return w;

            // control: a whole dance, ended by EA's own word to the watcher
            SfvfMark();
            SfvfOrder(Sim.RobotDance.Singleton, s, bot);
            foreach (string w in SfvfUntil("the Plumbot dances, the Sim watches", 60f, delegate { return bot.CurrentInteraction is Sim.RobotDance && s.CurrentInteraction is Sim.WatchRobotDance; })) yield return w;
            foreach (string w in SfvfRest("the Sim watches", 4)) yield return w;
            bot.AddExitReason(ExitReason.Finished);  // as EA's dance does it after 30 minutes
            foreach (string w in SfvfUntil("EA ends the dance and the watching", 20f, delegate { return !(bot.CurrentInteraction is Sim.RobotDance) && !(s.CurrentInteraction is Sim.WatchRobotDance); })) yield return w;
            SfvfControl("EA's end of a dance", true);

            // the case: the watching starts when the dance is over
            SfvfMark();
            SfvfEnd late = SfvfTold(Sim.WatchRobotDance.Singleton, bot, s);
            DateAndTime t = SimClock.CurrentTime();
            foreach (string w in SfvfUntil("the Sim watches a Plumbot that does not dance", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, t) >= 10f; })) yield return w;
            bool? lateDone = late.Done;
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfvfUntil("the Sim is free again", 30f, delegate { return late.Done != null; })) yield return w;

            // the second case: the dance breaks off without EA's word to the watcher
            SfvfOrder(Sim.RobotDance.Singleton, s, bot);
            foreach (string w in SfvfUntil("the Plumbot dances again", 60f, delegate { return bot.CurrentInteraction is Sim.RobotDance && s.CurrentInteraction is Sim.WatchRobotDance; })) yield return w;
            s.InteractionQueue.CancelAllInteractions();  // EA's watch order makes room for one that tells its end
            SfvfEnd broken = SfvfTold(Sim.WatchRobotDance.Singleton, bot, s);
            foreach (string w in SfvfUntil("the Sim watches the second dance", 30f, delegate { return s.CurrentInteraction == broken.Order; })) yield return w;
            foreach (string w in SfvfRest("the Sim watches the second dance", 3)) yield return w;
            if (!(bot.CurrentInteraction is Sim.RobotDance) || broken.Done != null) throw new McpException("setup: the second dance ended early");
            bot.SetObjectToReset();
            t = SimClock.CurrentTime();
            foreach (string w in SfvfUntil("the dance was broken off", 60f, delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, t) >= 10f; })) yield return w;
            bool? brokenDone = broken.Done;
            SfvfTake();
            s.InteractionQueue.CancelAllInteractions();
            sSfvfBug = lateDone == null && brokenDone == null;
            sSfvfGood = lateDone == false && brokenDone == true;
            sSfvfWhat = "10 minutes after the Sim came too late for the dance: " + SfvfSay(lateDone) + "; 10 minutes after a dance he saw was broken off: " + SfvfSay(brokenDone);
        }

        // ---- devicedoorstep ------------------------------------------------------------------------------------------------

        static GameObject SfvfMake(ulong instance, Type wanted)
        {
            // EA's objects of Into the Future, by the keys in its package
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1Du, 0xA0000000u)) as GameObject;
            if (o == null || !wanted.IsInstanceOfType(o))
            {
                SfvfDestroy(o);
                throw new McpException("setup: the game makes no " + wanted.Name + " (Into the Future not installed?)");
            }
            sSfvfBack.Add(delegate { SfvfDestroy(o); });
            return o;
        }

        static GameObject SfvfKey(Sim s)
        {
            GameObject key = SfvfMake(0x98DF98ul, typeof(MysteriousKey));
            if (!s.Inventory.TryToAddTemporary(key) || !s.Inventory.Contains(key)) throw new McpException("setup: the resident does not get the key");
            return key;
        }

        static IEnumerable<string> SfvfDoorRun()
        {
            Type order = typeof(MysteriousDeviceDoor).GetNestedType("InsertMysteriousKey", kSfvfAll);
            InteractionDefinition def = (InteractionDefinition)SfvfGet(null, order, "Singleton");
            Sim s = SfvfPick(delegate (Sim x) { return x.LotHome.FindMailbox() != null; });
            GameObject box = SfvfMailbox(s);
            MysteriousDeviceDoor door = (MysteriousDeviceDoor)SfvfMake(0x98DF97ul, typeof(MysteriousDeviceDoor));
            Vector3 p = box.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(door, ref p, ref fwd)) throw new McpException("setup: no free place for the device");
            door.SetPosition(p);
            door.SetForward(fwd);
            door.AddToWorld();
            foreach (string w in SfvfRest("the device stands", 2)) yield return w;
            SfvfStand(s, door, 5f);
            GameObject key = SfvfKey(s);

            // control: cancelled on the way, before the key is used
            SfvfMark();
            SfvfEnd early = SfvfTold(def, door, s);
            foreach (string w in SfvfUntil("the Sim sets out for the device", 30f, delegate { return early.Done != null || s.CurrentInteraction == early.Order; })) yield return w;
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfvfUntil("the cancelled order ends", 60f, delegate { return early.Done != null; })) yield return w;
            if (!s.Inventory.Contains(key)) throw new McpException("setup: the first order was cancelled too late, the key is used");
            SfvfControl("cancelled before the key is used: " + SfvfSay(early.Done), early.Done == false && door.IsLocked);

            // the case: cancelled while the device opens
            SfvfMark();
            SfvfEnd late = SfvfTold(def, door, s);
            foreach (string w in SfvfUntil("the Sim uses the key", 60f, delegate { return late.Done != null || !s.Inventory.Contains(key); })) yield return w;
            if (late.Done != null) throw new McpException("setup: the Sim did not get to the device");
            while (late.Done == null)
            {
                if (s.CurrentInteraction == late.Order) s.AddExitReason(ExitReason.UserCanceled);  // the player's cancel, again and again until the order ends
                yield return "cancelled while the device opens";
            }
            SfvfTake();
            bool opened = (bool)SfvfGet(late.Order, order, "mOpenedDoor");
            if (!opened || !key.HasBeenDestroyed) throw new McpException("setup: the device did not open");
            sSfvfBug = late.Done == false;
            sSfvfGood = late.Done == true;
            sSfvfWhat = "the key is gone and the device was opened, the player cancelled meanwhile: the order counts as " + SfvfSay(late.Done);
        }

        // ---- sciencefairprize ----------------------------------------------------------------------------------------------

        // A copy of EA's task ends for this Sim, by EA's own method. Returns what the family got.
        static int SfvfFair(Opportunity row, Sim s, float chance)
        {
            row.SharedData.mCompletionWinChance = chance;
            Opportunity task = row.Clone();
            task.Actor = s;
            int before = s.Household.FamilyFunds;
            OpportunityNames next;
            task.OnCompletion(out next);
            return s.Household.FamilyFunds - before;
        }

        static IEnumerable<string> SfvfPrizeRun()
        {
            Opportunity row = OpportunityManager.GetStaticOpportunity(OpportunityNames.ScienceCareer_AttendScienceCompetition), other = OpportunityManager.GetStaticOpportunity(OpportunityNames.ScienceCareer_FixIt);
            if (row == null || other == null) throw new McpException("setup: the science tasks are not loaded");
            ArrayList wins = row.SharedData.mWinRewardsList;
            int borrowed = 0;
            foreach (RewardInfo r in other.SharedData.mWinRewardsList) if (r.mType == RewardType.Money) borrowed = r.mAmount;
            if (borrowed <= 0 || wins == null) throw new McpException("setup: the other science task pays no money, or the fair has no rewards");
            foreach (RewardInfo r in wins) if (r.mType == RewardType.Money) throw new McpException("setup: a mod already pays money for the Science Fair");
            Sim s = SfvfPick(delegate (Sim x) { return x.Occupation != null && !x.HasTrait(TraitNames.Opportunistic) && !x.BuffManager.HasElement(BuffNames.HerbBasil); });
            float chance = row.SharedData.mCompletionWinChance;
            Household home = s.Household;
            int funds = home.FamilyFunds;
            sSfvfBack.Add(delegate { row.SharedData.mCompletionWinChance = chance; home.SetFamilyFunds(funds); });

            SfvfMark();
            int lost = SfvfFair(row, s, -10000f);
            SfvfControl("the fair is lost: +" + lost, lost == 0);
            yield return "the fair is lost";

            RewardInfo mod = new RewardInfo();
            mod.mType = RewardType.Money;
            mod.mAmount = 7;
            wins.Add(mod);
            int paid;
            try { paid = SfvfFair(row, s, 100f); }
            finally { wins.Remove(mod); }
            SfvfControl("a mod pays 7 for the fair: +" + paid, paid == 7);
            yield return "the fair is won, a mod pays";

            SfvfMark();
            int won = SfvfFair(row, s, 100f);
            SfvfTake();
            sSfvfBug = won == 0;
            sSfvfGood = won == borrowed;
            sSfvfWhat = "the fair is won: +" + won + " (the other science task pays " + borrowed + ")";
        }
    }
}
