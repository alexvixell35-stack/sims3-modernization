using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Miscellaneous;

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
            KissingBooth booth = FindTarget(a, "target") as KissingBooth;
            if (booth == null) throw new McpException("repro_kissbooth: target is not a KissingBooth (Seasons)");
            booth.SetBoothGender(me.IsFemale);
            Dictionary<string, object> r = Util.Obj();
            r["booth"] = Util.ObjectName(booth);
            r["sim"] = me.FullName;
            r["female"] = booth.IsFemaleVersion;
            r["match"] = booth.IsFemaleVersion == me.IsFemale;
            return r;
        }
    }
}
