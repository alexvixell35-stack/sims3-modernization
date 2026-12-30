using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.UI;
using GF = Sims3.Gameplay.Gameflow;
using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Agent
{
    // Time, lots, objects, interactions, dialogs, cheats, saving, buy/sell.
    public static partial class Handlers
    {
        static void RegisterControl()
        {
            Dispatcher.Register("look", Look);
            Dispatcher.Register("time", TimeInfo);
            Dispatcher.Register("set_speed", SetSpeed);
            Dispatcher.Register("clock_state", ClockState);
            Dispatcher.Register("list_lots", ListLots);
            Dispatcher.Register("pick_lot", PickLot);
            Dispatcher.Register("list_objects", ListObjects);
            Dispatcher.Register("object_details", ObjectDetails);
            Dispatcher.Register("list_interactions", ListInteractions);
            Dispatcher.Register("do_interaction", DoInteraction);
            Dispatcher.Register("cancel_interactions", CancelInteractions);
            Dispatcher.Register("go_here", GoHere);
            Dispatcher.Register("cheat", Cheat);
            Dispatcher.Register("save_game", SaveGame);
            Dispatcher.Register("save_result", SaveResult);
            Dispatcher.Register("pending_dialogs", PendingDialogs);
            Dispatcher.Register("respond_dialog", RespondDialog);
            Dispatcher.Register("catalog_search", CatalogSearch);
            Dispatcher.Register("buy_object", BuyObject);
            Dispatcher.Register("sell_object", SellObject);
            Dispatcher.Register("lot_info", LotInfo);
            Dispatcher.Register("lot_objects", LotObjects);
            Dispatcher.Register("buy_delete_objects", BuyDeleteObjects);
            Dispatcher.Register("move_object", MoveObject);
            Dispatcher.Register("footprint_nudge", FootprintNudge);
            Dispatcher.Register("place_object", PlaceObject);
            Dispatcher.Register("replace_object", ReplaceObject);
            Dispatcher.Register("set_transform", SetTransform);
            Dispatcher.Register("lot_layout", LotLayout);
            Dispatcher.Register("put_on", PutOn);
            Dispatcher.Register("async_log", AsyncLog);
            Dispatcher.Register("tick_status", TickStatus);

            AddRoot("sim", delegate { return PlumbBob.SelectedActor; });
            AddRoot("household", delegate { return Household.ActiveHousehold; });
            AddRoot("lot", delegate { return PlumbBob.SelectedActor != null ? PlumbBob.SelectedActor.LotCurrent : null; });
            AddRoot("far", delegate { return FindLotByName("far"); });  // the community lot farthest from the active Sim (docs/267 repros)
        }

        // ------------------------------------------------------------ async work
        // Anything that may open a modal dialog puts its task to sleep until the
        // dialog closes, so it must never run on the mailbox poll task.

        static readonly List<string> sAsyncLog = new List<string>();

        public delegate void Work();

        static void LogAsync(string line)
        {
            lock (sAsyncLog)
            {
                sAsyncLog.Add(SimClock.CurrentTime().ToString() + " " + line);
                if (sAsyncLog.Count > 30) sAsyncLog.RemoveAt(0);
            }
        }

        static void RunAsync(string label, Work work)
        {
            // the start too: a task that never returns (abip 2026-11-18: one leads ~700 hitches a run, label unknown) shows here
            LogAsync(label + " started");
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                string result;
                int span = HwAgent.Begin("async " + label);  // hitch_watch: harness time, not game time (docs/247 §14)
                try { work(); result = "ok"; }
                catch (Exception e) { result = "error: " + DescribeError(e); }
                finally { HwAgent.End(span); }
                LogAsync(label + " -> " + result);
            }));
        }

        // Every exception of the InnerException chain (reflection wraps the real cause in TargetInvocationException,
        // docs/77 §2.2), then the first stack lines of the innermost one, where the cause was thrown.
        public static string DescribeError(Exception e)
        {
            List<string> chain = new List<string>();
            Exception inner = e;
            for (Exception x = e; x != null && chain.Count < 6; x = x.InnerException)
            {
                chain.Add(x.GetType().Name + ": " + x.Message);
                inner = x;
            }
            string[] stack = (inner.StackTrace ?? "").Split('\n');
            List<string> top = new List<string>();
            for (int i = 0; i < stack.Length && top.Count < 6; i++) if (stack[i].Trim().Length > 0) top.Add(stack[i].Trim());
            return string.Join(" > inner ", chain.ToArray()) + (top.Count > 0 ? " | stack: " + string.Join(" | ", top.ToArray()) : "");
        }

        static object AsyncLog(Args a)
        {
            lock (sAsyncLog) return new List<string>(sAsyncLog);
        }

        // ------------------------------------------------------------ overview

        static object Look(Args a)
        {
            Dictionary<string, object> d = Util.Obj();
            d["time"] = TimeInfo(a);
            Sim s = PlumbBob.SelectedActor;
            Household hh = Household.ActiveHousehold;
            if (hh != null)
            {
                d["household"] = hh.Name;
                d["funds"] = hh.FamilyFunds;
                List<object> members = new List<object>();
                foreach (SimDescription sd in hh.AllSimDescriptions)
                {
                    Dictionary<string, object> m = Util.SimSummary(sd);
                    if (sd.CreatedSim != null && sd.CreatedSim != s)
                    {
                        InteractionInstance cur = sd.CreatedSim.CurrentInteraction;
                        if (cur != null) m["doing"] = SafeName(cur);
                    }
                    members.Add(m);
                }
                d["members"] = members;
            }
            if (s != null)
            {
                Dictionary<string, object> me = Util.SimSummary(s.SimDescription);
                me["motives"] = MotiveValues(s);
                me["mood"] = s.MoodManager.MoodValue;
                me["mood_flavor"] = s.MoodManager.MoodFlavor.ToString();
                me["moodlets"] = BuffList(s);
                me["queue"] = QueueList(s);
                Occupation job = s.Occupation;
                if (job != null) me["career"] = job.CareerName + " L" + job.CareerLevel + ", work in " + Util.Round(job.HoursUntilWork) + "h";
                d["active_sim"] = me;
            }
            WindowBase modal = UIManager.GetModalWindow();
            if (modal != null) d["dialog_open"] = DescribeDialog(modal);
            lock (sAsyncLog) if (sAsyncLog.Count > 0) d["last_async"] = sAsyncLog[sAsyncLog.Count - 1];
            return d;
        }

        // Cheap snapshot polled by the server's wait tool.
        static object TickStatus(Args a)
        {
            Dictionary<string, object> d = Util.Obj();
            d["minutes_total"] = Math.Round(SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Minutes), 1);
            d["clock"] = SimClock.Hours24.ToString("00") + ":" + SimClock.Minutes60.ToString("00");
            d["speed"] = GF.CurrentGameSpeed.ToString();
            d["dialog_open"] = UIManager.GetModalWindow() != null;
            Sim s = PlumbBob.SelectedActor;
            if (s != null)
            {
                d["sim"] = s.FullName;
                d["queue_count"] = s.InteractionQueue != null ? s.InteractionQueue.Count : 0;
                InteractionInstance cur = s.CurrentInteraction;
                if (cur != null) d["doing"] = SafeName(cur);
                string lowName = null;
                float low = float.MaxValue;
                if (s.Motives != null)
                    foreach (CommodityKind k in kShownMotives)
                        if (k != CommodityKind.Temperature && s.Motives.HasMotive(k))
                        {
                            float v = s.Motives.GetValue(k);
                            if (v < low) { low = v; lowName = k.ToString(); }
                        }
                if (lowName != null) { d["lowest_motive"] = lowName; d["lowest_value"] = Util.Round(low); }
                d["mood"] = s.MoodManager.MoodValue;
            }
            return d;
        }

        static object TimeInfo(Args a)
        {
            Dictionary<string, object> d = Util.Obj();
            d["day"] = SimClock.CurrentDayOfWeek.ToString();
            d["clock"] = SimClock.Hours24.ToString("00") + ":" + SimClock.Minutes60.ToString("00");
            d["hour"] = Util.Round(SimClock.HoursPassedOfDay);
            d["day_number"] = SimClock.ElapsedCalendarDays() + 1;
            d["minutes_total"] = Math.Round(SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Minutes), 1);
            d["speed"] = GF.CurrentGameSpeed.ToString();
            d["speed_locked"] = GF.GameSpeedLocked;
            return d;
        }

        // clock_state (read-only, docs/85 §6 P-clock): the native GameClock at 0x11CDD48 (GameClock_IsPaused 0x594540 reads
        // +0x40 and +0x68 under its lock; single aligned dword reads here, no lock), the managed speed and game time, and the
        // game minutes since the previous clock_state call. The probe server adds the window state (iconic, foreground):
        // the game's Mono resolves DllImport through its internal-call table, so user32 is out of reach here (docs/06).
        // Steam 1.67 0x11CDD48 [verified]; EA app 1.69.47 0x1227DC8 (.data delta +0x5A080, I-570-2 [inferred]). Picked by PE stamp + size
        // as Alloc87Comparers does: 2026-11-24 lc7 EA travel read the Steam address on EA (pause_bits 0x3F46BFFD, a float) and
        // reported device_pause true. Unknown exe: 0, no clock fields.
        static int sGameClock = -2;
        static double sLastClockMinutes = -1;

        static int GameClock()
        {
            if (sGameClock != -2) return sGameClock;
            sGameClock = 0;
            try
            {
                int nt = 0x400000 + Marshal.ReadInt32(new IntPtr(0x40003C));
                int stamp = Marshal.ReadInt32(new IntPtr(nt + 8)), size = Marshal.ReadInt32(new IntPtr(nt + 0x50));
                if (stamp == 0x52DEC247 && size == 0x00E5A000) sGameClock = 0x11CDD48;
                else if (stamp == 0x6707155C && size == 0x00EB5000) sGameClock = 0x1227DC8;
            }
            catch (Exception) { }
            return sGameClock;
        }

        static float ReadF32(int addr) { return BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(new IntPtr(addr))), 0); }

        static object ClockState(Args a)
        {
            Dictionary<string, object> d = Util.Obj();
            int kGameClock = GameClock();
            d["clock_addr"] = kGameClock == 0 ? "unknown exe" : "0x" + kGameClock.ToString("X");
            if (kGameClock == 0) { d["game_speed"] = GF.CurrentGameSpeed.ToString(); return d; }
            int bits = Marshal.ReadInt32(new IntPtr(kGameClock + 0x40));
            float speed = ReadF32(kGameClock + 0x68);
            d["pause_bits"] = bits;
            bool valid = (bits & ~7) == 0; // only masks 1/2/4 exist (docs/41 §2.1): other bits = a wrong clock address
            d["pause_bits_valid"] = valid;
            d["script_pause"] = valid && (bits & 1) != 0;   // IC_GameUtils_PauseImpl, modal pump
            d["minimize_pause"] = valid && (bits & 2) != 0; // window minimized (0x1EE1008), unless SimWhileMinimized
            d["device_pause"] = valid && (bits & 4) != 0;   // MainLoop while device +0x8D is set (lost device or minimized, I-85-6)
            d["native_paused"] = valid ? (object)(bits != 0 || Math.Abs(speed) <= 1.2e-7) : null; // GameClock_IsPaused 0x594540; null = unreadable
            d["game_dt"] = ReadF32(kGameClock + 0x64);
            d["speed"] = speed;
            d["scale"] = ReadF32(kGameClock + 0x74);
            d["game_speed"] = GF.CurrentGameSpeed.ToString();
            double minutes = Math.Round(SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Minutes), 1);
            d["minutes_total"] = minutes;
            d["minutes_moved"] = sLastClockMinutes < 0 ? null : (object)Math.Round(minutes - sLastClockMinutes, 1);
            sLastClockMinutes = minutes;
            d["clock"] = SimClock.Hours24.ToString("00") + ":" + SimClock.Minutes60.ToString("00");
            return d;
        }

        static object SetSpeed(Args a)
        {
            string s = a.Str("speed").ToLowerInvariant();
            GameSpeed target;
            switch (s)
            {
                case "pause": case "paused": case "0": target = GameSpeed.Pause; break;
                case "normal": case "play": case "1": target = GameSpeed.Normal; break;
                case "fast": case "2": target = GameSpeed.Double; break;
                case "ultra": case "faster": case "3": target = GameSpeed.Triple; break;
                case "skip": target = GameSpeed.Skip; break;
                default: throw new McpException("speed must be pause, normal, fast, ultra or skip");
            }
            if (GF.GameSpeedLocked && target != GameSpeed.Pause)
                throw new McpException("game speed is locked (a dialog is open or the game is saving)");
            // An explicit speed is the autopilot's new target: pause holds nothing (2026-10-17: the autopilot, left at
            // "ultra" by repro.ts, undid every pause within a second, so "paused" cleanups ran at x3 and Sims arrived)
            Dictionary<string, object> ap = ApCfg();
            ap["speed"] = target == GameSpeed.Pause ? "none" : target == GameSpeed.Normal ? "normal" : target == GameSpeed.Double ? "fast" : target == GameSpeed.Triple ? "ultra" : ap["speed"];
            // SetGameSpeed(Pause) toggles when already paused, so only call it when it changes something.
            if (GF.CurrentGameSpeed != target) GF.SetGameSpeed(target, GF.SetGameSpeedContext.User);
            return TimeInfo(a);
        }

        // ------------------------------------------------------------ lots & objects

        static object ListLots(Args a)
        {
            List<object> list = new List<object>();
            string q = a.Str("query", "").ToLowerInvariant();
            foreach (Lot lot in LotManager.Lots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                Dictionary<string, object> d = Util.Obj();
                d["id"] = Util.Id(lot.LotId);
                d["target"] = "lot:" + Util.Id(lot.LotId);
                d["name"] = Util.LotName(lot);
                try { d["address"] = lot.Address; } catch (Exception) { }
                d["type"] = lot.IsCommunityLot ? "community:" + lot.CommercialLotSubType : "residential";
                if (lot.Household != null) d["household"] = lot.Household.Name;
                string hay = (d["name"] + " " + (d.ContainsKey("address") ? d["address"] : "") + " " + d["type"]).ToLowerInvariant();
                if (q.Length > 0 && hay.IndexOf(q) < 0) continue;
                list.Add(d);
            }
            return list;
        }

        // pick_lot: a read-only, deterministic lot pick for repro steps (tiers: this first, the hard-coded name or id after it). One of
        //   {role: "npc_home", minDistance?}  nearest residential lot of a non-active household with an adult Sim in the world, at least minDistance m from the selected Sim
        //   {role: "community", minDistance?} nearest community lot at least minDistance m away
        //   {sim: <name|id>}                   that Sim's own home lot      {lot: <id|name>}  that lot (the hard-coded form)
        // Answer {id, name, role, resident (full name of the first adult Sim in the world, by id, or null), distance, how}. The repro keeps
        // them ("keep") and names {{id}} later. A miss is "no lot named '...'", which the harness reads as hollow (repro-loop.ts stepFailText).
        static string ResidentOf(Lot lot)
        {
            if (lot == null || lot.Household == null) return null;
            SimDescription best = null;
            foreach (SimDescription sd in lot.Household.SimDescriptions)
            {
                if (sd == null || !Util.InWorldNow(sd)) continue;
                if ((sd.Age & (Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult | Sims3.SimIFace.CAS.CASAgeGenderFlags.Adult | Sims3.SimIFace.CAS.CASAgeGenderFlags.Elder)) == 0) continue;
                if (best == null || sd.SimDescriptionId < best.SimDescriptionId) best = sd;
            }
            return best == null ? null : best.FullName;
        }

        static object PickLot(Args a)
        {
            Lot pick = null;
            string role = a.Str("role", ""), how;
            Sim me = PlumbBob.SelectedActor;
            Vector3 from = me != null ? me.Position : LotManager.ActiveLot.GetCenterPosition();
            if (a.Has("sim"))
            {
                SimDescription sd = Util.FindSimDescription(a, "sim");
                if (sd.Household == null || sd.Household.LotHome == null) throw new McpException("no lot named 'home of " + sd.FullName + "' (the Sim has no home lot)");
                pick = sd.Household.LotHome; role = "sim_home"; how = "sim " + sd.FullName;
            }
            else if (a.Has("lot")) { pick = FindLot(a.Str("lot")); role = "lot"; how = "lot " + a.Str("lot"); }
            else
            {
                if (role != "npc_home" && role != "community") throw new McpException("pick_lot: role must be npc_home or community, or give sim or lot");
                double min = a.Double("minDistance", 0), bestD = double.MaxValue;
                Household act = Household.ActiveHousehold;
                foreach (Lot l in LotManager.Lots)
                {
                    if (l == null || l.IsWorldLot) continue;
                    if (role == "community" ? !l.IsCommunityLot : (l.IsCommunityLot || l.Household == null || l.Household == act || ResidentOf(l) == null)) continue;
                    double d = Math.Sqrt((l.GetCenterPosition() - from).LengthSqr());
                    if (d < min) continue;
                    if (pick == null || d < bestD || (d == bestD && l.LotId < pick.LotId)) { pick = l; bestD = d; }
                }
                how = "role " + role + " minDistance " + min;
                if (pick == null) throw new McpException("no lot named '" + how + "' (this world has no such lot)");
            }
            Dictionary<string, object> r = Util.Obj();
            r["id"] = Util.Id(pick.LotId);
            r["name"] = Util.LotName(pick);
            r["role"] = role;
            r["resident"] = ResidentOf(pick);
            r["distance"] = Math.Round(Math.Sqrt((pick.GetCenterPosition() - from).LengthSqr()), 1);
            r["how"] = how;
            return r;
        }

        static object ListObjects(Args a)
        {
            Sim me = PlumbBob.SelectedActor;
            GameObject[] objs;
            if (a.Has("radius"))
            {
                if (me == null) throw new McpException("no selected sim to search around");
                objs = Sims3.Gameplay.Queries.GetObjects<GameObject>(me.Position, (float)a.Double("radius"));
            }
            else
            {
                Lot lot = a.Has("lot") ? FindLot(a.Str("lot")) : (me != null ? me.LotCurrent : LotManager.ActiveLot);
                if (lot == null) throw new McpException("no lot to list objects on");
                objs = Sims3.Gameplay.Queries.GetObjects<GameObject>(lot);
            }
            string q = a.Str("query", "").ToLowerInvariant();
            bool includeSims = a.Bool("include_sims", true);
            int minLevel = (int)a.Long("min_level", int.MinValue);  // 1: objects on upper floors only
            List<KeyValuePair<float, object>> found = new List<KeyValuePair<float, object>>();
            foreach (GameObject o in objs)
            {
                if (o == null || !o.InWorld || o is Lot) continue;
                if (!includeSims && o is Sim) continue;
                if (o.Level < minLevel) continue;
                string name = Util.ObjectName(o);
                if (string.IsNullOrEmpty(name) || name.StartsWith("***")) continue;  // internal objects
                name = name.Trim();
                if (q.Length > 0 && name.ToLowerInvariant().IndexOf(q) < 0 && o.GetType().Name.ToLowerInvariant().IndexOf(q) < 0) continue;
                Dictionary<string, object> d = Util.Obj();
                d["id"] = Util.Id(o.ObjectId);
                d["name"] = name;
                d["type"] = o.GetType().Name;
                d["level"] = o.Level;
                float dist = me != null ? (o.Position - me.Position).Length() : 0f;
                if (me != null) d["distance"] = Util.Round(dist);
                if (o.InUse) d["in_use"] = true;
                found.Add(new KeyValuePair<float, object>(dist, d));
            }
            found.Sort(delegate(KeyValuePair<float, object> x, KeyValuePair<float, object> y) { return x.Key.CompareTo(y.Key); });
            int limit = (int)a.Long("limit", 150);
            List<object> list = new List<object>();
            foreach (KeyValuePair<float, object> kv in found)
            {
                list.Add(kv.Value);
                if (list.Count >= limit) break;
            }
            return list;
        }

        static object ObjectDetails(Args a)
        {
            GameObject o = FindTarget(a, "target");
            Dictionary<string, object> d = Util.Obj();
            d["id"] = Util.Id(o.ObjectId);
            d["name"] = Util.ObjectName(o);
            d["type"] = o.GetType().FullName;
            d["position"] = Pos(o.Position);
            d["level"] = o.Level;
            d["room"] = o.RoomId;
            if (o.LotCurrent != null) d["lot"] = Util.LotName(o.LotCurrent);
            try { d["value"] = o.Value; } catch (Exception) { }
            d["in_use"] = o.InUse;
            List<object> users = new List<object>();
            if (o.ActorsUsingMe != null) foreach (Sim u in o.ActorsUsingMe) users.Add(u.FullName);
            d["used_by"] = users;
            Sim s = o as Sim;
            if (s != null) d["sim"] = Util.SimSummary(s.SimDescription);
            return d;
        }

        static object Pos(Vector3 v)
        {
            Dictionary<string, object> d = Util.Obj();
            d["x"] = Util.Round(v.x);
            d["y"] = Util.Round(v.y);
            d["z"] = Util.Round(v.z);
            return d;
        }

        static Lot FindLot(string q)
        {
            if (q.StartsWith("lot:")) q = q.Substring(4);
            ulong id;
            if (ulong.TryParse(q, out id))
            {
                Lot l = LotManager.GetLot(id);
                if (l != null) return l;
            }
            Lot match = null;
            foreach (Lot lot in LotManager.Lots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                string n = Util.LotName(lot);
                if (string.Compare(n, q, true) == 0) return lot;
                if (n != null && n.ToLowerInvariant().IndexOf(q.ToLowerInvariant()) >= 0) match = lot;
            }
            if (match != null) return match;
            throw new McpException("no lot matching '" + q + "' (see list_lots)");
        }

        // labels as the repro wrote them; "@label:" lower-cases its query, so the lookup ignores case ("@label:BedA" found BedA's
        // label never before)
        static readonly Dictionary<string, ulong> sBuyLabels = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        // buy_object's objects, newest last: "@type:<class>" takes the newest one of that class on the selected Sim's lot
        // before the Sim's nearest (a repro that buys a lamp means that lamp, not a candle the Sim stands closer to)
        static readonly List<ulong> sBought = new List<ulong>();

        // Targets: object id, sim name/id, "lot:<id or name>", "home", "terrain".
        static GameObject FindTarget(Args a, string key)
        {
            string q = a.Str(key).Trim();
            string lq = q.ToLowerInvariant();
            if (lq.StartsWith("lot:")) return FindLot(q.Substring(4));
            if (lq == "home")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || hh.LotHome == null) throw new McpException("the active household has no home lot");
                return hh.LotHome;
            }
            if (lq.StartsWith("@label:"))  // buy_object {label}: the object that call created, by name (a repro cannot carry an id between steps)
            {
                ulong lid;
                if (!sBuyLabels.TryGetValue(lq.Substring(7), out lid)) throw new McpException("no buy_object label " + q.Substring(7));
                GameObject lo = GameObject.GetObject(new ObjectGuid(lid));
                if (lo == null) throw new McpException("labelled object " + q.Substring(7) + " is gone");
                return lo;
            }
            if (lq == "terrain") return Terrain.Singleton;
            if (lq == "self" || lq == "me") return Util.ActiveSim();
            if (q.StartsWith("@"))  // a reflect root or path, e.g. "@door", "@upstairs" (ReproHandlers)
            {
                GameObject g = Resolve(q) as GameObject;
                if (g == null) throw new McpException(q + " is not a game object");
                return g;
            }
            return Util.FindObject(a, key);
        }

        // true when t or one of its base classes is named `name` (case-insensitive): "BoxStall" matches every stall subclass
        internal static bool IsOfTypeName(Type t, string name)
        {
            for (; t != null && t != typeof(object); t = t.BaseType)
                if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // "@type:<class>" (ReflectHandlers): the newest buy_object object of that class on the selected Sim's lot, else the in-world
        // object of that class nearest the selected Sim (any one when none is selected)
        internal static GameObject NearestOfType(string name)
        {
            Sim me = PlumbBob.SelectedActor;
            for (int k = sBought.Count - 1; k >= 0; k--)
            {
                GameObject g = GameObject.GetObject(new ObjectGuid(sBought[k]));
                if (g == null || !g.InWorld || g.HasBeenDestroyed || !IsOfTypeName(g.GetType(), name)) continue;
                if (me == null || (me.LotCurrent != null && g.LotCurrent == me.LotCurrent)) return g;
            }
            GameObject best = null;
            float bestD = float.MaxValue;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (o == null || !o.InWorld || o.HasBeenDestroyed || !IsOfTypeName(o.GetType(), name)) continue;
                float d = me != null ? (o.Position - me.Position).Length() : 0f;
                if (d < bestD) { best = o; bestD = d; }
            }
            if (best == null) throw new McpException("no " + name + " in this world");
            return best;
        }

        // ------------------------------------------------------------ interactions

        class MenuEntry
        {
            public string Label;
            public bool Enabled;
            public string Reason;
            public InteractionObjectPair Iop;
            public InteractionInstanceParameters Params;
        }

        static GameObjectHit HitFor(GameObject target, Args a)
        {
            if (target is Terrain || target is Lot)
            {
                Vector3 p = a.Has("x") ? new Vector3((float)a.Double("x"), (float)a.Double("y", 0), (float)a.Double("z"))
                                       : (target is Lot ? ((Lot)target).GetCenterPosition() : Util.ActiveSim().Position);
                GameObjectHit hit = new GameObjectHit(target is Lot ? GameObjectHitType.LotTerrain : GameObjectHitType.Terrain);
                hit.mPoint = p;
                Lot at = target as Lot ?? LotManager.GetLotAtPoint(p);
                hit.mId = at != null ? at.LotId : 0;
                return hit;
            }
            GameObjectHit oh = new GameObjectHit(GameObjectHitType.Object);
            oh.mPoint = target.Position;
            oh.mId = target.ObjectId.Value;
            return oh;
        }

        // Mirrors PieMenu.TestAndBringUpPieMenu: what the player would see.
        static List<MenuEntry> BuildMenu(Sim actor, GameObject target, GameObjectHit hit)
        {
            List<MenuEntry> result = new List<MenuEntry>();
            List<InteractionObjectPair> iops = target.GetAllInteractionsForActor(actor);
            if (iops == null) return result;
            foreach (InteractionObjectPair iop in iops)
            {
                try
                {
                    if (!iop.CheckIfInteractionValid()) continue;
                    InteractionInstanceParameters p = new InteractionInstanceParameters(iop, actor,
                        new InteractionPriority(InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                        InteractionFlags.UserDirected, hit, null, false);
                    GreyedOutTooltipCallback tip = null;
                    InteractionTestResult r = iop.InteractionDefinition.Test(ref p, ref tip);
                    bool ok = IUtil.IsPass(r);
                    if (!ok && tip == null) continue;
                    string[] path = iop.InteractionDefinition.GetPath(actor.IsFemale);
                    List<string> parts = new List<string>();
                    IopWithPrependedPath pp = iop as IopWithPrependedPath;
                    if (pp != null && !string.IsNullOrEmpty(pp.PrependPath)) parts.Add(pp.PrependPath.Trim());
                    if (path != null) foreach (string seg in path) if (!string.IsNullOrEmpty(seg)) parts.Add(seg.Trim());
                    parts.Add(InteractionDefinitionUtilities.GetInteractionNameForUI(ref p));
                    MenuEntry e = new MenuEntry();
                    e.Label = string.Join(" / ", parts.ToArray());
                    e.Enabled = ok;
                    if (!ok)
                    {
                        try { e.Reason = tip(); } catch (Exception) { e.Reason = r.ToString(); }
                    }
                    e.Iop = iop;
                    e.Params = p;
                    result.Add(e);
                }
                catch (Exception) { }
            }
            return result;
        }

        static List<KeyValuePair<string, object>> PickerRows(MenuEntry e)
        {
            List<KeyValuePair<string, object>> rows = new List<KeyValuePair<string, object>>();
            InteractionInstanceParameters p = e.Params;
            List<ObjectPicker.TabInfo> tabs;
            List<ObjectPicker.HeaderInfo> headers;
            int n;
            try { e.Iop.InteractionDefinition.PopulatePieMenuPicker(ref p, out tabs, out headers, out n); }
            catch (Exception) { return rows; }
            if (tabs == null) return rows;
            foreach (ObjectPicker.TabInfo tab in tabs)
                if (tab.RowInfo != null)
                    foreach (ObjectPicker.RowInfo row in tab.RowInfo)
                        rows.Add(new KeyValuePair<string, object>(RowText(row), row.Item));
            return rows;
        }

        static string RowText(ObjectPicker.RowInfo row)
        {
            List<string> texts = new List<string>();
            if (row.ColumnInfo != null)
                foreach (ObjectPicker.ColumnInfo c in row.ColumnInfo)
                {
                    if (c == null) continue;
                    FieldInfo f = c.GetType().GetField("BodyText");
                    if (f != null)
                    {
                        string t = f.GetValue(c) as string;
                        if (!string.IsNullOrEmpty(t)) texts.Add(t);
                    }
                }
            if (texts.Count == 0 && row.Item != null)
            {
                GameObject go = row.Item as GameObject;
                texts.Add(go != null ? Util.ObjectName(go) : row.Item.ToString());
            }
            return string.Join(" | ", texts.ToArray());
        }

        static object ListInteractions(Args a)
        {
            Sim actor = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            GameObject target = FindTarget(a, "target");
            List<MenuEntry> menu = BuildMenu(actor, target, HitFor(target, a));
            string q = a.Str("query", "").ToLowerInvariant();
            List<object> list = new List<object>();
            foreach (MenuEntry e in menu)
            {
                if (q.Length > 0 && e.Label.ToLowerInvariant().IndexOf(q) < 0) continue;
                if (!e.Enabled && !a.Bool("include_disabled", false)) continue;
                Dictionary<string, object> d = Util.Obj();
                d["interaction"] = e.Label;
                if (!e.Enabled) d["disabled_reason"] = e.Reason ?? "unavailable";
                if (q.Length > 0 && e.Enabled)
                {
                    List<KeyValuePair<string, object>> rows = PickerRows(e);
                    if (rows.Count > 0)
                    {
                        List<string> labels = new List<string>();
                        foreach (KeyValuePair<string, object> kv in rows) labels.Add(kv.Key);
                        d["pick_from"] = labels;
                    }
                }
                list.Add(d);
            }
            Dictionary<string, object> r = Util.Obj();
            r["actor"] = actor.FullName;
            r["target"] = Util.ObjectName(target);
            r["can_queue"] = actor.InteractionQueue.CanPlayerQueue();
            r["interactions"] = list;
            return r;
        }

        static MenuEntry MatchEntry(List<MenuEntry> menu, string wanted)
        {
            string w = wanted.Trim().ToLowerInvariant();
            List<MenuEntry> enabled = menu.FindAll(delegate(MenuEntry e) { return e.Enabled; });
            // "def:<part>": by the definition's class name, e.g. "def:TombTrap+Disarm" (labels are localized; decompiled class names are not)
            if (w.StartsWith("def:"))
            {
                string d = w.Substring(4);
                foreach (MenuEntry e in enabled)
                    if (e.Iop != null && e.Iop.InteractionDefinition != null && e.Iop.InteractionDefinition.GetType().FullName.ToLowerInvariant().IndexOf(d) >= 0) return e;
                List<string> defs = new List<string>();
                foreach (MenuEntry e in menu) if (e.Iop != null && e.Iop.InteractionDefinition != null) defs.Add(e.Iop.InteractionDefinition.GetType().Name + (e.Enabled ? "" : " (off)"));
                throw new McpException("no enabled interaction definition matching '" + d + "'; menu: " + string.Join("; ", defs.ToArray()));
            }
            foreach (MenuEntry e in enabled) if (e.Label.ToLowerInvariant() == w) return e;
            // Match on the last path segment ("Prepare Food / Mac & Cheese" -> "Mac & Cheese").
            List<MenuEntry> hits = enabled.FindAll(delegate(MenuEntry e)
            {
                string l = e.Label.ToLowerInvariant();
                int slash = l.LastIndexOf(" / ");
                return (slash >= 0 && l.Substring(slash + 3) == w) || l.IndexOf(w) >= 0;
            });
            if (hits.Count == 1) return hits[0];
            if (hits.Count > 1)
            {
                List<string> names = new List<string>();
                foreach (MenuEntry e in hits) names.Add(e.Label);
                throw new McpException("'" + wanted + "' matches several interactions: " + string.Join("; ", names.ToArray()));
            }
            foreach (MenuEntry e in menu)
                if (!e.Enabled && e.Label.ToLowerInvariant().IndexOf(w) >= 0)
                    throw new McpException("'" + e.Label + "' is unavailable: " + (e.Reason ?? "greyed out"));
            throw new McpException("no interaction matching '" + wanted + "' (use list_interactions)");
        }

        static object DoInteraction(Args a)
        {
            Sim actor = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            GameObject target = FindTarget(a, "target");
            GameObjectHit hit = HitFor(target, a);
            MenuEntry e = MatchEntry(BuildMenu(actor, target, hit), a.Str("interaction"));
            if (!actor.InteractionQueue.CanPlayerQueue())
                throw new McpException(actor.FullName + "'s queue is full; cancel something first");

            List<object> picked = null;
            List<object> wantPick = a.List("pick");
            if (wantPick != null && wantPick.Count > 0)
            {
                List<KeyValuePair<string, object>> rows = PickerRows(e);
                picked = new List<object>();
                foreach (object w in wantPick)
                {
                    string ws = Convert.ToString(w).ToLowerInvariant();
                    KeyValuePair<string, object>? best = null;
                    foreach (KeyValuePair<string, object> kv in rows)
                        if (kv.Key.ToLowerInvariant() == ws || (best == null && kv.Key.ToLowerInvariant().IndexOf(ws) >= 0)) best = kv;
                    if (best == null) throw new McpException("no picker row matching '" + w + "'");
                    picked.Add(best.Value.Value);
                }
            }

            // "autonomous": true queues the action as the Sim's own pick (autonomous priority and flag), as autonomy would
            bool auto = a.Bool("autonomous", false);
            InteractionInstanceParameters p = new InteractionInstanceParameters(e.Iop, actor,
                new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), AutonomySearchType.None,
                auto ? InteractionFlags.Autonomous : InteractionFlags.UserDirected, hit, picked, false);
            InteractionInstance inst = e.Iop.InteractionDefinition.CreateInstanceFromParameters(ref p);
            if (inst == null) throw new McpException("the game could not create '" + e.Label + "'");
            bool queued;
            if (inst is IImmediateInteraction)
            {
                Simulator.AddObject(new ImmediateInteractionTask(actor, inst));
                queued = true;
            }
            else queued = actor.InteractionQueue.Add(inst);
            if (!queued) throw new McpException("the game refused to queue '" + e.Label + "'");
            Dictionary<string, object> r = Util.Obj();
            r["queued"] = e.Label;
            r["actor"] = actor.FullName;
            r["queue"] = QueueList(actor);
            return r;
        }

        static string SafeName(InteractionInstance ii)
        {
            try { return ii.GetInteractionNameForUI(); } catch (Exception) { return ii.GetType().Name; }
        }

        public static List<object> QueueList(Sim s)
        {
            List<object> list = new List<object>();
            if (s.InteractionQueue == null) return list;
            foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
            {
                Dictionary<string, object> d = Util.Obj();
                d["id"] = Util.Id(ii.Id);
                d["name"] = SafeName(ii);
                if (ii.Target != null && ii.Target != s)
                {
                    GameObject t = ii.Target as GameObject;
                    if (t != null) d["target"] = Util.ObjectName(t);
                }
                if (ii.Autonomous) d["autonomous"] = true;
                if (!ii.CancellableByPlayer) d["locked"] = true;
                list.Add(d);
            }
            return list;
        }

        static object CancelInteractions(Args a)
        {
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            if (a.Has("id")) s.InteractionQueue.CancelInteraction(a.ULong("id"));
            else s.InteractionQueue.CancelAllInteractions();
            return QueueList(s);
        }

        static object GoHere(Args a)
        {
            Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
            Vector3 pos;
            if (a.Has("target"))
            {
                GameObject t = FindTarget(a, "target");
                pos = t is Lot ? ((Lot)t).GetCenterPosition() : t.Position;
            }
            else if (a.Has("to")) pos = RequireRarePoint(s, a.Str("to"));  // "pond", "ocean", "far" (RareHandlers)
            else pos = new Vector3((float)a.Double("x"), (float)a.Double("y", 0), (float)a.Double("z"));
            // "sealed" (docs/264 §3) must stay unreachable; exact: true keeps the given point even when the Sim cannot plan there now
            // (WalkableClick would swap a goal behind a ladder closed by standing Sims for a random lot point, repro ladderfoot-force)
            if (!IsSealed(a) && !a.Bool("exact", false)) pos = WalkableClick(s, pos);
            InteractionInstance ii = Terrain.GoHere.GetSingleton(s, pos).CreateInstance(Terrain.Singleton, s,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(pos, false);
            SetClickHit(ii, pos);  // a player's click: InteractionGameObjectHit.Hit holds the clicked terrain point (2026-11-07: without it the plan said FailedBecauseNoDestinationSpecified)
            if (!s.InteractionQueue.Add(ii)) throw new McpException("could not queue Go Here");
            return QueueList(s);
        }

        // A lot's centre can be a pond or a building: take a point the game's own routability test accepts, like a player clicking on the ground
        static Vector3 WalkableClick(Sim s, Vector3 pos)
        {
            try
            {
                Lot lot = LotManager.GetLotAtPoint(pos);
                if (lot == null || lot.IsWorldLot) return pos;
                if (s.IsPointInLotSafelyRoutable(lot, pos)) return pos;
                for (int i = 0; i < 60; i++)
                {
                    Vector3 p = lot.GetRandomPosition(true, true, TerrainType.LotTerrain | TerrainType.LotFloor);
                    if (p != Vector3.Invalid && s.IsPointInLotSafelyRoutable(lot, p)) return p;
                }
            }
            catch (Exception) { }
            return pos;
        }

        static void SetClickHit(InteractionInstance ii, Vector3 pos)
        {
            FieldInfo f = ii.GetType().GetField("Hit", BindingFlags.Public | BindingFlags.Instance);
            if (f == null || f.FieldType != typeof(GameObjectHit)) return;
            Lot at = LotManager.GetLotAtPoint(pos);
            GameObjectHit hit = new GameObjectHit(at != null && !at.IsWorldLot ? GameObjectHitType.LotTerrain : GameObjectHitType.Terrain);
            hit.mPoint = pos;
            hit.mId = at != null ? at.LotId : 0;
            f.SetValue(ii, hit);
        }

        // ------------------------------------------------------------ cheats & saving

        static object Cheat(Args a)
        {
            string cmd = a.Str("command").Trim();
            if (cmd.Length == 0) throw new McpException("empty command");
            if (cmd == "help")
            {
                Dictionary<string, object> h = Util.Obj();
                h["commands"] = CommandSystem.GetCommandList();
                return h;
            }
            RunAsync("cheat " + cmd, delegate
            {
                if (!CommandSystem.ExecuteCommandString(cmd)) throw new McpException("unknown or failed command");
            });
            Dictionary<string, object> r = Util.Obj();
            r["queued"] = cmd;
            r["note"] = "runs on its own game task; check async_log or look for the result";
            return r;
        }

        // The last save_game request, read by save_result. EA refuses a save while a popup is open and SaveGame(false, ...) returns
        // true all the same, so the save runs synchronously on its own task and its answer is kept here. Whether the file was written
        // is checked by the harness on disk (tools/harness/save-written.ts): this mscorlib has no directory access.
        const int kSavePopupWaitMs = 45000; // below the callers' 2 x 30 s "not in progress" guards
        static string sSaveName, sSaveState = "none", sSaveError;
        static bool sSavePopup;
        static int sSaveReqAt;

        // the request still waits for a popup to close; bounded, so a lost task never reads as a save in progress for good
        static bool SaveWaiting()
        {
            return sSaveState == "waiting" && System.Environment.TickCount - sSaveReqAt < kSavePopupWaitMs + 5000;
        }

        static string BareSaveName(string name)
        {
            return name.EndsWith(".sims3", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 6) : name;
        }

        // the list behind EA's own SaveFileNameExists
        static bool SaveFileListed(string name)
        {
            foreach (string f in new WorldFileSearch(1u))
                if (string.Equals(BareSaveName(f), BareSaveName(name), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static object SaveGame(Args a)
        {
            IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
            if (om.SaveGameInProgress || SaveWaiting()) throw new McpException("a save is already in progress");
            WindowBase modal = UIManager.GetModalWindow();
            if (modal != null)
                throw new McpException("close the open dialog before saving: " + string.Join(" | ", ((List<string>)DescribeDialog(modal)["text"]).ToArray()));
            if (!om.CanSaveGame()) throw new McpException("the game cannot save right now");
            // EA asks first while the Grim Reaper, a move, a birth ... is under way; the autopilot answers Cancel, and nothing is written (r22-m9)
            string emergency = null;
            if (Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref emergency)) throw new McpException("save_game: EA would ask before a save (" + emergency + " in the household), not safe yet");
            if (a.Has("name")) om.SaveName = a.Str("name");
            if (string.IsNullOrEmpty(om.SaveName))
                throw new McpException("this game has no save name yet; pass name=\"...\"");
            // forceUseSaveName: without it the game ignores SaveName and overwrites the currently loaded file.
            bool asNew = a.Has("name");
            bool saveAs = a.Bool("save_as", false); // test only: EA's Save As, its name and "replace?" dialogs are answered by the caller
            string name = asNew ? a.Str("name") : om.SaveName;
            if (string.IsNullOrEmpty(name))
                throw new McpException("this game has no save name yet; pass name=\"...\"");
            if (UIManager.GetModalWindow() == null && !om.CanSaveGame()) throw new McpException("the game cannot save right now");
            // task=true: EA's async SaveGameTask, the player's Save. ts3fixes wraps only that task (compaction, docs/204 §4).
            bool task = a.Bool("task", false);
            sSaveName = name;
            sSaveError = null;
            sSavePopup = false;
            sSaveReqAt = System.Environment.TickCount;
            sSaveState = "waiting";
            LogAsync("save " + name + " started");
            // not RunAsync: its HwAgent span would count the save's hitches as harness time
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                string error = "the save task was reset";
                try { RunSave(om, name, asNew, task, saveAs); error = null; }
                catch (ResetException) { throw; }
                catch (Exception e) { error = DescribeError(e); }
                finally
                {
                    sSaveError = error;
                    sSaveState = error == null ? "ok" : "error";
                    LogAsync("save " + name + " -> " + (error == null ? "ok" : "error: " + error));
                }
            }));
            sSaveSecond = null;
            if (a.Has("second")) SaveOver(om, a.Str("second"));
            sSaveUnfail = null;
            if (a.Has("unfail")) SaveUnfail();
            Dictionary<string, object> r = Util.Obj();
            r["saving"] = name;
            return r;
        }

        static string sSaveUnfail; // save_result "unfail": cleared | never retried | error: ...

        // unfail (test only, after saveguard-fail): the save's first page-in stays refused and its retry goes through. SgRetry
        // sets sSgT0 when lots are still out, before its first yield, so this task first sees it between try one and two.
        static void SaveUnfail()
        {
            sSaveUnfail = "waiting";
            // sSgT0 is a property of the current save run, and still holds the previous save's value until this one begins
            Type fixes = FindType("Ts3Fixes.Fixes");
            System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            System.Reflection.PropertyInfo t0 = fixes.GetProperty("sSgT0", f);
            t0.SetValue(null, 0, null);
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                try
                {
                    while ((sSaveState == "waiting" || sSaveState == "saving") && (int)t0.GetValue(null, null) == 0) Simulator.Sleep(0);
                    bool retried = (int)t0.GetValue(null, null) != 0;
                    fixes.GetMethod("CloudedBornCheck", f).Invoke(null, new object[] { "saveguard-on" });
                    sSaveUnfail = retried ? "cleared" : "never retried";
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sSaveUnfail = "error: " + DescribeError(e); }
                LogAsync("save unfail -> " + sSaveUnfail);
            }));
        }

        static string sSaveSecond; // save_result "second": queued | not queued | not asked: ... | error: ...

        // second=NAME (test only): asks for another save, from a context that cannot yield, while the first is inside EA's
        // SaveGame, as a menu click would. This task only runs when the save yields, so state "saving" means it is still running.
        static void SaveOver(IOptionsModel om, string second)
        {
            sSaveSecond = "waiting";
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                while (sSaveState == "waiting" || sSaveState == "saving" && !om.SaveGameInProgress) Simulator.Sleep(0);
                if (sSaveState != "saving") { sSaveSecond = "not asked: the first save had ended"; LogAsync("save second " + sSaveSecond); return; }
                string keep = om.SaveName;
                bool oldYd = Simulator.YieldingDisabled;
                try
                {
                    om.SaveName = second;
                    Simulator.YieldingDisabled = true;
                    // the queued line is read here: ts3fixes.recent holds only the last 40; the mark skips older lines
                    const string mark = "agent: save second";
                    List<object> recent = AppDomain.CurrentDomain.GetData("ts3fixes.recent") as List<object>;
                    if (recent != null) recent.Add(mark);
                    om.SaveGame(false, true, false);
                    recent = AppDomain.CurrentDomain.GetData("ts3fixes.recent") as List<object>;
                    sSaveSecond = recent != null && recent.IndexOf("save-barrier: queued behind the running save", recent.LastIndexOf(mark) + 1) >= 0 ? "queued" : "not queued";
                    if (recent != null) recent.Remove(mark);
                }
                catch (Exception e) { sSaveSecond = "error: " + DescribeError(e); }
                finally
                {
                    Simulator.YieldingDisabled = oldYd;
                    om.SaveName = keep;
                }
                LogAsync("save second " + second + " -> " + sSaveSecond);
            }));
        }

        static void RunSave(IOptionsModel om, string name, bool asNew, bool task, bool saveAs)
        {
            for (WindowBase modal; (modal = UIManager.GetModalWindow()) != null; Simulator.Sleep(0))
            {
                if (System.Environment.TickCount - sSaveReqAt < kSavePopupWaitMs) continue;
                sSavePopup = true;
                throw new McpException("a popup stayed open for " + kSavePopupWaitMs / 1000 + " s, the save was not started: "
                    + string.Join(" | ", ((List<string>)DescribeDialog(modal)["text"]).ToArray()));
            }
            if (om.SaveGameInProgress) throw new McpException("another save started first");
            if (!om.CanSaveGame()) throw new McpException("the game cannot save right now");
            if (asNew) om.SaveName = name;
            sAgentSavePending = true; // save_watch labels this save "agent" (SaverHandlers.cs), never a Saver save
            sAgentSaveAt = System.Environment.TickCount;
            sSaveState = "saving";
            // synchronous: a popup or the error dialog of a refused save keeps this call (and SaveGameInProgress) open until it is closed
            if (!om.SaveGame(!task, asNew, saveAs)) throw new McpException("the game refused the save (popup open or saving disabled)");
            while (task && om.SaveGameInProgress) Simulator.Sleep(0);  // a compaction reload resets this wait; the disk check decides
            if (!SaveFileListed(name)) throw new McpException("the game lists no save '" + name + "' after saving");
        }

        // state: none, waiting (for a popup to close), saving, ok, error. age_ms since the request tells an older save's answer apart.
        static object SaveResult(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            r["name"] = sSaveName;
            r["state"] = sSaveState;
            r["error"] = sSaveError;
            r["popup"] = sSavePopup;
            r["second"] = sSaveSecond;
            r["unfail"] = sSaveUnfail;
            r["age_ms"] = System.Environment.TickCount - sSaveReqAt;
            return r;
        }

        // ------------------------------------------------------------ dialogs

        const uint kButtonClick = 678582774u;
        const uint kPickerTableId = 99576784u;
        const uint kPickerOkId = 99576785u;

        static uint Handle(WindowBase w)
        {
            FieldInfo f = typeof(WindowBase).GetField("mWinHandle", BindingFlags.NonPublic | BindingFlags.Instance);
            return (uint)f.GetValue(w);
        }

        static bool IsInside(WindowBase w, uint rootHandle)
        {
            for (WindowBase p = w; p != null; p = p.Parent)
                if (Handle(p) == rootHandle) return true;
            return false;
        }

        // Every clickable control inside the modal window, with its (internal) glue
        // handler object from UIManager.mEventRegistry.
        static List<KeyValuePair<WindowBase, object>> DialogButtons(WindowBase modal)
        {
            List<KeyValuePair<WindowBase, object>> list = new List<KeyValuePair<WindowBase, object>>();
            FieldInfo reg = typeof(UIManager).GetField("mEventRegistry", BindingFlags.NonPublic | BindingFlags.Static);
            IDictionary registry = reg.GetValue(null) as IDictionary;
            if (registry == null) return list;
            uint root = Handle(modal);
            // Snapshot first: touching windows below can register handlers and invalidate the enumerator.
            List<object> entries = new List<object>();
            foreach (object v in registry.Values) entries.Add(v);
            foreach (object data in entries)
            {
                if (data == null) continue;
                Type dt = data.GetType();
                WindowBase win = dt.GetField("Window").GetValue(data) as WindowBase;
                IDictionary callbacks = dt.GetField("EventTypesAndCallbacks").GetValue(data) as IDictionary;
                if (win == null || callbacks == null || !callbacks.Contains(kButtonClick)) continue;
                if (!win.Visible || !IsInside(win, root)) continue;
                list.Add(new KeyValuePair<WindowBase, object>(win, callbacks[kButtonClick]));
            }
            return list;
        }

        static void CollectTexts(WindowBase w, List<string> texts, int depth)
        {
            if (w == null || depth > 12 || texts.Count > 60) return;
            if (w is Text && w.Visible)
            {
                string c = w.Caption;
                if (!string.IsNullOrEmpty(c)) texts.Add(c);
            }
            for (uint i = 0; i < 200; i++)
            {
                WindowBase child;
                try { child = w.GetChildByIndex(i); } catch (Exception) { break; }
                if (child == null) break;
                CollectTexts(child, texts, depth + 1);
            }
        }

        static ObjectPicker FindPicker(WindowBase modal)
        {
            try { return modal.GetChildByID(kPickerTableId, true) as ObjectPicker; } catch (Exception) { return null; }
        }

        static List<ObjectPicker.RowInfo> PickerRowsOf(ObjectPicker picker)
        {
            List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
            FieldInfo f = typeof(ObjectPicker).GetField("mItems", BindingFlags.NonPublic | BindingFlags.Instance);
            List<ObjectPicker.TabInfo> tabs = f.GetValue(picker) as List<ObjectPicker.TabInfo>;
            if (tabs != null)
                foreach (ObjectPicker.TabInfo t in tabs)
                    if (t.RowInfo != null) rows.AddRange(t.RowInfo);
            return rows;
        }

        static Dictionary<string, object> DescribeDialog(WindowBase modal)
        {
            Dictionary<string, object> d = Util.Obj();
            List<string> texts = new List<string>();
            CollectTexts(modal, texts, 0);
            d["text"] = texts;
            List<object> buttons = new List<object>();
            foreach (KeyValuePair<WindowBase, object> kv in DialogButtons(modal))
            {
                string cap = kv.Key.Caption;
                buttons.Add(string.IsNullOrEmpty(cap) ? "#" + kv.Key.ID : cap);
            }
            d["buttons"] = buttons;
            ObjectPicker picker = FindPicker(modal);
            if (picker != null)
            {
                List<string> rows = new List<string>();
                foreach (ObjectPicker.RowInfo r in PickerRowsOf(picker)) rows.Add(RowText(r));
                d["picker_rows"] = rows;
            }
            return d;
        }

        static object PendingDialogs(Args a)
        {
            WindowBase modal = UIManager.GetModalWindow();
            Dictionary<string, object> d = Util.Obj();
            d["open"] = modal != null;
            if (modal != null) d["dialog"] = DescribeDialog(modal);
            return d;
        }

        static object RespondDialog(Args a)
        {
            WindowBase modal = UIManager.GetModalWindow();
            if (modal == null) throw new McpException("no dialog is open");
            List<object> wantPick = a.List("pick");
            if (wantPick != null && wantPick.Count > 0)
            {
                ObjectPicker picker = FindPicker(modal);
                if (picker == null) throw new McpException("this dialog has no picker");
                List<ObjectPicker.RowInfo> rows = PickerRowsOf(picker);
                List<ObjectPicker.RowInfo> sel = new List<ObjectPicker.RowInfo>();
                foreach (object w in wantPick)
                {
                    string ws = Convert.ToString(w).ToLowerInvariant();
                    ObjectPicker.RowInfo best = null;
                    foreach (ObjectPicker.RowInfo r in rows)
                    {
                        string t = RowText(r).ToLowerInvariant();
                        if (t == ws) { best = r; break; }
                        if (best == null && t.IndexOf(ws) >= 0) best = r;
                    }
                    if (best == null) throw new McpException("no picker row matching '" + w + "'");
                    sel.Add(best);
                }
                picker.Selected = sel;
            }
            List<KeyValuePair<WindowBase, object>> buttons = DialogButtons(modal);
            KeyValuePair<WindowBase, object>? chosen = null;
            string want = a.Str("button", wantPick != null && wantPick.Count > 0 ? "#" + kPickerOkId : "");
            if (want.Length == 0) throw new McpException("pass button (one of the dialog's buttons) and/or pick");
            string wl = want.ToLowerInvariant();
            foreach (KeyValuePair<WindowBase, object> kv in buttons)
            {
                string cap = (kv.Key.Caption ?? "").ToLowerInvariant();
                if (cap == wl || ("#" + kv.Key.ID) == wl) { chosen = kv; break; }
                if (chosen == null && cap.Length > 0 && cap.IndexOf(wl) >= 0) chosen = kv;
            }
            if (chosen == null) throw new McpException("no button '" + want + "' in the dialog");
            WindowBase btn = chosen.Value.Key;
            object glue = chosen.Value.Value;
            MethodInfo invoke = glue.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) });
            UIButtonClickEventArgs args = new UIButtonClickEventArgs();
            args.Init(kButtonClick, btn, btn, (int)btn.ID, 0, 0, 0f, 0f, 0f, 0f, false, null);
            // The click handler may close this dialog and open another one; keep it off the poll task.
            RunAsync("click " + want, delegate { invoke.Invoke(glue, new object[] { btn, args }); });
            Dictionary<string, object> res = Util.Obj();
            res["clicked"] = string.IsNullOrEmpty(btn.Caption) ? "#" + btn.ID : btn.Caption;
            return res;
        }

        // ------------------------------------------------------------ buy / sell / move

        static List<BuildBuyProduct> sCatalog;

        static List<BuildBuyProduct> Catalog()
        {
            if (sCatalog != null) return sCatalog;
            List<BuildBuyProduct> list = new List<BuildBuyProduct>();
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue,
                     ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                if (p != null && p.ShowInCatalog && p.BuyCategoryFlags != 0) list.Add(p);
            }
            sCatalog = list;
            return list;
        }

        static string KeyString(ResourceKey k)
        {
            return k.TypeId.ToString("X8") + ":" + k.GroupId.ToString("X8") + ":" + k.InstanceId.ToString("X16");
        }

        static object CatalogSearch(Args a)
        {
            string q = a.Str("query", "").ToLowerInvariant();
            float maxPrice = (float)a.Double("max_price", float.MaxValue);
            List<object> list = new List<object>();
            foreach (BuildBuyProduct p in Catalog())
            {
                string name = p.CatalogName ?? "";
                if (q.Length > 0 && name.ToLowerInvariant().IndexOf(q) < 0
                    && (p.Description ?? "").ToLowerInvariant().IndexOf(q) < 0
                    && (p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(q) < 0) continue;
                if (p.Price > maxPrice) continue;
                Dictionary<string, object> d = Util.Obj();
                d["product"] = KeyString(p.ProductResourceKey);
                d["name"] = name;
                d["price"] = (int)p.Price;
                d["instance"] = p.ObjectInstanceName;
                d["environment"] = Util.Round(p.EnvironmentScore);
                if (p.IsWallObject) d["wall"] = true;
                string desc = p.Description ?? "";
                d["description"] = desc.Length > 120 ? desc.Substring(0, 120) + "..." : desc;
                list.Add(d);
                if (list.Count >= (int)a.Long("limit", 40)) break;
            }
            return list;
        }

        // buy_object near a lot: the centre of an island or water lot has no spot (FindGoodLocationNearby false); try its corners
        static bool NearLotCorner(GameObject go, Lot lot, ref Vector3 pos, ref Vector3 fwd)
        {
            if (lot == null) return false;
            for (int i = 0; i < 4; i++) { Vector3 p = lot.Corners[i]; if (GlobalFunctions.FindGoodLocationNearby(go, ref p, ref fwd)) { pos = p; return true; } }
            return false;
        }

        static readonly Dictionary<string, bool> sNotInventoriable = new Dictionary<string, bool>();  // product keys a Sim inventory refused (buy_object sim_inventory)

        static readonly Dictionary<string, string> sProductOfType = new Dictionary<string, string>();  // class name -> product key (buy_object type)

        // buy_object {type: <class>, name?: catalogue-name hint, ...the other buy_object args}: the first catalogue product whose
        // object is that class or a subclass (IsOfTypeName). Catalogue names are localized and EA class names are not, so EP
        // repros name the class (docs/267). Products matching the name hint, the class name or the OBJD instance name are tried
        // first, then the rest; each try creates the object out of world and destroys it. The key is cached per class.
        // shortcut: at most max_tries (800) tries per call (a paused-setup hitch of a second or two per 800), upgrade to a class index if
        // repros need more often; 2026-11-15 ep-home-sv: WeatherStone, NectarMaker, BoardBreaker, SnakeCharmingBasket not in the first 800
        static object BuyOfType(Args a)
        {
            string type = a.Str("type").Trim(), hint = a.Str("name", type).ToLowerInvariant(), tl = type.ToLowerInvariant();
            string pk;
            if (!sProductOfType.TryGetValue(tl, out pk))
            {
                List<BuildBuyProduct> named = new List<BuildBuyProduct>(), first = new List<BuildBuyProduct>(), rest = new List<BuildBuyProduct>();
                foreach (BuildBuyProduct p in Catalog())
                    // the hint also matches the OBJD instance name: 2026-11-15 ShowStage (abstract; products are ShowStageSmall/Large) was not
                    // in the first 800 tries with the class name alone; repros give a hint such as "stage"
                    // a catalogue-name hit goes first: 2026-11-26 type SkatingRink + name "ice" bought "Roller Skating Rink (Small)",
                    // which also matched by instance name and came earlier in the catalogue
                    if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf(hint) >= 0) named.Add(p);
                    else if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(tl) >= 0
                        || (p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(hint) >= 0) first.Add(p); else rest.Add(p);
                named.AddRange(first);
                named.AddRange(rest);
                first = named;
                int tries = 0, maxTries = (int)a.Long("max_tries", 800);
                foreach (BuildBuyProduct p in first)
                {
                    if (++tries > maxTries) break;
                    GameObject g = null;
                    try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                    if (g == null) continue;
                    bool hit = IsOfTypeName(g.GetType(), type);
                    try { g.Destroy(); } catch (Exception) { }
                    if (hit) { pk = KeyString(p.ProductResourceKey); break; }
                }
                if (pk == null) throw new McpException("buy_object: no catalogue product makes a " + type + " (" + Math.Min(tries, first.Count) + " tried; pack not installed?)");
                sProductOfType[tl] = pk;
            }
            Dictionary<string, object> args = new Dictionary<string, object>();
            // 2026-12-13: must_place, label and kind were dropped here, so a type buy with no free spot went to the family
            // inventory in silence (29 must_place steps in 6 repros) and "@label:" never named a type buy
            foreach (string k in new string[] { "free", "near", "x", "y", "z", "on_lot", "to_inventory", "must_place", "label", "kind" }) if (a.Has(k)) args[k] = a.Raw(k);
            args["product"] = pk;
            return BuyObject(new Args(args));
        }

        static object BuyObject(Args a)
        {
            // Live or Buy mode: GateHandlers wraps it (kLiveOrBuy), so the story buy flow runs inside Buy mode (docs/171 §16)
            if (a.Bool("pool", false)) return BuyFromInvPool(a);  // inv_pool products, distinct (BuildCcHandlers.cs)
            // product = key; or name = catalogue name part (e.g. "CCGen", docs/191 synthetic CC) + nth = which match (mod count)
            BuildBuyProduct prod = null;
            if (a.Has("type")) return BuyOfType(a);
            string key = a.Has("name") ? null : a.Str("product");
            List<BuildBuyProduct> hits = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in Catalog())
                if (key != null ? KeyString(p.ProductResourceKey) == key.ToUpperInvariant() : (p.CatalogName ?? "").ToLowerInvariant().IndexOf(a.Str("name").ToLowerInvariant()) >= 0) hits.Add(p);
            if (hits.Count > 0) prod = hits[(int)(a.Long("nth", 0) % hits.Count)];
            if (prod == null) throw new McpException("unknown product '" + (key ?? a.Str("name")) + "' (use catalog_search)");
            Household hh = Household.ActiveHousehold;
            if (hh == null) throw new McpException("no active household");
            // sim_inventory + n: labelled stress step (docs/191 cc-soak), free, straight into a Sim's inventory, not a player flow
            if (a.Bool("sim_inventory", false))
            {
                Sim s = a.Has("sim") ? Util.FindSim(a, "sim") : Util.ActiveSim();
                int n = (int)a.Long("n", 1), added = 0, skipped = 0, start = (int)(a.Long("nth", 0) % hits.Count);
                // big objects (tables, beds) never fit an inventory: the game's own TryToAdd decides; on a refused first object
                // move on to the next match (cyclic from nth), remembered per product so later steps skip it without creating one
                for (int k = 0; k < hits.Count && added == 0; k++)
                {
                    prod = hits[(start + k) % hits.Count];
                    string pk = KeyString(prod.ProductResourceKey);
                    if (sNotInventoriable.ContainsKey(pk)) { skipped++; continue; }
                    for (; added < n; added++)
                    {
                        GameObject g = GlobalFunctions.CreateObjectOutOfWorld(prod.ProductResourceKey) as GameObject;
                        if (g == null) break;
                        if (!s.Inventory.TryToAdd(g)) { g.Destroy(); break; }
                        CreatedObjects().Add(g.ObjectId.Value);  // remove_objects takes them out again (docs/200 live cycle)
                    }
                    if (added == 0) { sNotInventoriable[pk] = true; skipped++; }
                }
                Dictionary<string, object> ri = Util.Obj();
                ri["sim"] = s.FullName; ri["name"] = prod.CatalogName; ri["added"] = added; ri["matches"] = hits.Count; ri["skipped"] = skipped;
                if (added == 0) throw new McpException(s.FullName + "'s inventory took no " + prod.CatalogName);
                return ri;
            }
            int price = (int)prod.Price;
            bool free = a.Bool("free", false);
            if (!free && hh.FamilyFunds < price) throw new McpException("not enough money: costs §" + price + ", have §" + hh.FamilyFunds);

            GameObject go;
            try { go = GlobalFunctions.CreateObjectOutOfWorld(prod.ProductResourceKey) as GameObject; }
            catch (Exception e) { throw new McpException("the game could not create " + prod.CatalogName + ": " + e.GetType().Name + " (" + Simulator.sCreateObjectError + ")"); }
            if (go == null) throw new McpException("the game could not create that object");
            // kind: a move-in essential (docs/181 §3.1) must create as that class (HouseholdHandlers.EssentialKind)
            string kind = a.Str("kind", null);
            if (kind != null && EssentialKind(go) != kind) { string made = go.GetType().Name; go.Destroy(); throw new McpException(prod.CatalogName + " made a " + made + ", not a " + kind); }
            Vector3 pos;
            // on_lot: inside the house on the home lot by the game's own in-house placement (HouseholdHandlers.PlaceInHouse, the
            // search make_household's fit test used), never the inventory: move-in essentials (docs/181 §3.1; chain157 found no
            // spot for beds from the lot centre)
            bool onLot = a.Bool("on_lot", false);
            Lot home = hh.LotHome;
            if (onLot && home == null) { go.Destroy(); throw new McpException("the active household has no home lot"); }
            Lot nearLot = null;
            if (onLot) pos = Vector3.Zero;
            else if (a.Has("near")) { GameObject nt = FindTarget(a, "near"); nearLot = nt as Lot; pos = nearLot != null ? nearLot.GetCenterPosition() : nt.Position; }  // a lot ("@far"): its centre, not its corner
            else if (a.Has("x")) pos = new Vector3((float)a.Double("x"), (float)a.Double("y", 0), (float)a.Double("z"));
            else pos = Util.ActiveSim().Position;
            Vector3 fwd = Vector3.UnitZ;
            string where;
            if (onLot && !PlaceInHouse(go, home, null))
            {
                go.Destroy();
                throw new McpException("no free spot in the house on the home lot for " + prod.CatalogName);
            }
            if (onLot)
            {
                go.AddToWorld();
                where = "placed";
            }
            else if (!a.Bool("to_inventory", false) && (GlobalFunctions.FindGoodLocationNearby(go, ref pos, ref fwd) || NearLotCorner(go, nearLot, ref pos, ref fwd)))
            {
                go.SetPosition(pos);
                go.SetForward(fwd);
                go.AddToWorld();
                where = "placed";
            }
            // must_place: a repro object NPCs use in the world; the family inventory is a silent skip (2026-11-15 ip-ep-home-1115: all eight
            // buys on the far Isla Paradiso lot went to the inventory and every later step found no object)
            else if (a.Bool("must_place", false)) { go.Destroy(); throw new McpException("no free spot near the target for " + prod.CatalogName + " (must_place)"); }
            else if (hh.SharedFamilyInventory != null && hh.SharedFamilyInventory.Inventory.TryToAdd(go))
            {
                where = "family inventory";
            }
            else
            {
                go.Destroy();
                throw new McpException("no room to place it and the family inventory refused it");
            }
            if (!free) hh.ModifyFamilyFunds(-price);
            Dictionary<string, object> r = Util.Obj();
            r["id"] = Util.Id(go.ObjectId);
            r["name"] = Util.ObjectName(go);
            r["price"] = free ? 0 : price;
            r["where"] = where;
            if (a.Has("label")) sBuyLabels[a.Str("label")] = go.ObjectId.Value;
            sBought.Remove(go.ObjectId.Value);
            if (sBought.Count >= 64) sBought.RemoveAt(0);
            sBought.Add(go.ObjectId.Value);
            if (where == "placed")
            {
                r["position"] = Pos(go.Position);
                LotLocation bl = new LotLocation();
                r["lot_at_position"] = Util.Id(World.GetLotLocation(go.Position, ref bl));  // the lot the object stands on (0 = none)
                if (nearLot != null) r["in_lot"] = World.GetLotLocation(go.Position, ref bl) == nearLot.LotId;
            }
            r["funds"] = hh.FamilyFunds;
            return r;
        }

        // lot_info {lot, type?: TimePortal}: the lot's type flags, house (not empty), household and corners; with type, that object's position and the lot it stands on or nearest to
        static object LotInfo(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            r["lot"] = LotDesc(FindLot(a.Str("lot")));
            if (a.Has("type"))
            {
                GameObject o = NearestOfType(a.Str("type"));
                r["object"] = Pos(o.Position);
                Lot best = null; float bd = float.MaxValue;
                foreach (Lot l in LotManager.Lots)
                {
                    if (l == null || l.IsWorldLot) continue;
                    float d = (l.GetCenterPosition() - o.Position).Length();
                    if (d < bd) { bd = d; best = l; }
                }
                if (best != null) { r["nearest_lot"] = LotDesc(best); r["nearest_lot_m"] = Util.Round(bd); }
            }
            return r;
        }

        // lot_objects {lot, samples?: 3}: what the lot holds: counts by kind (wall objects, doors, windows, other), objects off the lot or under the terrain
        // (y below World.GetTerrainHeight - 0.3), the lot corners and the first samples with position, terrain height and LotLocation lot id
        static void LotTiles(Lot lot, Dictionary<string, object> r)
        {
            Corners k = lot.Corners;
            Vector2 o = k.GetVector2Corner(Corner.Origin), x = k.GetVector2Corner(Corner.XAxis), y = k.GetVector2Corner(Corner.YAxis);
            int nx = (int)Math.Round((x - o).Length()), ny = (int)Math.Round((y - o).Length()), floors = 0, edges = 0;
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    float u = (i + 0.5f) / nx, v = (j + 0.5f) / ny;
                    Vector3 p = new Vector3(o.x + (x.x - o.x) * u + (y.x - o.x) * v, 0, o.y + (x.y - o.y) * u + (y.y - o.y) * v);
                    p.y = World.GetTerrainHeight(p.x, p.z);
                    LotLocation at = new LotLocation();
                    if (World.GetLotLocation(p, ref at) != lot.LotId) continue;
                    for (int level = 0; level < 4; level++)
                    {
                        LotLocation t = new LotLocation(at.mX, at.mZ, (sbyte)level, 0);
                        if (World.HasSolidFloor(lot.LotId, t)) floors++;
                        if (World.WallExistsBetween(lot.LotId, t, new LotLocation(at.mX + 1, at.mZ, (sbyte)level, 0))) edges++;
                        if (World.WallExistsBetween(lot.LotId, t, new LotLocation(at.mX, at.mZ + 1, (sbyte)level, 0))) edges++;
                    }
                }
            r["floor_tiles"] = floors; r["wall_edges"] = edges;
        }

        static void LotNear(Lot lot, string id, Dictionary<string, object> r)
        {
            GameObject near = null;
            List<GameObject> all = new List<GameObject>(lot.GetObjects<GameObject>());
            foreach (GameObject g in all) if (Util.Id(g.ObjectId).ToString() == id) { near = g; break; }
            if (near == null) throw new McpException("lot_objects: object " + id + " is not on the lot");
            List<object> hits = new List<object>();
            foreach (GameObject g in all)
                if (g != near && !(g is Sim) && !g.IsWallObject && (g.Position - near.Position).Length() < 0.7f && hits.Count < 10) hits.Add(Util.ObjectName(g));
            r["near_found"] = true; r["overlaps"] = hits.Count; r["overlap_names"] = hits;
        }

        static object LotObjects(Args a)
        {
            Lot lot = FindLot(a.Str("lot"));
            int samples = (int)a.Long("samples", 3), total = 0, walls = 0, doors = 0, windows = 0, below = 0, offLot = 0, sims = 0;
            float minY = float.MaxValue, maxY = float.MinValue;
            List<object> sample = new List<object>();
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o is Sim) { sims++; continue; }
                if (o is Lot) continue;
                total++;
                if (o.IsWallObject) walls++;
                if (o is Door) doors++;
                if (o is Window) windows++;
                Vector3 p = o.Position;
                float th = World.GetTerrainHeight(p.x, p.z);
                if (p.y < th - 0.3f) below++;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
                LotLocation ll = new LotLocation();
                bool on = World.GetLotLocation(p, ref ll) == lot.LotId;
                if (!on) offLot++;
                if (sample.Count < samples && !o.IsWallObject)
                {
                    Dictionary<string, object> d = Util.Obj();
                    d["name"] = Util.ObjectName(o); d["pos"] = Pos(p); d["terrain_y"] = Util.Round(th); d["on_lot"] = on; d["in_world"] = o.InWorld;
                    sample.Add(d);
                }
            }
            Dictionary<string, object> r = Util.Obj();
            r["lot"] = LotDesc(lot);
            Corners k = lot.Corners;
            List<object> cs = new List<object>();
            foreach (Corner c in new Corner[] { Corner.Origin, Corner.XAxis, Corner.YAxis })
            {
                Vector2 v = k.GetVector2Corner(c);
                Dictionary<string, object> d = Util.Obj(); d["x"] = Util.Round(v.x); d["z"] = Util.Round(v.y); cs.Add(d);
            }
            r["corners"] = cs;
            // tiles: true = floor tiles and wall edges on the lot (levels 0..3), for a before / after comparison in the log
            if (a.Bool("tiles", false)) LotTiles(lot, r);
            // near: an object that must stand on this lot; overlaps = other objects within 0.7 of it (reported, never a failure)
            if (a.Has("near")) LotNear(lot, a.Str("near"), r);
            // above: fail unless the lot holds more objects than this (a placed one plus the house's)
            if (a.Has("above") && total <= a.Long("above", 0)) throw new McpException("lot_objects: " + total + " objects, expected more than " + a.Long("above", 0));
            r["objects"] = total; r["wall_objects"] = walls; r["doors"] = doors; r["windows"] = windows; r["sims"] = sims;
            r["below_terrain"] = below; r["off_lot"] = offLot;
            if (total > 0) { r["min_y"] = Util.Round(minY); r["max_y"] = Util.Round(maxY); }
            r["samples"] = sample;
            return r;
        }

        static Dictionary<string, object> LotDesc(Lot l)
        {
            Dictionary<string, object> d = Util.Obj();
            d["id"] = Util.Id(l.LotId); d["name"] = l.Name; d["centre"] = Pos(l.GetCenterPosition());
            d["lot_type"] = l.LotType.ToString(); d["commercial"] = l.CommercialLotSubType.ToString();
            d["residential"] = l.IsResidentialLot; d["has_house"] = !World.LotIsEmpty(l.LotId); d["household"] = l.Household != null ? l.Household.Name : null;
            return d;
        }

        static object SellObject(Args a)
        {
            // Live or Buy mode: GateHandlers wraps it (kLiveOrBuy), so the story buy flow runs inside Buy mode (docs/171 §16)
            GameObject o = FindTarget(a, "target");
            if (o is Sim || o is Lot) throw new McpException("that cannot be sold");
            if (!o.CanBeSold()) throw new McpException(Util.ObjectName(o) + " cannot be sold");
            if (o.InUse) throw new McpException(Util.ObjectName(o) + " is in use right now");
            Household hh = Household.ActiveHousehold;
            int before = hh != null ? hh.FamilyFunds : 0;
            int value = o.Value;
            o.SellBase();
            // SellBase only pays out and hides the object outside buy mode; it stays in the save unless destroyed.
            o.Destroy();
            Dictionary<string, object> r = Util.Obj();
            r["sold"] = Util.ObjectName(o);
            r["value"] = value;
            if (hh != null) r["funds"] = hh.FamilyFunds;
            return r;
        }

        // footprint_nudge {}: a world write for repros (docs/249 row 9: ReplanDedupe's repeat after footprint writes). The first other Sim of the active Sim lot (else the first plain object; not a Sim, door, window, fence or stairs) moves 2 cm and back; the original text: first plain object of the active
        // Sim's lot (not a Sim, door, window, fence or stairs) moves 2 cm and back: two SetPosition calls, so its footprint is rewritten. found false: no object.
        static object FootprintNudge(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Sim s = Util.ActiveSim();
            Lot lot = s.LotCurrent;
            r["found"] = false;
            if (lot == null) return r;
            // a Sim first: a Sim's footprint is a dynamic one (ReplanDedupe's per-object version), while a placed object's write bumped the static
            // version and invalidated the repeat before the held path (2026-11-07 run: rdInval_2 18, kdRdHeld 0)
            foreach (Sim o in lot.GetObjects<Sim>())
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || o == s) continue;
                Vector3 p = o.Position;
                o.SetPosition(new Vector3(p.x + 0.02f, p.y, p.z));
                o.SetPosition(p);
                r["found"] = true;
                r["object"] = Util.ObjectName(o);
                r["position"] = Pos(p);
                return r;
            }
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o == null || o.HasBeenDestroyed || !o.InWorld || o is Sim || o is Lot || IsStructural(o.GetType().Name)) continue;
                Vector3 p = o.Position;
                o.SetPosition(new Vector3(p.x + 0.02f, p.y, p.z));
                o.SetPosition(p);
                r["found"] = true;
                r["object"] = Util.ObjectName(o);
                r["position"] = Pos(p);
                break;
            }
            return r;
        }

        static bool IsStructural(string type)
        {
            foreach (string k in new[] { "Door", "Window", "Fence", "Stair", "Gate", "Wall" })
                if (type.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // buy_delete_objects {max?: 30}: Buy mode only (GateHandlers, kBuyOnly). Deletes up to max objects that place_objects created,
        // the way the player's hand tool deletes a placed object (docs/67 §44.1): the script callbacks the native hand tool sends,
        // in its order [order inferred; handlers verified in LotManager]: HandToolCanBeSold (CanBeSoldBase), OnHandToolPickup
        // kPickupTypeGrabbed, OnHandToolSold (NotifySellBase), OnHandToolEdit kEditTypeDeleted (OnHandToolDeletedBase), then the
        // object is destroyed (Destroy: native object removal, scene node and draw owner teardown). No funds change (place_objects
        // objects are free). Objects a Sim is using, or whose AllowUserPickup refuses (the hand tool asks it first), are skipped and reported.
        static object BuyDeleteObjects(Args a)
        {
            int max = Math.Max(1, (int)a.Long("max", 30));
            List<ulong> created = CreatedObjects();
            List<object> deleted = new List<object>(), skipped = new List<object>();
            foreach (ulong id in new List<ulong>(created))
            {
                if (deleted.Count >= max) break;
                GameObject o = GameObject.GetObject(new ObjectGuid(id));
                if (o == null || o.HasBeenDestroyed) { created.Remove(id); continue; }
                if (o.InUse || o.InInventory) { skipped.Add(Util.Id(id) + " " + Util.ObjectName(o)); continue; }
                World.HandToolEventArgs ev = new World.HandToolEventArgs(id);
                // The native hand tool asks AllowUserPickup before any pickup (e.g. Stereo refuses while TurnedOn: a dancer on it
                // is not InUse); skipping it destroyed a playing stereo and EA's DanceSolo threw in Stereo.ToggleStereo.
                if (!LotManager.HandToolAllowUserPickup(null, ev)) { skipped.Add(Util.Id(id) + " pickup refused"); continue; }
                if (!LotManager.HandToolCanBeSold(null, ev)) { skipped.Add(Util.Id(id) + " cannot be sold"); continue; }
                string name = Util.ObjectName(o);
                LotManager.OnHandToolPickup(null, new World.HandToolPickupEventArgs(id, ePickupTypeHandTool.kPickupTypeGrabbed, o.GetResourceKey()));
                LotManager.OnHandToolSold(null, ev);
                LotManager.OnHandToolEdit(null, new World.HandToolEditEventArgs(id, World.eEditTypeHandTool.kEditTypeDeleted));
                o.Destroy();
                created.Remove(id);
                deleted.Add(Util.Id(id) + " " + name);
            }
            Dictionary<string, object> r = Util.Obj();
            r["deleted"] = deleted;
            r["count"] = deleted.Count;
            r["skipped"] = skipped;
            r["left"] = created.Count;
            return r;
        }

        // Live or Buy mode (GateHandlers wraps it, kLiveOrBuy). In Buy mode it replays the hand tool's script callbacks around the move,
        // the order the native hand tool sends them (World.OnHandToolPickup, OnHandToolMovement, OnHandToolEdit kEditTypePlaced) [verified static].
        static object MoveObject(Args a)
        {
            bool buy = SubState() == "BuyModeState";
            if (!buy) RequireLive();
            GameObject o = FindTarget(a, "target");
            if (o is Sim || o is Lot) throw new McpException("use go_here to move sims");
            Vector3 pos;
            if (a.Has("near")) { GameObject nt = FindTarget(a, "near"); pos = nt is Lot ? ((Lot)nt).GetCenterPosition() : nt.Position; }  // a lot: its centre, not its corner (docs/370 §215.4)
            else pos = new Vector3((float)a.Double("x"), (float)a.Double("y", 0), (float)a.Double("z"));
            Vector3 fwd = o.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd))
                throw new McpException("no free spot found there");
            ulong id = o.ObjectId.Value;
            if (buy) LotManager.OnHandToolPickup(null, new World.HandToolPickupEventArgs(id, ePickupTypeHandTool.kPickupTypeGrabbed, o.GetResourceKey()));
            o.SetPosition(pos);
            o.SetForward(fwd);
            if (buy)
            {
                LotManager.OnHandToolMovement(null, new World.HandToolEventArgs(id));
                LotManager.OnHandToolEdit(null, new World.HandToolEditEventArgs(id, World.eEditTypeHandTool.kEditTypePlaced));
            }
            Dictionary<string, object> r = Util.Obj();
            r["mode"] = buy ? "buy" : "live";
            r["moved"] = Util.ObjectName(o);
            r["position"] = Pos(o.Position);
            r["lot"] = o.LotCurrent == null ? "0" : Util.Id(o.LotCurrent.LotId);   // the lot the object belongs to after the move (repro mustMatch)
            return r;
        }
    }
}
