using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // Household rule (CLAUDE.md "Household Sims stay untouched", docs/249): every skip, teleport, cap, throttle, deadline,
    // fake or relaxed path needs a household AND selected-Sim exemption, and a Sim of unknown scope counts as household.
    // These two checks are that exemption; call them instead of writing IsSelectable / Household.ActiveHousehold by hand.
    //
    //   IsPlayerSim(s) true = exempt: null, destroyed, no SimDescription, no household, no selected Sim (so no active
    //   household: every Sim's scope is unknown), the selected Sim, any Sim of the active household (IsNeverSelectable
    //   members too), any selectable Sim, or any exception while asking.
    //   IsNpcSim(s) = !IsPlayerSim(s): a live Sim of a known other household; only those may be acted on.
    //
    // Game facts [verified, decompiled Sim.cs / Household.cs]: Household.ActiveHousehold = PlumbBob.SelectedActor?.Household;
    // Sim.Household = SimDescription?.Household; Sim.IsSelectable = selected Sim exists, same household, has a description and
    // is not IsNeverSelectable; Sim.IsInActiveHousehold compares households only, so with no selected Sim it is false for all.
    // Hand-written checks such as `s.Household == Household.ActiveHousehold` therefore treat household-less Sims (or every
    // Sim while no Sim is selected) as NPCs; these helpers do not.
    //
    // Deliberate exceptions keep their own code and call these for the Sim part: a gone Sim's description without a
    // household (DeadSimHolders.GoneOwnerHh), dead descriptions without a household (SaveCleanupSpread.OutsideActive).
    // Plain sim-thread getters only (no allocation), safe on hot paths.
    public static partial class Fixes
    {
        public static bool IsPlayerSim(Sim s)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed) return true;
                SimDescription d = s.SimDescription;
                return PlayerScopeCore.PlayerSim(false, d == null, s == PlumbBob.SelectedActor, d != null && IsPlayerDesc(d), d != null && s.IsSelectable);
            }
            catch (Exception) { return true; }
        }

        public static bool IsNpcSim(Sim s) { return !IsPlayerSim(s); }

        // docs/271 [Experimental] HouseholdToo (ts3native.ini, default 0, asked once a session through GetOption2 q 14 as replanlog's
        // q 10; an older ts3native answers false). HouseholdExempt is the shared predicate for the sites where the visible result stays
        // realistic with the flag on (docs/271 rows marked yes: worker answers, exact go-live); true = keep the exemption (vanilla).
        // Teleports, fakes, skips, cuts, resets and save cleanups keep IsPlayerSim and never change. Flag on: a live household,
        // selected or unknown-scope Sim is let through (counter 1057); null, destroyed or description-less Sims stay exempt.
        // New features whose household result stays realistic use this, not IsPlayerSim. Sim thread only (the first ask).
        static int sHhToo = -1;
        public static bool HouseholdTooOn()
        {
            if (sHhToo < 0) { try { sHhToo = HcWould(sYieldProbe, 14) ? 1 : 0; } catch (Exception) { sHhToo = 0; } }
            return sHhToo == 1;
        }

        // docs/399 sec. 10.2 O1-b: an NPC acting for a household plan counts as household for cuts (refusals): its interaction is
        // linked to a household-scope Sim's (a social, a date step), or it shares a situation with one (visit, party guest or host,
        // date, group / follower: every Sim field or Sim collection of each of its situations is read). Any exception = true
        // (unknown scope counts as household). Never lifted by HouseholdToo (a cut). Pure model: FrozenPageOutCore.Linked.
        public static bool HhLinkedNpc(Sim npc, Sims3.Gameplay.Interactions.InteractionInstance ii)
        {
            try
            {
                Sims3.Gameplay.Interactions.InteractionInstance li = ii == null ? null : ii.LinkedInteractionInstance;
                bool linked = li != null && li.InstanceActor != null && li.InstanceActor != npc && IsPlayerSim(li.InstanceActor);
                bool sit = false;
                if (!linked && npc != null && npc.Autonomy != null && npc.Autonomy.SituationComponent != null && npc.Autonomy.SituationComponent.Situations != null)
                    foreach (Sims3.Gameplay.Autonomy.Situation s in npc.Autonomy.SituationComponent.Situations) if (s != null && HhInSituation(s, npc)) { sit = true; break; }
                return FrozenPageOutCore.Linked(linked, sit, false);
            }
            catch (Exception) { return FrozenPageOutCore.Linked(false, false, true); }
        }

        static readonly System.Collections.Generic.Dictionary<Type, System.Reflection.FieldInfo[]> sHlFields = new System.Collections.Generic.Dictionary<Type, System.Reflection.FieldInfo[]>();
        const int kHlCollMax = 64;   // shortcut: a longer Sim list is read only up to here; parties and groups are far smaller

        // a household-scope Sim (other than the NPC) in a Sim field or Sim collection of the situation (Host, Guests, mLeader, mFollowers, ...)
        static bool HhInSituation(object s, Sim npc)
        {
            System.Reflection.FieldInfo[] fs;
            if (!sHlFields.TryGetValue(s.GetType(), out fs))
            {
                System.Collections.Generic.List<System.Reflection.FieldInfo> r = new System.Collections.Generic.List<System.Reflection.FieldInfo>();
                for (Type b = s.GetType(); b != null && b != typeof(object); b = b.BaseType)
                    foreach (System.Reflection.FieldInfo f in b.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                        if (typeof(Sim).IsAssignableFrom(f.FieldType) || (typeof(System.Collections.IEnumerable).IsAssignableFrom(f.FieldType) && f.FieldType.IsGenericType && Array.Exists(f.FieldType.GetGenericArguments(), a => typeof(Sim).IsAssignableFrom(a)))) r.Add(f);
                fs = r.ToArray(); sHlFields[s.GetType()] = fs;
            }
            foreach (System.Reflection.FieldInfo f in fs)
            {
                object v = f.GetValue(s);
                Sim one = v as Sim;
                if (one != null) { if (one != npc && IsPlayerSim(one)) return true; continue; }
                System.Collections.IEnumerable e = v as System.Collections.IEnumerable;
                if (e == null) continue;
                int n = 0;
                foreach (object x in e) { if (n++ >= kHlCollMax) break; Sim m = x as Sim; if (m != null && m != npc && IsPlayerSim(m)) return true; }
            }
            return false;
        }

        public static bool HouseholdExempt(Sim s)
        {
            return IsPlayerSim(s) && !HouseholdLift(s);  // HouseholdTooCore.Exempt is its offline model
        }

        // the flag part alone, for a site that already knows the Sim is household scope (UfWhy kHousehold): true = let through, counted
        public static bool HouseholdLift(Sim s)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !HouseholdTooOn()) return false;
            }
            catch (Exception) { return false; }
            PatchCounters()[1057]++;
            return true;
        }

        // The same rule for a SimDescription (a Sim that may not be instantiated): null, no household, no active household,
        // the active household, or a live Sim that is selected or selectable = exempt.
        public static bool IsPlayerDesc(SimDescription d)
        {
            try { return PlayerDescRead(d); }
            catch (Exception) { return true; }
        }
        // the same answer, but a read that throws reaches the caller (the save must know: DsDecide)
        static bool PlayerDescRead(SimDescription d)
        {
            if (d == null) return true;
            Household h = d.Household, act = DsActive();
            Sim c = d.CreatedSim;
            return PlayerScopeCore.PlayerDesc(false, h == null, act == null, h == act, c != null && (c == PlumbBob.SelectedActor || c.IsSelectable));
        }
    }
}
