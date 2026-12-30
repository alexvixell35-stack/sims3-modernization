using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12568. Each op is one step.
    // honeyquality_force: EA's own ProduceHoney fills a bee box that is never placed. run = bees 92 and 30 happy, control = 99 happy
    //   (Perfect in both arms).
    // balloonnames_force: EA's own Sim.CreateBalloon for the three conversations. run = the three names, control = a conversation whose
    //   name is right in the table.
    // Lines: "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "<switch> control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        const int kFtsdgnHoney = 120582, kFtsdgnBalloon = 120585;
        const BindingFlags kFtsdgnAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        delegate void FtsdgnMake();  // BeekeepingBox.ProduceHoney

        static void RegisterForceTableSlips()
        {
            Dispatcher.Register("honeyquality_force", ForceHoneyquality);
            Dispatcher.Register("balloonnames_force", ForceBalloonnames);
        }

        static object ForceHoneyquality(Args a)
        {
            RequireLive();
            return FtsdgnRun(a, "honeyquality", "HoneyqualityCheck", kFtsdgnHoney);
        }

        static object ForceBalloonnames(Args a)
        {
            RequireLive();
            return FtsdgnRun(a, "balloonnames", "BalloonnamesCheck", kFtsdgnBalloon);
        }

        static object FtsdgnRun(Args a, string sw, string check, int slot)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFtsdgnBalloon + 2) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            MethodInfo m = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                if (t != null) m = t.GetMethod(check, BindingFlags.Static | BindingFlags.Public);
            }
            if (m == null) throw new McpException("setup: Ts3Fixes.Fixes." + check + " not found");
            bool control = op == "control", bug, right;
            int would = c[slot], fix = c[slot + 1], err = c[slot + 2];
            m.Invoke(null, new object[] { "apply" });  // the switch was set a moment ago; the tables follow it only at start and at a world load
            if (control) { would = c[slot]; fix = c[slot + 1]; }
            string what = slot == kFtsdgnHoney ? FtsdgnHoney(control, out bug, out right) : FtsdgnBalloon(control, out bug, out right);
            would = c[slot] - would; fix = c[slot + 1] - fix; err = c[slot + 2] - err;
            bool on = ModOn(sw) == true;
            string tail = what + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            Dictionary<string, object> r = Util.Obj();
            if (control) r["line"] = sw + " control, switch " + (on ? "on" : "off") + ": " + tail + (right && would == 0 && fix == 0 && err == 0 ? "OK" : "WRONG");
            else r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + tail
                + (err != 0 ? "NOBUG" : !on && bug && would == 1 && fix == 0 ? "BROKEN" : on && right && would == 0 && fix == 1 ? "FIXED" : "NOBUG");
            return r;
        }

        // ---- honeyquality ----
        static string FtsdgnHoney(bool control, out bool bug, out bool right)
        {
            if (control)
            {
                Quality top = FtsdgnJar(99f);
                bug = false; right = top == Quality.Perfect;
                return "bees 99 happy: " + top;
            }
            Quality high = FtsdgnJar(92f), low = FtsdgnJar(30f);
            bug = high == Quality.Excellent && low == Quality.Foul;
            right = high == Quality.Outstanding && low == Quality.Bad;
            return "bees 92 happy: " + high + ", 30 happy: " + low;
        }

        static Quality FtsdgnJar(float happy)
        {
            BeekeepingBox box = new BeekeepingBox();  // never placed, never given to the world
            FieldInfo level = typeof(BeekeepingBox).GetField("mHappinessLevel", kFtsdgnAll), store = typeof(BeekeepingBox).GetField("mStoredHoneyInfo", kFtsdgnAll);
            MethodInfo make = typeof(BeekeepingBox).GetMethod("ProduceHoney", kFtsdgnAll, null, Type.EmptyTypes, null);
            if (level == null || store == null || make == null) throw new McpException("setup: BeekeepingBox members not found");
            level.SetValue(box, happy);
            ((FtsdgnMake)Delegate.CreateDelegate(typeof(FtsdgnMake), box, make))();  // bind-ok: typed delegate; beehivealarm hooks this method and runs EA's body inside
            IList jars = store.GetValue(box) as IList;
            if (jars == null || jars.Count != 1) throw new McpException("setup: no jar made");
            return (Quality)jars[0].GetType().GetField("Quality").GetValue(jars[0]);
        }

        // ---- balloonnames ----
        static string FtsdgnBalloon(bool control, out bool bug, out bool right)
        {
            Sim sim = null;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
                if (s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription != null && s.SimDescription.TeenOrAbove) { sim = s; break; }
            if (sim == null) throw new McpException("setup: no Sim in the world");
            string[] names = control ? new string[] { "Dare To Divide By Zero" } : new string[] { "Complain About Roommate", "Dare To Rant About Death", "Servo Cheer Up" };
            int shown = 0;
            foreach (string name in names)
            {
                ThoughtBalloonManager.BalloonData b = sim.CreateBalloon(name, null, null, ThoughtBalloonTypes.kSpeechBalloon, ThoughtBalloonPriority.High, ThoughtBalloonDuration.Medium,
                    ThoughtBalloonCooldown.None, ThoughtBalloonAxis.kNeutral, false, ThoughtBalloonFlags.None);
                if (b != null && !string.IsNullOrEmpty(b.LowIcon)) shown++;
            }
            bug = shown == 0;
            right = shown == names.Length;
            return (control ? "conversation spelled right" : "three conversations") + ", bubble has a picture " + shown + " of " + names.Length;
        }
    }
}
