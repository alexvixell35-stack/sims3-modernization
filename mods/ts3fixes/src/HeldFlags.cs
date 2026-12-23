using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Objects that stay "busy" for ever after an order was broken off (docs/12335). Four switches, all ON by default.
    // Only EA's own fields are written, back to EA's own idle values. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   doorbellstuck  [117431-117433] Door.IsUpgrading outlives "Change doorbell sound": nobody can walk through that door any more
    //   icecreamstuck  [117434-117436] Store ice cream maker: "in use" for ever after a reset, or after Cancel in the window for the new flavor's name
    //   slothackstuck  [117437-117439] Store slot machine: the changed odds outlive their timer after a reset
    //   partyhostdied  [117440-117442] after a load a party does not notice that its host dies
    //
    // A flag is cleared only when nothing that owns it is left: no Sim runs the order on that object, and its timer is gone.
    // When: at the order's own end (door), when the object is next asked (ice cream maker, slot machine), and once shortly after each load (all).
    // No method of Door is hooked: every walk calls those.
    public static partial class Fixes
    {
        const int kHflDoor = 117431, kHflIce = 117434, kHflSlot = 117437, kHflParty = 117440;
        const float kHflLoadMinutes = 1f;    // ours: Sim minutes after the load, so that saved orders and timers are back
        const float kHflIceMinutes = 5f;     // ours: a timer that is due runs a moment later; so long the maker must be without order and timer
        const BindingFlags kHflAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sHflBell = typeof(Door).GetNestedType("ChangeDoorbellSound", kHflAll);
        static readonly Type sHflMake = typeof(IceCreamMaker).GetNestedType("MakeIceCream", kHflAll);
        static readonly Type sHflNew = typeof(IceCreamMaker).GetNestedType("CreateNewFlavor", kHflAll);
        static readonly FieldInfo sHflMade = typeof(IceCreamMaker).GetField("mIceCreamBeingMade", kHflAll);
        static readonly FieldInfo sHflMakeAlarm = typeof(IceCreamMaker).GetField("mMakeIceCreamAlarmHandle", kHflAll);
        static readonly FieldInfo sHflIceSim = typeof(IceCreamMaker).GetField("mCurrentSim", kHflAll);
        static readonly FieldInfo sHflIceNext = typeof(IceCreamMaker).GetField("mSelectedFlavor", kHflAll);
        static readonly FieldInfo sHflIceOrder = typeof(IceCreamMaker).GetField("mCurrentII", kHflAll);
        static readonly FieldInfo sHflIceFlavor = typeof(IceCreamMaker).GetField("mCurrentFlavorInfo", kHflAll);
        static readonly MethodInfo sHflIceQuiet = typeof(IceCreamMaker).GetMethod("StopChurnSound", kHflAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sHflIceLook = sHflIceFlavor == null ? null : typeof(IceCreamMaker).GetMethod("SetIceCreamMakerMaterial", kHflAll, null, new Type[] { sHflIceFlavor.FieldType, typeof(bool) }, null);
        static readonly FieldInfo[] sHflSlotFlag = { typeof(SlotMachine).GetField("mIsHacked", kHflAll), typeof(SlotMachine).GetField("mIsSabotaged", kHflAll) };
        static readonly FieldInfo[] sHflSlotAlarm = { typeof(SlotMachine).GetField("mHackAlarmHandle", kHflAll), typeof(SlotMachine).GetField("mSabotageAlarmHandle", kHflAll) };
        static readonly MethodInfo[] sHflSlotEnd = { typeof(SlotMachine).GetMethod("HackedCallback", kHflAll, null, Type.EmptyTypes, null), typeof(SlotMachine).GetMethod("SabotagedCallback", kHflAll, null, Type.EmptyTypes, null) };
        static readonly Type sHflPlayDef = HflSlotDef("PlaySlots"), sHflHackDef = HflSlotDef("HackMachine"), sHflSabotageDef = HflSlotDef("SabotageMachine");
        static bool sHflIceOk, sHflSlotOk;
        // ice cream maker -> when it was first seen without order and timer; emptied at every world load
        static readonly Dictionary<ulong, long> sHflSeen = new Dictionary<ulong, long>();

        delegate void HflVoid();

        static void ApplyHeldFlags()
        {
            // always patched, the switches are read per call
            sHflIceOk = sHflMake != null && sHflNew != null && sHflMade != null && sHflMakeAlarm != null && sHflIceSim != null && sHflIceNext != null && sHflIceOrder != null && sHflIceQuiet != null && sHflIceLook != null;
            sHflSlotOk = sHflPlayDef != null && sHflHackDef != null && sHflSabotageDef != null;
            for (int i = 0; i < 2; i++) if (sHflSlotFlag[i] == null || sHflSlotAlarm[i] == null || sHflSlotEnd[i] == null) sHflSlotOk = false;
            Type[] ask = { typeof(Sim), typeof(SlotMachine), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            if (sHflBell != null) Patch(typeof(Door).GetNestedType("ChangeDoorbellSound", kHflAll), "Cleanup", Type.EmptyTypes, typeof(HflBellHook), "EndHook", "EndOrig");
            else AppliedLog().Add("doorbellstuck: not found: Door.ChangeDoorbellSound");
            if (sHflIceOk) Patch(typeof(IceCreamMaker), "get_InUse", Type.EmptyTypes, typeof(HflIceHook), "InUseHook", "InUseOrig");
            else AppliedLog().Add("icecreamstuck: not found: a member of IceCreamMaker");
            if (sHflSlotOk)
            {
                Patch(sHflPlayDef, "Test", ask, typeof(HflPlayHook), "TestHook", "TestOrig");
                Patch(sHflHackDef, "Test", ask, typeof(HflHackHook), "TestHook", "TestOrig");
                Patch(sHflSabotageDef, "Test", ask, typeof(HflSabotageHook), "TestHook", "TestOrig");
            }
            else AppliedLog().Add("slothackstuck: not found: a member of SlotMachine");
            World.OnWorldLoadFinishedEventHandler -= HflLoaded;
            World.OnWorldLoadFinishedEventHandler += HflLoaded;
        }

        static Type HflSlotDef(string order)
        {
            Type t = typeof(SlotMachine).GetNestedType(order, kHflAll);
            return t == null ? null : t.GetNestedType("Definition", kHflAll);
        }

        // ---- pure rule (also used by the check) --------------------------------------------------------------------------

        // Is a set flag without an owner?
        internal static bool HflStale(bool flag, bool order, bool timer) { return flag && !order && !timer; }

        // ---- who owns a flag ---------------------------------------------------------------------------------------------

        // Does any Sim run an order of this kind on this object? `except`: an order that is ending right now.
        // Orders that only wait in a queue don't count: they have not touched the flag.
        static bool HflRunning(GameObject on, Type kind, Type kind2, InteractionInstance except)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.InteractionQueue == null) continue;
                InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
                if (HflIs(now, on, kind, kind2, except) || HflIs(s.InteractionQueue.RunningInteraction, on, kind, kind2, except)) return true;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    if (ii != now && HflIs(ii, on, kind, kind2, except) && s.InteractionQueue.IsRunning(ii, false)) return true;
            }
            return false;
        }

        static bool HflIs(InteractionInstance ii, GameObject on, Type kind, Type kind2, InteractionInstance except)
        {
            if (ii == null || ii == except || ii.Target != (IGameObject)on) return false;
            Type t = ii.GetType();
            return t == kind || t == kind2;
        }

        // ---- door --------------------------------------------------------------------------------------------------------

        static void HflDoorFree(Door d, InteractionInstance ending)
        {
            if (d == null || d.HasBeenDestroyed || !d.IsUpgrading || !HflStale(true, HflRunning(d, sHflBell, null, ending), false)) return;
            if (!ShortcutOn("doorbellstuck")) { PatchCounters()[kHflDoor]++; return; }
            d.IsUpgrading = false;
            PatchCounters()[kHflDoor + 1]++;
        }

        // ---- ice cream maker ---------------------------------------------------------------------------------------------

        static void HflIceFree(IceCreamMaker m)
        {
            if (OnWorker() || m == null || m.HasBeenDestroyed) return;  // the parallel autonomy worker may ask InUse: it writes nothing
            ulong id = m.ObjectId.Value;
            if (!(bool)sHflMade.GetValue(m)) { sHflSeen.Remove(id); return; }
            if (m.LotCurrent == null || m.InInventory) return;  // its timer hangs on a lot: nothing to judge by
            bool timer = m.GetTimeLeft((AlarmHandle)sHflMakeAlarm.GetValue(m), TimeUnit.Minutes) > 0f;
            if (!HflStale(true, !timer && HflRunning(m, sHflMake, sHflNew, null), timer)) { sHflSeen.Remove(id); return; }
            long since, now = SimClock.CurrentTime().Ticks;
            // an entry much older than our second look belongs to an earlier batch: start again
            if (!sHflSeen.TryGetValue(id, out since) || since > now || SimClock.ConvertFromTicks(now - since, TimeUnit.Minutes) > 2f * (kHflIceMinutes + 1f))
            {
                sHflSeen[id] = now;
                AlarmManager.Global.AddAlarm(kHflIceMinutes + 1f, TimeUnit.Minutes, HflIceAgain, "ts3fixes ice cream maker", AlarmType.NeverPersisted, null);  // looks again also when nobody asks
                return;
            }
            if (SimClock.ConvertFromTicks(now - since, TimeUnit.Minutes) < kHflIceMinutes) return;
            if (!ShortcutOn("icecreamstuck")) { PatchCounters()[kHflIce]++; return; }
            sHflSeen.Remove(id);
            // the end of EA's IceCreamMadeCallback without a batch: nothing was made
            sHflMade.SetValue(m, false);
            m.IsChurning = false;
            sHflIceSim.SetValue(m, null);
            sHflIceNext.SetValue(m, null);
            sHflIceOrder.SetValue(m, null);
            PatchCounters()[kHflIce + 1]++;
            ((HflVoid)Bind(typeof(HflVoid), m, sHflIceQuiet))();
            m.SetGeometryStateFromServings();
            sHflIceLook.Invoke(m, new object[] { sHflIceFlavor.GetValue(m), false });  // not hooked by us
        }

        // ---- slot machine ------------------------------------------------------------------------------------------------

        // The timer alone owns the flag: EA sets both in one go, and the Sim walks away.
        static void HflSlotFree(SlotMachine m)
        {
            for (int i = 0; i < 2; i++)
            {
                if (!(bool)sHflSlotFlag[i].GetValue(m) || m.LotCurrent == null || m.InInventory) continue;
                if (!HflStale(true, false, m.GetTimeLeft((AlarmHandle)sHflSlotAlarm[i].GetValue(m), TimeUnit.Minutes) > 0f)) continue;
                if (!ShortcutOn("slothackstuck")) { PatchCounters()[kHflSlot]++; continue; }
                try { ((HflVoid)Bind(typeof(HflVoid), m, sHflSlotEnd[i]))(); }  // EA's own end of the hack: timer handle, effect, flag
                finally { sHflSlotFlag[i].SetValue(m, false); }                 // the flag is its last line: also when the effect is gone after a load
                PatchCounters()[kHflSlot + 1]++;
            }
        }

        static void HflSlotAsk(SlotMachine m)
        {
            if (OnWorker() || !sHflSlotOk || m == null) return;  // the parallel autonomy worker may ask these tests: it writes nothing
            try { HflSlotFree(m); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHflSlot + 2]++; }
        }

        // ---- party -------------------------------------------------------------------------------------------------------

        // EA's list of listeners starts empty at each load; the wedding ceremony signs up again in PostLoad, parties do not.
        // PoolParty has a second listener of its own under the same name.
        static void HflPartyListen(HouseParty p)
        {
            for (Type t = p.GetType(); t != null && t != typeof(Situation); t = t.BaseType)
            {
                FieldInfo f = t.GetField("mOnHostDiedListener", kHflAll | BindingFlags.DeclaredOnly);
                EventListener l = f == null ? null : f.GetValue(p) as EventListener;
                if (l == null || l.IsCompleted || EventTracker.ContainsListener(l)) continue;  // never twice; EA's CleanUp takes this same listener out again
                DelegateListener d = l as DelegateListener;
                if (d != null && d.Delegate == null) { PatchCounters()[kHflParty + 2]++; continue; }  // lost its method in the save
                if (!ShortcutOn("partyhostdied")) { PatchCounters()[kHflParty]++; continue; }
                EventTracker.AddListener(l);
                PatchCounters()[EventTracker.ContainsListener(l) ? kHflParty + 1 : kHflParty + 2]++;
            }
        }

        // ---- load --------------------------------------------------------------------------------------------------------

        static void HflLoaded(object sender, EventArgs e)
        {
            sHflSeen.Clear();
            try { AlarmManager.Global.AddAlarm(kHflLoadMinutes, TimeUnit.Minutes, HflAfterLoad, "ts3fixes held flags", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kHflDoor + 2]++; }
        }

        static void HflIceAgain()
        {
            try { if (sHflIceOk) foreach (IceCreamMaker m in Sims3.Gameplay.Queries.GetObjects<IceCreamMaker>()) HflIceFree(m); }
            catch (Exception) { PatchCounters()[kHflIce + 2]++; }
        }

        static void HflAfterLoad()
        {
            try { if (sHflBell != null) foreach (Door d in Sims3.Gameplay.Queries.GetObjects<Door>()) if (d != null && d.IsUpgrading) HflDoorFree(d, null); }
            catch (Exception) { PatchCounters()[kHflDoor + 2]++; }
            HflIceAgain();
            try { if (sHflSlotOk) foreach (SlotMachine m in Sims3.Gameplay.Queries.GetObjects<SlotMachine>()) HflSlotFree(m); }
            catch (Exception) { PatchCounters()[kHflSlot + 2]++; }
            try { foreach (Situation s in new List<Situation>(Situation.sAllSituations)) { HouseParty p = s as HouseParty; if (p != null) HflPartyListen(p); } }
            catch (Exception) { PatchCounters()[kHflParty + 2]++; }
        }

        // ---- hooks: our part never sleeps; EA's Cleanup can --------------------------------------------------------------

        // Runs when the order ends, is taken out of a queue, or its Sim is reset or deleted.
        public class HflBellHook
        {
            public void EndHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Door d = ii.Target as Door;
                EndOrig();
                try { HflDoorFree(d, ii); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHflDoor + 2]++; }
            }
            public void EndOrig() { }
        }

        public class HflIceHook
        {
            public bool InUseHook()
            {
                if (!InUseOrig()) return false;
                try { HflIceFree((IceCreamMaker)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHflIce + 2]++; }
                return InUseOrig();
            }
            public bool InUseOrig() { return false; }
        }

        public class HflPlayHook
        {
            public bool TestHook(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { HflSlotAsk(target); return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
            public bool TestOrig(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class HflHackHook
        {
            public bool TestHook(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { HflSlotAsk(target); return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
            public bool TestOrig(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class HflSabotageHook
        {
            public bool TestHook(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { HflSlotAsk(target); return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
            public bool TestOrig(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}
