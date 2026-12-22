using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/5503 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   tvromancecry_force:     an NPC (Dramatic added for the test if it has neither Dramatic nor Over-Emotional) and a TV whose
    //                           last played channel is a romantic one and whose playing channel is not (EA's state while the
    //                           TV stays on after a channel change); trigger builds EA's TV.WatchTV for the Sim and calls its
    //                           PostLoopTraitAndBuffSpecificStuff. BROKEN = EA cries for the previous channel (would up).
    //   stereorankties_force:   two stereos on one lot with the same cost and wired state (the repro buys two), both given the
    //                           same ranking for the test; trigger calls Stereo.CompareQuality both ways. BROKEN = -1 both
    //                           ways (would up); FIXED = opposite signs (fixed up).
    //   tvbrokenrecheck_force:  an NPC (Technophobe/AntiTV added for the test) about 10 m from a working TV; trigger queues EA's
    //                           TV+SabotageTV and breaks the TV with EA's BreakObject once the Run has started (the walk).
    //                           BROKEN = the walk ends in a sabotage of the broken TV (would up); FIXED = the Run stops (fixed up).
    //   cpuwizshockcount_force: an NPC Computer Whiz (trait added for the test) and a broken computer whose electrocution chance
    //                           is 100 for the test; trigger queues EA's Computer.RepairComputer. BROKEN = the Handiness journal
    //                           counts a shock that does not happen (would up); FIXED = taken back (fixed up).
    // undo restores every field, trait, tuning value and object state changed for the test and cancels the Sim's queue.
    public static partial class Handlers
    {
        delegate void EmfPostFn();
        static void RegisterForceElecMisc()
        {
            Dispatcher.Register("tvromancecry_force", delegate (Args a) { return ForceEm(a, 0); });
            Dispatcher.Register("stereorankties_force", delegate (Args a) { return ForceEm(a, 1); });
            Dispatcher.Register("tvbrokenrecheck_force", delegate (Args a) { return ForceEm(a, 2); });
            Dispatcher.Register("cpuwizshockcount_force", delegate (Args a) { return ForceEm(a, 3); });
        }

        static readonly string[] kEmfSwitch = { "tvromancecry", "stereorankties", "tvbrokenrecheck", "cpuwizshockcount" };
        static readonly int[] kEmfWould = { 46640, 46643, 46646, 46649 };
        const BindingFlags kEmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sEmfLast = typeof(TV).GetField("mLastPlayedChannel", kEmfAll);
        static readonly FieldInfo sEmfPlaying = typeof(TV).GetField("mPlayingChannel", kEmfAll);
        static readonly FieldInfo sEmfRank = typeof(Stereo).GetField("mCurrentLotStereoRanking", kEmfAll);
        static readonly FieldInfo sEmfTuning = typeof(RepairableComponent).GetField("mTuning", kEmfAll);
        static Sim sEmfSim;
        static GameObject sEmfObj, sEmfObj2;
        static TraitNames sEmfTrait = TraitNames.Unknown, sEmfOut = TraitNames.Unknown;
        static string sEmfLastOld, sEmfPlayingOld;
        static int sEmfRankA = -1, sEmfRankB = -1, sEmfMin = -1, sEmfMax = -1, sEmfR1, sEmfR2, sEmfShocks0;
        static RepairableComponent.Tuning sEmfTun;
        static AlarmHandle sEmfAlarm = AlarmHandle.kInvalidHandle;
        static InteractionInstance sEmfIi;
        static bool sEmfBroke;
        static int[] sEmfBase;

        static int[] EmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 46651) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sim EmfPickSim(bool notHandy)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.TeenOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsRobot && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && (!notHandy || !s.HasTrait(TraitNames.Handy))) return s;
            return null;
        }

        static void EmfAddTrait(TraitNames t)
        {
            if (sEmfSim.HasTrait(t)) return;
            // hidden: false - EA refuses a normal trait as hidden (12-22 load). A Sim with full or conflicting traits lends one until undo.
            bool ok = sEmfSim.TraitManager.AddElement(t, false);
            if (!ok)
                foreach (Trait o in new List<Trait>(sEmfSim.TraitManager.List))
                {
                    if (o == null || !o.IsVisible || o.IsReward) continue;
                    sEmfSim.TraitManager.RemoveElement(o.Guid);
                    if (sEmfSim.TraitManager.AddElement(t, false)) { sEmfOut = o.Guid; ok = true; break; }
                    sEmfSim.TraitManager.AddElement(o.Guid, false);
                }
            if (!ok) throw new McpException("force: could not add trait " + t + " for the test");
            sEmfTrait = t;
        }

        static object ForceEm(Args a, int part)
        {
            RequireLive();
            string sw = kEmfSwitch[part], op = a.Str("op", "read");
            if (op == "setup")
            {
                EmfUndo();
                Dictionary<string, object> r = Util.Obj();
                if (part == 1)
                {
                    List<Stereo> all = new List<Stereo>(Sims3.Gameplay.Queries.GetObjects<Stereo>());
                    for (int i = 0; i < all.Count && sEmfObj == null; i++)
                        for (int j = i + 1; j < all.Count && sEmfObj == null; j++)
                            if (all[i].InWorld && all[j].InWorld && all[i].LotCurrent == all[j].LotCurrent && all[i].Cost == all[j].Cost && all[i].IsWired == all[j].IsWired)
                            { sEmfObj = all[i]; sEmfObj2 = all[j]; }
                    if (sEmfObj == null) throw new McpException("stereorankties_force: no two stereos with the same cost on one lot (the repro's buy_object steps buy two)");
                    sEmfRankA = (int)sEmfRank.GetValue(sEmfObj); sEmfRankB = (int)sEmfRank.GetValue(sEmfObj2);
                    sEmfRank.SetValue(sEmfObj, 7); sEmfRank.SetValue(sEmfObj2, 7);
                    r["a"] = sEmfObj.GetType().Name; r["b"] = sEmfObj2.GetType().Name;
                    return r;
                }
                sEmfSim = EmfPickSim(part == 3);
                if (sEmfSim == null) throw new McpException(sw + "_force: no teen or older NPC on a lot");
                sEmfSim.InteractionQueue.CancelAllInteractions();
                if (part == 0 || part == 2)
                {
                    foreach (TV tv in Sims3.Gameplay.Queries.GetObjects<TV>())
                        if (tv != null && tv.InWorld && tv.LotCurrent != null && !tv.LotCurrent.IsWorldLot && tv.UseCount == 0 && tv.Repairable != null && !tv.Repairable.Broken
                            && (part == 0 || (tv.Upgradable != null && !tv.Upgradable.Unbreakable))) { sEmfObj = tv; break; }
                    if (sEmfObj == null) throw new McpException(sw + "_force: no free working TV on a lot");
                }
                if (part == 0)
                {
                    if (!sEmfSim.HasTrait(TraitNames.OverEmotional)) EmfAddTrait(TraitNames.Dramatic);
                    string rom = null, other = null;
                    foreach (KeyValuePair<string, TVChannelData> kv in TVChannelData.sTVChannelDictionary)
                    {
                        if (kv.Value == null || kv.Value.IsSpecialChannel) continue;
                        if (kv.Value.IsRomanticChannel) { if (rom == null) rom = kv.Key; }
                        else if (other == null) other = kv.Key;
                    }
                    if (rom == null || other == null) throw new McpException("tvromancecry_force: no romantic and non-romantic channel pair");
                    sEmfLastOld = sEmfLast.GetValue(sEmfObj) as string; sEmfPlayingOld = sEmfPlaying.GetValue(sEmfObj) as string;
                    sEmfLast.SetValue(sEmfObj, rom); sEmfPlaying.SetValue(sEmfObj, other);
                    r["last"] = rom; r["playing"] = other;
                }
                else if (part == 2)
                {
                    EmfAddTrait(TraitNames.AntiTV);
                    Vector3 p = sEmfObj.Position + sEmfObj.ForwardVector * 10f, fwd = sEmfObj.ForwardVector;
                    GlobalFunctions.FindGoodLocationNearby(sEmfSim, ref p, ref fwd);
                    sEmfSim.SetPosition(p);
                }
                else
                {
                    foreach (Computer pc in Sims3.Gameplay.Queries.GetObjects<Computer>())
                        if (pc != null && pc.InWorld && pc.UseCount == 0 && pc.Repairable != null && pc.LotCurrent != null && !pc.LotCurrent.IsWorldLot) { sEmfObj = pc; break; }
                    if (sEmfObj == null) throw new McpException("cpuwizshockcount_force: no free computer on a lot");
                    EmfAddTrait(TraitNames.ComputerWhiz);
                    sEmfSim.BuffManager.RemoveElement(BuffNames.SingedElectricity);
                    Computer pc2 = (Computer)sEmfObj;
                    if (!pc2.Repairable.Broken) pc2.Repairable.BreakObject(sEmfSim, false);
                    sEmfTun = sEmfTuning.GetValue(pc2.Repairable) as RepairableComponent.Tuning;
                    if (sEmfTun == null) throw new McpException("cpuwizshockcount_force: RepairableComponent.mTuning not found");
                    sEmfMin = sEmfTun.MinChanceOfElectrocution; sEmfMax = sEmfTun.MaxChanceOfElectrocution;
                    sEmfTun.MinChanceOfElectrocution = 100; sEmfTun.MaxChanceOfElectrocution = 100;
                    sEmfSim.SetPosition(pc2.Position);
                }
                r["sim"] = sEmfSim.FullName; r["object"] = sEmfObj.GetType().Name; r["traitAdded"] = sEmfTrait.ToString();
                return r;
            }
            if (op == "undo") { bool had = sEmfObj != null; EmfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sEmfObj == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sEmfBase = (int[])EmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                if (part == 0)
                {
                    InteractionInstance ii = TV.WatchTV.Singleton.CreateInstance(sEmfObj, sEmfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    MethodInfo post = typeof(TV.WatchTV).GetMethod("PostLoopTraitAndBuffSpecificStuff", kEmfAll, null, Type.EmptyTypes, null);
                    if (post == null) throw new McpException("tvromancecry_force: WatchTV.PostLoopTraitAndBuffSpecificStuff not found");
                    try { ((EmfPostFn)Delegate.CreateDelegate(typeof(EmfPostFn), ii, post))(); t["threw"] = false; }  // bind-ok: EA's concrete WatchTV method (hooked by a fix: MethodInfo.Invoke throws TargetException)
                    catch (Exception e) { t["threw"] = e.GetType().Name; }
                }
                else if (part == 1)
                {
                    sEmfR1 = Stereo.CompareQuality((Stereo)sEmfObj, (Stereo)sEmfObj2);
                    sEmfR2 = Stereo.CompareQuality((Stereo)sEmfObj2, (Stereo)sEmfObj);
                    t["ab"] = sEmfR1; t["ba"] = sEmfR2;
                }
                else if (part == 2)
                {
                    Type st = typeof(TV).GetNestedType("SabotageTV", BindingFlags.Public | BindingFlags.NonPublic);
                    FieldInfo sf = st != null ? st.GetField("Singleton", kEmfAll) : null;
                    InteractionDefinition def = sf != null ? sf.GetValue(null) as InteractionDefinition : null;
                    if (def == null) throw new McpException("tvbrokenrecheck_force: TV+SabotageTV.Singleton not found");
                    sEmfIi = def.CreateInstance(sEmfObj, sEmfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    t["queued"] = sEmfSim.InteractionQueue.Add(sEmfIi);
                    sEmfBroke = false;
                    sEmfAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, EmfBreakWhenWalking, 1f, TimeUnit.Minutes, "ts3agent tvbrokenrecheck force", AlarmType.NeverPersisted, null);
                }
                else
                {
                    Handiness h = sEmfSim.SkillManager.GetElement(SkillNames.Handiness) as Handiness;
                    sEmfShocks0 = h != null ? h.GetNumberTimesElectrocuted() : 0;
                    InteractionInstance ii = Computer.RepairComputer.Singleton.CreateInstance(sEmfObj, sEmfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    t["queued"] = sEmfSim.InteractionQueue.Add(ii);
                }
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sEmfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int[] c = EmfCounters();
            int ws = kEmfWould[part];
            int would = c[ws] - sEmfBase[ws], fixd = c[ws + 1] - sEmfBase[ws + 1], err = c[ws + 2] - sEmfBase[ws + 2];
            string detail;
            bool brokenSeen, fixedSeen;
            if (part == 1)
            {
                detail = "CompareQuality(a,b) " + sEmfR1 + ", (b,a) " + sEmfR2;
                brokenSeen = sEmfR1 == sEmfR2; fixedSeen = sEmfR1 == -sEmfR2 && sEmfR1 != 0;
            }
            else if (part == 3)
            {
                Handiness h = sEmfSim.SkillManager.GetElement(SkillNames.Handiness) as Handiness;
                int added = (h != null ? h.GetNumberTimesElectrocuted() : 0) - sEmfShocks0;
                detail = "journal shocks added " + added + ", singed " + sEmfSim.BuffManager.HasElement(BuffNames.SingedElectricity);
                brokenSeen = added > 0; fixedSeen = added == 0;
            }
            else
            {
                detail = part == 0 ? "last channel romantic, playing channel not" : "TV broken during the walk " + sEmfBroke;
                brokenSeen = true; fixedSeen = true;
            }
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && brokenSeen ? "BROKEN" : fixd > 0 && would == 0 && fixedSeen ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + (sEmfSim != null ? sEmfSim.FullName + " on " : "") + sEmfObj.GetType().Name + ", " + detail
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fixd; res["errors"] = err;
            return res;
        }

        static void EmfBreakWhenWalking()
        {
            TV tv = sEmfObj as TV;
            if (sEmfSim == null || tv == null || sEmfIi == null) { EmfStopAlarm(); return; }
            if (sEmfSim.CurrentInteraction == sEmfIi && !tv.Repairable.Broken)
            {
                tv.Repairable.BreakObject(sEmfSim, false);
                sEmfBroke = true;
                EmfStopAlarm();
            }
        }

        static void EmfStopAlarm()
        {
            if (sEmfAlarm != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(sEmfAlarm); sEmfAlarm = AlarmHandle.kInvalidHandle; }
        }

        static void EmfUndo()
        {
            EmfStopAlarm();
            if (sEmfObj is TV && sEmfLast != null && sEmfPlaying != null && (sEmfLastOld != null || sEmfPlayingOld != null))
            { sEmfLast.SetValue(sEmfObj, sEmfLastOld); sEmfPlaying.SetValue(sEmfObj, sEmfPlayingOld); }
            if (sEmfObj2 != null && sEmfRank != null) { sEmfRank.SetValue(sEmfObj, sEmfRankA); sEmfRank.SetValue(sEmfObj2, sEmfRankB); }
            if (sEmfTun != null && sEmfMin >= 0) { sEmfTun.MinChanceOfElectrocution = sEmfMin; sEmfTun.MaxChanceOfElectrocution = sEmfMax; }
            if (sEmfSim != null && !sEmfSim.HasBeenDestroyed)
            {
                sEmfSim.InteractionQueue.CancelAllInteractions();
                if (sEmfTrait != TraitNames.Unknown) sEmfSim.TraitManager.RemoveElement(sEmfTrait);
                if (sEmfOut != TraitNames.Unknown) sEmfSim.TraitManager.AddElement(sEmfOut, false);
            }
            if (sEmfObj != null && !sEmfObj.HasBeenDestroyed && sEmfObj.Repairable != null && sEmfObj.Repairable.Broken && (sEmfTun != null || sEmfBroke))
                sEmfObj.Repairable.ForceRepaired(sEmfSim);
            sEmfSim = null; sEmfObj = null; sEmfObj2 = null; sEmfTrait = TraitNames.Unknown; sEmfOut = TraitNames.Unknown; sEmfLastOld = null; sEmfPlayingOld = null;
            sEmfRankA = -1; sEmfRankB = -1; sEmfTun = null; sEmfMin = -1; sEmfMax = -1; sEmfIi = null; sEmfBroke = false; sEmfBase = null;
        }
    }
}
