using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // docs/2330: NRaas Hybrid and Traveler. Nothing here does anything without the mod.
    //   plantrain: Hybrid waters mermaids and PlantSims in the rain every 2 minutes and holds the need still in between. A PlantSim gets water only in moderate rain, and only once:
    //     the need is still held when the next turn comes. A bath or shower begun in the rain fills nothing either, because its turn is skipped before the need is let go.
    //   enrolaftertrip: Traveler refuses to enrol a Sim at university who has the moodlet of a past vacation. The game has no such rule for the university.
    //   professorterm (docs/572): the game dismisses its professors at the end of a term. Our repair sits on the game's method; Traveler ends a term with its own copy of it.
    public static partial class Fixes
    {
        static bool sMrTried;
        static FieldInfo sMrFlows;
        static MethodInfo sMrSettings, sMrTransformed;
        static FieldInfo sMrPlant;
        static readonly List<ulong> sMrHeld = new List<ulong>();   // whose need the mod holds still

        static void ApplyModRain()
        {
            World.OnWorldLoadFinishedEventHandler += MrLoaded;
            World.OnWorldQuitEventHandler += delegate { sMrHeld.Clear(); };
        }

        static void MrLoaded(object sender, EventArgs e)
        {
            if (sMrTried) return;
            sMrTried = true;
            const BindingFlags all = kInstAll | BindingFlags.Static;
            try
            {
                Assembly mod = GameAssembly("NRaasHybrid");
                sMrFlows = typeof(Motive).GetField("mInstanceHasDecay", kInstAll);
                if (mod != null && sMrFlows != null)
                {
                    sMrSettings = mod.GetType("NRaas.Hybrid").GetProperty("Settings", all).GetGetMethod(true);
                    sMrPlant = mod.GetType("NRaas.HybridSpace.PersistedSettings").GetField("mPlantSimRainHydrationAmount", kInstAll);
                    Type task = mod.GetType("NRaas.Hybrid+OccultWeatherTask");
                    if (sMrPlant != null) Patch(task, "OnPerform", Type.EmptyTypes, typeof(MrRainHook), "RainHook", "RainOrig");
                }
            }
            catch (Exception x) { DiagLine("modrain hybrid: " + x.Message); }
            try
            {
                Assembly mod = GameAssembly("NRaasTraveler");
                sMrTransformed = typeof(TravelUtil).GetMethod("HasBlockingTransformBuff", all);
                Type travel = mod == null ? null : mod.GetType("NRaas.CommonSpace.Helpers.TravelUtilEx");
                if (travel != null && sMrTransformed != null) Patch(travel, "CanSimTriggerTravelToUniversityWorld", null, typeof(MrEnrolHook), "EnrolHook", "EnrolOrig");
            }
            catch (Exception x) { DiagLine("modrain traveler: " + x.Message); }
            try
            {
                Assembly mod = GameAssembly("NRaasTraveler");
                Type studies = mod == null ? null : mod.GetType("NRaas.CommonSpace.Helpers.AcademicCareerEx");
                if (studies != null) Patch(studies, "OnTermCompleted", new Type[] { typeof(AcademicCareer), typeof(float) }, typeof(MrTermHook), "TermHook", "TermOrig");
            }
            catch (Exception x) { DiagLine("modrain term: " + x.Message); }
        }

        static Motive MrNeed(Sim s)
        {
            if (s == null || s.SimDescription == null || s.Motives == null) return null;
            if (s.SimDescription.IsMatureMermaid) return s.Motives.GetMotive(CommodityKind.MermaidDermalHydration);
            return s.SimDescription.IsPlantSim ? s.Motives.GetMotive(CommodityKind.Hygiene) : null;
        }

        public class MrRainHook
        {
            protected void RainHook()
            {
                PrecipitationIntensity rain = PrecipitationIntensity.Light;
                bool raining = SeasonsManager.Enabled && SeasonsManager.IsRaining(out rain);
                if (!raining && sMrHeld.Count == 0 || !ShortcutOn("plantrain")) { RainOrig(); return; }
                List<Sim> plants = new List<Sim>();
                List<Motive> flowing = new List<Motive>();
                List<ulong> who = new List<ulong>();
                List<Sim> whose = new List<Sim>();
                foreach (Sim s in LotManager.Actors)
                {
                    Motive need = MrNeed(s);
                    if (need == null) continue;
                    ulong id = s.SimDescription.SimDescriptionId;
                    if (sMrHeld.Contains(id)) sMrFlows.SetValue(need, true);   // held by the last turn, not by something else
                    if (!(bool)sMrFlows.GetValue(need)) continue;
                    flowing.Add(need);
                    who.Add(id);
                    whose.Add(s);
                    if (raining && rain != PrecipitationIntensity.Moderate && s.SimDescription.IsPlantSim && !s.SimDescription.IsMatureMermaid) plants.Add(s);
                }
                // the mod shows an arrow for every PlantSim who stands in the rain: that is its own answer to who gets water
                Motives.MotiveChangeArrows[] before = new Motives.MotiveChangeArrows[plants.Count];
                for (int i = 0; i < plants.Count; i++) { Motive need = MrNeed(plants[i]); before[i] = need.UIArrow; need.UIArrow = Motives.MotiveChangeArrows.None; }
                RainOrig();
                for (int i = 0; i < plants.Count; i++)
                {
                    Motive need = MrNeed(plants[i]);
                    if (need.UIArrow == Motives.MotiveChangeArrows.None) { need.UIArrow = before[i]; continue; }
                    float[] amount = (float[])sMrPlant.GetValue(sMrSettings.Invoke(null, null));
                    need.SetValue(plants[i], need.Value + amount[rain == PrecipitationIntensity.Heavy ? 2 : 0], 0f);
                }
                sMrHeld.Clear();
                for (int i = 0; i < flowing.Count; i++)
                {
                    Motive need = flowing[i];
                    bool held = !(bool)sMrFlows.GetValue(need);
                    if (held) sMrHeld.Add(who[i]);
                    if (need.Value <= need.Tuning.Max) continue;   // neither the mod nor SetValue stops at a full need
                    sMrFlows.SetValue(need, true);
                    need.SetValue(whose[i], need.Tuning.Max, 0f);
                    if (held) sMrFlows.SetValue(need, false);
                }
            }

            protected void RainOrig() { }   // receives the mod's body
        }

        public class MrTermHook
        {
            public static void TermHook(AcademicCareer ths, float gradeAsPercentage)
            {
                if (ths != null && ths.IsProfessor && ShortcutOn("professorterm")) return;
                TermOrig(ths, gradeAsPercentage);
            }

            public static void TermOrig(AcademicCareer ths, float gradeAsPercentage) { }   // receives the mod's body
        }

        public class MrEnrolHook
        {
            const uint kRecovering = 0x40;

            public static bool EnrolHook(Sim actor, uint filter, bool testMoveRequested, ref GreyedOutTooltipCallback callback)
            {
                if (EnrolOrig(actor, filter, testMoveRequested, ref callback)) return true;
                if (actor == null || (filter & kRecovering) != 0 || actor.BuffManager == null || !actor.BuffManager.HasElement(BuffNames.WentToLocation) || !ShortcutOn("enrolaftertrip")) return false;
                GreyedOutTooltipCallback other = null;
                if (!EnrolOrig(actor, filter | kRecovering, testMoveRequested, ref other)) { callback = other; return false; }
                if (filter == 0 && (bool)sMrTransformed.Invoke(null, new object[] { actor, false })) return false;   // with any filter the mod leaves out its test for a transformed Sim
                callback = null;
                return true;
            }

            public static bool EnrolOrig(Sim actor, uint filter, bool testMoveRequested, ref GreyedOutTooltipCallback callback) { return false; }   // receives the mod's body
        }
    }
}
