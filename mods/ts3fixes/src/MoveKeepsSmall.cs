using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Quality = Sims3.Gameplay.Objects.Quality;

namespace Ts3Fixes
{
    // docs/12371. A move with furniture, a trip and the library make NEW objects and copy the state with ExportContent / ImportContent. These three
    // forget part of it there. The hooks always go in; the switches are read per call. [verified, decompiled]
    // Counters are would (switch off, state lost at the export) / fixed (switch on, state put into the new object) / errors.
    //
    //   fertilizerkeep [118654-118656] ON: horse and unicorn fertilizer keeps its quality and rarity
    //   potionkeep     [118657-118659] ON: a half-made potion in the chemistry lab can still be finished in the copy
    //   motorcyclekeep [118660-118662] ON: a tuned motorcycle stays tuned (trip and library; a move in town takes the motorcycle itself)
    //
    // Every key is one of ours. EA's reader looks keys up and never sees one it does not ask for; an export without our keys changes nothing here.
    public static partial class Fixes
    {
        const int kSmkFert = 118654, kSmkPotion = 118657, kSmkCycle = 118660;
        const BindingFlags kSmkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static uint sSmkKeyFert, sSmkKeyPotion, sSmkKeyDone, sSmkKeyTuned;
        delegate string SmkName();

        static readonly FieldInfo sSmkDone = typeof(ChemistryLab).GetField("mPotionProgress", kSmkAll), sSmkType = typeof(ChemistryLab).GetField("mCurrentPotionType", kSmkAll);
        static readonly MethodInfo sSmkSound = typeof(Bicycle).GetMethod("GetRouteSoundSpecString", kSmkAll, null, Type.EmptyTypes, null);

        static void ApplyMoveKeepsSmall()
        {
            if (sSmkDone == null || sSmkType == null) AppliedLog().Add("potionkeep: a field was not found, does nothing");
            if (sSmkSound == null) AppliedLog().Add("motorcyclekeep: the sound was not found, it changes at the next load");
            sSmkKeyFert = ResourceUtils.HashString32("ts3fixes.HorseFertilizer.Quality");
            sSmkKeyPotion = ResourceUtils.HashString32("ts3fixes.ChemistryLab.Potion");
            sSmkKeyDone = ResourceUtils.HashString32("ts3fixes.ChemistryLab.Progress");
            sSmkKeyTuned = ResourceUtils.HashString32("ts3fixes.Motorcycle.Tuned");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (Patch(typeof(GameObject), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(SmkStreamHook), "ImportHook", "ImportOrig"))
                Patch(typeof(GameObject), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(SmkStreamHook), "ExportHook", "ExportOrig");
        }

