using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Serenades that do not come about, and orders that wait at an instrument (docs/12281). All ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   serenadeinuse   [116063-116065] a serenade cancelled or failed on the walk frees the instrument, also one stuck in a save
    //   serenadeputback [116066-116068] the instrument of a serenade goes back to its place, or into the pocket it came from
    //   tipjarqueued    [116069-116071] cancelling a waiting order leaves the tip jar of the Sim who plays
    public static partial class Fixes
    {
        const int kSrnUse = 116063, kSrnBack = 116066, kSrnJar = 116069;
        const BindingFlags kSrnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SrnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SrnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SrnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SrnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        delegate void SrnSimFn(Sim actor);
        delegate void SrnVoidFn();
        static readonly Type sSrnSer = typeof(BandInstrument).GetNestedType("Serenade", kSrnAll);
        static readonly FieldInfo sSrnTool = sSrnSer == null ? null : sSrnSer.GetField("InstrumentToUse", kSrnAll), sSrnJig = sSrnSer == null ? null : sSrnSer.GetField("mJig", kSrnAll);
        static readonly MethodInfo sSrnNoJig = sSrnSer == null ? null : sSrnSer.GetMethod("DestroyJig", kSrnAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sSrnPos = typeof(BandInstrument).GetField("mInstrumentPos", kSrnAll), sSrnJar = typeof(BandInstrument).GetField("mTipJar", kSrnAll);
        static readonly FieldInfo sSrnPlayed = typeof(MusicalInstrument).GetField("mIsBeingPlayed", kSrnAll), sSrnTips = typeof(MusicalInstrument).GetField("mPlayingForTips", kSrnAll);
        static readonly FieldInfo sSrnSkillTips = typeof(MusicSkill).GetField("mPlayingForTips", kSrnAll), sSrnStack = typeof(InteractionQueue).GetField("mRunningInteractions", kSrnAll);

        static void ApplySerenadeEnd()
        {
            bool use = ShortcutOn("serenadeinuse") && SrnHave("serenadeinuse", sSrnTool, "Serenade.InstrumentToUse") && SrnHave("serenadeinuse", sSrnPlayed, "MusicalInstrument.mIsBeingPlayed") && SrnHave("serenadeinuse", sSrnStack, "InteractionQueue.mRunningInteractions");
            bool back = ShortcutOn("serenadeputback") && SrnHave("serenadeputback", sSrnTool, "Serenade.InstrumentToUse") && SrnHave("serenadeputback", sSrnJig, "Serenade.mJig")
                && SrnHave("serenadeputback", sSrnStack, "InteractionQueue.mRunningInteractions") && SrnHave("serenadeputback", sSrnNoJig, "Serenade.DestroyJig") && SrnHave("serenadeputback", sSrnPos, "BandInstrument.mInstrumentPos");
            if (use || back) Patch(sSrnSer, "Run", Type.EmptyTypes, typeof(SrnRunHook), "RunHook", "RunOrig");
            if (use || back)
            {
                World.OnWorldLoadFinishedEventHandler -= SrnWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += SrnWorldLoaded;
            }
            if (ShortcutOn("tipjarqueued") && SrnHave("tipjarqueued", sSrnTool, "Serenade.InstrumentToUse") && SrnHave("tipjarqueued", sSrnJar, "BandInstrument.mTipJar") && SrnHave("tipjarqueued", sSrnTips, "MusicalInstrument.mPlayingForTips")
                && SrnHave("tipjarqueued", sSrnSkillTips, "MusicSkill.mPlayingForTips"))
                Patch(typeof(InteractionQueue), "CleanupInteraction", new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(SrnQueueHook), "CleanHook", "CleanOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A place on the list that nobody will give back: he is on it, nothing of his has to do with the instrument, and it is not played.
        internal static bool SrnStuck(bool onList, bool hisOrder, bool sitsThere, bool played) { return onList && !hisOrder && !sitsThere && !played; }

        // Does EA's end still have to run? EA got as far as the jig, and EA's own end (it clears mark and place) has not been there.
        // From the pocket: the mark we set is still up. From a place: a guitar or bass whose old place is still noted (the others are
        // played where they stand). A guitar must be in his hand, or there is nothing of it to put away.
        internal static bool SrnOpen(bool jig, bool pocket, bool markUp, bool place, bool bass, bool guitar, bool held)
        {
            return jig && (!guitar || held) && (pocket ? markUp : place && (bass || guitar));
        }

        internal static bool SrnKeepJar(bool jar, bool playedByOther) { return jar && playedByOther; }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        static bool SrnUses(InteractionInstance i, BandInstrument m)
        {
            return i != null && ((object)i.Target == (object)m || sSrnSer.IsInstanceOfType(i) && sSrnTool.GetValue(i) == (object)m);
        }

        static bool SrnHolds(Sim a, BandInstrument m) { return a.GetObjectInRightHand() == (object)m; }

        static bool SrnPocket(Sim a, BandInstrument m) { return a.Inventory != null && a.Inventory.Contains(m); }

        // ---- serenadeinuse and serenadeputback -------------------------------------------------------------------------------

        public class SrnRunHook
        {
            public bool RunHook()
            {
                BandInstrument m = null;
                Sim a = null;
                bool pocket = false, set = false, ended = false, r = false;
                try
                {
                    m = sSrnTool.GetValue(this) as BandInstrument;
                    a = ((InteractionInstance)(object)this).InstanceActor;
                    pocket = m != null && a != null && SrnPocket(a, m);
                    // EA's Play sets this for an instrument from the pocket, the serenade does not: DonePlaying then packs it again
                    if (pocket && ShortcutOn("serenadeputback")) { m.WasPlayedFromInventory = true; set = true; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrnBack + 2]++; }
                try { r = RunOrig(); ended = true; }
                finally { if (!ended && set) m.WasPlayedFromInventory = false; }  // reset on the way
                if (m == null || a == null || m.HasBeenDestroyed || a.HasBeenDestroyed) return r;
                try
                {
                    // EA's order at its own end: off the list, then the instrument is put away. A guitar leaves the list when it is
                    // put down or packed; the others are taken off here, as EA's later exits do it.
                    if (!r && !(m is ICarryable) && m.IsActorUsingMe(a) && SrnTry("serenadeinuse", kSrnUse))
                    {
                        while (m.IsActorUsingMe(a)) m.RemoveFromUseList(a);
                        SrnDone(true, kSrnUse);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrnUse + 2]++; }
                try { SrnPutBack(this, m, a, pocket, set, r); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrnBack + 2]++; }
                finally { if (set) m.WasPlayedFromInventory = false; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        static void SrnPutBack(object serenade, BandInstrument m, Sim a, bool pocket, bool set, bool ranWell)
        {
            bool jig = sSrnJig.GetValue(serenade) != null, there = SrnPocket(a, m);
            bool open = !ranWell && SrnOpen(jig, pocket, set && m.WasPlayedFromInventory, (Vector3)sSrnPos.GetValue(m) != Vector3.Invalid, m is BassGuitar, m is ICarryable, SrnHolds(a, m));
            if (!ShortcutOn("serenadeputback"))
            {
                if (jig && (pocket ? !there : open)) PatchCounters()[kSrnBack]++;
                return;
            }
            if (open)
            {
                // EA's own end, in the order of Play: the jig goes, then DonePlaying puts the instrument away
                ((SrnVoidFn)Bind(typeof(SrnVoidFn), serenade, sSrnNoJig))();
                MethodInfo done = m.GetType().GetMethod("DonePlaying", kSrnAll, null, new Type[] { typeof(Sim) }, null);
                ((SrnSimFn)Bind(typeof(SrnSimFn), m, done))(a);
            }
            // still in the pocket when the serenade failed: nothing was wrong, so nothing is counted
            if (pocket ? jig && !(open && there) : open) SrnDone(pocket ? SrnPocket(a, m) : m is ICarryable ? !SrnHolds(a, m) : (Vector3)sSrnPos.GetValue(m) == Vector3.Invalid, kSrnBack);
        }

        // ---- serenadeinuse in a save -----------------------------------------------------------------------------------------

        static void SrnWorldLoaded(object sender, EventArgs e) { SrnPass(); SrnMarks(); }

        // What a load runs (also called by the repro).
        public static object SerenadeUsePass(string what) { return SrnPass(); }

        // Has this Sim anything to do with the instrument: an order that runs, waits or belongs to one of his, or is he sitting on it?
        static bool SrnBusy(Sim s, BandInstrument m)
        {
            InteractionQueue q = s.InteractionQueue;
            if (q == null) return true;  // not known: leave it
            foreach (InteractionInstance i in q.InteractionList) if (SrnUses(i, m) || i != null && SrnUses(i.LinkedInteractionInstance, m)) return true;
            foreach (InteractionInstance i in (Stack<InteractionInstance>)sSrnStack.GetValue(q)) if (SrnUses(i, m)) return true;
            return SrnUses(q.TransitionInteraction, m);
        }

        static bool SrnSits(Sim s, BandInstrument m) { return s.Parent == (object)m || s.Posture != null && s.Posture.Container == (object)m; }

        static int SrnPass()
        {
            int n = 0;
            foreach (BandInstrument m in Sims3.Gameplay.Queries.GetObjects<BandInstrument>())
                try
                {
                    if (m == null || m.HasBeenDestroyed || m is ICarryable || m.UseCount == 0) continue;
                    bool played = m.JamController != null || (bool)sSrnPlayed.GetValue(m);
                    foreach (Sim s in new List<Sim>(m.ActorsUsingMe))
                    {
                        if (s == null || s.HasBeenDestroyed || !SrnStuck(true, SrnBusy(s, m), SrnSits(s, m), played) || !SrnTry("serenadeinuse", kSrnUse)) continue;  // Sims who are gone: uselistprune
                        while (m.IsActorUsingMe(s)) m.RemoveFromUseList(s);  // one entry for each serenade that failed
                        SrnDone(true, kSrnUse);
                        n++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrnUse + 2]++; }
            return n;
        }

        // The mark "from the pocket" is saved with the instrument. A save in the middle of a serenade can bring it back without the
        // serenade; the next ordinary song on the floor would then end in the player's pocket. It says something only while an order
        // plays the instrument, so without one it goes. This is upkeep of our own mark: not counted.
        static void SrnMarks()
        {
            if (!ShortcutOn("serenadeputback") || sSrnStack == null || sSrnTool == null) return;
            try
            {
                List<Sim> sims = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>());
                List<BandInstrument> marked = new List<BandInstrument>();
                foreach (BandInstrument m in Sims3.Gameplay.Queries.GetObjects<BandInstrument>()) if (m != null && !m.HasBeenDestroyed && m.WasPlayedFromInventory) marked.Add(m);
                foreach (Sim s in sims)
                    if (s != null && s.Inventory != null)
                        foreach (BandInstrument m in s.Inventory.FindAll<BandInstrument>(false)) if (m != null && m.WasPlayedFromInventory && !marked.Contains(m)) marked.Add(m);
                foreach (BandInstrument m in marked)
                {
                    bool busy = false;
                    foreach (Sim s in sims) if (s != null && s.InteractionQueue != null && SrnBusy(s, m)) busy = true;
                    if (!busy) m.WasPlayedFromInventory = false;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrnBack + 2]++; }
        }

        // ---- tipjarqueued ------------------------------------------------------------------------------------------------------
        // Every order that leaves a queue goes through here, also one that has never run. The jar and the two marks belong to the
        // instrument, so they are taken out of the way while EA cleans up an order that is not the one being played.

        public class SrnQueueHook
        {
            public void CleanHook(InteractionInstance i, bool stopImmediately, bool succeeded)
            {
                BandInstrument m = null;
                Sim player = null;
                IGameObject jar = null;
                Skill skill = null;
                bool tips = false, inPlay = false, skillTips = false;
                try
                {
                    if (i != null && i.InteractionObjectPair != null)
                    {
                        m = i is MusicalInstrument.IPlayInstrumentInteraction ? i.Target as BandInstrument : sSrnSer.IsInstanceOfType(i) ? sSrnTool.GetValue(i) as BandInstrument : null;
                        jar = m == null ? null : sSrnJar.GetValue(m) as IGameObject;
                        player = jar == null ? null : SrnPlayer(m, i);
                        if (!SrnKeepJar(jar != null, player != null)) m = null;
                    }
                    if (m != null && !SrnTry("tipjarqueued", kSrnJar)) m = null;
                    if (m != null)
                    {
                        tips = (bool)sSrnTips.GetValue(m);
                        inPlay = m.IsInBeingPlayedInteraction;
                        if (player == i.InstanceActor) skill = player.SkillManager.GetSkill<BandSkill>(m.SkillName);
                        if (skill != null) skillTips = (bool)sSrnSkillTips.GetValue(skill);
                        sSrnJar.SetValue(m, null);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSrnJar + 2]++; m = null; }
                if (m == null) { CleanOrig(i, stopImmediately, succeeded); return; }
                try { CleanOrig(i, stopImmediately, succeeded); }
                finally { SrnJarBack(m, i, jar, tips, inPlay, skill, skillTips); }
            }
            public void CleanOrig(InteractionInstance i, bool stopImmediately, bool succeeded) { }
        }

        // The Sim who plays this instrument right now, with another order than this one.
        static Sim SrnPlayer(BandInstrument m, InteractionInstance not)
        {
            foreach (Sim s in m.ActorsUsingMe)
            {
                InteractionInstance c = s == null || s.HasBeenDestroyed ? null : s.CurrentInteraction;
                if (c != null && c != not && SrnUses(c, m)) return s;
            }
            return null;
        }

        static void SrnJarBack(BandInstrument m, InteractionInstance i, IGameObject jar, bool tips, bool inPlay, Skill skill, bool skillTips)
        {
            try
            {
                if (SrnPlayer(m, i) == null || sSrnJar.GetValue(m) != null) { jar.Destroy(); return; }  // the performance ended with it
                sSrnJar.SetValue(m, jar);
                sSrnTips.SetValue(m, tips);
                m.IsInBeingPlayedInteraction = inPlay;
                if (skill != null) sSrnSkillTips.SetValue(skill, skillTips);  // not EA's setter: it would start the count of the tips again
                SrnDone(!jar.HasBeenDestroyed, kSrnJar);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSrnJar + 2]++; }
        }
    }
}
