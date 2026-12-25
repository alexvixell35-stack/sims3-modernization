using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12325. karaokeskill_force and duetskill_force: ops setup|trigger|state|read|undo. SIMULATED: no song is sung and
    // nobody walks. EA's own start of the song at a machine made for the test, then EA's own start and end of the order's gains, one after the
    // other; solo from here, duet in each singer's own task (the fix asks for that), each at a machine of his own;
    // read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger.
    // singfast_force: ops setup|trigger (duet=true: a duet, else two solo songs)|state|read|undo, all in one call:
    // the order is the Sim's current one for the call and never goes through the queue; our hook's step is called at its place and told who sings. The other two repros run with singfast off (EA's karaoke speed).
    // singcheat_force: ops run|undo, no switch: what EA's cheat order does, then the singer career. Test Sims are NPCs, the orders are EA's.
    public static partial class Handlers
    {
        static void RegisterForceSingingSkill()
        {
            Dispatcher.Register("karaokeskill_force", delegate (Args a) { return FsnkRun(a, 0); });
            Dispatcher.Register("duetskill_force", delegate (Args a) { return FsnkRun(a, 1); });
            Dispatcher.Register("singfast_force", delegate (Args a) { return FsnkFast(a); });
            Dispatcher.Register("singcheat_force", delegate (Args a) { return FsnkCheat(a); });
        }

        static readonly string[] kFsnkSwitch = { "karaokeskill", "duetskill" };
        static readonly int[] kFsnkWould = { 117026, 117029 };
        const BindingFlags kFsnkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFsnkBase;
        static bool sFsnkSet;
        static readonly Sim[] sFsnkSims = new Sim[2];      // solo: without a job, with the singer career; duet: the two singers
        static readonly float[] sFsnkFrom = new float[2];  // singing points at trigger, -1 = no skill
        static Sim sFsnkSinger;                            // got the singer career for the test
        static readonly List<GameObject> sFsnkMade = new List<GameObject>();

        // An idle adult human NPC on a lot, without a job and without the singing skill; his actions are cancelled.
        static Sim FsnkPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.Motives != null && s.SimDescription != null && s.SimDescription.CreatedSim == s && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsEP11Bot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null
                    && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null && s.Occupation == null && !s.SkillManager.HasElement(SkillNames.Entertainer))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.HasBeenDestroyed || s.Motives == null || !s.InWorld) continue;  // the cancelled order was his way out of town
                    return s;
                }
            throw new McpException("no idle adult NPC without a job on a lot");
        }

        static KaraokeMachine FsnkMachine(Sim near)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("karaoke") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                if (!(o is KaraokeMachine)) { o.Destroy(); continue; }
                sFsnkMade.Add(o);
                TstgPlace(o, sFsnkSims[0].LotCurrent);  // in the open, both singers on the same lot: EA offers a duet only then
                o.AddToWorld();
                TstgBeside(near, o, 6f);  // our number
                return (KaraokeMachine)o;
            }
            throw new McpException("no karaoke machine in the catalogue (Showtime missing?)");
        }

        static void FsnkCareer(Sim s)
        {
            AcquireOccupationParameters p = new AcquireOccupationParameters(OccupationNames.SingerCareer, false, true);
            p.CharacterImportRequest = false;
            if (!s.AcquireOccupation(p) || !(s.Occupation is SingerCareer)) throw new McpException("the test Sim did not get the singer career");
            sFsnkSinger = s;
        }

        static float FsnkPoints(Sim s) { Skill k = s.SkillManager.GetElement(SkillNames.Entertainer); return k == null ? -1f : k.SkillPoints; }
        static float FsnkGain(Sim s) { Skill k = s.SkillManager.GetElement(SkillNames.Entertainer); return k == null ? 0f : k.SkillGainRate; }
        static string FsnkText(float v) { return v < 0f ? "no skill" : v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        delegate bool FsnkSoloFn(Sim s);
        delegate bool FsnkPairFn(Sim s, Sim other);
        delegate void FsnkVoidFn();
        static readonly float[] sFsnkGained = new float[2];  // the gain rate right after EA's start of the gains, a minute
        static readonly bool[] sFsnkRan = new bool[2];
        static string sFsnkErr;

        static Delegate FsnkCall(Type t, KaraokeMachine m, string method)
        {
            MethodInfo f = typeof(KaraokeMachine).GetMethod(method, kFsnkAll);
            if (f == null) throw new McpException("not found: KaraokeMachine." + method);
            return Delegate.CreateDelegate(t, m, f);  // bind-ok: internal, not virtual; the hook sits in these methods
        }

        // The machine waits for a singer, as EA's orders leave it before they register one
        static void FsnkPending(KaraokeMachine m)
        {
            FieldInfo f = typeof(KaraokeMachine).GetField("mCurrentSongType", kFsnkAll);
            f.SetValue(m, Enum.Parse(f.FieldType, "Pending"));
        }

        // What EA's SingAlone does between the walk and the song
        static void FsnkSolo(int k)
        {
            Sim s = sFsnkSims[k];
            KaraokeMachine m = FsnkMachine(s);
            InteractionDefinition d = typeof(KaraokeMachine).GetNestedType("SingAlone", kFsnkAll).GetField("Singleton", kFsnkAll).GetValue(null) as InteractionDefinition;
            InteractionInstance i = d.CreateInstance(m, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FsnkPending(m);
            s.ClearExitReasons();
            if (!((FsnkSoloFn)FsnkCall(typeof(FsnkSoloFn), m, "RegisterSoloSinger"))(s) || !((FsnkSoloFn)FsnkCall(typeof(FsnkSoloFn), m, "StartSingingSolo"))(s)) throw new McpException("setup: EA's start of the solo song said no");
            i.BeginCommodityUpdates();
            sFsnkGained[k] = FsnkGain(s);
            i.EndCommodityUpdates(true);
            ((FsnkVoidFn)FsnkCall(typeof(FsnkVoidFn), m, "StopSinging"))();
            sFsnkRan[k] = true;
        }

        // EA's order Sing of a duet, without the walk, the wait for the other singer and the song
        public class FsnkSingStep : KaraokeMachine.Sing
        {
            protected override bool Run()
            {
                int k = Actor == sFsnkSims[0] ? 0 : Actor == sFsnkSims[1] ? 1 : -1;
                if (k < 0) return false;
                try
                {
                    ((FsnkVoidFn)FsnkCall(typeof(FsnkVoidFn), Target, "StartDuetBroadcaster"))();
                    StandardEntry();
                    BeginCommodityUpdates();
                    sFsnkGained[k] = FsnkGain(Actor);
                    EndCommodityUpdates(true);
                    StandardExit();
                    ((FsnkVoidFn)FsnkCall(typeof(FsnkVoidFn), Target, "StopSinging"))();
                    sFsnkRan[k] = true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sFsnkErr = "the song step: " + e.GetType().Name + " " + e.Message; }
                return true;
            }
        }

        static void FsnkDuet(int k)
        {
            Sim s = sFsnkSims[k];
            KaraokeMachine m = FsnkMachine(s);
            FsnkPending(m);
            if (!((FsnkPairFn)FsnkCall(typeof(FsnkPairFn), m, "RegisterDuetSingers"))(sFsnkSims[0], sFsnkSims[1])) throw new McpException("setup: EA's machine did not take the two singers");
            InteractionDefinition d = typeof(KaraokeMachine.Sing).GetField("Singleton", kFsnkAll).GetValue(null) as InteractionDefinition;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, m), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FsnkSingStep step = new FsnkSingStep();
            step.Init(ref p);
            if (!s.InteractionQueue.Add(step)) throw new McpException("setup: the queue refused the duet step");
        }

        delegate void FsnkFixFn(KaraokeMachine m, ObjectGuid singer);
        // The body of our hook, which is told who sings (in the game: the Sim whose task runs)
        static void FsnkFix(string method, KaraokeMachine m, Sim s)
        {
            MethodInfo f = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) { f = t.GetMethod(method, kFsnkAll); break; }
            }
            if (f == null) throw new McpException("not found: Ts3Fixes.Fixes." + method);
            ((FsnkFixFn)Delegate.CreateDelegate(typeof(FsnkFixFn), f))(m, s.ObjectId);  // bind-ok: our own static method
        }

        // singfast, all in this one call: EA's start of the song, then EA's start of the order's gains with our step at its place, and their
        // end. The order never goes through the queue (Sing refuses a solo song there); it is the Sim's current one for these calls only.
        static void FsnkFastSong(int k, bool duet)
        {
            Sim s = sFsnkSims[k];
            KaraokeMachine m = FsnkMachine(s);
            Type order = duet ? typeof(KaraokeMachine.Sing) : typeof(KaraokeMachine).GetNestedType("SingAlone", kFsnkAll);
            InteractionDefinition d = order.GetField("Singleton", kFsnkAll).GetValue(null) as InteractionDefinition;
            InteractionInstance i = d.CreateInstance(m, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FsnkPending(m);
            s.ClearExitReasons();
            if (duet)
            {
                if (!((FsnkPairFn)FsnkCall(typeof(FsnkPairFn), m, "RegisterDuetSingers"))(sFsnkSims[0], sFsnkSims[1])) throw new McpException("setup: EA's machine did not take the two singers");
                ((FsnkVoidFn)FsnkCall(typeof(FsnkVoidFn), m, "StartDuetBroadcaster"))();
            }
            else if (!((FsnkSoloFn)FsnkCall(typeof(FsnkSoloFn), m, "RegisterSoloSinger"))(s) || !((FsnkSoloFn)FsnkCall(typeof(FsnkSoloFn), m, "StartSingingSolo"))(s)) throw new McpException("setup: EA's start of the solo song said no");
            Type q = typeof(Sims3.Gameplay.ActorSystems.InteractionQueue);
            List<InteractionInstance> list = (List<InteractionInstance>)q.GetField("mInteractionList", kFsnkAll).GetValue(s.InteractionQueue);
            FieldInfo head = q.GetField("mIsHeadInteractionActive", kFsnkAll);
            object was = head.GetValue(s.InteractionQueue);
            list.Insert(0, i);
            head.SetValue(s.InteractionQueue, true);
            try
            {
                if (s.CurrentInteraction != i) throw new McpException("setup: the order is not the current one");
                if (duet) FsnkFix("SnksDuet", m, s);  // EA: right before the gains begin
                i.BeginCommodityUpdates();
                try
                {
                    if (!duet) FsnkFix("SnksAudio", m, s);  // EA: with the sound, right after they began
                    sFsnkGained[k] = FsnkGain(s);
                }
                finally { i.EndCommodityUpdates(true); }
            }
            finally
            {
                list.Remove(i);
                head.SetValue(s.InteractionQueue, was);
                ((FsnkVoidFn)FsnkCall(typeof(FsnkVoidFn), m, "StopSinging"))();
            }
            sFsnkRan[k] = true;
        }

        // Both test Sims stop what they do; the reset comes a moment later, the trigger is a later step
        static void FsnkStage() { sFsnkErr = null; foreach (Sim s in sFsnkSims) TstgHold(s, true); for (int k = 0; k < 2; k++) { sFsnkGained[k] = 0f; sFsnkRan[k] = false; } }

        static object FsnkRun(Args a, int part)
        {
            RequireLive();
            string sw = kFsnkSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsnkSet; FsnkUndo(); return r; }
            if (op == "setup")
            {
                FsnkUndo();
                sFsnkSet = true;
                sFsnkSims[0] = FsnkPick(null);
                sFsnkSims[1] = FsnkPick(sFsnkSims[0]);
                if (part == 0) FsnkCareer(sFsnkSims[1]);
                for (int k = 0; k < 2; k++) if (sFsnkSims[k].HasBeenDestroyed || sFsnkSims[k].Motives == null) throw new McpException(sw + "_force: the game took test Sim " + (k + 1) + " out of the town during the set-up");
                FsnkStage();
                return r;
            }
            if (!sFsnkSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117031) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Sim one = sFsnkSims[0], two = sFsnkSims[1];
            if (op == "trigger")
            {
                sFsnkBase = (int[])c.Clone();
                for (int k = 0; k < 2; k++) sFsnkFrom[k] = FsnkPoints(sFsnkSims[k]);
                for (int k = 0; k < 2; k++) if (part == 0) FsnkSolo(k); else FsnkDuet(k);
                return r;
            }
            if (sFsnkBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (sFsnkErr != null) throw new McpException(sFsnkErr);
            if (op == "state") { r["ready"] = sFsnkRan[0] && sFsnkRan[1]; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|state|read|undo");
            if (!sFsnkRan[0] || !sFsnkRan[1]) throw new McpException("the two steps have not run yet (op state)");
            int ws = kFsnkWould[part];
            int would = c[ws] - sFsnkBase[ws], fixd = c[ws + 1] - sFsnkBase[ws + 1], err = c[ws + 2] - sFsnkBase[ws + 2];
            float p1 = FsnkPoints(one), p2 = FsnkPoints(two);
            bool up1 = p1 >= 0f && sFsnkGained[0] > 0f, up2 = p2 >= 0f && sFsnkGained[1] > 0f, still = FsnkGain(one) == 0f && FsnkGain(two) == 0f;
            // solo: the Sim with the career gains either way (control); duet: both gain or neither
            bool broken = !up1 && p1 < 0f && (part == 0 ? up2 : !up2 && p2 < 0f), good = up1 && up2;
            bool? on = ModOn(sw);
            string verdict = err > 0 || !still ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && good ? "FIXED" : "NOBUG";
            string who = part == 0 ? "without the career " : "first singer ", who2 = part == 0 ? ", with the singer career " : ", second singer ";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): SIMULATED, singing points an hour once the song has begun: " + who + FsnkText(sFsnkGained[0] * 60f) + (p1 < 0f ? " (no skill)" : "") + who2 + FsnkText(sFsnkGained[1] * 60f) + (p2 < 0f ? " (no skill)" : "")
                + "; gain stopped=" + still + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static float FsnkListed(string interaction, string target)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(interaction, target);
            if (t != null && t.mTradeoff != null)
                foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.Commodity == CommodityKind.SkillEntertainer) return c.mActualValue;
            throw new McpException("no singing skill in the loaded tuning of " + interaction);
        }

        static object FsnkFast(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsnkSet; FsnkUndo(); return r; }
            if (op == "setup")
            {
                if (ModOn("karaokeskill") != true || ModOn("duetskill") != true) throw new McpException("setup: karaokeskill and duetskill must be on");
                FsnkUndo();
                sFsnkSet = true;  // the Sims are picked in the trigger: one command, nobody can leave in between or needs to be held
                return r;
            }
            if (!sFsnkSet) throw new McpException("singfast_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117303) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFsnkErr = null;
                sFsnkSims[0] = FsnkPick(null);
                sFsnkSims[1] = FsnkPick(sFsnkSims[0]);  // no career: the step does not ask for one, and EA's hiring can fail on a picked NPC
                sFsnkBase = (int[])c.Clone();
                for (int k = 0; k < 2; k++) { sFsnkFrom[k] = FsnkPoints(sFsnkSims[k]); sFsnkGained[k] = 0f; sFsnkRan[k] = false; }
                for (int k = 0; k < 2; k++) FsnkFastSong(k, a.Bool("duet", false));
                return r;
            }
            if (sFsnkBase == null) throw new McpException("singfast_force: run op trigger first");
            if (sFsnkErr != null) throw new McpException(sFsnkErr);
            Sim one = sFsnkSims[0], two = sFsnkSims[1];
            if (op == "state") { r["ready"] = sFsnkRan[0] && sFsnkRan[1]; return r; }
            if (op != "read") throw new McpException("singfast_force: op setup|trigger|state|read|undo");
            if (!sFsnkRan[0] || !sFsnkRan[1]) throw new McpException("the two steps have not run yet (op state)");
            float r1 = sFsnkGained[0] * 60f, r2 = sFsnkGained[1] * 60f;  // points an hour
            string machine = typeof(KaraokeMachine).FullName;
            float slow = FsnkListed(machine + "+SingAlone+Definition", machine), slow2 = FsnkListed(machine + "+SingWith+Definition", machine);
            float stage = FsnkListed("Sims3.Gameplay.ActiveCareer.ActiveCareers.SingerCareer+PerformSong+Definition", "Sims3.Gameplay.Interfaces.IGameObject");
            if (slow != slow2 || !(stage > slow)) throw new McpException("setup: the loaded rates are not the shipped ones: alone " + FsnkText(slow) + ", duet " + FsnkText(slow2) + ", stage " + FsnkText(stage));
            int would = c[117301] - sFsnkBase[117301], fixd = c[117302] - sFsnkBase[117302], err = c[117303] - sFsnkBase[117303];
            bool still = FsnkGain(one) == 0f && FsnkGain(two) == 0f;
            bool atSlow = Math.Abs(r1 - slow) < 0.1f && Math.Abs(r2 - slow) < 0.1f, atStage = Math.Abs(r1 - stage) < 0.1f && Math.Abs(r2 - stage) < 0.1f;
            string verdict = err > 0 || !still ? "NOBUG" : would == 2 && fixd == 0 && atSlow ? "BROKEN" : fixd == 2 && would == 0 && atStage ? "FIXED" : "NOBUG";
            r["line"] = "singfast force (switch " + (ModOn("singfast") == true ? "on" : "off") + "): SIMULATED, singing points an hour once the song has begun: first singer " + FsnkText(r1) + ", second singer " + FsnkText(r2)
                + " (karaoke " + FsnkText(slow) + ", stage " + FsnkText(stage) + ")"
                + "; gain stopped=" + still + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // The steps of DEBUG_AddSkillOrSetLevel.Run for level 3, without its dialog, then the singer career, then the job is left again.
        static object FsnkCheat(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            string op = a.Str("op", "run");
            if (op == "undo") { r["undone"] = sFsnkSet; FsnkUndo(); return r; }
            if (op != "run") throw new McpException("singcheat_force: op run|undo");
            FsnkUndo();
            sFsnkSet = true;
            Sim s = sFsnkSims[0] = FsnkPick(null);
            Skill k = s.SkillManager.AddElement(SkillNames.Entertainer);
            if (k == null) throw new McpException("AddElement gave no singing skill");
            int goal = Math.Min(3, k.MaxSkillLevel);
            for (int i = k.SkillLevel; i < goal; i++)
            {
                k.ForceGainPointsForLevelUp();
                if (k.GatedFromLevelingUp) k.ForceLevelUpRequirementsComplete();
            }
            int set = s.SkillManager.GetSkillLevel(SkillNames.Entertainer);
            string name = k.Name;
            bool shown = k.IsVisibleInUI();
            FsnkCareer(s);
            int joined = s.SkillManager.GetSkillLevel(SkillNames.Entertainer);
            s.Occupation.LeaveJob(false, Career.LeaveJobReason.kDebug);
            int left = s.SkillManager.GetSkillLevel(SkillNames.Entertainer);
            r["line"] = "singcheat: level after the cheat " + set + ", in the singer career " + joined + ", after leaving it " + left + "; name in the list '" + name + "', in the skill panel=" + shown
                + "; verdict: " + (set == 3 && joined == 3 && left == 3 ? "KEPT" : "LOST");
            return r;
        }

        static void FsnkUndo()
        {
            foreach (Sim s in sFsnkSims) if (s != null && !s.HasBeenDestroyed && sFsnkMade.Count > 0) s.InteractionQueue.CancelAllInteractions();
            foreach (GameObject o in sFsnkMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFsnkMade.Clear();
            if (sFsnkSinger != null && !sFsnkSinger.HasBeenDestroyed && sFsnkSinger.Occupation is SingerCareer) sFsnkSinger.Occupation.LeaveJob(false, Career.LeaveJobReason.kDebug);
            sFsnkSinger = null;
            // the picked Sims had no singing skill before the test
            foreach (Sim s in sFsnkSims) if (s != null && !s.HasBeenDestroyed && s.SkillManager.HasElement(SkillNames.Entertainer)) s.SkillManager.RemoveElement(SkillNames.Entertainer);
            TstgBack();
            sFsnkSims[0] = sFsnkSims[1] = null;
            sFsnkSet = false; sFsnkBase = null;
        }
    }
}
