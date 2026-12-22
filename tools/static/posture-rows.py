#!/usr/bin/env python3
"""List the shipped interactions in which "holding something" is a posture row of its own next to a better seated row (docs/10301).

Posture.GetTransition asks only whether one of the rows fits the Sim as he is. A row such as CarryingObject 0 fits everybody with
something in the hand, so the better rows are never compared (StandingPosture compares them all).

Usage: TS3_XML_TYPE=0x03B33DDF python3 -I tools/static/tuning-xml-dump.py <dir> <gameplay data packages...>
       python3 -I tools/static/posture-rows.py <dir>          (--self-check: no data needed)
The dump is EA data: never commit it.
"""
import glob, os, re, sys

HOLD = {"CarryingObject", "CarryingChild", "CarryingPet", "CarryingHoloPet", "HoldingUmbrella", "HoldingCane", "HoldingJetpack", "LeadingHorse", "WalkingToddler"}
SEAT = {"Sitting", "Relaxing", "Lounging", "InHotTub", "PoolBarPosture", "Picnicing", "InRockingChair", "SittingOnGround", "BeachTowelPosture"}


def rows(xml):
    return [(m[1], float(m[2]), tuple(re.findall(r'<Check name="(\w+)"', m[3] or "")))
            for m in re.finditer(r'<PosturePrecondition name="(\w+)" value="([^"]*)"\s*(?:/>|>(.*?)</PosturePrecondition>)', xml, re.S)]


def hidden(rs):
    """(holding rows, seated rows worth more than one of them) or None"""
    hold = [r for r in rs if r[0] in HOLD]
    seat = [r for r in rs if r[0] in SEAT and any(r[1] > h[1] for h in hold)]
    return (hold, seat) if hold and seat else None


def main(d):
    found, n = {}, 0
    for f in sorted(glob.glob(os.path.join(d, "*.xml"))):
        s = open(f, encoding="utf-8-sig", errors="replace").read()
        i, o = re.search(r'<Interaction name="([^"]*)"', s), re.search(r'<Object name="([^"]*)"', s)
        rs = rows(s) if i else []
        n += bool(rs)
        h = hidden(rs) if rs else None
        if h:
            found.setdefault((i[1], tuple(h[0]), tuple(h[1]), tuple(r for r in rs if r[0] == "Standing")), []).append(o[1].split(".")[-1] if o else "")
    print(n, "interactions with posture rows")
    for (i, hold, seat, stand), objs in sorted(found.items()):
        print("%s @ %s\n    holding %s | seated %s | standing %s" % (i, ", ".join(objs), hold, seat, stand))


def self_check():
    x = '<PosturePrecondition name="Sitting" value="1"><Check name="MutualFacing" /></PosturePrecondition><PosturePrecondition name="CarryingObject" value="0">\n</PosturePrecondition>'
    assert rows(x) == [("Sitting", 1.0, ("MutualFacing",)), ("CarryingObject", 0.0, ())]
    assert hidden(rows(x)) and not hidden(rows(x.replace('"1"', '"0"'))) and not hidden(rows(x.replace("CarryingObject", "Standing")))
    print("posture-rows self-check: PASS")


if __name__ == "__main__":
    self_check() if "--self-check" in sys.argv else main(sys.argv[1])
