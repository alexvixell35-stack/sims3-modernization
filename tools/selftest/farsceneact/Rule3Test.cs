using Ts3Fixes;
using A = Ts3Fixes.FarSceneActCore;

// go-live rule 3, the table allow-list (docs/355 §4.2): a push only for a table row, at autonomy priority, on a hidden farscene
// Sim, never household scope; anything else is a forged push, counted and never made
static partial class FarSceneActTest
{
    static partial void Rule3Cases()
    {
        Eq("rule 3 table row", true, A.Rule3(true, true, true, true));
        Eq("rule 3 not a table row", false, A.Rule3(false, true, true, true));
        Eq("rule 3 above autonomy priority", false, A.Rule3(true, false, true, true));
        Eq("rule 3 not a hidden scene Sim", false, A.Rule3(true, true, false, true));
        Eq("rule 3 household scope", false, A.Rule3(true, true, true, false));
        A c = new A();
        Eq("push ok", true, c.PushOk(true, true, true, true));
        Eq("push ok, no forged push", 0L, c.K[A.ForgedPush]);
        Eq("forged push refused", false, c.PushOk(false, true, true, true));
        Eq("forged push counted", 1L, c.K[A.ForgedPush]);
    }
}
