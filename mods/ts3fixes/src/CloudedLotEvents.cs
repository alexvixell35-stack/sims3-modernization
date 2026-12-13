using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // cloudedlotevents (docs/2014, default on, needs cloudedborn): public events for other script mods. A mod that keeps its own
    // list of objects (or adds its interactions in a world-load walk) learns when a clouded lot's objects leave the world and when
    // they are back, and can ask whether a lot is out right now. Without them a mod only sees objects vanish and new ones appear.
    //   LotPagedOut(lotId): the lot's objects are gone (a re-cloud drop that ended clean). Not raised for a drop that failed.
    //   LotPagedIn(lotId): the lot's objects are back and initialised (after the page-in check, born lots and re-clouded lots alike),
    //   before CloudedModPlaced hands them to World.OnObjectPlacedInLot subscribers.
    //   IsClouded(lotId): true while the lot is out, paging in, or being dropped.
    // No "about to page out" event on purpose: a handler that changed a frozen lot inside the drop would break its census (and
    // teardown callbacks that re-enter a loader are a known failure class elsewhere). Both events are raised on the next clouded
    // tick, outside the page-in check and the drop, one try/catch per handler; a throw is logged, never passed on.
    // Mods bind by reflection, so they need no reference to this assembly:
    //   Type t = Type.GetType("Ts3Fixes.CloudedLots, Ts3Fixes");
    //   if (t != null) t.GetEvent("LotPagedIn").AddEventHandler(null, new Action<ulong>(MyLotIn));
    // Memory only, nothing saved; no Sim and no object is touched here. Line (only when a mod subscribed):
    //   "cloudedlotevents: paged-in|paged-out lot= handlers= throws= ms= [first-throw=Type.Method: Exception]"
    public static class CloudedLots
    {
        public static event Action<ulong> LotPagedIn;
        public static event Action<ulong> LotPagedOut;

        public static bool IsClouded(ulong lotId) { return Fixes.LeClouded(lotId); }

        internal static int Raise(bool pagedIn, ulong lotId, out int throws, out string firstThrow)
        {
            Action<ulong> ev = pagedIn ? LotPagedIn : LotPagedOut;
            throws = 0;
            firstThrow = null;
            if (ev == null) return 0;
            Delegate[] list = ev.GetInvocationList();
            foreach (Delegate d in list)
            {
                try { ((Action<ulong>)d)(lotId); }
                catch (Exception x)
                {
                    throws++;
                    if (firstThrow == null) firstThrow = (d.Method.DeclaringType != null ? d.Method.DeclaringType.FullName : "?") + "." + d.Method.Name + ": " + x.GetType().Name;
                }
            }
            return list.Length;
        }
    }

    public static partial class Fixes
    {
        struct LeItem { public ulong Id; public bool In; }
        static readonly List<LeItem> sLeQueue = new List<LeItem>();
        static bool sLeArmed;
        static int sLeIn, sLeOut, sLeBad;

        static bool LeOn() { return ShortcutOn("cloudedlotevents") && ShortcutOn("cloudedborn"); }

        internal static bool LeClouded(ulong id) { return CbNotDone(id) || RcSlicing(id); }

        static void LeQueue(ulong id, bool pagedIn)
        {
            if (!LeOn()) return;
            LeItem it;
            it.Id = id;
            it.In = pagedIn;
            sLeQueue.Add(it);
        }

        static void LeReset() { sLeQueue.Clear(); }

        // once per clouded tick, after the checks and the re-cloud trigger ran
        static void LeStep()
        {
            if (sLeQueue.Count == 0) return;
            LeItem[] items = sLeQueue.ToArray();
            sLeQueue.Clear();
            foreach (LeItem it in items)
            {
                int throws;
                string first;
                long t0 = CbNowUs();
                int n = CloudedLots.Raise(it.In, it.Id, out throws, out first);
                if (n > 0)
                    DiagLine("cloudedlotevents: " + (it.In ? "paged-in" : "paged-out") + " lot=0x" + it.Id.ToString("X16") + " handlers=" + n + " throws=" + throws
                        + " ms=" + ((CbNowUs() - t0) / 1000.0).ToString("F1") + (first != null ? " first-throw=" + first : ""));
            }
        }

        // test only (repro cloudedlotevents-check): reflect_call Ts3Fixes.Fixes.CloudedLotEventsCheck(op), op arm | status.
        // arm subscribes two counting handlers once and zeroes the counts; bad counts events whose IsClouded answer disagrees.
        public static string CloudedLotEventsCheck(string op)
        {
            if (op == "arm")
            {
                if (!sLeArmed) { CloudedLots.LotPagedIn += LeTestIn; CloudedLots.LotPagedOut += LeTestOut; sLeArmed = true; }
                sLeIn = sLeOut = sLeBad = 0;
                return "cloudedlotevents: armed on=" + (LeOn() ? 1 : 0);
            }
            if (op == "status") return "cloudedlotevents: status on=" + (LeOn() ? 1 : 0) + " in=" + sLeIn + " out=" + sLeOut + " bad=" + sLeBad + " queued=" + sLeQueue.Count;
            return "cloudedlotevents: unknown op " + op;
        }

        static void LeTestIn(ulong id) { sLeIn++; if (CloudedLots.IsClouded(id)) sLeBad++; }
        static void LeTestOut(ulong id) { sLeOut++; if (!CloudedLots.IsClouded(id)) sLeBad++; }
    }
}
