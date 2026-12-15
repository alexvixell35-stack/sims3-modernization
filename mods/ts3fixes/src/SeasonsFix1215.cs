using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Fixes
{
    // docs/2064, two EA seasons / hobby bugs, both default on with a ...hh twin on (EA bugs: household Sims included). Rules in SeasonsFix1215Core.cs.
    //  soccerskillindex  SoccerGoal.ShootOut.DoOneRound reads kGreaterSkillSuccessChances[skill difference]; the tunable's comment says the
    //                    first value is for a difference of 1, so every difference is read one entry too far and a difference of 10 throws
    //                    IndexOutOfRange. The array is read only there (two reads in DoOneRound, nowhere else), so a pre-hook on DoOneRound
    //                    puts a shifted copy [v0, v0, v1 .. v9] into the static field (or EA's own array back when the switch is off):
    //                    EA's code is untouched, no restore needed, one reference compare per round. If a tuning reload replaces the array
    //                    the new one is shifted. Two rounds with different household / NPC gating at once (twin off) share one array.
    //  springdancemail   SpringDanceFloor.CheckForDanceWinners: AddMail delivered the sculpture, then GrantFestivalTickets failed (full
    //                    inventory): EA's else-if TryToAdd's the sculpture that is already in the mailbox, or Destroy()s it, and sends no
    //                    kWinSpringFestival. A hook on CheckForDanceWinners counts "judging"; a hook on GrantFestivalTickets turns a failed grant into
    //                    true while judging (the grant is only called after a successful AddMail). The tickets are still not granted (no room), the
    //                    sculpture stays mailed, the event and the winner notice go out.
    // Numbers are statics read by SeasonsFix1215Check.
    public static partial class Fixes
    {
        static FieldInfo sSsnArr;
        static float[] sSsnOrig, sSsnShift;
        static int sSsnJudging, sSsnLogFrom = -1, sSsnLogTo = -1;
        static int sSsnArmed, sSsnRounds, sSsnMail, sSsnErrors;

        static bool Ssn15On(string sw, string hh, Sim a)
        {
            if (!ShortcutOn(sw)) return false;
            return hh == null || ShortcutOn(hh) || a == null || !IsPlayerDesc(a.SimDescription);
        }

        static void ApplySeasonsFix1215()
        {
            sSsnLogFrom = AppliedLog().Count;
            Type shoot = typeof(SoccerGoal).GetNestedType("ShootOut", BindingFlags.NonPublic | BindingFlags.Public);
            sSsnArr = shoot == null ? null : shoot.GetField("kGreaterSkillSuccessChances", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (sSsnArr == null || shoot == null) AppliedLog().Add("soccerskillindex: SoccerGoal array / ShootOut not found, not patched");
            else Patch(shoot, "DoOneRound", Type.EmptyTypes, typeof(Ssn15ShootHook), "RoundHook", "RoundOrig");
            Patch(typeof(SpringDanceFloor), "CheckForDanceWinners", Type.EmptyTypes, typeof(Ssn15DanceHook), "DanceHook", "DanceOrig");
            Type ticket = typeof(SpringDanceFloor).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.FestivalTicket");  // not public
            if (ticket == null) AppliedLog().Add("springdancemail: FestivalTicket not found, not patched");
            else Patch(ticket, "GrantFestivalTickets", new Type[] { typeof(Sim), typeof(int) }, typeof(Ssn15GrantHook), "GrantHook", "GrantOrig");
            sSsnLogTo = AppliedLog().Count;
        }

        // the array a round must see for this Sim; installs it
        static void Ssn15Arm(Sim actor)
        {
            sSsnRounds++;
            float[] cur = sSsnArr.GetValue(null) as float[];
            if (cur == null) return;
            if (!ReferenceEquals(cur, sSsnOrig) && !ReferenceEquals(cur, sSsnShift)) { sSsnOrig = cur; sSsnShift = SeasonsFix1215Core.ShiftChances(cur); }
            float[] want = Ssn15On("soccerskillindex", "soccerskillindexhh", actor) ? sSsnShift : sSsnOrig;
            if (!ReferenceEquals(cur, want)) { sSsnArr.SetValue(null, want); sSsnArmed++; }
        }

        public class Ssn15ShootHook
        {
            public bool RoundHook()
            {
                try { Ssn15Arm(((InteractionInstance)(object)this).InstanceActor as Sim); }
                catch (Exception) { sSsnErrors++; }
                return RoundOrig();
            }
            public bool RoundOrig() { return false; } // receives SoccerGoal.ShootOut.DoOneRound's original body
        }

        public class Ssn15DanceHook
        {
            public void DanceHook()
            {
                sSsnJudging++;
                try { DanceOrig(); }
                finally { sSsnJudging--; }
            }
            public void DanceOrig() { } // receives SpringDanceFloor.CheckForDanceWinners's original body
        }

        public static class Ssn15GrantHook
        {
            public static bool GrantHook(Sim sim, int numberOfTickets)
            {
                bool ok = GrantOrig(sim, numberOfTickets);
                if (ok || sSsnJudging == 0) return ok;
                try
                {
                    if (SeasonsFix1215Core.GrantResult(ok, true, Ssn15On("springdancemail", "springdancemailhh", sim))) { sSsnMail++; return true; }
                }
                catch (Exception) { sSsnErrors++; }
                return ok;
            }
            public static bool GrantOrig(Sim sim, int numberOfTickets) { return false; } // receives FestivalTicket.GrantFestivalTickets's original body
        }

        static string Ssn15Missed()
        {
            if (sSsnLogFrom < 0 || sSsnLogTo < sSsnLogFrom) return "not-applied";
            System.Collections.Generic.List<object> log = AppliedLog();
            System.Collections.Generic.List<string> m = new System.Collections.Generic.List<string>();
            for (int i = sSsnLogFrom; i < sSsnLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        // 'status': swaps in place (3 on a full install), refused ones, how often each fix changed EA's result this session
        public static string SeasonsFix1215Check(string op)
        {
            if (op != "status") return "seasonsfix1215 <status>";
            return "seasonsfix1215: status hooks=" + (EpSwapCount(typeof(Ssn15ShootHook)) + EpSwapCount(typeof(Ssn15DanceHook)) + EpSwapCount(typeof(Ssn15GrantHook))) + "/3 missed=" + Ssn15Missed()
                + " rounds=" + sSsnRounds + " armed=" + sSsnArmed + " mailkept=" + sSsnMail + " judging=" + sSsnJudging + " errors=" + sSsnErrors
                + " switches=" + (ShortcutOn("soccerskillindex") ? "1" : "0") + (ShortcutOn("springdancemail") ? "1" : "0");
        }
    }
}
