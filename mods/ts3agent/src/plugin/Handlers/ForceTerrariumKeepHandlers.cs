using System;
using System.Collections.Generic;
using System.IO;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CustomContent;

namespace Ts3Agent
{
    // terrariumkeep_force (docs/2298): a full cage and its pet are packed into the family inventory, each goes through EA's ExportContent and into a new
    // object through ImportContent, as a move to another town does; then EA's own OnHandToolPlacement runs on the new cage. All four objects are destroyed.
    //   {name: "..."}   part of the catalog name of the cage, when none of the usual words finds one
    public static partial class Handlers
    {
        static void RegisterForceTerrariumKeep() { Dispatcher.Register("terrariumkeep_force", TrkForce); }

        static GameObject TrkCopy(GameObject from, GameObject to, ObjectIdTable old, ObjectIdTable made)
        {
            MemoryStream m = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(m));
            bool ok = from.ExportContent(new ResKeyTable(), old, w);
            w.Close();
            m.Position = 0;
            PropertyStreamReader r = new PropertyStreamReader();
            if (!ok || !r.Open(new BinaryReader(m)) || !to.ImportContent(new ResKeyTable(), made, r)) throw new McpException("EA refused the copy of " + from.GetType().Name);
            return to;
        }

        static MinorPetTerrarium TrkCage(string name, out ResourceKey key)
        {
            string[] words = name != "" ? new string[] { name.ToLowerInvariant() } : new string[] { "terrarium", "cage", "habitat", "tank", "rodent", "lizard", "snake", "turtle" };
            foreach (BuildBuyProduct p in SortedCatalog())
            {
                string n = (p.CatalogName ?? "").ToLowerInvariant();
                if (!Array.Exists(words, delegate(string w) { return n.IndexOf(w) >= 0; })) continue;
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                MinorPetTerrarium t = o as MinorPetTerrarium;
                if (t != null) { key = p.ProductResourceKey; return t; }
                if (o != null) o.Destroy();
            }
            throw new McpException("no terrarium or bird cage in the catalog: give a part of its name");
        }

        static object TrkForce(Args a)
        {
            RequireLive();
            Household h = Household.ActiveHousehold;
            if (h == null || h.SharedFamilyInventory == null) throw new McpException("no active household");
            Inventory family = h.SharedFamilyInventory.Inventory;
            List<GameObject> made = new List<GameObject>();
            try
            {
                ResourceKey key;
                MinorPetTerrarium cage = TrkCage(a.Str("name", ""), out key);
                made.Add(cage);
                MinorPet pet = null;
                MinorPetSpecies kind = MinorPetSpecies.Undefined;
                foreach (MinorPetSpecies p in Enum.GetValues(typeof(MinorPetSpecies)))
                {
                    MinorPet one = MinorPet.Make(p, true, false) as MinorPet;
                    if (one == null) continue;
                    made.Add(one);
                    if (cage.AllowsPetType(one.Data.MinorPetType)) { pet = one; kind = p; break; }
                }
                if (pet == null) throw new McpException("no pet fits into " + cage.GetType().Name);
                pet.MyTerrarium = cage;   // EA sets it when the pet lives in the cage
                int full = cage.TerrariumTuning.NumFoodServings;
                cage.UpdateFoodState(full - cage.NumFoodServings);
                if (!family.TryToAdd(cage) || !family.TryToAdd(pet)) throw new McpException("the family inventory refused them");

                MinorPetTerrarium cage2 = (MinorPetTerrarium)GlobalFunctions.CreateObjectOutOfWorld(key);
                made.Add(cage2);
                MinorPet pet2 = (MinorPet)MinorPet.Make(kind, true, false);
                made.Add(pet2);
                // EA's table: the same place in the list is the old object at the export and the new one at the import
                ObjectIdTable old = new ObjectIdTable(), now = new ObjectIdTable();
                old.AddId(cage.ObjectId); old.AddId(pet.ObjectId);
                now.AddId(cage2.ObjectId); now.AddId(pet2.ObjectId);
                TrkCopy(cage, cage2, old, now);
                TrkCopy(pet, pet2, old, now);
                if (!family.TryToAdd(pet2)) throw new McpException("the family inventory refused the new pet");
                cage2.OnHandToolPlacement();

                bool home = cage2.Pet == pet2, food = cage2.NumFoodServings == full;
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["verdict"] = "verdict: " + (home && food ? "FIXED" : home || food ? "HALF" : "BROKEN") + " (switch " + a.Str("sw", "unknown") + ")";
                d["line"] = "terrariumkeep: " + cage.GetType().Name + " and " + kind + " after the copy: pet back in the cage " + home + ", food " + cage2.NumFoodServings + " of " + full + "; " + d["verdict"];
                return d;
            }
            finally
            {
                for (int i = made.Count - 1; i >= 0; i--)   // the pets before their cages
                {
                    GameObject o = made[i];
                    if (o.HasBeenDestroyed) continue;
                    if (family.Contains(o)) family.RemoveByForce(o);
                    o.Destroy();
                }
            }
        }
    }
}
