using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // modmagic_force (docs/2326, ts3fixes ModMagic.cs). For a scratch save with NRaas Hybrid and Tempest. {"case": "all"|"cast"|"fairy"|"duel"|"holiday", "op": ...}
    //   all setup = two witches join the household, the first with the spellcasting skill at 10. Each has one wand, as in play.
    public static partial class Handlers
    {
        static void RegisterForceModMagic() { Dispatcher.Register("modmagic_force", ModMagicForce); }

        const BindingFlags kMmf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly List<SimDescription> sMmfSims = new List<SimDescription>();
        static InteractionInstance sMmfAct;
        static string sMmfSeen;
        static long sMmfSince;
        static int sMmfTries;
        static float sMmfChance, sMmfEpic;
        static MagicWand sMmfWand;

        static object ModMagicForce(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            bool? bad = null;
            string what = a.Str("case") + " " + a.Str("op");
            Sim witch = sMmfSims.Count > 1 ? sMmfSims[0].CreatedSim : null, other = sMmfSims.Count > 1 ? sMmfSims[1].CreatedSim : null;
            switch (what)
            {
                case "all setup":
                    for (int i = 0; i < 2; i++) MmfSim();
                    r["line"] = "two adults live in the household";
                    break;
                case "all ready": r["ready"] = witch != null && other != null && witch.SkillManager != null && other.SkillManager != null; break;
                case "all witches":
                    foreach (Sim s in new Sim[] { witch, other }) s.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false);
                    MmfLevel(witch, SkillNames.Spellcasting, 10);
                    MmfLevel(other, SkillNames.Spellcasting, 1);
                    MmfLevel(witch, SkillNames.FairyMagic, 5);
                    r["line"] = "wands " + witch.Inventory.FindAll<MagicWand>(false).Count + " and " + other.Inventory.FindAll<MagicWand>(false).Count + ", spellcasting " + witch.SkillManager.GetSkillLevel(SkillNames.Spellcasting) + " and " + other.SkillManager.GetSkillLevel(SkillNames.Spellcasting);
                    break;
                case "cast calm":   // an idle witch may hold the wand
                    witch.InteractionQueue.CancelAllInteractions();
                    other.InteractionQueue.CancelAllInteractions();
                    r["line"] = "both stop what they do";
                    break;
                case "cast start":
                    MmfChances(witch, -1000f, 1000f);
                    witch.BuffManager.RemoveElement(BuffNames.FeelingUnlucky);
                    other.BuffManager.RemoveElement(BuffNames.FeelingLucky);
                    MmfCast(witch, other);
                    sMmfTries = 1;
                    r["line"] = "casts " + sMmfAct.GetType().FullName + " with a chance of success of 0 and of a backfire of 100";
                    break;
                case "cast ready":   // a walk to the other Sim that fails ends the order before the spell: order it again, three times at most
                    r["ready"] = MmfDone(witch, sMmfAct);
                    if ((bool)r["ready"] && sMmfTries < 3 && !(bool)MmfField(sMmfAct.GetType(), "mSpellCastingSucceeded").GetValue(sMmfAct) && !witch.BuffManager.HasElement(BuffNames.FeelingUnlucky))
                    {
                        sMmfTries++;
                        MmfCast(witch, other);
                        r["ready"] = false;
                    }
                    break;
                case "cast read":
                {
                    MmfChances(witch, sMmfChance, sMmfEpic);
                    bool cast = (bool)MmfField(sMmfAct.GetType(), "mSpellCastingSucceeded").GetValue(sMmfAct), lucky = other.BuffManager.HasElement(BuffNames.FeelingLucky), back = witch.BuffManager.HasElement(BuffNames.FeelingUnlucky);
                    if (!cast && !back) throw new McpException("the spell did neither work nor backfire: " + sMmfAct.GetType().Name + ", tries " + sMmfTries + ", magic used " + witch.Motives.GetValue(CommodityKind.MagicFatigue) + ", exhausted " + witch.BuffManager.HasElement(BuffNames.DepletedMagic) + ", wands " + witch.Inventory.FindAll<MagicWand>(false).Count);
                    bad = cast && lucky;
                    r["line"] = "a spell that cannot succeed: worked " + lucky + ", backfired " + back + ", wands left " + witch.Inventory.FindAll<MagicWand>(false).Count;
                    break;
                }
                case "fairy read": r["line"] = MmfFairy(witch, other, out bad); break;
                case "duel start":
                    SocialCallback.PushSpellcastingDuel(witch, other, null, null, null);
                    sMmfAct = null;
                    sMmfSeen = null;
                    sMmfSince = SimClock.CurrentTicks;
                    r["line"] = "a duel with a witch of level " + other.SkillManager.GetSkillLevel(SkillNames.Spellcasting);
                    break;
                case "duel ready":
                {
                    MagicWand.SpellcastingDuel duel = witch.CurrentInteraction as MagicWand.SpellcastingDuel;
                    if (duel != null) { sMmfAct = duel; if (MmfField(duel.GetType(), "mWandX").GetValue(duel) != null) sMmfSeen = "both hold a wand and duel"; }
                    r["line"] = (witch.CurrentInteraction == null ? "nothing" : witch.CurrentInteraction.GetType().Name) + ", " + sMmfSeen;
                    r["ready"] = sMmfSeen != null || sMmfAct != null && MmfDone(witch, sMmfAct) || SimClock.ElapsedTime(TimeUnit.Hours, new DateAndTime(sMmfSince)) > 1f;  // a duel that ends at once can fall between two looks
                    break;
                }
                case "duel read":
                    bad = sMmfSeen == null;
                    r["line"] = sMmfSeen ?? "the duel ended before it began";
                    witch.InteractionQueue.CancelAllInteractions();
                    other.InteractionQueue.CancelAllInteractions();
                    break;
                case "holiday read": r["line"] = MmfHoliday(out bad); break;
                default: throw new McpException("modmagic_force: unknown case or op");
            }
            if (bad.HasValue) r["verdict"] = bad.Value ? "verdict: BROKEN" : "verdict: FIXED";
            return r;
        }

        static void MmfSim()
        {
            Household h = Household.ActiveHousehold;
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) throw new McpException("no test Sim");
            d.FirstName = "Witch" + (sMmfSims.Count + 1);
            d.LastName = "Test";
            h.Add(d);
            sMmfSims.Add(d);
            if (d.Instantiate(h.LotHome) == null) throw new McpException("the test Sim got no body");
        }

        static void MmfLevel(Sim s, SkillNames name, int level)
        {
            Skill k = s.SkillManager.AddElement(name);
            if (k == null) throw new McpException("no skill " + name);
            for (int i = 0; i < 20 && k.SkillLevel < level; i++) k.ForceGainPointsForLevelUp();
        }

        static void MmfCast(Sim witch, Sim other)
        {
            // spells the witch casts on their own use up the magic, and the mod then ends the order without a word
            witch.Motives.SetValue(CommodityKind.MagicFatigue, witch.Motives.GetMin(CommodityKind.MagicFatigue));
            witch.BuffManager.RemoveElement(BuffNames.DepletedMagic);
            sMmfAct = MagicWand.CastGoodLuckCharm.Singleton.CreateInstance(other, witch, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            witch.InteractionQueue.Add(sMmfAct);
        }

        static bool MmfDone(Sim s, InteractionInstance i)
        {
            return s.CurrentInteraction != i && !s.InteractionQueue.HasInteraction(i);
        }

        static Type MmfType(string assembly, string n)
        {
            foreach (Assembly x in AppDomain.CurrentDomain.GetAssemblies())
                if (x.GetName().Name == assembly)
                {
                    Type t = x.GetType(n);
                    if (t == null) throw new McpException(assembly + " has no " + n);
                    return t;
                }
            throw new McpException(assembly + " is not loaded");
        }

        static FieldInfo MmfField(Type t, string n)
        {
            for (Type u = t; u != null; u = u.BaseType) { FieldInfo f = u.GetField(n, kMmf | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException(t.Name + " has no field " + n);
        }

        // the chances of the wand's own class; the old ones are kept for the end of the case
        static void MmfChances(Sim s, float success, float epic)
        {
            MagicWand w = s.Inventory.Find<MagicWand>() ?? sMmfWand;   // at the end of the case the witch may hold it
            sMmfWand = w;
            if (w == null) throw new McpException("the witch has no wand");
            FieldInfo a = MmfField(w.GetType(), "kBaseSuccessChance"), b = MmfField(w.GetType(), "kEpicFailChance");
            sMmfChance = (float)a.GetValue(null);
            sMmfEpic = (float)b.GetValue(null);
            a.SetValue(null, success);
            b.SetValue(null, epic);
        }

        static string MmfFairy(Sim witch, Sim other, out bool? bad)
        {
            InteractionInstance spell = MagicWand.CastGoodLuckCharm.Singleton.CreateInstance(other, witch, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            object proxy = MmfField(spell.GetType(), "mProxy").GetValue(spell), fairy = MmfField(MmfType("NRaasHybrid", "NRaas.HybridSpace.MagicControls.FairyControl"), "sControl").GetValue(null);
            MethodInfo roll = null;
            for (Type t = proxy.GetType(); t != null && roll == null; t = t.BaseType) roll = t.GetMethod("IsFailure", kMmf | BindingFlags.DeclaredOnly);
            int failed = 0;
            for (int i = 0; i < 20; i++) if ((bool)roll.Invoke(proxy, new object[] { witch, fairy, spell.InteractionDefinition, false })) failed++;
            bad = failed == 20;
            return "a fairy of level " + witch.SkillManager.GetSkillLevel(SkillNames.FairyMagic) + " casts the good luck charm 20 times: " + failed + " failed";
        }

        static string MmfHoliday(out bool? bad)
        {
            Season season = SeasonsManager.CurrentSeason;
            object settings = MmfType("NRaasTempest", "NRaas.Tempest").GetProperty("Settings", kMmf).GetValue(null, null);
            object days = settings.GetType().GetMethod("GetHolidays", kMmf).Invoke(settings, new object[] { season });
            object day = null;
            foreach (object x in (IEnumerable)days.GetType().GetProperty("Days").GetValue(days, null)) day = day ?? x;
            if (day == null) throw new McpException("Tempest has no holiday for " + season);
            PropertyInfo at = day.GetType().GetProperty("RelativeDay");
            MethodInfo setUp = MmfType("NRaasTempest", "NRaas.TempestSpace.Helpers.HolidayManagerEx").GetMethod("SetUpHolidayManager", kMmf, null, new Type[] { typeof(bool) }, null);
            object manager = MmfField(typeof(SeasonsManager), "mProgressManager").GetValue(MmfField(typeof(SeasonsManager), "sInstance").GetValue(null));
            FieldInfo end = MmfField(manager.GetType(), "mExpectedEndTime"), start = MmfField(typeof(HolidayManager), "mStartDateTimeOfHoliday");
            object oldDay = at.GetValue(day, null), oldEnd = end.GetValue(manager);
            string line = season + " of " + SeasonsManager.GetSeasonLength(season) + " days starts now.";
            bad = false;
            try
            {
                DateAndTime now = SimClock.CurrentTime(), last = SimClock.Add(now, TimeUnit.Days, SeasonsManager.GetSeasonLength(season));
                end.SetValue(manager, last);
                foreach (int n in new int[] { 1, 2, 3, 5 })
                {
                    at.SetValue(day, n, null);
                    setUp.Invoke(null, new object[] { true });
                    DateAndTime s = (DateAndTime)start.GetValue(HolidayManager.Instance);
                    bool comes = s != DateAndTime.Invalid && s <= last;
                    if (n < 3 && !comes) bad = true;
                    if (n >= 3 && !comes) throw new McpException("the holiday on day " + n + " does not come either");
                    line += " Day " + n + ": " + (comes ? "in " + SimClock.ElapsedTime(TimeUnit.Days, now, s).ToString("F2") + " days." : "never.");
                }
            }
            finally
            {
                at.SetValue(day, oldDay, null);
                end.SetValue(manager, oldEnd);
                setUp.Invoke(null, new object[] { true });
            }
            return line;
        }
    }
}
