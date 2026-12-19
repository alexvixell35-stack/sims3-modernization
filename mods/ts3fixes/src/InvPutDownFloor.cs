using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;

namespace Ts3Fixes
{
    // invputdownfloor (docs/2176), default off. EA bug, verified in the decompile and with ilspycmd.
    //  InteractionQueue.PutDownCarriedObjects (an interaction ended with an object in the hand and a carry machine) queues
    //  PutInInventory for an ItemComp object on the home lot, with PutDownFailed.Callback as its failure callback. When that
    //  put-away is refused (PutInInventory's test: SimIsInOwnerHousehold and friends; its run: Inventory.CanAdd in
    //  CarrySystem.PutInSimInventory), the callback only throws "left an object in the Sim's hand ... Attempting to put down that
    //  object failed: Put In Inventory". EA never tries the floor put-down it uses for every other ICarryable, so the object stays
    //  in the hand and the same error comes back at every later interaction end.
    //  Fix, switch on: in that callback, for an ICarryable still in a human Sim's hand with a carry machine, queue EA's own
    //  CarrySystem.PutDownHeldObject exactly as PutDownCarriedObjects does (hidden, MustRun, ESRB), with the same PutDownFailed as
    //  its failure callback, in the put-away's group so the put-away's own end does not queue another PutInInventory ahead of it.
    //  If the floor put-down fails too, EA's callback throws as before (naming that put-down). Anything else: EA's callback as is.
    //  Not hooked: PutDownCarriedObjects itself (bookhand's hook; simler90 ilpatch b90 edits it for duel wands only).
    // Counters (fixes-11360): [11360] floor put-downs queued, [11361] seen with the switch off, [11362] errors (EA's callback ran).
    public static partial class Fixes
    {
        static readonly Type sIpfType = typeof(InteractionQueue).GetNestedType("PutDownFailed", BindingFlags.NonPublic);
        static readonly FieldInfo sIpfIi = sIpfType != null ? sIpfType.GetField("ii", kInstAll) : null;
        static readonly FieldInfo sIpfObj = sIpfType != null ? sIpfType.GetField("obj", kInstAll) : null;
        static readonly MethodInfo sIpfCallback = sIpfType != null ? sIpfType.GetMethod("Callback", kInstAll) : null;

        static void ApplyInvPutDownFloor()
        {
            if (sIpfIi == null || sIpfObj == null || sIpfCallback == null) { AppliedLog().Add("InteractionQueue+PutDownFailed: not found, invputdownfloor skipped"); return; }
            Patch(sIpfType, "Callback", typeof(InvPutDownFloorHook), "CallbackHook", "CallbackOrig");
        }

        public class InvPutDownFloorHook
        {
            // Swapped into InteractionQueue+PutDownFailed: `this` is EA's PutDownFailed at run time.
            public void CallbackHook(Sim s, float f)
            {
                InteractionInstance pd = IpfFloor(this, s);
                if (pd == null) { CallbackOrig(s, f); return; }
                // outside IpfFloor's catch: a refused floor put-down runs this same callback, which reaches EA's throw
                s.InteractionQueue.AddNext(pd);
            }
            public void CallbackOrig(Sim s, float f) { } // receives InteractionQueue+PutDownFailed.Callback's original body
        }

        // The floor put-down to queue, or null for EA's callback. Never throws, never yields.
        static InteractionInstance IpfFloor(object pdf, Sim s)
        {
            try
            {
                InteractionInstance ii = sIpfIi.GetValue(pdf) as InteractionInstance;
                IGameObject obj = sIpfObj.GetValue(pdf) as IGameObject;
                if (s == null || ii == null || obj == null || s.InteractionQueue == null) return null;
                bool inHand = obj.Parent == s && s.GetObjectInRightHand() == obj;
                int act = InvPutDownFloorCore.Decide(inHand, ii is PutInInventory, obj is ICarryable, s.IsHuman && !s.HasBeenDestroyed,
                    s.CarryStateMachine != null, ii.Cancelled, ShortcutOn("invputdownfloor"));
                if (act == InvPutDownFloorCore.kSeen) { PatchCounters()[11361]++; return null; }
                if (act != InvPutDownFloorCore.kFix) return null;
                Callback failed = (Callback)Bind(typeof(Callback), pdf, sIpfCallback);
                InteractionInstance pd = CarrySystem.PutDownHeldObject.Singleton.CreateInstanceWithCallbacks(obj, s, s.InheritedPriority(),
                    false, true, null, null, failed);
                pd.MustRun = true;
                pd.SetPriority(new InteractionPriority(InteractionPriorityLevel.ESRB));
                pd.Hidden = true;
                pd.GroupId = ii.GroupId;
                sIpfIi.SetValue(pdf, pd);  // EA's message then names the put-down that failed
                PatchCounters()[11360]++;
                return pd;
            }
            catch (Exception) { PatchCounters()[11362]++; return null; }
        }
    }
}
