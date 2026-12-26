using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Five witch fixes (docs/6202), each behind its own switch, all ON by default (EA bug fixes) [verified, decompiled]:
    //
    // wandattemptkeep (kWandAttemptKeep): MagicWand.AttemptToCastSpell.Cleanup always puts the wand into the Sim's inventory, also when
    //   the action was cancelled in the queue, the route failed or a witch is using the wand. Fix: only when this run took the wand.
    //   Counters [51040] would, [51041] fixed, [51042] errors.
    // dueltopic (kDuelTopic): the topic behind "Challenge to Spellcasting Duel" is added only together with a first wand
    //   (Sim.GrantMagicWand). A Sim rebuilt later has a wand and no topics. Fix: OccultWitch.SetupInstantiatedSim, where EA adds its
    //   "Witch Topic" every time, adds it too; one pass at world load for saves. Counters [51043] / [51044] / [51045].
    // fireplacewand (kFireplaceWand): lighting or putting out a fireplace by magic takes the wand out of the inventory
    //   (PrepareForUse) and gives it back only at the end of the animation. A reset in between loses it and leaves IsCastingSpell
    //   on. Fix: Cleanup gives it back, as every spell's Cleanup does. Counters [51046] / [51047] / [51048].
    // favwandkeep (kFavWandKeep): SpellcastingSkill.FavoriteWand is one object, and neither ExportContent nor MergeTravelData carries
    //   it, so after a trip she uses her most expensive wand. Fix: the kind of wand is remembered (in memory, nothing is written to
    //   the save) and a wand of that kind in her inventory becomes the favourite again. Counters [51049] / [51050] / [51051].
    // beanluck (kBeanLuck): the jelly bean results Feeling Lucky and Feeling Unlucky are refused by the buffs' ShouldAdd unless the
    //   running interaction carries IAllowLuckyBuff / IAllowUnluckyBuff; the player's bean has only the first, the autonomous one
    //   neither. Fix: both bean interactions count as allowed. Counters [51052] / [51053] / [51054]. 51055-51059 spare.
    //
    // They apply to all Sims (EA bug fixes, docs/1024). No tuning value changes and no player order is touched.
    public static partial class Fixes
    {
        const int kWakWould = 51040, kWakFixed = 51041, kWakErrors = 51042;
        const int kDutWould = 51043, kDutFixed = 51044, kDutErrors = 51045;
        const int kFpwWould = 51046, kFpwFixed = 51047, kFpwErrors = 51048;
        const int kFwkWould = 51049, kFwkFixed = 51050, kFwkErrors = 51051;
        const int kBnlWould = 51052, kBnlFixed = 51053, kBnlErrors = 51054;
        const string kDutTopic = "ChallengeToSpellcastingDuel";

        static readonly FieldInfo sFpwLight = typeof(Fireplace.LightFire).GetField("mWand", kInstAll);
        static readonly FieldInfo sFpwOut = typeof(Fireplace.PutOutFireInteraction).GetField("mWand", kInstAll);
        static readonly Dictionary<object, bool> sWakTook = new Dictionary<object, bool>();  // attempts that took the wand, until their Cleanup
        static readonly Dictionary<ulong, Type> sFwkKind = new Dictionary<ulong, Type>();  // SimDescriptionId -> kind of favourite wand at the last export
        static readonly Type sBnlBush = typeof(Fireplace).Assembly.GetType("Sims3.Gameplay.Objects.Decorations.JellyBeanBush");  // internal
        static readonly Type sBnlEat = sBnlBush != null ? sBnlBush.GetNestedType("EatJellyBean", BindingFlags.Public | BindingFlags.NonPublic) : null;
        static readonly Type sBnlEatAuto = sBnlBush != null ? sBnlBush.GetNestedType("EatJellyBeanAutonomously", BindingFlags.Public | BindingFlags.NonPublic) : null;
        static bool sDutLoadHooked;

        static void ApplyWitchWands()
        {
            if (ShortcutOn("wandattemptkeep")
                && Patch(typeof(MagicWand.AttemptToCastSpell), "RunFromInventory", Type.EmptyTypes, typeof(WakHook), "InvHook", "InvOrig"))
                Patch(typeof(MagicWand.AttemptToCastSpell), "Cleanup", Type.EmptyTypes, typeof(WakHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("dueltopic"))
            {
                Patch(typeof(OccultWitch), "SetupInstantiatedSim", new Type[] { typeof(Sim) }, typeof(DutHook), "SetupHook", "SetupOrig");
                if (!sDutLoadHooked) { sDutLoadHooked = true; World.OnWorldLoadFinishedEventHandler += DutLoadPass; }
            }
            if (ShortcutOn("fireplacewand"))
            {
                if (sFpwLight == null || sFpwOut == null) AppliedLog().Add("fireplacewand: not found: Fireplace.LightFire.mWand or PutOutFireInteraction.mWand");
                else
                {
                    Patch(typeof(Fireplace.LightFire), "Cleanup", Type.EmptyTypes, typeof(FpwLightHook), "CleanupHook", "CleanupOrig");
                    Patch(typeof(Fireplace.PutOutFireInteraction), "Cleanup", Type.EmptyTypes, typeof(FpwOutHook), "CleanupHook", "CleanupOrig");
                }
            }
            if (ShortcutOn("favwandkeep"))
            {
                Patch(typeof(SpellcastingSkill), "ExportContent", new Type[] { typeof(IPropertyStreamWriter) }, typeof(FwkSkillHook), "ExportHook", "ExportOrig");
                Patch(typeof(MagicWand), "GetWandToUse", new Type[] { typeof(Sim), typeof(SpellcastingSkill) }, typeof(FwkHook), "PickHook", "PickOrig");
            }
            if (ShortcutOn("beanluck"))
            {
                Type[] a = new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) };
                if (sBnlEat == null || sBnlEatAuto == null) AppliedLog().Add("beanluck: not found: JellyBeanBush.EatJellyBean or EatJellyBeanAutonomously");
                else
                {
                    Patch(typeof(BuffFeelingLucky), "ShouldAdd", a, typeof(BnlLuckyHook), "AddHook", "AddOrig");
                    Patch(typeof(BuffFeelingUnlucky), "ShouldAdd", a, typeof(BnlUnluckyHook), "AddHook", "AddOrig");
                }
            }
        }

        // ---- pure rules (also used by the checks) ----

        // Did this attempt take the wand? The mark says so; after a load in mid-attempt (no mark) the wand itself does: in the Sim's
        // hand, or neither in the world nor in any inventory.
        internal static bool WakTook(bool marked, bool inHand, bool inWorld, bool inInventory) { return marked || inHand || (!inWorld && !inInventory); }

        // Is the wand still out for this fireplace? (in the use list, or the witch is still marked as casting; never when it is back)
        internal static bool FpwOut(bool inInventory, bool inUse, bool casting) { return !inInventory && (inUse || casting); }

        // Look for a wand of the old kind? Not while the favourite exists: it may be in her hand or put down somewhere.
        internal static bool FwkLost(bool hasFavourite, bool destroyed) { return !hasFavourite || destroyed; }

        // ---- wandattemptkeep ----

        public class WakHook : Interaction<Sim, MagicWand>
        {
            protected override bool Run() { return false; }  // never used: only the swapped methods below are

            public bool InvHook()
            {
                sWakTook[this] = true;  // Run took it into the inventory just before, or it was there already
                return InvOrig();
            }
            public bool InvOrig() { return false; }

            public void CleanupHook()
            {
                int[] c = PatchCounters();
                bool leave = false;
                try
                {
                    bool marked = sWakTook.Remove(this);
                    MagicWand w = Target;
                    if (w != null && !WakTook(marked, w.Parent == Actor, w.InWorld, w.InInventory) && !(Actor.Inventory != null && Actor.Inventory.Contains(w)))
                    {
                        if (ShortcutOn("wandattemptkeep")) { c[kWakFixed]++; leave = true; }
                        else c[kWakWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWakErrors]++; }
                if (leave) base.Cleanup();  // no jig and no effect exist before RunFromInventory
                else CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- dueltopic ----

        static void DutAdd(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SocialComponent == null || s.SimDescription == null || !s.IsHuman || !s.SimDescription.TeenOrAbove
                || !s.SimDescription.IsWitch || ActiveTopic.HasTopic(s, kDutTopic)) return;  // EA's own age test in GrantMagicWand
            int[] c = PatchCounters();
            if (!ShortcutOn("dueltopic")) { c[kDutWould]++; return; }
            ActiveTopic.AddToSim(s, kDutTopic);
            c[kDutFixed]++;
        }

        static void DutLoadPass(object sender, EventArgs e)
        {
            try { foreach (Sim s in LotManager.Actors) DutAdd(s); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDutErrors]++; }
        }

        public class DutHook
        {
            public void SetupHook(Sim owningSim)
            {
                SetupOrig(owningSim);
                try { DutAdd(owningSim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDutErrors]++; }
            }
            public void SetupOrig(Sim owningSim) { }
        }

        // ---- fireplacewand ----

        static void FpwReturn(InteractionInstance i, FieldInfo wand)
        {
            int[] c = PatchCounters();
            try
            {
                MagicWand w = wand.GetValue(i) as MagicWand;
                Sim s = i.InstanceActor;
                if (w == null || w.HasBeenDestroyed || s == null || s.HasBeenDestroyed || s.Inventory == null) return;
                OccultWitch o = s.OccultManager != null ? s.OccultManager.GetOccultType(OccultTypes.Witch) as OccultWitch : null;
                if (!FpwOut(s.Inventory.Contains(w), w.IsActorUsingMe(s), o != null && o.IsCastingSpell)) return;
                if (!ShortcutOn("fireplacewand")) { c[kFpwWould]++; return; }
                w.FinishUsing(s);
                c[kFpwFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFpwErrors]++; }
        }

        public class FpwLightHook
        {
            public void CleanupHook()
            {
                FpwReturn((InteractionInstance)(object)this, sFpwLight);
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        public class FpwOutHook
        {
            public void CleanupHook()
            {
                FpwReturn((InteractionInstance)(object)this, sFpwOut);
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- favwandkeep ----

        public class FwkSkillHook
        {
            public bool ExportHook(IPropertyStreamWriter writer)
            {
                try
                {
                    SpellcastingSkill k = (SpellcastingSkill)(object)this;
                    if (k.FavoriteWand != null && k.SkillOwner != null) sFwkKind[k.SkillOwner.SimDescriptionId] = k.FavoriteWand.GetType();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFwkErrors]++; }
                return ExportOrig(writer);
            }
            public bool ExportOrig(IPropertyStreamWriter writer) { return false; }
        }

        public class FwkHook
        {
            public static MagicWand PickHook(Sim actor, SpellcastingSkill spellcasting)
            {
                int[] c = PatchCounters();
                try
                {
                    if (spellcasting != null && spellcasting.SkillOwner != null && FwkLost(spellcasting.FavoriteWand != null, spellcasting.FavoriteWand != null && spellcasting.FavoriteWand.HasBeenDestroyed))
                    {
                        Type kind;
                        if (spellcasting.FavoriteWand != null) kind = spellcasting.FavoriteWand.GetType();
                        else sFwkKind.TryGetValue(spellcasting.SkillOwner.SimDescriptionId, out kind);
                        if (kind != null)
                            foreach (MagicWand w in actor.Inventory.FindAll<MagicWand>(false))
                                if (w != null && w.GetType() == kind)
                                {
                                    if (!ShortcutOn("favwandkeep")) { c[kFwkWould]++; break; }
                                    spellcasting.FavoriteWand = w;  // EA's code below picks it (not with Magic Hands, as before)
                                    c[kFwkFixed]++;
                                    break;
                                }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFwkErrors]++; }
                return PickOrig(actor, spellcasting);
            }
            public static MagicWand PickOrig(Sim actor, SpellcastingSkill spellcasting) { return null; }
        }

        // ---- beanluck ----

        // EA refused the moodlet: was it only for the missing marker of a jelly bean?
        static bool BnlBean(BuffManager bm)
        {
            InteractionInstance i = bm != null && bm.Actor != null ? bm.Actor.CurrentInteraction : null;
            return i != null && (sBnlEat.IsInstanceOfType(i) || sBnlEatAuto.IsInstanceOfType(i));
        }

        static bool BnlAllow()
        {
            bool on = ShortcutOn("beanluck");
            PatchCounters()[on ? kBnlFixed : kBnlWould]++;
            return on;
        }

        // The hooks derive from Buff so that base.ShouldAdd is EA's shared test (a non-virtual call).
        public class BnlLuckyHook : Buff
        {
            public BnlLuckyHook(BuffData info) : base(info) { }
            public bool AddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                if (AddOrig(bm, axisEffected, moodValue)) return true;
                return BnlBean(bm) && base.ShouldAdd(bm, axisEffected, moodValue) && BnlAllow();
            }
            public bool AddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; }
        }

        public class BnlUnluckyHook : Buff
        {
            public BnlUnluckyHook(BuffData info) : base(info) { }
            public bool AddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                if (AddOrig(bm, axisEffected, moodValue)) return true;
                return BnlBean(bm) && base.ShouldAdd(bm, axisEffected, moodValue) && BnlAllow();
            }
            public bool AddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; }
        }
    }
}
