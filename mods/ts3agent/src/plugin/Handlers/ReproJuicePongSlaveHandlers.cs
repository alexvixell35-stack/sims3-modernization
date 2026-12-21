using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    public static partial class Handlers
    {
        static void RegisterReproJuicePongSlave() { Dispatcher.Register("repro_juicepongslave", ReproJuicePongSlave); }

        // repro_juicepongslave {table: "@label:<x>" (a placed PingPongTable)} (repro juicepongslave-forced, docs/2144): builds the
        // state EA's PingPongTable.PlayJuicePong.Run leaves when the master is cancelled before it queues the partner's linked
        // interaction: two new adult NPC Sims next to the table, the master's PlayJuicePong (EA's Singleton.CreateInstance) with
        // Master / Slave / isMaster set as Run sets them and both Sims on the table's use list (EA's AddToUseList), then EA's own
        // PlayJuicePong.Cleanup of the master. Cleanup removes only its Actor, so the partner stays on the use list unless the
        // fix takes it off. The switch is flipped by the repro's patches steps, not here. Afterwards the step takes the partner
        // off the list itself if it is still there and destroys both Sims, so each arm starts clean.
        // Answer: {"line":"repro_juicepongslave partner_left=<true|false> inuse_after=<bool>", partner_left, inuse_after}.
        static object ReproJuicePongSlave(Args a)
        {
            RequireLive();
            PingPongTable table = Resolve(a.Str("table")) as PingPongTable;
            if (table == null) throw new McpException("repro_juicepongslave: table is not a PingPongTable: " + a.Str("table"));
            FieldInfo fMaster = typeof(PingPongTable.PlayJuicePong).GetField("isMaster", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (fMaster == null) throw new McpException("repro_juicepongslave: PlayJuicePong.isMaster not found");
            foreach (Sim s in new List<Sim>(table.ActorsUsingMe)) table.RemoveFromUseList(s);
            Sim master = Sim.MakeRandomSim(table.Position + new Vector3(2f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female);
            Sim partner = Sim.MakeRandomSim(table.Position + new Vector3(-2f, 0f, 0f), CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male);
            if (master == null || partner == null) throw new McpException("repro_juicepongslave: the game made no Sim");
            Dictionary<string, object> r = Util.Obj();
            try
            {
                PingPongTable.PlayJuicePong ji = PingPongTable.PlayJuicePong.Singleton.CreateInstance(table, master,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as PingPongTable.PlayJuicePong;
                if (ji == null) throw new McpException("repro_juicepongslave: CreateInstance made no PlayJuicePong");
                ji.Master = master;
                ji.Slave = partner;
                fMaster.SetValue(ji, true);
                table.AddToUseList(master);
                table.AddToUseList(partner);
                ji.Cleanup();
                bool left = table.IsActorUsingMe(partner);
                bool inUse = table.InUse;
                r["partner_left"] = left;
                r["inuse_after"] = inUse;
                r["line"] = "repro_juicepongslave partner_left=" + (left ? "true" : "false") + " inuse_after=" + (inUse ? "true" : "false");
            }
            finally
            {
                if (table.IsActorUsingMe(partner)) table.RemoveFromUseList(partner);
                if (table.IsActorUsingMe(master)) table.RemoveFromUseList(master);
                foreach (Sim s in new Sim[] { master, partner })
                {
                    try { SimDescription sd = s.SimDescription; s.Destroy(); if (sd != null) sd.Dispose(); } catch (Exception) { }
                }
            }
            return r;
        }
    }
}
