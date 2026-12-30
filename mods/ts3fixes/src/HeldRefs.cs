using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // docs/519 section 5: a Sim WE keep without a body (the unload stub's claims sDs, far-Sim's records) comes back, so deadrefsweep
    // keeps the two references it cannot rebuild afterwards: a reward's giver (ObjectOwnerComponent.mOwner) and a pregnancy's
    // father (Pregnancy.mDad). DsBuilt (every body made for a claim) notes the
    // Sim and HeldBackTick, run when the body is complete, points both at it. A save must hold no dead body:
    // HeldSaveScan finds the givers and fathers first, such a Sim never takes the direct save (DvSort), so DsMake gives it a body
    // and DsBuilt relinks before EA writes; what still has no body after that is cleaned as the sweep would (HeldSaveEnd).
    // Both lists are memory only. EA sets mDad again at a load from DadDescriptionId (Pregnancy.Continue), so no id of ours is needed.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, GameObject> sHeldOwned = new Dictionary<ulong, GameObject>();   // objects whose giver, victim or thief is held
        static readonly Dictionary<ulong, bool> sHeldDads = new Dictionary<ulong, bool>();                // fathers kept by the sweep (count only)
        static readonly Dictionary<ulong, bool> sHeldNeeded = new Dictionary<ulong, bool>();              // givers and fathers, for the save in progress
        static bool sHeldScanned;              // that list is complete: the scan of this save ran to its end
        static readonly FieldInfo sPregHour = typeof(Pregnancy).GetField("mHourOfPregnancy", kInstAll);
        static readonly FieldInfo sPregShow = typeof(Pregnancy).GetField("kHourToShowPregnantBuff", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly Dictionary<ulong, SimDescription> sHeldBack = new Dictionary<ulong, SimDescription>();   // claim ended, relink to do
        static int sHeldGivers, sHeldLinkGiver, sHeldLinkDad, sHeldLost;
        static bool sHeldLogged;

        // the one predicate "this Sim is only held without a body and will return"
        static bool HeldBodiless(SimDescription d)
        {
            if (d == null) return false;
            ulong id = d.SimDescriptionId;
            return DeadRefsCore.HeldBodiless(d.IsValidDescription, d.IsDead && !d.IsPlayableGhost, sDs.ContainsKey(id) || sHeldBack.ContainsKey(id), FcHeld(id));   // far part: FcHeld (FarCareer.cs)
        }

        static bool HeldGone(Sim s) { return s != null && s.HasBeenDestroyed && LiveSim(s) == null && HeldBodiless(s.SimDescription); }

        // OwnerBody met a held giver, victim or thief: the component stays
        static void HeldOwnerNote(GameObject o)
        {
            ulong id = o.ObjectId.Value;
            if (sHeldOwned.ContainsKey(id)) return;
            sHeldOwned[id] = o;
            sHeldGivers++;
        }

        // the sweep's delta walk visits an object once per gone Sim, so the kept ones are asked again here
        static void HeldOwnersRetry()
        {
            if (sHeldOwned.Count == 0) return;
            foreach (KeyValuePair<ulong, GameObject> e in new List<KeyValuePair<ulong, GameObject>>(sHeldOwned))
                try
                {
                    if (!e.Value.HasBeenDestroyed && OwnerBody(e.Value)) continue;
                    sHeldOwned.Remove(e.Key);
                }
                catch (Exception) { sHeldOwned.Remove(e.Key); PatchCounters()[410]++; }
        }

        static void HeldBackTick()
        {
            if (sHeldBack.Count == 0) return;
            List<SimDescription> l = new List<SimDescription>(sHeldBack.Values);
            sHeldBack.Clear();
            foreach (SimDescription d in l) HeldRelink(d);
        }

        // the held Sim has a body again
        static void HeldRelink(SimDescription d)
        {
            try
            {
                if (d.CreatedSim == null) return;
                int owned = sHeldOwned.Count;
                HeldOwnersRetry();
                sHeldLinkGiver += owned - sHeldOwned.Count;
                HeldDads(d, false);
            }
            catch (Exception x) { PatchCounters()[410]++; ShortcutLog("heldrefs: relink threw " + x.GetType().Name); }
        }

        // d given: its pregnancies as father get its new body. need: every father's id goes into sHeldNeeded. Neither: a father who
        // still has no body leaves the file, as the sweep would do; DadDescriptionId stays.
        static void HeldDads(SimDescription d, bool need)
        {
            if (sPregDad == null || sPregCheckDad == null || Household.sHouseholdList == null) return;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null) continue;
                foreach (SimDescription m in h.AllSimDescriptions)
                {
                    Pregnancy p = m == null ? null : m.Pregnancy;
                    if (p == null || p.DadDescriptionId == 0) continue;
                    if (need) { sHeldNeeded[p.DadDescriptionId] = true; continue; }
                    Sim old = sPregDad.GetValue(p) as Sim;
                    if (old != null && !old.HasBeenDestroyed) continue;
                    if (d == null) { if (old != null) { sPregDad.SetValue(p, LiveSim(old)); DdNote(m); } continue; }
                    if (p.DadDescriptionId != d.SimDescriptionId) continue;
                    if (old != null) sPregDad.SetValue(p, d.CreatedSim); else sPregCheckDad.Invoke(p, null);   // null: EA's own lookup, with its rules
                    Sim now = sPregDad.GetValue(p) as Sim;
                    if (now == null || now != d.CreatedSim) continue;
                    sHeldLinkDad++;
                    DdNote(m);   // the sweep's index learns the new body
                    // the topic sat on the old body; EA's Continue gives it under the same rule
                    if (sPregHour != null && sPregShow != null && now.SocialComponent != null && (int)sPregHour.GetValue(p) >= (int)sPregShow.GetValue(null))
                        ActiveTopic.AddToSim(now, "Pregnant", m);
                }
            }
        }

        // before the save makes the bodies: who is needed, and every object with a held giver the hourly sweep has not met yet
        static void HeldSaveScan()
        {
            sHeldNeeded.Clear();
            sHeldScanned = false;
            if (sDs.Count == 0 && sFt4Desc.Count == 0) return;
            long t0 = CbNowUs();
            try
            {
                HeldDads(null, true);
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                {
                    if (o == null || o.HasBeenDestroyed) continue;
                    ObjectOwnerComponent c = o.ObjectOwnerComponent;
                    if (c == null || sOwnerOwner == null || sOwnerThief == null) continue;
                    Sim owner = sOwnerOwner.GetValue(c) as Sim, thief = sOwnerThief.GetValue(c) as Sim;
                    if (!HeldGone(owner) && !HeldGone(thief)) continue;
                    HeldOwnerNote(o);
                    if (HeldGone(owner)) sHeldNeeded[owner.SimDescription.SimDescriptionId] = true;
                    if (HeldGone(thief)) sHeldNeeded[thief.SimDescription.SimDescriptionId] = true;
                }
                sHeldScanned = sPregDad != null && sPregCheckDad != null && Household.sHouseholdList != null && sOwnerOwner != null && sOwnerThief != null;   // without them the loops above skip in silence
            }
            catch (Exception x) { ShortcutLog("heldrefs: save scan threw " + x.GetType().Name); }
            UdLog("heldrefs: save scan needed " + sHeldNeeded.Count + " objects " + sHeldOwned.Count + " ms " + ((CbNowUs() - t0) / 1000.0).ToString("F1"));
        }

        // after the bodies are made and EA is going to write: a Sim the save could not give a body (role, genie, no home) leaves no
        // dead one in the file. A theft keeps its history (docs/519 section 2).
        static void HeldSaveEnd()
        {
            if (sHeldNeeded.Count == 0) return;
            try
            {
                foreach (GameObject o in new List<GameObject>(sHeldOwned.Values))
                {
                    ObjectOwnerComponent c = o.HasBeenDestroyed ? null : o.ObjectOwnerComponent;
                    if (c == null || sOwnerThief.GetValue(c) != null || !HeldGone(sOwnerOwner.GetValue(c) as Sim)) continue;
                    o.RemoveComponent<ObjectOwnerComponent>();
                    sHeldLost++;
                }
                HeldOwnersRetry();
                HeldDads(null, false);
            }
            catch (Exception x) { ShortcutLog("heldrefs: save end threw " + x.GetType().Name); }
        }

        // end of a sweep pass: kept objects whose Sim is no longer held are cleaned now; one line per load, at the first pass that kept something
        static void HeldPassEnd()
        {
            HeldOwnersRetry();
            if (sHeldLogged || sHeldGivers + sHeldDads.Count == 0) return;
            sHeldLogged = true;
            ShortcutLog(HeldRefsState());
        }

        // harness: reflect_call Ts3Fixes.Fixes.HeldRefsState
        public static string HeldRefsState()
        {
            return "heldrefs: skips " + (sHeldGivers + sHeldDads.Count) + " givers " + sHeldGivers + " fathers " + sHeldDads.Count + " waiting " + sHeldOwned.Count
                + " relinked givers " + sHeldLinkGiver + " fathers " + sHeldLinkDad + " lost " + sHeldLost;
        }

        static void HeldReset()
        {
            sHeldOwned.Clear(); sHeldBack.Clear(); sHeldDads.Clear(); sHeldNeeded.Clear(); sHeldScanned = false;
            sHeldGivers = sHeldLinkGiver = sHeldLinkDad = sHeldLost = 0; sHeldLogged = false;
        }
    }
}
