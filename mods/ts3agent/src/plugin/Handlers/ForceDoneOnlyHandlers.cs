using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12293 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger, and "done" for the
    // step that waits). undo with keep: true leaves the Sims, the object and the place for the other arm; without it all is put back.
    // The Sims are NPCs, the cat and its post are made for the test. Nothing of the player's household is touched.
    public static partial class Handlers
    {
        static void RegisterForceDoneOnly()
        {
            Dispatcher.Register("cleanwishdone_force", delegate (Args a) { return FdwRun(a, 0); });
            Dispatcher.Register("rabbitwoohoofx_force", delegate (Args a) { return FdwRun(a, 1); });
            Dispatcher.Register("scratchwear_force", delegate (Args a) { return FdwRun(a, 2); });
        }

        static readonly string[] kFdwSwitch = { "cleanwishdone", "rabbitwoohoofx", "scratchwear" };
        static readonly int[] kFdwWould = { 116323, 116326, 116329 };
        const BindingFlags kFdwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void FdwBoolFn(bool all);

        static int[] sFdwBase;
        static int sFdwPart = -1, sFdwEvents, sFdwRound;
        static bool sFdwDone, sFdwBug, sFdwInList, sFdwSink, sFdwBad;
        static string sFdwWhat;
        static Sim sFdwSim, sFdwOther;
        static GameObject sFdwObj;
        static SimDescription sFdwCat;
        static Vector3 sFdwPos, sFdwFwd;
        static float sFdwDirt;
        static InteractionInstance sFdwOrder;
        static EventListener sFdwEar;

        static object FdwRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdwSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { FdwStop(); if (!a.Bool("keep", false)) FdwUndo(); r["undone"] = true; return r; }
            if (op == "setup")
            {
                FdwStop();
                bool sink = part == 0 && a.Bool("sink", false);
                if (sink != sFdwSink) { FdwUndo(); sFdwPart = -1; sFdwSink = sink; }
                if (sFdwPart != part || !FdwAlive()) { FdwUndo(); sFdwPart = part; FdwSetup(part); }
                r["object"] = Util.ObjectName(sFdwObj);
                r["id"] = Util.Id(sFdwObj.ObjectId);
                r["sim"] = Util.Id(sFdwSim.ObjectId);
                return r;
            }
            if (sFdwPart != part) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116331) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (!FdwAlive()) throw new McpException(sw + "_force: the Sim or the object is gone");
                sFdwBase = (int[])c.Clone(); sFdwDone = false; sFdwBug = false; sFdwBad = false; sFdwWhat = "not done yet";
                int round = ++sFdwRound;
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try { if (part == 0) FdwClean(); else if (part == 1) FdwEffect(); else FdwScratch(); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { sFdwBug = false; sFdwWhat = "test error: " + e.Message; }
                    finally { if (round == sFdwRound) sFdwDone = true; }
                }));
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdwBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFdwWould[part];
            int would = c[ws] - sFdwBase[ws], fixd = c[ws + 1] - sFdwBase[ws + 1], err = c[ws + 2] - sFdwBase[ws + 2];
            string verdict = !sFdwDone || sFdwBad || err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFdwBug ? "BROKEN" : fixd > 0 && would == 0 && !sFdwBug ? "FIXED" : "NOBUG";
            r["done"] = sFdwDone;
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFdwWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static bool FdwAlive()
        {
            return sFdwSim != null && !sFdwSim.HasBeenDestroyed && sFdwObj != null && !sFdwObj.HasBeenDestroyed && (sFdwPart != 1 || sFdwOther != null && !sFdwOther.HasBeenDestroyed);
        }

        static bool FdwFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.Service == null
                && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.IsSleeping && s.Household != null && s.Parent == null;
        }

        static void FdwSetup(int part)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FdwFree(s)) continue;
                if (part == 0)
                {
                    if (s.LotCurrent != s.LotHome) continue;  // at home: allowed to clean there
                    if (sFdwSink)
                    {
                        // a kitchen sink first: it stands in a counter and has its own way there
                        foreach (Sink k in s.LotCurrent.GetObjects<Sink>())
                            if (!k.HasBeenDestroyed && k.InWorld && !k.InUse && k.Cleanable != null && (k.Repairable == null || !k.Repairable.Broken) && (sFdwObj == null || k is SinkCounter && !(sFdwObj is SinkCounter))) sFdwObj = k;
                    }
                    else foreach (Toilet t in s.LotCurrent.GetObjects<Toilet>())
                        if (!t.HasBeenDestroyed && t.InWorld && !t.InUse && t.Cleanable != null && (t.Repairable == null || !t.Repairable.Broken)) { sFdwObj = t; break; }
                    if (sFdwObj == null) continue;
                }
                if (sFdwSim == null) { sFdwSim = s; if (part != 1) break; }
                else { sFdwOther = s; break; }
            }
            if (sFdwSim == null || part == 1 && sFdwOther == null) throw new McpException(part == 0 ? "no NPC at home with a free " + (sFdwSink ? "sink" : "toilet") : "not enough idle adult NPCs on a lot");
            if (part == 0)
            {
                sFdwPos = sFdwSim.Position; sFdwFwd = sFdwSim.ForwardVector;
                sFdwDirt = sFdwObj.Cleanable.DirtyLevel;
            }
            else if (part == 1)
            {
                foreach (RabbitHole h in Sims3.Gameplay.Queries.GetObjects<RabbitHole>())
                    if (h != null && !h.HasBeenDestroyed && !(h is ResortTower) && !(h is EiffelTower) && FdwField(h) != null && !FdwLit(h) && FdwVisit(h) != null) { sFdwObj = h; break; }
                if (sFdwObj == null) throw new McpException("no building with a WooHoo effect in this world");
            }
            else
            {
                foreach (BuildBuyProduct p in SortedCatalog())
                {
                    if ((p.BuyCategoryFlags & (uint)BuildBuyProduct.eBuyCategory.kBuyCategoryPets) == 0) continue;
                    GameObject g = null;
                    try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; }
                    catch (NullReferenceException) { }  // a product whose script is missing
                    if (g is ScratchingPost) { sFdwObj = g; break; }
                    if (g != null) g.Destroy();
                }
                if (sFdwObj == null) throw new McpException("no scratching post in the catalog (Pets is not installed)");
                Lot lot = sFdwSim.LotCurrent;
                Vector3 pos = lot.GetCenterPosition(), fwd = Vector3.UnitZ;
                sFdwSim = null;  // only his lot is used
                if (!GlobalFunctions.FindGoodLocationNearby(sFdwObj, ref pos, ref fwd)) throw new McpException("no free place for the post");
                sFdwObj.SetPosition(pos); sFdwObj.SetForward(fwd); sFdwObj.AddToWorld();
                sFdwCat = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (sFdwCat == null) throw new McpException("no cat (Pets is not installed)");
                Household.PetHousehold.Add(sFdwCat);
                sFdwSim = sFdwCat.Instantiate(sFdwObj.GetPositionOfSlot(Slot.RoutingSlot_0));
                if (sFdwSim == null) throw new McpException("the cat was not made");
            }
        }

        // Wait in the test's own task until this holds, at most so many Sim minutes.
        delegate bool FdwTest();
        static bool FdwWait(FdwTest t, float minutes)
        {
            DateAndTime from = SimClock.CurrentTime();
            while (!t())
            {
                if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > minutes) return false;
                Simulator.Sleep(1u);
            }
            return true;
        }

        // A real order, cancelled a moment after it has begun. True when it began and is over.
        static bool FdwCut(InteractionDefinition d)
        {
            Sim s = sFdwSim;
            s.InteractionQueue.CancelAllInteractions();
            InteractionInstance i = d.CreateInstance(sFdwObj, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sFdwOrder = i;
            if (!s.InteractionQueue.Add(i)) { sFdwWhat = "the game refused the order"; return false; }
            if (!FdwWait(delegate { return i.StandardEntryCalled || !s.InteractionQueue.HasInteraction(i); }, 60f) || !i.StandardEntryCalled) { sFdwWhat = "the order never began"; return false; }
            DateAndTime from = SimClock.CurrentTime();
            FdwWait(delegate { return SimClock.ElapsedTime(TimeUnit.Minutes, from) >= 1f; }, 2f);
            s.InteractionQueue.CancelInteraction(i.Id, ExitReason.UserCanceled);
            if (!FdwWait(delegate { return !s.InteractionQueue.HasInteraction(i); }, 60f)) { sFdwWhat = "the order did not end"; return false; }
            Simulator.Sleep(2u);
            return true;
        }

        static void FdwClean()
        {
            CleanableComponent c = sFdwObj.Cleanable;
            string name = sFdwSink ? "sink" : "toilet";
            InteractionDefinition d = sFdwSink ? Sink.CleanSink.Singleton : Toilet.Clean.Singleton;
            c.ForceDirty();
            if (!sFdwSink) sFdwSim.SetPosition(sFdwObj.GetPositionOfSlot(Slot.RoutingSlot_0));
            sFdwEvents = 0;
            sFdwEar = EventTracker.AddListener(sFdwSink ? EventTypeId.kCleanedSink : EventTypeId.kCleanedToilet, delegate (Event e) { sFdwEvents++; return ListenerAction.Keep; }, sFdwSim);
            if (!FdwCut(d)) { sFdwBad = true; return; }
            bool dirty = c.NeedsToBeCleaned;
            sFdwBug = dirty && sFdwEvents > 0;
            sFdwWhat = "clean cancelled, " + name + " " + (dirty ? "still dirty" : "clean") + ", \"cleaned a " + name + "\" sent " + sFdwEvents + " times";
            if (!dirty) sFdwBug = true;  // the cancel came too late: neither arm may pass
            if (!sFdwSink) return;
            // and one that is not cancelled: the sink must end clean, with the event sent once
            sFdwEvents = 0;
            bool over = false;
            string how = "";
            for (int n = 0; n < 4 && !over; n++)  // the Sim may have taken up something of his own, or may still be leaving the sink
            {
                sFdwSim.InteractionQueue.CancelAllInteractions();
                FdwWait(delegate { return sFdwSim.CurrentInteraction == null && !((Sink)sFdwObj).InUse; }, 30f);
                InteractionInstance i = d.CreateInstance(sFdwObj, sFdwSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sFdwOrder = i;
                bool added = sFdwSim.InteractionQueue.Add(i);
                bool ended = added && FdwWait(delegate { return !sFdwSim.InteractionQueue.HasInteraction(i); }, 180f);
                over = ended && i.StandardEntryCalled;
                how += (n > 0 ? ", " : "") + (!added ? "refused" : !ended ? "not over" : !over ? "never began (" + sFdwSim.ExitReason + ")" : "over");
            }
            Simulator.Sleep(2u);
            sFdwBad = !over || c.NeedsToBeCleaned || sFdwEvents != 1;
            sFdwWhat += "; whole clean: " + how + ", sink " + (c.NeedsToBeCleaned ? "still dirty" : "clean") + ", sent " + sFdwEvents + " times";
        }

        static void FdwScratch()
        {
            FieldInfo f = typeof(ScratchingPost).GetField("mDurability", kFdwAll);
            int before = (int)f.GetValue(sFdwObj);
            if (!FdwCut((InteractionDefinition)typeof(ScratchingPost).GetNestedType("Scratch", kFdwAll).GetField("Singleton", kFdwAll).GetValue(null))) return;
            int after = (int)f.GetValue(sFdwObj);
            sFdwBug = after < before;
            sFdwWhat = "scratch cancelled, post " + before + " before, " + after + " after";
        }

        static FieldInfo FdwField(RabbitHole h)
        {
            FieldInfo f = null;
            for (Type t = h.GetType(); t != null && f == null; t = t.BaseType) f = t.GetField("mWooHooEffect", kFdwAll | BindingFlags.DeclaredOnly);
            return f;
        }

        static bool FdwLit(RabbitHole h) { return FdwField(h).GetValue(h) != null; }

        static InteractionDefinition FdwVisit(RabbitHole h)
        {
            foreach (InteractionObjectPair p in h.Interactions) if (p.InteractionDefinition is RabbitHole.VisitRabbitHole.Definition) return p.InteractionDefinition;
            return null;
        }

        // One Sim's visit is marked as the couple's and is his current action; another Sim's order to visit the same building is cancelled.
        static void FdwEffect()
        {
            RabbitHole h = (RabbitHole)sFdwObj;
            Sim s = sFdwOther;
            InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            RabbitHole.VisitRabbitHole busy = (RabbitHole.VisitRabbitHole)FdwVisit(h).CreateInstance(h, s, p, false, true);
            InteractionInstance waits = FdwVisit(h).CreateInstance(h, sFdwSim, p, false, true);
            s.InteractionQueue.CancelAllInteractions();
            sFdwOrder = busy;
            if (!s.InteractionQueue.Add(busy)) { sFdwWhat = "the game refused the visit"; return; }
            if (!FdwWait(delegate { return s.CurrentInteraction == busy; }, 60f)) { sFdwWhat = "the visit never began"; return; }
            busy.IsGettingItOn = true;
            if (!h.ActorsUsingMe.Contains(s)) { h.AddToUseList(s); sFdwInList = true; }
            h.TurnOnWooHooEffect();
            bool before = FdwLit(h);
            waits.Cleanup();
            Simulator.Sleep(5u);  // the fix looks again one tick later
            bool still = s.CurrentInteraction == busy, after = FdwLit(h);
            sFdwBug = before && still && !after;
            sFdwWhat = "effect " + (before ? "on" : "off") + " before a visitor's order is cancelled, " + (after ? "on" : "off") + " after" + (still ? "" : ", the couple's visit ended meanwhile");
            if (!before || !still) sFdwBug = ModOn("rabbitwoohoofx") == true;  // no proof: neither arm may pass
        }

        // Ends what this arm began; the Sims, the object and the place stay.
        static void FdwStop()
        {
            sFdwRound++;
            if (sFdwEar != null) EventTracker.RemoveListener(sFdwEar);
            sFdwEar = null;
            RabbitHole.VisitRabbitHole v = sFdwOrder as RabbitHole.VisitRabbitHole;
            if (v != null)
            {
                v.IsGettingItOn = false;
                RabbitHole h = sFdwObj as RabbitHole;
                if (h != null && !h.HasBeenDestroyed)
                {
                    h.TurnOffWooHooEffect();
                    if (sFdwInList) h.RemoveFromUseList(sFdwOther);
                }
            }
            sFdwInList = false;
            Sim s = sFdwOrder != null ? sFdwOrder.InstanceActor : null;
            if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.HasInteraction(sFdwOrder)) s.InteractionQueue.CancelInteraction(sFdwOrder.Id, ExitReason.UserCanceled);
            sFdwOrder = null; sFdwBase = null; sFdwDone = false;
        }

        static void FdwUndo()
        {
            if (sFdwPart == 0 && FdwAlive())
            {
                CleanableComponent c = sFdwObj.Cleanable;
                typeof(CleanableComponent).GetField("mDirtyLevel", kFdwAll).SetValue(c, sFdwDirt);
                ((FdwBoolFn)Delegate.CreateDelegate(typeof(FdwBoolFn), c, typeof(CleanableComponent).GetMethod("MaterialChange", kFdwAll)))(true);  // bind-ok: EA's concrete method
                sFdwSim.InteractionQueue.CancelAllInteractions();
                sFdwSim.SetPosition(sFdwPos); sFdwSim.SetForward(sFdwFwd);
            }
            if (sFdwCat != null) sFdwCat.Dispose();
            ScratchingPost post = sFdwObj as ScratchingPost;
            if (post != null && !post.HasBeenDestroyed) post.Destroy();
            sFdwSim = null; sFdwOther = null; sFdwObj = null; sFdwCat = null; sFdwWhat = null; sFdwBug = false; sFdwPart = -1;
        }
    }
}
