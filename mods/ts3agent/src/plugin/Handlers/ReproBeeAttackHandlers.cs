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
    //   4. EA's Feed definition Test is run once for the active Sim (InteractionDefinition.Test); ts3fixes' hook judges it there.
    //   Answer: {"box":..,"sim":..,"test_before":false,"destroyed":true,"stale":true,"test_after":<Feed Test passes>,"removed":true}.
    //   test_before false = EA refused while the attack was live (else the repro is hollow). The switch itself is flipped by the
    //   repro's `patches` steps, never here. remove (default true) destroys the box at the end.
    public static partial class Handlers
    {
        static void RegisterReproBeeAttack() { Dispatcher.Register("repro_beeattack", ReproBeeAttack); }

        const BindingFlags kRbaAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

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
            try
            {
                AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), box, mEnd);  // bind-ok: concrete private method of a concrete class
                fTarget.SetValue(box, s);
                fAlarm.SetValue(box, s.AddAlarmRepeating(3f, TimeUnit.Seconds, cb, "BeekeepingBox.CheckForBeeAttackEnding", AlarmType.AlwaysPersisted));
                r["test_before"] = RbaFeedTest(box, me);
                s.Destroy();
                r["destroyed"] = s.HasBeenDestroyed;
                r["stale"] = fTarget.GetValue(box) == (object)s;
                r["test_after"] = RbaFeedTest(box, me);
                r["cleared"] = fTarget.GetValue(box) == null;
            }
            finally
            {
                if (!s.HasBeenDestroyed) s.Destroy();
                if (a.Bool("remove", true) && !box.HasBeenDestroyed) { box.Destroy(); r["removed"] = true; }
            }
            return r;
        }
    }
}
