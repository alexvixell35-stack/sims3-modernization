using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using GameObject = Sims3.Gameplay.Abstracts.GameObject;

namespace Ts3Agent
{
    // Forced repros for docs/12378, one line "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". "setup:" errors say nothing about the fix.
    // mealguest_force op start, wait, op stop, wait, op read. cakedummy_force op start, wait, op reset, wait, op read. cinemafilm_force op run.
    // cakedummy_save op plant leaves a stand-in as an old save has it and a visible cake (control), op planted counts them before the save, op check counts them after a load. op undo clears up.
    public static partial class Handlers
    {
        static void RegisterForceMealGuest()
        {
            Dispatcher.Register("mealguest_force", MgfMeal);
            Dispatcher.Register("cakedummy_force", MgfCake);
            Dispatcher.Register("cinemafilm_force", MgfFilm);
            Dispatcher.Register("cakedummy_save", MgfSave);
        }

        const BindingFlags kMgfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<IGameObject> sMgfMade = new List<IGameObject>();
        static readonly List<InteractionInstance> sMgfHosts = new List<InteractionInstance>(), sMgfOrders = new List<InteractionInstance>();
        static readonly List<Sim> sMgfGuests = new List<Sim>();
        static Sim sMgfSim; static Cake sMgfCake; static string sMgfSeen = ""; static bool sMgfOther, sMgfWalks; static int sMgfW, sMgfF, sMgfE;
        delegate bool MgfBool();
        delegate void MgfVoid();

        static int MgfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static string MgfHead(string sw) { return sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): "; }
        static object MgfLine(string s) { Dictionary<string, object> r = Util.Obj(); r["line"] = s; return r; }
        static void MgfMark(int slot) { sMgfW = MgfCount(slot); sMgfF = MgfCount(slot + 1); sMgfE = MgfCount(slot + 2); }
        static string MgfEnd(int slot, bool broken, bool healed)
        {
            int w = MgfCount(slot) - sMgfW, f = MgfCount(slot + 1) - sMgfF, e = MgfCount(slot + 2) - sMgfE;
            return "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + (broken && w > 0 && f == 0 && e == 0 ? "BROKEN" : healed && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG");
        }
        static MethodInfo MgfMethod(Type t, string n)
        {
            for (; t != null; t = t.BaseType) { MethodInfo m = t.GetMethod(n, kMgfAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null); if (m != null) return m; }
            throw new McpException("setup: no method " + n);
        }
        static Delegate MgfBind(Type d, object o, string n) { return Delegate.CreateDelegate(d, o, MgfMethod(o.GetType(), n)); } // bind-ok: a delegate on EA's step

        static object MgfUndo()
        {
            foreach (InteractionInstance h in sMgfHosts) try { ((MgfVoid)MgfBind(typeof(MgfVoid), h, "Cleanup"))(); } catch (Exception e) { sAsyncLog.Add("mealguest undo: " + e.Message); }
            for (int i = 0; i < sMgfOrders.Count; i++) if (!sMgfGuests[i].HasBeenDestroyed) sMgfGuests[i].InteractionQueue.CancelInteraction(sMgfOrders[i].Id, ExitReason.CanceledByScript);
            foreach (IGameObject o in sMgfMade) try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (Exception e) { sAsyncLog.Add("mealguest undo: " + e.Message); }
            TstgBack();
            sMgfHosts.Clear(); sMgfOrders.Clear(); sMgfGuests.Clear(); sMgfMade.Clear(); sMgfSim = null; sMgfCake = null;
            return MgfLine("undone");
        }

