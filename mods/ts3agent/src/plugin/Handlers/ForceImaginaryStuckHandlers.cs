using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // Forced repros for docs/7302 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   imfrrealwait_force: Turn Real after the potion was handed over, never queued, the animation event missing for 60 sim-minutes;
    //                       trigger is one look of the watch. BROKEN = the friend still waits.
    //   imfrdollkeep_force: a living friend whose doll is gone; trigger is EA's RetrieveDoll. BROKEN = it throws.
    //   imfrlivefail_force: a friend after a failed Turn Live; trigger is the step after it. BROKEN = he is still there.
    //   imfrdollout_force:  a household Sim with a living friend; trigger is EA's "household left" and the next try to come alive.
    //                       BROKEN = the doll is still in the owner's inventory.
    //   cleanupbase_force:  Turn Live cut after it took the doll in use; trigger is its clean-up. BROKEN = the doll is still in use.
    // home (imfrdollout only) wakes a household Sim or brings one home, and answers {ready}: the repro polls it before setup.
    // undo removes the test doll and the friend with his description.
    public static partial class Handlers
    {
        static void RegisterForceImaginaryStuck()
        {
            Dispatcher.Register("imfrrealwait_force", delegate (Args a) { return IsfRun(a, 0); });
            Dispatcher.Register("imfrdollkeep_force", delegate (Args a) { return IsfRun(a, 1); });
            Dispatcher.Register("imfrlivefail_force", delegate (Args a) { return IsfRun(a, 2); });
            Dispatcher.Register("imfrdollout_force", delegate (Args a) { return IsfRun(a, 3); });
            Dispatcher.Register("cleanupbase_force", delegate (Args a) { return IsfRun(a, 4); });
        }

        static readonly string[] kIsfSwitch = { "imfrrealwait", "imfrdollkeep", "imfrlivefail", "imfrdollout", "cleanupbase" };
        static readonly int[] kIsfWould = { 62040, 62043, 62046, 62049, 62052 };
        const BindingFlags kIsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sIsfBase;
        static bool sIsfSet;
        // An idle adult human NPC on a lot; his actions are cancelled.
        static Sim IsfPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }
        static readonly FieldInfo sIsfState = typeof(ImaginaryDoll).GetField("mOwnershipState", kIsfAll), sIsfLived = typeof(ImaginaryDoll).GetField("mHasSuccessfullyTurnedLiveBefore", kIsfAll);
        static Sim sIsfOwner, sIsfFriend;
        static ImaginaryDoll sIsfDoll;
        static SimDescription sIsfDesc;
        static bool sIsfBug;
        static string sIsfWhat;
        delegate SimDescription IsfMakeFn();
        delegate void IsfVoidFn();

        static bool IsfHomeFits(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.TeenOrAbove && !s.SimInRabbitHolePosture && ImaginaryDoll.GetImaginaryDollForSim(s.SimDescription) == null;
        }

        static bool IsfHomeReady(Sim s) { return IsfHomeFits(s) && s.IsAtHome && !s.IsSleeping && s.RoomId != 0; }

        // A teen or adult of the player household, at home, inside and awake, without a doll.
        static Sim IsfHome()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims) if (IsfHomeReady(s)) return s;
            throw new McpException("no awake teen or adult of the player household inside at home (poll op home first)");
        }

        static Sim sIsfCalled;

        // Makes IsfHome's Sim: wakes one or brings one in with the setup_sims steps (EA's Teleport Me Here, motives full). Polled until it answers true.
        static bool IsfCallHome()
        {
            Household hh = Household.ActiveHousehold;
            foreach (Sim s in hh.Sims) if (IsfHomeReady(s)) { sIsfCalled = null; return true; }
            if (sIsfCalled != null && !sIsfCalled.HasBeenDestroyed && !sIsfCalled.InteractionQueue.IsInteractionQueueEmpty() && sIsfCalled.InteractionQueue.HasInteractionOfType(typeof(Terrain.TeleportMeHere))) return false;
            foreach (Sim s in hh.Sims)
            {
                if (!IsfHomeFits(s)) continue;
                for (int i = 0; i < 60; i++)
                {
                    Vector3 p = hh.LotHome.GetRandomPosition(true, false, TerrainType.LotFloor);
                    if (p == Vector3.Invalid || World.GetRoomId(p) == 0 || !s.IsPointInLotSafelyRoutable(hh.LotHome, p)) continue;
                    SetupSimsAt(new List<Sim>(new Sim[] { s }), hh.LotHome, p, true, true, false, true);
                    sIsfCalled = s;
                    return false;
                }
            }
            throw new McpException("no teen or adult of the player household who can come home");
        }

        // EA's doll with EA's living friend for this owner; the friend stands beside him with the doll in his inventory.
        static void IsfFriendOf(Sim owner, bool inWorld, Dictionary<string, object> r)
        {
            sIsfOwner = owner;
            r["owner"] = owner.FullName;
            if (ImaginaryDoll.GetImaginaryDollForSim(owner.SimDescription) != null) throw new McpException("this Sim has a doll already");
            sIsfDoll = GlobalFunctions.CreateObjectOutOfWorld("imaginaryFriendDoll", ProductVersion.EP4) as ImaginaryDoll;
            if (sIsfDoll == null) throw new McpException("no imaginary friend doll (Generations is not installed)");
            sIsfDoll.SetOwner(owner.SimDescription);
            sIsfDesc = ((IsfMakeFn)Delegate.CreateDelegate(typeof(IsfMakeFn), sIsfDoll, typeof(ImaginaryDoll).GetMethod("CreateLiveStateForm", kIsfAll)))();  // bind-ok: EA's concrete private method
            if (sIsfDesc == null) throw new McpException("EA made no living friend");
            sIsfState.SetValue(sIsfDoll, Enum.Parse(sIsfState.FieldType, "Live"));
            sIsfLived.SetValue(sIsfDoll, true);
            if (!inWorld) return;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(sIsfDoll, new World.FindGoodLocationParams(owner.Position), out pos, out fwd)) throw new McpException("no room for the friend");
            sIsfFriend = sIsfDesc.Instantiate(pos);
            sIsfFriend.InteractionQueue.CancelAllInteractions();
            sIsfFriend.Inventory.ForceAdd(sIsfDoll);
        }

        static void IsfDrop()
        {
            Sim f = sIsfDesc != null ? sIsfDesc.CreatedSim : null;
            if (sIsfDoll != null && !sIsfDoll.HasBeenDestroyed) sIsfDoll.Destroy();
            if (f != null && !f.HasBeenDestroyed) f.Destroy();
            if (sIsfDesc != null && sIsfDesc.IsValidDescription) sIsfDesc.Dispose();
            sIsfOwner = null; sIsfFriend = null; sIsfDoll = null; sIsfDesc = null; sIsfBug = false; sIsfWhat = null;
        }

        delegate IImaginaryDoll IsfRetrieveFn(bool alone);
        delegate void IsfMakeLiveFn(bool ignore);
        static object sIsfWatch;
        static OccultImaginaryFriend.AcceptOfferToTurnReal sIsfPart;
        static OccultImaginaryFriend.OfferToTurnReal sIsfOffer;
        static InteractionInstance sIsfLive;

        static Type IsfFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                if (t != null) return t;
            }
            throw new McpException("Ts3Fixes.Fixes not found");
        }

        static object IsfRun(Args a, int part)
        {
            RequireLive();
            string sw = kIsfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "home") { r["ready"] = IsfCallHome(); return r; }
            if (op == "setup") { IsfUndo(); sIsfSet = true; IsfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sIsfSet; IsfUndo(); return r; }
            if (!sIsfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 62054) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sIsfBase = (int[])c.Clone(); IsfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op home|setup|trigger|read|undo");
            if (sIsfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kIsfWould[part];
            int would = c[ws] - sIsfBase[ws], fixd = c[ws + 1] - sIsfBase[ws + 1], err = c[ws + 2] - sIsfBase[ws + 2];
            bool bug;
            string detail = IsfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void IsfSetup(int part, Dictionary<string, object> r)
        {
            IsfFriendOf(part == 3 ? IsfHome() : IsfPick(null), true, r);
            InteractionPriority high = new InteractionPriority(InteractionPriorityLevel.High);
            if (part == 0)
            {
                sIsfOffer = (OccultImaginaryFriend.OfferToTurnReal)OccultImaginaryFriend.OfferToTurnReal.Singleton.CreateInstance(sIsfFriend, sIsfOwner, high, false, false);
                sIsfPart = (OccultImaginaryFriend.AcceptOfferToTurnReal)OccultImaginaryFriend.AcceptOfferToTurnReal.Singleton.CreateInstance(sIsfOwner, sIsfFriend, high, false, false);
                sIsfPart.CurrentStatus = OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started;
                typeof(OccultImaginaryFriend.OfferToTurnReal).GetField("mLinkedInteraction", kIsfAll).SetValue(sIsfOffer, sIsfPart);
                sIsfOffer.mCurrentStateMachine = StateMachineClient.Acquire(sIsfOwner, "imaginaryFriendSocials");
                Type w = IsfFixes().GetNestedType("ImsWatch", kIsfAll);
                if (w == null) throw new McpException("Ts3Fixes.Fixes.ImsWatch not found (an older ts3fixes package)");
                sIsfWatch = w.GetConstructors()[0].Invoke(new object[] { sIsfOffer });
                w.GetField("Minutes", kIsfAll).SetValue(sIsfWatch, 60f);
            }
            if (part == 1) { sIsfFriend.Inventory.RemoveByForce(sIsfDoll); sIsfDoll.Destroy(); }
            if (part == 4)
            {
                InteractionDefinition def = (InteractionDefinition)typeof(ImaginaryDoll).GetNestedType("TurnLive", kIsfAll).GetField("Singleton", kIsfAll).GetValue(null);
                sIsfLive = def.CreateInstance(sIsfDoll, sIsfFriend, high, false, false);
                sIsfLive.StandardEntry();
                if (!sIsfDoll.InUse) throw new McpException("cleanupbase_force: the doll is not in use");
            }
        }

        static void IsfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                sIsfWatch.GetType().GetMethod("Tick", kIsfAll).Invoke(sIsfWatch, null);
                sIsfBug = sIsfPart.CurrentStatus == OccultImaginaryFriend.AcceptOfferToTurnReal.Status.Started;
                sIsfWhat = "friend after 60 minutes: " + sIsfPart.CurrentStatus;
            }
            else if (part == 1)
            {
                OccultImaginaryFriend o;
                if (!OccultImaginaryFriend.TryGetOccultFromSim(sIsfFriend, out o)) throw new McpException("imfrdollkeep_force: the friend has no occult object");
                string got;
                try
                {
                    ImaginaryDoll d = ((IsfRetrieveFn)Delegate.CreateDelegate(typeof(IsfRetrieveFn), o, typeof(OccultImaginaryFriend).GetMethod("RetrieveDoll", kIsfAll)))(false) as ImaginaryDoll;  // bind-ok: EA's concrete private method
                    got = d == null ? "none" : d.GetLiveFormSimDescription() == sIsfDesc ? "a new doll" : "a wrong doll";
                    sIsfDoll = d;
                }
                catch (NullReferenceException) { got = "script error"; }
                sIsfBug = got != "a new doll";
                sIsfWhat = "friend without his doll turns back: " + got;
            }
            else if (part == 2)
            {
                System.Reflection.MethodInfo m = IsfFixes().GetMethod("ImsDropUnseen", kIsfAll);
                if (m == null) throw new McpException("Ts3Fixes.Fixes.ImsDropUnseen not found (an older ts3fixes package)");
                m.Invoke(null, new object[] { sIsfFriend });
                // read in op read: the game removes a destroyed Sim at its next script tick
            }
            else if (part == 3)
            {
                sIsfDoll.OnOwnerBecameUnselectable();
                ((IsfMakeLiveFn)Delegate.CreateDelegate(typeof(IsfMakeLiveFn), sIsfDoll, typeof(ImaginaryDoll).GetMethod("MakeLive", kIsfAll, null, new Type[] { typeof(bool) }, null)))(true);  // bind-ok: EA's concrete private method
                sIsfBug = sIsfDoll.InInventory;
                sIsfWhat = "doll still in the owner's inventory after the household came back " + sIsfBug + (sIsfBug ? "" : ", put down " + (sIsfDoll.Position - sIsfOwner.Position).Length().ToString("0.0")
                    + " m from him" + (sIsfDoll.RoomId == sIsfOwner.RoomId ? " in his room" : ""));
            }
            else
            {
                sIsfLive.Cleanup();
                sIsfBug = sIsfDoll.InUse;
                sIsfWhat = "doll still in use after a cut Turn Live " + sIsfBug;
            }
        }

        static string IsfRead(int part, out bool bug)
        {
            if (part == 2)
            {
                sIsfBug = !sIsfFriend.HasBeenDestroyed;
                sIsfWhat = "unseen friend left on the lot " + sIsfBug;
            }
            bug = sIsfBug;
            return sIsfWhat;
        }

        static void IsfUndo()
        {
            if (sIsfOffer != null && sIsfOffer.mCurrentStateMachine != null) sIsfOffer.mCurrentStateMachine.Dispose();
            if (sIsfDoll != null && !sIsfDoll.HasBeenDestroyed && sIsfFriend != null) sIsfDoll.RemoveFromUseList(sIsfFriend);
            sIsfOffer = null; sIsfPart = null; sIsfWatch = null; sIsfLive = null;
            IsfDrop();
            sIsfSet = false; sIsfBase = null;
        }
    }
}
