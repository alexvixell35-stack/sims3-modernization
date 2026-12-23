using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Follow-ups of the witch fixes (docs/6300, docs/6200), docs/6903. Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each. Counters are would / fixed / errors.
    //
    //   motivefillswap    [58080-58082] a fill of Energy or Hygiene reaches the motive an alien or a mermaid has instead
    //   unbreakablemore   [58083-58085] evil gnomes, a problem child's tantrum and the alien shockwave leave Unbreakable objects alone
    //   graffitiqueue     [58086-58088] a cancelled street artist no longer takes the tip jar and the credit of the one who paints
    public static partial class Fixes
    {
        const int kSfuFill = 58080, kSfuBreak = 58083, kSfuPaint = 58086;
        const BindingFlags kSfuAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSfuLamp = typeof(MagicGnomeEvil).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp");  // internal
        static readonly FieldInfo sSfuLampBuff = sSfuLamp != null ? sSfuLamp.GetField("mBuffToUse", kSfuAll) : null;
        static readonly Type sSfuStatue = typeof(SoulpeaceStatue).GetNestedType("SeekCleansing", kSfuAll);
        static readonly Type sSfuTantrum = typeof(Daycare.Tantrum).GetNestedType("Definition", kSfuAll);
        static readonly Type sSfuGoOn = typeof(GraffitiSurface).GetNestedType("Continue", kSfuAll);
        static readonly FieldInfo sSfuJar = typeof(GraffitiSurface).GetField("mTipJar", kSfuAll), sSfuPainter = typeof(GraffitiSurface).GetField("mPainter", kSfuAll), sSfuLevel = typeof(GraffitiSurface).GetField("mPainterSkillLevel", kSfuAll);
        static Sim sSfuShock;  // the alien, only while the shockwave breaks objects

        static bool SfuOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool SfuHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplySnFollowups()
        {
            if (ShortcutOn("motivefillswap"))
            {
                Patch(typeof(BuffPowerNap), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(SfuNapHook), "NapHook", "NapOrig");
                Patch(typeof(BuffEnergized), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(SfuEnergyHook), "EnergyHook", "EnergyOrig");
                Patch(typeof(OccultGenie.CleanSim), "Run", Type.EmptyTypes, typeof(SfuCleanHook), "CleanHook", "CleanOrig");
                if (SfuHave("motivefillswap", sSfuStatue, "SoulpeaceStatue+SeekCleansing")) Patch(sSfuStatue, "GiveCleansedBenefits", Type.EmptyTypes, typeof(SfuStatueHook), "BlessHook", "BlessOrig");
                if (SfuHave("motivefillswap", sSfuLampBuff, "MoodLamp.mBuffToUse")) Patch(sSfuLamp, "MoodLampEnter", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(SfuLampHook), "EnterHook", "EnterOrig");
            }
            if (ShortcutOn("unbreakablemore"))
            {
                Patch(typeof(MagicGnomeEvil), "FindBreakableObject", new Type[] { typeof(Lot) }, typeof(SfuGnomeHook), "FindHook", "FindOrig");
                if (SfuHave("unbreakablemore", sSfuTantrum, "Daycare+Tantrum+Definition"))
                    Patch(sSfuTantrum, "Test", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(SfuTantrumHook), "TestHook", "TestOrig");
                if (Patch(typeof(RepairableComponent), "BreakObject", new Type[] { typeof(Sim), typeof(bool) }, typeof(SfuBreakHook), "BreakHook", "BreakOrig"))
                    Patch(typeof(AlienUtils.AlienShockwave), "ApplyShockwave", Type.EmptyTypes, typeof(SfuShockHook), "ShockHook", "ShockOrig");
            }
            if (ShortcutOn("graffitiqueue") && SfuHave("graffitiqueue", sSfuGoOn, "GraffitiSurface+Continue") && SfuHave("graffitiqueue", sSfuJar, "GraffitiSurface.mTipJar")
                && SfuHave("graffitiqueue", sSfuPainter, "GraffitiSurface.mPainter") && SfuHave("graffitiqueue", sSfuLevel, "GraffitiSurface.mPainterSkillLevel"))
            {
                Patch(typeof(GraffitiSurface.Start), "Cleanup", Type.EmptyTypes, typeof(SfuPaintHook), "StartHook", "StartOrig");
                Patch(sSfuGoOn, "Cleanup", Type.EmptyTypes, typeof(SfuPaintHook), "GoOnHook", "GoOnOrig");
            }
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------

        // The motive this Sim has in the place of `kind`; None = `kind` itself.
        internal static CommodityKind SfuInstead(CommodityKind kind, bool brainPower, bool hydration)
        {
            return kind == CommodityKind.Energy && brainPower ? CommodityKind.AlienBrainPower : kind == CommodityKind.Hygiene && hydration ? CommodityKind.MermaidDermalHydration : CommodityKind.None;
        }

        // Does the surface belong to another Sim?
        internal static bool SfuTaken(bool inUse, bool byMe) { return inUse && !byMe; }

        // ---- motivefillswap --------------------------------------------------------------------------------------------

        // After EA filled `kinds`: also fills what an alien (Energy) or a mermaid (Hygiene) has instead. EA switches the old motive off for them.
        static void SfuFill(Sim s, params CommodityKind[] kinds)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Motives == null) return;
                bool brain = s.SimDescription.IsAlienEvolved && s.Motives.HasMotive(CommodityKind.AlienBrainPower), wet = s.SimDescription.IsMatureMermaid && s.Motives.HasMotive(CommodityKind.MermaidDermalHydration);
                if (!brain && !wet) return;
                foreach (CommodityKind k in kinds)
                {
                    CommodityKind real = SfuInstead(k, brain, wet);
                    if (real == CommodityKind.None || s.Motives.GetValue(real) >= s.Motives.GetMax(real) || !SfuOn("motivefillswap", kSfuFill)) continue;
                    s.Motives.SetMax(real);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSfuFill + 2]++; }
        }

        public class SfuNapHook
        {
            public void NapHook(BuffManager bm, BuffInstance bi)
            {
                NapOrig(bm, bi);
                // a trip takes every moodlet off; travelbuffsideeffects (BuffFix.cs) keeps EA's fill away then, whichever hook is the outer one
                if (BuffFixCore.TravelSkip(ReferenceEquals(bm, sBfxStoring), BuffFixCore.Applies(ShortcutOn("travelbuffsideeffects"), ShortcutOn("travelbuffsideeffectshh"), IsPlayerSim(bm.Actor)))) return;
                SfuFill(bm.Actor, CommodityKind.Energy, CommodityKind.Hygiene);
            }
            public void NapOrig(BuffManager bm, BuffInstance bi) { }
        }

        public class SfuEnergyHook
        {
            public void EnergyHook(BuffManager bm, BuffInstance bi, bool travelReaddition) { EnergyOrig(bm, bi, travelReaddition); SfuFill(bm.Actor, CommodityKind.Energy); }
            public void EnergyOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        public class SfuCleanHook
        {
            public bool CleanHook()
            {
                Sim t = ((Interaction<Sim, Sim>)(object)this).Target;
                bool r = CleanOrig();
                if (r) SfuFill(t, CommodityKind.Hygiene);
                return r;
            }
            public bool CleanOrig() { return false; }
        }

        public class SfuStatueHook
        {
            public void BlessHook() { BlessOrig(); SfuFill(((InteractionInstance)(object)this).InstanceActor, CommodityKind.Energy, CommodityKind.Hygiene); }
            public void BlessOrig() { }
        }

        public class SfuLampHook
        {
            public static void EnterHook(Sim sim, ReactionBroadcaster broadcaster)
            {
                EnterOrig(sim, broadcaster);
                try
                {
                    // purple is the cleaning light; the lamp's moodlet says that EA's own tests let this Sim through
                    ILight l = broadcaster.BroadcastingObject as ILight;
                    if (l == null || l.Color != LightGameObject.LightColor.Purple || l.GetType() != sSfuLamp || sim.BuffManager == null || !sim.BuffManager.HasElement((BuffNames)sSfuLampBuff.GetValue(l))) return;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfuFill + 2]++; return; }
                SfuFill(sim, CommodityKind.Hygiene);
            }
            public static void EnterOrig(Sim sim, ReactionBroadcaster broadcaster) { }
        }

        // ---- unbreakablemore -------------------------------------------------------------------------------------------

        static bool SfuSolid(GameObject o) { return o != null && o.Upgradable != null && o.Upgradable.Unbreakable; }

        public class SfuGnomeHook
        {
            // EA's own list, without the objects that cannot break
            public static GameObject FindHook(Lot lot)
            {
                GameObject o = FindOrig(lot);
                try
                {
                    if (!SfuSolid(o) || !SfuOn("unbreakablemore", kSfuBreak)) return o;
                    List<GameObject> l = new List<GameObject>();
                    foreach (GameObject g in lot.GetObjects<GameObject>()) if (g.IsRepairable && !g.Repairable.Broken && !g.InUse && !SfuSolid(g)) l.Add(g);
                    return l.Count > 0 ? RandomUtil.GetRandomObjectFromList(l) : null;  // null: another mean action, as EA
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfuBreak + 2]++; return o; }
            }
            public static GameObject FindOrig(Lot lot) { return null; }
        }

        public class SfuTantrumHook
        {
            public bool TestHook(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try { return !SfuSolid(target) || !SfuOn("unbreakablemore", kSfuBreak); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfuBreak + 2]++; return true; }
            }
            public bool TestOrig(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class SfuBreakHook
        {
            public void BreakHook(Sim actor, bool startFx)
            {
                if (sSfuShock != null && SfuSolid(((ObjectComponent)(object)this).Owner as GameObject) && SfuOn("unbreakablemore", kSfuBreak)) return;
                BreakOrig(actor, startFx);
            }
            public void BreakOrig(Sim actor, bool startFx) { }
        }

        public class SfuShockHook
        {
            public void ShockHook()
            {
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                sSfuShock = a;
                try { ShockOrig(); }
                finally { if (sSfuShock == a) sSfuShock = null; }
            }
            public void ShockOrig() { }
        }

        // ---- graffitiqueue ---------------------------------------------------------------------------------------------

        delegate void SfuVoidFn();

        public class SfuPaintHook
        {
            // Null: EA's Cleanup may do as it likes. Else the Sim who paints, whose jar is hidden from EA's Cleanup until SfuGiveBack.
            static Sim SfuHide(InteractionInstance i, out object jar)
            {
                jar = null;
                try
                {
                    GraffitiSurface g = i.Target as GraffitiSurface;
                    if (g == null || !SfuTaken(g.InUse, g.IsActorUsingMe(i.InstanceActor))) return null;
                    Sim artist = null;
                    foreach (Sim s in g.ActorsUsingMe) if (s != null && (s.CurrentInteraction is GraffitiSurface.Start || (s.CurrentInteraction != null && s.CurrentInteraction.GetType() == sSfuGoOn))) { artist = s; break; }
                    if (artist == null || !SfuOn("graffitiqueue", kSfuPaint)) return null;
                    jar = sSfuJar.GetValue(g);
                    sSfuJar.SetValue(g, null);
                    return artist;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfuPaint + 2]++; return null; }
            }

            static void SfuGiveBack(InteractionInstance i, Sim artist, object jar)
            {
                if (artist == null) return;
                try
                {
                    GraffitiSurface g = i.Target as GraffitiSurface;
                    sSfuJar.SetValue(g, jar);
                    sSfuPainter.SetValue(g, artist);
                    Skill s = artist.SkillManager.GetElement(SkillNames.StreetArt);
                    sSfuLevel.SetValue(g, s != null ? s.SkillLevel : 0);
                    string shape = g.GetToggleFootprintName();
                    if (!string.IsNullOrEmpty(shape)) g.EnableFootprint(shape);  // EA's Cleanup switched it off
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfuPaint + 2]++; }
            }

            // The painter's own second order, cancelled before it began while his first one goes on: nothing of the surface is its own.
            // EA's Cleanup would also take the painting Sim's "Watch" and "Tip" away, so only the part all orders share runs.
            static bool SfuOwnSecond(InteractionInstance i, Type order)
            {
                try
                {
                    Sim a = i.InstanceActor;
                    InteractionInstance c = a != null && !a.HasBeenDestroyed ? a.CurrentInteraction : null;
                    if (c == null || c == i || i.InteractionStartedAt.Ticks != 0 || c.InteractionStartedAt.Ticks == 0 || c.StandardExitCalled || c.Target == null || c.Target != i.Target) return false;
                    if (!(c is GraffitiSurface.Start) && c.GetType() != sSfuGoOn || !SfuOn("graffitiqueue", kSfuPaint)) return false;
                    ((SfuVoidFn)Bind(typeof(SfuVoidFn), i, order.BaseType.GetMethod("Cleanup", kSfuAll, null, Type.EmptyTypes, null)))();
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfuPaint + 2]++; return false; }
            }

            public void StartHook()
            {
                if (SfuOwnSecond((InteractionInstance)(object)this, typeof(GraffitiSurface.Start))) return;
                object jar;
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim artist = SfuHide(i, out jar);
                try { StartOrig(); }
                finally { SfuGiveBack(i, artist, jar); }
            }
            public void StartOrig() { }
            public void GoOnHook()
            {
                if (SfuOwnSecond((InteractionInstance)(object)this, sSfuGoOn)) return;
                object jar;
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim artist = SfuHide(i, out jar);
                try { GoOnOrig(); }
                finally { SfuGiveBack(i, artist, jar); }
            }
            public void GoOnOrig() { }
        }
    }
}
