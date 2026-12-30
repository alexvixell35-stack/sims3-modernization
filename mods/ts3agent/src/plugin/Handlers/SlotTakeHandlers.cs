using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // slot_take {lots?: ["<decimal lot id>", ...] (fallback), pick?: 2, seconds?: 240, status?: true} (TEST-ONLY, harness repros clouded-epvenue-*-slot / save-pending, docs/405 §10).
    // The re-cloud job slot (sRcJob) is shared. The EP-venue queue (EvrStep) hands a lot and reads its answer one CbStep after the job
    // ended; the collision (counter 9580, and "answer lost to" on the old code) needs another job to begin in between, which the
    // second pass only did by timing. This task makes it certain: each time an EP-venue job has ended (sEvrJob set, sRcJob null) it
    // begins the next listed lot through the harness op "recloud:0x<id>" (RcHarness: the same refusals as any re-cloud, household /
    // selected / unknown-scope lots stay refused). Off until a repro step calls it; reads and calls ts3fixes by reflection only,
    // so the same agent runs against the control (rc1219d) and the fixed ts3fixes. A new call replaces the previous watcher.
    public static partial class Handlers
    {
        static void RegisterSlotTake() { Dispatcher.Register("slot_take", SlotTake); }

        static int sStGen;
        static readonly List<string> sStLog = new List<string>();
        static readonly List<ulong> sStHeldVenue = new List<ulong>();
        static int sStTook, sStTried, sStCands, sStWant;
        static bool sStDone, sStTimedOut;
        static string sStLots = "";

        static object StGet(string member) { try { return Resolve("Ts3Fixes.Fixes." + member); } catch (Exception) { return null; } }

        static void StAddIds(object o, List<ulong> into)
        {
            System.Collections.IEnumerable e = o as System.Collections.IEnumerable;
            if (e == null || o is string) return;
            foreach (object x in e) { try { into.Add(Convert.ToUInt64(x)); } catch (Exception) { } }
        }

        static object StStatus()
        {
            Dictionary<string, object> r = Util.Obj();
            r["took"] = sStTook; r["held"] = sStHeldVenue.Count; r["same"] = SlotTakeCore.SameMax(sStHeldVenue);
            r["tried"] = sStTried; r["candidates"] = sStCands; r["want"] = sStWant; r["done"] = sStDone;
            r["taken"] = sStLots;
            r["refused"] = string.Join(" | ", sStLog.ToArray());
            r["fail"] = SlotTakeCore.Fail(sStCands, sStTried, sStHeldVenue.Count, SlotTakeCore.SameMax(sStHeldVenue), sStWant, sStTimedOut || sStDone);
            return r;
        }

        // slot_take {lots?: [fallback lot ids], pick?: N (default 2: held takes wanted for ONE venue lot), seconds?: 240, status?: true}
        // The lots are picked at run time (vacant, not the venue lot, not in the second-pass feed or the ep-venue queue); "lots" is only the
        // fallback behind them. status:true reads the result (took / held / same / tried / fail) without the diag channel.
        static object SlotTake(Args a)
        {
            RequireLive();
            if (a.Bool("status", false)) return StStatus();
            List<object> given = a.List("lots");
            int gen = ++sStGen, seconds = Math.Max(10, (int)a.Long("seconds", 240)), want = Math.Max(1, (int)a.Long("pick", 2));
            sStLog.Clear(); sStHeldVenue.Clear(); sStTook = 0; sStTried = 0; sStDone = false; sStTimedOut = false; sStLots = ""; sStWant = want;
            List<ulong> fallback = new List<ulong>(), vacant = new List<ulong>();
            if (given != null) foreach (object o in given) fallback.Add(ulong.Parse(Convert.ToString(o)));
            foreach (Lot lot in LotManager.AllLots)
                if (lot != null && !lot.IsWorldLot && lot.Household == null) vacant.Add(lot.LotId);
            List<ulong> excl = new List<ulong>();
            StAddIds(StGet("sCb2Feed"), excl); StAddIds(StGet("sEvrQueue"), excl); StAddIds(StGet("sEvrKept"), excl);
            try { object f = StGet("sCb2FeedLot"); if (f != null) excl.Add(Convert.ToUInt64(f)); } catch (Exception) { }
            List<ulong> order = SlotTakeCore.Order(vacant, excl, fallback);
            sStCands = order.Count;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                int t0 = System.Environment.TickCount, next = 0;
                try
                {
                    while (gen == sStGen && System.Environment.TickCount - t0 < seconds * 1000 && next < order.Count && SlotTakeCore.SameMax(sStHeldVenue) < want)
                    {
                        if (StGet("sEvrJob") as string != null && StGet("sRcJob") as string == null)
                        {
                            ulong venue = 0;
                            try { venue = Convert.ToUInt64(StGet("sEvrRunning")); } catch (Exception) { }
                            string op = null;
                            while (next < order.Count)   // a refusal tries the next candidate in the same step
                            {
                                ulong id = order[next++];
                                if (id == venue) continue;
                                sStTried++;
                                Dictionary<string, object> d = new Dictionary<string, object>();
                                d["path"] = "Ts3Fixes.Fixes.RcHarness";
                                d["args"] = new List<object> { "recloud:0x" + id.ToString("X16") };
                                string s = Convert.ToString(ReflectCall(new Args(d)));
                                if (s != null && s.Contains("recloud: begun")) { op = "recloud:0x" + id.ToString("X16"); sStTook++; sStLots += (sStLots.Length > 0 ? "," : "") + "0x" + id.ToString("X16"); break; }
                                if (sStLog.Count < 20) sStLog.Add("0x" + id.ToString("X16") + " " + s);
                            }
                            if (op != null)
                            {
                                DiagLine("slot_take: took the job slot with " + op + " after " + StGet("sEvrJob"));
                                Simulator.Sleep(1);
                                if (StGet("sRcJob") as string == op) sStHeldVenue.Add(venue);   // still ours a tick later: the venue lot reads its answer with another job in the slot
                            }
                            continue;
                        }
                        Simulator.Sleep(1);
                    }
                    sStTimedOut = gen == sStGen && SlotTakeCore.SameMax(sStHeldVenue) < want;
                }
                catch (Exception e) { DiagLine("slot_take: error " + e.GetType().Name + ": " + e.Message); }
                finally { if (gen == sStGen) sStDone = true; DiagLine("slot_take: done, took " + sStTook + " of " + sStCands + " candidates, held " + sStHeldVenue.Count + (gen == sStGen ? "" : " (replaced)")); }
            }));
            Dictionary<string, object> res = Util.Obj();
            res["slot_take"] = "armed";
            res["candidates"] = sStCands;
            res["fallback"] = fallback.Count;
            res["want"] = want;
            return res;
        }
    }
}
