using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Bedtime stories, ghost stories, sleeping bags and the seesaw (docs/11303). Four switches, ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   cribstorytest     [100050-100052] a tired toddler who is in his crib already can be read to
    //   ghoststorylights  [100053-100055] after a ghost story the lamps are as before: on, and automatic again
    //   bagowner          [100056-100058] a sleeping bag still has its owner after a load
    //   seesawcallover    [100059-100061] "call over" given too late no longer leaves a child standing at the seesaw for ever
    public static partial class Fixes
    {
        const int kStsCrib = 100050, kStsLamp = 100053, kStsBag = 100056, kStsSaw = 100059;
        const BindingFlags kStsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). StsDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool StsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void StsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool StsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sStsBags = typeof(SleepingBagUtil).GetField("sSleepingBagOwnershipMap", kStsAll);

        static void ApplyStoryAndSleep()
        {
            if (ShortcutOn("cribstorytest")) Patch(typeof(Crib), "TestReadToSleep", new Type[] { typeof(Sim), typeof(Sim) }, typeof(StsCribHook), "TestHook", "TestOrig");
            if (ShortcutOn("ghoststorylights") && Patch(typeof(Sim.TellGhostStory), "TurnOffLights", Type.EmptyTypes, typeof(StsDarkHook), "OffHook", "OffOrig"))
            {
                Patch(typeof(Sim.TellGhostStory), "TurnOnLights", new Type[] { typeof(PairedListDictionary<ObjectGuid, Pair<bool, bool>>) }, typeof(StsBrightHook), "OnHook", "OnOrig");  // for ghoststorylights
                Patch(typeof(Sim.TellGhostStory), "Cleanup", Type.EmptyTypes, typeof(StsEndHook), "EndHook", "EndOrig");  // for ghoststorylights
            }
            if (ShortcutOn("bagowner") && StsHave("bagowner", sStsBags, "SleepingBagUtil.sSleepingBagOwnershipMap")) Patch(typeof(SleepingBagUtil), "Startup", Type.EmptyTypes, typeof(StsBagHook), "LoadHook", "LoadOrig");
            if (ShortcutOn("seesawcallover")) Patch(typeof(Seesaw.CallOverToSeesaw), "Run", Type.EmptyTypes, typeof(StsSawHook), "CallHook", "CallOrig");
        }

        // ---- cribstorytest ---------------------------------------------------------------------------------------------------

        public class StsCribHook
        {
            // For a toddler in this crib EA asks its own "may sleep now" test and answers the opposite.
            public bool TestHook(Sim parent, Sim child)
            {
                bool r = TestOrig(parent, child);
                try
                {
                    if (child == null || !child.SimDescription.Toddler || child.Posture == null || child.Posture.Container != (object)this || !StsTry("cribstorytest", kStsCrib)) return r;
                    StsDone(true, kStsCrib);
                    return !r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStsCrib + 2]++; }
                return r;
            }
            public bool TestOrig(Sim parent, Sim child) { return false; }
        }

        // ---- ghoststorylights ------------------------------------------------------------------------------------------------

        class StsLamp
        {
            internal LightGameObject Lamp;
            internal bool On, Manual;
        }

        // The lamps of a running story as they were before it; in memory only.
        static readonly Dictionary<InteractionInstance, List<StsLamp>> sStsLamps = new Dictionary<InteractionInstance, List<StsLamp>>();

        // Does this lamp still have to be put back? light: the story broke off, so nobody has turned it on again. Also used by the check.
        internal static bool StsBack(bool light, bool wasOn, bool isOn, bool wasManual, bool isManual) { return wasManual != isManual || light && wasOn != isOn; }

        static void StsLight(InteractionInstance story, bool light)
        {
            try
            {
                List<StsLamp> was;
                if (!sStsLamps.TryGetValue(story, out was)) return;
                sStsLamps.Remove(story);
                was.RemoveAll(delegate (StsLamp l) { return l.Lamp.HasBeenDestroyed || !StsBack(light, l.On, l.Lamp.IsLightOn(), l.Manual, l.Lamp.UserControlled); });
                if (was.Count == 0 || !StsTry("ghoststorylights", kStsLamp)) return;
                bool ok = true;
                foreach (StsLamp l in was)
                {
                    if (light) l.Lamp.SwitchLight(l.On, false);
                    l.Lamp.UserControlled = l.Manual;
                    if (StsBack(light, l.On, l.Lamp.IsLightOn(), l.Manual, l.Lamp.UserControlled)) ok = false;
                }
                StsDone(ok, kStsLamp);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStsLamp + 2]++; }
        }

        public class StsDarkHook
        {
            public void OffHook()
            {
                try
                {
                    InteractionInstance story = (InteractionInstance)(object)this;
                    Sim s = story.InstanceActor;
                    List<StsLamp> was = new List<StsLamp>();
                    foreach (LightGameObject g in s.LotCurrent.GetObjects<LightGameObject>())
                    {
                        if (g.RoomId != s.RoomId) continue;
                        StsLamp l = new StsLamp();
                        l.Lamp = g; l.On = g.IsLightOn(); l.Manual = g.UserControlled;
                        was.Add(l);
                    }
                    sStsLamps[story] = was;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStsLamp + 2]++; }
                OffOrig();
            }
            public void OffOrig() { }
        }

        public class StsBrightHook
        {
            // The normal end: EA turns the lamps on again and hands its method the old "manual" flag, but that method can only set it.
            public void OnHook(PairedListDictionary<ObjectGuid, Pair<bool, bool>> lightSettings) { OnOrig(lightSettings); StsLight((InteractionInstance)(object)this, false); }
            public void OnOrig(PairedListDictionary<ObjectGuid, Pair<bool, bool>> lightSettings) { }
        }

        public class StsEndHook
        {
            // Still listed here: the teller was reset or deleted in the middle of the story.
            public void EndHook() { StsLight((InteractionInstance)(object)this, true); EndOrig(); }
            public void EndOrig() { }
        }

        // ---- bagowner --------------------------------------------------------------------------------------------------------

        public class StsBagHook
        {
            // EA drops an owner when one of two records about him is missing; the second one exists only for Sims who have travelled or moved away.
            public static void LoadHook()
            {
                Dictionary<ulong, ObjectGuid> had = null;
                try { Dictionary<ulong, ObjectGuid> now = (Dictionary<ulong, ObjectGuid>)sStsBags.GetValue(null); if (now != null) had = new Dictionary<ulong, ObjectGuid>(now); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStsBag + 2]++; }
                LoadOrig();
                if (had == null) return;
                try
                {
                    List<ulong> lost = new List<ulong>();
                    foreach (KeyValuePair<ulong, ObjectGuid> p in had)
                    {
                        ISleepingBag bag;
                        if (!SleepingBagUtil.TryGetOwnedSleepingBag(p.Key, out bag) && (SimDescription.Find(p.Key) != null || MiniSimDescription.Find(p.Key) != null) && GlobalFunctions.ConvertGuidToObject<ISleepingBag>(p.Value) != null) lost.Add(p.Key);
                    }
                    if (lost.Count == 0 || !StsTry("bagowner", kStsBag)) return;
                    foreach (ulong id in lost) SleepingBagUtil.UpdateOwnership(id, had[id]);
                    ISleepingBag there;
                    StsDone(SleepingBagUtil.TryGetOwnedSleepingBag(lost[0], out there), kStsBag);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStsBag + 2]++; }
            }
            public static void LoadOrig() { }
        }

        // ---- seesawcallover --------------------------------------------------------------------------------------------------

        public class StsSawHook
        {
            // Only the child who waits alone (WaitToTeeter) calls somebody over. Once he has started to teeter with another child nobody reads the
            // order any more, and that other child waits for it to be read before he sits down.
            public bool CallHook()
            {
                bool r = CallOrig();
                try
                {
                    ImmediateInteraction<Sim, GameObject> i = (ImmediateInteraction<Sim, GameObject>)(object)this;
                    Sim waiting = i.Target as object as Sim;
                    Seesaw saw = waiting != null && waiting.Posture != null ? waiting.Posture.Container as Seesaw : null;
                    if (!r || saw == null || saw.mCallingOverSim == null || waiting.CurrentInteraction == null || waiting.CurrentInteraction.GetType().Name != "Teeter" || !StsTry("seesawcallover", kStsSaw)) return r;
                    saw.mCallingOverSim = null;
                    StsDone(saw.mCallingOverSim == null, kStsSaw);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kStsSaw + 2]++; }
                return r;
            }
            public bool CallOrig() { return false; }
        }

        internal static bool StsRows()
        {
            return StsBack(true, true, false, false, true) && StsBack(true, true, false, true, true) && StsBack(false, true, true, false, true) && !StsBack(false, true, false, true, true) && !StsBack(true, false, false, true, true);
        }
    }
}
