using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // burnunseen_force (repro burnunseen-force, docs/2978).
    //   {op: "run"}    a new NPC on a community lot without a Sim of the player burns for one minute; what happens when its time is up?
    //   {op: "read"}   the result. The Sim is removed at the end.
    public static partial class Handlers
    {
        static Dictionary<string, object> sBuf;

        static void RegisterForceBurnUnseen() { Dispatcher.Register("burnunseen_force", ForceBurnUnseen); }

        static void BufRun(Dictionary<string, object> r)
        {
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l.LotType != LotType.Commercial || l.CountObjects<Sims3.Gameplay.Abstracts.GameObject>() == 0) continue;
                bool player = false;
                foreach (Sim s in l.GetSims()) player |= s.IsSelectable;
                if (!player && (lot == null || l.LotId < lot.LotId)) lot = l;
            }
            if (lot == null) throw new McpException("setup: no community lot without a Sim of the player");
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = "Test"; d.LastName = "Fire";
            Household h = Household.Create();
            h.SetName("Fire");
            h.Add(d);
            Sim npc = d.Instantiate(lot.GetRandomPosition(false, true, TerrainType.LotTerrain, (sbyte)0));
            try
            {
                Ticks(30);
                if (npc == null || npc.LotCurrent != lot) throw new McpException("setup: the new Sim is not on the lot");
                npc.BuffManager.AddElement(BuffNames.OnFire, 1f, Origin.FromFire);
                if (!npc.BuffManager.HasElement(BuffNames.OnFire)) throw new McpException("setup: the Sim did not catch fire");
                DateAndTime from = SimClock.CurrentTime();
                BuffInstance first = npc.BuffManager.GetElement(BuffNames.OnFire);
                // The autonomy manager does this for a Sim far away when its turn comes, about every half hour or much later.
                for (int i = 0; i < 60 && npc.BuffManager.GetElement(BuffNames.OnFire) == first; i++) { Ticks(10); npc.Autonomy.Update(); }
                string min = SimClock.ElapsedTime(TimeUnit.Minutes, from).ToString("0.0");
                BuffInstance now = npc.BuffManager.GetElement(BuffNames.OnFire);
                if (now == first) throw new McpException("setup: the time of the fire was not up after " + min + " min");
                r["after"] = "after " + min + " min the time is up: set on fire again " + (now != null) + ", can be killed " + npc.CanBeKilled();
                r["ok"] = now == null;
            }
            finally
            {
                if (npc != null) npc.Destroy();
                h.Destroy();
                foreach (Sims3.Gameplay.Objects.Fire fire in lot.GetObjects<Sims3.Gameplay.Objects.Fire>()) fire.Destroy();
            }
        }

        static object ForceBurnUnseen(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sBuf != null && !sBuf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sBuf = Util.Obj();
                RunAsync("burnunseen_force", delegate
                {
                    try { BufRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sBuf == null) throw new McpException("not started");
            if (!sBuf.ContainsKey("done")) throw new McpException("still running");
            if (sBuf.ContainsKey("error")) throw new McpException((string)sBuf["error"]);
            Dictionary<string, object> o = Util.Obj();
            o["after"] = sBuf["after"];
            o["line"] = "burnunseen force (switch " + (ModOn("burnunseen") == true ? "on" : "off") + "); verdict: " + ((bool)sBuf["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
