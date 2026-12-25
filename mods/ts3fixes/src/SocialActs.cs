using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.PetObjects;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // What a social makes the Sims do next (docs/10201). Seven switches ON, one OFF. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   sketchbookback   [89030-89032] a "Sketch You" that is broken off gives the sketchbook back
    //   fetchjigroom     [89033-89035] fetch without room leaves no invisible helper object behind
    //   botfavfood       [89036-89038] a Plumbot cooks the favourite food and not something random
    //   practiceskill    [89039-89041] "Practice Your Skills" does not always pick the same skill
    //   daresims         [89042-89044] a dare is about people for whom the dared social can happen
    //   inviteallguests  [89045-89047] "Invite Everyone In" leaves out those "Invite In" and "Ask to Leave" leave out
    //   darerefuse       [89048-89050] refusing to rant about death shows a balloon with a picture
    //   darerant         [89051-89053] OFF: the dare to rant about death leads to EA's rant with a megaphone, which can kill
    public static partial class Fixes
    {
        const int kSacBook = 89030, kSacFetch = 89033, kSacFood = 89036, kSacSkill = 89039, kSacDare = 89042, kSacInvite = 89045, kSacRefuse = 89048, kSacRant = 89051;
        const string kSacRantDare = "Dare To Rant About Death", kSacRantTopic = "RantAboutDeath";

        const BindingFlags kSacAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SacDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SacTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SacDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SacHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sSacRantT = typeof(Megaphone).GetNestedType("RantAbout", kSacAll), sSacRantDef = sSacRantT != null ? sSacRantT.GetNestedType("Definition", kSacAll) : null;
        static readonly FieldInfo sSacAfter = typeof(SocialRuleRHS).GetField("mProceduralEffectAfterUpdate", kSacAll);

        // forced repros: no room for the game of fetch; the helper object made last; the skill asked for first
        public static bool sSacTestFull;
        public static GameObject sSacTestJig;
        public static SkillNames sSacTestFirst;

        static void ApplySocialActs()
        {
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, two = new Type[] { typeof(Sim), typeof(Sim) };
            if (ShortcutOn("sketchbookback")) Patch(typeof(SocialCallback), "SketchBeforeCallback", cb, typeof(SacBookHook), "BeforeHook", "BeforeOrig");
            if (ShortcutOn("fetchjigroom"))
            {
                Patch(typeof(PlayFetchJig), "PlaceJig", two, typeof(SacDogJigHook), "PlaceHook", "PlaceOrig");
                Patch(typeof(WerewolfPlayFetchJig), "PlaceJig", two, typeof(SacWolfJigHook), "PlaceHook", "PlaceOrig");
                Patch(typeof(SocialCallback), "OnPlayFetchAccept", cb, typeof(SacDogHook), "AcceptHook", "AcceptOrig");
                Patch(typeof(SocialCallback), "OnWerewolfPlayFetchAccept", cb, typeof(SacWolfHook), "AcceptHook", "AcceptOrig");
                Patch(typeof(SocialCallback), "OnWerewolfPlayFetchWithWandAccept", cb, typeof(SacWandHook), "AcceptHook", "AcceptOrig");
            }
            if (ShortcutOn("botfavfood"))
            {
                Patch(typeof(SocialCallback), "OnRequestCookMeal", cb, typeof(SacCookHook), "CookHook", "CookOrig");
                Patch(typeof(Sim.PrepareFavoriteMeal), "Run", Type.EmptyTypes, typeof(SacMealHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("practiceskill")) Patch(typeof(SocialCallback), "OnPracticeYourSkillsAccepted", cb, typeof(SacSkillHook), "AcceptHook", "AcceptOrig");
            if (ShortcutOn("daresims")) Patch(typeof(SocialCallback), "GetDareCandidates", new Type[] { typeof(Sim), typeof(Sim), typeof(string) }, typeof(SacDareHook), "WhoHook", "WhoOrig");
            if (ShortcutOn("inviteallguests")) Patch(typeof(SocialCallback), "InviteEveryoneIn", cb, typeof(SacInviteHook), "InHook", "InOrig");
            if (ShortcutOn("darerefuse")) Patch(typeof(SocialCallback), "OnDareInsulting", cb, typeof(SacRefuseHook), "NoHook", "NoOrig");
            if (ShortcutOn("darerant") && SacHave("darerant", sSacRantDef, "Megaphone+RantAbout+Definition") && SacHave("darerant", sSacAfter, "SocialRuleRHS.mProceduralEffectAfterUpdate"))
            {
                // EA's callback is empty and cannot be hooked, so the rule of the social names this one instead
                SocialRuleRHS yes = SocialRuleRHS.Get(kSacRantDare, CommodityTypes.Friendly);
                if (SacHave("darerant", yes, kSacRantDare)) sSacAfter.SetValue(yes, typeof(Fixes).GetMethod("SacRantAccept", BindingFlags.Static | BindingFlags.Public));
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Who may be named in a dare: people. When the dared social can happen with some of them, only those; else all people, as EA lists them.
        internal static List<int> SacWho(bool[] people, bool[] can)
        {
            List<int> all = new List<int>(), fit = new List<int>();
            for (int n = 0; n < people.Length; n++)
            {
                if (!people[n]) continue;
                all.Add(n);
                if (can[n]) fit.Add(n);
            }
            return fit.Count > 0 ? fit : all;
        }

        // Is he passed over when everyone is invited in? A pet is greeted, but not sent in to talk.
        internal static bool SacPassed(bool paparazzi, bool toy, bool daycare) { return paparazzi || toy || daycare; }

        // ---- sketchbookback ----------------------------------------------------------------------------------------------

        public class SacBookHook
        {
            public static void BeforeHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                BeforeOrig(actor, target, interaction, topic, i);
                try
                {
                    SocialInteractionA a = i as SocialInteractionA;
                    if (a == null || a.CleanupCallback != null || a.RunLoopCallback == null || a.PropActor == ObjectGuid.InvalidObjectGuid || !SacTry("sketchbookback", kSacBook)) return;
                    a.CleanupCallback = SocialCallback.SketchNudeCleanupCallback;  // EA's own way to give the book back; the step after the social takes it off again
                    SacDone(a.CleanupCallback != null, kSacBook);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSacBook + 2]++; }
            }
            public static void BeforeOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- fetchjigroom ------------------------------------------------------------------------------------------------

        // The thrower of each fetch that is being set up, and the helper object that found no room.
        static readonly Dictionary<Sim, GameObject> sSacJigs = new Dictionary<Sim, GameObject>();

        static void SacPlaced(object jig, Sim a, bool ok)
        {
            if (a == null || !sSacJigs.ContainsKey(a)) return;
            sSacJigs[a] = ok ? null : (GameObject)jig;
            if (sSacTestFull) sSacTestJig = (GameObject)jig;
        }

        static void SacFetchEnd(Sim a, bool wolf)
        {
            try
            {
                GameObject jig;
                if (a == null || !sSacJigs.TryGetValue(a, out jig)) return;
                sSacJigs.Remove(a);
                if (jig == null || jig.HasBeenDestroyed || !SacTry("fetchjigroom", kSacFetch)) return;
                jig.Destroy();
                // the dog version says so itself, the werewolf ones have the text but say nothing
                if (wolf) a.ShowTNSIfSelectable(Localization.LocalizeString(WerewolfPlayFetchJig.kTNSNotEnoughSpaceKey), StyledNotification.NotificationStyle.kSimTalking, a.ObjectId);
                SacDone(true, kSacFetch);  // HasBeenDestroyed turns true only at the end of the tick
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSacFetch + 2]++; }
        }

        public class SacDogJigHook
        {
            public bool PlaceHook(Sim actorA, Sim actorB)
            {
                bool ok = !(sSacTestFull && sSacJigs.ContainsKey(actorA)) && PlaceOrig(actorA, actorB);
                SacPlaced(this, actorA, ok);
                return ok;
            }
            public bool PlaceOrig(Sim actorA, Sim actorB) { return false; }
        }

        public class SacWolfJigHook
        {
            public bool PlaceHook(Sim actorA, Sim actorB)
            {
                bool ok = !(sSacTestFull && sSacJigs.ContainsKey(actorA)) && PlaceOrig(actorA, actorB);
                SacPlaced(this, actorA, ok);
                return ok;
            }
            public bool PlaceOrig(Sim actorA, Sim actorB) { return false; }
        }

        public class SacDogHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (actor != null) sSacJigs[actor] = null;
                try { AcceptOrig(actor, target, interaction, topic, i); }
                finally { SacFetchEnd(actor, false); }
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SacWolfHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (actor != null) sSacJigs[actor] = null;
                try { AcceptOrig(actor, target, interaction, topic, i); }
                finally { SacFetchEnd(actor, true); }
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SacWandHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (actor != null) sSacJigs[actor] = null;
                try { AcceptOrig(actor, target, interaction, topic, i); }
                finally { SacFetchEnd(actor, true); }
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- botfavfood --------------------------------------------------------------------------------------------------

        static Recipe SacFavourite(Sim eater) { return Sims3.Gameplay.UI.Responder.Instance.CASModel.GetRecipe(eater.SimDescription.FavoriteFood) as Recipe; }

        // Would EA's call miss? It hands over the translated name; the fridge looks for the key among the recipes the cook knows.
        static bool SacMisses(Sim cook, Sim eater)
        {
            Recipe r = eater != null ? SacFavourite(eater) : null;
            if (r == null) return eater != null;  // EA stops with an error
            Cooking k = cook.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            return r.ToString() != r.Key && k != null && k.KnownRecipes.Contains(r.Key);
        }

        // Is he here, awake and able to eat it? With botchefwho (docs/11400) the bot cooks only for such a Sim, so the dish is his too.
        static bool SacEats(Sim cook, Sim s)
        {
            SimDescription d = s.SimDescription;
            return s.InWorld && s.LotCurrent == cook.LotCurrent && s.IsHuman && d.ChildOrAbove && !s.IsSleeping && !d.IsVampire && !d.IsZombie && !d.IsEP11Bot;
        }

        static InteractionInstance SacMeal(Sim cook, string key)
        {
            IFoodPrepObject at = GlobalFunctions.GetClosestObject(new List<IFoodPrepObject>(cook.LotCurrent.GetObjects<IFoodPrepObject>()), cook);
            InteractionInstance i = at != null ? at.CreatePrepareFoodInteraction(cook, key, true, Recipe.MealQuantity.Group, Recipe.MealDestination.SurfaceOnly) : null;
            if (i != null) i.SetPriority(new InteractionPriority(InteractionPriorityLevel.UserDirected));  // EA's
            return i;
        }

        public class SacCookHook
        {
            public static void CookHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool own = false;
                try
                {
                    if (SacMisses(target, actor) && SacTry("botfavfood", kSacFood))
                    {
                        Recipe r = SacFavourite(actor);
                        InteractionInstance meal = SacMeal(target, r != null ? r.Key : null);
                        // the queue refuses a dish this kitchen cannot make (no stove, no grill): then EA's own call, any dish
                        bool taken = meal != null && target.InteractionQueue.Add(meal);
                        own = taken || r == null;  // without a recipe EA's call stops with an error
                        if (taken) SacDone(true, kSacFood);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSacFood + 2]++; }
                if (!own) CookOrig(actor, target, interaction, topic, i);
            }
            public static void CookOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SacMealHook
        {
            // The Plumbot that cooks by itself for a hungry member of the household.
            public bool RunHook()
            {
                try
                {
                    Sim cook = ((InteractionInstance)(object)this).InstanceActor, eater = null;
                    foreach (Sim s in cook.SimDescription.Household.Sims) if (s != cook && s.Motives.IsHungry() && (eater == null || SacEats(cook, s) || !SacEats(cook, eater))) eater = s;  // the one EA takes: the last hungry one, here one who can eat now if there is one
                    if (eater != null && SacMisses(cook, eater) && SacTry("botfavfood", kSacFood))
                    {
                        if (cook.IsEP11Bot && cook.Motives.HasMotive(CommodityKind.ServoBotChef)) cook.Motives.SetMax(CommodityKind.ServoBotChef);
                        Recipe r = SacFavourite(eater);
                        InteractionInstance meal = SacMeal(cook, r != null ? r.Key : null);
                        bool ok = meal != null && cook.InteractionQueue.AddAfterCheckingForDuplicates(meal);
                        if (ok) SacDone(true, kSacFood);
                        if (!ok && meal != null && r != null)  // EA's second try: anything
                        {
                            meal = SacMeal(cook, null);
                            ok = meal != null && cook.InteractionQueue.AddAfterCheckingForDuplicates(meal);
                        }
                        return ok;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSacFood + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- practiceskill -----------------------------------------------------------------------------------------------

        // EA asks the skills in the order they were learned. Here in random order (EA's own shuffle), finished skills last.
        static List<Skill> SacSkills(Sim s)
        {
            List<Skill> open = new List<Skill>(), done = new List<Skill>();
            foreach (Skill k in s.SkillManager.List) if (k.Commodity != CommodityKind.None) (k.ReachedMaxLevel() ? done : open).Add(k);
            RandomUtil.RandomizeListOfObjects(open);
            RandomUtil.RandomizeListOfObjects(done);
            open.AddRange(done);
            return open;
        }

        public class SacSkillHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                List<Skill> skills = null;
                try { skills = SacSkills(target); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSacSkill + 2]++; }
                if (skills == null || skills.Count < 2 || !SacTry("practiceskill", kSacSkill)) { AcceptOrig(actor, target, interaction, topic, i); return; }
                target.SocialComponent.OnRequestAccepted();
                sSacTestFirst = skills[0].Guid;
                foreach (Skill k in skills)
                {
                    InteractionInstance act = target.Autonomy.FindBestActionForCommodity(k.Commodity, AutonomySearchType.Generic);
                    if (act == null) continue;
                    act.SetPriority(new InteractionPriority(InteractionPriorityLevel.UserDirected));  // EA's
                    target.InteractionQueue.Add(act);
                    break;
                }
                SacDone(true, kSacSkill);
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- daresims ----------------------------------------------------------------------------------------------------

        // The social the dared Sim is sent into, as EA's callbacks make it. null: none (a keg stand).
        static InteractionDefinition SacDared(string dare)
        {
            switch (dare)
            {
                case "Dare To Imply Mother Is A Llama": return new SocialInteractionA.Definition("Imply Mother is a Llama", new string[0], null, false);
                case "Dare To Kiss": return new SocialInteractionA.Definition("Heat Of The Moment Kiss", new string[0], null, false);
                case "Dare To Ask For Test Answers": return new SocialInteractionA.Definition("Ask for Test Answers", new string[0], null, false);
                case "Dare To Lets Go On A Date": return new SocialInteractionA.Definition("Lets Go On Date", new string[0], null, false);
                case "Dare To Watch A Gross Video": return new Sim.ShowVideos.ShowVideosDefinition();
            }
            return null;
        }

        static bool SacCan(InteractionDefinition d, Sim dared, Sim other)
        {
            if (d == null) return true;
            if (other == null || other.HasBeenDestroyed) return false;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, other), dared, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            GreyedOutTooltipCallback why = null;
            return InteractionDefinitionUtilities.IsPass(d.Test(ref p, ref why));
        }

        public class SacDareHook
        {
            public static List<PhoneSimPicker.SimPickerInfo> WhoHook(Sim actor, Sim target, string interactionName)
            {
                List<PhoneSimPicker.SimPickerInfo> l = WhoOrig(actor, target, interactionName);
                try
                {
                    if (l == null || l.Count == 0) return l;
                    InteractionDefinition d = SacDared(interactionName);
                    bool[] people = new bool[l.Count], can = new bool[l.Count];
                    for (int n = 0; n < l.Count; n++)
                    {
                        SimDescription s = l[n].SimDescription as SimDescription;
                        people[n] = s != null && s.IsHuman;
                        can[n] = people[n] && SacCan(d, target, s.CreatedSim);
                    }
                    List<int> keep = SacWho(people, can);
                    if (keep.Count == l.Count || !SacTry("daresims", kSacDare)) return l;
                    List<PhoneSimPicker.SimPickerInfo> fit = new List<PhoneSimPicker.SimPickerInfo>();
                    foreach (int n in keep) fit.Add(l[n]);
                    SacDone(fit.Count < l.Count, kSacDare);
                    return fit;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSacDare + 2]++; }
                return l;
            }
            public static List<PhoneSimPicker.SimPickerInfo> WhoOrig(Sim actor, Sim target, string interactionName) { return null; }
        }

        // ---- inviteallguests ---------------------------------------------------------------------------------------------

        static bool SacOut(Sim s)
        {
            OccultImaginaryFriend f;
            return SacPassed(RolePaparazzi.IsSimPaparazzi(s), OccultImaginaryFriend.TryGetOccultFromSim(s, out f) && !f.IsReal, DaycareSituation.GetDaycareSituationForChild(s) != null);
        }

        public class SacInviteHook
        {
            public static void InHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                List<Sim> guests = new List<Sim>();
                bool differs = false;
                try
                {
                    foreach (Sim s in actor.LotHome.GetSims())
                    {
                        if (s.IsAtHome || s.Service != null) continue;  // EA's
                        if (SacOut(s)) { differs = true; continue; }
                        if (!s.IsHuman && !s.IsSelectable) differs = true;
                        guests.Add(s);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { differs = false; PatchCounters()[kSacInvite + 2]++; }
                if (!differs || !SacTry("inviteallguests", kSacInvite)) { InOrig(actor, target, interaction, topic, i); return; }
                int turn = 1;
                foreach (Sim s in guests)
                {
                    VisitSituation.OnInvitedIn(s);
                    if (s.IsSelectable || !s.IsHuman) continue;
                    GoInsideLotAndSocialize go = GoInsideLotAndSocialize.Singleton.CreateInstance(actor, s, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true) as GoInsideLotAndSocialize;
                    go.Delay = turn++;
                    s.InteractionQueue.Add(go);
                }
                actor.InteractionQueue.AddNext(GoInsideLot.Singleton.CreateInstance(actor.LotHome, actor, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), false, true));
                SacDone(true, kSacInvite);
            }
            public static void InOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- darerefuse --------------------------------------------------------------------------------------------------

        public class SacRefuseHook
        {
            public static void NoHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (interaction != kSacRantDare || !SacTry("darerefuse", kSacRefuse)) { NoOrig(actor, target, interaction, topic, i); return; }
                try
                {
                    if (actor.IsActiveSim) StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(actor.IsFemale, "Gameplay/Actors/Sim/Dares:ChattyInsulting", actor), target.ObjectId, StyledNotification.NotificationStyle.kGameMessageNegative));
                    // the picture of this topic is there, EA uses it for the rant itself
                    ThoughtBalloonManager.BalloonData b = ThoughtBalloonManager.GetBalloonData(kSacRantTopic, actor);
                    if (b != null)
                    {
                        b.BalloonType = ThoughtBalloonTypes.kSpeechBalloon;
                        b.mPriority = ThoughtBalloonPriority.High;
                        b.mCoolDown = ThoughtBalloonCooldown.None;
                        actor.ThoughtBalloonManager.ShowBalloon(b);
                    }
                    SacDone(b != null, kSacRefuse);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSacRefuse + 2]++; }
            }
            public static void NoOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- darerant (off by default) -----------------------------------------------------------------------------------

        static Megaphone SacMegaphone(Sim s)
        {
            Megaphone m = s.Inventory != null ? s.Inventory.Find<Megaphone>() : null;
            if (m != null && !m.InUse || s.LotCurrent == null) return m != null && !m.InUse ? m : null;
            List<Megaphone> l = new List<Megaphone>();
            foreach (Megaphone o in s.LotCurrent.GetObjects<Megaphone>()) if (!o.InUse && o.InWorld) l.Add(o);
            return l.Count > 0 ? GlobalFunctions.GetClosestObject(l, s) : null;
        }

        // In place of EA's empty callback. Only when a player gave the order: the rant can kill. EA has no such rant for teens.
        public static void SacRantAccept(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
        {
            try
            {
                if (i == null || i.Autonomous || target == null || target.SimDescription.TeenOrBelow) return;
                Megaphone m = SacMegaphone(target);
                if (m == null || !SacTry("darerant", kSacRant)) return;
                InteractionDefinition d = (InteractionDefinition)Activator.CreateInstance(sSacRantDef, true);
                sSacRantDef.GetField("mRantTopic", kSacAll).SetValue(d, kSacRantTopic);
                SacDone(target.InteractionQueue.AddNext(d.CreateInstance(m, target, target.InheritedPriority(), false, true)), kSacRant);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSacRant + 2]++; }
        }
    }
}
