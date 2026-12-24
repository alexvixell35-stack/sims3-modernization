using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12254 (one agent step per switch; ops setup|trigger|end (tutorwait)|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // tutorwait plays EA's own orders with two pairs of NPCs. broomtipgone: a real order to watch with the active Sim; the arena and its jar
    // are made for the test, its rider is only entered as the performer, and the money is given back.
    public static partial class Handlers
    {
        static void RegisterForceTutorBroom()
        {
            Dispatcher.Register("tutorwait_force", delegate (Args a) { return FtubRun(a, 0); });
            Dispatcher.Register("broomtipgone_force", delegate (Args a) { return FtubRun(a, 1); });
        }

        static readonly string[] kFtubSwitch = { "tutorwait", "broomtipgone" };
        static readonly int[] kFtubWould = { 115310, 115313 };
        const BindingFlags kFtubAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFtubBase;
        static bool sFtubSet;
        static readonly Sim[] sFtubSims = new Sim[4];        // tutor, pupil, tutor, pupil
        static readonly TutorObject[] sFtubT = new TutorObject[2];
        static readonly List<GameObject> sFtubMade = new List<GameObject>();
        static InteractionInstance sFtubBusy, sFtubWatch;     // the second pupil's own order; the order to watch
        static MagicBroomArena sFtubArena;
        static Sim sFtubRider;
        static object sFtubChance;
        static int sFtubFunds;
        static bool sFtubEnded, sFtubLeft, sFtubMoney;
        static readonly FieldInfo sFtubPerf = typeof(MagicBroomArena).GetField("mCurrentPerformer", kFtubAll), sFtubPct = typeof(MagicBroomArena).GetField("kTipPercent", kFtubAll);

        // An idle human NPC on a lot, not one of these; his actions are cancelled. A pupil has a school.
        static Sim FtubPick(bool pupil, params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || Array.IndexOf(not, s) >= 0 || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.IsSleeping || s.Household == null || s.Parent != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                SimDescription d = s.SimDescription;
                if (d.IsPregnant || d.IsGhost || d.IsRobot || d.IsMummy || d.IsImaginaryFriend || s.Service != null || d.AssignedRole != null) continue;
                if (pupil ? !(d.ChildOrAbove && d.TeenOrBelow && s.School != null) : !d.YoungAdultOrAbove || d.Elder) continue;
                s.InteractionQueue.CancelAllInteractions();
                return s;
            }
            throw new McpException("no idle " + (pupil ? "child or teen of a school" : "adult") + " NPC on a lot (setup failure)");
        }

        static void FtubNear(GameObject o, Sim s)
        {
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(s.Position), false)) throw new McpException("no room near " + s.GetType().Name + " (setup failure)");
        }

        static InteractionInstance FtubLesson(int pair)
        {
            foreach (InteractionInstance i in sFtubSims[pair * 2 + 1].InteractionQueue.InteractionList) if (i != null && i.Target == sFtubT[pair]) return i;
            return null;
        }

        static bool FtubTutors(int pair) { InteractionInstance i = sFtubSims[pair * 2].CurrentInteraction; return i != null && i.Target == sFtubT[pair]; }

        static bool FtubRealTutor(int pair) { return FtubTutors(pair) && FtubLesson(pair) != null && sFtubSims[pair * 2].SynchronizationLevel == Sim.SyncLevel.Routed; }

        // Each pair by itself, in the tick in which its tutor waits: the first pupil's lesson is taken out of the queue, the second tutor's order is
        // cancelled, both as a player does it. Seconds later a tutor may have given up by himself, and that already breaks off what his pupil does.
        // What it is five sim-minutes after that is noted here (EA looks once a minute). Read later, a need may have driven the tutor off.
        static bool sFtubWaits, sFtubCut, sFtubLesson;
        static readonly bool[] sFtubDid = new bool[2], sFtubNoted = new bool[2];
        static string sFtubSeen, sFtubWhy, sFtubLost = "", sFtubTutor = "";

        // The pupil's present order and the tutor's order to tutor, as after EA's social.
        static void FtubGive(int k)
        {
            Sim tutor = sFtubSims[k * 2], pupil = sFtubSims[k * 2 + 1];
            if (tutor.HasBeenDestroyed || pupil.HasBeenDestroyed) throw new McpException("a test Sim has left the town (setup failure)");
            tutor.InteractionQueue.CancelAllInteractions();
            if ((tutor.Position - pupil.Position).Length() > 10f) FtubNear(tutor, pupil);  // our number
            if (k == 0 || sFtubBusy == null || !pupil.InteractionQueue.HasInteraction(sFtubBusy))
            {
                InteractionInstance w = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(tutor, pupil, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (!pupil.InteractionQueue.Add(w)) throw new McpException("the pupil does not take the waiting order (setup failure)");
                if (k == 1) sFtubBusy = w;
            }
            if (sFtubT[k] != null) sFtubMade.Add(sFtubT[k]);
            sFtubT[k] = null;
            TutorObject.OnTutorSim(tutor, pupil, null, null, null);
            foreach (InteractionInstance i in tutor.InteractionQueue.InteractionList) if (i != null && i.Target is TutorObject) sFtubT[k] = (TutorObject)i.Target;
            if (sFtubT[k] == null) throw new McpException("the tutor does not take the order (setup failure)");
        }

        // An order that is gone before the tutor waits (the setup's reset of a Sim can come late and empties his queue) is given again, three times at most.
        static void FtubAgain(int[] given, DateAndTime[] when)
        {
            for (int k = 0; k < 2; k++)
            {
                if (sFtubDid[k] || given[k] >= 3 || SimClock.ElapsedTime(TimeUnit.Minutes, when[k]) < 2f) continue;
                bool there = false;
                foreach (InteractionInstance i in sFtubSims[k * 2].InteractionQueue.InteractionList) if (i != null && i.Target == sFtubT[k]) there = true;
                if (there && (k == 0 || sFtubSims[3].InteractionQueue.HasInteraction(sFtubBusy))) continue;
                given[k]++; when[k] = SimClock.CurrentTime();
                sFtubLost = sFtubTutor = "";
                try { FtubGive(k); } catch (McpException e) { sFtubTutor = "pair " + (k + 1) + " again: " + e.Message + "; "; }
            }
        }

        static void FtubPairs()
        {
            int[] given = new int[2];
            DateAndTime[] when = { SimClock.CurrentTime(), SimClock.CurrentTime() };
            Sim tutor = sFtubSims[0];
            DateAndTime start = SimClock.CurrentTime();
            DateAndTime[] at = new DateAndTime[2];
            string first = "";
            bool busy = false;  // the second pupil has begun the test's order
            while (sFtubSet && sFtubSims[0] == tutor && !(sFtubNoted[0] && sFtubNoted[1]) && SimClock.ElapsedTime(TimeUnit.Hours, start) < 4f)  // our number
            {
                Sim pupil = sFtubSims[3];
                int had = given[1];
                FtubAgain(given, when);
                if (given[1] != had) busy = false;
                if (!sFtubDid[1] && sFtubTutor == "" && busy && !FtubTutors(1))
                    sFtubTutor = "second tutor's order ended after " + SimClock.ElapsedTime(TimeUnit.Minutes, start) + " sim-min, exit reason " + sFtubSims[2].ExitReason + ", " + (sFtubSims[2].Position - pupil.Position).Length() + " m from his pupil; ";
                busy |= pupil.CurrentInteraction == sFtubBusy;
                if (busy && !sFtubDid[1] && sFtubLost == "" && pupil.CurrentInteraction != sFtubBusy)
                    sFtubLost = "second pupil lost the test's order after " + SimClock.ElapsedTime(TimeUnit.Minutes, start) + " sim-min, exit reason " + pupil.ExitReason + ", second tutor there " + FtubTutors(1) + ", ";
                // looked at from the tick on in which the tutor has gone: EA's pupil begins the lesson nobody gives at once and has done with it before the five minutes are over
                if (sFtubDid[1] && !FtubTutors(1)) sFtubLesson |= FtubLesson(1) != null;
                for (int k = 0; k < 2; k++)
                {
                    if (!sFtubDid[k] && FtubRealTutor(k) && (k == 0 || pupil.CurrentInteraction == sFtubBusy))
                    {
                        sFtubDid[k] = true; at[k] = SimClock.CurrentTime();
                        if (k == 0) sFtubSims[1].InteractionQueue.CancelInteraction(FtubLesson(0).Id, ExitReason.UserCanceled);
                        else sFtubSims[2].InteractionQueue.CancelInteraction(sFtubSims[2].CurrentInteraction.Id, ExitReason.UserCanceled);
                    }
                    else if (sFtubDid[k] && !sFtubNoted[k])
                    {
                        if (k == 0 && first == "" && tutor.ExitReason != ExitReason.None) first = tutor.ExitReason + " after " + SimClock.ElapsedTime(TimeUnit.Minutes, at[0]) + " sim-min";
                        if (SimClock.ElapsedTime(TimeUnit.Minutes, at[k]) < 5f) continue;
                        if (k == 0) sFtubWaits = FtubTutors(0);
                        else sFtubCut = pupil.CurrentInteraction != sFtubBusy;
                        sFtubNoted[k] = true;
                    }
                }
                Simulator.Sleep(0u);
            }
            if (sFtubSims[0] != tutor || !(sFtubNoted[0] && sFtubNoted[1])) return;
            sFtubSeen = "first tutor's exit reason " + (first == "" ? "none" : first) + ", second pupil does " + (sFtubSims[3].CurrentInteraction == null ? "nothing" : sFtubSims[3].CurrentInteraction.GetType().Name);
        }

        static void FtubEnd(Dictionary<string, object> r)
        {
            if (!(sFtubDid[0] && sFtubDid[1]))
                throw new McpException("setup: the two tutors have not both waited yet (done " + sFtubDid[0] + " and " + sFtubDid[1] + "; " + sFtubLost + sFtubTutor + "tutors wait " + FtubRealTutor(0) + " and " + FtubRealTutor(1) + ", second pupil busy with the test's order "
                    + (sFtubSims[3].CurrentInteraction == sFtubBusy) + ")");
            r["ready"] = true;
            sFtubEnded = true;
        }

        // Every tick until the spectator is on his way to the jar: then the rider is gone. At most three sim-hours.
        static void FtubLeave()
        {
            MagicBroomArena arena = sFtubArena;
            InteractionInstance w = sFtubWatch;
            FieldInfo seen = w.GetType().GetField("mLastStuntTime", kFtubAll);
            DateAndTime start = SimClock.CurrentTime();
            bool began = false;
            sFtubWhy = "his order never began";
            while (sFtubWatch == w && SimClock.ElapsedTime(TimeUnit.Hours, start) < 3f)
            {
                Sim s = w.InstanceActor;
                if (s != null && s.CurrentInteraction == w) { began = true; sFtubWhy = "he watches, stunt seen " + ((float)seen.GetValue(w) == 1f); }
                else if (began) { sFtubWhy += ", then his order ended with " + (s == null ? "no Sim" : s.ExitReason.ToString()); return; }
                if (s != null && s.CurrentInteraction == w && (float)seen.GetValue(w) == 1f && s.IsRouting)
                {
                    sFtubPerf.SetValue(arena, null);
                    sFtubLeft = true;
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        static object FtubRun(Args a, int part)
        {
            RequireLive();
            string sw = kFtubSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FtubUndo(); sFtubSet = true; FtubSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFtubSet; FtubUndo(); return r; }
            if (!sFtubSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115315) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFtubBase = (int[])c.Clone(); FtubTrigger(part, r); return r; }
            if (op == "end" && part == 0) { FtubEnd(r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|end|read|undo");
            if (sFtubBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFtubWould[part];
            int would = c[ws] - sFtubBase[ws], fixd = c[ws + 1] - sFtubBase[ws + 1], err = c[ws + 2] - sFtubBase[ws + 2];
            bool bug;
            string detail = FtubRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FtubSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                for (int k = 0; k < 4; k++) sFtubSims[k] = FtubPick(k % 2 == 1, sFtubSims);
                // EA's tutor needs a way to his pupil and room for two beside it, else his order ends at once: both pairs stand in the open, on
                // a lot where everybody is welcome.
                Lot lot = null;
                foreach (Lot l in LotManager.AllLots) if (l.IsCommunityLot && !l.IsWorldLot) { lot = l; break; }
                for (int k = 0; k < 2; k++)
                {
                    TstgHold(sFtubSims[k * 2], true);
                    TstgHold(sFtubSims[k * 2 + 1], true);
                    TstgPlace(sFtubSims[k * 2 + 1], lot);
                    TstgBeside(sFtubSims[k * 2], sFtubSims[k * 2 + 1], 6f);
                }
                return;
            }
            Sim me = PlumbBob.SelectedActor;
            if (me == null || !me.IsHuman || !me.SimDescription.TeenOrAbove) throw new McpException("no active human Sim, teen or older (setup failure)");
            sFtubSims[0] = me;
            me.InteractionQueue.CancelAllInteractions();
            sFtubRider = FtubPick(false, sFtubSims);
            const string cls = "Sims3.Gameplay.Objects.HobbiesSkills.MagicBroomArena";
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, cls, null) as GameObject;  // any model will do: nobody rides
            if (o == null || o.GetType().FullName != cls) throw new McpException("no broom arena (pack missing?)");
            sFtubMade.Add(o);
            FtubNear(o, me);
            GameObject jar = GlobalFunctions.CreateObjectOutOfWorld("TipJar") as GameObject;
            if (jar == null) throw new McpException("no tip jar (setup failure)");
            sFtubMade.Add(jar);
            // seven metres off: next to the spectator there would be no walk in which the rider can leave
            if (!GlobalFunctions.PlaceAtGoodLocation(jar, new World.FindGoodLocationParams(me.Position + new Vector3(7f, 0f, 0f)), false)) throw new McpException("no room for the tip jar (setup failure)");
            sFtubArena = (MagicBroomArena)o;
            typeof(MagicBroomArena).GetField("mTipJar", kFtubAll).SetValue(o, jar);
            typeof(MagicBroomArena).GetField("mAcceptingTips", kFtubAll).SetValue(o, true);
            typeof(MagicBroomArena).GetField("mLastStuntTime", kFtubAll).SetValue(o, 1f);
            sFtubPerf.SetValue(o, sFtubRider);
            sFtubChance = sFtubPct.GetValue(null);
            sFtubPct.SetValue(null, 100f);
        }

        static void FtubTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                for (int k = 0; k < 2; k++) FtubGive(k);
                Simulator.AddObject(new OneShotFunctionTask(delegate { FtubPairs(); }));
                return;
            }
            Type watch = typeof(MagicBroomArena).GetNestedType("WatchStuntRide", kFtubAll);
            sFtubWatch = ((InteractionDefinition)watch.GetField("Singleton", kFtubAll).GetValue(null)).CreateInstance(sFtubArena, sFtubSims[0], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sFtubFunds = sFtubSims[0].FamilyFunds;
            sFtubMoney = true;
            if (!sFtubSims[0].InteractionQueue.Add(sFtubWatch)) throw new McpException("the active Sim does not take the order (setup failure)");
            Simulator.AddObject(new OneShotFunctionTask(delegate { FtubLeave(); }));
        }

        static string FtubRead(int part, out bool bug)
        {
            if (part == 0)
            {
                if (!sFtubEnded) throw new McpException("op end has not run (setup failure, no verdict)");
                if (sFtubSeen == null) throw new McpException("five sim-minutes are not over yet");
                bool waits = sFtubWaits, cut = sFtubCut, left = sFtubLesson;
                bug = waits && cut && left;
                if (!bug && (waits || cut || left)) throw new McpException("mixed result, no verdict: first tutor still waits " + waits + ", second pupil's order broken off " + cut + ", lesson left " + left + "; " + sFtubSeen);
                return "first tutor still waits for nobody " + waits + "; second pupil's present order broken off " + cut + ", lesson without a tutor left " + left;
            }
            if (!sFtubLeft) throw new McpException("the spectator never walked to the tip jar (setup failure, no verdict): " + sFtubWhy + "; he does " + (sFtubSims[0].CurrentInteraction == null ? "nothing" : sFtubSims[0].CurrentInteraction.GetType().Name));
            if (sFtubSims[0].CurrentInteraction == sFtubWatch) throw new McpException("the spectator still watches (setup failure, no verdict)");
            bug = sFtubSims[0].FamilyFunds < sFtubFunds;
            return "the rider left during the walk to the tip jar: money gone " + bug;
        }

        static void FtubUndo()
        {
            TstgBack();
            sFtubTutor = "";
            if (sFtubChance != null) sFtubPct.SetValue(null, sFtubChance);
            sFtubWatch = null;  // ends the task
            if (sFtubMoney && sFtubSims[0] != null && !sFtubSims[0].HasBeenDestroyed) sFtubSims[0].ModifyFunds(sFtubFunds - sFtubSims[0].FamilyFunds);
            foreach (Sim s in sFtubSims) if (s != null && !s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions();
            foreach (TutorObject t in sFtubT)
                if (t != null && !t.HasBeenDestroyed) { if (t.TutorJig != null) t.TutorJig.Destroy(); t.Destroy(); }
            foreach (GameObject g in sFtubMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFtubMade.Clear();
            Array.Clear(sFtubSims, 0, 4); Array.Clear(sFtubT, 0, 2);
            sFtubBusy = null; sFtubArena = null; sFtubRider = null; sFtubChance = null; sFtubEnded = sFtubLeft = sFtubMoney = false;
            sFtubSet = false; sFtubBase = null;
            sFtubSeen = null; sFtubLost = ""; sFtubWaits = sFtubCut = sFtubLesson = false;
            Array.Clear(sFtubDid, 0, 2); Array.Clear(sFtubNoted, 0, 2);
        }
    }
}
