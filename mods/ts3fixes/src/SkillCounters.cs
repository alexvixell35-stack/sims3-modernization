using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Band;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Counters of the skill journal and the Adventure Journal (docs/12161). Four switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   skelkeycount         [112500-112502] skeleton keys used survive a trip and the library
    //   gigvenues            [112503-112505] a band gig played counts as a venue for the instrument each member played
    //   masterplanternotice  [112506-112508] Master Planter is announced when the last kind is planted, not at the next harvest
    //   horsefriendcount     [112509-112511] Horse Friend counts best friends made before the Riding skill, too
    public static partial class Fixes
    {
        const int kCntKeys = 112500, kCntGig = 112503, kCntPlant = 112506, kCntHorse = 112509;
        const uint kCntKeyExport = 0x5C7E1261;  // our own entry in EA's export; EA looks entries up by key and skips it
        const BindingFlags kCntAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CntDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CntTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CntDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CntHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCntKeys = typeof(TombStatTracking).GetField("mNumSkeletonKeysUsed", kCntAll);
        static readonly FieldInfo sCntVenues = typeof(BandSkill).GetField("mNumberOfVenuesPlayed", kCntAll);
        static readonly FieldInfo sCntJammers = typeof(JamController).GetField("mJammers", kCntAll);
        static readonly FieldInfo sCntShown = typeof(Skill).GetField("mLifetimeOppsShown", kCntAll);
        static readonly FieldInfo sCntHorses = typeof(RidingSkill).GetField("mNumberOfHorsesReachedFriendLTR", kCntAll);

        static void ApplySkillCounters()
        {
            // Not behind its switch: the pass asks for it at each load.
            World.OnWorldLoadFinishedEventHandler -= CntLoaded;
            World.OnWorldLoadFinishedEventHandler += CntLoaded;
            if (ShortcutOn("skelkeycount") && CntHave("skelkeycount", sCntKeys, "TombStatTracking.mNumSkeletonKeysUsed"))
            {
                Patch(typeof(TombStatTracking), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(CntKeyHook), "ExportHook", "ExportOrig");
                Patch(typeof(TombStatTracking), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(CntKeyHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("gigvenues") && CntHave("gigvenues", sCntVenues, "BandSkill.mNumberOfVenuesPlayed") && CntHave("gigvenues", sCntJammers, "JamController.mJammers"))
                Patch(typeof(GigOpportunity), "OnCompletion", new Type[] { typeof(OpportunityNames).MakeByRefType() }, typeof(CntGigHook), "DoneHook", "DoneOrig");
            if (ShortcutOn("masterplanternotice") && CntHave("masterplanternotice", sCntShown, "Skill.mLifetimeOppsShown"))
                Patch(typeof(Gardening), "Planted", new Type[] { typeof(Plant) }, typeof(CntPlantHook), "PlantedHook", "PlantedOrig");
            if (ShortcutOn("horsefriendcount") && CntHave("horsefriendcount", sCntHorses, "RidingSkill.mNumberOfHorsesReachedFriendLTR"))
                Patch(typeof(RidingSkill), "SkillLeveledUp", Type.EmptyTypes, typeof(CntRideHook), "LevelHook", "LevelOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's count can be higher (a horse that is gone), so it only ever rises.
        internal static bool CntRaise(uint stored, int known) { return known > 0 && (uint)known > stored; }

        // The notice is due when the challenge is met and has not been shown.
        internal static bool CntDue(bool met, List<bool> shown, int at) { return met && (shown == null || at >= shown.Count || !shown[at]); }

        // ---- skelkeycount ------------------------------------------------------------------------------------------------

        public class CntKeyHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                try
                {
                    int n = (int)sCntKeys.GetValue(this);
                    if (n > 0 && CntTry("skelkeycount", kCntKeys)) writer.WriteInt32(kCntKeyExport, n);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCntKeys + 2]++; }
                return ExportOrig(keys, ids, writer);
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool ok = ImportOrig(keys, ids, reader);
                try
                {
                    int n;
                    if (ShortcutOn("skelkeycount") && reader.ReadInt32(kCntKeyExport, out n, 0) && n > 0)
                    {
                        sCntKeys.SetValue(this, n);
                        CntDone((int)sCntKeys.GetValue(this) == n, kCntKeys);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCntKeys + 2]++; }
                return ok;
            }
            public bool ImportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        // ---- gigvenues ---------------------------------------------------------------------------------------------------

        // Who plays what in the gig of this Sim. EA finds the instruments in use on the lot of a gig the same way. Empty when the
        // Sim is in no gig (a completion by a cheat).
        static List<JamInfo> CntPlayers(Sim leader)
        {
            if (leader != null && leader.LotCurrent != null)
                foreach (BandInstrument b in leader.LotCurrent.GetObjects<BandInstrument>())
                {
                    JamController c = b.JamController;
                    if (c != null && c.IsGigSession && c.GetJammerInfo(leader) != null) return new List<JamInfo>((List<JamInfo>)sCntJammers.GetValue(c));
                }
            return new List<JamInfo>();
        }

        public class CntGigHook
        {
            // EA calls this once, when the band has played for as long as the gig asks. The money is fetched afterwards.
            public void DoneHook(out OpportunityNames next)
            {
                List<JamInfo> players = null;
                try { players = CntPlayers(((GigOpportunity)(object)this).Actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCntGig + 2]++; }
                DoneOrig(out next);
                if (players == null) return;
                foreach (JamInfo p in players)
                {
                    try { CntVenue(p); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kCntGig + 2]++; }
                }
            }
            public void DoneOrig(out OpportunityNames next) { next = OpportunityNames.Undefined; }
        }

        static void CntVenue(JamInfo p)
        {
            if (p.Actor == null || p.Actor.HasBeenDestroyed || p.Instrument == null) return;
            BandSkill s = p.Actor.SkillManager.GetSkill<BandSkill>(p.Instrument.SkillName);
            if (s == null || !CntTry("gigvenues", kCntGig)) return;
            int n = (int)sCntVenues.GetValue(s) + 1;
            sCntVenues.SetValue(s, n);
            CntDone((int)sCntVenues.GetValue(s) == n, kCntGig);
            s.TestForNewLifetimeOpp();
        }

        // ---- masterplanternotice -----------------------------------------------------------------------------------------

        // Is EA's Master Planter met and not announced yet?
        static bool CntPlanterDue(Gardening g)
        {
            Sim s = g.SkillOwner == null ? null : g.SkillOwner.CreatedSim;
            if (s == null || !s.IsSelectable || !g.IsMasterPlanter()) return false;
            List<ILifetimeOpportunity> all = g.LifetimeOpportunities;
            for (int i = 0; i < all.Count; i++)
                if (all[i].GetType().Name == "MasterPlanter") return CntDue(all[i].Completed, (List<bool>)sCntShown.GetValue(g), i);
            return false;
        }

        public class CntPlantHook
        {
            public void PlantedHook(Plant plant)
            {
                PlantedOrig(plant);
                try
                {
                    Gardening g = (Gardening)(object)this;
                    if (!CntPlanterDue(g) || !CntTry("masterplanternotice", kCntPlant)) return;
                    // A Plumbot without the chip gets no notice from EA either: no error then.
                    if (g.TestForNewLifetimeOpp()) CntDone(!CntPlanterDue(g), kCntPlant);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCntPlant + 2]++; }
            }
            public void PlantedOrig(Plant plant) { }
        }

        // ---- horsefriendcount --------------------------------------------------------------------------------------------

        static int CntHorseFriends(SimDescription rider)
        {
            int n = 0;
            foreach (Relationship r in Relationship.GetRelationships(rider))
            {
                SimDescription other = r.SimDescriptionA == rider ? r.SimDescriptionB : r.SimDescriptionA;
                if (other != null && other.IsHorse && r.LTR.HasInteractionBit(LongTermRelationship.InteractionBits.HaveBeenBestFriends)) n++;
            }
            return n;
        }

        static void CntHorseCount(RidingSkill s)
        {
            if (s == null || s.SkillOwner == null || !s.SkillOwner.IsHuman) return;
            int n = CntHorseFriends(s.SkillOwner);
            if (!CntRaise((uint)sCntHorses.GetValue(s), n) || !CntTry("horsefriendcount", kCntHorse)) return;
            sCntHorses.SetValue(s, (uint)n);
            CntDone((uint)sCntHorses.GetValue(s) == (uint)n, kCntHorse);
            s.TestForNewLifetimeOpp();
        }

        public class CntRideHook
        {
            public void LevelHook()
            {
                LevelOrig();
                try { CntHorseCount((RidingSkill)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCntHorse + 2]++; }
            }
            public void LevelOrig() { }
        }

        // One minute after the load: riders who have the skill already.
        static void CntLoaded(object sender, EventArgs e)
        {
            try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, CntSweep, "Ts3Fixes.HorseFriends", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCntHorse + 2]++; }
        }

        static void CntSweep()
        {
            if (Household.ActiveHousehold == null || sCntHorses == null) return;
            foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions)
            {
                try { if (d.SkillManager != null) CntHorseCount(d.SkillManager.GetSkill<RidingSkill>(SkillNames.Riding)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCntHorse + 2]++; }
            }
        }
    }
}
