using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bathtwin / bathtwinhh (docs/953, default off). A Sim walking to a toilet, sink, shower or bath whose room went
    // private on the way (somebody showers, bathes or uses the toilet there) stands at the door until standwaitlocked
    // (docs/686 §7) ends the wait the game's way: the route fails and the action is dropped. Its need is still there, so
    // it picks again on a later autonomy pass (often the same busy room once privacy ends), while a second bathroom of
    // the house stood free the whole time. EA's own substitution (SimQueue.TryReplacementInteraction) runs only in a
    // line, never for a privacy lock.
    // Fix: at standwaitlocked's give-up, the same interaction definition on the best free object of the same kind
    // (lineswitch's search: not the locked one, no user, no line, nobody else heading there, its test passes, a plan
    // to it works, nearest first) is pushed as a continuation, so the Sim walks on to it as soon as the failed route
    // ends. Kinds: lineswitch's toilet / sink / shower / bath, plus AllInOneBathroom (its use) and SonicShower (quickie
    // and power cleanse), which lineswitch leaves out (BathTwinCore.Kind). A door the player locked fails the plan and is never crossed; a player's order is never redirected (the game
    // never privacy-locks one, and HhDirected keeps it anyway). Nothing is teleported, no lock opens.
    // Scope: bathtwin for NPCs, bathtwinhh for household and selected Sims as well. Off = compare mode ("would").
    // Counters 6190-6199. Check: BathTwinCheck.
    public static partial class Fixes
    {
        const int kBtwSent = 6190, kBtwWould = 6191, kBtwExempt = 6192, kBtwNoFree = 6193, kBtwOrder = 6194, kBtwErrors = 6195, kBtwGiveUps = 6196;
        static string sBtwLast = "", sBtwLastError = "";

        // From SwlCycle, when standwaitlocked ends a privacy-locked wait (the route is about to fail).
        static void BtwGiveUp(Sim sim)
        {
            try
            {
                if (sim == null || sim.InteractionQueue == null) return;
                InteractionInstance ia = sim.InteractionQueue.GetCurrentInteraction() ?? sim.InteractionQueue.TransitionInteraction;
                GameObject t = ia == null ? null : ia.Target as GameObject;
                Type kind = t == null ? null : LswKind(t, ia);
                int k = t == null ? BathTwinCore.kKindNone
                    : BathTwinCore.Kind(kind != null && LswGroup(kind) == UnseenSkipCore.kGroupBath, t is AllInOneBathroom, t is SonicShower, ia.GetType().Name);
                if (k == BathTwinCore.kKindAllInOne) kind = typeof(AllInOneBathroom);
                else if (k == BathTwinCore.kKindSonic) kind = typeof(SonicShower);
                bool facility = k != BathTwinCore.kKindNone;
                bool human = LswHuman(sim), auto = ia != null && !HhDirected(ia);
                int[] c = PatchCounters();
                if (facility) c[kBtwGiveUps]++;
                InteractionInstance repl = null;
                GameObject to = null;
                if (facility && human && auto)
                {
                    LswWait w = new LswWait();
                    w.Ia = ia; w.Target = t; w.Start = SimClock.CurrentTicks;
                    bool refused;
                    to = LswFind(sim, w, kind, true, out repl, out refused);
                    if (to != null && to.RoomId == t.RoomId) { to = null; repl = null; }  // the locked room itself
                }
                int d = BathTwinCore.Decide(ShortcutOn("bathtwin"), ShortcutOn("bathtwinhh") || !IsPlayerSim(sim), facility, human, auto, to != null);
                switch (d)
                {
                    case BathTwinCore.kNone: return;
                    case BathTwinCore.kOrder: c[kBtwOrder]++; return;
                    case BathTwinCore.kNoFree: c[kBtwNoFree]++; return;
                    case BathTwinCore.kExempt: c[kBtwExempt]++; return;
                    case BathTwinCore.kWould: c[kBtwWould]++; BtwLine("would send", sim, t, to); return;
                }
                sim.InteractionQueue.PushAsContinuation(repl, false);
                repl.WasInUse = true;  // as EA's own substitution and lineswitch: the object it waited for was taken
                c[kBtwSent]++;
                BtwLine("sent", sim, t, to);
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                PatchCounters()[kBtwErrors]++;
                sBtwLastError = "bathtwin: error: " + e.GetType().Name + ": " + e.Message;
                DiagLine(sBtwLastError);
            }
        }

        static void BtwLine(string what, Sim sim, GameObject from, GameObject to)
        {
            sBtwLast = "bathtwin: " + what + ": " + BuWho(sim) + " " + sim.FullName + ", " + from.GetType().Name + " in a private room -> " + to.GetType().Name
                + " (" + (to.Level == from.Level ? "same level" : "level " + to.Level) + ", " + (to.Position - sim.Position).Length().ToString("0.0") + " m)";
            if (ShortcutOn("lineswitchlog") || ShortcutOn("standwaitlog")) DiagLine(sBtwLast);
        }

        static string BtwCounters()
        {
            int[] c = PatchCounters();
            return "bathtwin: privacy give-ups at a bathroom fixture " + c[kBtwGiveUps] + ", sent to a free twin " + c[kBtwSent] + ", would, off " + c[kBtwWould] + ", household exempt " + c[kBtwExempt]
                + ", no free twin " + c[kBtwNoFree] + ", player's order kept " + c[kBtwOrder] + ", errors " + c[kBtwErrors]
                + (sBtwLast.Length > 0 ? "; last: " + sBtwLast : "") + (sBtwLastError.Length > 0 ? "; " + sBtwLastError : "");
        }

        // BathTwinCheck: run = the rules with controls (read-only); anything else = counters and the last line.
        public static object BathTwinCheck(string what)
        {
            try
            {
                if (what == "run")
                {
                    bool fix = BathTwinCore.Decide(true, true, true, true, true, true) == BathTwinCore.kGo;
                    bool off = BathTwinCore.Decide(false, true, true, true, true, true) == BathTwinCore.kWould;
                    bool ctl = BathTwinCore.Decide(true, true, true, true, false, true) == BathTwinCore.kOrder
                        && BathTwinCore.Decide(true, false, true, true, true, true) == BathTwinCore.kExempt
                        && BathTwinCore.Decide(true, true, true, true, true, false) == BathTwinCore.kNoFree
                        && BathTwinCore.Decide(true, true, false, true, true, true) == BathTwinCore.kNone
                        && BathTwinCore.Kind(false, true, false, "UseAllInOneBathroom") == BathTwinCore.kKindAllInOne
                        && BathTwinCore.Kind(false, false, true, "PowerCleanse") == BathTwinCore.kKindSonic
                        && BathTwinCore.Kind(false, true, false, "PutOutSelf") == BathTwinCore.kKindNone;
                    bool on = ShortcutOn("bathtwin");
                    return "BathTwinCheck run: verdict " + (on ? (fix ? "FIXED" : "BROKEN") : (off ? "BROKEN" : "?")) + ", controls ok=" + ctl + "; " + BtwCounters();
                }
                return BtwCounters();
            }
            catch (Exception e) { return "BathTwinCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
