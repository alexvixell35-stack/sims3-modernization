using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros smallslips-* (docs/12470). smallslips_force {op: kiss | dish | chess | cry | brawl | wedding}: EA's own method is called on a case made for the
    // call. One command, everything is put back by it. No walk, no order, no Sim is named.
    public static partial class Handlers
    {
        const BindingFlags kSlsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate bool SlsCheckFn(IGameObject obj, ref float score);
        delegate bool SlsTestFn(Sim a, Phone target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void SlsRunFn();
        delegate void SlsSimFn(Sim s);

        static void RegisterForceSmallSlips() { Dispatcher.Register("smallslips_force", SlsRun); }

        static FieldInfo SlsField(Type t, string name)
        {
            for (Type u = t; u != null; u = u.BaseType) { FieldInfo f = u.GetField(name, kSlsAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            throw new McpException("setup: no field " + t.Name + "." + name);
        }

        static Delegate SlsBind(Type d, object target, Type t, string name)
        {
            MethodInfo m = t.GetMethod(name, kSlsAll | BindingFlags.DeclaredOnly);
            if (m == null) throw new McpException("setup: no method " + t.Name + "." + name);
            return target == null ? Delegate.CreateDelegate(d, m) : Delegate.CreateDelegate(d, target, m);  // bind-ok: with the object given
        }

        static object SlsRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { res["line"] = "nothing left to undo: each test puts everything back itself"; return res; }
            string line = op == "kiss" ? SlsKiss() : op == "dish" ? SlsDish() : op == "chess" ? SlsChess() : op == "cry" ? SlsCry() : op == "brawl" ? SlsBrawl() : op == "wedding" ? SlsWedding() : null;
            if (line == null) throw new McpException("setup: op kiss | dish | chess | cry | brawl | wedding | undo");
            res["line"] = line;
            return res;
        }

        static string SlsLine(string sw, string seen, bool control, bool broken, bool mended)
        {
            bool on = ModOn(sw) == true;
            return sw + " (switch " + (on ? "on" : "off") + "): " + seen + "; control " + (control ? "ok" : "failed") + "; verdict: "
                + (!control ? "BAD" : !on && broken ? "BROKEN" : on && mended ? "FIXED" : "NOBUG");
        }

        static List<Sim> SlsTownies()
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.TeenOrAbove && !s.SimDescription.IsRobot && s.Household != null
                    && !s.Household.IsSpecialHousehold && s.BuffManager != null && s.LotCurrent != null && !s.IsSleeping && s.RabbitHoleCurrent == null) l.Add(s);
            return l;
        }

        // ---- kiss: EA's prom event "first kiss" for a couple of townies who count as each other's date ----------------------------
        static string SlsKiss()
        {
            Sim x = null, y = null;
            foreach (Sim s in SlsTownies())
            {
                Sim p = s.Partner == null ? null : s.Partner.CreatedSim;
                if (p == null || p.HasBeenDestroyed || p.IsSelectable || p.BuffManager == null || p.BuffManager.HasElement(BuffNames.FirstKiss) || s.BuffManager.HasElement(BuffNames.FirstKiss)) continue;
                x = s; y = p; break;
            }
            if (x == null) throw new McpException("setup: no couple of townies in the world");
            Sims3.Gameplay.Abstracts.RabbitHole place = null;  // EA's message names the place of the prom
            foreach (Sims3.Gameplay.Abstracts.RabbitHole r in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Abstracts.RabbitHole>()) { place = r; break; }
            if (place == null) throw new McpException("setup: no rabbit hole in this world");
            Type t = typeof(PromSituation);
            FieldInfo inst = SlsField(t, "sInstance"), dates = SlsField(t, "mDates"), parts = SlsField(t, "mParticipants");
            MethodInfo mark = typeof(SimDescription).GetProperty("HadFirstKiss", kSlsAll).GetSetMethod(true);
            Relationship rel = Relationship.Get(x, y, true);
            FieldInfo liking = SlsField(typeof(LongTermRelationship), "mLiking");
            object was = inst.GetValue(null), wasLiking = liking.GetValue(rel.LTR);
            bool hx = x.SimDescription.HadFirstKiss, hy = y.SimDescription.HadFirstKiss;
            Dictionary<FieldInfo, object> weights = new Dictionary<FieldInfo, object>();
            try
            {
                // Only the event "first kiss" has a weight, so EA's draw must take it.
                foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    if (f.Name.StartsWith("kEventWeight") && f.FieldType == typeof(float)) weights[f] = f.GetValue(null);
                foreach (FieldInfo f in weights.Keys) f.SetValue(null, f.Name == "kEventWeightFirstKiss" ? 1f : 0f);
                object prom = Activator.CreateInstance(t, true);
                PairedListDictionary<SimDescription, SimDescription> d = new PairedListDictionary<SimDescription, SimDescription>();
                d[x.SimDescription] = y.SimDescription; d[y.SimDescription] = x.SimDescription;
                List<Sim> l = new List<Sim>(); l.Add(x); l.Add(y);
                dates.SetValue(prom, d); parts.SetValue(prom, l);
                SlsField(t, "mHasPromKing").SetValue(prom, true); SlsField(t, "mHasPromQueen").SetValue(prom, true);
                SlsField(t, "mLocation").SetValue(prom, place);
                inst.SetValue(null, prom);
                mark.Invoke(x.SimDescription, new object[] { false }); mark.Invoke(y.SimDescription, new object[] { false });
                ((SlsSimFn)SlsBind(typeof(SlsSimFn), null, t, "ExecuteRandomEvent"))(x);
                bool own = x.BuffManager.HasElement(BuffNames.FirstKiss), date = y.BuffManager.HasElement(BuffNames.FirstKiss);
                bool marked = x.SimDescription.HadFirstKiss && y.SimDescription.HadFirstKiss;
                return SlsLine("promfirstkissboth", "after the kiss: moodlet of the one told about " + own + ", of the date " + date + ", both marked " + marked, own && marked, !date, date);
            }
            finally
            {
                foreach (KeyValuePair<FieldInfo, object> w in weights) w.Key.SetValue(null, w.Value);
                inst.SetValue(null, was);
                x.BuffManager.RemoveElement(BuffNames.FirstKiss); y.BuffManager.RemoveElement(BuffNames.FirstKiss);
                mark.Invoke(x.SimDescription, new object[] { hx }); mark.Invoke(y.SimDescription, new object[] { hy });
                liking.SetValue(rel.LTR, wasLiking);
            }
        }

        // ---- dish: EA's test of a sink for a stack of dishes, the same sink whole and burnt ----------------------------------------
        static string SlsDish()
        {
            foreach (Sim s in SlsTownies())
            {
                foreach (Sink sink in s.LotCurrent.GetObjects<Sink>())
                {
                    if (sink.Charred || !sink.InWorld) continue;
                    ServingContainer.ServingContainer_CleanUp order = new ServingContainer.ServingContainer_CleanUp();
                    order.InstanceActor = s;
                    order.Actor = s;  // the test reads this field, which EA's Init sets beside InstanceActor
                    SlsCheckFn ask = (SlsCheckFn)SlsBind(typeof(SlsCheckFn), order, typeof(ServingContainer.ServingContainer_CleanUp), "CheckInUseAndRoutable");
                    float score = 1f;
                    if (!ask(sink, ref score)) continue;
                    bool burnt, after;
                    try { sink.Charred = true; score = 1f; burnt = ask(sink, ref score); }
                    finally { sink.Charred = false; }
                    score = 1f; after = ask(sink, ref score);
                    return SlsLine("dishcharred", "sink accepted when whole True, when burnt " + burnt + ", whole again " + after, after, burnt, !burnt);
                }
            }
            throw new McpException("setup: no townie on a lot with a sink that he can reach");
        }

        // ---- chess: EA's test of the phone call with nobody in town ----------------------------------------------------------------
        static string SlsChess()
        {
            Sim a = null; Phone phone = null;
            foreach (Sim s in SlsTownies()) if (s.LotCurrent.CountObjects<ChessTable>() > 0) { a = s; break; }
            if (a == null)
                foreach (ChessTable c in Sims3.Gameplay.Queries.GetObjects<ChessTable>())
                {
                    if (c.LotCurrent == null || c.LotCurrent.IsWorldLot) continue;
                    foreach (Sim s in SlsTownies()) { TstgHold(s, false); TstgPlace(s, c.LotCurrent); if (s.LotCurrent == c.LotCurrent) a = s; break; }
                    break;
                }
            if (a == null) { TstgBack(); throw new McpException("setup: no townie on a lot with a chess table"); }
            foreach (Phone p in Sims3.Gameplay.Queries.GetObjects<Phone>()) if (!p.HasBeenDestroyed && p.IsUsableBy(a)) { phone = p; break; }
            if (phone == null) phone = a.Inventory.Find<Phone>();
            bool taught = false;
            List<Household> town = Household.sHouseholdList;
            LogicSkill skill = null; SimDescription was = null;
            try
            {
                if (phone == null || !phone.IsUsableBy(a)) throw new McpException("setup: no phone in the world that this Sim can use");
                skill = a.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
                if (skill == null) { skill = a.SkillManager.AddElement(SkillNames.Logic) as LogicSkill; taught = true; }
                if (skill != null && !a.SkillManager.IsPlayerVisible(SkillNames.Logic) && taught) skill.ForceSkillLevelUp(1);
                if (skill == null || !a.SkillManager.IsPlayerVisible(SkillNames.Logic)) throw new McpException("setup: the Sim has no visible Logic skill");
                Type call = typeof(Phone).GetNestedType("CallInviteOverChessOpponent", kSlsAll);
                object def = call.GetField("Singleton", kSlsAll).GetValue(null);
                SlsTestFn test = (SlsTestFn)SlsBind(typeof(SlsTestFn), def, def.GetType(), "Test");
                was = skill.mChessRankingNextChallenger;
                GreyedOutTooltipCallback tip = null;
                string whole = SlsAsk(test, a, phone, ref tip);  // control: with the town as it is
                bool found = skill.mChessRankingNextChallenger != null;
                Household.sHouseholdList = new List<Household>();
                skill.mChessRankingNextChallenger = null;
                tip = null;
                string empty = SlsAsk(test, a, phone, ref tip);
                return SlsLine("chessnoopp", "the call's test with the town as it is: " + whole + " (opponent found " + found + "), with nobody in town: " + empty,
                    found && whole != "null error", empty == "null error", empty == "False");
            }
            finally
            {
                Household.sHouseholdList = town;
                if (skill != null) skill.mChessRankingNextChallenger = was;
                if (taught) a.SkillManager.RemoveElement(SkillNames.Logic);
                TstgBack();
            }
        }

        // The null error is what is tested here; any other error goes through and gives no verdict.
        static string SlsAsk(SlsTestFn test, Sim a, Phone phone, ref GreyedOutTooltipCallback tip)
        {
            try { return test(a, phone, false, ref tip).ToString(); }
            catch (NullReferenceException) { return "null error"; }
        }

        // ---- cry: EA's update of the moodlets for a Sim beside a crying toddler ----------------------------------------------------
        static string SlsCry()
        {
            Sim s = null, baby = null;
            List<Sim> all = SlsTownies();
            foreach (Sim x in all)
            {
                foreach (Sim y in all) if (x != y && x.LotCurrent == y.LotCurrent && x.RoomId == y.RoomId && !x.BuffManager.HasElement(BuffNames.CryingBaby) && !y.IdleManager.IsCrying) { s = x; baby = y; break; }
                if (s != null) break;
            }
            if (s == null) throw new McpException("setup: no two townies in one room");
            SimUpdate upd = new SimUpdate(s);  // an update object of our own that never runs by itself: not every townie has a task that can be found
            SlsRunFn run = (SlsRunFn)SlsBind(typeof(SlsRunFn), upd, typeof(SimUpdate), "CalculateSimEnvironmentScore");
            FieldInfo flags = SlsField(baby.SimDescription.GetType(), "mSimFlags"), list = SlsField(typeof(InteractionQueue), "mInteractionList"), active = SlsField(typeof(InteractionQueue), "mIsHeadInteractionActive");
            object age = flags.GetValue(baby.SimDescription), orders = list.GetValue(baby.InteractionQueue), head = active.GetValue(baby.InteractionQueue);
            try
            {
                const CASAgeGenderFlags ages = CASAgeGenderFlags.Baby | CASAgeGenderFlags.Toddler | CASAgeGenderFlags.Child | CASAgeGenderFlags.Teen | CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult | CASAgeGenderFlags.Elder;
                InteractionInstance cry = TimedCry.Singleton.CreateInstance(baby, baby, new InteractionPriority(InteractionPriorityLevel.Zero), false, false);
                List<InteractionInstance> now = new List<InteractionInstance>(); now.Add(cry);
                flags.SetValue(baby.SimDescription, (CASAgeGenderFlags)age & ~ages | CASAgeGenderFlags.Toddler);
                list.SetValue(baby.InteractionQueue, now); active.SetValue(baby.InteractionQueue, true);
                bool crying = SlsStays(s, baby, run);
                now.Clear();
                bool silent = SlsStays(s, baby, run);  // control: the cry is over
                bool clean = !baby.IdleManager.IsCrying;
                return SlsLine("oneshotcry", "Crying Baby moodlet after one update: toddler still cries " + crying + ", cry is over " + silent + ", no reason left behind " + clean, !silent && clean, !crying, crying);
            }
            finally
            {
                flags.SetValue(baby.SimDescription, age); list.SetValue(baby.InteractionQueue, orders); active.SetValue(baby.InteractionQueue, head);
                s.BuffManager.RemoveElement(BuffNames.CryingBaby);
            }
        }

        static bool SlsStays(Sim s, Sim baby, SlsRunFn run)
        {
            s.BuffManager.RemoveElement(BuffNames.CryingBaby);
            s.BuffManager.AddElement(BuffNames.CryingBaby, Origin.FromCryingBaby);
            BuffCryingBaby.BuffInstanceCryingBaby b = s.BuffManager.GetElement(BuffNames.CryingBaby) as BuffCryingBaby.BuffInstanceCryingBaby;
            if (b == null) throw new McpException("setup: the Sim does not take the Crying Baby moodlet");
            b.Baby = baby;
            s.UpdateEnvironment = true;  // as EA asks for an update at once: unseenenv then skips nothing
            run();
            return s.BuffManager.HasElement(BuffNames.CryingBaby);
        }

        // ---- brawl: EA's cleanup of the order of a Sim who joined a brawl alone, after a normal end and cut off ----------------------
        static string SlsBrawl()
        {
            Sim s = null;
            foreach (Sim x in SlsTownies()) if (!x.LotCurrent.IsWorldLot) { s = x; break; }
            if (s == null) throw new McpException("setup: no townie on a lot");
            Type t = typeof(BarBrawlSituation);
            BarBrawlSituation.BarBrawlJig main = BarBrawlSituation.BarBrawlJig.Create(s.Position, s.Level, s.ForwardVector), own = null;
            if (main == null) throw new McpException("setup: EA's brawl marker cannot be made");
            try
            {
                BarBrawlSituation b = Activator.CreateInstance(t, true) as BarBrawlSituation;
                SlsField(t, "mJig").SetValue(b, main);
                main.Situation = b;
                List<Sim> fighters = SlsField(t, "mParticipants").GetValue(b) as List<Sim>;
                FieldInfo noise = SlsField(t, "mSoundCounts");
                fighters.Add(s); noise.SetValue(b, 1);
                Type join = t.GetNestedType("JoinBrawl", kSlsAll);
                InteractionDefinition def = join.GetField("Singleton", kSlsAll).GetValue(null) as InteractionDefinition;
                // control: EA forgets the marker at the normal end, the cleanup then changes nothing
                def.CreateInstance(main, s, new InteractionPriority(InteractionPriorityLevel.Zero), false, true).Cleanup();
                bool control = fighters.Count == 1 && (int)noise.GetValue(b) == 1;
                own = BarBrawlSituation.BarBrawlJig.Create(main);
                if (own == null) throw new McpException("setup: no second brawl marker");
                own.StartVisualEffects();
                InteractionInstance cut = def.CreateInstance(main, s, new InteractionPriority(InteractionPriorityLevel.Zero), false, true);
                SlsField(join, "mJig").SetValue(cut, own);
                cut.Cleanup();
                int left = fighters.Count, sound = (int)noise.GetValue(b);
                return SlsLine("brawlsoloreset", "after a cut-off fight: fighters counted " + left + ", noise count " + sound, control, left == 1 && sound == 1, left == 0 && sound == 0);
            }
            finally
            {
                if (own != null && !own.HasBeenDestroyed) own.Destroy();
                main.Situation = null;
                main.Destroy();
            }
        }

        // ---- wedding: EA's wedding party, made and ended in the same call, for two townies who are a couple for the call ---------------
        static string SlsWedding()
        {
            Sim host = null, partner = null;
            foreach (Sim x in SlsTownies())
            {
                if (x.SimDescription.Partner != null || !x.SimDescription.YoungAdultOrAbove || x.LotHome == null || SlsWedMood(x)) continue;
                if (host == null) host = x;
                else if (x.Household != host.Household) { partner = x; break; }
            }
            if (partner == null) throw new McpException("setup: no two single townies of different households");
            FieldInfo pair = SlsField(typeof(SimDescription), "mPartner");
            object ph = pair.GetValue(host.SimDescription), pp = pair.GetValue(partner.SimDescription);
            try
            {
                WeddingParty party = new WeddingParty(host.LotHome, host, new List<SimDescription>(), Sims3.SimIFace.CAS.OutfitCategories.Formalwear, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Days, 2f));
                pair.SetValue(host.SimDescription, partner.SimDescription); pair.SetValue(partner.SimDescription, host.SimDescription);
                List<Sim> own = SlsField(typeof(WeddingParty), "mWeddingCandidates").GetValue(party) as List<Sim>;
                if (!own.Contains(host)) own.Add(host);
                host.AddWeddingDayBuff(); partner.AddWeddingDayBuff();
                bool before = host.BuffManager.HasElement(BuffNames.WeddingDay) && partner.BuffManager.HasElement(BuffNames.WeddingDay) && !host.IsMarried && !partner.IsMarried;
                party.Exit();
                bool control = before && host.BuffManager.HasElement(BuffNames.MissedWedding) && !host.BuffManager.HasElement(BuffNames.WeddingDay);
                bool kept = partner.BuffManager.HasElement(BuffNames.WeddingDay), missed = partner.BuffManager.HasElement(BuffNames.MissedWedding);
                return SlsLine("weddingdaymood", "party over without a wedding: partner's Wedding Day " + kept + ", Missed Wedding " + missed, control, kept && !missed, !kept && missed);
            }
            finally
            {
                pair.SetValue(host.SimDescription, ph); pair.SetValue(partner.SimDescription, pp);
                foreach (Sim s in new Sim[] { host, partner }) { s.BuffManager.RemoveElement(BuffNames.WeddingDay); s.BuffManager.RemoveElement(BuffNames.MissedWedding); }
            }
        }

        static bool SlsWedMood(Sim s) { return s.BuffManager.HasElement(BuffNames.WeddingDay) || s.BuffManager.HasElement(BuffNames.MissedWedding); }
    }
}
