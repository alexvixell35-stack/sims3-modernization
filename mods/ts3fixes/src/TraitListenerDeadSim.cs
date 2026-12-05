using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // traitlistenerdeadsim (tuning kTraitListenerDeadSim, off by default; docs/990 §5c; errortrapsims' hourly alarm, own
    // switch; not save data). Lead from the run-end invariants scan (docs/918 §6: dead_listener_target TraitListener.* in
    // 25-64 runs each, 312 rows).
    //
    // [verified, decompiled Sims3.Gameplay.Socializing.TraitListener] AddListenersForCouchPotato / AntiTV / Evil /
    // ComputerWhiz register global listeners (EventTracker.AddListener(event, handler, null, null): no ScriptObject and no
    // target object), whose delegate target is the TraitListener holding mSim. EventTracker.RemoveSimReferences (Sim.Dispose)
    // only drops listeners keyed by that Sim, so these go only through TraitListener.Remove: from Sim.Dispose's loop over
    // the traits the description has then, Trait.Fixup, or TraitManager.RemoveElement (which reads a fresh dictionary clone
    // and never finds the listener: traitlistenerremove, docs/582 B8 §4). A listener whose trait left the description
    // before the Sim was disposed (RemoveElement, or a TraitManager replaced by SimDescriptionCore.Set / travel merge with
    // `new TraitManager(copy)`, whose Clone() drops TraitListener) is never removed: it keeps the destroyed Sim and its
    // graph, and runs for every TV or computer break, death, pass-out and bladder failure in the world for the session.
    // Fix: the pass removes, with EA's TraitListener.Remove, every TraitListener whose Sim is gone (errortrapsims' rule:
    // destroyed or no longer its description's Sim), and clears a trait of that description that still points at it, which
    // is the state Sim.Dispose leaves (the next Sim.OnStartup adds a fresh listener, as EA does). Handlers of a gone Sim
    // only touch that Sim object, so play does not change.
    //
    // Counters: [5848] TraitListeners removed, [5849] trait references cleared, [5850] of those whose description has a
    // newer live Sim without its own listener; traitlistenerreadd (NPCs) / traitlistenerreaddhh (household too) give it
    // one with EA's Trait.Fixup: [5860] re-added, [5861] household Sims skipped without the hh switch.
    // Check: TraitListenerDeadSimCheck.
    public static partial class Fixes
    {
        static FieldInfo sTldListeners, sTldSim;
        static bool sTldTried, sTldThrew;

        static bool TldFind()
        {
            if (sTldTried) return sTldSim != null;
            sTldTried = true;
            FieldInfo f = typeof(EventTracker).GetField("mListeners", kInstAll);
            sTldListeners = f != null && typeof(IDictionary).IsAssignableFrom(f.FieldType) ? f : null;
            sTldSim = sTldListeners == null ? null : typeof(TraitListener).GetField("mSim", kInstAll);
            AppliedLog().Add("traitlistenerdeadsim: " + (sTldSim != null ? "ok" : "EventTracker or TraitListener differs from the known build, off"));
            return sTldSim != null;
        }

        // Every TraitListener on the tracker whose Sim is gone (each once).
        static List<TraitListener> TldDead()
        {
            List<TraitListener> dead = new List<TraitListener>();
            EventTracker et = EventTracker.Instance;
            IDictionary byEvent = et == null ? null : sTldListeners.GetValue(et) as IDictionary;
            if (byEvent == null) return dead;
            Dictionary<TraitListener, bool> seen = new Dictionary<TraitListener, bool>();
            foreach (object byKey in byEvent.Values)
            {
                IDictionary d = byKey as IDictionary;
                if (d == null) continue;
                foreach (object list in d.Values)
                {
                    IList ls = list as IList;
                    if (ls == null) continue;
                    foreach (object o in ls)
                    {
                        DelegateListener dl = o as DelegateListener;
                        TraitListener tl = dl == null || dl.Delegate == null ? null : dl.Delegate.Target as TraitListener;
                        if (tl == null || seen.ContainsKey(tl)) continue;
                        seen[tl] = true;
                        if (TldGone(sTldSim.GetValue(tl) as Sim)) dead.Add(tl);
                    }
                }
            }
            return dead;
        }

        // Pure part of the rule: no Sim, or errortrapsims' gone rule.
        static bool TldGone(Sim s) { return s == null || EtSimGone(s); }

        static void TraitListenerDeadSimPass()
        {
            try
            {
                if (!ShortcutOn("traitlistenerdeadsim") || !TldFind()) return;
                int[] c = PatchCounters();
                foreach (TraitListener tl in TldDead())  // after the walk: Remove changes the tracker's lists
                {
                    Sim s = sTldSim.GetValue(tl) as Sim;
                    tl.Remove();
                    c[5848]++;
                    TraitManager tm = s == null || s.SimDescription == null ? null : s.SimDescription.TraitManager;
                    if (tm == null) continue;
                    foreach (Trait t in tm.List)
                        if (t != null && t.TraitListener == tl)
                        {
                            t.TraitListener = null;
                            c[5849]++;
                            // the description already has a newer Sim that started while the trait still held this listener,
                            // so it got none (Sim.OnStartup adds only when null): EA's state, left as is (docs/990 §7 lead)
                            Sim live = s.SimDescription.CreatedSim;
                            if (live == null || SimGone(live)) continue;
                            c[5850]++;
                            // traitlistenerreadd(hh): give the live Sim its listener with EA's Trait.Fixup (Remove, then
                            // AddListenerFunction for the owner), as Sim.OnStartup would have; household-visible, so gated
                            if (ListenerOwnersCore.ReAdd(ShortcutOn("traitlistenerreadd"), ShortcutOn("traitlistenerreaddhh"), LoHousehold(live), true, t.AddListenerFunction != null))
                            {
                                t.Fixup(live);
                                c[5860]++;
                            }
                            else if (ShortcutOn("traitlistenerreadd") && LoHousehold(live)) c[5861]++;
                        }
                }
            }
            catch (Exception e)
            {
                PassThrewOnce(ref sTldThrew, "traitlistenerdeadsim", e);
            }
        }

        // TraitListenerDeadSimCheck result: the TraitListeners on the tracker whose Sim is gone now (0 after a pass with the
        // switch on) and the counters. pass: runs the pass once now.
        public static object TraitListenerDeadSimCheck(string what)
        {
            if (!TldFind()) return "TraitListenerDeadSimCheck: not found";
            if (what == "pass") TraitListenerDeadSimPass();
            int[] c = PatchCounters();
            return "TraitListenerDeadSimCheck: dead now " + TldDead().Count + "; removed " + c[5848] + ", trait refs cleared " + c[5849]
                + ", switch traitlistenerdeadsim " + (ShortcutOn("traitlistenerdeadsim") ? "on" : "off");
        }
    }
}
