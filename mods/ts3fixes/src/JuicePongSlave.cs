using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Fixes
{
    // juicepongslave (tuning kJuicePongSlave, default off; docs/2144). EA bug fix [verified, decompiled + ilspycmd]:
    // PingPongTable.PlayJuicePong.Run (the master's run) puts both Master and Slave on the table's use list, then creates
    // the partner's linked PlayJuicePong only `if (isMaster && !Actor.HasExitReason())` and queues it with
    // Slave.InteractionQueue.AddNext without checking the result. Each Cleanup removes only its own Actor. When the master is
    // cancelled before that line, or AddNext refuses the partner's interaction, the partner stays on the use list for good:
    // the table's InUse stays true and every other Sim gets "table in use" (PlayJuicePong and PlayPingPong both test it)
    // until the table or that Sim is reset. EA's own PlayPingPong.Run removes mSimY when AddNext fails (the intent).
    // Fix: after the master's Cleanup, a partner still on the use list with no interaction on this table left in its queue is
    // removed (EA's RemoveFromUseList). A live partner interaction cleans itself up as EA does. Every lot (nothing moved).
    // Counters [10754] partners removed, [10755] errors (EA's Cleanup ran as is), [16150] would remove (switch off).
    public static partial class Fixes
    {
        static FieldInfo sJpsMaster;

        static void ApplyJuicePongSlave()
        {
            sJpsMaster = typeof(PingPongTable.PlayJuicePong).GetField("isMaster", kInstAll);
            if (sJpsMaster == null) { AppliedLog().Add("juicepongslave: PlayJuicePong.isMaster not found, not patched"); return; }
            Patch(typeof(PingPongTable.PlayJuicePong), "Cleanup", typeof(JpsHook), "CleanupHook", "CleanupOrig");
        }

        static bool JpsHasTableInteraction(Sim s, PingPongTable table)
        {
            if (s.InteractionQueue == null) return false;
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                if (ii != null && ii.Target == table) return true;
            return false;
        }

        // on = juicepongslave; off: the same read-only detection, counted as would-fix [16150], EA's state untouched.
        static void JpsAfter(PingPongTable.PlayJuicePong ji, bool on)
        {
            try
            {
                if (ji == null || sJpsMaster == null) return;
                Sim slave = ji.Slave;
                PingPongTable table = ji.Target;
                if (slave == null || table == null || slave == ji.Actor) return;
                bool isMaster = (bool)sJpsMaster.GetValue(ji);
                bool inList = isMaster && table.IsActorUsingMe(slave);
                if (!JuicePongSlaveCore.Remove(true, isMaster, inList, inList && JpsHasTableInteraction(slave, table))) return;
                if (!on) { PatchCounters()[16150]++; return; }
                table.RemoveFromUseList(slave);
                PatchCounters()[10754]++;
            }
            catch (Exception) { PatchCounters()[10755]++; }
        }

        // Agent check (repro juicepongslave-check): hook in place, switch and counters. The live case is a juice pong game
        // whose partner never gets its interaction (master cancelled at once, or the partner's queue refuses it).
        public static string JuicePongSlaveCheck(string what)
        {
            int[] c = PatchCounters();
            return "juicepongslave " + what + ": hooks=" + EpSwapCount(typeof(JpsHook)) + "/1 switch=" + (ShortcutOn("juicepongslave") ? 1 : 0)
                + " removed=" + c[10754] + " would=" + c[16150] + " errors=" + c[10755];
        }

        // Swapped onto PingPongTable+PlayJuicePong.Cleanup: `this` is EA's interaction.
        public class JpsHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                JpsAfter((PingPongTable.PlayJuicePong)(object)this, ShortcutOn("juicepongslave"));
            }
            public void CleanupOrig() { } // receives PingPongTable+PlayJuicePong.Cleanup
        }
    }
}
