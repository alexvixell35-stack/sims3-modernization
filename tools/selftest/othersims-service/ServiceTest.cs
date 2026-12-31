using System; using Ts3Fixes; using C = Ts3Fixes.OtherServiceCore; using F = Ts3Fixes.OtherServiceFacts;
static class T {
  static int bad;
  static void Is(string n, string got, string want) { if (got != want) { bad++; Console.WriteLine("FAIL " + n + ": " + got + " want " + want); } }
  static F Ok(int k) { F f = new F(); f.Kind = k; f.Body = f.Npc = f.Alive = f.Here = true; f.Workers = 1; return f; }
  static int Main() {
    string names = "";
    for (int k = -1; k <= 6; k++) names += C.KindName(k) + " ";
    Is("names", names, "service service maid repairman pizza babysitter firefighter service ");
    foreach (int k in new int[] { -1, 0, 6 }) Is("other " + k, C.Hold(Ok(k)), "service type");
    for (int k = 1; k <= 5; k++) {
      F f = Ok(k); Is("goes " + k, C.Hold(f), null);
      f = Ok(k); f.Body = false; Is("body " + k, C.Hold(f), "no worker body");
      f = Ok(k); f.Npc = false; Is("npc " + k, C.Hold(f), "worker outside the NPC household");
      f = Ok(k); f.Alive = false; Is("dead " + k, C.Hold(f), "dead worker");
      f = Ok(k); f.Here = false; Is("here " + k, C.Hold(f), "not on its lot");
      f = Ok(k); f.Socializing = true; Is("social " + k, C.Hold(f), "socializing");
      f = Ok(k); f.Leaving = true; Is("leaving " + k, C.Hold(f), "leaves by itself");
      f = Ok(k); f.PlayerLot = true; Is("player " + k, C.Hold(f), "the player's lot");
      f = Ok(k); f.Scenario = true; Is("scenario " + k, C.Hold(f), "move-in scenario");
      f = Ok(k); f.Requested = true; Is("request " + k, C.Hold(f), k == 1 ? null : "request still open");
      f = Ok(k); f.Workers = 2; Is("two " + k, C.Hold(f), k == 1 ? "second maid" : null);
      f = Ok(k); f.ChildHere = true; Is("child " + k, C.Hold(f), k == 4 ? "child on the lot" : null);
      f = Ok(k); f.Fire = true; Is("fire " + k, C.Hold(f), k == 5 ? "fire" : null);
      f = Ok(k); f.FireAsked = true; Is("fire call " + k, C.Hold(f), k == 5 ? "fire call open" : null);
      f = Ok(k); f.BoxGone = true; Is("box " + k, C.Hold(f), k == 3 ? "pizza not delivered, no box" : null);
    }
    return bad == 0 ? 0 : 1; } }
