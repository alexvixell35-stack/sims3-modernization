using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // smartapphand_force (repro smartapphand-force, docs/3600): a smartphone app reset mid-use leaves the phone busy.
    //   {op: "setup"}  picks an instantiated human Sim (teen or older, not the active Sim) with a smartphone in the inventory;
    //                  if none has one, gives one an EA smartphone ("PhoneSmart", EP9) that "undo" takes back. Cancels its queue.
    //   {op: "push"}   queues EA's own Browse the Web app (Phone.BrowseTheWeb) on that phone, as a player order would.
    //   {op: "ready"}  {ready: the hand object is out}, plus what the Sim is doing. Poll it every second after push: the app
    //                  holds the hand object only while it browses two pages, so a fixed 60 s wait came after its end (12-22).
    //                  An app that ended or was dropped before a poll saw the hand object is queued again.
    //   {op: "reset"}  once the app has taken the hand object out (HandSet set), resets the Sim (SetObjectToReset): EA's reset
    //                  runs the app's Cleanup only, which never puts the hand object away. Remembers the counters.
    //   {op: "read"}   asks the phone what an outgoing call asks first (PhoneCell.RouteToPhone, where the fix checks), then
    //                  line "smartapphand force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                  BROKEN = still holding the hand object (busy) and would up; FIXED = put away and fixed up.
    //   {op: "undo"}   takes back a smartphone setup gave.
    public static partial class Handlers
    {
        delegate bool SafwRouteFn(Sim actor);
        static void RegisterForceSmartAppHand() { Dispatcher.Register("smartapphand_force", ForceSmartAppHand); }

        static Sim sSafwSim;
        static PhoneSmart sSafwPhone;
        static bool sSafwGiven;
        static int[] sSafwBase;
        const int kSafwWould = 35200, kSafwFixed = 35201, kSafwLoad = 35202, kSafwErr = 35203;
        const BindingFlags kSafwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] SafwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSafwErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SafwBusy(PhoneSmart p)
        {
            FieldInfo f = typeof(Phone).GetField("HandsetPickedUp", kSafwAll);
            return f != null && (bool)f.GetValue(p);
        }

        static object ForceSmartAppHand(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                try { if (sSafwPhone != null && !sSafwPhone.HasBeenDestroyed && sSafwPhone.HandSet != null) sSafwPhone.RemoveHandObject(); } catch (Exception) { }  // the earlier arm's left-over
                SafwUndo();
                sSafwTried.Clear();
                SafwPick();
                sSafwBase = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sSafwSim.FullName; r["phone_given"] = sSafwGiven;
                return r;
            }
            if (op == "undo") { bool had = sSafwGiven; SafwUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sSafwSim == null || sSafwPhone == null) throw new McpException("smartapphand_force: run op setup first");
            if (op == "push") { Dictionary<string, object> p = Util.Obj(); p["queued"] = SafwPush(); return p; }
            if (op == "ready")
            {
                bool hand = sSafwPhone.HandSet != null, requeued = false;
                InteractionInstance head = sSafwSim.InteractionQueue.GetHeadInteraction();
                // Something else holds the queue (12-22 load: a trip to another lot, which a cancel did not end, for all 150 s): cancelled
                // again after 10 polls, another Sim after 20.
                if (hand || head == null || SafwIsApp(head)) sSafwHeld = 0;
                else if (++sSafwHeld == 10) sSafwSim.InteractionQueue.CancelAllInteractions();
                else if (sSafwHeld >= 20)
                {
                    sSafwTried.Add(sSafwSim);
                    SafwUndo();
                    SafwPick();
                    head = null;
                }
                if (!hand && !SafwAppQueued()) requeued = SafwPush();
                Dictionary<string, object> q = Util.Obj();
                q["ready"] = hand; q["sim"] = sSafwSim.FullName; q["doing"] = head == null ? "none" : head.GetType().Name; q["requeued"] = requeued;
                return q;
            }
            if (op == "reset")
            {
                if (sSafwPhone.HandSet == null) throw new McpException("smartapphand_force: the hand object is not out (poll op ready after push, then reset at once)");
                sSafwBase = (int[])SafwCounters().Clone();
                sSafwSim.SetObjectToReset();
                Dictionary<string, object> r = Util.Obj(); r["reset"] = true; return r;
            }
            if (op != "read") throw new McpException("smartapphand_force: op setup|push|ready|reset|read|undo");
            if (sSafwBase == null) throw new McpException("smartapphand_force: run op reset before read");
            bool heldBefore = sSafwPhone.HandSet != null, busyBefore = SafwBusy(sSafwPhone);
            MethodInfo route = typeof(PhoneCell).GetMethod("RouteToPhone", kSafwAll);
            if (route != null) ((SafwRouteFn)Delegate.CreateDelegate(typeof(SafwRouteFn), sSafwPhone, route))(sSafwSim);  // bind-ok: EA's concrete PhoneCell.RouteToPhone (hooked by a fix: MethodInfo.Invoke throws TargetException);  // what PlaceCall asks first (the fix's call check)
            bool held = sSafwPhone.HandSet != null, busy = SafwBusy(sSafwPhone);
            int[] c = SafwCounters();
            int would = c[kSafwWould] - sSafwBase[kSafwWould], fix = c[kSafwFixed] - sSafwBase[kSafwFixed], err = c[kSafwErr] - sSafwBase[kSafwErr];
            bool? on = ModOn("smartapphand");
            string verdict = err > 0 ? "NOBUG" : held && busy && would > 0 && fix == 0 ? "BROKEN" : !held && !busy && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "smartapphand force (switch " + (on == true ? "on" : "off") + "): " + sSafwSim.FullName + (sSafwGiven ? " (smartphone given)" : "")
                + ", after the reset: hand object " + (heldBefore ? "held" : "gone") + ", busy " + busyBefore + "; after the call check: hand object "
                + (held ? "held" : "gone") + ", busy " + busy + "; would " + would + ", put away " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_35200"] = would; res["fixed_35201"] = fix; res["errors_35203"] = err; res["fixed_load_35202"] = c[kSafwLoad];
            return res;
        }

        static readonly List<Sim> sSafwTried = new List<Sim>();
        static int sSafwHeld;

        // A standing, idle NPC or household Sim on a lot, not one that was given up on. His own ideas are switched off until undo.
        static void SafwPick()
        {
            Sim pick = null, spare = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s == Sim.ActiveActor || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.Inventory == null
                    || s.InteractionQueue == null || !s.IsStandingIdle || s.IsRouting || !s.InteractionQueue.IsInteractionQueueEmpty() || s.LotCurrent == null || s.LotCurrent.IsWorldLot || sSafwTried.Contains(s)) continue;
                PhoneSmart p = s.Inventory.Find<PhoneSmart>();
                if (p != null && p.HandSet == null) { pick = s; sSafwPhone = p; break; }
                if (spare == null && p == null) spare = s;
            }
            if (pick == null && spare != null)
            {
                PhoneSmart p = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmart", ProductVersion.EP9) as PhoneSmart;
                if (p != null && spare.Inventory.TryToAdd(p)) { pick = spare; sSafwPhone = p; sSafwGiven = true; }
                else if (p != null) p.Destroy();
            }
            if (pick == null) throw new McpException("smartapphand_force: no idle teen or older human Sim on a lot has (or could take) a smartphone");
            sSafwSim = pick;
            sSafwHeld = 0;
            pick.InteractionQueue.CancelAllInteractions();
            pick.Autonomy.IncrementAutonomyDisabled();
            sSafwQuiet = pick;
        }

        static Sim sSafwQuiet;

        static bool SafwIsApp(InteractionInstance i) { return i.InteractionDefinition.GetType() == SafwApp().GetType(); }

        static InteractionDefinition SafwApp()
        {
            Type t = typeof(Phone).GetNestedType("BrowseTheWeb", kSafwAll);
            FieldInfo sf = t == null ? null : t.GetField("Singleton", kSafwAll);
            InteractionDefinition def = sf == null ? null : sf.GetValue(null) as InteractionDefinition;
            if (def == null) throw new McpException("smartapphand_force: Phone.BrowseTheWeb.Singleton not found");
            return def;
        }

        static bool SafwPush()
        {
            return sSafwSim.InteractionQueue.Add(SafwApp().CreateInstance(sSafwPhone, sSafwSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        static bool SafwAppQueued() { return sSafwSim.InteractionQueue.HasInteractionOfType(SafwApp()); }

        static void SafwUndo()
        {
            if (sSafwQuiet != null && !sSafwQuiet.HasBeenDestroyed && sSafwQuiet.Autonomy != null) sSafwQuiet.Autonomy.DecrementAutonomyDisabled();
            sSafwQuiet = null;
            try
            {
                if (sSafwGiven && sSafwPhone != null && !sSafwPhone.HasBeenDestroyed)
                {
                    if (sSafwPhone.HandSet != null) sSafwPhone.RemoveHandObject();
                    if (sSafwSim != null && sSafwSim.Inventory != null) sSafwSim.Inventory.TryToRemove(sSafwPhone);
                    sSafwPhone.Destroy();
                }
            }
            catch (Exception) { }
            sSafwGiven = false; sSafwPhone = null;
        }
    }
}
