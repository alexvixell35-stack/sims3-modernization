using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Who a bed belongs to after somebody slept in it (docs/12303), each with its own switch, ON by default. The hooks are always
    // installed and read the switch per call. They wrap whatever body is there: EA's, or simler90's BedMultiPart.ClaimOwnership, which
    // fills in the partner's entry itself (partnerbed then finds nothing to do).
    //   bedtakenover    [116493-116496] a new owner through Sleep: the old owner's Sim.Bed is cleared, as "Set ownership" does;
    //                   116496 = of the fixed, at world load
    //   woohoosleepowner [116497-116499] falling asleep after an autonomous WooHoo changes no ownership when somebody would lose a bed
    //   partnerbed      [116500-116502] the partner who was given the other half has that bed as his own
    public static partial class Fixes
    {
        const int kBtoTaken = 116493, kBtoLoad = 116496, kBtoWooHoo = 116497, kBtoPartner = 116500;
        static bool sBtoWorld;
        // Sim -> group of his autonomous WooHoo; the Sleep EA appends to it has the same group. Ids live for one load only.
        static readonly Dictionary<ulong, ulong> sBtoWooHoo = new Dictionary<ulong, ulong>();

        static void ApplyBedTakeover()
        {
            Type[] claim = new Type[] { typeof(Sim), typeof(BedData) };
            Patch(typeof(BedSingle), "ClaimOwnership", claim, typeof(BtoSingleHook), "ClaimHook", "ClaimOrig");
            Patch(typeof(BedMultiPart), "ClaimOwnership", claim, typeof(BtoMultiHook), "ClaimHook", "ClaimOrig");
            Patch(typeof(SocialCallback), "RunPostWoohoo", new Type[] { typeof(Sim), typeof(Sim), typeof(IBed) }, typeof(BtoWooHooHook), "PostHook", "PostOrig");
            if (!sBtoWorld) { sBtoWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sBtoWooHoo.Clear(); BtoWorldLoad(); }; }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the entry "my bed" lie? It names this bed, and no part of the bed names the Sim.
        internal static bool BtoStale(bool entryIsThisBed, bool ownsPart) { return entryIsThisBed && !ownsPart; }

        // Would this claim take something away: the half from its owner, the Sim's own bed, or the partner's bed?
        internal static bool BtoLoses(bool halfOfAnother, bool hasBed, bool partnerLoses) { return halfOfAnother || hasBed || partnerLoses; }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static bool BtoHasParts(Bed b) { return b != null && !b.HasBeenDestroyed && b.PartComp != null && b.PartComp.PartDataList != null && b.PartComp.PartDataList.Count > 0; }

        static bool BtoOwns(Bed b, Sim s) { return BtoHasParts(b) && b.GetPartOwnedBy(s) != null; }

        static bool BtoOwnsHere(Bed at, Sim s, Bed except)
        {
            foreach (Bed b in at.LotCurrent.GetObjects<Bed>()) if (b != except && BtoOwns(b, s)) return true;
            return false;
        }

        static Sim BtoPartner(Sim s) { return s.Partner == null ? null : s.Partner.CreatedSim; }

        static List<Sim> BtoOwners(Bed b)
        {
            List<Sim> l = new List<Sim>();
            if (BtoHasParts(b))
                foreach (BedData p in b.PartComp.PartDataList.Values)
                    if (p != null && p.Owner != null && !l.Contains(p.Owner)) l.Add(p.Owner);
            return l;
        }

        // ---- the claim ---------------------------------------------------------------------------------------------------

        // The Sleep that EA appends to an autonomous WooHoo in this bed? A Sleep the player ordered has a group of its own. "Set ownership"
        // for a Sim who is asleep after such a WooHoo runs in a task of its own, not in the Sim's: it always claims.
        static bool BtoAfterWooHoo(Bed bed, Sim s)
        {
            ulong group;
            if (s.SimDescription == null || Simulator.CurrentTask != s.ObjectId || !sBtoWooHoo.TryGetValue(s.SimDescription.SimDescriptionId, out group)) return false;
            InteractionInstance i = s.CurrentInteraction as BedSleep;
            return i != null && i.GroupId == group && i.Target == bed;
        }

        // EA's own test at the top of both claims (there it also lets a butler in): a guest claims nothing, except in a tent
        static bool BtoMayClaim(Bed bed, Sim s) { return s.Household != null && (s.Household.LotHome == bed.LotCurrent || bed is BedMultiPart && bed.IsTent); }

        static bool BtoSkipClaim(Bed bed, Sim s, BedData half)
        {
            try
            {
                if (s == null || half == null || bed.LotCurrent == null || !BtoMayClaim(bed, s) || !BtoAfterWooHoo(bed, s)) return false;
                Sim partner = BtoPartner(s);
                // Double bed: EA frees every bed of the partner on this lot, then gives him the other half: he loses nothing only when that
                // half is his. Single bed: only the bed itself changes hands.
                bool partnerLoses = partner != null && (half.Owner == partner || bed is BedMultiPart && BtoOwnsHere(bed, partner, bed));
                if (half.Owner == s && !partnerLoses) return false;  // his own side already: EA's claim changes nothing
                if (!BtoLoses(half.Owner != null && half.Owner != s, BtoOwns(s.Bed as Bed, s) || BtoOwnsHere(bed, s, null), partnerLoses)) return false;
                PatchCounters()[ShortcutOn("woohoosleepowner") ? kBtoWooHoo + 1 : kBtoWooHoo]++;
                return ShortcutOn("woohoosleepowner");
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBtoWooHoo + 2]++; }
            return false;
        }

        static List<Sim> BtoBefore(Bed bed)
        {
            try { return BtoOwners(bed); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBtoTaken + 2]++; }
            return null;
        }

        static void BtoAfter(Bed bed, Sim s, List<Sim> before)
        {
            if (s == null) return;
            int[] c = PatchCounters();
            Sim partner = bed is BedMultiPart ? BtoPartner(s) : null;
            try
            {
                if (before != null)
                    foreach (Sim old in before)
                    {
                        // EA's claim has given up the new owner's and (double bed) his partner's halves itself
                        if (old == s || old == partner || BtoOwns(bed, old)) continue;
                        if (!ShortcutOn("bedtakenover")) { if (BtoStale(old.Bed == bed, false)) c[kBtoTaken]++; continue; }
                        // The two lines of EA's RelinquishOwnership for him; his half has the new owner already. EA subscribed once per
                        // claim, never for a butler.
                        if (old.Household != null && (old.Service == null || old.Service.ServiceType != ServiceType.Butler)) old.Household.HouseholdSimsChanged -= bed.HouseholdSimsChanged;
                        if (BtoStale(old.Bed == bed, false)) { old.Bed = null; c[kBtoTaken + 1]++; }
                    }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtoTaken + 2]++; }
            try
            {
                if (partner == null || partner == s || s.Bed != bed || !BtoOwns(bed, partner)) return;
                if (partner.Bed == bed || BtoOwns(partner.Bed as Bed, partner)) return;  // an entry that names a bed he no longer owns counts as none
                if (!ShortcutOn("partnerbed")) { c[kBtoPartner]++; return; }
                partner.Bed = bed;
                c[kBtoPartner + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtoPartner + 2]++; }
        }

        public class BtoSingleHook
        {
            public void ClaimHook(Sim newOwner, BedData entryPart)
            {
                Bed bed = (Bed)(object)this;
                if (BtoSkipClaim(bed, newOwner, entryPart)) return;
                List<Sim> before = BtoBefore(bed);
                ClaimOrig(newOwner, entryPart);
                BtoAfter(bed, newOwner, before);
            }
            public void ClaimOrig(Sim newOwner, BedData entryPart) { }
        }

        public class BtoMultiHook
        {
            public void ClaimHook(Sim newOwner, BedData entryPart)
            {
                Bed bed = (Bed)(object)this;
                if (BtoSkipClaim(bed, newOwner, entryPart)) return;
                List<Sim> before = BtoBefore(bed);
                ClaimOrig(newOwner, entryPart);
                BtoAfter(bed, newOwner, before);
            }
            public void ClaimOrig(Sim newOwner, BedData entryPart) { }
        }

        // ---- the WooHoo --------------------------------------------------------------------------------------------------

        // EA calls this from the leading Sim's half, after it is settled whether they sleep, and before both get their Sleep. The other
        // Sim's half is always made as "not autonomous"; what counts is how the leading one was started.
        public class BtoWooHooHook
        {
            public static void PostHook(Sim actor, Sim target, IBed bed)
            {
                try
                {
                    WooHoo w = actor == null ? null : actor.CurrentInteraction as WooHoo;
                    InteractionInstance o = target == null ? null : target.CurrentInteraction;
                    if (w != null)
                    {
                        BtoRemember(actor, w.Autonomous ? w.GroupId : 0);
                        BtoRemember(target, w.Autonomous && o is WooHoo ? o.GroupId : 0);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBtoWooHoo + 2]++; }
                PostOrig(actor, target, bed);
            }
            public static void PostOrig(Sim actor, Sim target, IBed bed) { }
        }

        static void BtoRemember(Sim s, ulong group)
        {
            if (s == null || s.SimDescription == null) return;
            if (group == 0) sBtoWooHoo.Remove(s.SimDescription.SimDescriptionId);
            else sBtoWooHoo[s.SimDescription.SimDescriptionId] = group;
        }

        // ---- saves in which it has happened already ----------------------------------------------------------------------

        // One pass after the load: an entry that names a bed no part of which names the Sim. Such a Sim owns nothing there, so nothing
        // is taken from him.
        static void BtoWorldLoad()
        {
            int[] c = PatchCounters();
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    Bed b = s.Bed as Bed;
                    if (!BtoHasParts(b) || !BtoStale(true, BtoOwns(b, s))) continue;
                    if (!ShortcutOn("bedtakenover")) { c[kBtoTaken]++; continue; }
                    s.Bed = null;
                    c[kBtoTaken + 1]++;
                    c[kBtoLoad]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBtoTaken + 2]++; }
        }
    }
}
