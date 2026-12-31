using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of OrderNoWhine.cs (docs/12618). Real: the Sim's own loop, EA's very hungry moodlet and animation, EA's Go Here order.
    // SIMULATED: hunger is set low and the clocks of the complaints are set to "due" in the moment the order is given.
    public static partial class Fixes
    {
        static string sOnwLine = "";

        static void OnwRun(Sim s)
        {
            int[] c = PatchCounters();
            for (int i = 0; i < 40 && (s.InteractionQueue.Count > 0 || s.Posture != s.Standing); i++) { s.InteractionQueue.CancelAllInteractions(); Simulator.Sleep(30u); }
            if (s.InteractionQueue.Count > 0) { sOnwLine = "the Sim does not get free; verdict: SETUP"; return; }
            s.Motives.SetValue(CommodityKind.Hunger, -80f);
            if (!s.BuffManager.HasElement(BuffNames.VeryHungry)) s.BuffManager.AddElement(BuffNames.VeryHungry, Origin.None);
            Vector3 to = Vector3.Invalid;
            Route q = s.CreateRoute();
            for (int k = 0; k < 16 && to == Vector3.Invalid; k++)
            {
                Vector3 p = new Vector3(s.Position.x + (float)Math.Cos(k * Math.PI / 8) * 5f, 0f, s.Position.z + (float)Math.Sin(k * Math.PI / 8) * 5f);
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (q.IsPointRoutable(p)) to = p;
            }
            Terrain.GoHere go = Terrain.GoHere.SameLotSingleton.CreateInstance(Terrain.Singleton, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Terrain.GoHere;
            if (go == null || to == Vector3.Invalid) { sOnwLine = "no place to walk to; verdict: SETUP"; return; }
            go.SetDestination(to, Terrain.GoHere.DestinationType.OnTerrain);
            // from here to the queue without a pause: the next thing the Sim's loop sees is the order and a complaint that is due
            TimedIdleAnimationTrack[] t = (TimedIdleAnimationTrack[])typeof(IdleManager).GetField("mDistressTimed", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(s.IdleManager);
            foreach (TimedIdleAnimationTrack x in t) x.ResetTimer(-1f);
            c[kOnwWould] = c[kOnwWould + 1] = 0;
            sOnwTestTicks = 0; sOnwTestSim = s;
            long from = SimClock.CurrentTicks;
            bool queued = s.InteractionQueue.Add(go), began = false;
            for (int i = 0; i < 600 && !began; i++) { Simulator.Sleep(1u); began = s.InteractionQueue.RunningInteraction == go; if (!began && !s.InteractionQueue.HasInteraction(go)) break; }
            long after = SimClock.CurrentTicks - from;
            sOnwTestSim = null;
            bool waited = sOnwTestTicks > 5, held = c[kOnwWould + 1] > 0;
            sOnwLine = "the order had to wait for a complaint: " + waited + ", complaint put off: " + held + "; ticks in the complaint " + sOnwTestTicks + ", until the order began " + after + (queued && began ? "" : " (NOT begun)")
                + "; verdict: " + (!queued || !began || waited == held ? "WRONG" : waited ? "BROKEN" : "FIXED");
        }

        public static object OrderNoWhineCheck(string what)
        {
            string line = "ordernowhine " + what + " (switch " + (ShortcutOn("ordernowhine") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kOnwWould + "=" + (c[kOnwWould] > 0 ? 1 : 0) + ", done " + (kOnwWould + 1) + "=" + (c[kOnwWould + 1] > 0 ? 1 : 0) + ", errors " + (kOnwWould + 2) + "=" + c[kOnwWould + 2];
                else if (what == "order")
                {
                    sOnwLine = "not finished; verdict: SETUP";
                    Sim s = Sim.ActiveActor;
                    if (s == null) line += "no played Sim";
                    else
                    {
                        Simulator.AddObject(new LoopTask(delegate
                        {
                            try { OnwRun(s); }
                            catch (ResetException) { throw; }
                            catch (Exception ex) { sOnwLine = "failed: " + ex.GetType().Name + " " + ex.Message; }
                        }));
                        line += "a very hungry Sim gets an order";
                    }
                }
                else line += sOnwLine;
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
