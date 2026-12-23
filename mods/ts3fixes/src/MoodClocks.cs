using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12347: two moodlets that stay too long. Both ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   chatmoodstay  [117891-117893] the moodlets of a chat run off when the Sim had left the chat before they were given
    //   hoverbedreset [117894-117896] a Sim reset while asleep on the hover bed loses Gently Floating, as one lying awake does
    public static partial class Fixes
    {
        const int kMdckChat = 117891, kMdckBed = 117894;
        const BindingFlags kMdckAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        // The case is there: count it. True: the switch is on, do it.
        static bool MdckCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void MdckError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyMoodClocks()
        {
            Patch(typeof(SocialInteractionA), "Cleanup", Type.EmptyTypes, typeof(MdckChatHook), "Hook", "Orig");
            if (sMdckAsleep == null || sMdckSleeper == null) AppliedLog().Add("hoverbedreset: SleepingPosture or its Sim not found, not patched");
            else Patch(sMdckAsleep, "OnReset", new Type[] { typeof(IGameObject) }, typeof(MdckBedHook), "Hook", "Orig");
            World.OnWorldLoadFinishedEventHandler += delegate { MdckHeal(); };
        }

        // ---- chatmoodstay

        // The four moodlets of SocialInteractionA.UnpauseSocialContextBuffs. EA stops their clocks only for the length of a chat; the other two
        // places that give Creeped Out with a stopped clock start it again in the same call.
        static readonly BuffNames[] sMdckMoods = { BuffNames.Bored, BuffNames.CreepedOut, BuffNames.Upset, BuffNames.HilariousConversation };

        static bool MdckStopped(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SocialComponent == null || s.Conversation != null || s.BuffManager == null) return false;
            foreach (BuffNames n in sMdckMoods)
            {
                BuffInstance b = s.BuffManager.GetElement(n);
                if (b != null && b.mTimeoutPaused) return true;
            }
            return false;
        }

        // In no chat: nothing would start the clocks before the end of his next one. A Sim still in a chat is left alone.
        static void MdckStart(Sim s)
        {
            if (MdckStopped(s) && MdckCase("chatmoodstay", kMdckChat)) SocialInteractionA.UnpauseSocialContextBuffs(s);
        }

        // Once after a load: moodlets that stood still in the save. Only Sims with no order at all, so no chat can be going on.
        static void MdckHeal()
        {
            Sim[] sims;
            try { sims = Sims3.Gameplay.Queries.GetObjects<Sim>(); }
            catch (ResetException) { throw; }
            catch (Exception e) { MdckError("chatmoodstay", kMdckChat, e); return; }
            foreach (Sim s in sims)
            {
                try  // each for himself: one broken Sim must not keep the others from it
                {
                    if (s != null && s.InteractionQueue != null && s.InteractionQueue.Count == 0 && s.InteractionQueue.RunningInteraction == null) MdckStart(s);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MdckError("chatmoodstay", kMdckChat, e); }
            }
        }

        public class MdckChatHook  // `this` is the social; its clean-up gives the moodlets, after both may have left the chat
        {
            public void Hook()
            {
                Orig();
                try
                {
                    SocialInteractionA social = (SocialInteractionA)(object)this;
                    MdckStart(social.Actor);
                    MdckStart(social.Target);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MdckError("chatmoodstay", kMdckChat, e); }
            }
            public void Orig() { }
        }

        // ---- hoverbedreset

        static readonly Type sMdckAsleep = typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds.SleepingPosture");
        static readonly FieldInfo sMdckSleeper = typeof(BedPostureBase).GetField("mSim", kMdckAll);

        public class MdckBedHook  // `this` is the posture of a Sim asleep
        {
            public Posture Hook(IGameObject objectBeingReset)
            {
                Posture next = Orig(objectBeingReset);
                try
                {
                    BedDoubleHover bed = ((Posture)(object)this).Container as BedDoubleHover;
                    Sim s = sMdckSleeper.GetValue(this) as Sim;
                    if (next != null || bed == null || s == null || s.HasBeenDestroyed || s.BuffManager == null) return next;
                    // EA's reset has taken him off his half of the bed; if not, he keeps the moodlet
                    if (bed.GetPartContaining(s) != null || !s.BuffManager.HasElement(BuffNames.GentlyFloating)) return next;
                    if (MdckCase("hoverbedreset", kMdckBed)) bed.RemoveBuffs(s);  // as RelaxingPosture.OnReset
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MdckError("hoverbedreset", kMdckBed, e); }
                return next;
            }
            public Posture Orig(IGameObject objectBeingReset) { return null; }
        }
    }
}
