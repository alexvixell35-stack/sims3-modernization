using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // careerhh_force (repro careerhhevent-force, docs/3400). Picks a non-active household with a home lot and an adult
    // member, takes out any queued StylistFamilyMovedToTown job for that lot, and hands EA's own Stylist event listener
    // (Stylist.sStylistEventListener, bound to its ProcessEvent, so the ts3fixes swap runs) one
    // HouseholdUpdateEvent(kFamilyMovedToTown, household), as CreateHousehold sends it. Nothing is sent through the
    // tracker (no notification, party or gossip side effects). Then it counts the jobs of that kind queued for the lot
    // and takes them out again.
    //   Line "careerhhevent force (switch off|on): household H lot L, jobs queued N; would .., fixed .., errors ..;
    //   verdict: BROKEN|FIXED|NOBUG". BROKEN = 0 jobs and would 34000 +1; FIXED = 1 job and fixed 34001 +1.
    public static partial class Handlers
    {
        static void RegisterForceCareerHh() { Dispatcher.Register("careerhh_force", ForceCareerHh); }

        const BindingFlags kChfAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] ChfCounters1490()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34004) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ChfGet(object o, string name)
        {
            Type t = o.GetType();
            PropertyInfo p = t.GetProperty(name, kChfAll);
            if (p != null) return p.GetValue(o, null);
            FieldInfo f = t.GetField(name, kChfAll);
            return f != null ? f.GetValue(o) : null;
        }

        // Removes the queued jobs of kind StylistFamilyMovedToTown for the lot; returns how many there were.
        static int ChfTake(IList pending, ulong lotId)
        {
            int n = 0;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                object j = pending[i];
                if (j == null) continue;
                object id = ChfGet(j, "JobId"), lot = ChfGet(j, "LotId");
                if (id is JobId && (JobId)id == JobId.StylistFamilyMovedToTown && lot is ulong && (ulong)lot == lotId) { pending.RemoveAt(i); n++; }
            }
            return n;
        }

        static object ForceCareerHh(Args a)
        {
            RequireLive();
            object listener = typeof(Stylist).GetField("sStylistEventListener", kChfAll).GetValue(null);
            if (listener == null)  // EA sets it up with the first Stylist of the town
            {
                object st = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Stylist));
                MethodInfo add = typeof(Stylist).GetMethod("AddEventListeners", kChfAll, null, Type.EmptyTypes, null);
                if (add == null) throw new McpException("careerhh_force: Stylist.AddEventListeners not found");
                ((Function)Delegate.CreateDelegate(typeof(Function), st, add))();  // bind-ok: EA's concrete private method, uses no field of the Stylist
                listener = typeof(Stylist).GetField("sStylistEventListener", kChfAll).GetValue(null);
            }
            IList pending = typeof(Stylist).GetField("sPendingJobData", kChfAll).GetValue(null) as IList;
            if (listener == null || pending == null) throw new McpException("careerhh_force: Stylist event listener or job queue not set up (Ambitions not loaded?)");
            Household pick = null;
            foreach (Sim s in Queries.GetObjects<Sim>())
            {
                Household h = s.Household;
                if (h == null || h == Household.ActiveHousehold || h.LotHome == null || s.IsSelectable || !s.SimDescription.IsValid) continue;
                bool adult = false;
                foreach (SimDescription sd in h.AllSimDescriptions) if (sd != null && sd.YoungAdultOrAbove) adult = true;
                if (adult) { pick = h; break; }
            }
            if (pick == null) throw new McpException("careerhh_force: no NPC household with a home lot and an adult in the world");
            ulong lotId = pick.LotHome.LotId;
            MethodInfo pe = listener.GetType().GetMethod("ProcessEvent", kChfAll, null, new Type[] { typeof(Event) }, null);
            ProcessEventDelegate call = (ProcessEventDelegate)Delegate.CreateDelegate(typeof(ProcessEventDelegate), listener, pe); // bind-ok: exact method, the swap runs
            ChfTake(pending, lotId);
            int[] before = ChfCounters1490(), after;
            int queued;
            try
            {
                call(new HouseholdUpdateEvent(EventTypeId.kFamilyMovedToTown, pick));
                after = ChfCounters1490();
            }
            finally { queued = ChfTake(pending, lotId); }
            int would = after[34000] - before[34000], fixedN = after[34001] - before[34001], err = after[34002] - before[34002];
            bool? on = ModOn("careerhhevent");
            string verdict = err > 0 ? "NOBUG" : queued == 0 && would == 1 && fixedN == 0 ? "BROKEN" : queued == 1 && fixedN == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "careerhhevent force (switch " + (on == true ? "on" : "off") + "): household " + pick.Name + " lot " + lotId + ", jobs queued " + queued
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34000"] = would; res["fixed_34001"] = fixedN; res["errors_34002"] = err;
            return res;
        }
    }
}
