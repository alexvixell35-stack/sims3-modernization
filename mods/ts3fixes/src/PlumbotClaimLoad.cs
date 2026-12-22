using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // plumbotclaimload (tuning kPlumbotClaimLoad, ON by default: it restores EA's intended behavior; docs/2195).
    // Two more saved event listeners that nothing registers again after a save is loaded (LoadRelisten.cs shape).
    //
    // 1. Plumbot face [verified, decompiled OccultRobot / MoodManager / OccultManager]
    //    OccultRobot.SetupSimHandlers (called for every Sim at startup through OccultManager.SetupSimHandlers) subscribes
    //    MoodManager.RobotMoodChanged and registers the kLeftConversation listener only when
    //    "mLeaveConversationListener == null". The listener field is saved; RobotMoodChanged is [Persistable(false)].
    //    After a load the field is set, so EA's block is skipped: the Plumbot's face effect no longer follows its mood and
    //    does not go back to the mood face after a conversation.
    //    Fix: a swap of OccultRobot.SetupSimHandlers. Before EA's body a saved listener that this session's tracker does
    //    not hold is dropped from the field, so EA's own block runs and makes both subscriptions again.
    // 2. Unique object claim [verified, decompiled UniqueObject]
    //    UniqueObject.Claim (World Adventures rewards such as Pangu's Axe) registers a kSimDied listener on the claimant;
    //    its callback hands the claim to another household member when the claimant dies. The listener is a saved field
    //    and no load-time code registers it, so after a load a dead claimant keeps the claim.
    //    Fix: when the world has finished loading, each claimed unique object whose saved listener is not in the tracker
    //    gets it registered again with EA's own EventTracker.AddListener(EventListener). Done at world-load-finished and
    //    not in the object's startup because the listener is filed under the claimant's object id (EventListener.Key),
    //    which needs the claimant Sim in the world; a listener whose claimant is not in the world is left alone.
    // The swap and the world-load handler go in only when the switch is on at load. All Sims, household included: EA's
    // own logic, no teleport, fake or save change.
    // Counters: [29400] Plumbot handlers set up again, [29401] claim listeners registered again, [29402] would (dead
    // listener seen with the switch off, left dead), [29403] errors. Check: PlumbotClaimLoadChecks.cs.
    public static partial class Fixes
    {
        const int kPclRobot = 29400, kPclClaim = 29401, kPclWould = 29402, kPclErrors = 29403;
        static readonly FieldInfo sPclRobotListener = typeof(OccultRobot).GetField("mLeaveConversationListener", kInstAll);
        static readonly FieldInfo sPclClaimListener = typeof(UniqueObject).GetField("mEventListener", kInstAll);

        static void ApplyPlumbotClaimLoad()
        {
            if (!ShortcutOn("plumbotclaimload")) return;
            if (sPclRobotListener != null) Patch(typeof(OccultRobot), "SetupSimHandlers", typeof(PclRobotHook), "SetupHook", "SetupOrig");
            else PatchCounters()[kPclErrors]++;
            if (sPclClaimListener == null) { PatchCounters()[kPclErrors]++; return; }
            World.OnWorldLoadFinishedEventHandler -= PclWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += PclWorldLoaded;
        }

        static void PclWorldLoaded(object sender, EventArgs e) { PclClaimPass(); }

        // A claim listener can be registered again only when it files under its claimant (a key of 0 would file it under
        // "any Sim", and EA's callback removes itself on the first death it sees).
        internal static bool PclClaimReady(bool stale, ulong key) { return stale && key != 0; }

        // Every claimed unique object in the world. Returns how many dead claim listeners it saw.
        internal static int PclClaimPass()
        {
            int[] c = PatchCounters();
            int seen = 0;
            try
            {
                bool on = ShortcutOn("plumbotclaimload");
                foreach (UniqueObject o in Sims3.Gameplay.Queries.GetObjects<UniqueObject>())
                {
                    if (o == null || o.HasBeenDestroyed || !o.Claimed) continue;
                    EventListener saved = sPclClaimListener.GetValue(o) as EventListener;
                    if (!PclClaimReady(LrStale(saved), saved == null ? 0 : saved.Key)) continue;
                    seen++;
                    int r = LrReadd(saved, on);
                    if (r == kLrReadded) c[kPclClaim]++;
                    else if (r == kLrWould) c[kPclWould]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPclErrors]++; }
            return seen;
        }

        public class PclRobotHook
        {
            public void SetupHook()
            {
                bool stale = false, on = false;
                int[] c = PatchCounters();
                try
                {
                    stale = LrStale(sPclRobotListener.GetValue(this) as EventListener);
                    on = stale && ShortcutOn("plumbotclaimload");
                    if (on) sPclRobotListener.SetValue(this, null);   // EA's "== null" block below makes both subscriptions again
                    else if (stale) c[kPclWould]++;
                }
                catch (Exception) { c[kPclErrors]++; }
                SetupOrig();
                if (on && sPclRobotListener.GetValue(this) != null) c[kPclRobot]++;
            }
            public void SetupOrig() { } // the original
        }
    }
}
