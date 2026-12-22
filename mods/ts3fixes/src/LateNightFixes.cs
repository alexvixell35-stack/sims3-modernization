using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Going out together and visits (docs/7703). Three switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   withpicker        [66100-66102] "... with" for the subway, hover train, restaurants, visits to rabbit holes and skydiving asks for a list
    //     without animals. One overload drops that wish, so horses, dogs and cats are offered. They are left out.
    //   visithostadult    [66103-66105] a guest is let in, or asked to leave, by the first host on a list. When the parents come home from
    //     work after the toddler was listed, the toddler is first and is given an adult's action. Toddlers now come last.
    //   proprietoroutfit  [66106-66108] a venue's proprietor gets new work clothes only when the type of the venue changes, but the type is
    //     never stored, so the outfit is thrown away and made again at every shift.
    // 66109-66139 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kLnWith = 66100, kLnHost = 66103, kLnRole = 66106;
        const BindingFlags kLnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sLnHosts = typeof(VisitSituation).GetField("mHosts", kLnAll), sLnFriend = typeof(VisitSituation).GetField("mMostFriendlyHost", kLnAll),
            sLnVenue = typeof(Proprietor).GetField("mOutfitVenueType", kLnAll);

        static bool LnAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: where a new last entry of the host list belongs. small = toddler or younger, in list order. -1 = it can stay last.
        internal static int LnPlace(bool[] small)
        {
            int last = small.Length - 1;
            if (last < 1 || small[last]) return -1;
            for (int i = 0; i < last; i++) if (small[i]) return i;
            return -1;
        }

        static Type LnWithTest(Type station)
        {
            Type t = station.GetNestedType("TravelToWith", kLnAll);
            return t == null ? null : t.GetNestedType("Definition", kLnAll);
        }

        static void ApplyLateNightFixes()
        {
            if (ShortcutOn("withpicker"))
            {
                Patch(typeof(Terrain.GoHereWith), "GetValidFollowers", new Type[] { typeof(IActor), typeof(CASAGSAvailabilityFlags), typeof(bool) }, typeof(LnWithHook), "ListHook", "ListOrig");
                Type sub = LnWithTest(typeof(Subway)), hover = LnWithTest(typeof(HoverTrainStation)), tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
                if (sub == null || hover == null) AppliedLog().Add("withpicker: TravelToWith.Definition not found, the menu tests stay EA's");
                else
                {
                    Patch(sub, "Test", new Type[] { typeof(Sim), typeof(Subway), typeof(bool), tip }, typeof(LnSubwayMenuHook), "TestHook", "TestOrig");
                    Patch(hover, "Test", new Type[] { typeof(Sim), typeof(HoverTrainStation), typeof(bool), tip }, typeof(LnHoverMenuHook), "TestHook", "TestOrig");
                }
            }
            if (ShortcutOn("visithostadult"))
            {
                if (sLnHosts == null || sLnFriend == null) AppliedLog().Add("visithostadult: VisitSituation fields not found");
                else Patch(typeof(VisitSituation), "AddHost", new Type[] { typeof(Sim) }, typeof(LnHostHook), "HostHook", "HostOrig");
            }
            if (ShortcutOn("proprietoroutfit"))
            {
                if (sLnVenue == null) AppliedLog().Add("proprietoroutfit: Proprietor.mOutfitVenueType not found");
                else Patch(typeof(Proprietor), "StartRole", Type.EmptyTypes, typeof(LnRoleHook), "StartHook", "StartOrig");
            }
        }

        // ---- withpicker ---- EA's own species test, with the species the caller asked to leave out
        public static class LnWithHook
        {
            public static List<Sim> ListHook(IActor actor, CASAGSAvailabilityFlags disallowedSpecies, bool bAllowToddlersAndBabies)
            {
                List<Sim> all = ListOrig(actor, disallowedSpecies, bAllowToddlersAndBabies);
                if (disallowedSpecies == CASAGSAvailabilityFlags.None) return all;
                Predicate<Sim> unwanted = delegate (Sim s) { return s.SimDescription.HasSameCASAGSFlags(disallowedSpecies); };
                if (all.Exists(unwanted) && LnAct("withpicker", kLnWith)) all.RemoveAll(unwanted);
                return all;
            }
            public static List<Sim> ListOrig(IActor actor, CASAGSAvailabilityFlags disallowedSpecies, bool bAllowToddlersAndBabies) { return null; }
        }

        // The menu entry asks for any follower, the picker for one without animals: no entry when the picker would be empty.
        static bool LnMenu(bool shown, Sim actor, ref GreyedOutTooltipCallback tip)
        {
            if ((!shown && tip == null) || !ShortcutOn("withpicker") || actor.IsInGroupingSituation() || Terrain.GoHereWith.GetValidFollowers(actor, CASAGSAvailabilityFlags.AllAnimalsMask, true).Count > 0) return shown;
            tip = null;
            return false;
        }

        public class LnSubwayMenuHook
        {
            public bool TestHook(Sim actor, Subway target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return LnMenu(TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback), actor, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim actor, Subway target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class LnHoverMenuHook
        {
            public bool TestHook(Sim actor, HoverTrainStation target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return LnMenu(TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback), actor, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim actor, HoverTrainStation target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- visithostadult ---- EA's FindMostFriendlyHost never takes a toddler; the host list now has them last
        public class LnHostHook
        {
            public void HostHook(Sim host)
            {
                HostOrig(host);
                try
                {
                    List<Sim> hosts = (List<Sim>)sLnHosts.GetValue(this);
                    if (hosts.Count < 2 || hosts[hosts.Count - 1] != host) return;
                    bool[] small = new bool[hosts.Count];
                    for (int i = 0; i < small.Length; i++) small[i] = hosts[i].SimDescription.ToddlerOrBelow;
                    int at = LnPlace(small);
                    if (at < 0 || !LnAct("visithostadult", kLnHost)) return;
                    hosts.RemoveAt(hosts.Count - 1);
                    hosts.Insert(at, host);
                    Sim friend = (Sim)sLnFriend.GetValue(this);
                    if (friend != null && friend.SimDescription.ToddlerOrBelow) sLnFriend.SetValue(this, host);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLnHost + 2]++; }
            }
            public void HostOrig(Sim host) { }
        }

        // ---- proprietoroutfit ----
        public class LnRoleHook
        {
            public void StartHook()
            {
                StartOrig();
                try
                {
                    Proprietor p = (Proprietor)(object)this;
                    if (p.RoleGivingObject == null || p.RoleGivingObject.LotCurrent == null) return;
                    object now = p.RoleGivingObject.LotCurrent.GetMetaAutonomyType;
                    if (!now.Equals(sLnVenue.GetValue(p)) && LnAct("proprietoroutfit", kLnRole)) sLnVenue.SetValue(p, now);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLnRole + 2]++; }
            }
            public void StartOrig() { }
        }
    }
}
