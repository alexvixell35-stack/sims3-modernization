using Ts3Fixes;

// go-live rule 2, reason scene (docs/355 §4.1): a scene Sim may be in view only while its opacity is 0
static partial class FarViewTest
{
    static void Rule2Scene()
    {
        Eq("rule 2 in view hidden: reason scene", true, FarSceneCore.Rule2(true, true));
    }
}
