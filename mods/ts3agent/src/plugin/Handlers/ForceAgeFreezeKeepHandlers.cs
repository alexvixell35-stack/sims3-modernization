using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repro for docs/12563. A Sim of the household (not the selected one) gets what the Age Freeze potion gives (trait, aging
    // off) and goes twice through EA's own way back from death: KillSim.Cleanup of a death that was cancelled, and GhostToSim with a
    // grave. The same Sim without the potion is the control. Set-up, calls, reading and clean-up are one command without a yield.
    // The line: "agefreezekeep force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    public static partial class Handlers
    {
        const int kFakWould = 120550;

        static void RegisterForceAgeFreezeKeep() { Dispatcher.Register("agefreezekeep_force", AgeFreezeKeepForce); }

        // One way back; true = he ages afterwards.
        static bool FakBack(Sim s, bool potion, bool ghost)
        {
            SimDescription d = s.SimDescription;
            if (potion) d.TraitManager.AddElement(TraitNames.ForeverYoung); else d.TraitManager.RemoveElement(TraitNames.ForeverYoung);
            d.AgingEnabled = !potion;
            d.SetDeathStyle(SimDescription.DeathType.Drown, false);  // as KillSim.Run; aging goes off
            if (!ghost)
            {
                s.Autonomy.IncrementAutonomyDisabled();  // Cleanup takes it back
                InteractionInstance kill = Urnstone.KillSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false);
                kill.Cleanup();  // CancelDeath is true until the reaper is done
                return d.AgingEnabled;
            }
            Urnstone grave = Urnstone.CreateGrave(d, false, true);
            if (grave == null) throw new McpException("agefreezekeep_force: no grave");
            try
            {
                d.IsGhost = true;
                grave.GhostToSim(s, false, false);
                return d.AgingEnabled;
            }
            finally { grave.Destroy(); }
        }

        static object AgeFreezeKeepForce(Args a)
        {
            RequireLive();
            Household h = Household.ActiveHousehold;
            Sim s = null;
            if (h != null)
                foreach (Sim x in h.Sims)
                {
                    SimDescription t = x == null ? null : x.SimDescription;
                    if (t != null && x != PlumbBob.SelectedActor && x.Autonomy != null && t.IsHuman && t.TeenOrAbove && t.AgingEnabled && t.DeathStyle == SimDescription.DeathType.None && !t.IsGhost
                        && !t.IsEP11Bot && !t.IsGenie && !t.IsImaginaryFriend && !t.IsTimeTraveler && t.TraitManager != null && !t.TraitManager.HasElement(TraitNames.ForeverYoung)) { s = x; break; }
                }
            if (s == null) throw new McpException("agefreezekeep_force: no second human Sim who ages in the household (make_sim first)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFakWould + 2) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            SimDescription d = s.SimDescription;
            bool never = d.IsNeverSelectable, socials = d.ShowSocialsOnSim, contact = d.Contactable, marry = d.Marryable;
            int w = c[kFakWould], f = c[kFakWould + 1], e = c[kFakWould + 2];
            bool saved, revived, savedPlain, revivedPlain;
            try
            {
                saved = FakBack(s, true, false);
                revived = FakBack(s, true, true);
                savedPlain = FakBack(s, false, false);
                revivedPlain = FakBack(s, false, true);
            }
            finally
            {
                d.TraitManager.RemoveElement(TraitNames.ForeverYoung);
                d.IsGhost = false;
                if (d.DeathStyle != SimDescription.DeathType.None) d.SetDeathStyle(SimDescription.DeathType.None, false);
                d.AgingEnabled = true;
                d.IsNeverSelectable = never; d.ShowSocialsOnSim = socials; d.Contactable = contact; d.Marryable = marry;
            }
            w = c[kFakWould] - w; f = c[kFakWould + 1] - f; e = c[kFakWould + 2] - e;
            bool? on = ModOn("agefreezekeep");
            bool plain = savedPlain && revivedPlain && e == 0;
            string verdict = plain && on != true && saved && revived && w > 0 && f == 0 ? "BROKEN" : plain && on == true && !saved && !revived && f > 0 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "agefreezekeep force (switch " + (on == true ? "on" : "off") + "): ages: potion saved=" + saved + " revived=" + revived + ", plain saved=" + savedPlain + " revived=" + revivedPlain
                + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            r["would"] = w; r["fixed"] = f; r["errors"] = e;
            return r;
        }
    }
}
