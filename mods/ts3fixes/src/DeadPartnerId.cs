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
    // deadpartnerid (tuning kDeadPartnerId, off by default; household twin deadpartneridhh, tuning kDeadPartnerIdHousehold,
    // off; docs/2545). EA bug fix; nothing is moved, skipped or faked.
    //
    // [verified, decompiled Urnstone.FinalizeSimDeathRelationships] when a Sim dies, EA ends the dead Sim's partnership. For a
    // spouse (Marry bit) it also runs SocialCallback.BreakUpDescriptionsShared, whose BreakUpCleanUp removes the survivor's
    // NewlyEngaged / FirstKiss / FirstRomance / JustMarried / WeddingDay / ParentsBlessing buffs, the romance topic, and
    // zeroes both Sims' MiniSimDescription.PartnerSimDescriptionId. For a fiance(e) (Propose) or steady partner
    // (MakeCommitment) it only swaps the bit to BreakUp and calls ClearPartner: the survivor keeps the engagement buffs and,
    // once the Sim has a mini (any trip), a stale mini partner id. Nothing else zeroes that id ([verified] only BreakUpCleanUp
    // and the mini ask-to-break-up path write 0), and SocialTest.TestProposeGoingSteady refuses any pair where either Sim's
    // mini HasPartner, so the survivor can never go steady, and so never get engaged, again. EA also never recomputes the LTR
    // after the bit swap (states are bit-gated, recomputed in UpdateLTR on a liking change, which a dead Sim never gets), so
    // the panel keeps "Fiance(e)" / "Going Steady" and AreRomantic stays true for the pair.
    //
    // Fix, our own code (no third-party code copied; NRaas Overwatch's genealogy cleanup re-syncs the mini id in its own way):
    //   death: after EA's body, for a Propose / MakeCommitment partner EA just cleared, EA's own BreakUpCleanUp on both Sims
    //     (what EA does for a spouse) and LongTermRelationship.UpdateLTR for that pair only, so the state moves to EA's own
    //     result for the BreakUp bit.
    //   census (once, 1 sim-minute after each world load): a mini whose PartnerSimDescriptionId names a partner is zeroed only
    //     when BOTH the mini's own Sim and the named partner have a SimDescription in this world (SimDescription.Find) and the
    //     Sim's SimDescription.Partner is not that partner. A Sim or partner that lives in another world (Find == null) is
    //     never touched, so real cross-world partners keep their id.
    // Household or selected Sims (as the survivor or the mini's Sim) need deadpartneridhh too: it changes their buffs and
    // relationship state.
    //
    // Counters: [13443] death cleanups NPC, [13444] death cleanups household, [13445] census ids zeroed NPC, [13446] census
    // ids zeroed household, [13447] household cases left (deadpartneridhh off), [13448] errors, [14190] would (a steady /
    // fiance(e) death EA ended without the cleanup, switch off), [14191] census would (stale mini ids seen at load, switch off).
    // Check: DeadPartnerIdChecks.cs; forced repro deadpartnerid-force (agent step deadpartnerid_force).
    public static partial class Fixes
    {
        const int kDpiDeathNpc = 13443, kDpiDeathHh = 13444, kDpiCensusNpc = 13445, kDpiCensusHh = 13446, kDpiHhLeft = 13447, kDpiErrors = 13448, kDpiWould = 14190, kDpiCensusWould = 14191;
        static readonly MethodInfo sDpiBreakUpCleanUp = typeof(SocialCallback).GetMethod("BreakUpCleanUp", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sDpiMinis = typeof(MiniSimDescription).GetField("sMiniSims", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyDeadPartnerId()
        {
            if (!ShortcutOn("deadpartnerid")) return;
            if (sDpiBreakUpCleanUp == null || sDpiMinis == null) { AppliedLog().Add("deadpartnerid: SocialCallback.BreakUpCleanUp or MiniSimDescription.sMiniSims not found, not patched"); return; }
            Patch(typeof(Urnstone), "FinalizeSimDeathRelationships", typeof(DpiHook), "FinalizeHook", "FinalizeOrig");
            World.OnWorldLoadFinishedEventHandler -= DpiWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += DpiWorldLoaded;
        }

        // Pure: does the dead Sim's partnership need the cleanup EA gives a spouse? (Propose or MakeCommitment, not Marry)
        internal static bool DpiNeedsCleanup(bool marry, bool propose, bool commitment) { return !marry && (propose || commitment); }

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
                FinalizeOrig(deadSim, timeoutToAdd);
                if (partner == null) return;
                if (!ShortcutOn("deadpartnerid")) { if (deadSim.Partner == null) PatchCounters()[kDpiWould]++; return; }
                DpiAfterDeath(deadSim, partner, rel);
            }
            public static void FinalizeOrig(SimDescription deadSim, float timeoutToAdd) { } // receives Urnstone.FinalizeSimDeathRelationships's original body
        }

        // EA cleared the partnership (BreakUp bit, ClearPartner); run what EA runs for a spouse, then recompute the LTR.
        static void DpiAfterDeath(SimDescription deadSim, SimDescription partner, Relationship rel)
        {
            int[] c = PatchCounters();
            try
            {
                if (deadSim.Partner != null || partner.Partner == deadSim) return;  // EA's body did not end it (another mod?)
                if (!DpiScope(partner, c)) return;
                sDpiBreakUpCleanUp.Invoke(null, new object[] { partner });
                sDpiBreakUpCleanUp.Invoke(null, new object[] { deadSim });
                if (rel.LTR != null) rel.LTR.UpdateLTR();
                c[IsPlayerDesc(partner) ? kDpiDeathHh : kDpiDeathNpc]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDpiErrors]++; }
        }

        static void DpiWorldLoaded(object sender, EventArgs e)
        {
            // installed only when on at load; with the switch off at the alarm the census only counts (read-only, once per load)
            try
            {
                AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate
                {
                    if (ShortcutOn("deadpartnerid")) DpiCensus(true);
                    else PatchCounters()[kDpiCensusWould] += DpiCensus(false);
                }, "Ts3Fixes.DeadPartnerIdCensus", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDpiErrors]++; }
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
