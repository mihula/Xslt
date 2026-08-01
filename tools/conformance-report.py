"""Generate docs/conformance.md: the complete conformance report (package CR1). Stdlib only.

Usage (from the repository root):

    python -I tools/conformance-report.py [--results-root DIR] [--out docs/conformance.md] [--check]

Reads the runners' results.csv files below --results-root (default: the current directory):

    qt3-results/       Qt3Runner --xpath 20            XPath 2.0 / F&O 2.0
    qt3-results-31/    Qt3Runner --xpath 31            XPath 3.1 / F&O 3.1
    xslt-results/      XsltRunner --xslt 20            XSLT 2.0
    xslt-results-30/   XsltRunner --xslt 30            XSLT 3.0
    qt3-results-xq31/  Qt3Runner --xquery 31 (optional) XQuery 3.1, foundation in progress

and the hand-maintained model in tools/conformance/ (classification.csv, failures.csv, categories.csv,
features.csv, supplementary.csv). Every non-passing test gets exactly one cause; a skip reason, a failing test
or a test set that no rule maps (or that two rules map) makes the script print the problem and exit with status 2
without writing anything. --check verifies that the document on disk is current instead of writing it.
"""
import collections
import csv
import fnmatch
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MODEL = os.path.join(HERE, "conformance")
ROOT = os.path.dirname(HERE)

CAUSES = ["INCORRECT-IMPLEMENTATION", "UNSUPPORTED-MANDATORY", "UNSUPPORTED-OPTIONAL", "TEST-OR-SPEC-DISAGREEMENT",
          "ENVIRONMENT", "TIMEOUT/LOAD", "NOT-APPLICABLE"]
SHORT = {"INCORRECT-IMPLEMENTATION": "incorrect", "UNSUPPORTED-MANDATORY": "mandatory missing",
         "UNSUPPORTED-OPTIONAL": "optional unsupported", "TEST-OR-SPEC-DISAGREEMENT": "test/spec",
         "ENVIRONMENT": "environment", "TIMEOUT/LOAD": "timeout/load", "NOT-APPLICABLE": "n/a"}

UNICODE_SNAPSHOT = "@unicode90.csv"  # tools/conformance/unicode90.csv: results.csv rows of the dedicated misc/unicode-90 run
UNICODE_SET = "unicode-90"

# (key, title, suite, level, results directory, optional)
RUNS = [
    ("xp20", "XPath 2.0 and F&O 2.0 (QT3, `--xpath 20`)", "qt3", "20", "qt3-results", False),
    ("xp31", "XPath 3.1 and F&O 3.1 (QT3, `--xpath 31`)", "qt3", "31", "qt3-results-31", False),
    ("xs20", "XSLT 2.0 default run (`xslt30-test`, `--xslt 20`, `misc/unicode-90` excluded)", "xslt", "20", "xslt-results", False),
    ("xs20u", "XSLT 2.0 `misc/unicode-90` (dedicated run, derived from the level-30 run)", "xslt", "20", UNICODE_SNAPSHOT, False),
    ("xs30", "XSLT 3.0 default run (`xslt30-test`, `--xslt 30`, `misc/unicode-90` excluded)", "xslt", "30", "xslt-results-30", False),
    ("xs30u", "XSLT 3.0 `misc/unicode-90` (dedicated run, `--set misc/unicode-90`)", "xslt", "30", UNICODE_SNAPSHOT, False),
    ("xq31", "XQuery 3.1 (QT3, `--xquery 31`): foundation, in progress", "qt3", "xq31", "qt3-results-xq31", True),
]

problems = []


