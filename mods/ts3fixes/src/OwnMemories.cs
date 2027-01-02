using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12754: three memories (pages of the scrapbook) that are in the game's data and never come. All ON by default.
    //
    // hostmemory [verified, decompiled LifeEventManager.ProcessLifeEvent(Event)]: a row with SatisfiableByThirdParty is asked for everybody of the
    //   played family except e.Actor. Right for a page about the actor; wrong for three rows whose page is about the owner: the great birthday party
    //   (HouseParty sends kPartyOver with the host as the actor), 13 perfect fish and all hidden islands (the actor is who did the last step).
    //   Fix: after the game's own round the actor is asked too, through the game's own per-Sim method, for these three rows only.
    // petmemory [verified, SocialWorkerChildAbuseSituation.GrabKidsRegularRouting.Init]: the event "taken by the social worker" is sent for children only
    //   (mKid.IsHuman), though row 191068922 waits for a pet. Fix: the same event for each teen or older human of the family, given to
    //   LifeEventManager alone. Not EventTracker: CelebrityManager listens there and would count it as a disgrace.
    //   By then the pet has left the family (MoveSimDescriptionToNewHousehold). An ordinary one is in the adoption pool; a pregnant one, a ghost without a gravestone, or one
    //   that a later pet pushed out of the full pool is in no household, so the game cannot find it by its number and makes no page. Therefore the
    //   game's own record of the subject gets the pet while it still stands there (OymKnowPet).
    // wishmemory [verified, OccultGenie.PostMakeWishProcessing / LifeEventManager.CreateSubject / ResurrectSimFeedbackFunction]: the wish sends
    //   kResurrectedSim (wisher, revived Sim). CreateSubject makes the page about e.Actor, the judge wants e.TargetObject: never the same Sim. Fix: the
    //   memories get a copy with the revived Sim in both places. So it needs no wishresurrect (docs/2902, events without a target), and that one leaves it alone.
    //
    // lifeeventidfirst and memoryfirst sit on ProcessLifeEvent(Event) too: each calls on to the other, in any order. Every page is made, kept to one and
    // shown by the game's own code. Nothing here may sleep or does.
    //
    // Counters: [125000] events by the Sim himself that were not asked, a page due or not (off) / [125001] pages given (on) / [125002] errors /
    // [125003] asked and no page due; 125000 is so the same as 125001 + 125003;
    // [125010] people not told of a taken pet (off) / [125011] pages given (on) / [125012] errors / [125013] no text for the page /
    // [125014] people told who got no page (on);
    // [125020] wishes without a memory (off) / [125021] events passed on with the revived Sim (on) / [125022] errors.
    public static partial class Fixes
    {
        const int kOymHost = 125000, kOymPet = 125010, kOymWish = 125020;
        const uint kOymBirthday = 405690647u, kOymFish = 3074810660u, kOymIslands = 256311295u, kOymPetTaken = 191068922u, kOymRevived = 861743731u;
        const BindingFlags kOymAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sOymRow = typeof(LifeEventManager).GetNestedType("LifeEventData", kOymAll);
        static readonly PropertyInfo sOymRowId = sOymRow == null ? null : sOymRow.GetProperty("Id", kOymAll), sOymRowThird = sOymRow == null ? null : sOymRow.GetProperty("IsThirdPartyEvent", kOymAll);
        static readonly FieldInfo sOymRows = typeof(LifeEventManager).GetField("sData", kOymAll), sOymOn = typeof(LifeEventManager).GetField("sIsLifeEventManagerEnabled", kOymAll),
            sOymPages = typeof(LifeEventManager).GetField("mLifeEvents", kOymAll),
            sOymKnown = typeof(ActiveNodeBase.NodeSubject).GetField("mMiniSimDescriptionCache", kOymAll),
            sOymKid = typeof(SocialWorkerChildAbuseSituation.GrabKidsRegularRouting).GetField("mKid", kOymAll),
            sOymTaken = typeof(SocialWorkerChildAbuseSituation).GetField("mSimsToCollect", kOymAll);

        static bool sOymHostIn;

        static void ApplyOwnMemories()
        {
            if (sOymRowId == null || sOymRowThird == null || sOymRows == null || sOymOn == null || sOymPages == null) AppliedLog().Add("hostmemory: not found: a member of LifeEventManager");
            else sOymHostIn = Patch(typeof(LifeEventManager), "ProcessLifeEvent", new Type[] { typeof(IActor), sOymRow, typeof(Event) }, typeof(OymOneHook), "OneHook", "OneOrig");
            Patch(typeof(LifeEventManager), "ProcessLifeEvent", new Type[] { typeof(Event) }, typeof(OymAllHook), "AllHook", "AllOrig");
            if (sOymKid == null || sOymTaken == null) AppliedLog().Add("petmemory: not found: GrabKidsRegularRouting.mKid or mSimsToCollect");
            else Patch(typeof(SocialWorkerChildAbuseSituation.GrabKidsRegularRouting), "Init", new Type[] { typeof(SocialWorkerChildAbuseSituation) }, typeof(OymPetHook), "InitHook", "InitOrig");
        }

        // Pure: the row whose owner may be the event's own actor, 0 = none.
        internal static uint OymRowOf(EventTypeId id)
        {
            switch (id)
            {
                case EventTypeId.kPartyOver: return kOymBirthday;
                case EventTypeId.kPutFishInFishbowl: return kOymFish;
                case EventTypeId.kDiscoveredUnchartedIsland: return kOymIslands;
            }
            return 0u;
        }

        static object OymFindRow(EventTypeId id, uint row)
        {
            IDictionary all = sOymRows.GetValue(null) as IDictionary;
            object key = id;
            IList rows = all != null && all.Contains(key) ? all[key] as IList : null;
            if (rows != null) for (int i = 0; i < rows.Count; i++) if ((uint)sOymRowId.GetValue(rows[i], null) == row) return rows[i];
            return null;
        }

        static int OymPageCount(Sim s, uint row)
        {
            IDictionary pages = s.LifeEventManager == null ? null : sOymPages.GetValue(s.LifeEventManager) as IDictionary;
            object key = row;
            ICollection l = pages != null && pages.Contains(key) ? pages[key] as ICollection : null;
            return l == null ? 0 : l.Count;
        }

        // After the game's round: the actor, whom it left out.
        static void OymHost(Event e, uint row)
        {
            int[] c = PatchCounters();
            try
            {
                Sim s = e.Actor as Sim;
                if (!sOymHostIn || s == null || s.SimDescription == null || !s.SimDescription.TeenOrAbove || Household.ActiveHousehold == null || s.Household != Household.ActiveHousehold) return;
                if (!(bool)sOymOn.GetValue(null)) return;
                object data = OymFindRow(e.Id, row);
                if (data == null || !(bool)sOymRowThird.GetValue(data, null)) return;  // not third party: the game has just asked the actor
                if (!ShortcutOn("hostmemory")) { c[kOymHost]++; return; }
                int before = OymPageCount(s, row);
                OymOneHook.OneOrig(s, data, e);
                c[OymPageCount(s, row) > before ? kOymHost + 1 : kOymHost + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kOymHost + 2]++; }
        }

        // The genie's event for the memories: the page is about the revived Sim, and the wisher is asked too.
        static Event OymWish(Event e)
        {
            int[] c = PatchCounters();
            try
            {
                Sim back = e.TargetObject as Sim;
                if (back == null || ReferenceEquals(back, e.Actor) || Household.ActiveHousehold == null) return e;
                if (!ShortcutOn("wishmemory")) { c[kOymWish]++; return e; }
                Event about = new Event(e.Id, back, back);
                c[kOymWish + 1]++;
                return about;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kOymWish + 2]++; return e; }
        }

        static string OymTextKey(uint row, string part) { return string.Format("Gameplay/Memories/{0:x8}:{1}", row, part); }

        // The game keeps one record per subject and remembers its description after the first look. Filled here, because a pet without a household
        // cannot be looked up. This memory of the record is not saved; the name is, by the game, when it makes the page.
        static void OymKnowPet(SimDescription pet)
        {
            if (sOymKnown == null) return;
            ActiveNodeBase.NodeSubject n = ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Pet, pet);
            if (!ReferenceEquals(n, null) && n.SimDescription == null) sOymKnown.SetValue(n, pet);
        }

        // The pet this step is about to take, as Init picks it; null = a child, or nobody.
        static void OymPetGoes(SocialWorkerChildAbuseSituation.GrabKidsRegularRouting step)
        {
            int[] c = PatchCounters();
            try
            {
                SocialWorkerChildAbuseSituation visit = step.Parent;
                if (visit == null) return;
                Sim pet = sOymKid.GetValue(step) as Sim;
                if (pet == null)
                {
                    List<Sim> all = sOymTaken.GetValue(visit) as List<Sim>;
                    if (all != null && all.Count > 0) pet = all[0];
                }
                if (pet == null || pet.HasBeenDestroyed || pet.SimDescription == null || !pet.SimDescription.IsPet) return;
                Household home = visit.Lot == null ? null : visit.Lot.EffectiveHousehold;
                if (home == null) return;
                if (!StringTable.HasLocalizedString(OymTextKey(kOymPetTaken, "Name")) || !StringTable.HasLocalizedString(OymTextKey(kOymPetTaken, "Notification"))) { c[kOymPet + 3]++; return; }
                bool on = ShortcutOn("petmemory");
                if (on) OymKnowPet(pet.SimDescription);
                foreach (Sim s in new List<Sim>(home.Sims))
                {
                    if (s == null || s.SimDescription == null || !s.IsHuman || !s.SimDescription.TeenOrAbove) continue;
                    if (!on) { c[kOymPet]++; continue; }
                    int before = OymPageCount(s, kOymPetTaken);
                    LifeEventManager.SendLifeEvent(new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, s, pet, DisgracefulActionType.ChildTaken));
                    c[OymPageCount(s, kOymPetTaken) > before ? kOymPet + 1 : kOymPet + 4]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kOymPet + 2]++; }
        }

        public static class OymAllHook
        {
            public static void AllHook(Event e)
            {
                if (e == null) { AllOrig(e); return; }
                if (e.Id == EventTypeId.kResurrectedSim) { AllOrig(OymWish(e)); return; }
                AllOrig(e);
                uint row = OymRowOf(e.Id);
                if (row != 0u) OymHost(e, row);
            }
            public static void AllOrig(Event e) { } // receives LifeEventManager.ProcessLifeEvent(Event)
        }

        // Changes nothing: its stub is how the game's private per-Sim method is called with a row, whose type is private.
        public static class OymOneHook
        {
            public static void OneHook(IActor a, object data, Event e) { OneOrig(a, data, e); }
            public static void OneOrig(IActor a, object data, Event e) { } // receives LifeEventManager.ProcessLifeEvent(IActor, LifeEventData, Event)
        }

        public class OymPetHook
        {
            public void InitHook(SocialWorkerChildAbuseSituation parent)
            {
                OymPetGoes((SocialWorkerChildAbuseSituation.GrabKidsRegularRouting)(object)this);
                InitOrig(parent);
            }
            public void InitOrig(SocialWorkerChildAbuseSituation parent) { } // receives GrabKidsRegularRouting.Init
        }
    }
}
