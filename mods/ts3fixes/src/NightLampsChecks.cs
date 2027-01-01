using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Weather;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of NightLamps.cs (docs/12702). Real: EA's own night test, outdoor look of a vampire, lane, lamps and machines. Forced: the clock and
    // the winter numbers (the clock is put back in the same step), the lamp colours, the breaking. Test game only, never saved.
    public static partial class Fixes
    {
        delegate void NlRun();
        delegate string NlStep(string what, Sim me);

        static Sim sNlGuest;
        static int sNlSun;
        static float[] sNlHours;     // before the winter numbers: world sunrise, sunset, and the offsets the sky had
        static float[][] sNlSeasons; // EA's numbers of summer, fall and spring while winter's stand in for them
        static bool sNlMade7;  // did a vampire made at 7:00 get the powers of the night?
        static readonly List<GameObject> sNlMade = new List<GameObject>();
        static readonly List<LightGameObject> sNlOwnLamps = new List<LightGameObject>();  // the lot's own lamps and their colours before the test
        static readonly List<LightGameObject.LightColor> sNlOwnColors = new List<LightGameObject.LightColor>();

        public static object DarkIsNightCheck(string what) { return NlCheck("darkisnight", what, kNlNight, NlNightStep); }
        public static object BowlingLampsCheck(string what) { return NlCheck("bowlinglamps", what, kNlLamp, NlLampStep); }
        public static object BrokenFxCheck(string what) { return NlCheck("brokenfx", what, kNlFx, NlFxStep); }

        static object NlCheck(string sw, string what, int slot, NlStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += NlClean();
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else
                {
                    if (what == "force") for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static string NlClean()
        {
            for (int i = 0; i < sNlOwnLamps.Count; i++)
                if (sNlOwnLamps[i] != null && !sNlOwnLamps[i].HasBeenDestroyed) LightGameObject.SetColorLight(sNlOwnLamps[i], sNlOwnColors[i]);
            sNlOwnLamps.Clear();
            sNlOwnColors.Clear();
            int n = sNlMade.Count;
            foreach (GameObject o in sNlMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sNlMade.Clear();
            if (sNlGuest != null) { n++; if (!sNlGuest.HasBeenDestroyed) sNlGuest.Destroy(); }
            sNlGuest = null;
            NlSeasonsBack();
            sNlHours = null;
            return "taken away " + n + ", clean True";
        }

        static string NlWord(bool good, bool bad) { return "; verdict: " + (good ? "FIXED" : bad ? "BROKEN" : "UNEXPECTED"); }

        // ---- darkisnight ----
        // The clock at this hour with the full winter's numbers. The caller puts both back before the step ends.
        static void NlAt(float hour)
        {
            float d = hour - SimClock.HoursPassedOfDay;
            if (d < 0f) d += 24f;
            SimClock.TicksAdvanced += SimClock.ConvertToTicks(d, TimeUnit.Hours);
            sNlSky = -1;
        }

        // Every season gets the numbers of winter, so the season's own next update sends them to the engine, as on a winter day.
        static void NlAllWinter()
        {
            if (sNlSeasons != null) return;
            sNlSeasons = new float[][] { SeasonsManager.kSummerSunriseAndSunsetOffsets, SeasonsManager.kFallSunriseAndSunsetOffsets, SeasonsManager.kSpringSunriseAndSunsetOffsets };
            SeasonsManager.kSummerSunriseAndSunsetOffsets = SeasonsManager.kFallSunriseAndSunsetOffsets = SeasonsManager.kSpringSunriseAndSunsetOffsets = SeasonsManager.kWinterSunriseAndSunsetOffsets;
        }

        static void NlSeasonsBack()
        {
            if (sNlSeasons == null) return;
            SeasonsManager.kSummerSunriseAndSunsetOffsets = sNlSeasons[0];
            SeasonsManager.kFallSunriseAndSunsetOffsets = sNlSeasons[1];
            SeasonsManager.kSpringSunriseAndSunsetOffsets = sNlSeasons[2];
            sNlSeasons = null;
        }

        static bool NlSame(float a, float b) { return Math.Abs(a - b) < 0.05f; }

        delegate bool NlMindTest(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback);

        // May the vampire read this mind now? EA's own test of the interaction.
        static bool NlMind(Sim target)
        {
            NlMindTest t = (NlMindTest)Bind(typeof(NlMindTest), new Sim.VampireReadMind.Definition("", null, Sim.VampireReadMind.InformationType.Favorites), typeof(Sim.VampireReadMind.Definition).GetMethod("Test", kNlAny, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null));
            GreyedOutTooltipCallback why = null;
            return t(sNlGuest, target, false, ref why);
        }

        static ListenerAction NlInSun(Event e) { if (e.Actor == sNlGuest) sNlSun++; return ListenerAction.Keep; }

        static string NlNightStep(string what, Sim me)
        {
            if (!SeasonsManager.DEBUG_EnabledNoInstantiate) return "Seasons runs in this world False; verdict: SETUP";
            long clock = SimClock.TicksAdvanced;
            WeatherSettings w = WeatherControl.Settings;
            EventListener ear = null;
            try
            {
                float[] o = SeasonsManager.kWinterSunriseAndSunsetOffsets;
                float rise = World.GetSunriseTime(), set = World.GetSunsetTime();
                string sky = "world " + rise.ToString("F1") + "-" + set.ToString("F1") + ", winter sky " + (rise + o[0]).ToString("F1") + "-" + (set + o[1]).ToString("F1");
                if (o[0] < 1f || o[1] > -1f) return sky + ", winter is dark longer False; verdict: SETUP";
                if (what == "make")
                {
                    float[] first = sNlHours;  // the second arm keeps what the first one read: the sky may not be back yet
                    NlClean();
                    sNlHours = first ?? new float[] { rise, set, w.SunriseOffsetTime, w.SunsetOffsetTime };
                    if (NlSame(sNlHours[2], o[0]) || NlSame(sNlHours[3], o[1])) { sNlHours = null; return sky + ", another season than winter False; verdict: SETUP"; }
                    if (PizzaDelivery.Instance == null) return "pizza service False; verdict: SETUP";
                    WeatherControl.SetSunriseAndSunsetTimeOffsets(o[0], o[1]);  // the script's copy, for this step
                    NlAt(rise + 0.5f * o[0]);
                    sNlGuest = PizzaDelivery.Instance.CreateNpcSim(Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), me.LotHome.GetRandomPosition(false, true));
                    if (sNlGuest == null) return "test Sim made False; verdict: SETUP";
                    sNlGuest.Autonomy.IncrementAutonomyDisabled();
                    bool added = sNlGuest.SimDescription.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
                    OccultVampire v = sNlGuest.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire;
                    sNlMade7 = v != null && v.AppliedNightBenefits;
                    NlAllWinter();
                    return sky + "; vampire made True, ready " + (added && v != null);
                }
                if (sNlGuest == null || sNlGuest.HasBeenDestroyed || !sNlGuest.SimDescription.IsVampire || sNlHours == null) return "nothing was set up; verdict: SETUP";
                // the premise: the season has sent the winter hours to the engine since the last step, and the world's hours are still the same
                if (!NlSame(w.SunriseOffsetTime, o[0]) || !NlSame(w.SunsetOffsetTime, o[1])) return sky + ", sent by the season False (it has " + w.SunriseOffsetTime.ToString("F1") + " and " + w.SunsetOffsetTime.ToString("F1") + "); verdict: SETUP";
                sky += ", sent by the season True";
                if (!NlSame(rise, sNlHours[0]) || !NlSame(set, sNlHours[1])) return sky + ", world hours the same as before False (" + sNlHours[0].ToString("F1") + "-" + sNlHours[1].ToString("F1") + "); verdict: UNEXPECTED";
                sky += ", world hours the same as before True";
                Sim mind = null;
                foreach (Sim s in me.Household.Sims) if (s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsRobot && !s.SimDescription.IsVampire) { mind = s; break; }
                if (mind == null) return "a grown Sim in the family who is no vampire False; verdict: SETUP";
                if (!sNlGuest.IsOutside || OccultVampire.IsProtectedFromTheSun(sNlGuest)) return "the vampire is outside " + sNlGuest.IsOutside + ", without cover False; verdict: SETUP";
                ear = EventTracker.AddListener(EventTypeId.kVampireInSun, NlInSun);
                NlRun look = (NlRun)Bind(typeof(NlRun), new SimUpdate(sNlGuest), typeof(SimUpdate).GetMethod("CalculateSimEnvironmentScore", kNlAny));
                float[] at = { 12f, set + 0.5f * o[1], rise + 0.5f * o[0], set + 2f };
                string[] name = { "noon", "dark afternoon", "dark morning", "late evening" };
                bool[] night = new bool[4];
                bool[] sun = new bool[4];
                bool[] read = new bool[4];
                string line = sky;
                for (int i = 0; i < 4; i++)
                {
                    NlAt(at[i]);
                    night[i] = SimClock.IsNightTime();
                    read[i] = NlMind(mind);
                    sNlSun = 0;
                    look();
                    sun[i] = sNlSun > 0;
                    line += "; " + name[i] + ": night " + night[i] + ", vampire in the sun " + sun[i];
                }
                // what an alarm ends must still see the fixed hours
                NlAt(at[2]);
                sNlPlain++;
                bool plain;
                try { plain = SimClock.IsNightTime(); } finally { sNlPlain--; }
                line += "; fixed hours kept for the alarms " + (!plain && !sNlMade7);
                line += "; Read Mind offered: noon " + read[0] + ", dark afternoon " + read[1] + ", dark morning " + read[2] + ", late evening " + read[3];
                bool same = !night[0] && sun[0] && night[3] && !sun[3] && !plain && !sNlMade7 && !read[0] && !read[1] && !read[2] && read[3];
                return line + NlWord(same && night[1] && !sun[1] && night[2] && !sun[2], same && !night[1] && sun[1] && !night[2] && sun[2]);
            }
            finally
            {
                if (ear != null) EventTracker.RemoveListener(ear);
                if (what == "force") NlSeasonsBack();
                SimClock.TicksAdvanced = clock;
                WeatherControl.SetSunriseAndSunsetTimeOffsets(w.SunriseOffsetTime, w.SunsetOffsetTime);
                sNlSky = -1;
            }
        }

        // ---- bowlinglamps ----
        static GameObject NlLane(Lot home)
        {
            foreach (GameObject b in home.GetObjects<GameObject>()) if (b.GetType() == sNlLane && !sNlMade.Contains(b)) return b;
            return null;
        }

        static void NlLaneCall(GameObject lane, string name) { ((NlRun)Bind(typeof(NlRun), lane, sNlLane.GetMethod(name, kNlAny)))(); }

        static GameObject NlCopy(GameObject like, Vector3 pos)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey(), like.GetType().FullName, null) as GameObject;
            if (o == null || o.GetType() != like.GetType()) return null;
            sNlMade.Add(o);
            o.SetPosition(pos);
            o.AddToWorld();
            return o;
        }

        static void NlPaint()
        {
            LightGameObject[] l = NlThree();
            LightGameObject.SetColorLight(l[0], LightGameObject.LightColor.Blue);
            l[1].CustomColorRed = 0.2f; l[1].CustomColorGreen = 0.4f; l[1].CustomColorBlue = 0.6f;
            LightGameObject.SetColorLight(l[1], LightGameObject.LightColor.CustomColor);
            LightGameObject.SetColorLight(l[2], LightGameObject.LightColor.Default);
        }

        static LightGameObject[] NlThree() { return new LightGameObject[] { (LightGameObject)sNlMade[1], (LightGameObject)sNlMade[2], (LightGameObject)sNlMade[3] }; }

        static string NlColors()
        {
            LightGameObject[] l = NlThree();
            return l[0].Color + " " + l[1].Color + (l[1].CustomColorRed == 0.2f && l[1].CustomColorGreen == 0.4f && l[1].CustomColorBlue == 0.6f ? "" : "?") + " " + l[2].Color;
        }

        static string NlLampStep(string what, Sim me)
        {
            GameObject a = NlLane(me.LotHome);
            if (a == null) return "a lane on the home lot False; verdict: SETUP";
            if (what == "make")
            {
                NlClean();
                LightGameObject like = null;
                foreach (LightGameObject x in Sims3.Gameplay.Queries.GetObjects<LightGameObject>())
                    if (x.GetType().Name == "LightFloorLamp" || x.GetType().Name == "LightTableLamp" || x.GetType().Name == "LightOutdoor") { like = x; break; }
                if (like == null) return "a lamp to copy False; verdict: SETUP";
                foreach (LightGameObject x in NlLamps(a)) { sNlOwnLamps.Add(x); sNlOwnColors.Add(x.Color); }
                if (NlCopy(a, a.Position) == null) return "a second lane False; verdict: SETUP";
                for (int i = 0; i < 3; i++) if (NlCopy(like, a.Position) == null) return "a test lamp False; verdict: SETUP";
                return "ready True";
            }
            if (sNlMade.Count != 4) return "nothing was set up; verdict: SETUP";
            GameObject b = sNlMade[0];
            bool room = b.LotCurrent == a.LotCurrent && b.RoomId == a.RoomId;
            foreach (LightGameObject l in NlThree()) room &= l.LotCurrent == a.LotCurrent && l.RoomId == a.RoomId && !l.IsBlackLight;
            if (!room) return "all in one room False; verdict: SETUP";
            if (NlCosmic(a) || NlCosmic(b)) return "lanes not cosmic at the start False; verdict: SETUP";
            const string own = "Blue CustomColor Default", white = "White White White";
            NlPaint();
            string set = NlColors();
            NlLaneCall(a, "SetCosmicOff");  // EA does this at each load, reset and sale of a lane
            string night = NlColors();
            NlPaint();
            NlLaneCall(a, "SetCosmicOn");
            NlLaneCall(b, "SetCosmicOn");
            bool on = NlCosmic(a) && NlCosmic(b);
            string save = NlColors();
            NlLaneCall(a, "SetCosmicOff");
            int kept = PatchCounters()[kNlLamp + 3];
            NlLaneCall(b, "SetCosmicOff");
            string end = NlColors();
            string line = "set " + set + "; off at a lane that was not cosmic: " + night + "; two lanes cosmic " + on + ", a save would hold " + save
                + "; one off, purple kept " + (kept >= 3) + "; both off: " + end;
            bool ok = set == own && on;
            return line + NlWord(ok && night == own && save == own && end == own && kept >= 3, ok && night == white && end == white);
        }

        // ---- brokenfx ----
        static string NlFxStep(string what, Sim me)
        {
            KaraokeMachine k = null;
            ElectroDanceSphere s = null;
            foreach (KaraokeMachine x in Sims3.Gameplay.Queries.GetObjects<KaraokeMachine>()) if (x.LotCurrent == me.LotHome) { k = x; break; }
            foreach (ElectroDanceSphere x in Sims3.Gameplay.Queries.GetObjects<ElectroDanceSphere>()) if (x.LotCurrent == me.LotHome) { s = x; break; }
            if (k == null || s == null) return "on the home lot: karaoke machine " + (k != null) + ", dance sphere " + (s != null) + "; verdict: SETUP";
            bool good = true, bad = true;
            string line = "";
            foreach (GameObject o in new GameObject[] { k, s })
            {
                // the premise: the game's own start and stop can be read
                NlShow(o, false);
                bool off = NlShows(o);
                NlShow(o, true);
                bool on = NlShows(o);
                NlShow(o, false);
                bool off2 = NlShows(o);
                string name = o == k ? "karaoke machine" : "; dance sphere";
                if (off || !on || off2 || o.Repairable == null || o.Repairable.Broken)
                    return line + name + ": effect stopped " + !off + ", started " + on + ", stopped again " + !off2 + ", whole at the start " + (o.Repairable != null && !o.Repairable.Broken) + "; verdict: SETUP";
                o.Repairable.BreakObject();           // as a failed spell does
                bool broke = NlShows(o);
                if (!broke) NlShow(o, true);          // as use and a failed upgrade do
                o.Repairable.ForceRepaired(null);     // as an alien, a bot or a spell does
                bool repaired = o.Repairable.Broken, left = NlShows(o);
                o.Repairable.BreakObject();
                NlShow(o, false);
                if (o == k) k.OnStartup(); else s.OnStartup();  // what a load runs
                bool load = NlShows(o);
                o.Repairable.ForceRepaired(null);
                NlShow(o, false);
                line += name + " broken by a spell: shown " + broke + "; repaired " + !repaired + ": still shown " + left + "; loaded while broken: shown " + load;
                good &= broke && !repaired && !left && load;
                bad &= !broke && !repaired && left && !load;
            }
            return line + NlWord(good, bad);
        }
    }
}