def read_csv(name):
    with open(os.path.join(MODEL, name), encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def pct(a, b):
    """Percentage truncated (never rounded up) to one decimal, so that 99.97 % does not read as 100.0 %."""
    return f"{int(1000 * a / b) / 10:.1f} %" if b else "n/a"


def esc(s):
    return s.replace("|", "\\|").replace("\n", " ")


def level_ok(rule_level, run_level):
    return rule_level == "*" or rule_level == run_level or (run_level == "xq31" and rule_level == "31")


# ----------------------------------------------------------------------------- model

rules = read_csv("classification.csv")
for r in rules:
    r["_re"] = re.compile(r["pattern"])
    if r["cause"] not in CAUSES:
        problems.append(f"classification.csv: unknown cause {r['cause']} in rule {r['id']}")
failures = read_csv("failures.csv")
for r in failures:
    if r["cause"] not in CAUSES:
        problems.append(f"failures.csv: unknown cause {r['cause']} in rule {r['id']}")
categories = read_csv("categories.csv")
for r in categories:
    r["_re"] = re.compile(r["pattern"])
features = {r["id"]: r for r in read_csv("features.csv")}
supplementary = read_csv("supplementary.csv")
for r in rules + failures:
    for f in filter(None, (r.get("features") or "").split(";")):
        if f not in features:
            problems.append(f"unknown feature '{f}' in rule {r['id']}")

known = []  # tools/XsltRunner/known-failures.csv: test glob + category
kf = os.path.join(HERE, "XsltRunner", "known-failures.csv")
if os.path.exists(kf):
    with open(kf, encoding="utf-8", newline="") as f:
        known = list(csv.DictReader(f))
known_map = {r["test"][len("@known:"):]: r for r in failures if r["test"].startswith("@known:")}


def classify_skip(suite, level, detail):
    hits = [r for r in rules if r["kind"] == "skip" and r["suite"] in (suite, "*") and level_ok(r["level"], level)
            and r["_re"].fullmatch(detail)]
    return hits


def classify_fail(suite, level, set_name, test, status, detail, actual):
    key = f"{set_name}/{test}"
    direct = [r for r in failures if not r["test"].startswith("@known:") and r["suite"] in (suite, "*")
              and level_ok(r["level"], level) and fnmatch.fnmatchcase(key, r["test"])
              and (not r.get("status") or r["status"] == status)]
    if direct:
        return direct, None
    if suite == "xslt" and set_name != UNICODE_SET:  # misc/unicode-90 is judged per cluster in failures.csv, not by the blanket known-failures row
        cats = {k["category"] for k in known if fnmatch.fnmatchcase(key, k["test"])}
        if cats:
            hits = []
            for c in sorted(cats):
                m = known_map.get(c)
                if m is None:
                    return [], f"known-failures category '{c}' has no @known:{c} row in failures.csv"
                hits.append(m)
            return hits, None
    auto = [r for r in rules if r["kind"] == "status" and level_ok(r["level"], level) and r["suite"] in (suite, "*")
            and r["pattern"] == status]
    auto += [r for r in rules if r["kind"] == "detail" and level_ok(r["level"], level) and r["suite"] in (suite, "*")
             and r["_re"].fullmatch(detail + "\n" + actual)]
    return auto, None


def categorize(suite, set_name):
    for r in categories:
        if r["suite"] == suite and r["_re"].fullmatch(set_name):
            return r["area"], r["category"]
    return None


# ----------------------------------------------------------------------------- classify the runs

class Run:
    pass


def load_run(key, title, suite, level, directory, root):
    run = Run()
    run.key, run.title, run.suite, run.level, run.dir = key, title, suite, level, directory
    run.unicode = directory == UNICODE_SNAPSHOT
    path = os.path.join(MODEL, directory[1:]) if run.unicode else os.path.join(root, directory, "results.csv")
    run.present = os.path.exists(path)
    run.tests = []
    if not run.present:
        return run
    with open(path, encoding="utf-8", newline="") as f:
        rows = list(csv.DictReader(f))
    if not run.unicode and os.path.exists(os.path.join(MODEL, UNICODE_SNAPSHOT[1:])):
        # the default runs exclude the heavy set (skip 'excluded: --exclude-set'): its verdicts come from the dedicated run
        rows = [r for r in rows if not (r["set"] == UNICODE_SET and r["status"] == "skip")]
    seen_skip = {}
    for row in rows:
        status = row["status"]
        t = {"set": row["set"], "test": row["test"], "status": status}
        cat = categorize(suite, row["set"])
        if cat is None:
            problems.append(f"{directory}: test set '{row['set']}' has no category in categories.csv")
            cat = ("?", "?")
        t["area"], t["category"] = cat
        if status == "pass":
            t["cause"] = "PASS"
        elif status == "skip":
            hits = classify_skip(suite, level, row["detail"])
            if len(hits) != 1:
                key2 = (len(hits), row["detail"])
                if key2 not in seen_skip:
                    seen_skip[key2] = 0
                seen_skip[key2] += 1
                problems.append(f"{directory}: skip reason {'matches ' + str(len(hits)) + ' rules' if hits else 'is not mapped'}: "
                                f"'{row['detail']}'" + (f" ({', '.join(h['id'] for h in hits)})" if hits else "")
                                if seen_skip[key2] == 1 else "")
                t["cause"] = "?"
            else:
                h = hits[0]
                t.update(cause=h["cause"], subcause=h["subcause"], features=[x for x in h["features"].split(";") if x],
                         cluster=h["subcause"], note=h["note"], rule=h["id"])
        elif status in ("fail", "timeout", "crash"):
            hits, err = classify_fail(suite, level, row["set"], row["test"], status, row["detail"], row["actual"])
            if err:
                problems.append(f"{directory}: {row['set']}/{row['test']}: {err}")
                t["cause"] = "?"
            elif len(hits) != 1:
                problems.append(f"{directory}: failing test {row['set']}/{row['test']} ({status}: {row['detail'][:80]!r}) "
                                f"{'matches ' + str(len(hits)) + ' rules' if hits else 'has no cause: add it to tools/conformance/failures.csv'}")
                t["cause"] = "?"
            else:
                h = hits[0]
                t.update(cause=h["cause"], features=[x for x in (h.get("features") or "").split(";") if x],
                         cluster=h.get("cluster") or h.get("subcause") or "", subcause=h.get("subcause") or h.get("cluster") or "",
                         note=h["note"], rule=h["id"])
        else:
            problems.append(f"{directory}: unknown status '{status}' for {row['set']}/{row['test']}")
            t["cause"] = "?"
        run.tests.append(t)
    return run


# ----------------------------------------------------------------------------- numbers

def counts(tests):
    c = collections.Counter(t["cause"] for t in tests)
    return c


def headline(c):
    total = sum(c.values())
    na = c["NOT-APPLICABLE"]
    inscope = total - na
    passing = c["PASS"]
    optional = c["UNSUPPORTED-OPTIONAL"]
    required = inscope - optional
    fair = required - c["ENVIRONMENT"] - c["TEST-OR-SPEC-DISAGREEMENT"] - c["TIMEOUT/LOAD"]
    return dict(total=total, na=na, inscope=inscope, passing=passing, optional=optional, required=required, fair=fair)


def category_table(run):
    out = []
    areas = []
    for r in categories:
        if r["suite"] == run.suite and r["area"] not in areas:
            areas.append(r["area"])
    cats = {}
    for r in categories:
        if r["suite"] == run.suite:
            cats.setdefault(r["area"], [])
            if r["category"] not in cats[r["area"]]:
                cats[r["area"]].append(r["category"])
    by = collections.defaultdict(list)
    for t in run.tests:
        by[(t["area"], t["category"])].append(t)
    head = ("| Category | Tests | N/A | In scope | Passing | Pass rate (in scope) | Pass rate (required) | Incorrect | Mandatory missing | "
            "Optional unsupported | Test/spec | Environment | Timeout/load |")
    sep = "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"

    def line(name, c, bold=False):
        h = headline(c)
        cells = [name, h["total"], h["na"], h["inscope"], h["passing"], pct(h["passing"], h["inscope"]),
                 pct(h["passing"], h["required"]), c["INCORRECT-IMPLEMENTATION"], c["UNSUPPORTED-MANDATORY"],
                 c["UNSUPPORTED-OPTIONAL"], c["TEST-OR-SPEC-DISAGREEMENT"], c["ENVIRONMENT"], c["TIMEOUT/LOAD"]]
        cells = [str(x) for x in cells]
        if bold:
            cells = [f"**{x}**" for x in cells]
        return "| " + " | ".join(esc(x) for x in cells) + " |"

    out.append(head)
    out.append(sep)
    for a in areas:
        ac = collections.Counter()
        for cat in cats[a]:
            ac.update(counts(by.get((a, cat), [])))
        if not sum(ac.values()):
            continue
        out.append(line(a, ac, True))
        for cat in cats[a]:
            ts = by.get((a, cat), [])
            if ts:
                out.append(line("&nbsp;&nbsp;" + cat, counts(ts)))
    out.append(line("All categories", counts(run.tests), True))
    return out


def clusters(run, cause):
    d = collections.OrderedDict()
    for t in sorted(run.tests, key=lambda x: (x["set"], x["test"])):
        if t["cause"] == cause:
            d.setdefault(t["cluster"], []).append(t)
    return sorted(d.items(), key=lambda kv: (-len(kv[1]), kv[0]))


def build(root):
    runs = []
    for key, title, suite, level, directory, optional in RUNS:
        runs.append(load_run(key, title, suite, level, directory, root))
    if problems:
        return None, runs
    L = []
    w = L.append
    w("# Conformance report")
    w("")
    w("Generated by `tools/conformance-report.py` from the runners' `results.csv` files and the classification model in "
      "`tools/conformance/`. Do not edit by hand; see [How to regenerate](#how-to-regenerate). The older per-area reports "
      "([qt3-status.md](qt3-status.md), [xslt-status.md](xslt-status.md)) describe the 2.0 gates only; this document covers "
      "XPath 2.0 and 3.1, XSLT 2.0 and 3.0 (and, when its results exist, the XQuery foundation) in one model.")
    w("")
    w("## Headline")
    w("")
    w("Every test of a suite ends in exactly one class: **passing**, or one cause of non-passing:")
    w("")
    w("| Cause | Meaning |")
    w("| --- | --- |")
    w("| NOT-APPLICABLE | Targets another specification or version (XQuery-only tests in an XPath run, XSLT 3.0-only tests in the 2.0 run, tests for processors that lack a feature this engine has). Removed from every denominator. |")
    w("| UNSUPPORTED-OPTIONAL | Needs an optional feature the engine does not provide (schema awareness, streaming, XML 1.1, XSD 1.1, static typing, ...). The feature table below gives the specification's wording. |")
    w("| UNSUPPORTED-MANDATORY | A required feature is missing or reported as not implemented. This is the defect backlog for missing features. |")
    w("| INCORRECT-IMPLEMENTATION | The engine runs the test and gets it wrong. Grouped by root-cause cluster below. |")
    w("| TEST-OR-SPEC-DISAGREEMENT | The test, its catalog metadata or the specification is at fault (evidence in the cluster note). |")
    w("| ENVIRONMENT | The runner or its environment cannot judge the test (assertion kind, network, collection resolver, Unicode data version, runner profile). |")
    w("| TIMEOUT/LOAD | Quarantined, or a genuine timeout whose verdict depends on machine load (a timeout is reclassified when the test passes alone with a longer timeout). |")
    w("")
    w("Definitions (exact):")
    w("")
    w("- **In scope** = all tests of the run minus NOT-APPLICABLE.")
    w("- **Required population** = in scope minus UNSUPPORTED-OPTIONAL: everything the specification demands of a processor that is not schema-aware, does not stream and does not implement the other optional features. ENVIRONMENT, TEST-OR-SPEC-DISAGREEMENT and TIMEOUT/LOAD tests stay in it (strict).")
    w("- **Pass rate, required (strict)** = passing / required population.")
    w("- **Pass rate, required (judgeable)** = passing / (required population minus ENVIRONMENT, TEST-OR-SPEC-DISAGREEMENT and TIMEOUT/LOAD): the tests on which the engine can be fairly judged.")
    w("- **Pass rate, including optional** = passing / in scope: optional-feature tests the engine does not support count as misses.")
    w("- A passing test counts as passing in every rate, also when it needs an optional feature the engine does have (namespace axis: implementation-defined in XPath 3.1 section 3.3.2.1 when XPath 1.0 compatibility mode is off; serialization: XSLT 3.0 section 27.3; higher-order functions: optional in XSLT 3.0 section 27.8, but part of XPath 3.1 itself). Streaming tests that pass run the stylesheet in memory: that says the stylesheet works, not that the engine streams.")
    w("")
    w("| Run | Tests | N/A | In scope | Passing | Required (strict) | Required (judgeable) | Including optional |")
    w("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    for run in runs:
        if not run.present:
            w(f"| {run.title} | not run | | | | | | |")
            continue
        h = headline(counts(run.tests))
        w(f"| {run.title} | {h['total']} | {h['na']} | {h['inscope']} | {h['passing']} | "
          f"{pct(h['passing'], h['required'])} ({h['passing']} / {h['required']}) | "
          f"{pct(h['passing'], h['fair'])} ({h['passing']} / {h['fair']}) | "
          f"{pct(h['passing'], h['inscope'])} ({h['passing']} / {h['inscope']}) |")
    w("")
    byk = {r.key: r for r in runs}
    for a, b, title in (("xs20", "xs20u", "XSLT 2.0 total (default run + `misc/unicode-90`)"),
                        ("xs30", "xs30u", "XSLT 3.0 total (default run + `misc/unicode-90`)")):
        if byk[a].present and byk[b].present:
            h = headline(counts(byk[a].tests + byk[b].tests))
            w(f"| {title} | {h['total']} | {h['na']} | {h['inscope']} | {h['passing']} | "
              f"{pct(h['passing'], h['required'])} ({h['passing']} / {h['required']}) | "
              f"{pct(h['passing'], h['fair'])} ({h['passing']} / {h['fair']}) | "
              f"{pct(h['passing'], h['inscope'])} ({h['passing']} / {h['inscope']}) |")
    w("")
    w("The default XSLT runs exclude the heavy set `misc/unicode-90` (1,460 generated tests, documents of 6 to 54 MB), exactly as the baselines (`tools/XsltRunner/baseline.json`, `baseline-30.json`) do, so their rows are comparable with the baseline gates. The set is judged by its own line (`xs20u`, `xs30u`) from the dedicated run stored in `tools/conformance/unicode90.csv`; the totals are listed separately.")
    w("")
    w("How the `misc/unicode-90` verdicts were obtained: `XsltRunner --xslt 30 --set \"misc/unicode-90\" --timeout-ms 30000 --heavy-timeout-ms 30000`, one run of 2,252 s on a machine saturated by other jobs (started 2026-11-12 23:27), then the 16 `Ll` tests that had timed out and all 38 `C` tests re-run alone with 240 s and 120 s timeouts (the `Ll` timeouts all passed, 4 of the 20 `C` timeouts passed, 16 timed out again). The run at level 2.0 did not finish in 42 minutes and was stopped, so level 2.0 reuses the level-30 verdicts of the same tests (`xs20u` equals `xs30u`). The other 291 timeouts of the 30 s run were not re-run: they stay TIMEOUT/LOAD (verdict open, not an engine defect), as do the 16 genuine `C` timeouts; the judgeable rate leaves all 307 out.")
    w("")
    w("Non-passing tests in scope, by cause:")
    w("")
    w("| Run | " + " | ".join(SHORT[c] for c in CAUSES[:-1]) + " |")
    w("| --- | " + " | ".join("---:" for _ in CAUSES[:-1]) + " |")
    for run in runs:
        if run.present:
            c = counts(run.tests)
            w(f"| {run.title} | " + " | ".join(str(c[x]) for x in CAUSES[:-1]) + " |")
    w("")

    # ------------------------------------------------------------------ per specification
    w("## Pass rates by feature category")
    w("")
    w("One table per run. Categories group the QT3 test sets (`prod-*` by grammar production family, `fn-*` by the F&O function sections, `op-*` by operator family) and the XSLT test sets (by instruction, declaration, function, expression, type, serialization, streaming); the mapping is `tools/conformance/categories.csv`. Columns after the pass rates count the in-scope non-passing tests by cause; N/A tests are excluded from every rate.")
    w("")
    for run in runs:
        w(f"### {run.title}")
        w("")
        if not run.present:
            w(f"No results in `{run.dir}/` when this report was generated. Produce them with the runner command in "
              f"[testing.md](testing.md) (`Qt3Runner --xquery 31 --out {run.dir}`) and regenerate.")
            w("")
            continue
        L.extend(category_table(run))
        w("")
        if run.suite == "xslt" and run.level == "30":
            w("Streaming rows: a passing test ran in memory (bucket G) or passed its streamability-error check (bucket H); neither claims bounded-memory execution. See [streaming-analysis.md](streaming-analysis.md).")
            w("")

    # ------------------------------------------------------------------ optional features
    w("## Unsupported optional features")
    w("")
    w("Tests gated by each optional feature the engine does not provide, per run (a test that needs two features counts under both; the specification's wording is paraphrased, with the section named). Features are the `features` of the UNSUPPORTED-OPTIONAL rules in `classification.csv` and `failures.csv`.")
    w("")
    present = [r for r in runs if r.present]
    fc = {f: collections.Counter() for f in features}
    for run in present:
        for t in run.tests:
            if t["cause"] == "UNSUPPORTED-OPTIONAL":
                for f in t["features"]:
                    fc[f][run.key] += 1
    w("| Feature | " + " | ".join(r.key for r in present) + " | Specification | Wording |")
    w("| --- | " + " | ".join("---:" for _ in present) + " | --- | --- |")
    keyed = [f for f in features if any(fc[f].values())]
    keyed.sort(key=lambda f: (-sum(fc[f][r.key] for r in present if r.key != "xq31"), f))
    for f in keyed:
        feat = features[f]
        w(f"| {esc(feat['name'])} | " + " | ".join(str(fc[f][r.key]) for r in present) + f" | {esc(feat['optional_in'])} | {esc(feat['spec_wording'])} |")
    w("")
    w("Run keys: " + ", ".join(f"`{r.key}` = {r.title}" for r in present) + ".")
    w("")
    lone = collections.Counter()
    for run in present:
        for t in run.tests:
            if t["cause"] == "UNSUPPORTED-OPTIONAL" and len(t["features"]) == 1:
                lone[(run.key, t["features"][0])] += 1
    w("### Optional-feature tests by run and reason")
    w("")
    w("| Run | Reason | Tests |")
    w("| --- | --- | ---: |")
    for run in present:
        d = collections.Counter(t["subcause"] for t in run.tests if t["cause"] == "UNSUPPORTED-OPTIONAL")
        for k in sorted(d, key=lambda x: (-d[x], x)):
            w(f"| {run.key} | {esc(k)} | {d[k]} |")
    w("")

    # ------------------------------------------------------------------ defect backlog
    w("## Defect backlog")
    w("")
    w("### Incorrect implementation: failing clusters")
    w("")
    w("The engine runs these tests and gets them wrong, grouped by root-cause cluster (`failures.csv`; a failing test without an entry stops the report).")
    w("")
    total_inc = 0
    w("| Run | Cluster | Tests | Examples |")
    w("| --- | --- | ---: | --- |")
    allc = []
    for run in present:
        for name, ts in clusters(run, "INCORRECT-IMPLEMENTATION"):
            allc.append((run, name, ts))
    for run, name, ts in sorted(allc, key=lambda x: (-len(x[2]), x[0].key, x[1])):
        total_inc += len(ts)
        ex = ", ".join(f"{t['set']}/{t['test']}" for t in ts[:4]) + (" ..." if len(ts) > 4 else "")
        w(f"| {run.key} | {esc(name)} | {len(ts)} | {esc(ex)} |")
    if not allc:
        w("| | none | 0 | |")
    w("")
    w(f"Total in INCORRECT-IMPLEMENTATION: {total_inc}.")
    w("")
    if allc:
        w("Every test of these clusters, with the one-line cause where known:")
        w("")
        w("| Run | Cluster | Test | Cause |")
        w("| --- | --- | --- | --- |")
        for run, name, ts in sorted(allc, key=lambda x: (-len(x[2]), x[0].key, x[1])):
            for t in ts:
                w(f"| {run.key} | {esc(name)} | {esc(t['set'] + '/' + t['test'])} | {esc(t['note'])} |")
        w("")
    w("### Unsupported mandatory features")
    w("")
    mand = []
    for run in present:
        for name, ts in clusters(run, "UNSUPPORTED-MANDATORY"):
            mand.append((run, name, ts))
    if mand:
        w("| Run | Cluster | Tests | Examples |")
        w("| --- | --- | ---: | --- |")
        for run, name, ts in mand:
            ex = ", ".join(f"{t['set']}/{t['test']}" for t in ts[:4])
            w(f"| {run.key} | {esc(name)} | {len(ts)} | {esc(ex)} |")
    else:
        w("None: no skipped or failing test in these runs is classified as a missing required feature. A failing test whose message says `not implemented` is classified here automatically.")
    w("")

    # ------------------------------------------------------------------ other causes
    w("## Other non-passing tests")
    w("")
    for cause, blurb in (("TEST-OR-SPEC-DISAGREEMENT", "The test, its catalog metadata or the specification is at fault. Evidence per entry: the note, or `tools/XsltRunner/known-failures.csv` for the XSLT entries."),
                         ("ENVIRONMENT", "The runner or environment cannot judge the test."),
                         ("TIMEOUT/LOAD", "Verdict depends on machine load or the test is quarantined or excluded.")):
        w(f"### {cause}")
        w("")
        w(blurb)
        w("")
        w("| Run | Reason | Tests | Note |")
        w("| --- | --- | ---: | --- |")
        rows = []
        for run in present:
            d = collections.OrderedDict()
            for t in run.tests:
                if t["cause"] == cause:
                    d.setdefault(t["cluster"] or t["subcause"], []).append(t)
            for k, ts in d.items():
                rows.append((run.key, k, len(ts), ts[0]["note"], ts))
        for key, k, n, note, ts in sorted(rows, key=lambda x: (x[0], -x[2], x[1])):
            w(f"| {key} | {esc(k)} | {n} | {esc(note)} |")
        if not rows:
            w("| | none | 0 | |")
        w("")
    w("### NOT-APPLICABLE")
    w("")
    w("| Run | Reason | Tests |")
    w("| --- | --- | ---: |")
    for run in present:
        d = collections.Counter(t["subcause"] for t in run.tests if t["cause"] == "NOT-APPLICABLE")
        for k in sorted(d, key=lambda x: (-d[x], x)):
            w(f"| {run.key} | {esc(k)} | {d[k]} |")
    w("")

    # ------------------------------------------------------------------ supplementary
    w("## Supplementary measurements (not in `results.csv`)")
    w("")
    w("Measured by runs that are off by default; they are not part of any rate above.")
    w("")
    w("| Suite | Measurement | Tests | Passing | Disagreeing with the specification | Source |")
    w("| --- | --- | ---: | ---: | ---: | --- |")
    for r in supplementary:
        w(f"| {esc(r['suite'])} | {esc(r['measurement'])} | {r['tests']} | {r['passing']} | {r['disagreeing']} ({r['cause']}) | {esc(r['source'])} |")
    w("")

    # ------------------------------------------------------------------ method
    w("## How to regenerate")
    w("")
    w("```")
    w("python -I tools/conformance-report.py                       # writes docs/conformance.md")
    w("python -I tools/conformance-report.py --check               # verifies the document is current")
    w("python -I tools/conformance-report.py --results-root DIR     # results directories live elsewhere (a git worktree)")
    w("```")
    w("")
    w("Fresh `results.csv` files come from the runner commands in [testing.md](testing.md) (`Qt3Runner --out qt3-results`, `Qt3Runner --xpath 31 --out qt3-results-31`, `XsltRunner --out xslt-results --exclude-set \"misc/unicode-90\"`, `XsltRunner --xslt 30 --out xslt-results-30 --exclude-set \"misc/unicode-90\"`, optionally `Qt3Runner --xquery 31 --out qt3-results-xq31`). The generator never runs a runner. The output has no dates or paths, so the same inputs give identical output.")
    w("")
    w("The model, all in `tools/conformance/`:")
    w("")
    w("| File | Content |")
    w("| --- | --- |")
    w("| `classification.csv` | Automatic rules: a skip reason (regular expression over the runner's skip detail, per suite and level) or a failure status maps to exactly one cause, sub-cause and optional features. A reason that no rule or two rules match stops the report. |")
    w("| `failures.csv` | Hand-maintained: a failing test (glob over `set/test`) maps to a cause and a root-cause cluster with a one-line note; `@known:<category>` rows map the categories of `tools/XsltRunner/known-failures.csv`. A failing test without a row stops the report. |")
    w("| `categories.csv` | Test-set name (regular expression) to specification area and feature category. |")
    w("| `features.csv` | The optional features with the specification's wording. |")
    w("| `supplementary.csv` | Measurements outside `results.csv` (sweep-and-posture). |")
    w("| `unicode90.csv` | The `results.csv` rows of the dedicated `misc/unicode-90` run (detail text shortened); replaces the excluded rows of the default XSLT runs. |")
    w("")
    w("Inputs of this report:")
    w("")
    w("| Results directory | Tests |")
    w("| --- | ---: |")
    for run in runs:
        w(f"| `{'tools/conformance/' + run.dir[1:] if run.unicode else run.dir}` | {len(run.tests) if run.present else 'absent'} |")
    w("")
    return "\n".join(L) + "\n", runs


def main():
    args = sys.argv[1:]
    root = "."
    out = os.path.join(ROOT, "docs", "conformance.md")
    check = False
    while args:
        a = args.pop(0)
        if a == "--results-root":
            root = args.pop(0)
        elif a == "--out":
            out = args.pop(0)
        elif a == "--check":
            check = True
        else:
            sys.exit(f"unknown argument {a}")
    text, runs = build(root)
    uniq = []
    for p in problems:
        if p and p not in uniq:
            uniq.append(p)
    if uniq:
        print("conformance-report: unmapped or ambiguous entries (fix tools/conformance/*.csv):", file=sys.stderr)
        for p in uniq:
            print("  " + p, file=sys.stderr)
        sys.exit(2)
    if check:
        cur = open(out, encoding="utf-8", newline="").read() if os.path.exists(out) else ""
        if cur.replace("\r\n", "\n") != text:
            print(f"{out} is stale: run python -I tools/conformance-report.py", file=sys.stderr)
            sys.exit(1)
        print("up to date")
        return
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(f"wrote {out}")


main()
