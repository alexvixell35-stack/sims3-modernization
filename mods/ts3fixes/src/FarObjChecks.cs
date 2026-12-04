using System;
using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // Far-object FO-9 exposure dump (build notes docs/358 §14). Diagnostics only: nothing in the game reads the table yet.
    //
    // Counters [4259-4269] (`fixes-4259`): [4259] parked records read into an exposure table, [4260] rows built, [4261] lots
    // with at least one row (last dump), [4262] rows outside their park span (must be 0); 4263-4269 spare.
    public static partial class Fixes
    {
        const int kFx = 4259;
        static int sFxLots;
        static readonly List<FarObjExposure.ExposureRow> sFxRows = new List<FarObjExposure.ExposureRow>();

        // "exposure": every lot the machine holds parked, its table from the park to now + one sim day (docs/350 L15: one
        // evaluation, no side effect), as counts by kind and one hash over the lots in id order.
        static string FxDump()
        {
            sFhTmp.Clear();
            FarHoldCore.CopyLots(sFhTmp);
            List<ulong> ids = new List<ulong>();
            foreach (ulong l in sFhTmp) if (FarHoldCore.IsModel(l)) ids.Add(l);
            sFhTmp.Clear();
            ids.Sort();
            long to = SimClock.CurrentTicks + FarObjClasses.TicksPerDay;
            int[] byKind = new int[FarObjExposure.kKinds];
            int rows = 0;
            ulong h = 0;
            sFxLots = 0;
            foreach (ulong id in ids)
            {
                sFxRows.Clear();
                if (FarObjExposure.Build(id, FarObjModel.Get(id), to, sFxRows) == 0) continue;
                sFxLots++;
                rows += sFxRows.Count;
                foreach (FarObjExposure.ExposureRow x in sFxRows) byKind[x.Kind]++;
                h = FarObjModel.TraceMix(h, 0, id, 0, FarObjExposure.Hash(id, sFxRows));
            }
            sFxRows.Clear();
            string r = "parked " + ids.Count + ", lots " + sFxLots + ", rows " + rows;
            for (int k = 1; k < FarObjExposure.kKinds; k++) r += ", " + FarObjExposure.Kinds[k] + " " + byKind[k];
            return r + ", hash " + h.ToString("x16") + ", bad " + FarObjExposure.Bad;
        }

        static void FxCounters(int[] c)
        {
            c[kFx] = FarObjExposure.Reads; c[kFx + 1] = FarObjExposure.RowsOut; c[kFx + 2] = sFxLots; c[kFx + 3] = FarObjExposure.Bad;
        }
    }
}
