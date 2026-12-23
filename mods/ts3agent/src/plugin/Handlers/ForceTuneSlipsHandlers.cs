using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // <switch>_force for the five switches of docs/12352. Test only. {op: setup | trigger | read | undo}; "trigger" of
    // feelingbluemusic only gives the moodlet (EA changes clothes first), "read" measures there.
    //   conjureapplecrit  EA's ConjureApple.Run, 100 times at level 1 and 100 at level 2, with "does it fail" set to always.
    //                     Run stops right after its rolls (the quality table is taken away for that moment), so no apple.
    //   botshopprice      EA's daily sale routine with nothing on consignment, then EA's GetChanceOfSale for one object
    //                     priced 2,000, 4,000 and 10,000.
    //   surftopskill      EA's Surf.Run on an order without a surf area (it stops at its first use of one), then the fall
    //                     chance its loop reads at level 9 and 10. Nobody surfs.
    //   gradgnomestudy    EA's GetGraduationGnomeStudyMultiplier without and with the gnome, and the tones of a phone study order.
    //   feelingbluemusic  EA's moodlet; Skill.ComputeSkillGainMod of Guitar and Painting before, with and after it.
    public static partial class Handlers
    {
        static readonly string[] kFtsNames = { "conjureapplecrit", "botshopprice", "surftopskill", "gradgnomestudy", "feelingbluemusic" };
        static readonly int[] kFtsSlots = { 118051, 118054, 118057, 118060, 118063 };
        const BindingFlags kFtsAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FtsRun();
        delegate void FtsVoid();
        static Sim sFtsSim;
        static int[] sFtsBase = new int[3];
        static string sFtsText, sFtsVerdict;
        static SkillNames[] sFtsSkills = new SkillNames[0];   // skills the test added
        static GameObject sFtsThing;
        static float sFtsGuitar, sFtsPaint, sFtsSum;

        static void RegisterForceTuneSlips()
        {
            Dispatcher.Register("conjureapplecrit_force", delegate(Args a) { return ForceTuneSlips(0, a); });
            Dispatcher.Register("botshopprice_force", delegate(Args a) { return ForceTuneSlips(1, a); });
            Dispatcher.Register("surftopskill_force", delegate(Args a) { return ForceTuneSlips(2, a); });
            Dispatcher.Register("gradgnomestudy_force", delegate(Args a) { return ForceTuneSlips(3, a); });
            Dispatcher.Register("feelingbluemusic_force", delegate(Args a) { return ForceTuneSlips(4, a); });
        }

        static int FtsCount(int slot)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            return c != null && c.Length > slot ? c[slot] : 0;
        }

        static string Fts(float f) { return f.ToString("0.0###", CultureInfo.InvariantCulture); }
        static bool FtsNear(float a, float b) { return Math.Abs(a - b) < 0.002f; }

        static FieldInfo FtsField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kFtsAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException("setup: field " + name + " not found");
        }

        static Skill FtsSkill(SkillNames n)
        {
            if (sFtsSim.SkillManager.GetElement(n) == null)
            {
                if (sFtsSim.SkillManager.AddElement(n) == null) throw new McpException("setup: EA gave no skill " + n + " (pack missing?)");
                SkillNames[] more = new SkillNames[sFtsSkills.Length + 1];
                sFtsSkills.CopyTo(more, 0); more[sFtsSkills.Length] = n; sFtsSkills = more;
            }
            return sFtsSim.SkillManager.GetElement(n);
        }

        static void FtsUndo()
        {
            Sim s = sFtsSim;
            sFtsSim = null; sFtsText = null; sFtsVerdict = null;
            try { if (sFtsThing != null && !sFtsThing.HasBeenDestroyed) { if (s != null && s.Inventory != null && s.Inventory.Contains(sFtsThing)) s.Inventory.TryToRemove(sFtsThing); sFtsThing.Destroy(); } } finally { sFtsThing = null; }
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.BuffManager != null && s.BuffManager.HasElement(BuffNames.FeelingBlue)) s.BuffManager.RemoveElement(BuffNames.FeelingBlue);
                if (s.SkillManager != null) foreach (SkillNames n in sFtsSkills) s.SkillManager.RemoveElement(n);
            }
            sFtsSkills = new SkillNames[0];
        }

        // a Sim nobody plays when there is one, awake to EA's tests, without what the test brings along
        static Sim FtsPick(int which)
        {
            Sim pick = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.SimDescription == null || !s.SimDescription.YoungAdultOrAbove || s.LotCurrent == null
                    || s.BuffManager == null || s.SkillManager == null || s.TraitManager == null || s.Inventory == null || s.OccultManager == null) continue;
                if (which == 0 && (s.SkillManager.GetElement(SkillNames.Spellcasting) != null)) continue;
                if (which == 3 && GraduationGnome.GetGraduationGnomeStudyMultiplier(s) != 0f) continue;
                if (which == 4 && (s.BuffManager.TransformBuff != null || s.SimDescription.IsPregnant || s.OccultManager.DisallowClothesChange() || s.IsOutfitPending() || s.Service != null)) continue;
                if (!s.IsSelectable) return s;
                if (pick == null) pick = s;
            }
            if (pick == null) throw new McpException("setup: no fitting grown-up human Sim in the world");
            return pick;
        }

        static void FtsApple()
        {
            Type t = typeof(TraitFunctions.ConjureApple);
            FieldInfo fail = FtsField(t, "kChanceToFailConjuring"), crit = FtsField(t, "kChanceToCriticalFailConjuring"), quality = FtsField(t, "kAppleQuality"), isFail = FtsField(t, "mConjureFailure"), isCrit = FtsField(t, "mCriticalFailure");
            MethodInfo run = t.GetMethod("Run", kFtsAll, null, Type.EmptyTypes, null);
            InteractionDefinition def = (InteractionDefinition)TraitFunctions.ConjureApple.Singleton;
            Skill sk = FtsSkill(SkillNames.Spellcasting);
            object keepFail = fail.GetValue(null), keepQuality = quality.GetValue(null);
            int level = sk.SkillLevel;
            int[] n = new int[3];
            float[] chance = new float[3];
            const int kRuns = 100;
            try
            {
                float[] always = new float[11];
                for (int i = 0; i < 11; i++) always[i] = 2f;
                fail.SetValue(null, always);
                quality.SetValue(null, null);
                for (int l = 1; l <= 2; l++)
                {
                    sk.SkillLevel = l;
                    for (int i = 0; i < kRuns; i++)
                    {
                        InteractionInstance order = def.CreateInstance(sFtsSim, sFtsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        FtsRun go = (FtsRun)Delegate.CreateDelegate(typeof(FtsRun), order, run);  // bind-ok: instance target given
                        bool stopped = false;
                        try { go(); } catch (NullReferenceException) { stopped = true; }
                        if (!stopped || !(bool)isFail.GetValue(order)) throw new McpException("setup: EA's Run did not stop after its rolls");
                        if ((bool)isCrit.GetValue(order)) n[l]++;
                    }
                    chance[l] = ((float[])crit.GetValue(null))[l];
                }
            }
            finally { fail.SetValue(null, keepFail); quality.SetValue(null, keepQuality); sk.SkillLevel = level; }
            bool control = FtsNear(chance[1], 0.1f) && n[1] < 40;
            sFtsText = "level 1: chance " + Fts(chance[1]) + ", " + n[1] + " of " + kRuns + " failures critical; level 2: chance " + Fts(chance[2]) + ", " + n[2] + " of " + kRuns + "; control " + (control ? "ok" : "failed");
            sFtsVerdict = !control ? "NOBUG" : FtsNear(chance[2], 0.9f) && n[2] > 60 ? "BROKEN" : FtsNear(chance[2], 0.09f) && n[2] < 40 ? "FIXED" : "NOBUG";
        }

        static void FtsBot()
        {
            Type t = typeof(BotShopRegister);
            FieldInfo goods = FtsField(t, "sConsignedObjects"), tries = FtsField(t, "sConsignAttempts");
            MethodInfo alarm = t.GetMethod("OnDailyAlarm", kFtsAll, null, Type.EmptyTypes, null), chance = t.GetMethod("GetChanceOfSale", kFtsAll);
            Type item = t.GetNestedType("ConsignedObject", BindingFlags.NonPublic);
            if (alarm == null || chance == null || item == null) throw new McpException("setup: BotShopRegister members not found");
            FtsSkill(SkillNames.Consignment);
            sFtsThing = GlobalFunctions.CreateObjectOutOfWorld("Bowl") as GameObject;
            object keepGoods = goods.GetValue(null), keepTries = tries.GetValue(null);
            try
            {
                goods.SetValue(null, Activator.CreateInstance(goods.FieldType));
                tries.SetValue(null, Activator.CreateInstance(tries.FieldType));
                ((FtsVoid)Delegate.CreateDelegate(typeof(FtsVoid), alarm))();  // bind-ok: static method
                if (sFtsThing == null) throw new McpException("setup: no test object");
                object entry = item.GetConstructor(kFtsAll, null, new Type[] { typeof(IGameObject) }, null).Invoke(new object[] { sFtsThing });
                FtsField(item, "mAge").SetValue(entry, 1);
                int[] price = { 400, 1250, 2000 };
                float[] c = new float[3];
                for (int i = 0; i < 3; i++)
                {
                    FtsField(typeof(GameObject), "mPurchasedPrice").SetValue(sFtsThing, price[i]);
                    FtsField(typeof(GameObject), "mValueModifier").SetValue(sFtsThing, -1);   // -1: no designer discount on the price
                    if (Math.Abs(sFtsThing.Value - price[i]) > 1) throw new McpException("setup: the test object is worth " + sFtsThing.Value + ", not " + price[i]);
                    c[i] = (float)chance.Invoke(null, new object[] { sFtsSim, entry });   // not hooked
                }
                // EA's Curve sorts its points, so EA's last one (400) gives cheap goods the best value part and 1,250 a worse one.
                // From 1,250 to 2,000 both arms are the same (control); the rest of the chance is the same for all three.
                float b = c[1] - c[0], d = c[2] - c[1];
                sFtsText = "chance of sale per day at 400: " + Fts(c[0]) + ", 1,250: " + Fts(c[1]) + ", 2,000: " + Fts(c[2]) + "; dearer changes it by " + Fts(b) + " and " + Fts(d);
                sFtsVerdict = d <= 0f ? "NOBUG" : b < 0f ? "BROKEN" : b > 0f ? "FIXED" : "NOBUG";
            }
            finally { goods.SetValue(null, keepGoods); tries.SetValue(null, keepTries); }
        }

        static void FtsSurf()
        {
            Type t = typeof(SurfArea).GetNestedType("Surf", BindingFlags.NonPublic | BindingFlags.Public);
            if (t == null) throw new McpException("setup: SurfArea.Surf not found");
            object order = Activator.CreateInstance(t, true);
            FtsRun go = (FtsRun)Delegate.CreateDelegate(typeof(FtsRun), order, t.GetMethod("Run", kFtsAll, null, Type.EmptyTypes, null));  // bind-ok: instance target given
            bool stopped = false;
            try { go(); } catch (NullReferenceException) { stopped = true; }
            if (!stopped) throw new McpException("setup: EA's Run did not stop at the missing surf area");
            float[] v = (float[])FtsField(typeof(SurfArea), "kChanceToFail").GetValue(null);
            bool control = FtsNear(v[9], 0.1f) && FtsNear(v[8], 0.15f);
            sFtsText = "fall chance per loop in percent, level 8: " + Fts(v[8]) + ", 9: " + Fts(v[9]) + ", 10: " + Fts(v[10]) + "; control " + (control ? "ok" : "failed") + " (numbers only, nobody surfed)";
            sFtsVerdict = !control ? "NOBUG" : FtsNear(v[10], 0.5f) ? "BROKEN" : FtsNear(v[10], v[9]) ? "FIXED" : "NOBUG";
        }

        // the three study tones of a phone study order: light, normal, hard; null = no smart phone in the world
        static float[] FtsTones()
        {
            PhoneSmart phone = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s.Inventory != null && (phone = s.Inventory.Find<PhoneSmart>()) != null) break;
            if (phone == null) return null;
            InteractionDefinition def = (InteractionDefinition)FtsField(typeof(PhoneSmart).GetNestedType("StudyWithPhone", kFtsAll) ?? typeof(Phone).GetNestedType("StudyWithPhone", kFtsAll), "Singleton").GetValue(null);
            InteractionInstance order = def.CreateInstance(phone, sFtsSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FieldInfo m = FtsField(typeof(AcademicStudyTone), "mMotiveMultiplier");
            float[] r = new float[3];
            r[0] = (float)m.GetValue(FtsField(order.GetType(), "mDefaultTone").GetValue(order));
            int i = 1;
            foreach (object tone in (IEnumerable)FtsField(order.GetType(), "mAvailableTones").GetValue(order)) if (i < 3 && tone is AcademicStudyTone) r[i++] = (float)m.GetValue(tone);
            return r;
        }

        static void FtsGnome()
        {
            float none = GraduationGnome.GetGraduationGnomeStudyMultiplier(sFtsSim);
            float[] before = FtsTones();
            sFtsThing = GlobalFunctions.CreateObjectOutOfWorld("magicGnomeGraduate", ProductVersion.EP9) as GraduationGnome;
            if (sFtsThing == null) throw new McpException("setup: no graduation gnome (University Life missing?)");
            if (!sFtsSim.Inventory.TryToAddTemporary(sFtsThing) || sFtsThing.HasBeenDestroyed || !sFtsSim.Inventory.ContainsType(typeof(GraduationGnome), 1)) throw new McpException("setup: the gnome is not in the inventory");
            float with = GraduationGnome.GetGraduationGnomeStudyMultiplier(sFtsSim), inClass = AcademicCourse.GetGraduationGnomeStudyModifier(sFtsSim);
            float[] after = FtsTones();
            bool control = none == 0f && inClass > 0f && inClass <= 1f, tones = true;
            sFtsText = "gnome in the pocket adds " + Fts(with) + " to studying, " + Fts(inClass) + " in class; without a gnome " + Fts(none);
            if (before != null && after != null)
            {
                for (int i = 0; i < 3; i++) if (!FtsNear(after[i] - before[i], with)) tones = false;
                sFtsText += "; phone study light / normal / hard " + Fts(before[0]) + " / " + Fts(before[1]) + " / " + Fts(before[2]) + " -> " + Fts(after[0]) + " / " + Fts(after[1]) + " / " + Fts(after[2]);
            }
            else sFtsText += "; no smart phone here, tones not read";
            sFtsText += "; control " + (control && tones ? "ok" : "failed");
            sFtsVerdict = !control || !tones ? "NOBUG" : with > 1f ? "BROKEN" : FtsNear(with, inClass) ? "FIXED" : "NOBUG";
        }

        static void FtsBlueStart()
        {
            sFtsGuitar = FtsSkill(SkillNames.Guitar).ComputeSkillGainMod();
            sFtsPaint = FtsSkill(SkillNames.Painting).ComputeSkillGainMod();
            sFtsSum = sFtsSim.SkillManager.GetSkillGainModifier(SkillNames.Guitar);
            if (!sFtsSim.BuffManager.AddElement(BuffNames.FeelingBlue, Origin.None)) throw new McpException("setup: EA refused the Feeling Blue moodlet (pack missing or the Sim can't change)");
        }

        static void FtsBlueRead()
        {
            BuffTransformation.BuffTransformationInstance bi = sFtsSim.BuffManager.GetElement(BuffNames.FeelingBlue) as BuffTransformation.BuffTransformationInstance;
            if (bi == null || !bi.EffectsApplied) throw new McpException("setup: Feeling Blue has not started yet (the change of clothes is still open)");
            Skill guitar = sFtsSim.SkillManager.GetElement(SkillNames.Guitar), paint = sFtsSim.SkillManager.GetElement(SkillNames.Painting);
            float g = guitar.ComputeSkillGainMod(), p = paint.ComputeSkillGainMod(), added = sFtsSim.SkillManager.GetSkillGainModifier(SkillNames.Guitar) - sFtsSum;
            sFtsSim.BuffManager.RemoveElement(BuffNames.FeelingBlue);
            float g2 = guitar.ComputeSkillGainMod(), sum2 = sFtsSim.SkillManager.GetSkillGainModifier(SkillNames.Guitar);
            bool control = FtsNear(p, sFtsPaint) && FtsNear(added, 1.25f) && FtsNear(g2, sFtsGuitar) && FtsNear(sum2, sFtsSum);
            sFtsText = "Guitar learning speed " + Fts(sFtsGuitar) + ", with Feeling Blue " + Fts(g) + ", afterwards " + Fts(g2) + "; EA stored " + Fts(added) + ", afterwards " + Fts(sum2 - sFtsSum) + "; Painting " + Fts(sFtsPaint) + " -> " + Fts(p) + "; control " + (control ? "ok" : "failed");
            float rise = g - sFtsGuitar;
            sFtsVerdict = !control ? "NOBUG" : FtsNear(rise, 1.25f) ? "BROKEN" : FtsNear(rise, 0.25f) ? "FIXED" : "NOBUG";
        }

        static object ForceTuneSlips(int which, Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFtsSim != null; FtsUndo(); return r; }
            if (op == "setup")
            {
                RequireLive();
                FtsUndo();
                sFtsSim = FtsPick(which);
                for (int i = 0; i < 3; i++) sFtsBase[i] = FtsCount(kFtsSlots[which] + i);
                r["sim"] = sFtsSim.FullName;
                return r;
            }
            if (sFtsSim == null || sFtsSim.HasBeenDestroyed) throw new McpException("setup: run op setup first");
            if (op == "trigger")
            {
                if (which == 0) FtsApple();
                else if (which == 1) FtsBot();
                else if (which == 2) FtsSurf();
                else if (which == 3) FtsGnome();
                else FtsBlueStart();
                r["detail"] = sFtsText ?? "moodlet given";
                return r;
            }
            if (op != "read") throw new McpException(kFtsNames[which] + "_force: op setup|trigger|read|undo");
            if (which == 4 && sFtsVerdict == null) FtsBlueRead();
            int s0 = kFtsSlots[which], would = FtsCount(s0) - sFtsBase[0], fix = FtsCount(s0 + 1) - sFtsBase[1], err = FtsCount(s0 + 2) - sFtsBase[2];
            bool? on = ModOn(kFtsNames[which]);
            r["line"] = kFtsNames[which] + " force (switch " + (on == true ? "on" : "off") + "): " + (sFtsText ?? "not triggered") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + (sFtsVerdict ?? "NOBUG");
            return r;
        }
    }
}
