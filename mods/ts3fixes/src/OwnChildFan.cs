using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three small EA bugs, all ON. Counters: would (switch off) / fixed (switch on) / errors. Checks: OwnChildFanChecks.cs.
    //   ownchildreact [120541-120543] docs/12560: a parent does not show his own baby or toddler a reaction EA marks DisallowedForOwnChild
    //   fanwow        [120544-120546] docs/12561: the Supernatural Fan's "Wow" moodlet for aliens and zombies too
    //   shotmove      [120547-120549] docs/12562: flu shot, allergy shot, last sickness and last allergy haze go along to another town and the library
    public static partial class Fixes
    {
        const int kOcrWould = 120541, kFwoWould = 120544, kShmWould = 120547;
        const BindingFlags kOcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void SmfError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message);
        }

        static void ApplyOwnChildFan()
        {
            // after reactoverlay, so this hook is around that one: its own test then sees the right answer too
            if (Patch(typeof(IdleManager), "TestReactionAnimation", new Type[] { typeof(ReactionTypes), typeof(bool), typeof(bool) }, typeof(OcrTestHook), "TestHook", "TestOrig"))
                Patch(typeof(Sim), "PlayReaction", new Type[] { typeof(ReactionTypes), typeof(InteractionPriority), typeof(GameObject), typeof(string), typeof(ResourceKey),
                    typeof(ThoughtBalloonAxis), typeof(ReactionSpeed), typeof(Sim.PlayReactionCallback), typeof(Sim.PlayReactionCallback), typeof(bool), typeof(float), typeof(bool), typeof(bool) },
                    typeof(OcrPlayHook), "PlayHook", "PlayOrig");

            if (sFwoSim == null || sFwoAdd == null) AppliedLog().Add("fanwow: a member was not found, does nothing");
            else Patch(typeof(TraitListener), "OnSocialInteraction", new Type[] { typeof(Event) }, typeof(FwoHook), "SocialHook", "SocialOrig");

            if (Array.IndexOf(sShmDates, null) >= 0) { AppliedLog().Add("shotmove: a field was not found, does nothing"); return; }
            sShmKey = ResourceUtils.HashString32("ts3fixes.ShotMove.TicksAgo");
            // the reader first: data nobody reads would be useless
            if (Patch(typeof(HealthManager), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(ShmHook), "ImportHook", "ImportOrig"))
                Patch(typeof(HealthManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(ShmHook), "ExportHook", "ExportOrig");
        }

        // ---- ownchildreact. EA asks "is the toddler a parent of the one who reacts", which is never so.

        // The Sim whose PlayReaction runs now with his own baby or toddler as the target; null = nobody.
        static Sim sOcrParent;

        static bool OcrOwnToddler(Sim s, GameObject target)
        {
            Sim child = target as Sim;
            return child != null && child != s && child.SimDescription != null && child.SimDescription.ToddlerOrBelow
                && child.Genealogy != null && s.Genealogy != null && child.Genealogy.IsParentOrStepParent(s.Genealogy);
        }

        // Every animation of the reaction that this Sim could play is refused for an own child.
        static bool OcrRefused(Sim s, ReactionTypes type)
        {
            return s.IdleManager != null && IdleManager.sReactionAnimations != null && IdleManager.sReactionAnimations.ContainsKey(type)
                && s.IdleManager.TestReactionAnimation(type, false, false) && !s.IdleManager.TestReactionAnimation(type, true, false);
        }

        // True: this call is one for EA's own refusal.
        static bool OcrCase(Sim s, ReactionTypes type, GameObject target)
        {
            try
            {
                if (!OcrOwnToddler(s, target) || !OcrRefused(s, type)) return false;
                bool on = ShortcutOn("ownchildreact");
                PatchCounters()[on ? kOcrWould + 1 : kOcrWould]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SmfError("ownchildreact", kOcrWould, e); return false; }
        }

        // The reaction EA put into the queue gets the right mark; its own Test then drops it as EA means it, callbacks included.
        static void OcrMarkQueued(Sim s, ReactionTypes type)
        {
            try
            {
                if (s.InteractionQueue == null) return;
                foreach (InteractionInstance ia in s.InteractionQueue.InteractionList)
                {
                    ReactionInteraction r = ia as ReactionInteraction;
                    if (r != null && r.ReactionType == type) r.SetCheckOwnChild(true);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SmfError("ownchildreact", kOcrWould, e); }
        }

        public class OcrTestHook
        {
            public bool TestHook(ReactionTypes reactionType, bool checkOwnChildConditions, bool playingAsOverlay)
            {
                if (!checkOwnChildConditions && sOcrParent != null && (object)sOcrParent.IdleManager == (object)this) checkOwnChildConditions = true;
                return TestOrig(reactionType, checkOwnChildConditions, playingAsOverlay);
            }
            public bool TestOrig(ReactionTypes reactionType, bool checkOwnChildConditions, bool playingAsOverlay) { return false; }  // receives IdleManager.TestReactionAnimation
        }

        public class OcrPlayHook
        {
            public bool PlayHook(ReactionTypes reactionType, InteractionPriority priority, GameObject target, string thoughtBalloon, ResourceKey key, ThoughtBalloonAxis axis,
                ReactionSpeed reactionSpeed, Sim.PlayReactionCallback beforeCallback, Sim.PlayReactionCallback callback, bool ShouldWatchUntilExit, float timeout, bool doubleBalloon, bool allowWhileSleeping)
            {
                Sim me = (Sim)(object)this;
                if (!(target is Sim) || !OcrCase(me, reactionType, target))
                    return PlayOrig(reactionType, priority, target, thoughtBalloon, key, axis, reactionSpeed, beforeCallback, callback, ShouldWatchUntilExit, timeout, doubleBalloon, allowWhileSleeping);
                bool ok;
                sOcrParent = me;
                try { ok = PlayOrig(reactionType, priority, target, thoughtBalloon, key, axis, reactionSpeed, beforeCallback, callback, ShouldWatchUntilExit, timeout, doubleBalloon, allowWhileSleeping); }
                finally { sOcrParent = null; }
                if (ok) OcrMarkQueued(me, reactionType);
                return ok;
            }
            public bool PlayOrig(ReactionTypes reactionType, InteractionPriority priority, GameObject target, string thoughtBalloon, ResourceKey key, ThoughtBalloonAxis axis,
                ReactionSpeed reactionSpeed, Sim.PlayReactionCallback beforeCallback, Sim.PlayReactionCallback callback, bool ShouldWatchUntilExit, float timeout, bool doubleBalloon, bool allowWhileSleeping)
            { return false; }  // receives Sim.PlayReaction
        }

        // ---- fanwow. EA asks for an occult type or a ghost; aliens and zombies have neither.

        delegate void FwoAddFn(BuffNames name, BuffWowAnOccult.BuffInstanceWowAnOccult old);
        static readonly FieldInfo sFwoSim = typeof(TraitListener).GetField("mSim", kOcfAll);
        static readonly MethodInfo sFwoAdd = typeof(TraitListener).GetMethod("AddNewWowBuff", kOcfAll);

        static void FwoAfter(TraitListener l, Event e)
        {
            try
            {
                SocialEvent s = e as SocialEvent;
                Sim fan = sFwoSim.GetValue(l) as Sim;
                SimDescription td = s == null ? null : s.TargetSimDescription as SimDescription;
                if (fan == null || fan.BuffManager == null || td == null || td.CreatedSim == null) return;
                Sim other = s.Actor == fan ? td.CreatedSim : td.CreatedSim == fan ? s.Actor as Sim : null;
                if (other == null || other == fan || other.SimDescription == null || other.CurrentOccultType != OccultTypes.None || other.SimDescription.IsGhost) return;
                // as EA: no wonder about one's own kind
                if (!(other.SimDescription.IsAlien && !fan.SimDescription.IsAlien) && !(other.SimDescription.IsZombie && !fan.SimDescription.IsZombie)) return;
                BuffWowAnOccult.BuffInstanceWowAnOccult old = null;
                foreach (BuffInstance b in fan.BuffManager.Buffs) { old = b as BuffWowAnOccult.BuffInstanceWowAnOccult; if (old != null) break; }
                if (old != null && old.OccultBuffHistory.Contains(BuffNames.WowOther)) return;
                if (!ShortcutOn("fanwow")) { PatchCounters()[kFwoWould]++; return; }
                ((FwoAddFn)Bind(typeof(FwoAddFn), l, sFwoAdd))(BuffNames.WowOther, old);
                PatchCounters()[kFwoWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception x) { SmfError("fanwow", kFwoWould, x); }
        }

        public class FwoHook
        {
            public ListenerAction SocialHook(Event e)
            {
                ListenerAction r = SocialOrig(e);
                FwoAfter((TraitListener)(object)this, e);
                return r;
            }
            public ListenerAction SocialOrig(Event e) { return ListenerAction.Keep; }  // receives TraitListener.OnSocialInteraction
        }

        // ---- shotmove. One key of ours beside EA's: how many ticks ago each of the four was, -1 = never. The clock of the new town may start anywhere.

        static readonly FieldInfo[] sShmDates = { typeof(HealthManager).GetField("mVaccinationDate", kOcfAll), typeof(HealthManager).GetField("mAllergyShotDate", kOcfAll),
            typeof(HealthManager).GetField("mSickDate", kOcfAll), typeof(HealthManager).GetField("mAllergyDate", kOcfAll) };
        static uint sShmKey;

        // EA reads 0 ticks as "never"
        internal static long ShmAgo(long date, long now) { return date == 0 ? -1 : Math.Max(0L, now - date); }
        internal static long ShmDate(long ago, long now) { return ago < 0 ? 0 : now == ago ? -1 : now - ago; }

        static void ShmOut(HealthManager m, IPropertyStreamWriter w)
        {
            try
            {
                long now = SimClock.CurrentTicks;
                long[] ago = new long[sShmDates.Length];
                bool any = false;
                for (int i = 0; i < ago.Length; i++)
                {
                    ago[i] = ShmAgo(((DateAndTime)sShmDates[i].GetValue(m)).Ticks, now);
                    any |= ago[i] >= 0;
                }
                if (!any) return;
                if (!ShortcutOn("shotmove")) { PatchCounters()[kShmWould]++; return; }
                w.WriteInt64(sShmKey, ago);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SmfError("shotmove", kShmWould, e); }
        }

        static void ShmIn(HealthManager m, IPropertyStreamReader r)
        {
            try
            {
                long[] ago;
                if (!ShortcutOn("shotmove") || !r.ReadInt64(sShmKey, out ago) || ago == null || ago.Length != sShmDates.Length) return;
                long now = SimClock.CurrentTicks;
                for (int i = 0; i < ago.Length; i++) if (ago[i] >= 0) sShmDates[i].SetValue(m, new DateAndTime(ShmDate(ago[i], now)));
                PatchCounters()[kShmWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SmfError("shotmove", kShmWould, e); }
        }

        public class ShmHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool ok = ExportOrig(resKeyTable, objIdTable, writer);
                if (ok) ShmOut((HealthManager)(object)this, writer);
                return ok;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }  // receives HealthManager.ExportContent

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool ok = ImportOrig(resKeyTable, objIdTable, reader);
                if (ok) ShmIn((HealthManager)(object)this, reader);
                return ok;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }  // receives HealthManager.ImportContent
        }
    }
}
