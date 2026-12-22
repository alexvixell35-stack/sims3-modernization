using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three fixes around a vampire's turning, hunting and lifetime wish (docs/6602), each behind its own switch, all ON by default
    // (EA bug fixes). No tuning value changes, every Sim (docs/1024). [verified, decompiled] each.
    //
    // asktoturnself (kAskToTurnSelf): SocialTest.TestAskToTurn tests the vampire, not the asking Sim, for genie and PlantSim. A
    //   PlantSim can ask, is bitten and never turns. Fix: the asking Sim is tested, as TestVampireOfferToTurn does. Counters [55040]
    //   would, [55041] fixed, [55042] errors.
    // occultltwkeep (kOccultLtwKeep): the lifetime wish of a vampire (Sims drunk from, Sims turned) and of a werewolf (Sims
    //   converted) counts in the occult object, which no export writes, so a move to another town loses the progress and a trip
    //   starts at 0 and drops what was done there. EA exports the wish node's own count. Fix: OccultManager writes and reads them
    //   under three keys of our own (EA's reader looks keys up by value and never sees them), and a return from a trip joins both
    //   counts. Counters [55043] would, [55044] fixed, [55045] errors.
    // huntvalidprey (kHuntValidPrey): Hunt is offered where its own Run can find nobody, and a dead or vanished prey blocks the next
    //   hunt until sunrise. Fix: the test uses Run's filter and frees such a prey. A Sim that is no vampire is turned away before the
    //   route test. Counters [55046] would, [55047] fixed, [55048] errors. 55049-55059 spare.
    public static partial class Fixes
    {
        const int kAtsWould = 55040, kAtsFixed = 55041, kAtsErrors = 55042;
        const int kOlkWould = 55043, kOlkFixed = 55044, kOlkErrors = 55045;
        const int kHvpWould = 55046, kHvpFixed = 55047, kHvpErrors = 55048;
        const uint kOlkDrunk = 463148482u, kOlkTurned = 2242253082u, kOlkWolves = 2025786556u;  // FNV of "ts3fixes.occult.drunk" / ".turned" / ".wolves"
        static readonly FieldInfo sOlkDrunk = typeof(OccultVampire).GetField("mSimsDrunkFrom", kInstAll);
        static readonly FieldInfo sOlkTurned = typeof(OccultVampire).GetField("mSimsTurned", kInstAll);
        static readonly MethodInfo sHvpClear = typeof(OccultVampire).GetMethod("ClearHuntedSim", kInstAll, null, Type.EmptyTypes, null);

        static void ApplyVampSocial()
        {
            if (ShortcutOn("asktoturnself"))
                Patch(typeof(SocialTest), "TestAskToTurn", new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(AtsHook), "TestHook", "TestOrig");
            if (ShortcutOn("occultltwkeep"))
            {
                if (sOlkDrunk == null || sOlkTurned == null) AppliedLog().Add("occultltwkeep: not found: OccultVampire.mSimsDrunkFrom or mSimsTurned");
                else
                {
                    Patch(typeof(OccultManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(OlkHook), "ExportHook", "ExportOrig");
                    Patch(typeof(OccultManager), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(OlkHook), "ImportHook", "ImportOrig");
                    Patch(typeof(OccultManager), "MergeOccults", new Type[] { typeof(OccultManager) }, typeof(OlkHook), "MergeHook", "MergeOrig");
                    Patch(typeof(OccultManager), "AddOccultType", new Type[] { typeof(OccultTypes), typeof(bool), typeof(bool), typeof(bool), typeof(OccultBaseClass) }, typeof(OlkHook), "AddHook", "AddOrig");
                }
            }
            if (ShortcutOn("huntvalidprey"))
            {
                Type def = typeof(OccultVampire.VampireHunt).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                if (def == null || sHvpClear == null) AppliedLog().Add("huntvalidprey: not found: OccultVampire+VampireHunt+Definition or ClearHuntedSim");
                else Patch(def, "Test", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HvpHook), "TestHook", "TestOrig");
            }
        }

        public class AtsHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    SimDescription asks = actor.SimDescription;
                    if (target.SimDescription.IsVampire && (asks.IsGenie || asks.IsPlantSim))
                    {
                        bool on = ShortcutOn("asktoturnself");
                        PatchCounters()[on ? kAtsFixed : kAtsWould]++;
                        if (on)
                        {
                            if (asks.IsGenie) greyedOutTooltipCallback = delegate { return Localization.LocalizeString("Gameplay/ActorSystems/OccultGenie/MakeWish:GenieNoPlasma"); };  // EA's text
                            return false;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAtsErrors]++; }
                return TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // The counts of the two occult lifetime wishes.
        internal class OlkProgress
        {
            internal List<ulong> Drunk = new List<ulong>(), Turned = new List<ulong>();
            internal int Wolves;
            internal bool Any { get { return Drunk.Count > 0 || Turned.Count > 0 || Wolves > 0; } }
            internal void Join(OlkProgress o)
            {
                OlkUnion(Drunk, o.Drunk);
                OlkUnion(Turned, o.Turned);
                Wolves = Math.Max(Wolves, o.Wolves);  // a trip starts from the home count, so the larger one holds both
            }
        }

        // Pure (also used by the check): adds what is missing, each Sim once, as EA's AddSimDrunkFrom does.
        internal static void OlkUnion(List<ulong> to, IEnumerable<ulong> from)
        {
            if (from == null) return;
            foreach (ulong id in from) if (!to.Contains(id)) to.Add(id);
        }

        // Counts read from an import whose occult objects do not exist yet (EA makes them when the Sim is in the world).
        class OlkWaiting { internal WeakReference Owner; internal OlkProgress P; }
        static readonly List<OlkWaiting> sOlkWaiting = new List<OlkWaiting>();

        static OlkProgress OlkFindWaiting(OccultManager m, bool take)
        {
            for (int i = sOlkWaiting.Count - 1; i >= 0; i--)
            {
                object o = sOlkWaiting[i].Owner.Target;
                if (o == null) { sOlkWaiting.RemoveAt(i); continue; }
                if (!object.ReferenceEquals(o, m)) continue;
                OlkProgress p = sOlkWaiting[i].P;
                if (take) sOlkWaiting.RemoveAt(i);
                return p;
            }
            return null;
        }

        static void OlkWait(OccultManager m, OlkProgress p)
        {
            OlkProgress had = OlkFindWaiting(m, false);
            if (had != null) { had.Join(p); return; }
            OlkWaiting w = new OlkWaiting();
            w.Owner = new WeakReference(m); w.P = p;
            sOlkWaiting.Add(w);
        }

        // What this Sim has done: from its occult objects, and from an import that still waits for them.
        static OlkProgress OlkRead(OccultManager m)
        {
            OlkProgress p = new OlkProgress();
            OccultVampire v = m.GetOccultType(OccultTypes.Vampire) as OccultVampire;
            if (v != null)
            {
                OlkUnion(p.Drunk, sOlkDrunk.GetValue(v) as List<ulong>);
                OlkUnion(p.Turned, sOlkTurned.GetValue(v) as List<ulong>);
            }
            OccultWerewolf w = m.GetOccultType(OccultTypes.Werewolf) as OccultWerewolf;
            if (w != null) p.Wolves = w.ConvertedSims;
            OlkProgress waiting = OlkFindWaiting(m, false);
            if (waiting != null) p.Join(waiting);
            return p;
        }

        // Gives the counts to the occult objects that exist; returns true when something was added.
        static bool OlkGive(OccultManager m, OlkProgress p)
        {
            bool gave = false;
            OccultVampire v = m.GetOccultType(OccultTypes.Vampire) as OccultVampire;
            if (v != null)
            {
                int had = v.SimsDrunkFromCount + v.SimsTurnedCount;
                foreach (ulong id in p.Drunk) v.AddSimDrunkFrom(id);
                foreach (ulong id in p.Turned) v.AddSimTurned(id);
                gave = v.SimsDrunkFromCount + v.SimsTurnedCount > had;
            }
            OccultWerewolf w = m.GetOccultType(OccultTypes.Werewolf) as OccultWerewolf;
            if (w != null && p.Wolves > w.ConvertedSims) { w.ConvertedSims = p.Wolves; gave = true; }
            return gave;
        }

        public class OlkHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                int[] c = PatchCounters();
                try
                {
                    OccultManager m = (OccultManager)(object)this;
                    if (!m.HasOccultType(OccultTypes.Vampire) && !m.HasOccultType(OccultTypes.Werewolf)) return r;
                    OlkProgress p = OlkRead(m);
                    if (!p.Any) return r;
                    if (!ShortcutOn("occultltwkeep")) { c[kOlkWould]++; return r; }
                    if (p.Drunk.Count > 0) writer.WriteUint64(kOlkDrunk, p.Drunk.ToArray());
                    if (p.Turned.Count > 0) writer.WriteUint64(kOlkTurned, p.Turned.ToArray());
                    if (p.Wolves > 0) writer.WriteInt32(kOlkWolves, p.Wolves);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOlkErrors]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return true; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    if (!ShortcutOn("occultltwkeep")) return r;
                    OlkProgress p = new OlkProgress();
                    ulong[] ids;
                    if (reader.ReadUint64(kOlkDrunk, out ids)) OlkUnion(p.Drunk, ids);
                    if (reader.ReadUint64(kOlkTurned, out ids)) OlkUnion(p.Turned, ids);
                    reader.ReadInt32(kOlkWolves, out p.Wolves, 0);
                    if (p.Any) OlkWait((OccultManager)(object)this, p);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOlkErrors]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return true; }

            // Back from a trip: the home Sim keeps its occult object and takes over what the travelling copy did.
            public void MergeHook(OccultManager mergedManager)
            {
                MergeOrig(mergedManager);
                int[] c = PatchCounters();
                try
                {
                    if (!ShortcutOn("occultltwkeep")) return;
                    OccultManager m = (OccultManager)(object)this;
                    OlkProgress p = OlkRead(mergedManager);
                    if (!p.Any) return;
                    if (!m.HasOccultType(OccultTypes.Vampire)) { p.Drunk.Clear(); p.Turned.Clear(); }
                    if (!m.HasOccultType(OccultTypes.Werewolf)) p.Wolves = 0;
                    if (OlkGive(m, p)) c[kOlkFixed]++;
                    // turned on the trip: the home occult object comes later
                    if ((m.HasOccultType(OccultTypes.Vampire) && m.GetOccultType(OccultTypes.Vampire) == null)
                        || (m.HasOccultType(OccultTypes.Werewolf) && m.GetOccultType(OccultTypes.Werewolf) == null)) if (p.Any) OlkWait(m, p);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOlkErrors]++; }
            }
            public void MergeOrig(OccultManager mergedManager) { }

            // The occult object of an imported Sim is made here, and a second add of the same occult replaces the old object.
            public bool AddHook(OccultTypes type, bool addOutfit, bool isReward, bool fromRestore, OccultBaseClass overrideOccultToAdd)
            {
                int[] c = PatchCounters();
                OccultManager m = (OccultManager)(object)this;
                OlkProgress p = null;
                try
                {
                    if (type == OccultTypes.Vampire || type == OccultTypes.Werewolf) { p = OlkRead(m); if (!p.Any) p = null; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOlkErrors]++; }
                bool r = AddOrig(type, addOutfit, isReward, fromRestore, overrideOccultToAdd);
                if (p == null || !r) return r;
                try
                {
                    if (!ShortcutOn("occultltwkeep")) { c[kOlkWould]++; return r; }
                    OlkFindWaiting(m, true);
                    if (OlkGive(m, p)) c[kOlkFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOlkErrors]++; }
                return r;
            }
            public bool AddOrig(OccultTypes type, bool addOutfit, bool isReward, bool fromRestore, OccultBaseClass overrideOccultToAdd) { return false; }
        }

        // The filter of VampireHunt.Run (CanBeHunted), which its Test does not use.
        static bool HvpCanHunt(Sim a, Sim s)
        {
            SimDescription d = s.SimDescription;
            return a.Household != s.Household && !(d.HasActiveRole && d.AssignedRole.Type == Role.RoleType.Bartender) && !(s.Service is GrimReaper)
                && !d.IsGenie && !d.IsBonehilda && OccultVampire.CanSimProvidePlasma(a, s, true);
        }

        public class HvpHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                int[] c = PatchCounters();
                bool on = false;
                Sim a = null;
                try
                {
                    a = parameters.Actor as Sim;
                    on = ShortcutOn("huntvalidprey");
                    OccultVampire v = a != null ? a.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire : null;
                    if (on && v == null) return InteractionTestResult.GenericFail;  // EA's answer too, but after a route test on every ground click
                    SimDescription prey = v != null ? v.HuntedSimDescription : null;
                    if (prey != null && (prey.DeathStyle != SimDescription.DeathType.None || prey.CreatedSim == null))
                    {
                        if (!on) c[kHvpWould]++;
                        else { ((AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), v, sHvpClear))(); c[kHvpFixed]++; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHvpErrors]++; }
                InteractionTestResult r = TestOrig(ref parameters, ref greyedOutTooltipCallback);
                try
                {
                    if (r != InteractionTestResult.Pass) return r;
                    Lot lot = LotManager.GetLotAtPoint(parameters.Hit.mPoint);
                    if (lot == null) return r;
                    foreach (Sim s in lot.GetSims()) if (HvpCanHunt(a, s)) return r;
                    if (!on) { c[kHvpWould]++; return r; }
                    c[kHvpFixed]++;
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString("Gameplay/ActorSystems/OccultVampire/Hunt:NoValidSimsTooltip", a));
                    return InteractionTestResult.GenericFail;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHvpErrors]++; }
                return r;
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.GenericFail; }
        }
    }
}
