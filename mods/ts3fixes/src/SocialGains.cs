using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Skill gains that nobody ends (docs/10200). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   djsocialgain    [89000-89002] the three DJ socials give their points once instead of every minute from then on
    //   airguitargain   [89003-89005] the air guitar gain ends with the song
    //   tabletworkgain  [89006-89008] the homework gain ends with the homework on a tablet
    //   socialgainstop  [89009-89011] a tune-up or a talk about a sprite that is broken off ends its gain too
    //
    // The first three also end such a gain in a loaded save, for Sims who are certainly not doing the thing. Points stay.
    public static partial class Fixes
    {
        const int kSgnDj = 89000, kSgnGuitar = 89003, kSgnTablet = 89006, kSgnSocial = 89009;

        const BindingFlags kSgnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SgnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SgnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SgnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SgnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sSgnAirT = typeof(Sim).GetNestedType("PlayAirGuitar", kSgnAll);
        static readonly FieldInfo sSgnWork = typeof(Tablet.DoHomeworkOnTablet).GetField("mHomework", kSgnAll);

        static bool sSgnSwDj, sSgnSwAir, sSgnSwWork;  // on at load

        static void ApplySocialGains()
        {
            Type[] cb = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            if (ShortcutOn("djsocialgain"))
            {
                Patch(typeof(SocialCallback), "OnGiveTrackMixAccept", cb, typeof(SgnMixHook), "AcceptHook", "AcceptOrig");
                Patch(typeof(SocialCallback), "OnSellRemixAlbumAccept", cb, typeof(SgnAlbumHook), "AcceptHook", "AcceptOrig");
                Patch(typeof(SocialCallback), "OnTalkAboutDJSkillAccept", cb, typeof(SgnTalkHook), "AcceptHook", "AcceptOrig");
                sSgnSwDj = true;
            }
            if (ShortcutOn("airguitargain") && SgnHave("airguitargain", sSgnAirT, "Sim+PlayAirGuitar"))
            {
                Patch(sSgnAirT, "StopPlaying", Type.EmptyTypes, typeof(SgnAirHook), "StopHook", "StopOrig");
                sSgnSwAir = true;
            }
            if (ShortcutOn("tabletworkgain") && SgnHave("tabletworkgain", sSgnWork, "Tablet+DoHomeworkOnTablet.mHomework"))
            {
                Patch(typeof(Tablet.DoHomeworkOnTablet), "Cleanup", Type.EmptyTypes, typeof(SgnTabletHook), "CleanupHook", "CleanupOrig");
                sSgnSwWork = true;
            }
            if (ShortcutOn("socialgainstop"))
            {
                Patch(typeof(SocialCallback), "OnTuneUpFriendlyStarted", cb, typeof(SgnTuneHook), "StartHook", "StartOrig");
                Patch(typeof(SocialCallback), "OnProTuneUpFriendlyStarted", cb, typeof(SgnProHook), "StartHook", "StartOrig");
                Patch(typeof(SocialCallback), "OnGetToKnowSpriteFriendlyStart", cb, typeof(SgnSpriteHook), "StartHook", "StartOrig");
                Patch(typeof(SocialInteractionA), "Cleanup", Type.EmptyTypes, typeof(SgnEndHook), "CleanupHook", "CleanupOrig");
            }
            if (!sSgnSwDj && !sSgnSwAir && !sSgnSwWork) return;
            World.OnWorldLoadFinishedEventHandler -= SgnLoaded;
            World.OnWorldLoadFinishedEventHandler += SgnLoaded;
            if (Sims3.Gameplay.Queries.GetObjects<Sim>().Length > 0) SgnLoaded(null, EventArgs.Empty);  // installed at the first world load: that event has passed
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // What a social left running: the rate it added, when it is still there.
        internal static float SgnLeft(float before, float now) { return now > before ? now - before : 0f; }

        // Is a gain found at a world load one that nobody will end? Nothing the Sim does, or is about to do, starts one of this kind.
        internal static bool SgnStray(float rate, bool here, bool doing) { return rate > 0f && !(here && doing); }

        static float SgnRate(Sim s, SkillNames skill)
        {
            Skill k = s != null && s.SkillManager != null ? s.SkillManager.GetElement(skill) : null;
            return k != null ? k.SkillGainRate : 0f;
        }

        // ---- djsocialgain ------------------------------------------------------------------------------------------------

        // The tuned number is "the amount of DJ Skill awarded for" the social; EA starts it as a gain per minute.
        static void SgnOnce(Sim s, float before)
        {
            try
            {
                float left = SgnLeft(before, SgnRate(s, SkillNames.DJTurntable));
                if (left <= 0f || !SgnTry("djsocialgain", kSgnDj)) return;
                s.SkillManager.GetElement(SkillNames.DJTurntable).StopSkillGain(left);
                s.SkillManager.AddSkillPoints(SkillNames.DJTurntable, left);
                SgnDone(SgnLeft(before, SgnRate(s, SkillNames.DJTurntable)) <= 0f, kSgnDj);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgnDj + 2]++; }
        }

        public class SgnMixHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float was = SgnRate(actor, SkillNames.DJTurntable);
                AcceptOrig(actor, target, interaction, topic, i);
                SgnOnce(actor, was);
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SgnAlbumHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float was = SgnRate(actor, SkillNames.DJTurntable);
                AcceptOrig(actor, target, interaction, topic, i);
                SgnOnce(actor, was);
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SgnTalkHook
        {
            public static void AcceptHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float was = SgnRate(actor, SkillNames.DJTurntable);
                AcceptOrig(actor, target, interaction, topic, i);
                SgnOnce(actor, was);
            }
            public static void AcceptOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- airguitargain, tabletworkgain -------------------------------------------------------------------------------

        static void SgnStop(InteractionInstance i, SkillNames skill, string sw, int would)
        {
            try
            {
                Sim s = i.InstanceActor;
                if (SgnRate(s, skill) <= 0f || !SgnTry(sw, would)) return;
                s.SkillManager.StopSkillGain(skill);  // as EA does after homework on paper
                SgnDone(SgnRate(s, skill) <= 0f, would);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[would + 2]++; }
        }

        public class SgnAirHook
        {
            public void StopHook()  // right after the song
            {
                StopOrig();
                SgnStop((InteractionInstance)(object)this, SkillNames.AirGuitar, "airguitargain", kSgnGuitar);
            }
            public void StopOrig() { }
        }

        public class SgnTabletHook
        {
            public void CleanupHook()  // also called for homework that never began: no homework is noted then
            {
                bool ran = sSgnWork.GetValue(this) != null;
                CleanupOrig();
                if (ran) SgnStop((InteractionInstance)(object)this, SkillNames.Homework, "tabletworkgain", kSgnTablet);
            }
            public void CleanupOrig() { }
        }

        // ---- socialgainstop ----------------------------------------------------------------------------------------------

        sealed class SgnGain { public SkillNames Skill; public Sim A, B; public float RateA, RateB; }
        static readonly Dictionary<InteractionInstance, SgnGain> sSgnRun = new Dictionary<InteractionInstance, SgnGain>();

        static void SgnStarted(InteractionInstance i, SkillNames skill, Sim a, Sim b, float wasA, float wasB)
        {
            try
            {
                SgnGain g = new SgnGain();
                g.Skill = skill; g.A = a; g.B = b;
                g.RateA = SgnLeft(wasA, SgnRate(a, skill)); g.RateB = SgnLeft(wasB, SgnRate(b, skill));
                if (i != null && (g.RateA > 0f || g.RateB > 0f)) sSgnRun[i] = g;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgnSocial + 2]++; }
        }

        // EA's own end of the social has stopped the gain already when it ran.
        static bool SgnRuns(Sim s, SkillNames skill, float rate) { return s != null && !s.HasBeenDestroyed && rate > 0f && SgnRate(s, skill) >= rate; }

        static void SgnEnd(SgnGain g)
        {
            try
            {
                bool a = SgnRuns(g.A, g.Skill, g.RateA), b = SgnRuns(g.B, g.Skill, g.RateB);
                if (!a && !b || !SgnTry("socialgainstop", kSgnSocial)) return;
                float leftA = SgnRate(g.A, g.Skill) - g.RateA, leftB = SgnRate(g.B, g.Skill) - g.RateB;
                // only its own share: the other Sim may be at something else by now
                if (a) g.A.SkillManager.GetElement(g.Skill).StopSkillGain(g.RateA);
                if (b) g.B.SkillManager.GetElement(g.Skill).StopSkillGain(g.RateB);
                SgnDone((!a || SgnRate(g.A, g.Skill) <= leftA) && (!b || SgnRate(g.B, g.Skill) <= leftB), kSgnSocial);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgnSocial + 2]++; }
        }

        public class SgnTuneHook
        {
            public static void StartHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float a = SgnRate(actor, SkillNames.BotBuilding), b = SgnRate(target, SkillNames.BotBuilding);
                StartOrig(actor, target, interaction, topic, i);
                SgnStarted(i, SkillNames.BotBuilding, actor, target, a, b);
            }
            public static void StartOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SgnProHook
        {
            public static void StartHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float a = SgnRate(actor, SkillNames.BotBuilding), b = SgnRate(target, SkillNames.BotBuilding);
                StartOrig(actor, target, interaction, topic, i);
                SgnStarted(i, SkillNames.BotBuilding, actor, target, a, b);
            }
            public static void StartOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SgnSpriteHook
        {
            public static void StartHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float a = SgnRate(actor, SkillNames.Future), b = SgnRate(target, SkillNames.Future);
                StartOrig(actor, target, interaction, topic, i);
                SgnStarted(i, SkillNames.Future, actor, target, a, b);
            }
            public static void StartOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SgnEndHook
        {
            public void CleanupHook()  // runs at every end of a social: done, cancelled or reset
            {
                SgnGain g = null;
                InteractionInstance me = (InteractionInstance)(object)this;
                if (sSgnRun.Count > 0 && sSgnRun.TryGetValue(me, out g)) sSgnRun.Remove(me);
                CleanupOrig();
                if (g != null) SgnEnd(g);
            }
            public void CleanupOrig() { }
        }

        // ---- gains left running in a loaded save -------------------------------------------------------------------------

        static void SgnLoaded(object sender, EventArgs e)
        {
            sSgnRun.Clear();
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, SgnSweep, "ts3fixes: skill gains nobody ends", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kSgnDj + 2]++; }
        }

        // Is the Sim at it, or about to be? Asked of his whole queue, so that a gain in use is never taken for a stray one.
        static bool SgnDoing(Sim s, SkillNames skill)
        {
            if (skill == SkillNames.DJTurntable)
                foreach (DJTurntable t in Sims3.Gameplay.Queries.GetObjects<DJTurntable>()) if (t.DJOwnerSim == s || t.IsActorUsingMe(s)) return true;
            if (s.InteractionQueue == null) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null) continue;
                Type t = i.GetType(), owner = t.DeclaringType;
                if (skill == SkillNames.DJTurntable && i is DJTurntable.DoPlay || skill == SkillNames.AirGuitar && t == sSgnAirT) return true;
                if (skill == SkillNames.Homework && (owner == typeof(Homework) || owner == typeof(Tablet) || i is GoToSchoolInRabbitHole)) return true;
            }
            return false;
        }

        static void SgnCure(SimDescription d, SkillNames skill, string sw, int would)
        {
            Skill k = d.SkillManager.GetElement(skill);
            Sim s = d.CreatedSim;
            if (k == null || k.SkillGainRate <= 0f || !SgnStray(k.SkillGainRate, s != null, s != null && SgnDoing(s, skill)) || !SgnTry(sw, would)) return;
            k.StopSkillGain();
            SgnDone(k.SkillGainRate <= 0f, would);
        }

        public static void SgnSweep()
        {
            try
            {
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.AllSimDescriptions == null) continue;
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        if (d == null || d.SkillManager == null) continue;
                        if (sSgnSwDj) SgnCure(d, SkillNames.DJTurntable, "djsocialgain", kSgnDj);
                        if (sSgnSwAir) SgnCure(d, SkillNames.AirGuitar, "airguitargain", kSgnGuitar);
                        if (sSgnSwWork) SgnCure(d, SkillNames.Homework, "tabletworkgain", kSgnTablet);
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSgnDj + 2]++; }
        }
    }
}
