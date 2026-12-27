using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npcpartystatic (tuning kNpcPartyStatic, ON by default, restores EA intent; docs/2126).
    //
    // [verified, decompiled NpcParty, Situation, AutonomyManager] NpcParty.sNpcParty (the one pending or running NPC party)
    // and sLastPartyLot are plain statics, while sNpcPartyType next to them is [PersistableStatic]. The party situation
    // itself is saved (Situation's parameterless constructor puts every loaded situation back into sAllSituations), and
    // nothing re-links the static after a load. With sNpcParty null:
    //   - TryGetNpcPartyOnLot / LotHasNpcParty / IsHostAtNpcParty answer null / false: no party map tag, a plain visit
    //     instead of "Attend / Crash party", the celebrity-lot and banned-Sim tests are skipped;
    //   - ReadyNpcPartyHostAndGuests only refuses when sNpcParty != null, so the daily roll can start a second party;
    //   - CleanUp sets sNpcParty = null without checking it is this party: the orphan's end erases the new party's link
    //     (and zeroes the two forced-celebrity-level statics that belong to the linked party);
    //   - PushPartyOpportunities returns at once while sLastPartyLot is null; sLastPartyLot also keeps a Lot of the world
    //     that was quit.
    // Fix: when a world has loaded and sNpcParty is null, the first live NpcParty in Situation.sAllSituations is linked
    // again (and sLastPartyLot set from it when null); CleanUp of a party that is not the linked one leaves the link and
    // the two celebrity-level statics as they were; sLastPartyLot is cleared at world quit.
    //
    // Counters: [28810] would (switch off: orphan party at load, foreign CleanUp, or lot kept at quit), [28811] party
    // linked again at load, [28812] link kept through another party's CleanUp, [28813] sLastPartyLot cleared at quit,
    // [28814] errors.
    public static partial class Fixes
    {
        const int kNpsWould = 28810, kNpsLinked = 28811, kNpsKept = 28812, kNpsQuit = 28813, kNpsErrors = 28814;
        static readonly FieldInfo sNpsParty = typeof(NpcParty).GetField("sNpcParty", kStaticAll);
        static readonly FieldInfo sNpsLastLot = typeof(NpcParty).GetField("sLastPartyLot", kStaticAll);
        static readonly FieldInfo sNpsPending = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kStaticAll);
        static readonly FieldInfo sNpsHighest = typeof(NpcParty).GetField("sHighestCelebrityLevelForForcedNpcParty", kStaticAll);
        static bool sNpsHooked;
        static int[] sNpsC0;              // forced check: counters at setup
        static NpcParty sNpsP1, sNpsP2;   // forced check: the orphan-to-be and the second party
        static bool sNpsMadeP1;
        static int sNpsStage;

        static void ApplyNpcPartyStatic()
        {
            if (!ShortcutOn("npcpartystatic")) return;
            if (sNpsParty == null || sNpsLastLot == null || sNpsPending == null || sNpsHighest == null)
            {
                AppliedLog().Add("npcpartystatic: not found: NpcParty.sNpcParty / sLastPartyLot / celebrity-level statics (EA's code stays)");
                return;
            }
            Patch(typeof(NpcParty), "CleanUp", Type.EmptyTypes, typeof(NpsCleanHook), "CleanHook", "CleanOrig");
            if (sNpsHooked) return;
            sNpsHooked = true;
            World.OnWorldLoadFinishedEventHandler += NpsWorldLoaded;
            World.OnWorldQuitEventHandler += NpsWorldQuit;
        }

        // Pure (also used by the check): CleanUp of `self` ran while `linked` was the linked party: put the link back?
        internal static bool NpsKeep(bool linkedSet, bool linkedIsSelf)
        {
            return linkedSet && !linkedIsSelf;
        }

        // The first live NPC party (a root situation in sAllSituations with a lot), or null.
        static NpcParty NpsFirstLive()
        {
            List<Situation> all = Situation.sAllSituations;
            if (all == null) return null;
            foreach (Situation s in all)
            {
                NpcParty p = s as NpcParty;
                if (p != null && p.Lot != null) return p;
            }
            return null;
        }

        // The load step. Returns what it did (for the check's line).
        static string NpsRelink()
        {
            if (sNpsParty.GetValue(null) != null) return "linked already";
            NpcParty p = NpsFirstLive();
            if (p == null) return "no party";
            if (!ShortcutOn("npcpartystatic")) { PatchCounters()[kNpsWould]++; return "orphan party left"; }
            sNpsParty.SetValue(null, p);
            if (sNpsLastLot.GetValue(null) == null) sNpsLastLot.SetValue(null, p.Lot);
            PatchCounters()[kNpsLinked]++;
            return "party linked again";
        }

        static void NpsWorldLoaded(object sender, EventArgs e)
        {
            try { NpsRelink(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNpsErrors]++; }
        }

        static void NpsWorldQuit(object sender, EventArgs e)
        {
            try
            {
                if (sNpsLastLot.GetValue(null) == null) return;
                if (!ShortcutOn("npcpartystatic")) { PatchCounters()[kNpsWould]++; return; }
                sNpsLastLot.SetValue(null, null);
                PatchCounters()[kNpsQuit]++;
            }
            catch (Exception) { PatchCounters()[kNpsErrors]++; }
        }

        static void NpsAfterCleanUp(object self, object linked, object pending, object highest)
        {
            if (!NpsKeep(linked != null, ReferenceEquals(linked, self))) return;
            if (!ShortcutOn("npcpartystatic")) { PatchCounters()[kNpsWould]++; return; }
            sNpsParty.SetValue(null, linked);
            sNpsPending.SetValue(null, pending);
            sNpsHighest.SetValue(null, highest);
            PatchCounters()[kNpsKept]++;
        }

        // NpcParty.CleanUp (also reached by the subclasses' base.CleanUp()). EA's body runs unchanged; afterwards the link
        // is put back when it named another party.
        public class NpsCleanHook
        {
            public void CleanHook()
            {
                object linked = null, pending = null, highest = null;
                bool read = false;
                try
                {
                    linked = sNpsParty.GetValue(null); pending = sNpsPending.GetValue(null); highest = sNpsHighest.GetValue(null);
                    read = true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNpsErrors]++; }
                try { CleanOrig(); }
                finally
                {
                    if (read)
                    {
                        try { NpsAfterCleanUp(this, linked, pending, highest); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kNpsErrors]++; }
                    }
                }
            }
            public void CleanOrig() { } // receives NpcParty.CleanUp's original body
        }

        static bool NpsLive(NpcParty p) { return p != null && Situation.sAllSituations != null && Situation.sAllSituations.Contains(p); }

        // Forced check: both parties ended through EA's Exit (the scheduled party the save already had is kept).
        static void NpsForceEnd()
        {
            if (NpsLive(sNpsP2)) { sNpsParty.SetValue(null, sNpsP2); sNpsP2.Exit(); }
            if (NpsLive(sNpsP1))
            {
                sNpsParty.SetValue(null, sNpsP1);
                if (sNpsMadeP1) sNpsP1.Exit();
            }
            sNpsP1 = null; sNpsP2 = null; sNpsMadeP1 = false; sNpsStage = 0;
        }

        static bool NpsStart()
        {
            DateAndTime start = SimClock.CurrentTime() + new DateAndTime(SimClock.ConvertToTicks(12f, TimeUnit.Hours));
            return NpcParty.StartNpcParty(start, Sims3.SimIFace.CAS.OutfitCategories.Everyday, Party.PartyType.NpcParty);
        }

        // NpcPartyStaticCheck run|result|setup|trigger|read|end.
        //   run: the CleanUp rule's rows and the live link (read-only).
        //   setup / trigger / read: the forced repro (npcpartystatic-force). setup takes the scheduled NPC party (or starts
        //     one with EA's StartNpcParty, 12 h ahead), clears the link (what a load does), lets EA start a second party
        //     (it can, the link is null) and clears the link again; trigger runs the load step, then ends the second party
        //     with EA's Exit (its CleanUp); read: BROKEN = the first party is live but not linked, FIXED = linked. Both
        //     started parties are then ended with EA's Exit. end: the same cleanup alone.
        public static object NpcPartyStaticCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("npcpartystatic");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 28810=" + c[kNpsWould] + ", fixed 28811=" + c[kNpsLinked] + ", kept 28812=" + c[kNpsKept] + ", quit 28813=" + c[kNpsQuit]
                + ", errors 28814=" + c[kNpsErrors];
            try
            {
                if (what == "result")
                {
                    string line = "npcpartystatic result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                if (what == "run")
                {
                    bool rows = NpsKeep(true, false) && !NpsKeep(true, true) && !NpsKeep(false, false);
                    object linked = sNpsParty == null ? null : sNpsParty.GetValue(null);
                    return "npcpartystatic check (" + sw + "): rows=" + rows + "; live: link " + (linked == null ? "null" : "set") + ", first live party "
                        + (NpsFirstLive() == null ? "none" : "found") + "; hooks=" + EpSwapCount(typeof(NpsCleanHook)) + "/1; verdict: "
                        + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (sNpsParty == null || sNpsLastLot == null) return "npcpartystatic force refused: NpcParty statics not found";
                if (what == "end") { NpsForceEnd(); return "npcpartystatic force end: started parties ended"; }
                if (what == "setup")
                {
                    NpsForceEnd();
                    sNpsP1 = sNpsParty.GetValue(null) as NpcParty;
                    if (sNpsP1 == null)
                    {
                        if (!NpsStart()) return "npcpartystatic force setup failed: EA's StartNpcParty found no host or guests";
                        sNpsP1 = sNpsParty.GetValue(null) as NpcParty;
                        sNpsMadeP1 = true;
                    }
                    if (!NpsLive(sNpsP1)) { NpsForceEnd(); return "npcpartystatic force setup failed: no live party after EA's StartNpcParty"; }
                    sNpsParty.SetValue(null, null);
                    bool second = NpsStart();
                    sNpsP2 = second ? sNpsParty.GetValue(null) as NpcParty : null;
                    sNpsParty.SetValue(null, null);
                    sNpsLastLot.SetValue(null, null);
                    sNpsC0 = (int[])c.Clone();
                    sNpsStage = 1;
                    return "npcpartystatic force setup, " + sw + ": party " + (sNpsMadeP1 ? "started" : "found") + ", link cleared (as after a load); second party "
                        + (sNpsP2 != null ? "started by EA (nothing refused it)" : "not started");
                }
                if (what == "trigger")
                {
                    if (sNpsStage != 1) return "npcpartystatic force trigger refused: run setup first";
                    string did = NpsRelink();
                    if (NpsLive(sNpsP2)) sNpsP2.Exit();
                    sNpsStage = 2;
                    return "npcpartystatic force trigger, " + sw + ": load step: " + did + "; second party " + (sNpsP2 != null ? "ended with EA's Exit" : "none");
                }
                if (what == "read")
                {
                    if (sNpsStage != 2) return "npcpartystatic force read refused: run setup and trigger first";
                    object linked = sNpsParty.GetValue(null);
                    bool live = NpsLive(sNpsP1), onLot = live && NpcParty.TryGetNpcPartyOnLot(sNpsP1.Lot) == sNpsP1;
                    int would = c[kNpsWould] - sNpsC0[kNpsWould], fixedN = c[kNpsLinked] - sNpsC0[kNpsLinked], err = c[kNpsErrors] - sNpsC0[kNpsErrors];
                    string verdict = live && linked == null && !onLot ? "BROKEN" : on && live && ReferenceEquals(linked, sNpsP1) && onLot && fixedN > 0 ? "FIXED" : "NOBUG";
                    string line = "npcpartystatic force (" + sw + "): party " + (live ? "live" : "gone") + ", link " + (linked == null ? "null" : ReferenceEquals(linked, sNpsP1) ? "this party" : "another")
                        + ", TryGetNpcPartyOnLot " + (onLot ? "finds it" : "null") + "; deltas would 28810=" + would + ", fixed 28811=" + fixedN + ", errors 28814=" + err + "; verdict: " + verdict;
                    NpsForceEnd();
                    return line;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kNpsErrors]++; return "npcpartystatic " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "npcpartystatic <run|result|setup|trigger|read|end>";
        }
    }
}
