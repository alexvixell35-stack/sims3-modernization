using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Firefighters, ghost hunters and private investigators carry on with the next open task of the job (docs/9103). One switch per
    // career and one per kind of task, all ON by default, and a log, off by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors; for the log: tasks done after a click / without a click / errors.
    //
    //   carryonfire       [78105-78107] firefighters (all their kinds of task)
    //   carryonghost      [78108-78110] ghost hunters
    //   carryonpi         [78111-78113] private investigators
    //   carrychild        [78114-78116] carry the next trapped child or toddler out
    //   carrygnome        [78117-78119] grab the next angry gnome
    //   carrybanish       [78120-78122] banish the next ghost, also after a scan that revealed some
    //   carryspirit       [78123-78125] capture the spirits that a scan revealed
    //   carrysnoop        [78126-78128] look for clues at the next marked place
    //   carrydust         [78129-78131] dust the next marked object, also the one EA marks when the way was blocked
    //   carryreport       [78132-78134] write the next stakeout report
    //   carryonlog        [78135-78137] one line per finished job action: by click, by itself or carried on, and the minutes idle
    //
    // One rule for all: the next action is added only when the queue has just become empty, with EA's own action, at the priority of
    // free will and without the mark of a player's order (UserDirected). So every order of the player, every need EA acts on and the end
    // of a job go first, and docs/9000 (emergencyorders) does not keep it after a call. It stops when the player orders anything else,
    // cancels his own order, or cancels two carried actions; it waits while a need is low, and does nothing with free will off. A target
    // that did not work out is left until something else has worked, but not one that the Sim was only called away from.
    public static partial class Fixes
    {
        const int kAcoFire = 78105, kAcoGhosts = 78108, kAcoEye = 78111, kAcoChild = 78114, kAcoGnome = 78117, kAcoBanish = 78120, kAcoSpirit = 78123, kAcoSnoop = 78126, kAcoDust = 78129, kAcoReport = 78132, kAcoLog = 78135;
        const BindingFlags kAcoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). AcoDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool AcoTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void AcoDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool AcoHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // kinds of action
        const int kAcoNone = 0, kAcoWork = 1, kAcoKChild = 2, kAcoKGnome = 3, kAcoKBanish = 4, kAcoKSpirit = 5, kAcoKSnoop = 6, kAcoKDust = 7, kAcoKReport = 8;
        static readonly string[] sAcoSwitch = { null, null, "carrychild", "carrygnome", "carrybanish", "carryspirit", "carrysnoop", "carrydust", "carryreport" };
        static readonly int[] sAcoWould = { 0, 0, kAcoChild, kAcoGnome, kAcoBanish, kAcoSpirit, kAcoSnoop, kAcoDust, kAcoReport };
        static readonly string[] sAcoKinds = { "FirefighterEmergencySituation+CarryOut|2", "MagicGnomeBase+GrabAngryGnome|3", "GhostHunter+BanishWithGhostGun|4", "GhostHunter+ScanForGhosts|4", "GhostHunter+ScanForSpirits|5", "Spirit+MapTagScan|5",
            "Spirit+CaptureSpirit|5", "PrivateEyeInteractions+SnoopForClues|6", "PrivateEyeInteractions+DustForPrints|7", "Computer+WriteStakeoutReport|8",
            // other work of the three careers: it neither starts nor stops anything
            "FirefighterEmergencySituation+|1", "ActiveFireFighter+|1", ".RespondToEmegency|1", ".GetInCar|1", "GoToOccupationJobLocation|1", "Fire+Extinguish|1", "Windows+ExtinguishWindow|1", "+BreakDownDoor|1", "FireRubblePile+|1", "Stove+FixGasLeak|1",
            "PickUpChild|1", "PutDownChild|1", "GhostHunter+|1", "PrivateEyeInteractions+|1" };

        static FieldInfo AcoF(Type t, string f) { return t == null ? null : t.GetField(f, kAcoAll); }
        static Type AcoN(Type t, string n) { return t.GetNestedType(n, kAcoAll); }
        static readonly Type sAcoReportDef = AcoN(typeof(Computer.WriteStakeoutReport), "Definition");
        static readonly FieldInfo sAcoSituation = AcoF(typeof(FireFightingJob), "mSituation"), sAcoSpec = AcoF(typeof(Job), "Specification"), sAcoGhosts = AcoF(typeof(GhostHunter.GhostHunterJob), "mSims"), sAcoRadius = AcoF(typeof(GhostHunter.ScanForSpirits), "kScanRadius"),
            sAcoCarryOut = AcoF(AcoN(typeof(FirefighterEmergencySituation), "CarryOutSim"), "Singleton"), sAcoGrab = AcoF(AcoN(typeof(MagicGnomeBase), "GrabAngryGnome"), "Singleton"), sAcoGun = AcoF(AcoN(typeof(GhostHunter), "BanishWithGhostGun"), "Singleton"),
            sAcoCapture = AcoF(AcoN(typeof(Spirit), "CaptureSpirit"), "Singleton"), sAcoScrap = AcoF(sAcoReportDef, "Scrap"), sAcoGoesOn = AcoF(sAcoReportDef, "IsContinuing");
        static readonly ConstructorInfo sAcoReportNew = sAcoReportDef == null ? null : sAcoReportDef.GetConstructor(new Type[] { typeof(string), typeof(bool), typeof(bool) });
        static readonly MethodInfo sAcoText = typeof(Computer).GetMethod("LocalizeString", kAcoAll, null, new Type[] { typeof(string), typeof(object[]) }, null);

        public static Sim sAcoTest;  // forced repro: this NPC counts as a Sim of the player
        public static string sAcoLast = "";  // the last line of the log

        // What the player last asked this Sim to do, for the job he works at.
        public sealed class AcoState
        {
            public Sim S;
            public object Job;
            public bool On, Waiting;
            public int Kind, Cancels, Tries, Clicked, Own, Carried;
            public InteractionInstance Mine;
            public IGameObject Last;
            public Lot At;
            public readonly List<IGameObject> Failed = new List<IGameObject>();
            public IGameObject Left;  // what he was called away from last, and how often in a row
            public int Times;
            public float Idle, Since = -1f;
        }

        static readonly Dictionary<ulong, AcoState> sAcoStates = new Dictionary<ulong, AcoState>();
        static readonly Dictionary<Type, int> sAcoTypes = new Dictionary<Type, int>();

        static void ApplyCareerCarryOn()
        {
            bool any = ShortcutOn("carryonlog");
            for (int i = 2; i < sAcoSwitch.Length; i++) any |= ShortcutOn(sAcoSwitch[i]);
            if (any && AcoHave("carryonfire", sAcoSituation, "FireFightingJob.mSituation") && AcoHave("carryonfire", sAcoSpec, "Job.Specification") && AcoHave("carryonfire", sAcoCarryOut, "CarryOutSim.Singleton") && AcoHave("carryonfire", sAcoGrab, "GrabAngryGnome.Singleton")
                && AcoHave("carryonghost", sAcoGhosts, "GhostHunterJob.mSims") && AcoHave("carryonghost", sAcoRadius, "ScanForSpirits.kScanRadius") && AcoHave("carryonghost", sAcoGun, "BanishWithGhostGun.Singleton") && AcoHave("carryonghost", sAcoCapture, "CaptureSpirit.Singleton")
                && AcoHave("carryonpi", sAcoReportNew, "WriteStakeoutReport.Definition") && AcoHave("carryonpi", sAcoScrap, "Definition.Scrap") && AcoHave("carryonpi", sAcoGoesOn, "Definition.IsContinuing") && AcoHave("carryonpi", sAcoText, "Computer.LocalizeString"))
            {
                ApplyPlayerClick();
                Patch(typeof(InteractionQueue), "InsertInteraction", new Type[] { typeof(InteractionInstance), typeof(int) }, typeof(AcoQueueHook), "InsertHook", "InsertOrig");  // for carryonfire
                Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(AcoQueueHook), "EndHook", "EndOrig");  // for carryonfire
                World.OnWorldQuitEventHandler += delegate { sAcoStates.Clear(); };
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does an order of the player start (1), stop (-1) or not change (0) the carrying on? kind: what the ordered action is.
        internal static int AcoOrder(int kind) { return kind == kAcoNone ? -1 : 1; }

        // Go on after this action has ended?
        internal static bool AcoGoesOn(bool on, bool queueEmpty, int cancels) { return on && queueEmpty && cancels < 2; }

        // Why did it end? These say nothing about the target: something more important, a need or a mood, EA's own cancel (lightning, a call).
        // Not CanceledByScript: a partner who ends his half first (a ghost) leaves that one.
        const ExitReason kAcoCalled = ExitReason.HigherPriorityNext | ExitReason.PriorityOverride | ExitReason.InterruptionRequested | ExitReason.MoodFailure | ExitReason.BuffFailureState | ExitReason.SuspensionRequested | ExitReason.UserCanceled | ExitReason.CancelledByPosture;
        const int kAcoTimes = 3;  // our own number: so often in a row he goes back to the same target

        // Strike the target off until something else has worked? clicked: the player ended it. A broken off walk leaves RouteFailed as well,
        // so being called away counts first.
        internal static bool AcoStrike(ExitReason why, bool clicked, int timesCalled) { return clicked || (why & kAcoCalled) == 0 || timesCalled > kAcoTimes; }

        // ---- the queue -------------------------------------------------------------------------------------------------------

        static bool AcoPlayed(Sim s) { return s != null && !s.HasBeenDestroyed && (s.Occupation is ActiveFireFighter || s.Occupation is GhostHunter || s.Occupation is PrivateEye) && (s.IsSelectable || s == sAcoTest); }

        static int AcoKind(object interaction)
        {
            Type t = interaction.GetType();
            int k;
            if (sAcoTypes.TryGetValue(t, out k)) return k;
            string name = t.FullName;
            foreach (string s in sAcoKinds) { int bar = s.IndexOf('|'); if (name.IndexOf(s.Substring(0, bar), StringComparison.Ordinal) >= 0) { k = s[bar + 1] - '0'; break; } }
            sAcoTypes[t] = k;
            return k;
        }

        static AcoState AcoFor(Sim s)
        {
            AcoState st;
            if (!sAcoStates.TryGetValue(s.SimDescription.SimDescriptionId, out st) || st.S != s) { st = new AcoState(); st.S = s; sAcoStates[s.SimDescription.SimDescriptionId] = st; }
            object job = s.Occupation.CurrentJob;
            // EA wants firefighters to work on their own at an emergency (the need it gives them there), so no order is needed to begin
            if (job != null && job != st.Job) { st.Job = job; st.Cancels = 0; AcoForget(st); st.On = st.On || s.Occupation is ActiveFireFighter; }
            return st;
        }

        static void AcoForget(AcoState st) { st.Failed.Clear(); st.Left = null; st.Times = 0; }

        static float AcoNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        static void AcoAdded(InteractionInstance i)
        {
            Sim s = i == null ? null : i.InstanceActor;
            if (!AcoPlayed(s)) return;
            AcoState st = AcoFor(s);
            if (st.Since >= 0f) { st.Idle += AcoNow() - st.Since; st.Since = -1f; }
            InteractionInstanceParameters p = i.GetInteractionParameters();
            if (i == st.Mine || !p.UserDirected || p.Continuation) return;
            int kind = AcoKind(i);
            if (kind == kAcoKReport && (bool)sAcoScrap.GetValue(i.InteractionDefinition)) kind = kAcoNone;  // never an answer to "throw it away?"
            st.On = AcoOrder(kind) > 0;
            st.Kind = kind > kAcoWork ? kind : 0;
            st.Cancels = 0;
            AcoForget(st);
        }

        static void AcoEnded(InteractionInstance i, bool ok, InteractionQueue q, ExitReason why)
        {
            Sim s = i.InstanceActor;
            if (!AcoPlayed(s) || s.InteractionQueue != q) return;
            AcoState st = AcoFor(s);
            bool mine = i == st.Mine, order = i.GetInteractionParameters().UserDirected, cancelled = PlcByPlayer(i);  // not by the exit reason: EA's own CancelAllInteractions leaves UserCanceled too (PlayerClick.cs)
            int kind = AcoKind(i);
            if (q.IsInteractionQueueEmpty()) st.Since = AcoNow();
            if (kind > 0 && ok) AcoReportLine(st, i, mine, order);
            if (mine) st.Mine = null;
            if (kind > 0)
            {
                st.Last = i.Target;
                st.At = s.LotCurrent;
                if (ok) AcoForget(st);
                else if (i.Target != null)
                {
                    st.Times = st.Left == i.Target ? st.Times + 1 : 1;
                    st.Left = i.Target;
                    if (AcoStrike(why, cancelled, st.Times) && !st.Failed.Contains(i.Target)) st.Failed.Add(i.Target);  // not again before something else worked
                }
            }
            if (cancelled) { if (mine) st.Cancels++; else if (order) st.On = false; }
            st.Tries = 0;
            if (!i.ShouldReenque && AcoGoesOn(st.On, q.IsInteractionQueueEmpty(), st.Cancels)) AcoNext(st, true);
        }

        public class AcoQueueHook
        {
            public bool InsertHook(InteractionInstance entry, int index)
            {
                bool r = InsertOrig(entry, index);
                if (r)
                    try { AcoAdded(entry); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kAcoFire + 2]++; }
                return r;
            }
            public bool InsertOrig(InteractionInstance entry, int index) { return false; }

            public void EndHook(bool succeeded)
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                InteractionInstance i = q.GetHeadInteraction();
                ExitReason why = i == null ? ExitReason.None : (i.InstanceActor == null ? ExitReason.None : i.InstanceActor.ExitReason) | (i.Cancelled ? i.CancelledReason : ExitReason.None);  // EA clears it at the start of the next action
                EndOrig(succeeded);
                if (i == null) return;
                try { AcoEnded(i, succeeded, q, why); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAcoFire + 2]++; }
            }
            public void EndOrig(bool succeeded) { }
        }

        // ---- the next task ---------------------------------------------------------------------------------------------------

        // EA's own low-need moods, also those of an occult or a robot (UrgentNeeds.cs), and EA's own switch for free will.
        static bool AcoFit(Sim s) { return s.SimDescription != null && !UrgentNeed(s) && !s.IsSleeping && AutonomyRestrictions.IsLocalAutonomyEnabled(s); }

        // wait: the next one is there but not ready yet (a ghost is still angry with the hunter, a gnome is moving).
        static void AcoNext(AcoState st, bool now)
        {
            Sim s = st.S;
            if (!s.InteractionQueue.IsInteractionQueueEmpty() || !AcoFit(s)) return;
            bool wait = false;
            int kind = st.Kind;
            string career;
            int first;
            InteractionInstance next = null;
            if (s.Occupation is ActiveFireFighter)
            {
                career = "carryonfire"; first = kAcoFire;
                FireFightingJob job = s.Occupation.CurrentJob as FireFightingJob;
                if (job == null || !job.HasBeenSetup || ((JobCreationSpec)sAcoSpec.GetValue(job)).mLot != s.LotCurrent) return;
                if (kind == kAcoKGnome) next = AcoGnome(st, now, ref wait);
                else { kind = kAcoKChild; next = AcoVictim(st, job); }
            }
            else if (s.Occupation is GhostHunter)
            {
                career = "carryonghost"; first = kAcoGhosts;
                if (st.At != s.LotCurrent) return;
                if (kind == kAcoKBanish) next = AcoGhost(st, ref wait);
                else if (kind == kAcoKSpirit) next = AcoSpirit(st);
            }
            else
            {
                career = "carryonpi"; first = kAcoEye;
                if (kind == kAcoKSnoop) next = AcoPlace(st);
                else if (st.At != s.LotCurrent) return;
                else if (kind == kAcoKDust) next = AcoPrint(st);
                else if (kind == kAcoKReport) next = AcoReport(st);
            }
            if (next != null)
            {
                if (!ShortcutOn(career)) { PatchCounters()[first]++; return; }
                if (!AcoTry(sAcoSwitch[kind], sAcoWould[kind])) return;
                st.Mine = next;
                bool added = s.InteractionQueue.Add(next);
                if (!added) { st.Mine = null; if (next.Target != null) st.Failed.Add(next.Target); }
                else { PatchCounters()[first + 1]++; PatchCounters()[sAcoWould[kind] + 1]++; }
                return;
            }
            if (!wait || st.Waiting || st.Tries >= 10) return;
            st.Waiting = true;
            st.Tries++;
            AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate
            {
                try { st.Waiting = false; if (AcoPlayed(st.S) && AcoGoesOn(st.On, st.S.InteractionQueue.IsInteractionQueueEmpty(), st.Cancels)) AcoNext(st, false); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAcoFire + 2]++; }
            }, "Ts3Fixes.carryon", AlarmType.NeverPersisted, null);  // not the Sim's own: a reset in the street would drop it and Waiting would stay set
        }

        static InteractionInstance AcoMake(object definition, IGameObject target, Sim s)
        {
            return ((InteractionDefinition)definition).CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), false, true);  // no UserDirected mark: this is not an order
        }

        // The nearest of these that did not fail and that no other carried action is about.
        static IGameObject AcoNearest(AcoState st, IEnumerable list, Predicate<IGameObject> ok)
        {
            IGameObject best = null;
            float far = float.MaxValue;
            foreach (object x in list)
            {
                IGameObject o = x as IGameObject;
                if (o == null || o.HasBeenDestroyed || st.Failed.Contains(o) || !ok(o)) continue;
                bool taken = false;
                foreach (AcoState other in sAcoStates.Values) taken |= other != st && other.Mine != null && other.Mine.Target == o;
                float d = (o.Position - st.S.Position).LengthSqr();
                if (!taken && d < far) { far = d; best = o; }
            }
            return best;
        }

        // Teens and adults are left to EA's free will, which sends firefighters to them; its data forgets the ones who must be carried.
        static InteractionInstance AcoVictim(AcoState st, FireFightingJob job)
        {
            FirefighterEmergencySituation f = sAcoSituation.GetValue(job) as FirefighterEmergencySituation;
            if (f == null || f.Victims == null) return null;
            List<IGameObject> left = new List<IGameObject>();
            foreach (KeyValuePair<SimDescription, FirefighterEmergencySituation.VictimState> v in f.Victims)
                if (v.Value == FirefighterEmergencySituation.VictimState.TrappedInRoom && v.Key.ChildOrBelow && !v.Key.IsDead && v.Key.CreatedSim != null) left.Add(v.Key.CreatedSim);
            Sim c = AcoNearest(st, left, delegate(IGameObject o) { Sim x = (Sim)o; return x.InWorld && x.Parent == null && x.LotCurrent == st.S.LotCurrent && !x.IsDying(); }) as Sim;
            return c == null ? null : AcoMake(c.SimDescription.Child ? (object)FirefighterEmergencySituation.CarryOutChild.Singleton : sAcoCarryOut.GetValue(null), c, st.S);
        }

        static InteractionInstance AcoGnome(AcoState st, bool now, ref bool wait)
        {
            if (!st.S.Occupation.CurrentJob.PendingTasks.Contains(TaskId.AngryGnomes)) return null;
            IGameObject last = st.Last;
            bool moving = false;
            // a gnome that was missed vanishes and comes back somewhere else
            IGameObject g = AcoNearest(st, st.S.LotCurrent.GetObjects<MagicGnomeBase>(), delegate(IGameObject o)
            {
                MagicGnomeBase m = (MagicGnomeBase)o;
                if (!m.IsAngry || !m.DestroyOnGrab || !m.InWorld || m.InUse) return false;
                if (now && o == last) { moving = true; return false; }
                return true;
            });
            wait = g == null && moving;
            return g == null ? null : AcoMake(sAcoGrab.GetValue(null), g, st.S);
        }

        static bool AcoBusyWith(Sim ghost, Sim s)
        {
            foreach (InteractionInstance i in ghost.InteractionQueue.InteractionList) if (i.Target == s) return true;
            return false;
        }

        static InteractionInstance AcoGhost(AcoState st, ref bool wait)
        {
            GhostHunter.GhostHunterJob job = st.S.Occupation.FindJobForLot(st.S.LotCurrent, false) as GhostHunter.GhostHunterJob;
            List<Sim> ghosts = job == null || !job.HasBeenSetup || job.IsShutDown ? null : (List<Sim>)sAcoGhosts.GetValue(job);
            if (ghosts == null) return null;
            Sim s = st.S;
            foreach (Sim g in ghosts) if (g != null && !g.HasBeenDestroyed && AcoBusyWith(g, s)) { wait = true; return null; }  // it insults or slaps him first
            Sim next = AcoNearest(st, ghosts, delegate(IGameObject o) { return o.InWorld && o.LotCurrent == s.LotCurrent; }) as Sim;
            return next == null ? null : AcoMake(sAcoGun.GetValue(null), next, s);
        }

        static InteractionInstance AcoSpirit(AcoState st)
        {
            Lot lot = st.S.LotCurrent;
            if (!GhostHunter.IsInteractionAvailable(st.S, lot)) return null;
            float radius = (float)sAcoRadius.GetValue(null);  // what one scan reveals
            IGameObject o = AcoNearest(st, Sims3.Gameplay.Queries.GetObjects<Spirit>(st.S.Position, radius), delegate(IGameObject x) { return x.InWorld && x.LotCurrent == lot && !x.InUse && x.GetHiddenFlags() == HiddenFlags.Nothing; });
            return o == null ? null : AcoMake(sAcoCapture.GetValue(null), o, st.S);
        }

        static InteractionInstance AcoPlace(AcoState st)
        {
            Sim s = st.S;
            List<IGameObject> places = new List<IGameObject>();
            foreach (Opportunity o in s.OpportunityManager.List)
                foreach (object l in o.GetEventAndCompletionListeners())
                {
                    OpportunityInteractionCompleteListener c = l as OpportunityInteractionCompleteListener;
                    if (c != null && c.InteractionOfType(PrivateEyeInteractions.SnoopForClues.Singleton) && c.CurrentTargets != null) places.AddRange(c.CurrentTargets);
                }
            // the place just searched is taken off the list by EA, unless the clue was there; then the step is done
            Lot next = AcoNearest(st, places, delegate(IGameObject o) { return o is Lot && s.OpportunityManager.TestStillValid(s, o, PrivateEyeInteractions.SnoopForClues.Singleton); }) as Lot;
            return next == null ? null : AcoMake(PrivateEyeInteractions.SnoopForClues.Singleton, next, s);
        }

        static InteractionInstance AcoPrint(AcoState st)
        {
            Sim s = st.S;
            IGameObject o = AcoNearest(st, s.LotCurrent.GetObjects<ICanBeDusted>(), delegate(IGameObject x) { return x.InWorld && s.OpportunityManager.TestStillValid(s, x, PrivateEyeInteractions.DustForPrints.Singleton); });
            return o == null ? null : AcoMake(PrivateEyeInteractions.DustForPrints.Singleton, o, s);
        }

        static InteractionInstance AcoReport(AcoState st)
        {
            PrivateEye p = (PrivateEye)st.S.Occupation;
            Computer c = st.Last as Computer;
            if (p.ReportsToWrite <= 0 || c == null || c.HasBeenDestroyed || c.InUse || st.Failed.Contains(c)) return null;
            bool goes = p.ReportProgress > 0f;
            string text = (string)sAcoText.Invoke(null, new object[] { goes ? "ContinueStakeoutReport" : "StakeoutReport", new object[0] });
            return AcoMake(sAcoReportNew.Invoke(new object[] { text, goes, false }), c, st.S);
        }

        // ---- carryonlog ------------------------------------------------------------------------------------------------------

        static void AcoReportLine(AcoState st, InteractionInstance i, bool mine, bool order)
        {
            if (mine) st.Carried++; else if (order) st.Clicked++; else st.Own++;
            if (!ShortcutOn("carryonlog")) return;
            PatchCounters()[order && !mine ? kAcoLog : kAcoLog + 1]++;
            string name = i.GetType().FullName;
            sAcoLast = "carryon " + st.S.Occupation.Guid + " " + name.Substring(name.LastIndexOf('.') + 1) + " (" + (mine ? "carried on" : order ? "click" : "by itself") + "): clicked " + st.Clicked + ", by itself " + st.Own + ", carried on " + st.Carried
                + ", idle minutes " + (int)st.Idle;
            DiagLine(sAcoLast);
        }

        // For the agent: the counts of this Sim since the last reset; reset starts again.
        public static string AcoStats(Sim s, bool reset)
        {
            AcoState st;
            if (s == null || s.SimDescription == null || !sAcoStates.TryGetValue(s.SimDescription.SimDescriptionId, out st)) return "clicked 0, by itself 0, carried on 0, idle minutes 0";
            float idle = st.Idle + (st.Since >= 0f ? AcoNow() - st.Since : 0f);
            string r = "clicked " + st.Clicked + ", by itself " + st.Own + ", carried on " + st.Carried + ", idle minutes " + (int)idle;
            if (reset) sAcoStates.Remove(s.SimDescription.SimDescriptionId);
            return r;
        }
    }
}
