using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // influenceunlock (tuning kInfluenceUnlock, ON by default, restores EA intent; docs/5301). Social group (influence)
    // unlocks a Sim reached while it was not playable are delivered once it is.
    //
    // [verified, decompiled] InfluenceSkill.ExecuteUnlockDelegates raises mCurrentUnlockLevel and runs that level's
    // delegate once. NPC levels rise (story progression ChangeSocialGroupInfluence -> ForceGainPointsForLevelUp ->
    // SkillLeveledUp -> CheckForUnlocks). The delegates give their object part only to a playable or instantiated owner:
    //  - Nerd level 1: a video game system into the family inventory, only when selectable;
    //  - Rebel level 1: tag bag and megaphone, only with a Sim object; level 3: the Rebel phone skin, only when selectable;
    //  - level 4 of all three: SocialGroupTraitEnabled is set, the social-group trait picker opens only when selectable.
    // EA's catch-up hook for this, IHasUnlockObjects.GrantUnlockObjects (Sim.GrantSpecialObjects at instantiation,
    // move-in, age-up), only calls CheckForUnlocks, which does nothing once mCurrentUnlockLevel is past the level.
    // In game: a townie made a Rebel / Nerd by story progression and later played has no tag bag, megaphone or console,
    // no Rebel phone skin, and an open trait slot without the social-group trait prompt.
    // Fix, after EA's Sim.OnBecameSelectable and after EA's Sim.GrantUnlockObjects, for a selectable human:
    //  - trait picker: SocialGroupTraitEnabled with no SocialGroupTrait -> EA's own UnlockSocialGroupTrait with the
    //    highest influence skill at unlock level 4+ (and that skill's kSuggestedTraits): EA's picker, once per pending state
    //    (a pick or EA's Cancel fills the trait);
    //  - phone skin: Rebel unlock level 3+ and the smart phone lacks the Rebel skin -> EA's UnlockPhoneSkin;
    //  - objects (EA's object names and Find guards): only from OnBecameSelectable in live play (not at world load, not on
    //    a trip, not from GrantUnlockObjects) and only for a Sim nobody ever played (IucNeverPlayed), so a family played in
    //    turns gets nothing twice. A console anywhere in the house, or a bag or megaphone there, counts as owned.
    // mCurrentUnlockLevel is never written. No tuning value changes. No unlock notifications are repeated.
    //
    // Counters: [45410] objects given, [45411] phone skins unlocked, [45412] trait pickers opened, [45413] would
    // (runtime switch off: something pending), [45414] errors. Check: InfluenceUnlockChecks.cs.
    public static partial class Fixes
    {
        const int kIucItems = 45410, kIucSkin = 45411, kIucPicker = 45412, kIucWould = 45413, kIucErrors = 45414;
        const BindingFlags kIucAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sIucUnlockTrait = typeof(InfluenceSkill).GetMethod("UnlockSocialGroupTrait", kIucAll, null, new Type[] { typeof(SimDescription), typeof(TraitNames[]) }, null);
        static readonly FieldInfo sIucBag = typeof(InfluenceSkillRebel).GetField("kDuffelBagNameMedator", kIucAll);
        static readonly FieldInfo sIucMegaphone = typeof(InfluenceSkillRebel).GetField("kMegaphoneNameMedator", kIucAll);
        static readonly Dictionary<ulong, bool> sIucKnown = new Dictionary<ulong, bool>();   // playable at world load, or caught up this session
        static bool sIucLive;   // world loaded (OnBecameSelectable during the load is not a live hand-over)

        static void ApplyInfluenceUnlock()
        {
            if (!ShortcutOn("influenceunlock")) return;
            if (sIucUnlockTrait == null || sIucBag == null || sIucMegaphone == null)
            {
                AppliedLog().Add("influenceunlock: not found: InfluenceSkill.UnlockSocialGroupTrait / InfluenceSkillRebel object names");
                return;
            }
            Patch(typeof(Sim), "OnBecameSelectable", Type.EmptyTypes, typeof(IucHook), "SelHook", "SelOrig");
            Patch(typeof(Sim), "GrantUnlockObjects", Type.EmptyTypes, typeof(IucHook), "GrantHook", "GrantOrig");
            World.OnWorldLoadFinishedEventHandler -= IucWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += IucWorldLoaded;
            if (Sims3.Gameplay.Queries.GetObjects<Sim>().Length > 0) IucWorldLoaded(null, EventArgs.Empty);   // installed at the first world load (ApplyTuned fallback): that event has passed
            World.OnWorldQuitEventHandler -= IucWorldQuit;
            World.OnWorldQuitEventHandler += IucWorldQuit;
        }

        static void IucWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                sIucKnown.Clear();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.SimDescription != null && s.IsSelectable) sIucKnown[s.SimDescription.SimDescriptionId] = true;
                sIucLive = true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kIucErrors]++; }
        }

        static void IucWorldQuit(object sender, EventArgs e) { sIucLive = false; }

        // Pure: which unlock levels' object parts are owed (bit 1 Nerd console, bit 2 Rebel bag + megaphone, bit 4 Rebel skin)
        internal static int IucOwed(uint nerdLevel, uint rebelLevel)
        {
            return (nerdLevel >= 1 ? 1 : 0) | (rebelLevel >= 1 ? 2 : 0) | (rebelLevel >= 3 ? 4 : 0);
        }

        // Pure: may this call give objects? (live hand-over of a Sim nobody ever played)
        internal static bool IucItemsAllowed(bool fromSelectable, bool live, bool known, bool neverPlayed)
        {
            return fromSelectable && live && !known && neverPlayed;
        }

        // Pure: EA makes the midlife manager of a Sim when he becomes playable (Sim.SetupSelectableSimManagers) and never
        // takes it away. Only a wedding with a played Sim gives one to a townie too. Lifetime points come to playable Sims only.
        internal static bool IucNeverPlayed(bool manager, bool married, float points)
        {
            return points <= 0f && (!manager || married);
        }

        // Ask before EA's OnBecameSelectable: that makes the manager.
        static bool IucNeverPlayed(Sim s)
        {
            SimDescription d = s == null ? null : s.SimDescription;
            return d != null && IucNeverPlayed(d.MidlifeCrisisManager != null, d.IsMarried, d.LifetimeHappiness);
        }

        // Is one of these in the family inventory, in the house or (pockets) with a member of the family?
        static bool IucFamilyHas<T>(Household h, bool pockets) where T : class, IGameObject
        {
            if (h == null) return false;
            if (h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory.Find<T>() != null) return true;
            if (h.LotHome != null && h.LotHome.GetObjects<T>().Length > 0) return true;
            if (pockets)
                foreach (Sim m in h.Sims)
                    if (m != null && m.Inventory != null && m.Inventory.Find<T>() != null) return true;
            return false;
        }

        static IGameObject IucMake(string name, ProductVersion v)
        {
            return GlobalFunctions.CreateObjectOutOfWorld(name, v) as IGameObject;
        }

        // The catch-up; objects only from a live OnBecameSelectable of a Sim nobody ever played.
        internal static void IucCatchUp(Sim s, bool fromSelectable, bool neverPlayed)
        {
            if (s == null || s.HasBeenDestroyed || !s.IsSelectable || !s.IsHuman) return;
            SimDescription sd = s.SimDescription;
            if (sd == null || sd.IsNeverSelectable || sd.SkillManager == null) return;
            InfluenceSkill top = null;
            uint nerd = 0, rebel = 0;
            foreach (Skill k in sd.SkillManager.List)
            {
                InfluenceSkill inf = k as InfluenceSkill;
                if (inf == null) continue;
                if (inf is InfluenceSkillNerd) nerd = inf.CurrentUnlockLevel;
                if (inf is InfluenceSkillRebel) rebel = inf.CurrentUnlockLevel;
                if (inf.CurrentUnlockLevel >= 4 && (top == null || inf.SkillLevel > top.SkillLevel)) top = inf;
            }
            if (top == null && nerd == 0 && rebel == 0) return;
            int[] c = PatchCounters();
            bool on = ShortcutOn("influenceunlock");
            // trait picker (EA's UnlockSocialGroupTrait: sets the flag again, picks a suggested trait, opens EA's picker)
            TraitManager tm = sd.TraitManager;
            if (top != null && tm != null && !sd.IsEP11Bot && tm.SocialGroupTraitEnabled && tm.SocialGroupTrait == null)
            {
                if (!on) c[kIucWould]++;
                else
                {
                    TraitNames[] sug = top is InfluenceSkillNerd ? InfluenceSkillNerd.kSuggestedTraits : top is InfluenceSkillRebel ? InfluenceSkillRebel.kSuggestedTraits
                        : InfluenceSkillSocialite.kSuggestedTraits;
                    if (sug != null && sug.Length > 0) { sIucUnlockTrait.Invoke(top, new object[] { sd, sug }); c[kIucPicker]++; }
                }
            }
            int owed = IucOwed(nerd, rebel);
            // Rebel phone skin (EA's RebelUnlockLevelThree object part)
            if ((owed & 4) != 0 && s.Inventory != null)
            {
                IPhoneSmart phone = s.Inventory.Find<IPhoneSmart>();
                FieldInfo fu = phone == null ? null : phone.GetType().GetField("mUnlockedSkins", kIucAll);
                IList skins = fu == null ? null : fu.GetValue(phone) as IList;
                if (phone != null && (skins == null || !skins.Contains(PhoneSkins.Rebel)))
                {
                    if (!on) c[kIucWould]++;
                    else { phone.UnlockPhoneSkin(PhoneSkins.Rebel); c[kIucSkin]++; }
                }
            }
            // objects: Nerd level 1 console (family inventory), Rebel level 1 tag bag + megaphone (EA's names and guards)
            ulong id = sd.SimDescriptionId;
            if ((owed & 3) == 0 || !IucItemsAllowed(fromSelectable, sIucLive && !GameStates.IsTravelling, sIucKnown.ContainsKey(id), neverPlayed)) return;
            bool missing = false;
            Household h = s.Household;
            if ((owed & 1) != 0 && h != null && h.SharedFamilyInventory != null && !IucFamilyHas<IVideoGameSystem>(h, true))
            {
                missing = true;
                if (on)
                {
                    IGameObject o = IucMake("VideoGameSystem", ProductVersion.BaseGame);
                    if (o != null) { if (h.SharedFamilyInventory.Inventory.TryToAdd(o)) c[kIucItems]++; else o.Destroy(); }
                }
            }
            if ((owed & 2) != 0 && s.Inventory != null)
            {
                string[] names = { sIucBag.GetValue(null) as string, sIucMegaphone.GetValue(null) as string };
                bool[] have = { s.Inventory.Find<ITagBag>() != null || IucFamilyHas<ITagBag>(h, false), s.Inventory.Find<IMegaphone>() != null || IucFamilyHas<IMegaphone>(h, false) };
                for (int i = 0; i < 2; i++)
                {
                    if (have[i] || names[i] == null) continue;
                    missing = true;
                    if (!on) continue;
                    IGameObject o = IucMake(names[i], ProductVersion.EP9);
                    if (o != null) { if (s.TryAddObjectToInventory(o)) c[kIucItems]++; else o.Destroy(); }
                }
            }
            if (missing && !on) c[kIucWould]++;
            if (on || !missing) sIucKnown[id] = true;   // once per Sim per session (switch off: the would count stays per call)
        }

        public class IucHook
        {
            public void SelHook()
            {
                bool never = false;
                try { never = IucNeverPlayed((Sim)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIucErrors]++; }
                SelOrig();
                try { IucCatchUp((Sim)(object)this, true, never); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIucErrors]++; }
            }
            public void SelOrig() { } // receives Sim.OnBecameSelectable's body

            public void GrantHook()
            {
                GrantOrig();
                try { IucCatchUp((Sim)(object)this, false, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIucErrors]++; }
            }
            public void GrantOrig() { } // receives Sim.GrantUnlockObjects' body
        }
    }
}
