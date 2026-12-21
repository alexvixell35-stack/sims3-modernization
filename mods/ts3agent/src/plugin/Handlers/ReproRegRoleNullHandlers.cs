using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_regrolenull {remove?: true} (repro-1221; forced repro regrolenull-forced).
    //   Builds "a register purchase queued on a tender with no role" with EA's own types only:
    //   1. Sim.MakeRandomSim (adult NPC, not in the active household) 2 m from the active Sim; a fresh NPC has no AssignedRole.
    //   2. EA's ShoppingRegister.BuyItemsWithRegister (BuyItemsSingleton.CreateInstance, the tender as Target, user priority)
    //      added to the active Sim's queue, as a click on a register tender's "Buy" does. Its Run (master side, same lot)
    //      calls TryGetRegister(Target) on the role-less tender: EA's `role == null && role.RoleGivingObject == null` throws
    //      there; ts3fixes' hook judges it first.
    //   Answer: {"tender":<name>,"role_null":true,"queued":true}. role_null false or queued false = hollow.
    //   remove: true destroys the NPCs this step made instead (cleanup). The switch is flipped by the repro's `patches` steps.
    public static partial class Handlers
    {
        static readonly List<Sim> sRrnMade = new List<Sim>();

        static void RegisterReproRegRoleNull() { Dispatcher.Register("repro_regrolenull", ReproRegRoleNull); }

        static object ReproRegRoleNull(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("remove", false))
            {
                int n = 0;
                foreach (Sim s in sRrnMade) if (s != null && !s.HasBeenDestroyed) { s.Destroy(); n++; }
                sRrnMade.Clear();
                r["removed"] = n;
                return r;
            }
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_regrolenull: no active Sim");
            Sim t = Sim.MakeRandomSim(me.Position + new Vector3(2f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
            if (t == null) throw new McpException("repro_regrolenull: the game made no Sim");
            sRrnMade.Add(t);
            r["tender"] = t.FullName;
            r["role_null"] = t.SimDescription != null && t.SimDescription.AssignedRole == null;
            InteractionInstance ii = ShoppingRegister.BuyItemsWithRegister.BuyItemsSingleton.CreateInstance(t, me,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            r["queued"] = ii != null && me.InteractionQueue.Add(ii);
            return r;
        }
    }
}
