using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Decorations.Mimics;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.SimIFace.Weather;

namespace Ts3Fixes
{
    // Three EA bugs (docs/12702). Each ON by default, switches read per call.
    //   darkisnight  [123060-123062] Seasons moves the drawn sunrise and sunset (winter +2 h / -2.5 h); SimClock.IsNightTime asks for the world's
    //     fixed hours. A vampire heats up under a dark sky. The dark hours now count as night. The night only ever grows: nobody gets more sun.
    //     Left at EA's hours: what begins with IsNightTime and is ended by a once-a-day alarm at the fixed hour (sNlPlain below), and every reader of
    //     World.GetSunriseTime / GetSunsetTime (the alarms of vampires, werewolves, moon, car lights, hot tubs, shells...).
    //   bowlinglamps [123070-123073] BowlingLane.SetCosmic overwrites the colour of every lamp in the room: purple, then white, and white also when the
    //     lane never was cosmic. LightGameObject.Color keeps the lamp's own colour now; only what is drawn turns purple. The save holds EA's own field.
    //   brokenfx     [123080-123082] karaoke machine and dance sphere have the plain RepairableComponent, which neither starts nor stops their broken
    //     effect. Only their own repair action did. Now the component's OnBroken / OnRepaired do, and the step that makes the effects anew.
    //     Not here: EA's repair action also stops it when the repair was broken off (repairsmoke, docs/12292).
    public static partial class Fixes
    {
        const int kNlNight = 123060, kNlLamp = 123070, kNlFx = 123080;
        const BindingFlags kNlAny = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sNlKarFx = typeof(KaraokeMachine).GetField("mBrokenVfxHandle", kNlAny);
        static readonly FieldInfo sNlSphereFx = typeof(ElectroDanceSphere).GetField("mBrokenVFX", kNlAny);

        static Type sNlLane;         // BowlingLane, not public
        static FieldInfo sNlCosmic;  // BowlingLane.mIsCosmic

