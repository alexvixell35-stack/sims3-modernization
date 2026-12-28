using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repros for docs/12569. Each op is one step.
    // vaulthistory_force: one round of EA's history lesson loop for the selected Sim, with a story due; reads the notice that comes. The town is
    //   given by EA's CheatOverrideCurrentWorld: run = Moonlight Falls, control = Sunset Valley.
    // photohome_force: asks EA's Reminisce whether a photo is one of home. run = the Sim's home town, control = France and Sunset Valley.
    // comboconvict_force: a drill hole on the lot of a combined building with a police station; EA's OnDrillingComplete, then the wait is over at
    //   once. run = that lot, control = a lot without police. Needs such a town (Moonlight Falls). Hole and convicts are taken away again.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFtdVault = 120588, kFtdPhoto = 120591, kFtdConvict = 120594;
        const BindingFlags kFtdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        delegate void FtdLoop(StateMachineClient smc, InteractionInstance.LoopData data);  // TakeHistoryLesson.ProcessLoop
        delegate bool FtdHome();  // Reminisce.GameUtils_IsBaseWorld
        delegate bool FtdRing(DrillHole hole);  // Fixes.ComboconvictRing

        static void RegisterForceTownDetails()
        {
            Dispatcher.Register("vaulthistory_force", ForceVaulthistory);
            Dispatcher.Register("photohome_force", ForcePhotohome);
            Dispatcher.Register("comboconvict_force", ForceComboconvict);
        }

        static object ForceVaulthistory(Args a) { RequireLive(); return FtdRun(a, "vaulthistory", kFtdVault); }
        static object ForcePhotohome(Args a) { RequireLive(); return FtdRun(a, "photohome", kFtdPhoto); }
        static object ForceComboconvict(Args a) { RequireLive(); return FtdRun(a, "comboconvict", kFtdConvict); }

        static object FtdRun(Args a, string sw, int slot)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFtdConvict + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            bool control = op == "control", on = ModOn(sw) == true, bug, right;
            int would = c[slot], fix = c[slot + 1], err = c[slot + 2];
            string what = slot == kFtdVault ? FtdVault(control, out bug, out right) : slot == kFtdPhoto ? FtdPhoto(control, out bug, out right) : FtdConvicts(control, on, out bug, out right);
            would = c[slot] - would; fix = c[slot + 1] - fix; err = c[slot + 2] - err;
            string tail = what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            Dictionary<string, object> r = Util.Obj();
            if (control) r["line"] = sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == 1 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        // ---- vaulthistory ----
        static string FtdVault(bool control, out bool bug, out bool right)
        {
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null) throw new McpException("setup: no Sim is selected");
            Type lesson = typeof(VaultOfAntiquity).GetNestedType("TakeHistoryLesson", kFtdAll);
            FieldInfo def = lesson == null ? null : lesson.GetField("Singleton", kFtdAll), last = lesson == null ? null : lesson.GetField("mTimeThatLastEventTriggered", kFtdAll);
            MethodInfo loop = lesson == null ? null : lesson.GetMethod("ProcessLoop", kFtdAll);
            if (def == null || last == null || loop == null) throw new McpException("setup: TakeHistoryLesson members not found");
            InteractionInstance i = ((InteractionDefinition)def.GetValue(null)).CreateInstance(new VaultOfAntiquity(), sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            last.SetValue(i, new DateAndTime(SimClock.CurrentTicks - SimClock.ConvertToTicks(60f, TimeUnit.Minutes)));
            List<object> before = FtdNotices();
            WorldName town = GameUtils.CheatOverrideCurrentWorld;
            string text = null;
            bool falls = false, general = false;
            try
            {
                GameUtils.CheatOverrideCurrentWorld = control ? WorldName.SunsetValley : WorldName.MoonlightFalls;
                ((FtdLoop)Delegate.CreateDelegate(typeof(FtdLoop), i, loop))(null, new InteractionInstance.LoopData());  // bind-ok: typed delegate on the hooked method
            }
            finally { GameUtils.CheatOverrideCurrentWorld = town; }
            foreach (object n in FtdNotices())
            {
                if (before.Contains(n)) continue;  // other notices may come in the same moment
                string one = ((StyledNotification.Format)FtdField(n.GetType(), "mFormat").GetValue(n)).mText;
                text = (text == null ? "" : text + " | ") + FtdShort(one);
                if (FtdStory(one, "VaultMoonlightFallsHistoryTNS", sim)) falls = true;
                if (FtdStory(one, "VaultGenericHistoryTNS", sim)) general = true;
            }
            bug = general && !falls;
            right = control ? general && !falls : falls && !general;
            return "history lesson in " + (control ? "Sunset Valley" : "Moonlight Falls") + ": " + (text == null ? "no story" : falls ? "a Moonlight Falls story" : general ? "a general story"
                : "some other text (" + text + "), expected (" + FtdShort(Localization.LocalizeString(new bool[] { sim.IsFemale }, "Gameplay/Excel/Notifications/Notifications:VaultGenericHistoryTNS0", sim)) + ")");
        }

        static string FtdShort(string s) { return s == null ? "null" : s.Length > 70 ? s.Substring(0, 70) : s; }

        // EA has more than one text for each story and picks one by chance.
        static bool FtdStory(string text, string name, Sim sim)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int k = 0; k < 40; k++)
                for (int n = 0; n < 5; n++)
                    if (Localization.LocalizeString(new bool[] { sim.IsFemale }, "Gameplay/Excel/Notifications/Notifications:" + name + n, sim) == text) return true;
            return false;
        }

        static FieldInfo FtdField(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, kFtdAll);
                if (f != null) return f;
            }
            throw new McpException("setup: field " + name + " not found");
        }

        static List<object> FtdNotices()
        {
            List<object> all = new List<object>();
            NotificationManager.Load();  // a fresh town may not have it yet; EA's call does nothing when it is there
            if (NotificationManager.Instance == null) throw new McpException("setup: no notification manager");
            IDictionary d = (IDictionary)FtdField(typeof(NotificationManager), "mNotifications").GetValue(NotificationManager.Instance);
            foreach (IList l in d.Values) foreach (object n in l) all.Add(n);
            return all;
        }

        // ---- photohome ----
        static string FtdPhoto(bool control, out bool bug, out bool right)
        {
            Sim sim = null;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.SimDescription == null || !s.SimDescription.TeenOrAbove) continue;
                WorldName h = s.SimDescription.HomeWorld;
                if (h != WorldName.Undefined && h != WorldName.SunsetValley && h != WorldName.RiverView && h != WorldName.France) { sim = s; break; }
            }
            if (sim == null) throw new McpException("setup: no Sim from a town other than Sunset Valley and Riverview");
            if (!control)
            {
                bool home = FtdAsk(sim, sim.SimDescription.HomeWorld);
                bug = !home; right = home;
                return "a photo of the home town is " + (home ? "" : "not ") + "one of home";
            }
            bool abroad = FtdAsk(sim, WorldName.France), valley = FtdAsk(sim, WorldName.SunsetValley);
            bug = false; right = !abroad && valley;
            return "a photo of France is " + (abroad ? "" : "not ") + "one of home, of Sunset Valley " + (valley ? "" : "not ") + "one of home";
        }

        static bool FtdAsk(Sim sim, WorldName town)
        {
            Photograph photo = new Photograph();  // never placed
            FtdField(typeof(Photograph), "mWorldOfOrigin").SetValue(photo, town);
            Reminisce look = new Reminisce();
            look.Actor = sim;
            look.Target = photo;
            MethodInfo m = typeof(Reminisce).GetMethod("GameUtils_IsBaseWorld", kFtdAll);
            if (m == null) throw new McpException("setup: Reminisce.GameUtils_IsBaseWorld not found");
            return ((FtdHome)Delegate.CreateDelegate(typeof(FtdHome), look, m))();  // bind-ok: typed delegate on the hooked method
        }

        // ---- comboconvict ----
        static string FtdConvicts(bool control, bool on, out bool bug, out bool right)
        {
            Sim driller = PlumbBob.SelectedActor;
            if (driller == null) throw new McpException("setup: no Sim is selected");
            Lot police = null, other = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot) continue;
                bool part = false;
                foreach (ComboRabbitHole combo in l.GetObjects<ComboRabbitHole>())
                    foreach (RabbitHole p in combo.ContainedRabbitholes.Keys) if (p is PoliceStation) part = true;
                if (part && l.GetObjects<PoliceStation>().Length == 0) police = l;
                else if (!part && other == null && l.GetObjects<RabbitHole>().Length == 0) other = l;
            }
            Lot at = control ? other : police;
            if (at == null) throw new McpException(control ? "setup: no lot without a building of this kind" : "setup: no combined building with a police station in this town");
            Vector3 pos = at.Position;
            pos.y = World.GetTerrainHeight(pos.x, pos.z);
            DrillHole hole = Sims3.Gameplay.GlobalFunctions.CreateObject("minerHole", ProductVersion.EP2, pos, 0, Vector3.UnitZ, null, null) as DrillHole;
            if (hole == null) throw new McpException("setup: no drill hole made");
            Dictionary<ulong, bool> known = new Dictionary<ulong, bool>();
            foreach (SimDescription d in Household.NpcHousehold.AllSimDescriptions) known[d.SimDescriptionId] = true;
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int convicts = 0, set = c[kFtdConvict + 1];
            try
            {
                if (hole.LotCurrent != at) throw new McpException("setup: the hole does not stand on the lot");
                hole.OnDrillingComplete(driller);
                bool waits = c[kFtdConvict + 1] > set, ea = ((AlarmHandle)FtdField(typeof(DrillHole), "mConvictAlarm").GetValue(hole)) != AlarmHandle.kInvalidHandle;
                if (ea) throw new McpException("setup: EA's own alarm runs, so a police station stands there itself");
                if (waits) FtdRingNow(hole);
                foreach (SimDescription d in new List<SimDescription>(Household.NpcHousehold.AllSimDescriptions))
                {
                    if (known.ContainsKey(d.SimDescriptionId)) continue;
                    convicts++;
                    if (d.CreatedSim != null) d.CreatedSim.Destroy();
                    d.Dispose();
                }
            }
            finally { hole.Destroy(); }
            bool some = convicts >= DrillHole.kConvictsToSpawn[0] && convicts <= DrillHole.kConvictsToSpawn[1] && convicts > 0;
            bug = convicts == 0;
            right = control ? convicts == 0 : some;
            return "hole on " + (control ? "a lot without police" : "the lot of a combined building with police") + ": " + (convicts == 0 ? "no convicts" : some ? "convicts climb out" : convicts + " convicts");
        }

        static void FtdRingNow(DrillHole hole)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod("ComboconvictRing", BindingFlags.Static | BindingFlags.Public);
                if (m == null) continue;
                if (!((FtdRing)Delegate.CreateDelegate(typeof(FtdRing), m))(hole)) throw new McpException("setup: the hole is in use");  // bind-ok: our own static method
                return;
            }
            throw new McpException("setup: Fixes.ComboconvictRing not found");
        }
    }
}
