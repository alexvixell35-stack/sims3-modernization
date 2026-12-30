using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;

namespace Ts3Fixes
{
    // docs/370 §63 harness check (reflect_call Ts3Fixes.Fixes.CloudedHolderCheck, queue clouded-holdersr2-1205): per-holder steps on
    // born lots. Each op pages in born rows one by one until one holds the holder (only that lot), then acts with EA's own calls
    // and logs one line "cloudedborn: holder <op> ok|FAIL ...". "piano" / "tube" push the active Sim's first matching interaction
    // (a player click); "*-check" reads the result later. Test-only: changes nothing unless a queue calls it.
    public static partial class Fixes
    {
        static GameObject sHcTarget;

        // the first object of type t on a born row's lot, that lot paged in (rows tried in row order); null = none
        static GameObject CbHolderFind(Type t, bool communityOnly)
        {
            List<ulong> ids = new List<ulong>();
            int n = CbCount();
            for (int i = 0; i < n; i++) ids.Add(CloudedIc.Id(i));
            foreach (ulong id in ids)
            {
                Lot lot = LotManager.GetLot(id);
                if (!CloudedHolderCheckCore.RowOk(lot != null, communityOnly, lot != null && lot.IsCommunityLot, lot != null && lot == Household.ActiveHouseholdLot)) continue;
                if (!CbPageIn(id, "holder check")) continue;
                foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && t.IsInstanceOfType(g)) return g;
            }
            return null;
        }

        static string CbHolderPush(GameObject g, string word)
        {
            Sim sim = Sim.ActiveActor;
            if (sim == null || g == null) return "no sim or target";
            foreach (InteractionObjectPair p in g.Interactions)
            {
                string name = p.InteractionDefinition.GetType().FullName;
                if (name.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) continue;
                InteractionInstance ii = p.InteractionDefinition.CreateInstance(g, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (ii != null && sim.InteractionQueue.Add(ii)) return "pushed " + name;
            }
            return "no " + word + " interaction";
        }

        static string CbHolderLine(string op, bool ok, string what)
        {
            string l = "cloudedborn: holder " + op + " " + (ok ? "ok" : "FAIL") + " " + what;
            DiagLine(l);
            ShortcutLog(l);
            return l;
        }

        public static string CloudedHolderCheck(string op)
        {
            try
            {
                switch (op)
                {
                    case "piano":
                        sHcTarget = CbHolderFind(typeof(Sims3.Gameplay.Skills.Piano), true);
                        return CbHolderLine(op, sHcTarget != null, sHcTarget == null ? "no born community piano" : CbHolderPush(sHcTarget, "Play"));
                    case "tube":
                        sHcTarget = CbHolderFind(typeof(Sims3.Gameplay.Objects.TubeElevator), false);
                        return CbHolderLine(op, sHcTarget != null, sHcTarget == null ? "no born tube elevator" : CbHolderPush(sHcTarget, "Ride"));
                    case "use-check":
                    {
                        Sim sim = Sim.ActiveActor;
                        InteractionInstance cur = sim == null ? null : sim.CurrentInteraction;
                        bool ok = CloudedHolderCheckCore.UseOk(cur != null, sHcTarget != null, cur != null && cur.Target == sHcTarget);
                        return CbHolderLine(op, ok, cur == null ? "idle" : cur.GetType().FullName);
                    }
                    case "horsejump":
                    {
                        GameObject g = CbHolderFind(typeof(Sims3.Gameplay.Objects.HobbiesSkills.HorseJump), false);
                        if (g == null) return CbHolderLine(op, false, "no born horse jump");
                        Type hj = typeof(Sims3.Gameplay.Objects.HobbiesSkills.HorseJump);
                        FieldInfo next = hj.GetField("mNextConnectingJump", kCbAny), prev = hj.GetField("mPreviousConnectingJump", kCbAny);
                        int jumps = 0, linked = 0;
                        foreach (GameObject j in g.LotCurrent.GetObjects<Sims3.Gameplay.Objects.HobbiesSkills.HorseJump>())
                        { jumps++; if (next.GetValue(j) != null || prev.GetValue(j) != null) linked++; }
                        return CbHolderLine(op, CloudedHolderCheckCore.JumpsOk(jumps, linked), "jumps " + jumps + " linked " + linked);
                    }
                    case "spawner":
                    {
                        GameObject g = CbHolderFind(typeof(ObjectSpawner), false);
                        if (g == null) return CbHolderLine(op, false, "no born spawner");
                        FieldInfo set = typeof(ObjectSpawner).GetField("mObjectSet", kCbAny);
                        int sp = 0, over = 0, items = 0;
                        foreach (ObjectSpawner s in g.LotCurrent.GetObjects<ObjectSpawner>())
                        {
                            if (s == null || s.TuningObjectSpawner == null) continue;
                            int c = ((System.Collections.ICollection)set.GetValue(s)).Count;
                            sp++; items += c; if (CloudedHolderCheckCore.OverCapacity(c, s.TuningObjectSpawner.MaxSpawnCapacity)) over++;
                        }
                        return CbHolderLine(op, over == 0, "lot=0x" + g.LotCurrent.LotId.ToString("X16") + " spawners " + sp + " items " + items + " over-capacity " + over);
                    }
                    case "stone":
                    {
                        WeatherStone w = WeatherStone.Instance;
                        if (w != null && !w.HasBeenDestroyed) return CbHolderLine(op, true, "already live (EA spawned it)");
                        int paged = sCbStonePaged;
                        WeatherStone.TrySpawnWeatherStone();   // EA's own call (hooked by kCloudedWeatherStone)
                        w = WeatherStone.Instance;
                        bool live = w != null && !w.HasBeenDestroyed;
                        bool onOut = live && w.LotCurrent != null && CbIndex(w.LotCurrent.LotId) >= 0;   // a stone beside a lot still out = the gap
                        return CbHolderLine(op, CloudedHolderCheckCore.StoneOk(live, WeatherStone.ShouldSpawn, onOut), "live " + live + " should " + WeatherStone.ShouldSpawn + " paged " + (sCbStonePaged - paged) + " on-out-lot " + onOut);
                    }
                }
                return CbHolderLine(op, false, "unknown op");
            }
            catch (Exception x) { return CbHolderLine(op, false, "threw " + x.GetType().Name + ": " + x.Message); }
        }
    }
}
