using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // strangerindoors (docs/2282): Sims whom nobody let in walk into a private home to sing karaoke, bowl or play at the arcade table, and chat with
    // the family once they are inside.
    // EA's rows of these actions carry the finer rules (outdoors, on public lots, or greeted) and AllowOnAllLots as well. Autonomy.CheckAvailabilityOnLot
    // tests that flag first, so the finer rules never count. A passer-by takes the nearest home he knows within 100 m as his own surroundings
    // (FindClosestLotForLocalAutonomy), and a Sim who stands indoors on a lot may use everything there.
    // The rows get a scoring function, which EA asks for free will only: a stranger scores 0 for such an object in a private home. No method is hooked,
    // a player's order never comes here, and other rows cost nothing.
    public static partial class Fixes
    {
        const ushort kSgiRow = 0x04 | 0x10 | 0x40;  // Availability.FlagField: outdoors for strangers, greeted Sims, all lots (internal in EA's assembly)
        const float kSgiFun = 10f;                  // pastimes only: work, care and repair keep EA's rule
        static readonly int kSl_strangerindoors = SwSlot("strangerindoors");
        static readonly ScoringFunctionDelegate sSgiScore = SgiScore;
        static readonly Dictionary<InteractionTuning, ScoringFunctionDelegate> sSgiOld = new Dictionary<InteractionTuning, ScoringFunctionDelegate>();
        static int sSgiRefused;

        static void ApplyStrangerIndoors()
        {
            World.OnWorldLoadFinishedEventHandler += SgiWorldLoaded;
            SgiPass();  // this may be the first world load itself
        }

        static void SgiWorldLoaded(object sender, EventArgs e) { SgiPass(); }

        public static void SgiPass()
        {
            if (!ShortcutOn("strangerindoors")) return;
            try
            {
                FieldInfo flags = typeof(Availability).GetField("mFlags", BindingFlags.Instance | BindingFlags.NonPublic);
                int rows = 0;
                foreach (InteractionTuning t in InteractionTuning.sAllTunings.Values)
                {
                    if (t == null || t.Availability == null || t.mTradeoff == null || t.FullObjectName == null) continue;
                    if (!t.FullObjectName.StartsWith("Sims3.Gameplay.Objects.", StringComparison.Ordinal) && !t.FullObjectName.StartsWith("Sims3.Store.Objects.", StringComparison.Ordinal)) continue;
                    if (t.ScoringFunction == sSgiScore || t.ScoringFunctionOnlyAppliesToSpecificCommodity != CommodityKind.None || !SgiPastime(t)) continue;
                    if ((Convert.ToUInt16(flags.GetValue(t.Availability)) & kSgiRow) != kSgiRow) continue;
                    if (t.ScoringFunction != null) sSgiOld[t] = t.ScoringFunction;
                    t.ScoringFunction = sSgiScore;
                    rows++;
                }
                if (rows > 0) DiagLine("strangerindoors: " + rows + " pastimes in private homes are for guests only");
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DiagLine("strangerindoors: " + e.GetType().Name + " " + e.Message); }
        }

        static bool SgiPastime(InteractionTuning t)
        {
            foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.Commodity == CommodityKind.Fun && c.ConstantChange >= kSgiFun) return true;
            return false;
        }

        public static float SgiScore(Sim actor, InteractionObjectPair iop)
        {
            if (SwOn(kSl_strangerindoors) && SgiStranger(actor, iop.Target)) { sSgiRefused++; return 0f; }
            ScoringFunctionDelegate old;
            return sSgiOld.TryGetValue(iop.Tuning, out old) ? old(actor, iop) : 1f;
        }

        // EA's own order of rules in CheckAvailabilityOnLot, without the flag for all lots.
        static bool SgiStranger(Sim actor, IGameObject target)
        {
            Lot lot = target.LotCurrent;
            if (lot == null || lot.IsWorldLot || !lot.IsResidentialLot || lot.IsDormitoryLot || lot == actor.LotHome) return false;
            if (target.InInventory || target.IsOutside || target.IsInPublicResidentialRoom) return false;
            if (actor.LotCurrent == lot && !actor.IsOutside && !actor.IsInPublicResidentialRoom) return false;
            return actor.Service == null && !actor.IsGreetedOnLot(lot) && !lot.IsResidentialOwnedBy(actor);
        }

        // For the repro.
        public static string StrangerIndoorsState() { return "rows with an own scoring function " + sSgiOld.Count + ", refused so far " + sSgiRefused; }
    }
}
