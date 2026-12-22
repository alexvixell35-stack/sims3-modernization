using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // deadpartnerid, deadpartneridhh (household and selected Sims), deadpartneridload (saves); all ON by default; docs/2545. EA bug
    // fixes; nothing is moved, skipped or faked.
    //
    // [verified, decompiled Urnstone.FinalizeSimDeathRelationships] when a Sim dies, EA ends the dead Sim's partnership by one bit:
    //   married: Marry goes, Divorce comes, then SocialCallback.BreakUpDescriptionsShared (EA's couple clean-up).
    //   engaged: Propose goes, BreakUp comes. steady: MakeCommitment goes, BreakUp comes. No clean-up for these two.
    // Two faults:
    //   1. The bits of the steps before stay: a wedding removes neither Propose nor MakeCommitment (SocialCallback.OnMarried), so a
    //      widow falls back to "Fiance(e)" of the dead spouse (the state is worked out from the bits, and Fiance(e) is asked before
    //      Ex Spouse), with the "engaged" event and topics; an engaged couple that was steady falls back to "Partner". The romance
    //      still counts as active, so the next one starts as cheating. EA's own break-up socials take all three bits away.
    //   2. For engaged and steady couples the clean-up of BreakUpCleanUp never runs: the survivor keeps NewlyEngaged and so on, and,
    //      once the Sim has a mini (any trip), a stale MiniSimDescription.PartnerSimDescriptionId. SocialTest.TestProposeGoingSteady
    //      refuses any pair where either Sim's mini HasPartner, so the survivor can never go steady again.
    //
    // Fix, our own code:
    //   death: the bits of the earlier steps go before EA's body runs, so EA's own steps end in Ex Spouse or Ex with nothing in
    //     between; after it EA's BreakUpCleanUp for an engaged or steady couple.
    //   load (once, 1 sim-minute after each world load, deadpartneridload): what older deaths left in the save. (a) a pair with
    //     Divorce or BreakUp set, one of them dead and no playable ghost, neither the partner of the other: Propose and
    //     MakeCommitment go. Only a death ends like that, so nothing is guessed. (b) a mini whose PartnerSimDescriptionId names a
    //     partner is zeroed only when both Sims have a SimDescription in this world and are not partners. A Sim or partner that
    //     lives in another world (Find == null) is never touched.
    // simler90's core replaces the death method and takes all the bits away itself: the death step stands down beside it (DpiCoreMod);
    // the load step finds nothing to do in saves played with it.
    //
    // Counters: [13443] death NPC, [13444] death household, [13445] census ids zeroed NPC, [13446] census ids zeroed household,
    // [13447] household cases left (deadpartneridhh off), [13448] errors, [14190] would (a death EA ended with bits left or without
    // the clean-up, switch off), [14191] census would (switch off), [14192] pairs in the save would / [14193] repaired.
    // Check: DeadPartnerIdChecks.cs; forced repro deadpartnerid-force (agent step deadpartnerid_force).
    public static partial class Fixes
    {
        const int kDpiDeathNpc = 13443, kDpiDeathHh = 13444, kDpiCensusNpc = 13445, kDpiCensusHh = 13446, kDpiHhLeft = 13447, kDpiErrors = 13448, kDpiWould = 14190, kDpiCensusWould = 14191, kDpiPairWould = 14192, kDpiPairFixed = 14193;
        const LongTermRelationship.InteractionBits kDpiEarlier = LongTermRelationship.InteractionBits.Propose | LongTermRelationship.InteractionBits.MakeCommitment;
        static readonly MethodInfo sDpiBreakUpCleanUp = typeof(SocialCallback).GetMethod("BreakUpCleanUp", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sDpiMinis = typeof(MiniSimDescription).GetField("sMiniSims", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyDeadPartnerId()
        {
            if (!ShortcutOn("deadpartnerid") && !ShortcutOn("deadpartneridload")) return;
            if (sDpiBreakUpCleanUp == null || sDpiMinis == null) { AppliedLog().Add("deadpartnerid: SocialCallback.BreakUpCleanUp or MiniSimDescription.sMiniSims not found, not patched"); return; }
            if (ShortcutOn("deadpartnerid"))
            {
                if (DpiCoreMod()) AppliedLog().Add("deadpartnerid: simler90's core repairs the death step itself: not patched");
                else Patch(typeof(Urnstone), "FinalizeSimDeathRelationships", typeof(DpiHook), "FinalizeHook", "FinalizeOrig");
            }
            if (!ShortcutOn("deadpartneridload")) return;
            World.OnWorldLoadFinishedEventHandler -= DpiWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += DpiWorldLoaded;
        }

        // Does this game run simler90's gameplay core (its gameplay assembly references simler90Extras)?
        internal static bool DpiCoreMod()
        {
            foreach (AssemblyName an in typeof(Urnstone).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        // Pure: does EA's death step leave something wrong for a couple with these bits? (all but a couple with Marry alone)
        internal static bool DpiNeedsCleanup(bool marry, bool propose, bool commitment) { return propose || commitment; }

        // Pure: the bits of earlier steps that EA's death step leaves (it takes the highest one itself).
        internal static LongTermRelationship.InteractionBits DpiEarlierBits(bool marry, bool propose)
        {
            return marry ? kDpiEarlier : propose ? LongTermRelationship.InteractionBits.MakeCommitment : LongTermRelationship.InteractionBits.None;
        }

        // Pure: a pair in the save that only an unfinished death step can have left. gone: one is dead and no playable ghost.
        internal static bool DpiPairLeft(LongTermRelationship.InteractionBits bits, bool gone, bool partners)
        {
            return gone && !partners && (bits & kDpiEarlier) != 0 && (bits & LongTermRelationship.InteractionBits.Marry) == 0
                && (bits & (LongTermRelationship.InteractionBits.Divorce | LongTermRelationship.InteractionBits.BreakUp)) != 0;
        }

        // Pure: census decision for one mini id. ownerHere / partnerHere: SimDescription.Find found them in this world.
        internal static bool DpiCensusZero(ulong partnerId, bool ownerHere, bool partnerHere, bool ownerPartnerIsIt)
        {
            return partnerId != 0 && ownerHere && partnerHere && !ownerPartnerIsIt;
        }

        // Scope: true = the fix may change this Sim (NPC, or household with deadpartneridhh on); counts a household case left.
        static bool DpiScope(SimDescription d, int[] c)
        {
            if (!IsPlayerDesc(d) || ShortcutOn("deadpartneridhh")) return true;
            c[kDpiHhLeft]++;
            return false;
        }

        public class DpiHook
        {
            public static void FinalizeHook(SimDescription deadSim, float timeoutToAdd)
            {
                SimDescription partner = null;
                Relationship rel = null;
                try
                {
                    // read-only detection, also with the switch off (the would counter); once per death
                    if (deadSim != null && deadSim.Partner != null)
                    {
                        rel = Relationship.Get(deadSim, deadSim.Partner, false);
                        LongTermRelationship ltr = rel != null ? rel.LTR : null;
                        if (ltr != null && DpiNeedsCleanup(ltr.HasInteractionBit(LongTermRelationship.InteractionBits.Marry),
                            ltr.HasInteractionBit(LongTermRelationship.InteractionBits.Propose), ltr.HasInteractionBit(LongTermRelationship.InteractionBits.MakeCommitment)))
                            partner = deadSim.Partner;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpiErrors]++; partner = null; }
                bool ours = partner != null && ShortcutOn("deadpartnerid") && DpiScope(partner, PatchCounters());
                try
                {
                    if (ours) rel.LTR.RemoveInteractionBit(DpiEarlierBits(rel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Marry), rel.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.Propose)));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDpiErrors]++; }
                FinalizeOrig(deadSim, timeoutToAdd);
                if (partner == null) return;
                if (!ShortcutOn("deadpartnerid")) { if (deadSim.Partner == null) PatchCounters()[kDpiWould]++; return; }
                if (ours) DpiAfterDeath(deadSim, partner);
            }
            public static void FinalizeOrig(SimDescription deadSim, float timeoutToAdd) { } // receives Urnstone.FinalizeSimDeathRelationships's original body
        }

        // EA cleared the partnership; run what EA runs for a spouse (once more for a spouse: it only clears).
        static void DpiAfterDeath(SimDescription deadSim, SimDescription partner)
        {
            int[] c = PatchCounters();
            try
            {
                if (deadSim.Partner != null || partner.Partner == deadSim) return;  // EA's body did not end it (another mod?)
                sDpiBreakUpCleanUp.Invoke(null, new object[] { partner });
                sDpiBreakUpCleanUp.Invoke(null, new object[] { deadSim });
                c[IsPlayerDesc(partner) ? kDpiDeathHh : kDpiDeathNpc]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDpiErrors]++; }
        }

        static void DpiWorldLoaded(object sender, EventArgs e)
        {
            // installed only when deadpartneridload is on at load; with the switch off at the alarm it only counts (read-only, once per load)
            try
            {
                AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate
                {
                    bool on = ShortcutOn("deadpartneridload");
                    int ids = DpiCensus(on), pairs = DpiPairs(on);
                    if (!on) { PatchCounters()[kDpiCensusWould] += ids; PatchCounters()[kDpiPairWould] += pairs; }
                }, "Ts3Fixes.DeadPartnerIdCensus", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDpiErrors]++; }
        }

        // The pairs an older death left with the bits of a couple (see the header). apply=false only counts. Returns how many were found.
        internal static int DpiPairs(bool apply)
        {
            int[] c = PatchCounters();
            int found = 0;
            try
            {
                List<SimDescription> dead = new List<SimDescription>();
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                    if (u != null && u.DeadSimsDescription != null) dead.Add(u.DeadSimsDescription);
                foreach (SimDescription d in dead) found += DpiPairsOf(d, apply);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDpiErrors]++; }
            return found;
        }

        // The same for one dead Sim (also called by the forced repro).
        public static int DpiPairsOf(SimDescription d, bool apply)
        {
            int[] c = PatchCounters();
            int found = 0;
            if (!d.IsDead || d.IsPlayableGhost) return 0;
            foreach (Relationship r in new List<Relationship>(Relationship.Get(d)))
            {
                if (r == null || r.LTR == null) continue;
                SimDescription o = r.GetOtherSimDescription(d);
                if (o == null || !DpiPairLeft(r.LTR.LTRInteractionBits, true, d.Partner == o || o.Partner == d)) continue;
                found++;
                if (!apply || !DpiScope(o, c)) continue;
                r.LTR.RemoveInteractionBit(kDpiEarlier);
                c[kDpiPairFixed]++;
            }
            return found;
        }

        // The load census (see the header). apply=false only counts (the check). Returns the number of stale ids found.
        internal static int DpiCensus(bool apply)
        {
            int[] c = PatchCounters();
            int stale = 0;
            try
            {
                Dictionary<ulong, MiniSimDescription> minis = sDpiMinis.GetValue(null) as Dictionary<ulong, MiniSimDescription>;
                if (minis == null) return 0;
                foreach (MiniSimDescription m in new List<MiniSimDescription>(minis.Values))
                {
                    if (m == null || m.PartnerSimDescriptionId == 0) continue;
                    try
                    {
                        SimDescription owner = SimDescription.Find(m.SimDescriptionId);
                        SimDescription partner = owner != null ? SimDescription.Find(m.PartnerSimDescriptionId) : null;
                        if (!DpiCensusZero(m.PartnerSimDescriptionId, owner != null, partner != null, owner != null && owner.Partner == partner)) continue;
                        stale++;
                        if (!apply || !DpiScope(owner, c)) continue;
                        m.PartnerSimDescriptionId = 0;
                        c[IsPlayerDesc(owner) ? kDpiCensusHh : kDpiCensusNpc]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kDpiErrors]++; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDpiErrors]++; }
            return stale;
        }
    }
}
