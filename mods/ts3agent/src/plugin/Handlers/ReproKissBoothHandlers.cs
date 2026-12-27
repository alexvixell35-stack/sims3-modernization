using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_kissbooth {target: "@label:<kissing booth>"} (repro-1221; forced repro kissretry-forced).
    //   Makes a bought kissing booth one the selected Sim may attend: EA's KissingBooth.SetBoothGender(<the Sim's gender>), the
    //   call EA's own booth setup makes (AttendToKissingBooth's Test wants the booth's gender for a selectable Sim). Nothing else
    //   is changed; the attend itself is queued by the repro's do_interaction step (the real pie menu).
    //   Answer: {"booth":..,"sim":..,"female":<booth now female>,"match":true}.
    public static partial class Handlers
    {
        static void RegisterReproKissBooth() { Dispatcher.Register("repro_kissbooth", ReproKissBooth); }

        static object ReproKissBooth(Args a)
        {
            RequireLive();
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_kissbooth: no active Sim");
            if (a.Bool("pick", false))
            {
                foreach (Sim h in me.Household.Sims)
                    if (h.SimDescription.YoungAdultOrAbove && h.LotCurrent == h.LotHome) { Util.SelectGuard(h, a); PlumbBob.SelectActor(h); break; }
                Dictionary<string, object> p = Util.Obj();
                p["adult"] = Util.ActiveSim() != null && Util.ActiveSim().SimDescription.YoungAdultOrAbove;
                return p;
            }
            KissingBooth booth = FindTarget(a, "target") as KissingBooth;
            if (booth == null) throw new McpException("repro_kissbooth: target is not a KissingBooth (Seasons)");
            booth.SetBoothGender(me.IsFemale);
            Dictionary<string, object> r = Util.Obj();
            r["booth"] = Util.ObjectName(booth);
            r["sim"] = me.FullName;
            r["female"] = booth.IsFemaleVersion;
            r["match"] = booth.IsFemaleVersion == me.IsFemale;
            if (a.Bool("attend", false))
            {
                // EA's own order, straight into the queue: a boxed-in Sim gets no pie menu entry for it
                InteractionDefinition def = (InteractionDefinition)typeof(KissingBooth).GetNestedType("AttendToKissingBooth", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
                    .GetField("Singleton", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public).GetValue(null);
                InteractionInstance ii = def.CreateInstance(booth, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                InteractionInstanceParameters prm = ii.GetInteractionParameters();
                GreyedOutTooltipCallback gt = null;
                r["test"] = ii.InteractionDefinition.Test(ref prm, ref gt).ToString();
                r["queued"] = me.InteractionQueue.Add(ii);
            }
            return r;
        }
    }
}
