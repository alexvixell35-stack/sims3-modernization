using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12349: what stays behind when a Sim is reset, and a gym bonus counted twice. Read per call; the hooks always go in.
    // [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   spongebathreset [117951-117953] ON   a Sim reset at a sponge bath no longer leaves a sink that disgusts everybody
    //   gymathletic     [117954-117956] OFF  learning Athletic at the gym no longer counts the gym moodlet's bonus a second time
    //   fireworksreset  [117957-117959] ON   a Sim reset on the way to "Launch several" gets the other fireworks back
    public static partial class Fixes
    {
        const int kRsnBath = 117951, kRsnGym = 117954, kRsnFire = 117957;
        const BindingFlags kRsnAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sRsnUser = typeof(Sink).GetField("mSimUsingSink", kRsnAll), sRsnDisgust = typeof(Sink).GetField("mDisgustedEffectBroadcast", kRsnAll),
            sRsnBegun = typeof(Sink.SpongeBath).GetField("mSituation", kRsnAll), sRsnActor = typeof(InteractionQueue).GetField("mActor", kRsnAll),
            sRsnTaken = typeof(FireworksBase).GetField("mReservedFireworks", kRsnAll);
        static readonly Type sRsnSeveral = typeof(FireworksBase).GetNestedType("LaunchSeveral", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sRsnGiveBack = typeof(FireworksBase).GetMethod("UnReserveFireworks", kRsnAll, null, new Type[] { typeof(Sim) }, null);
        delegate void RsnGiveBack(Sim actor);

        // The case is there: count it. True: the switch is on, do it.
        static bool RsnCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void RsnError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyResetLeft()
        {
            if (sRsnUser == null || sRsnDisgust == null || sRsnBegun == null) AppliedLog().Add("spongebathreset: a field of Sink or SpongeBath not found, not patched");
            else Patch(typeof(Sink.SpongeBath), "Cleanup", Type.EmptyTypes, typeof(RsnBathHook), "Hook", "Orig");
            Patch(typeof(Athletic), "OnSkillAddition", new Type[] { typeof(bool) }, typeof(RsnGymHook), "Hook", "Orig");
            if (sRsnActor == null || sRsnTaken == null || sRsnSeveral == null || sRsnGiveBack == null) AppliedLog().Add("fireworksreset: a member of FireworksBase or InteractionQueue not found, not patched");
            else Patch(typeof(InteractionQueue), "OnReset", Type.EmptyTypes, typeof(RsnResetHook), "Hook", "Orig");
        }

        // ---- spongebathreset

        // Run ends the disgust and takes the Sim's name off the sink before Cleanup comes. If this order has begun (it has its privacy
        // situation) and the name still stands, Run was cut off. A second sponge bath of the same Sim, cancelled in the queue, never began.
        internal static bool RsnCutOff(bool begun, bool ownName, bool live) { return begun && ownName && live; }

        public class RsnBathHook
        {
            public void Hook()
            {
                try
                {
                    Sink.SpongeBath bath = (Sink.SpongeBath)(object)this;
                    Sink sink = bath.Target;
                    if (sink != null && bath.Actor != null)
                    {
                        ReactionBroadcaster b = (ReactionBroadcaster)sRsnDisgust.GetValue(sink);
                        if (RsnCutOff(sRsnBegun.GetValue(bath) != null, sRsnUser.GetValue(sink) == (object)bath.Actor, b != null && b.BroadcastingObject != null) && RsnCase("spongebathreset", kRsnBath))
                        {
                            b.EndBroadcast();  // pushes nobody from now on; the lot takes it away at its next look, outside the reset
                            sRsnDisgust.SetValue(sink, null);
                            sRsnUser.SetValue(sink, null);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RsnError("spongebathreset", kRsnBath, e); }
                Orig();
            }
            public void Orig() { }
        }

        // ---- gymathletic

        // How much to take off again: the gym's share, if EA's method has just added it to the traits' shares. The moodlet had added it before.
        internal static float RsnTwice(float added, float traits, float gym) { return gym != 0f && Math.Abs(added - traits - gym) < 0.001f ? gym : 0f; }

        public class RsnGymHook
        {
            public void Hook(bool suppressTNS)
            {
                SkillManager sm = null;
                float before = 0f;
                try
                {
                    SimDescription d = ((Skill)(object)this).SkillOwner;
                    Sim s = d != null ? d.CreatedSim : null;
                    if (s != null && s.BuffManager != null && s.BuffManager.HasElement(BuffNames.FitAtmosphere)) sm = s.SkillManager;
                    if (sm != null) before = sm.GetSkillGainModifier(SkillNames.Athletic);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { sm = null; RsnError("gymathletic", kRsnGym, e); }
                Orig(suppressTNS);
                if (sm == null) return;
                try
                {
                    TraitManager tm = ((Skill)(object)this).SkillOwner.TraitManager;
                    float traits = (tm.HasElement(TraitNames.Athletic) ? TraitTuning.AthleticTraitSimSkillMultiplier - 1f : 0f)
                        + (tm.HasElement(TraitNames.LycanthropyHuman) ? TraitTuning.LycanthropyHumanTraitSimSkillMultiplier - 1f : 0f);
                    float twice = RsnTwice(sm.GetSkillGainModifier(SkillNames.Athletic) - before, traits, BuffFitAtmosphere.AthleticSkillMultiplier - 1f);
                    if (twice != 0f && RsnCase("gymathletic", kRsnGym)) sm.SubtractFromSkillGainModifier(SkillNames.Athletic, twice);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RsnError("gymathletic", kRsnGym, e); }
            }
            public void Orig(bool suppressTNS) { }
        }

        // ---- fireworksreset

        static FireworksBase RsnLaunching(Sim s)
        {
            InteractionInstance i = s != null && s.InteractionQueue != null ? s.InteractionQueue.GetCurrentInteraction() : null;
            return i != null && sRsnSeveral.IsInstanceOfType(i) ? i.Target as FireworksBase : null;
        }

        static int RsnOthers(FireworksBase f)
        {
            List<FireworksBase> l = (List<FireworksBase>)sRsnTaken.GetValue(f);
            return l == null ? 0 : l.FindAll(delegate (FireworksBase x) { return x != null && x != f && !x.HasBeenDestroyed; }).Count;
        }

        // Does another Sim walk to launch the same one? Then the list is his too.
        static bool RsnShared(FireworksBase f, Sim s)
        {
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (o != null && o != s && RsnLaunching(o) == f) return true;
            return false;
        }

        public class RsnResetHook
        {
            public void Hook()
            {
                Sim s = null;
                FireworksBase f = null;
                try
                {
                    s = sRsnActor.GetValue(this) as Sim;
                    f = RsnLaunching(s);  // read before EA empties the queue
                }
                catch (ResetException) { throw; }
                catch (Exception e) { f = null; RsnError("fireworksreset", kRsnFire, e); }
                Orig();
                if (f == null) return;
                try
                {
                    if (s.HasBeenDestroyed || s.Inventory == null || f.HasBeenDestroyed || !f.IsIdle() || RsnOthers(f) == 0 || RsnShared(f, s) || !RsnCase("fireworksreset", kRsnFire)) return;
                    ((RsnGiveBack)Bind(typeof(RsnGiveBack), f, sRsnGiveBack))(s);  // what EA does after a failed walk
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RsnError("fireworksreset", kRsnFire, e); }
            }
            public void Orig() { }
        }
    }
}
