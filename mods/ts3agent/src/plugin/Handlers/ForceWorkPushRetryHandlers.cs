using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // workpushretry_force (repro workpushretry-force, docs/2816): EA queues a Sim's work interaction once
    // (Career.RegularWorkDayGoToWorkHandle, from the alarm Occupation.CreateGoToWorkHandle adds); when that entry is lost nothing asks again.
    //   {op: "setup"}  picks an instantiated NPC (not selectable, not of the active household) with a plain Career job (not a school,
    //                  not an ActiveCareer), not at work, no work interaction queued, not used by an earlier setup; moves the clock forward
    //                  whole hours (SimClock.AddOneHour, as clock_hour) to the last hour before its start on a work day (EA lets a Sim in
    //                  one hour early), then EA's SetHoursUntilWork (the cached hours the work interaction's Test reads).
    //   {op: "run"}    SIMULATED, all in one call, no clock runs between: EA's Occupation.CreateGoToWorkHandle (our hook starts the watch),
    //                  EA's push (Career.RegularWorkDayGoToWorkHandle), EA's InteractionQueue.CancelAllInteractions (UserCanceled without any
    //                  click: lightning, roles, parties), then the watch's own alarm body twice (WorkPushRetryCheck "fire"). The earlier
    //                  test waited for these alarms; when EA's push came late the shift's window was over before the next look.
    //                  What the NPC does now is set aside for the call: with an action running, EA's cancel only asks it to stop and the
    //                  entry stays (r44-new01). When work is not queued at the end, the line says what EA's own Test answers.
    //                  Line "workpushretry force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas. BROKEN = nothing
    //                  queued and would 30260 rose; FIXED = work queued again and fixed 30261/30262 rose; errors 30263 must stay 0.
    //                  EA's own push alarm stays: the Sim goes to work as usual a moment later.
    //   {op: "guest"}  after a setup, the same one call for a guest: EA's CreateGoToWorkHandle, a house party with this NPC as its guest
    //                  (the party object only: no host, no lot, no invitations), the alarm body four times (a look, then three chances to
    //                  ask), the party ends, the alarm body once more. Line "workpushretry guest (switch off|on): ...". BROKEN = asked
    //                  while EA refuses a guest; FIXED = not asked as a guest, asked and queued after the party.
    public static partial class Handlers
    {
        static void RegisterForceWorkPushRetry() { Dispatcher.Register("workpushretry_force", ForceWorkPushRetry); }

        static Sim sWpfzSim;
        static Career sWpfzCareer;
        static readonly List<ulong> sWpfzUsed = new List<ulong>();
        const int kWpfzWould = 30260, kWpfzNpc = 30261, kWpfzHh = 30262, kWpfzErr = 30263, kWpfzAsked = 30265, kWpfzRefused = 30266;

        static int[] WpfzCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30269) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static InteractionInstance WpfzQueued()
        {
            PropertyInfo p = typeof(Career).GetProperty("WorkInteractionDefinition", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            InteractionDefinition def = p == null ? null : p.GetValue(sWpfzCareer, null) as InteractionDefinition;
            if (def == null) throw new McpException("workpushretry_force: Career.WorkInteractionDefinition not found");
            foreach (InteractionInstance i in sWpfzSim.InteractionQueue.InteractionList)
                if (i != null && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == def.GetType()) return i;
            return null;
        }

        static readonly string[] kWpfzQueue = { "mIsHeadInteractionLocked", "mIsHeadInteractionActive", "mCurrentTransitionInteraction", "mRunningInteractions" };
        static FieldInfo WpfzField(string f) { return typeof(InteractionQueue).GetField(f, BindingFlags.Instance | BindingFlags.NonPublic); }

        // The NPC's own queue is empty for one call; the answer is what WpfzBack puts back.
        static object[] WpfzAside(InteractionQueue q)
        {
            object[] own = new object[kWpfzQueue.Length + 1];
            for (int i = 0; i < kWpfzQueue.Length; i++) own[i] = WpfzField(kWpfzQueue[i]).GetValue(q);
            List<InteractionInstance> l = (List<InteractionInstance>)WpfzField("mInteractionList").GetValue(q);
            own[kWpfzQueue.Length] = new List<InteractionInstance>(l);
            l.Clear();
            WpfzField(kWpfzQueue[0]).SetValue(q, false);
            WpfzField(kWpfzQueue[1]).SetValue(q, false);
            WpfzField(kWpfzQueue[2]).SetValue(q, null);
            WpfzField(kWpfzQueue[3]).SetValue(q, new Stack<InteractionInstance>());
            return own;
        }

        static void WpfzBack(InteractionQueue q, object[] own)
        {
            try { q.CancelAllInteractions(); }
            finally
            {
                List<InteractionInstance> l = (List<InteractionInstance>)WpfzField("mInteractionList").GetValue(q);
                l.Clear();
                l.AddRange((List<InteractionInstance>)own[kWpfzQueue.Length]);
                for (int i = 0; i < kWpfzQueue.Length; i++) WpfzField(kWpfzQueue[i]).SetValue(q, own[i]);
                q.FireQueueChanged();
            }
        }

        // Why work is not in the queue: the entry EA makes, its Test, and what stands in the queue instead.
        static string WpfzWhy()
        {
            try
            {
                InteractionInstance i = sWpfzCareer.CreateWorkInteractionInstance();
                string s = i == null ? "EA makes no work entry" : "EA makes " + i.GetType().Name + ", its Test says " + i.Test();
                s += ", allowed " + sWpfzCareer.IsAllowedToWork() + ", work hour " + sWpfzCareer.ShouldBeAtWork() + ", special day " + sWpfzCareer.SpecialWorkDay + ", day length " + sWpfzCareer.DayLength + ", queue";
                foreach (InteractionInstance e in sWpfzSim.InteractionQueue.InteractionList) s += " " + e.GetType().Name;
                return s;
            }
            catch (Exception e) { return "the question threw " + e.GetType().Name; }
        }

        // Whole hours from now to the first time in the hour before this career's start on a work day; -1 = none within 8 days.
        static int WpfzHoursAhead(Career c)
        {
            DateAndTime now = SimClock.CurrentTime();
            for (int k = 0; k < 24 * 8; k++)
            {
                DateAndTime t = new DateAndTime(now.Ticks + SimClock.ConvertToTicks(k, TimeUnit.Hours));
                float toStart = (c.StartTime - t.Hour + 24f) % 24f;
                if (toStart <= 0f || toStart > Math.Min(1f, c.NumHoursEarlyCanShowUpForWork)) continue;
                DateAndTime start = new DateAndTime(t.Ticks + SimClock.ConvertToTicks(toStart * 60f + 5f, TimeUnit.Minutes));
                if (c.IsWorkHour(start)) return k;
            }
            return -1;
        }

        static Delegate WpfzFn(Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("workpushretry_force: " + t.Name + "." + name + " not found");
            return Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sWpfzCareer, m);  // bind-ok: concrete
        }

        static object WpfzGuest(MethodInfo check)
        {
            Sim s = sWpfzSim;
            InteractionQueue q = s.InteractionQueue;
            object[] fire = { "fire " + s.SimDescription.SimDescriptionId };
            int[] c = WpfzCounters(), c0 = (int[])c.Clone();
            bool free, guest, refused, queued;
            int asked, would;
            string during = "", after;
            Sims3.Gameplay.Situations.HouseParty party = null;
            object[] own = WpfzAside(q);
            try
            {
                ((Sims3.Gameplay.Function)WpfzFn(typeof(Occupation), "CreateGoToWorkHandle"))();
                free = !s.IsSelectable && !Sims3.Gameplay.Situations.Party.IsGuestAtAParty(s) && sWpfzCareer.CreateWorkInteractionInstance().Test();
                party = new Sims3.Gameplay.Situations.HouseParty();
                party.Guests.Add(s);
                s.AssignRole(party);
                guest = Sims3.Gameplay.Situations.Party.IsGuestAtAParty(s);
                refused = !sWpfzCareer.CreateWorkInteractionInstance().Test();
                for (int n = 0; n < 3; n++) during += (n > 0 ? ", " : "") + check.Invoke(null, fire);
                asked = c[kWpfzAsked] - c0[kWpfzAsked];
                would = c[kWpfzWould] - c0[kWpfzWould];
                WpfzPartyOver(party);
                party = null;
                after = check.Invoke(null, fire) as string;
                queued = WpfzQueued() != null;
            }
            finally
            {
                if (party != null) WpfzPartyOver(party);
                WpfzBack(q, own);
            }
            int armed = c[30264] - c0[30264], err = c[kWpfzErr] - c0[kWpfzErr], asked2 = c[kWpfzAsked] - c0[kWpfzAsked] - asked;
            bool real = armed == 1 && free && guest && refused && err == 0;
            string verdict = !real ? "NOBUG" : asked > 0 || would > 0 ? "BROKEN" : asked2 == 1 && queued ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "workpushretry guest (switch " + (ModOn("workpushretry") == true ? "on" : "off") + "): SIMULATED, an NPC (" + sWpfzCareer.GetType().Name + "), watches " + armed
                + ", work allowed before the party " + free + ", guest " + guest + ", EA refuses a guest " + refused + ", as a guest: " + during + ", asked " + asked + ", would " + would
                + "; after the party: " + after + ", asked " + asked2 + ", now queued " + queued + "; errors " + err + "; verdict: " + verdict;
            return o;
        }

        static void WpfzPartyOver(Sims3.Gameplay.Situations.HouseParty party)
        {
            party.Guests.Clear();
            sWpfzSim.RemoveRole(party);
            if (!party.SituationExited) party.Exit();
        }

        static object ForceWorkPushRetry(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null; Career pc = null; int best = -1;
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || s == PlumbBob.SelectedActor || s.SimDescription == null) continue;
                    if (s.Household == null || s.Household == Household.ActiveHousehold || sWpfzUsed.Contains(s.SimDescription.SimDescriptionId)) continue;
                    Career c = s.SimDescription.Occupation as Career;
                    if (c == null || c is School || c.CurLevel == null || c.CareerLoc == null || c.StartTime < 0f || c.IsAtWork || s.InteractionQueue == null) continue;
                    sWpfzSim = s; sWpfzCareer = c;
                    if (WpfzQueued() != null) continue;
                    int k = WpfzHoursAhead(c);
                    if (k >= 0 && (best < 0 || k < best)) { best = k; pick = s; pc = c; }
                }
                if (pick == null) throw new McpException("hollow: workpushretry_force: no instantiated NPC with a rabbit-hole job and a work day within 8 days");
                for (int i = 0; i < best; i++) SimClock.AddOneHour();
                pc.SetHoursUntilWork();
                sWpfzSim = pick; sWpfzCareer = pc; sWpfzUsed.Add(pick.SimDescription.SimDescriptionId);
                Dictionary<string, object> r = Util.Obj();
                r["career"] = pc.GetType().Name; r["start"] = pc.StartTime; r["hour"] = SimClock.CurrentTime().Hour;
                r["hours_moved"] = best; r["hours_until_work"] = pc.HoursUntilWork;
                return r;
            }
            if (sWpfzSim == null || sWpfzCareer == null) throw new McpException("workpushretry_force: run op setup first");
            if (op != "run" && op != "guest") throw new McpException("workpushretry_force: op setup|run|guest");
            const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo create = typeof(Occupation).GetMethod("CreateGoToWorkHandle", all, null, Type.EmptyTypes, null);
            MethodInfo push = typeof(Career).GetMethod("RegularWorkDayGoToWorkHandle", all, null, Type.EmptyTypes, null);
            if (create == null || push == null) throw new McpException("workpushretry_force: Occupation.CreateGoToWorkHandle / Career.RegularWorkDayGoToWorkHandle not found");
            MethodInfo check = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type f = asm.GetType("Ts3Fixes.Fixes", false);
                if (f != null) { check = f.GetMethod("WorkPushRetryCheck"); if (check != null) break; }
            }
            if (check == null) throw new McpException("workpushretry_force: ts3fixes WorkPushRetryCheck not found");
            if (op == "guest") return WpfzGuest(check);
            int[] c0 = (int[])WpfzCounters().Clone();
            InteractionQueue q = sWpfzSim.InteractionQueue;
            int armed; bool pushed, lost, queued; string fired, why = "";
            object[] own = WpfzAside(q);
            try
            {
                // bound delegates: both methods are hooked, so Invoke would throw
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sWpfzCareer, create))();  // bind-ok: concrete
                armed = WpfzCounters()[30264] - c0[30264];
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sWpfzCareer, push))();  // bind-ok: concrete
                pushed = WpfzQueued() != null;
                if (!pushed) why = " (" + WpfzWhy() + ")";
                q.CancelAllInteractions(); // EA's own cancel: UserCanceled, but no click of the player
                lost = pushed && WpfzQueued() == null;
                fired = lost && armed == 1 ? check.Invoke(null, new object[] { "fire " + sWpfzSim.SimDescription.SimDescriptionId }) as string : "not fired";
                queued = WpfzQueued() != null;
                if (lost && !queued) why = " (" + WpfzWhy() + ")";
            }
            finally { WpfzBack(q, own); }
            int[] c2 = WpfzCounters();
            int would = c2[kWpfzWould] - c0[kWpfzWould], fixd = c2[kWpfzNpc] - c0[kWpfzNpc] + c2[kWpfzHh] - c0[kWpfzHh], err = c2[kWpfzErr] - c0[kWpfzErr],
                asked = c2[kWpfzAsked] - c0[kWpfzAsked], refused = c2[kWpfzRefused] - c0[kWpfzRefused];
            bool? on = ModOn("workpushretry");
            string verdict = err > 0 || !lost ? "NOBUG" : !queued && would > 0 && fixd == 0 ? "BROKEN" : queued && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "workpushretry force (switch " + (on == true ? "on" : "off") + "): SIMULATED, an NPC (" + sWpfzCareer.GetType().Name + ", start " + sWpfzCareer.StartTime
                + "), watches " + armed + ", EA's push queued " + pushed + ", lost to EA's cancel " + lost + ", " + fired
                + "; now queued " + queued + why + "; would " + would + ", fixed " + fixd + ", asked " + asked + ", refused " + refused + ", errors " + err
                + "; verdict: " + verdict;
            o["would_30260"] = would; o["fixed_30261_30262"] = fixd; o["errors_30263"] = err;
            return o;
        }
    }
}
