using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // swimindoors [86060-86062] (docs/9903, ON by default): a Sim who comes in from the pool to do something else puts his clothes on
    // again, once, before he walks in, as EA does it for pyjamas and outerwear. Not for something about water, not where swimwear
    // belongs (an indoor pool in use, beach, boats, pool party), and not when the player chose the swimwear.
    public static partial class Fixes
    {
        const int kSwiIn = 86060;
        const BindingFlags kSwiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SwiDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SwiTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SwiDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SwiHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // Our own number, no EA value: a Sim who goes back to the pool within an hour is not changed a second time.
        const float kSwiAgainHours = 1f;
        static readonly FieldInfo sSwiPlayer = typeof(Sim).GetField("mLastPlayerDirectedClothingChange", kSwiAll);
        // In memory only, by Sim: when he last set out in other clothes than swimwear, and when this fix last changed him.
        static readonly Dictionary<ulong, DateAndTime> sSwiOther = new Dictionary<ulong, DateAndTime>(), sSwiDone = new Dictionary<ulong, DateAndTime>();
        static bool sSwiWorld;

        static void ApplySwimIndoors()
        {
            if (!ShortcutOn("swimindoors") || !SwiHave("swimindoors", sSwiPlayer, "Sim.mLastPlayerDirectedClothingChange")) return;
            Patch(typeof(SimScriptAdaptor), "CheckForClothingChangesBeforeRouting", new Type[] { typeof(Sim), typeof(Vector3) }, typeof(SwiRouteHook), "CheckHook", "CheckOrig");
            if (!sSwiWorld) { sSwiWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sSwiOther.Clear(); sSwiDone.Clear(); }; }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did the player choose what the Sim wears now? Yes when his last choice is newer than the last time the Sim was seen in other
        // clothes; without such a time (just loaded) any choice counts.
        internal static bool SwiPlayers(bool everChose, bool seen, long chose, long seenOther) { return everChose && (!seen || chose > seenOther); }

        // An object that is about water, or where he changes anyway (the type or one of its bases is in one of these namespaces)
        internal static bool SwiWaterName(string ns) { return ns != null && (ns.StartsWith("Sims3.Gameplay.Pools") || ns.StartsWith("Sims3.Gameplay.Objects.Plumbing")); }

        // ---- swimindoors -------------------------------------------------------------------------------------------------

        static bool SwiAboutWater(InteractionInstance i)
        {
            if (i == null) return false;
            GameObject o = i.Target as GameObject;
            if (o == null || o is Sim) return false;
            // bed, gym and dresser: he changes there by himself
            if (o is IHotTub || o is IBed || o is AthleticGameObject || o is Sims3.Gameplay.Objects.ShelvesStorage.Dresser || o is Sims3.Store.Objects.SaunaClassic || o is Sims3.Store.Objects.ShowerPublic_Dance) return true;
            for (Type t = o.GetType(); t != null && t != typeof(GameObject); t = t.BaseType) if (SwiWaterName(t.Namespace)) return true;
            return false;
        }

        // A lot where people walk about in swimwear: beach, boat, or somebody in a pool under this roof
        static bool SwiSwimLot(Lot lot, int room)
        {
            if (lot.IsWorldLot || lot.IsHouseboatLot() || lot.CommercialLotSubType == CommercialLotSubType.kBeach) return true;
            foreach (Pool p in lot.GetObjects<Pool>()) if (p != null && !p.IsOutside && p.RoomId == room) return true;
            foreach (Sim s in lot.GetSims())
            {
                SwimmingInPool w = s == null ? null : s.Posture as SwimmingInPool;
                GameObject pool = w == null ? null : w.ContainerPool as GameObject;
                if (pool != null && !pool.IsOutside) return true;
            }
            return false;
        }

        // Does he change before he walks to this point?
        static bool SwiChange(Sim s, Vector3 to, out OutfitCategories into)
        {
            into = OutfitCategories.Everyday;
            if (s == null || !s.IsHuman || s.SimDescription == null || !s.SimDescription.ChildOrAbove) return false;
            ulong id = s.SimDescription.SimDescriptionId;
            if (s.CurrentOutfitCategory != OutfitCategories.Swimwear) { sSwiOther[id] = SimClock.CurrentTime(); return false; }
            Lot lot = s.LotCurrent;
            if (lot == null || s.Parent != null || !s.IsOutside || World.IsPositionOutside(to) || LotManager.GetLotAtPoint(to) != lot) return false;
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(to, ref at);
            if (at == LotLocation.Invalid || SwiSwimLot(lot, at.mRoom)) return false;
            // at work, in service, or changed by something that forbids other clothes
            if (s.Service != null || s.SimDescription.AssignedRole != null || (s.Occupation != null && s.Occupation.IsAtWork) || s.SimDescription.IsMatureMermaid
                || s.OccultManager.DisallowClothesChange() || s.BuffManager.DisallowClothesChange()) return false;
            InteractionInstance i = s.CurrentInteraction ?? s.InteractionQueue.TransitionInteraction;
            if (i == null || i.InteractionDefinition is Sim.IDisallowClothingChange || i.GetPriority().Level > InteractionPriorityLevel.UserDirected) return false;
            if (SwiAboutWater(i) || SwiAboutWater(s.InteractionQueue.GetNextInteraction())) return false;
            DateAndTime chose = (DateAndTime)sSwiPlayer.GetValue(s), seen, done;
            bool other = sSwiOther.TryGetValue(id, out seen);
            if (SwiPlayers(chose != DateAndTime.Invalid && chose.Ticks > 0, other, chose.Ticks, seen.Ticks)) return false;
            if (sSwiDone.TryGetValue(id, out done) && SimClock.ElapsedTime(TimeUnit.Hours, done) < kSwiAgainHours) return false;
            OutfitCategories party = s.GetPartyClothing();
            if (party != OutfitCategories.None) into = party;
            return into != OutfitCategories.Swimwear;
        }

        // The spin waits, so it stands outside of the try block above it (a reset has to get through)
        static void SwiBefore(Sim s, Vector3 to)
        {
            OutfitCategories into = OutfitCategories.None;
            bool change = false;
            try { change = SwiChange(s, to, out into) && SwiTry("swimindoors", kSwiIn); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSwiIn + 2]++; }
            if (!change) return;
            sSwiDone[s.SimDescription.SimDescriptionId] = SimClock.CurrentTime();
            // EA's reason for "leaves the room": the traits still have their say (Inappropriate Sims stay as they are, Insane ones choose)
            s.SwitchToOutfitWithSpin(Sim.ClothesChangeReason.LeavingRoom, into);
            if (s.CurrentOutfitCategory != OutfitCategories.Swimwear) PatchCounters()[kSwiIn + 1]++;
        }

        public class SwiRouteHook
        {
            public static void CheckHook(Sim mRoutingSim, Vector3 destination)
            {
                SwiBefore(mRoutingSim, destination);
                CheckOrig(mRoutingSim, destination);
            }
            public static void CheckOrig(Sim mRoutingSim, Vector3 destination) { }
        }
    }
}
