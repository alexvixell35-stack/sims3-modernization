using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // chocfountainslots (tuning kChocFountainSlots, ON by default, restores EA intent; docs/4900).
    //
    // [verified, decompiled ChocolateFountain] OnStartup adds the instance handler OnPlacedInWorldHandler to the static
    // World.OnObjectPlacedInLotEventHandler. The handler tests `placed == this` only for the spoil part, then calls
    // SetupRoutingSlots() for EVERY object placed anywhere in the world, on every fountain. SetupRoutingSlots ends in
    // mTableSlotsInUse.Clear(), so the table slot a Sim took in RouteToFountain (the Sim is walking there or standing there)
    // is free again and the next Sim picks the same spot. Dispose / Destroy never remove the handler, so a sold or deleted
    // fountain stays reachable from the static list and runs the handler for every later placement.
    // EA's intent is plain from the code: the slots only change when this fountain or the table under it moves.
    // Fix: the handler runs EA's body only when the placed object is this fountain or its Parent (the table moved);
    // for any other object the reservations stay. Dispose removes the handler (EA's own delegate on the same method).
    // A fountain already destroyed (its handler left from before the fix, or Dispose not reached) removes itself on the
    // next placement event. Player orders are not touched: only the slot bookkeeping of EA's own route code.
    //
    // Counters: [43000] would (switch off at runtime: another object's placement cleared held reservations),
    // [43001] fixed (reservations kept), [43002] errors, [43003] handlers removed (Dispose or a dead fountain).
    // Check: ChocFountainSlotsChecks.cs.
    public static partial class Fixes
    {
        const int kCfsWould = 43000, kCfsFixed = 43001, kCfsErrors = 43002, kCfsRemoved = 43003;

        static readonly FieldInfo sCfsInUse = typeof(ChocolateFountain).GetField("mTableSlotsInUse", kInstAll);
        static readonly MethodInfo sCfsHandler = typeof(ChocolateFountain).GetMethod("OnPlacedInWorldHandler", kInstAll, null,
            new Type[] { typeof(object), typeof(EventArgs) }, null);

        static void ApplyChocFountainSlots()
        {
            if (!ShortcutOn("chocfountainslots")) return;
            if (sCfsInUse == null || sCfsHandler == null) { AppliedLog().Add("chocfountainslots: ChocolateFountain.mTableSlotsInUse / OnPlacedInWorldHandler not found, not patched"); return; }
            Patch(typeof(ChocolateFountain), "OnPlacedInWorldHandler", new Type[] { typeof(object), typeof(EventArgs) }, typeof(CfsHook), "PlacedHook", "PlacedOrig");
            Patch(typeof(ChocolateFountain), "Dispose", Type.EmptyTypes, typeof(CfsHook), "DisposeHook", "DisposeOrig");
        }

        // Pure (also used by the check): does EA's body run for this placement?
        internal static bool CfsRunsEa(bool on, bool placedIsSelf, bool placedIsParent)
        {
            return !on || placedIsSelf || placedIsParent;
        }

        internal static int CfsHeld(ChocolateFountain f)
        {
            List<Slot> l = sCfsInUse == null ? null : sCfsInUse.GetValue(f) as List<Slot>;
            return l == null ? 0 : l.Count;
        }

        // EA's own delegate (same target, same method) off the static list; true when one was there.
        internal static bool CfsUnsubscribe(ChocolateFountain f)
        {
            if (sCfsHandler == null) return false;
            EventHandler h = (EventHandler)Bind(typeof(EventHandler), f, sCfsHandler);
            bool had = CfsSubscribed(f);
            World.OnObjectPlacedInLotEventHandler -= h;
            return had;
        }

        static FieldInfo sCfsWorldList;
        internal static bool CfsSubscribed(ChocolateFountain f)
        {
            if (sCfsWorldList == null) sCfsWorldList = typeof(World).GetField("sOnObjectPlacedInLotEventHandler", kStaticAll);
            Delegate d = sCfsWorldList == null ? null : sCfsWorldList.GetValue(null) as Delegate;
            if (d == null) return false;
            foreach (Delegate x in d.GetInvocationList())
                if (ReferenceEquals(x.Target, f)) return true;
            return false;
        }

        public class CfsHook
        {
            public void PlacedHook(object sender, EventArgs e)
            {
                ChocolateFountain f = (ChocolateFountain)(object)this;
                bool on = ShortcutOn("chocfountainslots");
                int[] c = PatchCounters();
                bool self = false, parent = false;
                int held = 0;
                try
                {
                    if (on && f.HasBeenDestroyed)
                    {
                        if (CfsUnsubscribe(f)) c[kCfsRemoved]++;
                        return;
                    }
                    World.OnObjectPlacedInLotEventArgs a = e as World.OnObjectPlacedInLotEventArgs;
                    GameObject placed = a == null ? null : GameObject.GetObject(a.ObjectId);
                    self = ReferenceEquals(placed, f);
                    parent = placed != null && ReferenceEquals(placed, f.Parent);
                    held = CfsHeld(f);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCfsErrors]++; PlacedOrig(sender, e); return; }
                if (CfsRunsEa(on, self, parent))
                {
                    if (!on && !self && !parent && held > 0) c[kCfsWould]++;
                    PlacedOrig(sender, e);
                    return;
                }
                if (held > 0) c[kCfsFixed]++;
            }
            public void PlacedOrig(object sender, EventArgs e) { } // receives ChocolateFountain.OnPlacedInWorldHandler

            public void DisposeHook()
            {
                try { DisposeOrig(); }
                finally
                {
                    try
                    {
                        ChocolateFountain f = (ChocolateFountain)(object)this;
                        if (ShortcutOn("chocfountainslots") && CfsUnsubscribe(f)) PatchCounters()[kCfsRemoved]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kCfsErrors]++; }
                }
            }
            public void DisposeOrig() { } // receives ChocolateFountain.Dispose
        }
    }
}
