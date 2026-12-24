using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12336, one agent step per switch: ops start, step, read, undo. "start" prepares the run, every "step" carries
    // it on until it has to wait (done = true at the end), "read" prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Every run also makes its controls, in which no counter may move: a control that goes wrong ends the run with "error"; an error that
    // begins with "setup:" says nothing about the fix. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSmallFinds4()
        {
            Dispatcher.Register("sleepflagreset_force", SfkfSleepFlag);
            Dispatcher.Register("massagetowel_force", SfkfMassageTowel);
            Dispatcher.Register("stylist7_force", SfkfStylist);
        }

        const BindingFlags kSfkfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SfkfCond();
        delegate bool SfkfWant(Sim s);
        delegate void SfkfBack();

        static IEnumerator<string> sSfkfRun;
        static string sSfkfSwitch, sSfkfState, sSfkfError, sSfkfWhat;
        static bool sSfkfDone, sSfkfBug, sSfkfGood;
        static int[] sSfkfBase;
        static int sSfkfWould, sSfkfFixed;
        static readonly List<SfkfBack> sSfkfBack = new List<SfkfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sSfkfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object SfkfSleepFlag(Args a)
        {
            RequireLive();
            return SfkfOp(a, "sleepflagreset");
        }

        static object SfkfMassageTowel(Args a)
        {
            RequireLive();
            return SfkfOp(a, "massagetowel");
        }

        static object SfkfStylist(Args a)
        {
            RequireLive();
            return SfkfOp(a, "stylist7");
        }

        static object SfkfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SfkfUndo(); return r; }
            if (op == "start")
            {
                SfkfUndo();
                sSfkfSwitch = sw;
                sSfkfRun = SfkfRunOf(sw).GetEnumerator();
                op = "step";
            }
            if (sSfkfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSfkfRun != null)
                {
                    try
                    {
                        if (sSfkfRun.MoveNext()) sSfkfState = sSfkfRun.Current;
                        else { sSfkfRun = null; sSfkfDone = true; sSfkfState = "done"; }
                    }
                    catch (Exception e) { sSfkfRun = null; sSfkfError = sSfkfState + ": " + e.Message; }
                }
                r["done"] = sSfkfDone; r["state"] = sSfkfState;
                if (sSfkfError != null) r["error"] = sSfkfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSfkfDone) throw new McpException(sw + "_force: the run is not finished: " + (sSfkfError ?? sSfkfState));
            string verdict = sSfkfBug && !sSfkfGood && sSfkfWould > 0 && sSfkfFixed == 0 ? "BROKEN" : sSfkfGood && !sSfkfBug && sSfkfFixed > 0 && sSfkfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSfkfWhat + "; controls ok; would " + sSfkfWould + ", fixed " + sSfkfFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SfkfRunOf(string sw)
        {
            switch (sw)
            {
                case "sleepflagreset": return SfkfSleepRun();
                case "massagetowel": return SfkfTowelRun();
                default: return SfkfStyleRun();
            }
        }

        static int SfkfUndo()
        {
            int n = sSfkfBack.Count;
            sSfkfRun = null; sSfkfSwitch = null; sSfkfState = null; sSfkfError = null; sSfkfWhat = null; sSfkfBase = null;
            sSfkfDone = sSfkfBug = sSfkfGood = false; sSfkfWould = sSfkfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSfkfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("small finds 4 undo: " + e.Message); }
            sSfkfBack.Clear();
            return n;
        }

        // ---- counters: would, fixed, errors ------------------------------------------------------------------------------

        static int[] SfkfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117479) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SfkfMark() { sSfkfBase = (int[])SfkfCounters().Clone(); }

        static int SfkfMoved(int which)
        {
            string sw = sSfkfSwitch;
            int slot = (sw == "sleepflagreset" ? 117471 : sw == "massagetowel" ? 117474 : 117477) + which;
            return SfkfCounters()[slot] - sSfkfBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SfkfTake()
        {
            sSfkfWould = SfkfMoved(0); sSfkfFixed = SfkfMoved(1);
            if (SfkfMoved(2) != 0) throw new McpException("errors counted: " + SfkfMoved(2));
        }

        static void SfkfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SfkfMoved(0) != 0 || SfkfMoved(1) != 0 || SfkfMoved(2) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SfkfRest(string what, int steps) { for (int i = 0; i < steps; i++) yield return what; }

        static object SfkfGet(object o, Type t, string f) { return t.GetField(f, kSfkfAll).GetValue(o); }

        static IEnumerable<string> SfkfUntil(string what, float minutes, SfkfCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static InteractionInstance SfkfOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SfkfPick(SfkfWant want)
        {
            if (sSfkfPicked.Count == 0) sSfkfBack.Add(delegate { sSfkfPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.SimDescription.IsVampire || s.Service != null || s.SimDescription.AssignedRole != null || want != null && !want(s)) continue;
                if (sSfkfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSfkfPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSfkfBack.Add(delegate
                {
                    if (me.HasBeenDestroyed) return;
                    me.InteractionQueue.CancelAllInteractions();
                    me.Autonomy.DecrementAutonomyDisabled();
                    me.SetPosition(was);
                });
                return me;
            }
            throw new McpException("no idle grown-up resident left");
        }

        // Puts a Sim about this far from a thing, on the same lot and out of doors.
        static void SfkfStand(Sim s, GameObject by, float dist)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(dist * Math.Cos(w)), 0f, (float)(dist * Math.Sin(w))), fwd = Vector3.UnitZ;
                p.y = World.GetTerrainHeight(p.x, p.z);
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd)) continue;
                float d = (p - by.Position).Length();
                if (d < dist * 0.6f || d > dist * 1.5f || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.GetRoomId(eRoomDefinition.LightBlocking) == 0) return;
            }
            throw new McpException("no free place " + dist + " m from the " + by.GetType().Name);
        }

        static void SfkfDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        static void SfkfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sSfkfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        static bool SfkfQueued(Sim s, InteractionInstance i) { return new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        // Puts a new thing on free ground near the Sim; undo takes it away.
        static GameObject SfkfPut(IGameObject made, Sim near)
        {
            GameObject o = made as GameObject;
            if (o == null || o is FailureObject) throw new McpException("setup: the game does not make this object (pack or Store content missing?)");
            sSfkfBack.Add(delegate { SfkfDestroy(o); });
            Vector3 p = near.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd)) throw new McpException("setup: no free place near the Sim");
            o.SetPosition(p);
            o.SetForward(fwd);
            o.AddToWorld();
            return o;
        }

        // ---- sleepflagreset

        static string SfkfHeal()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return (string)t.GetMethod("SmallFinds4Check", kSfkfAll).Invoke(null, new object[] { "heal" });
            }
            throw new McpException("ts3fixes not loaded");
        }

        static IEnumerable<string> SfkfSleepRun()
        {
            Sim s = SfkfPick(null);
            SfkfHeal();  // leftovers of this save, so that they don't count below
            SleepingBag bag = SfkfPut(GlobalFunctions.CreateObjectOutOfWorld("SleepingBagClassicRoll", ProductVersion.EP4), s) as SleepingBag;
            if (bag == null) throw new McpException("setup: this is not a sleeping bag");
            sSfkfBack.Add(delegate { if (!s.HasBeenDestroyed && s.IsSleeping) s.SetIsSleeping(false, false); });

            // control: a Sim who is awake is reset
            SfkfMark();
            s.SetObjectToReset();
            foreach (string w in SfkfRest("an awake Sim is reset", 3)) yield return w;
            SfkfControl("an awake Sim after a reset sleeps: " + s.IsSleeping, !s.IsSleeping);

            // control: he sleeps, a look at everybody as after a load leaves him asleep, and he is woken in EA's way
            s.Motives.SetValue(CommodityKind.Energy, -50f);
            SfkfMark();
            InteractionInstance nap = SfkfOrder(SleepingBag.Sleep.Singleton, bag, s);
            foreach (string w in SfkfUntil("the first sleep", 120f, delegate { return s.IsSleeping || !SfkfQueued(s, nap); })) yield return w;
            if (!s.IsSleeping) throw new McpException("setup: the order for the sleeping bag ended before the sleep");
            SfkfHeal();
            bool slept = s.IsSleeping;
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfkfUntil("he gets up", 60f, delegate { return s.InteractionQueue.Count == 0; })) yield return w;
            SfkfControl("a sleeper stays asleep at the look after a load: " + slept + ", woken in EA's way he still sleeps: " + s.IsSleeping, slept && !s.IsSleeping);

            // the case: reset in his sleep
            s.Motives.SetValue(CommodityKind.Energy, -50f);
            nap = SfkfOrder(SleepingBag.Sleep.Singleton, bag, s);
            foreach (string w in SfkfUntil("the second sleep", 120f, delegate { return s.IsSleeping || !SfkfQueued(s, nap); })) yield return w;
            if (!s.IsSleeping) throw new McpException("setup: the order for the sleeping bag ended before the second sleep");
            SfkfMark();
            s.SetObjectToReset();
            foreach (string w in SfkfUntil("the reset", 30f, delegate { return !SfkfQueued(s, nap); })) yield return w;
            foreach (string w in SfkfRest("after the reset", 2)) yield return w;
            bool afterReset = s.IsSleeping;

            // an old save: the flag is on, nothing runs; the look after a load
            s.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfkfUntil("he stands idle", 60f, delegate { return s.InteractionQueue.Count == 0 && s.Posture == s.Standing; })) yield return w;
            if (!s.IsSleeping) s.SetIsSleeping(true, false);
            SfkfHeal();
            bool afterLoad = s.IsSleeping;
            SfkfTake();
            sSfkfBug = afterReset && afterLoad;
            sSfkfGood = !afterReset && !afterLoad;
            sSfkfWhat = "counts as asleep: after a reset in a sleeping bag " + afterReset + ", standing idle with the old flag after the look at load " + afterLoad;
        }

        // ---- massagetowel

        static InteractionInstance SfkfMassage(MassageTable table, Sim masseur, Sim guest)
        {
            if (MassageTable.MassageInfos.Count == 0) throw new McpException("setup: EA's list of massages is empty");
            Type t = typeof(MassageTable).GetNestedType("GiveMassage", kSfkfAll);
            InteractionInstance give = ((InteractionDefinition)SfkfGet(null, t, "Singleton")).CreateInstance(table, masseur, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            t.GetField("mMassInfo", kSfkfAll).SetValue(give, MassageTable.MassageInfos[0]);  // deep tissue: never goes wrong
            t.GetField("mMassagee", kSfkfAll).SetValue(give, guest);
            if (!masseur.InteractionQueue.Add(give)) throw new McpException("setup: the queue refused the massage");
            return give;
        }

        // The guest's half of it, given to him directly: the masseur has nothing to do in it, so no walk of his can keep it from coming about.
        static InteractionInstance SfkfGuestOrder(MassageTable table, Sim masseur, Sim guest)
        {
            Type t = typeof(MassageTable).GetNestedType("GetMassage", kSfkfAll);
            InteractionInstance get = SfkfOrder((InteractionDefinition)SfkfGet(null, t, "Singleton"), table, guest);
            t.GetField("mMassInfo", kSfkfAll).SetValue(get, MassageTable.MassageInfos[0]);
            t.GetField("mMasseuse", kSfkfAll).SetValue(get, masseur);
            return get;
        }

        static OutfitCategories SfkfWears(Sim s) { return s.GetCurrentOutfitCategoryFromOutfitInGameObject(); }

        // What EA's order puts on: the towel of the Store content, or sleepwear where that outfit is missing.
        static bool SfkfUndressed(Sim s) { return SfkfWears(s) == OutfitCategories.SkinnyDippingTowel || SfkfWears(s) == OutfitCategories.Sleepwear; }

        static IEnumerable<string> SfkfDress(Sim s)
        {
            if (SfkfWears(s) != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
            foreach (string w in SfkfUntil("the guest is in everyday clothes", 30f, delegate { return SfkfWears(s) == OutfitCategories.Everyday; })) yield return w;
        }

        // The towel of EA's skinny dippers (Late Night brings it), for a machine without the Store's.
        static void SfkfTowel(Sim s)
        {
            if (SfkfWears(s) == OutfitCategories.SkinnyDippingTowel) return;
            SimDescription d = s.SimDescription;
            if (d.GetOutfitCount(OutfitCategories.SkinnyDippingTowel) == 0)
            {
                string name = OutfitUtils.GetGenderPrefix(d.Gender) + OutfitUtils.GetAgePrefix(d.Age, true) + "_towel";
                if (OutfitUtils.CreateOutfitForSim(d, ResourceKey.CreateOutfitKeyFromProductVersion(name, ProductVersion.EP3), OutfitCategories.SkinnyDippingTowel, OutfitCategories.Swimwear, true) == null)
                    throw new McpException("setup: no towel outfit " + name);
                sSfkfBack.Add(delegate
                {
                    if (!s.HasBeenDestroyed && SfkfWears(s) != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
                    d.RemoveOutfits(OutfitCategories.SkinnyDippingTowel, true);
                });
            }
            s.SwitchToOutfitWithoutSpin(OutfitCategories.SkinnyDippingTowel);
        }

        static int sSfkfWatch;         // the number of the watch that may still act; undo and the next watch end the older ones
        static string sSfkfWatched;    // null: still watching; "done", or what went wrong

        // SIMULATED: puts the towel on the guest as soon as EA's order runs on him, wherever he is, and then ends the order the way a masseur who
        // does not come ends it (an exit reason, EA's Run returns false), or resets the guest at the sync level he has at the table.
        static void SfkfWatch(Sim guest, InteractionInstance order, bool reset)
        {
            int me = ++sSfkfWatch;
            sSfkfWatched = null;
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try
                {
                    DateAndTime from = SimClock.CurrentTime();
                    while (me == sSfkfWatch && sSfkfWatched == null)
                    {
                        if (guest.CurrentInteraction == order)
                        {
                            SfkfTowel(guest);
                            if (guest.CurrentInteraction == order && SfkfWears(guest) == OutfitCategories.SkinnyDippingTowel)
                            {
                                if (reset) { guest.SynchronizationLevel = Sim.SyncLevel.Started; guest.SetObjectToReset(); }
                                else guest.AddExitReason(ExitReason.CanceledByScript);
                                sSfkfWatched = "done";
                                return;
                            }
                        }
                        else if (!SfkfQueued(guest, order)) { sSfkfWatched = "EA's order was over before the guest had the towel on"; return; }
                        if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > 60f) { sSfkfWatched = "EA's order never ran on the guest"; return; }
                        Simulator.Sleep(0u);
                    }
                }
                catch (Exception e) { sSfkfWatched = e.Message; }
            }));
        }

        static IEnumerable<string> SfkfTowelRun()
        {
            Sim masseur = SfkfPick(null), guest = SfkfPick(null);
            SfkfFunds(guest, 5000);
            if (MassageTable.MassageInfos.Count == 0) throw new McpException("setup: EA's list of massages is empty");
            MassageTable table = null;
            foreach (MassageTable t in Sims3.Gameplay.Queries.GetObjects<MassageTable>()) if (!t.InUse && !t.InInventory) table = t;
            bool real = table != null;
            // The table is Store content, and no pack holds it. EA's class then stands on the body of the base game's xylophone (its key in the
            // pack), which has the two routing slots both orders go to. The massage itself needs the Store's animations.
            if (!real) table = SfkfPut(GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x593UL, 0x319E4F1Du, 0u), typeof(MassageTable).FullName, null), masseur) as MassageTable;
            if (table == null) throw new McpException("setup: the game makes no object with the class MassageTable");
            sSfkfBack.Add(delegate { sSfkfWatch++; });
            sSfkfBack.Add(delegate { if (!guest.HasBeenDestroyed && SfkfUndressed(guest)) guest.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday); });

            // control: he wears the towel for another reason and is reset without a massage
            SfkfTowel(guest);
            foreach (string w in SfkfUntil("the guest is in a towel", 30f, delegate { return SfkfWears(guest) == OutfitCategories.SkinnyDippingTowel; })) yield return w;
            SfkfMark();
            guest.SetObjectToReset();
            foreach (string w in SfkfRest("a reset in a towel without a massage", 4)) yield return w;
            SfkfControl("after a reset without a massage he wears " + SfkfWears(guest), SfkfWears(guest) == OutfitCategories.SkinnyDippingTowel);
            foreach (string w in SfkfDress(guest)) yield return w;

            // control: the massage is cancelled while the guest is still on his way
            SfkfStand(guest, table, 8f);
            SfkfMark();
            InteractionInstance get = SfkfGuestOrder(table, masseur, guest);
            foreach (string w in SfkfUntil("the guest sets out", 60f, delegate { return guest.CurrentInteraction == get || !SfkfQueued(guest, get); })) yield return w;
            guest.InteractionQueue.CancelAllInteractions();
            foreach (string w in SfkfUntil("the early end", 60f, delegate { return guest.InteractionQueue.Count == 0; })) yield return w;
            if (SfkfWears(guest) != OutfitCategories.Everyday) throw new McpException("setup: he was at the table before the cancel");
            SfkfControl("cancelled on the way", true);

            if (real)  // control: a massage to its end, EA dresses the guest
            {
                SfkfStand(masseur, table, 3f); SfkfStand(guest, table, 8f);
                SfkfMark();
                InteractionInstance give = SfkfMassage(table, masseur, guest);
                foreach (string w in SfkfUntil("the whole massage", 400f, delegate { return !SfkfQueued(masseur, give) && guest.InteractionQueue.Count == 0; })) yield return w;
                SfkfControl("after a whole massage the guest wears " + SfkfWears(guest), SfkfWears(guest) == OutfitCategories.Everyday);
            }

            string[] after = new string[2];
            int undressed = 0;
            SfkfMark();
            for (int round = 0; round < 2; round++)
            {
                string name = round == 0 ? "the masseur gives up" : "the guest is reset";
                foreach (string w in SfkfDress(guest)) yield return w;
                SfkfStand(guest, table, 8f);
                SfkfWatch(guest, SfkfGuestOrder(table, masseur, guest), round == 1);
                foreach (string w in SfkfUntil(name, 100f, delegate { return sSfkfWatched != null; })) yield return w;
                if (sSfkfWatched != "done") throw new McpException("setup: " + name + ": " + sSfkfWatched);
                foreach (string w in SfkfRest(name, 2)) yield return w;
                foreach (string w in SfkfUntil(name + ", the order ends", 120f, delegate { return guest.InteractionQueue.Count == 0; })) yield return w;
                foreach (string w in SfkfRest(name, 4)) yield return w;  // clothes are loaded in the background
                after[round] = SfkfWears(guest).ToString();
                if (SfkfUndressed(guest)) undressed++;
                else if (SfkfWears(guest) != OutfitCategories.Everyday) throw new McpException("after " + name + " the guest wears " + after[round]);
            }
            SfkfTake();
            sSfkfBug = undressed == 2;
            sSfkfGood = undressed == 0;
            sSfkfWhat = "SIMULATED (towel put on by the test); the guest wears: when the masseur gives up " + after[0] + ", after a reset " + after[1] + "; " + (real ? "a real table, after a whole massage Everyday" : "EA's class on another object's body, no whole massage tried");
        }

        // ---- stylist7

        // How many of 400 makeovers by this stylist go wrong, by EA's own roll. Nobody is changed.
        static int SfkfFailures(Sim customer, Sim stylist, int level)
        {
            Skill skill = stylist.SkillManager.GetElement(SkillNames.Styling);
            skill.ForceSkillLevelUp(level);
            if (stylist.SkillManager.GetSkillLevel(SkillNames.Styling) != level) throw new McpException("setup: the styling skill is not " + level);
            int bad = 0;
            for (int i = 0; i < 400; i++) if (Styling.GetMakeoverOutcome(customer, stylist, false) != Styling.MakeoverOutcome.Success) bad++;
            return bad;
        }

        static IEnumerable<string> SfkfStyleRun()
        {
            Sim stylist = SfkfPick(delegate (Sim x) { return x.IsNPC && x.SkillManager.GetElement(SkillNames.Styling) == null; });
            Sim customer = SfkfPick(delegate (Sim x) { return x.IsNPC; });
            sSfkfBack.Add(delegate { if (!stylist.HasBeenDestroyed) stylist.SkillManager.RemoveElement(SkillNames.Styling); });
            stylist.SkillManager.AddElement(SkillNames.Styling);
            yield return "400 makeovers at skill 6";
            SfkfMark();
            int six = SfkfFailures(customer, stylist, 6);
            SfkfControl("skill 6: " + six + " of 400 go wrong", six > 0 && six < 140);
            Sim played = PlumbBob.SelectedActor;
            yield return "400 makeovers at skill 7";
            if (played != null)
            {
                SfkfMark();
                int own = SfkfFailures(played, stylist, 7);
                SfkfControl("skill 7, a played customer: " + own + " of 400 go wrong", own < 140);
            }
            SfkfMark();
            int seven = SfkfFailures(customer, stylist, 7);
            SfkfTake();
            sSfkfBug = seven == 400;
            sSfkfGood = seven > 0 && seven < 140;
            sSfkfWhat = "makeovers between two NPCs that go wrong, of 400: skill 6 " + six + ", skill 7 " + seven;
        }
    }
}
