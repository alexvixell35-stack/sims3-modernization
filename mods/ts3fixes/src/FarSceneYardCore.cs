using System;

namespace Ts3Fixes
{
    // Game-independent rules of farsceneyard (F12 home-lot scenes of the far-Sim liveness design, 2026-12-18; game side
    // FarSceneYard.cs). No game types: offline selftest tools/selftest/farsceneyard. Real time in microseconds, distances in cm.
    // A yard scene is a farscene (F2) scene on an NPC home that is loaded in: it shares F2's list, cap (4), gap (5 s), fade test,
    // give-up and save flush; these rules only add which home, which resident, which spot, and what happens when the home clouds
    // again under a scene Sim.
    public sealed class FarSceneYardCore
    {
        public const int kMaxYard = 2;                    // yard scenes at once, inside farscene's 4 [guess, tuned in week 2]
        public const int kFromH = 8, kToH = 20;           // yard hours, game clock [guess: nobody waters plants at 3 h; tuned in week 2]
        public const long kHandUs = 30000000, kHandMaxUs = 120000000;   // a hidden Sim left to the clouding take: shown unseen after 30 s, at most 120 s
        public const long kAfterUs = 300000000;           // a shown yard Sim is watched (read only) for 5 real min, for the re-cloud count
        public const int SScene = 0, SHanded = 1, SAfter = 2;
        public const int HWait = 0, HGone = 1, HBack = 2, HShow = 3;
        // K: triggers, refused by the build budget, no resident, no hidden build spot, built hidden, moved into the yard, no yard
        // spot, shown (the F2 fade began), ended in F2 (gave up, lost or player before a fade), home clouding again under a scene
        // Sim (recloud), hidden Sims left to the clouding take (handed), gone after that (retaken), back to the scene (the home
        // stayed in), shown after the hand-off wait (unseen), shown at its limit on screen (must be 0), household scope reached
        // (must be 0), settled close samples with no ready NPC home in view, EA's low-detail flag cleared on a hidden yard Sim, visitors
        // offered to F2 first on their own lot, handed Sims shown at a save or switch-off, errors
        public const int Triggers = 0, Budget = 1, NoCand = 2, NoSpot = 3, Built = 4, Moved = 5, NoPlace = 6, Shown = 7, Ended = 8,
            ReCloud = 9, Handed = 10, ReTaken = 11, Back = 12, HandShown = 13, HandSeen = 14, Player = 15, NoHome = 16, LodCleared = 17,
            Visitors = 18, Flushed = 19, Errors = 20, kK = 21;
        public static readonly string[] kName = { "triggers", "budget", "nocand", "nospot", "built", "moved", "noplace", "shown", "ended",
            "recloud", "handed", "retaken", "back", "handshown", "handseen", "player", "nohome", "lodcleared", "visitors", "flushed", "errors" };
        public readonly long[] K = new long[kK];

        // the home is loaded and nobody is clouding or paging it (the desim return's own tests, read only): not out, no page-out
        // running or queued, the clouding machine live, not in the sliced page-in pipeline, not under a page-in check
        // mutant: ["a home that is out", "!isOut && ", ""]
        // mutant: ["a home being clouded", "!busy && ", ""]
        // mutant: ["a half-loaded home", "!pipeline && ", ""]
        public static bool LotReady(bool isOut, bool busy, bool live, bool pipeline, bool checking)
        {
            return !isOut && !busy && live && !pipeline && !checking;
        }

        // an NPC home for a yard scene: residential, a household that is not the active one, loaded and quiet, no household-scope
        // Sim on the lot (a visit of the player stays EA's)
        // mutant: ["the active household's home", "!activeHome && ", ""]
        // mutant: ["a home with a household Sim on it", "&& !hhOnLot", ""]
        // mutant: ["a lot without a household", "residential && hasHousehold && ", "residential && "]
        public static bool HomeOk(bool residential, bool hasHousehold, bool activeHome, bool ready, bool hhOnLot)
        {
            return residential && hasHousehold && !activeHome && ready && !hhOnLot;
        }

