using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FO-5 (docs/350 §9.4, §12; docs/343; build notes docs/358 §10): save flush of the far-object machine, the sidecar
    // world block, the world-history ring's sampling and the shadow read-back. Runs only with farobj and farobjlot or
    // farobjlotshadow on; nothing here is a switch of its own except the shadow.
    //
    // Save flush: before OptionsModel.SaveGame (DisposeSaveHook) every FarParked lot leaves FarHold, so no manager is
    // skipped while EA writes. A park never changes EA's timer queue (FO-4), so the .sims3 holds EA's own state with or
    // without the flush; the flush is the guard for the builds that will change it (FO-6 / FO-7). Nothing of ours goes
    // into the save.
    // Sidecar: after a save that returned true the block (W, K, H, E lines) is built, its household lines refused, its
    // line count and CRC-32 logged, then sent to ts3native, which writes the file (farsidecar.cpp, [Far] Sidecar, default 0).
    // At world load the file is opened with the loaded world's stamp; a block with an equal stamp gives back the world seed.
    // With [Far] Sidecar=0 nothing is written and the world seed is per session (docs/343 §9, "open answers 0").
    //
    // Counters [5192-5199]:lots promoted by a save flush, lots still in FarHold after the flush (must be 0), lines of the
    // last block, lot lines the writer refused on the household test (must be 0), history ring entries, lots that would
    // have parked (farobjlotshadow), shadow lots whose timers changed with nothing due, blocks built.
    public static partial class Fixes
    {
        const int kFs = 5192;
        static readonly string[] kFsStates = { "Live", "GoFarPending", "FarLight", "FarParked", "PendingLive", "Excluded" };
        static int sFsFlushLots, sFsSaveParked, sFsSkippedHh, sFsErrors, sFsSaves, sFsMarkTimers = -1;
        static ulong sFsSeed, sFsMarkHash;
        // mark: each lot's timer count and hash, and whether the model had it parked (compare names the lots that changed)
        static Dictionary<ulong, ulong> sFsMarkLots = new Dictionary<ulong, ulong>();
        static Dictionary<ulong, int> sFsMarkN = new Dictionary<ulong, int>();
        static Dictionary<ulong, bool> sFsMarkParked = new Dictionary<ulong, bool>();  // no HashSet: System.Core is not referenced

        // DisposeSaveHook, before EA's save.
        static void FarSaveFlush()
        {
            if (FarObjModel.ParkedLots == 0) return;
            long now = SimClock.CurrentTicks;
            int n = FarObjModel.FlushParked(now, now + SimClock.ConvertToTicks(FarObjModel.ParkDwellMin, TimeUnit.Minutes));
            sFsFlushLots += n;
            if (FarHoldCore.ModelLots != 0) sFsSaveParked += FarHoldCore.ModelLots;
            DiagLine("farsidecar: flush before save, " + n + " lots left FarHold, still parked " + FarHoldCore.ModelLots);
            FoCounters();
        }

        // DisposeSaveHook, after EA's save returned.
        static void FarSaveDone(bool saved)
        {
            if (!saved || !sFoRun || (!sFoLot && !sFoLotShadow)) return;
            sFsSaves++;
            List<string> b = FsBuild();
            string how = FscCommit(b);
            DiagLine("farsidecar: save, block of " + b.Count + " lines, crc " + FarSidecarCore.LastCrc.ToString("x8") + ", refused " + FarSidecarCore.HouseholdRefused + ", " + how);
            FoCounters();
        }

        // ---- transport to ts3native (docs/343 §9 option a: the [UserDiag] text channel; native/ts3native/farsidecar.cpp) ----
        // ts3native owns the file <Documents>\Electronic Arts\The Sims 3\ts3native\far\<key>.far.jsonl, its checks and the
        // atomic write; this side sends the lines and keeps the household filter. Op 51 answers one bit: lo 0 = the last open /
        // commit was accepted, lo 1 = this world's block matched its stamp at open, lo 2..65 = bit lo-2 of its seed. Without
        // ts3native, with an older one, [UserDiag] off or [Far] Sidecar=0 (default) open answers 0: per-session seed, nothing written.
        // Counters [4860-4865]: opens accepted, blocks read back (seed kept), files written, commits not written, lines sent at
        // the last commit, commits skipped for a line over the channel's length.
        const int kFscOp = 51, kFscCtr = 4860, kFscLineMax = 460;  // 470 characters per DiagLine, "far: put " included
        static bool sFscReady;
        static int sFscOpens, sFscUsed, sFscWrites, sFscFails, sFscLines, sFscLong;

        // FO lane load (FarHub, world load): the stamp of the loaded world (sim clock and Sim count, docs/343 §5.2) goes with the key.
        static readonly FarHubCore.Fn sFsLoad = delegate
        {
            sFscReady = false;
            if (sFoGen != FarSwGen()) FoRefresh();
            if (sFoRun && (sFoLot || sFoLotShadow)) FscOpen(true);
            FoCounters();
        };

        // readSeed false: the switches came on after the load (first save of the session), so the open only sets up the key and
        // the carry-over; the seed in use stays the session's.
        static bool FscOpen(bool readSeed)
        {
            sFscReady = DiagLine("far: open " + PlayedSaveKey() + " " + GameUtils.GetCurrentWorld() + " " + SimClock.CurrentTicks + " " + Household.EverySimDescription().Count) && DiagSend(kFscOp, 0);
            if (!sFscReady) return false;
            sFscOpens++;
            if (readSeed && DiagSend(kFscOp, 1))
            {
                ulong seed = 0;
                for (int i = 0; i < 64; i++) if (DiagSend(kFscOp, (uint)(2 + i))) seed |= 1UL << i;
                if (seed != 0) { sFsSeed = seed; sFscUsed++; }
            }
            return true;
        }

        // After a save that returned true: the household lots of the pass (ts3native refuses a line naming one: a second test,
        // docs/343 §8), the block, then the commit under the key the save has now (Save As and the first save give a new one).
        static string FscCommit(List<string> lines)
        {
            if (!sFscReady && !FscOpen(false)) return "not written (no transport)";
            foreach (string l in lines) if (l.Length > kFscLineMax) { sFscLong++; sFscFails++; return "not written (a line over " + kFscLineMax + " characters)"; }
            bool ok = true;
            for (int k = 0; k < sFoHhLotCount && ok; k++) ok = DiagLine("far: hh " + sFoHhLots[k]);
            foreach (string l in lines) if (ok) ok = DiagLine("far: put " + l);
            sFscLines = lines.Count;
            if (ok && DiagLine("far: commit " + PlayedSaveKey()) && DiagSend(kFscOp, 0)) { sFscWrites++; return "written in full"; }
            sFscFails++;
            return "not written (ts3native refused it, see its far: line)";
        }

        // Per session unless the sidecar gave it back at load (sFsLoad): from the world name and the sim clock at first use, never the wall clock.
        static ulong FsSeed()
        {
            if (sFsSeed != 0) return sFsSeed;
            return sFsSeed = FarSeedCore.WorldSeed(GameUtils.GetCurrentWorld().ToString(), sFarLoadTicks, sFarLoadSims);  // RX-5: one helper for FO and FS
        }

        static List<string> FsBuild()
        {
            FarSidecarCore.Block b = new FarSidecarCore.Block();
            long now = SimClock.CurrentTicks;
            b.World = GameUtils.GetCurrentWorld().ToString(); b.Ticks = now; b.Sims = Household.EverySimDescription().Count;
            b.Seed = FsSeed(); b.MvFo = (int)FarObjModel.ModelVersion;
            FarSidecarCore.Key(b, "parkEdgeM", (int)FarObjModel.ParkEdgeM, "default");
            FarSidecarCore.History(b);
            if (now != sFoTick) FoTick(now);
            for (int i = 0; ; i++)
            {
                long tick; ulong lot; int ti, from, to, why;
                if (!FarObjModel.TraceAt(i, out tick, out lot, out ti, out from, out to, out why)) break;
                // the builder's own test first (the pass's household lots); the writer's test below must then never refuse
                bool hh = !sFoScopeOk;
                for (int k = 0; k < sFoHhLotCount && !hh; k++) hh = sFoHhLots[k] == lot;
                Lot l = hh ? null : LotManager.GetLot(lot);
                if (l == null || l.HasBeenDestroyed) { if (hh) sFsSkippedHh++; continue; }
                FarSidecarCore.Event(b, tick, lot, ti, kFsStates[from], kFsStates[to], FarLotExempt(l));
            }
            return FarSidecarCore.Lines(b);
        }

        // Once per boundary pass: the inputs the models will read (docs/350 J6). Holidays are not sampled yet.
        static void FsSample(long now)
        {
            try
            {
                if (!SeasonsManager.Enabled) return;
                object s = SeasonsManager.CurrentSeason, w = SeasonsManager.CurrentWeather;
                FarSidecarCore.HistAdd(now, FarSidecarCore.HSeason, Convert.ToInt32(s), s.ToString());
                FarSidecarCore.HistAdd(now, FarSidecarCore.HWeather, Convert.ToInt32(w), w.ToString());
                FarSidecarCore.HistAdd(now, FarSidecarCore.HTemp, (int)Math.Round(Convert.ToDouble(SeasonsManager.Temperature)), null);
                FarSidecarCore.HistAdd(now, FarSidecarCore.HFrost, (int)Math.Round(SeasonsManager.FrostLevel * 100f), null);  // FO-7: J6 frost
            }
            catch (Exception) { sFsErrors++; }
        }

        static void FsWorldQuit() { FarSidecarCore.HistClear(); sFsSeed = 0; sFsMarkTimers = -1; sFsMarkLots.Clear(); sFsMarkN.Clear(); sFsMarkParked.Clear(); sFscReady = false; }  // ts3native frees its side on "world quit"

        // Every lot manager's armed timers (lot id, due, period), lots in id order, rows of a lot in any order.
        static int FsAlarms(out ulong hash, Dictionary<ulong, ulong> lotHash, Dictionary<ulong, int> lotN)
        {
            List<ulong> ids = new List<ulong>();
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.HasBeenDestroyed) ids.Add(l.LotId);
            ids.Sort();
            int timers = 0;
            hash = 0;
            foreach (ulong id in ids)
            {
                int n = FoReadTimers(LotManager.GetLot(id), false);
                ulong sum = 0;
                for (int i = 0; i < n; i++) sum = unchecked(sum + FarObjModel.M((ulong)sFpDueBuf[i] ^ FarObjModel.M((ulong)sFpPerBuf[i])));
                if (n > 0) timers += n;
                hash = FarObjModel.M(FarObjModel.M(hash ^ id) ^ sum ^ (ulong)(long)n);
                if (lotHash != null) { lotHash[id] = FarObjModel.M(sum ^ (ulong)(long)n); lotN[id] = n; }
            }
            return timers;
        }

        // Harness entry (reflect_call), diagnostics only. "" / "counts": the read-back line; "block": builds the block now
        // and answers its W line; "flush": the save flush without a save; "sample": one history sample; "mark" / "compare":
        // the timers of every lot manager before and after (use with the game paused: equal = park, flush and save changed none).
        public static string FarSidecarCheck(string what)
        {
            string r = "";
            try
            {
                if (sFoGen != FarSwGen()) FoRefresh();
                if (what == "block") { List<string> b = FsBuild(); r = b[0] + " z " + FarSidecarCore.ZLine(b); }
                else if (what == "flush") { int before = sFsFlushLots; FarSaveFlush(); r = (sFsFlushLots - before) + " lots"; }
                else if (what == "sample") FsSample(SimClock.CurrentTicks);
                else if (what == "mark")
                {
                    sFsMarkLots.Clear(); sFsMarkN.Clear(); sFsMarkParked.Clear();
                    sFsMarkTimers = FsAlarms(out sFsMarkHash, sFsMarkLots, sFsMarkN);
                    foreach (ulong id in sFsMarkLots.Keys) { FarObjModel.Rec m = FarObjModel.Get(id); if (m != null && m.State == FarObjModel.FarParked) sFsMarkParked[id] = true; }
                    r = "timers " + sFsMarkTimers + " hash " + sFsMarkHash.ToString("x16");
                }
                else if (what == "compare")
                {
                    Dictionary<ulong, ulong> lh = new Dictionary<ulong, ulong>(); Dictionary<ulong, int> ln = new Dictionary<ulong, int>();
                    ulong h; int n = FsAlarms(out h, lh, ln);
                    bool eq = n == sFsMarkTimers && h == sFsMarkHash;
                    r = sFsMarkTimers < 0 ? "no mark" : "timers " + sFsMarkTimers + " -> " + n + ", equal " + eq;
                    // unequal: which lots changed (count before -> after, p = parked at the mark), parked or not
                    if (sFsMarkTimers >= 0 && !eq)
                    {
                        int cp = 0, co = 0; string list = "";
                        foreach (KeyValuePair<ulong, ulong> e in lh)
                        {
                            ulong was; if (sFsMarkLots.TryGetValue(e.Key, out was) && was == e.Value) continue;
                            bool p = sFsMarkParked.ContainsKey(e.Key);
                            if (p) cp++; else co++;
                            int n0; if (!sFsMarkN.TryGetValue(e.Key, out n0)) n0 = -2;
                            if (cp + co <= 6) list += " 0x" + e.Key.ToString("X") + " " + n0 + "->" + ln[e.Key] + (p ? " p" : "");
                        }
                        foreach (ulong id in sFsMarkLots.Keys) if (!lh.ContainsKey(id)) { co++; if (cp + co <= 6) list += " 0x" + id.ToString("X") + " gone"; }
                        r += ", lots changed " + (cp + co) + " (parked at mark " + cp + ", other " + co + "):" + list;
                    }
                }
            }
            catch (Exception e) { sFsErrors++; r = "error " + e.GetType().Name; }
            FoCounters();
            r = "farsidecar: " + what + (r.Length > 0 ? ": " + r : "") + "; lot " + sFoLot + ", lotshadow " + sFoLotShadow + ", hist " + FarSidecarCore.HistCount + " (dropped " + FarSidecarCore.HistDropped
                + "), blocks " + FarSidecarCore.Blocks + ", lines " + FarSidecarCore.LastLines + ", crc " + FarSidecarCore.LastCrc.ToString("x8") + ", refused " + FarSidecarCore.HouseholdRefused + ", skipped hh " + sFsSkippedHh
                + ", flush lots " + sFsFlushLots + ", save parked " + sFsSaveParked + ", saves " + sFsSaves + ", shadow parks " + FarObjModel.ShadowParks + ", diff " + FarObjModel.ShadowDiff + ", ticks " + FarObjModel.ShadowTicks
                + ", seed " + sFsSeed.ToString("x16") + ", errors " + sFsErrors + ", sidecar ready " + sFscReady + ", opens " + sFscOpens + ", used " + sFscUsed
                + ", written " + sFscWrites + ", not written " + sFscFails + ", long " + sFscLong;
            DiagLine(r);
            return r;
        }

        static void FsCounters(int[] c)
        {
            c[kFs] = sFsFlushLots; c[kFs + 1] = sFsSaveParked; c[kFs + 2] = FarSidecarCore.LastLines; c[kFs + 3] = FarSidecarCore.HouseholdRefused;
            c[kFs + 4] = FarSidecarCore.HistCount; c[kFs + 5] = FarObjModel.ShadowParks; c[kFs + 6] = FarObjModel.ShadowDiff; c[kFs + 7] = FarSidecarCore.Blocks;
            c[kFscCtr] = sFscOpens; c[kFscCtr + 1] = sFscUsed; c[kFscCtr + 2] = sFscWrites; c[kFscCtr + 3] = sFscFails; c[kFscCtr + 4] = sFscLines; c[kFscCtr + 5] = sFscLong;
        }
    }
}