        static bool SmkCase(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void SmkFertOut(HorseFertilizer f, IPropertyStreamWriter w)
        {
            if (f.Quality == Quality.Neutral && f.Rarity == PlantRarity.Common) return;  // a new one is like this
            if (SmkCase("fertilizerkeep", kSmkFert)) w.WriteInt32(sSmkKeyFert, new int[] { (int)f.Quality, (int)f.Rarity });
        }

        static void SmkFertIn(HorseFertilizer f, IPropertyStreamReader r)
        {
            int[] v;
            if (!r.ReadInt32(sSmkKeyFert, out v) || v == null || v.Length < 2 || !Enum.IsDefined(typeof(Quality), (Quality)v[0]) || !Enum.IsDefined(typeof(PlantRarity), (PlantRarity)v[1])) return;
            f.Quality = (Quality)v[0];
            f.Rarity = (PlantRarity)v[1];
            PatchCounters()[kSmkFert + 1]++;
        }

        static void SmkPotionOut(ChemistryLab l, IPropertyStreamWriter w)
        {
            if (sSmkDone == null || sSmkType == null) return;
            float done = (float)sSmkDone.GetValue(l);
            if (!(done > 0f && done < 1f) || !SmkCase("potionkeep", kSmkPotion)) return;
            w.WriteInt32(sSmkKeyPotion, (int)(LogicSkill.PotionType)sSmkType.GetValue(l));
            w.WriteFloat(sSmkKeyDone, done);
        }

        // Kind and progress are all EA's "Continue" asks for. The flask on the table is only for show and is not made here: things standing on a
        // packed lab would go into the inventory by themselves.
        static void SmkPotionIn(ChemistryLab l, IPropertyStreamReader r)
        {
            int kind; float done;
            if (sSmkDone == null || sSmkType == null || !r.ReadInt32(sSmkKeyPotion, out kind, 0) || !r.ReadFloat(sSmkKeyDone, out done, 0f)) return;
            if (!(done > 0f && done < 1f) || !Enum.IsDefined(typeof(LogicSkill.PotionType), (LogicSkill.PotionType)kind)) return;
            sSmkType.SetValue(l, (LogicSkill.PotionType)kind);
            sSmkDone.SetValue(l, done);
            PatchCounters()[kSmkPotion + 1]++;
        }

        static void SmkCycleOut(Motorcycle m, IPropertyStreamWriter w)
        {
            if (m.HasBeenTuned && SmkCase("motorcyclekeep", kSmkCycle)) w.WriteBool(sSmkKeyTuned, true);
        }

        static void SmkCycleIn(Motorcycle m, IPropertyStreamReader r)
        {
            bool tuned;
            if (!r.ReadBool(sSmkKeyTuned, out tuned, false) || !tuned) return;
            m.HasBeenTuned = true;
            PatchCounters()[kSmkCycle + 1]++;
            // EA set the sound when the object was made, before it was tuned: once more, as its own tuning order does
            if (sSmkSound == null) return;
            string name = SmkSoundOf(m);
            m.SetCarSoundSpec(new RouteSoundSpec(name, null));
            sSmkHeard = name; sSmkHeardOn = new WeakReference(m);
        }

        // The motorcycle's own sound: Bind calls exactly the method it is given, and the one Bicycle declares answers with the sound of a bicycle
        static string SmkSoundOf(Motorcycle m) { return ((SmkName)Bind(typeof(SmkName), m, BodyOn(m.GetType(), sSmkSound)))(); }

        // for the check only: the last sound a copied motorcycle was given, and which one it was
        static string sSmkHeard;
        static WeakReference sSmkHeardOn;

        // After motorcyclekeep_force run (before its undo): the sound given to the copy, next to what its own class says tuned and untuned, and the bicycle's.
        static string SmkSoundLine()
        {
            string line = "motorcyclekeep sound (switch " + (ShortcutOn("motorcyclekeep") ? "on" : "off") + "): ";
            Motorcycle m = sSmkHeardOn == null ? null : sSmkHeardOn.Target as Motorcycle;
            if (sSmkSound == null) return line + "SKIPPED, the sound method was not found";
            if (m == null || m.HasBeenDestroyed) return line + "SKIPPED, no copied motorcycle was given a sound or it is gone";
            if (!m.HasBeenTuned) return line + "SKIPPED, the copy is not tuned";
            string tuned = null, plain = null, bicycle = ((SmkName)Bind(typeof(SmkName), m, sSmkSound))();
            for (Type t = m.GetType(); t != null && tuned == null; t = t.BaseType)
            {
                MethodInfo own = t.GetMethod("GetRouteSoundSpecString", kSmkAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (own == null) continue;
                SmkName say = (SmkName)Bind(typeof(SmkName), m, own);
                tuned = say();
                m.HasBeenTuned = false;
                try { plain = say(); } finally { m.HasBeenTuned = true; }
            }
            line += m.GetType().Name + " got " + sSmkHeard + ", own tuned " + tuned + ", own untuned " + plain + ", bicycle " + bicycle;
            if (tuned == bicycle || tuned == plain) return line + "; SKIPPED, this kind has no sound of its own for a tuned exhaust";
            return line + "; verdict: " + (sSmkHeard == tuned ? "FIXED" : sSmkHeard == bicycle ? "BROKEN" : "UNEXPECTED");
        }

        public class SmkStreamHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                GameObject o = (GameObject)(object)this;
                try
                {
                    // Buy mode's copy of one single thing is new, not moved: only there the thing is not in the table of ids (GameObject.CloneScriptData)
                    if (!(o is HorseFertilizer || o is ChemistryLab || o is Motorcycle) || objIdTable == null || objIdTable.GetIndex(o.ObjectId) == -1) return r;
                    if (o is HorseFertilizer) SmkFertOut((HorseFertilizer)o, writer);
                    else if (o is ChemistryLab) SmkPotionOut((ChemistryLab)o, writer);
                    else SmkCycleOut((Motorcycle)o, writer);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SmkFailed(o, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                GameObject o = (GameObject)(object)this;
                try
                {
                    if (o is HorseFertilizer) { if (ShortcutOn("fertilizerkeep")) SmkFertIn((HorseFertilizer)o, reader); }
                    else if (o is ChemistryLab) { if (ShortcutOn("potionkeep")) SmkPotionIn((ChemistryLab)o, reader); }
                    else if (o is Motorcycle && ShortcutOn("motorcyclekeep")) SmkCycleIn((Motorcycle)o, reader);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SmkFailed(o, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        static void SmkFailed(GameObject o, Exception e)
        {
            int slot = o is HorseFertilizer ? kSmkFert : o is ChemistryLab ? kSmkPotion : kSmkCycle;
            if (PatchCounters()[slot + 2]++ < 5) DiagLine((slot == kSmkFert ? "fertilizerkeep" : slot == kSmkPotion ? "potionkeep" : "motorcyclekeep") + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // MoveKeepsSmallCheck run: both hooks are in. sound: see SmkSoundLine. result: one counter line per switch (also to ts3native.log).
        public static object MoveKeepsSmallCheck(string what)
        {
            if (what == "run") { int n = EpSwapCount(typeof(SmkStreamHook)); return "movekeepssmall check: hooks " + n + " of 2; verdict: " + (n == 2 ? "OK" : "UNEXPECTED"); }
            if (what == "sound") { string line = SmkSoundLine(); DiagLine(line); return line; }
            if (what != "result") return "movekeepssmall <run|sound|result>";
            return SmkLine("fertilizerkeep", kSmkFert) + "\n" + SmkLine("potionkeep", kSmkPotion) + "\n" + SmkLine("motorcyclekeep", kSmkCycle);
        }

        static string SmkLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
