using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12266 (one agent step per switch; ops trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas of the trigger).
    // SIMULATED: the social is built the way the menu builds it and never queued. Trigger calls EA's method with it and takes everything
    // back in the same command, so it does not matter where the two NPCs are or what they do.
    public static partial class Handlers
    {
        static void RegisterForceLostSocials()
        {
            Dispatcher.Register("mindcontrolfx_force", delegate (Args a) { return FlsoRun(a, 0); });
            Dispatcher.Register("theoryballoon_force", delegate (Args a) { return FlsoRun(a, 1); });
        }

        static readonly string[] kFlsoSwitch = { "mindcontrolfx", "theoryballoon" }, kFlsoKey = { "Mind Control", "Postulate Theory" };
        static readonly int[] kFlsoWould = { 115613, 115616 };
        const BindingFlags kFlsoAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string kFlsoTopic = "balloon_burglar";  // any of EA's balloon pictures: the speaker's topic
        delegate string FlsoSetupCall(bool actorIsRidingTarget, bool actorBeingRidden, bool targetBeingRidden, string exitState);
        static readonly Dictionary<string, object>[] sFlsoResult = new Dictionary<string, object>[2];

        static object FlsoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFlsoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFlsoResult[part] != null; sFlsoResult[part] = null; return r; }
            if (op == "trigger") { sFlsoResult[part] = null; sFlsoResult[part] = FlsoTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op trigger|read|undo");
            if (sFlsoResult[part] == null) throw new McpException(sw + "_force: run op trigger before read");
            return sFlsoResult[part];
        }

        static FieldInfo FlsoField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFlsoAll);
            if (f == null) throw new McpException("setup: " + t.Name + "." + name + " not found");
            return f;
        }

        static Dictionary<string, object> FlsoTrigger(int part)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115618) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Sim one = null, two = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.SimDescription == null || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.IsGhost || s.SkillManager == null || s.ThoughtBalloonManager == null) continue;
                if (one == null) one = s; else { two = s; break; }
            }
            if (two == null) throw new McpException("setup: fewer than two adult NPCs in the world");
            // as SocialComponent builds every listed social
            InteractionDefinition d = new SocialInteractionA.Definition(kFlsoKey[part], new string[0], null, false);
            SocialInteractionA i = d.CreateInstance(two, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            if (i == null) throw new McpException("setup: the social cannot be built");
            int[] was = (int[])c.Clone();
            int seen = part == 0 ? FlsoEffects(i, one, two) : FlsoBalloons(i, one, two);
            int ws = kFlsoWould[part];
            int would = c[ws] - was[ws], fixd = c[ws + 1] - was[ws + 1], err = c[ws + 2] - was[ws + 2];
            bool? on = ModOn(kFlsoSwitch[part]);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && seen == 0 ? "BROKEN" : fixd > 0 && would == 0 && seen == 2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = kFlsoSwitch[part] + " force (switch " + (on == true ? "on" : "off") + "): " + kFlsoKey[part] + ", class " + i.GetType().Name
                + (part == 0 ? ", light effects in the animation: " : ", answers of the listener with the speaker's topic: ") + seen + " of 2; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // EA's last step before the place where MindControl.StateMachineSetup would run. The animation is made and not started.
        static int FlsoEffects(SocialInteractionA i, Sim one, Sim two)
        {
            FieldInfo rule = FlsoField(typeof(SocialInteractionA), "mTargetEffect"), smc = FlsoField(typeof(SocialInteractionA), "mSmc");
            MethodInfo m = typeof(SocialInteractionA).GetMethod("SetupAnimationParameters", kFlsoAll);
            List<SocialRuleRHS> outcomes = SocialRuleRHS.Get(kFlsoKey[0]);
            if (m == null || outcomes == null || outcomes.Count == 0) throw new McpException("setup: Mind Control has no outcome in the social data (Seasons missing?)");
            StateMachineClient machine = StateMachineClient.Acquire(one, ActionData.Get(kFlsoKey[0]).GetJazzGraph(one, two));
            if (machine == null) throw new McpException("setup: no animation for Mind Control");
            try
            {
                smc.SetValue(i, machine);
                i.mCurrentStateMachine = machine;
                rule.SetValue(i, new SocialRule(null, outcomes[0]));
                ((FlsoSetupCall)Delegate.CreateDelegate(typeof(FlsoSetupCall), i, m))(false, false, false, outcomes[0].JazzState);  // bind-ok: concrete; hooked, so Invoke would throw
                int n = 0;
                foreach (string fx in new string[] { "alienMentalServantFx", "alienMentalServantFailFx" }) if (machine.GetActor(fx) is VisualEffect) n++;
                return n;
            }
            finally
            {
                rule.SetValue(i, null);
                i.Cleanup();  // disposes the effects and the animation
            }
        }

        // EA's two handlers for the answer. For each call the listener has a balloon manager of the test's own: it belongs to nobody and is blocked,
        // so it keeps what it is given, wherever he is; a real one drops balloons over a Sim who sleeps or is far from the played household.
        // One manager for each answer: EA's AddToQueue drops a second balloon with the same picture until the next update of the manager.
        static int FlsoBalloons(SocialInteractionA i, Sim one, Sim two)
        {
            FieldInfo speech = FlsoField(typeof(SocialInteractionA), "mSpeechBalloon"), manager = FlsoField(typeof(Sim), "mThoughtBalloonManager"), pending = FlsoField(typeof(ThoughtBalloonManager), "mPendingBalloons");
            ThoughtBalloonManager own = two.ThoughtBalloonManager, friendly = new ThoughtBalloonManager(), insulting = new ThoughtBalloonManager();
            friendly.AddBlocker(two);
            insulting.AddBlocker(two);
            bool science = one.SkillManager.HasElement(SkillNames.Science), nerd = one.SkillManager.HasElement(SkillNames.InfluenceNerd);
            // as SocialCallback.AddPostulationoneShots
            InstanceData data = new InstanceData();
            data.Actor = one; data.Target = two; data.Interaction = i;
            try
            {
                speech.SetValue(i, new ThoughtBalloonManager.BalloonData(kFlsoTopic));
                manager.SetValue(two, friendly);
                data.OnFriendlyPostulation(null, null);
                manager.SetValue(two, insulting);
                data.OnInsultingPostulation(null, null);
            }
            finally
            {
                manager.SetValue(two, own);
                speech.SetValue(i, null);
                i.Cleanup();
                if (!science) one.SkillManager.RemoveElement(SkillNames.Science);
                if (!nerd) one.SkillManager.RemoveElement(SkillNames.InfluenceNerd);
            }
            return FlsoAnswer(pending.GetValue(friendly), ThoughtBalloonAxis.kLike) + FlsoAnswer(pending.GetValue(insulting), ThoughtBalloonAxis.kDislike);
        }

        // 1 when the listener was given the speaker's topic with this mark (like or dislike).
        static int FlsoAnswer(object balloons, ThoughtBalloonAxis mark)
        {
            foreach (ThoughtBalloonManager.BalloonData b in (List<ThoughtBalloonManager.BalloonData>)balloons) if (b.Icon == kFlsoTopic && b.LowAxis == mark) return 1;
            return 0;
        }
    }
}
