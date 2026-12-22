using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // outfitofflotstale (tuning kOutfitOffLotStale, ON by default, logic fix; docs/4200).
    //
    // [verified, decompiled Sim / WorkInRabbitHole / GoToSchoolInRabbitHole / GoToPassportEventInRabbitHole / VisitCommunityLot /
    // CarpoolManager / Terrain / SchoolRabbitHole] A Sim that is not Standing when it sets off (seated, carrying, on a horse) cannot
    // spin into its work, school or formal outfit, so EA stores the category in Sim.OutfitCategoryToUseForRoutingOffLot. The only
    // reader is the GoingOffLot branch of Sim.GetOutfitForClothingChange, reached from CheckForClothingChangesBeforeRouting on a
    // walking route that leaves a non-world lot; it returns the stored category and clears it. Nothing else clears it: a Sim that
    // then teleports to the carpool, drives, starts on a street, is reset or cancelled keeps the value, and the next walk off any lot,
    // maybe days later, spins it into that stale Career / school / Formal outfit.
    // Fix: the value lives only a short window (kOlsWindowMinutes, 2 sim-hours). The time is taken from the setters' own query
    // (GetOutfitForClothingChange with GoingToWork or GoingToSchool, made right before EA stores the answer) or, for a value no
    // such query preceded (the formal setters, a saved value), the first time any clothing query sees it. At the GoingOffLot read an
    // older value is cleared first, so EA's branch takes its normal no-value path. A fresh value is used exactly as EA does.
    // Our own visitarrive shortcut (Fixes.cs VisitCommunityLotHook.Arrive) stored the value for a Sim already on the venue that
    // never walks off it; with this switch on it stores nothing (counter 38804).
    // All Sims: this is a logic fix of a value that outlives its trip, not a teleport, skip or save change. Player orders are not
    // touched: a player-chosen outfit blocks GoingOffLot in EA's own code before this branch.
    //
    // Counters: [38800] stale value cleared (NPC), [38801] stale value cleared (household or selected Sim), [38802] errors,
    // [38803] would (a stale value seen with the runtime switch off: EA used it), [38804] visitarrive did not store a value.
    // Check: OutfitOffLotStaleChecks.cs.
    public static partial class Fixes
    {
        const int kOlsNpc = 38800, kOlsHh = 38801, kOlsErrors = 38802, kOlsWould = 38803, kOlsVisit = 38804;
        internal const float kOlsWindowMinutes = 120f;

        // Per Sim: when the value was set (or first seen) and which value. V None = stamped by a GoingToWork / GoingToSchool query,
        // the value it leads to not seen yet.
        sealed class OlsRec { public float T; public OutfitCategories V; }
        static readonly Dictionary<ulong, OlsRec> sOls = new Dictionary<ulong, OlsRec>();
        static bool sOlsReady;

        static void ApplyOutfitOffLotStale()
        {
            if (!ShortcutOn("outfitofflotstale")) return;
            sOlsReady = Patch(typeof(Sim), "GetOutfitForClothingChange", new Type[] { typeof(Sim.ClothesChangeReason), typeof(OutfitCategories).MakeByRefType() },
                typeof(OlsHook), "GofHook", "GofOrig");
            if (sOlsReady) World.OnWorldQuitEventHandler += delegate { sOls.Clear(); };
        }

        // Pure (also used by the check): is a value set at minute t stale at minute now?
        internal static bool OlsStale(float t, float now, float window)
        {
            return now - t > window;
        }

        // Pure: the record after a query sees value v at minute now (rec may be null). Returns the time the value counts from.
        internal static float OlsSeen(bool has, float t, OutfitCategories recV, OutfitCategories v, float now, float window, out OutfitCategories newV)
        {
            newV = v;
            if (has && recV == v) return t;                                                  // same value: keeps its time
            if (has && recV == OutfitCategories.None && !OlsStale(t, now, window)) return t;  // the stamped setter's value
            return now;                                                                       // first seen now
        }

        static void OlsObserve(Sim s, OutfitCategories v, float now)
        {
            ulong id = s.ObjectId.Value;
            OlsRec r;
            bool has = sOls.TryGetValue(id, out r);
            OutfitCategories nv;
            float t = OlsSeen(has, has ? r.T : 0f, has ? r.V : OutfitCategories.None, v, now, kOlsWindowMinutes, out nv);
            if (!has) sOls[id] = r = new OlsRec();
            r.T = t; r.V = nv;
        }

        public class OlsHook
        {
            public bool GofHook(Sim.ClothesChangeReason reason, out OutfitCategories category)
            {
                Sim s = (Sim)(object)this;
                if (sOlsReady)
                {
                    try
                    {
                        float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                        OutfitCategories v = s.OutfitCategoryToUseForRoutingOffLot;
                        if (v != OutfitCategories.None)
                        {
                            OlsObserve(s, v, now);
                            if (reason == Sim.ClothesChangeReason.GoingOffLot && OlsStale(sOls[s.ObjectId.Value].T, now, kOlsWindowMinutes))
                            {
                                int[] c = PatchCounters();
                                if (!ShortcutOn("outfitofflotstale")) c[kOlsWould]++;  // switch flipped off after load: EA uses it
                                else
                                {
                                    s.OutfitCategoryToUseForRoutingOffLot = OutfitCategories.None;
                                    sOls.Remove(s.ObjectId.Value);
                                    c[IsPlayerSim(s) ? kOlsHh : kOlsNpc]++;
                                }
                            }
                        }
                        else if (reason == Sim.ClothesChangeReason.GoingToWork || reason == Sim.ClothesChangeReason.GoingToSchool)
                        {
                            OlsRec r;
                            if (!sOls.TryGetValue(s.ObjectId.Value, out r)) sOls[s.ObjectId.Value] = r = new OlsRec();
                            r.T = now; r.V = OutfitCategories.None;  // a setter may store this query's answer next
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kOlsErrors]++; }
                }
                bool res = GofOrig(reason, out category);
                if (reason == Sim.ClothesChangeReason.GoingOffLot && s.OutfitCategoryToUseForRoutingOffLot == OutfitCategories.None) sOls.Remove(s.ObjectId.Value);  // EA used it up
                return res;
            }
            public bool GofOrig(Sim.ClothesChangeReason reason, out OutfitCategories category) { category = OutfitCategories.None; return false; } // receives Sim.GetOutfitForClothingChange's original header
        }

        // visitarrive (Fixes.cs VisitCommunityLotHook.Arrive): the Sim is already on the venue; true = do not store the value.
        internal static bool OlsVisitSkip()
        {
            if (!ShortcutOn("outfitofflotstale")) return false;
            PatchCounters()[kOlsVisit]++;
            return true;
        }
    }
}
