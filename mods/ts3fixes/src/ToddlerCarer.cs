using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // selfpickupcarrier / botcaregiver (tunings kSelfPickupCarrier / kBotCaregiver, ON by default; docs/4105). Logic fixes in who
    // carries a toddler and who counts as its caregiver, with EA's bot rule applied the same way everywhere.
    //
    // [verified, decompiled GetSelfPickedUp / PickUpChild / CaregiverRoutingMonitor]
    //   selfpickupcarrier: GetSelfPickedUp.Run (a baby or toddler whose interaction needs a carrier) scores every teen-or-older Sim
    //     on the lot (household -10, child-care service -10, Bonehilda -10, minus liking, plus distance) into a
    //     SortedList<int, Sim> with sortedList[score] = sim: candidates with the same integer score overwrite each other, so a
    //     tied (often idle) Sim is dropped. EA's bot rule (PickUpChild.CanPickUpBabyOrToddler: an EP11 bot without the
    //     RoboNannyChip trait may not pick up a child) applies only when the push carried carrier parameters; otherwise an unchipped
    //     bot can be picked as the carrier. Fix: the same scores in a stable list (ties kept, in EA's GetSims order), EA's bot rule
    //     always, then EA's preference (first idle Sim) with one more tier (a Sim not already carrying a child before a busy one),
    //     then EA's first. The rest of Run is EA's (proxy push, carrier interaction, exit reason, commodity updates).
    //   botcaregiver: CountBabiesToddlersAndCaregivers, distance branch (away from home, or an NPC household), adds every
    //     teen-or-older household Sim to the caregiver list; the lot branch skips an EP11 bot without the nanny chip
    //     (TraitChipManager.HasElement(10)). Fix: when the distance branch applies and the household has an unchipped teen-or-older
    //     bot, EA's distance branch runs without those bots (same code otherwise); every other case is EA's method.
    //     A widely used gameplay core mod (simler90's) also counts a carer anywhere on the kid's lot; its own test for that is
    //     asked here when its body is installed. On a body that is neither EA's nor that mod's this half is not installed
    //     (BodyOwner.cs, docs/11900).
    //   Not fixed: installing the nanny chip later has no motive re-add path (TraitChip), report only (docs/4105 section 4).
    // Not a save change, not a teleport, no player order overridden (the carrier push is EA's own), applies to every Sim (docs/1024).
    //
    // Counters: [38250] carrier changed (tie kept or bot skipped), [38251] would (selfpickupcarrier off), [38252] caregiver count
    // without unchipped bots, [38253] would (botcaregiver off), [38254] errors (EA's path ran). Check: ToddlerCarerChecks.cs.
    public static partial class Fixes
    {
        const int kTcrCarrier = 38250, kTcrCarrierWould = 38251, kTcrBot = 38252, kTcrBotWould = 38253, kTcrErrors = 38254;
        const BindingFlags kTcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sTcrParams = typeof(GetSelfPickedUp).GetField("mCarrierInteractionParams", kTcrAll);
        static readonly FieldInfo sTcrHasParams = typeof(GetSelfPickedUp).GetField("mbSetCarrierInstanceParams", kTcrAll);
        static readonly MethodInfo sTcrDistance = typeof(CaregiverRoutingMonitor).GetMethod("ApplyDistanceRules", kTcrAll, null, new Type[] { typeof(Household), typeof(Lot) }, null);
        static readonly MethodInfo sTcrExcluded = typeof(CaregiverRoutingMonitor).GetMethod("IsExcludedFromBabiesToddlersCount", kTcrAll, null, new Type[] { typeof(Sim) }, null);

        static void ApplyToddlerCarer()
        {
            if (ShortcutOn("selfpickupcarrier"))
            {
                if (sTcrParams == null || sTcrHasParams == null) AppliedLog().Add("selfpickupcarrier: GetSelfPickedUp fields not found, not patched");
                else Patch(typeof(GetSelfPickedUp), "Run", Type.EmptyTypes, typeof(TcPickHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("botcaregiver"))
            {
                if (sTcrDistance == null || sTcrExcluded == null) { AppliedLog().Add("botcaregiver: CaregiverRoutingMonitor helpers not found, not patched"); return; }
                Type i = typeof(int).MakeByRefType();
                Type[] args = new Type[] { typeof(Household), typeof(Lot), typeof(Dictionary<Sim, Vector3>), i, i, i, typeof(Sim).MakeByRefType(), typeof(bool) };
                sTcrBody = BodyOwner(typeof(CaregiverRoutingMonitor), "CountBabiesToddlersAndCaregivers", args);
                if (sTcrBody == BodyOf.CoreMod) sTcrModNear = TcModNear();
                if (sTcrBody == BodyOf.Other || (sTcrBody == BodyOf.CoreMod && sTcrModNear == null)) { AppliedLog().Add("botcaregiver: stood down, not a body it knows"); return; }
                Patch(typeof(CaregiverRoutingMonitor), "CountBabiesToddlersAndCaregivers", args,
                    typeof(TcCountHook), "CountHook", "CountOrig");
            }
        }

        // EA's bot rule (PickUpChild.CanPickUpBabyOrToddler; CaregiverRoutingMonitor's lot branch uses the chip id 10).
        internal static bool TcUnchippedBot(Sim s)
        {
            if (s == null || !s.IsEP11Bot) return false;
            if (s.TraitManager != null && s.TraitManager.HasElement(TraitNames.RoboNannyChip)) return false;
            return s.SimDescription == null || s.SimDescription.TraitChipManager == null || !s.SimDescription.TraitChipManager.HasElement(10uL);
        }

        // Pure (also used by the check). Rows in EA's GetSims order. ea = EA's pick (SortedList: a later equal score replaces an
        // earlier one; eligibleEa), fixed = ours (stable, eligible, idle -> not carrying -> first). Returns the row index or -1.
        internal static int TcPick(int[] score, bool[] eligible, bool[] idle, bool[] carrying, bool ea)
        {
            int n = score.Length;
            List<int> order = new List<int>();
            for (int k = 0; k < n; k++)
            {
                if (!eligible[k]) continue;
                int pos = order.Count;
                while (pos > 0 && score[order[pos - 1]] > score[k]) pos--;
                if (ea && pos > 0 && score[order[pos - 1]] == score[k]) { order[pos - 1] = k; continue; }  // sortedList[score] = sim
                order.Insert(pos, k);
            }
            foreach (int k in order) if (idle[k]) return k;
            if (!ea) foreach (int k in order) if (!carrying[k]) return k;
            return order.Count > 0 ? order[0] : -1;
        }

        static void TcRows(Sim toddler, bool hasParams, InteractionInstanceParameters p, List<Sim> sims, out int[] score, out bool[] eligEa, out bool[] eligFix, out bool[] idle, out bool[] carrying)
        {
            foreach (Sim s in toddler.LotCurrent.GetSims()) if (s != null) sims.Add(s);
            int n = sims.Count;
            score = new int[n]; eligEa = new bool[n]; eligFix = new bool[n]; idle = new bool[n]; carrying = new bool[n];
            for (int k = 0; k < n; k++)
            {
                Sim s = sims[k];
                bool ok = s.SimDescription.TeenOrAbove;
                if (ok && hasParams)
                {
                    InteractionInstanceParameters q = new InteractionInstanceParameters(p.InteractionObjectPair, s, p.Priority, p.Autonomous, p.CancellableByPlayer, p.Hit, p.SelectedObjects);
                    ok = PickUpChild.Definition.CanPickUpBabyOrToddlerObjectInteraction(toddler, ref q);
                }
                eligEa[k] = ok;
                eligFix[k] = ok && !TcUnchippedBot(s);
                if (!ok) continue;
                int num = 0;
                if (s.Household == toddler.Household) num -= 10;
                if (s.IsPerformingAnyServiceOfType(ServiceType.ChildCareServices)) num -= 10;
                if (s.SimDescription.IsBonehilda) num -= 10;
                num -= (int)toddler.GetRelationship(s, true).LTR.Liking;
                num += (int)(s.Position - toddler.Position).Length();
                score[k] = num;
                idle[k] = s.CurrentInteraction == null;
                carrying[k] = s.CarryingChildPosture != null;
            }
        }

        // Public for the forced repro: "ea=<name|none>, fixed=<name|none>" for the toddler with no carrier parameters.
        public static string SelfPickupPicks(Sim toddler)
        {
            if (toddler == null || toddler.LotCurrent == null) return "ea=none, fixed=none";
            List<Sim> sims = new List<Sim>();
            int[] score; bool[] eligEa, eligFix, idle, carrying;
            TcRows(toddler, false, default(InteractionInstanceParameters), sims, out score, out eligEa, out eligFix, out idle, out carrying);
            int e = TcPick(score, eligEa, idle, carrying, true), f = TcPick(score, eligFix, idle, carrying, false);
            return "ea=" + (e < 0 ? "none" : sims[e].FullName) + ", fixed=" + (f < 0 ? "none" : sims[f].FullName);
        }

        public class TcPickHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Sim toddler = ii.InstanceActor as Sim;
                int[] c = PatchCounters();
                Sim carrier = null;
                bool hasParams = false;
                InteractionInstanceParameters p = default(InteractionInstanceParameters);
                try
                {
                    if (toddler == null || toddler.LotCurrent == null) return RunOrig();
                    hasParams = (bool)sTcrHasParams.GetValue(ii);
                    p = (InteractionInstanceParameters)sTcrParams.GetValue(ii);
                    List<Sim> sims = new List<Sim>();
                    int[] score; bool[] eligEa, eligFix, idle, carrying;
                    TcRows(toddler, hasParams, p, sims, out score, out eligEa, out eligFix, out idle, out carrying);
                    int e = TcPick(score, eligEa, idle, carrying, true), f = TcPick(score, eligFix, idle, carrying, false);
                    if (e == f) return RunOrig();
                    if (!ShortcutOn("selfpickupcarrier")) { c[kTcrCarrierWould]++; return RunOrig(); }
                    if (f < 0) return false;  // only unchipped bots on the lot: EA's "no carrier" return
                    carrier = sims[f];
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTcrErrors]++; return RunOrig(); }
                c[kTcrCarrier]++;
                return TcPushCarrier(ii, toddler, carrier, hasParams, p);
            }
            public bool RunOrig() { return false; } // receives GetSelfPickedUp.Run's original body
        }

        // EA's tail of GetSelfPickedUp.Run with our carrier.
        static bool TcPushCarrier(InteractionInstance ii, Sim toddler, Sim sim, bool hasParams, InteractionInstanceParameters p)
        {
            InteractionInstance head = toddler.InteractionQueue.GetHeadInteraction();
            if (head == null) return false;
            PostureTransitionProxyInteraction proxy;
            if (!hasParams)
            {
                proxy = PostureTransitionProxyInteraction.Singleton.CreateInstance(toddler, sim, head.GetPriority(), head.Autonomous, head.CancellableByPlayer) as PostureTransitionProxyInteraction;
                proxy.InteractionToPushOnTarget = head;
            }
            else proxy = PostureTransitionProxyInteraction.Singleton.CreateInstance(toddler, sim, p.Priority, p.Autonomous, p.CancellableByPlayer) as PostureTransitionProxyInteraction;
            ChildUtils.SetPosturePrecondition(proxy, CommodityKind.CarryingChild, CommodityKind.IsTarget);
            if (!sim.InteractionQueue.Add(proxy)) return false;
            if (hasParams)
            {
                InteractionInstanceParameters q = new InteractionInstanceParameters(p.InteractionObjectPair, sim, p.Priority, p.Autonomous, p.CancellableByPlayer, p.Hit, p.SelectedObjects);
                InteractionInstance carry = p.InteractionDefinition.CreateInstanceFromParameters(ref q);
                if (carry != null)
                {
                    carry.Hidden = true;
                    carry.MustRun = true;
                    carry.GroupId = proxy.GroupId;
                    if (!sim.InteractionQueue.Add(carry)) return false;
                }
            }
            toddler.AddExitReason(ExitReason.SuspensionRequested);
            ii.DoCommodityUpdates();
            return true;
        }

        // ---- botcaregiver ----
        delegate bool TcNearFn(Sim kid, Sim carer);
        static BodyOf sTcrBody = BodyOf.Other;
        static TcNearFn sTcrModNear;  // the core mod's own "is this carer near enough" test, called, not copied; null on EA's body

        static TcNearFn TcModNear()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("simler90Extras.Other");
                MethodInfo m = t == null ? null : t.GetMethod("CaregiverMonitorLotCheck", kTcrAll, null, new Type[] { typeof(Sim), typeof(Sim) }, null);
                if (m != null) return Bind(typeof(TcNearFn), null, m) as TcNearFn;
            }
            return null;
        }

        internal static bool TcHasUnchippedBot(Household hh)
        {
            foreach (Sim s in hh.Sims) if (s != null && s.SimDescription != null && s.SimDescription.TeenOrAbove && TcUnchippedBot(s)) return true;
            return false;
        }

        static bool TcDistance(Household hh, Lot lot) { return (bool)sTcrDistance.Invoke(null, new object[] { hh, lot }); }

        // EA's distance branch (CaregiverRoutingMonitor.CountBabiesToddlersAndCaregivers) with unchipped teen-or-older bots left out
        // of the caregiver list; the bonehilda coffins EA counts first are overwritten by this branch in EA too.
        static void TcDistanceCount(Household household, Lot lot, Dictionary<Sim, Vector3> lastOnLotPositions, out int babyToddlerCount, out int caregiverCount, out int routingCaregiverCount, out Sim arbitraryBabyOrToddler)
        {
            babyToddlerCount = 0; caregiverCount = 0; routingCaregiverCount = 0; arbitraryBabyOrToddler = null;
            List<Sim> kids = new List<Sim>(), carers = new List<Sim>();
            foreach (Sim s in household.Sims)
            {
                if (s.SimDescription.ToddlerOrBelow && s.LotCurrent == lot)
                {
                    bool excluded = (bool)sTcrExcluded.Invoke(null, new object[] { s });
                    if (!excluded && !TcDistance(household, household.LotHome) && CaregiverRoutingMonitor.EnoughCaregiversRemain(household, household.LotHome, true))
                    {
                        foreach (InteractionInstance interaction in s.InteractionQueue.InteractionList)
                        {
                            excluded = interaction.GetTargetLot() == s.LotHome;
                            if (excluded || !s.HasExitReason(ExitReason.Default) || !interaction.MustRun) break;
                        }
                    }
                    if (!excluded) kids.Add(s);
                }
                else if (s.SimDescription.TeenOrAbove && !TcUnchippedBot(s)) carers.Add(s);
            }
            babyToddlerCount = kids.Count;
            foreach (Sim kid in kids)
            {
                bool near = false;
                foreach (Sim carer in carers)
                {
                    InteractionInstance cur = carer.InteractionQueue.RunningInteraction ?? carer.InteractionQueue.GetHeadInteraction();
                    if (cur != null && cur.InteractionDefinition is IInteractionProhibitsChildCare) continue;
                    Sim holder = kid.Posture.Container as Sim;
                    Vector3 v = carer.Position;
                    if (cur != null) v = cur.GetTargetPosition();
                    if (holder == carer || (sTcrModNear != null && sTcrModNear(kid, carer)) || (kid.Position - v).LengthSqr() < CaregiverRoutingMonitor.kMaxRadius * CaregiverRoutingMonitor.kMaxRadius)
                    {
                        near = true;
                        if (lastOnLotPositions != null) lastOnLotPositions[carer] = v;
                    }
                }
                if (!near) arbitraryBabyOrToddler = kid;
            }
            if (arbitraryBabyOrToddler == null) { routingCaregiverCount = babyToddlerCount; caregiverCount = babyToddlerCount * 2; }
            else caregiverCount = 0;
        }

        public class TcCountHook
        {
            public static void CountHook(Household household, Lot lot, Dictionary<Sim, Vector3> lastOnLotPositions, out int babyToddlerCount, out int caregiverCount, out int routingCaregiverCount, out Sim arbitraryBabyOrToddler, bool countServicesAsCaregiversEvenWithoutToddlers)
            {
                int[] c = PatchCounters();
                bool ours = false;
                try { ours = household != null && lot != null && TcHasUnchippedBot(household) && TcDistance(household, lot); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTcrErrors]++; }
                if (ours && !ShortcutOn("botcaregiver")) { c[kTcrBotWould]++; ours = false; }
                if (ours)
                {
                    try
                    {
                        TcDistanceCount(household, lot, lastOnLotPositions, out babyToddlerCount, out caregiverCount, out routingCaregiverCount, out arbitraryBabyOrToddler);
                        c[kTcrBot]++;
                        return;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kTcrErrors]++; }
                }
                CountOrig(household, lot, lastOnLotPositions, out babyToddlerCount, out caregiverCount, out routingCaregiverCount, out arbitraryBabyOrToddler, countServicesAsCaregiversEvenWithoutToddlers);
            }
            public static void CountOrig(Household household, Lot lot, Dictionary<Sim, Vector3> lastOnLotPositions, out int babyToddlerCount, out int caregiverCount, out int routingCaregiverCount, out Sim arbitraryBabyOrToddler, bool countServicesAsCaregiversEvenWithoutToddlers)
            { babyToddlerCount = 0; caregiverCount = 0; routingCaregiverCount = 0; arbitraryBabyOrToddler = null; } // receives the 8-argument CountBabiesToddlersAndCaregivers' original body
        }
    }
}
