using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Orders whose shipped gains never arrive (docs/12327). [verified, decompiled + shipped tuning] EA applies the outputs of an
    // order's tuning only between the order's own BeginCommodityUpdates and EndCommodityUpdates; these orders call neither. The
    // helper below calls EA's two methods around EA's own code: no number of ours, no tuning change. Counters are would / fixed /
    // errors, three slots a switch, in the order of kPrgSwitch.
    //
    // What cannot happen: a gain given twice (EA's begin does nothing for an output that is already running, EA's end does nothing for
    // one that has ended); a gain left running (EA's InteractionInstance.Cleanup ends what still runs, without the end gain, also
    // after a reset); an end gain for an order that was broken off (PrgEnd).
    public static partial class Fixes
    {
        const int kPrgFirst = 117086;
        const BindingFlags kPrgAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        const int kPrgSelfie = 0, kPrgCheer = 1, kPrgTip = 2, kPrgCandy = 3, kPrgWhack = 4, kPrgSkeleton = 5, kPrgAdvisor = 6, kPrgGiggles = 7,
            kPrgBlog = 8, kPrgBoost = 9, kPrgPlasma = 10, kPrgSaliva = 11, kPrgFurniture = 12;
        internal static readonly string[] kPrgSwitch = { "selfiegains", "cheergains", "streettipgain", "candyfeeds", "whackwatchfun", "skeletonwatchfun",
            "advisorgains", "gigglesfun", "blogphotoskill", "bioboostcost", "plasmacost", "salivacost", "furnituredirt" };

        static readonly FieldInfo sPrgRunning = typeof(InteractionInstance).GetField("mActiveCommodityUpdates", kPrgAll);
        static readonly Type sPrgTipOrder = typeof(GraffitiSurface).GetNestedType("Tip", kPrgAll);

        // Always installed; each switch is read when its order runs.
        static void ApplyPromisedGains()
        {
            if (sPrgRunning == null || sPrgRunning.FieldType != typeof(List<CommodityKind>)) { AppliedLog().Add("promisedgains: not found: InteractionInstance.mActiveCommodityUpdates"); return; }
            Patch(typeof(Phone.TakeSelfPhoto), "RunFromInventory", Type.EmptyTypes, typeof(PrgSelfieHook), "RunHook", "RunOrig");
            Patch(typeof(Sim.PracticeSchoolCheer), "LoopDel", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PrgCheerHook), "LoopHook", "LoopOrig");
            if (sPrgTipOrder == null) AppliedLog().Add("streettipgain: not found: GraffitiSurface+Tip");
            else Patch(typeof(StreetArtSkill), "MoneyEarned", new Type[] { typeof(int) }, typeof(PrgTipHook), "MoneyHook", "MoneyOrig");
            Patch(typeof(Sim), "RouteToObjectRadius", new Type[] { typeof(IGameObject), typeof(float) }, typeof(PrgWatchHook), "RadiusHook", "RadiusOrig");
            PrgPatch(typeof(Candy), "EatCandy", "RunFromInventory", typeof(PrgCandyHook));
            PrgPatch(typeof(AdminstrationCenter), "TalkToAcademicAdvisor", "InRabbitHole", typeof(PrgAdvisorHook));
            PrgPatch(typeof(CollegeOfScience), "DonateGiggles", "InRabbitHole", typeof(PrgGigglesHook));
            PrgPatch(typeof(CollegeOfScience), "DonatePlasma", "InRabbitHole", typeof(PrgPlasmaHook));
            PrgPatch(typeof(CollegeOfScience), "DonateSaliva", "InRabbitHole", typeof(PrgSalivaHook));
            PrgPatch(typeof(CollegeOfArts), "FindMakeShiftFurniture", "InRabbitHole", typeof(PrgFurnitureHook));
            PrgPatch(typeof(Photograph), "AddPhotoToBlog", "Run", typeof(PrgBlogHook));
            World.OnWorldLoadFinishedEventHandler -= PrgWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += PrgWorldLoaded;
            Patch(typeof(AlienUtils.BioBoost), "Run", Type.EmptyTypes, typeof(PrgBoostHook), "RunHook", "RunOrig");
        }

        static void PrgPatch(Type owner, string order, string method, Type hook)
        {
            Type t = owner.GetNestedType(order, kPrgAll);
            if (t == null) AppliedLog().Add("promisedgains: not found: " + owner.Name + "+" + order);
            else Patch(t, method, Type.EmptyTypes, hook, "RunHook", "RunOrig");
        }

        // ---- the helper ----------------------------------------------------------------------------------------------------

        // Pure rule: the end gain is for an order EA calls successful and that nobody called off.
        internal static bool PrgEarned(bool done, bool calledOff) { return done && !calledOff; }

        static bool PrgIsRunning(InteractionInstance i) { return ((List<CommodityKind>)sPrgRunning.GetValue(i)).Count > 0; }

        // True when the updates were begun here; an order whose updates already run (another mod, another hook) is left alone.
        static bool PrgBegin(object order, int n)
        {
            try
            {
                InteractionInstance i = order as InteractionInstance;
                if (i == null || i.InstanceActor == null || PrgIsRunning(i)) return false;
                if (!ShortcutOn(kPrgSwitch[n])) { PatchCounters()[kPrgFirst + 3 * n]++; return false; }
                i.BeginCommodityUpdates();
                PatchCounters()[kPrgFirst + 3 * n + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPrgFirst + 3 * n + 2]++; }
            return false;
        }

        // True when the end gain was given.
        static bool PrgEnd(object order, int n, bool begun, bool done)
        {
            if (!begun) return false;
            try
            {
                InteractionInstance i = (InteractionInstance)order;
                bool earned = PrgEarned(done, i.InstanceActor.HasExitReason(ExitReason.Canceled));
                i.EndCommodityUpdates(earned);
                return earned;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPrgFirst + 3 * n + 2]++; }
            return false;
        }

        // ---- orders that do not walk, or only have an end gain: around EA's whole run ------------------------------------------

        public class PrgSelfieHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgSelfie), ok = RunOrig(); PrgEnd(this, kPrgSelfie, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }
        public class PrgCandyHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgCandy), ok = RunOrig(); PrgEnd(this, kPrgCandy, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }
        public class PrgBoostHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgBoost), ok = RunOrig(); PrgEnd(this, kPrgBoost, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }

        // ---- rabbit holes: InRabbitHole is the time inside, without the walk ---------------------------------------------------

        public class PrgAdvisorHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgAdvisor), ok = RunOrig(); PrgEnd(this, kPrgAdvisor, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }
        public class PrgGigglesHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgGiggles), ok = RunOrig(); PrgEnd(this, kPrgGiggles, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }
        public class PrgPlasmaHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgPlasma), ok = RunOrig(); PrgEnd(this, kPrgPlasma, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }
        public class PrgSalivaHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgSaliva), ok = RunOrig(); PrgEnd(this, kPrgSaliva, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }
        public class PrgFurnitureHook
        {
            public bool RunHook() { bool b = PrgBegin(this, kPrgFurniture), ok = RunOrig(); PrgEnd(this, kPrgFurniture, b, ok); return ok; }
            public bool RunOrig() { return false; }
        }

        // ---- practise school cheer: EA's loop calls LoopDel after the walk, five times, and the fifth sets StageComplete ----------

        public class PrgCheerHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                bool on = ShortcutOn(kPrgSwitch[kPrgCheer]);
                if (on) PrgBegin(this, kPrgCheer);
                LoopOrig(smc, data);
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                if (a == null || !a.HasExitReason(ExitReason.StageComplete)) return;
                if (on) PrgEnd(this, kPrgCheer, true, true);
                else PrgBegin(this, kPrgCheer);  // off: counts "would" once an order
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        // ---- watchers: begun when the Sim has arrived; EA's loop is the rest of the order, and Cleanup right after it ends them -----

        public class PrgWatchHook
        {
            public bool RadiusHook(IGameObject destObj, float radius)
            {
                bool ok = RadiusOrig(destObj, radius);
                if (ok && (destObj is WhackASupernatural || destObj is AnatomySkeleton)) PrgArrived((Sim)(object)this, destObj);
                return ok;
            }
            public bool RadiusOrig(IGameObject destObj, float radius) { return false; }
        }

        static void PrgArrived(Sim a, IGameObject at)
        {
            InteractionInstance i = a.CurrentInteraction;
            if (i == null || i.Target != at) return;
            if (i is WhackASupernatural.Watch) PrgBegin(i, kPrgWhack);
            else if (i is AnatomySkeleton.WatchSkeleton) PrgBegin(i, kPrgSkeleton);
        }

        // ---- tip for a street artist: EA calls the painter's MoneyEarned only when the tip is really paid, in the giver's own task ----

        public class PrgTipHook
        {
            public void MoneyHook(int money) { MoneyOrig(money); PrgTipPaid(); }
            public void MoneyOrig(int money) { }
        }

        static void PrgTipPaid()
        {
            try
            {
                Sim giver = Simulator.GetProxy(Simulator.CurrentTask) == null ? null : Sims3.Gameplay.Abstracts.GameObject.GetObject<Sim>(Simulator.CurrentTask);
                InteractionInstance i = giver != null ? giver.CurrentInteraction : null;
                if (i == null || i.GetType() != sPrgTipOrder) return;
                PrgEnd(i, kPrgTip, PrgBegin(i, kPrgTip), true);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPrgFirst + 3 * kPrgTip + 2]++; }
        }

        // ---- photo on the blog: EA's own list of the blog's photos says whether this one is new -----------------------------------
        // ONE PHOTO A GAME DAY IS A LIMIT OF OUR OWN, not EA's: without it selfie, post, selfie, post is the fastest way up in the
        // skill by far (docs/12327: EA's two other orders that give 420 can be used once in 8 hours). Only the points are limited; EA's
        // posting is not. The day is kept in memory only and forgotten at every load: a load allows at most one more.
        static readonly Dictionary<ulong, int> sPrgBlogDay = new Dictionary<ulong, int>();  // Sim description id > calendar day

        static void PrgWorldLoaded(object sender, EventArgs e) { sPrgBlogDay.Clear(); }

        // Pure rule: the day of the last gain (-1 = none) against today.
        internal static bool PrgDayOpen(int last, int today) { return last != today; }

        static bool PrgBlogOpen(object order)
        {
            Sim a = ((InteractionInstance)order).InstanceActor;
            int day;
            if (a == null || a.SimDescription == null) return false;
            return PrgDayOpen(sPrgBlogDay.TryGetValue(a.SimDescription.SimDescriptionId, out day) ? day : -1, SimClock.ElapsedCalendarDays());
        }

        public class PrgBlogHook
        {
            public bool RunHook()
            {
                bool fresh = PrgBlogOpen(this) && !PrgOnBlog(this);
                bool b = fresh && PrgBegin(this, kPrgBlog), ok = RunOrig();
                if (PrgEnd(this, kPrgBlog, b, ok && PrgOnBlog(this))) sPrgBlogDay[((InteractionInstance)(object)this).InstanceActor.SimDescription.SimDescriptionId] = SimClock.ElapsedCalendarDays();
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // The same object (EA's own question), or another object with the same picture (after a trip an object has a new id).
        static bool PrgOnBlog(object order)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)order;
                Photograph p = i.Target as Photograph;
                SocialNetworkingSkill s = i.InstanceActor.SkillManager.GetElement(SkillNames.SocialNetworking) as SocialNetworkingSkill;
                if (p == null || s == null) return false;
                if (s.PhotoAlreadyUploaded(p.ObjectId)) return true;
                ResourceKey key = p.PictureKey;
                if (key == ResourceKey.kInvalidResourceKey) return false;
                foreach (Sims3.UI.BlogPhotoInfo b in s.GetPhotosForBlog()) if (b.ImageData == key) return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPrgFirst + 3 * kPrgBlog + 2]++; }
            return false;
        }
    }
}
