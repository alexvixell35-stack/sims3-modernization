using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;

namespace Ts3Agent
{
    // situation_clear {lot: "<id, 0x id or name>", sim?: "<Sim>", poll?: true} (docs/handoff/clouding-gap-forced-1219.md "EA exit path"):
    // ends the VisitSituation entries of a lot with EA's own Situation.Exit(), so no situation refers to the lot any more.
    //   All or nothing: every visit is checked before the first Exit, one refusal ends none. Refused: the active household's lot, a lot
    //   without household, a participant that DtScope does not clear (household, selected, unknown scope), a participant list that
    //   cannot be read, and any NpcParty on the lot (its cleanup refreshes the active household's map tags and closes its invitations).
    //   sim: only the visits this Sim is part of. poll: read only; "refused" is then what a clear would answer.
    //   found, exited, still_listed: the visits asked for; an exited entry still in the list counts as listed. errors: an Exit that threw,
    //   never counted as exited. listed: every situation of the lot now, any type, exited or not. guests_on_lot: the named Sim, or
    //   all Sims that do not live there. A guest still on the lot gets a new visit from EA: poll until listed and guests_on_lot are 0.
    public static partial class Handlers
    {
        static void RegisterSituationClear() { Dispatcher.Register("situation_clear", SituationClear); }

        static object SituationClear(Args a)
        {
            RequireLive();
            string q = a.Str("lot");
            ulong id;  // the clouding logs print lot=0x<hex>; FindLot reads decimal only
            if (q.StartsWith("0x") && ulong.TryParse(q.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id)) q = id.ToString(CultureInfo.InvariantCulture);
            Lot lot = FindLot(q);
            Sim sim = a.Has("sim") ? Util.FindSim(a, "sim") : null;
            bool poll = a.Bool("poll", false);
            List<object> refused = new List<object>(), errors = new List<object>();
            List<VisitSituation> visits = new List<VisitSituation>();

            if (lot.Household == null) refused.Add("lot: unknown scope (no household)");
            else if (lot.Household == Household.ActiveHousehold) refused.Add("lot: active household");
            foreach (Situation s in ScOnLot(lot, errors))
            {
                if (s is NpcParty) { refused.Add(s.GetType().Name + ": a party is never ended, its cleanup touches the active household's map tags and invitations"); continue; }
                VisitSituation v = s as VisitSituation;
                if (v == null || visits.Contains(v)) continue;
                try
                {
                    List<object> who = ScSims(v);
                    if (sim != null && !who.Contains(sim)) continue;
                    visits.Add(v);
                    if (v.Guest == null) refused.Add("VisitSituation: no guest, unknown scope");
                    foreach (object o in who)
                    {
                        SimDescription sd = o as SimDescription;
                        Sim p = sd != null ? sd.CreatedSim : o as Sim;
                        string why = DtScope(p);
                        if (why != null) refused.Add("VisitSituation: " + (p != null && p.SimDescription != null ? p.FullName : "a participant") + " is " + why);
                    }
                }
                catch (Exception e) { refused.Add("VisitSituation: participants not readable: " + e.GetType().Name + ": " + e.Message); }
            }
            if (errors.Count > 0) refused.Add("a situation's lot is not readable: unknown scope");

            int exited = 0;
            if (!poll && refused.Count == 0)
                foreach (VisitSituation v in visits)
                {
                    if (!Situation.sAllSituations.Contains(v)) continue;  // gone with an earlier one: a second Exit would run the cleanup again
                    try { v.Exit(); exited++; }
                    catch (Exception e) { errors.Add("Exit: " + e.GetType().Name + ": " + e.Message); }
                }

            int still = 0, guests = 0;
            foreach (VisitSituation v in visits) if (Situation.sAllSituations.Contains(v)) still++;
            List<object> types = new List<object>();
            foreach (Situation s in ScOnLot(lot, errors)) types.Add(s.GetType().Name + (s.SituationExited ? " (exited)" : ""));
            if (sim != null) guests = sim.LotCurrent == lot ? 1 : 0;
            else foreach (Sim s in lot.GetAllActors()) if (s.Household == null || s.Household != lot.Household) guests++;

            Dictionary<string, object> r = Util.Obj();
            r["lot"] = Util.LotName(lot); r["poll"] = poll;
            r["found"] = visits.Count; r["exited"] = exited; r["still_listed"] = still;
            r["refused"] = refused.Count; r["refused_why"] = refused;
            r["errors"] = errors.Count; r["errors_what"] = errors;
            r["listed"] = types.Count; r["listed_types"] = types; r["guests_on_lot"] = guests;
            return r;
        }

        // a snapshot of the situations with this lot; one whose lot cannot be read is an error, never "not on the lot"
        static List<Situation> ScOnLot(Lot lot, List<object> errors)
        {
            List<Situation> r = new List<Situation>();
            foreach (Situation s in new List<Situation>(Situation.sAllSituations))
            {
                if (s == null) continue;
                try { if (s.Lot == lot) r.Add(s); }
                catch (Exception e) { errors.Add(s.GetType().Name + ".Lot: " + e.GetType().Name + ": " + e.Message); }
            }
            return r;
        }

        // every Sim the visit and its child states refer to: their Sim fields and collections, forced and own interactions, walk style requests. Unset fields are no Sim.
        static List<object> ScSims(Situation top)
        {
            List<object> r = new List<object>();
            for (Situation s = top; s != null; s = s.Child)
            {
                foreach (FieldInfo f in LcSimFields(s.GetType())) if (!f.IsStatic) LcAddSims(r, f.GetValue(s));
                foreach (InteractionInstance i in s.Interactions)
                {
                    if (i == null) continue;
                    LcAddSims(r, i.InstanceActor);
                    LcAddSims(r, i.Target as Sim);
                }
                object walk = ScPart(s, "mWalkStyleRequestHelper"), forced = ScPart(s, "mForcedInteractions");
                if (walk != null) LcAddSims(r, ScPart(ScPart(walk, "mWalkStyleRequests"), "mKeys"));
                if (forced != null) foreach (object pair in (IEnumerable)forced) LcAddSims(r, ScPart(pair, "First"));
            }
            return r;
        }

        // LcGet, but a missing field throws: a Sim list that is not found must refuse, not read as empty
        static object ScPart(object o, string name)
        {
            FieldInfo f = LcF(o.GetType(), name);
            if (f == null) throw new McpException("no field " + o.GetType().Name + "." + name);
            return f.GetValue(o);
        }
    }
}
