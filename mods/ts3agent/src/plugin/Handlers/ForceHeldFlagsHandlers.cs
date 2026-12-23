using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12335: doorbellstuck_force, icecreamstuck_force, slothackstuck_force, partyhostdied_force: ops setup|read|undo.
    // setup makes the state EA's order leaves, checks the control (a running order or timer keeps its flag) and breaks the order off.
    // read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". doorbellstuck_save: ops setup|loaded|undo.
    public static partial class Handlers
    {
        static void RegisterForceHeldFlags()
        {
            Dispatcher.Register("doorbellstuck_force", delegate (Args a) { return FhflRun(a, 0); });
            Dispatcher.Register("icecreamstuck_force", delegate (Args a) { return FhflRun(a, 1); });
            Dispatcher.Register("slothackstuck_force", delegate (Args a) { return FhflRun(a, 2); });
            Dispatcher.Register("partyhostdied_force", delegate (Args a) { return FhflRun(a, 3); });
            Dispatcher.Register("doorbellstuck_save", FhflSave);
        }

        const BindingFlags kFhflAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] kFhflSwitch = { "doorbellstuck", "icecreamstuck", "slothackstuck", "partyhostdied" };
        static readonly int[] kFhflWould = { 117431, 117434, 117437, 117440 };
        delegate void FhflVoid();
        delegate bool FhflTest(Sim a, SlotMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip);

        static Door sFhflDoor;
        static GameObject sFhflMade;       // a stand-in the repro made
        static IceCreamMaker sFhflIce;
        static SlotMachine sFhflSlot;
        static HouseParty sFhflParty;
        static int[] sFhflBase;
        static string sFhflText = "";
        static bool sFhflControl;
        static long sFhflAt;
        static Vector3 sFhflDoorPos;        // values, not objects: they outlive the load of the save test

        static FieldInfo FhflField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kFhflAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static List<Sim> FhflSims(int n)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (l.Count < n && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Household != null && s.LotCurrent != null && s.Service == null)
                    l.Add(s);
            if (l.Count < n) throw new McpException("setup: fewer than " + n + " adult NPCs in the world");
            return l;
        }

        static Door FhflAnyDoor()
        {
            foreach (Door d in Sims3.Gameplay.Queries.GetObjects<Door>())
                if (d != null && !d.HasBeenDestroyed && !d.InInventory && !d.IsUpgrading && d.LotCurrent != null && !d.LotCurrent.IsWorldLot && d.ActorsUsingMe.Count == 0) return d;
            throw new McpException("setup: no free door in the world");
        }

        // An object of a Store class: one in the world, else EA's class on a base game object.
        static T FhflObject<T>() where T : GameObject
        {
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InInventory && t.LotCurrent != null && !t.InUse) return t;
            T made = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("PicnicBasket", typeof(T)) as T;
            if (made == null) throw new McpException("setup: the game makes no object with the class " + typeof(T).Name);
            sFhflMade = made;
            made.AddToWorld();
            made.SetPosition(FhflSims(1)[0].Position);
            if (made.LotCurrent == null) throw new McpException("setup: the stand-in is on no lot");
            return made;
        }

        static InteractionInstance FhflBell(Door d, Sim s)
        {
            Type t = typeof(Door).GetNestedType("ChangeDoorbellSound", kFhflAll);
            InteractionDefinition def = (InteractionDefinition)FhflField(t, "Singleton").GetValue(null);
            return def.CreateInstance(d, s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
        }

        static bool FhflAskSlot(string order)
        {
            Type t = typeof(SlotMachine).GetNestedType(order, kFhflAll);
            object def = FhflField(t, "Singleton").GetValue(null);
            MethodInfo m = def.GetType().GetMethod("Test", kFhflAll, null, new Type[] { typeof(Sim), typeof(SlotMachine), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            GreyedOutTooltipCallback tip = null;
            FhflTest test = (FhflTest)Delegate.CreateDelegate(typeof(FhflTest), def, m);  // bind-ok: concrete method of a concrete class
            return test(FhflSims(1)[0], sFhflSlot, false, ref tip);
        }

        // The repair that otherwise runs one Sim minute after a load.
        static void FhflAfterLoad()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("PartyhostdiedCheck", BindingFlags.Public | BindingFlags.Static);
                if (m != null) { m.Invoke(null, new object[] { "afterload" }); return; }
            }
            throw new McpException("setup: ts3fixes with HeldFlags.cs is not loaded");
        }

        static int[] FhflCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117442) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool FhflOn(string name)
        {
            Dictionary<string, bool> d = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            bool on;
            return d != null && d.TryGetValue(name, out on) ? on : true;  // default on
        }

        static object FhflRun(Args a, int part)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FhflUndo(); return r; }
            if (op == "setup")
            {
                FhflUndo();
                sFhflBase = (int[])FhflCounters().Clone();
                try { if (part == 0) FhflDoorSetup(); else if (part == 1) { if (a.Str("case", "reset") == "cancel") FhflIceCancel(); else FhflIceSetup(); } else if (part == 2) FhflSlotSetup(); else FhflPartySetup(); }
                catch (Exception) { FhflUndo(); throw; }
                sFhflAt = SimClock.CurrentTime().Ticks;
                r["line"] = "setup: " + sFhflText;
                return r;
            }
            if (sFhflBase == null) throw new McpException("setup: first op=setup");
            bool stuck;
            string end;
            if (part == 0) { stuck = sFhflDoor.IsUpgrading; end = "door blocked " + stuck; }
            else if (part == 1)
            {
                float min = SimClock.ConvertFromTicks(SimClock.CurrentTime().Ticks - sFhflAt, TimeUnit.Minutes);
                if (min < 8f) throw new McpException("setup: only " + min + " Sim minutes since the reset, 8 needed");
                stuck = sFhflIce.InUse; end = "maker in use " + stuck + ", churning " + sFhflIce.IsChurning;
            }
            else if (part == 2)
            {
                bool offered = FhflAskSlot("HackMachine");
                stuck = (bool)FhflField(typeof(SlotMachine), "mIsHacked").GetValue(sFhflSlot) || (bool)FhflField(typeof(SlotMachine), "mIsSabotaged").GetValue(sFhflSlot);
                end = "odds still changed " + stuck + ", hack offered " + offered;
            }
            else
            {
                EventTracker.SendEvent(new SimDescriptionEvent(EventTypeId.kSelectableSimDied, sFhflParty.Host.SimDescription));  // EA's event only, nobody dies
                stuck = !(bool)FhflField(typeof(HouseParty), "mbHostHasDied").GetValue(sFhflParty);
                end = "party knows of the death " + !stuck;
            }
            int[] c = FhflCounters();
            int w = kFhflWould[part], would = c[w] - sFhflBase[w], done = c[w + 1] - sFhflBase[w + 1], err = c[w + 2] - sFhflBase[w + 2];
            bool on = FhflOn(kFhflSwitch[part]);
            string v = !sFhflControl || err != 0 ? "UNEXPECTED" : stuck && would > 0 && done == 0 ? "BROKEN" : !stuck && done > 0 ? "FIXED" : "NOBUG";
            r["line"] = kFhflSwitch[part] + " force (switch " + (on ? "on" : "off") + "): " + sFhflText + "; " + end + "; would " + would + ", fixed " + done + ", errors " + err + "; verdict: " + v;
            return r;
        }

        // `act` runs while the order stands in the Sim's queue as running, as EA's queue has it; then it is out of the queue again.
        static void FhflWhileRunning(Sim s, InteractionInstance run, FhflVoid act)
        {
            List<InteractionInstance> list = (List<InteractionInstance>)FhflField(typeof(InteractionQueue), "mInteractionList").GetValue(s.InteractionQueue);
            list.Add(run);
            s.InteractionQueue.PushRunningInteraction(run);
            try { act(); }
            finally
            {
                s.InteractionQueue.PopRunningInteraction(run);
                list.Remove(run);
            }
        }

        // Sim A is in the middle of the order, Sim B only has it in his queue: B's order ends, then A is broken off as by a reset.
        static void FhflDoorSetup()
        {
            List<Sim> s = FhflSims(2);
            Door d = sFhflDoor = FhflAnyDoor();
            InteractionInstance run = FhflBell(d, s[0]), wait = FhflBell(d, s[1]);
            if (run == null || wait == null) throw new McpException("setup: EA makes no order for this door");
            FhflWhileRunning(s[0], run, delegate
            {
                d.IsUpgrading = true;
                wait.Cleanup();
                sFhflControl = d.IsUpgrading;
                FhflAfterLoad();  // what runs after a load must recognise the running order too
                sFhflControl = sFhflControl && d.IsUpgrading;
            });
            run.Cleanup();  // what EA's queue does with an order when its Sim is reset or deleted
            sFhflText = "with the order running the flag stays " + sFhflControl;
        }

        static void FhflIceSetup()
        {
            IceCreamMaker m = sFhflIce = FhflObject<IceCreamMaker>();
            FhflField(typeof(IceCreamMaker), "mIceCreamBeingMade").SetValue(m, true);
            m.IsChurning = true;
            MethodInfo done = typeof(IceCreamMaker).GetMethod("IceCreamMadeCallback", kFhflAll);
            AlarmHandle h = m.AddAlarm(600f, TimeUnit.Minutes, (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), m, done), "Make ice cream alarm", AlarmType.DeleteOnReset);  // bind-ok: concrete method
            FhflField(typeof(IceCreamMaker), "mMakeIceCreamAlarmHandle").SetValue(m, h);
            sFhflControl = m.InUse && m.InUse && m.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
            m.SetObjectToReset();
            if (m.GetTimeLeft(h, TimeUnit.Minutes) > 0f) throw new McpException("setup: the reset left the timer");
            bool busy = m.InUse;
            sFhflText = "with its timer the maker stays busy " + sFhflControl + ", right after the reset " + busy;
        }

        // What Cancel in the window for the new flavor's name leaves: the order set the flag and the sound, it ends, there never was a timer.
        // The window itself is not opened: a test must not leave one on the screen.
        static void FhflIceCancel()
        {
            Sim s = FhflSims(1)[0];
            IceCreamMaker m = sFhflIce = FhflObject<IceCreamMaker>();
            InteractionDefinition def = (InteractionDefinition)FhflField(typeof(IceCreamMaker).GetNestedType("CreateNewFlavor", kFhflAll), "Singleton").GetValue(null);
            InteractionInstance run = def.CreateInstance(m, s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            if (run == null) throw new McpException("setup: EA makes no order for this maker");
            FhflField(typeof(IceCreamMaker), "mMakeIceCreamAlarmHandle").SetValue(m, AlarmHandle.kInvalidHandle);
            int[] c = FhflCounters();
            FhflWhileRunning(s, run, delegate
            {
                FhflField(typeof(IceCreamMaker), "mIceCreamBeingMade").SetValue(m, true);
                FhflAfterLoad();
                sFhflControl = m.InUse && m.InUse && c[117434] == sFhflBase[117434] && c[117435] == sFhflBase[117435];
            });
            run.Cleanup();
            sFhflText = "Cancel case: while the order runs the maker stays busy " + sFhflControl + ", right after it " + m.InUse;
        }

        static void FhflSlotSetup()
        {
            SlotMachine m = sFhflSlot = FhflObject<SlotMachine>();
            string[] flag = { "mIsHacked", "mIsSabotaged" }, handle = { "mHackAlarmHandle", "mSabotageAlarmHandle" }, end = { "HackedCallback", "SabotagedCallback" };
            for (int i = 0; i < 2; i++)
            {
                FhflField(typeof(SlotMachine), flag[i]).SetValue(m, true);
                MethodInfo cb = typeof(SlotMachine).GetMethod(end[i], kFhflAll);
                FhflField(typeof(SlotMachine), handle[i]).SetValue(m, m.AddAlarm(600f, TimeUnit.Minutes, (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), m, cb), "Hacked alarm", AlarmType.DeleteOnReset));  // bind-ok: concrete method
            }
            FhflAskSlot("HackMachine");
            FhflAskSlot("SabotageMachine");
            FhflAskSlot("PlaySlots");
            sFhflControl = (bool)FhflField(typeof(SlotMachine), "mIsHacked").GetValue(m) && (bool)FhflField(typeof(SlotMachine), "mIsSabotaged").GetValue(m);
            m.SetObjectToReset();
            sFhflText = "with its timers the machine stays hacked " + sFhflControl;
        }

        static void FhflPartySetup()
        {
            Sim host = null;
            foreach (Sim s in FhflSims(1)) host = s;
            Lot lot = host.LotHome ?? host.LotCurrent;
            HouseParty p = sFhflParty = new HouseParty(lot, host, new List<SimDescription>(), OutfitCategories.Everyday, SimClock.CurrentTime(), null);
            FieldInfo f = FhflField(typeof(HouseParty), "mOnHostDiedListener");
            EventListener l = f.GetValue(p) as EventListener;
            sFhflControl = l != null && EventTracker.ContainsListener(l);
            EventTracker.RemoveListener(l);  // EA's list starts empty at a load, the party keeps its saved listener
            if (EventTracker.ContainsListener(l)) throw new McpException("setup: the listener is still there");
            FhflAfterLoad();
            sFhflText = "the new party listens " + sFhflControl;
        }

        static object FhflSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "loaded");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FhflUndo();
                sFhflDoor = FhflAnyDoor();
                sFhflDoorPos = sFhflDoor.Position;
                sFhflDoor.IsUpgrading = true;
                r["line"] = "doorbellstuck before the save: door blocked " + sFhflDoor.IsUpgrading + "; verdict: BROKEN";
                return r;
            }
            Door found = null;
            foreach (Door d in Sims3.Gameplay.Queries.GetObjects<Door>()) if (d != null && (d.Position - sFhflDoorPos).LengthSqr() < 0.01f) found = d;
            if (op == "undo") { if (found != null) found.IsUpgrading = false; FhflUndo(); return r; }
            if (found == null) throw new McpException("setup: the door is not in the loaded world");
            int[] c = FhflCounters();
            r["line"] = "doorbellstuck after the load: door blocked " + found.IsUpgrading + ", fixed " + c[117432] + ", errors " + c[117433] + "; verdict: " + (!found.IsUpgrading && c[117432] > 0 ? "HEALED" : found.IsUpgrading ? "LOST" : "NOBUG");
            return r;
        }

        static void FhflUndo()
        {
            if (sFhflDoor != null && !sFhflDoor.HasBeenDestroyed) sFhflDoor.IsUpgrading = false;
            if (sFhflIce != null && !sFhflIce.HasBeenDestroyed)
            {
                FhflField(typeof(IceCreamMaker), "mIceCreamBeingMade").SetValue(sFhflIce, false);
                sFhflIce.IsChurning = false;
            }
            if (sFhflSlot != null && !sFhflSlot.HasBeenDestroyed)
                foreach (string f in new string[] { "mIsHacked", "mIsSabotaged" }) FhflField(typeof(SlotMachine), f).SetValue(sFhflSlot, false);
            if (sFhflParty != null) sFhflParty.Exit();
            if (sFhflMade != null && !sFhflMade.HasBeenDestroyed) sFhflMade.Destroy();
            sFhflDoor = null; sFhflIce = null; sFhflSlot = null; sFhflParty = null; sFhflMade = null; sFhflBase = null; sFhflText = ""; sFhflControl = false;
        }
    }
}
