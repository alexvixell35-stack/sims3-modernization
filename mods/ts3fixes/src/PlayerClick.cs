using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using HudModel = Sims3.Gameplay.UI.HudModel;

namespace Ts3Fixes
{
    // Which orders did the player click away on the queue on screen? No switch and no effect of its own: a fix that must not bring back
    // what the player removed asks here. The exit reason does not tell: EA's own CancelAllInteractions (lightning, a meteor, an answered
    // phone, a role) leaves the same UserCanceled as a click. [verified, decompiled]
    // The queue on screen has three ways out, all in HudModel: CancelInteraction (an order), CancelSocializing (the picture of the partner)
    // and CancelPosture (the picture of the seat or bed). Not seen here, as they do not go through it: "Stop" and leaving a group from the
    // pie menu, free will switched off, a reset, a trip or a move out.
    // In doubt it was the player: a click on running work counts for everything that runs with it, for the orders of its group (EA's
    // continuations) and for the partner's half of a social.
    // The same file in several branches, byte for byte: change it in all of them. ApplyPlayerClick may be called by every fix that asks.
    public static partial class Fixes
    {
        // Numbers and a type only, never the order or the Sim: a note may outlive both.
        sealed class PlcNote
        {
            public ulong Id, Group, Who;  // Who = SimDescriptionId
            public Type Def;
            public long Ticks;
        }

        // One order in the queue at the click; lives as long as the call.
        sealed class PlcSeen
        {
            public InteractionInstance Order;
            public PlcNote Own, Partner;
            public bool Clicked, Runs, Was;
        }

