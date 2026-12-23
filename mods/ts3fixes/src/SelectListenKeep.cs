using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.UI;

namespace Ts3Fixes
{
    // hudselectkeep, the siblings (same switch, same shape as the HUD's listener, docs: HudSelectKeep.cs). EventTracker.ProcessEvent
    // drops a listener for the session the first time it throws (catch -> RemoveListener, no script error). Six more UI listeners on
    // kEventSimSelected have no guard of their own [verified, decompiled]:
    //   OpportunityTrackerModel.OnSelectedSimChanged (static): FireOpportunitiesChanged -> every UI subscriber of OpportunitiesChanged
    //   DreamsAndPromisesModel.OnSelectedSimChanged: ActiveDreamsAndPromisesManager.Refresh (builds the wish UI for the new Sim)
    //   DreamsAndPromisesManager.OnSelectedSimChanged (static): SetToUpdate(full, force) on the active manager
    //   MapTagsModel.OnSelectedSimChanged: FireMapTagRefreshAll -> every UI subscriber of MapTagRefreshAll
    //   VisitorTracker.OnSelectedSimChanged: SelectedSim = e.Actor, Rebuild(proximity) (walks the lot's Sims)
    //   Camera.OnSelectedSimChanged (static): FocusOnSim on a household switch
    // A throw in any of them (a UI subscriber reading a Sim that is being destroyed or re-created, the 1210c reset case) leaves the
    // opportunity panel, the wishes, the map tags, the visitor list or the household-switch camera blind to every later selection
    // until the world is loaded again. Fix (hooks installed only when hudselectkeep is on at load): the throw is caught and the
    // listener answers Keep, so the next selection runs EA's handler in full. Nothing is re-bound here: each handler only refreshes
    // from the current selection, which the next event repeats. Log once a session per listener.
    // Gameplay listeners on the same event (same switch; 2026-12-10 sweep of every kEventSimSelected AddListener) [verified, decompiled]:
    //   TombRoomManager.OnSimSelected (static): UpdateTombMusic reads the selected Sim's lot, room and tomb marker
    //   CollectionHelperSingleton.OnSelectedSimChanged (static): Refresh reads the selected Sim's inventory (collection helper glow)
    //   OccultImaginaryFriend.OnSelectedSimChanged (one per friend): RefreshVisibility fades the friend in for its owner only
    // Dropped, the tomb music, the collection helper's search glow or a friend's owner-only visibility stop following the
    // selection for the session (a friend left visible to every Sim, or hidden from its owner). These change game state, so
    // the throw is kept only when it is an NRE and a Sim it reads is gone or reset (destroyed, no description, its description
    // names another Sim, or out of the world); any other throw is passed on to EA as before. Not hooked: UniqueObjectSpawner
    // (generic; reads no Sim), TelemetryStats (telemetry only, no player effect).
    // Counters [8910] listener kept after a throw, [8911] throws passed on (switch off at run time), [9090] gameplay listener
    // kept after a gone-Sim throw, [9091] gameplay throws passed on (switch off, or no gone Sim). Check: HudSelectKeepCheck
    // "siblings arm expect fixed|broken" (repro hudselectkeep-check); the gameplay predicate is not reached by the check.
    public static partial class Fixes
    {
        static bool sSlkReady;
        static readonly List<string> sSlkLogged = new List<string>();

        static void ApplySelectListenKeep()
        {
            Type vt = typeof(HudModel).Assembly.GetType("Sims3.Gameplay.UI.VisitorTracker");
            Type[] ev = new Type[] { typeof(Event) };
            int n = 0;
            if (Patch(typeof(OpportunityTrackerModel), "OnSelectedSimChanged", ev, typeof(SlkHook), "OppHook", "OppOrig")) n++;
            if (Patch(typeof(DreamsAndPromisesModel), "OnSelectedSimChanged", ev, typeof(SlkHook), "DnpHook", "DnpOrig")) n++;
            if (Patch(typeof(DreamsAndPromisesManager), "OnSelectedSimChanged", ev, typeof(SlkHook), "DnmHook", "DnmOrig")) n++;
            if (Patch(typeof(MapTagsModel), "OnSelectedSimChanged", ev, typeof(SlkHook), "MapHook", "MapOrig")) n++;
            if (vt != null && Patch(vt, "OnSelectedSimChanged", ev, typeof(SlkHook), "VisHook", "VisOrig")) n++;
            if (Patch(typeof(Camera), "OnSelectedSimChanged", ev, typeof(SlkHook), "CamHook", "CamOrig")) n++;
            sSlkReady = n > 0;
            if (n < 6) AppliedLog().Add("hudselectkeep siblings: " + n + " of 6 selection listeners hooked");
            int g = 0;
            if (Patch(typeof(TombRoomManager), "OnSimSelected", ev, typeof(SlkHook), "TombHook", "TombOrig")) g++;
            if (Patch(typeof(CollectionHelperSingleton), "OnSelectedSimChanged", ev, typeof(SlkHook), "ColHook", "ColOrig")) g++;
            if (Patch(typeof(OccultImaginaryFriend), "OnSelectedSimChanged", ev, typeof(SlkHook), "IfHook", "IfOrig")) g++;
            sSlgIfDesc = typeof(OccultImaginaryFriend).GetField("mSimDescription", BindingFlags.Instance | BindingFlags.NonPublic);
            sSlgReady = g > 0;
            if (g < 3) AppliedLog().Add("hudselectkeep gameplay: " + g + " of 3 selection listeners hooked");
        }

