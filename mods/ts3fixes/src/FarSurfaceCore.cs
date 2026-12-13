using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FX-1 far call surface (docs/900), the part with no game type: version, the "not available" gate, the scope rows,
    // EvalSim and the native mirror's key and push rule. FarSurface.cs holds the calls and the game reads;
    // tools/selftest/farsurface runs this file offline. It forwards to FarSimModel and adds no model rule.
    public enum FarScope { Unknown = 0, Household = 1, Selected = 2, Other = 3 }

    // Seed = the world seed the record was made under; EvalSim drops a record of another seed (0 = never stamped).
    public struct FarSimSnap { public ulong Id, Home; public uint Ep, Rev; public ulong Seed; }
    public struct FarSimAnswer { public int State; public ulong Place; public long NextTick; }
    public struct FarObjEvent { public long Tick; public int From, To, Why; }
    public delegate void FarSavePre(int saveKind);            // 1 = normal save, 2 = travel save
    public delegate void FarSavePost(int saveKind, bool ok);

    // Recorded IInputs answers (a replay file, a table filled earlier on the sim thread), made under one world seed.
    // The only inputs EvalSim takes off the sim thread: an implementation must read no game state.
    public interface IFarRecordedInputs : FarSimModel.IInputs { ulong RecordedSeed { get; } }

    public static class FarSurfaceCore
    {
        public const int kSurfaceVersion = 2;  // 2: TakeForUnload / UnloadConfirmed / UnloadCancelled (docs/385)

        // docs/900 §10, in slot order. Plain increments: the game's mscorlib has no Interlocked. Version, EvalSim and
        // ReportVersionMismatch run on any thread, so a count can be lost in a race; a slot only ever goes up, so a
        // must-be-0 slot that is 0 saw no event.
        public const int CAnswered = 0, CNotAvail = 1, CParkRefused = 2, CCbRegistered = 3, CCbDropped = 4, CWrongThread = 5,
            CMismatch = 6, CErrors = 7, kCounters = 8;
        public static readonly int[] N = new int[kCounters];
        public static void Count(int i) { N[i]++; }
        // Live registrations. Version 1 registers nothing (calls 13 and 14 answer "not available"), so it stays 0.
        public static int Registrations;

        // docs/900 §4, checked in this order. With the surface off no counter moves.
        public const int Ok = 0, Off = 1, WrongThread = 2, NoWorld = 3, SwitchOff = 4;
        public static int Gate(bool surface, bool needSim, bool onSim, bool world, bool switchOn)
        {
            if (!surface) return Off;
            if (needSim && !onSim) { Count(CWrongThread); return WrongThread; }
            if (needSim && !world) { Count(CNotAvail); return NoWorld; }
            if (!switchOn) { Count(CNotAvail); return SwitchOff; }
            return Ok;
        }

        // docs/900 §6 rows 2-8 for one description. Other only when every fact is known and none says household.
        public static FarScope SimScope(bool stale, bool hasDesc, bool hasHousehold, bool selected, bool activeOrSelectable, bool createdDestroyed)
        {
            if (stale || !hasDesc || !hasHousehold) return FarScope.Unknown;
            if (selected) return FarScope.Selected;
            if (activeOrSelectable) return FarScope.Household;
            if (createdDestroyed) return FarScope.Unknown;
            return FarScope.Other;
        }

        // Version 1 never answers Other for a lot: FarLotExempt misses route destinations, lots near household Sims, the
        // camera lot and owned property away from home, so "not exempt" does not prove a lot may go far (review 2026-12-03).
        public static FarScope LotScope(bool known, bool stale, bool exempt) { return known && !stale && exempt ? FarScope.Household : FarScope.Unknown; }
        public static FarScope ObjectScope(FarScope lot) { return lot == FarScope.Household ? FarScope.Household : FarScope.Unknown; }

        // ---- EvalSim (call 6) ----
        public const int EvOk = 0, EvBadArg = 1, EvSeedZero = 2, EvOtherSeed = 3, EvLiveOffThread = 4;

        // State, place and next block start at toTick: Seed, BuildPlan and the block pick of Machine.F, nothing else.
        public static int EvalSim(ref FarSimSnap snap, ulong worldSeed, long fromTick, long toTick, FarSimModel.IInputs inputs, FarSimModel.Cfg cfg, bool onSim, out FarSimAnswer a)
        {
            a = new FarSimAnswer();
            if (inputs == null || cfg == null || snap.Id == 0 || fromTick < 0 || toTick < fromTick) return EvBadArg;
            long tpd = cfg.TicksPerDay;
            if (tpd <= 0 || toTick / tpd > int.MaxValue - 1) return EvBadArg;
            if (worldSeed == 0) return EvSeedZero;  // 0 is WorldSeed()'s "not available": never a seed
            IFarRecordedInputs rec = inputs as IFarRecordedInputs;
            if (!onSim && rec == null) return EvLiveOffThread;  // live inputs read game state: sim thread only
            if (snap.Seed != worldSeed || (rec != null && rec.RecordedSeed != worldSeed) || (cfg.WorldSeed != 0 && cfg.WorldSeed != worldSeed)) return EvOtherSeed;
            int day = (int)(toTick / tpd);
            List<FarSimModel.Block> p = FarSimModel.BuildPlan(cfg, inputs, FarSimModel.Seed(worldSeed, snap.Id, FarSimModel.kModelVersion), snap.Id, snap.Home, snap.Ep, snap.Rev, day);
            int i = 0;
            while (i + 1 < p.Count && p[i + 1].Start <= toTick) i++;
            a.State = p[i].State; a.Place = p[i].Place;
            a.NextTick = i + 1 < p.Count ? p[i + 1].Start : (long)(day + 1) * tpd;
            return EvOk;
        }

        // ---- scope generation and the native mirror (docs/900 §9, Q19 a) ----

        // What a scope answer was made under. LotGen / WorldGen are the managed lot hub's; ts3native stamps its own
        // lhLotGen / lhWorldGen and sim tick when a generation opens and checks them at every read.
        public struct Key
        {
            public long Tick; public int LotGen, WorldGen, SwGen; public ulong Sel, Hh;
            public bool Same(ref Key o) { return Tick == o.Tick && LotGen == o.LotGen && WorldGen == o.WorldGen && SwGen == o.SwGen && Sel == o.Sel && Hh == o.Hh; }
        }

        // Never 0. pausedCall != 0 (the caller's count of paused calls): the tick stands still in pause while scope can
        // change, so a paused value is new on every call and nothing can be cached under it.
        public static ulong Generation(ref Key k, uint pausedCall)
        {
            ulong g = FarSimModel.M(FarSimModel.M(FarSimModel.M(FarSimModel.M(FarSimModel.M((ulong)k.Tick) ^ (uint)k.LotGen) ^ (uint)k.WorldGen) ^ (uint)k.SwGen) ^ k.Sel) ^ k.Hh;
            g = FarSimModel.M(g ^ pausedCall);
            return g == 0 ? 1 : g;
        }

        // Row kinds and message codes of the mirror (ts3native far.cpp reads the same numbers).
        public const int RowSim = 0, RowLot = 1, RowObject = 2, RowLotParked = 3, RowSimHeld = 4;
        public const int MBegin = 1, MSelLo = 2, MSelHi = 3, MHhLo = 4, MHhHi = 5, MOpen = 6, MIdLo = 7, MRow = 8, MDrop = 9;
        public delegate bool Send(int code, uint value, int arg);

        // What ts3fixes has sent. One generation = one key; a changed key opens a new one, which makes ts3native forget
        // every row of the old one. Sim thread only.
        public sealed class Mirror
        {
            Key mKey;
            public bool Open, Dead;
            public int Generations, Rows, Drops;

            bool Begin(ref Key k, Send send)
            {
                Open = false;
                if (!send(MBegin, (uint)k.SwGen, 0)) { Dead = true; return false; }  // no ts3native, an older one, or [UserDiag] off: not asked again
                if (!(send(MSelLo, (uint)k.Sel, 0) && send(MSelHi, (uint)(k.Sel >> 32), 0) && send(MHhLo, (uint)k.Hh, 0) && send(MHhHi, (uint)(k.Hh >> 32), 0))) return false;
                if (!send(MOpen, 0, 0)) return false;  // native cannot read its own key now (not live, no tick): no mirror
                mKey = k; Open = true; Generations++;
                return true;
            }

            // One answer goes to ts3native. Never while paused: an open generation is dropped instead.
            public bool Push(bool paused, ref Key now, int kind, ulong id, int value, Send send)
            {
                if (Dead) return false;
                if (paused) { Drop(send); return false; }
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    if ((!Open || !mKey.Same(ref now)) && !Begin(ref now, send)) return false;
                    if (send(MIdLo, (uint)id, 0) && send(MRow, (uint)(id >> 32), (kind & 15) | (value & 15) << 4)) { Rows++; return true; }
                    Open = false;  // native found its own part of the key moved (tick, lot or world generation): open again, once
                }
                return false;
            }

            public void Drop(Send send)
            {
                if (!Open) return;
                Open = false; Drops++;
                send(MDrop, 0, 0);
            }
        }
    }
}
