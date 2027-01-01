using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Five things that do not stay what they were (docs/12721), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // musicboxkept: a new music box makes its figurine at once; unpacking (pocket on a trip, move, placed lot, copy) makes a second one without asking whether
    //   the place is taken. That throws, and the inventory or lot destroys the box. Here the second one is not made.
    // botvoice: giving a Plumbot his kind also rolls a voice, also when the kind is only restored after unpacking. Here the voice he came with is put back.
    // friendpattern: the pattern of an imaginary friend's costume is not packed, so it is rolled anew and shows at the next birthday. The costume itself travels
    //   under a name with the pattern in it: the pattern is read from there.
    // kegrefill: only the upgrade action fills the keg. An empty one that got "refills itself" by a spell or an experiment stays empty, and with the upgrade the
    //   menu offers no refill any more.
    // jukeboxquiet: a repaired jukebox always starts to play. Stereo, TV and wall speaker ask whether they were on. Which ones were off is not saved: after a
    //   load EA's way is left.
    public static partial class Fixes
    {
        const int kKmBox = 123700, kKmVoice = 123710, kKmFriend = 123720, kKmKeg = 123730, kKmJuke = 123740;  // would (off) / done (on) / errors each
        static readonly FieldInfo sKmPattern = typeof(OccultImaginaryFriend).GetField("mPattern", kInstAll), sKmKeyAge = typeof(OccultImaginaryFriend).GetField("mAgeOfSpecialOutfitKey", kInstAll),
            sKmOn = typeof(Jukebox).GetField("mIsTurnedOn", kInstAll);
        static readonly List<Jukebox> sKmSilent = new List<Jukebox>();  // off when they broke

        static void ApplyKeptMore()
        {
            Patch(typeof(MusicBox), "CreateFigurine", Type.EmptyTypes, typeof(KmBoxHook), "FigurineHook", "FigurineOrig");
            Type[] add = { typeof(SimDescription), typeof(bool), typeof(bool), typeof(bool) };
            Patch(typeof(OccultRobot), "OnAddition", add, typeof(KmVoiceHook), "AddHook", "AddOrig");
            if (sKmPattern == null || sKmKeyAge == null) AppliedLog().Add("friendpattern: not found: a field of OccultImaginaryFriend");
            else Patch(typeof(OccultImaginaryFriend), "OnAddition", add, typeof(KmFriendHook), "AddHook", "AddOrig");
            // JuiceKeg.UpgradeChangedCallback is empty and may not be swapped (Patch refuses it: saved frames would move)
            Patch(typeof(UpgradableComponent), "set_CurrentUpgrade", new Type[] { typeof(Upgrade) }, typeof(KmKegHook), "SetHook", "SetOrig");
            if (sKmOn == null) AppliedLog().Add("jukeboxquiet: not found: Jukebox.mIsTurnedOn");
            else if (Patch(typeof(RepairableComponent), "BreakObject", new Type[] { typeof(Sim), typeof(bool) }, typeof(KmBreakHook), "BreakHook", "BreakOrig"))
                Patch(typeof(Jukebox.JukeboxRepairable), "OnRepaired", new Type[] { typeof(IActor) }, typeof(KmRepairHook), "RepairedHook", "RepairedOrig");
            World.OnWorldLoadFinishedEventHandler -= KmLoaded;
            World.OnWorldLoadFinishedEventHandler += KmLoaded;
        }

        static void KmLoaded(object sender, EventArgs e)
        {
            sKmSilent.Clear();
            try { foreach (JuiceKeg k in Sims3.Gameplay.Queries.GetObjects<JuiceKeg>()) KmKeg(k); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKmKeg + 2]++; }
            try
            {
                foreach (Household h in Household.sHouseholdList)
                    foreach (SimDescription d in h.AllSimDescriptions)
                        if (d != null && d.IsImaginaryFriend && d.OccultManager != null) KmFriend(d.OccultManager.GetOccultType(OccultTypes.ImaginaryFriend) as OccultImaginaryFriend, d);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKmFriend + 2]++; }
        }

        // ---- musicboxkept

        // EA's own question from OnStartup.
        static bool KmHasFigurine(MusicBox b) { return Sims3.SimIFace.Objects.IsValid(b.ObjectId) && Slots.GetContainedObject(b.ObjectId, "ContainmentSlot_0") != ObjectGuid.InvalidObjectGuid; }

        static bool KmSecond(MusicBox b)
        {
            int[] c = PatchCounters();
            try
            {
                if (!KmHasFigurine(b)) return false;
                bool on = ShortcutOn("musicboxkept");
                c[on ? kKmBox + 1 : kKmBox]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kKmBox + 2]++; return false; }
        }

        public class KmBoxHook
        {
            public void FigurineHook() { if (!KmSecond((MusicBox)(object)this)) FigurineOrig(); }
            public void FigurineOrig() { } // receives MusicBox.CreateFigurine
        }

        // ---- botvoice

        // The Plumbots a town comes with are made from a list without a voice: they still have the value every new Sim has, and EA's roll is right for them.
        internal static bool KmOwnVoice(float pitch, bool first) { return pitch != 0.5f || !first; }

        public class KmVoiceHook
        {
            public void AddHook(SimDescription simDes, bool overrideDefaultOutfit, bool isReward, bool fromRestore)
            {
                bool own = fromRestore && simDes != null && KmOwnVoice(simDes.VoicePitchModifier, simDes.VoiceVariation == VoiceVariationType.A);
                float pitch = own ? simDes.VoicePitchModifier : 0f;
                VoiceVariationType voice = own ? simDes.VoiceVariation : VoiceVariationType.A;
                AddOrig(simDes, overrideDefaultOutfit, isReward, fromRestore);
                if (!own || (simDes.VoicePitchModifier == pitch && simDes.VoiceVariation == voice)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("botvoice")) { c[kKmVoice]++; return; }
                simDes.VoicePitchModifier = pitch;
                simDes.VoiceVariation = voice;
                c[kKmVoice + 1]++;
            }
            public void AddOrig(SimDescription simDes, bool overrideDefaultOutfit, bool isReward, bool fromRestore) { } // receives OccultRobot.OnAddition
        }

        // ---- friendpattern

        static string KmLetter(CASAgeGenderFlags age)
        {
            return age == CASAgeGenderFlags.Child ? "c" : age == CASAgeGenderFlags.Teen ? "t" : age == CASAgeGenderFlags.Elder ? "e" : "a";
        }

        static bool KmWears(SimDescription d, string letter, ImaginaryFriendPattern p) { return d.GetSpecialOutfitIndexFromKey(ResourceUtils.HashString32(letter + "uBodyEP4ImFriend_" + p)) >= 0; }

        // The pattern of the costume this Sim has, his own age first. False: none found, or the one the friend has is there.
        static bool KmOldPattern(SimDescription d, ImaginaryFriendPattern now, out ImaginaryFriendPattern old)
        {
            old = now;
            string mine = KmLetter(d.Age);
            foreach (string letter in new string[] { mine, "c", "t", "a", "e" })
            {
                if (KmWears(d, letter, now)) return false;
                foreach (ImaginaryFriendPattern p in Enum.GetValues(typeof(ImaginaryFriendPattern)))
                    if (KmWears(d, letter, p)) { old = p; return true; }
            }
            return false;
        }

        static void KmFriend(OccultImaginaryFriend f, SimDescription d)
        {
            int[] c = PatchCounters();
            try
            {
                ImaginaryFriendPattern old;
                if (f == null || d == null || !KmOldPattern(d, f.Pattern, out old)) return;
                if (!ShortcutOn("friendpattern")) { c[kKmFriend]++; return; }
                sKmPattern.SetValue(f, old);
                sKmKeyAge.SetValue(f, CASAgeGenderFlags.None);  // EA keeps the costume's number per age: ask anew
                c[kKmFriend + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kKmFriend + 2]++; }
        }

        public class KmFriendHook
        {
            public void AddHook(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore)
            {
                if (fromRestore) KmFriend((OccultImaginaryFriend)(object)this, simDes);
                AddOrig(simDes, addOutfit, isReward, fromRestore);
            }
            public void AddOrig(SimDescription simDes, bool addOutfit, bool isReward, bool fromRestore) { } // receives OccultImaginaryFriend.OnAddition
        }

        // ---- kegrefill

        static void KmKeg(JuiceKeg k)
        {
            int[] c = PatchCounters();
            try
            {
                if (k == null || k.HasBeenDestroyed || k.Upgradable == null || !k.Upgradable.AutoFillKeg || !k.IsEmpty()) return;
                if (!ShortcutOn("kegrefill")) { c[kKmKeg]++; return; }
                k.Fill();
                c[kKmKeg + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kKmKeg + 2]++; }
        }

        public class KmKegHook
        {
            public void SetHook(Upgrade value)
            {
                SetOrig(value);
                if (value == Upgrade.AutoFillKeg) KmKeg(((UpgradableComponent)(object)this).Owner as JuiceKeg);
            }
            public void SetOrig(Upgrade value) { } // receives UpgradableComponent.CurrentUpgrade's setter
        }

        // ---- jukeboxquiet

        // Right before it breaks. Sabotage switches it off first, so nobody knows whether it played: EA's way then.
        static void KmBreaks(RepairableComponent r, Sim actor)
        {
            try
            {
                Jukebox j = r.Owner as Jukebox;
                if (j == null || r.Broken) return;
                for (int i = sKmSilent.Count - 1; i >= 0; i--) if (sKmSilent[i] == j || sKmSilent[i].HasBeenDestroyed) sKmSilent.RemoveAt(i);
                bool sabotage = actor != null && actor.CurrentInteraction != null && actor.CurrentInteraction.GetType().Name == "SabotageJukebox";
                if (!j.IsTurnedOn() && !sabotage) sKmSilent.Add(j);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKmJuke + 2]++; }
        }

        // Kept in the list until it breaks again: a Plumbot reports one repair twice.
        static bool KmStaysOff(Jukebox j)
        {
            if (j == null || j.IsTurnedOn() || !sKmSilent.Contains(j)) return false;
            bool on = ShortcutOn("jukeboxquiet");
            PatchCounters()[on ? kKmJuke + 1 : kKmJuke]++;
            return on;
        }

        public class KmBreakHook
        {
            public void BreakHook(Sim actor, bool startFx)
            {
                KmBreaks((RepairableComponent)(object)this, actor);
                BreakOrig(actor, startFx);
            }
            public void BreakOrig(Sim actor, bool startFx) { } // receives RepairableComponent.BreakObject
        }

        public class KmRepairHook
        {
            public void RepairedHook(IActor actor)
            {
                Jukebox j = ((RepairableComponent)(object)this).Owner as Jukebox;
                if (!KmStaysOff(j)) { RepairedOrig(actor); return; }
                // EA switches it on only when it is not on yet: so no song starts that would have to be stopped again
                sKmOn.SetValue(j, true);
                try { RepairedOrig(actor); }
                finally { sKmOn.SetValue(j, false); }
            }
            public void RepairedOrig(IActor actor) { } // receives Jukebox.JukeboxRepairable.OnRepaired
        }
    }
}