        static void ApplyDarkIsNight()
        {
            Type[] sim = new Type[] { typeof(Sim) };
            World.OnWorldQuitEventHandler -= NlWorldQuit;
            World.OnWorldQuitEventHandler += NlWorldQuit;
            // all six first: without one of them a state would begin in the dark morning and last until the next one
            bool ok = Patch(typeof(OccultVampire), "SetupInstantiatedSim", sim, typeof(NlVampHook), "SetupHook", "SetupOrig");
            ok &= Patch(typeof(OccultFairy), "SetupInstantiatedSim", sim, typeof(NlFairyHook), "SetupHook", "SetupOrig");
            ok &= Patch(typeof(OccultWerewolf), "SetupSimHandlers", Type.EmptyTypes, typeof(NlWolfHook), "SetupHook", "SetupOrig");
            ok &= Patch(typeof(SkillManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(NlSkillHook), "ExportHook", "ExportOrig");
            ok &= Patch(typeof(ChangingPainting), "SetGeoState", Type.EmptyTypes, typeof(NlPaintHook), "GeoHook", "GeoOrig");
            ok &= Patch(typeof(Sim.VampireReadMind.Definition), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(NlMindHook), "TestHook", "TestOrig");
            if (ok) Patch(typeof(SimClock), "IsNightTime", Type.EmptyTypes, typeof(NlNightHook), "NightHook", "NightOrig");
            else AppliedLog().Add("darkisnight: a caller that needs the fixed hours could not be hooked, EA's code stays");
        }

        // What is remembered belongs to the town that was played: the same lane in another save is another lane.
        static void NlWorldQuit(object sender, EventArgs e) { sNlSeen.Clear(); sNlSky = -1; }

        static void ApplyBowlingLamps()
        {
            World.OnWorldQuitEventHandler -= NlWorldQuit;
            World.OnWorldQuitEventHandler += NlWorldQuit;
            sNlLane = typeof(KaraokeMachine).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");
            sNlCosmic = sNlLane == null ? null : sNlLane.GetField("mIsCosmic", kNlAny);
            if (sNlLane == null || sNlCosmic == null) AppliedLog().Add("bowlinglamps: not found: BowlingLane.mIsCosmic");
            else Patch(sNlLane, "SetCosmic", new Type[] { typeof(bool) }, typeof(NlLaneHook), "CosmicHook", "CosmicOrig");
        }

        static void ApplyBrokenFx()
        {
            if (sNlKarFx == null || sNlSphereFx == null) AppliedLog().Add("brokenfx: not found: KaraokeMachine.mBrokenVfxHandle / ElectroDanceSphere.mBrokenVFX");
            else
            {
                Patch(typeof(RepairableComponent), "OnRepaired", new Type[] { typeof(IActor) }, typeof(NlRepairHook), "RepairedHook", "RepairedOrig");
                Patch(typeof(RepairableComponent), "OnBroken", new Type[] { typeof(Sim), typeof(bool) }, typeof(NlRepairHook), "BrokenHook", "BrokenOrig");
                Patch(typeof(KaraokeMachine), "SetEffects", Type.EmptyTypes, typeof(NlKaraokeHook), "EffectsHook", "EffectsOrig");
                Patch(typeof(ElectroDanceSphere), "OnStartup", Type.EmptyTypes, typeof(NlSphereHook), "StartupHook", "StartupOrig");
            }
        }

        // ---- darkisnight ---------------------------------------------------------------------------------------------------------
        static int sNlPlain;     // above 0: the caller at work gets EA's hours
        static int sNlSky = -1;  // the last answer: minute number * 2, + 1 when the sky adds to the night. One int, so never half written

        // Pure: does the drawn sky add this hour to the night? set / rise are the world's fixed hours.
        internal static bool NlDark(float hour, float set, float rise, float setBy, float riseBy)
        {
            if (setBy >= 0f && riseBy <= 0f) return false;
            set += setBy; rise += riseBy;
            return hour >= set || hour <= rise;
        }

        public class NlNightHook
        {
            public static bool NightHook()
            {
                if (sNlPlain == 0 && SkyDark()) return true;
                return NightOrig();
            }
            public static bool NightOrig() { return false; }

            // Asked very often (autonomy scores): worked out once per game minute, no allocation.
            internal static bool SkyDark()
            {
                int minute = (int)(SimClock.CurrentTicks / 37L), s = sNlSky;
                if (s >> 1 == minute) return (s & 1) != 0;
                bool dark = false;
                try
                {
                    // a world without seasons has no manager, whatever the last world left in the settings
                    if (SeasonsManager.DEBUG_EnabledNoInstantiate)
                    {
                        WeatherSettings w = WeatherControl.Settings;
                        if (NlDark(SimClock.HoursPassedOfDay, World.GetSunsetTime(), World.GetSunriseTime(), w.SunsetOffsetTime, w.SunriseOffsetTime) && !NightOrig())
                        {
                            dark = ShortcutOn("darkisnight");
                            PatchCounters()[dark ? kNlNight + 1 : kNlNight]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { dark = false; PatchCounters()[kNlNight + 2]++; }
                sNlSky = minute * 2 + (dark ? 1 : 0);
                return dark;
            }
        }

        // Night powers begin here and end at the sunrise alarm.
        public class NlVampHook
        {
            public void SetupHook(Sim owningSim) { sNlPlain++; try { SetupOrig(owningSim); } finally { sNlPlain--; } }
            public void SetupOrig(Sim owningSim) { }
        }

        // The moonlight moodlet begins here and ends at a morning alarm.
        public class NlFairyHook
        {
            public void SetupHook(Sim owningSim) { sNlPlain++; try { SetupOrig(owningSim); } finally { sNlPlain--; } }
            public void SetupOrig(Sim owningSim) { }
        }

        // The full moon change begins here and ends at the sunrise alarm.
        public class NlWolfHook
        {
            public void SetupHook() { sNlPlain++; try { SetupOrig(); } finally { sNlPlain--; } }
            public void SetupOrig() { }
        }

        // Takes the vampire's night bonus out of a saved Sim: must match the alarms that gave it.
        public class NlSkillHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                sNlPlain++;
                try { return ExportOrig(resKeyTable, objIdTable, writer); } finally { sNlPlain--; }
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }
        }

        // The list of the minds read tonight is emptied at the fixed sunrise: one read in the dark morning after it would count for the next night.
        public class NlMindHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sNlPlain++;
                try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); } finally { sNlPlain--; }
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // Looks once in the hour after the fixed sunrise and sunset: with the long night it would stay the night picture all day.
        public class NlPaintHook
        {
            public void GeoHook() { sNlPlain++; try { GeoOrig(); } finally { sNlPlain--; } }
            public void GeoOrig() { }
        }

