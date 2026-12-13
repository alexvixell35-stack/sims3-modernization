using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedmodbought (docs/2015, default on, needs cloudedborn): mods that catch new objects through an EventTracker listener for
    // kBoughtObject get the objects a page-in created. Many script mods add their interactions twice: once in a world-load walk
    // over all objects, and later through a kBoughtObject listener for objects the player buys. A clouded lot is out during the walk,
    // and page-in raises no kBoughtObject, so its objects come back without those mods' interactions. CloudedModPlaced (docs/376
    // §11.12) covers only World.OnObjectPlacedInLot subscribers. Audit 2026-12-13 of one player's 295 mod assemblies: PutAwayBooks,
    // FloTheory_DinnerTogether, HaveCoffeeWithMe, Savanita Pregnancy / Baby / Toddler interactions, spherefish_OneWithNature,
    // CherryTS3_ToddlerInteractions, ani_TheWoodcuttersTree, Twinsimming_New_Scholarships and others use only this path [verified
    // for the listeners, inferred for what each body does].
    //   Who: only listeners whose code lives in a mod assembly (CloudedModPlacedCore.IsModSubscriber: not EA, not ours, not the
    //   harness agent). EA's own listeners (opportunities, wishes, collections) never see these objects, so nothing counts as bought.
    //   Not EventTracker.SendEvent: that would run EA's listeners too.
    //   What: each object the page-in created (born lot: every object and container inventory item; re-clouded lot: only the ids the
    //   drop removed, so an object kept through the page-out is never shown twice), once, with Sim.ActiveActor as the actor (EA's
    //   first call for a purchase). No active Sim (unknown scope): the lot waits.
    //   When: after the page-in check (CbFinish), spread like CloudedModPlaced (CloudedModPlacedCore.Take budget, household rule
    //   MpAtOnce: a household lot, the active lot or a lot with a household Sim gets every object the tick it qualifies).
    //   Safety: one try/catch per call; a throw is counted and logged with the first thrower, never passed on. A listener that
    //   answers ListenerAction.Remove is removed, as EA does. Memory only, nothing saved; no Sim is touched here.
    // Lines: once "cloudedmodbought: listeners n= [...]", per lot "cloudedmodbought: done lot= objects= listeners= calls= mode= ticks=
    // ms-max= throws= [first-throw=]". No counters (contributor ranges full).
    public static partial class Fixes
    {
        sealed class CmbLot { public ulong Id; public List<ObjectGuid> Objs = new List<ObjectGuid>(); public int At, Ticks, Calls, Throws, Skipped; public double MsMax; public string Mode, FirstThrow; }
        static readonly List<CmbLot> sCmbLots = new List<CmbLot>();
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sCmbDropped = new Dictionary<ulong, Dictionary<ulong, bool>>();
        static FieldInfo sCmbField;
        static bool sCmbNamed;
        static EventListener sCmbTest;   // test only (CloudedModBoughtCheck arm): counted like a mod listener
        static readonly Dictionary<ulong, int> sCmbTestSeen = new Dictionary<ulong, int>();
        static int sCmbTestCalls;

        static bool CmbOn() { return ShortcutOn("cloudedmodbought") && ShortcutOn("cloudedborn"); }

        static void CmbReset() { sCmbLots.Clear(); sCmbDropped.Clear(); sCmbNamed = false; }

        // before CbFinish (RcFinish forgets the row there): a re-clouded lot's dropped ids. A born lot has none: all its objects are new.
        static void CmbNote(ulong id)
        {
            if (!CmbOn()) return;
            sCmbDropped.Remove(id);
            RcLot r;
            if (!sRcLots.TryGetValue(id, out r) || r.Dropped == null) return;
            Dictionary<ulong, bool> d = new Dictionary<ulong, bool>();
            foreach (ulong x in r.Dropped) d[x] = true;
            sCmbDropped[id] = d;
        }

        // after CbFinish: the lot's new objects and their container inventories (Sims left out)
        static void CmbQueue(ulong id, Lot lot)
        {
            if (!CmbOn() || lot == null) return;
            try
            {
                Dictionary<ulong, bool> dropped;
                sCmbDropped.TryGetValue(id, out dropped);
                sCmbDropped.Remove(id);
                CmbLot q = new CmbLot();
                q.Id = id;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                {
                    if (g == null || g is Sim || g.HasBeenDestroyed) continue;
                    if (CmbNew(q, g, dropped) && g.Inventory != null)
                        foreach (IGameObject it in g.Inventory.FindAllOfType(typeof(IGameObject)))
                            if (it != null && !(it is Sim)) CmbNew(q, it as GameObject, dropped);
                }
                if (q.Objs.Count > 0) sCmbLots.Add(q);
            }
            catch (Exception x) { DiagLine("cloudedmodbought: queue lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static bool CmbNew(CmbLot q, GameObject g, Dictionary<ulong, bool> dropped)
        {
            if (g == null) return false;
            if (dropped != null && !dropped.ContainsKey(g.ObjectId.Value)) { q.Skipped++; return false; }   // kept through the page-out: seen before
            if (q.Objs.Count >= CloudedModPlacedCore.kMaxObjects) return false;   // shortcut: same per-lot cap as CloudedModPlaced
            q.Objs.Add(g.ObjectId);
            return true;
        }

        // the mod listeners for kBoughtObject now (a copy: a listener may add or remove listeners while it runs)
        static List<EventListener> CmbListeners()
        {
            EventTracker et = EventTracker.Instance;
            if (et == null) return null;
            if (sCmbField == null) sCmbField = typeof(EventTracker).GetField("mListeners", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = sCmbField == null ? null : sCmbField.GetValue(et) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>>;
            Dictionary<ulong, List<EventListener>> byKey;
            if (all == null || !all.TryGetValue((ulong)EventTypeId.kBoughtObject, out byKey)) return null;
            string ours = typeof(Fixes).Assembly.GetName().Name;
            List<EventListener> mods = null;
            foreach (List<EventListener> l in byKey.Values)
                foreach (EventListener e in l)
                {
                    if (e == null) continue;
                    if (e != sCmbTest && !CloudedModPlacedCore.IsModSubscriber(CmbAsm(e), ours)) continue;
                    if (mods == null) mods = new List<EventListener>();
                    mods.Add(e);
                }
            if (mods != null && !sCmbNamed)
            {
                sCmbNamed = true;
                List<string> names = new List<string>();
                foreach (EventListener e in mods) names.Add(CmbName(e));
                DiagLine("cloudedmodbought: listeners n=" + mods.Count + " [" + string.Join("; ", names.ToArray()) + "]");
            }
            return mods;
        }

        static MethodInfo CmbMethod(EventListener e)
        {
            DelegateListener d = e as DelegateListener;
            return d != null && d.Delegate != null ? d.Delegate.Method : null;
        }

        static string CmbAsm(EventListener e)
        {
            MethodInfo m = CmbMethod(e);
            Type t = m != null && m.DeclaringType != null ? m.DeclaringType : e.GetType();
            return t.Assembly.GetName().Name;
        }

        static string CmbName(EventListener e)
        {
            MethodInfo m = CmbMethod(e);
            Type t = m != null && m.DeclaringType != null ? m.DeclaringType : e.GetType();
            return t.Assembly.GetName().Name + ":" + t.Name + (m != null ? "." + m.Name : "");
        }

        // once a tick, next to MpStep
        static void CmbStep()
        {
            if (sCmbLots.Count == 0) return;
            if (!CmbOn()) { sCmbLots.Clear(); return; }
            List<EventListener> ls = CmbListeners();
            if (ls == null) { sCmbLots.Clear(); return; }   // no mod listener: nothing to show them
            Sim actor = Sim.ActiveActor;
            if (actor == null) return;   // unknown scope: wait for an active Sim
            long t0 = CbNowUs();
            int done = 0;
            List<EventListener> gone = null;
            while (sCmbLots.Count > 0)
            {
                CmbLot q = sCmbLots[0];
                Lot lot = LotManager.GetLot(q.Id);
                string why = MpAtOnce(lot);
                if (why != null && q.Mode == null) q.Mode = "at-once:" + why;
                bool atOnce = why != null;
                long l0 = CbNowUs();
                while (q.At < q.Objs.Count && CloudedModPlacedCore.Take(atOnce, done, CbNowUs() - t0))
                {
                    GameObject o = GameObject.GetObject(q.Objs[q.At++]);
                    if (o == null || o.HasBeenDestroyed) continue;
                    Event ev = new Event(EventTypeId.kBoughtObject, actor, o);
                    foreach (EventListener e in ls)
                    {
                        if (gone != null && gone.Contains(e)) continue;
                        if (e.Key != 0 && e.Key != actor.ObjectId.Value) continue;   // EA: a listener keyed to one Sim hears only that Sim
                        try
                        {
                            if (!e.DoesEventApply(ev)) continue;
                            q.Calls++;
                            if (e.ProcessEvent(ev) == ListenerAction.Remove) { if (gone == null) gone = new List<EventListener>(); gone.Add(e); }
                        }
                        catch (Exception x)
                        {
                            q.Throws++;
                            if (q.FirstThrow == null) q.FirstThrow = CmbName(e) + ": " + x.GetType().Name;
                        }
                    }
                    done++;
                }
                q.Ticks++;
                double ms = (CbNowUs() - l0) / 1000.0;
                if (ms > q.MsMax) q.MsMax = ms;
                if (q.At < q.Objs.Count) break;   // budget spent: this lot goes on next tick
                sCmbLots.RemoveAt(0);
                DiagLine("cloudedmodbought: done lot=0x" + q.Id.ToString("X16") + " objects=" + q.Objs.Count + " skipped-kept=" + q.Skipped + " listeners=" + ls.Count
                    + " calls=" + q.Calls + " mode=" + (q.Mode ?? "spread") + " ticks=" + q.Ticks + " ms-max=" + q.MsMax.ToString("F1") + " throws=" + q.Throws
                    + (q.FirstThrow != null ? " first-throw=" + q.FirstThrow : ""));
                if (!atOnce) break;   // a spread lot ends its tick; an at-once lot lets the next lot start
            }
            if (gone != null) foreach (EventListener e in gone) { try { EventTracker.RemoveListener(e); } catch (Exception) { } }
        }

        // test only (repro cloudedmodbought-check): reflect_call Ts3Fixes.Fixes.CloudedModBoughtCheck(op), op arm | status.
        // arm adds one counting kBoughtObject listener (treated like a mod's) and zeroes the counts; dup = an object shown twice.
        public static string CloudedModBoughtCheck(string op)
        {
            if (op == "arm")
            {
                if (sCmbTest == null || !EventTracker.ContainsListener(sCmbTest)) sCmbTest = EventTracker.AddListener(EventTypeId.kBoughtObject, CmbTestEvent);   // a world load makes a new tracker
                sCmbTestSeen.Clear();
                sCmbTestCalls = 0;
                return "cloudedmodbought: armed on=" + (CmbOn() ? 1 : 0);
            }
            if (op == "status")
            {
                int dup = 0;
                foreach (int n in sCmbTestSeen.Values) if (n > 1) dup++;
                return "cloudedmodbought: status on=" + (CmbOn() ? 1 : 0) + " calls=" + sCmbTestCalls + " objects=" + sCmbTestSeen.Count + " dup=" + dup + " queued=" + sCmbLots.Count;
            }
            return "cloudedmodbought: unknown op " + op;
        }

        static ListenerAction CmbTestEvent(Event e)
        {
            sCmbTestCalls++;
            IGameObject t = e.TargetObject;
            if (t != null)
            {
                int n;
                sCmbTestSeen.TryGetValue(t.ObjectId.Value, out n);
                sCmbTestSeen[t.ObjectId.Value] = n + 1;
            }
            return ListenerAction.Keep;
        }
    }
}
