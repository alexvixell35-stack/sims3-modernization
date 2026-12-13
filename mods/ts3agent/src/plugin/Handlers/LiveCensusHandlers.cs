using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // live_census {lot?, x?, z?, r?: 60} (docs/handoff/liveness-release-gate-1212.md): one read-only sample of the NPCs a player can
    // see. No Ts3Fixes call, so it counts the same in every arm, also without our mod. tools/harness/live-tour.ts polls it.
    // Never counted: household and selectable Sims and Sims of unknown scope. "hidden" = NPCs with an object that nobody sees:
    // WasHiddenForLowAutonomy covers both EA's indoor NPCs on a low-detail home lot and our parked far Sims.
    public static partial class Handlers
    {
        static void RegisterLiveCensus()
        {
            Dispatcher.Register("live_census", LiveCensus);
        }

        static object LiveCensus(Args a)
        {
            RequireLive();
            Sim me = Util.ActiveSim();
            Lot home = HomeLot(), place = null;
            if (a.Has("lot")) { string ln = a.Str("lot"); place = ln.StartsWith("lot:") ? FindLot(ln.Substring(4)) : FindLotByName(ln); }
            Vector3 cam = CameraController.GetTarget();
            float x = (float)a.Double("x", cam.x), z = (float)a.Double("z", cam.z), r = (float)a.Double("r", 60);
            int venue = 0, street = 0, near = 0, total = 0, animals = 0, hidden = 0, errors = 0;
            List<object> guests = new List<object>();
            Dictionary<string, object> why = Util.Obj();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                try
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    SimDescription d = s.SimDescription;
                    if (d == null || s.IsSelectable || s.Household == null || s.Household == Household.ActiveHousehold) continue;
                    if (!d.IsHuman) { animals++; continue; }  // strays come and go at random
                    total++;
                    string h = !s.InWorld ? "not_in_world" : s.WasHiddenForLowAutonomy ? "low_autonomy" : s.GetHiddenFlags() != HiddenFlags.Nothing ? "flags"
                        : s.SimInRabbitHolePosture ? "rabbit_hole" : InTransit(s) ? "in_transit" : null;
                    if (h != null)
                    {
                        object n;
                        why[h] = why.TryGetValue(h, out n) ? (int)n + 1 : 1;
                        hidden++;
                        continue;
                    }
                    Lot at = s.LotCurrent;
                    Vector3 p = s.Position;
                    bool close = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) <= r * r;
                    if (close) near++;
                    if (close && (at == null || at.IsWorldLot)) street++;
                    if (place != null && at == place) venue++;
                    if (at != null && at == home && s.LotHome != home) guests.Add(Util.Id(d.SimDescriptionId));
                }
                catch (Exception) { errors++; }
            }
            bool trip = false;  // the selected Sim is on its way (queued or running), so the tour does not send it twice
            if (me.InteractionQueue != null)
                foreach (InteractionInstance i in me.InteractionQueue.InteractionList)
                    if (i is VisitCommunityLot || i is VisitLot || i is GoToCommunityLot || i is GoToLot || i.GetType().Name == "GoHome") trip = true;
            Dictionary<string, object> o = (Dictionary<string, object>)TimeInfo(a);
            o["venue"] = venue; o["street"] = street; o["near"] = near; o["guests"] = guests.Count; o["guest_ids"] = guests;
            o["total"] = total; o["hidden"] = hidden; o["hidden_why"] = why; o["animals"] = animals; o["errors"] = errors;
            o["place_lot"] = LotHex(place); o["place_type"] = place != null ? place.CommercialLotSubType.ToString() : null;
            o["home_lot"] = LotHex(home); o["sel_lot"] = LotHex(me.LotCurrent); o["sel_trip"] = trip;
            o["cam_x"] = Util.Round(cam.x); o["cam_z"] = Util.Round(cam.z);
            return o;
        }

        static string LotHex(Lot l) { return l == null || l.IsWorldLot ? null : "0x" + l.LotId.ToString("X16"); }
    }
}
