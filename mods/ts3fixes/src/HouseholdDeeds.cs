using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // The household's properties (venues, vacation homes, rabbit-hole partnerships) for every rule that must leave its lots alone.
    // Never compare IPropertyData.LotId yourself: it is 0 for a rabbit hole (CloudedCore.DeedLot). Selftest: tools/selftest/cloudeddeeds.
    public static partial class Fixes
    {
        static ulong sHhDeedLost;   // the last property object nothing could place, logged once

        // the lot the property stands on; known = false: it cannot be placed. 0 with known: another world
        static ulong HhDeedLot(IPropertyData p, out bool known)
        {
            ulong live = 0, record = 0;
            bool other = false;
            if (p.LotId == 0)
            {
                other = p.World != WorldName.Undefined && p.World != GameUtils.GetCurrentWorld();   // EA's own test, RabbitHole.GetRabbitHole
                GameObject g = other ? null : p.ObjectId.ObjectFromId<GameObject>();
                if (g != null && !g.HasBeenDestroyed && g.LotCurrent != null) live = g.LotCurrent.LotId;
                uint lo = Lo(p.ObjectId.Value), hi = Hi(p.ObjectId.Value);
                int n = other || live != 0 ? 0 : (int)CloudedIc.RhRec(-1, 0);
                for (int i = 0; i < n && record == 0; i++)
                    if (CloudedIc.RhRec(i, 2) == lo && CloudedIc.RhRec(i, 3) == hi) record = CloudedIc.RhRec(i, 0) | (ulong)CloudedIc.RhRec(i, 1) << 32;
            }
            ulong at = CloudedCore.DeedLot(p.LotId, other, live, record, out known);
            if (!known && !sRvQuiet && sHhDeedLost != p.ObjectId.Value)
            {
                sHhDeedLost = p.ObjectId.Value;
                DiagLine("household deed: object 0x" + sHhDeedLost.ToString("X16") + " not found, every lot counts as the household's");
            }
            return at;
        }

        // active household unknown (world-file load mark): does ANY household own (part of) something on this lot? No list or a throw: yes
        static bool AnyHhDeedHolds(ulong lot)
        {
            try
            {
                if (Household.sHouseholdList == null) return true;
                foreach (Household h in Household.sHouseholdList)
                    if (h != null && h.RealEstateManager != null && HhDeedHolds(h, lot)) return true;
                return false;
            }
            catch (Exception) { return true; }
        }

        // does the household own (part of) something on this lot? No household, a property that cannot be placed or a throw: yes
        static bool HhDeedHolds(Household hh, ulong lot)
        {
            if (hh == null) return true;
            try
            {
                foreach (IPropertyData p in hh.RealEstateManager.AllProperties)
                {
                    bool known;
                    ulong at = HhDeedLot(p, out known);
                    if (CloudedCore.DeedHolds(lot, at, known)) return true;
                }
                return false;
            }
            catch (Exception) { return true; }
        }
    }
}
