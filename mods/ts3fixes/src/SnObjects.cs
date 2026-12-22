using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.ChildrenObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Lighting;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;

namespace Ts3Fixes
{
    // Supernatural objects and a few with the same faults (docs/6901). Nine switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each. Counters are would / fixed / errors.
    //
    //   whackreset          [58030-58032] a reset of the Whack-a-Supernatural stops its song, its watchers and the flashing score
    //   loopsoundreset      [58033-58035] a reset on the mechanical bull, a sculpting station or the Store slot machine stops the loop sound
    //   pottygainstop       [58036-58038] potty training that is cut off stops the toddler's skill gain
    //   mirrormakeover      [58039-58041] a Magic Mirror makeover that changed the clothes counts as done for every Sim
    //   mirrorgossip        [58042-58044] mirror gossip shows for the player's Sims only and never about nobody
    //   fortuneadded        [58045-58047] "your fortune was added" is shown
    //   fortuneexport       [58048-58050] written fortunes stay with the fortune cookie maker when it is exported
    //   moodlampownerless   [58051-58053] a mood lamp whose owner is not in the world goes out after its two hours
    //   caravangift         [58054-58056] caravan gifts of fish and elixirs are announced, and the insect roll gives an insect
    public static partial class Fixes
    {
        const int kSobWhack = 58030, kSobLoop = 58033, kSobPotty = 58036, kSobMakeover = 58039, kSobGossip = 58042, kSobAdded = 58045, kSobExport = 58048, kSobLamp = 58051, kSobGift = 58054;
        const BindingFlags kSobAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sSobResetInfo = typeof(GameObject).GetNestedType("ResetInformation", kSobAll);
        static readonly FieldInfo sSobWhackSound = typeof(WhackASupernatural).GetField("mSoundId", kSobAll), sSobWhackFlash = typeof(WhackASupernatural).GetField("FlashScoreAlarm", kSobAll);
        static readonly Type sSobRide = typeof(MechanicalBull).GetNestedType("RideBull", kSobAll), sSobSculptOn = typeof(SculptingStation).GetNestedType("ContinueSculpture", kSobAll);
        static readonly Type sSobSculptSim = typeof(SculptingStation).GetNestedType("SculptSim", kSobAll), sSobSlots = typeof(Sims3.Store.Objects.SlotMachine).GetNestedType("PlaySlots", kSobAll);
        static readonly FieldInfo sSobRideSound = sSobRide != null ? sSobRide.GetField("mAudioHandle", kSobAll) : null, sSobSpinSound = typeof(Sims3.Store.Objects.SlotMachine).GetField("mSpinAudioHandle", kSobAll);
        static readonly FieldInfo sSobSawOn = sSobSculptOn != null ? sSobSculptOn.GetField("mSoundHandle", kSobAll) : null, sSobSawSim = sSobSculptSim != null ? sSobSculptSim.GetField("mSoundHandle", kSobAll) : null;
        static readonly Type sSobPottyTrain = typeof(PottyChair).GetNestedType("PottyTrain", kSobAll);
        static readonly FieldInfo sSobPottyOn = sSobPottyTrain != null ? sSobPottyTrain.GetField("mRemoveSkillCallback", kSobAll) : null;
        static readonly Type sSobMakeoverType = typeof(MagicMirror).GetNestedType("MagicalMakeover", kSobAll);
        static readonly MethodInfo sSobUniform = sSobMakeoverType != null ? sSobMakeoverType.GetMethod("GenerateMakeoverUniform", kSobAll) : null, sSobChange = sSobMakeoverType != null ? sSobMakeoverType.GetMethod("MagicalMakeoverDelegate", kSobAll) : null;
        static readonly MethodInfo sSobMirror = typeof(MagicMirror).GetMethod("EnterStateMachine", kSobAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Interaction<Sim, MagicMirror>) }, null);
        static readonly FieldInfo sSobHelper = sSobMakeoverType != null ? sSobMakeoverType.GetField("mSwitchOutfitHelper", kSobAll) : null;
        static readonly FieldInfo sSobFortunes = typeof(FortuneCookieMaker).GetField("mUserCreatedFortunes", kSobAll);
        static readonly Type sSobLampType = typeof(MagicMirror).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp");  // internal
        static readonly FieldInfo sSobLampSim = sSobLampType != null ? sSobLampType.GetField("mSimId", kSobAll) : null, sSobLampFairy = sSobLampType != null ? sSobLampType.GetField("mFairyViewFX", kSobAll) : null;
        static readonly MethodInfo sSobLampCasts = sSobLampType != null ? sSobLampType.GetMethod("CleanupBroadcasters", kSobAll) : null;
        delegate void SobMirrorFn(Interaction<Sim, MagicMirror> ii);
        static bool sSobImporting;  // fortunes put back by an import are not announced

        static bool SobOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As SobOn, for a change that can fail: counts only "would". SobDone counts fixed, or errors when the changed state read back is not there.
        static bool SobTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SobDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SobHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplySnObjects()
        {
            if (ShortcutOn("whackreset") && SobHave("whackreset", sSobWhackSound, "WhackASupernatural.mSoundId") && SobHave("whackreset", sSobWhackFlash, "WhackASupernatural.FlashScoreAlarm")
                && SobHave("whackreset", sSobResetInfo, "GameObject+ResetInformation"))
                Patch(typeof(WhackASupernatural), "DoReset", new Type[] { sSobResetInfo }, typeof(SobWhackHook), "ResetHook", "ResetOrig");
            if (ShortcutOn("loopsoundreset"))
            {
                if (SobHave("loopsoundreset", sSobRideSound, "MechanicalBull+RideBull.mAudioHandle")) Patch(sSobRide, "Run", Type.EmptyTypes, typeof(SobLoopHook), "RideHook", "RideOrig");
                if (SobHave("loopsoundreset", sSobSawOn, "SculptingStation+ContinueSculpture.mSoundHandle")) Patch(sSobSculptOn, "Run", Type.EmptyTypes, typeof(SobLoopHook), "SawHook", "SawOrig");
                if (SobHave("loopsoundreset", sSobSawSim, "SculptingStation+SculptSim.mSoundHandle")) Patch(sSobSculptSim, "Run", Type.EmptyTypes, typeof(SobLoopHook), "SawSimHook", "SawSimOrig");
                if (SobHave("loopsoundreset", sSobSlots, "SlotMachine+PlaySlots") && SobHave("loopsoundreset", sSobSpinSound, "SlotMachine.mSpinAudioHandle")) Patch(sSobSlots, "Run", Type.EmptyTypes, typeof(SobLoopHook), "SpinHook", "SpinOrig");
            }
            if (ShortcutOn("pottygainstop") && SobHave("pottygainstop", sSobPottyOn, "PottyChair+PottyTrain.mRemoveSkillCallback"))
                Patch(sSobPottyTrain, "Cleanup", Type.EmptyTypes, typeof(SobPottyHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("mirrormakeover") && SobHave("mirrormakeover", sSobUniform, "MagicalMakeover.GenerateMakeoverUniform") && SobHave("mirrormakeover", sSobChange, "MagicalMakeover.MagicalMakeoverDelegate")
                && SobHave("mirrormakeover", sSobMirror, "MagicMirror.EnterStateMachine") && SobHave("mirrormakeover", sSobHelper, "MagicalMakeover.mSwitchOutfitHelper"))
                Patch(sSobMakeoverType, "Run", Type.EmptyTypes, typeof(SobMakeoverHook), "RunHook", "RunOrig");
            if (ShortcutOn("mirrorgossip"))
                Patch(typeof(Gossip), "GetGossipAbout", new Type[] { typeof(Sim), typeof(Sim), typeof(Sim) }, typeof(SobGossipHook), "AboutHook", "AboutOrig");
            if (ShortcutOn("fortuneadded"))
                Patch(typeof(FortuneCookieMaker), "AddUserCreatedFortune", new Type[] { typeof(FortuneCookieMaker.FortuneType), typeof(string) }, typeof(SobAddedHook), "AddHook", "AddOrig");
            if (ShortcutOn("fortuneexport") && SobHave("fortuneexport", sSobFortunes, "FortuneCookieMaker.mUserCreatedFortunes")
                && Patch(typeof(FortuneCookieMaker), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(SobExportHook), "ExportHook", "ExportOrig"))
                Patch(typeof(FortuneCookieMaker), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(SobExportHook), "ImportHook", "ImportOrig");
            if (ShortcutOn("moodlampownerless") && SobHave("moodlampownerless", sSobLampSim, "MoodLamp.mSimId") && SobHave("moodlampownerless", sSobLampFairy, "MoodLamp.mFairyViewFX")
                && SobHave("moodlampownerless", sSobLampCasts, "MoodLamp.CleanupBroadcasters"))
                Patch(sSobLampType, "LightsOutCallback", Type.EmptyTypes, typeof(SobLampHook), "OutHook", "OutOrig");
            if (ShortcutOn("caravangift"))
                Patch(typeof(GypsyCaravan), "GetRandomItem", new Type[] { typeof(Sim) }, typeof(SobGiftHook), "GiftHook", "GiftOrig");
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------

        // Did the makeover do what it promises?
        internal static bool SobDressed(bool outfitReady, bool transformed) { return outfitReady && !transformed; }

        // Must this gossip stay silent? The mirror is EA's only caller where the Sim talks to itself.
        internal static bool SobSilent(bool mirror, bool nobody, bool playersSim) { return mirror && (nobody || !playersSim); }

        // Is the lamp left burning because its owner is not here?
        internal static bool SobLeftOn(bool lit, bool fairyInside, bool hasOwner, bool ownerHere) { return lit && !fairyInside && hasOwner && !ownerHere; }

        // What a caravan roll without a name means: 0 nothing to do, 1 announce the new item, 2 the empty insect roll.
        internal static int SobGift(bool refused, bool named, bool newItem) { return refused || named ? 0 : newItem ? 1 : 2; }

        // ---- whackreset -------------------------------------------------------------------------------------------------

        public class SobWhackHook
        {
            public void ResetHook(object resetInformation)
            {
                try
                {
                    WhackASupernatural w = (WhackASupernatural)(object)this;
                    AlarmHandle flash = (AlarmHandle)sSobWhackFlash.GetValue(w);
                    bool playing = w.mWatchBroadcaster != null;  // from the start of a game to its end
                    if (playing && SobTry("whackreset", kSobWhack))
                    {
                        Audio.StopObjectSound(w.ObjectId, (uint)sSobWhackSound.GetValue(w));
                        w.mWatchBroadcaster.Dispose();
                        w.mWatchBroadcaster = null;
                        // DoReset sets the unsigned flash count to 0, so one more callback would count on from 4 billion
                        if (flash != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(flash); sSobWhackFlash.SetValue(w, AlarmHandle.kInvalidHandle); }
                        SobDone(w.mWatchBroadcaster == null && (AlarmHandle)sSobWhackFlash.GetValue(w) == AlarmHandle.kInvalidHandle, kSobWhack);  // the sound cannot be read
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobWhack + 2]++; }
                ResetOrig(resetInformation);
            }
            public void ResetOrig(object resetInformation) { }
        }

        // ---- loopsoundreset ---------------------------------------------------------------------------------------------

        // After a run that was cut off: stops the loop sound EA's stop event never reached.
        static void SobStop(object holder, FieldInfo handle, GameObject on)
        {
            try
            {
                uint h = (uint)handle.GetValue(holder);
                if (h == 0u || on == null || !SobTry("loopsoundreset", kSobLoop)) return;
                Audio.StopObjectSound(on.ObjectId, h);
                handle.SetValue(holder, 0u);
                SobDone(true, kSobLoop);  // tried: whether a sound still plays cannot be read
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSobLoop + 2]++; }
        }

        public class SobLoopHook
        {
            public bool RideHook()
            {
                bool done = false;
                try { bool r = RideOrig(); done = true; return r; }
                finally { if (!done) SobStop(this, sSobRideSound, ((InteractionInstance)(object)this).Target as GameObject); }
            }
            public bool RideOrig() { return false; }
            public bool SawHook()
            {
                bool done = false;
                try { bool r = SawOrig(); done = true; return r; }
                finally { if (!done) SobStop(this, sSobSawOn, ((InteractionInstance)(object)this).InstanceActor); }
            }
            public bool SawOrig() { return false; }
            public bool SawSimHook()
            {
                bool done = false;
                try { bool r = SawSimOrig(); done = true; return r; }
                finally { if (!done) SobStop(this, sSobSawSim, ((InteractionInstance)(object)this).InstanceActor); }
            }
            public bool SawSimOrig() { return false; }
            public bool SpinHook()
            {
                bool done = false;
                GameObject machine = ((InteractionInstance)(object)this).Target as GameObject;
                try { bool r = SpinOrig(); done = true; return r; }
                finally { if (!done) SobStop(machine, sSobSpinSound, machine); }
            }
            public bool SpinOrig() { return false; }
        }

        // ---- pottygainstop ----------------------------------------------------------------------------------------------

        public class SobPottyHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    if (!(bool)sSobPottyOn.GetValue(this)) return;  // the lesson never started
                    Sim t = ((Interaction<Sim, Sim>)(object)this).Target;
                    if (t == null || t.HasBeenDestroyed || t.SkillManager == null) return;
                    Skill s = t.SkillManager.GetElement(SkillNames.PottyTrain);
                    if (s == null || s.SkillGainRate <= 0f || !SobTry("pottygainstop", kSobPotty)) return;  // 0 after a finished lesson
                    s.StopSkillGain();
                    SobDone(s.SkillGainRate <= 0f, kSobPotty);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobPotty + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // ---- mirrormakeover ---------------------------------------------------------------------------------------------

        public class SobMakeoverHook
        {
            public bool RunHook()
            {
                Interaction<Sim, MagicMirror> i = (Interaction<Sim, MagicMirror>)(object)this;
                Sim a = i.Actor;
                if (!ShortcutOn("mirrormakeover"))
                {
                    bool had = a.OccultManager.HasAnyOccultType(), r = RunOrig();
                    if (r == had && SobDressed(sSobHelper.GetValue(this) != null, a.DoesSimHaveTransformationBuff()) != r) PatchCounters()[kSobMakeover]++;
                    return r;
                }
                // EA's steps; only the success value differs
                if (!i.Target.Route(i)) return false;
                i.StandardEntry();
                ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), this, sSobUniform))();
                ((SobMirrorFn)Delegate.CreateDelegate(typeof(SobMirrorFn), sSobMirror))(i);  // static; can yield, so no Invoke
                i.AddOneShotScriptEventHandler(101u, (SacsEventHandler)Bind(typeof(SacsEventHandler), this, sSobChange));
                i.BeginCommodityUpdates();
                a.LookAtManager.DisableLookAts();
                i.AnimateSim("GetAMagicalMakeover");
                bool ok = SobDressed(sSobHelper.GetValue(this) != null, a.DoesSimHaveTransformationBuff());
                if (ok != a.OccultManager.HasAnyOccultType()) PatchCounters()[kSobMakeover + 1]++;
                a.LookAtManager.EnableLookAts();
                i.EndCommodityUpdates(ok);
                i.AnimateSim("LeaveMirror");
                i.StandardExit();
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // ---- mirrorgossip -----------------------------------------------------------------------------------------------

        public class SobGossipHook
        {
            public static string AboutHook(Sim speaker, Sim listener, Sim about)
            {
                try
                {
                    // no text: the mirror then shows nothing and goes on
                    if (speaker != null && SobSilent(speaker == listener, about == null, speaker.IsSelectable) && SobOn("mirrorgossip", kSobGossip))
                    {
                        if (about != null) Relationship.Get(speaker, about, true);  // EA's own side effect
                        return null;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobGossip + 2]++; }
                return AboutOrig(speaker, listener, about);
            }
            public static string AboutOrig(Sim speaker, Sim listener, Sim about) { return null; }
        }

        // ---- fortuneadded, fortuneexport ----------------------------------------------------------------------------------

        public class SobAddedHook
        {
            public void AddHook(FortuneCookieMaker.FortuneType fortuneType, string fortune)
            {
                AddOrig(fortuneType, fortune);  // EA's only caller is Write Fortune
                try
                {
                    if (sSobImporting || !SobTry("fortuneadded", kSobAdded)) return;
                    // the notice EA builds and drops
                    string text = Localization.LocalizeString("Gameplay/Objects/Appliances/FortuneCookieMaker/WriteFortune:WriteFortuneTNS");
                    SobDone(!string.IsNullOrEmpty(text) && StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kGameMessagePositive)) != null, kSobAdded);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobAdded + 2]++; }
            }
            public void AddOrig(FortuneCookieMaker.FortuneType fortuneType, string fortune) { }
        }

        static uint SobKey(FortuneCookieMaker.FortuneType t) { return ResourceUtils.HashString32("ts3fixes.FortuneCookieMaker.Written." + t); }

        public class SobExportHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    Dictionary<FortuneCookieMaker.FortuneType, List<string>> all = (Dictionary<FortuneCookieMaker.FortuneType, List<string>>)sSobFortunes.GetValue(this);
                    if (all == null || all.Count == 0 || !SobTry("fortuneexport", kSobExport)) return r;
                    bool ok = true;
                    foreach (KeyValuePair<FortuneCookieMaker.FortuneType, List<string>> k in all)
                        if (k.Value != null && k.Value.Count > 0 && !writer.WriteString(SobKey(k.Key), k.Value.ToArray())) ok = false;  // EA's reader skips keys it does not know
                    SobDone(ok, kSobExport);  // the stream took them; the import reads them back
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobExport + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                if (!ShortcutOn("fortuneexport")) return r;
                try
                {
                    FortuneCookieMaker m = (FortuneCookieMaker)(object)this;
                    sSobImporting = true;
                    foreach (FortuneCookieMaker.FortuneType t in Enum.GetValues(typeof(FortuneCookieMaker.FortuneType)))
                    {
                        string[] written;
                        if (m.GetNumUserCreatedFortunesOfType(t) == 0 && reader.ReadString(SobKey(t), out written) && written != null)
                            foreach (string s in written) if (!string.IsNullOrEmpty(s)) m.AddUserCreatedFortune(t, s);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobExport + 2]++; }
                finally { sSobImporting = false; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- moodlampownerless --------------------------------------------------------------------------------------------

        public class SobLampHook
        {
            public void OutHook()
            {
                OutOrig();
                try
                {
                    IUserControlledLight l = (IUserControlledLight)(object)this;
                    ulong id = (ulong)sSobLampSim.GetValue(l);
                    if (id == 0uL) return;  // turned off, by EA
                    SimDescription owner = SimDescription.Find(id);
                    if (!SobLeftOn(l.IsLightOn(), sSobLampFairy.GetValue(l) != null, true, owner != null && owner.CreatedSim != null) || !SobTry("moodlampownerless", kSobLamp)) return;
                    // the three lines of EA's Turn Off
                    l.SwitchLight(false, true);
                    ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), l, sSobLampCasts))();
                    sSobLampSim.SetValue(l, 0uL);
                    SobDone(!l.IsLightOn(), kSobLamp);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobLamp + 2]++; }
            }
            public void OutOrig() { }
        }

        // ---- caravangift ------------------------------------------------------------------------------------------------

        // A random insect, as EA picks its seeds in the same method: the rarity first, each equally likely, then the kind.
        static IHazInsect SobInsect()
        {
            Dictionary<InsectRarity, List<InsectType>> byRarity = new Dictionary<InsectRarity, List<InsectType>>();
            foreach (KeyValuePair<InsectType, InsectData> k in InsectData.sData)
            {
                InsectData d = k.Value;
                if (d == null || !d.ShowInCollectionJournal || d is NaniteData || d.RequiredWorld != WorldName.Undefined) continue;  // no nanites, none of another world
                List<InsectType> l;
                if (!byRarity.TryGetValue(d.Rarity, out l)) byRarity[d.Rarity] = l = new List<InsectType>();
                l.Add(k.Key);
            }
            if (byRarity.Count == 0) return null;
            return Terrain.WerewolfHuntTerrain.CreateTerrarium(RandomUtil.GetRandomObjectFromList(RandomUtil.GetRandomObjectFromList(new List<List<InsectType>>(byRarity.Values))));
        }

        public class SobGiftHook
        {
            public string GiftHook(Sim sim)
            {
                Dictionary<IGameObject, bool> had = null;
                try
                {
                    had = new Dictionary<IGameObject, bool>();
                    foreach (IGameObject o in sim.Inventory.FindAll<IGameObject>(false)) had[o] = true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobGift + 2]++; had = null; }
                string name = GiftOrig(sim);
                if (had == null) return name;
                try
                {
                    if (name == null || name.Length > 0 || sim.IsNPC) return name;  // refused by a full inventory, or named by EA; an NPC gets no notice, and its inventory destroys the gift
                    IGameObject gift = null;
                    foreach (IGameObject o in sim.Inventory.FindAll<IGameObject>(false)) if (!had.ContainsKey(o)) { gift = o; break; }
                    int what = SobGift(false, false, gift != null);
                    if (what == 0 || !SobTry("caravangift", kSobGift)) return name;
                    if (what == 2)
                    {
                        gift = SobInsect() as IGameObject;
                        if (gift == null) { SobDone(false, kSobGift); return name; }
                        if (!sim.Inventory.TryToAdd(gift)) { gift.Destroy(); return null; }  // as EA
                    }
                    name = gift.GetLocalizedName();  // EA's caller shows the notice for a name
                    SobDone(sim.Inventory.Contains(gift) && !string.IsNullOrEmpty(name), kSobGift);
                    return name;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSobGift + 2]++; return name; }
            }
            public string GiftOrig(Sim sim) { return null; }
        }
    }
}
