using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros for docs/12266 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Two NPCs (Mind Control: at the first one's home, theory: at the played home) play the real social, built the way the menu builds it; a task looks at it every tick.
    public static partial class Handlers
    {
        static void RegisterForceLostSocials()
        {
            Dispatcher.Register("mindcontrolfx_force", delegate (Args a) { return FlsoRun(a, 0); });
            Dispatcher.Register("theoryballoon_force", delegate (Args a) { return FlsoRun(a, 1); });
        }

        static readonly string[] kFlsoSwitch = { "mindcontrolfx", "theoryballoon" }, kFlsoKey = { "Mind Control", "Postulate Theory" };
        static readonly int[] kFlsoWould = { 115613, 115616 };
        const BindingFlags kFlsoAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFlsoBase;
        static bool sFlsoSet, sFlsoRan, sFlsoEnded;
        static Sims3.Gameplay.Function sFlsoGenius;  // takes the lent trait back
        static int sFlsoSeen, sFlsoRound;
        static float sFlsoDna, sFlsoChance;
        static Sim sFlsoOne, sFlsoTwo;
        static Lot sFlsoLot;
        static bool sFlsoGreeted;
        static readonly List<KeyValuePair<Sim, Vector3>> sFlsoFrom = new List<KeyValuePair<Sim, Vector3>>();  // whom the test moved, and from where
        static SocialInteractionA sFlsoSocial;
        static string sFlsoOutcome;

        // An ordinary NPC of the wanted age who is awake; with a lot: one who is on it.
        static Sim FlsoPick(Sim not, Lot on)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && !s.SimDescription.IsAlien
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null && !s.BuffManager.HasElement(BuffNames.Servitude) && (on != null ? s.LotCurrent == on : not != null || s.LotHome != null && s.LotCurrent == s.LotHome))
                    return s;
            return null;
        }

        // A visible trait goes in the open way only (EA's AddHiddenElement refuses it), and one that bars it, or one of a full set, steps aside
        // until the returned undo runs. Null: refused (pack missing), and everything is as before.
        static Sims3.Gameplay.Function FlsoTrait(TraitManager m, TraitNames t)
        {
            List<TraitNames> own = new List<TraitNames>();
            Sims3.Gameplay.Function back = delegate
            {
                if (m.HasElement(t)) m.RemoveElement(t);
                foreach (TraitNames o in own) if (!m.HasElement(o) && !m.AddElement(o)) m.AddHiddenElement(o);
            };
            while (!m.AddElement(t))
            {
                Trait other;
                if (!m.IsConflictingTrait(t, out other)) foreach (Trait x in m.List) if (x.IsVisible) other = x;
                if (other == null || own.Count == 3) { back(); return null; }
                own.Add(other.Guid);
                m.RemoveElement(other.Guid);
            }
            return back;
        }

        static void FlsoSetup(int part)
        {
            sFlsoOne = FlsoPick(null, null);
            if (sFlsoOne == null) throw new McpException("setup: no idle adult NPC at home");
            sFlsoDna = sFlsoOne.SimDescription.AlienDNAPercentage;
            sFlsoChance = AlienUtils.kMindControlBaseChance;
            sFlsoTwo = FlsoPick(sFlsoOne, sFlsoOne.LotCurrent);
            if (sFlsoTwo == null) sFlsoTwo = FlsoPick(sFlsoOne, null);
            if (sFlsoTwo == null) throw new McpException("setup: no second adult NPC");
            // Mind Control: EA's test wants both on the alien's own home lot. Postulate Theory: EA shows no balloon over a Sim who is neither on
            // the played household's lot nor on the screen (ThoughtBalloonManager.AddToQueue), so the two meet at the played household's home.
            sFlsoLot = part == 0 ? sFlsoOne.LotHome : Sims3.Gameplay.CAS.Household.ActiveHousehold == null ? null : Sims3.Gameplay.CAS.Household.ActiveHousehold.LotHome;
            if (sFlsoLot == null) throw new McpException("setup: the played household has no home lot");
            if (part == 1)
            {
                sFlsoGreeted = true;
                sFlsoOne.GreetSimOnLot(sFlsoLot);
                sFlsoTwo.GreetSimOnLot(sFlsoLot);
            }
            FlsoTogether();
            Relationship r = Relationship.Get(sFlsoOne, sFlsoTwo, true);
            r.LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
            if (part == 0)
            {
                sFlsoOne.SimDescription.SetAlienDNAPercentage(1f);
                if (!sFlsoOne.SimDescription.IsAlienEvolved) throw new McpException("setup: the first Sim does not count as an alien (Seasons missing?)");
                AlienUtils.kMindControlBaseChance = 1000f;
            }
            else
            {
                sFlsoOne.SkillManager.AddElement(SkillNames.Science);
                // a Genius always likes a theory (first rule in the social's data)
                if (!sFlsoTwo.TraitManager.HasElement(TraitNames.Genius) && (sFlsoGenius = FlsoTrait(sFlsoTwo.TraitManager, TraitNames.Genius)) == null) throw new McpException("setup: the trait was refused");
            }
        }

        // Puts whoever is not on the test lot there, beside the other one when he is.
        static void FlsoTogether()
        {
            foreach (Sim s in new Sim[] { sFlsoOne, sFlsoTwo })
            {
                s.InteractionQueue.CancelAllInteractions();
                if (s.LotCurrent == sFlsoLot) continue;
                sFlsoFrom.Add(new KeyValuePair<Sim, Vector3>(s, s.Position));
                Sim other = s == sFlsoOne ? sFlsoTwo : sFlsoOne;
                if ((other.LotCurrent != sFlsoLot || !GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(other.Position), false) || LotManager.GetLotAtPoint(s.Position) != sFlsoLot)
                    && !GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(sFlsoLot.EntryPoint()), false)) throw new McpException("setup: no room for a test Sim on the lot");
            }
        }

        static object FlsoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFlsoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FlsoUndo(); sFlsoSet = true; FlsoSetup(part); return r; }
            if (op == "undo") { r["undone"] = sFlsoSet; FlsoUndo(); return r; }
            if (!sFlsoSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115618) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFlsoBase = (int[])c.Clone(); FlsoTrigger(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFlsoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (!sFlsoRan || !sFlsoEnded || sFlsoOutcome == null)
                throw new McpException("setup: the social is not through (no verdict): started " + sFlsoRan + ", ended " + sFlsoEnded + ", outcome " + (sFlsoOutcome ?? "none"));
            if (part == 1 && sFlsoOutcome == "Awkward") throw new McpException("setup: the theory was taken as awkward, EA has no balloon for that (no verdict)");
            int ws = kFlsoWould[part];
            int would = c[ws] - sFlsoBase[ws], fixd = c[ws + 1] - sFlsoBase[ws + 1], err = c[ws + 2] - sFlsoBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFlsoSeen == 0 ? "BROKEN" : fixd > 0 && would == 0 && sFlsoSeen > 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + kFlsoKey[part] + ", outcome " + sFlsoOutcome + ", class " + sFlsoSocial.GetType().Name
                + (part == 0 ? ", light effects in the animation: " : ", listener answers with the speaker's topic: ") + (part == 0 ? sFlsoSeen.ToString() : (sFlsoSeen > 0).ToString())
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FlsoTrigger(int part)
        {
            sFlsoSeen = 0; sFlsoRan = sFlsoEnded = false; sFlsoOutcome = null;
            // as SocialComponent builds every listed social
            InteractionDefinition d = new SocialInteractionA.Definition(kFlsoKey[part], new string[0], null, false);
            SocialInteractionA i = d.CreateInstance(sFlsoTwo, sFlsoOne, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as SocialInteractionA;
            sFlsoSocial = i;
            FieldInfo speech = typeof(SocialInteractionA).GetField("mSpeechBalloon", kFlsoAll);
            if (i == null || speech == null) throw new McpException("setup: the social cannot be built");
            if (sFlsoOne.LotCurrent != sFlsoLot || sFlsoTwo.LotCurrent != sFlsoLot) { FlsoTogether(); throw new McpException("setup: a test Sim had left the lot, he was put back; run trigger again"); }
            if (part == 1 && !sFlsoTwo.Autonomy.IsRunningHighLODSimulation) throw new McpException("setup: the game shows no balloons over the listener here");
            if (!sFlsoOne.InteractionQueue.Add(i))
            {
                InteractionInstanceParameters ps = i.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                throw new McpException("setup: the order was not taken: " + i.InteractionDefinition.Test(ref ps, ref tip) + (tip != null ? ", " + tip() : "") + ", brain power " + sFlsoOne.Motives.GetValue(Sims3.Gameplay.Autonomy.CommodityKind.AlienBrainPower));
            }
            Sim one = sFlsoOne, two = sFlsoTwo;
            int round = ++sFlsoRound;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                while (round == sFlsoRound && !one.HasBeenDestroyed && !two.HasBeenDestroyed)
                {
                    bool now = one.CurrentInteraction == i;
                    if (now) sFlsoRan = true;
                    else if (sFlsoRan || !one.InteractionQueue.HasInteraction(i)) { sFlsoEnded = sFlsoRan; return; }
                    if (now && i.TargetEffect != null && i.TargetEffect.RHS != null) sFlsoOutcome = i.TargetEffect.RHS.STEffectCommodity.ToString();
                    if (now && part == 0 && i.mCurrentStateMachine != null)
                    {
                        int n = 0;
                        foreach (string fx in new string[] { "alienMentalServantFx", "alienMentalServantFailFx" }) if (i.mCurrentStateMachine.GetActor(fx) is VisualEffect) n++;
                        if (n > sFlsoSeen) sFlsoSeen = n;
                    }
                    if (now && part == 1)
                    {
                        ThoughtBalloonManager.BalloonData said = speech.GetValue(i) as ThoughtBalloonManager.BalloonData, heard = two.ThoughtBalloonManager.CurrentBalloon;
                        if (said != null && heard != null && heard != said && !string.IsNullOrEmpty(said.Icon) && heard.Icon == said.Icon) sFlsoSeen++;
                    }
                    Simulator.Sleep(0u);
                }
            }));
        }

        static void FlsoUndo()
        {
            sFlsoRound++;
            if (sFlsoSet && sFlsoOne != null)
            {
                AlienUtils.kMindControlBaseChance = sFlsoChance;
                if (sFlsoGreeted)
                    foreach (Sim s in new Sim[] { sFlsoOne, sFlsoTwo }) if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.RemoveSimGreetedOnLot(sFlsoLot); }
                if (!sFlsoOne.HasBeenDestroyed) { sFlsoOne.InteractionQueue.CancelAllInteractions(); sFlsoOne.SimDescription.SetAlienDNAPercentage(sFlsoDna); }
                if (sFlsoTwo != null && !sFlsoTwo.HasBeenDestroyed)
                {
                    if (sFlsoGenius != null) sFlsoGenius();
                    sFlsoTwo.BuffManager.RemoveElement(BuffNames.Servitude);
                }
            }
            for (int k = sFlsoFrom.Count - 1; k >= 0; k--) if (!sFlsoFrom[k].Key.HasBeenDestroyed) sFlsoFrom[k].Key.SetPosition(sFlsoFrom[k].Value);  // back where they came from
            sFlsoFrom.Clear();
            sFlsoGenius = null; sFlsoSet = sFlsoGreeted = false; sFlsoLot = null;
            sFlsoOne = sFlsoTwo = null; sFlsoSocial = null; sFlsoBase = null;
        }
    }
}
