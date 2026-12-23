using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   fairytaglink_force:  an NPC made a fairy (first Sim) and a second NPC sent far away by Go Here; trigger queues EA's
    //                        FairyWerewolfPlayTag on the fairy and ends her half by script as soon as the other half is queued.
    //                        BROKEN = the second NPC still has its half with nobody to end it; FIXED = both halves are gone. The
    //                        second NPC needs no werewolf occult: the interaction never asks for one.
    //   tagjigleak_force:    the same run. BROKEN = both halves gone, the jig still in the world; FIXED = the jig is destroyed.
    //   tutorjigleak_force:  the same with EA's Sim.Tutoring and two plain NPCs. The jig is made before the student's walk, so a lesson
    //                        that ends at the spot search or the walk (job r22-rt3a) leaves it too: any end of the lesson counts. op over:
    //                        no half is left. Both arms take the same pair, put back where it stood.
    //   tutorjigspot_force:  the same Tutoring run; the counters tell which object EA's spot search was given.
    // undo destroys a left jig, cancels both queues and takes the occult back.
    public static partial class Handlers
    {
        static readonly string[] kFtfSwitch = { "fairytaglink", "tagjigleak", "tutorjigleak", "tutorjigspot" };
        const int kFtfFirst = 53000;  // would / fixed / errors, three slots a switch
        static readonly FieldInfo sFtfTutorJig = typeof(Sim.Tutoring).GetField("mJig", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static Sim sFtfA, sFtfB;
        static bool sFtfFairy, sFtfHit;
        static SocialJigTwoPerson sFtfJig;
        static int[] sFtfBase;
        static Sim.Tutoring sFtfLesson;             // the first half that was queued: it keeps its jig after it ended
        static ulong sFtfKeepA, sFtfKeepB;          // the pair of the last lesson and where it stood
        static Vector3 sFtfAtA, sFtfAtB;

        static void RegisterForceFairyTag()
        {
            Dispatcher.Register("fairytaglink_force", delegate (Args a) { return ForceFtf(a, 0); });
            Dispatcher.Register("tagjigleak_force", delegate (Args a) { return ForceFtf(a, 1); });
            Dispatcher.Register("tutorjigleak_force", delegate (Args a) { return ForceFtf(a, 2); });
            Dispatcher.Register("tutorjigspot_force", delegate (Args a) { return ForceFtf(a, 3); });
        }

        static int[] FtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 53011) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // The Sim's half of the pair (tag or tutoring), null when it has none.
        static InteractionInstance FtfHalf(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return null;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i is Sim.FairyWerewolfPlayTag || i is Sim.Tutoring) return i;
            return null;
        }

        static object ForceFtf(Args a, int part)
        {
            RequireLive();
            string sw = kFtfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFtfA != null; FtfUndo(); return r; }
            if (op == "setup")
            {
                FtfUndo();
                List<Sim> all = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>());
                if (part == 2)  // the pair of the other arm first; an id that is not in this world is just not found
                {
                    Sim a0 = all.Find(delegate (Sim s) { return s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == sFtfKeepA; });
                    Sim b0 = all.Find(delegate (Sim s) { return s != null && s.SimDescription != null && s.SimDescription.SimDescriptionId == sFtfKeepB; });
                    if (a0 != null && b0 != null) { all.Remove(a0); all.Remove(b0); all.Insert(0, b0); all.Insert(0, a0); }
                }
                foreach (Sim s in all)
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.IsSelectable
                        || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.Service != null || s.OccultManager == null || s.OccultManager.CurrentOccultTypes != OccultTypes.None
                        || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Posture != s.Standing || !ForceHelp.Unfog(s)) continue;
                    if (sFtfA == null) sFtfA = s;
                    else { sFtfB = s; break; }
                }
                if (sFtfB == null) { sFtfA = null; throw new McpException(sw + "_force: needs two standing adult NPCs without an occult on lots"); }
                foreach (Sim s in new Sim[] { sFtfA, sFtfB }) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.IncrementAutonomyDisabled(); }
                if (part == 2)
                {
                    ulong idA = sFtfA.SimDescription.SimDescriptionId, idB = sFtfB.SimDescription.SimDescriptionId;
                    if (idA == sFtfKeepA && idB == sFtfKeepB) { ForceHelp.PutNear(sFtfA, sFtfAtA); ForceHelp.PutNear(sFtfB, sFtfAtB); }
                    else { sFtfKeepA = idA; sFtfKeepB = idB; sFtfAtA = sFtfA.Position; sFtfAtB = sFtfB.Position; }
                }
                if (part < 2)
                {
                    sFtfFairy = sFtfA.OccultManager.AddOccultType(OccultTypes.Fairy, true, false, false);
                    if (!sFtfFairy) { FtfUndo(); throw new McpException(sw + "_force: could not make the NPC a fairy for the test"); }
                }
                try { ForceHelp.Push(sw, sFtfB, ForceHelp.Hold(sFtfB)); }  // keeps the second Sim busy, so its half waits in the queue
                catch (Exception) { FtfUndo(); throw; }
                r["first"] = sFtfA.FullName; r["second"] = sFtfB.FullName;
                return r;
            }
            if (sFtfB == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sFtfBase = (int[])FtfCounters().Clone();
                if (!(sFtfB.CurrentInteraction is ForceHelp.Held)) throw new McpException(sw + "_force: " + sFtfB.FullName + " is not held (" + sFtfB.CurrentInteraction + ")");
                InteractionDefinition def = part < 2 ? Sim.FairyWerewolfPlayTag.Singleton : Sim.Tutoring.SingletonA;
                InteractionInstance half = def.CreateInstance(sFtfB, sFtfA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sFtfLesson = half as Sim.Tutoring;
                ForceHelp.Push(sw, sFtfA, half);
                r["queued"] = true;
                Simulator.AddObject(new OneShotFunctionTask(FtfEndFirst));
                return r;
            }
            if (sFtfBase == null) throw new McpException(sw + "_force: run op trigger before " + op);
            if (sFtfJig == null && sFtfLesson != null) sFtfJig = sFtfTutorJig.GetValue(sFtfLesson) as SocialJigTwoPerson;
            if (op == "over") { r["over"] = (part != 2 || sFtfJig != null) && FtfHalf(sFtfA) == null && FtfHalf(sFtfB) == null; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|over|read|undo");
            bool first = FtfHalf(sFtfA) != null, second = FtfHalf(sFtfB) != null, jigLeft = sFtfJig != null && !sFtfJig.HasBeenDestroyed, broken, ok;
            if (part == 0) { broken = sFtfHit && !first && second; ok = sFtfHit && !first && !second; }
            else if (part == 2) { bool ended = sFtfJig != null && !first && !second; broken = ended && jigLeft; ok = ended && !jigLeft; }
            else if (part < 3) { broken = sFtfHit && !first && !second && jigLeft; ok = sFtfHit && !first && !second && !jigLeft; }
            else broken = ok = true;  // the counters alone tell which object the search got; at a bad spot the lesson ends before its second half
            int[] c = FtfCounters();
            int ws = kFtfFirst + part * 3;
            int would = c[ws] - sFtfBase[ws], fixd = c[ws + 1] - sFtfBase[ws + 1], err = c[ws + 2] - sFtfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFtfA.FullName + " and " + sFtfB.FullName + ", first half ended by script " + sFtfHit
                + ", first half left " + first + ", second half left " + second + ", jig left " + jigLeft + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Every tick until the second half is queued: end the first one then, as a cancel would.
        static void FtfEndFirst()
        {
            for (int i = 0; i < 6000; i++)
            {
                if (sFtfB == null || sFtfA.HasBeenDestroyed || sFtfB.HasBeenDestroyed) return;
                InteractionInstance b = FtfHalf(sFtfB);
                if (b != null)
                {
                    Sim.FairyWerewolfPlayTag tag = b as Sim.FairyWerewolfPlayTag;
                    sFtfJig = tag != null ? tag.mJig : (SocialJigTwoPerson)sFtfTutorJig.GetValue(b);
                    sFtfHit = FtfHalf(sFtfA) != null;
                    sFtfA.AddExitReason(ExitReason.CanceledByScript);
                    return;
                }
                Simulator.Sleep(0u);
            }
        }

        static void FtfUndo()
        {
            foreach (Sim s in new Sim[] { sFtfA, sFtfB })
                if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Autonomy.DecrementAutonomyDisabled(); }
            if (sFtfJig != null && !sFtfJig.HasBeenDestroyed) sFtfJig.Destroy();
            if (sFtfFairy && sFtfA != null && !sFtfA.HasBeenDestroyed) sFtfA.OccultManager.RemoveOccultType(OccultTypes.Fairy);
            sFtfA = sFtfB = null; sFtfJig = null; sFtfLesson = null; sFtfFairy = sFtfHit = false; sFtfBase = null;
        }
    }
}
