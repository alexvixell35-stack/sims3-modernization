using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // kegleftover (tuning kKegLeftover, ON by default: it makes EA's own OnOver run where EA forgot it; docs/2540). EA bug
    // fix for every NPC party (NpcParty and its University subclasses); household guests get what EA's OnOver gives them.
    //
    // [verified, decompiled NpcParty / NpcJuiceKeggerParty / NpcBonfireParty / HouseParty, 1.67]
    //   1. NpcJuiceKeggerParty.OnHappening and NpcBonfireParty.OnHappening place a juice keg or a bonfire on the host lot;
    //      only their OnOver fades it out and destroys it. NpcParty calls OnOver only on the no-show path and in
    //      CheckIfGuestsNeedToGoHome once the end time is reached. Its two end states AllGuestsHaveLeft and AllHostsHaveLeft
    //      call OnStartedPartyFinishes and Exit, without the OnOver that HouseParty's identical end states call right after
    //      OnStartedPartyFinishes. A party that ends early (every guest left, or the hosts walked off) leaves the keg or the
    //      lit bonfire on the lot for good, and its guests miss OnOver's social-group influence. NpcParty.CleanUp does not
    //      touch the props either, so an Exit from Pulse's catch or a deleted host leaves them as well.
    //   2. Once the end time has passed, CheckIfGuestsNeedToGoHome calls OnOver on every pulse while stay-over guests linger,
    //      and each call gives those guests the influence again (AddSocialInfluence in six subclass overrides).
    // Fix: (a) after NpcParty.OnStartedPartyFinishes (private, called only by the two end states), run the party's OnOver
    //   once, the order HouseParty uses; (b) each of the six OnOver overrides that grant influence runs once per party;
    //   (c) after NpcParty.CleanUp, a keg or bonfire still set is faded out and destroyed the way OnOver does it.
    // Counters: [13400] OnOver run at an early end, [13401] props removed at CleanUp, [13402] repeat OnOver skipped,
    // [13403] errors. Would (switch off at runtime, EA's code runs; hooks still installed when on at load, same read-only
    // detection as the on path): [14150] early end without OnOver, [14151] prop still held at CleanUp, [14152] repeat OnOver
    // (the party list is our own bookkeeping, also kept while off). Check: KegLeftoverCheck (KegLeftoverChecks.cs).
    public static partial class Fixes
    {
        const int kKloEnd = 13400, kKloProp = 13401, kKloRepeat = 13402, kKloErrors = 13403;
        const int kKloWouldEnd = 14150, kKloWouldProp = 14151, kKloWouldRepeat = 14152;
        static readonly FieldInfo sKloKeg = typeof(NpcJuiceKeggerParty).GetField("mKeg", kAnyAll);
        static readonly FieldInfo sKloFire = typeof(NpcBonfireParty).GetField("mBonfire", kAnyAll);
        static readonly List<Situation> sKloOver = new List<Situation>();  // parties whose guarded OnOver ran (few at a time)

        static void ApplyKegLeftover()
        {
            if (!ShortcutOn("kegleftover")) return;
            if (sKloKeg == null || sKloFire == null) { AppliedLog().Add("kegleftover: mKeg / mBonfire not found, not patched"); return; }
            Patch(typeof(NpcParty), "OnStartedPartyFinishes", Type.EmptyTypes, typeof(KloHook), "FinishHook", "FinishOrig");
            Patch(typeof(NpcParty), "CleanUp", Type.EmptyTypes, typeof(KloHook), "CleanHook", "CleanOrig");
            Patch(typeof(NpcJuiceKeggerParty), "OnOver", Type.EmptyTypes, typeof(KloHook), "KegOver", "KegOverOrig");
            Patch(typeof(NpcBonfireParty), "OnOver", Type.EmptyTypes, typeof(KloHook), "FireOver", "FireOverOrig");
            Patch(typeof(NpcTailgatingParty), "OnOver", Type.EmptyTypes, typeof(KloHook), "TailOver", "TailOverOrig");
            Patch(typeof(NpcVictoryParty), "OnOver", Type.EmptyTypes, typeof(KloHook), "WinOver", "WinOverOrig");
            Patch(typeof(NpcVideoGameLANParty), "OnOver", Type.EmptyTypes, typeof(KloHook), "LanOver", "LanOverOrig");
            Patch(typeof(NpcMasqueradeBallParty), "OnOver", Type.EmptyTypes, typeof(KloHook), "MaskOver", "MaskOverOrig");
        }

        // Pure (also used by the check): should a guarded OnOver run? Only the first call per party while the switch is on.
        internal static bool KloRunOver(bool on, bool alreadyOver) { return !on || !alreadyOver; }

        static bool KloIsOver(Situation p) { return sKloOver.Contains(p); }

        // True when this OnOver call is a repeat to skip (switch on); otherwise records the party as over. Off: a repeat is
        // counted as would and EA's OnOver runs.
        static bool KloSkip(object self)
        {
            Situation p = self as Situation;
            if (p == null) return false;
            bool over = KloIsOver(p);
            if (!over)
            {
                sKloOver.RemoveAll(delegate (Situation s) { return s == null || s.SituationExited; });
                sKloOver.Add(p);
            }
            bool on = ShortcutOn("kegleftover");
            if (KloRunOver(on, over)) { if (over) PatchCounters()[kKloWouldRepeat]++; return false; }
            PatchCounters()[kKloRepeat]++;
            return true;
        }

        // Read-only: the party still holds a keg / bonfire that is in the world.
        static bool KloHeld(object party, FieldInfo f)
        {
            IGameObject o = f.GetValue(party) as IGameObject;
            return o != null && !o.HasBeenDestroyed;
        }

        // EA's OnOver tail for the prop: FadeOut(yield: false), then Destroy.
        static bool KloRemove(object party, FieldInfo f)
        {
            IGameObject o = f.GetValue(party) as IGameObject;
            if (o == null) return false;
            f.SetValue(party, null);
            if (o.HasBeenDestroyed) return false;
            o.FadeOut(false);
            o.Destroy();
            return true;
        }

        public class KloHook
        {
            public void FinishHook()
            {
                FinishOrig();
                NpcParty p = (NpcParty)(object)this;
                if (KloIsOver(p)) return;
                if (!ShortcutOn("kegleftover")) { PatchCounters()[kKloWouldEnd]++; return; }
                try { PatchCounters()[kKloEnd]++; p.OnOver(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKloErrors]++; }
            }
            public void FinishOrig() { }  // the original

            public void CleanHook()
            {
                CleanOrig();
                NpcParty p = (NpcParty)(object)this;
                sKloOver.Remove(p);
                try
                {
                    bool held = (p is NpcJuiceKeggerParty && KloHeld(p, sKloKeg)) || (p is NpcBonfireParty && KloHeld(p, sKloFire));
                    if (!held) return;
                    if (!ShortcutOn("kegleftover")) { PatchCounters()[kKloWouldProp]++; return; }
                    int n = 0;
                    if (p is NpcJuiceKeggerParty && KloRemove(p, sKloKeg)) n++;
                    if (p is NpcBonfireParty && KloRemove(p, sKloFire)) n++;
                    PatchCounters()[kKloProp] += n;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKloErrors]++; }
            }
            public void CleanOrig() { }  // the original

            public void KegOver() { if (!KloSkip(this)) KegOverOrig(); }
            public void KegOverOrig() { }  // the original
            public void FireOver() { if (!KloSkip(this)) FireOverOrig(); }
            public void FireOverOrig() { }  // the original
            public void TailOver() { if (!KloSkip(this)) TailOverOrig(); }
            public void TailOverOrig() { }  // the original
            public void WinOver() { if (!KloSkip(this)) WinOverOrig(); }
            public void WinOverOrig() { }  // the original
            public void LanOver() { if (!KloSkip(this)) LanOverOrig(); }
            public void LanOverOrig() { }  // the original
            public void MaskOver() { if (!KloSkip(this)) MaskOverOrig(); }
            public void MaskOverOrig() { }  // the original
        }
    }
}
