using System;
using System.Collections;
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
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12320, one agent step per switch: ops start {what?}, step, read, undo. "start" prepares a run that takes
    // EA's own orders through the queue; every "step" carries it on until it has to wait (done = true at the end); "read" prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". Every run also makes its controls, in which no counter may
    // move: a control that goes wrong ends the run with "error". undo takes back money, skills, tuning, locks, objects and Sims.
    // Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForceSmallFinds()
        {
            Dispatcher.Register("moundtrout_force", delegate (Args a) { return SfdOp(a, "moundtrout"); });
            Dispatcher.Register("moundtwo_force", delegate (Args a) { return SfdOp(a, "moundtwo"); });
        }

        const BindingFlags kSfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SfdCond();
        delegate void SfdBack();

        static IEnumerator<string> sSfdRun;
        static string sSfdSwitch, sSfdState, sSfdError, sSfdWhat;
        static bool sSfdDone, sSfdBug, sSfdGood;
        static int[] sSfdBase;
        static int sSfdWould, sSfdFixed;
        static readonly List<SfdBack> sSfdBack = new List<SfdBack>();  // what undo has to take back, the newest first

        // would, fixed (pedestalwalk has two of them), errors (-1 = none)
        static int[] SfdSlots(string sw)
        {
            switch (sw)
            {
                case "callpetpass": return new int[] { 116876, 116877, -1, 116878 };
                case "tipexact": return new int[] { 116879, 116880, -1, -1 };
                case "moundtrout": return new int[] { 116883, 116884, -1, -1 };
                case "moundtwo": return new int[] { 116886, 116887, -1, -1 };
                default: return new int[] { 116889, 116890, 116892, 116891 };
            }
        }

        static object SfdOp(Args a, string sw)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = SfdUndo(); return r; }
            if (op == "start")
            {
                SfdUndo();
                sSfdSwitch = sw;
                sSfdRun = SfdRunOf(sw, a.Str("what", "")).GetEnumerator();
                op = "step";
            }
            if (sSfdSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sSfdRun != null)
                {
                    try
                    {
                        if (sSfdRun.MoveNext()) sSfdState = sSfdRun.Current;
                        else { sSfdRun = null; sSfdDone = true; sSfdState = "done"; }
                    }
                    catch (Exception e) { sSfdRun = null; sSfdError = sSfdState + ": " + e.Message; }
                }
                r["done"] = sSfdDone; r["state"] = sSfdState;
                if (sSfdError != null) r["error"] = sSfdError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sSfdDone) throw new McpException(sw + "_force: the run is not finished: " + (sSfdError ?? sSfdState));
            string verdict = sSfdBug && !sSfdGood && sSfdWould > 0 && sSfdFixed == 0 ? "BROKEN" : sSfdGood && !sSfdBug && sSfdFixed > 0 && sSfdWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sSfdWhat + "; controls ok; would " + sSfdWould + ", fixed " + sSfdFixed + "; verdict: " + verdict;
            return r;
        }

        static IEnumerable<string> SfdRunOf(string sw, string what)
        {
            switch (sw)
            {
                case "moundtrout": return SfdTrout();
                default: return SfdTwo();
            }
        }

        static int SfdUndo()
        {
            int n = sSfdBack.Count;
            sSfdRun = null; sSfdSwitch = null; sSfdState = null; sSfdError = null; sSfdWhat = null; sSfdBase = null;
            sSfdDone = sSfdBug = sSfdGood = false; sSfdWould = sSfdFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sSfdBack[i](); }
                catch (Exception e) { sAsyncLog.Add("small finds undo: " + e.Message); }
            sSfdBack.Clear();
            return n;
        }

        // ---- counters ----------------------------------------------------------------------------------------------------

        static int[] SfdCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116892) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void SfdMark() { sSfdBase = (int[])SfdCounters().Clone(); }

        static int SfdMoved(int which)
        {
            int slot = SfdSlots(sSfdSwitch)[which];
            return slot < 0 ? 0 : SfdCounters()[slot] - sSfdBase[slot];
        }

        // The end of the case under test: its counters, and no errors.
        static void SfdTake()
        {
            sSfdWould = SfdMoved(0); sSfdFixed = SfdMoved(1) + SfdMoved(2);
            if (SfdMoved(3) != 0) throw new McpException("errors counted: " + SfdMoved(3));
        }

        static void SfdControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            if (SfdMoved(0) != 0 || SfdMoved(1) != 0 || SfdMoved(2) != 0 || SfdMoved(3) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        // ---- waiting, orders, Sims, objects --------------------------------------------------------------------------------

        static IEnumerable<string> SfdUntil(string what, float minutes, SfdCond ready)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!ready())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) throw new McpException("not within " + minutes + " Sim minutes");
                yield return what;
            }
        }

        static Type SfdInner(Type outer, string name)
        {
            Type t = outer.GetNestedType(name, kSfdAll);
            if (t == null) throw new McpException("no " + outer.Name + "." + name);
            return t;
        }

        static object SfdGet(object o, Type t, string f) { return t.GetField(f, kSfdAll).GetValue(o); }

        // A value of EA's (tuning or field), put back by undo.
        static void SfdSet(object o, Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kSfdAll);
            if (fi == null) throw new McpException("no field " + t.Name + "." + f);
            object was = fi.GetValue(o);
            fi.SetValue(o, v);
            sSfdBack.Add(delegate { fi.SetValue(o, was); });
        }

        static InteractionInstance SfdOrder(InteractionDefinition def, GameObject target, Sim s)
        {
            InteractionInstance i = def.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new McpException("the queue refused EA's order");
            return i;
        }

        static InteractionDefinition SfdDef(Type order) { return (InteractionDefinition)SfdGet(null, order, "Singleton"); }

        static bool SfdQueued(Sim s, InteractionInstance i) { return s.InteractionQueue.IsRunning(i, true) || new List<InteractionInstance>(s.InteractionQueue.InteractionList).Contains(i); }

        static bool SfdUses(GameObject o, Sim s) { return new List<Sim>(o.ActorsUsingMe).Contains(s); }

        static readonly List<Sim> sSfdPicked = new List<Sim>();

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim SfdPick()
        {
            if (sSfdPicked.Count == 0) sSfdBack.Add(delegate { sSfdPicked.Clear(); });
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                if (sSfdPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                Sim me = s;
                Vector3 was = me.Position;
                sSfdPicked.Add(me);
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.IncrementAutonomyDisabled();
                sSfdBack.Add(delegate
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
        static void SfdStand(Sim s, GameObject by, float dist)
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

        static void SfdDestroy(GameObject o) { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }

        // An object by its key (the buy catalogue lists not all of them), out of doors on the home lot, else on the first lot with room.
        static GameObject SfdMake(string name, ulong instance, uint group)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(instance, 0x319E4F1D, group)) as GameObject;
            if (o == null) throw new McpException("the game makes no " + name + " (expansion pack not installed)");
            if (o.GetType().Name != name) { string made = o.GetType().Name; o.Destroy(); throw new McpException("the key made a " + made + ", not a " + name); }
            sSfdBack.Add(delegate { SfdDestroy(o); });
            List<Lot> lots = new List<Lot>();
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home != null) lots.Add(home);
            foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot) lots.Add(l);
            foreach (Lot l in lots)
                for (int i = 0; i < 5; i++)
                {
                    Vector3 mid = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                    Vector3 p = i == 4 ? mid : l.Corners[i] + (mid - l.Corners[i]) * 0.3f;  // our own number: well inside the lot
                    if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != l) continue;
                    o.SetPosition(p);
                    o.SetForward(fwd);
                    o.AddToWorld();
                    if (o.LotCurrent == l && o.GetRoomId(eRoomDefinition.LightBlocking) == 0) return o;
                    o.RemoveFromWorld();
                }
            throw new McpException("no lot has room for a " + name);
        }

        // ---- moundtrout ----------------------------------------------------------------------------------------------------

        static readonly List<string> sSfdClips = new List<string>();
        static bool sSfdWatch;

        // Idling, breathing and blinking come and go by chance: they say nothing about the order.
        static void SfdClip(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.Length == 0 || n.IndexOf("idle") >= 0 || n.IndexOf("breath") >= 0 || n.IndexOf("blink") >= 0 || n.IndexOf("overlay") >= 0 || n.IndexOf("look") >= 0) return;
            if (!sSfdClips.Contains(name)) sSfdClips.Add(name);
        }

        // Notes the animations of a Sim every tick from the end of the digging to the end of the order.
        static void SfdWatchClips(Sim s, ConspicuousMound.Dig dig)
        {
            sSfdClips.Clear();
            sSfdWatch = true;
            RunAsync("moundtrout_force clips", delegate
            {
                FieldInfo dug = typeof(ConspicuousMound.Dig).GetField("wasSuccess", kSfdAll);
                while (sSfdWatch && !s.HasBeenDestroyed)
                {
                    if ((bool)dug.GetValue(dig))
                        using (AnimationUtil.ActiveClips c = AnimationUtil.GetActiveClips(s.ObjectId))
                            for (uint i = 0; i < c.Count; i++) SfdClip(c[i].mName);
                    Simulator.Sleep(1);
                }
            });
        }

        static IEnumerable<string> SfdTrout()
        {
            Sim s = Util.ActiveSim();  // played: the game destroys what a Sim nobody plays puts into his pockets
            Type dig = typeof(ConspicuousMound.Dig);
            sSfdBack.Add(delegate { sSfdWatch = false; if (!s.HasBeenDestroyed) s.InteractionQueue.CancelAllInteractions(); });
            List<GameObject> had = new List<GameObject>(s.Inventory.FindAll<GameObject>(false));
            sSfdBack.Add(delegate { foreach (GameObject g in s.Inventory.FindAll<GameObject>(false)) if (!had.Contains(g) && (g is Sims3.Gameplay.Objects.Fishing.Fish || g is RockGemMetalBase)) { s.Inventory.TryToRemove(g); SfdDestroy(g); } });
            SfdSet(null, dig, "kDigFindChance", 1f);
            List<string> gemClips = null;
            // first the gem, which EA celebrates in both positions of the switch, then the trout
            for (int find = 2; find <= 4; find += 2)
            {
                float[] weights = new float[5];
                weights[find] = 1f;
                SfdSet(null, dig, "kDigObjectWeights", weights);
                GameObject mound = SfdMake("ConspicuousMound", 0x98DF82, 0xA0000000);
                s.InteractionQueue.CancelAllInteractions();
                foreach (string w in SfdUntil("the Sim gets free", 60f, delegate { return s.CurrentInteraction == null; })) yield return w;
                SfdStand(s, mound, 3f);
                int fish = s.Inventory.FindAll<Sims3.Gameplay.Objects.Fishing.Fish>(false).Count, gems = s.Inventory.FindAll<RockGemMetalBase>(false).Count;
                SfdMark();
                ConspicuousMound.Dig order = (ConspicuousMound.Dig)SfdOrder(ConspicuousMound.Dig.Singleton, mound, s);
                SfdWatchClips(s, order);
                foreach (string w in SfdUntil(find == 2 ? "digging up a gem" : "digging up a trout", 120f, delegate { return !SfdQueued(s, order); })) yield return w;
                sSfdWatch = false;
                if (!(bool)SfdGet(order, dig, "wasSuccess")) throw new McpException("the digging was not finished");
                yield return "after the digging";
                if (find == 2)
                {
                    gemClips = new List<string>(sSfdClips);
                    SfdControl("a gem is found", s.Inventory.FindAll<RockGemMetalBase>(false).Count == gems + 1 && gemClips.Count > 0);
                    continue;
                }
                SfdTake();
                bool got = s.Inventory.FindAll<Sims3.Gameplay.Objects.Fishing.Fish>(false).Count == fish + 1;
                List<string> missing = gemClips.FindAll(delegate (string x) { return !sSfdClips.Contains(x); });
                sSfdBug = got && missing.Count > 0;
                sSfdGood = got && missing.Count == 0;
                sSfdWhat = "rainbow trout found " + got + ", celebrated like the gem " + (missing.Count == 0) + " (animations missing: " + (missing.Count == 0 ? "none" : string.Join(" ", missing.ToArray())) + ")";
            }
        }

        // ---- moundtwo ------------------------------------------------------------------------------------------------------

        static IEnumerable<string> SfdTwo()
        {
            Type dig = typeof(ConspicuousMound.Dig);
            Sim first = SfdPick(), second = SfdPick();
            SfdSet(null, dig, "kDigFindChance", 0f);  // nothing to be found: only the digging counts here

            GameObject mound = SfdMake("ConspicuousMound", 0x98DF82, 0xA0000000);
            SfdStand(second, mound, 8f);
            SfdMark();
            InteractionInstance alone = SfdOrder(ConspicuousMound.Dig.Singleton, mound, second);
            bool dug = false;
            foreach (string w in SfdUntil("one Sim digs alone", 180f, delegate { dug |= SfdUses(mound, second); return !SfdQueued(second, alone); })) yield return w;
            SfdControl("one Sim alone digs the mound out", dug && (bool)SfdGet(alone, dig, "wasSuccess"));

            mound = SfdMake("ConspicuousMound", 0x98DF82, 0xA0000000);
            SfdStand(first, mound, 2f);
            SfdStand(second, mound, 12f);
            SfdMark();
            InteractionInstance a = SfdOrder(ConspicuousMound.Dig.Singleton, mound, first);
            foreach (string w in SfdUntil("the first Sim starts to dig", 60f, delegate { return SfdUses(mound, first); })) yield return w;
            InteractionInstance b = SfdOrder(ConspicuousMound.Dig.Singleton, mound, second);
            bool both = false, sent = false;
            foreach (string w in SfdUntil("the second Sim comes to the mound", 240f, delegate
            {
                if (SfdUses(mound, second)) both |= SfdUses(mound, first);
                if (!SfdQueued(second, b)) sent |= !both && SfdUses(mound, first);
                return !SfdQueued(first, a) && !SfdQueued(second, b);
            })) yield return w;
            SfdTake();
            bool finished = (bool)SfdGet(a, dig, "wasSuccess"), too = (bool)SfdGet(b, dig, "wasSuccess");
            sSfdBug = both;
            sSfdGood = finished && !both && !too;
            sSfdWhat = "the second Sim dug at the same mound " + both + ", his order ended while the first one dug " + sent + ", the first one dug it out " + finished + ", the second one too " + too;
        }
    }
}
