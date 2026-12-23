using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Shared by the forced repros that need a show stage. The same file is in several branches: change it in all of them or in none.
    public static partial class Handlers
    {
        // The small stage of Showtime by its key: it is not among the products the buy catalogue lists, so buy_object finds none.
        // It goes on the home lot, else (not with homeOnly) on the first lot with room for it. It is in the caller's list before it
        // is placed, so the caller's undo destroys it also when the setup stops here.
        static ShowStage ForceShowStageMake(List<GameObject> made, bool homeOnly, Dictionary<string, object> r)
        {
            ShowStage stage = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98D191, 0x319E4F1D, 0x58000000)) as ShowStage;
            if (stage == null) throw new McpException("setup: the game makes no show stage (Showtime is not installed)");
            made.Add(stage);
            List<Lot> lots = new List<Lot>();
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home != null) lots.Add(home);
            if (!homeOnly) foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot) lots.Add(l);
            foreach (Lot l in lots)
            {
                Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(stage, ref pos, ref fwd) && !NearLotCorner(stage, l, ref pos, ref fwd)) continue;
                if (LotManager.GetLotAtPoint(pos) != l) continue;
                stage.SetPosition(pos);
                stage.SetForward(fwd);
                stage.AddToWorld();
                r["stage_made"] = "on lot " + l.LotId.ToString("X") + (l == home ? " (home)" : "");
                if (stage.LotCurrent != l) throw new McpException("setup: the new show stage is not on its lot");
                return stage;
            }
            throw new McpException(homeOnly ? "setup: the home lot has no room for a show stage" : "setup: no lot has room for a show stage");
        }
    }
}
