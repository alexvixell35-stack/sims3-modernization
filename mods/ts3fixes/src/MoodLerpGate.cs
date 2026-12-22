using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // One swap of MoodManager.UpdateMoodLerp (docs/5201) carrying three switches, each default ON and each on its own:
    //
    // moodferalgate (tuning kMoodFeralGate). [verified, decompiled UpdateMoodLerp] below TraitTuning.LycanWerewolfFeralMoodMin
    //   (-40) EA sends EventTypeId.kMoodTransformation for EVERY Sim and then calls OccultWerewolf.ForceTransformation, ignoring
    //   its result, on every lerp (every frame for the active Sim, every UpdateMood for the others). Both EA siblings send the
    //   event only after a successful transformation (BuffStressed.OnAddition; the full-moon path in OccultWerewolf). So the
    //   "Mood Transformation" life event (DnP primitive 203586872) fires for werewolves already in wolf form, pregnant or
    //   swimming, and every non-werewolf pays a life-event dispatch per lerp; werewolves also build a TransformationToWerewolf
    //   instance each time. Fix: only a werewolf in human form (EA's own Test refuses wolf form) gets EA's ForceTransformation,
    //   and the event goes out only when it returns true.
    // moodlerpgate (tuning kMoodLerpGate). The active Sim's lerp runs every frame with shouldUpdateUI and fires MoodChanged
    //   unconditionally: SimInfo.OnMoodChanged -> HudModel.UpdateSimInfo (occult info alloc, celebrity, mean-trait penalty, six
    //   motive rows) every frame, and World.UpdateMoodState every frame. Fix: MoodChanged only when the mood value, a UI mood
    //   axis, or a motive's UI value / arrow of that Sim moved since the last send (the motive bars are refreshed through this
    //   event, so their per-frame motion still reaches the HUD), when the selected Sim changed, or once a sim minute;
    //   World.UpdateMoodState only when the mood, band, in-world state or Sim changed, or once a sim minute.
    // plumbbobfade (tuning kPlumbbobFade). [verified code, visual inferred] UpdatePlumbbobColorTransition sends the band colour
    //   with EA's tuned kPlumbbobColorChangeTime (0.5 s) when the band changes, then re-sends the same colour with a 0 s tint on
    //   every later frame, which cuts the fade. Fix: the 0 s re-send only when the Sim, ensorcelled state, in-world state or band
    //   changed since the last send; a band change still sends EA's fade.
    //
    // The lerp maths, the robot event, the mood clamps and the order of EA's steps are EA's. With all three switches off at
    // runtime EA's own method runs (the counters only watch). Counters: [44810] feral would, [44811] feral fixed (event and
    // instance skipped), [44812] feral transformed (event after a queued transformation), [44813] errors, [44814] gate would
    // (MoodChanged sent with nothing changed), [44815] gate fixed (MoodChanged skipped), [44816] gate sent, [44817] gate mood
    // state skipped, [44818] fade would (0 s tint re-sent), [44819] fade fixed, [44820] fades started; 44821-44829 spare.
    public static partial class Fixes
    {
        const int kMlFeralWould = 44810, kMlFeralFixed = 44811, kMlFeralTransformed = 44812, kMlErrors = 44813,
            kMlGateWould = 44814, kMlGateFixed = 44815, kMlGateSent = 44816, kMlStateSkipped = 44817,
            kMlFadeWould = 44818, kMlFadeFixed = 44819, kMlFadeStarted = 44820;
        const float kMlRefreshMinutes = 1f;  // longest a skipped send may wait (sim minutes)
        static readonly int kSwMlFeral = SwSlot("moodferalgate"), kSwMlGate = SwSlot("moodlerpgate"), kSwMlFade = SwSlot("plumbbobfade");
        const BindingFlags kMlInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags kMlStat = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static FieldInfo sMlTarget, sMlUi, sMlMoodChanged, sMlRobotChanged, sMlLerpF, sMlPbRangesF, sMlPbColorsF, sMlPbTimeF;
        static bool sMlTunRead;
        static float sMlLerp, sMlPbTime;
        static float[] sMlPbRanges, sMlPbColors;

        // last MoodChanged send (active Sim's UI path)
        static Sim sSigSim;
        static int sSigMood, sSigN = -1;
        static readonly float[] sSigUi = new float[5];
        static float[] sSigVal = new float[48];
        static int[] sSigArrow = new int[48];
        static float sSigAcc;
        // last plumbbob send
        static Sim sPbSim;
        static int sPbBand = -1, sPbMood;
        static bool sPbInWorld, sPbEns;
        static float sPbAcc;

        static void ApplyMoodLerpGate()
        {
            if (!ShortcutOn("moodferalgate") && !ShortcutOn("moodlerpgate") && !ShortcutOn("plumbbobfade")) return;
            Type t = typeof(MoodManager);
            sMlTarget = t.GetField("mTargetMoodAxis", kMlInst);
            sMlUi = t.GetField("mUIMoodAxis", kMlInst);
            sMlMoodChanged = t.GetField("MoodChanged", kMlInst);
            sMlRobotChanged = t.GetField("RobotMoodChanged", kMlInst);
            sMlLerpF = t.GetField("kMoodBarLerpPerSimMinute", kMlStat);
            sMlPbRangesF = t.GetField("kPlumbbobMoodRanges", kMlStat);
            sMlPbColorsF = t.GetField("kPlumbbobColorRanges", kMlStat);
            sMlPbTimeF = t.GetField("kPlumbbobColorChangeTime", kMlStat);
            string missing = SpNames("MoodManager.mTargetMoodAxis", sMlTarget, "MoodManager.mUIMoodAxis", sMlUi, "MoodManager.MoodChanged", sMlMoodChanged,
                "MoodManager.RobotMoodChanged", sMlRobotChanged, "MoodManager.kMoodBarLerpPerSimMinute", sMlLerpF,
                "MoodManager.kPlumbbobMoodRanges", sMlPbRangesF, "MoodManager.kPlumbbobColorRanges", sMlPbColorsF,
                "MoodManager.kPlumbbobColorChangeTime", sMlPbTimeF);
            if (missing.Length > 0) { AppliedLog().Add("moodlerpgate: MISSING " + missing + ", UpdateMoodLerp not patched"); return; }
            Patch(typeof(MoodManager), "UpdateMoodLerp", new Type[] { typeof(float), typeof(bool) }, typeof(MlHook), "LerpHook", "LerpOrig");
        }

        // EA's tunables, read at the first lerp (the tuning XML is parsed before any Sim exists)
        static void MlReadTunables()
        {
            if (sMlTunRead) return;
            sMlLerp = (float)sMlLerpF.GetValue(null);
            sMlPbTime = (float)sMlPbTimeF.GetValue(null);
            sMlPbRanges = (float[])sMlPbRangesF.GetValue(null);
            sMlPbColors = (float[])sMlPbColorsF.GetValue(null);
            sMlTunRead = true;
        }

        // Pure: EA's FindPlumbbobColorIndex.
        internal static int MlBand(float[] ranges, int mood)
        {
            for (int i = 0; i < ranges.Length; i++) if ((float)mood <= ranges[i]) return i;
            return ranges.Length;
        }

        // Pure: EA's lerp of the five summed axes (0-4) toward the target, in place; returns the summed UI value.
        internal static float MlLerpAxes(int[] target, float[] ui, float step)
        {
            float dist = 0f, sum = 0f;
            for (int i = 0; i < 5; i++) dist += Math.Abs((float)target[i] - ui[i]);
            for (int j = 0; j < 5; j++)
            {
                if (dist > 0f)
                {
                    if (dist <= step) ui[j] = target[j];
                    else ui[j] += ((float)target[j] - ui[j]) / dist * step;
                }
                sum += ui[j];
            }
            return sum;
        }

        // Pure: does moodferalgate let the event out? Only after EA's ForceTransformation queued a transformation.
        internal static bool MlFeralSend(bool switchOn, bool transformed) { return !switchOn || transformed; }

        // A werewolf in human form: the only Sim EA's TransformationToWerewolf.Test can accept (it refuses non-werewolves and
        // the Werewolf buff). Pregnancy and swimming are left to EA's Test.
        static bool MlWolfCan(Sim a)
        {
            return a.OccultManager != null && a.OccultManager.HasOccultType(OccultTypes.Werewolf) && !a.BuffManager.HasElement(BuffNames.Werewolf);
        }

        // Did anything the HUD shows for the active Sim move since the last MoodChanged send? Updates the record.
        static bool MlSigChanged(Sim a, int mood, float[] ui, float dt)
        {
            bool ch = false;
            if (!ReferenceEquals(a, sSigSim)) { sSigSim = a; sSigN = -1; ch = true; }
            if (mood != sSigMood) { sSigMood = mood; ch = true; }
            for (int i = 0; i < 5; i++) if (ui[i] != sSigUi[i]) { sSigUi[i] = ui[i]; ch = true; }
            Dictionary<int, Motive>.ValueCollection all = a.Motives == null ? null : a.Motives.AllMotives as Dictionary<int, Motive>.ValueCollection;
            if (all == null) ch = true;
            else
            {
                int n = 0;
                foreach (Motive m in all)
                {
                    if (m == null) continue;
                    if (n == sSigVal.Length)
                    {
                        float[] v2 = new float[n * 2]; int[] a2 = new int[n * 2];
                        Array.Copy(sSigVal, v2, n); Array.Copy(sSigArrow, a2, n);
                        sSigVal = v2; sSigArrow = a2;
                    }
                    float v = m.UIValue;
                    int ar = (int)m.UIArrow;
                    if (n >= sSigN || sSigVal[n] != v || sSigArrow[n] != ar) { sSigVal[n] = v; sSigArrow[n] = ar; ch = true; }
                    n++;
                }
                if (n != sSigN) { sSigN = n; ch = true; }
            }
            sSigAcc += dt;
            if (sSigAcc >= kMlRefreshMinutes) ch = true;
            if (ch) sSigAcc = 0f;
            return ch;
        }

        // EA's UpdatePlumbbobColorTransition with the moodlerpgate / plumbbobfade gates.
        static void MlPlumbbob(Sim a, int before, int mood, float dt, bool gate, bool fade, int[] c)
        {
            int cur = MlBand(sMlPbRanges, before), tgt = MlBand(sMlPbRanges, mood);
            if (a.BuffManager.HasElement(BuffNames.Ensorcelled)) { sPbEns = true; return; } // EA: nothing while ensorcelled
            bool inWorld = PlumbBob.IsInWorld();
            float r = sMlPbColors[3 * tgt], g = sMlPbColors[3 * tgt + 1], b = sMlPbColors[3 * tgt + 2];
            bool key = !ReferenceEquals(a, sPbSim) || sPbEns || inWorld != sPbInWorld || tgt != sPbBand;
            sPbAcc += dt;
            bool refresh = sPbAcc >= kMlRefreshMinutes;
            if (!gate || key || refresh || mood != sPbMood) World.UpdateMoodState(0u, inWorld, r, g, b, mood);
            else c[kMlStateSkipped]++;
            if (cur != tgt)
            {
                PlumbBob.Vfx.SetEffectColorScale(r, g, b);
                PlumbBob.Singleton.SetColorTint(r, g, b, sMlPbTime);
                c[kMlFadeStarted]++;
            }
            else if (!fade || key)
            {
                if (!key) c[kMlFadeWould]++;
                PlumbBob.Vfx.SetEffectColorScale(r, g, b);
                PlumbBob.Singleton.SetColorTint(r, g, b, 0f);
            }
            else c[kMlFadeFixed]++;
            sPbSim = a; sPbEns = false; sPbInWorld = inWorld; sPbBand = tgt; sPbMood = mood;
            if (refresh) sPbAcc = 0f;
        }

        public class MlHook
        {
            public void LerpHook(float dt, bool shouldUpdateUI)
            {
                if (dt <= 0f) return; // EA's first line
                bool feral = SwOn(kSwMlFeral), gate = SwOn(kSwMlGate), fade = SwOn(kSwMlFade);
                MoodManager mm = (MoodManager)(object)this;
                int[] c = PatchCounters();
                if (!feral && !gate && !fade) { MlWatchOrig(this, mm, dt, shouldUpdateUI, c); return; }
                int[] target; float[] ui; Sim a;
                try
                {
                    MlReadTunables();
                    target = (int[])sMlTarget.GetValue(mm);
                    ui = (float[])sMlUi.GetValue(mm);
                    a = mm.Actor;
                    if (target == null || ui == null || a == null || a.SimDescription == null) throw new InvalidOperationException("no state");
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMlErrors]++; LerpOrig(dt, shouldUpdateUI); return; }
                // EA's lerp
                int before = mm.MoodValue;
                int mean = a.HasTrait(TraitNames.MeanSpirited) ? (int)TraitFunctions.MeanTraitMoodPenaltyForEnemies(a) : 0;
                target[4] += mean;
                float sum = MlLerpAxes(target, ui, sMlLerp * dt);
                int mood = a.SimDescription.TraitChipManager != null && !Responder.Instance.HudModel.IsRobotMoodEnabled(a.SimDescription.SimDescriptionId) ? 0 : (int)sum;
                if (mood > MoodManager.kMoodSuperBarEnd) mood = MoodManager.kMoodSuperBarEnd;
                if (mood < MoodManager.kMoodMinValue) mood = MoodManager.kMoodMinValue;
                mm.SetMoodValue(mood);
                target[4] -= mean;
                // MoodChanged (moodlerpgate)
                MoodManager.MoodChangedCallback mc = sMlMoodChanged.GetValue(mm) as MoodManager.MoodChangedCallback;
                if (shouldUpdateUI && mc != null)
                {
                    bool changed = MlSigChanged(a, mood, ui, dt);
                    if (!gate) { if (!changed) c[kMlGateWould]++; mc(); }
                    else if (changed) { c[kMlGateSent]++; mc(); }
                    else c[kMlGateFixed]++;
                }
                MoodManager.MoodChangedCallback rc = sMlRobotChanged.GetValue(mm) as MoodManager.MoodChangedCallback;
                if (rc != null) rc();
                // the feral check (moodferalgate)
                if ((float)mood < TraitTuning.LycanWerewolfFeralMoodMin && a.BuffManager != null && !a.BuffManager.HasElement(BuffNames.WhatJustHappened))
                {
                    if (!feral)
                    {
                        if (!MlWolfCan(a)) c[kMlFeralWould]++;
                        EventTracker.SendEvent(EventTypeId.kMoodTransformation, a);
                        OccultWerewolf.ForceTransformation(a);
                    }
                    else if (MlWolfCan(a) && OccultWerewolf.ForceTransformation(a))
                    {
                        if (MlFeralSend(true, true)) EventTracker.SendEvent(EventTypeId.kMoodTransformation, a);
                        c[kMlFeralTransformed]++;
                    }
                    else c[kMlFeralFixed]++;
                }
                if (PlumbBob.SelectedActor == a) MlPlumbbob(a, before, mood, dt, gate, fade, c);
            }
            public void LerpOrig(float dt, bool shouldUpdateUI) { } // receives MoodManager.UpdateMoodLerp's body
        }

        // All three switches off at runtime: EA's own method, with the counters only watching what it did.
        static void MlWatchOrig(MlHook h, MoodManager mm, float dt, bool shouldUpdateUI, int[] c)
        {
            Sim a = mm.Actor;
            int before = mm.MoodValue;
            h.LerpOrig(dt, shouldUpdateUI);
            try
            {
                if (a == null || a.BuffManager == null || !sMlTunRead && !MlTryReadTunables()) return;
                int mood = mm.MoodValue;
                float[] ui = (float[])sMlUi.GetValue(mm);
                if (shouldUpdateUI && ui != null && sMlMoodChanged.GetValue(mm) != null && !MlSigChanged(a, mood, ui, dt)) c[kMlGateWould]++;
                if ((float)mood < TraitTuning.LycanWerewolfFeralMoodMin && !a.BuffManager.HasElement(BuffNames.WhatJustHappened)
                    && (!a.OccultManager.HasOccultType(OccultTypes.Werewolf)
                        || !a.InteractionQueue.HasInteractionOfType(OccultWerewolf.TransformationToWerewolf.Singleton as InteractionDefinition)))
                    c[kMlFeralWould]++;
                if (PlumbBob.SelectedActor == a && !a.BuffManager.HasElement(BuffNames.Ensorcelled))
                {
                    int tgt = MlBand(sMlPbRanges, mood);
                    bool inWorld = PlumbBob.IsInWorld();
                    if (MlBand(sMlPbRanges, before) == tgt && ReferenceEquals(a, sPbSim) && !sPbEns && inWorld == sPbInWorld && tgt == sPbBand) c[kMlFadeWould]++;
                    sPbSim = a; sPbEns = false; sPbInWorld = inWorld; sPbBand = tgt; sPbMood = mood;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kMlErrors]++; }
        }

        static bool MlTryReadTunables()
        {
            try { MlReadTunables(); return true; } catch (Exception) { return false; }
        }

        // ---- checks (repros moodferalgate-force, moodlerpgate-force, plumbbobfade-force; docs/5201) ----
        static string MlCounts()
        {
            int[] c = PatchCounters();
            return "feral would 44810=" + c[kMlFeralWould] + ", feral fixed 44811=" + c[kMlFeralFixed] + ", feral transformed 44812=" + c[kMlFeralTransformed]
                + ", errors 44813=" + c[kMlErrors] + ", gate would 44814=" + c[kMlGateWould] + ", gate fixed 44815=" + c[kMlGateFixed]
                + ", gate sent 44816=" + c[kMlGateSent] + ", state skipped 44817=" + c[kMlStateSkipped] + ", fade would 44818=" + c[kMlFadeWould]
                + ", fade fixed 44819=" + c[kMlFadeFixed] + ", fades 44820=" + c[kMlFadeStarted];
        }

        static string MlSw(string name) { return "(switch " + (ShortcutOn(name) ? "on" : "off") + ")"; }

        static string MlResult(string name, int would, int fixedSlot)
        {
            int[] c = PatchCounters();
            string line = name + " result " + MlSw(name) + ": would " + would + "=" + c[would] + ", fixed " + fixedSlot + "=" + c[fixedSlot] + ", errors 44813=" + c[kMlErrors];
            DiagLine(line);
            return line;
        }

        static string MlRows()
        {
            float[] r = { -70f, -50f, -30f };
            int[] t = { 10, 0, 0, 0, 0 };
            float[] u = { 0f, 0f, 0f, 0f, 0f };
            float s1 = MlLerpAxes(t, u, 4f);   // 4 of 10 toward axis 0
            float s2 = MlLerpAxes(t, u, 100f); // snaps
            bool rows = MlBand(r, -71) == 0 && MlBand(r, -70) == 0 && MlBand(r, -50) == 1 && MlBand(r, -30) == 2 && MlBand(r, 0) == 3
                && Math.Abs(s1 - 4f) < 0.001f && s2 == 10f && u[0] == 10f && MlFeralSend(false, false) && !MlFeralSend(true, false) && MlFeralSend(true, true);
            return "rows=" + rows;
        }

        // moodferalgate: run | force | result. force: EA's UpdateMoodLerp on an NPC human (not a werewolf, not mean-spirited,
        // no trait chips, no WhatJustHappened) whose UI and target axes are set to a settled mood of -60 (below the -40 feral
        // line), one lerp of 1 sim minute; axes and mood restored after. Off: the event went out for a non-werewolf (would +1,
        // BROKEN). On: skipped (fixed +1, FIXED).
        public static object MoodFeralCheck(string what)
        {
            if (what == "result") return MlResult("moodferalgate", kMlFeralWould, kMlFeralFixed);
            string sw = MlSw("moodferalgate");
            if (what == "run") return "moodferalgate check " + sw + ": " + MlRows() + "; " + MlCounts();
            if (what != "force") return "moodferalgate <run|force|result>";
            if (sMlUi == null) return "moodferalgate force " + sw + ": hook not installed; verdict: NOBUG";
            Sim npc = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                    || s.MoodManager == null || s.BuffManager == null || s.OccultManager == null || s.SimDescription.TraitChipManager != null) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                if (s.OccultManager.HasOccultType(OccultTypes.Werewolf) || s.HasTrait(TraitNames.MeanSpirited) || s.BuffManager.HasElement(BuffNames.WhatJustHappened)) continue;
                npc = s;
                break;
            }
            if (npc == null) return "moodferalgate force " + sw + ": no NPC human to use; verdict: NOBUG";
            MoodManager mm = npc.MoodManager;
            int[] t = (int[])sMlTarget.GetValue(mm);
            float[] u = (float[])sMlUi.GetValue(mm);
            int[] t0 = (int[])t.Clone();
            float[] u0 = (float[])u.Clone();
            int m0 = mm.MoodValue;
            int[] c = PatchCounters();
            int w0 = c[kMlFeralWould], f0 = c[kMlFeralFixed], x0 = c[kMlFeralTransformed], e0 = c[kMlErrors];
            int mood;
            try
            {
                for (int i = 0; i < 5; i++) { t[i] = i == 0 ? -60 : 0; u[i] = t[i]; }
                mm.UpdateMoodLerp(1f, false);
                mood = mm.MoodValue;
            }
            finally
            {
                Array.Copy(t0, t, t.Length);
                Array.Copy(u0, u, u.Length);
                mm.SetMoodValue(m0);
            }
            int dw = c[kMlFeralWould] - w0, df = c[kMlFeralFixed] - f0, dx = c[kMlFeralTransformed] - x0, de = c[kMlErrors] - e0;
            bool on = ShortcutOn("moodferalgate");
            string v = de > 0 || mood != -60 ? "NOBUG" : !on && dw == 1 && df == 0 ? "BROKEN" : on && df == 1 && dw == 0 ? "FIXED" : "NOBUG";
            return "moodferalgate force " + sw + ": " + npc.FullName + ", mood " + mood + ", would +" + dw + ", fixed +" + df + ", transformed +" + dx
                + ", errors +" + de + "; verdict: " + v;
        }

        // Shared by the moodlerpgate and plumbbobfade forces: the active Sim's lerp, the way SimUpdate calls it (UI on). One
        // settle call (1000 sim minutes: the UI axes reach the target) then 5 calls of 0.001 sim minute in which nothing moves.
        static string MlActiveForce(string name, int would, int fixedSlot, string what)
        {
            string sw = MlSw(name);
            if (sMlUi == null) return name + " force " + sw + ": hook not installed; verdict: NOBUG";
            Sim a = PlumbBob.SelectedActor;
            if (a == null || a.MoodManager == null || a.BuffManager == null) return name + " force " + sw + ": no selected Sim; verdict: NOBUG";
            if (fixedSlot == kMlFadeFixed && a.BuffManager.HasElement(BuffNames.Ensorcelled)) return name + " force " + sw + ": selected Sim ensorcelled; verdict: NOBUG";
            MoodManager mm = a.MoodManager;
            mm.UpdateMoodLerp(1000f, true);
            int[] c = PatchCounters();
            int w0 = c[would], f0 = c[fixedSlot], e0 = c[kMlErrors];
            const int n = 5;
            for (int i = 0; i < n; i++) mm.UpdateMoodLerp(0.001f, true);
            int dw = c[would] - w0, df = c[fixedSlot] - f0, de = c[kMlErrors] - e0;
            bool on = ShortcutOn(name);
            string v = de > 0 ? "NOBUG" : !on && dw == n && df == 0 ? "BROKEN" : on && df == n && dw == 0 ? "FIXED" : "NOBUG";
            return name + " force " + sw + ": " + a.FullName + ", calls " + n + " (" + what + "), would +" + dw + ", fixed +" + df + ", errors +" + de + "; verdict: " + v;
        }

        // moodlerpgate: run | force | result. force: off = MoodChanged sent on every unchanged frame (would +5, BROKEN); on =
        // skipped (fixed +5, FIXED). Needs the HUD's MoodChanged subscriber, which every selected Sim has.
        public static object MoodLerpGateCheck(string what)
        {
            if (what == "result") return MlResult("moodlerpgate", kMlGateWould, kMlGateFixed);
            if (what == "run") return "moodlerpgate check " + MlSw("moodlerpgate") + ": " + MlRows() + "; " + MlCounts();
            if (what != "force") return "moodlerpgate <run|force|result>";
            return MlActiveForce("moodlerpgate", kMlGateWould, kMlGateFixed, "MoodChanged");
        }

        // plumbbobfade: run | force | result. force: off = the 0 s tint re-sent on every same-band frame (would +5, BROKEN);
        // on = not re-sent (fixed +5, FIXED).
        public static object PlumbbobFadeCheck(string what)
        {
            if (what == "result") return MlResult("plumbbobfade", kMlFadeWould, kMlFadeFixed);
            if (what == "run") return "plumbbobfade check " + MlSw("plumbbobfade") + ": " + MlRows() + "; " + MlCounts();
            if (what != "force") return "plumbbobfade <run|force|result>";
            return MlActiveForce("plumbbobfade", kMlFadeWould, kMlFadeFixed, "0 s tint");
        }
    }
}
