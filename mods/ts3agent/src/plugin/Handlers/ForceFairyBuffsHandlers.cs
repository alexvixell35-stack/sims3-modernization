using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Weather;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6401 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   innerbeautyonceapply_force: an NPC with Inner Beauty; trigger gives it again the way PreInnerBeauty and OnBestowInnerBeauty do,
    //                               then removes the moodlet. BROKEN = Charisma gain stays +2; FIXED = back to where it was.
    //   innerbeautyrepair_force:    an NPC with Inner Beauty; trigger makes the leak by hand (a second broadcaster and +2, what EA's
    //                               second ApplyEffects does), removes the moodlet and runs the load pass.
    //   felicityloadalarm_force:    an NPC with Flight of Felicity; trigger removes the alarm but keeps the handle, as a load does, and
    //                               runs the load pass. BROKEN = no live alarm; FIXED = a live one.
    //   buffloadalarm_force:        the same with Soaked.
    //   moonbuffsunrise_force:      the sunrise moved to about 6:30 (WeatherControl), then an NPC made a fairy. BROKEN = the alarm is set
    //                               for 5:00; FIXED = for the sunrise.
    //   giftreceiver_force:         an NPC fairy and a mummy NPC; trigger asks for a gift 12 times through EA's callback. BROKEN = some
    //                               asks gave nothing; FIXED = all gave Gold and Toads.
    // undo takes back the moodlets, the occults, the leak and the sunrise.
    public static partial class Handlers
    {
        static readonly string[] kFbfSwitch = { "innerbeautyonceapply", "innerbeautyrepair", "felicityloadalarm", "buffloadalarm", "moonbuffsunrise", "giftreceiver" };
        const int kFbfFirst = 53020;  // would / fixed / errors, three slots a switch
        const BindingFlags kFbfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        delegate void FbfAsk(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i);
        static Sim sFbfA, sFbfFairy;
        static bool sFbfMummy, sFbfSunMoved;
        static float sFbfGain, sFbfOffset, sFbfHour;
        static int sFbfEmpty;
        static ReactionBroadcaster sFbfFirstRb;
        static int[] sFbfBase;

        static void RegisterForceFairyBuffs()
        {
            Dispatcher.Register("innerbeautyonceapply_force", delegate (Args a) { return ForceFbf(a, 0); });
            Dispatcher.Register("innerbeautyrepair_force", delegate (Args a) { return ForceFbf(a, 1); });
            Dispatcher.Register("felicityloadalarm_force", delegate (Args a) { return ForceFbf(a, 2); });
            Dispatcher.Register("buffloadalarm_force", delegate (Args a) { return ForceFbf(a, 3); });
            Dispatcher.Register("moonbuffsunrise_force", delegate (Args a) { return ForceFbf(a, 4); });
            Dispatcher.Register("giftreceiver_force", delegate (Args a) { return ForceFbf(a, 5); });
        }

        static int[] FbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 53037) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void FbfLoadPass()
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type ty = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = ty == null ? null : ty.GetMethod("FairyBuffsLoadPass", BindingFlags.Static | BindingFlags.Public);
                if (m != null) { m.Invoke(null, null); return; }
            }
            throw new McpException("Ts3Fixes.Fixes.FairyBuffsLoadPass not found");
        }

        static float FbfCharisma() { return sFbfA.SkillManager.GetSkillGainModifier(SkillNames.Charisma); }

        static object ForceFbf(Args a, int part)
        {
            RequireLive();
            string sw = kFbfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFbfA != null; FbfUndo(); return r; }
            if (op == "setup")
            {
                FbfUndo();
                Sim second = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.IsSelectable
                        || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.Service != null || s.OccultManager == null || s.OccultManager.CurrentOccultTypes != OccultTypes.None
                        || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Posture != s.Standing || s.IsOutfitPending() || s.BuffManager.HasTransformBuff()) continue;
                    if (sFbfA == null) sFbfA = s;
                    else { second = s; break; }
                }
                if (sFbfA == null || (part == 5 && second == null)) { sFbfA = null; throw new McpException(sw + "_force: not enough standing adult NPCs without an occult on lots"); }
                sFbfA.InteractionQueue.CancelAllInteractions();
                sFbfA.Autonomy.IncrementAutonomyDisabled();
                sFbfGain = FbfCharisma();
                bool ok = true;
                if (part < 2) ok = sFbfA.BuffManager.AddTransformationElement(BuffNames.InnerBeauty, Origin.FromFairy);
                else if (part == 2) ok = sFbfA.BuffManager.AddElement(BuffNames.FlightOfFelicity, Origin.FromFairy);
                else if (part == 3) { sFbfA.BuffManager.RemoveElement(BuffNames.Soaked); sFbfA.BuffManager.AddElement(BuffNames.Soaked, Origin.FromWetDog); ok = sFbfA.BuffManager.HasElement(BuffNames.Soaked); }
                else if (part == 5)
                {
                    sFbfFairy = second;
                    ok = second.OccultManager.AddOccultType(OccultTypes.Fairy, true, false, false);
                    if (ok) second.SkillManager.AddElement(SkillNames.FairyMagic).ForceSkillLevelUp(OccultFairy.FairySocialPlayTrick.kRequiredleLevelForInnerBeauty);
                    else sFbfFairy = null;
                    sFbfMummy = ok && sFbfA.OccultManager.AddOccultType(OccultTypes.Mummy, true, false, false);
                    ok = sFbfMummy;
                }
                if (!ok) { FbfUndo(); throw new McpException(sw + "_force: the game refused the test state"); }
                r["sim"] = sFbfA.FullName;
                return r;
            }
            if (sFbfA == null) throw new McpException(sw + "_force: run op setup first");
            BuffManager bm = sFbfA.BuffManager;
            if (op == "trigger")
            {
                int[] start = (int[])FbfCounters().Clone();
                if (part < 2)
                {
                    InnerBeauty.BuffInstanceInnerBeauty b = bm.GetElement(BuffNames.InnerBeauty) as InnerBeauty.BuffInstanceInnerBeauty;
                    if (b == null || !b.EffectsApplied) throw new McpException(sw + "_force: Inner Beauty is not applied yet (raise the wait after setup)");
                    sFbfFirstRb = b.mPointAndLaugh;
                    if (part == 0)
                    {
                        bm.AddTransformationElement(BuffNames.InnerBeauty, Origin.FromFairy);  // PreInnerBeauty
                        b.WaitToApplyUniform = true;
                        b.ApplyTransformedOutfitSwap();                                        // OnBestowInnerBeauty
                    }
                    else
                    {
                        b.mPointAndLaugh = new ReactionBroadcaster(sFbfA, sFbfFirstRb.BroadcasterParams, b.EnterInnerBeautyRange);
                        sFbfA.SkillManager.AddToSkillGainModifier(SkillNames.Charisma, 2f);
                    }
                    bm.RemoveElement(BuffNames.InnerBeauty);
                    if (part == 1) FbfLoadPass();
                }
                else if (part == 2)
                {
                    FlightOfFelicity.BuffInstanceFlightOfFelicity b = bm.GetElement(BuffNames.FlightOfFelicity) as FlightOfFelicity.BuffInstanceFlightOfFelicity;
                    if (b == null || !b.EffectsApplied) throw new McpException(sw + "_force: Flight of Felicity is not applied yet");
                    sFbfA.RemoveAlarm(b.mMoodAlarm);
                    FbfLoadPass();
                }
                else if (part == 3)
                {
                    sFbfA.RemoveAlarm(((BuffSoaked.BuffInstanceSoaked)bm.GetElement(BuffNames.Soaked)).PuddleAlarmHandle);
                    FbfLoadPass();
                }
                else if (part == 4)
                {
                    float was = World.GetSunriseTime();
                    WeatherControl.SetSunriseAndSunsetTimeOffsets(1.5f, 0f);
                    sFbfSunMoved = true;
                    sFbfOffset = was - (World.GetSunriseTime() - 1.5f);  // Seasons sets its own offsets again within the hour anyway
                    if (!sFbfA.OccultManager.AddOccultType(OccultTypes.Fairy, true, false, false)) throw new McpException(sw + "_force: could not make the NPC a fairy for the test");
                    sFbfFairy = sFbfA;
                    AlarmHandle h = (AlarmHandle)typeof(OccultFairy).GetField("mDayTimeAlarm", kFbfAll).GetValue(sFbfA.OccultManager.GetOccultType(OccultTypes.Fairy));
                    sFbfHour = (SimClock.CurrentTime().Hour + sFbfA.GetTimeLeft(h, TimeUnit.Hours)) % 24f - World.GetSunriseTime();
                }
                else
                {
                    FbfAsk ask = (FbfAsk)Delegate.CreateDelegate(typeof(FbfAsk), typeof(SocialCallback).GetMethod("OnAskForFairyGiftSuccess", kFbfAll));
                    sFbfEmpty = 0;
                    for (int i = 0; i < 12; i++)
                    {
                        ask(sFbfA, sFbfFairy, "", null, null);
                        if (!bm.HasElement(BuffNames.GoldenToad)) sFbfEmpty++;
                        bm.RemoveElement(BuffNames.GoldenToad);
                    }
                }
                sFbfBase = start;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            string detail;
            bool good;
            if (part < 2) { float left = FbfCharisma() - sFbfGain; good = Math.Abs(left) < 0.01f; detail = "Charisma gain left over " + left; }
            else if (part == 2 || part == 3)
            {
                AlarmHandle h = part == 2 ? ((FlightOfFelicity.BuffInstanceFlightOfFelicity)bm.GetElement(BuffNames.FlightOfFelicity)).mMoodAlarm : ((BuffSoaked.BuffInstanceSoaked)bm.GetElement(BuffNames.Soaked)).PuddleAlarmHandle;
                good = sFbfA.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                detail = "alarm alive after the load pass " + good;
            }
            else if (part == 4) { good = Math.Abs(sFbfHour) < 0.05f; detail = "alarm minus sunrise " + sFbfHour.ToString("0.00") + " h"; }
            else { good = sFbfEmpty == 0; detail = "asks that gave nothing " + sFbfEmpty + " of 12"; }
            int[] c = FbfCounters();
            int ws = kFbfFirst + part * 3;
            int would = c[ws] - sFbfBase[ws], fixd = c[ws + 1] - sFbfBase[ws + 1], err = c[ws + 2] - sFbfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !good ? "BROKEN" : fixd > 0 && would == 0 && good ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sFbfA.FullName + " " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbfUndo()
        {
            Sim s = sFbfA;
            if (s != null && !s.HasBeenDestroyed)
            {
                foreach (BuffNames b in new BuffNames[] { BuffNames.InnerBeauty, BuffNames.FlightOfFelicity, BuffNames.Soaked, BuffNames.GoldenToad })
                    if (s.BuffManager.HasElement(b)) s.BuffManager.RemoveElement(b);
                if (sFbfFirstRb != null && sFbfFirstRb.BroadcastingObject != null) sFbfFirstRb.Dispose();
                float left = FbfCharisma() - sFbfGain;
                if (Math.Abs(left) > 0.01f) s.SkillManager.SubtractFromSkillGainModifier(SkillNames.Charisma, left);
                if (sFbfMummy) s.OccultManager.RemoveOccultType(OccultTypes.Mummy);
                s.Autonomy.DecrementAutonomyDisabled();
            }
            if (sFbfFairy != null && !sFbfFairy.HasBeenDestroyed) sFbfFairy.OccultManager.RemoveOccultType(OccultTypes.Fairy);
            if (sFbfSunMoved) WeatherControl.SetSunriseAndSunsetTimeOffsets(sFbfOffset, 0f);
            sFbfA = sFbfFairy = null; sFbfMummy = sFbfSunMoved = false; sFbfFirstRb = null; sFbfBase = null; sFbfEmpty = 0;
        }
    }
}
