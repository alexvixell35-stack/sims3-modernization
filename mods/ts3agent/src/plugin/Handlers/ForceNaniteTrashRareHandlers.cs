using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // nanitetrashrare_force (repro nanitetrashrare-force, docs/2071): EA's FutureTrashPile.CleanWithNanites.Run rolls
    // RandomChance(kChanceOfBetterNanite) after removing the terrarium; on a hit only Common/Uncommon upgrade, a Rare one keeps
    // LiteNanite (a downgrade on the "better" roll).
    //   {op: "setup"}   the selected Sim; EA's Terrarium.Create(NaniteData.RareNanites[0]) goes into its inventory, and one
    //                   FutureTrashPile (EA's FutureTrashPileData medator list) is placed next to it. Remembers the counters.
    //   {op: "trigger"} pushes EA's CleanWithNanites (user-directed) on the pile with the Rare terrarium as the picked object.
    //   {op: "read"}    line "nanitetrashrare force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas since setup.
    //                   BROKEN = the Rare terrarium reached EA's roll with the fix not acting (would up, fixed 0; a hit makes LiteNanite);
    //                   FIXED = EA's chance was zeroed for it (fixed up, would 0), so EA picks the same rarity.
    //   {op: "undo"}    destroys the pile, the terrarium and the nanite the interaction threw, when still there.
    public static partial class Handlers
    {
        static void RegisterForceNaniteTrashRare() { Dispatcher.Register("nanitetrashrare_force", ForceNaniteTrashRare); }

        static Sim sNtfSim;
        static GameObject sNtfPile, sNtfTerr;
        static Vector3 sNtfPos;
        static int[] sNtfBase;
        const int kNtfClaimed = 24120, kNtfWould = 24121, kNtfFixed = 24122, kNtfErr = 24123;

        static int[] NtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kNtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceNaniteTrashRare(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                NtfUndo();
                Sim s = Util.ActiveSim();
                if (s.Inventory == null) throw new McpException("nanitetrashrare_force: the selected Sim has no inventory");
                InsectType rare = NaniteData.RareNanites[0];
                Terrarium t = Terrarium.Create(rare);
                if (!(t is NaniteTerrarium) || t.Data == null || t.Data.Rarity != InsectRarity.Rare)
                {
                    if (t != null) t.Destroy();
                    throw new McpException("nanitetrashrare_force: EA's Terrarium.Create gave no Rare NaniteTerrarium (Into the Future not installed?)");
                }
                if (!s.Inventory.TryToAdd(t)) { t.Destroy(); throw new McpException("nanitetrashrare_force: the terrarium did not fit the Sim's inventory"); }
                sNtfSim = s; sNtfTerr = t;
                // FutureTrashPileData lists what a Sim finds in a pile (Flamingo, ...), not the piles: they are EP11's own objects.
                const string kPile = "trashPileFutureSmall";
                GameObject made = GlobalFunctions.CreateObjectOutOfWorld(kPile, ProductVersion.EP11) as GameObject;
                FutureTrashPile pile = made as FutureTrashPile;
                if (pile == null)
                {
                    if (made != null) made.Destroy();
                    throw new McpException("nanitetrashrare_force: could not create the trash pile " + kPile);
                }
                sNtfPile = pile;
                Vector3 pos = s.Position + s.ForwardVector * 2f, fwd = s.ForwardVector;
                if (!GlobalFunctions.FindGoodLocationNearby(pile, ref pos, ref fwd)) throw new McpException("nanitetrashrare_force: no free spot for the trash pile near the Sim");
                pile.SetPosition(pos); pile.SetForward(fwd); pile.AddToWorld();
                sNtfPos = pos;
                sNtfBase = (int[])NtfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["terrarium"] = rare.ToString(); r["pile"] = kPile;
                return r;
            }
            if (op == "undo") { bool had = sNtfPile != null; NtfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sNtfSim == null || sNtfBase == null || sNtfPile == null) throw new McpException("nanitetrashrare_force: run op setup first");
            if (op == "trigger")
            {
                Type ct = typeof(FutureTrashPile).GetNestedType("CleanWithNanites", BindingFlags.NonPublic | BindingFlags.Public);
                FieldInfo f = ct == null ? null : ct.GetField("Singleton", BindingFlags.Public | BindingFlags.Static);
                InteractionDefinition def = f == null ? null : f.GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("nanitetrashrare_force: FutureTrashPile.CleanWithNanites.Singleton not found");
                InteractionInstance ii = def.CreateInstance(sNtfPile, sNtfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                List<object> sel = new List<object>(); sel.Add(sNtfTerr);
                ii.SelectedObjects = sel;
                bool added = sNtfSim.InteractionQueue.Add(ii);
                Dictionary<string, object> tr = Util.Obj();
                tr["pushed"] = added;
                if (!added) throw new McpException("nanitetrashrare_force: the Sim's queue refused CleanWithNanites");
                return tr;
            }
            if (op != "read") throw new McpException("nanitetrashrare_force: op setup|trigger|read|undo");
            int[] c = NtfCounters();
            int claimed = c[kNtfClaimed] - sNtfBase[kNtfClaimed], would = c[kNtfWould] - sNtfBase[kNtfWould], fixd = c[kNtfFixed] - sNtfBase[kNtfFixed], err = c[kNtfErr] - sNtfBase[kNtfErr];
            string got = "none";
            foreach (InsectJig j in Sims3.Gameplay.Queries.GetObjects<InsectJig>(sNtfPos, 12f))
            {
                InsectData idata;
                if (j != null && InsectData.sData.TryGetValue(j.InsectType, out idata)) got = j.InsectType + " (" + idata.Rarity + ")";
            }
            bool terrGone = sNtfTerr == null || sNtfTerr.HasBeenDestroyed || !sNtfSim.Inventory.Contains(sNtfTerr);
            bool? on = ModOn("nanitetrashrare");
            string verdict = err > 0 || claimed == 0 || !terrGone ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && got.EndsWith("(Rare)", StringComparison.Ordinal) ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["thrown"] = got != "none";
            res["line"] = "nanitetrashrare force (switch " + (on == true ? "on" : "off") + "): " + sNtfSim.FullName + " cleaned a trash pile with a Rare terrarium"
                + (terrGone ? "" : " (terrarium still in the inventory: Run did not reach the roll)") + ", nanite thrown " + got
                + "; runs " + claimed + ", left to EA's roll " + would + ", chance zeroed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["claimed_24120"] = claimed; res["would_24121"] = would; res["fixed_24122"] = fixd; res["errors_24123"] = err;
            return res;
        }

        static void NtfUndo()
        {
            if (sNtfPile != null && !sNtfPile.HasBeenDestroyed) sNtfPile.Destroy();
            if (sNtfTerr != null && !sNtfTerr.HasBeenDestroyed)
            {
                if (sNtfSim != null && sNtfSim.Inventory != null && sNtfSim.Inventory.Contains(sNtfTerr)) sNtfSim.Inventory.TryToRemove(sNtfTerr);
                sNtfTerr.Destroy();
            }
            if (sNtfPile != null)
                foreach (InsectJig j in Sims3.Gameplay.Queries.GetObjects<InsectJig>(sNtfPos, 12f)) if (j != null && !j.HasBeenDestroyed) j.Destroy();
            sNtfPile = null; sNtfTerr = null; sNtfSim = null; sNtfBase = null;
        }
    }
}
