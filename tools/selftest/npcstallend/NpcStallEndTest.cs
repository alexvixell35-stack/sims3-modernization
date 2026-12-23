using System;
using Ts3Fixes;

// Offline self-check of NpcStallEndCore (docs/649).
static class NpcStallEndTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static int D(bool household, double h, string def, bool busy, bool outfit, bool tried, bool ordered = false)
    {
        return NpcStallEndCore.Decide(household, ordered, h, 3, NpcStallEndCore.Kind(def), busy, outfit, tried, 1000);
    }

    // the call site's inputs: scope as Fixes.IsPlayerSim reads it, the head's priority level (1 Autonomous, 2 NonCriticalNPCBehavior, 3 UserDirected) and UserDirected flag
    static int Site(bool unknown, bool selected, bool member, bool readable, int level, bool flag, double h)
    {
        bool household = PlayerScopeCore.PlayerSim(false, unknown, selected, member, false);
        return NpcStallEndCore.Decide(household, NpcStallEndCore.Ordered(readable, level, 3, flag), h, 3, null, false, false, false, 0);
    }

    static void Main()
    {
        const int End = NpcStallEndCore.kEnd, Wait = NpcStallEndCore.kWait;
        // the stalls seen in the runs (definition full names from health.jsonl) end past the mark
        string[] stalls = {
            "Sims3.Gameplay.Objects.Toys.PlayCatchObject+PlayCatchInteraction+Definition",
            "Sims3.Gameplay.Objects.Toys.PlayCatchObject+PlayCatchPlayer2+Definition",
            "Sims3.Gameplay.Abstracts.AthleticGameObject+WorkOut+CardioDefinition",
            "Sims3.Gameplay.Abstracts.AthleticGameObject+WorkOut+StrengthDefinition",
            "Sims3.Gameplay.Objects.Miscellaneous.TrashcanIndoor+EmptyTrash+FakeDefinition",
            "Sims3.Gameplay.Core.VisitCommunityLot+Definition",
            "Sims3.Gameplay.Objects.Electronics.Stereo+DanceTogetherA+Definition",
            "Sims3.Gameplay.Socializing.SocialInteractionB+Definition",
            "Sims3.Gameplay.Objects.HobbiesSkills.ChessTable+PracticeChess+Definition",
            "NRaas.OverwatchSpace.Interactions.GetMailEx+FakeDefinition",
            "Sims3.Gameplay.Actors.Sim+SwitchToOutfit+Definition",
        };
        foreach (string s in stalls)
        {
            Check(NpcStallEndCore.Kind(s) == null, "no allowed kind: " + s);
            Check(D(false, 3.1, s, false, false, false) == End, "stall ends past 3 h: " + s);
            Check(D(false, 2.9, s, false, false, false) == Wait, "stall waits below 3 h: " + s);
        }
        // legitimate long ones the user keeps
        string[][] kept = {
            new string[] { "Sims3.Gameplay.Objects.Beds.BedSleep+Definition", "sleep" },
            new string[] { "Sims3.Gameplay.Careers.WorkInRabbitHole+Definition", "work or school" },
            new string[] { "Sims3.Gameplay.Objects.RabbitHoles.School+GoToSchoolInRabbitHole+Definition", "work or school" },
            new string[] { "Sims3.Gameplay.ActiveCareer.ActiveCareers.PerformanceCareer+PerformerPerformForTips+Definition", "work or school" },
            new string[] { "Sims3.Gameplay.Objects.HobbiesSkills.Piano+PianistPerform+Definition", "performing" },
            new string[] { "Sims3.Gameplay.Objects.Miscellaneous.VelvetRopes+WatchDoor+Definition", "service role" },
            new string[] { "Sims3.Gameplay.Objects.Counters.BarProfessional+TendBar+Definition", "service role" },
            new string[] { "Sims3.Gameplay.Objects.Fishing.Fishing+Definition", "fishing" },
            new string[] { "Sims3.Gameplay.Objects.ReadBook+Definition", "reading" },
            new string[] { "Sims3.Gameplay.Objects.HobbiesSkills.Guitar+Watch+Definition", "watching" },
            new string[] { "Sims3.Gameplay.Abstracts.ShowVenue+AutonomouslyAttendShow+Definition", "watching" },
            new string[] { "Sims3.Gameplay.Situations.ThrowRice+Definition", "watching" },
        };
        foreach (string[] k in kept)
        {
            Check(NpcStallEndCore.Kind(k[0]) == k[1], "kind " + k[1] + ": " + k[0] + " (got " + NpcStallEndCore.Kind(k[0]) + ")");
            Check(D(false, 20, k[0], false, false, false) == NpcStallEndCore.kSkipKind, "allowed kind skipped: " + k[0]);
        }
        string catchDef = stalls[0];
        // household rule (Rodney 2026-12-19) through the call site's inputs: member, selected Sim, unknown scope
        for (int who = 0; who < 3; who++)
        {
            bool unknown = who == 2, selected = who == 1, member = who == 0;
            string n = who == 0 ? "household" : who == 1 ? "selected" : "unknown scope";
            Check(Site(unknown, selected, member, true, 1, false, 3.2) == Wait, n + " autonomous 3.2 h: waits");
            Check(Site(unknown, selected, member, true, 1, false, 11.9) == Wait, n + " autonomous 11.9 h: waits");
            Check(Site(unknown, selected, member, true, 1, false, 12.1) == End, n + " autonomous 12.1 h: ends");
            Check(Site(unknown, selected, member, true, 2, false, 12.1) == End, n + " partner of an autonomous social 12.1 h: ends");
            Check(Site(unknown, selected, member, true, 2, false, 11.9) == Wait, n + " partner of an autonomous social 11.9 h: waits");
            foreach (double h in new double[] { 3.2, 12.1, 500 })
            {
                Check(Site(unknown, selected, member, true, 3, true, h) != End, n + " ordered " + h + " h: never ends");
                Check(Site(unknown, selected, member, true, 3, false, h) != End, n + " child of an order (level only) " + h + " h: never ends");
                Check(Site(unknown, selected, member, true, 1, true, h) != End, n + " order at a lower level (flag only) " + h + " h: never ends");
                Check(Site(unknown, selected, member, false, 0, true, h) != End, n + " unreadable priority " + h + " h: never ends");
            }
        }
        Check(Site(false, false, false, true, 1, false, 2.9) == Wait, "NPC 2.9 h: waits");
        Check(Site(false, false, false, true, 1, false, 3.2) == End, "NPC autonomous 3.2 h: ends");
        Check(Site(false, false, false, true, 3, true, 3.2) == End, "NPC higher priority 3.2 h: ends as before");
        Check(Site(false, false, false, false, 0, false, 3.2) == End, "NPC unreadable priority 3.2 h: ends as before");
        Check(NpcStallEndCore.LimitFor(true, 24) == 24 && NpcStallEndCore.LimitFor(true, 3) == 12 && NpcStallEndCore.LimitFor(false, 3) == 3, "limits");
        Check(D(true, 20, catchDef, true, true, true, true) == NpcStallEndCore.kExempt, "ordered household wins over every other state");
        Check(D(true, 5, catchDef, false, false, true) == Wait, "household between 3 and 12 h: nothing counted");
        Check(D(true, 20, catchDef, false, false, true) == NpcStallEndCore.kTried, "household second time: no retry");
        Check(D(true, 20, kept[0][0], false, false, false) == NpcStallEndCore.kSkipKind, "household allowed kind: skipped");
        // linked partner (EA copies the exit reason to it): an NPC stalled 20 h with an ordered household partner is kept, with an NPC partner cut, with an unreadable link kept
        {
            Func<bool, bool, int, bool, int> L = (selfHh, selfOrd, link, linkOrd) =>
            {
                bool hh = selfHh, o = selfOrd;
                NpcStallEndCore.WithLink(link, linkOrd, ref hh, ref o);
                return NpcStallEndCore.Decide(hh, o, 20, 3, null, false, false, false, 0);
            };
            Check(L(false, false, NpcStallEndCore.kLinkPlayer, true) == NpcStallEndCore.kExempt, "NPC with ordered household partner: kept");
            Check(L(false, true, NpcStallEndCore.kLinkPlayer, false) == End, "NPC with autonomous household partner: ends (NPC's own order is not the player's)");
            Check(L(false, false, NpcStallEndCore.kLinkNpc, true) == End, "NPC with NPC partner: still cut");
            Check(L(false, true, NpcStallEndCore.kLinkNone, false) == End, "NPC without link: still cut");
            Check(L(false, false, NpcStallEndCore.kLinkUnreadable, false) == NpcStallEndCore.kExempt, "NPC with unreadable link: kept");
            Check(L(true, true, NpcStallEndCore.kLinkPlayer, false) == NpcStallEndCore.kExempt, "household own order with household partner: kept");
            Check(L(true, false, NpcStallEndCore.kLinkPlayer, true) == NpcStallEndCore.kExempt, "household partner's order keeps a household Sim's autonomous half");
            Check(L(false, false, NpcStallEndCore.kLinkPlayer, true) != End && NpcStallEndCore.Decide(true, false, 5, 3, null, false, false, false, 0) == Wait, "household partner: 12 h limit, not 3 h");
        }
        // busy (routing, rabbit hole, parented, role, baby or toddler) and outfit waits are left alone
        Check(D(false, 20, catchDef, true, false, false) == NpcStallEndCore.kSkipKind, "mid-route or busy: skipped");
        Check(D(false, 20, catchDef, false, true, false) == NpcStallEndCore.kSkipOutfit, "outfit wait: left to outfitwaitend");
        // never two cancels of one instance
        Check(D(false, 20, catchDef, false, false, true) == NpcStallEndCore.kTried, "second time: cancel did not take, no retry");
        // tuning bounds
        Check(NpcStallEndCore.Limit(0) == 3 && NpcStallEndCore.Limit(-1) == 3 && NpcStallEndCore.Limit(double.NaN) == 3 && NpcStallEndCore.Limit(5000) == 3, "bad tuning: 3 h");
        Check(NpcStallEndCore.Limit(0.2) == 1 && NpcStallEndCore.Limit(6) == 6, "tuning floor 1 h, else as set");
        Check(NpcStallEndCore.Decide(false, false, 5.9, 6, null, false, false, false, 0) == Wait && NpcStallEndCore.Decide(false, false, 6.1, 6, null, false, false, false, 0) == End, "custom 6 h mark");
        // progress
        Check(!NpcStallEndCore.Progress(true, 0.5f), "same head, within 1 m: no progress");
        Check(NpcStallEndCore.Progress(true, 1.5f), "moved: progress");
        Check(NpcStallEndCore.Progress(false, 0f), "new head: progress");
        Check(NpcStallEndCore.Kind(null) == null && NpcStallEndCore.Kind("") == null, "no name: no kind");
        // cleared outfit waits (cause 3 in OutfitWaitCore): only a live off-screen NPC past the mark, outside ChangeOutfit
        const int kCleared = 3, kOwn = 1;
        Check(NpcStallEndCore.EndClearedWait(true, 100, 50, true, false, kCleared, kCleared, false), "cleared wait ends");
        Check(!NpcStallEndCore.EndClearedWait(false, 100, 50, true, false, kCleared, kCleared, false), "switch off: kept");
        Check(!NpcStallEndCore.EndClearedWait(true, 40, 50, true, false, kCleared, kCleared, false), "before the mark: kept");
        Check(!NpcStallEndCore.EndClearedWait(true, 100, 50, false, false, kCleared, kCleared, false), "player Sim: kept");
        Check(!NpcStallEndCore.EndClearedWait(true, 100, 50, true, true, kCleared, kCleared, false), "on screen: kept");
        Check(!NpcStallEndCore.EndClearedWait(true, 100, 50, true, false, kOwn, kCleared, false), "own cause: outfitwaitend's, not this one");
        Check(!NpcStallEndCore.EndClearedWait(true, 100, 50, true, false, kCleared, kCleared, true), "inside ChangeOutfit: kept");
        // exhaustive: an ordered household interaction is never ended, whatever the other inputs
        int ends = 0;
        for (int m = 0; m < 64; m++)
            if (NpcStallEndCore.Decide(true, true, (m & 1) != 0 ? 20 : 1, (m & 2) != 0 ? 0 : 3, (m & 4) != 0 ? "sleep" : null, (m & 8) != 0, (m & 16) != 0, (m & 32) != 0, (m & 32) != 0 ? 1000 : 0) == End) ends++;
        Check(ends == 0, "ordered household never ended (" + ends + ")");
        // docs/998: the "did not take" verdict waits for the exit to play
        Check(NpcStallEndCore.Decide(false, false, 3.3, 3, null, false, false, true, 10) == Wait, "10 min after the cancel: still waiting, no verdict");
        Check(NpcStallEndCore.Decide(false, false, 3.5, 3, null, false, false, true, 29.9) == Wait, "29.9 min: still waiting");
        Check(NpcStallEndCore.Decide(false, false, 3.6, 3, null, false, false, true, 30) == NpcStallEndCore.kTried, "30 min with the same head: did not take");
        Check(NpcStallEndCore.Decide(false, false, 3.6, 3, null, true, false, true, 30) == NpcStallEndCore.kTried, "tried wins over busy (never cancelled twice)");
        Check(NpcStallEndCore.Decide(false, false, 3.6, 3, null, false, false, true, 5) != End, "never a second cancel inside the grace");
        Check(!NpcStallEndCore.SlowExit(true, false, 10) && NpcStallEndCore.SlowExit(true, false, 10.5) && NpcStallEndCore.SlowExit(true, false, 25), "slow exit: head left more than one pass after the cancel");
        Check(!NpcStallEndCore.SlowExit(true, true, 25) && !NpcStallEndCore.SlowExit(false, false, 25), "same head or no cancel: not a slow exit");
        Check(NpcStallEndCore.Name(End) == "ended" && NpcStallEndCore.Name(NpcStallEndCore.kTried) == "cancel did not take", "names");
        // npcstallfinished (docs/2004): the limit counts from EA's Finished flag (0x40) when it is set
        const int FNone = NpcStallEndCore.kFinNone, FHold = NpcStallEndCore.kFinHold, FCut = NpcStallEndCore.kFinCutAfter, FWould = NpcStallEndCore.kFinWould;
        Check(NpcStallEndCore.FinishedSet(0x40) && NpcStallEndCore.FinishedSet(0x40 | 0x200) && NpcStallEndCore.FinishedSet(-1), "Finished bit read alone and among others");
        Check(!NpcStallEndCore.FinishedSet(0) && !NpcStallEndCore.FinishedSet(0x200) && !NpcStallEndCore.FinishedSet(0x20) && !NpcStallEndCore.FinishedSet(0x80) && !NpcStallEndCore.FinishedSet(~0x40), "no Finished bit: not set (CanceledByScript, UserCanceled, ObjectInUse, every other bit)");
        Check(NpcStallEndCore.FinishedVerdict(true, false, 0, 3) == FNone && NpcStallEndCore.FinishedVerdict(false, false, 9, 3) == FNone, "flag never seen: cut as before, on or off");
        Check(NpcStallEndCore.FinishedVerdict(false, true, 0.1, 3) == FWould && NpcStallEndCore.FinishedVerdict(false, true, 50, 3) == FWould, "switch off: never held, only counted");
        // the BP cases: the cut came 0.1-0.2 h after the flag (band Jam stopwait, watcher wait up to 120 min)
        Check(NpcStallEndCore.FinishedVerdict(true, true, 0.1, 3) == FHold && NpcStallEndCore.FinishedVerdict(true, true, 0.2, 3) == FHold && NpcStallEndCore.FinishedVerdict(true, true, 2.0, 3) == FHold, "on: EA's exit tail held (0.1, 0.2, 2 h after the flag)");
        Check(NpcStallEndCore.FinishedVerdict(true, true, 3.0, 3) == FHold && NpcStallEndCore.FinishedVerdict(true, true, 3.01, 3) == FCut, "on: the limit from the flag, held at 3.0, cut past it (same <= as Decide)");
        Check(NpcStallEndCore.FinishedVerdict(true, true, 0.5, 0) == FHold && NpcStallEndCore.FinishedVerdict(true, true, 3.5, 0) == FCut && NpcStallEndCore.FinishedVerdict(true, true, 1.5, 0.5) == FCut, "on: the same tuning bounds as npcstallend (bad tuning = 3 h, never below 1 h)");
        // exhaustive: off never holds; a hold needs the flag; with the flag the hold ends once past the limit (bounded)
        int bad = 0;
        double[] hs = { 0, 0.1, 0.9, 1, 2.99, 3, 3.01, 5, 24, 999 };
        foreach (bool on in new bool[] { false, true })
            foreach (bool seen in new bool[] { false, true })
                foreach (double h in hs)
                {
                    int f = NpcStallEndCore.FinishedVerdict(on, seen, h, 3);
                    if (!on && f == FHold) bad++;
                    if (!seen && f != FNone) bad++;
                    if (on && seen && (f == FHold) != (h <= 3)) bad++;
                }
        Check(bad == 0, "verdict table (" + bad + ")");
        Console.WriteLine(sFails == 0 ? "npcstallend selftest: ok" : "npcstallend selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
