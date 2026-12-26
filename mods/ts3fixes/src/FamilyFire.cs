using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;
using Sims3.UI;

namespace Ts3Fixes
{
    // Fires at home and what a family does (docs/12150). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   fireinsurecar   [109800-109802] ON   the fire insurance pays for what burnt, not for what was sold or driven away meanwhile
    //   fireownedlot    [109803-109805] ON   a fire in the family's second house is announced and insured like one at home
    //   firebravepanic  [109806-109808] ON   a brave Sim who goes to put out a burning Sim does not panic first
    //   firesafe        [109809-109811] ON   children and pets leave a burning house; [109815] teleports in view left out
    //   orphanroommate  [109812-109814] OFF  a roommate does not count as the adult who looks after the children
    public static partial class Fixes
    {
        const int kFfrInsure = 109800, kFfrOwned = 109803, kFfrBrave = 109806, kFfrSafe = 109809, kFfrOrphan = 109812, kFfrNoJump = 109815;
        const BindingFlags kFfrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FfrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FfrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FfrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FfrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // What one fire has burnt so far. Kept in memory only: after a load in mid-fire EA's own sum is used at home.
        class FfrLoss
        {
            public bool Home;
            public Household Second;  // the family whose second house burns; it is paid, also when another one is played by then
            public Dictionary<GameObject, int> Burnt = new Dictionary<GameObject, int>(), Windows = new Dictionary<GameObject, int>();
            public List<GameObject> Fading = new List<GameObject>();

            public void Add(GameObject o, int value)
            {
                if (Burnt.ContainsKey(o)) return;
                int whole;
                Burnt[o] = Windows.TryGetValue(o, out whole) ? whole : value;  // a window can be charred, and worth nothing, long before its tile burns down
            }

            public int Sum()
            {
                int sum = 0;
                foreach (KeyValuePair<GameObject, int> p in Burnt) if (FfrLost(p.Key.HasBeenDestroyed, p.Key.Charred, Fading.Contains(p.Key))) sum += p.Value;
                // Windows char by themselves, when their fire is put out, too.
                foreach (KeyValuePair<GameObject, int> p in Windows) if (!Burnt.ContainsKey(p.Key) && !p.Key.HasBeenDestroyed && p.Key.Charred) sum += p.Value;
                return sum;
            }
        }

        delegate List<GameObject> FfrTileFn(ulong lotId, LotLocation location);
        delegate bool FfrBoolFn();
        delegate bool FfrReactFn(GameObject nearest);
        static readonly Dictionary<FireManager, FfrLoss> sFfrLoss = new Dictionary<FireManager, FfrLoss>();
        static readonly FieldInfo sFfrLotId = typeof(Fire).GetField("mLotId", kFfrAll), sFfrPlace = typeof(Fire).GetField("mLotLocation", kFfrAll),
            sFfrPre = typeof(FireManager).GetField("mHouseholdValuePreFire", kFfrAll), sFfrChecked = typeof(FireManager).GetField("mAlertPlayerChecked", kFfrAll),
            sFfrLerp = typeof(FireManager).GetField("kFireNotificationCameraLerp", kFfrAll), sFfrShare = typeof(FireManager).GetField("kPercentOfObjectsCoveredByInsurance", kFfrAll);
        static readonly MethodInfo sFfrPanic = typeof(FireSource.ReactToFire).GetMethod("RunPanicAnimation", kFfrAll), sFfrLoyal = typeof(FireSource.ReactToFire).GetMethod("TryLoyalDogSaving", kFfrAll);
        static FfrTileFn sFfrTile;

