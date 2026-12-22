using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // occultmotivelock (kOccultMotiveLock, ON by default, EA bug fix; docs/7100). An occult turns off the needs its Sim does not have
    // (OccultXxx.CreateMotives calls Motives.DisableMotive). Four temporary effects turn needs off too and turn them all on again at
    // the end, without a look at what was off before: Frozen Solid (BuffInstancFrozenSolid.BreakOutSim, every need), the alien's
    // Mesmerize (BuffServitude.OnRemoval, six), a feast party (FeastParty.EnableHungerMotive, Hunger, set to -50) and the Motive
    // Mobile (CarMotiveMobile.FreezeSelectedMotives, the tuned list). The need then drains for good behind a panel that hides it: a
    // PlantSim starves. [verified, decompiled] There is no shared place to fix: Motive.EnableMotive does not know its Sim, and the
    // occults' own cures use the same calls. Fix: after each of the four, the needs that the Sim's occult has off go off again with
    // EA's own pair for it (Motives.ForceSetMax, then DisableMotive, as OccultMermaid does). One pass after each world load does the
    // same for saves that already have the fault. A need that no occult has off is never touched. Every Sim (docs/1024).
    // Counters: [60000] would (switch off, an occult's need was left on), [60001] fixed, [60002] errors. 60003-60019 spare.
    public static partial class Fixes
    {
        const int kOmlWould = 60000, kOmlFixed = 60001, kOmlErrors = 60002;
        static readonly FieldInfo sOmlOff = typeof(Motive).GetField("mInstanceDisabled", kInstAll);
        // every need that some occult has off
        static readonly CommodityKind[] kOmlKinds = { CommodityKind.Hunger, CommodityKind.Bladder, CommodityKind.Hygiene, CommodityKind.Energy, CommodityKind.Fatigue };

        static void ApplyOccultMotiveLock()
        {
            if (!ShortcutOn("occultmotivelock")) return;
            if (sOmlOff == null) { AppliedLog().Add("occultmotivelock: not found: Motive.mInstanceDisabled"); return; }
            Patch(typeof(BuffFrozenSolid.BuffInstancFrozenSolid), "BreakOutSim", Type.EmptyTypes, typeof(OmlThawHook), "ThawHook", "ThawOrig");
            Patch(typeof(BuffServitude), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(OmlServeHook), "RemHook", "RemOrig");
            Patch(typeof(FeastParty), "EnableHungerMotive", new Type[] { typeof(Sim), typeof(bool) }, typeof(OmlFeastHook), "HungerHook", "HungerOrig");
            Patch(typeof(CarMotiveMobile), "FreezeSelectedMotives", new Type[] { typeof(Sim), typeof(bool) }, typeof(OmlCarHook), "FreezeHook", "FreezeOrig");
            World.OnWorldLoadFinishedEventHandler -= OmlWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += OmlWorldLoaded;
        }

        // Pure (also used by the check): does EA's CreateMotives (or FreezeMotives, for an Imaginary Friend in doll form) have this need
        // off? plant, mummy, simbot, mermaid (teen or older), vampire (young adult or older), alien (one that has Brain Power), doll.
        internal static bool OmlOccultOff(CommodityKind k, bool plant, bool plantBaby, bool mummy, bool simbot, bool mermaid, bool vampire, bool alien, bool doll)
        {
            switch (k)
            {
                case CommodityKind.Hunger: return plant;
                case CommodityKind.Bladder: return plant || mummy || doll;
                case CommodityKind.Hygiene: return plantBaby || simbot || mermaid || doll;
                case CommodityKind.Energy: return mummy || alien || doll;
                case CommodityKind.Fatigue: return vampire;
                default: return false;
            }
        }

        static void OmlRelock(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Motives == null) return;
            SimDescription d = s.SimDescription;
            if (d == null || d.OccultManager == null || (!d.OccultManager.HasAnyOccultType() && !d.IsAlien)) return;
            bool plant = d.IsPlantSim;
            OccultImaginaryFriend im;
            bool doll = OccultImaginaryFriend.TryGetOccultFromSim(s, out im) && !im.IsReal;
            bool any = false, on = ShortcutOn("occultmotivelock");
            foreach (CommodityKind k in kOmlKinds)
            {
                if (!OmlOccultOff(k, plant, plant && d.ToddlerOrBelow, d.IsMummy, d.IsFrankenstein, d.IsMermaid && d.TeenOrAbove, d.IsVampire && d.YoungAdultOrAbove,
                    d.IsAlienEvolved && s.Motives.HasMotive(CommodityKind.AlienBrainPower), doll)) continue;
                Motive m = s.Motives.GetMotive(k);
                if (m == null || (bool)sOmlOff.GetValue(m)) continue;
                any = true;
                if (!on) break;
                s.Motives.ForceSetMax(k);
                s.Motives.DisableMotive(k);
            }
            if (any) PatchCounters()[on ? kOmlFixed : kOmlWould]++;
        }

        static void OmlAfter(Sim s)
        {
            try { OmlRelock(s); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOmlErrors]++; }
        }

        static void OmlWorldLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, OmlSweep, "Ts3Fixes.OccultMotiveLock", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kOmlErrors]++; }
        }

        static void OmlSweep() { foreach (Sim s in new List<Sim>(LotManager.Actors)) OmlAfter(s); }

        public class OmlThawHook
        {
            public void ThawHook()
            {
                ThawOrig();
                OmlAfter(((BuffFrozenSolid.BuffInstancFrozenSolid)(object)this).mFrozenSim);
            }
            public void ThawOrig() { }
        }

        public class OmlServeHook
        {
            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                RemOrig(bm, bi);
                OmlAfter(bm.Actor);
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }

        public class OmlFeastHook
        {
            public void HungerHook(Sim s, bool makeHungry)
            {
                HungerOrig(s, makeHungry);
                OmlAfter(s);
            }
            public void HungerOrig(Sim s, bool makeHungry) { }
        }

        public class OmlCarHook
        {
            // EA's method calls itself for a carried child, so the child passes here too.
            public void FreezeHook(Sim sim, bool shouldFreeze)
            {
                FreezeOrig(sim, shouldFreeze);
                if (!shouldFreeze) OmlAfter(sim);
            }
            public void FreezeOrig(Sim sim, bool shouldFreeze) { }
        }
    }
}
