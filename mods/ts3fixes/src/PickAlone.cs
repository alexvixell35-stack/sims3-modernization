using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // pickalone, pickaloneno (docs/12549, both on by default: EA bug fix). [read in the decompiled orders of PkaTable]
    // These orders want a choice made in the player's window. On his own a Sim gets no window, so he gave up, sometimes after walking up.
    // pickalone: where autonomy turns its choice into an order, one valid entry of EA's own list is picked, then EA's body runs.
    // pickaloneno: where no choice may be made for him, or there is none, the order's own test says no and he does something else.
    // An order of the player is EA's in every respect. The rules are in PickAloneRule.cs.
    // [120535] would, [120536] fixed, [120537] errors of pickalone; [120538] would, [120539] fixed, [120540] errors of pickaloneno
    public static partial class Fixes
    {
        const int kPkaWould = 120535;
        const int kPkaNoWould = 120538;
        delegate List<Sim> PkaArcadeFn(Sim a, CocktailTableArcadeMachine target, out bool hasChairSlots);
        delegate List<Sim> PkaToyFn(Sim a, Lot lot, bool petsOnly, float requiredLtr);
        delegate List<Sim> PkaDartFn(Lot lot, Sim a);
        delegate List<Sim> PkaSculptFn(Sim a, IGameObject target, bool isAutonomous);
        static readonly Dictionary<Type, int> sPkaOrders = new Dictionary<Type, int>();  // definition type > PickAloneRule number; written at load only
        static readonly Type[] sPkaDefs = new Type[PickAloneRule.kLast + 1];
        static PkaArcadeFn sPkaArcade;
        static PkaToyFn sPkaToy;
        static PkaDartFn sPkaDart;
        static PkaSculptFn sPkaSculpt;
        static float sPkaToyLtr;
        static bool sPkaToyLtrRead;

        static Type PkaDef(Type owner, string order)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic;
            Type t = owner.GetNestedType(order, all);
            return t == null ? null : t.GetNestedType("Definition", all);
        }

        static void PkaHook(int order, Type owner, string name)
        {
            Type def = PkaDef(owner, name);
            if (def == null) { AppliedLog().Add("pickalone: not found: " + owner.Name + "." + name + ".Definition"); return; }
            sPkaDefs[order] = def;
            sPkaOrders[def] = order;
            if (ShortcutOn("pickaloneno")) Patch(def, "Test", typeof(PkaTestHook), "Hook" + order, "Orig" + order);
        }

        static MethodInfo PkaList(Type t, string name)
        {
            MethodInfo m = t == null ? null : t.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (m == null) AppliedLog().Add("pickalone: not found: " + name);
            return m;
        }

        // from ApplyTuned
        static void ApplyPickAlone()
        {
            if (!ShortcutOn("pickalone") && !ShortcutOn("pickaloneno")) return;
            PkaHook(PickAloneRule.kArcade, typeof(CocktailTableArcadeMachine), "PlayGameWith");
            PkaHook(PickAloneRule.kCatToy, typeof(CatToyWallDancer), "PlayWith");
            PkaHook(PickAloneRule.kDart, typeof(Dartboard), "PlayWithGroup");
            PkaHook(PickAloneRule.kJuice, typeof(ShowStage), "OrderJuiceForSim");
            PkaHook(PickAloneRule.kSculpt, typeof(SculptingStation), "SculptSim");
            PkaHook(PickAloneRule.kHarvest, typeof(Sim), "FeedHarvestable");
            PkaHook(PickAloneRule.kGate, typeof(BoxStall), "FeedHarvestableAtGateSocial");
            PkaHook(PickAloneRule.kHerb, typeof(ServingContainer), "AddAnHerb");
            PkaHook(PickAloneRule.kBurn, typeof(Fireplace), "BurnHerbInteraction");
            PkaHook(PickAloneRule.kNanite, typeof(HoloDisc), "Feed");
            PkaHook(PickAloneRule.kBug, typeof(Sim), "OfferBug");
            PkaHook(PickAloneRule.kObserve, typeof(BrainEnhancingMachine), "ObservePersonalityProgramming");
            PkaHook(PickAloneRule.kFairyHouse, typeof(FairyHouse), "WooHooInitiator");
            PkaHook(PickAloneRule.kTrain, typeof(HoverTrainStation), "PushWoohooOnTrain");
            PkaHook(PickAloneRule.kWardrobe, typeof(Wardrobe), "PushWoohooInWardrobe");
            if (ShortcutOn("pickalone")) Patch(typeof(InteractionCandidate), "CreateInstance", typeof(PkaCreateHook), "CreateHook", "CreateOrig");
        }

        static bool PkaPlayed(Sim s) { return s.Household != null && s.Household == Household.ActiveHousehold; }

        // Busy: something with more weight than an idea of his own is running or waits next.
        static bool PkaBusy(Sim s)
        {
            if (s.InteractionQueue == null) return true;
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
            return head != null && head.GetPriority().Level > InteractionPriorityLevel.Autonomous;
        }

        // EA's own list for this order. Null or empty: nobody. Reads only (EA's own test calls the same lists, also on the worker).
        static List<Sim> PkaSims(int order, object def, Sim a, IGameObject target)
        {
            switch (order)
            {
                case PickAloneRule.kArcade:
                    if (sPkaArcade == null)
                    {
                        MethodInfo m = PkaList(sPkaDefs[order], "GetCandidateSims");
                        if (m == null) return null;
                        sPkaArcade = (PkaArcadeFn)Bind(typeof(PkaArcadeFn), def, m);
                    }
                    bool chairs;
                    return sPkaArcade(a, target as CocktailTableArcadeMachine, out chairs);
                case PickAloneRule.kCatToy:
                    if (!sPkaToyLtrRead)
                    {
                        FieldInfo f = sPkaDefs[order].DeclaringType.GetField("kMiniumRequiredLtr", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                        MethodInfo m = PkaList(typeof(CatToyWallDancer), "GetValidSims");
                        if (f == null || m == null) return null;
                        sPkaToy = (PkaToyFn)Bind(typeof(PkaToyFn), null, m);
                        sPkaToyLtr = (float)f.GetValue(null);
                        sPkaToyLtrRead = true;
                    }
                    return sPkaToy(a, target.LotCurrent, a.IsHuman, sPkaToyLtr);
                case PickAloneRule.kDart:
                    GroupingSituation group = a.GetSituationOfType<GroupingSituation>();
                    if (group == null || group.Participants == null) return null;  // EA's body reads the group without asking
                    if (!PkaPlayed(a))
                        foreach (Sim p in group.Participants) if (p != null && PkaPlayed(p)) return null;  // EA's body sends the whole group to watch
                    if (sPkaDart == null)
                    {
                        MethodInfo m = PkaList(sPkaDefs[order], "GetValidCandidates");
                        if (m == null) return null;
                        sPkaDart = (PkaDartFn)Bind(typeof(PkaDartFn), null, m);
                    }
                    return sPkaDart(target.LotCurrent, a);
                case PickAloneRule.kJuice:
                    Sim keeper = target as Sim;
                    Proprietor role = keeper == null ? null : keeper.SimDescription.AssignedRole as Proprietor;
                    return role == null ? null : role.GetDefaultSimsForDelivery(true);
                case PickAloneRule.kSculpt:
                    if (sPkaSculpt == null)
                    {
                        MethodInfo m = PkaList(sPkaDefs[order], "GetValidSculptureTargets");
                        if (m == null) return null;
                        sPkaSculpt = (PkaSculptFn)Bind(typeof(PkaSculptFn), def, m);
                    }
                    return sPkaSculpt(a, target, true);
            }
            return null;
        }

        static bool PkaSimOk(Sim a, IGameObject target, Sim s, bool played)
        {
            if (s == null || s == a || s == target || s.HasBeenDestroyed || s.SimDescription == null) return false;
            if (!PickAloneRule.SimOk(played, PkaPlayed(s), s.IsSleeping, PkaBusy(s), s.IsAtWork)) return false;
            OccultImaginaryFriend friend;  // EA's window leaves out imaginary friends who are not real
            return !OccultImaginaryFriend.TryGetOccultFromSim(s, out friend) || friend.IsReal;
        }

        // One Sim of the list, looked for from place start on.
        static Sim PkaOne(List<Sim> sims, int start, Sim a, IGameObject target)
        {
            bool played = PkaPlayed(a);
            for (int i = 0; i < sims.Count; i++)
            {
                Sim s = sims[(start + i) % sims.Count];
                if (PkaSimOk(a, target, s, played)) return s;
            }
            return null;
        }

        // After EA's test has said yes to an idea of his own: may he?
        static bool PkaMay(int order, object def, Sim a, IGameObject target)
        {
            try
            {
                if (a == null || target == null) return true;
                int act = PickAloneRule.Act(order, PkaPlayed(a));
                if (act == PickAloneRule.kLeave) return true;
                if (act == PickAloneRule.kFill)
                {
                    if (!PickAloneRule.PicksSim(order)) return true;  // EA's test has just found an item
                    List<Sim> sims = PkaSims(order, def, a, target);
                    if (sims != null && PkaOne(sims, 0, a, target) != null) return true;
                }
                bool on = ShortcutOn("pickaloneno");
                if (!OnWorker()) PatchCounters()[on ? kPkaNoWould + 1 : kPkaNoWould]++;
                return !on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { if (!OnWorker()) PatchCounters()[kPkaNoWould + 2]++; return true; }  // not sure: as EA
        }

        // The item for a townsperson: the first row of EA's own window for this order.
        static object PkaItem(InteractionDefinition def, ref InteractionInstanceParameters parameters)
        {
            List<ObjectPicker.TabInfo> tabs;
            List<ObjectPicker.HeaderInfo> headers;
            int rows;
            def.PopulatePieMenuPicker(ref parameters, out tabs, out headers, out rows);
            if (tabs == null) return null;
            foreach (ObjectPicker.TabInfo tab in tabs)
            {
                if (tab == null || tab.RowInfo == null) continue;
                foreach (ObjectPicker.RowInfo row in tab.RowInfo) if (row != null && row.Item != null) return row.Item;
            }
            return null;
        }

        static void PkaFill(InteractionInstance made, ref InteractionInstanceParameters parameters)
        {
            try
            {
                if (made == null || !parameters.Autonomous || parameters.InteractionObjectPair == null) return;
                InteractionDefinition def = parameters.InteractionObjectPair.InteractionDefinition;
                int order;
                if (def == null || !sPkaOrders.TryGetValue(def.GetType(), out order)) return;
                if (OnWorker() || (parameters.SelectedObjects != null && parameters.SelectedObjects.Count > 0)) return;
                Sim a = parameters.Actor as Sim;
                IGameObject target = parameters.Target;
                if (a == null || target == null || PickAloneRule.Act(order, PkaPlayed(a)) != PickAloneRule.kFill) return;
                object pick = null;
                if (PickAloneRule.PicksSim(order))
                {
                    List<Sim> sims = PkaSims(order, def, a, target);
                    if (sims != null && sims.Count > 0) pick = PkaOne(sims, RandomUtil.GetInt(sims.Count - 1), a, target);
                }
                else pick = PkaItem(def, ref parameters);
                if (pick == null) return;
                bool on = ShortcutOn("pickalone");
                PatchCounters()[on ? kPkaWould + 1 : kPkaWould]++;
                if (!on) return;
                List<object> picked = new List<object>();
                picked.Add(pick);
                made.SelectedObjects = picked;
            }
            catch (ResetException) { throw; }
            catch (Exception) { if (!OnWorker()) PatchCounters()[kPkaWould + 2]++; }
        }

        public class PkaCreateHook
        {
            public InteractionInstance CreateHook(ref InteractionInstanceParameters parameters)
            {
                InteractionInstance made = CreateOrig(ref parameters);
                PkaFill(made, ref parameters);
                return made;
            }
            public InteractionInstance CreateOrig(ref InteractionInstanceParameters parameters) { return null; } // receives InteractionCandidate.CreateInstance
        }

        // One pair per definition: each keeps its own EA body.
        public class PkaTestHook
        {
            public bool Hook1(Sim a, CocktailTableArcadeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig1(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(1, this, a, target)); }
            public bool Orig1(Sim a, CocktailTableArcadeMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives PlayGameWith.Definition.Test
            public bool Hook2(Sim a, CatToyWallDancer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig2(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(2, this, a, target)); }
            public bool Orig2(Sim a, CatToyWallDancer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives PlayWith.Definition.Test
            public bool Hook3(Sim a, Dartboard target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig3(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(3, this, a, target)); }
            public bool Orig3(Sim a, Dartboard target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives PlayWithGroup.Definition.Test
            public bool Hook4(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig4(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(4, this, a, target)); }
            public bool Orig4(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives OrderJuiceForSim.Definition.Test
            public bool Hook5(Sim a, SculptingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig5(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(5, this, a, target)); }
            public bool Orig5(Sim a, SculptingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives SculptSim.Definition.Test
            public bool Hook6(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig6(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(6, this, a, target)); }
            public bool Orig6(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives FeedHarvestable.Definition.Test
            public bool Hook7(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig7(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(7, this, a, target)); }
            public bool Orig7(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives FeedHarvestableAtGateSocial.Definition.Test
            public bool Hook8(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig8(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(8, this, a, target)); }
            public bool Orig8(Sim a, ServingContainer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives AddAnHerb.Definition.Test
            public bool Hook9(Sim a, Fireplace target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig9(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(9, this, a, target)); }
            public bool Orig9(Sim a, Fireplace target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives BurnHerbInteraction.Definition.Test
            public bool Hook10(Sim a, HoloDisc target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig10(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(10, this, a, target)); }
            public bool Orig10(Sim a, HoloDisc target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives Feed.Definition.Test
            public bool Hook11(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig11(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(11, this, a, target)); }
            public bool Orig11(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives OfferBug.Definition.Test
            public bool Hook12(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig12(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(12, this, a, target)); }
            public bool Orig12(Sim a, BrainEnhancingMachine target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives ObservePersonalityProgramming.Definition.Test
            public bool Hook13(Sim a, FairyHouse target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig13(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(13, this, a, target)); }
            public bool Orig13(Sim a, FairyHouse target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives WooHooInitiator.Definition.Test
            public bool Hook14(Sim a, HoverTrainStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig14(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(14, this, a, target)); }
            public bool Orig14(Sim a, HoverTrainStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives PushWoohooOnTrain.Definition.Test
            public bool Hook15(Sim a, Wardrobe target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return Orig15(a, target, isAutonomous, ref tip) && (!isAutonomous || PkaMay(15, this, a, target)); }
            public bool Orig15(Sim a, Wardrobe target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives PushWoohooInWardrobe.Definition.Test
        }
    }
}
