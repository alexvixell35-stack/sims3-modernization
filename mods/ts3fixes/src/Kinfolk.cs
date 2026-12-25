using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // relrelatives (EA bug fix), kinnews (goes beyond EA): tunings kRelRelatives, kKinNews, both ON by default; docs/12399.
    //
    // relrelatives [verified, decompiled HudModel.UIRelationship]: the relationship panel's family button shows entries with
    // kRelative, and EA sets that only for members of the own household. The same entry already holds EA's family word
    // ("Daughter", "Cousin", "Mother-in-law"). Fix: an entry with such a word gets kRelative too. Display only: the list is built
    // new each time and never saved. The hook sits on the getter that builds the list (constructors cannot be swapped).
    //
    // kinnews [verified, decompiled Notifications]: EA phones about an old Sim, a death or a family that leaves town only when a
    // household member is friend, lover, ex or enemy of that Sim (for a family: of one of its Sims). Now blood relatives (EA's own Genealogy.IsBloodRelated) that a member has met count as
    // well: after EA's handler, and only when EA did not call, the same call is placed. HasSignificantRelationship itself stays
    // as it is, because story progression weighs its victims with it.
    //
    // Counters: [119571] relrelatives would (switch off), [119572] entries marked, [119573] errors; [119581] kinnews would,
    // [119582] calls placed, [119583] errors.
    public static partial class Fixes
    {
        const int kRrlWould = 119571, kRrlMarked = 119572, kRrlErrors = 119573;
        const int kKnwWould = 119581, kKnwCalls = 119582, kKnwErrors = 119583;
        const BindingFlags kKnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sRrlType = typeof(HudModel.UIRelationship).GetField("mType", kKnwAll);
        static readonly Type sKnwType = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
        static readonly MethodInfo sKnwSignificant = sKnwType == null ? null : sKnwType.GetMethod("HasSignificantRelationship", kKnwAll, null, new Type[] { typeof(Household), typeof(IMiniSimDescription) }, null);
        static readonly MethodInfo sKnwPlace = sKnwType == null ? null : sKnwType.GetMethod("PlaceNotificationCall", kKnwAll);
        delegate bool KnwSignificantFn(Household house, IMiniSimDescription sim);
        delegate void KnwPlaceFn(Household house, IMiniSimDescription sim, string answerKey, string missedKey);
        static int sRrlSwaps, sKnwSwaps;

        static void ApplyKinfolk()
        {
            if (sRrlType == null) AppliedLog().Add("relrelatives: UIRelationship.mType not found");
            else if (Patch(typeof(HudModel), "get_CurrentRelationships", Type.EmptyTypes, typeof(RrlHook), "ListHook", "ListOrig")) sRrlSwaps++;
            if (sKnwSignificant == null || sKnwPlace == null) { AppliedLog().Add("kinnews: Notifications members not found"); return; }
            if (Patch(sKnwType, "OnSimGettingOld", null, typeof(KnwOldHook), "OldHook", "OldOrig")) sKnwSwaps++;
            if (Patch(sKnwType, "OnSimDied", null, typeof(KnwDiedHook), "DiedHook", "DiedOrig")) sKnwSwaps++;
            if (Patch(sKnwType, "OnMiniSimDied", null, typeof(KnwMiniHook), "MiniHook", "MiniOrig")) sKnwSwaps++;
            if (Patch(sKnwType, "OnFamilyMovedAwayFromTown", null, typeof(KnwAwayHook), "AwayHook", "AwayOrig")) sKnwSwaps++;
        }

        // ---- relrelatives ----

        // Pure: does this entry lack the family mark though EA has a family word for it?
        internal static bool RrlMissing(RelationshipCategory type, string familyWord)
        {
            return (type & RelationshipCategory.kRelative) == 0 && !string.IsNullOrEmpty(familyWord);
        }

        public class RrlHook
        {
            public Dictionary<IMiniSimDescription, IRelationship> ListHook()
            {
                Dictionary<IMiniSimDescription, IRelationship> l = ListOrig();
                int[] c = PatchCounters();
                try
                {
                    bool on = ShortcutOn("relrelatives");
                    foreach (IRelationship r in l.Values)
                    {
                        if (!(r is HudModel.UIRelationship) || !RrlMissing(r.Type, r.FamilialString)) continue;
                        if (!on) { c[kRrlWould]++; continue; }
                        sRrlType.SetValue(r, r.Type | RelationshipCategory.kRelative);
                        c[kRrlMarked]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kRrlErrors]++; }
                return l;
            }
            public Dictionary<IMiniSimDescription, IRelationship> ListOrig() { return null; } // the original
        }

        // ---- kinnews ----

        // Pure: EA's text for a death, or null. EA asks for texts of five more deaths (Transmuted, JellyBeanDeath, Shark, ScubaDrown,
        // MermaidDehydrated) that the game does not ship: no call of ours for those.
        internal static string KnwDeathKey(SimDescription.DeathType death)
        {
            switch (death)
            {
                case SimDescription.DeathType.Burn: return "SimDied:Burn";
                case SimDescription.DeathType.Drown: return "SimDied:Drown";
                case SimDescription.DeathType.Electrocution: return "SimDied:Electrocution";
                case SimDescription.DeathType.OldAge: return "SimDied:OldAge";
                case SimDescription.DeathType.Starve: return "SimDied:Starve";
                case SimDescription.DeathType.Meteor: return "SimDied:Meteor";
                case SimDescription.DeathType.HauntingCurse: return "SimDied:HauntingCurse";
                case SimDescription.DeathType.Ranting: return "SimDied:Ranting";
            }
            return null;
        }

        // Pure: have the two met? EA's own rule already covers friends, lovers, exes and enemies.
        internal static bool KnwMet(LongTermRelationshipTypes ltr) { return ltr != LongTermRelationshipTypes.Undefined && ltr != LongTermRelationshipTypes.Stranger; }

        // A blood relative of a human member of this house, who has met that member and does not live there.
        internal static bool KnwKin(Household house, IMiniSimDescription sim)
        {
            Genealogy his = sim.CASGenealogy as Genealogy;
            if (his == null) return false;
            bool kin = false;
            foreach (SimDescription sd in house.AllSimDescriptions)
            {
                if (sd.SimDescriptionId == sim.SimDescriptionId) return false;
                if (kin || !sd.IsHuman || sd.Genealogy == null) continue;
                IMiniRelationship r = sim.GetMiniRelationship(sd);
                kin = r != null && KnwMet(r.CurrentLTR) && sd.Genealogy.IsBloodRelated(his);
            }
            return kin;
        }

        // After EA's handler: one call for the household, only when EA placed none. sim null = about the whole family subjectHouse, asked
        // Sim by Sim as EA does.
        static void KnwCall(Household subjectHouse, IMiniSimDescription sim, string answerKey, string missedKey)
        {
            int[] c = PatchCounters();
            try
            {
                Household house = Household.ActiveHousehold;
                if (sim == null && (subjectHouse == null || subjectHouse == house) || answerKey == null || house == null || Sim.ActiveActor == null) return;
                List<IMiniSimDescription> about = new List<IMiniSimDescription>();
                if (sim != null) about.Add(sim);
                else foreach (SimDescription sd in subjectHouse.SimDescriptions) about.Add(sd);
                if (!about.Exists(delegate (IMiniSimDescription s) { return KnwKin(house, s); })) return;
                KnwSignificantFn significant = (KnwSignificantFn)Bind(typeof(KnwSignificantFn), null, sKnwSignificant);
                if (about.Exists(delegate (IMiniSimDescription s) { return significant(house, s); })) return;  // EA has called
                if (!ShortcutOn("kinnews")) { c[kKnwWould]++; return; }
                ((KnwPlaceFn)Bind(typeof(KnwPlaceFn), null, sKnwPlace))(subjectHouse, sim, answerKey, missedKey);
                c[kKnwCalls]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kKnwErrors]++; }
        }

        public class KnwOldHook
        {
            public ListenerAction OldHook(Event e)
            {
                ListenerAction a = OldOrig(e);
                MiniSimDescriptionEvent m = e as MiniSimDescriptionEvent;
                if (m != null && m.MiniSimDescription != null) KnwCall(null, m.MiniSimDescription, "SimGettingOld:PhoneCall", "SimGettingOld:TNS");
                return a;
            }
            public ListenerAction OldOrig(Event e) { return ListenerAction.Keep; } // the original
        }

        public class KnwDiedHook
        {
            public ListenerAction DiedHook(Event e)
            {
                ListenerAction a = DiedOrig(e);
                SimDescriptionEvent d = e as SimDescriptionEvent;
                if (d != null && d.SimDescription != null)
                {
                    string key = KnwDeathKey(d.SimDescription.DeathStyle);
                    KnwCall(d.SimDescription.Household, d.SimDescription, key, key);
                }
                return a;
            }
            public ListenerAction DiedOrig(Event e) { return ListenerAction.Keep; } // the original
        }

        public class KnwMiniHook
        {
            public ListenerAction MiniHook(Event e)
            {
                ListenerAction a = MiniOrig(e);
                MiniSimDescriptionEvent m = e as MiniSimDescriptionEvent;
                MiniSimDescription d = m == null ? null : m.MiniSimDescription as MiniSimDescription;
                if (d != null)
                {
                    string key = KnwDeathKey(d.mDeathStyle);
                    KnwCall(null, d, key, key);
                }
                return a;
            }
            public ListenerAction MiniOrig(Event e) { return ListenerAction.Keep; } // the original
        }

        // EmigrateHousehold sends the event before it empties the household.
        public class KnwAwayHook
        {
            public ListenerAction AwayHook(Event e)
            {
                ListenerAction a = AwayOrig(e);
                HouseholdUpdateEvent h = e as HouseholdUpdateEvent;
                if (h != null) KnwCall(h.Household, null, "FamilyMovedAway:PhoneCall", "FamilyMovedAway:TNS");
                return a;
            }
            public ListenerAction AwayOrig(Event e) { return ListenerAction.Keep; } // the original
        }
    }
}
