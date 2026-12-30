using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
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
    // {detail: true} adds LotDetail for the place (EA's own count and wanted number).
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
                    string h = HiddenWhy(s);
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
            if (place != null && a.Bool("detail", false)) LotDetail(place, o);
            return o;
        }

        static string HiddenWhy(Sim s)
        {
            return !s.InWorld ? "not_in_world" : s.WasHiddenForLowAutonomy ? "low_autonomy" : s.GetHiddenFlags() != HiddenFlags.Nothing ? "flags"
                : s.SimInRabbitHolePosture ? "rabbit_hole" : InTransit(s) ? "in_transit" : null;
        }

        // detail: true (far-park-crowd-1213, tests only; nothing in a release asks for it): what EA's visit score sees for the place
        // against what a player sees. EA's count for a lot (Lot.NumSimsGoingToOrAtThisLot, private, the same in Steam 1.67 and EA 1.69)
        // is every Sim whose LotCurrent is the lot, hidden ones and the household too, plus the Sims of its use list that are not
        // there yet (and their followers); the score is 0 once that count reaches the wanted number. Read-only, one pass over the lot.
        //   lot_sims = EA's Sims on the lot; lot_player = household / selectable among them; lot_hidden(_why) = NPCs there that nobody sees;
        //   ea_count = EA's count; going = ea_count - lot_sims; want = MetaAutonomyTuning.DesiredNumSims now;
        //   want_scaled = Autonomy.GetDesiredNumSimsForMetaObject (the number the score compares with); venue_type = EA's venue type now.
        static PropertyInfo sGoingOrAtP;
        static void LotDetail(Lot place, Dictionary<string, object> o)
        {
            try
            {
                int player = 0, hid = 0;
                Dictionary<string, object> why = Util.Obj();
                foreach (Sim s in place.GetSims())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    if (s.IsSelectable || s.Household == null || s.Household == Household.ActiveHousehold) { player++; continue; }
                    string h = HiddenWhy(s);
                    if (h == null) continue;
                    object n;
                    why[h] = why.TryGetValue(h, out n) ? (int)n + 1 : 1;
                    hid++;
                }
                int onLot = place.GetSimsCount();
                o["lot_sims"] = onLot; o["lot_player"] = player; o["lot_hidden"] = hid; o["lot_hidden_why"] = why;
                if (sGoingOrAtP == null) sGoingOrAtP = typeof(Lot).GetProperty("NumSimsGoingToOrAtThisLot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (sGoingOrAtP != null) { int ea = Convert.ToInt32(sGoingOrAtP.GetValue(place, null)); o["ea_count"] = ea; o["going"] = ea - onLot; }
                MetaAutonomyVenueType v = place.GetMetaAutonomyVenueType();
                o["venue_type"] = v.ToString();
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                if (t == null) return;
                float hour = Sims3.Gameplay.Utilities.SimClock.HoursPassedOfDay;
                o["want"] = Util.Round(t.DesiredNumSims(place, hour, false));
                o["want_scaled"] = Util.Round(Sims3.Gameplay.Autonomy.Autonomy.GetDesiredNumSimsForMetaObject(place, t, hour, true));
            }
            catch (Exception x) { o["detail_error"] = x.GetType().Name; }
        }

        static string LotHex(Lot l) { return l == null || l.IsWorldLot ? null : "0x" + l.LotId.ToString("X16"); }
    }
}