        static bool sSlgReady;
        static FieldInfo sSlgIfDesc;

        // a Sim a gameplay selection listener reads is gone or being re-created
        static bool SlgGone(Sim s) { return s != null && (EtSimGone(s) || !s.InWorld); }

        // true: keep a gameplay listener (switch on, an NRE from a gone or reset Sim); false: the caller rethrows
        static bool SlgKeep(Exception ex, string who, Event e, Sim own)
        {
            int[] c = PatchCounters();
            if (!sSlgReady || !ShortcutOn("hudselectkeep") || !(ex is NullReferenceException)
                || !(SlgGone(e != null ? e.Actor as Sim : null) || SlgGone(PlumbBob.SelectedActor) || SlgGone(own))) { c[9091]++; return false; }
            c[9090]++;
            if (!sSlkLogged.Contains(who))
            {
                sSlkLogged.Add(who);
                DiagLine("hudselectkeep: " + who + " selection listener threw on a gone or reset Sim at " + HskFrame(ex) + "; listener kept");
            }
            return true;
        }

        // true: keep the listener (switch on); false: the caller rethrows (EA drops it)
        static bool SlkKeep(Exception ex, string who)
        {
            int[] c = PatchCounters();
            if (!sSlkReady || !ShortcutOn("hudselectkeep")) { c[8911]++; return false; }
            c[8910]++;
            if (!sSlkLogged.Contains(who))
            {
                sSlkLogged.Add(who);
                DiagLine("hudselectkeep: " + who + " selection listener threw " + ex.GetType().Name + " at " + HskFrame(ex) + "; listener kept");
            }
            return true;
        }

        public class SlkHook
        {
            public static ListenerAction OppHook(Event e)
            {
                try { return OppOrig(e); }
                catch (Exception ex) { if (!SlkKeep(ex, "OpportunityTrackerModel")) throw; return ListenerAction.Keep; }
            }
            public static ListenerAction OppOrig(Event e) { return ListenerAction.Keep; } // receives OpportunityTrackerModel.OnSelectedSimChanged's original body

            public ListenerAction DnpHook(Event e)
            {
                try { return DnpOrig(e); }
                catch (Exception ex) { if (!SlkKeep(ex, "DreamsAndPromisesModel")) throw; return ListenerAction.Keep; }
            }
            public ListenerAction DnpOrig(Event e) { return ListenerAction.Keep; } // receives DreamsAndPromisesModel.OnSelectedSimChanged's original body

            public static ListenerAction DnmHook(Event e)
            {
                try { return DnmOrig(e); }
                catch (Exception ex) { if (!SlkKeep(ex, "DreamsAndPromisesManager")) throw; return ListenerAction.Keep; }
            }
            public static ListenerAction DnmOrig(Event e) { return ListenerAction.Keep; } // receives DreamsAndPromisesManager.OnSelectedSimChanged's original body

            public ListenerAction MapHook(Event e)
            {
                try { return MapOrig(e); }
                catch (Exception ex) { if (!SlkKeep(ex, "MapTagsModel")) throw; return ListenerAction.Keep; }
            }
            public ListenerAction MapOrig(Event e) { return ListenerAction.Keep; } // receives MapTagsModel.OnSelectedSimChanged's original body

            public ListenerAction VisHook(Event e)
            {
                try { return VisOrig(e); }
                catch (Exception ex) { if (!SlkKeep(ex, "VisitorTracker")) throw; return ListenerAction.Keep; }
            }
            public ListenerAction VisOrig(Event e) { return ListenerAction.Keep; } // receives VisitorTracker.OnSelectedSimChanged's original body

            public static ListenerAction CamHook(Event e)
            {
                try { return CamOrig(e); }
                catch (Exception ex) { if (!SlkKeep(ex, "Camera")) throw; return ListenerAction.Keep; }
            }
            public static ListenerAction CamOrig(Event e) { return ListenerAction.Keep; } // receives Camera.OnSelectedSimChanged's original body

