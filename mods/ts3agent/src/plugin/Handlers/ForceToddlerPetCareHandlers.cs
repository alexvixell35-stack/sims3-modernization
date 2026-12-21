using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // toddlerpetcare_force (docs/2561 forced repro): asks EA's ToddlerDaycareChildMonitor.IsCaredFor (our hook when installed)
    // about a watched Sim whose only nearby carer is an adult pet of the daycare owner's household. Test only.
    // EA's IsCaredFor reads only the watched Sim's room, kChildNeglectRadiusMeters and mDaycare.OwnerDescription.CreatedSim's
    // household, so the monitor and the Daycare are bare objects (FormatterServices, no constructor) with only those set; the
    // watched Sim is the owner itself (EA's loop skips the watched Sim, so the pet is the only household Sim that can count).
    //   {op: "setup"}    picks an instantiated human (non-pet) with an instantiated TeenOrAbove pet of the same household in
    //                    the same room within EA's radius and no other human of that household there; the selected Sim
    //                    first (pet_adopt {active: true} puts a dog next to it). Snapshots the counters.
    //   {op: "trigger"}  calls IsCaredFor(watched) once and records the answer.
    //   {op: "read"}     line "toddlerpetcare force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    // BROKEN = EA counts the pet as care; FIXED = not cared for.
    public static partial class Handlers
    {
        static void RegisterForceToddlerPetCare() { Dispatcher.Register("toddlerpetcare_force", ForceToddlerPetCare); }

        static readonly int[] kFtpSlots = { 14370, 13510, 13511 };
        static readonly string[] kFtpNames = { "would", "fixed", "errors" };
        static int[] sFtpBase;
        static Sim sFtpOwner, sFtpPet;
        static bool sFtpTriggered, sFtpCared;

        static int[] FtpCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFtpSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFtpSlots[i] ? c[kFtpSlots[i]] : 0;
            return r;
        }

        // The pet that alone makes EA's IsCaredFor true for s, or null (another human of the household near: no case).
        static Sim FtpPetOnly(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.IsHuman || s.Household == null || s.LotCurrent == null) return null;
            float r2 = Daycare.kChildNeglectRadiusMeters * Daycare.kChildNeglectRadiusMeters;
            Sim pet = null;
            foreach (Sim o in s.LotCurrent.GetObjectsInRoom<Sim>(s.RoomId))
            {
                if (o == null || o == s || o.SimDescription == null || o.Household != s.Household || !o.SimDescription.TeenOrAbove) continue;
                if ((o.Position - s.Position).LengthSqr() >= r2) continue;
                if (o.IsHuman) return null;
                pet = o;
            }
            return pet;
        }

        static object ForceToddlerPetCare(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                sFtpOwner = null; sFtpPet = null; sFtpTriggered = false;
                Sim sel = Sim.ActiveActor;
                Sim p = FtpPetOnly(sel);
                if (p != null) { sFtpOwner = sel; sFtpPet = p; }
                else
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        p = FtpPetOnly(s);
                        if (p != null) { sFtpOwner = s; sFtpPet = p; break; }
                    }
                if (sFtpOwner == null) throw new McpException("toddlerpetcare_force: no human with an adult pet of its household near it (radius " + Daycare.kChildNeglectRadiusMeters + " m, same room) and no other household human there");
                sFtpBase = FtpCounters();
                r["owner"] = sFtpOwner.FullName; r["pet"] = sFtpPet.FullName;
                return r;
            }
            if (sFtpOwner == null || sFtpBase == null) throw new McpException("toddlerpetcare_force: run op setup first");
            if (op == "trigger")
            {
                Assembly asm = typeof(Daycare).Assembly;
                Type mon = asm.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.ToddlerDaycareChildMonitor");
                Type baseMon = asm.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.DaycareChildMonitor");
                FieldInfo fd = baseMon == null ? null : baseMon.GetField("mDaycare", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo m = mon == null ? null : mon.GetMethod("IsCaredFor", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (fd == null || m == null) throw new McpException("toddlerpetcare_force: ToddlerDaycareChildMonitor.IsCaredFor / mDaycare not found");
                Daycare d = (Daycare)FormatterServices.GetUninitializedObject(typeof(Daycare));
                d.OwnerDescription = sFtpOwner.SimDescription;
                object monitor = FormatterServices.GetUninitializedObject(mon);
                fd.SetValue(monitor, d);
                if (FtpPetOnly(sFtpOwner) == null) throw new McpException("toddlerpetcare_force: the pet moved away or a household human came near before the trigger");
                sFtpCared = (bool)m.Invoke(monitor, new object[] { sFtpOwner });
                sFtpTriggered = true;
                r["cared_for"] = sFtpCared;
                return r;
            }
            bool? on = ModOn("toddlerpetcare");
            int[] now = FtpCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFtpBase[i];
                r[kFtpNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFtpNames[i] + " " + kFtpSlots[i] + " +" + dv;
            }
            string verdict = !sFtpTriggered ? "NOBUG" : sFtpCared ? "BROKEN" : "FIXED";
            r["line"] = "toddlerpetcare force (switch " + (on == true ? "on" : "off") + "): " + sFtpOwner.FullName + " watched, only "
                + sFtpPet.FullName + " (pet) near: IsCaredFor " + sFtpCared + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
