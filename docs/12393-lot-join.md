# 12393. Sims on lots watch and join in

Status: built 2026-12-23, NOT RUN. Both switches ON by default. Counters 119391-119396.

**`watchjoin`.** EA scores every order on an object in use at a fifth (`GameObject.GetInUseAutonomyMultiplier`, shipped 0.2). Its own rule for doing things together (1.2, or 0.1 when somebody the Sim dislikes is there) counts only for TV, stereo, chess and about ten more. The orders below exist only while others play or sit there and now get that rule. All numbers are EA's shipped ones.

- Watch: pool table (also trick shows), karaoke (watch, dance), bowling, ping pong, darts, horseshoes, skee ball, bubble bar, soccer goal, DJ booth, dance sphere, mechanical bull, juice keg, arcade machines, piano, drums, guitar, bass, laser harp, snake charming, firewalk pit, half pipe, whack-a-supernatural, golf tee, board breaker, street art, whiteboard talks; store: poker, blackjack, roulette, slot machine, dance floor, violin, surfing.
- Join: pool, bowling, darts, horseshoes, hopscotch, a free chair at the bubble bar, a free seat in the hot tub.
- Kept at EA's fifth: every other order on these objects, everything not listed (showers, beds, toilets, cars), full or finished games (EA's own test comes first), WooHoo in the hot tub (EA's test), skinny dipping.
- Two limits of our own: a game or tub with a played Sim in it is not made more attractive for Sims from outside the household (watching is); a hot tub with two bathers in love is left alone.
- Left out: seesaw (EA already has the rule), pool, benches (never counted as taken), show stage and broom arena (very high scores of their own), podium, body sculptor, baby swing.

It is computed one level above the multiplier, `Autonomy.CalculateScoreForObjectInteraction`, where EA multiplies last. The background scorer runs the same code.

**`venueorphan`.** While a bachelor party keeps a venue open, `VenueFlowUtility.OnClose` runs again every half hour and starts another "please leave" alarm; opening stops only the last. The previous one is now stopped first. (`barcloseorphan`, docs/661, treats the copy in `Bartending`.)

**simler90's core:** its method list (docs/data/mod-method-diff.csv) has no row for either method; both hooks run the installed body.

Downside: more spectators round whoever plays, also round the played Sim.

## Repros

Both were built from code and have not run in the game.
- `watchjoin-force`: score of a free townie for a made karaoke machine, pool table and hot tub with another townie on the use list, as a share of the free score. Expected: off 0.20, on 1.20. Controls: shower in use 0.20 in both arms; a disliked user never above 0.20 (on: 0.10). It does not show real singing or playing, EA's tests of the orders, the two limits of our own, or how many Sims really come.
- `venueorphan-force`: a kind of venue without a lot in the world closes twice and opens. Expected: off the first reminder still runs, on it is stopped. It does not show a real party.
