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
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Time portal, time statues, meteor storm (docs/8402). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   portalimmuneeach  [71060-71062] Portal Immunity protects its owner also when another Sim leads the trip
    //   embracingdone     [71063-71065] a Sim with the full Advanced Technology skill gets "Embracing the Future" no more
    //   statueproxyload   [71066-71068] the bronze figure of a time statue can be clicked after a load
    //   statueholdergone  [71069-71071] a time statue whose record holder no longer exists gets a new one instead of an error
    //   stormjigleak      [71072-71074] a lightning bolt of a meteor storm leaves no invisible object behind
    public static partial class Fixes
    {
        const int kTtfImmune = 71060, kTtfEmbrace = 71063, kTtfProxy = 71066, kTtfHolder = 71069, kTtfJig = 71072;
        const BindingFlags kTtfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TtfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TtfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TtfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TtfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void TtfVoidFn();
        static readonly FieldInfo[] sTtfSick = { typeof(TimePortal).GetField("kSicknessBuffs", kTtfAll), typeof(TimePortal).GetField("kSicknessBuffsDumpsterLand", kTtfAll), typeof(TimePortal).GetField("kSicknessBuffsRainbowLand", kTtfAll) };
        static readonly FieldInfo sTtfId = typeof(TimeStatueRecordData).GetField("mRecordHolderId", kTtfAll);
        static readonly MethodInfo sTtfMake = typeof(TimeStatueRecordData).GetMethod("CreateRandomRecordHolderIfNecessary", kTtfAll);
        static readonly Type sTtfEntries = typeof(TimeStatue).GetNestedType("StatueInteractionProxy", kTtfAll);

        static void ApplyTimeTravelFixes()
        {
            if ((ShortcutOn("portalimmuneeach") || ShortcutOn("embracingdone")) && TtfHave("portalimmuneeach", sTtfSick[0], "TimePortal.kSicknessBuffs"))
                Patch(typeof(BuffManager), "AddElement", new Type[] { typeof(BuffNames), typeof(Origin) }, typeof(TtfBuffHook), "AddHook", "AddOrig");  // for portalimmuneeach
            if (ShortcutOn("statueproxyload") && TtfHave("statueproxyload", sTtfEntries, "TimeStatue.StatueInteractionProxy"))
            {
                World.OnWorldLoadFinishedEventHandler -= TtfWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += TtfWorldLoaded;
            }
            if (ShortcutOn("statueholdergone") && TtfHave("statueholdergone", sTtfId, "TimeStatueRecordData.mRecordHolderId") && TtfHave("statueholdergone", sTtfMake, "TimeStatueRecordData.CreateRandomRecordHolderIfNecessary"))
                Patch(typeof(TimeStatueRecordData), "GetCurrentRecordHolderDescription", Type.EmptyTypes, typeof(TtfHolderHook), "GetHook", "GetOrig");
            if (ShortcutOn("stormjigleak"))
            {
                Patch(typeof(MeteorShower), "MeteorShowerLightningCallback", Type.EmptyTypes, typeof(TtfBoltHook), "BoltHook", "BoltOrig");
                Patch(typeof(MeteorShower), "GetRandomPositionInBlastZone", new Type[] { typeof(GameObject) }, typeof(TtfSpotHook), "SpotHook", "SpotOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Refuse this moodlet? Only the sickness of the arrival itself, only for the owner of the reward.
        internal static bool TtfSpared(bool fromPortal, bool sickness, bool immune) { return fromPortal && sickness && immune; }

        // "Embracing the Future" ends at this level (FutureSkill.SkillLeveledUp); the arrival gives it up to and including it.
        internal static bool TtfPastIt(int level, int end) { return level >= end; }

        // ---- portalimmuneeach, embracingdone -----------------------------------------------------------------------------

        // Runs for each moodlet by name and origin; the two origins are compared first.
        static bool TtfRefuse(BuffManager m, BuffNames b, Origin o)
        {
            if (o != Origin.FromTimePortal) return false;
            Sim s = m.Actor;
            if (s == null || s.TraitManager == null) return false;
            bool sick = false;
            foreach (FieldInfo f in sTtfSick) if (f != null) sick |= Array.IndexOf((BuffNames[])f.GetValue(null), b) >= 0;
            if (!TtfSpared(true, sick, s.HasTrait(TraitNames.PortalImmunity)) || !TtfTry("portalimmuneeach", kTtfImmune)) return false;
            TtfDone(true, kTtfImmune);
            return true;
        }

        // The arrival's "Embracing the Future" for a Sim who is past it.
        static bool TtfOutgrown(BuffManager m, BuffNames b, Origin o)
        {
            if (o != Origin.FromTimeTravelFuture || b != BuffNames.EmbracingTheFuture) return false;
            Sim s = m.Actor;
            return s != null && s.SkillManager != null && TtfPastIt(s.SkillManager.GetSkillLevel(SkillNames.Future), FutureSkill.kEmbracingBuffRemoval) && TtfTry("embracingdone", kTtfEmbrace);
        }

        // The moodlet has started, now it ends the way the skill ends it. Not refused before: its start (BuffEmbracingTheFuture.OnAddition)
        // is the only place where EA counts the future as visited and sends the events for the memories and for the lifetime wish
        // Made the Most of My Time. Its end stops the reactions of the people there and takes the skill bonus back, one that the start
        // may not have given: the bonus is put back to what it was.
        static void TtfEndIt(BuffManager m, bool had, float bonus)
        {
            m.RemoveElement(BuffNames.EmbracingTheFuture);
            SkillManager k = m.Actor.SkillManager;
            float off = bonus - k.GetSkillGainModifier(SkillNames.Future);
            if (!had && off != 0f) k.ChangeSkillGainModifier(SkillNames.Future, off);
            TtfDone(!m.HasElement(BuffNames.EmbracingTheFuture), kTtfEmbrace);
        }

        public class TtfBuffHook
        {
            public bool AddHook(BuffNames guid, Origin origin)
            {
                BuffManager m = (BuffManager)(object)this;
                bool past = false, had = false;
                float bonus = 0f;
                try
                {
                    if (TtfRefuse(m, guid, origin)) return false;
                    if (TtfOutgrown(m, guid, origin))
                    {
                        had = m.HasElement(guid);
                        bonus = m.Actor.SkillManager.GetSkillGainModifier(SkillNames.Future);
                        past = true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(origin == Origin.FromTimePortal ? kTtfImmune : kTtfEmbrace) + 2]++; }
                if (!past) return AddOrig(guid, origin);
                bool r = AddOrig(guid, origin);
                try { if (r && m.HasElement(guid)) { TtfEndIt(m, had, bonus); r = m.HasElement(guid); } }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTtfEmbrace + 2]++; }
                return r;
            }
            public bool AddOrig(BuffNames guid, Origin origin) { return false; }
        }

        // ---- statueproxyload ---------------------------------------------------------------------------------------------

        static void TtfWorldLoaded(object sender, EventArgs e)
        {
            // one sim-minute later: on an arrival EA's own BuildTimeStatues has put its entries on by then
            if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, TtfStatues, "Ts3Fixes.statueproxyload", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        // A figure without EA's menu entries gets them, as TimeStatue.CreateStatue gives them (world load; also from the forced repro).
        public static void TtfStatues()
        {
            foreach (TimeStatue t in Sims3.Gameplay.Queries.GetObjects<TimeStatue>())
            {
                try
                {
                    GameObject g = CtsSculpture(t);
                    if (g == null || g.HasBeenDestroyed || TtfHasEntries(g) || !TtfTry("statueproxyload", kTtfProxy)) continue;
                    g.AddInteraction((InteractionDefinition)Activator.CreateInstance(sTtfEntries.GetNestedType("Definition", kTtfAll), new object[] { t }));
                    TtfDone(TtfHasEntries(g), kTtfProxy);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTtfProxy + 2]++; }
            }
        }

        static bool TtfHasEntries(GameObject g)
        {
            foreach (InteractionObjectPair p in g.Interactions) if (CtsIsProxy(p)) return true;
            return false;
        }

        // ---- statueholdergone --------------------------------------------------------------------------------------------

        public class TtfHolderHook
        {
            public IMiniSimDescription GetHook()
            {
                IMiniSimDescription r = GetOrig();
                if (r != null) return r;
                try
                {
                    if (!TtfTry("statueholdergone", kTtfHolder)) return r;
                    sTtfId.SetValue(this, 0uL);
                    r = GetOrig();  // EA makes a new holder for the empty place
                    if (r == null)
                    {
                        // the time traveller, whom the Time Keeper falls back on, is gone too: the holder of the other statues
                        sTtfId.SetValue(this, 0uL);
                        ((TtfVoidFn)Bind(typeof(TtfVoidFn), this, sTtfMake))();
                        r = SimDescription.GetIMiniSimDescription((ulong)sTtfId.GetValue(this));
                    }
                    TtfDone(r != null, kTtfHolder);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTtfHolder + 2]++; }
                return r;
            }
            public IMiniSimDescription GetOrig() { return null; }
        }

        // ---- stormjigleak ------------------------------------------------------------------------------------------------

        static bool sTtfBolt;  // a bolt has made its object and not used it yet (no sleep in between)
        static GameObject sTtfJig;  // the last bolt's object, for the forced test

        public class TtfBoltHook
        {
            public void BoltHook()
            {
                sTtfBolt = true;
                try { BoltOrig(); }
                finally { sTtfBolt = false; }
            }
            public void BoltOrig() { }
        }

        public class TtfSpotHook
        {
            public Vector3 SpotHook(GameObject o)
            {
                bool bolt = sTtfBolt;
                sTtfBolt = false;
                if (bolt) sTtfJig = o;
                Vector3 r = SpotOrig(o);
                try
                {
                    // a bolt looks for one place and never touches the object again; the impact, which looks several times, destroys its own
                    if (bolt && o != null && !o.HasBeenDestroyed && TtfTry("stormjigleak", kTtfJig)) { o.Destroy(); TtfDone(true, kTtfJig); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTtfJig + 2]++; }
                return r;
            }
            public Vector3 SpotOrig(GameObject o) { return Vector3.Invalid; }
        }
    }
}
