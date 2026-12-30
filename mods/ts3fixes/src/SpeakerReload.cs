using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Electronics;

namespace Ts3Fixes
{
    // docs/370 §173 (EA bug; ledger docs/51 §755): EA loses the wall speaker's stereo effect on a plain save / reload.
    // Root cause [verified, decompiled 1.67]: GameObject.Init (GameObject.cs:6124-6167) runs OnLoad, then LotManager.PlaceObjectOnLot
    // (WallMountedSpeaker.InternalOnSetLotCurrent sets StereoMaster to the lot's master; the setter pushes, Stereo.AddPeripheralStereoSpeaker,
    // only when the reference changes, WallMountedSpeaker.cs:525, and the loaded reference is equal), then OnStartup, whose last statement
    // is SetupEffects(speakerVfxName), the speaker's own default (WallMountedSpeaker.cs:832). The master's list is saved; the effect (and a
    // playing speaker's broadcaster) is not re-made. EA 1.69 job masterpush-vanilla-reload-ss-1209-ea: fxm=3 before, fxm=0 after
    // (80475205 -> 2A7BABD3). No managed hook on OnStartup exists without replacing EA's assembly, so the fix replays after the load.
    //   Fix (kSpeakerReloadFix, default off, independent of clouding): at World.OnWorldLoadFinished every lot with a wall speaker gets the
    //   §166 re-push (MrpPushLot: EA's own AddPeripheralStereoSpeaker; a broken speaker only its list + effect steps).
    // Household lots included on purpose (docs/370 §173.2): an EA bug fix that only restores EA's own pre-save state with EA's own call
    // (no teleport, fake, skip or cut), so no household / unknown-scope exemption; 6512 counts the household lots it reached.
    // Memory only, nothing in a save. Counters 6509-6512.
    public static partial class Fixes
    {
        const int kSrlPushed = 6509, kSrlListFx = 6510, kSrlNoMaster = 6511, kSrlHousehold = 6512;

        internal static void SpeakerReloadWorldLoad()
        {
            if (!Instantiator.kSpeakerReloadFix) return;
            Dictionary<ulong, Lot> lots = new Dictionary<ulong, Lot>();
            foreach (WallMountedSpeaker sp in Sims3.Gameplay.Queries.GetObjects<WallMountedSpeaker>())   // the only IPeripheralStereoSpeaker (§166.1)
            {
                Lot l = sp.LotCurrent;
                if (l != null && !sp.HasBeenDestroyed) lots[l.LotId] = l;
            }
            int pushed = 0, listFx = 0, noMaster = 0, household = 0;
            foreach (Lot lot in lots.Values)
            {
                int p0 = pushed, l0 = listFx;
                MrpPushLot(lot, lot.LotId, ref pushed, ref listFx, ref noMaster);
                if (pushed + listFx > p0 + l0)
                {
                    if (lot.Household != null) household++;
                    DiagLine("speaker-reload: lot=0x" + lot.LotId.ToString("X16") + " pushed=" + (pushed - p0) + " list-fx=" + (listFx - l0) + (lot.Household != null ? " household=1" : ""));
                }
            }
            int[] c = PatchCounters();
            c[kSrlPushed] += pushed; c[kSrlListFx] += listFx; c[kSrlNoMaster] += noMaster; c[kSrlHousehold] += household;
            DiagLine("speaker-reload: lots=" + lots.Count + " pushed=" + pushed + " list-fx=" + listFx + " no-master=" + noMaster + " household-lots=" + household);
        }
    }
}
