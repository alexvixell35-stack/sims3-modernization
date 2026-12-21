using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // buffanimstale / buffanimstalehh (tunings kBuffAnimStale / kBuffAnimStaleHousehold, off by default; docs/2113). EA bug
    // fix [verified, ilspycmd]: BuffSoCold, BuffHaunted and BuffTooSpicy queue a Buff.PlayBuffApplicationAnimation with
    // AddNext in OnAddition and build the buff's state in its pre/post animation callbacks (SoCold: hidden ImmuneToFire trait
    // and four icicle/frost VFX; Haunted: spawns the urn ghost and locks its Social motive; TooSpicy: ear smoke, mouth flame,
    // an alarm on mOwner). OnRemoval tears that state down. PlayBuffApplicationAnimation.Run calls the callbacks with no test
    // that the buff is still on the Sim, so a removal while the animation waits in the queue (a hug, ToddlerHug or the
    // Medical warm-up removes SoCold, a timeout, an LTR change removes Haunted) is followed by the callback: the Sim keeps the
    // icicles and fire immunity for good, the ghost stays spawned, TooSpicy throws on the nulled mOwner.
    // Fix: when the queued instance is no longer the one the Sim's BuffManager holds for that buff, the hook drops the
    // callbacks before EA's Run (the animation still plays). Only the three buffs above: BuffSpicy's late callback re-adds a
    // shape multiplier its OnRemoval already took away, so skipping it would unbalance it (left to EA; docs/2113 §3).
    // The hidden trait is saved Sim data, so household, selected and unknown-scope Sims need buffanimstalehh. The hook is
    // installed only when one of the switches is on at load.
    //
    // Counters: [10250] callbacks dropped (non-household), [10251] dropped (household, buffanimstalehh), [10252] household
    // Sim left to EA (buffanimstalehh off), [10253] errors, [16120] would-fix (both switches off at run time, EA runs the
    // stale callbacks; repro buffanimstale-forced).
    public static partial class Fixes
    {
        static FieldInfo sBasPre, sBasPost;

        static void ApplyBuffAnimStale()
        {
            if (!BuffAnimStaleCore.Install(Instantiator.kBuffAnimStale, Instantiator.kBuffAnimStaleHousehold)) return;
            sBasPre = typeof(Buff.PlayBuffApplicationAnimation).GetField("mPreAnimationCallback", BindingFlags.Instance | BindingFlags.NonPublic);
            sBasPost = typeof(Buff.PlayBuffApplicationAnimation).GetField("mPostAnimationCallback", BindingFlags.Instance | BindingFlags.NonPublic);
            if (sBasPre == null || sBasPost == null) { AppliedLog().Add("buffanimstale: callback fields not found"); return; }
            bool ok = Patch(typeof(Buff.PlayBuffApplicationAnimation), "Run", Type.EmptyTypes, typeof(BasHook), "RunHook", "RunOrig");
            if (!ok) AppliedLog().Add("buffanimstale: PlayBuffApplicationAnimation.Run not patched");
        }

        public static string BuffAnimStaleCheck(string what)
        {
            int[] c = PatchCounters();
            return "buffanimstale " + what + ": hook=" + EpSwapCount(typeof(BasHook)) + "/1 switch=" + (ShortcutOn("buffanimstale") ? 1 : 0)
                + " hh=" + (ShortcutOn("buffanimstalehh") ? 1 : 0) + " dropped=" + c[10250] + " droppedhh=" + c[10251]
                + " hhleft=" + c[10252] + " would=" + c[16120] + " errors=" + c[10253];
        }

        static bool BasListed(BuffNames g) { return g == BuffNames.SoCold || g == BuffNames.Haunted || g == BuffNames.TooSpicy; }

        static void BasBeforeRun(Buff.PlayBuffApplicationAnimation ii, bool on, bool onHh)
        {
            BuffManager bm = ii.Manager;
            BuffInstance bi = ii.Instance;
            if (bm == null || bi == null) return;
            Sim actor = bm.Actor;
            bool hh = IsPlayerSim(actor);
            bool listed = BasListed(bi.Guid), current = (object)bm.GetElement(bi.Guid) == (object)bi;
            bool hasCb = sBasPre.GetValue(ii) != null || sBasPost.GetValue(ii) != null;
            int v = BuffAnimStaleCore.Decide(on, onHh, hh, listed, current, hasCb);
            if (v == BuffAnimStaleCore.kHhLeft) { PatchCounters()[10252]++; return; }
            if (v != BuffAnimStaleCore.kDrop)
            {
                // would-fix: the switches off, the same read-only detection still sees the stale callbacks (EA runs them)
                if (!on && !onHh && BuffAnimStaleCore.Decide(true, true, hh, listed, current, hasCb) == BuffAnimStaleCore.kDrop) PatchCounters()[16120]++;
                return;
            }
            sBasPre.SetValue(ii, null);
            sBasPost.SetValue(ii, null);
            PatchCounters()[hh ? 10251 : 10250]++;
        }

        public class BasHook
        {
            public bool RunHook()
            {
                try { BasBeforeRun((Buff.PlayBuffApplicationAnimation)(object)this, ShortcutOn("buffanimstale"), ShortcutOn("buffanimstalehh")); }
                catch (Exception) { PatchCounters()[10253]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives PlayBuffApplicationAnimation.Run's original body
        }
    }
}
