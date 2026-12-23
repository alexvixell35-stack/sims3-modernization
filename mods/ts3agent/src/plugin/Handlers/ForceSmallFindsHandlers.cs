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
            Dispatcher.Register("tipexact_force", delegate (Args a) { return SfdOp(a, "tipexact"); });
            Dispatcher.Register("callpetpass_force", delegate (Args a) { return SfdOp(a, "callpetpass"); });
            Dispatcher.Register("pedestalwalk_force", delegate (Args a) { return SfdOp(a, "pedestalwalk"); });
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
                case "tipexact": return SfdTip(what == "mural");
                case "callpetpass": return SfdPet();
                case "pedestalwalk": return SfdBot(what);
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

        // ---- tipexact ------------------------------------------------------------------------------------------------------

        static void SfdFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sSfdBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        // A grown-up's skill for the test; undo takes it away again, or leaves the level it had to reach.
        static T SfdSkill<T>(Sim s, SkillNames name) where T : Skill
        {
            bool had = s.SkillManager.HasElement(name);
            T skill = (had ? s.SkillManager.GetElement(name) : s.SkillManager.AddElement(name)) as T;
            if (skill == null) throw new McpException("no skill " + name);
            if (!had) sSfdBack.Add(delegate { if (!s.HasBeenDestroyed) s.SkillManager.RemoveElement(name); });
            return skill;
        }

        static IEnumerable<string> SfdTip(bool mural)
        {
            Sim taker = SfdPick(), giver = SfdPick();
            Type place = mural ? typeof(Sims3.Gameplay.Objects.HobbiesSkills.GraffitiSurface) : typeof(Sims3.Gameplay.Objects.HobbiesSkills.PoolTable);
            Type tipType = SfdInner(place, "Tip"), work = SfdInner(place, mural ? "Start" : "PerformForTips");
            GameObject at;
            StreetArtSkill art = null;
            InteractionDefinition tipDef;
            int tip = 10;
            if (mural)
            {
                art = SfdSkill<StreetArtSkill>(taker, SkillNames.StreetArt);
                if (art.SkillLevel > 4) throw new McpException("the painter knows too much street art for a tip of 10");
                art.ForceSkillLevelUp(4);
                at = SfdMake("GraffitiSurfacePlaceableSize1x1", 0x98DC6F, 0x88000000);
                tipDef = SfdDef(tipType);
            }
            else
            {
                PoolSkill pool = SfdSkill<PoolSkill>(taker, SkillNames.Pool);
                Dictionary<string, float> tricks = (Dictionary<string, float>)SfdGet(pool, typeof(PoolSkill), "mTrickProgress"), had = new Dictionary<string, float>(tricks);
                sSfdBack.Add(delegate { tricks.Clear(); foreach (KeyValuePair<string, float> t in had) tricks[t.Key] = t.Value; });
                foreach (Sims3.Gameplay.Objects.HobbiesSkills.PoolTable.TrickShot t in Sims3.Gameplay.Objects.HobbiesSkills.PoolTable.TrickShot.AllTricks) tricks[t.TrickState] = 1f;
                SfdSet(null, place, "kPerformForTipsTime", 600f);  // the show must last for three tips
                at = SfdMake("PoolTable", 0x98D15E, 0x58000000);
                tipDef = (InteractionDefinition)SfdInner(tipType, "Definition").GetConstructor(new Type[] { typeof(string), typeof(float) }).Invoke(new object[] { "Gameplay/Objects/HobbiesSkills/PoolTable/Tip:TipAmount", (float)tip });
            }
            SfdStand(taker, at, 3f);
            SfdStand(giver, at, 6f);
            SfdFunds(taker, 5000);
            SfdFunds(giver, 5000);
            InteractionInstance show = SfdOrder(SfdDef(work), at, taker);
            foreach (string w in SfdUntil(mural ? "the painter starts" : "the player starts his show", 90f, delegate
            {
                if (!SfdQueued(taker, show)) throw new McpException("EA's order to earn tips ended early");
                return SfdGet(at, place, "mTipJar") != null && SfdUses(at, taker) && SfdGet(at, place, mural ? "mPainter" : "mCurrentShooter") == taker;
            })) yield return w;
            // more than the tip, twice the tip, and exactly the tip; the case under test comes last
            int[] before = { tip + 1, tip * 2, tip };
            foreach (int money in before)
            {
                giver.Household.SetFamilyFunds(money);
                int takerHad = taker.FamilyFunds, earned = art == null ? 0 : (int)SfdGet(art, typeof(StreetArtSkill), "mMoneyFromStreetArt");
                SfdMark();
                InteractionInstance order = SfdOrder(tipDef, at, giver);
                foreach (string w in SfdUntil("a tip of " + tip + " from a family with " + money, 90f, delegate { return !SfdQueued(giver, order); })) yield return w;
                if (!SfdQueued(taker, show)) throw new McpException("the show ended before the tip");
                int left = giver.FamilyFunds, got = taker.FamilyFunds - takerHad, skill = art == null ? tip : (int)SfdGet(art, typeof(StreetArtSkill), "mMoneyFromStreetArt") - earned;
                if (money != tip) { SfdControl("a tip from a family with " + money + " (left " + left + ", received " + got + ")", left == money - tip && got >= tip && skill >= tip); continue; }
                SfdTake();
                // others may tip in the meantime, so the other family may get more than this tip
                sSfdBug = left == tip;
                sSfdGood = left == 0 && got >= tip && skill >= tip;
                sSfdWhat = (mural ? "mural" : "pool table") + ": a tip of " + tip + " from a family with " + money + ": left " + left + ", the other family received " + got + (mural ? ", counted by the skill " + skill : "");
            }
        }

        // ---- callpetpass ---------------------------------------------------------------------------------------------------

        // Every door between outside and inside on this lot is locked for everybody; undo puts EA's locks back.
        static List<CommonDoor> SfdLock(Lot lot)
        {
            List<CommonDoor> outer = new List<CommonDoor>();
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                int[] rooms = d.GetRoomConnections(eRoomDefinition.LightBlocking);
                if ((rooms[0] == 0) == (rooms[1] == 0)) continue;
                CommonDoor door = d;
                CommonDoor.tLock was = door.LockType;
                SimDescription owner = door.LockOwner;
                int oneWay = door.OneWayRoomDestinationId;
                door.SetLockType(CommonDoor.tLock.Nobody);
                sSfdBack.Add(delegate { if (!door.HasBeenDestroyed) door.SetLockTypeAndOwner(was, owner, oneWay); });
                outer.Add(door);
            }
            if (outer.Count == 0) throw new McpException("the home has no door between inside and outside");
            return outer;
        }

        // EA's order "call the pet in" of the player's Sim at this door.
        static void SfdCall(Sim caller, CommonDoor door, Sim pet)
        {
            InteractionDefinition def = (InteractionDefinition)SfdInner(SfdInner(typeof(CommonDoor), "PetGoToSideOfDoor"), "Definition").GetConstructor(new Type[] { typeof(ObjectGuid), typeof(bool) }).Invoke(new object[] { pet.ObjectId, false });
            InteractionInstance call = def.CreateInstance(door, caller, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (call == null || !call.RunInteraction()) throw new McpException("EA's order to call the pet in was refused");
        }

        static List<InteractionInstance> SfdCalls(Sim pet)
        {
            Type order = SfdInner(typeof(CommonDoor), "GoToSideOfDoor");
            List<InteractionInstance> l = new List<InteractionInstance>();
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList) if (i.GetType() == order) l.Add(i);
            return l;
        }

        static IEnumerable<string> SfdPet()
        {
            Sim caller = Util.ActiveSim();
            Lot home = caller.LotHome;
            if (home == null) throw new McpException("the player's Sim has no home lot");
            CommonDoor door = SfdLock(home)[0];
            if (!caller.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Cat)) throw new McpException("no room for a test cat in the played family");
            Household family = caller.Household;
            Sim pet = Sim.MakePet(door.Position, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (pet == null) throw new McpException("the game made no cat (Pets is not installed)");
            SimDescription about = pet.SimDescription;
            sSfdBack.Add(delegate { if (about.Household != null) about.Household.Remove(about); if (!pet.HasBeenDestroyed) pet.Destroy(); about.Dispose(); });
            if (pet.Household != family) throw new McpException("the test cat is not in the played family");
            pet.Autonomy.IncrementAutonomyDisabled();
            // one call; two calls and a reset of the cat on its way; two calls and the waiting one cancelled, the case under test
            for (int part = 0; part < 3; part++)
            {
                pet.InteractionQueue.CancelAllInteractions();
                foreach (string w in SfdUntil("the cat gets free", 60f, delegate { return pet.CurrentInteraction == null; })) yield return w;
                SfdStand(pet, door, 15f);
                pet.FlagSet(Sim.SimFlags.IgnoreDoorLocks, false);
                Vector3 from = pet.Position;
                SfdMark();
                SfdCall(caller, door, pet);
                if (part > 0) SfdCall(caller, door, pet);
                foreach (string w in SfdUntil("the cat sets off", 60f, delegate { return SfdCalls(pet).Count == (part > 0 ? 2 : 1) && (pet.Position - from).Length() > 1.5f; })) yield return w;
                bool set = pet.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks);
                if (!set) throw new McpException("EA's order gave the cat no pass");
                if (part == 1) pet.SetObjectToReset();
                if (part == 2)
                {
                    InteractionInstance second = SfdCalls(pet)[1];
                    if (pet.InteractionQueue.IsRunning(second, true) || !pet.InteractionQueue.CancelInteraction(second.Id)) throw new McpException("the waiting order could not be cancelled");
                }
                yield return "a moment later";
                bool kept = pet.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks), walking = SfdCalls(pet).Count > 0;
                foreach (string w in SfdUntil("the cat's way to the house", 180f, delegate { return SfdCalls(pet).Count == 0; })) yield return w;
                yield return "after the order";
                bool inside = pet.GetRoomId(eRoomDefinition.LightBlocking) != 0, after = pet.FlagIsSet(Sim.SimFlags.IgnoreDoorLocks);
                if (part == 0) { SfdControl("one call: inside " + inside + ", pass afterwards " + after, inside && !after); continue; }
                if (part == 1) { if (after) throw new McpException("control failed: the cat keeps the pass after a reset"); continue; }
                if (!walking) throw new McpException("the cat's order was over before it could be looked at");
                SfdTake();
                sSfdBug = !kept && !inside;
                sSfdGood = kept && inside && !after;
                sSfdWhat = "cat called in twice, the waiting call cancelled: pass kept on the way " + kept + ", cat inside " + inside + ", pass afterwards " + after + "; reset on the way: pass gone True";
            }
        }

        // ---- pedestalwalk --------------------------------------------------------------------------------------------------

        static int sSfdAsked;

        // Is a question with two answers on screen? Then this answer is clicked, once per question.
        static bool SfdAnswer(bool yes, WindowBase last, out WindowBase shown)
        {
            OwnDialogs(true);  // the harness leaves the dialogs to this run
            shown = UIManager.GetModalWindow();
            if (shown == null || shown == last) return false;
            string want = Localization.LocalizeString("Ui/Caption/Global:" + (yes ? "Yes" : "No"));
            foreach (KeyValuePair<WindowBase, object> kv in DialogButtons(shown))
            {
                if (kv.Key.Caption != want) continue;
                WindowBase btn = kv.Key;
                object glue = kv.Value;
                MethodInfo invoke = glue.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) });
                UIButtonClickEventArgs args = new UIButtonClickEventArgs();
                args.Init(kButtonClick, btn, btn, (int)btn.ID, 0, 0, 0f, 0f, 0f, 0f, false, null);
                RunAsync("pedestalwalk_force answer", delegate { invoke.Invoke(glue, new object[] { btn, args }); });
                sSfdAsked++;
                return true;
            }
            shown = last;  // another dialog, or its buttons are not there yet
            return false;
        }

        static void SfdNoMembers(Household h, List<SimDescription> l)
        {
            foreach (SimDescription d in l) { if (d.Household == h) h.Remove(d); d.Dispose(); }
            l.Clear();
        }

        static IEnumerable<string> SfdBot(string what)
        {
            bool used = what == "used", full = what == "full";
            if (!used && !full && what != "money") throw new McpException("what: used|full|money");
            Type shop = typeof(Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal);
            Sim buyer = SfdPick();
            Household h = buyer.Household;
            if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("the buyer's family is full already");
            GameObject at = SfdMake("ServoBotPedestal", 0x98DF7B, 0xA0000000);
            Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal pedestal = (Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal)at;
            ((SfdBack)Delegate.CreateDelegate(typeof(SfdBack), pedestal, shop.GetMethod("CreateMannequinRandomly", kSfdAll)))();  // bind-ok: EA's concrete method; a bot to sell, as after the purchase of the pedestal
            if (pedestal.Mannequin == null) throw new McpException("the pedestal shows no bot");
            int price = pedestal.ObjectCost;
            SfdFunds(buyer, price + 5000);
            InteractionDefinition buy = Sims3.Gameplay.Objects.Miscellaneous.Shopping.ServoBotPedestal.PurchaseBot.Singleton;
            sSfdBack.Add(delegate { OwnDialogs(false); });
            WindowBase last = null;
            sSfdAsked = 0;

            // one buyer with room and money, who says yes
            List<SimDescription> family = new List<SimDescription>(h.AllSimDescriptions);
            sSfdBack.Add(delegate
            {
                foreach (SimDescription d in new List<SimDescription>(h.AllSimDescriptions))
                {
                    if (family.Contains(d)) continue;
                    Sim bot = d.CreatedSim;
                    h.Remove(d);
                    if (bot != null && !bot.HasBeenDestroyed) bot.Destroy();
                    d.Dispose();
                }
            });
            SfdStand(buyer, at, 5f);
            SfdMark();
            InteractionInstance order = SfdOrder(buy, at, buyer);
            foreach (string w in SfdUntil("one Sim buys a bot", 240f, delegate { WindowBase s; if (SfdAnswer(true, last, out s)) last = s; else if (s == null) last = null; return !SfdQueued(buyer, order); })) yield return w;
            int bots = h.AllSimDescriptions.Count - family.Count;
            SfdControl("one buyer: asked " + sSfdAsked + ", bots " + bots + ", paid " + (price + 5000 - h.FamilyFunds) + " of " + price, sSfdAsked == 1 && bots == 1 && h.FamilyFunds == 5000);

            // the case under test; he says no when he is asked, so nothing is bought
            if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) throw new McpException("no room for a second bot: the case would not be the one under test");
            price = pedestal.ObjectCost;
            h.SetFamilyFunds(price + 5000);
            int members = h.AllSimDescriptions.Count;
            Sim first = null;
            InteractionInstance looking = null;
            if (used)
            {
                first = SfdPick();
                Type inspect = SfdInner(shop, "Inspect");
                SfdSet(null, inspect, "kTimeToSpendViewingSingleObject", 90f);  // he must still be there when the buyer comes
                SfdStand(buyer, at, 10f);
                SfdStand(first, at, 3f);
                looking = SfdOrder(SfdDef(inspect), at, first);
                foreach (string w in SfdUntil("the first Sim looks at the pedestal", 60f, delegate { return SfdUses(at, first); })) yield return w;
                // both orders lead to the same place: a step aside, so that the walk of the second one can end
                Vector3 side = Vector3.CrossProduct(first.ForwardVector, Vector3.UnitY);
                first.SetPosition(first.Position + side * 1.2f);
            }
            else SfdStand(buyer, at, 10f);
            sSfdAsked = 0;
            SfdMark();
            Vector3 from = buyer.Position;
            order = SfdOrder(buy, at, buyer);
            foreach (string w in SfdUntil("the buyer sets off", 60f, delegate { return (buyer.Position - from).Length() > 1f; })) yield return w;
            List<SimDescription> added = new List<SimDescription>();
            sSfdBack.Add(delegate { SfdNoMembers(h, added); });
            if (full)
                while (h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human))
                {
                    if (added.Count == 8) throw new McpException("the family does not get full");
                    SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, GameUtils.GetCurrentWorld(), 4294967295u);
                    added.Add(d);
                    h.Add(d);
                }
            else if (!used) h.SetFamilyFunds(price - 1);
            if (sSfdAsked > 0 || UIManager.GetModalWindow() != null) throw new McpException("the walk was over before the change");
            members = h.AllSimDescriptions.Count;
            int money = h.FamilyFunds;
            bool still = false;
            foreach (string w in SfdUntil("the buyer walks to the pedestal", 120f, delegate
            {
                WindowBase s;
                if (SfdAnswer(false, last, out s)) last = s; else if (s == null) last = null;
                bool there = SfdQueued(buyer, order);
                if (there || sSfdAsked > 0) still |= used && SfdUses(at, first);
                return !there;
            })) yield return w;
            bool firstThere = used && SfdUses(at, first) && SfdQueued(first, looking);
            SfdTake();
            bool same = h.AllSimDescriptions.Count == members && h.FamilyFunds == money;
            sSfdBug = sSfdAsked > 0;
            sSfdGood = sSfdAsked == 0 && same && (!used || firstThere);
            // The game has no way to ask for the look of an object. EA's clean-up of every ended buy order sets the look of a free pedestal.
            sSfdWhat = (used ? "pedestal in use" : full ? "family full during the walk" : "money gone during the walk") + ": the buyer was asked " + (sSfdAsked > 0) + ", members and money unchanged " + same
                + (used ? ", the first Sim still there " + firstThere + " (seen during the walk " + still + "), pedestal keeps its look of being in use " + (firstThere ? "False: EA's clean-up of the refused order sets the look of a free one" : "not tested") : "");
        }
    }
}
