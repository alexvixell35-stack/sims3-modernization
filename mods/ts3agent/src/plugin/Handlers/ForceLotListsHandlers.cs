using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Repro for docs/12575 (Sims on a lot and the call box of a lot without a search over every object of the lot).
    // lotlists_force: every lot of the town: the Sims the search gives against the lot's own lists, the call box against the search; then the time of both.
    // Line: "lotlists force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForceLotLists() { Dispatcher.Register("lotlists_force", ForceLotLists); }

        static object ForceLotLists(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120632) throw new McpException("setup: ts3fixes counters missing or too short");
            bool on = ModOn("lotlists") == true;
            int lots = 0, sims = 0, wrongSims = 0, order = 0, boxes = 0, wrongBox = 0, two = 0;
            List<Lot> all = new List<Lot>();
            foreach (Lot lot in LotManager.AllLots) all.Add(lot);
            int w0 = c[120625], f0 = c[120626], e0 = c[120627] + c[120629], s0 = c[120632], b0 = c[120631];
            string first = "";
            foreach (Lot lot in all)
            {
                lots++;
                List<Sim> own = lot.GetAllActors();
                Array got = Sims3.SimIFace.Queries.GetObjects(typeof(Sim), lot.LotId);
                int n = got == null ? 0 : got.Length;
                bool same = n == own.Count, line = true;
                for (int i = 0; i < n; i++)
                {
                    if (!own.Contains((Sim)got.GetValue(i))) same = false;
                    else if (i < own.Count && !ReferenceEquals(own[i], got.GetValue(i))) line = false;
                }
                sims += n;
                if (lot.IsWorldLot) { if (n != 0) wrongSims++; continue; }  // the engine gives none there, the lists are not used
                if (!same) { wrongSims++; if (first.Length == 0) first = " (first: " + (lot.IsWorldLot ? "world lot" : "a lot") + ", search " + n + ", list " + own.Count + ")"; }
                else if (!line) order++;
                Callbox[] real = lot.GetObjects<Callbox>();
                lot.FindCallbox();
                Callbox k = lot.FindCallbox();
                if (real.Length > 0) boxes++;
                if (real.Length > 1) two++;
                if (!ReferenceEquals(k, real.Length > 0 ? real[0] : null)) wrongBox++;
            }
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            foreach (Lot lot in all) if (!lot.IsWorldLot) Sims3.SimIFace.Queries.GetObjects(typeof(Sim), lot.LotId);
            float usSims = w.GetElapsedTimeFloat() / (lots - 1);
            w.Restart();
            foreach (Lot lot in all) if (!lot.IsWorldLot) lot.FindCallbox();
            float usBox = w.GetElapsedTimeFloat() / (lots - 1);
            w.Dispose();
            int would = c[120625] - w0, done = c[120626] - f0, err = c[120627] + c[120629] - e0, viaList = c[120632] - s0, viaBox = c[120631] - b0;
            bool right = wrongSims == 0 && wrongBox == 0 && err == 0 && sims > 0 && boxes > 0;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "lotlists force (switch " + (on ? "on" : "off") + "): " + lots + " lots, Sims " + sims + ", lots with other Sims " + wrongSims + first + ", other order " + order + ", call boxes " + boxes + ", wrong " + wrongBox + ", two on a lot " + two
                + "; " + usSims.ToString("0.0") + " us a Sim search, " + usBox.ToString("0.0") + " us a call box; would " + would + ", from the lists " + viaList + "/" + viaBox + ", errors " + err + "; verdict: "
                + (!right ? "NOBUG" : on ? (viaList > 0 && viaBox > 0 && would == 0 ? "FIXED" : "NOBUG") : (done == 0 && would > 0 ? "BROKEN" : "NOBUG"));
            return r;
        }
    }
}
