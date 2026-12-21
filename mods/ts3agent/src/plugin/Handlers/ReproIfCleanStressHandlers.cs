using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // repro_ifcleanstress {} (repro-1221; forced repro ifcleanstress-forced).
    //   Queues one chained link of EA's Generations cleaning chain on the selected Sim: OccultImaginaryFriend+
    //   ImaginaryFriendCleanHouse.Singleton.CreateInstance(me, me, user priority, autonomous false, cancellableByPlayer true),
    //   exactly as ImaginaryFriendCleanHouse.Run re-adds itself after a successful push (its Definition.Test is always
    //   true and Run does not read the occult). The repro puts the Sim in motive distress first with set_motive, so
    //   Motives.StressExitCheck is true when the link runs; ts3fixes' Run hook judges it there.
    //   Answer: {"queued":true,"chained":true,"stress":<StressExitCheck() now>}. queued false = hollow.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproIfCleanStress() { Dispatcher.Register("repro_ifcleanstress", ReproIfCleanStress); }

        static object ReproIfCleanStress(Args a)
        {
            RequireLive();
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_ifcleanstress: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            InteractionInstance ii = OccultImaginaryFriend.ImaginaryFriendCleanHouse.Singleton.CreateInstance(me, me,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            r["queued"] = ii != null && me.InteractionQueue.Add(ii);
            r["chained"] = ii != null && ii.CancellableByPlayer;
            r["stress"] = me.Motives != null && me.Motives.StressExitCheck();
            return r;
        }
    }
}
