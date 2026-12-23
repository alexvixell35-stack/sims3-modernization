namespace Ts3Fixes
{
    // Harness checks of SkillStart.cs (docs/12328). Read-only.
    public static partial class Fixes
    {
        public static object SkillsportCheck(string what) { return SkstCheck(0, what); }
        public static object SkillcontestCheck(string what) { return SkstCheck(1, what); }
        public static object SkillcampusCheck(string what) { return SkstCheck(2, what); }
        public static object SkillfoodCheck(string what) { return SkstCheck(3, what); }
        public static object SkillopenCheck(string what) { return SkstCheck(4, what); }
        public static object SkillrepairCheck(string what) { return SkstCheck(5, what); }

        static object SkstCheck(int group, string what)
        {
            string sw = kSkstSwitch[group];
            int[] c = PatchCounters();
            int at = kSkstBase + 3 * group;
            bool on = SkstOn(group);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + at + "=" + c[at] + ", fixed " + (at + 1) + "=" + c[at + 1] + ", errors " + (at + 2) + "=" + c[at + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rules = SkstAdds(false, true, false, false) && SkstAdds(false, true, true, true) && !SkstAdds(false, true, true, false) && !SkstAdds(true, true, false, false)
                && !SkstAdds(false, false, false, false) && !SkstGives(null, Sims3.Gameplay.Skills.SkillNames.Athletic)
                && SkstFindFor(typeof(Sims3.Gameplay.Abstracts.ShowVenue.AttendShowWithGroup)) == SkstFind("Sims3.Gameplay.Abstracts.ShowVenue+AttendShow") && SkstFindFor(typeof(Sims3.Gameplay.Interactions.InteractionInstance)) == null;
            int rows = 0;
            foreach (SkstRow r in kSkstRows) if (r.Group == group && SkstFind(r.Order) == r) rows++;
            return sw + " check (switch " + (on ? "on" : "off") + "): rules=" + rules + ", orders=" + rows + "; verdict: " + (!rules || rows == 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
