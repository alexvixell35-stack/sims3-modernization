using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // petfix_force (repros littledoggreet-force, littledoggrowl-force, feedtreatskittish-force, horsesleepspot-force, horsemountltr-force,
    // horsethrowrider-force; docs/2038). A fresh pet joins the active household for the test, so the hh twins decide: both are set.
    //   {op: "setup", fix}    the pet (little dog indoors beside a household Sim; horse outdoors beside it, or for horsesleepspot a
    //                         SimDescription only), with the traits and the liking that split EA's rule from the fixed one.
    //   {op: "mount"}         horsemountltr, horsethrowrider: queues EA's Mount for the Sim on the horse; wait before trigger / read.
    //   {op: "mounted"}       settled: the Sim rides, or EA's Mount is over (refused).
    //   {op: "trigger"}       EA's own method, called directly (the hook runs), as often as its dice need; counts what EA did.
    //   {op: "read"}          line "<fix> force (switch off|on): ...; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG".
    //   {op: "release"}       resets Sim and horse (off the mount) before undo.
    //   {op: "undo"}          takes the pet out of the household and the world.
    public static partial class Handlers
    {
        static void RegisterForcePetMore()
        {
            Dispatcher.Register("petfix_force", ForcePetFix);
        }

        delegate void FmVoid();
        static string sFmFix;
        static SimDescription sFmPet;
        static Sim sFmHost;
        static int[] sFmBase, sFmAfter;
        static int sFmHits, sFmCalls;
        static string sFmNote = "";

        static int FmWouldSlot(string fix)
        {
            switch (fix)
            {
                case "horsethrowrider": return 22920;
                case "horsemountltr": return 22924;
                case "horsesleepspot": return 22927;
                case "littledoggreet": return 22934;
                case "littledoggrowl": return 22937;
                case "feedtreatskittish": return 22943;
            }
            throw new McpException("petfix_force: fix horsethrowrider|horsemountltr|horsesleepspot|littledoggreet|littledoggrowl|feedtreatskittish");
        }

        static void FmUndo()
        {
            SimDescription d = sFmPet;
            sFmPet = null; sFmHost = null; sFmBase = null; sFmAfter = null; sFmFix = null; sFmHits = sFmCalls = 0; sFmNote = "";
            if (d == null) return;
            if (d.CreatedSim != null) d.CreatedSim.Destroy();
            if (d.Household != null) d.Household.Remove(d);
            d.Dispose();
        }

        static void FmTrait(SimDescription d, TraitNames t)
        {
            if (!d.TraitManager.HasElement(t)) d.TraitManager.AddElement(t);
            if (!d.TraitManager.HasElement(t)) throw new McpException("petfix_force: the pet did not take the trait " + t);
        }

        static void FmLiking(SimDescription a, SimDescription b, float v)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.SetLiking(v);
            if (Math.Abs(r.CurrentLTRLiking - v) > 1f) throw new McpException("petfix_force: liking " + v + " did not hold (" + r.CurrentLTRLiking + ")");
        }

        static int FmQueued<T>(Sim s) where T : class
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is T) n++;
            return n;
        }

        static Vector3 FmOutside(Lot home, Sim host)
        {
            for (int i = 0; i < 200; i++)
            {
                Vector3 p = home.GetRandomPosition(false, true, TerrainType.LotTerrain);
                if (p != Vector3.Invalid && LotManager.RoomIdIsOutside(World.GetRoomId(p)) && host.IsPointInLotSafelyRoutable(home, p)) return p;
            }
            throw new McpException("petfix_force: no routable outdoor spot on " + home.Name + " (use a save whose household has a yard)");
        }

        static void FmSetup(string fix, Dictionary<string, object> r)
        {
            FmUndo();
            FmWouldSlot(fix);
            Sim active = Util.ActiveSim();
            Household hh = active == null ? null : active.Household;
            Lot home = hh == null ? null : hh.LotHome;
            if (home == null) throw new McpException("petfix_force: no active household with a home");
            Sim host = UgHost(hh, home);
            bool horse = fix.StartsWith("horse", StringComparison.Ordinal);
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, horse ? CASAgeGenderFlags.Horse : CASAgeGenderFlags.LittleDog);
            if (d == null || d.TraitManager == null) throw new McpException("petfix_force: GeneticsPet.MakeRandomPet made no pet (Pets not loaded?)");
            hh.Add(d);
            sFmPet = d; sFmHost = host; sFmFix = fix;
            try
            {
                foreach (Trait t in new List<Trait>(d.TraitManager.List)) d.TraitManager.RemoveElement(t.Guid);
                if (fix == "horsesleepspot")
                {
                    int beds = 0;
                    foreach (Sim s in hh.Sims)
                        if (s != null && s.Bed != null && s.Bed.LotCurrent == home) { FmLiking(d, s.SimDescription, 100f); beds++; }
                    if (beds == 0 && FmClaimBed(home, host)) { FmLiking(d, host.SimDescription, 100f); beds = 1; }
                    if (beds == 0) throw new McpException("petfix_force: no household Sim owns a bed at home and none is free");
                    FmTrait(d, TraitNames.LoyalPet);  // EA's weight for the spot near a liked Sim's bed
                    r["beds"] = beds;
                    return;
                }
                Vector3 at = host.Position;
                if (horse)
                {
                    at = FmOutside(home, host);
                    host.InteractionQueue.CancelAllInteractions();
                    host.SetPosition(at);
                    if (host.Posture != host.Standing) host.Posture = host.Standing;
                    at += new Vector3(2f, 0f, 0f);
                    at.y = World.GetTerrainHeight(at.x, at.z);
                }
                Sim pet = d.Instantiate(at);
                if (pet == null) throw new McpException("petfix_force: the pet was not made in the world");
                switch (fix)
                {
                    case "littledoggreet": FmTrait(d, TraitNames.FriendlyPet); FmLiking(host.SimDescription, d, Sim.PetGreetSim.kRequiredLtrToGreetDog / 2f); break;
                    case "littledoggrowl": FmTrait(d, TraitNames.AggressivePet); FmLiking(host.SimDescription, d, PetSocialTunables.kLetSniffHandAggroNegativeSocLTR - 10f); break;
                    case "feedtreatskittish": FmTrait(d, TraitNames.SkittishPet); FmTrait(d, TraitNames.PiggyPet); break;
                    case "horsemountltr":
                        FmTrait(d, TraitNames.UntrainedHorse);
                        FmLiking(host.SimDescription, d, (TraitTuning.UntrainedHorseSaddleLtrThreshold + TraitTuning.UntrainedHorseMountLtrThreshold) / 2f);
                        break;
                    case "horsethrowrider": FmTrait(d, TraitNames.UntrainedHorse); FmLiking(host.SimDescription, d, 100f); break;  // liked: EA still throws by mood
                }
                r["room"] = pet.RoomId;
            }
            catch (Exception) { FmUndo(); throw; }
        }

        static void FmTrigger()
        {
            Sim pet = sFmPet.CreatedSim, host = sFmHost;
            sFmHits = sFmCalls = 0;
            switch (sFmFix)
            {
                case "littledoggreet":
                    if (host.LotCurrent != pet.Household.LotHome || !pet.IsAtHome || pet.RoomId == 0) throw new McpException("petfix_force: Sim or dog is no longer inside the home");
                    pet.InteractionQueue.CancelAllInteractions();
                    sFmCalls = 1;
                    host.RunPetGreetBehavior(false, true);
                    sFmHits = FmQueued<Sim.PetGreetSim>(pet);
                    sFmNote = "greetings queued below the dog threshold";
                    break;
                case "littledoggrowl":
                    // the social's instance only gives priority and cancel flag to the reaction
                    InteractionInstance by = new Sim.PetGreetSim.Definition(null).CreateInstance(host, pet, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    for (; sFmCalls < 60 && sFmHits == 0; sFmCalls++)
                    {
                        int before = FmQueued<SocialInteractionA>(pet);
                        SocialCallback.LetSniffHandProcAfter(host, pet, "Let Sniff Hand", null, by);
                        sFmHits = FmQueued<SocialInteractionA>(pet) - before;
                    }
                    sFmNote = "growls queued by the disliked aggressive dog";
                    break;
                case "feedtreatskittish":
                    FieldInfo hack = typeof(SocialCallback).GetField("kFeedTreatChanceHack", BindingFlags.Static | BindingFlags.NonPublic);
                    if (hack == null) throw new McpException("petfix_force: SocialCallback.kFeedTreatChanceHack not found");
                    float m = TraitTuning.SkittishPetNauseousBuffChanceMultiplier;
                    if (m <= 1.02f) throw new McpException("petfix_force: the Skittish multiplier is " + m + ", no difference to see");
                    object old = hack.GetValue(null);
                    try
                    {
                        // chance x the dog's multiplier = certain, x the human's (1) = not: every miss is EA's wrong Sim
                        hack.SetValue(null, (int)Math.Ceiling(100f / m));
                        for (; sFmCalls < 120 && sFmHits == 0; sFmCalls++)
                        {
                            pet.BuffManager.RemoveElement(BuffNames.NauseousPet);
                            SocialCallback.FeedTreatAfterCallback(host, pet, "Feed Treat", null, null);
                            if (!pet.BuffManager.HasElement(BuffNames.NauseousPet)) sFmHits++;
                        }
                    }
                    finally { hack.SetValue(null, old); }
                    host.Motives.SetDecay(Sims3.Gameplay.Autonomy.CommodityKind.Fun, true);
                    sFmNote = "treats without nausea at a chance of " + (int)Math.Ceiling(100f / m) + " x " + m.ToString("0.00");
                    break;
                case "horsesleepspot":
                    PetManager pm = sFmPet.PetManager;
                    if (pm == null) throw new McpException("petfix_force: the horse has no PetManager");
                    Vector3 lot = sFmPet.LotHome.Position;
                    for (; sFmCalls < 200 && sFmHits == 0; sFmCalls++)
                    {
                        Vector3 offer = lot + new Vector3(sFmCalls * 0.1f, 0f, 0f);
                        pm.CheckForChangeOfFavoriteSleepingSpot(null, offer);
                        foreach (Sim s in sFmPet.Household.Sims)
                            if (s != null && s.Bed != null && s.Bed.Position == pm.FavoriteSleepingSpotPosition) { sFmHits++; break; }
                    }
                    sFmNote = "favourite spots on a Sim's bed";
                    break;
                case "horsemountltr":
                    sFmCalls = 1;
                    sFmHits = pet.BeingRiddenPosture != null ? 1 : 0;
                    sFmNote = "mounted below the mount threshold";
                    break;
                case "horsethrowrider":
                    BeingRiddenPosture p = pet.BeingRiddenPosture;
                    if (p == null) throw new McpException("petfix_force: the horse is not ridden (op mount first, then wait)");
                    if (pet.MoodManager.MoodValue > TraitTuning.UntrainedHorseThrowRiderLtrThreshold) throw new McpException("petfix_force: mood " + pet.MoodManager.MoodValue + " is over the threshold EA compares it with");
                    MethodInfo mi = typeof(BeingRiddenPosture).GetMethod("OnHorseMoodChanged", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    FmVoid mood = (FmVoid)Delegate.CreateDelegate(typeof(FmVoid), p, mi);  // bind-ok: BeingRiddenPosture.OnHorseMoodChanged is concrete
                    for (; sFmCalls < 60 && sFmHits == 0; sFmCalls++) { mood(); sFmHits = FmQueued<Sim.ThrowRider>(pet); }
                    sFmNote = "throws queued by a horse that likes its rider";
                    break;
            }
        }

        // A new household has slept nowhere yet: EA's own claim of a free bed, as when a Sim lies down in it.
        static bool FmClaimBed(Lot home, Sim host)
        {
            foreach (Sims3.Gameplay.Objects.Beds.Bed b in home.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>())
                if (b.PartComp != null && b.PartComp.PartDataList != null)
                    foreach (Sims3.Gameplay.Objects.Beds.BedData part in b.PartComp.PartDataList.Values)
                        if (part.Owner == null) { b.ClaimOwnership(host, part); if (host.Bed == b) return true; break; }
            return false;
        }

        static object ForcePetFix(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFmPet != null; FmUndo(); return r; }
            if (op == "setup")
            {
                FmSetup(a.Str("fix", ""), r);
                sFmBase = (int[])FpCounters().Clone();
                r["fix"] = sFmFix; r["pet"] = sFmPet.FullName; r["sim"] = sFmHost.FullName;
                return r;
            }
            if (sFmPet == null || sFmBase == null) throw new McpException("petfix_force: run op setup first");
            if (op == "release")
            {
                sFmHost.SetObjectToReset();
                if (sFmPet.CreatedSim != null) sFmPet.CreatedSim.SetObjectToReset();
                return r;
            }
            if (op == "mount")
            {
                InteractionInstance mount = Sim.Mount.Singleton.CreateInstance(sFmPet.CreatedSim, sFmHost, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                r["queued"] = sFmHost.InteractionQueue.Add(mount);
                return r;
            }
            if (op == "mounted")  // settled: he rides, or EA's Mount has left his queue
            {
                int waiting = 0;
                foreach (InteractionInstance i in sFmHost.InteractionQueue.InteractionList) if (i is Sim.Mount) waiting++;
                bool rides = sFmPet.CreatedSim != null && sFmPet.CreatedSim.BeingRiddenPosture != null;
                r["rides"] = rides; r["settled"] = rides || waiting == 0;
                return r;
            }
            if (op == "trigger")
            {
                FmTrigger();
                sFmAfter = (int[])FpCounters().Clone();
                r["calls"] = sFmCalls; r["hits"] = sFmHits;
                return r;
            }
            if (op != "read") throw new McpException("petfix_force: op setup|mount|mounted|trigger|read|release|undo");
            if (sFmAfter == null) throw new McpException("petfix_force: run op trigger before read");
            int w = FmWouldSlot(sFmFix);
            int would = sFmAfter[w] - sFmBase[w], fixd = sFmAfter[w + 1] - sFmBase[w + 1], err = sFmAfter[w + 2] - sFmBase[w + 2];
            bool on = ModOn(sFmFix) == true;
            // littledoggrowl: EA leaves the growl out, so a hit is the fix; everywhere else a hit is EA's fault
            bool bad = sFmFix == "littledoggrowl" ? sFmHits == 0 : sFmHits > 0;
            string verdict = !on && bad && would > 0 ? "BROKEN" : on && !bad && fixd > 0 && err == 0 ? "FIXED" : "NOBUG";
            r["line"] = sFmFix + " force (switch " + (on ? "on" : "off") + "): " + sFmHits + " " + sFmNote + ", " + sFmCalls + " calls; would " + would
                + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            return r;
        }
    }
}
