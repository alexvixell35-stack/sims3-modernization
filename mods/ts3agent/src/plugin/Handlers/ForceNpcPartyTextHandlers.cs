using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // npcpartytext_force (repro npcpartytext-force, docs/3605): an NPC party invitation text that is cancelled before it is read.
    //   {op: "setup"}  EA's Phone.PushReceiveTextInteraction on the active Sim's own phone, as PhoneService.ReceiveText does for
    //                  NpcParty's "starting soon" text, with a test callback in place of DoPartyStartingSoon (no party is
    //                  touched), then removes the queued "Receive Text" the way a player cancel does.
    //   (the queue waits past EA's kTimeoutForMissedNpcPartyPhoneCall, 15 sim-minutes)
    //   {op: "read"}   line "npcpartytext force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                  BROKEN = the callback never ran and would counted; FIXED = it ran once at the deadline and fixed counted.
    public static partial class Handlers
    {
        static void RegisterForceNpcPartyText() { Dispatcher.Register("npcpartytext_force", ForceNpcPartyText); }

        static int sNptfRuns;
        static bool sNptfSet, sNptfRemoved;
        static int[] sNptfBase;
        const int kNptfWould = 35250, kNptfFixed = 35251, kNptfErr = 35255;

        static int[] NptfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kNptfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void NptfCallback() { sNptfRuns++; }

        static object ForceNpcPartyText(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim active = Sim.ActiveActor;
                if (active == null || active.SimDescription == null) throw new McpException("npcpartytext_force: no active Sim");
                Phone phone = active.Inventory.Find<IPhone>() as Phone;
                if (phone == null) throw new McpException("npcpartytext_force: the active Sim has no phone");
                sNptfRuns = 0;
                sNptfBase = (int[])NptfCounters().Clone();
                NpcParty.CallInvitationToNpcPartyCallback cb = NptfCallback;
                phone.PushReceiveTextInteraction(active.SimDescription, active, PhoneTextingAnimStates.ReceiveJoy, null, null, cb);
                sNptfRemoved = false;
                foreach (InteractionInstance ii in new List<InteractionInstance>(active.InteractionQueue.InteractionList))
                {
                    Phone.ViewText vt = ii as Phone.ViewText;
                    if (vt == null || vt.StandardEntryCalled) continue;
                    active.InteractionQueue.RemoveInteractionByRef(vt);  // the player's cancel, before it is read
                    sNptfRemoved = true;
                }
                sNptfSet = true;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = active.FullName; r["removed"] = sNptfRemoved; r["case"] = sNptfRemoved;
                return r;
            }
            if (op != "read") throw new McpException("npcpartytext_force: op setup|read");
            if (!sNptfSet) throw new McpException("npcpartytext_force: run op setup first");
            int[] c = NptfCounters();
            int would = c[kNptfWould] - sNptfBase[kNptfWould], fix = c[kNptfFixed] - sNptfBase[kNptfFixed], err = c[kNptfErr] - sNptfBase[kNptfErr];
            bool? on = ModOn("npcpartytext");
            string verdict = err > 0 || !sNptfRemoved ? "NOBUG" : sNptfRuns == 0 && would > 0 ? "BROKEN" : sNptfRuns == 1 && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "npcpartytext force (switch " + (on == true ? "on" : "off") + "): invitation text cancelled before it was read; callback runs "
                + sNptfRuns + "; would " + would + ", run at deadline " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_35250"] = would; res["fixed_35251"] = fix; res["errors_35255"] = err;
            return res;
        }
    }
}
