using System;
using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ghostpool (docs/2286, tuning kGhostPool, on). Some lots hold Pool and BuildableFountain objects without a pool or fountain: nowhere to get in,
    // and the engine names none or another object for the water at that spot. EA's own Bridgeport has seven on five lots, some community worlds dozens.
    // The game's scripts still take them for pools: "Relax" on a pool lounger and "Ask to Go Skinny Dipping" go to the nearest Pool object of the lot,
    // find no way in and give up. Each one also plays its own water sound.
    // One sim hour after a world is up such objects are deleted. The real pool or fountain beside them is not touched. Household lots too.
    public static partial class Fixes
    {
        static AlarmHandle sGploAlarm = AlarmHandle.kInvalidHandle;
        static string sGploLast = "not run yet";

        static void ApplyGhostPool()
        {
            World.OnWorldLoadFinishedEventHandler -= GploWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += GploWorldLoaded;
        }

        // not at once: the engine works out rooms and pool edges of the lots while the world comes up
        static void GploWorldLoaded(object sender, EventArgs e)
        {
            if (!ShortcutOn("ghostpool")) return;
            sGploAlarm = AlarmManager.Global.AddAlarm(1f, TimeUnit.Hours, GploSweep, "ts3fixes ghostpool", AlarmType.NeverPersisted, null);
        }

        static void GploSweep()
        {
            if (!ShortcutOn("ghostpool")) return;
            try { GhostPoolSweep(); }
            catch (Exception ex) { DiagLine("ghostpool: error " + ex.GetType().Name); }
        }

        // The engine puts the object of a pool or fountain on one of its tiles, so for a real one it names the object itself there.
        static bool GploIsGhost(Pool p)
        {
            Type t = p.GetType();   // not a custom object made from the class
            return (t == typeof(Pool) || t == typeof(BuildableFountain)) && !p.InUse && p.PoolPortalComponent != null && p.PoolPortalComponent.GetNumLanes() == 0
                && World.GetPoolObjectIdForPoolBelowPosition(p.Position) != p.ObjectId && World.GetPoolObjectIdForPoolBelowPosition(p.Position + new Vector3(0f, 0.25f, 0f)) != p.ObjectId;
        }

        // Also a check: reflect_call Ts3Fixes.Fixes.GhostPoolSweep
        public static string GhostPoolSweep()
        {
            int gone = 0, kept = 0;
            Dictionary<Lot, int> lots = new Dictionary<Lot, int>();
            foreach (Pool p in Sims3.Gameplay.Queries.GetObjects<Pool>())
            {
                Lot lot = p.LotCurrent;
                if (lot == null || lot.IsWorldLot || !p.InWorld || !GploIsGhost(p)) continue;
                // no pool room at all: the lot may just not be worked out yet
                if (World.GetPoolRooms(lot.LotId).Length == 0) { kept++; continue; }
                lots[lot] = (lots.ContainsKey(lot) ? lots[lot] : 0) + 1;
                p.Destroy();
                gone++;
            }
            foreach (KeyValuePair<Lot, int> kv in lots) DiagLine("ghostpool: " + kv.Key.Name + ", " + kv.Value + " pool or fountain object(s) without water deleted");
            return sGploLast = "ghostpool: " + gone + " deleted, " + kept + " kept (no pool room on the lot to compare with)";
        }

        // Check: reflect_call Ts3Fixes.Fixes.GhostPoolState
        public static string GhostPoolState() { return sGploLast; }
    }
}
