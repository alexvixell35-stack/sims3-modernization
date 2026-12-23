using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12363: a cow plant that waits for a Sim who is not coming, and room for a child at the wall cat dancer. Read per call; the hooks
    // always go in. [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   cowplantvictim  [118411-118413] ON  a lured Sim who has no order at the plant any more no longer keeps it from luring somebody else
    //   dancerchild     [118414-118416] ON  "no room" at the wall cat dancer is asked for the places of whoever is to play there
    public static partial class Fixes
    {
        const int kVdnCow = 118411, kVdnDancer = 118414;
        const BindingFlags kVdnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sVdnCake = typeof(CowPlant).GetField("mLureShowing", kVdnAll);
        static readonly Type sVdnPlayWith = typeof(CatToyWallDancer).GetNestedType("PlayWith", kVdnAll);
        static readonly Type sVdnPlayDef = sVdnPlayWith != null ? sVdnPlayWith.GetNestedType("Definition", kVdnAll) : null;
        static readonly FieldInfo sVdnLtr = sVdnPlayWith != null ? sVdnPlayWith.GetField("kMiniumRequiredLtr", kVdnAll) : null;
        static readonly FieldInfo sVdnAdult = typeof(CatToyWallDancer).GetField("mAdultSlots", kVdnAll), sVdnChild = typeof(CatToyWallDancer).GetField("mChildSlots", kVdnAll);
        static readonly MethodInfo sVdnValid = typeof(CatToyWallDancer).GetMethod("GetValidSims", kVdnAll, null, new Type[] { typeof(Sim), typeof(Lot), typeof(bool), typeof(float) }, null);
        delegate List<Sim> VdnValidFn(Sim actor, Lot lot, bool petsOnly, float requiredLtr);

        static void ApplyLeftovers1223()
        {
            if (sVdnCake == null) AppliedLog().Add("cowplantvictim: CowPlant.mLureShowing not found, not patched");
            else Patch(typeof(CowPlant), "EnterLureCallback", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(VdnLureHook), "Hook", "Orig");
            if (sVdnPlayDef == null || sVdnLtr == null || sVdnAdult == null || sVdnChild == null || sVdnValid == null) AppliedLog().Add("dancerchild: a member of CatToyWallDancer not found, not patched");
            else Patch(sVdnPlayDef, "Test", new Type[] { typeof(Sim), typeof(CatToyWallDancer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(VdnRoomHook), "Hook", "Orig");
        }

        // The case is there: count it. True: the switch is on, do it.
        static bool VdnCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void VdnError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- cowplantvictim

        // Pure: may the plant forget the Sim it waits for? Only while its cake is out (it is in from the moment somebody is being eaten),
        // nobody is at the plant, the Sim has no order there, and it is another Sim who comes: the one who cancelled is not asked again.
        internal static bool VdnForgets(bool noted, bool cakeOut, bool inUse, bool hasOrder, bool sameSim) { return noted && cakeOut && !inUse && !hasOrder && !sameSim; }

        // Every order at the plant counts, running or waiting: feeding and the others note their Sim in the same field.
        static bool VdnHasOrder(SimDescription d, CowPlant p)
        {
            Sim s = d.CreatedSim;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == p) return true;
            return false;
        }

        public class VdnLureHook
        {
            public static void Hook(Sim target, ReactionBroadcaster rb)
            {
                try
                {
                    CowPlant p = rb.BroadcastingObject as CowPlant;
                    SimDescription d = p != null ? p.mLureTargetSimDesc : null;
                    if (d != null && target != null && VdnForgets(true, (bool)sVdnCake.GetValue(p), p.InUse, VdnHasOrder(d, p), d == target.SimDescription) && VdnCase("cowplantvictim", kVdnCow))
                        p.mLureTargetSimDesc = null;  // EA's own method below notes and lures the newcomer
                }
                catch (ResetException) { throw; }
                catch (Exception e) { VdnError("cowplantvictim", kVdnCow, e); }
                Orig(target, rb);
            }
            public static void Orig(Sim target, ReactionBroadcaster rb) { }
        }

        // ---- dancerchild

        // Pure: EA asked for the adults' places. 1: the order has to be offered after all, -1: it has to be greyed out after all, 0: EA is right.
        internal static int VdnRoom(bool adultRoom, bool roomForPlayers) { return adultRoom == roomForPlayers ? 0 : roomForPlayers ? 1 : -1; }

        // A free place for one of those who may play? The walk (RunPlayWith.DoRoute) sends a child to the children's places.
        static bool VdnFree(CatToyWallDancer toy, FieldInfo places)
        {
            foreach (Slot s in (Slot[])places.GetValue(null)) if (!toy.IsRoutingSlotObstructed(null, s)) return true;
            return false;
        }

        static bool VdnFreeFor(CatToyWallDancer toy, Sim human) { return VdnFree(toy, human.SimDescription.ChildOrBelow ? sVdnChild : sVdnAdult); }

        public class VdnRoomHook
        {
            public bool Hook(Sim a, CatToyWallDancer target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                GreyedOutTooltipCallback before = tip;
                bool r = Orig(a, target, isAutonomous, ref tip);
                try
                {
                    if (!r && tip == before) return r;  // nobody to play with: EA hides the order
                    bool room = r;
                    if (a.IsHuman) { if (a.SimDescription.ChildOrBelow) room = VdnFree(target, sVdnChild); }
                    else
                    {
                        // a cat asks: the human is picked afterwards, so room for one of them is enough
                        List<Sim> humans = ((VdnValidFn)Bind(typeof(VdnValidFn), null, sVdnValid))(a, target.LotCurrent, false, (float)sVdnLtr.GetValue(null));
                        room = humans != null && humans.Exists(delegate (Sim h) { return VdnFreeFor(target, h); });
                    }
                    int turn = VdnRoom(r, room);
                    if (turn == 0 || !VdnCase("dancerchild", kVdnDancer)) return r;
                    bool woman = a.IsFemale;
                    tip = turn > 0 ? before : InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(woman, "Sims3/Gameplay/Objects/Pets/CatToyWallDancer:NoRoom"));
                    return turn > 0;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { VdnError("dancerchild", kVdnDancer, e); return r; }
            }
            public bool Orig(Sim a, CatToyWallDancer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}