        // mutant: ["yard scenes at night", "h >= kFromH && h < kToH", "true"]
        public static bool HourOk(float h) { return h >= kFromH && h < kToH; }

        // design F12: a settled close view, not held, a ready NPC home in view in yard hours with fewer than 2 NPC Sims on screen
        // mutant: ["a busy yard triggers", "onScreen < FarSceneCore.kFewOnScreen", "true"]
        // mutant: ["triggers while held", "&& !held", ""]
        public static bool Trigger(bool settled, bool close, bool held, bool home, bool hourOk, int onScreen)
        {
            return settled && close && !held && home && hourOk && onScreen < FarSceneCore.kFewOnScreen;
        }

        // a new yard scene: farscene's own limits (MayCast) and at most kMaxYard of ours among them
        // mutant: ["no yard cap", "yard < kMaxYard", "true"]
        public static bool MayCast(bool sceneMay, int yard) { return sceneMay && yard < kMaxYard; }

        // residents only: a far record or a return-list entry whose home is this lot, no Sim now, not household scope, F2's age,
        // no role or service, not woken by the floor or the crowd
        // mutant: ["a stranger cast onto a home", "livesHere && ", ""]
        // mutant: ["household scope cast", "&& !player", ""]
        // mutant: ["a resident with a Sim built twice", "&& !hasSim", ""]
        public static bool Resident(bool livesHere, bool hasSim, bool player, bool ageOk, bool odd, bool taken)
        {
            return livesHere && !hasSim && !player && ageOk && !odd && !taken;
        }

        // design F2 step 4 on a home: F2's spot rule (on the lot, not the active home, 2-6 m from the object, 3 m from household
        // Sims) and an outdoor spot (yard or porch)
        // mutant: ["an indoor spot", "outdoor && ", ""]
        public static bool SpotOk(bool onLot, bool outdoor, bool activeHome, int objCm, int hhCm)
        {
            return outdoor && FarSceneCore.SpotOk(onLot, activeHome, objCm, hhCm);
        }

        // a hidden yard Sim still in F2's hands: the home is clouding again (not ready) or an unload take holds the Sim = leave
        // it to the existing take, untouched
        // mutant: ["kept while the home clouds", "!lotReady || unloadTake", "unloadTake"]
        public static bool HandOff(bool hidden, bool lotReady, bool unloadTake) { return hidden && (!lotReady || unloadTake); }

        // one frame of a handed Sim: gone = the take (or the stub) destroyed it; back = the home stayed in and no take holds it;
        // after kHandUs shown when off screen, at kHandMaxUs shown anyway (vanilla: a visible Sim); else wait
        // mutant: ["never shown after the hand-off", "ageUs >= kHandMaxUs || (ageUs >= kHandUs && !onScreen)", "false"]
        // mutant: ["shown on screen before the limit", "(ageUs >= kHandUs && !onScreen)", "ageUs >= kHandUs"]
        // mutant: ["back while a take holds it", "lotReady && !unloadTake", "lotReady"]
        public static int HandStep(bool gone, bool lotReady, bool unloadTake, long ageUs, bool onScreen)
        {
            if (gone) return HGone;
            if (lotReady && !unloadTake) return HBack;
            if (ageUs >= kHandMaxUs || (ageUs >= kHandUs && !onScreen)) return HShow;
            return HWait;
        }

        // F12 bullet 2: a visitor the unload took from this community lot (a clouding take whose kept spot lies on it) comes back
        // first in an F2 scene there
        // mutant: ["any clouding take offered", "noPlaceholder && spotOnLot", "noPlaceholder"]
        public static bool VisitorBack(bool noPlaceholder, bool spotOnLot, bool idle, bool taken)
        {
            return noPlaceholder && spotOnLot && idle && !taken;
        }

        public void Clear() { Array.Clear(K, 0, kK); }

        // fixed names, read by the tour (tools/harness/queues/farsim-live-yard-1218-sv-ea169.json)
        public string Line(string why, int live, int handed)
        {
            string l = "farsceneyard: " + why + " live=" + live + " handed=" + handed;
            for (int i = 0; i < kK; i++) l += " " + kName[i] + "=" + K[i];
            return l;
        }
    }
}
