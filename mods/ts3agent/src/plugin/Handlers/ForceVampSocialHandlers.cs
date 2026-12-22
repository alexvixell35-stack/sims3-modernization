using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6602 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Two NPC adults
    // without an occult are used.
    //   asktoturnself_force: for the length of one call the asking NPC carries the PlantSim flag and the other one the vampire flag;
    //                        trigger asks EA's SocialTest.TestAskToTurn. BROKEN = the PlantSim may ask.
    //   occultltwkeep_force: a vampire NPC that drank from 5 Sims and turned 3; trigger writes its OccultManager with EA's export (into
    //                        memory), reads it into the second NPC with EA's import and lets EA's RestoreOccults make the vampire, as a
    //                        move to another town does. BROKEN = 0 and 0.
    //   huntvalidprey_force: a vampire NPC whose hunted Sim is dead (the death style is set for one call only); trigger asks EA's
    //                        VampireHunt test. BROKEN = the dead prey still blocks the hunt.
    // undo cures both NPCs.
    public static partial class Handlers
    {
        delegate InteractionTestResult VsoHuntFn(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip);
        delegate bool VsoAskFn(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback tooltip);
        delegate bool VsoWriteFn(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer);
        delegate bool VsoReadFn(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader);
        static readonly string[] kVsoSwitch = { "asktoturnself", "occultltwkeep", "huntvalidprey" };
        const int kVsoFirst = 55040;  // would / fixed / errors, three slots a switch
        const BindingFlags kVsoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceVampSocial()
        {
            Dispatcher.Register("asktoturnself_force", delegate (Args a) { return ForceVso(a, 0); });
            Dispatcher.Register("occultltwkeep_force", delegate (Args a) { return ForceVso(a, 1); });
            Dispatcher.Register("huntvalidprey_force", delegate (Args a) { return ForceVso(a, 2); });
        }

        static Sim sVsoA, sVsoB;
        static bool sVsoDone, sVsoBroken, sVsoOk;
        static string sVsoDetail;
        static int[] sVsoBase;

        static int[] VsoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 55048) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A living NPC adult without any occult, on a lot.
        static Sim VsoPick(Sim not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != not && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.IsSelectable
                    && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost && s.SimDescription.DeathStyle == SimDescription.DeathType.None && s.Service == null
                    && s.OccultManager != null && s.OccultManager.CurrentOccultTypes == OccultTypes.None && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.BuffManager.HasElement(BuffNames.VampireBite)) return s;
            return null;
        }

        static FieldInfo VsoField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kVsoAll);
            if (f == null) throw new McpException("force: " + t.Name + "." + name + " not found");
            return f;
        }

        static object ForceVso(Args a, int part)
        {
            RequireLive();
            string sw = kVsoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sVsoA != null; VsoUndo(); return r; }
            if (op == "setup")
            {
                VsoUndo();
                sVsoA = VsoPick(null);
                if (sVsoA != null) sVsoB = VsoPick(sVsoA);
                if (sVsoB == null) { sVsoA = null; throw new McpException(sw + "_force: not enough adult NPCs without an occult on a lot"); }
                if (part != 0 && !sVsoA.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false)) { VsoUndo(); throw new McpException(sw + "_force: could not make the NPC a vampire for the test"); }
                if (part == 1)
                {
                    OccultVampire v = (OccultVampire)sVsoA.OccultManager.GetOccultType(OccultTypes.Vampire);
                    for (ulong i = 1; i <= 5; i++) v.AddSimDrunkFrom(i);
                    for (ulong i = 1; i <= 3; i++) v.AddSimTurned(i);
                }
                r["sim"] = sVsoA.FullName; r["sim2"] = sVsoB.FullName;
                return r;
            }
            if (sVsoA == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sVsoBase = (int[])VsoCounters().Clone();
                sVsoDone = true;
                if (part == 0)
                {
                    FieldInfo types = VsoField(typeof(OccultManager), "mCurrentOccultTypes");
                    MethodInfo tm = typeof(SocialTest).GetMethod("TestAskToTurn", kVsoAll);
                    VsoAskFn test = (VsoAskFn)Delegate.CreateDelegate(typeof(VsoAskFn), tm);
                    GreyedOutTooltipCallback tip = null;
                    bool may;
                    types.SetValue(sVsoA.OccultManager, OccultTypes.PlantSim);
                    types.SetValue(sVsoB.OccultManager, OccultTypes.Vampire);
                    try { may = test(sVsoA, sVsoB, null, false, ref tip); }
                    finally { types.SetValue(sVsoA.OccultManager, OccultTypes.None); types.SetValue(sVsoB.OccultManager, OccultTypes.None); }
                    sVsoBroken = may; sVsoOk = !may;
                    sVsoDetail = "a PlantSim may ask a vampire to turn it " + may;
                }
                else if (part == 1)
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        PropertyStreamWriter w = new PropertyStreamWriter();
                        w.Open(new BinaryWriter(ms));
                        MethodInfo wm = typeof(OccultManager).GetMethod("ExportContent", kVsoAll);
                        ((VsoWriteFn)Delegate.CreateDelegate(typeof(VsoWriteFn), sVsoA.OccultManager, wm))(new ResKeyTable(), new ObjectIdTable(), w);  // bind-ok: EA's concrete method
                        w.Close();
                        ms.Position = 0;
                        PropertyStreamReader rd = new PropertyStreamReader();
                        if (!rd.Open(new BinaryReader(ms))) throw new McpException(sw + "_force: the written occult data could not be read back");
                        MethodInfo rm = typeof(OccultManager).GetMethod("ImportContent", kVsoAll);
                        ((VsoReadFn)Delegate.CreateDelegate(typeof(VsoReadFn), sVsoB.OccultManager, rm))(new ResKeyTable(), new ObjectIdTable(), rd);  // bind-ok: EA's concrete method
                    }
                    sVsoB.OccultManager.RestoreOccults();  // EA's one-shot makes the occult object a moment later
                }
                else
                {
                    OccultVampire v = (OccultVampire)sVsoA.OccultManager.GetOccultType(OccultTypes.Vampire);
                    FieldInfo hunted = VsoField(typeof(OccultVampire), "mHuntedSimDescription");
                    Type dt = typeof(OccultVampire.VampireHunt).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                    MethodInfo tm = dt != null ? dt.GetMethod("Test", kVsoAll | BindingFlags.DeclaredOnly, null, new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null) : null;
                    if (tm == null) throw new McpException(sw + "_force: VampireHunt.Definition.Test not found");
                    InteractionInstanceParameters ps = new InteractionInstanceParameters(new InteractionObjectPair(OccultVampire.VampireHunt.Singleton, Terrain.Singleton), sVsoA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback tip = null;
                    hunted.SetValue(v, sVsoB.SimDescription);
                    sVsoB.SimDescription.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                    try { ((VsoHuntFn)Delegate.CreateDelegate(typeof(VsoHuntFn), OccultVampire.VampireHunt.Singleton, tm))(ref ps, ref tip); }  // bind-ok: EA's concrete override
                    finally { sVsoB.SimDescription.SetDeathStyle(SimDescription.DeathType.None, false); }
                    bool blocked = v.HuntedSimDescription != null;
                    hunted.SetValue(v, null);
                    sVsoBroken = blocked; sVsoOk = !blocked;
                    sVsoDetail = "the dead prey still blocks the next hunt " + blocked;
                }
                return r;
            }
            if (sVsoBase == null || !sVsoDone) throw new McpException(sw + "_force: run op trigger first");
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (part == 1)
            {
                OccultVampire v = sVsoB.OccultManager.GetOccultType(OccultTypes.Vampire) as OccultVampire;
                int drunk = v != null ? v.SimsDrunkFromCount : -1, turned = v != null ? v.SimsTurnedCount : -1;
                sVsoBroken = drunk == 0 && turned == 0; sVsoOk = drunk == 5 && turned == 3;
                sVsoDetail = "vampire made from the export: drunk from " + drunk + " of 5, turned " + turned + " of 3";
            }
            int[] c = VsoCounters();
            int ws = kVsoFirst + part * 3;
            int would = c[ws] - sVsoBase[ws], fixd = c[ws + 1] - sVsoBase[ws + 1], err = c[ws + 2] - sVsoBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sVsoBroken ? "BROKEN" : fixd > 0 && would == 0 && sVsoOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sVsoDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void VsoUndo()
        {
            foreach (Sim s in new Sim[] { sVsoA, sVsoB })
                if (s != null && !s.HasBeenDestroyed && s.OccultManager.HasOccultType(OccultTypes.Vampire))
                {
                    s.OccultManager.RemoveOccultType(OccultTypes.Vampire);
                    s.InteractionQueue.CancelAllInteractions();
                }
            sVsoA = null; sVsoB = null; sVsoDone = false; sVsoBroken = false; sVsoOk = false; sVsoDetail = null; sVsoBase = null;
        }
    }
}