        // Sims for the guests: nobody of the played household but the ones who have to be, awake, free, far enough to be on the way for a while.
        static List<Sim> MgfPeople(int n, GameObject far)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s == Sim.ActiveActor || !s.IsHuman || s.SimDescription.ChildOrBelow || s.SimDescription.IsPregnant || s.Service != null || s.IsSleeping || s.Household == null || s.Household.IsSpecialHousehold || !s.InWorld || s.Posture == null || !(s.Posture is Sim.StandingPosture)) continue;
                if ((s.Position - far.Position).Length() < 60f || MgfOrderOf(s, "EatInRestaurantWith") != null) continue;  // an order of the round before may still be ending
                r.Add(s);
            }
            if (r.Count < n) throw new McpException("setup: only " + r.Count + " of " + n + " free Sims far from the building");
            r.Sort(delegate(Sim a, Sim b) { return (b.Position - far.Position).Length().CompareTo((a.Position - far.Position).Length()); });  // the farthest first
            r.RemoveRange(n, r.Count - n);
            return r;
        }

        static InteractionInstance MgfOrderOf(Sim s, string type)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.GetType().Name == type) return i;
            return null;
        }

        static float MgfMeters(int i) { return (sMgfGuests[i].Position - sMgfOrders[i].Target.Position).Length(); }
        static string MgfDoes(int i)
        {
            Sim s = sMgfGuests[i]; InteractionInstance o = sMgfOrders[i];
            if (s.HasBeenDestroyed) return "is gone from the world";
            return (s.InteractionQueue.HasInteraction(o) ? s.InteractionQueue.GetHeadInteraction() == o ? "order first in the queue" : "order waits in the queue" : "order gone") + (o.StandardEntryCalled ? ", was inside" : ", never inside")
                + ", " + (int)MgfMeters(i) + " m away, now " + (s.CurrentInteraction == null ? "nothing" : s.CurrentInteraction.GetType().Name) + ", exit reason " + s.ExitReason;
        }

        // ---- mealguestcancel: EA's own step at the door for two meals with one guest each. The first host is then called off, the second goes on eating.

        static object MgfMeal(Args a)
        {
            RequireLive();
            string op = a.Str("op", "start");
            if (op == "undo") return MgfUndo();
            if (op == "start")
            {
                MgfUndo();
                Restaurant r = null; foreach (Restaurant x in Sims3.Gameplay.Queries.GetObjects<Restaurant>()) { r = x; break; }
                if (r == null) throw new McpException("setup: no restaurant in this town");
                List<Sim> people = MgfPeople(2, r);
                MgfMark(118861);
                foreach (Sim g in people)
                {
                    TstgHold(g, false);  // or an idea of his own ends the order
                    EatHere h = (EatHere)new EatHere.Definition(Restaurant.EatType.WithOthers, "repro", new string[0], 0, r).CreateInstance(r, Sim.ActiveActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    h.AddFollower(g); sMgfHosts.Add(h);
                    ((MgfBool)MgfBind(typeof(MgfBool), h, "BeforeEnteringRabbitHole"))();
                    InteractionInstance o = MgfOrderOf(g, "EatInRestaurantWith");
                    if (o == null) throw new McpException("setup: the guest got no order");
                    sMgfGuests.Add(g); sMgfOrders.Add(o);
                }
                return MgfLine("mealguestcancel started: a guest's order can be called off " + sMgfOrders[0].CancellableByPlayer);
            }
            if (sMgfOrders.Count != 2) throw new McpException("setup: op start first");
            if (op == "stop")
            {
                // Out of the player's sight a trip takes no time. Whoever has done his way to the door is past EA's last look at the call-off: he steps
                // in and comes out again, with the fix too. Inside already or within 30 m (our number): two others are asked, and the host is called off at once.
                if (sMgfOrders[0].StandardEntryCalled || sMgfOrders[1].StandardEntryCalled || MgfMeters(0) < 30f) { Dictionary<string, object> again = Util.Obj(); again["op"] = "start"; MgfMeal(new Args(again)); }
                for (int i = 0; i < 2; i++)
                {
                    if (sMgfOrders[i].StandardEntryCalled) throw new McpException("setup: guest " + i + " is inside already, " + (int)(sMgfGuests[i].Position - sMgfHosts[i].Target.Position).Length() + " m from the restaurant");
                    if (!sMgfGuests[i].InteractionQueue.HasInteraction(sMgfOrders[i])) throw new McpException("setup: guest " + i + " has lost his order");
                }
                bool open = sMgfOrders[1].CancellableByPlayer;
                ((MgfVoid)MgfBind(typeof(MgfVoid), sMgfHosts[1], "DisallowCancel"))();  // EA's alarm at 75 %
                if (sMgfOrders[1].CancellableByPlayer) throw new McpException("control failed: EA's lock leaves the order open");
                sMgfSeen = "can be called off " + open + ", after EA's lock False";
                sMgfSeen += "; when the host was called off: " + MgfDoes(0);
                bool cut = sMgfGuests[1].HasExitReason(ExitReason.CanceledByScript);
                InteractionInstance first = sMgfHosts[0]; sMgfHosts.RemoveAt(0);
                ((MgfVoid)MgfBind(typeof(MgfVoid), first, "Cleanup"))();
                // asked in the same moment: later his walk can end for reasons of its own
                sMgfOther = sMgfGuests[1].InteractionQueue.HasInteraction(sMgfOrders[1]) && (cut || !sMgfGuests[1].HasExitReason(ExitReason.CanceledByScript));
                // called off = out of the queue, or told to stop: a trip that runs already (a car) goes on for some seconds before it ends
                sMgfWalks = sMgfGuests[0].InteractionQueue.HasInteraction(sMgfOrders[0]) && !sMgfGuests[0].HasExitReason(ExitReason.CanceledByScript);
                if (!sMgfOther) throw new McpException("control failed: the guest whose host still eats was called off too");
                return MgfLine("mealguestcancel: the first host is called off");
            }
            // on: the order must be over, and he must never have been inside; the repro asks until it is over. off: he is on his way in, or was inside.
            bool on = ModOn("mealguestcancel") == true, over = sMgfGuests[0].HasBeenDestroyed || !sMgfGuests[0].InteractionQueue.HasInteraction(sMgfOrders[0]);
            bool walks = sMgfOrders[0].StandardEntryCalled || (on ? !over : sMgfWalks), was = sMgfSeen.IndexOf("off True") > 0;
            Dictionary<string, object> res = Util.Obj();
            res["done"] = !on || over;
            res["line"] = MgfHead("mealguestcancel") + sMgfSeen + "; host called off, guest outside still goes in " + walks + " (" + MgfDoes(0) + "), the other guest kept his order " + sMgfOther + " (" + MgfDoes(1) + "); control " + (sMgfOther ? "ok" : "failed")
                + MgfEnd(118861, sMgfOther && !was && walks, sMgfOther && was && !walks);
            return res;
        }

        // ---- cakedummy

        static Cake MgfNewCake(Vector3 at)
        {
            Cake c = GlobalFunctions.CreateObjectOutOfWorld("FoodBirthdayCake", null, null) as Cake;
            if (c == null) throw new McpException("setup: no birthday cake in this game");
            c.SetPosition(at); sMgfMade.Add(c);
            return c;
        }
        static int MgfCakes(Vector3 at) { int n = 0; foreach (Cake c in Sims3.Gameplay.Queries.GetObjects<Cake>()) if (!c.HasBeenDestroyed && !c.InInventory && (c.Position - at).Length() < 0.1f) n++; return n; }
        // The save test asks the fix's own test for EA's stand-in (marks, not the place: it is out of the world), and looks for the visible cake near its place.
        static int MgfStandIns(Cake only)
        {
            MethodInfo m = null;
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies()) { Type t = x.GetType("Ts3Fixes.Fixes"); if (t != null) m = t.GetMethod("CdmStandIn", kMgfAll); if (m != null) break; }
            if (m == null) throw new McpException("setup: ts3fixes is not there");
            int n = 0; foreach (Cake c in Sims3.Gameplay.Queries.GetObjects<Cake>()) if ((only == null || c == only) && (bool)m.Invoke(null, new object[] { c })) n++;
            return n;
        }
        static int MgfVisible(Vector3 at) { int n = 0; foreach (Cake c in Sims3.Gameplay.Queries.GetObjects<Cake>()) if (!c.HasBeenDestroyed && c.InWorld && !c.InInventory && (c.Position - at).Length() < 3f && !c.IsHiddenForDarkLot) n++; return n; }
        static object MgfReserved(Cake c) { return typeof(Cake).GetField("mBirthdaySim", kMgfAll).GetValue(c); }

        static object MgfCake(Args a)
        {
            RequireLive();
            string op = a.Str("op", "start");
            if (op == "undo") return MgfUndo();
            if (op == "start")
            {
                MgfUndo();
                sMgfSim = Sim.ActiveActor;
                if (sMgfSim.SimDescription.ChildOrBelow || sMgfSim.SimDescription.Elder || sMgfSim.LotCurrent == null || sMgfSim.LotCurrent.IsWorldLot) throw new McpException("setup: needs a played teen or adult who is on a lot");
                // slot 0 is a chair's or a plate's place on most tables; a cake goes into one of the middle ones, as when the player puts it there
                bool put = false; int tables = 0;
                foreach (Sims3.Gameplay.Objects.TableDining t in sMgfSim.LotCurrent.GetObjects<Sims3.Gameplay.Objects.TableDining>())
                {
                    tables++;
                    foreach (Slot at0 in t.CenterContainmentSlots)
                    {
                        if (put || t.GetContainedObject(at0) != null) continue;
                        if (sMgfCake == null) { sMgfCake = MgfNewCake(t.Position); sMgfCake.AddToWorld(); }
                        put = sMgfCake.ParentToSlot(t, at0);
                    }
                    if (put) break;
                }
                if (!put && sMgfSim.LotHome != null)
                {
                    // no table with room: one of our own in the open at his home, and he beside it
                    foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in Catalog())
                    {
                        string kind = (p.ObjectInstanceName ?? "").ToLowerInvariant();
                        if (kind.IndexOf("table") < 0 || kind.IndexOf("dining") < 0) continue;
                        GameObject o = null;
                        try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                        if (o == null) continue;
                        Sims3.Gameplay.Objects.TableDining t = o as Sims3.Gameplay.Objects.TableDining;
                        if (t == null || t.CenterContainmentSlots == null) { o.Destroy(); continue; }
                        TstgPlace(t, sMgfSim.LotHome); t.AddToWorld(); tables++;
                        if (sMgfCake == null) { sMgfCake = MgfNewCake(t.Position); sMgfCake.AddToWorld(); }
                        foreach (Slot at0 in t.CenterContainmentSlots) if (!put && t.GetContainedObject(at0) == null) put = sMgfCake.ParentToSlot(t, at0);
                        if (!put) { t.Destroy(); continue; }
                        sMgfMade.Add(t);  // after the cake: it goes first
                        TstgHold(sMgfSim, false);
                        TstgBeside(sMgfSim, t, 5f);
                        break;
                    }
                }
                if (!put) throw new McpException("setup: the cake goes onto none of the " + tables + " dining tables on the lot");
                MgfMark(118864);
                sMgfSim.InteractionQueue.CancelAllInteractions();
                InteractionDefinition d = (InteractionDefinition)typeof(Cake).GetNestedType("CelebrateBirthday", kMgfAll).GetField("Singleton", kMgfAll).GetValue(null);
                sMgfSim.InteractionQueue.AddNext(d.CreateInstance(sMgfCake, sMgfSim, new InteractionPriority(InteractionPriorityLevel.High), false, true));
                return MgfLine("cakedummy started");
            }
            if (sMgfCake == null || sMgfCake.HasBeenDestroyed) throw new McpException("setup: op start first");
            Vector3 at = sMgfCake.Position;
            if (op == "reset")
            {
                if (!sMgfCake.IsSomeSimCurrentlyAgingUp() || MgfCakes(at) != 2) throw new McpException("setup: the birthday is not at the candles, cakes " + MgfCakes(at));
                sMgfSim.SetObjectToReset();
                return MgfLine("cakedummy: birthday runs, 2 cakes; the Sim is reset");
            }
            int n = MgfCakes(at); bool free = MgfReserved(sMgfCake) == null;
            foreach (Cake c in Sims3.Gameplay.Queries.GetObjects<Cake>()) if (c != sMgfCake && !sMgfMade.Contains(c) && (c.Position - at).Length() < 0.1f) sMgfMade.Add(c);
            if (sMgfCake.Parent == null) throw new McpException("control failed: the real cake is off the table");
            return MgfLine(MgfHead("cakedummy") + "after the reset cakes there " + n + ", the real one is free " + free + "; control ok" + MgfEnd(118864, n == 2, n == 1 && free));
        }

        static object MgfSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            if (op == "undo") return MgfUndo();
            Vector3 at = Sim.ActiveActor.Household.LotHome.Position;
            if (op == "plant")
            {
                MgfUndo();
                Cake seen = MgfNewCake(at + new Vector3(1f, 0f, 0f)), dummy = MgfNewCake(at);
                seen.AddToWorld(); dummy.SetOpacity(0f, 0f); dummy.SetHiddenFlags(HiddenFlags.Everything);
                Inventory inv = Sim.ActiveActor.Household.SharedFamilyInventory.Inventory; Cake kept = MgfNewCake(at);
                if (!inv.TryToAdd(kept)) throw new McpException("setup: the family inventory takes no cake");
                return MgfLine("cakedummy save (plant): three cakes made");
            }
            if (op == "planted")
            {
                // a command of its own: the game's object query does not list objects made in the same command, not even the visible cake (2026-12-23)
                if (sMgfMade.Count != 3) throw new McpException("setup: run op plant first");
                Cake seen = (Cake)sMgfMade[0], dummy = (Cake)sMgfMade[1]; int listed = 0;
                foreach (Cake c in Sims3.Gameplay.Queries.GetObjects<Cake>()) if (sMgfMade.Contains(c)) listed++;
                int stand = MgfStandIns(dummy), others = MgfStandIns(null) - stand, shown = MgfVisible(at), kepts = Sim.ActiveActor.Household.SharedFamilyInventory.Inventory.FindAll<Cake>(false).Count;
                return MgfLine("cakedummy save (planted): " + listed + " of 3 in the game's object list, stand-in found " + (stand == 1) + ", others " + others + ", visible " + shown + ", in the inventory " + kepts + ", stand-in " + (dummy.Position - at).Length() + " m and visible cake " + (seen.Position - at).Length() + " m from the place; verdict: " + (stand == 1 && shown == 1 && kepts == 1 ? "OK" : "BAD"));
            }
            int hidden = MgfStandIns(null), visible = MgfVisible(at), bag = Sim.ActiveActor.Household.SharedFamilyInventory.Inventory.FindAll<Cake>(false).Count;
            return MgfLine("cakedummy save (check): hidden " + hidden + ", visible " + visible + ", in the inventory " + bag + ", removed at load " + MgfCount(118867) + "; verdict: " + (hidden == 0 && visible == 1 && bag == 1 && MgfCount(118867) > 0 ? "OK" : "BAD"));
        }

        // ---- cinemafilm: two groups at one cinema, EA's step at the door for both, then the film each guest would get

        static object MgfFilm(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") == "undo") return MgfUndo();
            MgfUndo();
            ShowVenue v = null; foreach (ShowVenue x in Sims3.Gameplay.Queries.GetObjects<ShowVenue>()) { v = x; break; }
            if (v == null) throw new McpException("setup: no cinema in this town");
            List<Sim> people = MgfPeople(2, v);
            ShowVenue.MovieGenres[] films = { ShowVenue.MovieGenres.Action, ShowVenue.MovieGenres.Comedy };
            MgfMark(118869);
            for (int i = 0; i < 2; i++)
            {
                ShowVenue.AttendShowWithGroup h = (ShowVenue.AttendShowWithGroup)new ShowVenue.AttendShowWithGroup.AttendShowWithGroupDefinition("repro", "repro", films[i], false).CreateInstance(v, Sim.ActiveActor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                h.AddFollower(people[i]);
                ((MgfBool)MgfBind(typeof(MgfBool), h, "BeforeEnteringRabbitHole"))();
                InteractionInstance o = MgfOrderOf(people[i], "AttendShowWith");
                if (o == null) throw new McpException("setup: the guest got no order");
                sMgfGuests.Add(people[i]); sMgfOrders.Add(o);
            }
            string[] got = new string[2];
            for (int i = 0; i < 2; i++) { ((MgfVoid)MgfBind(typeof(MgfVoid), sMgfOrders[i], "SetMovieGenre"))(); got[i] = ((ShowVenue.AttendShow)sMgfOrders[i]).GetGenreName(); }
            string line = MgfHead("cinemafilm") + "first group Action, its guest gets " + got[0] + "; second group Comedy, its guest gets " + got[1];
            bool control = got[1] == "Comedy";
            string end = MgfEnd(118869, got[0] == "Comedy", got[0] == "Action");
            MgfUndo();
            if (!control) throw new McpException("control failed: " + line);
            return MgfLine(line + "; control ok" + end);
        }
    }
}
