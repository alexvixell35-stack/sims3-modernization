using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // towngossipkeep (docs/12544, on by default: EA bug fix). [read in decompiled Notifications, CreateHousehold, Gossip]
    // Family: OnFamilyMovedToTown takes a Sim of the new household for the MovedIn gossip, but its only sender (CreateHousehold)
    // runs before any of them has a body, so there never is one. The gossip needs the description only.
    // Death: OnSimDied leaves at once for nine kinds of human death it does not list, before its general Death gossip.
    // Fix: EA's handler runs first; then the gossip it left out goes on EA's list through EA's AddGossip.
    // [120512-120513] family would / fixed, [120514-120515] death would / fixed, [120516] errors
    public static partial class Fixes
    {
        const int kTgkWould = 120512;
        static readonly Type sTgkReports = typeof(News).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");

        // from ApplyTuned
        static void ApplyTownGossipKeep()
        {
            if (!ShortcutOn("towngossipkeep")) return;
            if (sTgkReports == null) { AppliedLog().Add("towngossipkeep: not found: Notifications"); return; }
            Patch(sTgkReports, "OnFamilyMovedToTown", new Type[] { typeof(Event) }, typeof(TgkFamilyHook), "FamilyHook", "FamilyOrig");
            Patch(sTgkReports, "OnSimDied", new Type[] { typeof(Event) }, typeof(TgkDeathHook), "DeathHook", "DeathOrig");
        }

        // Pure: a human death that EA's handler leaves out
        internal static bool TgkSilent(SimDescription.DeathType t, bool human)
        {
            if (!human) return false;
            switch (t)
            {
                case SimDescription.DeathType.Freeze: case SimDescription.DeathType.Thirst: case SimDescription.DeathType.MummyCurse:
                case SimDescription.DeathType.BluntForceTrauma: case SimDescription.DeathType.HumanStatue: case SimDescription.DeathType.WateryGrave:
                case SimDescription.DeathType.Jetpack: case SimDescription.DeathType.Causality: case SimDescription.DeathType.Robot:
                    return true;
            }
            return false;
        }

        // Whom the town talks about. EA's list holds humans only; the teen limit is the one of EA's other gossip picks. null = as EA.
        static SimDescription TgkNewcomer(Event e)
        {
            HouseholdUpdateEvent u = e as HouseholdUpdateEvent;
            if (u == null || u.Household == null || u.Household.Sims.Count > 0) return null;  // with a body there EA makes the gossip itself
            List<SimDescription> l = new List<SimDescription>();
            foreach (SimDescription d in u.Household.SimDescriptions) if (d != null && d.IsHuman && d.TeenOrAbove && d.IsValidDescription) l.Add(d);
            return l.Count == 0 ? null : RandomUtil.GetRandomObjectFromList(l);
        }

        static SimDescription TgkDead(Event e)
        {
            SimDescriptionEvent u = e as SimDescriptionEvent;
            SimDescription d = u == null ? null : u.SimDescription;
            return d != null && d.IsDead && TgkSilent(d.DeathStyle, d.IsHuman) ? d : null;
        }

        static SimDescription TgkPick(Event e, bool family)
        {
            try { return family ? TgkNewcomer(e) : TgkDead(e); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTgkWould + 4]++; return null; }
        }

        static void TgkTell(SimDescription d, bool family)
        {
            if (d == null) return;
            int slot = family ? kTgkWould : kTgkWould + 2;
            if (!ShortcutOn("towngossipkeep")) { PatchCounters()[slot]++; return; }
            try
            {
                Gossip.AddGossip(family ? GossipType.MovedIn : GossipType.Death, d);
                PatchCounters()[slot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTgkWould + 4]++; }
        }

        public class TgkFamilyHook
        {
            public ListenerAction FamilyHook(Event e)
            {
                SimDescription d = TgkPick(e, true);  // before EA's handler: it asks for bodies at this moment
                ListenerAction r = FamilyOrig(e);
                TgkTell(d, true);
                return r;
            }
            public ListenerAction FamilyOrig(Event e) { return ListenerAction.Keep; } // receives Notifications.OnFamilyMovedToTown
        }

        public class TgkDeathHook
        {
            public ListenerAction DeathHook(Event e)
            {
                ListenerAction r = DeathOrig(e);
                TgkTell(TgkPick(e, false), false);
                return r;
            }
            public ListenerAction DeathOrig(Event e) { return ListenerAction.Keep; } // receives Notifications.OnSimDied
        }
    }
}
