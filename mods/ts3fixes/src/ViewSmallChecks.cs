using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of ViewSmall.cs (docs/12616). Real: stones, gems, metals, wildflowers and statues of the town, EA's own route for looking at them.
    // SIMULATED: the played Sim is put a few metres from each and put back afterwards. Nothing is saved.
    public static partial class Fixes
    {
        static string sVwsLine = "";

        static string VwsCounts()
        {
            int[] c = PatchCounters();
            return "would " + kVwsWould + "=" + (c[kVwsWould] > 0 ? 1 : 0) + ", done " + (kVwsWould + 1) + "=" + (c[kVwsWould + 1] > 0 ? 1 : 0) + ", errors " + (kVwsWould + 2) + "=" + c[kVwsWould + 2];
        }

        static int VwsKind(GameObject o)
        {
            if (o is RockGemMetalBase) return 0;
            if (o is Wildflower) return 1;
            return o.GetType().Name.StartsWith("SculptureStatue", StringComparison.Ordinal) || o.GetType().Name.StartsWith("Fountain", StringComparison.Ordinal) ? 2 : -1;
        }

        static Vector3 VwsBeside(Sim s, GameObject o)
        {
            Route q = s.CreateRoute();
            for (int k = 0; k < 16; k++)
            {
                double a = k * Math.PI / 4;
                float m = k < 8 ? 4f : 7f;
                Vector3 p = new Vector3(o.Position.x + (float)Math.Cos(a) * m, 0f, o.Position.z + (float)Math.Sin(a) * m);
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (q.IsPointRoutable(p)) return p;
            }
            return Vector3.Invalid;
        }

        static void VwsRun(Sim s)
        {
            int[] tried = new int[3], ok = new int[3];
            Vector3 home = s.Position, fwd = s.ForwardVector;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || o.RoomId != 0 || o.Level != 0) continue;
                int kind = VwsKind(o);
                if (kind < 0 || tried[kind] >= 4) continue;
                IViewableBase v = o.GetViewable();
                Vector3 at = v == null ? Vector3.Invalid : VwsBeside(s, o);
                if (at == Vector3.Invalid) continue;
                tried[kind]++;
                s.SetPosition(at);
                Simulator.Sleep(0u);
                Route r = ViewObjects.CreateRouteToObject(s, o, v.MinDistanceFromObjectToView, v.MaxDistanceFromObjectToView);
                if (r != null && r.PlanResult.Succeeded()) ok[kind]++;
            }
            s.SetPosition(home);
            s.SetForward(fwd);
            if (tried[0] < 2 || tried[1] < 2 || tried[2] < 1) { sVwsLine = "too few things to look at (" + tried[0] + ", " + tried[1] + ", " + tried[2] + "); verdict: SETUP"; return; }
            bool none = ok[0] == 0 && ok[1] == 0, most = ok[0] * 2 > tried[0] && ok[1] * 2 > tried[1], statue = ok[2] > 0;
            sVwsLine = "a place to look at stones and gems from " + (ok[0] * 2 > tried[0]) + ", at wildflowers " + (ok[1] * 2 > tried[1]) + ", at a statue or fountain " + statue
                + "; verdict: " + (!statue || none == most ? "WRONG" : none ? "BROKEN" : "FIXED");
        }

        public static object ViewSmallCheck(string what)
        {
            string line = "viewsmall " + what + " (switch " + (ShortcutOn("viewsmall") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += VwsCounts();
                else if (what == "order")
                {
                    c[kVwsWould] = c[kVwsWould + 1] = 0;
                    sVwsLine = "not finished; verdict: SETUP";
                    Sim s = Sim.ActiveActor;
                    if (s == null) line += "no played Sim";
                    else
                    {
                        Simulator.AddObject(new LoopTask(delegate
                        {
                            try { VwsRun(s); }
                            catch (ResetException) { throw; }
                            catch (Exception ex) { sVwsLine = "failed: " + ex.GetType().Name + " " + ex.Message; }
                        }));
                        line += "the played Sim looks for a place near each thing";
                    }
                }
                else line += sVwsLine;
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
