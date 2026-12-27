using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.Shells;
using Sims3.Gameplay.Socializing;
using Sims3.UI.Hud;
using Sims3.UI.Controller;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7601 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   sarcwoohoobaby_force:     a couple tries for a baby in a sarcophagus and the partner is called off on the way; BROKEN = EA rolls for a pregnancy.
    //   cursedvisibletrait_force: a witch with the curse wakes up in the cursed sarcophagus, up to 40 times; BROKEN = a hidden trait goes.
    //   pleadsound_force:         a plead that ends while its loop plays; BROKEN = the sound of the Sim is not stopped.
    //   cursestagetime_force:     a cursed Sim who has pleaded, and the alarm of the next stage; BROKEN = the stage comes too early.
    //   mummylosesaway_force:     a tomb mummy outside the room of its sarcophagus loses a fight; BROKEN = script error, the mummy goes on.
    // undo removes the objects, the mummy, the moodlet and the witch; traits are put back. The save is not kept.
    public static partial class Handlers
    {
        static void RegisterForceMummy()
        {
            Dispatcher.Register("sarcwoohoobaby_force", delegate (Args a) { return WmuRun(a, 0); });
            Dispatcher.Register("cursedvisibletrait_force", delegate (Args a) { return WmuRun(a, 1); });
            Dispatcher.Register("pleadsound_force", delegate (Args a) { return WmuRun(a, 2); });
            Dispatcher.Register("cursestagetime_force", delegate (Args a) { return WmuRun(a, 3); });
            Dispatcher.Register("mummylosesaway_force", delegate (Args a) { return WmuRun(a, 4); });
        }

        static readonly string[] kWmuSwitch = { "sarcwoohoobaby", "cursedvisibletrait", "pleadsound", "cursestagetime", "mummylosesaway" };
        static readonly int[] kWmuWould = { 65020, 65023, 65026, 65029, 65032 };
        const BindingFlags kWmuAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWmuBase;
        static bool sWmuSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WmuPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T WmuObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWmuMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWmuMade = new List<GameObject>();
        delegate void WmuVoidFn();
        static object WmuGet(object o, Type t, string f) { return t.GetField(f, kWmuAll).GetValue(o); }
        static void WmuSet(object o, Type t, string f, object v) { t.GetField(f, kWmuAll).SetValue(o, v); }
        static Delegate WmuFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWmuAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WmuMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWmuAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWmuSim, sWmuB;
        static Sarcophagus sWmuSarc;
        static InteractionInstance sWmuInst;
        static bool sWmuBug, sWmuWitch;
        static uint sWmuLoop;
        static string sWmuWhat, sWmuTrace;
        static readonly List<TraitNames> sWmuTaken = new List<TraitNames>();
        static readonly List<bool> sWmuTakenVisible = new List<bool>();

        static bool WmuQueued(Sim s, InteractionInstance i)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q == i) return true;
            return false;
        }

        static void WmuPlace(GameObject g, Sim s)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) throw new McpException("no room for the test object");
            g.SetPosition(pos);
            g.SetForward(fwd);
            g.AddToWorld();
        }

        static Sarcophagus WmuNewSarc(Sim s)
        {
            Sarcophagus c = GlobalFunctions.CreateObjectOutOfWorld("SarcophagusCairo", ProductVersion.EP1) as Sarcophagus ?? GlobalFunctions.CreateObjectOutOfWorld("sarcophagusPlain", ProductVersion.EP1) as Sarcophagus;
            if (c == null) throw new McpException("no sarcophagus (World Adventures is not installed)");
            sWmuMade.Add(c);
            WmuPlace(c, s);
            return c;
        }

        // two unrelated adults of either sex; the second one is brought to the first
        static void WmuCouple()
        {
            List<Sim> no = new List<Sim>();
            for (int i = 0; i < 80; i++)
            {
                Sim s = WmuPick(no.ToArray());
                foreach (Sim t in no)
                {
                    if (t.IsFemale == s.IsFemale || t.IsBloodRelated(s)) continue;
                    Relationship rel = Relationship.Get(t, s, true);
                    rel.LTR.ForceChangeState(LongTermRelationshipTypes.Partner);  // sets the liking to a value of its own
                    rel.LTR.UpdateLiking(200f);
                    GreyedOutTooltipCallback tip = null;
                    if (rel.LTR.Liking < 100f || !Pregnancy.CanTryForBaby(t, s, ref tip)) continue;  // EA's test for the order
                    sWmuSim = t; sWmuB = s;
                    if (s.LotCurrent != t.LotCurrent) SetupSimsAt(new List<Sim> { s }, t.LotCurrent, t.Position, true, false, false, false);
                    return;
                }
                no.Add(s);
            }
            throw new McpException("no couple");
        }

        static object WmuRun(Args a, int part)
        {
            RequireLive();
            string sw = kWmuSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WmuUndo(); sWmuSet = true; WmuSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWmuSet; WmuUndo(); return r; }
            if (!sWmuSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 65034) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWmuBase = (int[])c.Clone(); WmuTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWmuBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWmuWould[part];
            int would = c[ws] - sWmuBase[ws], fixd = c[ws + 1] - sWmuBase[ws + 1], err = c[ws + 2] - sWmuBase[ws + 2];
            bool bug;
            string detail = WmuRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WmuSetup(int part, Dictionary<string, object> r)
        {
            string sw = kWmuSwitch[part];
            if (sw == "sarcwoohoobaby")
                WmuCouple();
            else sWmuSim = WmuPick();
            Sim s = sWmuSim;
            r["sim"] = s.FullName;
            if (sw == "sarcwoohoobaby" || sw == "mummylosesaway") sWmuSarc = WmuNewSarc(s);
            if (sw == "cursedvisibletrait")
            {
                List<Sim> no = new List<Sim>();
                while (s.HasTrait(TraitNames.Evil) || s.HasTrait(TraitNames.Good) || s.OccultManager.HasAnyOccultType()) { no.Add(s); sWmuSim = s = WmuPick(no.ToArray()); }
                sWmuWitch = s.OccultManager.AddOccultType(OccultTypes.Witch, false, false, false);
                if (!s.SimDescription.IsWitch) throw new McpException("cursedvisibletrait_force: the NPC did not become a witch (Supernatural is not installed)");
            }
            if (sw == "cursedvisibletrait" || sw == "cursestagetime")
            {
                s.BuffManager.AddElement(BuffNames.MummysCurse, Origin.FromMummyEncounter);
                if (!s.BuffManager.HasElement(BuffNames.MummysCurse)) throw new McpException(sw + "_force: the NPC did not get the curse");
            }
        }

        static void WmuTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWmuSim;
            switch (kWmuSwitch[part])
            {
                case "sarcwoohoobaby":
                {
                    InteractionInstance i = WmuMake(typeof(Sarcophagus).GetNestedType("TryForBaby", kWmuAll), sWmuSarc, s);
                    i.SelectedObjects = new List<object>(new object[] { sWmuB });
                    // the cancel in setup leaves an exit reason, and that would end the new order at its first step
                    if (s.InteractionQueue.Count == 0) s.ClearExitReasons();
                    if (sWmuB.InteractionQueue.Count == 0) sWmuB.ClearExitReasons();
                    sWmuTrace = "not started";
                    if (!s.InteractionQueue.Add(i)) throw new McpException("sarcwoohoobaby_force: the queue refused Try for Baby; same lot " + (s.LotCurrent == sWmuB.LotCurrent) + ", possible partners " + Sarcophagus.GetPotentialMates(s).Count);
                    sWmuInst = i;
                    Sim b = sWmuB;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        // the partner is called off as soon as the linked WooHoo is in his queue
                        for (int n = 0; n < 6000 && sWmuInst == i; n++)
                        {
                            foreach (InteractionInstance q in new List<InteractionInstance>(b.InteractionQueue.InteractionList))
                                if (q.LinkedInteractionInstance == i) { b.InteractionQueue.CancelAllInteractions(); sWmuTrace = "partner called off after " + n + " ticks"; return; }
                            if (s.HasBeenDestroyed || !WmuQueued(s, i)) { sWmuTrace = "the order ended after " + n + " ticks, before the partner was called; exit " + s.ExitReason + ", " + (int)(s.Position - sWmuSarc.Position).Length() + " m from the sarcophagus"; return; }
                            sWmuTrace = "tick " + n + ", running " + (s.CurrentInteraction == i) + ", routing " + s.IsRouting;
                            Simulator.Sleep(0u);
                        }
                    }));
                    break;
                }
                case "cursedvisibletrait":
                {
                    SarcophagusOfTheKingsCursed c = WmuObj<SarcophagusOfTheKingsCursed>("SarcophagusOfTheKingsCursed", "sarcophagusKingsCursed");
                    int n = 0;
                    for (; n < 40 && !sWmuBug; n++)
                    {
                        List<Trait> before = new List<Trait>(s.TraitManager.List);
                        c.PostSleepBehavior(s, 0f, false);
                        foreach (Trait t in before)
                            if (!s.TraitManager.HasElement(t.Guid))
                            {
                                sWmuTaken.Add(t.Guid); sWmuTakenVisible.Add(t.IsVisible);
                                if (!t.IsVisible) sWmuBug = true;
                            }
                        s.TraitManager.RemoveElement(TraitNames.Evil);
                        WmuGiveBack(s);
                    }
                    sWmuWhat = "cursed sleeper lost a hidden trait " + sWmuBug + " (" + n + " nights)";
                    break;
                }
                case "pleadsound":
                {
                    Type plead = typeof(Sphinx).GetNestedType("Plead", kWmuAll);
                    InteractionInstance i = WmuMake(plead, new Sphinx(), s);  // a Sphinx outside the world: only Cleanup is looked at
                    sWmuLoop = Audio.StartObjectSound(s.ObjectId, "meditate_lp", true);
                    if (sWmuLoop == 0) throw new McpException("pleadsound_force: the loop did not start");
                    WmuSet(i, plead, "mSoundId", sWmuLoop);
                    i.Cleanup();
                    sWmuBug = (uint)WmuGet(i, plead, "mSoundId") != 0;
                    sWmuWhat = "meditation sound of the Sim left on after the plead " + sWmuBug;
                    break;
                }
                case "cursestagetime":
                {
                    BuffMummysCurse.BuffInstanceMummysCurse b = (BuffMummysCurse.BuffInstanceMummysCurse)s.BuffManager.GetElement(BuffNames.MummysCurse);
                    int was = b.CurseStage;
                    AlarmManager.Global.RemoveAlarm(b.MummysCurseAlarm);
                    b.mTimeoutCount = BuffMummysCurse.kMummysCurseMinutesRemainingStage1FX + 240f;  // the alarm is due and one plead has added four hours
                    b.MummyCurseCallback();
                    sWmuBug = b.CurseStage != was;
                    sWmuWhat = "curse stage with four hours left before it is due: " + b.CurseStage;
                    break;
                }
                case "mummylosesaway":
                {
                    ((WmuVoidFn)WmuFn(typeof(WmuVoidFn), sWmuSarc, typeof(Sarcophagus), "TombMummyCreate"))();
                    Sim m = (Sim)WmuGet(sWmuSarc, typeof(Sarcophagus), "mTombMummy");
                    if (m == null) throw new McpException("mummylosesaway_force: no mummy");
                    m.InteractionQueue.CancelAllInteractions();
                    m.SetHiddenFlags(HiddenFlags.Nothing);
                    foreach (GameObject g in s.LotCurrent.GetObjects<GameObject>())
                        if (g.InWorld && g.RoomId != sWmuSarc.RoomId)
                        {
                            m.SetPosition(g.Position);  // the engine tells the room only after the tick
                            typeof(GameObject).GetField("mRoomId", kWmuAll).SetValue(m, g.RoomId);
                            typeof(GameObject).GetField("mLotCurrent", kWmuAll).SetValue(m, g.LotCurrent);
                            break;
                        }
                    if (m.LotCurrent != sWmuSarc.LotCurrent || m.RoomId == sWmuSarc.RoomId) throw new McpException("mummylosesaway_force: no second room on this lot");
                    SocialInteractionA i = (SocialInteractionA)new SocialInteractionA.Definition("Fight!", null, null, false).CreateInstance(s, m, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.ActorWinsFight = false;
                    try { SocialCallback.AfterTombMummyAttack(m, s, "Tomb Mummy Attack", null, i); }
                    catch (NullReferenceException) { sWmuBug = true; }
                    sWmuWhat = "a mummy that loses outside its room ends in a script error " + sWmuBug;
                    break;
                }
            }
        }

        static string WmuRead(int part, out bool bug)
        {
            if (kWmuSwitch[part] == "sarcwoohoobaby")
            {
                if (WmuQueued(sWmuSim, sWmuInst)) throw new McpException("sarcwoohoobaby_force: the Sim is still at it");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sWmuBug = c[kWmuWould[part]] > sWmuBase[kWmuWould[part]];
                sWmuWhat = "Try for Baby without the partner goes on to the pregnancy roll " + sWmuBug + " (" + sWmuTrace + ")";
            }
            bug = sWmuBug;
            return sWmuWhat;
        }

        static void WmuUndo()
        {
            sWmuInst = null;
            if (sWmuSarc != null && !sWmuSarc.HasBeenDestroyed && WmuGet(sWmuSarc, typeof(Sarcophagus), "mTombMummy") != null) ((WmuVoidFn)WmuFn(typeof(WmuVoidFn), sWmuSarc, typeof(Sarcophagus), "TombMummyDestroy"))();
            if (sWmuSim != null && !sWmuSim.HasBeenDestroyed)
            {
                if (sWmuLoop != 0) Audio.StopObjectSound(sWmuSim.ObjectId, sWmuLoop);
                sWmuSim.InteractionQueue.CancelAllInteractions();
                sWmuSim.BuffManager.RemoveElement(BuffNames.MummysCurse);
                WmuGiveBack(sWmuSim);
                if (sWmuWitch) sWmuSim.OccultManager.RemoveOccultType(OccultTypes.Witch);
            }
            foreach (GameObject g in sWmuMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWmuMade.Clear();
            sWmuSim = null; sWmuB = null; sWmuSarc = null; sWmuBug = false; sWmuWitch = false; sWmuLoop = 0; sWmuWhat = null;
            sWmuSet = false; sWmuBase = null;
        }

        // the traits the sarcophagus took
        static void WmuGiveBack(Sim s)
        {
            for (int i = 0; i < sWmuTaken.Count; i++)
                if (!s.TraitManager.HasElement(sWmuTaken[i])) { if (sWmuTakenVisible[i]) s.TraitManager.AddElement(sWmuTaken[i]); else s.TraitManager.AddHiddenElement(sWmuTaken[i]); }
            sWmuTaken.Clear(); sWmuTakenVisible.Clear();
        }
    }
}
