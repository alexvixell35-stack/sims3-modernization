using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness checks of TravelKeep.cs (docs/12606). Real: EA's pack and unpack functions and its data stream, in memory. Given: what the skill or the moodlet holds.
    public static partial class Fixes
    {
        public static object GlowBugPackCheck(string what) { return TkCheck("glowbugpack", kTkGlow, what); }
        public static object CollectionPackCheck(string what) { return TkCheck("collectionpack", kTkAll, what); }
        public static object NeedPacePackCheck(string what) { return TkCheck("needpacepack", kTkNeed, what); }
        public static object RacingNewPackCheck(string what) { return TkCheck("racingnewpack", kTkRace, what); }

        static object TkCheck(string sw, int slot, string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                Sim a = PlumbBob.SelectedActor;
                if (what == "result") line += "would " + slot + "=" + (c[slot] > 0 ? 1 : 0) + ", done " + (slot + 1) + "=" + (c[slot + 1] > 0 ? 1 : 0) + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (a == null) line += "no Sim; verdict: UNKNOWN";
                else if (sw == "glowbugpack") line += TkGlowForce(a.SimDescription, on);
                else if (sw == "collectionpack") line += TkAllForce(a.SimDescription, on);
                else if (sw == "needpacepack") line += TkNeedForce(on);
                else line += TkRaceForce(a.SimDescription, on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        static string TkVerdict(bool good, bool broken, bool on) { return "; verdict: " + (good && on ? "FIXED" : broken && !on ? "BROKEN" : "WRONG"); }

        delegate void TkOut(IPropertyStreamWriter w);
        delegate void TkIn(IPropertyStreamReader r);

        // as GameObject.CloneScriptData does it
        static void TkTrip(TkOut pack, TkIn unpack)
        {
            BinaryWriter to = new BinaryWriter(new MemoryStream());
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(to); pack(w); w.Close();
            BinaryReader from = new BinaryReader(to.BaseStream);
            from.BaseStream.Position = 0L;
            PropertyStreamReader r = new PropertyStreamReader();
            r.Open(from); unpack(r); r.Close();
        }

        static Skill TkFresh(SkillNames name, SimDescription d) { return SkillManager.GetStaticSkill(name).Clone(d); }

        // three entries with counts 1, 2, 3 and records 100, 200, 300
        static void TkFill(Skill skill, string list, string record)
        {
            FieldInfo f = TkField(list);
            IDictionary d = (IDictionary)Activator.CreateInstance(f.FieldType);
            Type[] k = f.FieldType.GetGenericArguments();
            for (int i = 1; i <= 3; i++)
            {
                object stat = Activator.CreateInstance(k[1]);
                k[1].GetField("count").SetValue(stat, i);
                k[1].GetField(record).SetValue(stat, i * 100);
                d.Add(Enum.ToObject(k[0], 5000000000UL + (ulong)i), stat);
            }
            f.SetValue(skill, d);
        }

        static string TkShow(Skill skill, string list, string field)
        {
            FieldInfo f = TkField(list);
            IDictionary d = f.GetValue(skill) as IDictionary;
            if (d == null) return "none";
            Type[] k = f.FieldType.GetGenericArguments();
            string s = "";
            for (int i = 1; i <= 3; i++)
            {
                object key = Enum.ToObject(k[0], 5000000000UL + (ulong)i);
                s += (i > 1 ? "/" : "") + (d.Contains(key) ? k[1].GetField(field).GetValue(d[key]).ToString() : "-");
            }
            return s + " of " + d.Count;
        }

        static string TkGlowForce(SimDescription me, bool on)
        {
            Skill old = TkFresh(SkillNames.Collecting, me), now = TkFresh(SkillNames.Collecting, me);
            TkFill(old, "mGlowBugData", "mostExpensive"); TkFill(old, "mBeetleData", "mostExpensive");
            TkTrip(delegate(IPropertyStreamWriter w) { old.ExportContent(w); }, delegate(IPropertyStreamReader r) { now.ImportContent(r); });
            string glow = TkShow(now, "mGlowBugData", "count"), beetle = TkShow(now, "mBeetleData", "count");
            return "glow bugs " + glow + ", beetles " + beetle + TkVerdict(glow == "1/2/3 of 3" && beetle == "1/2/3 of 3", glow != "1/2/3 of 3" && beetle == "1/2/3 of 3", on);
        }

        static string TkAllForce(SimDescription me, bool on)
        {
            Skill old = TkFresh(SkillNames.Collecting, me), now = TkFresh(SkillNames.Collecting, me), home = TkFresh(SkillNames.Collecting, me);
            TkFill(old, "mButterflyData", "mostExpensive"); TkFill(old, "mMetalData", "highestValueFound"); TkFill(old, "mSeashellData", "mostExpensive");
            TkField(kTkShellCount).SetValue(old, 6);
            TkTrip(delegate(IPropertyStreamWriter w) { old.ExportContent(w); }, delegate(IPropertyStreamReader r) { now.ImportContent(r); });
            home.MergeTravelData(now);
            string s = "", want = "", none = "";
            foreach (Skill k in new Skill[] { now, home })
            {
                s += (s == "" ? "there: " : "; home: ") + "butterflies " + TkShow(k, "mButterflyData", "count") + " best " + TkShow(k, "mButterflyData", "mostExpensive") + ", metals best " + TkShow(k, "mMetalData", "highestValueFound")
                    + ", shells " + TkShow(k, "mSeashellData", "count") + " best " + TkShow(k, "mSeashellData", "mostExpensive") + " all " + TkField(kTkShellCount).GetValue(k);
                want += (want == "" ? "there: " : "; home: ") + "butterflies 1/2/3 of 3 best 100/200/300 of 3, metals best 100/200/300 of 3, shells 1/2/3 of 3 best 100/200/300 of 3 all 6";
                none += (none == "" ? "there: " : "; home: ") + "butterflies 1/2/3 of 3 best 0/0/0 of 3, metals best 0/0/0 of 3, shells -/-/- of 0 best -/-/- of 0 all 0";
            }
            return s + TkVerdict(s == want, s == none, on);
        }

        static string TkNeedForce(bool on)
        {
            BuffInstance kind = BuffManager.BuffDictionary[(ulong)BuffNames.CommodityDecayModifier];
            BuffCommodityDecayModifier.BuffInstanceCommodityDecayModifier old = (BuffCommodityDecayModifier.BuffInstanceCommodityDecayModifier)kind.Clone(), now = (BuffCommodityDecayModifier.BuffInstanceCommodityDecayModifier)kind.Clone();
            old.AddCommodityMultiplier(CommodityKind.Fun, 0.5f); old.AddCommodityMultiplier(CommodityKind.Energy, 5f);
            ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable();
            TkTrip(delegate(IPropertyStreamWriter w) { old.ExportContent(keys, ids, w); }, delegate(IPropertyStreamReader r) { now.ImportContentSpecial(keys, ids, r); });
            float fun = now.GetCommodityMultiplier(CommodityKind.Fun), energy = now.GetCommodityMultiplier(CommodityKind.Energy);
            return "fun falls at " + (int)(fun * 100f) + " percent of 50, energy at " + (int)(energy * 100f) + " of 500" + TkVerdict(fun == 0.5f && energy == 5f, fun == 0f && energy == 5f, on);
        }

        static string TkRaceForce(SimDescription me, bool on)
        {
            Skill old = TkFresh(SkillNames.Racing, me), now = TkFresh(SkillNames.Racing, me);
            FieldInfo a = typeof(Racing).GetField(kTkRaceFlags[0], kTkOwn), b = typeof(Racing).GetField(kTkRaceFlags[1], kTkOwn);
            a.SetValue(old, false);
            TkTrip(delegate(IPropertyStreamWriter w) { old.ExportContent(w); }, delegate(IPropertyStreamReader r) { now.ImportContent(r); });
            bool shown = (bool)a.GetValue(now), other = (bool)b.GetValue(now);
            return "a challenge shown before is new " + shown + ", one not shown yet is new " + other + TkVerdict(!shown && other, shown && other, on);
        }
    }
}
