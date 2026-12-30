using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 sec. 201 careers settle: the in-game read-back of the invariant (rules: CloudedCareersSettleCore.cs). Read only.
    public static partial class Fixes
    {
        // harness "rhsettle": every rabbit hole is in the world with its career locations, no rabbit-hole row is out, and every
        // job / school that names a building finds that object and is bound to it. ok = rows-out 0, owner-gone 0, unbound 0,
        // waiting 0 (no career parked, held or lent by the old layers).
        static string RhSettleCheck()
        {
            int rh = 0, locs = 0, rows = 0, keeps = 0, named = 0, gone = 0, unbound = 0, hhNamed = 0;
            try
            {
                int n = CbCount();
                for (int i = 0; i < n; i++)
                {
                    uint f = CbRow(CloudedIc.Id(i));
                    if (CloudedCareersSettleCore.MustLoad(f)) rows++;
                    if ((f & CloudedCore.kFlagKeeps) != 0) keeps++;
                }
                foreach (RabbitHole r in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                    if (r != null) { rh++; if (r.CareerLocations != null) locs += r.CareerLocations.Count; }
                foreach (Household h in Household.sHouseholdList)
                    if (h != null) foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.CareerManager != null)
                            foreach (Occupation o in new Occupation[] { d.CareerManager.Occupation, d.CareerManager.School })
                            {
                                Career c = o as Career;
                                if (c == null) continue;
                                ObjectGuid g = (ObjectGuid)sRhOwner.GetValue(c);
                                if (g == ObjectGuid.InvalidObjectGuid) continue;
                                named++;
                                if (IsPlayerDesc(d)) hhNamed++;
                                if (GameObject.GetObject(g) == null) gone++;
                                else if (c.CareerLoc == null || c.CareerLoc.Owner == null) unbound++;
                            }
            }
            catch (Exception x) { return "cloudedborn: rhsettle threw " + x.GetType().Name; }
            int waiting = sRhHeld.Count + sRhHhParked.Count;
            bool ok = rh > 0 && rows == 0 && gone == 0 && unbound == 0 && waiting == 0;
            string line = "cloudedborn: rhsettle rabbit-holes=" + rh + " locations=" + locs + " rows-out=" + rows + " keep-rows-out=" + keeps
                + " named=" + named + " household=" + hhNamed + " owner-gone=" + gone + " unbound=" + unbound + " waiting=" + waiting + " ok=" + ok;
            DiagLine(line);
            return line;
        }
    }
}
