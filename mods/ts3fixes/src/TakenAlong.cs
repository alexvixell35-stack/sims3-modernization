using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Fixes
{
    // docs/12697. A trip, a move to another town and the library make NEW objects and copy the state with ExportContent / ImportContent. What is not
    // written there is lost. Both switches ON by default (EA bugs). Counters are would (switch off, lost at the export) / done (put into the new object) / errors.
    //
    //   honeykeeps [122900-122902] ON: honey and beeswax keep their quality. Plants keep theirs in PlantableComponent; these two have none, and
    //                              Ingredient.mQuality is not written. Same cause: the price of every sea shell and bottle (Seashell.mPrice comes only from
    //                              the spawner's init parameters; without it the thing is worth 0), and [122903] the message in a bottle
    //   birdfriend [122910-122912] ON: the liking between a Sim and a large bird. It is kept in the Sim's description only, which does not write it.
    //                              A household, its pockets and its house each have their own table of object ids, so the bird carries it, not the Sim.
    //
    // Every key is one of ours and holds plain numbers. EA's reader never sees a key it does not ask for; an export without our keys changes nothing here.
    // Hooked on the classes that own the data, not on GameObject: fixes that hook GameObject's export run inside these.
    public static partial class Fixes
    {
        const int kHnk = 122900, kBfd = 122910;
        const string kHnkIsland = "Gameplay/Objects/Miscellaneous/Seashell:PlumbobIslandBottle", kHnkMessage = "Gameplay/Objects/Miscellaneous/MessageInABottle:GenericMessage_";
        static uint sHnkKeyQuality, sHnkKeyMessage, sHnkKeyPrice, sBfdKeySims, sBfdKeyLiking, sBfdKeyBird;
        static readonly FieldInfo sHnkQuality = typeof(Ingredient).GetField("mQuality", kInstAll), sHnkId = typeof(MessageInABottle).GetField("mMessageId", kInstAll),
            sHnkText = typeof(MessageInABottle).GetField("mMessageKey", kInstAll), sHnkPrice = typeof(Seashell).GetField("mPrice", kInstAll);

        static void ApplyTakenAlong()
        {
            sHnkKeyQuality = ResourceUtils.HashString32("ts3fixes.Ingredient.Quality");
            sHnkKeyMessage = ResourceUtils.HashString32("ts3fixes.MessageInABottle.Message");
            sHnkKeyPrice = ResourceUtils.HashString32("ts3fixes.Seashell.Price");
            sBfdKeySims = ResourceUtils.HashString32("ts3fixes.LargeBird.FriendIds");
            sBfdKeyLiking = ResourceUtils.HashString32("ts3fixes.LargeBird.FriendLiking");
            sBfdKeyBird = ResourceUtils.HashString32("ts3fixes.LargeBird.OldId");
            Type[] r = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, w = new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) };
            // the reader first: data nobody reads is harmless, but it would be useless
            if (sHnkQuality == null) AppliedLog().Add("honeykeeps: not found: Ingredient.mQuality");
            else if (Patch(typeof(Ingredient), "ImportContent", r, typeof(HnkFoodHook), "InHook", "InOrig")) Patch(typeof(Ingredient), "ExportContent", w, typeof(HnkFoodHook), "OutHook", "OutOrig");
            if (sHnkId == null || sHnkText == null || sHnkPrice == null) AppliedLog().Add("honeykeeps: not found: a field of Seashell or MessageInABottle");
            else if (Patch(typeof(Seashell), "ImportContent", r, typeof(HnkShellHook), "InHook", "InOrig")) Patch(typeof(Seashell), "ExportContent", w, typeof(HnkShellHook), "OutHook", "OutOrig");
            if (Patch(typeof(MinorPetBirdLarge), "ImportContent", r, typeof(BfdHook), "InHook", "InOrig")) Patch(typeof(MinorPetBirdLarge), "ExportContent", w, typeof(BfdHook), "OutHook", "OutOrig");
        }

        // Buy mode's copy of one single thing is new, not moved: only there the thing is not in the table of ids (GameObject.CloneScriptData).
        static bool TakMoved(GameObject o, ObjectIdTable ids) { return ids != null && ids.GetIndex(o.ObjectId) != -1; }

        static void TakError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- honeykeeps

        static void HnkFoodOut(Ingredient i, ObjectIdTable ids, IPropertyStreamWriter w)
        {
            if (i.Plantable != null || !TakMoved(i, ids)) return;
            Quality q = (Quality)sHnkQuality.GetValue(i);
            if (q == Quality.Neutral || !HnkReal(q)) return;  // a new one is normal
            if (!ShortcutOn("honeykeeps")) { PatchCounters()[kHnk]++; return; }
            w.WriteInt32(sHnkKeyQuality, (int)q);
        }

        // Ingredient.Cost takes the quality as a place in a list, so only a real level may come back.
        static bool HnkReal(Quality q) { return q != Quality.Any && (int)q >= 1 && Enum.IsDefined(typeof(Quality), q); }

        static void HnkFoodIn(Ingredient i, IPropertyStreamReader r)
        {
            int q;
            if (i.Plantable != null || !r.ReadInt32(sHnkKeyQuality, out q, 0) || !HnkReal((Quality)q)) return;
            i.SetQuality((Quality)q);
            PatchCounters()[kHnk + 1]++;
        }

        static void HnkShellOut(Seashell s, ObjectIdTable ids, IPropertyStreamWriter w)
        {
            if (!TakMoved(s, ids)) return;
            int price = s.Price;
            if (!ShortcutOn("honeykeeps")) { if (price > 0) PatchCounters()[kHnk]++; return; }
            if (price > 0) w.WriteInt32(sHnkKeyPrice, price);
            MessageInABottle b = s as MessageInABottle;
            // 0 stands for the special bottle that tells of Plumbob Island
            if (b != null) w.WriteInt32(sHnkKeyMessage, b.ShellType == SeashellTypes.MessageInABottlePlumbobIsland ? 0 : b.MessageId);
        }

        static void HnkShellIn(Seashell s, IPropertyStreamReader r)
        {
            int price, id;
            if (r.ReadInt32(sHnkKeyPrice, out price, 0) && price > 0)
            {
                sHnkPrice.SetValue(s, price);
                PatchCounters()[kHnk + 1]++;
            }
            MessageInABottle b = s as MessageInABottle;
            if (b == null || !r.ReadInt32(sHnkKeyMessage, out id, -1) || id < 0 || (id == 0 && b.ShellType != SeashellTypes.MessageInABottlePlumbobIsland)) return;
            sHnkId.SetValue(b, id);
            sHnkText.SetValue(b, id == 0 ? kHnkIsland : kHnkMessage + id);
            PatchCounters()[kHnk + 3]++;
        }

        public class HnkFoodHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                try { HnkFoodOut((Ingredient)(object)this, objIdTable, writer); }
                catch (ResetException) { throw; }
                catch (Exception e) { TakError("honeykeeps", kHnk, e); }
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives Ingredient.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                try { if (r && ShortcutOn("honeykeeps")) HnkFoodIn((Ingredient)(object)this, reader); }
                catch (ResetException) { throw; }
                catch (Exception e) { TakError("honeykeeps", kHnk, e); }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives Ingredient.ImportContent
        }

        public class HnkShellHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                try { HnkShellOut((Seashell)(object)this, objIdTable, writer); }
                catch (ResetException) { throw; }
                catch (Exception e) { TakError("honeykeeps", kHnk, e); }
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives Seashell.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                try { if (r && ShortcutOn("honeykeeps")) HnkShellIn((Seashell)(object)this, reader); }
                catch (ResetException) { throw; }
                catch (Exception e) { TakError("honeykeeps", kHnk, e); }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives Seashell.ImportContent
        }

        // ---- birdfriend

        static GameObjectRelationship BfdFind(SimDescription d, ulong bird)
        {
            if (d.GameObjectRelationships == null) return null;
            foreach (GameObjectRelationship g in d.GameObjectRelationships)
                if (g is BirdRelationship && g.GameObjectDescription != null && g.GameObjectDescription.GameObject != null && g.GameObjectDescription.GameObject.ObjectId.Value == bird) return g;
            return null;
        }

        static void BfdOut(MinorPetBirdLarge bird, ObjectIdTable ids, IPropertyStreamWriter w)
        {
            if (!TakMoved(bird, ids)) return;
            List<ulong> sims = new List<ulong>();
            List<float> liking = new List<float>();
            foreach (SimDescription d in Household.EverySimDescription())
            {
                GameObjectRelationship g = BfdFind(d, bird.ObjectId.Value);
                if (g == null) continue;
                float like = g.CurrentLTRLiking;  // up to now: the new one counts its days from the arrival
                if (like == 0f) continue;
                sims.Add(d.SimDescriptionId);
                liking.Add(like);
            }
            if (sims.Count == 0) return;
            if (!ShortcutOn("birdfriend")) { PatchCounters()[kBfd] += sims.Count; return; }
            w.WriteUint64(sBfdKeySims, sims.ToArray());
            w.WriteFloat(sBfdKeyLiking, liking.ToArray());
            w.WriteUint64(sBfdKeyBird, bird.ObjectId.Value);
        }

        // Who the Sim with the old id is here. A Sim whose id was taken already got a new one: EA's map knows it until the household is placed, and the
        // pockets and the house are read before that. Else the id is the same, and two descriptions can share it for a moment at the end of a trip.
        static List<SimDescription> BfdWho(ulong id, ulong oldBird)
        {
            List<SimDescription> l = new List<SimDescription>();
            SimDescription d;
            if (Household.sOldIdToNewSimDescriptionMap != null && Household.sOldIdToNewSimDescriptionMap.TryGetValue(id, out d) && d != null) { l.Add(d); return l; }
            foreach (SimDescription s in Household.EverySimDescription()) if (s.SimDescriptionId == id) l.Add(s);
            d = SimDescription.Find(id);
            if (d != null && !l.Contains(d)) l.Add(d);
            // A house placed from the library in the same town: the Sim is still friends with the first bird and does not know this copy of it.
            if (!GameStates.IsIdTravelling(id))
                for (int i = l.Count - 1; i >= 0; i--) if (BfdFind(l[i], oldBird) != null) l.RemoveAt(i);
            return l;
        }

        static void BfdIn(MinorPetBirdLarge bird, IPropertyStreamReader r)
        {
            ulong[] sims; float[] liking; ulong old;
            if (!r.ReadUint64(sBfdKeySims, out sims) || !r.ReadFloat(sBfdKeyLiking, out liking) || sims == null || liking == null || liking.Length < sims.Length) return;
            r.ReadUint64(sBfdKeyBird, out old, 0UL);
            for (int i = 0; i < sims.Length; i++)
                foreach (SimDescription d in BfdWho(sims[i], old))
                {
                    GameObjectRelationship g = BfdFind(d, bird.ObjectId.Value);
                    if (g == null)
                    {
                        g = bird.GetNewRelationship(d);
                        if (g == null) continue;
                        if (d.GameObjectRelationships == null) d.GameObjectRelationships = new List<GameObjectRelationship>();
                        d.GameObjectRelationships.Add(g);
                    }
                    g.BoostLtr(liking[i] - g.CurrentLTRLiking);
                    PatchCounters()[kBfd + 1]++;
                }
        }

        public class BfdHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                try { if (r) BfdOut((MinorPetBirdLarge)(object)this, objIdTable, writer); }
                catch (ResetException) { throw; }
                catch (Exception e) { TakError("birdfriend", kBfd, e); }
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives MinorPetBirdLarge.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                try { if (r && ShortcutOn("birdfriend")) BfdIn((MinorPetBirdLarge)(object)this, reader); }
                catch (ResetException) { throw; }
                catch (Exception e) { TakError("birdfriend", kBfd, e); }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives MinorPetBirdLarge.ImportContent
        }
    }
}
