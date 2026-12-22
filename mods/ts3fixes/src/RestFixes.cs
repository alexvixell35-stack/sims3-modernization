using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Pinball after a reset, and a lifeguard survey that can hang (docs/7903). Two switches, ON by default. No tuning value changes.
    // [verified, decompiled] each. Counters: would / fixed / errors.
    //   pinballreset   [67150-67152] a Sim reset at a pinball machine leaves its music on and its player record in the machine; the next
    //     player gets that record, and with no balls left on it the game never ends. Both store machines.
    //   panicswimyield [67153-67155] a swimmer of the lifeguard's survey looks for a place in the water without letting time pass.
    // 67156-67169 spare.
    public static partial class Fixes
    {
        const int kLnrPin = 67150, kLnrSwim = 67153;
        const BindingFlags kLnrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static bool LnrAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: how many old player records are in the machine when a single player has just sat down? count includes his own.
        internal static int LnrStale(int count, bool two) { return two || count < 2 ? 0 : count - 1; }
        // Pure: did this pass of a search take no time?
        internal static bool LnrIdlePass(bool sameTask, long last, long now) { return sameTask && last == now; }

        static void ApplyRestFixes()
        {
            if (ShortcutOn("pinballreset"))
            {
                Patch(typeof(PinballMachine.Play), "RouteToPinballMachine", Type.EmptyTypes, typeof(LnrPinHook), "RouteHook", "RouteOrig");
                Patch(typeof(PinballMachine.Play), "Cleanup", Type.EmptyTypes, typeof(LnrPinHook), "CleanHook", "CleanOrig");
                Patch(typeof(PinballMachineDecades.Play), "RouteToPinballMachine", Type.EmptyTypes, typeof(LnrDecadesHook), "RouteHook", "RouteOrig");
                Patch(typeof(PinballMachineDecades.Play), "Cleanup", Type.EmptyTypes, typeof(LnrDecadesHook), "CleanHook", "CleanOrig");
            }
            if (ShortcutOn("panicswimyield"))
                Patch(typeof(World), "FindNearbyPointToSwimTo", new Type[] { typeof(Vector3), typeof(float), typeof(float), typeof(Vector3).MakeByRefType() }, typeof(LnrSwimHook), "SwimHook", "SwimOrig");
        }

        static void LnrDropOld(Type play, Type machine, InteractionInstance i)
        {
            System.Collections.IList players = (System.Collections.IList)machine.GetField("mPlayers", kLnrAll).GetValue(i.Target);
            int old = LnrStale(players.Count, i.LinkedInteractionInstance != null);
            if (old == 0 || !LnrAct("pinballreset", kLnrPin)) return;
            for (int n = 0; n < old; n++) players.RemoveAt(0);  // EA has added the new player at the end and then takes the first
            play.GetField("mCurrentPlayer", kLnrAll).SetValue(i, players[0]);
        }

        static void LnrStopSound(Type play, object i)
        {
            FieldInfo f = play.GetField("mSoundHandle", kLnrAll);
            ObjectSound s = (ObjectSound)f.GetValue(i);
            if (s == null || !LnrAct("pinballreset", kLnrPin)) return;
            s.Dispose();
            f.SetValue(i, null);
        }

        public class LnrPinHook
        {
            public bool RouteHook()
            {
                bool r = RouteOrig();
                if (r) LnrDropOld(typeof(PinballMachine.Play), typeof(PinballMachine), (InteractionInstance)(object)this);
                return r;
            }
            public bool RouteOrig() { return false; }
            public void CleanHook() { LnrStopSound(typeof(PinballMachine.Play), this); CleanOrig(); }
            public void CleanOrig() { }
        }

        public class LnrDecadesHook
        {
            public bool RouteHook()
            {
                bool r = RouteOrig();
                if (r) LnrDropOld(typeof(PinballMachineDecades.Play), typeof(PinballMachineDecades), (InteractionInstance)(object)this);
                return r;
            }
            public bool RouteOrig() { return false; }
            public void CleanHook() { LnrStopSound(typeof(PinballMachineDecades.Play), this); CleanOrig(); }
            public void CleanOrig() { }
        }

        static ObjectGuid sLnrTask;
        static long sLnrTick;
        public class LnrSwimHook
        {
            // Two callers: the survey's swimmer, who asks in a loop, and Swim Around, which asks once.
            public static bool SwimHook(Vector3 from, float distance, float depth, ref Vector3 to)
            {
                ObjectGuid me = Simulator.CurrentTask;
                if (LnrIdlePass(me == sLnrTask, sLnrTick, SimClock.CurrentTicks) && Simulator.CheckYieldingContext(false) && LnrAct("panicswimyield", kLnrSwim)) Simulator.Sleep(1u);
                sLnrTask = me;
                sLnrTick = SimClock.CurrentTicks;
                return SwimOrig(from, distance, depth, ref to);
            }
            public static bool SwimOrig(Vector3 from, float distance, float depth, ref Vector3 to) { return false; }
        }
    }
}
