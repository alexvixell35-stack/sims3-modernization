using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_beeattack {target: "@label:<beekeeping box>", remove: true} (repro-1221; forced repro beeattackstale-forced).
    //   Builds the "bee attack target left the world mid-attack" state:
    //   1. Sim.MakeRandomSim (adult NPC) 3 m from the box.
    //   2. EA's attack lines of BeekeepingBox.DoBaseInteractionFunctionality (the attack branch is a random roll inside a private
    //      method, so the step writes what it writes): mCurrentAttackTarget = the NPC, mAttackEndingAlarm = the NPC's repeating
    //      alarm on EA's CheckForBeeAttackEnding (3 s, AlwaysPersisted).
    //   3. the NPC's Sim object is destroyed (a visitor going home): AlarmManager.OnDispose drops the alarm, the field keeps it.
    //      Destroy only asks for it, the Sim is still whole in the same tick (job r22-rt3a: "destroyed":false, so the fix saw a live
    //      attack). So the first call ends here, phase "gone" says when EA's Dispose has run, and phase "after" does the rest.
    //   4. EA's Feed definition Test is run once for the active Sim (InteractionDefinition.Test); ts3fixes' hook judges it there.
    //   Answers: {"box":..,"sim":..,"test_before":false}; {"gone":true}; phase "after": {"stale":true,"test_after":<Feed Test
    //   passes>,"cleared":..,"removed":true,"line":"... verdict: BROKEN|FIXED|NOBUG"}, with the counters since the first call.
    //   test_before false = EA refused while the attack was live (else the repro is hollow). The switch itself is flipped by the
    //   repro's `patches` steps, never here. remove (default true) destroys the box at the end.
    public static partial class Handlers
    {
        static void RegisterReproBeeAttack() { Dispatcher.Register("repro_beeattack", ReproBeeAttack); }

        const BindingFlags kRbaAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static BeekeepingBox sRbaBox;
        static Sim sRbaSim;
        static int[] sRbaBase;

        static int[] RbaCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 12704) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool RbaFeedTest(BeekeepingBox box, Sim me)
        {
            foreach (InteractionObjectPair iop in box.Interactions)
            {
                Type dt = iop.InteractionDefinition == null ? null : iop.InteractionDefinition.GetType().DeclaringType;
                if (dt == null || dt.Name != "Feed" || dt.DeclaringType != typeof(BeekeepingBox)) continue;
                InteractionInstanceParameters p = new InteractionInstanceParameters(iop, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None, InteractionFlags.UserDirected);
                GreyedOutTooltipCallback cb = null;
                return iop.InteractionDefinition.Test(ref p, ref cb) == InteractionTestResult.Pass;
            }
            throw new McpException("repro_beeattack: the box has no Feed interaction");
        }

        static object ReproBeeAttack(Args a)
        {
            RequireLive();
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_beeattack: no active Sim");
            string phase = a.Str("phase", "attack");
            if (phase != "attack") return RbaLater(a, phase, me);
            BeekeepingBox box = FindTarget(a, "target") as BeekeepingBox;
            if (box == null) throw new McpException("repro_beeattack: target is not a BeekeepingBox (Seasons)");
            FieldInfo fTarget = typeof(BeekeepingBox).GetField("mCurrentAttackTarget", kRbaAll);
            FieldInfo fAlarm = typeof(BeekeepingBox).GetField("mAttackEndingAlarm", kRbaAll);
            MethodInfo mEnd = typeof(BeekeepingBox).GetMethod("CheckForBeeAttackEnding", kRbaAll, null, Type.EmptyTypes, null);
            if (fTarget == null || fAlarm == null || mEnd == null) throw new McpException("repro_beeattack: BeekeepingBox attack members not found");
            Dictionary<string, object> r = Util.Obj();
            r["box"] = Util.ObjectName(box);
            Sim s = Sim.MakeRandomSim(box.Position + new Vector3(3f, 0f, 3f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male);
            if (s == null) throw new McpException("repro_beeattack: the game made no Sim");
            r["sim"] = s.FullName;
            sRbaBox = box; sRbaSim = s; sRbaBase = (int[])RbaCounters().Clone();
            try
            {
                AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), box, mEnd);  // bind-ok: concrete private method of a concrete class
                fTarget.SetValue(box, s);
                fAlarm.SetValue(box, s.AddAlarmRepeating(3f, TimeUnit.Seconds, cb, "BeekeepingBox.CheckForBeeAttackEnding", AlarmType.AlwaysPersisted));
                r["test_before"] = RbaFeedTest(box, me);
            }
            finally { s.Destroy(); }
            return r;
        }

        static object RbaLater(Args a, string phase, Sim me)
        {
            if (sRbaBox == null || sRbaSim == null || sRbaBox.HasBeenDestroyed) throw new McpException("repro_beeattack: no attack was set up in this world");
            Dictionary<string, object> r = Util.Obj();
            bool gone = sRbaSim.InteractionQueue == null;  // Sim.Dispose has run
            if (phase == "gone") { r["gone"] = gone; return r; }
            if (phase != "after") throw new McpException("repro_beeattack: phase attack|gone|after");
            FieldInfo fTarget = typeof(BeekeepingBox).GetField("mCurrentAttackTarget", kRbaAll);
            BeekeepingBox box = sRbaBox;
            try
            {
                int[] c = RbaCounters();
                // the fix may have cleared it already: EA asks these tests too
                bool stale = gone && (fTarget.GetValue(box) == (object)sRbaSim || c[12700] + c[12701] > sRbaBase[12700] + sRbaBase[12701]);
                bool after = RbaFeedTest(box, me), cleared = fTarget.GetValue(box) == null;
                int would = c[12703] - sRbaBase[12703], fixd = c[12700] + c[12701] - sRbaBase[12700] - sRbaBase[12701], err = c[12704] - sRbaBase[12704];
                string verdict = err > 0 || !stale ? "NOBUG" : would > 0 && fixd == 0 && !after && !cleared ? "BROKEN" : fixd > 0 && would == 0 && after && cleared ? "FIXED" : "NOBUG";
                r["stale"] = stale; r["test_after"] = after; r["cleared"] = cleared;
                r["line"] = "beeattackstale force (switch " + (ModOn("beeattackstale") == true ? "on" : "off") + "): attacked Sim gone " + gone + ", box keeps it " + !cleared + ", Feed allowed " + after
                    + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            }
            finally
            {
                if (a.Bool("remove", true)) { box.Destroy(); r["removed"] = true; }
                sRbaBox = null; sRbaSim = null; sRbaBase = null;
            }
            return r;
        }
    }
}
