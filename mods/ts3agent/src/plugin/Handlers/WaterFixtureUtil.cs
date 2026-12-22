using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Shared by the water forced repros of 2026-12-22 (slidelounger_force, poolsafelatch_force, fatigueguardpool_force):
    // find a pool object of a script class in the world, or make one from the Buy catalogue. The same file is added by each
    // of those branches, byte for byte, so they merge without a conflict.
    public static partial class Handlers
    {
        // In-world objects of class t, the ones on the given lot first, then community lots, then the rest.
        static List<GameObject> WfxInWorld(Type t, Lot prefer)
        {
            List<GameObject> first = new List<GameObject>(), second = new List<GameObject>(), rest = new List<GameObject>();
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>())
            {
                if (g == null || g.HasBeenDestroyed || !g.InWorld || !t.IsInstanceOfType(g)) continue;
                Lot lot = g.LotCurrent;
                if (lot != null && lot == prefer) first.Add(g);
                else if (lot != null && !lot.IsWorldLot && lot.IsCommunityLot) second.Add(g);
                else rest.Add(g);
            }
            first.AddRange(second);
            first.AddRange(rest);
            return first;
        }

        // A new object of class t from the Buy catalogue, out of world (products whose names hold a hint are tried first,
        // at most max products are created and destroyed on the way); null when the catalogue has none.
        static GameObject WfxCreate(Type t, string[] hints, int max, out string product)
        {
            product = null;
            List<BuildBuyProduct> first = new List<BuildBuyProduct>(), rest = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in Catalog())
            {
                string nm = ((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant();
                bool hint = false;
                foreach (string s in hints) if (nm.IndexOf(s, StringComparison.Ordinal) >= 0) { hint = true; break; }
                (hint ? first : rest).Add(p);
            }
            first.AddRange(rest);
            int n = 0;
            foreach (BuildBuyProduct p in first)
            {
                if (n++ >= max) break;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (t.IsInstanceOfType(g)) { product = p.ObjectInstanceName ?? KeyString(p.ProductResourceKey); return g; }
                try { g.Destroy(); } catch (Exception) { }
            }
            return null;
        }

        static bool WfxIntersects(GameObject of, GameObject other)
        {
            GameObject[] r = Sims3.Gameplay.Queries.GetObjectsIntersectingObject(of.ObjectId);
            if (r == null) return false;
            foreach (GameObject g in r) if (g == other) return true;
            return false;
        }

        static int[] WfxCounters(int need, string who)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= need) throw new McpException(who + ": ts3fixes counters missing or too short (ts3fixes not loaded, or a package without this fix)");
            return c;
        }
    }
}
