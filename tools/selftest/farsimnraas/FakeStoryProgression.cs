// A fake NRaas StoryProgression for tools/selftest/farsimnraas: only the three manager type names FS-14 looks up (no NRaas
// code). Built as NRaasStoryProgression.dll; with /define:PARTIAL one type is missing, as after a rename upstream.
namespace NRaas.StoryProgressionSpace.Managers
{
    public class ManagerSim { }
    public class ManagerHousehold { }
#if !PARTIAL
    public class ManagerSituation { }
#endif
}
