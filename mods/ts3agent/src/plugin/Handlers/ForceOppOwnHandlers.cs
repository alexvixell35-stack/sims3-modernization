using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12294 (one agent step per switch; ops setup|trigger|read|undo, for the save test also afterload, and point for
    // oppworkmoved; read prints "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // oppturninown: the active Sim accepts one opportunity at a building and refuses a second one there. His entries for the first are counted.
    // oppworkmoved: a Sim accepts an opportunity that waits for "went to work" while the career points at another building, then really goes to work.
    // oppgiverback: the target and giver of an opportunity is a made NPC whose Sim object was destroyed and made anew before it is accepted.
    public static partial class Handlers
    {
        static void RegisterForceOppOwn()
        {
            Dispatcher.Register("oppturninown_force", delegate (Args a) { return FoppoRun(a, 0); });
            Dispatcher.Register("oppworkmoved_force", delegate (Args a) { return FoppoRun(a, 1); });
            Dispatcher.Register("oppgiverback_force", delegate (Args a) { return FoppoRun(a, 2); });
        }

        static readonly string[] kFoppoSwitch = { "oppturninown", "oppworkmoved", "oppgiverback" };
        static readonly int[] kFoppoWould = { 116353, 116358, 116361 }, kFoppoErr = { 116355, 116360, 116364 };
        const BindingFlags kFoppoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool FoppoTargetsFn(Opportunity o);
        delegate void FoppoAcceptFn(Opportunity o, OpportunityManager.OpportunityPropagateInfo source, OpportunityManager.OpportunityPropagateInfo target);
        // Kept per part and by id, so the second arm takes the same Sim, and the loaded world can be asked.
        static readonly ulong[] sFoppoSim = new ulong[3];
        static readonly OpportunityNames[] sFoppoName = new OpportunityNames[3];  // the accepted one
        static OpportunityNames sFoppoRefused;
        static readonly bool[] sFoppoSet = new bool[3];
        static int[] sFoppoBase;
        static bool sFoppoBad;
        static string sFoppoLine;
        static SimDescription sFoppoGiver;
        static Sim sFoppoOld;  // the giver's body before he is made anew
        static Vector3 sFoppoOldAt;
        static int sFoppoHeard;  // how often the opportunity heard "went to work"
        static InteractionInstance sFoppoWork;

        static object FoppoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFoppoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFoppoSet[part]; FoppoUndo(part); return r; }
            if (op == "afterload" && part < 2) { r["line"] = FoppoLoaded(part); return r; }
            if (op == "setup") { FoppoUndo(part); sFoppoSet[part] = true; FoppoSetup(part); return r; }
            if (!sFoppoSet[part]) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116364) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            bool on = ModOn(sw) == true;
            if (op == "point" && part == 1) { r["line"] = FoppoPoint(); return r; }
            if (op == "away" && part == 2) { FoppoGiverAway(); return r; }
            if (op == "trigger")
            {
                sFoppoBase = (int[])c.Clone(); sFoppoLine = null; sFoppoBad = false;
                if (part == 0) FoppoRefuse(on); else if (part == 1) FoppoGoToWork(); else FoppoGiverAnew();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|" + (part == 2 ? "away|" : "") + "trigger|read|undo");
            if (sFoppoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 1 && sFoppoLine == null) FoppoAtWork();
            if (sFoppoLine == null) throw new McpException(sw + "_force: nothing to read yet");
            int w = kFoppoWould[part], would = c[w] - sFoppoBase[w], err = c[kFoppoErr[part]] - sFoppoBase[kFoppoErr[part]];
            int fixd = c[w + 1] - sFoppoBase[w + 1];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFoppoBad ? "BROKEN" : fixd > 0 && would == 0 && !sFoppoBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + sFoppoLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- shared -------------------------------------------------------------------------------------------------------------

        static Sim FoppoWho(ulong id)
        {
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.SimDescriptionId == id) return s;
            return null;
        }

        static MethodInfo FoppoFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t == null ? null : t.GetMethod(name, kFoppoAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older package?)");
        }

        // Plain ones only: no object of their own, no chain, never done by this Sim, and he holds nothing of that kind now.
        static bool FoppoPlain(Sim s, Opportunity o)
        {
            return o != null && o.SharedData != null && o.SetupObjectType == OpportunityObjectTypes.Undefined && string.IsNullOrEmpty(o.SetupObjectTreasureSpawner)
                && !o.IsAdventure && !o.IsLocationBased && !o.IsChainedOpportunity && o.SharedData.mParentOpportunity == OpportunityNames.Undefined
                && !s.OpportunityManager.HasOpportunity(o.OpportunityCategory) && !s.OpportunityManager.HasCompletedOpportunity(o.Guid);
        }

        static List<Opportunity> FoppoStatics()
        {
            List<Opportunity> all = new List<Opportunity>();
            System.Collections.IDictionary d = (System.Collections.IDictionary)typeof(GenericManager<OpportunityNames, Opportunity, Opportunity>).GetField("sDictionary", kFoppoAll).GetValue(null);
            foreach (object o in d.Values) if (o is Opportunity) all.Add((Opportunity)o);
            return all;
        }

        // A copy with EA's own choice of the target (false in `found`: none in this town).
        static Opportunity FoppoCopy(Sim s, Opportunity of, out bool found)
        {
            Opportunity o = of.Clone();
            o.Actor = s;
            FoppoTargetsFn f = (FoppoTargetsFn)Delegate.CreateDelegate(typeof(FoppoTargetsFn), s.OpportunityManager, typeof(OpportunityManager).GetMethod("SetupTargets", kFoppoAll)); // bind-ok
            found = f(o) && o.TargetObject != null;
            return o;
        }

        static void FoppoAccept(Sim s, Opportunity o)
        {
            MethodInfo m = typeof(OpportunityManager).GetMethod("AcceptOpportunity", kFoppoAll, null, new Type[] { typeof(Opportunity), typeof(OpportunityManager.OpportunityPropagateInfo), typeof(OpportunityManager.OpportunityPropagateInfo) }, null);
            ((FoppoAcceptFn)Delegate.CreateDelegate(typeof(FoppoAcceptFn), s.OpportunityManager, m))(o, null, null); // bind-ok
            if (!object.ReferenceEquals(s.OpportunityManager.GetActiveOpportunity(o.OpportunityCategory), o)) throw new McpException("setup: the opportunity " + o.Guid + " was not accepted");
        }

        static void FoppoSetup(int part)
        {
            sFoppoBase = null; sFoppoLine = null;
            if (part == 1)
            {
                // hour by hour to a time when somebody's shift is on with at least 3 hours left, at most a week
                for (int h = 0; FoppoWorker(true) == null; h++)
                {
                    if (h >= 168) throw new McpException("setup: nobody in town with a job at a building and a shift to go to" + FoppoWhyNone());
                    SimClock.AddOneHour();
                }
                return;
            }
            Sim me = Util.ActiveSim();
            if (me == null || !me.IsHuman || !me.SimDescription.YoungAdultOrAbove || me.OpportunityManager == null) throw new McpException("setup: the active Sim is not a young adult or older");
            if (sFoppoSim[part] != 0 && sFoppoSim[part] != me.SimDescription.SimDescriptionId) throw new McpException("setup: another Sim is active than in the first arm");
            sFoppoSim[part] = me.SimDescription.SimDescriptionId;
            if (part == 2) FoppoMakeGiver(me);
        }

        static void FoppoUndo(int part)
        {
            Sim s = FoppoWho(sFoppoSim[part]);
            if (sFoppoSet[part] && s != null && s.OpportunityManager != null && sFoppoName[part] != OpportunityNames.Undefined && s.OpportunityManager.HasOpportunity(sFoppoName[part]))
                s.OpportunityManager.CancelOpportunity(sFoppoName[part], false);
            if (part == 1 && sFoppoWork != null)
            {
                if (s != null) s.InteractionQueue.CancelAllInteractions();
                sFoppoWork = null;
            }
            if (part == 2 && sFoppoGiver != null)
            {
                if (SpawnedSims().Remove(sFoppoGiver.SimDescriptionId))
                {
                    if (sFoppoGiver.Household != null) sFoppoGiver.Household.Remove(sFoppoGiver);
                    sFoppoGiver.Dispose(true, false, true);
                }
                sFoppoGiver = null; sFoppoOld = null;
            }
            sFoppoSet[part] = false; sFoppoBase = null; sFoppoLine = null;
        }

        // ---- oppturninown ---------------------------------------------------------------------------------------------------------

        static int FoppoEntries(RabbitHole at, Opportunity o)
        {
            int n = 0;
            foreach (InteractionObjectPair p in at.Interactions)
            {
                RabbitHole.TurnInAtRabbitHole.Definition d = p.InteractionDefinition as RabbitHole.TurnInAtRabbitHole.Definition;
                if (d != null && object.ReferenceEquals(d.Opportunity, o)) n++;
            }
            return n;
        }

        // Two opportunities of different kinds with a hand-in entry at the same building, both by EA's own choice of the building.
        static void FoppoPair(Sim me, out Opportunity a, out Opportunity b)
        {
            List<Opportunity> all = new List<Opportunity>();
            foreach (Opportunity o in FoppoStatics())
                if (FoppoPlain(me, o) && o.SharedData.mTargetType == OpportunityTargetTypes.RabbitHole && !string.IsNullOrEmpty(o.SharedData.mTargetInteractionName)) all.Add(o);
            bool again = sFoppoName[0] != OpportunityNames.Undefined;
            foreach (Opportunity x in all)
            {
                if (again && x.Guid != sFoppoName[0]) continue;
                bool found;
                a = FoppoCopy(me, x, out found);
                if (!found) continue;
                foreach (Opportunity y in all)
                {
                    if (y.OpportunityCategory == x.OpportunityCategory || y.SharedData.mTargetData != x.SharedData.mTargetData || (again && y.Guid != sFoppoRefused)) continue;
                    b = FoppoCopy(me, y, out found);
                    if (!found) continue;
                    b.TargetObject = a.TargetObject;  // a town with two such buildings: the same one for both
                    sFoppoName[0] = x.Guid; sFoppoRefused = y.Guid;
                    return;
                }
            }
            throw new McpException("setup: no two opportunities with an entry at one building of this town");
        }

        static void FoppoRefuse(bool on)
        {
            Sim me = FoppoWho(sFoppoSim[0]);
            if (me == null) throw new McpException("setup: the test Sim is gone");
            Opportunity a, b;
            FoppoPair(me, out a, out b);
            FoppoAccept(me, a);
            RabbitHole at = (RabbitHole)a.TargetObject;
            int before = FoppoEntries(at, a);
            if (before != 1) throw new McpException("control: " + before + " entries after accepting, not 1");
            b.Cleanup(false);  // what a "No" to the offer does
            int after = FoppoEntries(at, a);
            string pass = "";
            if (on)
            {
                // the pass after a load: the entry is taken off by hand, as after a load without it, then the pass runs twice
                foreach (InteractionObjectPair p in new List<InteractionObjectPair>(at.Interactions))
                {
                    RabbitHole.TurnInAtRabbitHole.Definition d = p.InteractionDefinition as RabbitHole.TurnInAtRabbitHole.Definition;
                    if (d != null && object.ReferenceEquals(d.Opportunity, a)) at.Interactions.Remove(p);
                }
                int gone = FoppoEntries(at, a);
                MethodInfo m = FoppoFix("OtxPass");
                m.Invoke(null, null); int one = FoppoEntries(at, a);
                m.Invoke(null, null); int two = FoppoEntries(at, a);
                pass = "; taken off by hand " + gone + ", after our pass at load " + one + ", after a second pass " + two;
                if (gone != 0 || one != 1 || two != 1) sFoppoBad = true;
            }
            if (after != 1) sFoppoBad = true;
            sFoppoLine = a.Guid + " accepted and " + b.Guid + " refused at one " + at.GetType().Name + ": entries for the accepted one " + before + ", after the refusal " + after + pass;
        }

        // ---- oppworkmoved ---------------------------------------------------------------------------------------------------------

        // Which of the conditions leaves nobody: the shift is not asked here, it is the last one.
        static string FoppoWhyNone()
        {
            int people = 0, jobs = 0, asked = 0, waits = 0, going = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.CareerManager == null || s.OpportunityManager == null) continue;
                people++;
                Career k = s.CareerManager.Occupation as Career;
                if (k == null || k.CurLevel == null || k.CareerLoc == null || k.CareerLoc.Owner == null || k is ProSports) continue;
                jobs++;
                if (sFoppoSim[1] == 0 || s.SimDescription.SimDescriptionId == sFoppoSim[1]) asked++;
                if (FoppoWaits(s) != null) waits++;
                if (k.IsAtWork || k.SpecialWorkDay) going++;
            }
            int any = 0;
            foreach (Opportunity o in FoppoStatics())
                if (o != null && o.SharedData != null && FoppoEnds(o)) any++;
            return " (in town " + people + ", with such a job " + jobs + ", the Sim of the first arm or free to choose " + asked + ", with an opportunity to go to work " + waits + ", at work or on a special day " + going
                + "; opportunities of that kind in the game " + any + ")";
        }

        static Career FoppoWorker(bool shiftNow)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Parent != null || s.OpportunityManager == null || s.CareerManager == null) continue;
                if (sFoppoSim[1] != 0 && s.SimDescription.SimDescriptionId != sFoppoSim[1]) continue;
                Career k = s.CareerManager.Occupation as Career;
                if (k == null || k.CurLevel == null || k.CareerLoc == null || k.CareerLoc.Owner == null || k is ProSports) continue;
                if (shiftNow && (k.IsAtWork || k.SpecialWorkDay || !k.IsRegularWorkTime() || SimClock.HoursUntil(k.CurLevel.FinishTime()) < 3f)) continue;
                if (FoppoWaits(s) == null) continue;
                sFoppoSim[1] = s.SimDescription.SimDescriptionId;
                return k;
            }
            return null;
        }

        static bool FoppoEnds(Opportunity o) { return o.CompletionEvent != null && o.CompletionEvent.mEventId == EventTypeId.kWentToWork; }

        // An opportunity that ends with "went to work": EA has it as the last step only, never as one before. Without other steps.
        static Opportunity FoppoWaits(Sim s)
        {
            foreach (Opportunity o in FoppoStatics())
            {
                if (!FoppoPlain(s, o) || (sFoppoName[1] != OpportunityNames.Undefined && o.Guid != sFoppoName[1])) continue;
                if (FoppoEnds(o) && o.CompletionEvent.mTargetType != Opportunity.OpportunitySharedData.TargetType.IgnoreTarget && !o.EventList.GetEnumerator().MoveNext()) return o;
            }
            return null;
        }

        static EventListener FoppoEar(Opportunity o)
        {
            EventListener e = o.CompletionListener;
            if (e != null && e.EventId == EventTypeId.kWentToWork) return e;
            throw new McpException("setup: no listener for went to work");
        }

        // EA's listener stays with EA's filter, but what it hears is only counted: nothing is completed or paid.
        static void FoppoDeafen(EventListener l)
        {
            FieldInfo f = null;
            for (Type t = l.GetType(); f == null && t != null; t = t.BaseType) f = t.GetField("mProcessEvent", kFoppoAll | BindingFlags.DeclaredOnly);
            if (f == null) throw new McpException("setup: the " + l.GetType().Name + " has no call to replace");
            sFoppoHeard = 0;
            ProcessEventDelegate count = delegate (Event e) { sFoppoHeard++; return ListenerAction.Keep; };
            f.SetValue(l, count);
        }

        // Accepted while the career is at another building; the career is put back at once, which is the move.
        static Opportunity FoppoAcceptElsewhere(Career k)
        {
            Sim s = k.OwnerDescription.CreatedSim;
            RabbitHole mine = k.CareerLoc.Owner;
            CareerLocation other = null;
            foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
            {
                if (h == null || h.HasBeenDestroyed || object.ReferenceEquals(h, mine)) continue;
                foreach (CareerLocation loc in h.CareerLocations.Values) if (loc != null && object.ReferenceEquals(loc.Owner, h)) { other = loc; break; }
                if (other != null) break;
            }
            if (other == null) throw new McpException("setup: only one workplace in this town");
            bool found;
            Opportunity o = FoppoCopy(s, FoppoWaits(s), out found);
            FieldInfo f = typeof(Career).GetField("mCareerLoc", kFoppoAll);
            object was = f.GetValue(k);
            try { f.SetValue(k, other); FoppoAccept(s, o); }
            finally { f.SetValue(k, was); }
            sFoppoName[1] = o.Guid;
            if (!object.ReferenceEquals(FoppoEar(o).TargetObject, other.Owner)) throw new McpException("setup: the opportunity does not wait for the other building");
            return o;
        }

        static void FoppoGoToWork()
        {
            Career k = FoppoWorker(true);
            if (k == null) throw new McpException("setup: the test Sim has no shift to go to now");
            Sim s = k.OwnerDescription.CreatedSim;
            FoppoDeafen(FoppoEar(FoppoAcceptElsewhere(k)));
            s.InteractionQueue.CancelAllInteractions();
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(k.CareerLoc.Owner.Position);
            GlobalFunctions.PlaceAtGoodLocation(s, at, false);  // saves the way there; no room: he goes from where he is
            sFoppoWork = k.CreateWorkInteractionInstance();
            if (sFoppoWork == null || !s.InteractionQueue.Add(sFoppoWork)) throw new McpException("setup: the order to go to work was not taken");
        }

        static void FoppoAtWork()
        {
            Sim s = FoppoWho(sFoppoSim[1]);
            Career k = s == null ? null : s.CareerManager.Occupation as Career;
            if (k == null) throw new McpException("setup: the test Sim or his job is gone");
            if (!k.IsAtWork) throw new McpException("not yet: the shift has not begun");
            Opportunity o = s.OpportunityManager.GetOpportunity(sFoppoName[1]);
            if (o == null) throw new McpException("setup: the opportunity is gone");
            int n = sFoppoHeard;
            sFoppoBad = n == 0;
            sFoppoLine = o.Guid + " accepted at another building, then a real shift began at the " + k.CareerLoc.Owner.GetType().Name + ": went to work counted " + n;
        }

        // Save test: only our part, without a shift.
        static string FoppoPoint()
        {
            Career k = FoppoWorker(false);
            if (k == null) throw new McpException("setup: nobody with a job at a building");
            Opportunity o = FoppoAcceptElsewhere(k);
            FoppoFix("OtxWorkplace").Invoke(null, new object[] { k });
            return "oppworkmoved point: " + o.Guid + " waits for the workplace " + object.ReferenceEquals(FoppoEar(o).TargetObject, k.CareerLoc.Owner);
        }

        // ---- oppgiverback ---------------------------------------------------------------------------------------------------------

        static void FoppoMakeGiver(Sim me)
        {
            Sim host = null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.LotHome != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.Household != null
                    && !s.Household.IsSpecialHousehold && s.Household.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) { host = s; break; }
            if (host == null) throw new McpException("setup: no NPC family with room for one more");
            sFoppoGiver = Genetics.MakeSim(CASAgeGenderFlags.Adult);
            if (sFoppoGiver == null) throw new McpException("setup: the game made no Sim");
            host.Household.Add(sFoppoGiver);
            SpawnedSims().Add(sFoppoGiver.SimDescriptionId);  // remove_sims gets him even when undo is not reached
            if (sFoppoGiver.Instantiate(host.Position) == null) throw new McpException("setup: the giver was not instantiated");
        }

        // A step of its own: right after Destroy the body still says that it is there.
        static void FoppoGiverAway()
        {
            sFoppoOld = sFoppoGiver == null ? null : sFoppoGiver.CreatedSim;
            if (sFoppoOld == null) throw new McpException("setup: the giver has no body");
            sFoppoOldAt = sFoppoOld.Position;
            sFoppoOld.Destroy();
        }

        static void FoppoGiverAnew()
        {
            Sim me = FoppoWho(sFoppoSim[2]), old = sFoppoOld;
            if (me == null || old == null) throw new McpException("setup: the test Sim or the giver is gone");
            Opportunity o = null;
            foreach (Opportunity x in FoppoStatics())
            {
                if (!FoppoPlain(me, x) || x.SharedData.mTargetType != OpportunityTargetTypes.Sim || x.CompletionEvent == null || x.CompletionEvent.mEventId != EventTypeId.kDeliveredToSim) continue;
                if (sFoppoName[2] != OpportunityNames.Undefined && x.Guid != sFoppoName[2]) continue;
                bool found;
                o = FoppoCopy(me, x, out found);  // EA's choice of the target is replaced below
                break;
            }
            if (o == null) throw new McpException("setup: no opportunity that is delivered to a Sim");
            if (!old.HasBeenDestroyed) throw new McpException("setup: the giver's old body is still there");
            Sim anew = sFoppoGiver.Instantiate(sFoppoOldAt);
            if (anew == null || object.ReferenceEquals(anew, old)) throw new McpException("setup: the giver was not made anew (new body " + (anew != null) + ")");
            o.TargetObject = old; o.SourceObject = old;  // what the step before hands on
            sFoppoName[2] = o.Guid;
            FoppoAccept(me, o);
            if (o.TargetObject != null) throw new McpException("control: EA does not wait for the lost target");
            o.Update();
            bool target = object.ReferenceEquals(o.TargetObject, anew), giver = object.ReferenceEquals(o.SourceObject, anew);
            bool ear = o.CompletionListener != null && object.ReferenceEquals(o.CompletionListener.TargetObject, anew);
            sFoppoBad = !target || !giver || !ear;
            if (target != giver) throw new McpException("only one of the two was found again: target " + target + ", giver " + giver);
            sFoppoLine = o.Guid + ", target and giver made anew before it was accepted: target found again " + target + ", giver found again " + giver + ", the delivery to him counts " + ear;
        }

        // ---- save test ------------------------------------------------------------------------------------------------------------

        static string FoppoLoaded(int part)
        {
            sFoppoBase = null; sFoppoLine = null; sFoppoGiver = null; sFoppoOld = null; sFoppoWork = null;
            string head = kFoppoSwitch[part] + " afterload (switch " + (ModOn(kFoppoSwitch[part]) == true ? "on" : "off") + "): ";
            Sim s = FoppoWho(sFoppoSim[part]);
            Opportunity o = s == null || s.OpportunityManager == null ? null : s.OpportunityManager.GetOpportunity(sFoppoName[part]);
            if (o == null) return head + "the opportunity is there False";
            sFoppoSet[part] = true;  // so undo cancels it
            if (part == 0)
            {
                RabbitHole at = o.TargetObject as RabbitHole;
                return head + "the opportunity is there True, entries " + (at == null ? 0 : FoppoEntries(at, o));
            }
            Career k = s.CareerManager.Occupation as Career;
            return head + "the opportunity is there True, waits for the workplace " + (k != null && k.CareerLoc != null && object.ReferenceEquals(FoppoEar(o).TargetObject, k.CareerLoc.Owner));
        }
    }
}
