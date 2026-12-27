using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // cakeageup_force {op: "setup"|"trigger"|"read", buff?}: forced repro of cakeageup (repro cakeageup-force, docs/2547).
    //   setup:   the active Sim (instantiated, on a lot, not pregnant) gets a birthday cake ("FoodBirthdayCake", EA's own
    //            CreateObjectOutOfWorld, as BarAdvanced makes one) 1 m in front of it, reserved for it (Cake.mBirthdaySim =
    //            the Sim: the first line of Cake.SetPreBirthdaySitution; the guest queueing of the rest is skipped) and a
    //            transform buff (FeelingBlue, ... the first EA's BuffManager accepts), which Cake.CanSimAgeUp does not test.
    //   trigger: EA's AgeUp.Execute(desc, triggeredByCake: true, allow NPC: true, callback) as CelebrateBirthday calls it.
    //            With the transform buff it returns without queuing an AgeUp and without the callback (the bug).
    //            The transform buff is removed right after.
    //   read:    "line" = cakeageup force (switch off|on): ...; verdict: BROKEN (cake still reserved, not served, no AgeUp
    //            queued) | FIXED (reservation cleared) | NOBUG (an AgeUp was queued, or the cake got served), plus the
    //            counter deltas since setup. Throws McpException when the setup cannot be made.
    public static partial class Handlers
    {
        static void RegisterForceCakeAgeUp() { Dispatcher.Register("cakeageup_force", ForceCakeAgeUp); }

        static readonly int[] kCafSlots = { 14220, 13470, 13471, 13472 };
        static readonly string[] kCafNames = { "would", "fixed_refused", "fixed_aborted", "errors" };
        static readonly string[] kCafBuffs = { "FeelingBlue", "FeelingGreen", "FeelingPink", "Pinkified", "Greenified", "GlowyOnTheOutside", "InnerBeauty" };
        static Sim sCafSim;
        static Cake sCafCake;
        static BuffNames sCafBuff;
        static int[] sCafBase;
        static bool sCafTriggered;

        static int[] CafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14220) throw new McpException("ts3fixes is not loaded or has no slot 14220 (cakeageup counters)");
            return c;
        }

        static FieldInfo CafField(string name)
        {
            FieldInfo f = typeof(Cake).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("Cake." + name + " not found");
            return f;
        }

        // The active Sim; in the second arm a housemate on the same lot: the first Sim's change of looks was cut off, his outfit stays
        // pending and EA's BuffTransformation.ShouldAdd refuses every further transform buff.
        static Sim CafSim()
        {
            Sim me = Util.ActiveSim();
            if (me == null || me != sCafSim && !me.IsOutfitPending()) return me;
            foreach (Sim s in me.Household.Sims)
                if (s != null && s != sCafSim && s != me && s.IsHuman && s.SimDescription.ChildOrAbove && !s.SimDescription.IsPregnant
                    && s.LotCurrent == me.LotCurrent && !s.IsOutfitPending() && s.BuffManager != null && !s.BuffManager.HasTransformBuff()) return s;
            return me;
        }

        static object ForceCakeAgeUp(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            FieldInfo bday = CafField("mBirthdaySim"), served = CafField("mbIsServed");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Sim s = CafSim();
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) throw new McpException("no active Sim");
                if (s.SimDescription.IsPregnant) throw new McpException(s.FullName + " is pregnant (AgeUp.Execute returns before the cake path)");
                if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) throw new McpException(s.FullName + " is not on a lot");
                if (s.BuffManager == null) throw new McpException(s.FullName + " has no BuffManager");
                if (s.BuffManager.HasTransformBuff()) throw new McpException(s.FullName + " already has a transform buff");
                Cake cake = GlobalFunctions.CreateObjectOutOfWorld("FoodBirthdayCake", null, null) as Cake;
                if (cake == null) throw new McpException("FoodBirthdayCake made no Cake");
                Vector3 f = s.ForwardVector;
                f.y = 0f;
                cake.SetPosition(s.Position + f);
                cake.SetForward(Vector3.UnitZ);
                cake.AddToWorld();
                CreatedObjects().Add(cake.ObjectId.Value);
                if (cake.LotCurrent != s.LotCurrent) throw new McpException("the cake landed off " + s.FullName + "'s lot");
                bday.SetValue(cake, s);
                string want = a.Str("buff", "");
                bool got = false;
                foreach (string n in kCafBuffs)
                {
                    if (want.Length > 0 && n != want) continue;
                    if (!Enum.IsDefined(typeof(BuffNames), n)) continue;
                    BuffNames b = (BuffNames)Enum.Parse(typeof(BuffNames), n);
                    s.BuffManager.AddElement(b, Origin.None);
                    if (s.BuffManager.HasTransformBuff()) { sCafBuff = b; got = true; break; }
                    s.BuffManager.RemoveElement(b);
                }
                if (!got) throw new McpException("no transform buff could be added to " + s.FullName + " (tried " + string.Join(", ", kCafBuffs) + ")");
                sCafSim = s;
                sCafCake = cake;
                sCafBase = (int[])CafCounters().Clone();
                sCafTriggered = false;
                r["sim"] = s.FullName;
                r["cake"] = Util.Id(cake.ObjectId.Value);
                r["buff"] = sCafBuff.ToString();
                r["line"] = "cakeageup force setup: " + s.FullName + ", cake reserved, transform buff " + sCafBuff;
                return r;
            }
            if (sCafSim == null || sCafCake == null || sCafBase == null) throw new McpException("cakeageup_force: run op setup first");
            if (op == "trigger")
            {
                if (sCafTriggered) throw new McpException("cakeageup_force: already triggered; run setup again");
                sCafTriggered = true;
                try { Sims3.Gameplay.ActorSystems.AgeUp.Execute(sCafSim.SimDescription, true, true, CafCallback); }
                finally { if (sCafSim.BuffManager != null) sCafSim.BuffManager.RemoveElement(sCafBuff); }
                r["line"] = "cakeageup force trigger: AgeUp.Execute ran for " + sCafSim.FullName;
                return r;
            }
            if (op != "read") throw new McpException("op must be setup, trigger or read");
            if (!sCafTriggered) throw new McpException("cakeageup_force: run op trigger first");
            bool? on = ModOn("cakeageup");
            if (on == null) throw new McpException("ts3fixes is not loaded");
            bool queued = false;
            if (sCafSim.InteractionQueue != null)
                foreach (InteractionInstance i in sCafSim.InteractionQueue.InteractionList)
                    if (i is Sims3.Gameplay.ActorSystems.AgeUp) { queued = true; break; }
            bool reserved = !sCafCake.HasBeenDestroyed && bday.GetValue(sCafCake) == sCafSim;
            bool isServed = !sCafCake.HasBeenDestroyed && (bool)served.GetValue(sCafCake);
            string verdict = queued || isServed || sCafCake.HasBeenDestroyed ? "NOBUG" : reserved ? "BROKEN" : "FIXED";
            int[] c = CafCounters();
            string deltas = "";
            for (int k = 0; k < kCafSlots.Length; k++)
            {
                int d = c[kCafSlots[k]] - sCafBase[kCafSlots[k]];
                r[kCafNames[k]] = d;
                deltas += (k > 0 ? ", " : "") + kCafNames[k] + " " + kCafSlots[k] + "+" + d;
            }
            r["line"] = "cakeageup force (switch " + (on.Value ? "on" : "off") + "): " + sCafSim.FullName + " transform buff " + sCafBuff
                + ", AgeUp queued " + queued + ", cake reserved " + reserved + ", served " + isServed + "; verdict: " + verdict + "; " + deltas;
            return r;
        }

        static void CafCallback() { }
    }
}
