using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of GardenRest.cs (docs/12614). Real: two townspeople with a garden, EA's action in their queue, EA's own test afterwards.
    // SIMULATED: the water in the plants (one garden wet, one dry; put back at the end). Nothing is saved.
    public static partial class Fixes
    {
        static Sim sGarWet, sGarDry;
        static InteractionInstance sGarWetGo, sGarDryGo;
        static int sGarWork0;
        static readonly Dictionary<Plant, float> sGarWater = new Dictionary<Plant, float>();

        static Sim GarOwner(Lot not)
        {
            for (int pass = 0; pass < 2; pass++)
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.IsHuman || !s.IsNPC || !s.SimDescription.YoungAdultOrAbove || s.LotHome == null || s.LotHome == not || !s.InWorld) continue;
                    if (s.Service != null || s.SimDescription.AssignedRole != null || s.IsTimeForBed || s.IsSleeping || s.Autonomy.SituationComponent.Situations.Count > 0 || s.Posture != s.Standing) continue;
                    if (s.LotCurrent != s.LotHome || (pass == 0 && s.InteractionQueue.Count > 0)) continue;
                    foreach (Plant p in s.LotHome.GetObjects<Plant>())
                        if (p.Alive && p.GetSoil() != null && Plant.WaterTestDisregardGardeningSkill(p, s) | p.WaterLevel > 0f) return s;
                }
            return null;
        }

        static void GarSetWater(Sim s, float level)
        {
            foreach (Plant p in s.LotHome.GetObjects<Plant>())
            {
                if (!sGarWater.ContainsKey(p)) sGarWater[p] = p.WaterLevel;
                p.WaterLevel = level;
            }
        }

        static GardeningMetaObject GarMeta()
        {
            foreach (IMetaObject m in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects) if (m is GardeningMetaObject) return (GardeningMetaObject)m;
            return null;
        }

        static InteractionInstance GarSend(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            InteractionInstance i = GoToGarden.Singleton.CreateInstance(GarMeta(), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return s.InteractionQueue.Add(i) ? i : null;
        }

        // EA's whole test, as autonomy asks it
        static bool GarAsked(Sim s)
        {
            InteractionObjectPair iop = new InteractionObjectPair(GoToGarden.Singleton, GarMeta());
            InteractionInstanceParameters p = new InteractionInstanceParameters(iop, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            GreyedOutTooltipCallback tip = null;
            return IUtil.IsPass(iop.InteractionDefinition.Test(ref p, ref tip));
        }

        static string GarCounts()
        {
            int[] c = PatchCounters();
            return "would " + kGarWould + "=" + (c[kGarWould] > 0 ? 1 : 0) + ", done " + (kGarWould + 1) + "=" + (c[kGarWould + 1] > 0 ? 1 : 0) + ", errors " + (kGarWould + 2) + "=" + c[kGarWould + 2];
        }

        public static object GardenRestCheck(string what)
        {
            bool on = ShortcutOn("gardenrest");
            string line = "gardenrest " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += GarCounts();
                else if (what == "order")
                {
                    sGarUntil.Clear(); sGarTold.Clear(); sGarWater.Clear();
                    c[kGarWould] = c[kGarWould + 1] = 0;
                    sGarWet = GarOwner(null); sGarDry = sGarWet == null ? null : GarOwner(sGarWet.LotHome);
                    if (sGarDry == null || GarMeta() == null) line += "not two townspeople at home with a garden";
                    else
                    {
                        sGarWork0 = c[kGarWould + 4];
                        GarSetWater(sGarWet, 100f); GarSetWater(sGarDry, -40f);
                        sGarWetGo = GarSend(sGarWet); sGarDryGo = GarSend(sGarDry);
                        line += "sent, asked before " + GarAsked(sGarWet) + " " + GarAsked(sGarDry);
                    }
                }
                else if (sGarWet == null || sGarDry == null || sGarWet.HasBeenDestroyed || sGarDry.HasBeenDestroyed || sGarWetGo == null || sGarDryGo == null) line += "nobody was sent; verdict: SETUP";
                else
                {
                    bool over = !sGarWet.InteractionQueue.HasInteraction(sGarWetGo) && !sGarDry.InteractionQueue.HasInteraction(sGarDryGo);
                    bool wet = GarAsked(sGarWet), dry = GarAsked(sGarDry);
                    int work = c[kGarWould + 4] - sGarWork0;
                    foreach (KeyValuePair<Plant, float> p in sGarWater) if (!p.Key.HasBeenDestroyed) p.Key.WaterLevel = p.Value;
                    sGarWater.Clear();
                    line += "both visits over " + over + ", with work " + work + "; the one with nothing to do may be sent again at once " + wet + ", the one who watered " + dry
                        + "; verdict: " + (!over || work < 1 ? "SETUP" : !dry ? "WRONG" : wet ? "BROKEN" : "FIXED");
                    sGarWet = sGarDry = null; sGarWetGo = sGarDryGo = null;
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
