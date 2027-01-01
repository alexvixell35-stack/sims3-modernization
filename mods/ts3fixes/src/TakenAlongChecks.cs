using System;
using System.Collections.Generic;
using System.IO;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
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
    // Harness checks of TakenAlong.cs (docs/12697). Real: the objects, EA's own ExportContent and ImportContent with a property stream, as a trip and a move
    // call them for everything in a pocket or a house. Forced: no trip is made, the new object is made here. force: one step; all test things are destroyed.
    public static partial class Fixes
    {
        delegate string TakForce(Sim me);

        static object TakCheck(string sw, string what, int slot, TakForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 4; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // As Inventory.ExportContent and ImportContent treat one thing: the old one is in the table of ids, the new one reads what it wrote.
        static bool TakSend(GameObject from, GameObject to)
        {
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            ids.AddId(from.ObjectId);
            BinaryWriter b = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(b);
            bool ok = from.ExportContent(keys, ids, w);
            w.Close();
            BinaryReader s = new BinaryReader(b.BaseStream);
            s.BaseStream.Position = 0L;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(s);
            ids.RemapId(from.ObjectId, to.ObjectId);
            ok &= to.ImportContent(keys, ids, r);
            r.Close();
            return ok;
        }

        static void TakAway(List<GameObject> l) { foreach (GameObject o in l) if (o != null) o.Destroy(); }

        static Ingredient HnkMake(string key, Quality q, List<GameObject> all)
        {
            IngredientData d;
            if (!IngredientData.NameToDataMap.TryGetValue(key, out d)) return null;
            Ingredient i = Ingredient.Create(d, q, false, Sims3.Gameplay.Objects.Gardening.PlayerDisclosure.Exposed);
            if (i == null) return null;
            i.SetQuality(q);
            all.Add(i);
            return i;
        }

        // One thing of this quality sent over. same: quality and price are those of the first one; lost: normal quality and the price of a normal one.
        static string HnkSend(string key, Quality q, List<GameObject> all, out bool same, out bool lost)
        {
            same = lost = false;
            Ingredient a = HnkMake(key, q, all), b = HnkMake(key, Quality.Neutral, all);
            if (a == null || b == null) return key + " not in this game; ";
            int normal = b.Cost;
            bool ok = TakSend(a, b);
            same = ok && a.GetQuality() == q && b.GetQuality() == q && b.Cost == a.Cost;
            lost = ok && a.GetQuality() == q && b.GetQuality() == Quality.Neutral && b.Cost == normal && a.Cost > normal;
            return key + " " + a.GetQuality() + " -> " + b.GetQuality() + ", same price " + (a.Cost == b.Cost) + "; ";
        }

        // The new object of a trip gets no init parameters (Seashell.OnCreation), so it starts without a price. A price of 0 proves nothing: then 25.
        static void HnkPrices(Seashell a, Seashell b)
        {
            if (a.Price <= 0) sHnkPrice.SetValue(a, 25);
            sHnkPrice.SetValue(b, 0);
        }

        // kept, here and for the shell: 1 all as it was, 0 all lost, 2 only a part, -1 no such thing in this game or no proof
        static string HnkBottle(SeashellTypes type, string name, List<GameObject> all, out int kept)
        {
            kept = -1;
            MessageInABottle a = Seashell.Make(type) as MessageInABottle, b = null;
            if (a == null || sHnkText == null || sHnkPrice == null) return name + " not in this game; ";
            all.Add(a);
            string was = (string)sHnkText.GetValue(a);
            for (int i = 0; i < 20 && (b == null || was == (string)sHnkText.GetValue(b)); i++)  // the text is drawn at random
            {
                b = Seashell.Make(SeashellTypes.MessageInABottle) as MessageInABottle;
                if (b == null) return name + " not in this game; ";
                all.Add(b);
            }
            if (was == (string)sHnkText.GetValue(b)) return name + " both had one text; ";
            HnkPrices(a, b);
            if (!TakSend(a, b)) return name + " not sent; ";
            bool text = was == (string)sHnkText.GetValue(b) && a.MessageId == b.MessageId, price = a.Cost == b.Cost;
            kept = text && price ? 1 : !text && b.Cost == 0 ? 0 : 2;
            return name + " same text " + text + ", same price " + price + "; ";
        }

        static string HnkShell(List<GameObject> all, out int kept)
        {
            kept = -1;
            foreach (SeashellTypes t in SeashellData.sData.Keys)
            {
                Seashell a = Seashell.Make(t) as Seashell;
                if (a == null) continue;
                all.Add(a);
                if (a is MessageInABottle) continue;
                Seashell b = Seashell.Make(t) as Seashell;
                if (b == null || sHnkPrice == null) continue;
                all.Add(b);
                HnkPrices(a, b);
                if (!TakSend(a, b)) return "shell not sent; ";
                kept = a.Cost == b.Cost ? 1 : b.Cost == 0 ? 0 : 2;
                return "shell same price " + (kept == 1) + "; ";
            }
            return "shell not in this game; ";
        }

        static bool HnkNot(int bad, int a, int b, int c) { return a != bad && b != bad && c != bad && a != 2 && b != 2 && c != 2; }

        static string HnkForce(Sim me)
        {
            List<GameObject> all = new List<GameObject>();
            try
            {
                bool honey, wax, apple, plain, lostHoney, lostWax, x;
                int text, island, shell;
                string line = HnkSend("Honey", Quality.Perfect, all, out honey, out lostHoney) + HnkSend("BeesWax", Quality.Perfect, all, out wax, out lostWax)
                    + HnkSend("Honey", Quality.Neutral, all, out plain, out x) + HnkSend("Apple", Quality.Perfect, all, out apple, out x)
                    + HnkBottle(SeashellTypes.MessageInABottle, "bottle", all, out text) + HnkBottle(SeashellTypes.MessageInABottlePlumbobIsland, "island bottle", all, out island) + HnkShell(all, out shell);
                line += "controls (normal honey, perfect apple) " + (plain && apple);
                if (!plain || !apple) return line + "; verdict: SETUP";
                return line + "; verdict: " + (honey && wax && HnkNot(0, text, island, shell) ? "FIXED" : lostHoney && lostWax && HnkNot(1, text, island, shell) ? "BROKEN" : "WRONG");
            }
            finally { TakAway(all); }
        }

        static MinorPetBirdLarge BfdMake(List<GameObject> all)
        {
            MinorPetBirdLarge b = MinorPet.Make(MinorPetSpecies.BirdCockatoo, true, false) as MinorPetBirdLarge;
            if (b != null) all.Add(b);
            return b;
        }

        static string BfdForce(Sim me)
        {
            SimDescription a = null, n = null;
            foreach (SimDescription d in me.Household.SimDescriptions)
            {
                if (!d.IsValid || d.ToddlerOrBelow) continue;
                if (a == null) a = d; else if (n == null) n = d;
            }
            if (n == null) return "no second Sim of school age or older in the family; verdict: SETUP";
            List<GameObject> all = new List<GameObject>();
            Dictionary<ulong, SimDescription> was = Household.sOldIdToNewSimDescriptionMap;
            try
            {
                MinorPetBirdLarge old = BfdMake(all), moved = BfdMake(all), copy = BfdMake(all), again = BfdMake(all);
                if (old == null || moved == null || copy == null || again == null) return "no large bird in this game (Pets, EP5); verdict: SETUP";
                a.GetGameObjectLTRLiking(old, true);
                a.BoostGameObjectRelationship(old, 60f);
                float before = a.GetGameObjectLTRLiking(old, false);
                // the family arrives: the Sim has a new description with a new id, as EA's map says
                Household.sOldIdToNewSimDescriptionMap = new Dictionary<ulong, SimDescription>();
                Household.sOldIdToNewSimDescriptionMap[a.SimDescriptionId] = n;
                bool sent = TakSend(old, moved);
                float after = n.GetGameObjectLTRLiking(moved, false);
                // the same house once more in the same town, without the family
                Household.sOldIdToNewSimDescriptionMap = null;
                sent &= TakSend(old, copy);
                float stranger = a.GetGameObjectLTRLiking(copy, false);
                // the family arrives with its old ids: the Sim does not know the first bird there
                GameObjectRelationship first = BfdFind(a, old.ObjectId.Value);
                float same;
                sent &= BfdLate(old, again, a, first, out same);
                string line = "liking before " + before.ToString("0") + "; after the move " + after.ToString("0") + "; with the old id " + same.ToString("0") + "; a second copy in town " + stranger.ToString("0");
                if (!sent || before < 55f) return line + ", sent " + sent + "; verdict: SETUP";
                return line + "; verdict: " + (stranger != 0f ? "WRONG" : after > 55f && same > 55f ? "FIXED" : after == 0f && same == 0f ? "BROKEN" : "WRONG");
            }
            finally
            {
                Household.sOldIdToNewSimDescriptionMap = was;
                foreach (GameObject o in all)
                    foreach (SimDescription d in new SimDescription[] { a, n })
                    {
                        GameObjectRelationship g = BfdFind(d, o.ObjectId.Value);
                        if (g != null) d.GameObjectRelationships.Remove(g);
                    }
                TakAway(all);
            }
        }

        // Written while the Sim knows the first bird, read when he does not (another town).
        static bool BfdLate(MinorPetBirdLarge old, MinorPetBirdLarge to, SimDescription a, GameObjectRelationship first, out float liking)
        {
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            ids.AddId(old.ObjectId);
            BinaryWriter b = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(b);
            bool ok = old.ExportContent(keys, ids, w);
            w.Close();
            if (first != null) a.GameObjectRelationships.Remove(first);
            BinaryReader s = new BinaryReader(b.BaseStream);
            s.BaseStream.Position = 0L;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(s);
            ok &= to.ImportContent(keys, ids, r);
            r.Close();
            liking = a.GetGameObjectLTRLiking(to, false);
            return ok;
        }

        public static object HoneyKeepsCheck(string what) { return TakCheck("honeykeeps", what, kHnk, HnkForce); }
        public static object BirdFriendCheck(string what) { return TakCheck("birdfriend", what, kBfd, BfdForce); }
    }
}