            public static ListenerAction TombHook(Event e)
            {
                try { return TombOrig(e); }
                catch (Exception ex) { if (!SlgKeep(ex, "TombRoomManager", e, null)) throw; return ListenerAction.Keep; }
            }
            public static ListenerAction TombOrig(Event e) { return ListenerAction.Keep; } // receives TombRoomManager.OnSimSelected's original body

            public static ListenerAction ColHook(Event e)
            {
                try { return ColOrig(e); }
                catch (Exception ex) { if (!SlgKeep(ex, "CollectionHelperSingleton", e, null)) throw; return ListenerAction.Keep; }
            }
            public static ListenerAction ColOrig(Event e) { return ListenerAction.Keep; } // receives CollectionHelperSingleton.OnSelectedSimChanged's original body

            public ListenerAction IfHook(Event e)
            {
                try { return IfOrig(e); }
                catch (Exception ex)
                {
                    SimDescription d = sSlgIfDesc != null ? sSlgIfDesc.GetValue(this) as SimDescription : null;
                    if (!SlgKeep(ex, "OccultImaginaryFriend", e, d != null ? d.CreatedSim : null)) throw;
                    return ListenerAction.Keep;
                }
            }
            public ListenerAction IfOrig(Event e) { return ListenerAction.Keep; } // receives OccultImaginaryFriend.OnSelectedSimChanged's original body
        }

        // Repro (HudSelectKeepCheck "siblings ..."): a UI subscriber that throws once is added to OpportunitiesChanged and
        // MapTagRefreshAll (the two listeners that fan out to UI code), the selected Sim's kEventSimSelected is sent, the
        // subscribers are removed again (finally), and both EA listeners are looked up in EventTracker.
        static object SlkCheck(bool want)
        {
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null) throw new InvalidOperationException("hudselectkeep siblings check: no selected Sim");
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo oppSingle = typeof(OpportunityTrackerModel).GetField("gSingleton", st);
            FieldInfo oppList = typeof(OpportunityTrackerModel).GetField("sEventListeners", st);
            FieldInfo mapList = typeof(MapTagsModel).GetField("mEventListeners", kHskFlags);
            OpportunityTrackerModel opp = oppSingle != null ? oppSingle.GetValue(null) as OpportunityTrackerModel : null;
            MapTagsModel map = MapTagsModel.Singleton;
            List<EventListener> ol = oppList != null ? oppList.GetValue(null) as List<EventListener> : null;
            List<EventListener> ml = map != null && mapList != null ? mapList.GetValue(map) as List<EventListener> : null;
            if (opp == null || map == null || ol == null || ml == null || ol.Count == 0 || ml.Count == 0)
                throw new InvalidOperationException("hudselectkeep siblings check: EA models or listener lists missing");
            EventListener oppL = ol[0], mapL = ml[0];  // EA adds kEventSimSelected first in both
            if (!HskRegistered(oppL) || !HskRegistered(mapL))
                throw new InvalidOperationException("hudselectkeep siblings check: a listener is already gone (run the fixed arm first, in a fresh load)");
            int kept = PatchCounters()[8910];
            Sims3.UI.OpportunitiesChangedCallback oc = SlkThrowOpp;
            EventHandler mc = SlkThrowMap;
            opp.OpportunitiesChanged += oc;
            map.MapTagRefreshAll += mc;
            try { EventTracker.SendEvent(EventTypeId.kEventSimSelected, sim, null); }
            finally { opp.OpportunitiesChanged -= oc; map.MapTagRefreshAll -= mc; }
            bool oAlive = HskRegistered(oppL), mAlive = HskRegistered(mapL);
            string line = "opportunities " + (oAlive ? "kept" : "gone") + ", map tags " + (mAlive ? "kept" : "gone") + ", kept " + (PatchCounters()[8910] - kept)
                + " (switch " + ShortcutOn("hudselectkeep") + ", hooks " + sSlkReady + ")";
            bool ok = want ? oAlive && mAlive && PatchCounters()[8910] - kept >= 2 : !oAlive && !mAlive;
            if (!ok) throw new InvalidOperationException("hudselectkeep siblings " + (want ? "arm expect fixed" : "arm expect broken") + ": wrong outcome; " + line);
            return "as expected; " + line;
        }

        static void SlkThrowOpp() { throw new InvalidOperationException("hudselectkeep check: test subscriber"); }
        static void SlkThrowMap(object s, EventArgs a) { throw new InvalidOperationException("hudselectkeep check: test subscriber"); }
    }
}
