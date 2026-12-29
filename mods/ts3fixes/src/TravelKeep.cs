using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // What a Sim loses when he is packed for a trip or a move (docs/12606), each with its own switch, all on. [verified, decompiled]
    //   glowbugpack: glow bug counts are written as 8 bytes and read as 4, so every kind after the first is read as rubbish.
    //   collectionpack: records of the collection (best find, cuts, ingots) and all seashells are not packed at all.
    //   needpacepack: how fast a need falls under a reward moodlet is packed as a whole number: 0.5 becomes 0 and the need stands still.
    //   racingnewpack: "this racing challenge was shown already" is packed and never read.
    // EA's own data stays as it is; what is missing goes beside it under keys of our own, which a game without the mod does not look at.
    // Counters, each would / done / errors: glowbugpack [120912], collectionpack [120915], needpacepack [120918], racingnewpack [120921].
    public static partial class Fixes
    {
        const int kTkGlow = 120912, kTkAll = 120915, kTkNeed = 120918, kTkRace = 120921;
        const uint kTkGlowKey = 209658913u, kTkRecordKey = 0x7C0B5A11u, kTkNeedKey = 0x7C0B5A12u, kTkPaceKey = 0x7C0B5A13u;

        static readonly BindingFlags kTkOwn = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly;
        // the lists whose records EA leaves out; harvest is packed in full
        static readonly string[] kTkLists = { "mGemData", "mMetalData", "mButterflyData", "mGlowBugData", "mBeetleData", "mMushroomData", "mNaniteData" };
        const string kTkShells = "mSeashellData", kTkShellCount = "mSeaShellCollected";

        static FieldInfo TkField(string name) { return typeof(Collecting).GetField(name, kTkOwn); }
        static FieldInfo TkPaces() { return typeof(BuffCommodityDecayModifier.BuffInstanceCommodityDecayModifier).GetField("mCommodityDecayMultipliers", kTkOwn); }

        static void ApplyTravelKeep()
        {
            if (TkField("mGlowBugData") != null)
                Patch(typeof(Collecting), "ExportGlowBugData", new Type[] { typeof(IPropertyStreamWriter) }, typeof(TkGlowHook), "GlowHook", "GlowOrig");
            Patch(typeof(Collecting), "ExportContent", new Type[] { typeof(IPropertyStreamWriter) }, typeof(TkCollectHook), "PackHook", "PackOrig");
            Patch(typeof(Collecting), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(TkCollectHook), "UnpackHook", "UnpackOrig");
            Patch(typeof(Collecting), "MergeTravelData", new Type[] { typeof(Skill) }, typeof(TkCollectHook), "HomeHook", "HomeOrig");
            if (TkPaces() != null)
            {
                Patch(typeof(BuffCommodityDecayModifier.BuffInstanceCommodityDecayModifier), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(TkNeedHook), "PackHook", "PackOrig");
                Patch(typeof(BuffCommodityDecayModifier.BuffInstanceCommodityDecayModifier), "ImportContentSpecial", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(TkNeedHook), "UnpackHook", "UnpackOrig");
            }
            Patch(typeof(Racing), "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(TkRaceHook), "UnpackHook", "UnpackOrig");
        }

        static string TkName(object key) { string s = key as string; return s ?? Convert.ToUInt64(key, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture); }

        // EA's layout of the list, with the count in the width its reader expects
        class TkGlowWriter : PropertyStreamWriter
        {
            public void Put(IDictionary list, FieldInfo count)
            {
                mStream.Write((int)0);
                mStream.Write((int)list.Count);
                foreach (DictionaryEntry e in list)
                {
                    mStream.Write((long)Convert.ToUInt64(e.Key, CultureInfo.InvariantCulture));
                    mStream.Write((int)count.GetValue(e.Value));
                }
            }
        }

        static void TkPackGlow(Collecting skill, IPropertyStreamWriter writer, ref bool done)
        {
            IDictionary list = TkField("mGlowBugData").GetValue(skill) as IDictionary;
            if (list == null || list.Count == 0) return;
            FieldInfo count = null;
            foreach (object stat in list.Values) { count = stat.GetType().GetField("count"); break; }
            if (count == null) return;
            PatchCounters()[kTkGlow]++;
            if (!ShortcutOn("glowbugpack")) return;
            TkGlowWriter own = new TkGlowWriter();
            done = true; // from here on EA's list would be a second one under the same key
            writer.AdoptChild(kTkGlowKey, own);
            try { own.Put(list, count); }
            finally { writer.CommitChild(); }
            PatchCounters()[kTkGlow + 1]++;
        }

        public class TkGlowHook
        {
            public bool GlowHook(IPropertyStreamWriter writer)
            {
                bool done = false;
                try { TkPackGlow((Collecting)(object)this, writer, ref done); }
                catch (Exception) { PatchCounters()[kTkGlow + 2]++; }
                return done || GlowOrig(writer);
            }

            public bool GlowOrig(IPropertyStreamWriter writer) { return true; } // receives Collecting.ExportGlowBugData
        }

        // one line for each value: list, entry, field, value
        static void TkList(Collecting skill, string name, bool withCount, List<string> lines)
        {
            FieldInfo f = TkField(name);
            IDictionary list = f == null ? null : f.GetValue(skill) as IDictionary;
            if (list == null) return;
            foreach (DictionaryEntry e in list)
                foreach (FieldInfo v in e.Value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (v.Name == "count" && !withCount) continue;
                    object o = v.GetValue(e.Value);
                    if (o == null || (!withCount && (o.Equals(0) || o.Equals(0f)))) continue;
                    lines.Add(name + "\t" + TkName(e.Key) + "\t" + v.Name + "\t" + Convert.ToString(o, CultureInfo.InvariantCulture));
                }
        }

        static void TkPackAll(Collecting skill, IPropertyStreamWriter writer)
        {
            List<string> lines = new List<string>();
            foreach (string name in kTkLists) TkList(skill, name, false, lines);
            TkList(skill, kTkShells, true, lines);
            FieldInfo all = TkField(kTkShellCount);
            int shells = all == null ? 0 : (int)all.GetValue(skill);
            if (shells > 0) lines.Add(kTkShellCount + "\t0\t0\t" + shells.ToString(CultureInfo.InvariantCulture));
            if (lines.Count == 0) return;
            PatchCounters()[kTkAll]++;
            if (!ShortcutOn("collectionpack")) return;
            writer.WriteString(kTkRecordKey, lines.ToArray());
            PatchCounters()[kTkAll + 1]++;
        }

        static void TkUnpackAll(Collecting skill, IPropertyStreamReader reader)
        {
            string[] lines;
            if (!ShortcutOn("collectionpack") || !reader.ReadString(kTkRecordKey, out lines) || lines == null) return;
            string name = null; IDictionary list = null; Dictionary<string, object> byName = null; Type[] kinds = null;
            foreach (string line in lines)
            {
                string[] p = line.Split('\t');
                if (p.Length != 4) continue;
                FieldInfo f = TkField(p[0]);
                if (f == null) continue;
                if (p[0] == kTkShellCount) { f.SetValue(skill, int.Parse(p[3], CultureInfo.InvariantCulture)); continue; }
                if (p[0] != name)
                {
                    name = p[0]; list = f.GetValue(skill) as IDictionary; kinds = f.FieldType.GetGenericArguments(); byName = new Dictionary<string, object>();
                    if (list == null && name == kTkShells) { list = (IDictionary)Activator.CreateInstance(f.FieldType); f.SetValue(skill, list); }
                    if (list != null) foreach (DictionaryEntry e in list) byName[TkName(e.Key)] = e.Value;
                }
                if (list == null) continue;
                object stat;
                if (!byName.TryGetValue(p[1], out stat))
                {
                    if (name != kTkShells) continue;
                    stat = Activator.CreateInstance(kinds[1]);
                    list.Add(Enum.ToObject(kinds[0], ulong.Parse(p[1], CultureInfo.InvariantCulture)), stat);
                    byName[p[1]] = stat;
                }
                FieldInfo v = stat.GetType().GetField(p[2]);
                if (v != null) v.SetValue(stat, Convert.ChangeType(p[3], v.FieldType, CultureInfo.InvariantCulture));
            }
        }

        // back home EA takes over every list but the seashells; those are taken when the trip knows at least as many
        static void TkHome(Collecting home, Collecting trip)
        {
            FieldInfo all = TkField(kTkShellCount), shells = TkField(kTkShells);
            if (all == null || shells == null || trip == null || !ShortcutOn("collectionpack")) return;
            object found = shells.GetValue(trip);
            if (found == null || (int)all.GetValue(trip) <= (int)all.GetValue(home)) return;
            shells.SetValue(home, found);
            all.SetValue(home, all.GetValue(trip));
        }

        public class TkCollectHook
        {
            public bool PackHook(IPropertyStreamWriter writer)
            {
                bool done = PackOrig(writer);
                try { TkPackAll((Collecting)(object)this, writer); }
                catch (Exception) { PatchCounters()[kTkAll + 2]++; }
                return done;
            }

            public bool PackOrig(IPropertyStreamWriter writer) { return true; } // receives Collecting.ExportContent

            public bool UnpackHook(IPropertyStreamReader reader)
            {
                bool done = UnpackOrig(reader);
                try { TkUnpackAll((Collecting)(object)this, reader); }
                catch (Exception) { PatchCounters()[kTkAll + 2]++; }
                return done;
            }

            public bool UnpackOrig(IPropertyStreamReader reader) { return true; } // receives Collecting.ImportContent

            public void HomeHook(Skill skill)
            {
                HomeOrig(skill);
                try { TkHome((Collecting)(object)this, skill as Collecting); }
                catch (Exception) { PatchCounters()[kTkAll + 2]++; }
            }

            public void HomeOrig(Skill skill) { } // receives Collecting.MergeTravelData
        }

        static void TkPackNeeds(object moodlet, IPropertyStreamWriter writer)
        {
            Dictionary<CommodityKind, float> paces = TkPaces().GetValue(moodlet) as Dictionary<CommodityKind, float>;
            if (paces == null) return;
            List<int> kinds = new List<int>(); List<float> values = new List<float>(); bool lost = false;
            foreach (KeyValuePair<CommodityKind, float> e in paces)
            {
                kinds.Add((int)e.Key); values.Add(e.Value);
                if ((float)(int)e.Value != e.Value) lost = true;
            }
            if (!lost) return;
            PatchCounters()[kTkNeed]++;
            if (!ShortcutOn("needpacepack")) return;
            writer.WriteInt32(kTkNeedKey, kinds.ToArray());
            writer.WriteFloat(kTkPaceKey, values.ToArray());
            PatchCounters()[kTkNeed + 1]++;
        }

        static void TkUnpackNeeds(object moodlet, IPropertyStreamReader reader)
        {
            int[] kinds; float[] values;
            if (!ShortcutOn("needpacepack") || !reader.ReadInt32(kTkNeedKey, out kinds) || !reader.ReadFloat(kTkPaceKey, out values) || kinds.Length != values.Length) return;
            Dictionary<CommodityKind, float> paces = TkPaces().GetValue(moodlet) as Dictionary<CommodityKind, float>;
            if (paces == null) return;
            for (int i = 0; i < kinds.Length; i++) paces[(CommodityKind)kinds[i]] = values[i];
        }

        public class TkNeedHook
        {
            public bool PackHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                bool done = PackOrig(keys, ids, writer);
                try { TkPackNeeds(this, writer); }
                catch (Exception) { PatchCounters()[kTkNeed + 2]++; }
                return done;
            }

            public bool PackOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return true; } // receives BuffInstanceCommodityDecayModifier.ExportContent

            public void UnpackHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                UnpackOrig(keys, ids, reader);
                try { TkUnpackNeeds(this, reader); }
                catch (Exception) { PatchCounters()[kTkNeed + 2]++; }
            }

            public void UnpackOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { } // receives BuffInstanceCommodityDecayModifier.ImportContentSpecial
        }

        static readonly string[] kTkRaceFlags = { "mChampionRacehorseIsNew", "mLongDistanceRacerIsNew", "mEnduranceEquineIsNew" };
        static readonly uint[] kTkRaceKeys = { 196504812u, 196504816u, 196504820u }; // EA's own keys

        static void TkUnpackRaces(object skill, IPropertyStreamReader reader)
        {
            bool lost = false, on = ShortcutOn("racingnewpack");
            for (int i = 0; i < kTkRaceFlags.Length; i++)
            {
                bool fresh;
                FieldInfo f = typeof(Racing).GetField(kTkRaceFlags[i], kTkOwn);
                if (f == null || !reader.ReadBool(kTkRaceKeys[i], out fresh, true) || fresh) continue;
                lost = true;
                if (on) f.SetValue(skill, false);
            }
            if (!lost) return;
            PatchCounters()[kTkRace]++;
            if (on) PatchCounters()[kTkRace + 1]++;
        }

        public class TkRaceHook
        {
            public bool UnpackHook(IPropertyStreamReader reader)
            {
                bool done = UnpackOrig(reader);
                try { TkUnpackRaces(this, reader); }
                catch (Exception) { PatchCounters()[kTkRace + 2]++; }
                return done;
            }

            public bool UnpackOrig(IPropertyStreamReader reader) { return true; } // receives Racing.ImportContent
        }
    }
}