        const int kPlcKeep = 256;  // our own number: the newest notes that are kept; a session has far fewer clicks between a cancel and the question
        static readonly List<PlcNote> sPlcNotes = new List<PlcNote>();
        static List<PlcSeen> sPlcOpen;  // while EA's method runs: the callbacks of an order that still waited come in the middle of it
        static bool sPlcDone, sPlcIn;
        static readonly FieldInfo sPlcRunning = typeof(InteractionQueue).GetField("mRunningInteractions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // For a fix that has to look at the clicked order itself, before EA ends it.
        delegate void PlcTell(InteractionInstance order, Sim who);
        static readonly List<PlcTell> sPlcTell = new List<PlcTell>();

        static void ApplyPlayerClick()
        {
            if (sPlcDone) return;
            sPlcDone = true;
            bool order = Patch(typeof(HudModel), "CancelInteraction", new Type[] { typeof(ulong) }, typeof(PlcOrderHook), "OrderHook", "OrderOrig");
            bool talk = Patch(typeof(HudModel), "CancelSocializing", Type.EmptyTypes, typeof(PlcTalkHook), "TalkHook", "TalkOrig");
            bool seat = Patch(typeof(HudModel), "CancelPosture", Type.EmptyTypes, typeof(PlcSeatHook), "SeatHook", "SeatOrig");
            sPlcIn = order && talk && seat;
            World.OnWorldLoadFinishedEventHandler -= PlcWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += PlcWorldLoaded;
        }

        static void PlcWorldLoaded(object sender, EventArgs e) { sPlcNotes.Clear(); sPlcOpen = null; }

        internal static string PlcState() { return "click hooks=" + sPlcIn + " (" + EpSwapCount(typeof(PlcOrderHook)) + "/" + EpSwapCount(typeof(PlcTalkHook)) + "/" + EpSwapCount(typeof(PlcSeatHook)) + ") notes=" + sPlcNotes.Count; }

        // ---- the question ------------------------------------------------------------------------------------------------

        // Did the player click this order away, or the one it runs under? Asking does not use the note up.
        internal static bool PlcByPlayer(InteractionInstance i)
        {
            if (i == null) return false;
            if (PlcNoted(i)) return true;
            Sim s = i.InstanceActor;
            InteractionQueue q = s == null || s.HasBeenDestroyed ? null : s.InteractionQueue;
            if (q != null && q.IsRunning(i, true) && PlcNoted(q.GetHeadInteraction())) return true;
            if (sPlcIn) return false;
            // no hook: the reason is all there is, and it counts as the player's
            const ExitReason click = ExitReason.UserCanceled | ExitReason.CancelledByPosture;
            return i.Cancelled && (i.CancelledReason & click) != 0 || q != null && q.IsRunning(i, true) && s.HasExitReason(click);
        }

        // Did the player click an order of this kind away from this Sim since then? For an order that nobody has kept.
        internal static bool PlcByPlayer(ulong simDescriptionId, Type definition, long sinceTicks)
        {
            foreach (PlcNote n in sPlcNotes)
                if (n.Who == simDescriptionId && n.Def == definition && n.Ticks >= sinceTicks) return true;
            return false;
        }

        static bool PlcNoted(InteractionInstance i)
        {
            if (i == null) return false;
            foreach (PlcNote n in sPlcNotes)
                if (PlcSame(n.Id, n.Group, i.Id, i.GroupId)) return true;
            if (sPlcOpen != null)
                foreach (PlcSeen o in sPlcOpen)
                    if (PlcSame(o.Own.Id, o.Own.Group, i.Id, i.GroupId) || o.Partner != null && PlcSame(o.Partner.Id, o.Partner.Group, i.Id, i.GroupId)) return true;
            return false;
        }

        // ---- pure rules --------------------------------------------------------------------------------------------------

        internal static bool PlcSame(ulong id, ulong group, ulong otherId, ulong otherGroup) { return id == otherId || group != 0 && group == otherGroup; }

        // Did this click end the order? runningHit = the click ended something that runs: EA then gives the reason to the Sim, so to all of it.
        internal static bool PlcHit(bool clicked, bool gone, bool cancelled, bool wasCancelled, bool byId, bool runs, bool runningHit)
        {
            return clicked || gone || cancelled && (!wasCancelled || !byId) || runs && runningHit;
        }

        // Read-only, for the checks of the fixes that ask.
        internal static bool PlcRows()
        {
            return PlcSame(5, 5, 5, 5) && PlcSame(5, 5, 7, 5) && !PlcSame(5, 5, 7, 7) && !PlcSame(5, 0, 7, 0)
                && PlcHit(true, false, false, false, true, false, false) && PlcHit(false, true, false, false, true, false, false)
                && PlcHit(false, false, true, false, true, false, false) && !PlcHit(false, false, true, true, true, false, false)
                && PlcHit(false, false, true, true, false, false, false) && PlcHit(false, false, false, false, true, true, true)
                && !PlcHit(false, false, false, false, true, false, true) && !PlcHit(false, false, false, false, true, true, false);
        }

        // ---- the click ---------------------------------------------------------------------------------------------------

        static PlcNote PlcMake(InteractionInstance i)
        {
            PlcNote n = new PlcNote();
            n.Id = i.Id; n.Group = i.GroupId; n.Ticks = SimClock.CurrentTicks;
            n.Who = i.InstanceActor == null || i.InstanceActor.SimDescription == null ? 0UL : i.InstanceActor.SimDescription.SimDescriptionId;
            n.Def = i.InteractionDefinition == null ? null : i.InteractionDefinition.GetType();
            return n;
        }

        static void PlcAdd(List<PlcSeen> seen, InteractionInstance i, bool runs, bool clicked)
        {
            if (i == null) return;
            foreach (PlcSeen o in seen) if (o.Order == i) return;
            PlcSeen p = new PlcSeen();
            p.Order = i; p.Own = PlcMake(i); p.Was = i.Cancelled; p.Runs = runs; p.Clicked = clicked;
            InteractionInstance half = i.LinkedInteractionInstance;  // EA unties the two while it ends them
            if (half != null) p.Partner = PlcMake(half);
            seen.Add(p);
        }

        // id 0: a click on a picture; which orders it ends is only known afterwards
        static List<PlcSeen> PlcBefore(ulong id)
        {
            try
            {
                Sim s = Sim.ActiveActor;
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return null;
                InteractionQueue q = s.InteractionQueue;
                List<PlcSeen> seen = new List<PlcSeen>();
                bool found = id == 0;
                foreach (InteractionInstance i in q.InteractionList)
                {
                    if (i == null) continue;
                    bool clicked = id != 0 && i.Id == id;
                    found |= clicked;
                    PlcAdd(seen, i, q.IsRunning(i, true), clicked);
                }
                if (!found) return null;
                IEnumerable<InteractionInstance> running = sPlcRunning == null ? null : sPlcRunning.GetValue(q) as IEnumerable<InteractionInstance>;
                if (running != null) foreach (InteractionInstance i in running) PlcAdd(seen, i, true, false);
                else PlcAdd(seen, q.RunningInteraction, true, false);
                sPlcOpen = seen;
                foreach (PlcSeen o in seen)
                    if (o.Clicked || id == 0)
                        foreach (PlcTell t in sPlcTell)
                            try { t(o.Order, s); } catch (Exception) { }
                return seen;
            }
            catch (Exception) { return sPlcOpen; }
        }

        static void PlcAfter(ulong id, List<PlcSeen> seen)
        {
            sPlcOpen = null;
            if (seen == null) return;
            try
            {
                bool runningHit = false;
                foreach (PlcSeen o in seen)
                    if (o.Runs && PlcHit(o.Clicked, false, o.Order.Cancelled, o.Was, id != 0, false, false)) runningHit = true;
                foreach (PlcSeen o in seen)
                {
                    Sim s = o.Order.InstanceActor;
                    bool gone = s == null || s.InteractionQueue == null || !PlcInQueue(s.InteractionQueue, o.Order);
                    if (!PlcHit(o.Clicked, gone, o.Order.Cancelled, o.Was, id != 0, o.Runs, runningHit)) continue;
                    PlcKeep(o.Own);
                    if (o.Partner != null) PlcKeep(o.Partner);
                }
            }
            catch (Exception)
            {
                foreach (PlcSeen o in seen) if (o.Clicked || id == 0) PlcKeep(o.Own);
            }
        }

        static bool PlcInQueue(InteractionQueue q, InteractionInstance i)
        {
            if (q.IsRunning(i, true)) return true;
            foreach (InteractionInstance o in q.InteractionList) if (o == i) return true;
            return false;
        }

        static void PlcKeep(PlcNote n)
        {
            for (int k = sPlcNotes.Count - 1; k >= 0; k--) if (sPlcNotes[k].Id == n.Id) sPlcNotes.RemoveAt(k);
            if (sPlcNotes.Count >= kPlcKeep) sPlcNotes.RemoveAt(0);
            sPlcNotes.Add(n);
        }

        public class PlcOrderHook
        {
            public bool OrderHook(ulong id)
            {
                List<PlcSeen> seen = PlcBefore(id);
                try { return OrderOrig(id); }
                finally { PlcAfter(id, seen); }
            }
            public bool OrderOrig(ulong id) { return false; }
        }

        public class PlcTalkHook
        {
            public void TalkHook()
            {
                List<PlcSeen> seen = PlcBefore(0);
                try { TalkOrig(); }
                finally { PlcAfter(0, seen); }
            }
            public void TalkOrig() { }
        }

        public class PlcSeatHook
        {
            public void SeatHook()
            {
                List<PlcSeen> seen = PlcBefore(0);
                try { SeatOrig(); }
                finally { PlcAfter(0, seen); }
            }
            public void SeatOrig() { }
        }
    }
}
