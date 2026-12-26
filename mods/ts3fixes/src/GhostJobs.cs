using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Ghost hunter jobs (docs/8800). Six switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   ghostjoblot       [75000-75002] work at a job lot counts for the job of that lot, also when another job is the current one
    //   spiritspeed       [75003-75005] capturing spirits takes EA's tuned time every time, instead of less with every capture
    //   ghoststory        [75006-75008] investigations in rabbit holes show the messages EA wrote for them
    //   ghostlamps        [75009-75011] lamps get their own colour and brightness back after a ghost hunter job
    //   ghostgone         [75012-75014] ghosts of a job that ran out leave no relationships behind
    //   ghostreactlist    [75015-75017] the list of Sims who saw an angry ghost drops entries that are too old to matter
    public static partial class Fixes
    {
        const int kGhoLot = 75000, kGhoSpeed = 75003, kGhoStory = 75006, kGhoLamp = 75009, kGhoGone = 75012, kGhoReact = 75015;
        const BindingFlags kGhoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GhoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GhoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GhoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GhoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static Type GhoType(string name) { return typeof(GhostHunter).GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic); }
        static readonly Type sGhoBanish = GhoType("BanishWithGhostGun"), sGhoExorcise = GhoType("Exorcise"), sGhoInvestigate = GhoType("InvestigateRabbitHole"), sGhoScan = GhoType("ScanForGhosts"),
            sGhoReactType = GhoType("ReactToAngryGhost"), sGhoCapture = typeof(Spirit).GetNestedType("CaptureSpirit", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sGhoLength = typeof(Spirit).GetField("kCaptureSpiritBaseLength", kGhoAll);
        static readonly FieldInfo sGhoTnsTimes = sGhoInvestigate == null ? null : sGhoInvestigate.GetField("kTimeToShowTns", kGhoAll);
        static readonly MethodInfo sGhoSwitchLamp = typeof(LightGameObject).GetMethod("SwitchLightInternal", kGhoAll);
        static readonly FieldInfo sGhoSims = typeof(GhostHunter.GhostHunterJob).GetField("mSims", kGhoAll);
        static readonly FieldInfo sGhoSeen = sGhoReactType == null ? null : sGhoReactType.GetField("sReactionsToAngryGhosts", kGhoAll);
        static readonly FieldInfo sGhoCooldown = sGhoReactType == null ? null : sGhoReactType.GetField("kAngryGhostReactionCooldownTime", kGhoAll);

        static readonly FieldInfo sGhoSpec = typeof(Job).GetField("Specification", kGhoAll);

        delegate void GhoLampFn(bool on);

        static Lot GhoLotOf(Job job) { return ((JobCreationSpec)sGhoSpec.GetValue(job)).mLot; }

        static void ApplyGhostJobs()
        {
            if (ShortcutOn("ghostjoblot") && GhoHave("ghostjoblot", sGhoBanish, "GhostHunter+BanishWithGhostGun") && GhoHave("ghostjoblot", sGhoExorcise, "GhostHunter+Exorcise")
                && GhoHave("ghostjoblot", sGhoInvestigate, "GhostHunter+InvestigateRabbitHole") && GhoHave("ghostjoblot", sGhoScan, "GhostHunter+ScanForGhosts"))
            {
                Patch(typeof(GhostHunter).GetNestedType("BanishWithGhostGun", kGhoAll), "Run", Type.EmptyTypes, typeof(GhoBanishHook), "RunHook", "RunOrig");
                Patch(typeof(GhostHunter).GetNestedType("Exorcise", kGhoAll), "Run", Type.EmptyTypes, typeof(GhoExorciseHook), "RunHook", "RunOrig");
                Patch(typeof(GhostHunter).GetNestedType("InvestigateRabbitHole", kGhoAll), "Run", Type.EmptyTypes, typeof(GhoInvestigateHook), "RunHook", "RunOrig");
                Patch(typeof(GhostHunter).GetNestedType("ScanForGhosts", kGhoAll), "Run", Type.EmptyTypes, typeof(GhoScanHook), "RunHook", "RunOrig");
            }
            // the capture is one method for two switches; each reads its own switch
            if ((ShortcutOn("spiritspeed") || ShortcutOn("ghostjoblot")) && GhoHave("spiritspeed", sGhoCapture, "Spirit+CaptureSpirit") && GhoHave("spiritspeed", sGhoLength, "Spirit.kCaptureSpiritBaseLength"))
                Patch(typeof(Spirit).GetNestedType("CaptureSpirit", kGhoAll), "Run", Type.EmptyTypes, typeof(GhoCaptureHook), "RunHook", "RunOrig");
            if (ShortcutOn("ghoststory") && GhoHave("ghoststory", sGhoInvestigate, "GhostHunter+InvestigateRabbitHole") && GhoHave("ghoststory", sGhoTnsTimes, "InvestigateRabbitHole.kTimeToShowTns"))
                Patch(typeof(GhostHunter).GetNestedType("InvestigateRabbitHole", kGhoAll), "Update", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(GhoStoryHook), "UpdateHook", "UpdateOrig");
            if (ShortcutOn("ghostlamps") && GhoHave("ghostlamps", sGhoSwitchLamp, "LightGameObject.SwitchLightInternal") && GhoHave("ghostlamps", sGhoSpec, "Job.Specification"))
            {
                Patch(typeof(GhostHunter.GhostHunterJob), "EnableSpiritLighting", Type.EmptyTypes, typeof(GhoLampHook), "EnableHook", "EnableOrig");
                Patch(typeof(GhostHunter.GhostHunterJob), "DisableSpiritLighting", Type.EmptyTypes, typeof(GhoLampHook), "DisableHook", "DisableOrig");
                World.OnWorldQuitEventHandler += delegate { sGhoDark.Clear(); };
            }
            if (ShortcutOn("ghostgone") && GhoHave("ghostgone", sGhoSims, "GhostHunterJob.mSims"))
                Patch(typeof(GhostHunter.GhostHunterJob), "ShutDown", Type.EmptyTypes, typeof(GhoGoneHook), "DownHook", "DownOrig");
            if (ShortcutOn("ghostreactlist") && GhoHave("ghostreactlist", sGhoSeen, "ReactToAngryGhost.sReactionsToAngryGhosts") && GhoHave("ghostreactlist", sGhoCooldown, "ReactToAngryGhost.kAngryGhostReactionCooldownTime"))
                Patch(typeof(GhostHunter).GetNestedType("ReactToAngryGhost", kGhoAll), "ShouldReactToAngryGhost", new Type[] { typeof(Sim), typeof(bool) }, typeof(GhoReactHook), "ReactHook", "ReactOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the work at a lot count for the wrong job, or for none?
        internal static bool GhoWrongJob(bool jobHere, bool setUp, bool isCurrent) { return jobHere && setUp && !isCurrent; }

        // The part of an investigation whose message is due when the progress goes from one value to the next; -1: none.
        internal static int GhoStoryPart(float[] times, float was, float now)
        {
            for (int i = 0; i < times.Length; i++) if (was < times[i] && now >= times[i]) return i;
            return -1;
        }

        // ---- ghostjoblot ---------------------------------------------------------------------------------------------------

        // EA lets the hunter work wherever he has a job, but pays and counts for the current job only, and only Go To Job
        // makes a job the current one. Here the work itself does it, with EA's own method.
        static void GhoAdopt(object interaction)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)interaction;
                Sim a = i.InstanceActor;
                GhostHunter g = a == null ? null : a.Occupation as GhostHunter;
                Lot lot = i.Target is Terrain ? i.GetTargetLot() : i.Target == null ? null : i.Target.LotCurrent;
                if (g == null || lot == null) return;
                GhostHunter.GhostHunterJob job = g.FindJobForLot(lot, false) as GhostHunter.GhostHunterJob;
                if (!GhoWrongJob(job != null, job != null && job.HasBeenSetup, job != null && g.CurrentJob == job) || !GhoTry("ghostjoblot", kGhoLot)) return;
                job.SetCurrentJobLocation();
                GhoDone(g.CurrentJob == job, kGhoLot);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGhoLot + 2]++; }
        }

        public class GhoBanishHook
        {
            public bool RunHook() { GhoAdopt(this); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class GhoExorciseHook
        {
            public bool RunHook() { GhoAdopt(this); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class GhoInvestigateHook
        {
            public bool RunHook() { GhoAdopt(this); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class GhoScanHook
        {
            public bool RunHook() { GhoAdopt(this); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        // ---- spiritspeed ---------------------------------------------------------------------------------------------------

        static bool sGhoTunedRead;
        static float sGhoTuned;    // EA's value, read before the first capture of this session
        static int sGhoCaptures;

        // EA multiplies the tuning value itself, in the middle of the capture. One script task puts it back in the next tick, so
        // a second hunter who starts meanwhile gets EA's value too.
        static void GhoKeepLength()
        {
            while (sGhoCaptures > 0) { GhoRestoreLength(); Simulator.Sleep(1u); }
            GhoRestoreLength();
        }

        static void GhoRestoreLength()
        {
            if (!ShortcutOn("spiritspeed") || (float)sGhoLength.GetValue(null) == sGhoTuned) return;
            sGhoLength.SetValue(null, sGhoTuned);
            GhoDone((float)sGhoLength.GetValue(null) == sGhoTuned, kGhoSpeed);
        }

        public class GhoCaptureHook
        {
            public bool RunHook()
            {
                GhoAdopt(this);
                if (!sGhoTunedRead) { sGhoTuned = (float)sGhoLength.GetValue(null); sGhoTunedRead = true; }
                float before = (float)sGhoLength.GetValue(null);
                if (!ShortcutOn("spiritspeed"))
                {
                    bool r = RunOrig();
                    if ((float)sGhoLength.GetValue(null) != before) PatchCounters()[kGhoSpeed]++;
                    return r;
                }
                GhoRestoreLength();
                if (sGhoCaptures++ == 0) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(GhoKeepLength));
                try { return RunOrig(); }
                finally { sGhoCaptures--; GhoRestoreLength(); }
            }
            public bool RunOrig() { return false; }
        }

        // ---- ghoststory ----------------------------------------------------------------------------------------------------

        public class GhoStoryHook
        {
            public void UpdateHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                InteractionInstance i = null;
                GhostHunter.GhostHunterJob job = null;
                float was = 0f;
                try
                {
                    i = (InteractionInstance)(object)this;
                    job = i.InstanceActor.OccupationAsActiveCareer.CurrentJob as GhostHunter.GhostHunterJob;
                    if (job != null) was = job.GetProgress();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoStory + 2]++; }
                UpdateOrig(smc, loopData);
                try
                {
                    RabbitHole hole = i == null ? null : i.Target as RabbitHole;
                    int part = job == null || hole == null ? -1 : GhoStoryPart((float[])sGhoTnsTimes.GetValue(null), was, job.GetProgress());
                    if (part < 0) return;
                    // EA asks for the text without its path, and so never finds it
                    string name = "Investigation" + hole.Guid.ToString() + part, key = "Gameplay/ActiveCareer/ActiveCareers/GhostHunter:" + name;
                    if (Localization.HasLocalizationString(name) || !Localization.HasLocalizationString(key) || !GhoTry("ghoststory", kGhoStory)) return;
                    Sim a = i.InstanceActor;
                    a.ShowTNSIfSelectable(Localization.LocalizeString(key), StyledNotification.NotificationStyle.kGameMessagePositive, hole.ObjectId, a.ObjectId);
                    GhoDone(true, kGhoStory);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoStory + 2]++; }
            }
            public void UpdateOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- ghostlamps ----------------------------------------------------------------------------------------------------

        // Lamps that somebody had switched off by hand before a job lit them; for this session only.
        static readonly Dictionary<GhostHunter.GhostHunterJob, List<LightGameObject>> sGhoDark = new Dictionary<GhostHunter.GhostHunterJob, List<LightGameObject>>();

        public class GhoLampHook
        {
            public void EnableHook()
            {
                try
                {
                    GhostHunter.GhostHunterJob job = (GhostHunter.GhostHunterJob)(object)this;
                    List<LightGameObject> dark = new List<LightGameObject>();
                    foreach (LightGameObject l in GhoLotOf(job).GetObjects<LightGameObject>()) if (l.UserControlled && !l.IsLightOn()) dark.Add(l);
                    sGhoDark[job] = dark;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoLamp + 2]++; }
                EnableOrig();
            }
            public void EnableOrig() { }

            public void DisableHook()
            {
                GhostHunter.GhostHunterJob job = (GhostHunter.GhostHunterJob)(object)this;
                List<LightGameObject> own = new List<LightGameObject>(), dark = null;
                List<LightGameObject.LightColor> colours = new List<LightGameObject.LightColor>();
                List<float> bright = new List<float>();
                try
                {
                    foreach (LightGameObject l in GhoLotOf(job).GetObjects<LightGameObject>())
                        if (l.Color != LightGameObject.LightColor.Default && l.Color != LightGameObject.LightColor.White || l.Intensity != 1f || l.IsBlackLight) { own.Add(l); colours.Add(l.Color); bright.Add(l.Intensity); }
                    if (sGhoDark.TryGetValue(job, out dark)) sGhoDark.Remove(job);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoLamp + 2]++; }
                DisableOrig();
                try
                {
                    if (own.Count == 0 && (dark == null || dark.Count == 0) || !GhoTry("ghostlamps", kGhoLamp)) return;
                    bool good = true;
                    for (int n = 0; n < own.Count; n++)
                    {
                        LightGameObject l = own[n];
                        // a lamp that never had a colour of its own keeps EA's white
                        if (colours[n] != LightGameObject.LightColor.Default) LightGameObject.SetColorLight(l, colours[n]);
                        if (l.IsBlackLight) l.SetLightBlack();
                        l.Intensity = bright[n];
                        if (l.IsLightOn()) ((GhoLampFn)Bind(typeof(GhoLampFn), l, sGhoSwitchLamp))(true);
                        good &= l.Intensity == bright[n] && (colours[n] == LightGameObject.LightColor.Default || l.Color == colours[n]);
                    }
                    if (dark != null) foreach (LightGameObject l in dark) if (!l.HasBeenDestroyed) l.SwitchLight(false, false);
                    GhoDone(good, kGhoLamp);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoLamp + 2]++; }
            }
            public void DisableOrig() { }
        }

        // ---- ghostgone -----------------------------------------------------------------------------------------------------

        public class GhoGoneHook
        {
            public void DownHook()
            {
                List<SimDescription> ghosts = null;
                try
                {
                    List<Sim> sims = (List<Sim>)sGhoSims.GetValue(this);
                    if (sims != null && !GameStates.IsGameShuttingDown)
                    {
                        ghosts = new List<SimDescription>();
                        foreach (Sim s in sims) if (s != null && s.SimDescription != null && s.SimDescription.IsGhost && !s.SimDescription.IsPlayableGhost && !s.IsSelectable) ghosts.Add(s.SimDescription);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoGone + 2]++; }
                DownOrig();
                try
                {
                    // EA takes the bodies away but keeps the Sims; a banished ghost is disposed of with this same call. The body is
                    // still there now (the game ends a destroyed object at its next tick), so there is no test for that.
                    if (ghosts == null) return;
                    foreach (SimDescription d in ghosts)
                        if (d.IsValidDescription && GhoTry("ghostgone", kGhoGone)) { d.Dispose(); GhoDone(!d.IsValidDescription, kGhoGone); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoGone + 2]++; }
            }
            public void DownOrig() { }
        }

        // ---- ghostreactlist ------------------------------------------------------------------------------------------------

        public class GhoReactHook
        {
            public static bool ReactHook(Sim actor, bool shouldReact)
            {
                bool r = ReactOrig(actor, shouldReact);
                if (!r || !shouldReact) return r;
                try
                {
                    PairedListDictionary<ulong, DateAndTime> seen = (PairedListDictionary<ulong, DateAndTime>)sGhoSeen.GetValue(null);
                    float cooldown = (float)sGhoCooldown.GetValue(null);
                    List<ulong> old = new List<ulong>();
                    foreach (KeyValuePair<ulong, DateAndTime> k in seen) if (SimClock.ElapsedTime(TimeUnit.Minutes, k.Value) >= cooldown) old.Add(k.Key);  // same as no entry for EA's test
                    if (old.Count == 0 || !GhoTry("ghostreactlist", kGhoReact)) return r;
                    foreach (ulong id in old) seen.Remove(id);
                    GhoDone(!seen.ContainsKey(old[0]), kGhoReact);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGhoReact + 2]++; }
                return r;
            }
            public static bool ReactOrig(Sim actor, bool shouldReact) { return false; }
        }
    }
}
