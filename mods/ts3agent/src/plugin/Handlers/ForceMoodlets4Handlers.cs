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
            Dispatcher.Register("fleawash_force", delegate (Args a) { return FmfRun(a, 0); });
            Dispatcher.Register("singedtwin_force", delegate (Args a) { return FmfRun(a, 1); });
            Dispatcher.Register("magnetroof_force", delegate (Args a) { return FmfRun(a, 2); });
        }

        static readonly string[] kFmfSwitch = { "fleawash", "singedtwin", "magnetroof" };
        static readonly int[] kFmfWould = { 115220, 115223, 115226 };
        const BindingFlags kFmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmfBase;
        static bool sFmfSet;
        static Sim sFmfSim, sFmfPet;
        static float sFmfClean;
        static string sFmfWhat;
        static bool sFmfBug;
        delegate bool FmfGrant(Sim s);
        delegate void FmfVoid();
        delegate void FmfWash(StateMachineClient smc, InteractionInstance.LoopData ld);
        delegate void FmfForm(StateMachineClient smc, IEvent evt);
        static Delegate FmfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFmfAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance FmfAct(Type t, Sim s)
        {
            InteractionInstance i = (InteractionInstance)Activator.CreateInstance(t, true);
            t.GetField("Actor", kFmfAll).SetValue(i, s);
            return i;
        }

        // An adult townsperson on a lot in ordinary clothes, without a moodlet that this test gives or that forbids a change of clothes.
        static Sim FmfPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy
                    && !s.SimDescription.IsImaginaryFriend && !s.SimDescription.IsBonehilda && s.OccultManager.CurrentOccultTypes == Sims3.UI.Hud.OccultTypes.None && s.Service == null && s.Household != null && s.LotCurrent != null && s.CurrentOutfitCategory == OutfitCategories.Everyday
                    && !s.SimDescription.HasSpecialOutfit("UniversitySwag") && !s.DoesSimHaveTransformationBuff() && !s.OccultManager.DisallowClothesChange() && !s.BuffManager.DisallowClothesChange(OutfitCategories.Singed)
                    && !s.HasExitReason(ExitReason.Default) && !s.BuffManager.HasAnyElement(BuffNames.GotFleasHuman, BuffNames.Singed, BuffNames.SingedElectricity)) return s;
            throw new McpException("no adult townsperson in everyday clothes on a lot");
        }

        static void FmfGive(Sim s, BuffNames b)
        {
            s.BuffManager.AddElement(b, Origin.None);
            if (!s.BuffManager.HasElement(b)) throw new McpException("setup: the Sim did not take " + b);
        }

        static bool FmfSonic(SonicShower o, Sim s, BuffNames fleas, bool stopped)
        {
            FmfGive(s, fleas);
            if (stopped) s.AddExitReason(ExitReason.UserCanceled);
            try { ((FmfGrant)FmfFn(typeof(FmfGrant), o, typeof(SonicShower), "GrantCleansingBuffs"))(s); }
            finally { if (stopped) s.RemoveExitReason(ExitReason.UserCanceled); }
            bool there = s.BuffManager.HasElement(fleas);
            s.BuffManager.RemoveElement(fleas);
            return there;
        }

        // EA's last step of the mirror's makeover, without a new outfit.
        static bool FmfMirror(Sim s, BuffNames b)
        {
            FmfGive(s, b);
            Type t = typeof(MagicMirror).GetNestedType("MagicalMakeover", kFmfAll);
            ((FmfVoid)FmfFn(typeof(FmfVoid), FmfAct(t, s), t, "ChangeOutfitCB"))();
            return FmfLeft(s, b);
        }

        static bool FmfLeft(Sim s, BuffNames b)
        {
            bool there = s.BuffManager.HasElement(b);
            s.BuffManager.RemoveElement(b);
            if (s.CurrentOutfitCategory != OutfitCategories.Everyday) s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            return there;
        }

        // The werewolf change on a Sim who is none: EA's step ends in a missing occult after the part that is tested.
        static bool FmfWolf(Sim s, bool sleepwear, out OutfitCategories after)
        {
            FmfGive(s, BuffNames.SingedElectricity);
            if (s.CurrentOutfitCategory != OutfitCategories.Singed) throw new McpException("setup: the Sim does not wear the singed outfit");
            if (sleepwear) s.SwitchToOutfitWithoutSpin(OutfitCategories.Sleepwear, 0);
            if (sleepwear && s.CurrentOutfitCategory != OutfitCategories.Sleepwear) throw new McpException("setup: the Sim did not change to sleepwear");
            Type t = typeof(OccultWerewolf.TransformationBase);
            try { ((FmfForm)FmfFn(typeof(FmfForm), FmfAct(typeof(OccultWerewolf.TransformationToWerewolf), s), t, "ApplyWerewolfFormEffects"))(null, null); }
            catch (NullReferenceException) { }
            after = s.CurrentOutfitCategory;
            return FmfLeft(s, BuffNames.SingedElectricity);
        }

        static string FmfKit(Sim s)
        {
            FmfGive(s, BuffNames.SingedElectricity);
            Type t = typeof(UniversityWelcomeKit).GetNestedType("GetUniversitySwag", kFmfAll);
            InteractionInstance i = FmfAct(t, s);
            ((FmfVoid)FmfFn(typeof(FmfVoid), i, t, "GenerateMakeoverUniform"))();
            FieldInfo f = t.GetField("mSwitchOutfitHelper", kFmfAll);
            Sim.SwitchOutfitHelper h = (Sim.SwitchOutfitHelper)f.GetValue(i);
            if (h != null) { h.Abort(); f.SetValue(i, null); }
            s.SimDescription.RemoveSpecialOutfit("UniversitySwag");
            bool there = FmfLeft(s, BuffNames.SingedElectricity);
            if (h == null) return "none here";
            sFmfBug |= there;
            return there.ToString();
        }

        static bool FmfBolt(Sim s)
        {
            return BuffLightningMagnet.Lightning.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, false).Test();
        }


        static object FmfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmfUndo(); sFmfSet = true; FmfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFmfSet; FmfUndo(); return r; }
            if (!sFmfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115228) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFmfBase = (int[])c.Clone(); FmfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFmfWould[part];
            int would = c[ws] - sFmfBase[ws], fixd = c[ws + 1] - sFmfBase[ws + 1], err = c[ws + 2] - sFmfBase[ws + 2];
            bool bug;
            string detail = FmfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FmfSetup(int part, Dictionary<string, object> r)
        {
            sFmfWhat = null; sFmfBug = false;
            r["setup"] = kFmfSwitch[part];
        }

        static void FmfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFmfSwitch[part];
            switch (sw)
            {
                case "fleawash":
                {
                    Sim s = FmfPick();
                    sFmfSim = s;
                    SonicShower o = new SonicShower();
                    bool stopped = FmfSonic(o, s, BuffNames.GotFleasHuman, true);
                    if (!stopped) throw new McpException("control: a sonic shower that was stopped took the fleas away");
                    bool full = FmfSonic(o, s, BuffNames.GotFleasHuman, false);
                    FmfGive(s, BuffNames.GotFleasHuman);
                    sFmfClean = s.Motives.GetValue(CommodityKind.Hygiene);
                    s.Motives.SetMax(CommodityKind.Hygiene);
                    Type t = typeof(RoutineMachine).GetNestedType("TeleportBase", kFmfAll);
                    // Without a machine EA's step ends where it reads the machine's upgrade, after the part that is tested.
                    bool machine = true;
                    try { ((FmfWash)FmfFn(typeof(FmfWash), FmfAct(typeof(RoutineMachine).GetNestedType("TeleportToShop", kFmfAll), s), t, "SatisfyHygieneDelegate"))(null, new InteractionInstance.LoopData()); }
                    catch (NullReferenceException) { }
                    machine = s.BuffManager.HasElement(BuffNames.GotFleasHuman);
                    s.RemoveExitReason(ExitReason.StageComplete);
                    string pet = "none here";
                    foreach (Sim p in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (p != null && !p.HasBeenDestroyed && p.InWorld && (p.IsADogSpecies || p.IsCat) && p.SimDescription.AdultOrAbove && !p.IsSelectable && !p.HasExitReason(ExitReason.Default) && !p.BuffManager.HasAnyElement(BuffNames.GotFleasPet, BuffNames.UnnaturallyClean))
                        {
                            sFmfPet = p;
                            bool kept = FmfSonic(o, p, BuffNames.GotFleasPet, false);
                            if (!kept) throw new McpException("control: the sonic shower took a pet's own fleas away");
                            pet = "True";
                            break;
                        }
                    sFmfBug = full || machine;
                    sFmfWhat = "fleas still there: after a stopped sonic shower " + stopped + ", after a full one " + full + ", after the Routine Machine " + machine + "; a pet's own fleas stay " + pet;
                    break;
                }
                case "singedtwin":
                {
                    Sim s = FmfPick();
                    sFmfSim = s;
                    bool fire = FmfMirror(s, BuffNames.Singed);
                    if (fire) throw new McpException("control: the magic mirror left the Singed from fire");
                    bool mirror = FmfMirror(s, BuffNames.SingedElectricity);
                    sFmfBug = mirror;
                    string kit = FmfKit(s);
                    OutfitCategories after, sleep;
                    bool wolf = FmfWolf(s, false, out after);
                    bool wolf2 = FmfWolf(s, true, out sleep);
                    if (sleep != OutfitCategories.Sleepwear) throw new McpException("control: a Sim in sleepwear was changed to " + sleep);
                    sFmfBug |= wolf || wolf2 || after == OutfitCategories.Singed;
                    sFmfWhat = "electric Singed still there: after the magic mirror " + mirror + ", the university kit " + kit + ", the werewolf change " + wolf + " (outfit then " + after + "); in sleepwear the werewolf change leaves " + sleep + "; the fire one after the mirror " + fire;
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
                    if (!FmfBolt(outside)) throw new McpException("control: the bolt may not strike a Sim outside");
                    bool inRoom = FmfBolt(room), inHole = hole != null && FmfBolt(hole);
                    sFmfBug = inRoom || inHole;
                    sFmfWhat = "the bolt may strike: a Sim in a room " + inRoom + ", in a rabbit hole " + (hole == null ? "none here" : inHole + " (his room number " + hole.RoomId + ")") + ", outside True";
                    break;
                }
            }
        }

        static string FmfRead(int part, out bool bug)
        {
            if (sFmfWhat == null) throw new McpException("the trigger did not end");
            bug = sFmfBug;
            return sFmfWhat;
        }

        static void FmfUndo()
        {
            if (sFmfSim != null && !sFmfSim.HasBeenDestroyed)
            {
                foreach (BuffNames b in new BuffNames[] { BuffNames.GotFleasHuman, BuffNames.Singed, BuffNames.SingedElectricity }) sFmfSim.BuffManager.RemoveElement(b);
                if (sFmfClean != 0f) sFmfSim.Motives.SetValue(CommodityKind.Hygiene, sFmfClean);
                if (sFmfSim.CurrentOutfitCategory == OutfitCategories.Singed || sFmfSim.CurrentOutfitCategory == OutfitCategories.Sleepwear) sFmfSim.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday, 0);
            }
            if (sFmfPet != null && !sFmfPet.HasBeenDestroyed) sFmfPet.BuffManager.RemoveElement(BuffNames.GotFleasPet);
            sFmfSim = null; sFmfPet = null; sFmfClean = 0f;
            sFmfSet = false; sFmfBase = null;
        }
    }
}
