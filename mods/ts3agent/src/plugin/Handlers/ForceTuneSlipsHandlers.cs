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
        static readonly string[] kFtsdamNames = { "conjureapplecrit", "botshopprice", "surftopskill", "gradgnomestudy", "feelingbluemusic" };
        static readonly int[] kFtsdamSlots = { 118051, 118054, 118057, 118060, 118063 };
        const BindingFlags kFtsdamAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FtsdamRun();
        delegate void FtsdamVoid();
        static Sim sFtsdamSim;
        static int[] sFtsdamBase = new int[3];
        static string sFtsdamText, sFtsdamVerdict;
        static SkillNames[] sFtsdamSkills = new SkillNames[0];   // skills the test added
        static GameObject sFtsdamThing;
        static float sFtsdamGuitar, sFtsdamPaint, sFtsdamSum;

        static void RegisterForceTuneSlips()
        {
            Dispatcher.Register("conjureapplecrit_force", delegate(Args a) { return ForceTuneSlips(0, a); });
            Dispatcher.Register("botshopprice_force", delegate(Args a) { return ForceTuneSlips(1, a); });
            Dispatcher.Register("surftopskill_force", delegate(Args a) { return ForceTuneSlips(2, a); });
            Dispatcher.Register("gradgnomestudy_force", delegate(Args a) { return ForceTuneSlips(3, a); });
            Dispatcher.Register("feelingbluemusic_force", delegate(Args a) { return ForceTuneSlips(4, a); });
        }

        static int FtsdamCount(int slot)
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            return c != null && c.Length > slot ? c[slot] : 0;
        }

        static string Ftsdam(float f) { return f.ToString("0.0###", CultureInfo.InvariantCulture); }
        static bool FtsdamNear(float a, float b) { return Math.Abs(a - b) < 0.002f; }

        static FieldInfo FtsdamField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kFtsdamAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException("setup: field " + name + " not found");
        }

        static Skill FtsdamSkill(SkillNames n)
        {
            if (sFtsdamSim.SkillManager.GetElement(n) == null)
            {
                if (sFtsdamSim.SkillManager.AddElement(n) == null) throw new McpException("setup: EA gave no skill " + n + " (pack missing?)");
                SkillNames[] more = new SkillNames[sFtsdamSkills.Length + 1];
                sFtsdamSkills.CopyTo(more, 0); more[sFtsdamSkills.Length] = n; sFtsdamSkills = more;
            }
            return sFtsdamSim.SkillManager.GetElement(n);
        }

        static void FtsdamUndo()
        {
            Sim s = sFtsdamSim;
            sFtsdamSim = null; sFtsdamText = null; sFtsdamVerdict = null;
            try { if (sFtsdamThing != null && !sFtsdamThing.HasBeenDestroyed) { if (s != null && s.Inventory != null && s.Inventory.Contains(sFtsdamThing)) s.Inventory.TryToRemove(sFtsdamThing); sFtsdamThing.Destroy(); } } finally { sFtsdamThing = null; }
            if (s != null && !s.HasBeenDestroyed)
            {
                if (s.BuffManager != null && s.BuffManager.HasElement(BuffNames.FeelingBlue)) s.BuffManager.RemoveElement(BuffNames.FeelingBlue);
                if (s.SkillManager != null) foreach (SkillNames n in sFtsdamSkills) s.SkillManager.RemoveElement(n);
            }
            sFtsdamSkills = new SkillNames[0];
        }

        // a Sim nobody plays when there is one, awake to EA's tests, without what the test brings along
        static Sim FtsdamPick(int which)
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

        static void FtsdamApple()
        {
            Type t = typeof(TraitFunctions.ConjureApple);
            FieldInfo fail = FtsdamField(t, "kChanceToFailConjuring"), crit = FtsdamField(t, "kChanceToCriticalFailConjuring"), quality = FtsdamField(t, "kAppleQuality"), isFail = FtsdamField(t, "mConjureFailure"), isCrit = FtsdamField(t, "mCriticalFailure");
            MethodInfo run = t.GetMethod("Run", kFtsdamAll, null, Type.EmptyTypes, null);
            InteractionDefinition def = (InteractionDefinition)TraitFunctions.ConjureApple.Singleton;
            Skill sk = FtsdamSkill(SkillNames.Spellcasting);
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
                        InteractionInstance order = def.CreateInstance(sFtsdamSim, sFtsdamSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                        FtsdamRun go = (FtsdamRun)Delegate.CreateDelegate(typeof(FtsdamRun), order, run);  // bind-ok: instance target given
                        bool stopped = false;
                        try { go(); } catch (NullReferenceException) { stopped = true; }
                        if (!stopped || !(bool)isFail.GetValue(order)) throw new McpException("setup: EA's Run did not stop after its rolls");
                        if ((bool)isCrit.GetValue(order)) n[l]++;
                    }
                    chance[l] = ((float[])crit.GetValue(null))[l];
                }
            }
            finally { fail.SetValue(null, keepFail); quality.SetValue(null, keepQuality); sk.SkillLevel = level; }
            bool control = FtsdamNear(chance[1], 0.1f) && n[1] < 40;
            sFtsdamText = "level 1: chance " + Ftsdam(chance[1]) + ", " + n[1] + " of " + kRuns + " failures critical; level 2: chance " + Ftsdam(chance[2]) + ", " + n[2] + " of " + kRuns + "; control " + (control ? "ok" : "failed");
            sFtsdamVerdict = !control ? "NOBUG" : FtsdamNear(chance[2], 0.9f) && n[2] > 60 ? "BROKEN" : FtsdamNear(chance[2], 0.09f) && n[2] < 40 ? "FIXED" : "NOBUG";
        }

        static void FtsdamBot()
        {
            Type t = typeof(BotShopRegister);
            FieldInfo goods = FtsdamField(t, "sConsignedObjects"), tries = FtsdamField(t, "sConsignAttempts");
            MethodInfo alarm = t.GetMethod("OnDailyAlarm", kFtsdamAll, null, Type.EmptyTypes, null), chance = t.GetMethod("GetChanceOfSale", kFtsdamAll);
            Type item = t.GetNestedType("ConsignedObject", BindingFlags.NonPublic);
            if (alarm == null || chance == null || item == null) throw new McpException("setup: BotShopRegister members not found");
            FtsdamSkill(SkillNames.Consignment);
            sFtsdamThing = GlobalFunctions.CreateObjectOutOfWorld("Bowl") as GameObject;
            object keepGoods = goods.GetValue(null), keepTries = tries.GetValue(null);
            try
            {
                goods.SetValue(null, Activator.CreateInstance(goods.FieldType));
                tries.SetValue(null, Activator.CreateInstance(tries.FieldType));
                ((FtsdamVoid)Delegate.CreateDelegate(typeof(FtsdamVoid), alarm))();  // bind-ok: static method
                if (sFtsdamThing == null) throw new McpException("setup: no test object");
                object entry = item.GetConstructor(kFtsdamAll, null, new Type[] { typeof(IGameObject) }, null).Invoke(new object[] { sFtsdamThing });
                FtsdamField(item, "mAge").SetValue(entry, 1);
                int[] price = { 400, 1250, 2000 };
                float[] c = new float[3];
                for (int i = 0; i < 3; i++)
                {
                    FtsdamField(typeof(GameObject), "mPurchasedPrice").SetValue(sFtsdamThing, price[i]);
                    FtsdamField(typeof(GameObject), "mValueModifier").SetValue(sFtsdamThing, -1);   // -1: no designer discount on the price
                    if (Math.Abs(sFtsdamThing.Value - price[i]) > 1) throw new McpException("setup: the test object is worth " + sFtsdamThing.Value + ", not " + price[i]);
                    c[i] = (float)chance.Invoke(null, new object[] { sFtsdamSim, entry });   // not hooked
                }
                // EA's Curve sorts its points, so EA's last one (400) gives cheap goods the best value part and 1,250 a worse one.
                // From 1,250 to 2,000 both arms are the same (control); the rest of the chance is the same for all three.
                float b = c[1] - c[0], d = c[2] - c[1];
                sFtsdamText = "chance of sale per day at 400: " + Ftsdam(c[0]) + ", 1,250: " + Ftsdam(c[1]) + ", 2,000: " + Ftsdam(c[2]) + "; dearer changes it by " + Ftsdam(b) + " and " + Ftsdam(d);
                sFtsdamVerdict = d <= 0f ? "NOBUG" : b < 0f ? "BROKEN" : b > 0f ? "FIXED" : "NOBUG";
            }
            finally { goods.SetValue(null, keepGoods); tries.SetValue(null, keepTries); }
        }

        static void FtsdamSurf()
        {
            Type t = typeof(SurfArea).GetNestedType("Surf", BindingFlags.NonPublic | BindingFlags.Public);
            if (t == null) throw new McpException("setup: SurfArea.Surf not found");
            object order = Activator.CreateInstance(t, true);
            FtsdamRun go = (FtsdamRun)Delegate.CreateDelegate(typeof(FtsdamRun), order, t.GetMethod("Run", kFtsdamAll, null, Type.EmptyTypes, null));  // bind-ok: instance target given
            bool stopped = false;
            try { go(); } catch (NullReferenceException) { stopped = true; }
            if (!stopped) throw new McpException("setup: EA's Run did not stop at the missing surf area");
            float[] v = (float[])FtsdamField(typeof(SurfArea), "kChanceToFail").GetValue(null);
            bool control = FtsdamNear(v[9], 0.1f) && FtsdamNear(v[8], 0.15f);
            sFtsdamText = "fall chance per loop in percent, level 8: " + Ftsdam(v[8]) + ", 9: " + Ftsdam(v[9]) + ", 10: " + Ftsdam(v[10]) + "; control " + (control ? "ok" : "failed") + " (numbers only, nobody surfed)";
            sFtsdamVerdict = !control ? "NOBUG" : FtsdamNear(v[10], 0.5f) ? "BROKEN" : FtsdamNear(v[10], v[9]) ? "FIXED" : "NOBUG";
        }

        // the three study tones of a phone study order: light, normal, hard; null = no smart phone in the world
        static float[] FtsdamTones()
        {
            PhoneSmart phone = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s.Inventory != null && (phone = s.Inventory.Find<PhoneSmart>()) != null) break;
            if (phone == null) return null;
            InteractionDefinition def = (InteractionDefinition)FtsdamField(typeof(PhoneSmart).GetNestedType("StudyWithPhone", kFtsdamAll) ?? typeof(Phone).GetNestedType("StudyWithPhone", kFtsdamAll), "Singleton").GetValue(null);
            InteractionInstance order = def.CreateInstance(phone, sFtsdamSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            FieldInfo m = FtsdamField(typeof(AcademicStudyTone), "mMotiveMultiplier");
            float[] r = new float[3];
            r[0] = (float)m.GetValue(FtsdamField(order.GetType(), "mDefaultTone").GetValue(order));
            int i = 1;
            foreach (object tone in (IEnumerable)FtsdamField(order.GetType(), "mAvailableTones").GetValue(order)) if (i < 3 && tone is AcademicStudyTone) r[i++] = (float)m.GetValue(tone);
            return r;
        }

        static void FtsdamGnome()
        {
            float none = GraduationGnome.GetGraduationGnomeStudyMultiplier(sFtsdamSim);
            float[] before = FtsdamTones();
            sFtsdamThing = GlobalFunctions.CreateObjectOutOfWorld("magicGnomeGraduate", ProductVersion.EP9) as GraduationGnome;
            if (sFtsdamThing == null) throw new McpException("setup: no graduation gnome (University Life missing?)");
            if (!sFtsdamSim.Inventory.TryToAddTemporary(sFtsdamThing) || sFtsdamThing.HasBeenDestroyed || !sFtsdamSim.Inventory.ContainsType(typeof(GraduationGnome), 1)) throw new McpException("setup: the gnome is not in the inventory");
            float with = GraduationGnome.GetGraduationGnomeStudyMultiplier(sFtsdamSim), inClass = AcademicCourse.GetGraduationGnomeStudyModifier(sFtsdamSim);
            float[] after = FtsdamTones();
            bool control = none == 0f && inClass > 0f && inClass <= 1f, tones = true;
            sFtsdamText = "gnome in the pocket adds " + Ftsdam(with) + " to studying, " + Ftsdam(inClass) + " in class; without a gnome " + Ftsdam(none);
            if (before != null && after != null)
            {
                for (int i = 0; i < 3; i++) if (!FtsdamNear(after[i] - before[i], with)) tones = false;
                sFtsdamText += "; phone study light / normal / hard " + Ftsdam(before[0]) + " / " + Ftsdam(before[1]) + " / " + Ftsdam(before[2]) + " -> " + Ftsdam(after[0]) + " / " + Ftsdam(after[1]) + " / " + Ftsdam(after[2]);
            }
            else sFtsdamText += "; no smart phone here, tones not read";
            sFtsdamText += "; control " + (control && tones ? "ok" : "failed");
            sFtsdamVerdict = !control || !tones ? "NOBUG" : with > 1f ? "BROKEN" : FtsdamNear(with, inClass) ? "FIXED" : "NOBUG";
        }

        static void FtsdamBlueStart()
        {
            sFtsdamGuitar = FtsdamSkill(SkillNames.Guitar).ComputeSkillGainMod();
            sFtsdamPaint = FtsdamSkill(SkillNames.Painting).ComputeSkillGainMod();
            sFtsdamSum = sFtsdamSim.SkillManager.GetSkillGainModifier(SkillNames.Guitar);
            if (!sFtsdamSim.BuffManager.AddElement(BuffNames.FeelingBlue, Origin.None)) throw new McpException("setup: EA refused the Feeling Blue moodlet (pack missing or the Sim can't change)");
        }

        static void FtsdamBlueRead()
        {
            BuffTransformation.BuffTransformationInstance bi = sFtsdamSim.BuffManager.GetElement(BuffNames.FeelingBlue) as BuffTransformation.BuffTransformationInstance;
            if (bi == null || !bi.EffectsApplied) throw new McpException("setup: Feeling Blue has not started yet (the change of clothes is still open)");
            Skill guitar = sFtsdamSim.SkillManager.GetElement(SkillNames.Guitar), paint = sFtsdamSim.SkillManager.GetElement(SkillNames.Painting);
            float g = guitar.ComputeSkillGainMod(), p = paint.ComputeSkillGainMod(), added = sFtsdamSim.SkillManager.GetSkillGainModifier(SkillNames.Guitar) - sFtsdamSum;
            sFtsdamSim.BuffManager.RemoveElement(BuffNames.FeelingBlue);
            float g2 = guitar.ComputeSkillGainMod(), sum2 = sFtsdamSim.SkillManager.GetSkillGainModifier(SkillNames.Guitar);
            bool control = FtsdamNear(p, sFtsdamPaint) && FtsdamNear(added, 1.25f) && FtsdamNear(g2, sFtsdamGuitar) && FtsdamNear(sum2, sFtsdamSum);
            sFtsdamText = "Guitar learning speed " + Ftsdam(sFtsdamGuitar) + ", with Feeling Blue " + Ftsdam(g) + ", afterwards " + Ftsdam(g2) + "; EA stored " + Ftsdam(added) + ", afterwards " + Ftsdam(sum2 - sFtsdamSum) + "; Painting " + Ftsdam(sFtsdamPaint) + " -> " + Ftsdam(p) + "; control " + (control ? "ok" : "failed");
            float rise = g - sFtsdamGuitar;
            sFtsdamVerdict = !control ? "NOBUG" : FtsdamNear(rise, 1.25f) ? "BROKEN" : FtsdamNear(rise, 0.25f) ? "FIXED" : "NOBUG";
        }

        static object ForceTuneSlips(int which, Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFtsdamSim != null; FtsdamUndo(); return r; }
            if (op == "setup")
            {
                RequireLive();
                FtsdamUndo();
                sFtsdamSim = FtsdamPick(which);
                for (int i = 0; i < 3; i++) sFtsdamBase[i] = FtsdamCount(kFtsdamSlots[which] + i);
                r["sim"] = sFtsdamSim.FullName;
                return r;
            }
            if (sFtsdamSim == null || sFtsdamSim.HasBeenDestroyed) throw new McpException("setup: run op setup first");
            if (op == "trigger")
            {
                if (which == 0) FtsdamApple();
                else if (which == 1) FtsdamBot();
                else if (which == 2) FtsdamSurf();
                else if (which == 3) FtsdamGnome();
                else FtsdamBlueStart();
                r["detail"] = sFtsdamText ?? "moodlet given";
                return r;
            }
            if (op != "read") throw new McpException(kFtsdamNames[which] + "_force: op setup|trigger|read|undo");
            if (which == 4 && sFtsdamVerdict == null) FtsdamBlueRead();
            int s0 = kFtsdamSlots[which], would = FtsdamCount(s0) - sFtsdamBase[0], fix = FtsdamCount(s0 + 1) - sFtsdamBase[1], err = FtsdamCount(s0 + 2) - sFtsdamBase[2];
            bool? on = ModOn(kFtsdamNames[which]);
            r["line"] = kFtsdamNames[which] + " force (switch " + (on == true ? "on" : "off") + "): " + (sFtsdamText ?? "not triggered") + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + (sFtsdamVerdict ?? "NOBUG");
            return r;
        }
    }
}
