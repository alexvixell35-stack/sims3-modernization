namespace Ts3Fixes
{
    // topicbind harness check (docs/3406). Read-only.
    public static partial class Fixes
    {
        //   result  "topicbind result (switch on|off): would 34060=, fixed 34061=, errors 34062=" (also to ts3native.log)
        public static object TopicBindCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("topicbind");
            string line = "topicbind result (switch " + (on ? "on" : "off") + "): would 34060=" + c[kTbWould] + ", fixed 34061=" + c[kTbFixed] + ", errors 34062=" + c[kTbErrors];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}