        // ---- bowlinglamps --------------------------------------------------------------------------------------------------------
        static readonly Dictionary<ulong, bool> sNlSeen = new Dictionary<ulong, bool>();  // lanes switched on in this town since it was loaded, with this fix

        // Every lamp EA's SetColorRoom paints for this lane.
        static List<LightGameObject> NlLamps(GameObject lane)
        {
            List<LightGameObject> l = new List<LightGameObject>();
            if (lane.LotCurrent == null) return l;
            int room = lane.RoomId;
            foreach (LightGameObject o in lane.LotCurrent.GetObjects<LightGameObject>())
                if (o != null && o.RoomId == room && !o.IsBlackLight) l.Add(o);
            return l;
        }

        static bool NlCosmic(GameObject lane) { return (bool)sNlCosmic.GetValue(lane); }

        // another lane of the room is cosmic; old: one that was already on when the save was loaded, so the lamps may hold EA's purple
        static bool NlOtherCosmic(GameObject lane, bool old)
        {
            if (lane.LotCurrent == null) return false;
            foreach (GameObject b in lane.LotCurrent.GetObjects<GameObject>())
                if (b != null && b.GetType() == sNlLane && b != lane && b.RoomId == lane.RoomId && NlCosmic(b) && !(old && sNlSeen.ContainsKey(b.ObjectId.Value))) return true;
            return false;
        }

        public class NlLaneHook
        {
            public void CosmicHook(bool isCosmic)
            {
                GameObject lane = (GameObject)(object)this;
                bool was = false;
                List<LightGameObject> lamps = null;
                LightGameObject.LightColor[] own = null;
                try
                {
                    was = NlCosmic(lane);
                    lamps = NlLamps(lane);
                    own = new LightGameObject.LightColor[lamps.Count];
                    for (int i = 0; i < own.Length; i++) own[i] = lamps[i].Color;
                }
                catch (ResetException) { throw; }
                catch (Exception) { own = null; PatchCounters()[kNlLamp + 2]++; }
                CosmicOrig(isCosmic);
                if (own == null) return;
                try { GiveBack(lane, was, isCosmic, lamps, own); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNlLamp + 2]++; }
            }
            public void CosmicOrig(bool isCosmic) { }

