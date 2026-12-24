using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/986 (siblings of older proven fixes, 2026-12-05): the same bug shapes as megaphonerun / dragoncurserun /
    // vhomewalk / gohomewalk (Sim-level walk-style requests EA never takes back, docs/608, docs/560), disposebase (Dispose
    // overrides that skip the base teardown, docs/582 B6) and the stored-alarm fixes (sandwichalarm, visitgreetalarm), found
    // again by tools/static/sib-shapes (WALKSTYLELEAK, ALARMDISCARD, DISPOSENOBASE). gnomegrabwalk and snoopleak are on by default since docs/12341, the others off.
    //
    // gnomegrabwalk. MagicGnomeBase.GrabAngryGnome.Run requests Run on the Sim (an on-duty firefighter) and its route event
    // StartSneaking requests Sneak; after the route EA takes back only the one style the Sim *currently* walks in
    // (`if (SimWalkStyle == Sneak) Unrequest(Sneak); else if (SimWalkStyle == Run) Unrequest(Run)`). A firefighter who
    // also sneaked keeps one of the two for good, and any Sim with a higher walk style at that moment (a buff or pregnancy
    // walk) keeps Sneak; the requests are saved with the Sim. [verified, decompiled; WALKSTYLELEAK]
    // Fix as EA meant (release what Run requested): at the end of Run, and in Cleanup for a reset, the requests of Run and
    // Sneak that Run added and did not take back are released. Nothing else changes.
    // Counters: [7440] requests released, [7441] left (switch off or household without oldsibhh), [7442] errors.
    //
    // snoopleak. PrivateEyeInteractions.SnoopForClues.Run requests the snoop walk (Sneak) and takes it back only after its
    // DoLoop on the normal path: a reset during the snoop leaves the Sim sneaking for good. Run also arms its "snoop
    // finished" alarm (on the Sim, AlwaysPersisted) with `Actor.AddAlarm(..)` and throws the handle away, while its Cleanup
    // and loop remove mSnoopDoneAlarm, a field nothing sets: the alarm is never cancelled, and when a snoop ends early (a
    // cancel, a reset, or the loop timing out first) it fires later and adds ExitReason.Finished to whatever the Sim is
    // doing then, ending that interaction (a player's later order included). [verified, decompiled; WALKSTYLELEAK +
    // ALARMDISCARD]
    // Fix as EA meant: when Run ends (or Cleanup runs after a reset) the snoop walk Run added is released and the Sim's
    // pending alarm whose callback is this interaction is removed, which is what EA's RemoveAlarm() would have done had the
    // handle been stored.
    // Counters: [7443] walk requests released, [7444] stray snoop alarms removed, [7445] left (switch off or gate),
    // [7446] errors.
    //
    // oldsibhh: household gate of gnomegrabwalk and snoopleak (household and selected Sims; a player sees their Sim walk
    // normally again, and a later order is no longer cut short).
    //
    // disposebase2. More Dispose overrides that never call their base (DISPOSENOBASE; disposebase covers JunkPile,
    // ShoppingRegister, PetBedReward, BubbleColumn, FogMarker): MosquitoRepellent (an empty Dispose; the can is destroyed
    // when used up) and FVShoppingRegister (empty) skip GameObject.Dispose; ClothingPedestal skips
    // ShoppingPedestal.Dispose (its repeating on-sale alarm and GameObject.Dispose); PetBowlBottomless skips PetBowl.Dispose
    // (the owner household's HouseholdSimsChanged handler stays subscribed to a dead bowl, and GameObject.Dispose).
    // [verified, decompiled] Fix as disposebase: after the override's own cleanup, the base Dispose runs.
    // Counters: [7447] base disposes run, [7448] disposes seen with the switch off, [7449] errors.
    public static partial class Fixes
    {
        static readonly Type sOsGrab = typeof(MagicGnomeBase).GetNestedType("GrabAngryGnome", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sOsSnoop = typeof(PrivateEyeInteractions).GetNestedType("SnoopForClues", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sOsSnoopStyle = sOsSnoop != null ? sOsSnoop.GetField("kSimSnoopWalkStyle", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
        static readonly Sim.WalkStyle[] kOsGrabStyles = { Sim.WalkStyle.Run, Sim.WalkStyle.Sneak };
        // interaction -> (styles, counts at Run start); removed when the interaction ends (Run end or Cleanup, first wins)
        static readonly Dictionary<InteractionInstance, object[]> sOsBefore = new Dictionary<InteractionInstance, object[]>();

        static void ApplyOldSib1205()
        {
            if (sOsGrab == null) AppliedLog().Add("gnomegrabwalk: not found: MagicGnomeBase.GrabAngryGnome");
            else
            {
                Patch(sOsGrab, "Run", Type.EmptyTypes, typeof(OsGrabRunHook), "RunHook", "RunOrig");
                Patch(sOsGrab, "Cleanup", Type.EmptyTypes, typeof(OsGrabCleanupHook), "CleanupHook", "CleanupOrig");
            }
            if (sOsSnoop == null) AppliedLog().Add("snoopleak: not found: PrivateEyeInteractions.SnoopForClues");
            else
            {
                Patch(sOsSnoop, "Run", Type.EmptyTypes, typeof(OsSnoopRunHook), "RunHook", "RunOrig");
                Patch(sOsSnoop, "Cleanup", Type.EmptyTypes, typeof(OsSnoopCleanupHook), "CleanupHook", "CleanupOrig");
            }
            Patch(typeof(MosquitoRepellent), "Dispose", Type.EmptyTypes, typeof(BDb2RepellentHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(FVShoppingRegister), "Dispose", Type.EmptyTypes, typeof(BDb2FvRegisterHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(ClothingPedestal), "Dispose", Type.EmptyTypes, typeof(BDb2PedestalHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(PetBowlBottomless), "Dispose", Type.EmptyTypes, typeof(BDb2BowlHook), "DisposeHook", "DisposeOrig");
        }

        // At Run start: remember the Actor's request counts of the styles this Run may request.
        static void OsBegin(InteractionInstance me, Sim.WalkStyle[] styles, int errSlot)
        {
            try
            {
                Sim a = me.InstanceActor;
                int[] n = new int[styles.Length];
                for (int i = 0; i < styles.Length; i++) n[i] = WsCount(a, styles[i]);
                if (sOsBefore.Count > 256) sOsBefore.Clear();  // ends always remove their entry; a bound against the unexpected
                sOsBefore[me] = new object[] { styles, n };
            }
            catch (Exception) { PatchCounters()[errSlot]++; }
        }

        // At Run end or Cleanup (once): release what Run added and did not take back. Returns true when the fix acted.
        // Only count and alarm work: safe in a Cleanup that runs during a reset.
        static bool OsEnd(InteractionInstance me, string sw, int first)
        {
            object[] st;
            if (me == null || !sOsBefore.TryGetValue(me, out st)) return false;
            sOsBefore.Remove(me);
            int leftSlot = first == 7443 ? 7445 : first + 1, errSlot = leftSlot + 1;  // snoopleak has the removed alarms (7444) in between
            try
            {
                Sim a = me.InstanceActor;
                if (a == null || a.HasBeenDestroyed) return false;
                Sim.WalkStyle[] styles = (Sim.WalkStyle[])st[0];
                int[] before = (int[])st[1];
                bool acts = OldSib1205Core.Acts(ShortcutOn(sw), ShortcutOn("oldsibhh"), false);  // docs/1024: EA leak fix for every Sim
                for (int i = 0; i < styles.Length; i++)
                {
                    int left = OldSib1205Core.Leftover(before[i], WsCount(a, styles[i]));
                    for (int k = 0; k < left; k++)
                    {
                        if (!acts) { PatchCounters()[leftSlot]++; continue; }
                        a.UnrequestWalkStyle(styles[i]);
                        PatchCounters()[first]++;
                    }
                }
                return acts;
            }
            catch (Exception) { PatchCounters()[errSlot]++; return false; }
        }

        // snoopleak: the Sim's pending alarms whose callback is this interaction (EA's discarded "snoop finished" alarm).
        static void OsSnoopAlarms(InteractionInstance me, bool acts)
        {
            try
            {
                Sim a = me.InstanceActor;
                if (a == null || sSraCallBack == null) return;
                foreach (object[] ht in SraTimers(a))
                {
                    Delegate cb = sSraCallBack.GetValue(ht[1]) as Delegate;
                    if (cb == null || !ReferenceEquals(cb.Target, me)) continue;
                    if (!acts) { PatchCounters()[7445]++; continue; }
                    AlarmManager.Global.RemoveAlarm((AlarmHandle)ht[0]);
                    PatchCounters()[7444]++;
                }
            }
            catch (Exception) { PatchCounters()[7446]++; }
        }

        static void OsSnoopEnd(InteractionInstance me)
        {
            if (me == null || !sOsBefore.ContainsKey(me)) return;
            Sim a = me.InstanceActor;
            bool acts = a != null && OldSib1205Core.Acts(ShortcutOn("snoopleak"), ShortcutOn("oldsibhh"), false);
            OsEnd(me, "snoopleak", 7443);
            OsSnoopAlarms(me, acts);
        }

        public class OsGrabRunHook
        {
            public bool RunHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                OsBegin(me, kOsGrabStyles, 7442);
                try { return RunOrig(); }
                finally { OsEnd(me, "gnomegrabwalk", 7440); }
            }
            public bool RunOrig() { return false; } // receives MagicGnomeBase.GrabAngryGnome.Run
        }
        public class OsGrabCleanupHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally { OsEnd((InteractionInstance)(object)this, "gnomegrabwalk", 7440); }
            }
            public void CleanupOrig() { } // receives MagicGnomeBase.GrabAngryGnome.Cleanup
        }

        public class OsSnoopRunHook
        {
            public bool RunHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                Sim.WalkStyle s = Sim.WalkStyle.Sneak;
                try { if (sOsSnoopStyle != null) s = (Sim.WalkStyle)sOsSnoopStyle.GetValue(null); } catch (Exception) { PatchCounters()[7446]++; }
                OsBegin(me, new Sim.WalkStyle[] { s }, 7446);
                try { return RunOrig(); }
                finally { OsSnoopEnd(me); }
            }
            public bool RunOrig() { return false; } // receives PrivateEyeInteractions.SnoopForClues.Run
        }
        public class OsSnoopCleanupHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally { OsSnoopEnd((InteractionInstance)(object)this); }
            }
            public void CleanupOrig() { } // receives PrivateEyeInteractions.SnoopForClues.Cleanup
        }

        // ---- harness check: OldSib1205Check("gnomegrabwalk" | "snoopleak" | "disposebase2" [, "result"]) ----------------
        // run: the pure rule with controls, plus (walk fixes) a live round trip on the selected Sim: two Sneak requests
        // made the way EA's Run makes them, then the release the fix does; the Sim's count must be back where it was.
        public static object OldSib1205Check(string sw, string what)
        {
            int first = sw == "gnomegrabwalk" ? 7440 : sw == "snoopleak" ? 7443 : sw == "disposebase2" ? 7447 : -1;
            if (first < 0) return "OldSib1205Check <gnomegrabwalk|snoopleak|disposebase2> <run|result>";
            string[] names = sw == "snoopleak" ? new[] { "walk requests released", "stray alarms removed", "left (off or gate)", "errors" }
                : sw == "disposebase2" ? new[] { "base disposes run", "seen with switch off", "errors" } : new[] { "requests released", "left (off or gate)", "errors" };
            string counters = B582Counters(sw, first, names, sw == "gnomegrabwalk" && sOsGrab == null ? "MagicGnomeBase.GrabAngryGnome" : sw == "snoopleak" && sOsSnoop == null ? "PrivateEyeInteractions.SnoopForClues" : "");
            if (what == "result") return counters;
            if (what != "run") return "OldSib1205Check " + sw + " <run|result>";
            bool on = ShortcutOn(sw);
            if (sw == "disposebase2")
                return B582Line(sw, on, "base Dispose runs after the override", DbRunBase(on), "switch off keeps EA's skip=" + !DbRunBase(false), !DbRunBase(false), "", counters);
            string live = "no selected Sim";
            bool liveOk = false;
            Sim sim = Sim.ActiveActor;
            if (sim != null)
            {
                int before = WsCount(sim, Sim.WalkStyle.Sneak);
                if (before < 0) live = "walk-style table not readable";
                else
                {
                    sim.RequestWalkStyle(Sim.WalkStyle.Sneak);
                    sim.RequestWalkStyle(Sim.WalkStyle.Sneak);           // what EA's Run / route event leave
                    int left = OldSib1205Core.Leftover(before, WsCount(sim, Sim.WalkStyle.Sneak));
                    for (int k = 0; k < left; k++) sim.UnrequestWalkStyle(Sim.WalkStyle.Sneak);   // what OsEnd does
                    liveOk = left == 2 && WsCount(sim, Sim.WalkStyle.Sneak) == before;
                    live = "live: 2 requests, " + left + " released, count back=" + liveOk;
                }
            }
            bool fixedNow = on && OldSib1205Core.Leftover(0, 1) == 1 && liveOk;
            bool controls = OldSib1205Core.Leftover(0, 0) == 0 && OldSib1205Core.Leftover(-1, 1) == 0 && !OldSib1205Core.Acts(false, true, false);
            return B582Line(sw, on, "leftover requests released (" + live + ")", fixedNow, "nothing left / unreadable / off -> EA=" + controls, controls, "", counters);
        }

        // ---- disposebase2: the base Dispose after the override's own (as disposebase, Batch582eLogic.cs) ----
        static bool Db2Before()
        {
            if (DbRunBase(ShortcutOn("disposebase2"))) return true;
            PatchCounters()[7448]++;
            return false;
        }
        // Each hook derives from the target's base so `base.Dispose()` is a non-virtual call to that base's Dispose.
        public abstract class BDb2RepellentHook : Sims3.Gameplay.Abstracts.GameObject
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db2Before()) return;
                try { base.Dispose(); PatchCounters()[7447]++; } catch (Exception) { PatchCounters()[7449]++; }
            }
            public void DisposeOrig() { } // receives MosquitoRepellent.Dispose
        }
        public abstract class BDb2FvRegisterHook : Sims3.Gameplay.Abstracts.GameObject
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db2Before()) return;
                try { base.Dispose(); PatchCounters()[7447]++; } catch (Exception) { PatchCounters()[7449]++; }
            }
            public void DisposeOrig() { } // receives FVShoppingRegister.Dispose
        }
        public abstract class BDb2PedestalHook : ShoppingPedestal
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db2Before()) return;
                try { base.Dispose(); PatchCounters()[7447]++; } catch (Exception) { PatchCounters()[7449]++; }
            }
            public void DisposeOrig() { } // receives ClothingPedestal.Dispose (base: ShoppingPedestal.Dispose)
        }
        public abstract class BDb2BowlHook : PetBowl
        {
            public void DisposeHook()
            {
                DisposeOrig();
                if (!Db2Before()) return;
                try { base.Dispose(); PatchCounters()[7447]++; } catch (Exception) { PatchCounters()[7449]++; }
            }
            public void DisposeOrig() { } // receives PetBowlBottomless.Dispose (base: PetBowl.Dispose)
        }
    }
}
