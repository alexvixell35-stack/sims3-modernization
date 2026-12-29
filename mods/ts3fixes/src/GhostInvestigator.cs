using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.RabbitHoles.PrivateEyePoliceWorkTones;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Ghost hunter and private investigator, second pass (docs/9102). Ten switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   pitoolsback       [78060-78062] an investigator who lost the magnifying glass or the dusting kit gets it back
    //   pistationpay      [78063-78065] Work Hard at the police station pays EA's tuned bonus per hour, not per minute
    //   spiritrelease     [78066-78068] releasing a spirit gives the graveyard experience at a graveyard only
    //   spiritinside      [78069-78071] during a job most spirits stay in the house, as EA's tuned chance says
    //   ghostretry        [78072-78074] a hidden ghost that finds no place is looked for again, instead of a script error for good
    //   ghostdrive        [78075-78077] the end of one job does not take the drive to work from the hunter's other job
    //   spiritstay        [78078-78080] spirits do not jump away from places where they can be captured
    //   investigatebar    [78081-78083] the bar of an investigation goes on where it stopped
    //   pifamily          [78084-78086] the investigator's own family does not break up a search
    //   tonepartners      [78087-78089] who a Sim talks to at work changes every two hours, not later each time
    public static partial class Fixes
    {
        const int kGpiTools = 78060, kGpiPay = 78063, kGpiRelease = 78066, kGpiInside = 78069, kGpiGhost = 78072, kGpiDrive = 78075, kGpiStay = 78078, kGpiBar = 78081, kGpiFamily = 78084, kGpiTone = 78087;
        const BindingFlags kGpiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GpiDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GpiTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GpiDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GpiHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sGpiReleaseType = typeof(Spirit.SpiritJar).GetNestedType("Release", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sGpiHardPay = typeof(PrivateEyeWorkHardTone).GetField("kWorkHardExtraMoney", kGpiAll), sGpiJarXp = sGpiReleaseType == null ? null : sGpiReleaseType.GetField("kXpGainSpiritReleasedGraveyard", kGpiAll),
            sGpiOutside = typeof(Spirit).GetField("kSpiritInvasionMChanceToAllowOutside", kGpiAll), sGpiJigs = typeof(GhostHunter.GhostHunterJob).GetField("mJigs", kGpiAll),
            sGpiSims = typeof(GhostHunter.GhostHunterJob).GetField("mSims", kGpiAll),
            sGpiWork = typeof(HangWithCoworkersTone).GetField("mNumSwitches", kGpiAll), sGpiCops = typeof(PrivateEyeHangWithCopsTone).GetField("mNumSwitches", kGpiAll);
        static readonly MethodInfo sGpiAddTool = typeof(PrivateEye).GetMethod("AddObjectToInventory", kGpiAll), sGpiMakeGhost = typeof(GhostHunter.GhostHunterJob).GetMethod("CreateAngryGhost", kGpiAll, null, new Type[] { typeof(Vector3), typeof(SimDescription).MakeByRefType() }, null),
            sGpiUnmanage = typeof(Job).GetMethod("RemoveFromManagedObjectList", kGpiAll);
        delegate void GpiAddFn(string instanceName, ProductVersion version, Inventory inventory);
        delegate bool GpiGhostFn(Vector3 position, out SimDescription ghost);
        delegate bool GpiObjFn(GameObject o);
        static bool sGpiWorld;

        static void ApplyGhostInvestigator()
        {
            if (ShortcutOn("pitoolsback") && GpiHave("pitoolsback", sGpiAddTool, "PrivateEye.AddObjectToInventory"))
            {
                Patch(typeof(PrivateEye), "OnRejoiningQuitCareer", Type.EmptyTypes, typeof(GpiToolsHook), "RejoinHook", "RejoinOrig");
                Patch(typeof(PrivateEye), "RegularWorkDayStartAlarmHandler", Type.EmptyTypes, typeof(GpiToolsHook), "DayHook", "DayOrig");
                if (!sGpiWorld)
                {
                    sGpiWorld = true;
                    World.OnWorldLoadFinishedEventHandler += delegate
                    {
                        try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, GpiLoadPass, "Ts3Fixes.ghostinvestigator", AlarmType.NeverPersisted, null); }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kGpiTools + 2]++; }
                    };
                }
            }
            if (ShortcutOn("pistationpay") && GpiHave("pistationpay", sGpiHardPay, "PrivateEyeWorkHardTone.kWorkHardExtraMoney"))
                Patch(typeof(PrivateEyeWorkHardTone), "OnTimePassed", new Type[] { typeof(InteractionInstance), typeof(float), typeof(float) }, typeof(GpiPayHook), "TimeHook", "TimeOrig");
            if (ShortcutOn("spiritrelease") && GpiHave("spiritrelease", sGpiReleaseType, "Spirit+SpiritJar+Release") && GpiHave("spiritrelease", sGpiJarXp, "Release.kXpGainSpiritReleasedGraveyard"))
            {
                Patch(typeof(Spirit.SpiritJar).GetNestedType("Release", kGpiAll), "RunFromInventory", Type.EmptyTypes, typeof(GpiReleaseHook), "RunHook", "RunOrig");
                Patch(typeof(XpBasedCareer), "UpdateXp", new Type[] { typeof(float) }, typeof(GpiXpHook), "XpHook", "XpOrig");
            }
            if (ShortcutOn("spiritinside") && GpiHave("spiritinside", sGpiOutside, "Spirit.kSpiritInvasionMChanceToAllowOutside"))
            {
                Patch(typeof(Spirit), "MoveToNewLocation", Type.EmptyTypes, typeof(GpiMoveHook), "MoveHook", "MoveOrig");
                Patch(typeof(SpiritMaker), "MoveToNewLocation", new Type[] { typeof(ISpirit), typeof(Lot) }, typeof(GpiPlaceHook), "PlaceHook", "PlaceOrig");
            }
            if (ShortcutOn("ghostretry") && GpiHave("ghostretry", sGpiJigs, "GhostHunterJob.mJigs") && GpiHave("ghostretry", sGpiSims, "GhostHunterJob.mSims") && GpiHave("ghostretry", sGpiMakeGhost, "GhostHunterJob.CreateAngryGhost") && GpiHave("ghostretry", sGpiUnmanage, "Job.RemoveFromManagedObjectList"))
                Patch(typeof(GhostHunter.GhostHunterJob), "UnhideGhostsInRoom", new Type[] { typeof(int) }, typeof(GpiGhostHook), "FindHook", "FindOrig");
            if (ShortcutOn("ghostdrive"))
                Patch(typeof(GhostHunter.GhostHunterJob), "ShutDown", Type.EmptyTypes, typeof(GpiDriveHook), "DownHook", "DownOrig");
            if (ShortcutOn("spiritstay"))
                Patch(typeof(GhostHunter.GhostHunterJob), "IsObjectInValidLocation", new Type[] { typeof(IGameObject), typeof(Sim), typeof(int), typeof(float), typeof(float) }, typeof(GpiStayHook), "ReachHook", "ReachOrig");
            if (ShortcutOn("investigatebar"))
                Patch(typeof(GhostHunter.GhostHunterJob), "GetTotalTime", Type.EmptyTypes, typeof(GpiBarHook), "TotalHook", "TotalOrig");
            if (ShortcutOn("pifamily"))
            {
                Patch(typeof(PrivateEyeInteractions.SearchThroughGarbage), "SearchThroughGarbageReactionCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(GpiTrashHook), "SeenHook", "SeenOrig");
                Patch(typeof(PrivateEyeInteractions).GetNestedType("LookThroughMail", kGpiAll), "MailReactionCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(GpiMailHook), "SeenHook", "SeenOrig");
                Patch(typeof(PrivateEyeInteractions.BreakIntoHouse), "BreakIntoHouseReactionCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(GpiDoorHook), "SeenHook", "SeenOrig");
            }
            if (ShortcutOn("tonepartners") && GpiHave("tonepartners", sGpiWork, "HangWithCoworkersTone.mNumSwitches") && GpiHave("tonepartners", sGpiCops, "PrivateEyeHangWithCopsTone.mNumSwitches"))
            {
                Patch(typeof(HangWithCoworkersTone), "OnTimePassed", new Type[] { typeof(InteractionInstance), typeof(float), typeof(float) }, typeof(GpiWorkToneHook), "TimeHook", "TimeOrig");
                Patch(typeof(PrivateEyeHangWithCopsTone), "OnTimePassed", new Type[] { typeof(InteractionInstance), typeof(float), typeof(float) }, typeof(GpiCopsToneHook), "TimeHook", "TimeOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A tool that comes with this level is missing.
        internal static bool GpiToolLost(int level, int from, bool has) { return level >= from && !has; }

        // What EA paid too much for these minutes: the tuned value is per hour.
        internal static float GpiTooMuch(float perHour, float minutes) { return perHour * minutes - perHour * minutes / 60f; }

        // The part of an investigation that is still to be done.
        internal static float GpiLeft(float total, float progress) { return progress > 0f && progress < 1f ? total * (1f - progress) : total; }

        // ---- pitoolsback -----------------------------------------------------------------------------------------------------

        // Level 2 brings the glass and level 4 the kit; no later level gives them again.
        static void GpiTools(PrivateEye p, bool played)
        {
            Sim s = p == null ? null : p.OwnerSim;
            if (s == null || s.Inventory == null || played && !s.IsSelectable) return;
            if (GpiToolLost(p.Level, 2, GpiHasTool(s, typeof(IMagnifyingGlass)))) GpiGive(p, s, "magnifyingGlass", typeof(IMagnifyingGlass));
            if (GpiToolLost(p.Level, 4, GpiHasTool(s, typeof(IDustingKit)))) GpiGive(p, s, "dustKit", typeof(IDustingKit));
        }

        // In the pockets, in the family inventory or standing at home: not lost.
        static bool GpiHasTool(Sim s, Type tool)
        {
            if (s.Inventory.ContainsType(tool, 1)) return true;
            if (s.Household != null && s.Household.SharedFamilyInventory != null && s.Household.SharedFamilyInventory.Inventory.ContainsType(tool, 1)) return true;
            if (s.LotHome != null) foreach (Sims3.Gameplay.Objects.HobbiesSkills.PrivateEyeObject o in s.LotHome.GetObjects<Sims3.Gameplay.Objects.HobbiesSkills.PrivateEyeObject>()) if (o.InWorld && tool.IsAssignableFrom(o.GetType())) return true;  // what quitting took out of the pockets stays out of the world, and is lost
            return false;
        }

        static void GpiGive(PrivateEye p, Sim s, string name, Type tool)
        {
            if (!GpiTry("pitoolsback", kGpiTools)) return;
            ((GpiAddFn)Bind(typeof(GpiAddFn), p, sGpiAddTool))(name, ProductVersion.EP2, s.Inventory);
            GpiDone(s.Inventory.ContainsType(tool, 1), kGpiTools);
        }

        public static void GpiLoadPass()
        {
            try { if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.Sims) GpiTools(s.Occupation as PrivateEye, true); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGpiTools + 2]++; }
        }

        public class GpiToolsHook
        {
            public bool RejoinHook()
            {
                bool r = RejoinOrig();
                try { GpiTools((PrivateEye)(object)this, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiTools + 2]++; }
                return r;
            }
            public bool RejoinOrig() { return false; }

            public void DayHook()
            {
                DayOrig();
                try { GpiTools((PrivateEye)(object)this, true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiTools + 2]++; }
            }
            public void DayOrig() { }
        }

        // ---- pistationpay ----------------------------------------------------------------------------------------------------

        public class GpiPayHook
        {
            public void TimeHook(InteractionInstance interactionInstance, float totalTime, float deltaTime)
            {
                try
                {
                    PoliceStation.LowLevelPoliceWork w = interactionInstance as PoliceStation.LowLevelPoliceWork;
                    if (w != null && deltaTime > 0f && GpiTry("pistationpay", kGpiPay))
                    {
                        w.ExtraMoneyEarned -= GpiTooMuch((float)sGpiHardPay.GetValue(null), deltaTime);
                        PatchCounters()[kGpiPay + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiPay + 2]++; }
                TimeOrig(interactionInstance, totalTime, deltaTime);
            }
            public void TimeOrig(InteractionInstance interactionInstance, float totalTime, float deltaTime) { }
        }

        // ---- spiritrelease ---------------------------------------------------------------------------------------------------

        static readonly List<object> sGpiAway = new List<object>();  // careers of hunters who release a spirit away from a graveyard right now

        public class GpiReleaseHook
        {
            public bool RunHook()
            {
                XpBasedCareer job = null;
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    if (a.Occupation is GhostHunter && a.LotCurrent != null && a.LotCurrent.GetMetaAutonomyType != Lot.MetaAutonomyType.Graveyard) { job = a.Occupation as XpBasedCareer; sGpiAway.Add(job); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiRelease + 2]++; }
                try { return RunOrig(); }
                finally { if (job != null) sGpiAway.Remove(job); }
            }
            public bool RunOrig() { return false; }
        }

        public class GpiXpHook
        {
            public void XpHook(float xp)
            {
                if (sGpiAway.Count > 0)
                    try
                    {
                        XpBasedCareer job = (XpBasedCareer)(object)this;
                        int[] range = (int[])sGpiJarXp.GetValue(null);
                        if (sGpiAway.Contains(job) && xp == MathHelpers.LinearInterpolate(1f, 10f, range[0], range[1], job.CareerLevel) && GpiTry("spiritrelease", kGpiRelease)) { PatchCounters()[kGpiRelease + 1]++; return; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kGpiRelease + 2]++; }
                XpOrig(xp);
            }
            public void XpOrig(float xp) { }
        }

        // ---- spiritinside ----------------------------------------------------------------------------------------------------

        static readonly List<object> sGpiIn = new List<object>();  // spirits that move right now and lost EA's roll for the outdoors

        public class GpiMoveHook
        {
            public void MoveHook()
            {
                Spirit s = (Spirit)(object)this;
                bool inside = false;
                try
                {
                    // EA rolls this chance at the same place and then forgets the result
                    Lot lot = s.LotCurrent;
                    inside = lot != null && !lot.IsWorldLot && Occupation.DoesLotHaveAnyJobsForOccupation(lot, OccupationNames.GhostHunter) && !RandomUtil.RandomChance01((float)sGpiOutside.GetValue(null));
                    if (inside) sGpiIn.Add(s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiInside + 2]++; }
                try { MoveOrig(); }
                finally { if (inside) sGpiIn.Remove(s); }
            }
            public void MoveOrig() { }
        }

        static bool GpiPlaceInside(ISpirit spirit, Lot lot)
        {
            // Not GetRandomPosition(true, false): EA tests the neighbours of such a spot at ground height, so it never finds one on an upper
            // floor and often gives up. Spots of all kinds, and the ones outdoors are passed over.
            for (int n = 0, tries = 0; n < 20 && tries < 80; tries++)  // 20 placings are EA's own number
            {
                Vector3 at = lot.GetRandomPosition(true, true);
                if (at == Vector3.Invalid || World.GetRoomId(at, eRoomDefinition.LightBlocking) <= 0) continue;
                n++;
                if (lot.HasVirtualResidentialSlots)
                {
                    LotLocation where = LotLocation.Invalid;
                    World.GetLotLocation(at, ref where);
                    if (lot.IsRoomHidden(World.GetRoomId(lot.LotId, where)) || TombRoomManager.IsPointInAFoggedRoom(at)) continue;
                }
                if (GlobalFunctions.PlaceAtGoodLocation(spirit, new World.FindGoodLocationParams(at, FindGoodLocationBooleans.StayInRoom | FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable), false)) return true;
            }
            return false;
        }

        public class GpiPlaceHook
        {
            public static bool PlaceHook(ISpirit spirit, Lot lot)
            {
                try
                {
                    if (sGpiIn.Contains(spirit) && GpiTry("spiritinside", kGpiInside) && GpiPlaceInside(spirit, lot)) { GpiDone(!spirit.IsOutside, kGpiInside); return true; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiInside + 2]++; }
                return PlaceOrig(spirit, lot);  // no room inside: EA's way
            }
            public static bool PlaceOrig(ISpirit spirit, Lot lot) { return false; }
        }

        // ---- ghostretry ------------------------------------------------------------------------------------------------------

        static int GpiGhosts(object job)
        {
            List<Sim> l = (List<Sim>)sGpiSims.GetValue(job);
            return l == null ? 0 : l.Count;
        }

        public class GpiGhostHook
        {
            public bool FindHook(int roomId)
            {
                if (!ShortcutOn("ghostretry"))
                {
                    PairedListDictionary<int, List<IGameObject>> marks = (PairedListDictionary<int, List<IGameObject>>)sGpiJigs.GetValue((object)this);
                    List<IGameObject> room;
                    int want = marks != null && marks.TryGetValue(roomId, out room) ? room.Count : 0, had = GpiGhosts(this);
                    try { return FindOrig(roomId); }
                    finally { if (GpiGhosts(this) - had < want) PatchCounters()[kGpiGhost]++; }  // the marker is gone, or a script error ended the scan
                }
                GhostHunter.GhostHunterJob job = (GhostHunter.GhostHunterJob)(object)this;
                PairedListDictionary<int, List<IGameObject>> all = (PairedListDictionary<int, List<IGameObject>>)sGpiJigs.GetValue(job);
                List<IGameObject> here;
                if (all == null || !all.TryGetValue(roomId, out here)) return FindOrig(roomId);
                // EA's method, but a ghost that could not be placed keeps its marker
                GpiGhostFn make = (GpiGhostFn)Bind(typeof(GpiGhostFn), job, sGpiMakeGhost);
                List<IGameObject> kept = new List<IGameObject>();
                bool found = false;
                foreach (IGameObject o in new List<IGameObject>(here))
                {
                    if (o == null || o.HasBeenDestroyed) continue;
                    HiddenFlags was = o.GetHiddenFlags();
                    o.SetHiddenFlags(HiddenFlags.Footprint);
                    SimDescription ghost;
                    if (!make(o.Position, out ghost) || ghost == null || ghost.CreatedSim == null)
                    {
                        o.SetHiddenFlags(was);
                        kept.Add(o);
                        PatchCounters()[kGpiGhost + 1]++;
                        continue;
                    }
                    ghost.CreatedSim.SetOpacity(0f, 0f);
                    ghost.CreatedSim.FadeIn(true, 2f);
                    ((GpiObjFn)Bind(typeof(GpiObjFn), job, sGpiUnmanage))((GameObject)o);
                    o.Destroy();
                    Occupation.SimCompletedTask(job.Occupation.OwnerDescription.CreatedSim, TaskId.FindGhost, ghost.CreatedSim);
                    found = true;
                }
                if (kept.Count == 0) all.Remove(roomId);
                else all[roomId] = kept;
                return found;
            }
            public bool FindOrig(int roomId) { return false; }
        }

        // ---- ghostdrive ------------------------------------------------------------------------------------------------------

        public class GpiDriveHook
        {
            public void DownHook()
            {
                DownOrig();
                try
                {
                    GhostHunter.GhostHunterJob job = (GhostHunter.GhostHunterJob)(object)this;
                    Sim s = job.Occupation.OwnerDescription == null ? null : job.Occupation.OwnerDescription.CreatedSim;
                    if (s == null || job.Occupation.Jobs == null || s.Motives.HasMotive(CommodityKind.BeAGhostHunter)) return;
                    bool more = false;
                    foreach (Job j in job.Occupation.Jobs) { GhostHunter.GhostHunterJob g = j as GhostHunter.GhostHunterJob; more |= g != null && g != job && g.HasBeenSetup && !g.IsShutDown; }
                    if (!more || !GpiTry("ghostdrive", kGpiDrive)) return;
                    s.Motives.CreateMotive(CommodityKind.BeAGhostHunter);
                    GpiDone(s.Motives.HasMotive(CommodityKind.BeAGhostHunter), kGpiDrive);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGpiDrive + 2]++; }
            }
            public void DownOrig() { }
        }

        // ---- spiritstay ------------------------------------------------------------------------------------------------------

        public class GpiStayHook
        {
            public bool ReachHook(IGameObject obj, Sim actor, int requiredSize, float minRadius, float maxRadius)
            {
                bool r = ReachOrig(obj, actor, requiredSize, minRadius, maxRadius);
                if (r || minRadius != maxRadius || !(obj is ISpirit)) return r;
                // EA asks for a place at exactly 3 m; the capture itself takes any place from 0.7 to 4 m
                bool wide = ReachOrig(obj, actor, requiredSize, 0.7f, 4f);
                if (!wide || !GpiTry("spiritstay", kGpiStay)) return r;
                PatchCounters()[kGpiStay + 1]++;
                return true;
            }
            public bool ReachOrig(IGameObject obj, Sim actor, int requiredSize, float minRadius, float maxRadius) { return false; }
        }

        // ---- investigatebar --------------------------------------------------------------------------------------------------

        public class GpiBarHook
        {
            public float TotalHook()
            {
                float total = TotalOrig(), left = GpiLeft(total, ((GhostHunter.GhostHunterJob)(object)this).GetProgress());  // read for the bar only
                if (left == total || !GpiTry("investigatebar", kGpiBar)) return total;
                PatchCounters()[kGpiBar + 1]++;
                return left;
            }
            public float TotalOrig() { return 0f; }
        }

        // ---- pifamily --------------------------------------------------------------------------------------------------------

        static bool GpiOwnFamily(Sim s, ReactionBroadcaster rb)
        {
            try
            {
                Sim eye = rb == null ? null : rb.BroadcastingObject as Sim;
                if (eye == null || s == null || s == eye || s.Household == null || s.Household != eye.Household || !GpiTry("pifamily", kGpiFamily)) return false;
                PatchCounters()[kGpiFamily + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGpiFamily + 2]++; }
            return false;
        }

        public class GpiTrashHook
        {
            public static void SeenHook(Sim s, ReactionBroadcaster rb) { if (!GpiOwnFamily(s, rb)) SeenOrig(s, rb); }
            public static void SeenOrig(Sim s, ReactionBroadcaster rb) { }
        }

        public class GpiMailHook
        {
            public void SeenHook(Sim s, ReactionBroadcaster rb) { if (!GpiOwnFamily(s, rb)) SeenOrig(s, rb); }
            public void SeenOrig(Sim s, ReactionBroadcaster rb) { }
        }

        public class GpiDoorHook
        {
            public static void SeenHook(Sim s, ReactionBroadcaster rb) { if (!GpiOwnFamily(s, rb)) SeenOrig(s, rb); }
            public static void SeenOrig(Sim s, ReactionBroadcaster rb) { }
        }

        // ---- tonepartners ----------------------------------------------------------------------------------------------------

        // EA starts the time again at every change and also divides it by the number of changes: 2, then 4, then 6 hours.
        static void GpiSameWait(object tone, FieldInfo switches)
        {
            try
            {
                if ((int)switches.GetValue(tone) <= 1 || !GpiTry("tonepartners", kGpiTone)) return;
                switches.SetValue(tone, 1);
                GpiDone((int)switches.GetValue(tone) == 1, kGpiTone);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGpiTone + 2]++; }
        }

        public class GpiWorkToneHook
        {
            public void TimeHook(InteractionInstance interactionInstance, float totalTime, float deltaTime) { TimeOrig(interactionInstance, totalTime, deltaTime); GpiSameWait(this, sGpiWork); }
            public void TimeOrig(InteractionInstance interactionInstance, float totalTime, float deltaTime) { }
        }

        public class GpiCopsToneHook
        {
            public void TimeHook(InteractionInstance interactionInstance, float totalTime, float deltaTime) { TimeOrig(interactionInstance, totalTime, deltaTime); GpiSameWait(this, sGpiCops); }
            public void TimeOrig(InteractionInstance interactionInstance, float totalTime, float deltaTime) { }
        }
    }
}
