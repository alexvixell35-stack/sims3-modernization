using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.ChildrenObjects;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6901 (ops setup|trigger|read|undo; read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Objects that must stand in the world are bought by the repro.
    //   whackreset_force:        EA's PreGameCommon starts a game on the machine, then the machine is reset. BROKEN = its broadcaster is still there.
    //   loopsoundreset_force:    a household Sim rides the mechanical bull and is reset while the loop sound plays. Judged by the counters.
    //   pottygainstop_force:     a lesson's Cleanup while the pupil's test skill still gains. BROKEN = it goes on.
    //   mirrormakeover_force:    a household Sim without an occult gets a makeover. BROKEN = no gain of Social at its end (looked at every tick
    //                            while it runs: afterwards he goes to work or talks, and that pays Social too).
    //   mirrorgossip_force:      EA's GetGossipAbout as the mirror calls it for an NPC. BROKEN = a text for the player.
    //   fortuneadded_force:      EA's AddUserCreatedFortune. Judged by the counters (the notice is shown on screen).
    //   fortuneexport_force:     a maker with one written fortune is exported and imported into another. BROKEN = it is gone.
    //   moodlampownerless_force: a lit lamp whose owner is not in the world gets EA's lights-out callback. BROKEN = still lit.
    //   caravangift_force:       EA's GetRandomItem 40 times for a household Sim. BROKEN = rolls without a name.
    public static partial class Handlers
    {
        static readonly string[] kFsoSwitch = { "whackreset", "loopsoundreset", "pottygainstop", "mirrormakeover", "mirrorgossip", "fortuneadded", "fortuneexport", "moodlampownerless", "caravangift" };
        const int kFsoFirst = 58030;  // would / fixed / errors, three slots a switch
        const BindingFlags kFsoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type kFsoLamp = typeof(MagicMirror).Assembly.GetType("Sims3.Gameplay.Objects.Lighting.MoodLamp");  // internal
        delegate void FsoGameFn(Sim a, WhackASupernatural t, WhackASupernatural.HeadTypes h);
        delegate string FsoGiftFn(Sim sim);

        static void RegisterForceSnObjects()
        {
            Dispatcher.Register("whackreset_force", delegate (Args a) { return ForceFso(a, 0); });
            Dispatcher.Register("loopsoundreset_force", delegate (Args a) { return ForceFso(a, 1); });
            Dispatcher.Register("pottygainstop_force", delegate (Args a) { return ForceFso(a, 2); });
            Dispatcher.Register("mirrormakeover_force", delegate (Args a) { return ForceFso(a, 3); });
            Dispatcher.Register("mirrorgossip_force", delegate (Args a) { return ForceFso(a, 4); });
            Dispatcher.Register("fortuneadded_force", delegate (Args a) { return ForceFso(a, 5); });
            Dispatcher.Register("fortuneexport_force", delegate (Args a) { return ForceFso(a, 6); });
            Dispatcher.Register("moodlampownerless_force", delegate (Args a) { return ForceFso(a, 7); });
            Dispatcher.Register("caravangift_force", delegate (Args a) { return ForceFso(a, 8); });
        }

        static Sim sFsoA, sFsoB;
        static GameObject sFsoObj, sFsoObj2;
        static bool sFsoSkill, sFsoReady, sFsoReset, sFsoText;
        static int sFsoNameless;
        static float sFsoSocial;
        static ulong sFsoLast;  // mirrormakeover: the Sim of the arm before
        static float sFsoJump, sFsoAfter, sFsoWas;
        static bool sFsoMotive;
        static string sFsoEnd;
        static InteractionInstance sFsoUp;
        static List<IGameObject> sFsoGifts;
        static int[] sFsoBase1671;

        static FieldInfo FsoField(Type t, string name)
        {
            FieldInfo f = t != null ? t.GetField(name, kFsoAll) : null;
            if (f == null) throw new McpException("force step: field " + name + " not found");
            return f;
        }

        static Sim FsoPick(bool household, Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.IsSelectable == household && s.Service == null
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None
                    && !s.IsOutfitPending() && !s.BuffManager.HasTransformBuff() && !s.BuffManager.HasElement(BuffNames.Fatigued) && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && !s.SimInRabbitHolePosture) return s;
            return null;
        }

        static T FsoFind<T>(string sw) where T : GameObject
        {
            foreach (T o in Sims3.Gameplay.Queries.GetObjects<T>()) if (o != null && !o.HasBeenDestroyed && o.InWorld && !o.InUse) return o;
            throw new McpException(sw + "_force: no free " + typeof(T).Name + " in the world (the repro's buy_object step buys one)");
        }

        // A bought object can land in a room the household has not explored (a neighbour's flat), where EA refuses every order: moves it to
        // the Sim or outside, then the Sim beside it.
        static void FsoBring(string sw, Sim s, GameObject o)
        {
            if (!s.IsRouting && s.Posture != s.Standing) throw new McpException(sw + "_force: " + s.FullName + " is not standing (posture " + s.Posture + ")");
            Vector3 p, f = Vector3.UnitZ;
            if (TombRoomManager.IsObjectInAFoggedRoom(o))
            {
                List<Vector3> from = new List<Vector3>();
                from.Add(s.Position);
                if (o.LotCurrent != null && !o.LotCurrent.IsWorldLot) for (int i = 0; i < 4; i++) from.Add(o.LotCurrent.Corners[i]);
                bool moved = false;
                foreach (Vector3 v in from)
                {
                    p = v;
                    if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(o, ref p, ref f) || TombRoomManager.IsPointInAFoggedRoom(p)) continue;
                    o.SetPosition(p); o.SetForward(f); moved = true;
                    break;
                }
                if (!moved) throw new McpException(sw + "_force: the " + o.GetType().Name + " stands in an unexplored room and there is no free spot outside it");
            }
            if (s.RoomId == o.RoomId && s.Level == o.Level && s.LotCurrent == o.LotCurrent) return;
            p = o.Position;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocationNearby(s, ref p, ref f)) throw new McpException(sw + "_force: no free spot beside the " + o.GetType().Name + " for " + s.FullName);
            s.SetPosition(p); s.SetForward(f);
        }

        // Ends what the Sim does. EA's own order takes him out of a seat or a conversation; it runs after this call.
        static bool FsoStand(Sim s)
        {
            if (sFsoUp != null && s.InteractionQueue.HasInteraction(sFsoUp)) return false;  // on his way: a second cancel would stop that too
            s.InteractionQueue.CancelAllInteractions();
            if (s.Posture == s.Standing) return true;
            sFsoUp = s.Posture.GetStandingTransition();
            if (sFsoUp != null) s.InteractionQueue.AddNext(sFsoUp);
            return false;
        }

        // AddNext answers no without a word: ask EA's test first and tell its reason.
        static void FsoPush(string sw, Sim s, InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = i.InteractionDefinition.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !s.InteractionQueue.AddNext(i))
                throw new McpException(sw + "_force: EA refuses " + i.GetType().Name + " for " + s.FullName + ": " + why + (tip != null ? " (" + tip() + ")" : ""));
        }

        // A World Adventures object, not EP7: its product key as shipped (OBJD "fortuneCookieMaker").
        static FortuneCookieMaker FsoMaker(string sw)
        {
            IGameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98975AuL, 0x319E4F1Du, 0x08000000u));
            FortuneCookieMaker m = g as FortuneCookieMaker;
            if (m == null) throw new McpException(sw + "_force: the fortune cookie maker's product made " + (g == null ? "nothing (World Adventures not installed? " + Simulator.sCreateObjectError + ")" : g.GetType().Name));
            return m;
        }

        static object ForceFso(Args a, int part)
        {
            RequireLive();
            string sw = kFsoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFsoBase1671 != null; FsoUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsoFirst + 3 * kFsoSwitch.Length) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FsoUndo();
                if (part == 3 && sFsoLast != 0uL)
                {
                    SimDescription last = SimDescription.Find(sFsoLast);  // both arms with the same Sim, when he still can
                    if (last != null && last.CreatedSim != null && last.CreatedSim.InWorld && last.CreatedSim.IsSelectable && !last.CreatedSim.SimInRabbitHolePosture && !last.CreatedSim.IsSleeping && last.CreatedSim.LotCurrent == last.Household.LotHome) sFsoA = last.CreatedSim;
                }
                if (sFsoA == null) sFsoA = FsoPick(part == 1 || part == 3 || part == 8, null);  // the caravan announces gifts to the player's Sims only
                if (part == 2 || part == 4) sFsoB = FsoPick(false, sFsoA);
                if (sFsoA == null || ((part == 2 || part == 4) && sFsoB == null)) { sFsoA = null; throw new McpException(sw + "_force: not enough free adults on a lot (human, no occult, not pregnant or tired, " + (part == 1 || part == 3 || part == 8 ? "in the household)" : "not in the household)")); }
                sFsoBase1671 = (int[])c.Clone();
                try { FsoSetup(part, sw); }
                catch (Exception) { FsoUndo(); throw; }
                r["sim"] = sFsoA.FullName; r["object"] = sFsoObj != null ? sFsoObj.GetType().Name : null;
                return r;
            }
            if (sFsoA == null || sFsoBase1671 == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "ready")
            {
                if (part != 3) throw new McpException(sw + "_force: op ready is for mirrormakeover only");
                if (!sFsoReady && FsoStand(sFsoA)) { FsoBring(sw, sFsoA, sFsoObj); sFsoReady = true; }
                r["ready"] = sFsoReady; r["posture"] = sFsoA.Posture.ToString();
                return r;
            }
            if (op == "watched") { r["done"] = sFsoEnd != null; r["doing"] = sFsoA.CurrentInteraction != null ? sFsoA.CurrentInteraction.GetType().Name : "nothing"; return r; }
            if (op == "trigger" && part == 3 && !sFsoReady) throw new McpException(sw + "_force: setup: " + sFsoA.FullName + " does not stand yet (posture " + sFsoA.Posture + "); poll op ready first");
            if (op == "trigger") { sFsoBase1671 = (int[])c.Clone(); FsoTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            int ws = kFsoFirst + part * 3;
            int would = c[ws] - sFsoBase1671[ws], fixd = c[ws + 1] - sFsoBase1671[ws + 1], err = c[ws + 2] - sFsoBase1671[ws + 2];
            bool broken, ok;
            string detail;
            switch (part)
            {
                case 0: broken = ((WhackASupernatural)sFsoObj).mWatchBroadcaster != null; ok = !broken; detail = "watch broadcaster after the reset " + broken; break;
                case 1: broken = sFsoReset && would > 0; ok = sFsoReset && fixd > 0; detail = "reset while the loop sound played " + sFsoReset + (sFsoReset ? "" : " (the step never saw the sound: " + sFsoA.FullName + " does " + (sFsoA.CurrentInteraction != null ? sFsoA.CurrentInteraction.GetType().Name : "nothing") + ")"); break;
                case 2: broken = sFsoB.SkillManager.GetElement(SkillNames.PottyTrain).SkillGainRate > 0f; ok = !broken; detail = "skill still gains after the lesson " + broken; break;
                case 3:
                    if (sFsoEnd != "") throw new McpException("mirrormakeover_force: setup: " + (sFsoEnd ?? "the makeover is not over yet") + " (" + sFsoA.FullName + " does " + (sFsoA.CurrentInteraction != null ? sFsoA.CurrentInteraction.GetType().Name : "nothing") + ")");
                    ok = sFsoJump > 25f; broken = !ok;  // the shipped tuning pays 50 in one go
                    detail = "makeover paid its Social gain " + ok + " (largest step " + sFsoJump.ToString("0.0") + " while it ran, Social " + sFsoSocial.ToString("0") + " before, " + sFsoAfter.ToString("0") + " at its end)";
                    break;
                case 4: broken = sFsoText; ok = !sFsoText; detail = "gossip text for the player from an NPC's mirror " + sFsoText; break;
                case 5: broken = would > 0; ok = fixd > 0; detail = "fortune written, notice shown " + ok; break;
                case 6: ok = ((FortuneCookieMaker)sFsoObj2).GetNumUserCreatedFortunesOfType(FortuneCookieMaker.FortuneType.Good) == 1; broken = !ok; detail = "written fortune after export and import " + ok; break;
                case 7: broken = ((IUserControlledLight)sFsoObj).IsLightOn(); ok = !broken; detail = "lamp still lit " + broken; break;
                default: broken = sFsoNameless > 0; ok = sFsoNameless == 0; detail = "caravan rolls without a name " + sFsoNameless; break;
            }
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FsoSetup(int part, string sw)
        {
            switch (part)
            {
                case 0: sFsoObj = FsoFind<WhackASupernatural>(sw); break;
                case 1: sFsoObj = FsoFind<MechanicalBull>(sw); sFsoA.InteractionQueue.CancelAllInteractions(); FsoBring(sw, sFsoA, sFsoObj); break;
                case 2:
                    if (sFsoB.SkillManager.HasElement(SkillNames.PottyTrain)) throw new McpException("pottygainstop_force: the adult has the potty skill already");
                    sFsoB.SkillManager.AddElement(SkillNames.PottyTrain); sFsoSkill = true;
                    break;
                case 3: sFsoObj = FsoFind<MagicMirror>(sw); FsoStand(sFsoA); break;  // op ready brings him to the mirror once he stands
                case 4: break;
                case 5:
                case 6:
                    sFsoObj = FsoMaker(sw); sFsoObj2 = FsoMaker(sw);
                    break;
                case 7:
                    foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                        if (o.GetType() == kFsoLamp && o.InWorld) { sFsoObj = o; break; }
                    if (sFsoObj == null) throw new McpException("moodlampownerless_force: no mood lamp in the world (the repro's buy_object step buys one)");
                    SimDescription away = null;
                    foreach (Household h in Household.sHouseholdList)
                        foreach (SimDescription d in h.SimDescriptions) if (d != null && d.CreatedSim == null) { away = d; break; }
                    if (away == null) throw new McpException("moodlampownerless_force: every Sim is in the world");
                    ((IUserControlledLight)sFsoObj).SwitchLight(true, true);
                    FsoField(kFsoLamp, "mSimId").SetValue(sFsoObj, away.SimDescriptionId);
                    break;
                default: sFsoObj = FsoFind<GypsyCaravan>(sw); sFsoGifts = new List<IGameObject>(); break;
            }
        }

        static void FsoTrigger(int part)
        {
            InteractionPriority user = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            switch (part)
            {
                case 0:
                    WhackASupernatural w = (WhackASupernatural)sFsoObj;
                    FsoGameFn start = (FsoGameFn)Delegate.CreateDelegate(typeof(FsoGameFn), w, typeof(WhackASupernatural).GetMethod("PreGameCommon", kFsoAll));  // bind-ok: EA's concrete method
                    start(sFsoA, w, WhackASupernatural.HeadTypes.eHeadTypeGnome);
                    w.SetObjectToReset();
                    break;
                case 1:
                    InteractionDefinition any = (InteractionDefinition)typeof(MechanicalBull).GetNestedType("RideBull", kFsoAll).GetField("Singleton", kFsoAll).GetValue(null), ride = null;
                    List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
                    any.AddInteractions(new InteractionObjectPair(any, sFsoObj), sFsoA, menu);
                    foreach (InteractionObjectPair p in menu) ride = p.InteractionDefinition;
                    if (ride == null) throw new McpException("loopsoundreset_force: EA's menu has no ride");
                    FsoPush("loopsoundreset", sFsoA, ride.CreateInstance(sFsoObj, sFsoA, user, false, true));
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FsoResetOnBull));
                    break;
                case 2:
                    Type pt = typeof(PottyChair).GetNestedType("PottyTrain", kFsoAll);
                    InteractionInstance lesson = (InteractionInstance)Activator.CreateInstance(pt, true);
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair((InteractionDefinition)pt.GetField("Singleton", kFsoAll).GetValue(null), sFsoB), sFsoA, user, false, true);
                    lesson.Init(ref ip);
                    FsoField(pt, "mRemoveSkillCallback").SetValue(lesson, true);  // as after the start of a lesson
                    sFsoB.SkillManager.GetElement(SkillNames.PottyTrain).StartSkillGain(0.01f);
                    lesson.Cleanup();
                    break;
                case 3:
                    sFsoLast = sFsoA.SimDescription.SimDescriptionId;
                    sFsoWas = sFsoA.Motives.GetValue(CommodityKind.Social); sFsoMotive = true;
                    sFsoA.Motives.SetValue(CommodityKind.Social, -20f); sFsoSocial = sFsoA.Motives.GetValue(CommodityKind.Social);
                    InteractionDefinition mk = (InteractionDefinition)typeof(MagicMirror).GetNestedType("MagicalMakeover", kFsoAll).GetField("Singleton", kFsoAll).GetValue(null);
                    FsoPush("mirrormakeover", sFsoA, mk.CreateInstance(sFsoObj, sFsoA, user, false, true));
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(FsoWatchMakeover));
                    break;
                case 4: sFsoText = Gossip.GetGossipAbout(sFsoA, sFsoA, sFsoB) != null; break;
                case 5: ((FortuneCookieMaker)sFsoObj).AddUserCreatedFortune(FortuneCookieMaker.FortuneType.Good, "test fortune"); break;
                case 6:
                    ((FortuneCookieMaker)sFsoObj).AddUserCreatedFortune(FortuneCookieMaker.FortuneType.Good, "test fortune");
                    MemoryStream m = new MemoryStream();
                    PropertyStreamWriter pw = new PropertyStreamWriter();
                    pw.Open(new BinaryWriter(m));
                    try { ((FortuneCookieMaker)sFsoObj).ExportContent(null, null, pw); }
                    finally { pw.Close(); }
                    PropertyStreamReader pr = new PropertyStreamReader();
                    pr.Open(new BinaryReader(new MemoryStream(m.ToArray())));
                    try { ((FortuneCookieMaker)sFsoObj2).ImportContent(null, null, pr); }
                    finally { pr.Close(); }
                    break;
                case 7:
                    ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sFsoObj, kFsoLamp.GetMethod("LightsOutCallback", kFsoAll)))();  // bind-ok: EA's concrete private method
                    break;
                default:
                    FsoGiftFn give = (FsoGiftFn)Delegate.CreateDelegate(typeof(FsoGiftFn), sFsoObj, typeof(GypsyCaravan).GetMethod("GetRandomItem", kFsoAll));  // bind-ok: EA's concrete private method
                    Dictionary<IGameObject, bool> had = new Dictionary<IGameObject, bool>();
                    foreach (IGameObject o in sFsoA.Inventory.FindAll<IGameObject>(false)) had[o] = true;
                    for (int i = 0; i < 40; i++)
                        try { if (give(sFsoA) == "") sFsoNameless++; }
                        catch (ArgumentOutOfRangeException) { }  // EA's fish pick can run past its table (gypsyfishpick, docs/926)
                        catch (IndexOutOfRangeException) { }
                    foreach (IGameObject o in sFsoA.Inventory.FindAll<IGameObject>(false)) if (!had.ContainsKey(o)) sFsoGifts.Add(o);
                    break;
            }
        }

        // Looks at Social every tick while the makeover runs (at most about 100 real seconds to begin). EA pays it at the end in one step,
        // before the Sim leaves the mirror, so nothing he does afterwards counts.
        static void FsoWatchMakeover()
        {
            Type mk = typeof(MagicMirror).GetNestedType("MagicalMakeover", kFsoAll);
            float last = 0f;
            bool seen = false;
            for (int i = 0; i < 6000; i++)
            {
                Simulator.Sleep(0u);
                if (sFsoA == null || sFsoA.HasBeenDestroyed || !sFsoMotive) return;
                InteractionInstance now = sFsoA.CurrentInteraction;
                bool on = now != null && now.GetType() == mk;
                if (!on && !seen) { if (i > 3000) break; continue; }
                float v = sFsoA.Motives.GetValue(CommodityKind.Social);
                if (seen && v - last > sFsoJump) sFsoJump = v - last;
                last = v; sFsoAfter = v; seen = true;
                if (on) continue;
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                int ws = kFsoFirst + 9;
                sFsoEnd = c[ws] + c[ws + 1] + c[ws + 2] > sFsoBase1671[ws] + sFsoBase1671[ws + 1] + sFsoBase1671[ws + 2] ? "" : "the makeover ended before an outfit was put on";
                return;
            }
            sFsoEnd = seen ? "the makeover did not end" : "the makeover did not start";
        }

        // Resets the rider once EA's loop sound plays (at most about 100 real seconds).
        static void FsoResetOnBull()
        {
            FieldInfo h = FsoField(typeof(MechanicalBull).GetNestedType("RideBull", kFsoAll), "mAudioHandle");
            for (int i = 0; i < 3000; i++)
            {
                Simulator.Sleep(0u);
                if (sFsoA == null || sFsoA.HasBeenDestroyed) return;
                InteractionInstance now = sFsoA.CurrentInteraction;
                if (now == null || now.Target != sFsoObj || now.GetType() != h.DeclaringType || (uint)h.GetValue(now) == 0u) continue;
                sFsoReset = true;
                sFsoA.SetObjectToReset();
                return;
            }
        }

        static void FsoUndo()
        {
            if (sFsoB != null && !sFsoB.HasBeenDestroyed && sFsoSkill) sFsoB.SkillManager.RemoveElement(SkillNames.PottyTrain);
            if (sFsoGifts != null) foreach (IGameObject o in sFsoGifts) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            WhackASupernatural w = sFsoObj as WhackASupernatural;
            if (w != null && w.mWatchBroadcaster != null) { w.mWatchBroadcaster.Dispose(); w.mWatchBroadcaster = null; }
            if (sFsoObj != null && !sFsoObj.HasBeenDestroyed && sFsoObj.GetType() == kFsoLamp) kFsoLamp.GetMethod("InitializeLamp", kFsoAll).Invoke(sFsoObj, null);  // not hooked
            if (sFsoObj is FortuneCookieMaker) sFsoObj.Destroy();
            if (sFsoObj2 is FortuneCookieMaker) sFsoObj2.Destroy();
            if (sFsoMotive && sFsoA != null && !sFsoA.HasBeenDestroyed) sFsoA.Motives.SetValue(CommodityKind.Social, sFsoWas);
            sFsoMotive = false; sFsoJump = 0f; sFsoAfter = 0f; sFsoWas = 0f; sFsoEnd = null;
            sFsoA = null; sFsoB = null; sFsoObj = null; sFsoObj2 = null; sFsoGifts = null; sFsoBase1671 = null;
            sFsoUp = null; sFsoSkill = false; sFsoReady = false; sFsoReset = false; sFsoText = false; sFsoNameless = 0; sFsoSocial = 0f;
        }
    }
}
