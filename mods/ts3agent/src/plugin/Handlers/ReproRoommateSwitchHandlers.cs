using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Set-up step of the forced repro roommateswitch-forced (docs/2131, fix roommateswitch(hh) in ts3fixes RoommateSwitch.cs).
    // Test set-up only: every change is EA's own RoommateManager call (the one per-world service, Household.RoommateManager);
    // the household switch itself is the switch_household step (Edit Town's Change Active Household).
    public static partial class Handlers
    {
        static void RegisterReproRoommateSwitch() { Dispatcher.Register("repro_roommateswitch", ReproRoommateSwitch); }

        static readonly FieldInfo sRrsList = typeof(RoommateManager).GetField("mRoommates", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // repro_roommateswitch {op}: op =
        //   setup: the active household starts accepting roommates with a cap of 1 (StartAcceptingRoommates(1, hh)) and a new
        //          NPC young adult (Sim.MakeRandomSim on its home lot) becomes its roommate (AddRoommate: joins the household).
        //          The cap 1 keeps EA's RoommateValidation from moving anyone else in. Answer {household, roommate} + state.
        //   validate: EA's daily alarm callback RoommateManager.RoommateValidation, called now.
        //   kick: EA's RoommateManager.KickExistingRoommates (the phone's "stop accepting, kick").
        //   end: EA's StopAcceptingRoommates(true) (cleanup, run with the roommates' household active again).
        //   state: {active, roommates, in_active, in_other, accepting}.
        static object ReproRoommateSwitch(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            RoommateManager m = Household.RoommateManager;
            if (m == null) throw new McpException("repro_roommateswitch: no RoommateManager");
            Household act = Household.ActiveHousehold;
            if (op == "setup")
            {
                if (act == null || act.LotHome == null) throw new McpException("repro_roommateswitch: no active household with a home");
                m.StartAcceptingRoommates(1, act);
                Sim s = Sim.MakeRandomSim(act.LotHome.GetCenterPosition(), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
                if (s == null) throw new McpException("repro_roommateswitch: the game made no Sim");
                r["added"] = m.AddRoommate(s.SimDescription, act);
                r["household"] = act.Name; r["roommate"] = s.FullName;
            }
            else if (op == "validate") m.RoommateValidation();
            else if (op == "kick") m.KickExistingRoommates();
            else if (op == "end") m.StopAcceptingRoommates(true);
            else if (op != "state") throw new McpException("repro_roommateswitch: op setup|validate|kick|end|state");
            int inA = 0, inO = 0;
            List<ulong> ids = sRrsList == null ? null : sRrsList.GetValue(m) as List<ulong>;
            if (ids != null)
                foreach (ulong id in ids)
                {
                    SimDescription sd = SimDescription.Find(id);
                    if (sd == null || sd.Household == null) continue;
                    if (sd.Household == act) inA++; else inO++;
                }
            r["active"] = act != null ? act.Name : "";
            r["roommates"] = ids == null ? -1 : ids.Count;
            r["in_active"] = inA; r["in_other"] = inO;
            r["accepting"] = m.AcceptingRoommates;
            return r;
        }
    }
}