        static void ApplyFamilyFire()
        {
            if (ShortcutOn("fireinsurecar") || ShortcutOn("fireownedlot"))
            {
                MethodInfo tile = typeof(Fire).GetMethod("GetObjectsOnFireTile", kFfrAll);
                if (FfrHave("fireinsurecar", tile, "Fire.GetObjectsOnFireTile") && FfrHave("fireinsurecar", sFfrLotId, "Fire.mLotId") && FfrHave("fireinsurecar", sFfrPlace, "Fire.mLotLocation")
                    && FfrHave("fireinsurecar", sFfrPre, "FireManager.mHouseholdValuePreFire") && FfrHave("fireinsurecar", sFfrChecked, "FireManager.mAlertPlayerChecked") && FfrHave("fireownedlot", sFfrShare, "FireManager.kPercentOfObjectsCoveredByInsurance")
                    && FfrHave("fireownedlot", sFfrLerp, "FireManager.kFireNotificationCameraLerp"))
                {
                    sFfrTile = (FfrTileFn)Bind(typeof(FfrTileFn), null, tile);
                    World.OnWorldLoadFinishedEventHandler -= FfrLoaded;
                    World.OnWorldLoadFinishedEventHandler += FfrLoaded;
                    // for fireinsurecar
                    Patch(typeof(Fire), "StateChangeObjects", Type.EmptyTypes, typeof(FfrFireHook), "BurnHook", "BurnOrig");
                    Patch(typeof(Fire), "SemiBurnObjects", Type.EmptyTypes, typeof(FfrFireHook), "SemiHook", "SemiOrig");
                    Patch(typeof(Fire), "Dispose", Type.EmptyTypes, typeof(FfrFireHook), "EndHook", "EndOrig");
                    // for fireownedlot
                    Patch(typeof(FireManager), "NotifyPlayerOfFireOnLot", new Type[] { typeof(Fire), typeof(bool) }, typeof(FfrStartHook), "StartHook", "StartOrig");
                }
            }
            if (ShortcutOn("firebravepanic"))
                Patch(typeof(FireSource.ReactToFire), "TryToExtinguishFire", new Type[] { typeof(bool), typeof(GameObject) }, typeof(FfrBraveHook), "HelpHook", "HelpOrig");
            if (ShortcutOn("firesafe") && FfrHave("firesafe", sFfrPanic, "ReactToFire.RunPanicAnimation") && FfrHave("firesafe", sFfrLoyal, "ReactToFire.TryLoyalDogSaving"))
            {
                Patch(typeof(FireSource.ReactToFire), "Run", Type.EmptyTypes, typeof(FfrReactHook), "ReactHook", "ReactOrig");
                Patch(typeof(Fire.PetRunAwayFromFire), "Run", Type.EmptyTypes, typeof(FfrFleeHook), "FleeHook", "FleeOrig");
            }
            if (ShortcutOn("orphanroommate"))
                Patch(typeof(GrimReaperSituation), "GetHouseholdInfo", null, typeof(FfrHouseHook), "InfoHook", "InfoOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's own sum for a loss: the loss times its share, cut to whole Simoleons, never below zero.
        internal static int FfrPay(int loss, float share) { return loss <= 0 ? 0 : (int)(loss * share); }

        // Is a thing that burnt still lost when the fire is out: not when a spell made it whole again meanwhile.
        internal static bool FfrLost(bool destroyed, bool charred, bool fading) { return destroyed || charred || fading; }

        // Does somebody who looks after the children count: not when he is the family's roommate.
        internal static bool FfrCarer(bool teenOrUp, bool alive, bool roommate) { return teenOrUp && alive && !roommate; }

        // A place for the jump at the end of a failed way: only when neither the pet nor the place is in view.
        internal static bool FfrMayJump(bool petSeen, bool placeUnseen) { return !petSeen && placeUnseen; }

        // ---- fireinsurecar, fireownedlot ---------------------------------------------------------------------------------

        static void FfrLoaded(object sender, EventArgs e) { sFfrLoss.Clear(); }

        // The family being played, when this is its second house; else null.
        static Household FfrSecondHouse(Lot lot)
        {
            Household owner = lot.Household == null && lot.IsResidentialLot ? lot.EffectiveHousehold : null;
            return owner != null && owner.IsActive ? owner : null;
        }

        static FfrLoss FfrNew(Lot lot, bool home, Household second)
        {
            FfrLoss l = new FfrLoss { Home = home, Second = second };
            if (home || second != null)
                foreach (Windows w in lot.GetObjects<Windows>()) if (!w.Charred) l.Windows[w] = w.Value;
            return l;
        }

        static FfrLoss FfrOf(Fire f, out FireManager m)
        {
            Lot lot = LotManager.GetLot((ulong)sFfrLotId.GetValue(f));
            m = lot == null ? null : lot.FireManager;
            FfrLoss l = null;
            if (m == null || sFfrLoss.TryGetValue(m, out l)) return l;
            // A second house after a load in mid-fire: EA keeps no sum for it, so what burns from here on counts.
            Household owner = m.EmergencyFireSituation == FireManager.FireSituationTypes.None ? FfrSecondHouse(lot) : null;
            if (owner != null) sFfrLoss[m] = l = FfrNew(lot, false, owner);
            return l;
        }

        // An object and all that stands on it or lies in it, with the value from before the fire.
        static void FfrAdd(Dictionary<GameObject, int> to, GameObject o)
        {
            if (o == null || o is Sim || o is PlumbBob || to.ContainsKey(o)) return;
            to[o] = o.Value;
            foreach (GameObject c in o.GetContainedObjectList<GameObject>(o.GetContainmentSlots())) FfrAdd(to, c);
        }

        // The bodies of FfrFireHook's work are apart from the hooks: a hook's frame can be saved asleep in EA's method, so it must
        // hold no FfrLoss and no enumerator. The loss is looked up again by its FireManager afterwards.
        static void FfrBurnBefore(Fire f, out FireManager m, out Dictionary<GameObject, int> had)
        {
            m = null;
            had = null;
            try
            {
                if (FfrOf(f, out m) == null) return;
                had = new Dictionary<GameObject, int>();
                foreach (GameObject o in sFfrTile((ulong)sFfrLotId.GetValue(f), (LotLocation)sFfrPlace.GetValue(f))) FfrAdd(had, o);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfrInsure + 2]++; }
        }

        static void FfrBurnAfter(FireManager m, Dictionary<GameObject, int> had)
        {
            try
            {
                // What EA puts back later (public rooms, emergencies) is neither gone nor charred here.
                FfrLoss l;
                if (had != null && sFfrLoss.TryGetValue(m, out l))
                    foreach (KeyValuePair<GameObject, int> p in had)
                        if (p.Key.HasBeenDestroyed || p.Key.Charred) l.Add(p.Key, p.Value);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfrInsure + 2]++; }
        }

