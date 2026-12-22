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
        delegate bool SafRouteFn(Sim actor);
        static void RegisterForceSmartAppHand() { Dispatcher.Register("smartapphand_force", ForceSmartAppHand); }

        static Sim sSafSim;
        static PhoneSmart sSafPhone;
        static bool sSafGiven;
        static int[] sSafBase;
        const int kSafWould = 35200, kSafFixed = 35201, kSafLoad = 35202, kSafErr = 35203;
        const BindingFlags kSafAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] SafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSafErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SafBusy(PhoneSmart p)
        {
            FieldInfo f = typeof(Phone).GetField("HandsetPickedUp", kSafAll);
            return f != null && (bool)f.GetValue(p);
        }

        static object ForceSmartAppHand(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                try { if (sSafPhone != null && !sSafPhone.HasBeenDestroyed && sSafPhone.HandSet != null) sSafPhone.RemoveHandObject(); } catch (Exception) { }  // the earlier arm's left-over
                SafUndo();
                sSafTried.Clear();
                SafPick();
                sSafBase = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sSafSim.FullName; r["phone_given"] = sSafGiven;
                return r;
            }
            if (op == "undo") { bool had = sSafGiven; SafUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sSafSim == null || sSafPhone == null) throw new McpException("smartapphand_force: run op setup first");
            if (op == "push") { Dictionary<string, object> p = Util.Obj(); p["queued"] = SafPush(); return p; }
            if (op == "ready")
            {
                bool hand = sSafPhone.HandSet != null, requeued = false;
                InteractionInstance head = sSafSim.InteractionQueue.GetHeadInteraction();
                // Something else holds the queue (12-22 load: a trip to another lot, which a cancel did not end, for all 150 s): cancelled
                // again after 10 polls, another Sim after 20.
                if (hand || head == null || SafIsApp(head)) sSafHeld = 0;
                else if (++sSafHeld == 10) sSafSim.InteractionQueue.CancelAllInteractions();
                else if (sSafHeld >= 20)
                {
                    sSafTried.Add(sSafSim);
                    SafUndo();
                    SafPick();
                    head = null;
                }
                if (!hand && !SafAppQueued()) requeued = SafPush();
                Dictionary<string, object> q = Util.Obj();
                q["ready"] = hand; q["sim"] = sSafSim.FullName; q["doing"] = head == null ? "none" : head.GetType().Name; q["requeued"] = requeued;
                return q;
            }
            if (op == "reset")
            {
                if (sSafPhone.HandSet == null) throw new McpException("smartapphand_force: the hand object is not out (poll op ready after push, then reset at once)");
                sSafBase = (int[])SafCounters().Clone();
                sSafSim.SetObjectToReset();
                Dictionary<string, object> r = Util.Obj(); r["reset"] = true; return r;
            }
            if (op != "read") throw new McpException("smartapphand_force: op setup|push|ready|reset|read|undo");
            if (sSafBase == null) throw new McpException("smartapphand_force: run op reset before read");
            bool heldBefore = sSafPhone.HandSet != null, busyBefore = SafBusy(sSafPhone);
            MethodInfo route = typeof(PhoneCell).GetMethod("RouteToPhone", kSafAll);
            if (route != null) ((SafRouteFn)Delegate.CreateDelegate(typeof(SafRouteFn), sSafPhone, route))(sSafSim);  // bind-ok: EA's concrete PhoneCell.RouteToPhone (hooked by a fix: MethodInfo.Invoke throws TargetException);  // what PlaceCall asks first (the fix's call check)
            bool held = sSafPhone.HandSet != null, busy = SafBusy(sSafPhone);
            int[] c = SafCounters();
            int would = c[kSafWould] - sSafBase[kSafWould], fix = c[kSafFixed] - sSafBase[kSafFixed], err = c[kSafErr] - sSafBase[kSafErr];
            bool? on = ModOn("smartapphand");
            string verdict = err > 0 ? "NOBUG" : held && busy && would > 0 && fix == 0 ? "BROKEN" : !held && !busy && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "smartapphand force (switch " + (on == true ? "on" : "off") + "): " + sSafSim.FullName + (sSafGiven ? " (smartphone given)" : "")
                + ", after the reset: hand object " + (heldBefore ? "held" : "gone") + ", busy " + busyBefore + "; after the call check: hand object "
                + (held ? "held" : "gone") + ", busy " + busy + "; would " + would + ", put away " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_35200"] = would; res["fixed_35201"] = fix; res["errors_35203"] = err; res["fixed_load_35202"] = c[kSafLoad];
            return res;
        }

        static readonly List<Sim> sSafTried = new List<Sim>();
        static int sSafHeld;

        // A standing, idle NPC or household Sim on a lot, not one that was given up on. His own ideas are switched off until undo.
        static void SafPick()
        {
            Sim pick = null, spare = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s == Sim.ActiveActor || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove || s.Inventory == null
                    || s.InteractionQueue == null || !s.IsStandingIdle || s.IsRouting || !s.InteractionQueue.IsInteractionQueueEmpty() || s.LotCurrent == null || s.LotCurrent.IsWorldLot || sSafTried.Contains(s)) continue;
                PhoneSmart p = s.Inventory.Find<PhoneSmart>();
                if (p != null && p.HandSet == null) { pick = s; sSafPhone = p; break; }
                if (spare == null && p == null) spare = s;
            }
            if (pick == null && spare != null)
            {
                PhoneSmart p = GlobalFunctions.CreateObjectOutOfWorld("PhoneSmart", ProductVersion.EP9) as PhoneSmart;
                if (p != null && spare.Inventory.TryToAdd(p)) { pick = spare; sSafPhone = p; sSafGiven = true; }
                else if (p != null) p.Destroy();
            }
            if (pick == null) throw new McpException("smartapphand_force: no idle teen or older human Sim on a lot has (or could take) a smartphone");
            sSafSim = pick;
            sSafHeld = 0;
            pick.InteractionQueue.CancelAllInteractions();
            pick.Autonomy.IncrementAutonomyDisabled();
            sSafQuiet = pick;
        }

        static Sim sSafQuiet;

        static bool SafIsApp(InteractionInstance i) { return i.InteractionDefinition.GetType() == SafApp().GetType(); }

        static InteractionDefinition SafApp()
        {
            Type t = typeof(Phone).GetNestedType("BrowseTheWeb", kSafAll);
            FieldInfo sf = t == null ? null : t.GetField("Singleton", kSafAll);
            InteractionDefinition def = sf == null ? null : sf.GetValue(null) as InteractionDefinition;
            if (def == null) throw new McpException("smartapphand_force: Phone.BrowseTheWeb.Singleton not found");
            return def;
        }

        static bool SafPush()
        {
            return sSafSim.InteractionQueue.Add(SafApp().CreateInstance(sSafPhone, sSafSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
        }

        static bool SafAppQueued() { return sSafSim.InteractionQueue.HasInteractionOfType(SafApp()); }

        static void SafUndo()
        {
            if (sSafQuiet != null && !sSafQuiet.HasBeenDestroyed && sSafQuiet.Autonomy != null) sSafQuiet.Autonomy.DecrementAutonomyDisabled();
            sSafQuiet = null;
            try
            {
                if (sSafGiven && sSafPhone != null && !sSafPhone.HasBeenDestroyed)
                {
                    if (sSafPhone.HandSet != null) sSafPhone.RemoveHandObject();
                    if (sSafSim != null && sSafSim.Inventory != null) sSafSim.Inventory.TryToRemove(sSafPhone);
                    sSafPhone.Destroy();
                }
            }
            catch (Exception) { }
            sSafGiven = false; sSafPhone = null;
        }
    }
}
