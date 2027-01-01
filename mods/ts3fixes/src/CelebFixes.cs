using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Callback = Sims3.Gameplay.Autonomy.Callback;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Rewards;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Late Night celebrities, their fans, paparazzi and the film career (docs/7900). Fourteen switches, all ON by default. No tuning value
    // changes. [verified, decompiled] each. Counters: would / fixed / errors.
    //   autographload     [67000-67002] PostLoad of an autograph session loops over two lists that are created on first use; null = throw.
    //   postloadeach      [67003-67005] ScriptCore calls the ObjectGroupsPostLoad handlers in one go: a throw in one skips all behind it.
    //   paparazziretry    [67006-67008] a paparazzo keeps the id of a celebrity it failed to reach and never follows that Sim again.
    //   paparazzicalled   [67009-67011] a paparazzo that was called over stays for EA's own IfCalled time, not the ordinary one.
    //   disgracesides     [67012-67014] a public disgrace always takes side B of a relationship as the other Sim.
    //   autographrelease  [67015-67017] a session that ends before the star arrives leaves its fans with the role and the session's orders.
    //   autographfansonly [67018-67020] everybody the star talks to during a session is sent home or into the building, not only fans.
    //   audiencehuman     [67021-67023] pets, toddlers and babies are taken as fans, audience, patients and film extras.
    //   filmextracount    [67024-67026] the film jobs count extras on the way who never were asked, or fewer than none.
    //   starmapsell       [67027-67029] a Map to the Stars destroyed in an inventory that is not a Sim's throws half way through Dispose.
    //   brollyield        [67030-67032] Shoot B-roll looks for a place without letting time pass; with none on the lot the game hangs.
    //   celebfriendreact  [67033-67035] friends and partners of a celebrity cheer like a crowd for a base-game star, more often than strangers.
    //   freegifthome      [67036-67038] a celebrity gift for a Sim without a home lot throws after the gift was made.
    //   gossipnotrait     [67039-67041] gossip about a celebrity throws when there is no trait left to learn.
    // 67042-67049 spare.
    public static partial class Fixes
    {
        const int kLncLoad = 67000, kLncEach = 67003, kLncRetry = 67006, kLncCalled = 67009, kLncSides = 67012, kLncRelease = 67015, kLncFans = 67018,
            kLncHuman = 67021, kLncFilm = 67024, kLncMap = 67027, kLncBroll = 67030, kLncFriend = 67033, kLncGift = 67036, kLncGossip = 67039;
        const BindingFlags kLncAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sLncAuto = typeof(AutographSessionSituation), sLncFilmSit = typeof(FilmCareerSituation), sLncManager = typeof(CelebrityManager);
        static readonly FieldInfo sLncSeekers = sLncAuto.GetField("mAutographSeekers", kLncAll), sLncInterrupted = sLncAuto.GetField("mInterruptedAutographSeekers", kLncAll),
            sLncArrived = sLncAuto.GetField("mAutographerArrived", kLncAll), sLncFollowed = typeof(RolePaparazzi).GetField("mFollowingSimId", kLncAll),
            sLncLoopTime = typeof(RolePaparazzi.FollowCelebrity).GetField("mLoopTime", kLncAll), sLncQueue = sLncManager.GetField("mDisgracefulActionQueue", kLncAll),
            sLncEnRoute = sLncFilmSit.GetField("mSimsEnRoute", kLncAll),
            sLncTargets = sLncFilmSit.GetField("mJobTargets", kLncAll), sLncStar = typeof(Celebrity).GetField("mOwner", kLncAll),
            sLncShotTime = typeof(Film.ShootBRoll).GetField("kMaxTimePerShot", kLncAll),
            sLncPostLoad = typeof(ScriptCore.LoadSaveManager).GetField("ObjectGroupsPostLoad", kLncAll), sLncSaver = typeof(ScriptCore.LoadSaveManager).GetField("sInstance", kLncAll);
        static readonly Type sLncFanState = sLncAuto.GetNestedType("RouteEveryoneToLot", kLncAll);
        static readonly PropertyInfo sLncOwner = sLncManager.GetProperty("OwnerSim", kLncAll);

        static bool LncAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void LncErr(int would, Exception e)
        {
            PatchCounters()[would + 2]++;
            DiagLine("CelebFixes " + would + ": " + e.GetType().Name + " " + e.Message);
        }

        static bool LncHas(string sw, params MemberInfo[] m)
        {
            if (Array.IndexOf(m, null) < 0) return true;
            AppliedLog().Add(sw + ": a member of EA's class was not found, not patched");
            return false;
        }

        // ---- pure rules (rows in CelebFixesChecks.cs) ----
        // may this Sim be fetched for a crowd? toddlerOrBelow covers babies
        internal static bool LncCrowdOk(bool human, bool toddlerOrBelow) { return human && !toddlerOrBelow; }
        // extras to ask for: still needed, less those here and on the way
        internal static int LncExtras(int stillNeeded, int here, int onTheWay) { return Math.Max(0, stillNeeded - here - Math.Max(0, onTheWay)); }
        // does a paparazzo forget the celebrity? only when no follow is queued and paparazzicooldown does not hold that Sim
        internal static bool LncForget(ulong id, bool followQueued, bool cooling) { return id != 0 && !followQueued && !cooling; }

        static void ApplyCelebFixes()
        {
            if (ShortcutOn("autographload") && LncHas("autographload", sLncSeekers, sLncInterrupted))
                Patch(sLncAuto, "PostLoad", Type.EmptyTypes, typeof(LncLoadHook), "LoadHook", "LoadOrig");
            if (ShortcutOn("postloadeach") && LncHas("postloadeach", sLncPostLoad, sLncSaver))
                Patch(typeof(ScriptCore.LoadSaveManager), "OnObjectGroupsPostLoad", Type.EmptyTypes, typeof(LncEachHook), "EachHook", "EachOrig");
            if (ShortcutOn("paparazziretry") && LncHas("paparazziretry", sLncFollowed))
                Patch(typeof(RolePaparazzi), "SimulateRole", new Type[] { typeof(float) }, typeof(LncRetryHook), "RoleHook", "RoleOrig");
            if (ShortcutOn("paparazzicalled") && LncHas("paparazzicalled", sLncLoopTime))
                Patch(typeof(RolePaparazzi.FollowCelebrity), "PaparazziLoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(LncCalledHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("disgracesides") && LncHas("disgracesides", sLncQueue, sLncOwner, sLncClone, sLncSideA, sLncSideB))
            {
                Patch(sLncManager, "TriggerDisgrace", Type.EmptyTypes, typeof(LncSidesHook), "DisgraceHook", "DisgraceOrig");
                Patch(typeof(SocialComponent), "get_Relationships", Type.EmptyTypes, typeof(LncMirrorHook), "ListHook", "ListOrig");
            }
            if (ShortcutOn("autographrelease") && LncHas("autographrelease", sLncSeekers, sLncArrived))
                Patch(sLncAuto, "CleanUp", Type.EmptyTypes, typeof(LncReleaseHook), "CleanHook", "CleanOrig");
            if (ShortcutOn("autographfansonly"))
                Patch(sLncAuto, "OnConversationLeft", new Type[] { typeof(Event) }, typeof(LncTalkHook), "TalkHook", "TalkOrig");
            bool human = ShortcutOn("audiencehuman"), film = ShortcutOn("filmextracount");
            if (film) film = LncHas("filmextracount", sLncEnRoute, sLncTargets);
            if (human)
            {
                Patch(typeof(RabbitHole), "RouteRandomNPCSimsHere", new Type[] { typeof(int), typeof(bool), typeof(RabbitHole.RouteRandomNPCSimsHereTest) }, typeof(LncHoleHook), "HoleHook", "HoleOrig");
                Patch(sLncFilmSit, "IsValidSimTest", new Type[] { typeof(Sim) }, typeof(LncExtraHook), "ExtraHook", "ExtraOrig");
                if (LncHas("audiencehuman", sLncFanState)) Patch(sLncFanState, "FanTest", new Type[] { typeof(Sim) }, typeof(LncFanHook), "FanHook", "FanOrig");
            }
            if (human || film)
                Patch(typeof(Lot), "RouteRandomNPCSimsHere", new Type[] { typeof(int), typeof(Lot.RouteRandomNPCSimsToLotTest), typeof(Callback) }, typeof(LncLotHook), "LotHook", "LotOrig");
            if (film)
            {
                Patch(sLncFilmSit, "BringRandomSimsToSession", Type.EmptyTypes, typeof(LncFilmHook), "BringHook", "BringOrig");
                Patch(sLncFilmSit, "AddJobTarget", new Type[] { typeof(Sim) }, typeof(LncTargetHook), "TargetHook", "TargetOrig");
                Patch(sLncFilmSit, "OnPromoteTargetRouteFail", new Type[] { typeof(Sim), typeof(float) }, typeof(LncFailHook), "FailHook", "FailOrig");
            }
            if (ShortcutOn("starmapsell")) Patch(typeof(MapToTheStars), "Dispose", Type.EmptyTypes, typeof(LncMapHook), "MapHook", "MapOrig");
            if (ShortcutOn("brollyield") && LncHas("brollyield", sLncShotTime))
            {
                Patch(typeof(Film.ShootBRoll), "Run", Type.EmptyTypes, typeof(LncBrollHook), "RunHook", "RunOrig");
                Patch(typeof(Lot), "GetRandomPosition", new Type[] { typeof(bool), typeof(bool), typeof(TerrainType), typeof(Vector3), typeof(float), typeof(sbyte[]) }, typeof(LncPlaceHook), "PlaceHook", "PlaceOrig");
            }
            if (ShortcutOn("celebfriendreact") && LncHas("celebfriendreact", sLncStar))
                Patch(typeof(Celebrity), "GetChanceOfSimReacting", new Type[] { typeof(Sim), typeof(bool).MakeByRefType() }, typeof(LncFriendHook), "ChanceHook", "ChanceOrig");
            if (ShortcutOn("freegifthome") && LncHas("freegifthome", sLncOwner))
                Patch(sLncManager, "GiveFreeStuff", Type.EmptyTypes, typeof(LncGiftHook), "GiveHook", "GiveOrig");
            if (ShortcutOn("gossipnotrait"))
            {
                Patch(sLncManager, "TryLearnTrait", new Type[] { typeof(Sim), typeof(Sim), typeof(Sim), typeof(ThumbnailKey).MakeByRefType() }, typeof(LncGossipHook), "LearnHook", "LearnOrig");
                Patch(typeof(InformationLearnedAboutSim), "FindRandomTraitToLearn", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(int), typeof(int) }, typeof(LncTraitHook), "FindHook", "FindOrig");
            }
        }

        public class LncLoadHook
        {
            public void LoadHook()
            {
                object me = this;
                if ((sLncSeekers.GetValue(me) == null || sLncInterrupted.GetValue(me) == null) && LncAct("autographload", kLncLoad))
                {
                    // EA's later code takes an empty list and none alike
                    if (sLncSeekers.GetValue(me) == null) sLncSeekers.SetValue(me, new List<Sim>());
                    if (sLncInterrupted.GetValue(me) == null) sLncInterrupted.SetValue(me, Activator.CreateInstance(sLncInterrupted.FieldType));
                }
                LoadOrig();
            }
            public void LoadOrig() { }
        }

        public class LncEachHook
        {
            public static void EachHook()
            {
                object saver = sLncSaver.GetValue(null);
                Delegate all = saver == null ? null : sLncPostLoad.GetValue(saver) as Delegate;
                if (all == null) { EachOrig(); return; }
                if (!ShortcutOn("postloadeach"))
                {
                    try { EachOrig(); }
                    catch (Exception) { PatchCounters()[kLncEach]++; throw; }
                    return;
                }
                foreach (Delegate d in all.GetInvocationList())
                {
                    try { ((ObjectGroupsPostLoadHandler)d)(); }
                    catch (ResetException) { throw; }
                    catch (Exception e)
                    {
                        PatchCounters()[kLncEach + 1]++;
                        DiagLine("postloadeach: " + (d.Target == null ? d.Method.DeclaringType : d.Target.GetType()).FullName + "." + d.Method.Name + " threw, the other handlers go on: " + e);
                    }
                }
            }
            public static void EachOrig() { }
        }

        static bool LncFollows(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is RolePaparazzi.FollowCelebrity) return true;
            return false;
        }

        public class LncRetryHook
        {
            public void RoleHook(float minPassed)
            {
                RolePaparazzi me = (RolePaparazzi)(object)this;
                try
                {
                    ulong id = (ulong)sLncFollowed.GetValue(me);
                    Sim s = id == 0 || !me.IsActive ? null : me.SimInRole;
                    if (s != null && s.InteractionQueue != null)
                    {
                        // paparazzicooldown (docs/648) refuses the same celebrity for two hours and counts on the id to keep the role off that Sim
                        bool cooling = false;
                        if (ShortcutOn("paparazzicooldown"))
                        {
                            SimDescription d = SimDescription.Find(id);
                            Sim star = d == null ? null : d.CreatedSim;
                            cooling = star != null && sPpc.Cooling(s.ObjectId.Value, star.ObjectId.Value, SimClock.CurrentTicks, PpcCooldownTicks());
                        }
                        if (LncForget(id, LncFollows(s), cooling) && LncAct("paparazziretry", kLncRetry)) me.ResetSimToFollow();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LncErr(kLncRetry, e); }
                RoleOrig(minPassed);
            }
            public void RoleOrig(float minPassed) { }
        }

        static readonly Dictionary<ObjectGuid, RolePaparazzi.FollowCelebrity> sLncTimed = new Dictionary<ObjectGuid, RolePaparazzi.FollowCelebrity>();
        public class LncCalledHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                RolePaparazzi.FollowCelebrity me = (RolePaparazzi.FollowCelebrity)(object)this;
                RolePaparazzi.FollowCelebrity last;
                if (me.CalledToFollow && (!sLncTimed.TryGetValue(me.Actor.ObjectId, out last) || last != me))
                {
                    if (sLncTimed.Count > 16) sLncTimed.Clear();
                    sLncTimed[me.Actor.ObjectId] = me;
                    float[] range = RolePaparazzi.FollowCelebrity.kFollowCelebrityTimeRangeIfCalled;
                    if (range != null && range.Length == 2 && LncAct("paparazzicalled", kLncCalled)) sLncLoopTime.SetValue(me, RandomUtil.GetFloat(range[0], range[1]));
                }
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        delegate bool LncBoolFn();
        static readonly MethodInfo sLncClone = typeof(object).GetMethod("MemberwiseClone", kLncAll);
        static readonly FieldInfo sLncSideA = typeof(Relationship).GetField("SimDescriptionA", kLncAll), sLncSideB = typeof(Relationship).GetField("SimDescriptionB", kLncAll);
        static Sim sLncDisgraced;  // his relationships are read next by TriggerDisgrace; set for that one call only

        // The relationships with the star on side A. A mirrored one is a short-lived copy that shares the liking and the romance of the real one.
        static List<Relationship> LncFromStar(IEnumerable<Relationship> all, SimDescription star)
        {
            List<Relationship> list = new List<Relationship>();
            foreach (Relationship r in all)
            {
                Relationship m = r;
                if (r != null && r.SimDescriptionB == star)
                {
                    m = (Relationship)sLncClone.Invoke(r, null);   // swapinvoke-ok: object's own MemberwiseClone
                    sLncSideB.SetValue(m, r.SimDescriptionA);
                    sLncSideA.SetValue(m, star);
                    if (m.SimDescriptionB != r.SimDescriptionA || m.LTR != r.LTR) throw new InvalidOperationException("mirror");
                }
                list.Add(m);
            }
            return list;
        }

        // Works around whichever body is installed, EA's or simler90's: both read the star's relationships once and take side B as the other Sim.
        // Is he the second Sim in one of his relationships?
        static bool LncIsSecond(Sim s)
        {
            foreach (Relationship r in s.SocialComponent.Relationships) if (r.SimDescriptionB == s.SimDescription) return true;
            return false;
        }

        public class LncSidesHook
        {
            public void DisgraceHook()
            {
                Sim star = null;
                try
                {
                    CelebrityManager me = (CelebrityManager)(object)this;
                    Sim s = (Sim)sLncOwner.GetValue(me, null);
                    List<DisgracefulActionEvent> queue = (List<DisgracefulActionEvent>)sLncQueue.GetValue(me);
                    if (s != null && s.SocialComponent != null && queue != null && queue.Count > 0 && !((LncBoolFn)Bind(typeof(LncBoolFn), me, sLncManager.GetMethod("CantBeDisgraced", kLncAll)))())
                        star = LncIsSecond(s) ? s : null;
                    if (star != null && !ShortcutOn("disgracesides")) { PatchCounters()[kLncSides]++; star = null; }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { star = null; LncErr(kLncSides, e); }
                sLncDisgraced = star;
                try { DisgraceOrig(); }
                finally { sLncDisgraced = null; }
            }
            public void DisgraceOrig() { }
        }

        public class LncMirrorHook
        {
            public IEnumerable<Relationship> ListHook()
            {
                IEnumerable<Relationship> all = ListOrig();
                Sim star = sLncDisgraced;
                if (star == null || star.SocialComponent != (SocialComponent)(object)this) return all;
                sLncDisgraced = null;  // only this one read
                try
                {
                    List<Relationship> list = LncFromStar(all, star.SimDescription);
                    PatchCounters()[kLncSides + 1]++;
                    return list;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LncErr(kLncSides, e); return all; }
            }
            public IEnumerable<Relationship> ListOrig() { return null; }
        }

        public class LncReleaseHook
        {
            public void CleanHook()
            {
                object me = this;
                List<Sim> fans = (List<Sim>)sLncSeekers.GetValue(me);
                // EA releases the fans only once the star has arrived; with the mark set its own code does it (and takes the mark away at the end)
                if (fans != null && fans.Count > 0 && !(bool)sLncArrived.GetValue(me) && LncAct("autographrelease", kLncRelease)) sLncArrived.SetValue(me, true);
                CleanOrig();
            }
            public void CleanOrig() { }
        }

        public class LncTalkHook
        {
            public ListenerAction TalkHook(Event e)
            {
                AutographSessionSituation me = (AutographSessionSituation)(object)this;
                Sim s = e.TargetObject as Sim;
                // the ignore list holds every fan the star has served or turned down
                if (s != null && e.Actor == me.Autographer && !me.IsInIgnoreList(s) && !me.IsInSeekersList(s) && !me.IsInInterruptedList(s) && LncAct("autographfansonly", kLncFans))
                    return ListenerAction.Keep;
                return TalkOrig(e);
            }
            public ListenerAction TalkOrig(Event e) { return ListenerAction.Keep; }
        }

        // EA has said yes to this Sim
        static bool LncCrowd(Sim s) { return LncCrowdOk(s.IsHuman, s.SimDescription.ToddlerOrBelow) || !LncAct("audiencehuman", kLncHuman); }

        static RabbitHole.RouteRandomNPCSimsHereTest LncCrowdTest(RabbitHole.RouteRandomNPCSimsHereTest test)
        {
            return delegate(Sim s, RabbitHole hole) { return test(s, hole) && LncCrowd(s); };
        }

        public class LncHoleHook
        {
            public void HoleHook(int n, bool walk, RabbitHole.RouteRandomNPCSimsHereTest test)
            {
                HoleOrig(n, walk, LncCrowdTest(test));
            }
            public void HoleOrig(int n, bool walk, RabbitHole.RouteRandomNPCSimsHereTest test) { }
        }

        public class LncExtraHook
        {
            // "Promote Movie" is for teens and older; EA's test lets a child through, who then holds a place nobody can use.
            public bool ExtraHook(Sim s)
            {
                return ExtraOrig(s) && LncCrowd(s)
                    && !((object)this is PromoteMovieSituation && s.SimDescription.ChildOrBelow && LncAct("audiencehuman", kLncHuman));
            }
            public bool ExtraOrig(Sim s) { return false; }
        }

        public class LncFanHook
        {
            public bool FanHook(Sim s) { return FanOrig(s) && LncCrowd(s); }
            public bool FanOrig(Sim s) { return false; }
        }

        static bool sLncBring;  // BringRandomSimsToSession is asking right now
        static int sLncAsk, sLncSent;
        public class LncLotHook
        {
            public int LotHook(int n, Lot.RouteRandomNPCSimsToLotTest test, Callback onFailed)
            {
                bool film = sLncBring;
                sLncBring = false;
                if (film && ShortcutOn("filmextracount")) n = Math.Min(n, sLncAsk);
                if (ShortcutOn("audiencehuman"))
                {
                    Lot.RouteRandomNPCSimsToLotTest ea = test;
                    test = delegate(Sim s, Lot lot) { return ea(s, lot) && LncCrowd(s); };
                }
                int sent = LotOrig(n, test, onFailed);
                if (film) sLncSent = sent;
                return sent;
            }
            public int LotOrig(int n, Lot.RouteRandomNPCSimsToLotTest test, Callback onFailed) { return 0; }
        }

        static int LncHere(object film)
        {
            List<Sim> t = (List<Sim>)sLncTargets.GetValue(film);
            return t == null ? 0 : t.Count;
        }

        public class LncFilmHook
        {
            public void BringHook()
            {
                FilmCareerSituation me = (FilmCareerSituation)(object)this;
                int way = (int)sLncEnRoute.GetValue(me);
                bool on = ShortcutOn("filmextracount");
                sLncAsk = LncExtras(me.TargetSimsNeeded, LncHere(me), way);
                sLncSent = 0;
                sLncBring = true;
                try { BringOrig(); }
                finally { sLncBring = false; }
                int now = (int)sLncEnRoute.GetValue(me);
                if (now == way) return;  // EA asked for nobody
                // EA has added what it asked for: all extras of the job, also those already done, sent or not
                if (now - way == sLncSent && sLncSent <= sLncAsk) return;
                PatchCounters()[on ? kLncFilm + 1 : kLncFilm]++;
                if (on) sLncEnRoute.SetValue(me, way + sLncSent);
            }
            public void BringOrig() { }
        }

        // One extra less on the way: never below none.
        static void LncOneLess(object film)
        {
            if ((int)sLncEnRoute.GetValue(film) <= 0 && LncAct("filmextracount", kLncFilm)) sLncEnRoute.SetValue(film, 1);
        }

        public class LncTargetHook
        {
            public void TargetHook(Sim s)
            {
                FilmCareerSituation me = (FilmCareerSituation)(object)this;
                if (!me.IsInTargetsList(s)) LncOneLess(me);
                TargetOrig(s);
            }
            public void TargetOrig(Sim s) { }
        }

        public class LncFailHook
        {
            public void FailHook(Sim s, float x)
            {
                object me = this;
                LncOneLess(me);
                FailOrig(s, x);
            }
            public void FailOrig(Sim s, float x) { }
        }

        public class LncMapHook
        {
            public void MapHook()
            {
                MapToTheStars me = (MapToTheStars)(object)this;
                Inventory inv = Inventory.ParentInventory(me);
                if (inv != null && !(inv.Owner is Sim) && LncAct("starmapsell", kLncMap))
                {
                    // EA's Dispose reads the owner as a Sim. The item component takes the map out of the inventory a moment later anyway.
                    inv.RemoveByForce(me, true);
                    if (me.ItemComp != null) me.ItemComp.InventoryParent = null;
                }
                MapOrig();
            }
            public void MapOrig() { }
        }

        class LncShoot { public Sim Actor; public long Tick; public DateAndTime Since; }
        static readonly Dictionary<ObjectGuid, LncShoot> sLncShoots = new Dictionary<ObjectGuid, LncShoot>();

        public class LncBrollHook
        {
            public bool RunHook()
            {
                Sim s = ((Film.ShootBRoll)(object)this).Actor;
                BrollYieldArm(s.ObjectId, s);
                try { return RunOrig(); }
                finally { sLncShoots.Remove(s.ObjectId); }
            }
            public bool RunOrig() { return false; }
        }

        // Harness (brollyield_force): this task stands for a Sim that shoots B-roll; no Sim = done.
        public static void BrollYieldArm(ObjectGuid task, Sim s)
        {
            if (s == null) { sLncShoots.Remove(task); return; }
            LncShoot shoot = new LncShoot();
            shoot.Actor = s;
            shoot.Tick = -1;
            sLncShoots[task] = shoot;
        }

        // The loop asks for a new place once per pass. A pass in which no time went by found nothing.
        // Is this task asking again in the same tick? Then the hook waits, with game types only: a save cannot write the note itself.
        static bool LncAgain(out Sim actor, out DateAndTime since)
        {
            actor = null; since = default(DateAndTime);
            LncShoot shoot;
            if (!sLncShoots.TryGetValue(Simulator.CurrentTask, out shoot)) return false;
            if (SimClock.CurrentTicks != shoot.Tick) { shoot.Since = SimClock.CurrentTime(); return false; }
            if (!LncAct("brollyield", kLncBroll)) return false;
            actor = shoot.Actor; since = shoot.Since;
            return true;
        }

        static void LncAsked()
        {
            LncShoot shoot;
            if (sLncShoots.TryGetValue(Simulator.CurrentTask, out shoot)) shoot.Tick = SimClock.CurrentTicks;
        }

        public class LncPlaceHook
        {
            public Vector3 PlaceHook(bool inside, bool outside, TerrainType types, Vector3 start, float size, sbyte[] floors)
            {
                if (sLncShoots.Count > 0)
                {
                    Sim actor;
                    DateAndTime since;
                    if (LncAgain(out actor, out since))
                    {
                        Simulator.Sleep(1u);
                        // EA's longest shot has gone by without one shot made: this lot has no place
                        if (SimClock.ElapsedTime(TimeUnit.Minutes, since) > (float)sLncShotTime.GetValue(null)) actor.AddExitReason(ExitReason.RouteFailed);
                    }
                    LncAsked();
                }
                return PlaceOrig(inside, outside, types, start, size, floors);
            }
            public Vector3 PlaceOrig(bool inside, bool outside, TerrainType types, Vector3 start, float size, sbyte[] floors) { return Vector3.Zero; }
        }

        public class LncFriendHook
        {
            public float ChanceHook(Sim reactor, out bool ep3)
            {
                float f = ChanceOrig(reactor, out ep3);
                if (f <= 0f || ep3) return f;
                Sim star = (Sim)sLncStar.GetValue((object)this);
                // a celebrity whose reactor fails EA's celebrity test is a friend or a romantic partner of that Sim
                return star != null && star.SimDescription.IsCelebrity && LncAct("celebfriendreact", kLncFriend) ? 0f : f;
            }
            public float ChanceOrig(Sim reactor, out bool ep3) { ep3 = false; return 0f; }
        }

        public class LncGiftHook
        {
            public void GiveHook()
            {
                Sim s = (Sim)sLncOwner.GetValue((object)this, null);
                if (s != null && s.IsSelectable && s.LotHome == null && LncAct("freegifthome", kLncGift)) return;  // no mailbox to send it to; the next roll is a day away at most
                GiveOrig();
            }
            public void GiveOrig() { }
        }

        static bool sLncGossip;
        public class LncGossipHook
        {
            public static bool LearnHook(Sim learner, Sim star, Sim teller, out ThumbnailKey icon)
            {
                sLncGossip = true;
                try { return LearnOrig(learner, star, teller, out icon); }
                finally { sLncGossip = false; }
            }
            public static bool LearnOrig(Sim learner, Sim star, Sim teller, out ThumbnailKey icon) { icon = ThumbnailKey.kInvalidThumbnailKey; return false; }
        }

        public class LncTraitHook
        {
            public List<Trait> FindHook(SimDescription s, SimDescription about, int intimacy, int wanted)
            {
                List<Trait> l = FindOrig(s, about, intimacy, wanted);
                // the other callers read null as "nothing to learn"; TryLearnTrait counts first
                return l == null && sLncGossip && LncAct("gossipnotrait", kLncGossip) ? new List<Trait>() : l;
            }
            public List<Trait> FindOrig(SimDescription s, SimDescription about, int intimacy, int wanted) { return null; }
        }
    }
}
