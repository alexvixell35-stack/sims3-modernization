using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // simulonvload_force (repro simulonvload-force, docs/2181): a SimulonV collectable (dark matter, star dust) adds
    // "Put in Inventory" and the inventory "Place" only in OnCreation; both lists are not saved, so a loaded one has neither.
    //   {op: "setup"}   a dark matter collectable is created out of the world (EA's CreateObjectOutOfWorld; OnCreation
    //                   gives it both interactions). Then its interaction list and its item component's inventory list
    //                   are emptied: the state a loaded save leaves (both are [Persistable(false)]).
    //   {op: "trigger"} EA's own OnStartup on it (AbstractArtObject.OnStartup, the call a load makes after OnLoad). The
    //                   counters are read right around the call.
    //   {op: "read"}    line "simulonvload force (switch off|on): ...; verdict: BROKEN|FIXED|UNEXPECTED" + counter deltas.
    //                   BROKEN = both still missing and the would counter up; FIXED = both back and fixed up.
    //   {op: "undo"}    destroys the object.
    public static partial class Handlers
    {
        static void RegisterForceSimulonVLoad() { Dispatcher.Register("simulonvload_force", ForceSimulonVLoad); }

        static SimulonVCollectable sSvfObj;
        static int[] sSvfBase, sSvfAfter;
        const int kSvfFixed = 29390, kSvfWould = 29391, kSvfErr = 29392;

        static int[] SvfCounters1401()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSvfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SvfHas(List<InteractionObjectPair> list, InteractionDefinition def)
        {
            if (list == null) return false;
            foreach (InteractionObjectPair p in list) if (p != null && object.ReferenceEquals(p.InteractionDefinition, def)) return true;
            return false;
        }

        static int SvfPresent(SimulonVCollectable o)
        {
            ItemComponent item = o.ItemComp;
            return (SvfHas(o.Interactions, PutInInventory.Singleton) ? 1 : 0) + (item != null && SvfHas(item.InteractionsInventory, IPlaceableObject_Place.Singleton) ? 1 : 0);
        }

        static object ForceSimulonVLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo")
            {
                bool had = sSvfObj != null && !sSvfObj.HasBeenDestroyed;
                if (had) sSvfObj.Destroy();
                sSvfObj = null;
                r["undone"] = had;
                return r;
            }
            if (op == "setup")
            {
                if (sSvfObj != null && !sSvfObj.HasBeenDestroyed) sSvfObj.Destroy();
                sSvfObj = GlobalFunctions.CreateObjectOutOfWorld("darkMatter", ProductVersion.EP11) as SimulonVCollectable;
                if (sSvfObj == null) throw new McpException("simulonvload_force: could not create a dark matter collectable (Into the Future not installed?)");
                ItemComponent item = sSvfObj.ItemComp;
                if (item == null || SvfPresent(sSvfObj) != 2) throw new McpException("simulonvload_force: a new collectable has " + SvfPresent(sSvfObj) + " of its 2 interactions, expected 2");
                sSvfObj.Interactions.Clear();          // not saved: empty after a load
                item.InteractionsInventory.Clear();    // not saved: empty after a load
                sSvfBase = (int[])SvfCounters1401().Clone();
                sSvfAfter = null;
                return r;
            }
            if (sSvfObj == null || sSvfObj.HasBeenDestroyed || sSvfBase == null) throw new McpException("simulonvload_force: run op setup first");
            if (op == "trigger")
            {
                sSvfBase = (int[])SvfCounters1401().Clone();
                sSvfObj.OnStartup();
                sSvfAfter = (int[])SvfCounters1401().Clone();
                return r;
            }
            if (op != "read") throw new McpException("simulonvload_force: op setup|trigger|read|undo");
            if (sSvfAfter == null) throw new McpException("simulonvload_force: run op trigger before read");
            int have = SvfPresent(sSvfObj);
            int would = sSvfAfter[kSvfWould] - sSvfBase[kSvfWould], fixedN = sSvfAfter[kSvfFixed] - sSvfBase[kSvfFixed], err = sSvfAfter[kSvfErr] - sSvfBase[kSvfErr];
            bool? on = ModOn("simulonvload");
            string verdict = err > 0 ? "UNEXPECTED" : have == 0 && would == 2 && fixedN == 0 ? "BROKEN" : have == 2 && fixedN == 2 && would == 0 ? "FIXED" : "UNEXPECTED";
            r["line"] = "simulonvload force (switch " + (on == true ? "on" : "off") + "): dark matter after EA's OnStartup with empty interaction lists: "
                + have + "/2 interactions (Put in Inventory, Place); left missing " + would + ", added again " + fixedN + ", errors " + err + "; verdict: " + verdict;
            r["would_29391"] = would; r["fixed_29390"] = fixedN; r["errors_29392"] = err;
            return r;
        }
    }
}
