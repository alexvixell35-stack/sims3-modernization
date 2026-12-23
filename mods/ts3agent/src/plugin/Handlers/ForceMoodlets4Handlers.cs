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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12251 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    public static partial class Handlers
    {
        static void RegisterForceMoodlets4()
        {
            Dispatcher.Register("fleawash_force", delegate (Args a) { return FmfqRun(a, 0); });
            Dispatcher.Register("singedtwin_force", delegate (Args a) { return FmfqRun(a, 1); });
            Dispatcher.Register("magnetroof_force", delegate (Args a) { return FmfqRun(a, 2); });
        }

        static readonly string[] kFmfqSwitch = { "fleawash", "singedtwin", "magnetroof" };
        static readonly int[] kFmfqWould = { 115220, 115223, 115226 };
        const BindingFlags kFmfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmfqBase;
        static bool sFmfqSet;
        static Sim sFmfqSim, sFmfqPet;
        static float sFmfqClean;
        static string sFmfqWhat;
        static bool sFmfqBug;
        delegate bool FmfqGrant(Sim s);
        delegate void FmfqVoid();
        delegate void FmfqWash(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate void FmfqForm(StateMachineClient smc, IEvent evt);
        static Delegate FmfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFmfqAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FmfqAct(Type t, Sim s)
        {
            InteractionInstance i = (InteractionInstance)Activator.CreateInstance(t, true);
            t.GetField("Actor", kFmfqAll).SetValue(i, s);
            i.InstanceActor = s;  // EA sets both, and the fixes read this one
            return i;
        }

        // An adult townsperson on a lot in ordinary clothes, without a moodlet that this test gives or that forbids a change of clothes.
        static Sim FmfqPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy
                    && !s.SimDescription.IsImaginaryFriend && !s.SimDescription.IsBonehilda && s.OccultManager.CurrentOccultTypes == Sims3.UI.Hud.OccultTypes.None && s.Service == null && s.Household != null && s.LotCurrent != null && s.CurrentOutfitCategory == OutfitCategories.Everyday
                    && !s.SimDescription.HasSpecialOutfit("UniversitySwag") && !s.DoesSimHaveTransformationBuff() && !s.OccultManager.DisallowClothesChange() && !s.BuffManager.DisallowClothesChange(OutfitCategories.Singed)
                    && !s.HasExitReason(ExitReason.Default) && !s.BuffManager.HasAnyElement(BuffNames.GotFleasHuman, BuffNames.Singed, BuffNames.SingedElectricity)) return s;
            throw new McpException("no adult townsperson in everyday clothes on a lot");
        }

        static void FmfqGive(Sim s, BuffNames b)
        {
            s.BuffManager.AddElement(b, Origin.None);
            if (!s.BuffManager.HasElement(b)) throw new McpException("setup: the Sim did not take " + b);
        }

        static bool FmfqSonic(SonicShower o, Sim s, BuffNames fleas, bool stopped)
        {
            FmfqGive(s, fleas);
            if (stopped) s.AddExitReason(ExitReason.UserCanceled);
            try { ((FmfqGrant)FmfqFn(typeof(FmfqGrant), o, typeof(SonicShower), "GrantCleansingBuffs"))(s); }
            finally { if (stopped) s.RemoveExitReason(ExitReason.UserCanceled); }
            bool there = s.BuffManager.HasElement(fleas);
            s.BuffManager.RemoveElement(fleas);
            return there;
        }

        // EA's last step of the mirror's makeover, without a new outfit.
        static bool FmfqMirror(Sim s, BuffNames b)
        {
            FmfqGive(s, b);
            Type t = typeof(MagicMirror).GetNestedType("MagicalMakeover", kFmfqAll);
            ((FmfqVoid)FmfqFn(typeof(FmfqVoid), FmfqAct(t, s), t, "ChangeOutfitCB"))();
            return FmfqLeft(s, b);
        }

        static bool FmfqLeft(Sim s, BuffNames b)
        {
            bool there = s.BuffManager.HasElement(b);
            s.BuffManager.RemoveElement(b);
            if (s.CurrentOutfitCategory != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            return there;
        }

        // The werewolf change on a Sim who is none: EA's step ends in a missing occult after the part that is tested.
        static bool FmfqWolf(Sim s, bool sleepwear, out OutfitCategories after)
        {
            FmfqGive(s, BuffNames.SingedElectricity);
            if (s.CurrentOutfitCategory != OutfitCategories.Singed) throw new McpException("setup: the Sim does not wear the singed outfit");
            if (sleepwear) s.SwitchToOutfitWithoutSpin(OutfitCategories.Sleepwear, 0);
            if (sleepwear && s.CurrentOutfitCategory != OutfitCategories.Sleepwear) throw new McpException("setup: the Sim did not change to sleepwear");
            Type t = typeof(OccultWerewolf.TransformationBase);
            try { ((FmfqForm)FmfqFn(typeof(FmfqForm), FmfqAct(typeof(OccultWerewolf.TransformationToWerewolf), s), t, "ApplyWerewolfFormEffects"))(null, null); }
            catch (NullReferenceException) { }
            after = s.CurrentOutfitCategory;
            return FmfqLeft(s, BuffNames.SingedElectricity);
        }

        static string FmfqKit(Sim s)
        {
            FmfqGive(s, BuffNames.SingedElectricity);
            Type t = typeof(UniversityWelcomeKit).GetNestedType("GetUniversitySwag", kFmfqAll);
            InteractionInstance i = FmfqAct(t, s);
            ((FmfqVoid)FmfqFn(typeof(FmfqVoid), i, t, "GenerateMakeoverUniform"))();
            FieldInfo f = t.GetField("mSwitchOutfitHelper", kFmfqAll);
            Sim.SwitchOutfitHelper h = (Sim.SwitchOutfitHelper)f.GetValue(i);
            if (h != null) { h.Abort(); f.SetValue(i, null); }
            s.SimDescription.RemoveSpecialOutfit("UniversitySwag");
            bool there = FmfqLeft(s, BuffNames.SingedElectricity);
            if (h == null) return "none here";
            sFmfqBug |= there;
            return there.ToString();
        }

        static bool FmfqBolt(Sim s)
        {
            return BuffLightningMagnet.Lightning.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, false).Test();
        }


        static object FmfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmfqUndo(); sFmfqSet = true; FmfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmfqSet; FmfqUndo(); return r; }
            if (!sFmfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115228) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmfqBase = (int[])c.Clone(); FmfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmfqWould[part];
            int would = c[ws] - sFmfqBase[ws], fixd = c[ws + 1] - sFmfqBase[ws + 1], err = c[ws + 2] - sFmfqBase[ws + 2];
            bool bug;
            string detail = FmfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmfqSetup(int part, Dictionary<string, object> r)
        {
            sFmfqWhat = null; sFmfqBug = false;
            r["setup"] = kFmfqSwitch[part];
        }

        static void FmfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmfqSwitch[part];
            switch (sw)
            {
                case "fleawash":
                {
                    Sim s = FmfqPick();
                    sFmfqSim = s;
                    SonicShower o = new SonicShower();
                    bool stopped = FmfqSonic(o, s, BuffNames.GotFleasHuman, true);
                    if (!stopped) throw new McpException("control: a sonic shower that was stopped took the fleas away");
                    bool full = FmfqSonic(o, s, BuffNames.GotFleasHuman, false);
                    FmfqGive(s, BuffNames.GotFleasHuman);
                    sFmfqClean = s.Motives.GetValue(CommodityKind.Hygiene);
                    s.Motives.SetMax(CommodityKind.Hygiene);
                    Type t = typeof(RoutineMachine).GetNestedType("TeleportBase", kFmfqAll);
                    // Without a machine EA's step ends where it reads the machine's upgrade, after the part that is tested.
                    bool machine = true;
                    try { ((FmfqWash)FmfqFn(typeof(FmfqWash), FmfqAct(typeof(RoutineMachine).GetNestedType("TeleportToShop", kFmfqAll), s), t, "SatisfyHygieneDelegate"))(null, new InteractionInstance.LoopData()); }
                    catch (NullReferenceException) { }
                    machine = s.BuffManager.HasElement(BuffNames.GotFleasHuman);
                    s.RemoveExitReason(ExitReason.StageComplete);
                    string pet = "none here";
                    foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (p != null && !p.HasBeenDestroyed && p.InWorld && (p.IsADogSpecies || p.IsCat) && p.SimDescription.AdultOrAbove && !p.IsSelectable && !p.HasExitReason(ExitReason.Default) && !p.BuffManager.HasAnyElement(BuffNames.GotFleasPet, BuffNames.UnnaturallyClean))
                        {
                            sFmfqPet = p;
                            bool kept = FmfqSonic(o, p, BuffNames.GotFleasPet, false);
                            if (!kept) throw new McpException("control: the sonic shower took a pet's own fleas away");
                            pet = "True";
                            break;
                        }
                    sFmfqBug = full || machine;
                    sFmfqWhat = "fleas still there: after a stopped sonic shower " + stopped + ", after a full one " + full + ", after the Routine Machine " + machine + "; a pet's own fleas stay " + pet;
                    break;
                }
                case "singedtwin":
                {
                    Sim s = FmfqPick();
                    sFmfqSim = s;
                    bool fire = FmfqMirror(s, BuffNames.Singed);
                    if (fire) throw new McpException("control: the magic mirror left the Singed from fire");
                    bool mirror = FmfqMirror(s, BuffNames.SingedElectricity);
                    sFmfqBug = mirror;
                    string kit = FmfqKit(s);
                    OutfitCategories after, sleep;
                    bool wolf = FmfqWolf(s, false, out after);
                    bool wolf2 = FmfqWolf(s, true, out sleep);
                    if (sleep != OutfitCategories.Sleepwear) throw new McpException("control: a Sim in sleepwear was changed to " + sleep);
                    sFmfqBug |= wolf || wolf2 || after == OutfitCategories.Singed;
                    sFmfqWhat = "electric Singed still there: after the magic mirror " + mirror + ", the university kit " + kit + ", the werewolf change " + wolf + " (outfit then " + after + "); in sleepwear the werewolf change leaves " + sleep + "; the fire one after the mirror " + fire;
                    break;
                }
                case "magnetroof":
                {
                    Sim room = null, hole = null, outside = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.SimDescription.ToddlerOrBelow) continue;
                        if (s.RabbitHoleCurrent != null) { if (hole == null || hole.RoomId != 0) hole = s; }
                        else if (s.RoomId != 0) room = room ?? s;
                        else outside = outside ?? s;
                    }
                    if (room == null) throw new McpException("no Sim in a room");
                    if (outside == null) throw new McpException("no Sim outside");
                    if (!FmfqBolt(outside)) throw new McpException("control: the bolt may not strike a Sim outside");
                    bool inRoom = FmfqBolt(room), inHole = hole != null && FmfqBolt(hole);
                    sFmfqBug = inRoom || inHole;
                    sFmfqWhat = "the bolt may strike: a Sim in a room " + inRoom + ", in a rabbit hole " + (hole == null ? "none here" : inHole + " (his room number " + hole.RoomId + ")") + ", outside True";
                    break;
                }
            }
        }

        static string FmfqRead(int part, out bool bug)
        {
            if (sFmfqWhat == null) throw new McpException("the trigger did not end");
            bug = sFmfqBug;
            return sFmfqWhat;
        }

        static void FmfqUndo()
        {
            if (sFmfqSim != null && !sFmfqSim.HasBeenDestroyed)
            {
                foreach (BuffNames b in new BuffNames[] { BuffNames.GotFleasHuman, BuffNames.Singed, BuffNames.SingedElectricity }) sFmfqSim.BuffManager.RemoveElement(b);
                if (sFmfqClean != 0f) sFmfqSim.Motives.SetValue(CommodityKind.Hygiene, sFmfqClean);
                if (sFmfqSim.CurrentOutfitCategory == OutfitCategories.Singed || sFmfqSim.CurrentOutfitCategory == OutfitCategories.Sleepwear) sFmfqSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            }
            if (sFmfqPet != null && !sFmfqPet.HasBeenDestroyed) sFmfqPet.BuffManager.RemoveElement(BuffNames.GotFleasPet);
            sFmfqSim = null; sFmfqPet = null; sFmfqClean = 0f;
            sFmfqSet = false; sFmfqBase = null;
        }
    }
}
