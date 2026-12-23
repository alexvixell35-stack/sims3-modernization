using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Orders whose shipped tuning gives skill points that a Sim without the skill never gets (docs/12328): EA's update of a skill does
    // nothing for a skill the Sim does not have, and these orders, unlike comparable ones, do not add it (the whiteboard adds it after
    // the updates began). The skill is added right before the order's own update begins. EA's rates, only the pairs in the table below.
    // [verified, decompiled]. Counters are would / fixed / errors, per started update.
    //
    //   skillsport   [117131-117133] ON   Athletic: kick in a door (firefighter), flying disc (both players), collegiate sport, surfing
    //   skillcontest [117134-117136] ON   gardening competition; trivia competition (Charisma, Logic, Writing)
    //   skillcampus  [117137-117139] ON   radio station and presentation (Charisma), the main skill of a whiteboard, group science lever
    //   skillfood    [117140-117142] ON   futuristic bar (Future), ice cream maker (Cooking)
    //   skillopen    [117143-117145] OFF  meditating at the aroma machine (Martial Arts), watching a show (Future): intent open
    //   skillrepair  [117146-117148] ON   repairing the futuristic sleep pod (Handiness, added after the updates began)
    //
    // For every Sim, as EA's comparable orders do (HackySack, FutureFoodSynthesizer, Podium); plumbots need the chip EA asks for.
    // Nothing sleeps here and nothing is stored on the order.
    public static partial class Fixes
    {
        const int kSkstBase = 117131;
        internal static readonly string[] kSkstSwitch = { "skillsport", "skillcontest", "skillcampus", "skillfood", "skillopen", "skillrepair" };

        internal sealed class SkstRow
        {
            public readonly int Group;
            public readonly string Order;
            public readonly SkillNames[] Skills;
            public SkstRow(int group, string order, params SkillNames[] skills) { Group = group; Order = order; Skills = skills; }
        }

        const string kSkstObj = "Sims3.Gameplay.Objects.";
        // class names, not types: most of the orders are private, three are in the store assembly
        internal static readonly SkstRow[] kSkstRows =
        {
            new SkstRow(0, "Sims3.Gameplay.Abstracts.Door+BreakDownDoor", SkillNames.Athletic),
            new SkstRow(0, kSkstObj + "Toys.FlyingDisc+PlayCatchWithFlyingDiscInteraction", SkillNames.Athletic),
            new SkstRow(0, kSkstObj + "Toys.FlyingDisc+PlayCatchWithFlyingDiscPlayer2", SkillNames.Athletic),
            new SkstRow(0, kSkstObj + "RabbitHoles.Stadium+PlayCollegiateSport", SkillNames.Athletic),
            new SkstRow(0, "Sims3.Store.Objects.SurfArea+Surf", SkillNames.Athletic),
            new SkstRow(1, kSkstObj + "RabbitHoles.Arboretum+EnterGardeningCompetition", SkillNames.Gardening),
            new SkstRow(1, kSkstObj + "RabbitHoles.VaultOfAntiquity+EnterTriviaCompetition", SkillNames.Charisma, SkillNames.Logic, SkillNames.Writing),
            new SkstRow(2, kSkstObj + "HobbiesSkills.MobileRadioStation+ReportEvents", SkillNames.Charisma),
            new SkstRow(2, kSkstObj + "HobbiesSkills.MobileRadioStation+RunAdvertisements", SkillNames.Charisma),
            new SkstRow(2, kSkstObj + "HobbiesSkills.MobileRadioStation+ConductInterview", SkillNames.Charisma),
            new SkstRow(2, kSkstObj + "Academic.Whiteboard+GivePresentation", SkillNames.Charisma),
            new SkstRow(2, kSkstObj + "Academic.Whiteboard+SolveEquation", SkillNames.Logic),
            new SkstRow(2, kSkstObj + "Academic.Whiteboard+MakeADiagram", SkillNames.Science),
            new SkstRow(2, kSkstObj + "Academic.Whiteboard+OutlineAnIdea", SkillNames.Writing),
            new SkstRow(2, kSkstObj + "Academic.Whiteboard+CreateConcepts", SkillNames.StreetArt),
            new SkstRow(2, kSkstObj + "Academic.Whiteboard+MakeAGamePlan", SkillNames.Athletic),
            new SkstRow(2, kSkstObj + "HobbiesSkills.Science.LeverOfDoom+ActivateProject", SkillNames.Science),
            new SkstRow(3, kSkstObj + "Appliances.FutureBar+OrderDrinks", SkillNames.Future),
            // the two deep-fried orders list Cooking too, but only push this one and never begin their own updates
            new SkstRow(3, "Sims3.Store.Objects.IceCreamMaker+MakeIceCream", SkillNames.Cooking),
            new SkstRow(4, kSkstObj + "Electronics.Aromainator+Meditate", SkillNames.MartialArts),
            new SkstRow(4, "Sims3.Gameplay.Abstracts.ShowVenue+AttendShow", SkillNames.Future),  // and its subclasses (with a group, with a date)
            new SkstRow(5, "Sims3.Store.Objects.SleepPodFuture+Repair", SkillNames.Handiness),
        };

        static readonly Dictionary<Type, SkstRow> sSkstByType = new Dictionary<Type, SkstRow>();  // null = not in the table; as many entries as order classes

        static void ApplySkillStart()
        {
            // always patched, the switches are read per update
            Patch(typeof(InteractionInstance), "BeginSkillUpdate", new Type[] { typeof(CommodityChange), typeof(float) }, typeof(SkstHook), "BeginHook", "BeginOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal static SkstRow SkstFind(string order)
        {
            foreach (SkstRow r in kSkstRows) if (r.Order == order) return r;
            return null;
        }

        // the order's own class or the nearest base class in the table; runs once per class of order
        internal static SkstRow SkstFindFor(Type order)
        {
            for (Type t = order; t != null && t != typeof(InteractionInstance); t = t.BaseType)
            {
                SkstRow r = SkstFind(t.FullName);
                if (r != null) return r;
            }
            return null;
        }

        internal static bool SkstGives(SkstRow r, SkillNames skill) { return r != null && Array.IndexOf(r.Skills, skill) >= 0; }

        // EA's own rule for robots (InteractionInstance.BeginSkillUpdate): only with the chip that lets them learn
        internal static bool SkstAdds(bool has, bool canLearn, bool robot, bool chip) { return !has && canLearn && (!robot || chip); }

        // the names stand here one by one: the build's list of switches and hooks reads them
        internal static bool SkstOn(int group)
        {
            switch (group)
            {
                case 0: return ShortcutOn("skillsport");
                case 1: return ShortcutOn("skillcontest");
                case 2: return ShortcutOn("skillcampus");
                case 3: return ShortcutOn("skillfood");
                case 4: return ShortcutOn("skillopen");
                default: return ShortcutOn("skillrepair");
            }
        }

        static void SkstBegin(InteractionInstance i, CommodityChange c, float multiplier)
        {
            Type t = i.GetType();
            SkstRow row;
            if (!sSkstByType.TryGetValue(t, out row)) { row = SkstFindFor(t); sSkstByType[t] = row; }
            if (row == null || c == null || c.mActualValue <= 0f || multiplier <= 0f) return;
            SkillNames skill;
            if (!SkillManager.SkillCommodityMap.TryGetValue(c.Commodity, out skill) || !SkstGives(row, skill)) return;
            Sim s = i.InstanceActor;
            if (s == null || s.SkillManager == null || s.SkillManager.HasElement(skill)) return;
            bool robot = s.IsEP11Bot;
            bool chip = robot && s.SimDescription.TraitChipManager != null && s.SimDescription.TraitChipManager.HasElement(7uL);
            if (!SkstAdds(false, SkillManager.SimCanLearnSkill(skill, s.SimDescription), robot, chip)) return;
            int at = kSkstBase + 3 * row.Group;
            if (!SkstOn(row.Group)) { PatchCounters()[at]++; return; }
            s.SkillManager.AddElement(skill);
            PatchCounters()[s.SkillManager.HasElement(skill) ? at + 1 : at + 2]++;
        }

        public class SkstHook
        {
            public void BeginHook(CommodityChange c, float multiplier)
            {
                try { SkstBegin((InteractionInstance)(object)this, c, multiplier); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkstBase + 2]++; }  // an error before the row is known counts for the first switch
                BeginOrig(c, multiplier);
            }
            public void BeginOrig(CommodityChange c, float multiplier) { }
        }
    }
}
