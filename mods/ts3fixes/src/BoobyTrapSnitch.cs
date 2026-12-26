using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ChildAndTeenUpdates;

namespace Ts3Fixes
{
    // boobytrapsnitch / boobytrapsnitchhh (docs/2149), default off. EA bug, verified in the decompile and with ilspycmd.
    //  Punishment.OnEnterSetBoobyTrapBroadcaster (a Sim walks into the broadcaster around a child or teen setting a booby trap or
    //  a stink bomb) applies the deviant behaviour and then means to end the broadcast, but tests the wrong field:
    //      if (mUsingBannedObjectBroadcaster != null) { mSetBoobyTrapBroadcaster.EndBroadcast(); mSetBoobyTrapBroadcaster = null; }
    //  (copied from OnEnterUsingBannedObjectBroadcaster). With no banned object in use the set-trap broadcaster stays live for the
    //  rest of the animation (non-looping SetTrap, the stink bomb's "LightStinkBombExit"), so every further Sim that walks in queues
    //  one more deviant behaviour (one more scold) and one more Snitch with its relationship loss. With a banned object in use, a
    //  second callback in the same pass reads the field it just nulled (NullReferenceException).
    //  Fix: a callback from a broadcaster that is no longer the current one is skipped; after EA's body, a caught prankster's
    //  current broadcaster is ended as the sibling does. Anything unexpected: EA's body as is.
    //  hh: the prankster in the active household (or selectable) needs boobytrapsnitchhh too.
    // Counters (fixes-10850): [10850] broadcasts ended after a catch, [10851] stale callbacks skipped, [10852] would (switch off,
    // or hh off for a household prankster): a stale callback EA applies again / throws on, or a catch after which EA leaves the
    // broadcaster live (read only), [10853] errors. BoobyTrapSnitchCheck("result") logs one line.
    // Forced repro: boobytrapsnitch-force (agent step boobytrapsnitch_force).
    public static partial class Fixes
    {
        static readonly FieldInfo sBtsOwner = typeof(Punishment).GetField("mOwner", kInstAll);
        static readonly FieldInfo sBtsCast = typeof(Punishment).GetField("mSetBoobyTrapBroadcaster", kInstAll);

        static void ApplyBoobyTrapSnitch()
        {
            if (sBtsOwner == null || sBtsCast == null) { AppliedLog().Add("Punishment.mOwner / mSetBoobyTrapBroadcaster: not found, boobytrapsnitch skipped"); return; }
            Patch(typeof(Punishment), "OnEnterSetBoobyTrapBroadcaster", typeof(BoobyTrapSnitchHook), "EnterHook", "EnterOrig");
        }

        public class BoobyTrapSnitchHook
        {
            public void EnterHook(Sim s, ReactionBroadcaster broadcaster)
            {
                Punishment self = (Punishment)(object)this;
                bool on = false;
                try
                {
                    Sim owner = sBtsOwner.GetValue(self) as Sim;
                    on = owner != null && ShortcutOn("boobytrapsnitch") && (ShortcutOn("boobytrapsnitchhh") || !IsPlayerDesc(owner.SimDescription));
                    bool current = broadcaster != null && object.ReferenceEquals(sBtsCast.GetValue(self), broadcaster);
                    if (BoobyTrapSnitchCore.SkipStale(current))
                    {
                        if (!on) PatchCounters()[10852]++;
                        else { PatchCounters()[10851]++; return; }
                    }
                }
                catch (Exception) { PatchCounters()[10853]++; on = false; }
                EnterOrig(s, broadcaster);  // EA's body, outside the try: its own exceptions reach the caller as before
                try
                {
                    Sim owner = sBtsOwner.GetValue(self) as Sim;
                    ReactionBroadcaster cur = sBtsCast.GetValue(self) as ReactionBroadcaster;
                    bool caught = owner != null && owner.HasExitReason(ExitReason.CanceledByScript);
                    if (BoobyTrapSnitchCore.EndAfter(caught, cur != null && object.ReferenceEquals(cur, broadcaster)))
                    {
                        if (!on) { PatchCounters()[10852]++; return; }  // EA leaves it live: the next Sim walking in is punished again
                        cur.EndBroadcast();
                        sBtsCast.SetValue(self, null);
                        PatchCounters()[10850]++;
                    }
                }
                catch (Exception) { PatchCounters()[10853]++; }
            }
            public void EnterOrig(Sim s, ReactionBroadcaster broadcaster) { } // receives Punishment.OnEnterSetBoobyTrapBroadcaster's original body
        }

        // 'result': one line "boobytrapsnitch result (switch on|off): would 10852=<n>, fixed 10850=<n>, skipped 10851=<n>, errors 10853=<n>",
        // also to ts3native.log (forced repro boobytrapsnitch-force).
        public static string BoobyTrapSnitchCheck(string op)
        {
            if (op != "result") return "boobytrapsnitch <result>";
            int[] c = PatchCounters();
            string line = "boobytrapsnitch result (switch " + (ShortcutOn("boobytrapsnitch") ? "on" : "off") + "): would 10852=" + c[10852]
                + ", fixed 10850=" + c[10850] + ", skipped 10851=" + c[10851] + ", errors 10853=" + c[10853];
            DiagLine(line);
            return line;
        }
    }
}
