using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // docs/12748, four switches, all ON by default. No tuning change, nothing new in a save.
    // petfirecalm: a fire calls every pet within 65 m every 3 minutes. A pet that is safe outside only looks at it and goes back, but the call cancels its meal or sleep
    //   each time. Here: once per fire while it stays outside and at least 10 m from the nearest flame. Inside, nearer or burning it reacts as before, and a loyal dog while there is a Sim it can save.
    //   Unicorns have their own reaction.
    // horsefireyard: a startled pet plans its flight around the fire's own position, on the fire's floor. From the yard there is often no way up there, and it panics on
    //   the same spot. Here: the same flight on the pet's own floor. Fire.PetRunAwayFromFire asks for the same floor too. Works beside firesafe (FamilyFire.cs), which leads pets out of the house.
    // lasttoilet: our bathroomwait passed over a clogged toilet even where the lot has no working one. The game lets Sims use it.
    // flathorse: the unicorn's invitation and the adoption of a wild horse do not look at the home. Buying and adopting a horse do: no horses in a flat.
    public static partial class Fixes
    {
        const int kPafCalm = 124730;  // calls that broke off a safe pet again (off) / left out (on) / errors
        const int kPafYard = 124740;  // flights from a fire on another floor the game's way (off) / on the pet's own floor (on) / errors
        const int kPafToilet = 124750;  // clogged toilets passed over where nothing else works (off) / taken into account (on) / errors
        const int kPafFlat = 124760;  // horses allowed into a flat (off) / refused (on) / errors

        static readonly FieldInfo sPafRing = typeof(Sim.PetStartle).GetField("kRunAwayDistances", kStaticAll);
        static readonly Dictionary<ulong, WeakReference> sPafReacted = new Dictionary<ulong, WeakReference>();  // pet -> the fire it has reacted to; fires that are out are dropped
        static readonly Dictionary<ulong, bool> sPafToiletSeen = new Dictionary<ulong, bool>();  // Sim and toilet already counted

        static void ApplyPetsAndFire()
        {
            Patch(typeof(FireSource), "FireReaction", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(PafFireHook), "FireHook", "FireOrig");
            if (sPafRing == null) AppliedLog().Add("horsefireyard: not found: PetStartle.kRunAwayDistances");
            else Patch(typeof(Sim.PetStartle), "Run", Type.EmptyTypes, typeof(PafStartleHook), "RunHook", "RunOrig");
            Patch(typeof(SocialTest), "UnicornInviteTest", null, typeof(PafFlatHook), "InviteHook", "InviteOrig");
            Patch(typeof(SocialTest), "AdoptWildHorseProceduralTest", null, typeof(PafFlatHook), "AdoptHook", "AdoptOrig");
        }

        // ---- petfirecalm ----

        // The game's own safe distance (10 m), never less.
        static float PafSafe() { return Math.Max(10f, Fire.PetRunAwayFromFire.kRunAwayDistances[0]); }

        // The flame the game's reaction would look at: the nearest fire of the burning lot, else the nearest burning Sim there.
        static GameObject PafNearest(FireSource fire, Sim s, out float best)
        {
            best = float.MaxValue;
            GameObject near = null;
            Lot lot = fire.LotCurrent;
            if (lot == null) { best = 0f; return null; }
            Fire[] flames = lot.GetObjects<Fire>();
            foreach (Fire f in flames)
            {
                float d = f == null || f.HasBeenDestroyed ? float.MaxValue : s.GetDistanceToObject(f);
                if (d < best) { best = d; near = f; }
            }
            if (flames.Length == 0)
                foreach (Sim o in lot.GetSims())
                {
                    float d = FirefighterSituation.IsSimOnFire(o) ? s.GetDistanceToObject(o) : float.MaxValue;
                    if (d < best) { best = d; near = o; }
                }
            return near;
        }

        // ReactToFire.TryLoyalDogSaving: a loyal dog barks a Sim out of the burning room from any distance. Is there one for it now?
        static bool PafCanSave(Sim dog, GameObject flame)
        {
            if (flame == null || flame.IsOutside || flame.LotCurrent == null || !dog.TraitManager.HasElement(TraitNames.LoyalPet) || !(dog.SimDescription.IsADogSpecies)) return false;
            if (flame is Sim) return true;
            List<Sim> there = flame.LotCurrent.GetObjectsInRoom<Sim>(flame.RoomId);
            if (there == null) return false;
            foreach (Sim o in there) if (o != null && o != dog && o.IsHuman && o.SimDescription.ChildOrAbove) return true;
            return false;
        }

        // 0 = not a case for us, 1 = a pet outside that may react, 2 = it has reacted to this fire, is safe and has nobody to save.
        static int PafPulse(FireSource fire, Sim s)
        {
            try
            {
                if (s == null || s.InteractionQueue == null || !FfrPet(s)) return 0;
                ulong id = s.ObjectId.Value;
                if (!s.IsOutside) { sPafReacted.Remove(id); return 0; }
                if (FirefighterSituation.IsSimOnFire(s) || s.InteractionQueue.HasInteractionOfType(FireSource.ReactToFire.Singleton)) return 0;
                WeakReference w;
                if (!sPafReacted.TryGetValue(id, out w) || !object.ReferenceEquals(w.Target, fire)) return 1;
                float far;
                GameObject flame = PafNearest(fire, s, out far);
                return far < PafSafe() ? 1 : PafCanSave(s, flame) ? 0 : 2;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPafCalm + 2]++; return 0; }
        }

        static void PafMark(FireSource fire, Sim s, bool again)
        {
            try
            {
                if (!s.InteractionQueue.HasInteractionOfType(FireSource.ReactToFire.Singleton)) return;
                if (again) { PatchCounters()[kPafCalm]++; return; }
                List<ulong> gone = new List<ulong>();
                foreach (KeyValuePair<ulong, WeakReference> e in sPafReacted)
                {
                    FireSource f = e.Value.Target as FireSource;
                    if (f == null || f.HasBeenDestroyed) gone.Add(e.Key);
                }
                foreach (ulong id in gone) sPafReacted.Remove(id);
                sPafReacted[s.ObjectId.Value] = new WeakReference(fire);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPafCalm + 2]++; }
        }

        public class PafFireHook
        {
            public void FireHook(Sim s, ReactionBroadcaster broadcaster)
            {
                if (FpPulse((FireSource)(object)this, s)) { FpDry(s); return; }  // people: FirePeople.cs (docs/12795)
                int state = PafPulse((FireSource)(object)this, s);
                if (state == 2 && ShortcutOn("petfirecalm")) { PatchCounters()[kPafCalm + 1]++; return; }
                FireOrig(s, broadcaster);
                FpMark((FireSource)(object)this, s);
                if (state > 0) PafMark((FireSource)(object)this, s, state == 2);
            }
            public void FireOrig(Sim s, ReactionBroadcaster broadcaster) { } // receives FireSource.FireReaction
        }

        // ---- horsefireyard ----

        // The startle whose flight we take over, else null. One tied to a post is untied first and starts again.
        static Sim.PetStartle.Definition PafOtherFloor(Sim.PetStartle p)
        {
            try
            {
                Sim.PetStartle.Definition d = p.InteractionDefinition as Sim.PetStartle.Definition;
                Sim a = p.Actor;
                if (d == null || !d.ShouldRunAwayAfter || a == null || a.Posture is TiedToPost || !a.IsOutside || p.Target == null || p.Target.Level == a.Level) return null;
                if (!(p.Target is Fire) && !(p.Target is Sim && FirefighterSituation.IsSimOnFire((Sim)p.Target))) return null;
                if (!ShortcutOn("horsefireyard")) { PatchCounters()[kPafYard]++; return null; }
                return d;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPafYard + 2]++; return null; }
        }

        // The game's flight (Sim.PetStartle.Run) around this point.
        static Route PafRoute(Sim a, Vector3 fire, float height)
        {
            float[] ring = (float[])sPafRing.GetValue(null);
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = new Vector3(fire.x, height, fire.z);
            d.mFacingPreference = RouteOrientationPreference.AwayFromObject;
            d.mfMinRadius = ring[0];
            d.mfMaxRadius = ring[1];
            d.mConeVector = a.Position - d.mCenterPoint;
            d.mfConeAngle = (float)Math.PI / 2f;
            d.ScoreFunctionWeights[1] = 1f;
            Route r = a.CreateRoute();
            r.AddDestination(d);
            r.Plan();
            return r;
        }

        static void PafFlee(Sim.PetStartle p)
        {
            try
            {
                Sim a = p.Actor;
                if (p.Target == null) return;
                p.RequestWalkStyle(a.IsDeer ? Sim.WalkStyle.StartleRun : Sim.WalkStyle.PetRun);
                Route r = PafRoute(a, p.Target.Position, a.Position.y);
                if (r.PlanResult.Succeeded()) PatchCounters()[kPafYard + 1]++;
                else r = PafRoute(a, p.Target.Position, p.Target.Position.y);  // no way on its own floor: the game's flight
                a.DoRoute(r);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPafYard + 2]++; }
        }

        public class PafStartleHook
        {
            public bool RunHook()
            {
                Sim.PetStartle.Definition d = PafOtherFloor((Sim.PetStartle)(object)this);
                if (d == null) return RunOrig();
                bool ok;
                d.ShouldRunAwayAfter = false;  // the game's part without its flight; each startle has a definition of its own
                try { ok = RunOrig(); }
                finally { d.ShouldRunAwayAfter = true; }
                PafFlee((Sim.PetStartle)(object)this);
                return ok;
            }
            public bool RunOrig() { return false; } // receives Sim.PetStartle.Run
        }

        // ---- lasttoilet ----

        static bool PafWorks(GameObject o, Lot home) { return o != null && !o.HasBeenDestroyed && o.InWorld && o.LotCurrent == home && (o.Repairable == null || !o.Repairable.Broken); }

        // For bathroomwait, asked about a broken object only: may this clogged toilet be considered? Yes when nothing on the lot works and the game lets this Sim use it.
        // A working toilet that is only busy or locked still counts as working.
        static bool PafLastToilet(GameObject o, Sim s, Lot home)
        {
            try
            {
                Toilet t = o as Toilet;
                if (t == null || s == null || home == null) return false;
                foreach (Toilet other in home.GetObjects<Toilet>()) if (PafWorks(other, home)) return false;
                foreach (AllInOneBathroom other in home.GetObjects<AllInOneBathroom>()) if (PafWorks(other, home)) return false;
                string use;
                if (BwUse(t, s, out use) == null) return false;
                bool on = ShortcutOn("lasttoilet");
                ulong key = t.ObjectId.Value * 31 + s.ObjectId.Value * 2 + (on ? 1ul : 0ul);
                if (!sPafToiletSeen.ContainsKey(key))  // asked every few seconds: one count for one Sim and toilet
                {
                    if (sPafToiletSeen.Count >= 64) sPafToiletSeen.Clear();
                    sPafToiletSeen[key] = true;
                    PatchCounters()[on ? kPafToilet + 1 : kPafToilet]++;
                }
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPafToilet + 2]++; return false; }
        }

        // For bathroomwait's log lines: goes behind the name of the toilet order.
        static string PafClogged(GameObject o) { return o is Toilet && o.Repairable != null && o.Repairable.Broken ? ", clogged, no other works" : ""; }

        // ---- flathorse ----

        // After the game has said yes: does the family live in a flat? Then its refusal from buying and adopting a horse.
        static bool PafFlatNo(Sim actor, ref GreyedOutTooltipCallback cb)
        {
            try
            {
                Lot home = actor.LotHome;
                if (home == null || !home.HasVirtualResidentialSlots) return false;
                if (!ShortcutOn("flathorse")) { PatchCounters()[kPafFlat]++; return false; }
                cb = InteractionInstance.CreateTooltipCallback(PetAdoption.LocalizeString(actor.IsFemale, "CannotAdoptHorse"));
                PatchCounters()[kPafFlat + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPafFlat + 2]++; return false; }
        }

        public class PafFlatHook
        {
            public static bool InviteHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return InviteOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback) && !PafFlatNo(actor, ref greyedOutTooltipCallback);
            }
            public static bool InviteOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.UnicornInviteTest
            public static bool AdoptHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return AdoptOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback) && !PafFlatNo(actor, ref greyedOutTooltipCallback);
            }
            public static bool AdoptOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.AdoptWildHorseProceduralTest
        }
    }
}
