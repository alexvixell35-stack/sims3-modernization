using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firstmemories, foalmemory, littermother (docs/12704), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // Before the game writes a memory it asks the question of the wish with the same number: "can this still be wished for?". For a few memories that answer is always
    // no at the moment of the event, because what is remembered has just become true. EA has a flag per memory that leaves the question out
    // (LifeEventIgnoreCheckFunction) and uses it on 59 memories, but not on these. Here the flag is set for the length of the one call that decides about the page, so
    // the tables stay as loaded, a table that is built again is right too, and a row that a mod has changed is left alone.
    // firstmemories: first WooHoo ever, she is pregnant by him, a trip of five days or more, all recipes learned.
    //   The trip: EA writes a page hidden and shows it from a queue, one page per simulator step. The household is copied for the trip home about two steps after the
    //   event, and a page that is still hidden in the copy stays hidden for good. So this page gets its visible mark at once; picture, notice and the count of pages
    //   still come from EA's queue if there is time for it, and at home EA counts the visible pages anew.
    // foalmemory: the family's mare had a foal; a rider's first jump. The wish is for horses only, the memory is written for the people.
    // littermother: the event of a birth is sent for both parents, and the family's page "just gave birth" came for the father too.
    public static partial class Fixes
    {
        const int kFms = 123120;  // pages not written (off) / written (on) / errors / held back (a second page for one trip, or all recipes known before)
        const int kFoa = 123130;  // pages not written (off) / written (on) / errors / held back (the father, a mare of another household)
        const int kLit = 123140;  // wrong pages about the father (off) / left out (on) / errors
        const uint kFmdpdWooHoo = 3969503335, kFmdpdPregnant = 3180334476, kFmdpdRecipes = 2323819027, kFmdpdTrip = 3096066470,
            kFmdpdLitter = 191068924, kFmdpdFoal = 191068925, kFmdpdJump = 191068966, kFmdpdTrain = 191068967;

        static readonly Type sFmdpdData = typeof(LifeEventManager).GetNestedType("LifeEventData", BindingFlags.Public | BindingFlags.NonPublic),
            sFmdpdNode = typeof(LifeEventManager).GetNestedType("LifeEventActiveNode", BindingFlags.Public | BindingFlags.NonPublic),
            sFmdpdPage = typeof(LifeEventManager).GetNestedType("LifeEvent", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sFmdpdId = sFmdpdData == null ? null : sFmdpdData.GetField("mId", kInstAll), sFmdpdIgnore = sFmdpdData == null ? null : sFmdpdData.GetField("mIgnoreCheckFunction", kInstAll),
            sFmdpdStamp = sFmdpdPage == null ? null : sFmdpdPage.GetField("mTimestamp", kInstAll), sFmdpdVisible = sFmdpdPage == null ? null : sFmdpdPage.GetField("mIsVisible", kInstAll), sFmdpdPages = typeof(LifeEventManager).GetField("mLifeEvents", kInstAll),
            sFmdpdMaven = typeof(Cooking).GetField("kRecipesLearnedForMenuMaven", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyFirstMemories()
        {
            if (sFmdpdNode == null || sFmdpdId == null || sFmdpdIgnore == null || sFmdpdStamp == null || sFmdpdVisible == null || sFmdpdPages == null || sFmdpdMaven == null)
            {
                AppliedLog().Add("firstmemories, foalmemory, littermother: not found: a member of LifeEventManager or Cooking");
                return;
            }
            Patch(typeof(LifeEventManager), "ShouldAddLifeEvent", new Type[] { sFmdpdData, sFmdpdNode, typeof(Event) }, typeof(FmdpdHook), "AddHook", "AddOrig");
            Patch(typeof(LifeEventManager), "AddLifeEventToQueue", new Type[] { sFmdpdPages.FieldType.GetGenericArguments()[1], sFmdpdData, typeof(ActiveNodeBase.NodeSubject), typeof(Event) },
                typeof(FmdpdQueueHook), "QueueHook", "QueueOrig");
        }

        // The events of the eight memories, all rare: everything else goes straight to EA's body.
        internal static bool FmdpdEvent(EventTypeId id)
        {
            return id == EventTypeId.kHadFirstWoohoo || id == EventTypeId.kFoundOutThatSimIsPregnant || id == EventTypeId.kLearnedRecipe || id == EventTypeId.kReturnedFromVacation
                || id == EventTypeId.kPetHadOffspring || id == EventTypeId.kJumpedObject;
        }

        static int FmdpdSlot(uint id)
        {
            if (id == kFmdpdWooHoo || id == kFmdpdPregnant || id == kFmdpdRecipes || id == kFmdpdTrip) return kFms;
            return id == kFmdpdFoal || id == kFmdpdJump || id == kFmdpdTrain ? kFoa : id == kFmdpdLitter ? kLit : 0;
        }

        static bool FmdpdByFather(Event e)
        {
            PregnancyEvent birth = e as PregnancyEvent;
            Sim a = e.Actor as Sim;
            if (birth == null || a == null) return false;
            Sim mother = birth.Pregnancy == null ? null : birth.Pregnancy.Mom;
            return mother != null ? mother != a : a.SimDescription.IsMale;
        }

        // EA's own question about the household is skipped as soon as the page has a subject, so a neighbour's mare would count too.
        static bool FmdpdOurs(Event e, ActiveDreamNode node)
        {
            Sim a = e.Actor as Sim;
            return a != null && node.Owner != null && a.Household != null && a.Household == node.Owner.Household;
        }

        // A page of the same row younger than half a day: a lone traveller who goes home by his own order gets the event twice within minutes.
        static bool FmdpdJustHad(LifeEventManager m, uint id)
        {
            IDictionary all = sFmdpdPages.GetValue(m) as IDictionary;
            IEnumerable pages = all == null || !all.Contains(id) ? null : all[id] as IEnumerable;
            if (pages != null) foreach (object p in pages) if (SimClock.ElapsedTime(TimeUnit.Hours, (DateAndTime)sFmdpdStamp.GetValue(p)) < 12f) return true;
            return false;
        }

        // Learned this very moment, not long ago: the event comes with every new recipe, also long after the last one that was missing.
        // Asked of the game's own test with and without the new recipe: menumaven (docs/501) wants every recipe of this install there, not EA's 28.
        static bool FmdpdLastRecipe(Sim s, LearnRecipeEvent e)
        {
            Cooking k = s == null || s.SkillManager == null ? null : s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            if (k == null || k.KnownRecipes == null || e == null || e.Recipe == null || !k.IsMenuMaven()) return false;
            int at = k.KnownRecipes.LastIndexOf(e.Recipe.Key);
            if (at < 0) return false;
            k.KnownRecipes.RemoveAt(at);
            try { return !k.IsMenuMaven(); }
            finally { k.KnownRecipes.Insert(at, e.Recipe.Key); }
        }

        // EA said no. Would it be yes without the wish's question, and is the page right? The science lab sends the event of a birth
        // also for a horse that was cloned, as a plain Event: no foal page then.
        static bool FmdpdMissed(LifeEventManager m, object data, ActiveDreamNode node, Event e, uint id, int slot)
        {
            if (node == null || (bool)sFmdpdIgnore.GetValue(data) || !DreamsAndPromisesManager.RunFeedbackFunction(node, e, true)) return false;
            bool hold = id == kFmdpdFoal ? !(e is PregnancyEvent) || FmdpdByFather(e) || !FmdpdOurs(e, node) : id == kFmdpdTrip ? FmdpdJustHad(m, id) : id == kFmdpdRecipes && !FmdpdLastRecipe(e.Actor as Sim, e as LearnRecipeEvent);
            if (hold) PatchCounters()[slot + 3]++;
            return !hold;
        }

        public class FmdpdHook
        {
            public bool AddHook(object data, object node, Event e)
            {
                bool yes = AddOrig(data, node, e);
                if (e == null || !FmdpdEvent(e.Id)) return yes;
                int slot = 0;
                try
                {
                    uint id = (uint)sFmdpdId.GetValue(data);
                    slot = FmdpdSlot(id);
                    if (slot == 0) return yes;
                    int[] c = PatchCounters();
                    if (slot == kLit)
                    {
                        if (!yes || !FmdpdByFather(e)) return yes;
                        bool mother = ShortcutOn("littermother");
                        c[mother ? kLit + 1 : kLit]++;
                        return !mother;
                    }
                    if (yes || !FmdpdMissed((LifeEventManager)(object)this, data, node as ActiveDreamNode, e, id, slot)) return yes;
                    if (!(slot == kFms ? ShortcutOn("firstmemories") : ShortcutOn("foalmemory"))) { c[slot]++; return false; }
                    sFmdpdIgnore.SetValue(data, true);
                    try { yes = AddOrig(data, node, e); }
                    finally { sFmdpdIgnore.SetValue(data, false); }
                    if (yes) c[slot + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(slot == 0 ? kFms : slot) + 2]++; }
                return yes;
            }
            public bool AddOrig(object data, object node, Event e) { return false; } // receives LifeEventManager.ShouldAddLifeEvent
        }

        public class FmdpdQueueHook
        {
            public void QueueHook(object pages, object data, ActiveNodeBase.NodeSubject subject, Event e)
            {
                QueueOrig(pages, data, subject, e);
                if (e == null || e.Id != EventTypeId.kReturnedFromVacation) return;
                try
                {
                    IList l = pages as IList;
                    if (l == null || l.Count == 0 || (uint)sFmdpdId.GetValue(data) != kFmdpdTrip || !ShortcutOn("firstmemories")) return;
                    if (!((LifeEventManager)(object)this).HasReachedMaximumLimit()) sFmdpdVisible.SetValue(l[l.Count - 1], true);  // EA's limit of pages stays
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFms + 2]++; }
            }
            public void QueueOrig(object pages, object data, ActiveNodeBase.NodeSubject subject, Event e) { } // receives LifeEventManager.AddLifeEventToQueue
        }
    }
}
