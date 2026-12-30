# Handoff: errortrap-cloud-compat-1213

Not run in game, NOT folded. Design, limits, verdicts: docs/370 sec. 229 and 229.1.

Done: Steam compile of the review fixes (no repair needed), errortrapcloud selftest, 16 of 16 mutants, summary line per load, graves / vehicles / other checks read through. The tip of dev merge/integration-1212e (7d3a8240c) was already contained on 2026-12-13.

Open, in this order:
1. Decide on I-1213-26 (second grave made by a MasterController command while the first is out). Automatic loss is ruled out; this chain needs player commands.
2. Merge the tip of dev merge/integration-1212e again (bugfix/twin-slot-overwrite-1213 may be in), full selftest at low priority, lane gate without a waiver.
3. Register the Steam build, fold into dev merge/integration-1212e (never force), one comment on PR #3 of the dev repo: what the guard does, the log lines, sha, EA compile wanted.
4. EA compile (assemblies not on this machine).
