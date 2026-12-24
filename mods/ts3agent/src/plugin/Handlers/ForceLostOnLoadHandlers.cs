using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12229 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // op do: steps for spawner-saveload.
    public static partial class Handlers
    {
        static void RegisterForceLostOnLoad()
        {
            Dispatcher.Register("storebuffload_force", delegate (Args a) { return FloRun(a, 0); });
            Dispatcher.Register("resortweddingload_force", delegate (Args a) { return FloRun(a, 1); });
            Dispatcher.Register("spawnerwaitload_force", delegate (Args a) { return FloRun(a, 2); });
        }

        static readonly string[] kFloSwitch = { "storebuffload", "resortweddingload", "spawnerwaitload" };
        static readonly int[] kFloWould = { 114500, 114503, 114506 };
        const BindingFlags kFloAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFloBase;
        static bool sFloSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FloPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate void FloVoidFn();
        static object FloGet(object o, Type t, string f) { return t.GetField(f, kFloAll).GetValue(o); }
        static void FloSet(object o, Type t, string f, object v) { t.GetField(f, kFloAll).SetValue(o, v); }
        static Delegate FloFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFloAll)); }  // bind-ok: EA's concrete methods
        static Sim sFloA, sFloB;
        static Lot sFloLot;
        static GameObject sFloArch;
        static ObjectSpawner sFloSpawner;
        static AlarmHandle sFloOld;
        static float sFloWas;
        static bool sFloBug;
        static string sFloWhat;
        static Dictionary<string, float> sFloWaits;  // for the save test: the wait of every spawner before the save
        static float sFloSaved;                      // and the game hour

        // The pass that runs after a load.
        static void FloPass()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("LostOnLoadPass");
                if (m == null) continue;
                ((FloVoidFn)Delegate.CreateDelegate(typeof(FloVoidFn), m))();  // bind-ok: static
                return;
            }
            throw new McpException("LostOnLoadPass not found (older ts3fixes package)");
        }

        // As after a second save was loaded: the curse noted for this Sim is from the game before, and its number is an alarm of somebody else here.
        static AlarmHandle FloOtherGame(Sim s)
        {
            AlarmHandle h = AlarmManager.Global.AddAlarm(1f, TimeUnit.Days, FloNothing, "Ts3Agent storebuffload", AlarmType.NeverPersisted, null);
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                FieldInfo all = t == null ? null : t.GetField("sLolCurses", BindingFlags.Static | BindingFlags.NonPublic), of = t == null ? null : t.GetField("sLolCursesOf", BindingFlags.Static | BindingFlags.NonPublic);
                if (all == null || of == null) continue;
                ((Dictionary<ulong, AlarmHandle>)all.GetValue(null))[s.SimDescription.SimDescriptionId] = h;
                of.SetValue(null, new AlarmManager(1UL));
            }
            return h;
        }

        static void FloNothing() { }

        // The alarms of a Sim that are running.
        static List<AlarmHandle> FloAlarms(Sim s)
        {
            List<AlarmHandle> all;
            Dictionary<IAlarmOwner, List<AlarmHandle>> index = (Dictionary<IAlarmOwner, List<AlarmHandle>>)FloGet(AlarmManager.Global, typeof(AlarmManager), "mGameObjectIndex");
            return index.TryGetValue(s, out all) ? new List<AlarmHandle>(all) : new List<AlarmHandle>();
        }

        static void FloDrop(Sim s, List<AlarmHandle> keep)
        {
            foreach (AlarmHandle h in FloAlarms(s)) if (!keep.Contains(h)) AlarmManager.Global.RemoveAlarm(h);
        }

        // A Store moodlet on these Sims, in the place of Scared, so it needs neither the Store item nor an entry of its own.
        static void FloMoodlet(string type, params Sim[] who)
        {
            Type t = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if ((t = a.GetType(type, false)) != null) break;
            if (t == null) throw new McpException("the Store classes are not loaded");
            BuffInstance scared = BuffManager.BuffDictionary[(ulong)BuffNames.Scared];
            Buff made = (Buff)Activator.CreateInstance(t, new object[] { FloGet(scared.mBuff, typeof(Buff), "mInfo") });
            BuffManager.BuffDictionary[(ulong)BuffNames.Scared] = made.CreateBuffInstance();
            try { foreach (Sim s in who) if (!s.BuffManager.AddElement(BuffNames.Scared, 600f, Origin.None)) throw new McpException("the moodlet was refused"); }
            finally { BuffManager.BuffDictionary[(ulong)BuffNames.Scared] = scared; }
        }

        static float FloWed(ResortManager m) { return AlarmManager.Global.GetTimeLeft((AlarmHandle)FloGet(m, typeof(ResortManager), "mWeddingArchAlarm"), TimeUnit.Hours); }

        static void FloUnwed(ResortManager m)
        {
            AlarmManager.Global.RemoveAlarm((AlarmHandle)FloGet(m, typeof(ResortManager), "mWeddingArchAlarm"));
            FloSet(m, typeof(ResortManager), "mWeddingArchAlarm", AlarmHandle.kInvalidHandle);
        }

        static float FloWait(ObjectSpawner s) { return s.LotCurrent == null || s.LotCurrent.AlarmManager == null ? 0f : s.LotCurrent.AlarmManager.GetTimeLeft((AlarmHandle)FloGet(s, typeof(ObjectSpawner), "mSpawnNewObjectAlarm"), TimeUnit.Hours); }

        static int FloLying(ObjectSpawner s) { System.Collections.ICollection c = FloGet(s, typeof(ObjectSpawner), "mObjectSet") as System.Collections.ICollection; return c == null ? 0 : c.Count; }

        static string FloKey(ObjectSpawner s) { return s.GetType().Name + " " + s.Position.x.ToString("0.0") + " " + s.Position.z.ToString("0.0"); }

        static object FloDo(string what, Dictionary<string, object> r)
        {
            if (what == "cansave")
            {
                string why = null;
                Sims3.UI.IOptionsModel om = Sims3.Gameplay.UI.Responder.Instance.OptionsModel;
                bool asks = Sims3.Gameplay.UI.Responder.Instance.HudModel.CheckForEmergency(ref why);
                r["cansave"] = !asks && om.CanSaveGame() && !om.SaveGameInProgress && Sims3.UI.UIManager.GetModalWindow() == null;
                r["emergency"] = why;
                return r;
            }
            if (what != "saveset" && what != "census") throw new McpException("do: cansave|saveset|census");
            bool save = what == "saveset";
            float now = SimClock.ElapsedTime(TimeUnit.Hours);
            if (save) { sFloWaits = new Dictionary<string, float>(); sFloSaved = now; }
            else if (sFloWaits == null) throw new McpException("no waits noted (run saveset before the save, in the same session)");
            int spawners = 0, lying = 0, soon = 0, kept = 0, anew = 0;
            foreach (ObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<ObjectSpawner>())
            {
                if (s == null || s.HasBeenDestroyed || s.LotCurrent == null) continue;
                spawners++;
                lying += FloLying(s);
                float left = FloWait(s), was;
                if (left <= 0f) continue;
                if (save)
                {
                    if (s.TuningObjectSpawner.SpawnFrequency[0] < 5f) continue;
                    // The waits are brought down to 1 to 4 hours, less than any new one, so a wait that starts anew shows.
                    float want = 1f + 3f * (sFloWaits.Count % 10) / 10f;
                    s.LotCurrent.AlarmManager.SetNewAlarmTime((AlarmHandle)FloGet(s, typeof(ObjectSpawner), "mSpawnNewObjectAlarm"), want, TimeUnit.Hours);
                    sFloWaits[FloKey(s)] = left = want;
                }
                if (left < 1.5f) soon++;
                if (!save && sFloWaits.TryGetValue(FloKey(s), out was)) { if (Math.Abs(left - (was - (now - sFloSaved))) < 0.2f) kept++; else anew++; }
            }
            string line = spawners + " spawners, " + lying + " objects lying, " + soon + " spawners due within 1.5 hours, game hours since the save " + (now - sFloSaved).ToString("0.0");
            if (save) { r["noted"] = sFloWaits.Count; r["line"] = "spawner census before the save: " + line; if (sFloWaits.Count == 0) throw new McpException("no waiting spawner with a wait of 5 hours or more"); return r; }
            r["line"] = "spawner census (switch " + (ModOn("spawnerwaitload") == true ? "on" : "off") + "): " + line + ", waits kept " + kept + ", started anew " + anew + "; verdict: " + (kept == 0 && anew > 0 ? "BROKEN" : kept > 0 && anew * 20 <= kept ? "FIXED" : "NOBUG");
            return r;
        }

        static object FloRun(Args a, int part)
        {
            RequireLive();
            string sw = kFloSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FloUndo(); sFloSet = true; FloSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFloSet; FloUndo(); return r; }
            if (op == "do") return FloDo(a.Str("what"), r);  // the save test has no setup
            if (!sFloSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114508) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFloBase = (int[])c.Clone(); FloTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFloBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFloWould[part];
            int would = c[ws] - sFloBase[ws], fixd = c[ws + 1] - sFloBase[ws + 1], err = c[ws + 2] - sFloBase[ws + 2];
            bool bug;
            string detail = FloRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FloSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFloSwitch[part];
            switch (sw)
            {
                case "storebuffload":
                {
                    sFloA = FloPick(); sFloB = FloPick(sFloA);
                    foreach (Sim s in new Sim[] { sFloA, sFloB }) s.BuffManager.RemoveElement(BuffNames.Scared);
                    break;
                }
                case "resortweddingload":
                {
                    // a home without a resort; where the active Sim is does not matter
                    sFloLot = null;
                    foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsResidentialLot && l.Household != null && l.ResortManager == null) { sFloLot = l; break; }
                    if (sFloLot == null) throw new McpException("setup: no home without a resort in this world");
                    foreach (Lot l in LotManager.AllLots) if (l.ResortManager != null && l.GetObjects<IWeddingArch>().Length > 0) throw new McpException("a real resort with an arch is in this world");
                    GameObject arch = null;
                    foreach (string n in new string[] { "weddingArchTraditional", "weddingArchModern" })
                    {
                        GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n, ProductVersion.EP4) as GameObject;
                        if (g is IWeddingArch) { arch = g; break; }
                        if (g != null) g.Destroy();
                    }
                    sFloArch = arch;
                    if (!(arch is IWeddingArch)) throw new McpException("no wedding arch");
                    if (!GlobalFunctions.PlaceAtGoodLocation(arch, new World.FindGoodLocationParams(sFloLot.EntryPoint()), false) || arch.LotCurrent != sFloLot) throw new McpException("setup: no place for the arch on the test lot");
                    break;
                }
                case "spawnerwaitload":
                {
                    foreach (ObjectSpawner s in Sims3.Gameplay.Queries.GetObjects<ObjectSpawner>())
                        if (s != null && !s.HasBeenDestroyed && s.LotCurrent != null && s.TuningObjectSpawner != null && s.TuningObjectSpawner.SpawnFrequency[0] >= 5f && FloWait(s) > 0f) { sFloSpawner = s; break; }
                    if (sFloSpawner == null) throw new McpException("no waiting spawner with a wait of 5 hours or more");
                    sFloWas = FloWait(sFloSpawner);
                    r["left_hours"] = sFloWas;
                    break;
                }
            }
        }

        static void FloTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFloSwitch[part];
            switch (sw)
            {
                case "storebuffload":
                {
                    List<AlarmHandle> a = FloAlarms(sFloA), b = FloAlarms(sFloB);
                    FloMoodlet("Sims3.Store.Objects.SaunaClassic+SportsStarWorkout", sFloA);
                    if (FloAlarms(sFloA).Count != a.Count + 1) throw new McpException("the sauna moodlet did not start its alarm (moodlet refused)");
                    FloDrop(sFloA, a);  // a load: the moodlet and its handle are there, the alarm is not
                    FloPass();
                    int sauna = FloAlarms(sFloA).Count - a.Count;
                    sFloA.BuffManager.RemoveElement(BuffNames.Scared);
                    FloDrop(sFloA, a);
                    FloMoodlet("Sims3.Store.Objects.SpellBook+CursedBuffStore", sFloA, sFloB);
                    int one = FloAlarms(sFloA).Count - a.Count, two = FloAlarms(sFloB).Count - b.Count;
                    FloDrop(sFloA, a); FloDrop(sFloB, b);
                    AlarmHandle other = FloOtherGame(sFloA);
                    FloPass();
                    AlarmManager.Global.RemoveAlarm(other);
                    int again = FloAlarms(sFloA).Count - a.Count + FloAlarms(sFloB).Count - b.Count;
                    sFloBug = sauna != 1 || one != 1 || two != 1 || again != 2;
                    sFloWhat = "running effects: sauna moodlet after a load " + sauna + " of 1, two cursed Sims " + (one + two) + " of 2, the two after a load " + again + " of 2";
                    break;
                }
                case "resortweddingload":
                {
                    Type t = typeof(ResortManager);
                    float now = SimClock.HoursPassedOfDay;
                    if (now > 21f || now < 1f) throw new McpException("too close to midnight for this test");
                    object early = FloGet(null, t, "kNPCWeddingEarliestHourOfDay"), late = FloGet(null, t, "kNPCWeddingLatestHourOfDay"), plan = FloGet(null, t, "kUpkeepTime"), chance = FloGet(null, t, "kNPCWeddingChance");
                    ResortManager m = new ResortManager(sFloLot);
                    AlarmHandle none = AlarmHandle.kInvalidHandle;
                    try
                    {
                        sFloLot.ResortManager = m;
                        int hour = (int)now + 2;  // for the test the day was planned at midnight and the wedding is in one to two hours
                        FloSet(null, t, "kUpkeepTime", 0f); FloSet(null, t, "kNPCWeddingChance", 1f);
                        FloSet(null, t, "kNPCWeddingEarliestHourOfDay", hour); FloSet(null, t, "kNPCWeddingLatestHourOfDay", hour);
                        ((FloVoidFn)FloFn(typeof(FloVoidFn), m, t, "WeddingArchUpdate"))();
                        float first = FloWed(m);
                        if (first <= 0f) throw new McpException("EA's daily planning set no wedding");
                        FloUnwed(m);
                        FloPass();  // a load before the wedding
                        float ahead = FloWed(m);
                        FloUnwed(m);
                        FloSet(null, t, "kNPCWeddingEarliestHourOfDay", (int)now); FloSet(null, t, "kNPCWeddingLatestHourOfDay", (int)now);
                        FloPass();  // a load after the wedding
                        float past = FloWed(m);
                        sFloBug = ahead <= 0f || Math.Abs(ahead - first) > 0.1f || past > 0f;
                        sFloWhat = "a wedding planned in " + first.ToString("0.0") + " hours: after a load in " + ahead.ToString("0.0") + " hours (0.0 = none), after a load later that day in " + past.ToString("0.0") + " hours";
                    }
                    finally
                    {
                        FloUnwed(m);
                        sFloLot.ResortManager = null;
                        FloSet(null, t, "kUpkeepTime", plan); FloSet(null, t, "kNPCWeddingChance", chance);
                        FloSet(null, t, "kNPCWeddingEarliestHourOfDay", early); FloSet(null, t, "kNPCWeddingLatestHourOfDay", late);
                    }
                    break;
                }
                case "spawnerwaitload":
                {
                    AlarmManager am = sFloSpawner.LotCurrent.AlarmManager;
                    sFloOld = (AlarmHandle)FloGet(sFloSpawner, typeof(ObjectSpawner), "mSpawnNewObjectAlarm");
                    am.SetNewAlarmTime(sFloOld, 3f, TimeUnit.Hours);
                    FloSet(sFloSpawner, typeof(ObjectSpawner), "mSpawnNewObjectAlarm", AlarmHandle.kInvalidHandle);  // a load: the handle is not saved
                    ((FloVoidFn)FloFn(typeof(FloVoidFn), sFloSpawner, typeof(ObjectSpawner), "UpdateSpawnAlarm"))();
                    float left = FloWait(sFloSpawner);
                    bool twice = am.SetAlarmType(sFloOld, AlarmType.NeverPersisted);
                    sFloBug = Math.Abs(left - 3f) > 0.1f || twice;
                    sFloWhat = "a spawner with 3.0 hours left: after its load " + left.ToString("0.0") + " hours, a second alarm beside it " + twice;
                    break;
                }
            }
        }

        static string FloRead(int part, out bool bug)
        {
            bug = sFloBug;
            return sFloWhat;
        }

        static void FloUndo()
        {
            foreach (Sim s in new Sim[] { sFloA, sFloB }) if (s != null && !s.HasBeenDestroyed) s.BuffManager.RemoveElement(BuffNames.Scared);
            if (sFloArch != null && !sFloArch.HasBeenDestroyed) sFloArch.Destroy();
            if (sFloSpawner != null && !sFloSpawner.HasBeenDestroyed && sFloBase != null)
            {
                AlarmManager am = sFloSpawner.LotCurrent.AlarmManager;
                AlarmHandle own = (AlarmHandle)FloGet(sFloSpawner, typeof(ObjectSpawner), "mSpawnNewObjectAlarm");
                if (own != sFloOld) am.RemoveAlarm(sFloOld);
                am.SetNewAlarmTime(own, sFloWas, TimeUnit.Hours);
            }
            sFloA = null; sFloB = null; sFloLot = null; sFloArch = null; sFloSpawner = null; sFloBug = false; sFloWhat = null;
            sFloSet = false; sFloBase = null;
        }
    }
}
