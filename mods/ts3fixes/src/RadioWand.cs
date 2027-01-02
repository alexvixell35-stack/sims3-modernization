using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.BrainEnhancingMachine;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Radio interviews, items put down for a spell, random remote viewing, the light of the pool bar (docs/11802). Four switches, all ON by
    // default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   radiointerview     [105060-105062] a good interview makes the radio station popular, a failed one does not
    //   convertputback     [105063-105065] an item from the pocket goes back there when the conversion spell breaks off or fails
    //   remoteviewvalid    [105066-105068] a random remote viewing looks at a Sim whom the menu would offer
    //   poolbarlight       [105069-105071] the pool bar's light stays on after the bartender when it was on before him
    public static partial class Fixes
    {
        const int kRwdTalk = 105060, kRwdBack = 105063, kRwdView = 105066, kRwdLight = 105069;
        const BindingFlags kRwdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). RwdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool RwdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void RwdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool RwdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate float RwdFloatFn();
        delegate void RwdVoidFn();
        static readonly Type sRwdTalk = typeof(MobileRadioStation).GetNestedType("ConductInterview", kRwdAll), sRwdView = typeof(BrainEnhancingMachinePro.RemoteViewing);
        static readonly FieldInfo sRwdBump = sRwdTalk == null ? null : sRwdTalk.GetField("kRadioPersonalityBump", kRwdAll), sRwdFame = typeof(MobileRadioStation).GetField("mRadioPersonality", kRwdAll),
            sRwdSeen = sRwdView.GetField("mSimToSpyOn", kRwdAll), sRwdRandom = sRwdView.GetField("mRandomSimSpiedOn", kRwdAll), sRwdLit = typeof(PoolBar).GetField("mLightOn", kRwdAll);
        static readonly MethodInfo sRwdMult = typeof(MobileRadioStation).GetMethod("GetAlignmentMultiplier", kRwdAll, null, Type.EmptyTypes, null), sRwdLamp = typeof(PoolBar).GetMethod("UpdateLight", kRwdAll, null, Type.EmptyTypes, null);

        static void ApplyRadioWand()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sRwdBars.Clear(); };  // a bar that was lit in the game played before says nothing about this one
            if (ShortcutOn("radiointerview") && RwdHave("radiointerview", sRwdBump, "ConductInterview.kRadioPersonalityBump") && RwdHave("radiointerview", sRwdFame, "MobileRadioStation.mRadioPersonality") && RwdHave("radiointerview", sRwdMult, "MobileRadioStation.GetAlignmentMultiplier"))
            {
                Patch(sRwdTalk, "RunCommon", new Type[] { typeof(bool) }, typeof(RwdTalkHook), "TalkHook", "TalkOrig");
                Patch(typeof(MobileRadioStation), "ChangeRadioPersonality", new Type[] { typeof(float) }, typeof(RwdFameHook), "FameHook", "FameOrig");
            }
            if (ShortcutOn("convertputback"))
                Patch(typeof(MagicWand.CastConvert), "Run", Type.EmptyTypes, typeof(RwdCastHook), "CastHook", "CastOrig");
            if (ShortcutOn("remoteviewvalid") && RwdHave("remoteviewvalid", sRwdSeen, "RemoteViewing.mSimToSpyOn") && RwdHave("remoteviewvalid", sRwdRandom, "RemoteViewing.mRandomSimSpiedOn"))
                Patch(sRwdView, "Run", Type.EmptyTypes, typeof(RwdViewHook), "ViewHook", "ViewOrig");
            if (ShortcutOn("poolbarlight") && RwdHave("poolbarlight", sRwdLit, "PoolBar.mLightOn") && RwdHave("poolbarlight", sRwdLamp, "PoolBar.UpdateLight"))
                Patch(typeof(PoolBar), "EnterExitBarAsBartender", new Type[] { typeof(Sim), typeof(bool) }, typeof(RwdBarHook), "BarHook", "BarOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal static float RwdFame(float was, float bump) { return Math.Max(0f, Math.Min(100f, was + bump)); }

        // EA's own test for the menu of the machine.
        internal static bool RwdMaySee(bool teenOrBelow, bool dying, bool dead, bool sameLot) { return !teenOrBelow && !dying && !dead && !sameLot; }

        // Does the light stay on when the bartender leaves? It was on before he came, and nobody has turned it off since.
        internal static bool RwdKeepLight(bool before, bool now) { return before && now; }

        // ---- radiointerview ----------------------------------------------------------------------------------------------

        public class RwdTalkHook
        {
            public bool TalkHook(bool fromInventory)
            {
                bool good = TalkOrig(fromInventory);  // true only after all questions without offence
                try
                {
                    MobileRadioStation radio = ((InteractionInstance)(object)this).Target as MobileRadioStation;
                    if (!good || radio == null || radio.HasBeenDestroyed || !RwdTry("radiointerview", kRwdTalk)) return good;
                    float to = RwdFame((float)sRwdFame.GetValue(radio), (float)sRwdBump.GetValue(null) * ((RwdFloatFn)Bind(typeof(RwdFloatFn), radio, sRwdMult))());
                    sRwdFame.SetValue(radio, to);
                    RwdDone((float)sRwdFame.GetValue(radio) == to, kRwdTalk);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRwdTalk + 2]++; }
                return good;
            }
            public bool TalkOrig(bool fromInventory) { return false; }
        }

        // EA calls it from an interview only when that has failed.
        public class RwdFameHook
        {
            public void FameHook(float scoreDelta)
            {
                Sim s = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                InteractionInstance i = s == null ? null : s.CurrentInteraction;
                if (i == null || i.GetType() != sRwdTalk || (object)i.Target != (object)this || !RwdTry("radiointerview", kRwdTalk)) { FameOrig(scoreDelta); return; }
                RwdDone(true, kRwdTalk);
            }
            public void FameOrig(float scoreDelta) { }
        }

        // ---- convertputback ----------------------------------------------------------------------------------------------

        static readonly FieldInfo sRwdPoof = typeof(MagicWand.CastConvert).GetField("mPoofEffect", kRwdAll);
        const string kRwdFishKeep = "convertfishkeep";  // a switch of pull request 1641; a build without it reads it as off

        public class RwdCastHook
        {
            public bool CastHook()
            {
                MagicWand.CastConvert cast = (MagicWand.CastConvert)(object)this;
                GameObject item = cast.Target;
                bool pocket = item != null && item.InInventory;
                NameComponent called = pocket && item is Fish ? item.NameComponent : null;
                bool r = CastOrig();
                if (!pocket || r) return r;
                // A disaster uses the item up (EA's OnSpellEpicFailure). In a failed spell only that makes the puff of smoke, and it is there
                // before the item is seen as destroyed.
                if (sRwdPoof != null && sRwdPoof.GetValue(this) != null) return r;
                string name = called == null ? null : called.Name;
                // convertfishkeep (docs/6300, WitchSpells.cs) may just have destroyed the old fish, its bowl standing on the ground. That shows
                // only after a yield: without it the dying fish goes into the pocket and the bowl with the living one is thrown away.
                if (cast.Target != item && ShortcutOn("convertputback") && ShortcutOn(kRwdFishKeep)) Simulator.Sleep(0u);
                RwdPocket(cast.InstanceActor, item, cast.Target, name);
                return r;
            }
            public bool CastOrig() { return false; }
        }

        // item: what was in the pocket; laid: what the spell was cast at. For a fish that is a bowl with a copy of it.
        static void RwdPocket(Sim s, GameObject item, GameObject laid, string name)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.Inventory == null) return;
                if (laid != null && laid.HasBeenDestroyed) return;  // used up: the old fish, out of the world, must not come back for its bowl
                GameObject bowl = laid == item ? null : laid;
                GameObject lying = bowl ?? item;
                if (lying == null || lying.HasBeenDestroyed || lying.InInventory || !item.HasBeenDestroyed && item.InInventory) return;
                if (lying.InWorld && lying.LotCurrent != s.LotCurrent || lying.Parent is Sim && lying.Parent != s) return;
                foreach (Sim u in lying.ActorsUsingMe) if (u != null && u != s) return;
                Fish.IFishBowl full = bowl as Fish.IFishBowl;
                if (full != null && full.FishInBowl == null) return;  // somebody has taken the fish out of the bowl: no second one
                if (!RwdTry("convertputback", kRwdBack)) return;
                GameObject again = item.HasBeenDestroyed ? RwdFishAgain(item as Fish, name) : null;
                if (again != null) item = again;
                else if (item.HasBeenDestroyed) { item = bowl; bowl = null; }  // the copy in the bowl is all that is left of the fish
                if (item.InUse) item.RemoveFromUseList(s);
                // TryToAdd destroys what an NPC gets and still says yes (Inventory.AddInternal); TryToAddTemporary keeps it
                bool there = s.IsNPC ? s.Inventory.TryToAddTemporary(item) : s.Inventory.TryToAdd(item);
                if (there && bowl != null) bowl.Destroy();
                if (!there && again != null) again.Destroy();  // no room: the bowl stays with its fish
                RwdDone(there && !item.HasBeenDestroyed && item.InInventory, kRwdBack);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRwdBack + 2]++; }
        }

        // A fish like the one that is gone: same kind, weight, angler and name. The one in the bowl is always of the lowest weight (FishBowlBase.OnCreation).
        static Fish RwdFishAgain(Fish gone, string name)
        {
            Fish f = gone == null ? null : gone.CloneForOmniPlant() as Fish;
            NameComponent n = f == null || name == null ? null : f.NameComponent;
            if (n != null) n.SetName(name);
            return f;
        }

        // ---- remoteviewvalid ---------------------------------------------------------------------------------------------

        static bool RwdMaySee(Sim s, Sim viewer)
        {
            return s != null && s != viewer && !s.HasBeenDestroyed && RwdMaySee(s.SimDescription.TeenOrBelow, s.IsDying(), s.SimDescription.IsDead, s.LotCurrent == viewer.LotCurrent);
        }

        public class RwdViewHook
        {
            public bool ViewHook()
            {
                try
                {
                    Sim me = ((InteractionInstance)(object)this).InstanceActor;
                    if ((bool)sRwdRandom.GetValue(this) && !RwdMaySee((Sim)sRwdSeen.GetValue(this), me))
                    {
                        List<Sim> l = new List<Sim>();
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (RwdMaySee(s, me)) l.Add(s);
                        if (l.Count > 0 && RwdTry("remoteviewvalid", kRwdView))
                        {
                            sRwdSeen.SetValue(this, RandomUtil.GetRandomObjectFromList(l));
                            RwdDone(RwdMaySee((Sim)sRwdSeen.GetValue(this), me), kRwdView);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRwdView + 2]++; }
                return ViewOrig();
            }
            public bool ViewOrig() { return false; }
        }

        // ---- poolbarlight ------------------------------------------------------------------------------------------------

        static readonly List<ulong> sRwdBars = new List<ulong>();  // bars whose light was on before the bartender came; after a load EA's rule holds once

        public class RwdBarHook
        {
            public void BarHook(Sim actor, bool exiting)
            {
                PoolBar bar = (PoolBar)(object)this;
                bool lit = (bool)sRwdLit.GetValue(bar);
                bool before = sRwdBars.Remove(bar.ObjectId.Value);
                BarOrig(actor, exiting);
                try
                {
                    if (!exiting) { if (lit) sRwdBars.Add(bar.ObjectId.Value); return; }
                    if (!RwdKeepLight(before, lit) || !RwdTry("poolbarlight", kRwdLight)) return;
                    sRwdLit.SetValue(bar, true);
                    ((RwdVoidFn)Bind(typeof(RwdVoidFn), bar, sRwdLamp))();
                    RwdDone((bool)sRwdLit.GetValue(bar), kRwdLight);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRwdLight + 2]++; }
            }
            public void BarOrig(Sim actor, bool exiting) { }
        }
    }
}
