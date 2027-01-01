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
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Six slips around the house (docs/12677), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // toystay: a toy taken from the floor ends in the pocket of whoever played with it. A guest took the hacky sack or the ball home; a pet stone was
    //   destroyed, because the game destroys most things that go to a Sim who is not played. He plays as before and the toy is put down after it.
    // sellsculpture: the order does not look whether the walk succeeded, nor whether the piece is still there.
    // nectartaste: the bottle for a tasting was given to a Sim who is not played in the way that destroys it, and the tasting had none.
    // foodwaiter: the order draws a food synthesizer as often as there are machines, and can draw only those without a waiter.
    // rideface: before a chat a rider asks whether he faces his own horse, not the other Sim.
    // shylook: a Shy Sim is not to look at people who are not friends; the test forgot that an object is nobody's friend either.
    public static partial class Fixes
    {
        const int kTty = 121960;  // toys lost to a guest (off) / put back (on) / errors / put into the family inventory
        const int kSsl = 121970;  // sales without a walk or a piece (off) / refused (on) / errors
        const int kNts = 121980;  // tastings that lost the bottle (off) / that kept it (on) / errors / bottles taken back after a broken-off tasting
        const int kFwa = 121990;  // orders lost though a waiter was there (off) / saved (on) / errors
        const int kRfc = 122000;  // chats with the back to the other Sim (off) / horse turned (on) / errors / not free or could not turn, chats as before
        const int kShl = 122010;  // objects worth a look that were left out (off) / looked at like by everyone else (on) / errors
        const BindingFlags kHthAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate bool SslWalk(SculptingStation station, Sim actor);
        delegate bool NtsWalk(Sim actor);
        delegate float ShlOf(GameObject candidate);

        static readonly Type sTtyStone = typeof(PetStone).GetNestedType("Play", kHthAll), sTtyPick = typeof(PlayCatchObject).GetNestedType("PlayCatchPickUpBall", kHthAll),
            sSslSell = typeof(SculptingStation).GetNestedType("Sell", kHthAll), sRfcAnswer = typeof(Sim).GetNestedType("GroupChatBWhileMounted", kHthAll);
        static readonly FieldInfo sTtyDropped = sTtyStone == null ? null : sTtyStone.GetField("mDroppedRock", kHthAll),
            sRfcSlaveA = typeof(MountedSocialInteractionA).GetField("mHorseInteraction", kHthAll), sRfcSlaveB = sRfcAnswer == null ? null : sRfcAnswer.GetField("mHorseInteraction", kHthAll),
            sShlOwner = typeof(LookAtManager).GetField("mOwner", kHthAll), sShlInvalid = typeof(LookAtManager).GetField("mCurrentObjectIsInvalid", kHthAll),
            sShlBefore = typeof(LookAtManager).GetField("mLastEnvironmentLookAt", kHthAll), sShlPrio = typeof(LookAtManager).GetField("mEnvironmentPriority", kHthAll),
            sShlBehind = typeof(LookAtManager).GetField("sProportionLostForObjectsBehindYou", kHthAll), sShlRecent = typeof(LookAtManager).GetField("sProportionOfScoreLostIfRecentlySeen", kHthAll),
            sShlLong = typeof(LookAtManager).GetField("sNumMinutesBeforeLookAtCountsAsNeverSeen", kHthAll);
        static readonly MethodInfo sSslWalk = typeof(SculptingStation).GetMethod("RouteToNearestSlotDisablingFootprints", kHthAll), sNtsWalk = typeof(NectarRack).GetMethod("RouteToRack", kHthAll),
            sShlSeen = typeof(LookAtManager).GetMethod("WhenLastSeen", kHthAll), sShlFar = typeof(LookAtManager).GetMethod("DistanceMultiplier", kHthAll),
            sShlTune = typeof(LookAtManager).GetMethod("GetLookAtTunable", kHthAll);

        static void ApplyHomeThings()
        {
            if (sTtyStone == null || sTtyPick == null || sTtyDropped == null) AppliedLog().Add("toystay: not found: PetStone+Play, its mDroppedRock or PlayCatchObject+PlayCatchPickUpBall");
            // the end first: without it no toy is noted
            else if (Patch(typeof(HackySack.PlayHacky), "Cleanup", Type.EmptyTypes, typeof(TtyAloneHook), "EndHook", "EndOrig") && Patch(typeof(HackySack.PlayHackyWith), "Cleanup", Type.EmptyTypes, typeof(TtyPairHook), "EndHook", "EndOrig")
                && Patch(sTtyStone, "Cleanup", Type.EmptyTypes, typeof(TtyStoneHook), "EndHook", "EndOrig") && Patch(typeof(PlayCatchObject.PlayCatchInteraction), "Cleanup", Type.EmptyTypes, typeof(TtyCatchHook), "EndHook", "EndOrig")
                && Patch(typeof(PlayCatchSocialInteraction), "Cleanup", Type.EmptyTypes, typeof(TtyAskHook), "EndHook", "EndOrig"))
            {
                Patch(typeof(HackySack.PlayHacky), "Run", Type.EmptyTypes, typeof(TtyAloneHook), "PlayHook", "PlayOrig");
                Patch(typeof(HackySack.PlayHackyWith), "Run", Type.EmptyTypes, typeof(TtyPairHook), "PlayHook", "PlayOrig");
                Patch(sTtyStone, "Run", Type.EmptyTypes, typeof(TtyStoneHook), "PlayHook", "PlayOrig");
                Patch(sTtyPick, "Run", Type.EmptyTypes, typeof(TtyPickHook), "PlayHook", "PlayOrig");
            }
            if (sSslSell == null || sSslWalk == null) AppliedLog().Add("sellsculpture: not found: SculptingStation+Sell or RouteToNearestSlotDisablingFootprints");
            else Patch(sSslSell, "Run", Type.EmptyTypes, typeof(SslHook), "SellHook", "SellOrig");
            if (sNtsWalk == null) AppliedLog().Add("nectartaste: not found: NectarRack.RouteToRack");
            else if (Patch(typeof(NectarBottle.ServeNectar), "Cleanup", Type.EmptyTypes, typeof(NtsServeHook), "EndHook", "EndOrig"))
                Patch(typeof(NectarRack.TasteNectar), "Run", Type.EmptyTypes, typeof(NtsHook), "TasteHook", "TasteOrig");
            Patch(typeof(FutureFoodSynthesizer), "SetupWaiterInteraction", new Type[] { typeof(Sim), typeof(TableDining), typeof(string), typeof(Recipe), typeof(string[]), typeof(Recipe.MealDestination), typeof(Recipe.MealQuantity),
                typeof(Recipe.MealRepetition), typeof(ChairDining) }, typeof(FwaHook), "OrderHook", "OrderOrig");
            if (sRfcSlaveA == null || sRfcSlaveB == null) AppliedLog().Add("rideface: not found: mHorseInteraction of MountedSocialInteractionA or Sim+GroupChatBWhileMounted");
            else
            {
                Patch(typeof(MountedSocialInteractionA), "PreRegisterGroupTalk", Type.EmptyTypes, typeof(RfcAskHook), "ReadyHook", "ReadyOrig");
                Patch(sRfcAnswer, "PreRegisterGroupTalk", Type.EmptyTypes, typeof(RfcAnswerHook), "ReadyHook", "ReadyOrig");
            }
            if (sShlOwner == null || sShlInvalid == null || sShlBefore == null || sShlPrio == null || sShlBehind == null || sShlRecent == null || sShlLong == null || sShlSeen == null || sShlFar == null || sShlTune == null)
                AppliedLog().Add("shylook: not found: a member of LookAtManager");
            else Patch(typeof(LookAtManager), "LookAtPriority", new Type[] { typeof(GameObject), typeof(bool) }, typeof(ShlHook), "PriorityHook", "PriorityOrig");
        }

        // ---- toystay

        // Was: the toy's own lot before the game. Home: the guest's, which a toy gets that he picks up. Table, Place: where it stood, if it stood on something.
        class TtyNote { public GameObject Toy, Table; public Slot Place; public Sim Guest; public Lot Lot, Owner, Was, Home; public Vector3 Pos, Fwd; }
        static readonly List<TtyNote> sTtyNotes = new List<TtyNote>();  // the games going on, never saved

        static TtyNote TtyFind(GameObject toy, Sim guest)
        {
            foreach (TtyNote n in sTtyNotes) if (ReferenceEquals(n.Toy, toy) && ReferenceEquals(n.Guest, guest)) return n;
            return null;
        }

        // Before the game: is this a toy lying on a household's lot, and a Sim from elsewhere who plays by himself (or is not played)? Then remember its place.
        // What the player orders his own Sim to take stays as it was, and so does a guest's own toy.
        static bool TtyStart(Sim a, GameObject toy, bool auto)
        {
            try
            {
                if (a == null || toy == null || toy.InInventory || a.IsSelectable && !auto) return false;
                Lot lot = toy.LotCurrent;
                if (lot == null || lot.Household == null || lot == a.LotHome || lot.Household == a.Household) return false;
                Lot owner = toy.GetOwnerLot();
                if (owner != null && owner == a.LotHome) return false;
                for (int i = sTtyNotes.Count - 1; i >= 0; i--) if (sTtyNotes[i].Toy.HasBeenDestroyed || sTtyNotes[i].Guest.HasBeenDestroyed || ReferenceEquals(sTtyNotes[i].Toy, toy) && ReferenceEquals(sTtyNotes[i].Guest, a)) sTtyNotes.RemoveAt(i);
                TtyNote n = new TtyNote();
                n.Toy = toy; n.Guest = a; n.Lot = lot; n.Owner = owner ?? lot; n.Was = owner; n.Home = a.LotHome; n.Pos = toy.Position; n.Fwd = toy.ForwardVector;
                GameObject table = toy.Parent as GameObject;
                if (table != null) foreach (Slot x in table.GetContainmentSlots()) if (ReferenceEquals(table.GetContainedObject(x), toy)) { n.Table = table; n.Place = x; break; }
                sTtyNotes.Add(n);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTty + 2]++; return false; }
        }

        // After the game, also when it was broken off or the guest was reset. Nothing here waits.
        static void TtyEnd(GameObject toy, Sim guest)
        {
            if (sTtyNotes.Count == 0) return;
            int[] c = PatchCounters();
            try
            {
                TtyNote n = TtyFind(toy, guest);
                if (n == null) return;
                sTtyNotes.Remove(n);
                if (toy.HasBeenDestroyed || !(guest.Inventory != null && guest.Inventory.Contains(toy)) && !TtyStray(n)) return;
                if (!ShortcutOn("toystay")) { c[kTty]++; return; }
                TtyPut(n);
                c[kTty + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTty + 2]++; }
        }

        // The game has just destroyed the toy: nothing to put back.
        static void TtyGone(GameObject toy, Sim guest)
        {
            TtyNote n = TtyFind(toy, guest);
            if (n != null) sTtyNotes.Remove(n);
        }

        // Broken off in mid-game (a reset): the toy is in nobody's pocket, but it already belongs to the guest's home and lies wherever the game left it.
        // A toy he never picked up kept its own lot; one that somebody else has is not his business.
        static bool TtyStray(TtyNote n)
        {
            if (n.Toy.InInventory || n.Toy.GetOwnerLot() != n.Home) return false;
            if (n.Home == null && n.Was == null && n.Toy.InWorld && (n.Toy.Position - n.Pos).LengthSqr() < 0.01f) return false;  // neither has a lot: then only the place tells
            foreach (TtyNote o in sTtyNotes) if (ReferenceEquals(o.Toy, n.Toy) && o.Home == n.Home) return false;  // his housemate still plays with it
            return true;
        }

        static bool TtyBack(TtyNote n)
        {
            if (n.Table == null || n.Table.HasBeenDestroyed || !n.Table.InWorld || n.Table.LotCurrent != n.Lot || n.Table.GetContainedObject(n.Place) != null) return false;
            n.Toy.AddToWorld();
            return n.Toy.ParentToSlot(n.Table, n.Place);
        }

        static void TtyPut(TtyNote n)
        {
            if (n.Guest.Inventory != null && n.Guest.Inventory.Contains(n.Toy))
            {
                n.Guest.Inventory.SetNotInUse(n.Toy);
                n.Guest.Inventory.RemoveByForce(n.Toy);
            }
            else n.Toy.UnParent();
            if (TtyBack(n)) { n.Toy.SetOwnerLot(n.Owner); n.Toy.FadeIn(false); return; }
            Vector3 pos = n.Guest.Position, fwd = n.Guest.ForwardVector;
            if (n.Guest.LotCurrent != n.Lot || !TtySpot(n.Toy, n.Lot, ref pos, ref fwd))
            {
                pos = n.Pos; fwd = n.Fwd;
                if (!TtySpot(n.Toy, n.Lot, ref pos, ref fwd))
                {
                    Household h = n.Lot.Household;
                    if (h != null && h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory != null && h.SharedFamilyInventory.Inventory.TryToAdd(n.Toy)) { PatchCounters()[kTty + 3]++; return; }
                    pos = n.Pos; fwd = n.Fwd;  // where it lay, or on the floor below
                    if (n.Table != null && !n.Table.HasBeenDestroyed) pos.y = n.Table.Position.y;
                }
            }
            n.Toy.SetPosition(pos);
            n.Toy.SetForward(fwd);
            n.Toy.AddToWorld();
            n.Toy.SetOwnerLot(n.Owner);
            n.Toy.FadeIn(false);
        }

        // Free floor near there, as EA's own "put down" for the pet stone looks for it, and on this lot.
        static bool TtySpot(GameObject toy, Lot lot, ref Vector3 pos, ref Vector3 fwd)
        {
            if (!GlobalFunctions.FindGoodLocationNearby(toy, ref pos, ref fwd, 0.35f, GlobalFunctions.FindGoodLocationStrategies.SameLot | GlobalFunctions.FindGoodLocationStrategies.AdjacentRooms
                | GlobalFunctions.FindGoodLocationStrategies.Indoors | GlobalFunctions.FindGoodLocationStrategies.Outdoors, FindGoodLocationBooleans.None)) return false;
            LotLocation at = default(LotLocation);
            return World.GetLotLocation(pos, ref at) == lot.LotId;
        }

        public class TtyAloneHook
        {
            public bool PlayHook()
            {
                HackySack.PlayHacky i = (HackySack.PlayHacky)(object)this;
                TtyStart(i.Actor, i.Target, i.Autonomous);
                return PlayOrig();
            }
            public bool PlayOrig() { return false; } // receives HackySack.PlayHacky.Run (the soccer ball's too)
            public void EndHook()
            {
                HackySack.PlayHacky i = (HackySack.PlayHacky)(object)this;
                EndOrig();
                TtyEnd(i.Target, i.Actor);
            }
            public void EndOrig() { } // receives HackySack.PlayHacky.Cleanup
        }

        public class TtyPairHook
        {
            public bool PlayHook()
            {
                HackySack.PlayHackyWith i = (HackySack.PlayHackyWith)(object)this;
                TtyStart(i.Actor, i.Target, i.Autonomous);
                return PlayOrig();
            }
            public bool PlayOrig() { return false; } // receives HackySack.PlayHackyWith.Run (the soccer ball's too)
            public void EndHook()
            {
                HackySack.PlayHackyWith i = (HackySack.PlayHackyWith)(object)this;
                EndOrig();
                TtyEnd(i.Target, i.Actor);
            }
            public void EndOrig() { } // receives HackySack.PlayHackyWith.Cleanup
        }

        // `this` is PetStone.Play; RunFromInventory is its own.
        public class TtyStoneHook : Interaction<Sim, PetStone>
        {
            protected override bool Run() { return false; } // never used
            public bool PlayHook()
            {
                if (!TtyStart(Actor, Target, Autonomous)) return PlayOrig();
                if (!ShortcutOn("toystay"))
                {
                    bool r = PlayOrig();
                    // EA's last step gives it to him, which destroys it for a Sim who is not played
                    if (r && Actor.IsNPC && !(bool)sTtyDropped.GetValue(this)) PatchCounters()[kTty]++;
                    return r;
                }
                // He picks it up first and plays with what he has in the pocket, as with the hacky sack: then the game never gives it to him a second time.
                if (!Actor.RouteToObjectRadiusAndCheckInUse(Target, 0.7f)) return false;
                Actor.PlaySoloAnimation("a2o_object_genericSwipe_x", true);
                if (Target.HasBeenDestroyed || Target.InInventory || Target.InUse) return false;
                if (!Actor.Inventory.TryToAddTemporary(Target)) return false;
                return RunFromInventory();
            }
            public bool PlayOrig() { return false; } // receives PetStone.Play.Run
            public void EndHook()
            {
                GameObject stone = Target;
                EndOrig();
                if (!(bool)sTtyDropped.GetValue(this)) { TtyEnd(stone, Actor); return; }
                TtyGone(stone, Actor);  // it broke (10 percent)
            }
            public void EndOrig() { } // receives PetStone.Play.Cleanup
        }

        public class TtyPickHook : Interaction<Sim, PlayCatchObject>
        {
            protected override bool Run() { return false; } // never used
            public bool PlayHook()
            {
                TtyStart(Actor, Target, Autonomous);
                bool r = PlayOrig();
                if (!r) TtyEnd(Target, Actor);  // no partner; otherwise the ball is kept for the game that follows
                return r;
            }
            public bool PlayOrig() { return false; } // receives PlayCatchObject.PlayCatchPickUpBall.Run
        }

        static bool TtyWaits(GameObject ball, Sim a, InteractionInstance but)
        {
            if (a.InteractionQueue != null) foreach (InteractionInstance x in a.InteractionQueue.InteractionList) if (!ReferenceEquals(x, but) && ReferenceEquals(x.Target, ball)) return true;
            return false;
        }

        // The question to the partner. When no game follows, the ball goes back now.
        public class TtyAskHook
        {
            public void EndHook()
            {
                PlayCatchSocialInteraction i = (PlayCatchSocialInteraction)(object)this;
                EndOrig();
                if (sTtyNotes.Count == 0) return;
                GameObject ball = i.Ball as GameObject;
                if (ball == null || TtyFind(ball, i.Actor) == null) return;
                if (!TtyWaits(ball, i.Actor, i)) TtyEnd(ball, i.Actor);
            }
            public void EndOrig() { } // receives PlayCatchSocialInteraction.Cleanup
        }

        public class TtyCatchHook
        {
            public void EndHook()
            {
                PlayCatchObject.PlayCatchInteraction i = (PlayCatchObject.PlayCatchInteraction)(object)this;
                PlayCatchObject ball = i.Target;
                Sim a = i.Actor;
                EndOrig();
                if (ball.InInventory) { TtyEnd(ball, a); return; }
                TtyGone(ball, a);  // nobody could take it
            }
            public void EndOrig() { } // receives PlayCatchObject.PlayCatchInteraction.Cleanup
        }

        // ---- sellsculpture

        public class SslHook : Interaction<Sim, SculptingStation>
        {
            protected override bool Run() { return false; } // never used
            public bool SellHook()
            {
                // EA's own walk, with its answer. EA's Run below then has no way to go: the Sim stands there.
                bool sure = Target.HasFinishedSculpture() && ((SslWalk)Bind(typeof(SslWalk), Target, sSslWalk))(Target, Actor) && Target.HasFinishedSculpture();
                if (!sure)
                {
                    bool on = ShortcutOn("sellsculpture");
                    PatchCounters()[on ? kSsl + 1 : kSsl]++;
                    if (on) return false;
                }
                return SellOrig();
            }
            public bool SellOrig() { return false; } // receives SculptingStation.Sell.Run
        }

        // ---- nectartaste

        static readonly List<NectarBottle> sNtsGiven = new List<NectarBottle>();  // bottles on the way to a tasting, never saved

        public class NtsHook : Interaction<Sim, NectarRack>
        {
            protected override bool Run() { return false; } // never used
            public bool TasteHook()
            {
                if (!Actor.IsNPC) return TasteOrig();
                if (!ShortcutOn("nectartaste"))
                {
                    bool r = TasteOrig();
                    if (r) PatchCounters()[kNts]++;
                    return r;
                }
                NectarBottle like = ((NectarRack.TasteNectar)(object)this).Bottle;
                if (!((NtsWalk)Bind(typeof(NtsWalk), Target, sNtsWalk))(Actor) || like == null || !Target.Inventory.Contains(like)) return false;
                NectarBottle b = GlobalFunctions.CreateObjectOutOfWorld("NectarBottle") as NectarBottle;
                if (b == null) return false;
                b.DuplicateData(like);
                BeginCommodityUpdates();
                Target.AnimateGetBottle(Actor, b);
                EndCommodityUpdates(true);
                if (!Actor.Inventory.TryToAddTemporary(b)) { b.Destroy(); return false; }
                for (int i = sNtsGiven.Count - 1; i >= 0; i--) if (sNtsGiven[i].HasBeenDestroyed) sNtsGiven.RemoveAt(i);
                sNtsGiven.Add(b);
                InteractionInstance next = Actor.InteractionQueue.PushAsContinuation(NectarBottle.ServeNectar.TasteSingleton, b, false, GetPriority(), true);
                if (next == null || !Actor.InteractionQueue.HasInteraction(next)) { NtsBack(b, Actor); return false; }
                PatchCounters()[kNts + 1]++;
                return true;
            }
            public bool TasteOrig() { return false; } // receives NectarRack.TasteNectar.Run
        }

        // The tasting is over. A bottle he still has was never opened: it was a copy of the one in the rack, so it goes.
        static void NtsBack(NectarBottle b, Sim a)
        {
            if (b == null || !sNtsGiven.Remove(b)) return;
            try
            {
                if (b.HasBeenDestroyed || a == null || a.Inventory == null || !a.Inventory.Contains(b)) return;
                a.Inventory.RemoveByForce(b);
                b.Destroy();
                PatchCounters()[kNts + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNts + 2]++; }
        }

        public class NtsServeHook
        {
            public void EndHook()
            {
                NectarBottle.ServeNectar i = (NectarBottle.ServeNectar)(object)this;
                EndOrig();
                if (sNtsGiven.Count > 0) NtsBack(i.Target, i.Actor);
            }
            public void EndOrig() { } // receives NectarBottle.ServeNectar.Cleanup
        }

        // ---- foodwaiter

        // Can EA's draw miss? Only with some machines staffed and some not.
        static bool FwaMixed(Sim guest)
        {
            try
            {
                if (guest == null || guest.LotCurrent == null) return false;
                int with = 0, without = 0;
                foreach (FutureFoodSynthesizer f in guest.LotCurrent.GetObjects<FutureFoodSynthesizer>()) if (FutureFoodSynthesizer.IsSynthesizerInUse(f) != null) with++; else without++;
                return with > 0 && without > 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFwa + 2]++; return false; }
        }

        public class FwaHook
        {
            public static bool OrderHook(Sim actor, TableDining target, string text, Recipe recipe, string[] path, Recipe.MealDestination to, Recipe.MealQuantity many, Recipe.MealRepetition again, ChairDining chair)
            {
                bool mixed = FwaMixed(actor);
                for (int n = 0; ; n++)
                {
                    long before = SimClock.TicksAdvanced;
                    if (OrderOrig(actor, target, text, recipe, path, to, many, again, chair))
                    {
                        if (n > 0) PatchCounters()[kFwa + 1]++;
                        return true;
                    }
                    // time has passed: a waiter was found and the order spoken, but he did not take it. Otherwise the draw hit only machines without one: draw again.
                    if (!mixed || SimClock.TicksAdvanced != before) return false;
                    if (!ShortcutOn("foodwaiter")) { PatchCounters()[kFwa]++; return false; }
                    if (n >= 40) return false;
                }
            }
            public static bool OrderOrig(Sim actor, TableDining target, string text, Recipe recipe, string[] path, Recipe.MealDestination to, Recipe.MealQuantity many, Recipe.MealRepetition again, ChairDining chair) { return false; } // receives FutureFoodSynthesizer.SetupWaiterInteraction
        }

        // ---- rideface

        static int sRfcAsked;  // for the check, the last rider who asked: 0 nobody, 1 no chat, 2 a chat with the back turned, 3 face to face

        static Vector3 RfcPlace(Sim s) { return s.RidingPosture == null ? s.Position : s.RidingPosture.Container.Position; }

        // The horse turns on the spot, once. For that it gets EA's own order to stand still for a chat on horseback, but only when it has nothing else to do, and the order is
        // cut loose from the chat as soon as it runs: what happens to the horse then no longer ends the chat. All waiting together is at most 2 Sim minutes, because whoever
        // asked waits only 15 for the answer.
        static void RfcTurn(InteractionInstance i, Sim rider, Sim other, FieldInfo slave)
        {
            int[] c = PatchCounters();
            Sim horse = null;
            MountedSlaveSocialInteraction s = null;
            try
            {
                if (rider == null || other == null || rider.RidingPosture == null || rider.PointIsInVisionCone(RfcPlace(other))) return;
                if (!ShortcutOn("rideface")) { c[kRfc]++; return; }
                horse = rider.RidingPosture.Container as Sim;
                if (horse == null || horse.InteractionQueue == null) return;
                if (slave.GetValue(i) == null)  // else EA has just ridden nearer and the horse stands still already
                {
                    DateAndTime since = SimClock.CurrentTime();
                    while (horse.InteractionQueue.Count > 0) if (!RfcWait(rider, since)) { c[kRfc + 3]++; return; }
                    MountedSlaveSocialInteraction n = MountedSlaveSocialInteraction.SocialSingleton.CreateInstance(rider, horse, i.GetPriority(), i.Autonomous, i.CancellableByPlayer) as MountedSlaveSocialInteraction;
                    if (n == null || !horse.InteractionQueue.AddNext(n)) { c[kRfc + 3]++; return; }
                    s = n;
                    s.RiderInteraction = i;  // EA asks for it when the order begins
                    rider.LoopIdle();
                    since = SimClock.CurrentTime();
                    while (horse.InteractionQueue.RunningInteraction != s) if (!horse.InteractionQueue.HasInteraction(s) || !RfcWait(rider, since)) { c[kRfc + 3]++; return; }
                    s.RiderInteraction = null;
                }
                if (rider.RidingPosture == null) return;
                Route r = horse.CreateRouteTurnToFace(RfcPlace(other));
                r.ExecutionFromNonSimTaskIsSafe = true;
                r.DoRouteFail = false;
                if (!horse.DoRoute(r)) horse.RemoveExitReason(ExitReason.RouteFailed);  // else EA's order for the horse would end the chat
                c[rider.RidingPosture != null && rider.PointIsInVisionCone(RfcPlace(other)) ? kRfc + 1 : kRfc + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRfc + 2]++; }
            finally { if (s != null) RfcLetGo(horse, s); }
        }

        static bool RfcWait(Sim rider, DateAndTime since)
        {
            if (rider.RidingPosture == null || rider.HasExitReason(ExitReason.Default) || SimClock.ElapsedTime(TimeUnit.Minutes, since) > 1f) return false;
            Simulator.Sleep(0u);
            return true;
        }

        // Our order for the horse ends, also when the rider is reset meanwhile. Nothing here waits.
        static void RfcLetGo(Sim horse, MountedSlaveSocialInteraction s)
        {
            s.RiderInteraction = null;
            if (horse.HasBeenDestroyed || horse.InteractionQueue == null) return;
            if (horse.InteractionQueue.RunningInteraction == s) horse.AddExitReason(ExitReason.Finished);
            else if (horse.InteractionQueue.HasInteraction(s)) horse.InteractionQueue.CancelInteraction(s, false);
        }

        public class RfcAskHook
        {
            public bool ReadyHook()
            {
                bool r = ReadyOrig();
                MountedSocialInteractionA i = (MountedSocialInteractionA)(object)this;
                if (r) RfcTurn(i, i.Actor, i.Target, sRfcSlaveA);
                sRfcAsked = r ? i.Actor != null && i.Target != null && i.Actor.PointIsInVisionCone(RfcPlace(i.Target)) ? 3 : 2 : 1;
                return r;
            }
            public bool ReadyOrig() { return false; } // receives MountedSocialInteractionA.PreRegisterGroupTalk
        }

        public class RfcAnswerHook : Interaction<Sim, Sim>
        {
            protected override bool Run() { return false; } // never used
            public bool ReadyHook()
            {
                bool r = ReadyOrig();
                if (r) RfcTurn(this, Actor, Target, sRfcSlaveB);
                return r;
            }
            public bool ReadyOrig() { return false; } // receives Sim.GroupChatBWhileMounted.PreRegisterGroupTalk
        }

        // ---- shylook

        // One Sim's objects are asked one after the other in the same moment, once a minute: what stays the same is read once.
        static LookAtManager sShlMgr;
        static long sShlTick;
        static Sim sShlSim;         // null: this Sim is not Shy
        static ShlOf sShlSeenBy, sShlNear;
        static float sShlLostBehind, sShlLostRecent, sShlNever, sShlTurn;

        static bool ShlShy(LookAtManager m)
        {
            long now = SimClock.TicksAdvanced;
            if (ReferenceEquals(m, sShlMgr) && now == sShlTick) return sShlSim != null;
            sShlMgr = m; sShlTick = now; sShlSim = null;
            Sim s = sShlOwner.GetValue(m) as Sim;
            if (s == null || !s.HasTrait(TraitNames.Shy)) return false;
            sShlSeenBy = (ShlOf)Bind(typeof(ShlOf), m, sShlSeen);
            sShlNear = (ShlOf)Bind(typeof(ShlOf), m, sShlFar);
            sShlLostBehind = (float)sShlBehind.GetValue(null); sShlLostRecent = (float)sShlRecent.GetValue(null); sShlNever = (float)sShlLong.GetValue(null);
            sShlTurn = ((LookAtManager.LookAtTunable)sShlTune.Invoke(m, null)).DotProductThresholdForBehindObjects;
            sShlSim = s;
            return true;
        }

        // What an object is worth to a Sim who is not Shy. gone: it is what he looks at now, and he cannot any more.
        static float ShlWorth(LookAtManager m, Sim me, GameObject o, bool behind, out bool gone)
        {
            bool now = o.ObjectId == m.EnvironmentLookAt;
            gone = false;
            if (ReferenceEquals(o, me)) return 0f;
            if (o.RoomId != me.RoomId || o.Level != me.Level) { gone = now; return 0f; }
            if (me.Posture != null && ReferenceEquals(me.Posture.Container, o)) return 0f;
            bool back = me.GetDotProductToObject(o) < sShlTurn;
            if (now) { gone = back; return 0f; }
            if (back && !behind) return 0f;
            float ago = Math.Min(SimClock.ElapsedTime(TimeUnit.Minutes) - sShlSeenBy(o), sShlNever);
            float worth = o.GetLookAtInterestingness(me) * (back ? 1f - sShlLostBehind : 1f);
            worth = worth * (1f - (1f - ago / sShlNever) * sShlLostRecent) * sShlNear(o);
            // the last one again only after a while, unless it is worth more now
            return o.ObjectId == (ObjectGuid)sShlBefore.GetValue(m) && worth <= Convert.ToSingle(sShlPrio.GetValue(m)) && ago > m.LookAtLengthBeforeTimeDecayInMinutes ? 0f : worth;
        }

        public class ShlHook
        {
            public float PriorityHook(GameObject candidate, bool behind)
            {
                float r = PriorityOrig(candidate, behind);
                if (r != 0f || candidate == null || candidate is Sim) return r;
                try
                {
                    LookAtManager m = (LookAtManager)(object)this;
                    if (!ShlShy(m)) return r;
                    bool gone, on = ShortcutOn("shylook");
                    float worth = ShlWorth(m, sShlSim, candidate, behind, out gone);
                    if (on && gone) sShlInvalid.SetValue(m, true);
                    if (worth <= 0f) return r;
                    PatchCounters()[on ? kShl + 1 : kShl]++;
                    return on ? worth : r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShl + 2]++; return r; }
            }
            public float PriorityOrig(GameObject candidate, bool behind) { return 0f; } // receives LookAtManager.LookAtPriority
        }
    }
}
