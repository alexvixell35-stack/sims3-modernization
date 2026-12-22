using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // fvstandalarm (tuning kFvStandAlarm, ON by default, restores EA intent; docs/4901).
    //
    // [verified, decompiled FruitVeggieStand] A stand that was never placed subscribes the instance handler
    // OnPlacedInWorldHandler to the static World.OnObjectPlacedInLotEventHandler in OnStartup. On its own placement the
    // handler sets mWasPlacedInWorld and adds AlarmManager.Global.AddAlarmDay(kTimeOfSale, every day, OnDailyAlarm, ...,
    // NeverPersisted, no owner) into mDailyAlarm. The handler is never removed, so every later move of the stand in buy mode
    // (pick up, place) adds one more daily alarm and overwrites mDailyAlarm: after N placements N consignment sale runs
    // (SellConsignedItems) and N consign-attempt decays happen every day. Dispose / Destroy remove neither the handler nor
    // the alarms (global alarms without an owner), so a sold stand keeps selling until the next load. EA's own Shutdown(),
    // the only RemoveAlarm(mDailyAlarm), is never called. After a load OnStartup adds exactly one alarm and does not
    // subscribe: one alarm per stand is plainly the intent.
    // Fix: on the stand's own placement the live daily alarm is removed before EA's body adds the new one (one alarm per
    // stand however often it moves); Dispose removes the daily alarm and the handler.
    //
    // Counters: [43010] would (switch off at runtime: a placement added a second daily alarm), [43011] fixed (the old alarm
    // removed before EA's add), [43012] errors, [43013] alarm and handler removed at Dispose.
    // Check: FvStandAlarmChecks.cs.
    public static partial class Fixes
    {
        const int kFvaWould = 43010, kFvaFixed = 43011, kFvaErrors = 43012, kFvaRemoved = 43013;

        static readonly FieldInfo sFvaAlarm = typeof(FruitVeggieStand).GetField("mDailyAlarm", kInstAll);
        static readonly MethodInfo sFvaHandler = typeof(FruitVeggieStand).GetMethod("OnPlacedInWorldHandler", kInstAll, null,
            new Type[] { typeof(object), typeof(EventArgs) }, null);

        static void ApplyFvStandAlarm()
        {
            if (!ShortcutOn("fvstandalarm")) return;
            if (sFvaAlarm == null || sFvaHandler == null) { AppliedLog().Add("fvstandalarm: FruitVeggieStand.mDailyAlarm / OnPlacedInWorldHandler not found, not patched"); return; }
            Patch(typeof(FruitVeggieStand), "OnPlacedInWorldHandler", new Type[] { typeof(object), typeof(EventArgs) }, typeof(FvaHook), "PlacedHook", "PlacedOrig");
            Patch(typeof(FruitVeggieStand), "Dispose", Type.EmptyTypes, typeof(FvaHook), "DisposeHook", "DisposeOrig");
        }

        // Pure (also used by the check): is the old alarm removed before EA's add?
        internal static bool FvaRemoveOld(bool on, bool ownPlacement, bool alarmLive)
        {
            return on && ownPlacement && alarmLive;
        }

        internal static AlarmHandle FvaAlarm(FruitVeggieStand s)
        {
            object v = sFvaAlarm == null ? null : sFvaAlarm.GetValue(s);
            return v is AlarmHandle ? (AlarmHandle)v : AlarmHandle.kInvalidHandle;
        }

        static bool FvaDropAlarm(FruitVeggieStand s)
        {
            AlarmHandle h = FvaAlarm(s);
            if (h == AlarmHandle.kInvalidHandle || AlarmManager.Global == null) return false;
            AlarmManager.Global.RemoveAlarm(h);
            sFvaAlarm.SetValue(s, AlarmHandle.kInvalidHandle);
            return true;
        }

        static bool FvaUnsubscribe(FruitVeggieStand s)
        {
            if (sFvaHandler == null) return false;
            World.OnObjectPlacedInLotEventHandler -= (EventHandler)Bind(typeof(EventHandler), s, sFvaHandler);
            return true;
        }

        public class FvaHook
        {
            public void PlacedHook(object sender, EventArgs e)
            {
                FruitVeggieStand s = (FruitVeggieStand)(object)this;
                int[] c = PatchCounters();
                try
                {
                    World.OnObjectPlacedInLotEventArgs a = e as World.OnObjectPlacedInLotEventArgs;
                    GameObject placed = a == null ? null : GameObject.GetObject(a.ObjectId);
                    bool own = ReferenceEquals(placed, s);
                    bool live = FvaAlarm(s) != AlarmHandle.kInvalidHandle;
                    bool on = ShortcutOn("fvstandalarm");
                    if (FvaRemoveOld(on, own, live)) { FvaDropAlarm(s); c[kFvaFixed]++; }
                    else if (!on && own && live) c[kFvaWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFvaErrors]++; }
                PlacedOrig(sender, e);
            }
            public void PlacedOrig(object sender, EventArgs e) { } // receives FruitVeggieStand.OnPlacedInWorldHandler

            public void DisposeHook()
            {
                try { DisposeOrig(); }
                finally
                {
                    try
                    {
                        FruitVeggieStand s = (FruitVeggieStand)(object)this;
                        if (ShortcutOn("fvstandalarm"))
                        {
                            bool dropped = FvaDropAlarm(s);
                            FvaUnsubscribe(s);
                            if (dropped) PatchCounters()[kFvaRemoved]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFvaErrors]++; }
                }
            }
            public void DisposeOrig() { } // receives FruitVeggieStand.Dispose
        }
    }
}
