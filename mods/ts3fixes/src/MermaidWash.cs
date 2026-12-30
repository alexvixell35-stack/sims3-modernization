using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // A mermaid's own need for water (docs/7000). Two switches, both ON by default. No tuning value changes, no player order is touched.
    // A mermaid from teen on has MermaidDermalHydration; her Hygiene is switched off and held at its maximum. [verified, decompiled + ITUN]
    //   mermaidwash    [59000-59002] showers, baths, the sponge bath, the outdoor shower and the all-in-one bathroom all give hydration in
    //     EA's data, but some of their code still reads Hygiene. An autonomous shower or bath is refused because Hygiene is full, and the
    //     sponge bath and the outdoor shower end on their first tick. For her the same tests and end checks read hydration.
    //   mermaidseaplay [59003-59005] playing in the sea wets a PlantSim and stops a mermaid's Drying Up moodlet, but gives her no
    //     hydration. She now gets EA's own rate for being in water (kSwimmingInPoolHydrationAmount) while she plays.
    // 59006-59019 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kMwWash = 59000, kMwSea = 59003;
        const BindingFlags kMwaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const CommodityKind kMwWater = CommodityKind.MermaidDermalHydration;
        static readonly Type sMwAio = typeof(AllInOneBathroom).GetNestedType("UseAllInOneBathroom", kMwaAll);
        static readonly FieldInfo sMwAioStage = sMwAio != null ? sMwAio.GetField("mCommodityStage", kMwaAll) : null;
        static readonly FieldInfo sMwAioMin = typeof(AllInOneBathroom).GetField("kUseToiletTime", kMwaAll);

        static bool MwAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: a mermaid's wash goes on while there is room for water.
        internal static bool MwRoom(bool matureMermaid, float water, float max) { return matureMermaid && water < max; }

        // Pure: minutes until full at a rate per hour, never less than EA's own time.
        internal static float MwMinutes(float water, float max, float perHour, float least) { return perHour > 0f ? Math.Max(least, (max - water) / perHour * 60f) : least; }

        static bool MwMermaid(Sim s) { return s != null && s.SimDescription != null && s.SimDescription.IsMatureMermaid && s.Motives != null && s.Motives.HasMotive(kMwWater); }

        static bool MwDry(Sim s) { return MwMermaid(s) && MwRoom(true, s.Motives.GetValue(kMwWater), s.Motives.GetMax(kMwWater)); }

        static float MwTime(InteractionInstance i, float least)
        {
            Motives m = i.InstanceActor.Motives;
            return MwMinutes(m.GetValue(kMwWater), m.GetMax(kMwWater), i.GetCommodityUpdate(kMwWater), least);
        }

        static void ApplyMermaidWash()
        {
            if (ShortcutOn("mermaidwash"))
            {
                Type cb = typeof(GreyedOutTooltipCallback).MakeByRefType(), def;
                def = MwDef(typeof(Shower.TakeShower));
                if (def != null) Patch(def, "Test", new Type[] { typeof(Sim), typeof(IShowerable), typeof(bool), cb }, typeof(MwShowerHook), "TestHook", "TestOrig");
                def = MwDef(typeof(Bathtub.TakeBath));
                if (def != null) Patch(def, "Test", new Type[] { typeof(Sim), typeof(Bathtub), typeof(bool), cb }, typeof(MwBathHook), "TestHook", "TestOrig");
                def = MwDef(typeof(Bathtub.TakeBubbleBath));
                if (def != null) Patch(def, "Test", new Type[] { typeof(Sim), typeof(Bathtub), typeof(bool), cb }, typeof(MwBubbleHook), "TestHook", "TestOrig");
                def = MwDef(typeof(Sims3.Store.Objects.ShowerOutdoor.TakeShower));
                if (def != null) Patch(def, "Test", new Type[] { typeof(Sim), typeof(Sims3.Store.Objects.ShowerOutdoor), typeof(bool), cb }, typeof(MwOutTestHook), "TestHook", "TestOrig");
                Type[] loop = { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
                Patch(typeof(Sink.SpongeBath), "ConfigureInteraction", Type.EmptyTypes, typeof(MwSpongeHook), "ConfigHook", "ConfigOrig");
                Patch(typeof(Sink.SpongeBath), "LoopDel", loop, typeof(MwSpongeHook), "LoopHook", "LoopOrig");
                Patch(typeof(Sims3.Store.Objects.ShowerOutdoor.TakeShower), "GetShowerTime", Type.EmptyTypes, typeof(MwOutHook), "TimeHook", "TimeOrig");
                Patch(typeof(Sims3.Store.Objects.ShowerOutdoor.TakeShower), "DuringShower", loop, typeof(MwOutHook), "LoopHook", "LoopOrig");
                if (sMwAioStage == null || sMwAioMin == null) AppliedLog().Add("mermaidwash: not found: AllInOneBathroom.UseAllInOneBathroom.mCommodityStage / kUseToiletTime");
                else Patch(sMwAio, "ConfigureInteraction", Type.EmptyTypes, typeof(MwAioHook), "ConfigHook", "ConfigOrig");
            }
            if (ShortcutOn("mermaidseaplay"))
            {
                Type[] loop = { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
                Patch(typeof(Terrain.PlayInOcean), "PlaySoloDelegate", loop, typeof(MwSoloHook), "LoopHook", "LoopOrig");
                Patch(typeof(Terrain.PlayWithInOcean), "PlayWithOceanDelegate", loop, typeof(MwPairHook), "LoopHook", "LoopOrig");
                Patch(typeof(Terrain.PlayInOceanWToodler), "PlayWToddlerDelegate", loop, typeof(MwToddlerHook), "LoopHook", "LoopOrig");
            }
        }

        static Type MwDef(Type interaction)
        {
            Type def = interaction.GetNestedType("Definition", kMwaAll);
            if (def == null) AppliedLog().Add("mermaidwash: not found: " + interaction.Name + ".Definition");
            return def;
        }

        // The four Test hooks: EA's autonomous branch is only the Hygiene gate and "no robots" (a mermaid is no robot). When it refuses a dry
        // mermaid, EA's other tests are asked without that branch.
        public class MwShowerHook
        {
            public bool TestHook(Sim a, IShowerable target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (TestOrig(a, target, isAutonomous, ref cb)) return true;
                return isAutonomous && MwDry(a) && TestOrig(a, target, false, ref cb) && MwAct("mermaidwash", kMwWash);
            }
            public bool TestOrig(Sim a, IShowerable target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MwBathHook
        {
            public bool TestHook(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (TestOrig(a, target, isAutonomous, ref cb)) return true;
                return isAutonomous && MwDry(a) && TestOrig(a, target, false, ref cb) && MwAct("mermaidwash", kMwWash);
            }
            public bool TestOrig(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MwBubbleHook
        {
            public bool TestHook(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (TestOrig(a, target, isAutonomous, ref cb)) return true;
                return isAutonomous && MwDry(a) && TestOrig(a, target, false, ref cb) && MwAct("mermaidwash", kMwWash);
            }
            public bool TestOrig(Sim a, Bathtub target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class MwOutTestHook
        {
            public bool TestHook(Sim a, Sims3.Store.Objects.ShowerOutdoor target, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (TestOrig(a, target, isAutonomous, ref cb)) return true;
                return isAutonomous && MwDry(a) && TestOrig(a, target, false, ref cb) && MwAct("mermaidwash", kMwWash);
            }
            public bool TestOrig(Sim a, Sims3.Store.Objects.ShowerOutdoor target, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        // The loop's end check for a mermaid: true = handled here (EA's check on the full Hygiene is not asked).
        static bool MwLoop(InteractionInstance i)
        {
            Sim a = i.InstanceActor;
            if (!MwMermaid(a) || !MwAct("mermaidwash", kMwWash)) return false;
            if (a.Motives.IsMax(kMwWater)) a.AddExitReason(ExitReason.Finished);
            return true;
        }

        public class MwSpongeHook
        {
            public void ConfigHook()
            {
                ConfigOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (!MwDry(i.InstanceActor) || !MwAct("mermaidwash", kMwWash)) return;
                    i.Stages = new List<Stage>(new Stage[] { new TimedStage(i.GetInteractionName(), MwTime(i, Sink.kMinSpongeBathTime), false, true, true) });
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwWash + 2]++; }
            }
            public void ConfigOrig() { }

            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool done = false;
                try { done = MwLoop((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwWash + 2]++; }
                if (!done) LoopOrig(smc, ld);  // besides Hygiene it only looks for a SimBot
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        public class MwOutHook
        {
            public float TimeHook()
            {
                float t = TimeOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (MwDry(i.InstanceActor) && MwAct("mermaidwash", kMwWash)) return MwTime(i, t);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwWash + 2]++; }
                return t;
            }
            public float TimeOrig() { return 0f; }

            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool done = false;
                try
                {
                    Sims3.Store.Objects.ShowerOutdoor.TakeShower i = (Sims3.Store.Objects.ShowerOutdoor.TakeShower)(object)this;
                    done = MwLoop(i);
                    if (done)
                    {
                        i.Actor.TrySinging();
                        EventTracker.SendEvent(EventTypeId.kEventTakeBath, i.Actor, i.Target);
                        EventTracker.SendEvent(EventTypeId.kEventTakeShower, i.Actor, i.Target);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwWash + 2]++; }
                if (!done) LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        public class MwAioHook
        {
            public void ConfigHook()
            {
                ConfigOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    float rate = i.GetCommodityUpdate(kMwWater);
                    if (!MwDry(i.InstanceActor) || rate <= 0f || !MwAct("mermaidwash", kMwWash)) return;
                    CommodityStage s = new CommodityStage(i.InstanceActor, kMwWater, i.GetInteractionName(), rate, (float)sMwAioMin.GetValue(null));
                    sMwAioStage.SetValue(this, s);
                    i.Stages = new List<Stage>(new Stage[] { s });
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwWash + 2]++; }
            }
            public void ConfigOrig() { }
        }

        static void MwSea(Sim s, float minutes)
        {
            try
            {
                if (minutes <= 0f || !MwDry(s) || !MwAct("mermaidseaplay", kMwSea)) return;
                s.Motives.ChangeValue(kMwWater, OccultMermaid.kSwimmingInPoolHydrationAmount * minutes / 60f);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwSea + 2]++; }
        }

        public class MwSoloHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                MwSea(((InteractionInstance)(object)this).InstanceActor, ld.mDeltaTime);
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        public class MwPairHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                InteractionInstance i = (InteractionInstance)(object)this, other = i.LinkedInteractionInstance;
                MwSea(i.InstanceActor, ld.mDeltaTime);
                if (other != null) MwSea(other.InstanceActor, ld.mDeltaTime);  // the partner waits and has no loop of its own
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        public class MwToddlerHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                MwSea(((InteractionInstance)(object)this).InstanceActor, ld.mDeltaTime);
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }
    }
}
