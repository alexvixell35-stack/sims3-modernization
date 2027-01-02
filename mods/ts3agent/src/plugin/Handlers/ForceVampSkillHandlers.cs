using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.SimIFace.Weather;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6600 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). One NPC adult
    // without an occult is made a vampire for the test; the number read is EA's Painting gain modifier against its value at setup.
    //   vampsleepyskill_force: trigger gives the vampire Sleepy (Slow, -3), cures it and takes Sleepy off. BROKEN = -3 left.
    //   vampnightskill_force:  trigger runs EA's SunsetCallback, writes the skills with EA's ExportContent (into memory, as a
    //                          library save does) and runs SunriseCallback. BROKEN = -1 left.
    //     op dark in place of trigger: the same export, of the vampire without its body, in the morning hour that the winter sky keeps dark
    //                          after the fixed sunrise, once without and once with the night share. Nothing of the share may be in what is
    //                          written. With darkisnight (docs/12702) in the build EA's IsNightTime says yes in that hour; the line names it.
    //   vampnightlate_force:   at night, the Sim has Too Much Sun when it becomes a vampire, so EA gives no night benefits; trigger
    //                          takes the moodlet off. BROKEN = still no night benefits after the wait.
    // undo cures the NPC, takes the moodlets off and puts its skill modifier table back.
    public static partial class Handlers
    {
        static readonly string[] kVskSwitch = { "vampsleepyskill", "vampnightskill", "vampnightlate" };
        const int kVskFirst = 55000;  // would / fixed / errors, three slots a switch
        const BindingFlags kVskAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sVskTable = typeof(SkillManager).GetField("mSkillModifiers", kVskAll);

        static void RegisterForceVampSkill()
        {
            Dispatcher.Register("vampsleepyskill_force", delegate (Args a) { return ForceVsk(a, 0); });
            Dispatcher.Register("vampnightskill_force", delegate (Args a) { return ForceVsk(a, 1); });
            Dispatcher.Register("vampnightlate_force", delegate (Args a) { return ForceVsk(a, 2); });
        }

        static Sim sVskSim;
        static Dictionary<SkillNames, float> sVskOld;
        static float sVskStart;
        static bool sVskDone, sVskBroken, sVskOk;
        static string sVskDetail;
        static int[] sVskBase;

        static int[] VskCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 55008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A living NPC adult without any occult, on a lot.
        static Sim VskPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.BuffManager.HasAnyElement(BuffNames.Exhausted, BuffNames.Sparkly) && !s.HasBuffsToPreventSleepiness()) return s;
            return null;
        }

        static float VskGain() { return sVskSim.SkillManager.GetSkillGainModifier(SkillNames.Painting) - sVskStart; }

        static AlarmTimerCallback VskCall(OccultVampire o, string method)
        {
            MethodInfo m = typeof(OccultVampire).GetMethod(method, kVskAll, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("force: OccultVampire." + method + " not found");
            return (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), o, m);  // bind-ok: EA's concrete private method
        }

        const string kVskOther = "darkisnight";  // another fix (docs/12702); a build without it answers false
        const uint kVskNames = 167835000u, kVskSums = 167835005u;  // where SkillManager.ExportSkillGainMods writes its table
        static readonly FieldInfo sVskBody = typeof(SimDescription).GetField("mSim", kVskAll);

        // EA's ExportContent into memory, as a library save does; returns the bytes.
        static byte[] VskExport(SkillManager m)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                PropertyStreamWriter w = new PropertyStreamWriter();
                w.Open(new BinaryWriter(ms));
                m.ExportContent(new ResKeyTable(), new ObjectIdTable(), w);
                w.Close();
                return ms.ToArray();
            }
        }

        // The Painting sum in the written table, for the Sim without its body.
        static float VskWritten()
        {
            SimDescription d = sVskSim.SimDescription;
            byte[] b;
            sVskBody.SetValue(d, null);
            try { b = VskExport(d.SkillManager); }
            finally { sVskBody.SetValue(d, sVskSim); }
            PropertyStreamReader read = new PropertyStreamReader();
            if (!read.Open(new BinaryReader(new MemoryStream(b)))) throw new McpException("force: the written skills could not be read");
            ushort[] names;
            float[] sums;
            read.ReadUint16(kVskNames, out names);
            read.ReadFloat(kVskSums, out sums);
            for (int i = 0; names != null && sums != null && i < names.Length && i < sums.Length; i++)
                if (names[i] == (ushort)SkillNames.Painting) return sums[i];
            return 0f;
        }

        // Sky, clock and body are put back before the step ends; nothing else runs in between.
        static void VskDark(OccultVampire o, string sw)
        {
            if (sVskBody == null) throw new McpException(sw + "_force: SimDescription.mSim not found");
            bool other = ModOn(kVskOther) == true;
            if (!Sims3.Gameplay.Seasons.SeasonsManager.Enabled) throw new McpException(sw + "_force: Seasons is off, no dark winter morning");
            WeatherSettings w = WeatherControl.Settings;
            float wasRise = w.SunriseOffsetTime, wasSet = w.SunsetOffsetTime, rise = World.GetSunriseTime();
            long clock = SimClock.TicksAdvanced;
            float start = 0f, without, with;
            bool game, hours;
            if (sVskOld != null) sVskOld.TryGetValue(SkillNames.Painting, out start);
            try
            {
                WeatherControl.SetSunriseAndSunsetTimeOffsets(2f, -2.5f);  // EA's winter; the script's copy only
                SimClock.TicksAdvanced += SimClock.ConvertToTicks((rise + 1f - SimClock.HoursPassedOfDay + 24f) % 24f, TimeUnit.Hours);
                game = SimClock.IsNightTime();
                hours = SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, World.GetSunsetTime(), rise);
                without = (float)Math.Round(VskWritten() - start, 2);
                VskCall(o, "SunsetCallback")();
                with = (float)Math.Round(VskWritten() - start, 2);
                VskCall(o, "SunriseCallback")();
            }
            finally
            {
                SimClock.TicksAdvanced = clock;
                WeatherControl.SetSunriseAndSunsetTimeOffsets(wasRise, wasSet);
            }
            // the case stands when the fixed hours say day, and IsNightTime says night exactly when the other fix is on
            bool stands = !hours && game == other;
            sVskBroken = stands && without == 0f && with > 0f;
            sVskOk = stands && without == 0f && with == 0f;
            sVskDetail = kVskOther + " in the build and on " + other + ", dark morning: IsNightTime " + game + ", fixed hours " + hours
                + "; night share written for a vampire without a body: by day " + without + ", left from the night " + with;
        }

        static object ForceVsk(Args a, int part)
        {
            RequireLive();
            string sw = kVskSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sVskSim != null; VskUndo(); return r; }
            if (op == "setup")
            {
                VskUndo();
                if (sVskTable == null) throw new McpException(sw + "_force: SkillManager.mSkillModifiers not found");
                if (SimClock.IsNightTime() != (part == 2)) throw new McpException(sw + "_force: wrong time of day (the repro's clock_hour step sets it)");
                sVskSim = VskPick();
                if (sVskSim == null) throw new McpException(sw + "_force: no adult NPC without an occult on a lot");
                Dictionary<SkillNames, float> t = sVskTable.GetValue(sVskSim.SkillManager) as Dictionary<SkillNames, float>;
                sVskOld = t != null ? new Dictionary<SkillNames, float>(t) : null;
                sVskSim.BuffManager.RemoveElement(BuffNames.Sleepy);
                if (part == 2)
                {
                    sVskSim.BuffManager.AddElement(BuffNames.TooMuchSun, Origin.FromProlongedSunExposure);
                    if (!sVskSim.BuffManager.HasElement(BuffNames.TooMuchSun)) { VskUndo(); throw new McpException(sw + "_force: Too Much Sun was refused"); }
                }
                sVskStart = sVskSim.SkillManager.GetSkillGainModifier(SkillNames.Painting);
                if (!sVskSim.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) { VskUndo(); throw new McpException(sw + "_force: could not make the NPC a vampire for the test"); }
                if (VskGain() != 0f) { float g = VskGain(); VskUndo(); throw new McpException(sw + "_force: the new vampire already has a share (" + g + ")"); }
                r["sim"] = sVskSim.FullName; r["painting"] = sVskStart;
                return r;
            }
            if (sVskSim == null) throw new McpException(sw + "_force: run op setup first");
            OccultVampire o = sVskSim.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire;
            if (op == "dark" && part == 1)
            {
                if (o == null) throw new McpException(sw + "_force: the NPC is no vampire any more");
                sVskBase = (int[])VskCounters().Clone();
                VskDark(o, sw);
                sVskDone = true;
                return r;
            }
            if (op == "trigger")
            {
                if (o == null) throw new McpException(sw + "_force: the NPC is no vampire any more");
                sVskBase = (int[])VskCounters().Clone();
                sVskDone = true;
                if (part == 0)
                {
                    sVskSim.BuffManager.AddElement(BuffNames.Sleepy, Origin.None);
                    float slow = VskGain();
                    if (!sVskSim.BuffManager.HasElement(BuffNames.Sleepy)) throw new McpException(sw + "_force: Sleepy was refused");
                    sVskSim.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                    sVskSim.BuffManager.RemoveElement(BuffNames.Sleepy);
                    float left = VskGain();
                    sVskBroken = slow < 0f && left < 0f; sVskOk = slow < 0f && left == 0f;
                    sVskDetail = "gain change while Slow " + slow + ", after the cure " + left;
                }
                else if (part == 1)
                {
                    VskCall(o, "SunsetCallback")();
                    float night = VskGain();
                    VskExport(sVskSim.SkillManager);
                    float saved = VskGain();
                    VskCall(o, "SunriseCallback")();
                    float day = VskGain();
                    sVskBroken = night > 0f && day < 0f; sVskOk = night > 0f && saved == night && day == 0f;
                    sVskDetail = "gain change at night " + night + ", after a library save " + saved + ", next day " + day;
                }
                else sVskSim.BuffManager.RemoveElement(BuffNames.TooMuchSun);
                return r;
            }
            if (sVskBase == null || !sVskDone) throw new McpException(sw + "_force: run op trigger first");
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|dark (vampnightskill)|read|undo");
            if (part == 2)
            {
                bool got = o != null && o.AppliedNightBenefits && VskGain() > 0f;
                sVskBroken = !got; sVskOk = got;
                sVskDetail = "Too Much Sun over at night, night benefits " + got;
            }
            int[] c = VskCounters();
            int ws = kVskFirst + part * 3;
            int would = c[ws] - sVskBase[ws], fixd = c[ws + 1] - sVskBase[ws + 1], err = c[ws + 2] - sVskBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sVskBroken ? "BROKEN" : fixd > 0 && would == 0 && sVskOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sVskDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void VskUndo()
        {
            if (sVskSim != null && !sVskSim.HasBeenDestroyed)
            {
                sVskSim.BuffManager.RemoveElement(BuffNames.Sleepy);
                sVskSim.BuffManager.RemoveElement(BuffNames.TooMuchSun);
                if (sVskSim.OccultManager.HasOccultType(OccultTypes.Vampire)) sVskSim.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                sVskSim.InteractionQueue.CancelAllInteractions();
                sVskTable.SetValue(sVskSim.SkillManager, sVskOld);
            }
            sVskSim = null; sVskOld = null; sVskStart = 0f; sVskDone = false; sVskBroken = false; sVskOk = false; sVskDetail = null; sVskBase = null;
        }
    }
}
