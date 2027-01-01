using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // terrariumkeep (docs/2298, tuning kTerrariumKeep, on). A move to another town and the library make NEW objects and copy the state with ExportContent /
    // ImportContent. Small pets and their terrariums or bird cages forget two things there: which cage a packed pet belongs to (MinorPet.MyTerrarium, the only
    // thing EA's OnHandToolPlacement looks at when it puts the pet back) and the food in the cage (a new one has one serving).
    // Both keys are ours: EA's reader never sees a key it does not ask for, and an export without them changes nothing here.
    public static partial class Fixes
    {
        static readonly FieldInfo sTrkFood = typeof(MinorPetTerrarium).GetField("mNumFoodServings", BindingFlags.Instance | BindingFlags.NonPublic);
        static uint sTrkKeyHome, sTrkKeyFood;
        static int sTrkErrors;

        static void ApplyTerrariumKeep()
        {
            if (sTrkFood == null) AppliedLog().Add("terrariumkeep: MinorPetTerrarium.mNumFoodServings was not found, the food is not kept");
            sTrkKeyHome = ResourceUtils.HashString32("ts3fixes.MinorPet.MyTerrarium");
            sTrkKeyFood = ResourceUtils.HashString32("ts3fixes.MinorPetTerrarium.Food");
            if (Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(TrkStreamHook), "ImportHook", "ImportOrig"))
                Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(TrkStreamHook), "ExportHook", "ExportOrig");
        }

        static void TrkOut(GameObject o, ObjectIdTable ids, IPropertyStreamWriter w)
        {
            MinorPetTerrarium cage = o as MinorPetTerrarium;
            if (cage != null) { w.WriteInt32(sTrkKeyFood, cage.NumFoodServings); return; }
            MinorPet pet = (MinorPet)o;
            // only a cage packed in the same inventory travels along: any other id would be a stray one in the table
            if (ids == null || pet.MyTerrarium == null || pet.MyTerrarium.HasBeenDestroyed || pet.ItemComp == null || pet.ItemComp.InventoryParent == null
                || !pet.ItemComp.InventoryParent.Contains(pet.MyTerrarium)) return;
            w.WriteInt32(sTrkKeyHome, ids.AddId(pet.MyTerrarium.ObjectId));
        }

        static void TrkIn(GameObject o, ObjectIdTable ids, IPropertyStreamReader r)
        {
            int v;
            MinorPetTerrarium cage = o as MinorPetTerrarium;
            if (cage != null)
            {
                if (sTrkFood == null || !r.ReadInt32(sTrkKeyFood, out v, -1) || v < 0) return;
                sTrkFood.SetValue(cage, Math.Min(v, cage.TerrariumTuning.NumFoodServings));
                cage.UpdateFoodState(0);   // the food in the picture
                return;
            }
            // the game makes all objects of the table before it reads the first one
            if (ids != null && r.ReadInt32(sTrkKeyHome, out v, -1) && v >= 0) ((MinorPet)o).MyTerrarium = GameObject.GetObject<IMinorPetTerrarium>(ids[v]);
        }

        static bool TrkMine(GameObject o) { return (o is MinorPet || o is MinorPetTerrarium) && ShortcutOn("terrariumkeep"); }

        static void TrkFailed(Exception e) { if (sTrkErrors++ < 5) DiagLine("terrariumkeep: error " + e.GetType().Name + ": " + e.Message); }

        public class TrkStreamHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try { GameObject o = (GameObject)(object)this; if (TrkMine(o)) TrkOut(o, objIdTable, writer); }
                catch (ResetException) { throw; }
                catch (Exception e) { TrkFailed(e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try { GameObject o = (GameObject)(object)this; if (TrkMine(o)) TrkIn(o, objIdTable, reader); }
                catch (ResetException) { throw; }
                catch (Exception e) { TrkFailed(e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }
    }
}