        static void FfrSemi(Fire f)
        {
            try
            {
                FireManager m;
                FfrLoss l = FfrOf(f, out m);
                if (l != null)
                    foreach (GameObject o in sFfrTile((ulong)sFfrLotId.GetValue(f), (LotLocation)sFfrPlace.GetValue(f)))
                    {
                        if (!(o is ISemiBurnable)) continue;
                        Dictionary<GameObject, int> had = new Dictionary<GameObject, int>();
                        FfrAdd(had, o);
                        foreach (KeyValuePair<GameObject, int> p in had)
                            if (p.Key != o) { l.Add(p.Key, p.Value); l.Fading.Add(p.Key); }
                    }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfrInsure + 2]++; }
        }

        // True when this is the last fire of its lot.
        static bool FfrEndBefore(Fire f, out FireManager m)
        {
            m = null;
            bool last = false;
            try
            {
                FfrLoss l = FfrOf(f, out m);
                last = m != null && m.FireCount == 1;
                if (last && l != null) FfrSettle(m, l);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfrInsure + 2]++; }
            return last;
        }

        static void FfrEndAfter(FireManager m)
        {
            FfrLoss l;
            sFfrLoss.TryGetValue(m, out l);
            sFfrLoss.Remove(m);
            try { if (l != null && l.Second != null) FfrPaySecond(l); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfrOwned + 2]++; }
        }

        public class FfrFireHook
        {
            public void BurnHook()
            {
                FireManager m;
                Dictionary<GameObject, int> had;
                FfrBurnBefore((Fire)(object)this, out m, out had);
                BurnOrig();
                FfrBurnAfter(m, had);
            }
            public void BurnOrig() { }

            // The pots on a burning stove fade out and are removed later, so they count now.
            public void SemiHook()
            {
                FfrSemi((Fire)(object)this);
                SemiOrig();
            }
            public void SemiOrig() { }

            public void EndHook()
            {
                FireManager m;
                bool last = FfrEndBefore((Fire)(object)this, out m);
                EndOrig();
                if (last && m.FireCount == 0) FfrEndAfter(m);
            }
            public void EndOrig() { }
        }

        // EA pays (value at the start - value now) x its share. The value at the start is set so that this difference is what burnt.
        static void FfrSettle(FireManager m, FfrLoss l)
        {
            Lot lot = m.FireSource == null ? null : m.FireSource.LotCurrent;
            Household h = lot == null ? null : lot.Household;
            if (h == null) return;
            float share = (float)sFfrShare.GetValue(null);
            int now = h.NetWorthOfHouseholdObjects, sum = l.Home ? l.Sum() : 0;
            if (FfrPay((int)sFfrPre.GetValue(m) - now, share) == FfrPay(sum, share) || !FfrTry("fireinsurecar", kFfrInsure)) return;
            sFfrPre.SetValue(m, now + sum);
            FfrDone((int)sFfrPre.GetValue(m) - now == sum, kFfrInsure);
        }

        static void FfrPaySecond(FfrLoss l)
        {
            Household h = l.Second;
            int pay = FfrPay(l.Sum(), (float)sFfrShare.GetValue(null));
            if (pay <= 0 || !FfrTry("fireownedlot", kFfrOwned)) return;
            int had = h.FamilyFunds;
            StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString("Gameplay/Fire:FireInsurance", pay), StyledNotification.NotificationStyle.kGameMessagePositive));
            h.ModifyFamilyFunds(pay);
            FfrDone(h.FamilyFunds > had, kFfrOwned);
        }

        // Apart from FfrStartHook: the calls below may wait, so no FfrLoss is in a local or stack slot across them.
        static bool FfrStartLoss(FireManager m, Lot lot)
        {
            bool none = m.EmergencyFireSituation == FireManager.FireSituationTypes.None;
            FfrLoss l = FfrNew(lot, none && lot.Household != null && lot.Household.IsActive, none ? FfrSecondHouse(lot) : null);
            sFfrLoss[m] = l;
            return l.Second != null;
        }

        static void FfrStartTell(FireManager m, Fire fire, bool isLeafPileFire)
        {
            Lot lot = fire.LotCurrent;
            if (!FfrStartLoss(m, lot) || isLeafPileFire || !FfrTry("fireownedlot", kFfrOwned)) return;
            string text = Localization.LocalizeString("Gameplay/Fire:FireStart");
            if (Camera.CameraTargetWithInLot(lot)) StyledNotification.Show(new StyledNotification.Format(text, StyledNotification.NotificationStyle.kGameMessageNegative));
            else Camera.CameraNotification.ShowNotificationAndFocusToPoint(ObjectGuid.InvalidObjectGuid, text, fire.DisplayPosition, (Camera.LerpParams)sFfrLerp.GetValue(null), fire.Level);
            Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Normal, Sims3.Gameplay.Gameflow.SetGameSpeedContext.Gameplay);
            FfrDone(true, kFfrOwned);
        }

        public class FfrStartHook
        {
            public void StartHook(Fire fire, bool isLeafPileFire)
            {
                FireManager m = (FireManager)(object)this;
                bool first = false;
                try { first = !(bool)sFfrChecked.GetValue(m); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfrOwned + 2]++; }
                StartOrig(fire, isLeafPileFire);
                if (!first) return;
                try { FfrStartTell(m, fire, isLeafPileFire); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfrOwned + 2]++; }
            }
            public void StartOrig(Fire fire, bool isLeafPileFire) { }
        }

        // ---- firebravepanic ----------------------------------------------------------------------------------------------

        public class FfrBraveHook
        {
            public bool HelpHook(bool actorIsFirefighter, GameObject nearestObjectOnFire)
            {
                try
                {
                    Sim a = ((FireSource.ReactToFire)(object)this).Actor;
                    if ((actorIsFirefighter || a.IsBrave || FfrProtected(a)) && !FfrWand(a, nearestObjectOnFire))
                    {
                        List<Sim> burning = a.LotCurrent.GetObjects<Sim>(FirefighterSituation.IsSimOnFireAndNotBeingHelped);
                        // EA's "flag = !PushExtinguishSim(...)" the right way round: he is on his way, so no panic and no other fire first
                        if (burning.Count > 0 && FfrTry("firebravepanic", kFfrBrave) && Fire.PushExtinguishSim(a, burning[0]))
                        {
                            FfrDone(a.InteractionQueue.HasInteractionOfType(Sim.ExtinguishSim.Singleton), kFfrBrave);
                            return true;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfrBrave + 2]++; }
                return HelpOrig(actorIsFirefighter, nearestObjectOnFire);
            }
            public bool HelpOrig(bool actorIsFirefighter, GameObject nearestObjectOnFire) { return false; }
        }

        static bool FfrProtected(Sim a)
        {
            if (!a.BuffManager.HasElement(BuffNames.SomeoneToWatchOverMe)) return false;
            foreach (Sim s in a.LotCurrent.GetSims()) if (s != a && s.BuffManager.HasElement(BuffNames.PromiseToProtect)) return true;
            return false;
        }

        // EA asks for the ice blast first.
        static bool FfrWand(Sim a, GameObject fire)
        {
            if (!(fire is Fire)) return false;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(MagicWand.CastIceBlastTerrain.Singleton, fire), a, new InteractionPriority(InteractionPriorityLevel.Fire, 5f), false, true);
            GreyedOutTooltipCallback g = null;
            return InteractionDefinitionUtilities.IsPass(MagicWand.CastIceBlastTerrain.Singleton.Test(ref p, ref g));
        }

        // ---- firesafe ----------------------------------------------------------------------------------------------------

        // The nearest fire when it burns indoors and is one to leave the house for, else null (EA's reaction).
        static Fire FfrIndoorFire(FireSource source, Sim a)
        {
            if (source == null || source.EmergencyFireType != FireManager.FireSituationTypes.None || FirefighterSituation.IsSimOnFire(a)) return null;
            Lot lot = source.LotCurrent;
            if (lot == null || a.LotCurrent != lot || lot.FireManager == null || lot.FireManager.HasOnlyLeafPileFires()) return null;
            Fire f = GlobalFunctions.GetClosestObject(new List<Fire>(lot.GetObjects<Fire>()), a) as Fire;
            return f == null || f.IsOutside ? null : f;
        }

        // Children who fight the fire, faint at it or are led out by the dog keep EA's reaction.
        static bool FfrChild(Sim a)
        {
            return a.IsHuman && a.SimDescription.Child && !a.IsBrave && !a.HasTrait(TraitNames.Coward) && !a.TraitManager.HasElement(TraitNames.Daredevil) && !a.TraitManager.HasElement(TraitNames.ImmuneToFire)
                && !a.BuffManager.HasAnyElement(BuffNames.OddlyPowerful, BuffNames.Blizzard, BuffNames.SomeoneToWatchOverMe) && !a.SimDescription.IsMummy && !a.Motives.HasMotive(CommodityKind.SavedByDogFromFire);
        }

        static bool FfrPet(Sim a) { return a.IsADogSpecies || a.IsCat || a.IsHorse && !a.IsUnicorn; }

        public class FfrReactHook
        {
            public bool ReactHook()
            {
                bool started = false;
                try
                {
                    FireSource.ReactToFire r = (FireSource.ReactToFire)(object)this;
                    Sim a = r.Actor;
                    bool child = FfrChild(a), pet = !child && FfrPet(a) && !a.IsOutside;
                    Fire f = child || pet ? FfrIndoorFire(r.Target as FireSource, a) : null;
                    if (f != null && FfrTry("firesafe", kFfrSafe))
                    {
                        started = true;
                        r.Hidden = false;
                        if (pet) return FfrPetOut(r, a, f);
                        int done = FfrChildOut(r, a, f);
                        if (done >= 0) return done == 1;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfrSafe + 2]++; if (started) return false; }
                return ReactOrig();
            }
            public bool ReactOrig() { return false; }
        }

        static bool FfrPetOut(FireSource.ReactToFire r, Sim a, Fire f)
        {
            if (a.InteractionQueue.HasInteractionOfType(Fire.PetRunAwayFromFire.Singleton)) return true;  // on his way already
            if (a.IsADogSpecies && ((FfrReactFn)Bind(typeof(FfrReactFn), r, sFfrLoyal))(f)) { FfrDone(true, kFfrSafe); return true; }
            bool ok = a.InteractionQueue.AddNext(Fire.PetRunAwayFromFire.Singleton.CreateInstance(f, a, Fire.PetFireReactionPriority, false, true));
            FfrDone(ok, kFfrSafe);
            return ok;
        }

        // 1 / 0 = the result of the reaction, -1 = no way out: EA's reaction.
        static int FfrChildOut(FireSource.ReactToFire r, Sim a, Fire f)
        {
            Lot lot = f.LotCurrent;
            if (r.ShouldRequestWalkStyle) lot.FireManager.ReactingToFire(a);
            else r.RequestWalkStyle(Sim.WalkStyle.Run);
            if (!a.IsOutside)
            {
                Door door = null;
                if (!lot.RouteToFrontDoorOrMailbox(a, Sim.MinDistanceFromDoorWhenVisiting, 5f, ref door, true)) return a.HasExitReason(ExitReason.Canceled | ExitReason.HigherPriorityNext) ? 0 : -1;
            }
            FfrDone(a.IsOutside, kFfrSafe);
            a.RouteTurnToFace(f.Position);
            EventTracker.SendEvent(EventTypeId.kWasInvolvedInAFire, a);
            return ((FfrBoolFn)Bind(typeof(FfrBoolFn), r, sFfrPanic))() ? 1 : 0;  // stays out there until the fire is out, as EA's own reaction does beside it
        }

        // EA's flight with another end: EA jumps the pet to a safe place whenever a way fails or is broken off, in view too.
        public class FfrFleeHook
        {
            public bool FleeHook()
            {
                bool on = false;
                try { on = ShortcutOn("firesafe"); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfrSafe + 2]++; }
                return on ? FfrFlee((Fire.PetRunAwayFromFire)(object)this) : FleeOrig();
            }
            public bool FleeOrig() { return false; }
        }

        static bool FfrFlee(Fire.PetRunAwayFromFire r)
        {
            Sim a = r.Actor;
            Lot lot = a.LotCurrent;
            if (lot == null) return false;
            bool ok = true;
            Vector3 pt;
            r.RequestWalkStyle(Sim.WalkStyle.PetRun);
            if (!a.IsOutside)
            {
                pt = lot.GetRandomPosition(false, true, TerrainType.LotTerrain | TerrainType.LotFloor);
                if (r.SimToBeSaved != null) FfrLead(r.SimToBeSaved, pt);
                ok = a.RouteToPointRadius(pt, 0.5f);
                Door door = null;
                if (!ok && !FfrBroken(a)) ok = lot.RouteToFrontDoorOrMailbox(a, Sim.MinDistanceFromDoorWhenVisiting, 5f, ref door, true);  // the random spot was shut off
            }
            else if (a.Level == r.Target.Level)
            {
                RadialRangeDestination d = new RadialRangeDestination();
                d.mCenterPoint = r.Target.Position;
                d.mFacingPreference = RouteOrientationPreference.AwayFromObject;
                d.mfMinRadius = Fire.PetRunAwayFromFire.kRunAwayDistances[0];
                d.mfMaxRadius = Fire.PetRunAwayFromFire.kRunAwayDistances[1];
                d.ScoreFunctionWeights[1] = 1f;
                Route route = a.CreateRoute();
                route.AddDestination(d);
                route.Plan();
                ok = a.DoRoute(route);
            }
            r.ClearRequestedWalkStyles();
            if (ok) return true;
            Vector3 fwd;
            if (FfrBroken(a) || !a.AttemptToFindSafeLocation(true, out pt, out fwd)) return false;
            if (!FfrMayJump(UcOnScreen(a.ObjectId), UfGoalUnseen(pt))) { PatchCounters()[kFfrNoJump]++; return false; }
            Terrain.Teleport(a, pt);
            return true;
        }

        static bool FfrBroken(Sim a) { return a.HasExitReason(ExitReason.Canceled | ExitReason.HigherPriorityNext); }

        // EA's lines for the Sim a loyal dog leads out.
        static void FfrLead(Sim s, Vector3 pt)
        {
            Terrain.GoHere go = Terrain.GoHere.GetSingleton(s, pt).CreateInstance(Terrain.Singleton, s, Fire.PetFireReactionPriority, false, true) as Terrain.GoHere;
            go.SetDestination(pt, false);
            go.CurrentWalkStyle = Sim.WalkStyle.Run;
            s.InteractionQueue.Add(go);
            if (s.Motives.HasMotive(CommodityKind.SavedByDogFromFire)) s.Motives.SetMax(CommodityKind.SavedByDogFromFire);
            else s.Motives.CreateMotive(CommodityKind.SavedByDogFromFire);
        }

        // ---- orphanroommate ----------------------------------------------------------------------------------------------

        public class FfrHouseHook
        {
            public static void InfoHook(Household household, out bool teenOrUpInHousehold, out bool childInHousehold, out bool teenOrUpAtHome, out bool childAtHome, out bool petInHousehold)
            {
                InfoOrig(household, out teenOrUpInHousehold, out childInHousehold, out teenOrUpAtHome, out childAtHome, out petInHousehold);
                try
                {
                    if (!teenOrUpInHousehold || !childInHousehold && !petInHousehold) return;
                    bool any = false, home = false;
                    foreach (SimDescription d in household.AllSimDescriptions)
                    {
                        if (d.IsPet || !FfrCarer(d.TeenOrAbove, d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost, Household.RoommateManager.IsNPCRoommate(d))) continue;
                        any = true;
                        Sim s = d.CreatedSim;
                        if (s != null && s.LotCurrent == s.LotHome) home = true;
                    }
                    if (any == teenOrUpInHousehold && home == teenOrUpAtHome || !FfrTry("orphanroommate", kFfrOrphan)) return;
                    teenOrUpInHousehold = any;
                    teenOrUpAtHome = home;
                    FfrDone(true, kFfrOrphan);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfrOrphan + 2]++; }
            }
            public static void InfoOrig(Household household, out bool teenOrUpInHousehold, out bool childInHousehold, out bool teenOrUpAtHome, out bool childAtHome, out bool petInHousehold)
            {
                teenOrUpInHousehold = childInHousehold = teenOrUpAtHome = childAtHome = petInHousehold = false;
            }
        }
    }
}
