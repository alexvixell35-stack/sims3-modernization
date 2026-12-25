using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // town_evening (docs/11501): who is where in the evening. Read only, except for {op: "start", player: true}, which puts the
    // selected Sim into the bar or club that wants the most guests and keeps his needs up.
    //   {op: "start", hours: 10, arm: "before"}  looks at every open-hours venue every 10 sim-minutes, for that many hours
    //   {op: "status"}                           done, hours logged
    //   {op: "stop"}
    // Log, one line per venue and hour ("ts3fixes: town evening ..."): guests, staff, player's Sims and wanted number are averages of
    // the six looks; idle = guests with nothing to do in two looks in a row, on the same spot; lost = groups of townies that cannot go
    // home: the venue is closed, the members are apart, or they are there longer than the longest visit in EA's table. arrivals,
    // short = visits under 15 minutes that ended in this hour. One line a hour for the whole town: "all", with the Sims at closed venues.
    // One line per kind of venue and hour ("ts3fixes: town types ..."): places (open), wanted, guests and staff together for all of them,
    // guests that left home / elsewhere (where a guest is at the look after he left), kept = visits of lone guests that nightlifestay kept
    // (ts3fixes counters 102024-102026). At the start one line with EA's processor level: it caps the wanted number of every venue.
    public static partial class Handlers
    {
        static void RegisterTownEvening() { Dispatcher.Register("town_evening", TownEvening); }

        sealed class TevRow { public int Looks, Guests, Staff, Played, Idle, Lost, Arrivals, Short, Closed, Max, Open, Home, Away; public float Wanted; }
        sealed class TevSim { public ulong Lot; public DateAndTime Since; public Vector3 At; public bool Idle; }
        static readonly Dictionary<ulong, TevRow> sTevRows = new Dictionary<ulong, TevRow>();
        static readonly Dictionary<ulong, TevSim> sTevSims = new Dictionary<ulong, TevSim>();
        static AlarmHandle sTevAlarm = AlarmHandle.kInvalidHandle;
        static int sTevLooks, sTevEnd, sTevErrors, sTevHours;
        static bool sTevPlayer;
        static string sTevArm = "";
        static readonly int[] sTevKept = new int[3];

        // Visits kept since the last call: dance club, lounge, dive bar. 0 without ts3fixes or with an older package.
        static int TevKept(int kind)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 102026) return 0;
            int n = c[102024 + kind] - sTevKept[kind];
            sTevKept[kind] = c[102024 + kind];
            return n;
        }

        static int TevKind(Lot l)
        {
            return Sims3.Gameplay.Skills.Bartending.IsVenueDanceClub(l.GetMetaAutonomyType) ? 0 : Sims3.Gameplay.Skills.Bartending.IsVenueCocktailLounge(l.GetMetaAutonomyType) ? 1
                : Sims3.Gameplay.Skills.Bartending.IsVenueDiveBar(l.GetMetaAutonomyType) ? 2 : -1;
        }

        static object TownEvening(Args a)
        {
            RequireLive();
            string op = a.Str("op", "status");
            Dictionary<string, object> r = Util.Obj();
            if (op == "start")
            {
                TevStop();
                sTevRows.Clear(); sTevSims.Clear();
                sTevLooks = sTevErrors = sTevHours = 0;
                sTevEnd = (a.Has("hours") ? (int)a.Long("hours") : 10) * 6;
                sTevArm = a.Str("arm", "-");
                sTevPlayer = a.Bool("player", false);
                if (sTevPlayer) r["player_at"] = TevPlace();
                for (int i = 0; i < 3; i++) TevKept(i);
                DiagLine("town evening processor level " + DeviceConfig.GetProcessorLevel() + ", EA wants at most " + MetaAutonomyTuning.GetCapForSimsBasedOnDeviceConfiguration() + " Sims per venue");
                sTevAlarm = AlarmManager.Global.AddAlarmRepeating(10f, TimeUnit.Minutes, TevLook, 10f, TimeUnit.Minutes, "ts3agent town_evening", AlarmType.NeverPersisted, null);
            }
            else if (op == "stop") TevStop();
            else if (op != "status") throw new McpException("town_evening: op start|status|stop");
            r["running"] = sTevAlarm != AlarmHandle.kInvalidHandle;
            r["done"] = sTevEnd > 0 && sTevLooks >= sTevEnd;
            r["hours"] = sTevHours; r["errors"] = sTevErrors; r["hour"] = SimClock.HoursPassedOfDay;
            return r;
        }

        static void TevStop()
        {
            if (sTevAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sTevAlarm);
            sTevAlarm = AlarmHandle.kInvalidHandle;
        }

        static bool TevVenue(Lot l, out bool open)
        {
            float o = 0f, c = 0f;
            open = false;
            if (l == null || l.IsWorldLot || !l.IsCommunityLot || !l.GetHoursOfOperation(ref o, ref c)) return false;
            open = l.IsOpenVenue();
            return true;
        }

        static float TevWanted(Lot l)
        {
            return Autonomy.GetDesiredNumSimsForMetaObject(l, MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType()), SimClock.HoursPassedOfDay, true);
        }

        static string TevPlace()
        {
            Sim me = PlumbBob.SelectedActor;
            Lot best = null;
            float most = 0f;
            foreach (Lot l in LotManager.AllLots)
            {
                bool open;
                if (!TevVenue(l, out open) || !Sims3.Gameplay.Skills.Bartending.IsVenueNightlifeVenue(l.GetMetaAutonomyType)) continue;
                float w = TevWanted(l);
                if (best == null || w > most) { best = l; most = w; }
            }
            if (me == null || best == null) throw new McpException("no selected Sim or no bar in this world");
            Vector3 at = best.GetCenterPosition(), look = Vector3.UnitZ;
            GlobalFunctions.FindGoodLocationNearby(me, ref at, ref look);
            me.SetPosition(at);
            return best.Name + " " + best.LotId;
        }

        static bool TevStaff(Sim s)
        {
            return s.SimDescription.HasActiveRole || s.Service != null && Sims3.Gameplay.Services.ServiceSituation.FindServiceSituationInvolving(s) != null;
        }

        static bool TevApart(GroupingSituation g)
        {
            Lot l = null;
            foreach (Sim s in g.Participants)
            {
                if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) return false;  // on the way
                if (l == null) l = s.LotCurrent; else if (l != s.LotCurrent) return true;
            }
            return false;
        }

        static void TevLook()
        {
            try
            {
                DateAndTime now = SimClock.CurrentTime();
                if (sTevPlayer && PlumbBob.SelectedActor != null) PlumbBob.SelectedActor.Motives.MaxEverything();  // he stays the whole evening
                Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>();
                foreach (Lot l in LotManager.AllLots)
                {
                    bool open;
                    if (!TevVenue(l, out open)) continue;
                    TevRow w;
                    if (!sTevRows.TryGetValue(l.LotId, out w)) sTevRows[l.LotId] = w = new TevRow();
                    int guests = 0;
                    List<GroupingSituation> groups = new List<GroupingSituation>();
                    foreach (Sim s in l.GetAllActors())
                    {
                        if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                        ulong id = s.SimDescription.SimDescriptionId;
                        if (s.IsSelectable) { w.Played++; continue; }
                        if (TevStaff(s)) { w.Staff++; continue; }
                        guests++;
                        seen[id] = true;
                        TevSim t;
                        if (!sTevSims.TryGetValue(id, out t) || t.Lot != l.LotId)
                        {
                            if (t != null) TevLeft(id, t, now);
                            sTevSims[id] = t = new TevSim();
                            t.Lot = l.LotId; t.Since = now;
                            if (sTevLooks > 0) w.Arrivals++;
                        }
                        bool idle = s.CurrentInteraction == null;
                        if (idle && t.Idle && (s.Position - t.At).Length() < 0.5f) w.Idle++;
                        t.Idle = idle; t.At = s.Position;
                        GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
                        if (g != null && g.Participants != null && !groups.Contains(g)) groups.Add(g);
                    }
                    MetaAutonomyTuning tu = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                    foreach (GroupingSituation g in groups)
                    {
                        bool played = false;
                        foreach (Sim s in g.Participants) played |= s.IsSelectable;
                        if (played || g.Leader == null || g.Leader.SimDescription == null) continue;
                        TevSim t;
                        bool late = sTevSims.TryGetValue(g.Leader.SimDescription.SimDescriptionId, out t) && t.Lot == l.LotId && tu != null && tu.MaxLength > 0f
                            && SimClock.ElapsedTime(TimeUnit.Hours, t.Since) > tu.MaxLength + 0.5f;
                        if (!open || late || TevApart(g)) w.Lost++;
                    }
                    w.Guests += guests; w.Wanted += TevWanted(l); w.Looks++;
                    if (guests > w.Max) w.Max = guests;
                    if (!open) w.Closed += guests; else w.Open++;
                }
                List<ulong> gone = new List<ulong>();
                foreach (KeyValuePair<ulong, TevSim> e in sTevSims) if (!seen.ContainsKey(e.Key)) { TevLeft(e.Key, e.Value, now); gone.Add(e.Key); }
                foreach (ulong id in gone) sTevSims.Remove(id);
                sTevLooks++;
                if (sTevLooks % 6 == 0) { TevWrite(); sTevHours++; }
            }
            catch (Exception e) { sTevErrors++; DiagLine("town evening error: " + e.GetType().Name + " " + e.Message); }
            if (sTevLooks >= sTevEnd) TevStop();
        }

        static void TevLeft(ulong id, TevSim t, DateAndTime now)
        {
            TevRow w;
            if (!sTevRows.TryGetValue(t.Lot, out w)) sTevRows[t.Lot] = w = new TevRow();  // the first look of an hour, this place comes later
            if (SimClock.ElapsedTime(TimeUnit.Minutes, t.Since, now) < 15f) w.Short++;
            SimDescription d = SimDescription.Find(id);
            Sim s = d == null ? null : d.CreatedSim;
            if (s == null || s.HasBeenDestroyed) { w.Home++; return; }  // a Sim without a home lot is taken out of the world at home
            if (s.LotCurrent != null && s.LotCurrent.LotId == t.Lot) return;  // still there: his work began
            InteractionInstance i = s.CurrentInteraction;
            if (s.LotCurrent != null && (s.LotCurrent == s.LotHome || s.LotCurrent == s.VirtualLotHome) || i is GoHome || i is Sim.GoToVirtualHome || i is Sim.GoToVirtualHome.GoToVirtualHomeInternal) w.Home++; else w.Away++;
        }

        static string TevAvg(float sum, int n) { return (sum / Math.Max(1, n)).ToString("0.0"); }

        static void TevWrite()
        {
            string head = "town evening (" + sTevArm + ") " + SimClock.CurrentDayOfWeek + " hour " + (((int)SimClock.HoursPassedOfDay + 23) % 24) + ": ";
            TevRow all = new TevRow();
            Dictionary<string, TevRow> types = new Dictionary<string, TevRow>();
            Dictionary<string, int> kinds = new Dictionary<string, int>(), places = new Dictionary<string, int>();
            int looks = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                TevRow w;
                if (l == null || !sTevRows.TryGetValue(l.LotId, out w) || w.Looks == 0) continue;
                looks = w.Looks;
                int kind = TevKind(l);
                string type = kind == 0 ? "clubs" : kind == 1 ? "lounges" : kind == 2 ? "dive bars" : l.GetMetaAutonomyVenueType().ToString();
                TevRow y;
                if (!types.TryGetValue(type, out y)) { types[type] = y = new TevRow(); kinds[type] = kind; places[type] = 0; }
                places[type]++;
                y.Open += w.Open; y.Wanted += w.Wanted; y.Guests += w.Guests; y.Staff += w.Staff; y.Home += w.Home; y.Away += w.Away;
                if (w.Guests + w.Staff + w.Played + w.Short > 0)
                    DiagLine(head + l.GetMetaAutonomyVenueType() + " \"" + l.Name + "\": " + TevText(w, w.Looks));
                all.Guests += w.Guests; all.Staff += w.Staff; all.Played += w.Played; all.Idle += w.Idle; all.Lost += w.Lost; all.Arrivals += w.Arrivals;
                all.Short += w.Short; all.Closed += w.Closed; all.Wanted += w.Wanted; if (w.Max > all.Max) all.Max = w.Max;
            }
            DiagLine(head + "all: " + TevText(all, looks));
            foreach (KeyValuePair<string, TevRow> e in types)
            {
                TevRow y = e.Value;
                int kept = kinds[e.Key] < 0 ? 0 : TevKept(kinds[e.Key]);
                if (kinds[e.Key] < 0 && y.Guests + y.Staff + y.Home + y.Away == 0 && !(y.Wanted > 0f)) continue;  // clubs, lounges and bars always have a line
                DiagLine(head.Replace("town evening", "town types") + e.Key + ": places " + places[e.Key] + " (open " + TevAvg(y.Open, looks) + "), wanted " + TevAvg(y.Wanted, looks) + ", guests " + TevAvg(y.Guests, looks)
                    + ", staff " + TevAvg(y.Staff, looks) + ", left home " + y.Home + ", left elsewhere " + y.Away + ", kept " + kept);
            }
            sTevRows.Clear();
        }

        static string TevText(TevRow w, int n)
        {
            return "guests " + TevAvg(w.Guests, n) + " (max " + w.Max + "), staff " + TevAvg(w.Staff, n) + ", played " + TevAvg(w.Played, n) + ", wanted " + TevAvg(w.Wanted, n)
                + ", idle " + TevAvg(w.Idle, n) + ", lost groups " + TevAvg(w.Lost, n) + ", at closed doors " + TevAvg(w.Closed, n) + ", arrivals " + w.Arrivals + ", short visits " + w.Short;
        }
    }
}