            internal static void GiveBack(GameObject lane, bool was, bool now, List<LightGameObject> lamps, LightGameObject.LightColor[] own)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("bowlinglamps"))
                {
                    for (int i = 0; i < own.Length; i++) if (lamps[i].Color != own[i]) c[kNlLamp]++;
                    return;
                }
                ulong id = lane.ObjectId.Value;
                // A lane that was on when the save was loaded: in a save from before this fix its lamps hold EA's purple, and EA's white is right. A lamp
                // the player painted purple looks the same and turns white too.
                bool mine = !was || sNlSeen.ContainsKey(id);
                if (now) { if (!was && !NlOtherCosmic(lane, true)) sNlSeen[id] = true; }
                else sNlSeen.Remove(id);
                bool purple = now || NlOtherCosmic(lane, false);
                Vector3 p = LightGameObject.GetColorVec(LightGameObject.LightColor.Purple);
                for (int i = 0; i < own.Length; i++)
                {
                    LightGameObject l = lamps[i];
                    if (!purple && !mine && own[i] == LightGameObject.LightColor.Purple) continue;
                    if (l.Color != own[i]) c[kNlLamp + 1]++;
                    if (purple)
                    {
                        l.Color = own[i];  // the custom values are never touched
                        World.LightSetColor(l.ObjectId, p.x, p.y, p.z);
                        if (!now) c[kNlLamp + 3]++;
                    }
                    else LightGameObject.SetColorLight(l, own[i]);
                }
            }
        }

        // ---- brokenfx ------------------------------------------------------------------------------------------------------------
        static bool NlIsMachine(GameObject o) { return o is KaraokeMachine || o is ElectroDanceSphere; }

        static bool NlShows(GameObject o)
        {
            if (o is KaraokeMachine) { VisualEffect v = (VisualEffect)sNlKarFx.GetValue(o); return v != null && v.HasEffectStarted(); }
            VisualEffect[] a = (VisualEffect[])sNlSphereFx.GetValue(o);
            return a != null && a[0] != null && a[0].HasEffectStarted();
        }

        static void NlShow(GameObject o, bool start)
        {
            KaraokeMachine k = o as KaraokeMachine;
            ElectroDanceSphere s = o as ElectroDanceSphere;
            if (k != null) { if (start) k.StartBrokenVfx(); else k.StopBrokenVfx(); }
            else if (s != null) { if (start) s.StartBrokenVFX(); else s.StopBrokenVFX(); }
        }

        // start: the machine broke. Else it was repaired.
        static void NlFit(GameObject o, bool start)
        {
            if (!NlIsMachine(o)) return;
            try
            {
                if (NlShows(o) == start) return;
                if (!ShortcutOn("brokenfx")) { PatchCounters()[kNlFx]++; return; }
                NlShow(o, start);
                PatchCounters()[kNlFx + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNlFx + 2]++; }
        }

        static void NlFitNew(GameObject o)
        {
            RepairableComponent r = o.Repairable;
            if (r != null && r.Broken) NlFit(o, true);
        }

        public class NlRepairHook
        {
            public void RepairedHook(IActor actor)
            {
                RepairedOrig(actor);
                NlFit(((RepairableComponent)(object)this).Owner as GameObject, false);
            }
            public void RepairedOrig(IActor actor) { }

            // startFx false: the caller (a broken-by-use machine) starts the effect itself right after
            public void BrokenHook(Sim actor, bool startFx)
            {
                BrokenOrig(actor, startFx);
                if (startFx) NlFit(((RepairableComponent)(object)this).Owner as GameObject, true);
            }
            public void BrokenOrig(Sim actor, bool startFx) { }
        }

        // EA makes the effects anew on every load and reset, and a new one is not running. The one that came out of the save is running again by then
        // but nothing points to it any more, so no repair could stop it: take it away first.
        static void NlDropOld(GameObject o)
        {
            try
            {
                if (!ShortcutOn("brokenfx")) return;
                if (o is KaraokeMachine)
                {
                    VisualEffect v = (VisualEffect)sNlKarFx.GetValue(o);
                    sNlKarFx.SetValue(o, null);
                    if (v != null) v.Dispose();
                    return;
                }
                VisualEffect[] a = (VisualEffect[])sNlSphereFx.GetValue(o);
                if (a == null) return;
                for (int i = 0; i < a.Length; i++)
                {
                    VisualEffect v = a[i];
                    a[i] = null;
                    if (v != null) v.Dispose();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNlFx + 2]++; }
        }

        public class NlKaraokeHook
        {
            public void EffectsHook() { NlDropOld((GameObject)(object)this); EffectsOrig(); NlFitNew((GameObject)(object)this); }
            public void EffectsOrig() { }
        }

        public class NlSphereHook
        {
            public void StartupHook() { NlDropOld((GameObject)(object)this); StartupOrig(); NlFitNew((GameObject)(object)this); }
            public void StartupOrig() { }
        }
    }
}
