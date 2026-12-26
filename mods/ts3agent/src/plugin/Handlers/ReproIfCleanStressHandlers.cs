using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;

namespace Ts3Agent
{
    // repro_ifcleanstress {} (forced repro ifcleanstress-forced, docs/2265). SIMULATED, one command: a chained link of EA's Generations
    // cleaning chain (created as ImaginaryFriendCleanHouse.Run re-adds it: cancellable by the player) is made the running head of an
    // adult NPC's emptied queue, Fun is put at its minimum, and EA's Run is called on it. EA's Motives.StressExitCheck reads the Sim's
    // current interaction, so without a running one it throws (what the earlier version of this repro did).
    //   BROKEN = Run went past the stress (no ExitReason.MoodFailure), would-fix counted; FIXED = EA's stress exit ended the link.
    // Queue, exit reasons and Fun are put back before the command returns. The switch is flipped by the repro's `patches` steps.
    public static partial class Handlers
    {
        delegate bool IfcRun();
        const BindingFlags kIfcAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterReproIfCleanStress() { Dispatcher.Register("repro_ifcleanstress", ReproIfCleanStress); }

        static FieldInfo IfcField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kIfcAll);
            if (f == null) throw new McpException("repro_ifcleanstress: " + t.Name + "." + name + " not found");
            return f;
        }

        static Sim IfcPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.CurrentInteraction == null
                    && s.HasNoExitReason() && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Motives != null && s.Motives.HasMotive(CommodityKind.Fun)) return s;
            throw new McpException("repro_ifcleanstress: no idle adult NPC on a lot");
        }

        static object ReproIfCleanStress(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 12482) throw new McpException("repro_ifcleanstress: ts3fixes counters 12480-12482 missing");
            MethodInfo run = typeof(OccultImaginaryFriend.ImaginaryFriendCleanHouse).GetMethod("Run", kIfcAll, null, Type.EmptyTypes, null);
            MethodInfo removed = typeof(InteractionInstance).GetMethod("OnRemovedFromQueue", kIfcAll);
            FieldInfo fList = IfcField(typeof(InteractionQueue), "mInteractionList"), fActive = IfcField(typeof(InteractionQueue), "mIsHeadInteractionActive"), fExit = IfcField(typeof(Sim), "mExitReason");
            if (run == null || removed == null) throw new McpException("repro_ifcleanstress: Run or OnRemovedFromQueue not found");
            Sim sim = IfcPick();
            InteractionQueue q = sim.InteractionQueue;
            InteractionInstance link = OccultImaginaryFriend.ImaginaryFriendCleanHouse.Singleton.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (link == null || link.InteractionObjectPair.Tuning == null) throw new McpException("repro_ifcleanstress: no link or no tuning for it (Generations)");
            if (!link.InteractionObjectPair.Tuning.mTradeoff.StressExit) throw new McpException("repro_ifcleanstress: the link's tuning has no StressExit, so EA's stress exit can never fire");

            object list = fList.GetValue(q), active = fActive.GetValue(q), exit = fExit.GetValue(sim);
            float fun = sim.Motives.GetValue(CommodityKind.Fun);
            List<InteractionInstance> own = new List<InteractionInstance>();
            own.Add(link);
            int w0 = c[12481], s0 = c[12480], e0 = c[12482];
            string error = null;
            bool result = false, mood = false;
            try
            {
                fList.SetValue(q, own);
                fActive.SetValue(q, true);
                sim.Motives.SetValue(CommodityKind.Fun, sim.Motives.GetMin(CommodityKind.Fun));
                try { result = ((IfcRun)Delegate.CreateDelegate(typeof(IfcRun), link, run))(); }  // bind-ok: harness only, protected in EA's assembly
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { error = x.GetType().Name; }
                mood = sim.HasExitReason(ExitReason.MoodFailure);
            }
            finally
            {
                fList.SetValue(q, list);
                fActive.SetValue(q, active);
                fExit.SetValue(sim, exit);
                sim.Motives.SetValue(CommodityKind.Fun, fun);
                foreach (InteractionInstance ii in own) if (ii != link) ((Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), ii, removed))(false);  // bind-ok: harness only, internal in EA's assembly
                q.FireQueueChanged();
            }
            int would = c[12481] - w0, stopped = c[12480] - s0, errors = c[12482] - e0;
            string verdict = error != null || errors > 0 ? "NOBUG" : would > 0 && stopped == 0 && !mood ? "BROKEN" : stopped > 0 && would == 0 && mood && !result ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "ifcleanstress force (switch " + (ModOn("ifcleanstress") == true ? "on" : "off") + "): stressed Sim's chained cleaning link " + (mood ? "ended by EA's stress exit" : "ran on without the stress exit")
                + ", Run returned " + result + (error == null ? "" : ", threw " + error) + "; would " + would + ", stopped " + stopped + ", errors " + errors + "; verdict: " + verdict;
            return r;
        }
    }
}
