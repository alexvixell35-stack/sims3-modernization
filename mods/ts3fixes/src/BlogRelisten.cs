using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // blogrelisten / blogrelistenhh (tuning kBlogRelisten / kBlogRelistenHousehold, both default off; docs/2116).
    // EA bug [verified, decompiled SocialNetworkingSkill]: AddEventListeners (run by InitBlogApp when the blog app opens)
    // returns early when the instance field sBlogAppEventListener is set. That field is saved with the skill (no
    // Persistable(false), unlike EA's other listener holders), while EventTracker is rebuilt empty at every world start.
    // After a save is loaded the field is set and nothing is registered, and nothing registers it again: no "Gotta Blog
    // About" moodlet from blog topics, and the blog donation money (paid only in the kGetMailSuccess listener) never
    // comes, while Mailbox keeps mailing a donation letter each day. EA's ClearCloneData nulls the same field for clones.
    // Fix (switch on): when the saved listener object has no kGetMailSuccess registration in this session, it is dropped
    // so EA's own AddEventListeners registers it again (same listener code, same topics). Checked when the blog app opens
    // (AddEventListeners) and at Mailbox's daily donation roll (MailADonation, which then registers right away).
    // Scope: bloggers are household Sims, and the fix pays household money, so they need blogrelistenhh
    // (HhSharedCore.Scope rules, BlogRelistenCore.Decide). Swapped only when either switch is on at load (ApplyTuned).
    // Counters 10300-10304 (block 10300-10349): [10300] stale listeners dropped (go), [10301] of them registered at the
    // donation roll, [10302] exempt (household blogger, blogrelistenhh off), [10303] would (switches off), [10304] errors.
    public static partial class Fixes
    {
        const int kBrGo = 10300, kBrMail = 10301, kBrExempt = 10302, kBrWould = 10303, kBrErrors = 10304;
        static readonly FieldInfo sBrListener = typeof(SocialNetworkingSkill).GetField("sBlogAppEventListener", kInstAll);
        static readonly FieldInfo sBrTracker = typeof(EventTracker).GetField("mListeners", kInstAll);
        static bool sBrPatched;

        static void ApplyBlogRelisten()
        {
            if (!Instantiator.kBlogRelisten && !Instantiator.kBlogRelistenHousehold) return;
            if (sBrListener == null || sBrTracker == null) { AppliedLog().Add("blogrelisten: SocialNetworkingSkill.sBlogAppEventListener / EventTracker.mListeners not found, not patched"); return; }
            Patch(typeof(SocialNetworkingSkill), "AddEventListeners", typeof(BlrHook), "AddHook", "AddOrig");
            Patch(typeof(SocialNetworkingSkill), "MailADonation", typeof(BlrHook), "MailHook", "MailOrig");
            sBrPatched = true;
        }

        public static string BlogRelistenCheck(string what)
        {
            int[] c = PatchCounters();
            return "blogrelisten " + what + ": patched=" + (sBrPatched ? 1 : 0) + " hooks=" + EpSwapCount(typeof(BlrHook)) + "/2"
                + " switch=" + (ShortcutOn("blogrelisten") ? 1 : 0) + " hh=" + (ShortcutOn("blogrelistenhh") ? 1 : 0)
                + " dropped=" + c[kBrGo] + " atmail=" + c[kBrMail] + " exempt=" + c[kBrExempt] + " would=" + c[kBrWould] + " errors=" + c[kBrErrors];
        }

        // Is the listener object registered for kGetMailSuccess in this session's EventTracker? (EA registers that event
        // first, with no actor, so the key-0 list holds it; every key is scanned anyway.)
        static bool BrRegistered(object listener)
        {
            EventTracker t = EventTracker.Instance;
            Dictionary<ulong, Dictionary<ulong, List<EventListener>>> all = t == null ? null : sBrTracker.GetValue(t) as Dictionary<ulong, Dictionary<ulong, List<EventListener>>>;
            Dictionary<ulong, List<EventListener>> byKey;
            if (all == null || !all.TryGetValue((ulong)EventTypeId.kGetMailSuccess, out byKey)) return false;
            foreach (List<EventListener> list in byKey.Values)
                foreach (EventListener l in list)
                {
                    DelegateListener d = l as DelegateListener;
                    if (d != null && d.Delegate != null && ReferenceEquals(d.Delegate.Target, listener)) return true;
                }
            return false;
        }

        // Returns true when a stale listener object was dropped.
        static bool BrDropStale(SocialNetworkingSkill skill)
        {
            object listener = sBrListener.GetValue(skill);
            if (listener == null) return false;
            bool registered = BrRegistered(listener);
            Sim sim = skill.SkillOwner == null ? null : skill.SkillOwner.CreatedSim;
            bool player = sim == null || IsPlayerSim(sim);   // unknown scope counts as household
            int d = BlogRelistenCore.Decide(ShortcutOn("blogrelisten"), ShortcutOn("blogrelistenhh"), player, true, registered);
            int[] c = PatchCounters();
            if (d == BlogRelistenCore.kGo) { sBrListener.SetValue(skill, null); c[kBrGo]++; return true; }
            if (d == BlogRelistenCore.kExempt) c[kBrExempt]++;
            else if (d == BlogRelistenCore.kWould) c[kBrWould]++;
            return false;
        }

        public class BlrHook
        {
            public void AddHook()
            {
                try { BrDropStale((SocialNetworkingSkill)(object)this); }
                catch (Exception) { PatchCounters()[kBrErrors]++; }
                AddOrig();
            }
            public void AddOrig() { }

            public bool MailHook()
            {
                try
                {
                    SocialNetworkingSkill skill = (SocialNetworkingSkill)(object)this;
                    if (BrDropStale(skill))
                    {
                        skill.ParseXMLForTopicData();   // the topic table is a static filled when the app opens (InitBlogApp)
                        skill.AddEventListeners();
                        PatchCounters()[kBrMail]++;
                    }
                }
                catch (Exception) { PatchCounters()[kBrErrors]++; }
                return MailOrig();
            }
            public bool MailOrig() { return false; }
        }
    }
}
