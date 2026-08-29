"""Generate a conformance status report (Markdown) from a runner's results.csv. Stdlib only.

Usage (from the repository root):

    # QT3 (XPath 2.0 / F&O), the default suite -> docs/qt3-status.md
    dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results
    python -I tools/qt3-status.py [qt3-results/results.csv] [docs/qt3-status.md]

    # XSLT (W3C xslt30-test, XSLT 2.0 scope) -> docs/xslt-status.md
    dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results
    python -I tools/qt3-status.py --suite xslt [xslt-results/results.csv] [docs/xslt-status.md]

Every test lands in exactly one of four classes:

  passing        the engine ran the test and the verdict matched
  failing        the engine ran the test and the verdict did not match (a real defect to fix)
  not runnable   skipped because the runner/engine cannot run it today but it is in scope
                 (unsupported feature, environment the runner cannot build, assertion kind not implemented,
                 quarantined or deliberately excluded heavy sets)
  out of scope   skipped because it targets another language or version
                 (QT3: XQuery, XPath 3.x, XSD 1.1, ...; XSLT: bucket B schema-aware/streaming/..., C XSLT 3.0 only, D, E)

The XSLT report additionally groups the failures by cause: expected-versus-actual outcome, and the first
construct the engine rejects as "not implemented yet" (an unimplemented instruction, an unknown function).
"""
import collections
import csv
import datetime
import os
import re
import sys

# ----------------------------------------------------------------------------- command line

args = sys.argv[1:]
suite = "qt3"
if "--suite" in args:
    i = args.index("--suite")
    suite = args[i + 1]
    del args[i:i + 2]
if suite not in ("qt3", "xslt"):
    sys.exit(f"unknown suite '{suite}' (qt3 or xslt)")

default_src, default_dst = {"qt3": ("qt3-results/results.csv", "docs/qt3-status.md"),
                            "xslt": ("xslt-results/results.csv", "docs/xslt-status.md")}[suite]
src = args[0] if len(args) > 0 else default_src
dst = args[1] if len(args) > 1 else default_dst

rows = list(csv.DictReader(open(src, encoding="utf-8", newline="")))

# ----------------------------------------------------------------------------- suite-specific classification

# QT3: features that belong to other languages/versions, not to XPath 2.0.
QT3_OUT_OF_SCOPE_FEATURES = {
    "higherOrderFunctions", "serialization", "xsd-version=1.1", "xml-version=1.1",
    "XQUpdate", "moduleImport", "typedData", "collection-stability",
}


def classify_skip(reason: str) -> str:
    if suite == "xslt":
        # The runner prefixes out-of-scope skips with "bucket B/C/D/E: ..."; everything else is runnable in principle.
        return "out of scope" if reason.startswith("bucket ") else "not runnable"
    if reason.startswith("dep:spec="):
        return "out of scope"
    if reason.startswith("dep:xsd-version") or reason.startswith("dep:xml-version"):
        return "out of scope"
    if reason.startswith("dep:feature="):
        return "out of scope" if reason[len("dep:feature="):] in QT3_OUT_OF_SCOPE_FEATURES else "not runnable"
    if reason == "xquery-prolog":
        return "out of scope"
    return "not runnable"  # env:*, unsupported-assert:*, other dependencies, unicode/collation data, ...


def load_xslt_groups() -> dict:
    """Test-set name -> 'group/set' (attr/match, insn/sort, ...) from the survey CSV next to the XSLT runner."""
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "XsltRunner", "applicable-sets.csv")
    groups = {}
    if os.path.exists(path):
        for r in csv.DictReader(open(path, encoding="utf-8", newline="")):
            groups[r["test_set"]] = f"{r['group']}/{r['sub']}"
    return groups


XSLT_GROUPS = load_xslt_groups() if suite == "xslt" else {}


def area(set_name: str) -> str:
    if suite == "xslt":
        return XSLT_GROUPS.get(set_name, "other/" + set_name).split("/")[0]
    return set_name.split("-")[0]


def set_label(set_name: str) -> str:
    return XSLT_GROUPS.get(set_name, set_name) if suite == "xslt" else set_name


def cls(r) -> str:
    if r["status"] == "pass":
        return "passing"
    if r["status"] == "skip":
        return classify_skip(r["detail"])
    return "failing"  # fail / crash / timeout


for r in rows:
    r["_class"] = cls(r)

CLASSES = ["passing", "failing", "not runnable", "out of scope"]
total = collections.Counter(r["_class"] for r in rows)
n = len(rows)
in_scope = total["passing"] + total["failing"] + total["not runnable"]


def pct(a, b):
    return f"{100.0 * a / b:.1f} %" if b else "n/a"


def md(text: str, limit: int = 160) -> str:
    return text.replace("|", "\\|").replace("\n", " ")[:limit]


out = []
w = out.append

# ----------------------------------------------------------------------------- header

if suite == "qt3":
    title, runner, scope_name = "QT3 conformance status", "tools/Qt3Runner", "XPath 2.0"
    meaning_not_runnable = ("in scope for XPath 2.0 but skipped: unsupported feature, environment or assertion kind the runner cannot handle, "
                            "missing Unicode/collation data")
    meaning_oos = "targets another language or version (XQuery, XPath 3.x, XSD 1.1, higher-order functions, ...)"
else:
    title, runner, scope_name = "XSLT conformance status", "tools/XsltRunner", "XSLT 2.0 (bucket A)"
    meaning_not_runnable = ("in scope (bucket A) but skipped: an unsupported dependency, an environment or assertion kind the runner cannot handle, "
                            "a quarantined test (`skiplist.txt`) or a heavy test set excluded from the run")
    meaning_oos = ("not part of XSLT 2.0 for a plain processor: bucket B (needs schema awareness, streaming, higher-order functions, XML 1.1, ...), "
                   "bucket C (XSLT 3.0 only), D (XSLT 1.0 only) or E (contradictory dependencies)")

w(f"# {title}")
w("")
w(f"Generated {datetime.date.today().isoformat()} by `tools/qt3-status.py{' --suite xslt' if suite == 'xslt' else ''}` from `{src}` "
  f"(`{runner}`). Regenerate after every conformance change (commands at the top of the script and in [testing.md](testing.md)). "
  "Do not edit by hand." + (" The XQuery 3.1 level (`Qt3Runner --xquery 31`, 30,329 passes, 8 documented failures) is reported in [conformance.md](conformance.md) and [xquery-support.md](xquery-support.md); this report covers the XPath 2.0 gate only." if suite != "xslt" else ""))
w("")
w(f"Every test falls into exactly one class:")
w("")
w("| Class | Meaning |")
w("| --- | --- |")
w("| **passing** | the engine ran it and the verdict matched |")
w("| **failing** | the engine ran it and the verdict did not match: a real defect (or a feature that is not implemented yet) |")
w(f"| **not runnable** | {meaning_not_runnable} |")
w(f"| **out of scope** | {meaning_oos} |")
w("")
w("## Summary")
w("")
w("| Class | Tests | Share of all |")
w("| --- | --: | --: |")
for c in CLASSES:
    w(f"| {c} | {total[c]} | {pct(total[c], n)} |")
w(f"| **all** | **{n}** | |")
w("")
w(f"{scope_name} scope (passing + failing + not runnable) is **{in_scope}** tests. "
  f"Of those, **{total['passing']}** pass ({pct(total['passing'], in_scope)}), "
  f"**{total['failing']}** fail, **{total['not runnable']}** are not runnable. "
  f"Of the tests the engine can actually run, {pct(total['passing'], total['passing'] + total['failing'])} pass.")
w("")

# ----------------------------------------------------------------------------- by area

w("## By area")
w("")
if suite == "qt3":
    w("Area is the first part of the test-set name (`fn-abs` is area `fn`).")
else:
    w("Area is the first directory of the test set in the catalog (`insn/sort` is area `insn`).")
w("")
w("| Area | Passing | Failing | Not runnable | Out of scope | All |")
w("| --- | --: | --: | --: | --: | --: |")
by_area = collections.defaultdict(collections.Counter)
for r in rows:
    by_area[area(r["set"])][r["_class"]] += 1
for a in sorted(by_area, key=lambda k: -sum(by_area[k].values())):
    c = by_area[a]
    w(f"| {a} | {c['passing']} | {c['failing']} | {c['not runnable']} | {c['out of scope']} | {sum(c.values())} |")
w("")


# ----------------------------------------------------------------------------- failures

def cause(r) -> str:
    """The most specific cause of a failure that can be read from the result row (XSLT report)."""
    detail = r["detail"]
    m = re.search(r"(XTSE\d+): (.+?) (?:is|are) not implemented yet", detail)
    if m:
        return f"{m.group(1)} {m.group(2)} not implemented yet"
    m = re.search(r"Unknown function ([\w:.\-]+#\d+)", detail)
    if m:
        return f"XPST0017 unknown function {m.group(1)}"
    return f"expected {r['expected'] or '?'}, actual {r['actual'] or '?'}"


failing = [r for r in rows if r["_class"] == "failing"]
TOP_BUCKETS = 40

if suite == "qt3":
    w("## Failing tests (run, but wrong result)")
    w("")
    if not failing:
        w("None. Every in-scope test the engine can run passes.")
    else:
        w("| Test | Status | Expected | Actual | Detail |")
        w("| --- | --- | --- | --- | --- |")
        for r in failing:
            w(f"| `{r['set']}/{r['test']}` | {r['status']} | {r['expected']} | {r['actual']} | {md(r['detail'])} |")
    w("")
else:
    w("## Failing tests (run, but wrong result)")
    w("")
    if not failing:
        w("None. Every in-scope test the engine can run passes.")
        w("")
    else:
        # 1. expected versus actual outcome
        w(f"{len(failing)} tests fail. The full list with details is in `results.csv`; the tables below group them by cause.")
        w("")
        w("### Failure buckets by expected versus actual outcome")
        w("")
        w("`expected` is the assertion kind that failed (or `error` for a test that expects an error code), `actual` is `value` (a result was produced), "
          "`error:CODE`, `not-implemented` (the engine rejected a construct it does not implement), `crash: ...` or `timeout`.")
        w("")
        w("| # | Tests | Expected | Actual | Examples |")
        w("| --: | --: | --- | --- | --- |")
        buckets = collections.defaultdict(list)
        for r in failing:
            buckets[(r["expected"], r["actual"])].append(r)
        ordered = sorted(buckets.items(), key=lambda kv: (-len(kv[1]), kv[0]))
        for i, ((exp, act), rs) in enumerate(ordered[:TOP_BUCKETS], 1):
            ex = ", ".join(f"`{r['set']}/{r['test']}`" for r in rs[:3])
            w(f"| {i} | {len(rs)} | {md(exp)} | {md(act, 70)} | {ex} |")
        w("")
        if len(ordered) > TOP_BUCKETS:
            rest = ordered[TOP_BUCKETS:]
            w(f"{len(rest)} smaller buckets ({sum(len(rs) for _, rs in rest)} tests) are not listed.")
            w("")

        # 2. first unimplemented construct
        w("### Failure buckets by first unimplemented construct")
        w("")
        w("The engine rejects constructs it does not implement yet (`XTSE0010 ... not implemented yet`, `XPST0017` for missing XSLT functions). "
          "The first such message of a test is its bucket; a test that fails for another reason is bucketed by expected versus actual outcome. "
          "Each bucket is a work item: implement the construct and the whole bucket moves.")
        w("")
        w("| # | Tests | Cause | Main test sets |")
        w("| --: | --: | --- | --- |")
        by_cause = collections.defaultdict(list)
        for r in failing:
            by_cause[cause(r)].append(r)
        ordered_c = sorted(by_cause.items(), key=lambda kv: (-len(kv[1]), kv[0]))
        for i, (c, rs) in enumerate(ordered_c[:TOP_BUCKETS], 1):
            sets = collections.Counter(set_label(r["set"]) for r in rs).most_common(4)
            w(f"| {i} | {len(rs)} | {md(c, 90)} | {', '.join(f'{s} ({k})' for s, k in sets)} |")
        w("")
        if len(ordered_c) > TOP_BUCKETS:
            rest = ordered_c[TOP_BUCKETS:]
            w(f"{len(rest)} smaller buckets ({sum(len(rs) for _, rs in rest)} tests) are not listed.")
            w("")

        # 3. failing list grouped by actual error
        w("### Failing tests grouped by actual error")
        w("")
        w("Up to 12 test names per group; the complete list is in `results.csv`.")
        w("")
        by_actual = collections.defaultdict(list)
        for r in failing:
            by_actual[r["actual"] if r["actual"].startswith("error:") else r["actual"].split(":")[0] or "?"].append(r)
        for act, rs in sorted(by_actual.items(), key=lambda kv: (-len(kv[1]), kv[0])):
            names = ", ".join(f"`{r['set']}/{r['test']}`" for r in rs[:12])
            more = f", and {len(rs) - 12} more" if len(rs) > 12 else ""
            w(f"- **{act}** ({len(rs)}): {names}{more}")
        w("")

# ----------------------------------------------------------------------------- not runnable

w("## Not runnable (in scope, skipped)")
w("")
nr = [r for r in rows if r["_class"] == "not runnable"]
if not nr:
    w("None.")
else:
    by_reason = collections.defaultdict(list)
    for r in nr:
        # collapse per-file environment messages into one bucket
        reason = r["detail"]
        reason = re.sub(r"^env: cannot load source '.*", "env: cannot load source (malformed or unsupported XML)", reason)
        reason = re.sub(r"^env: cannot load '.*", "env: cannot load a source file", reason)
        reason = re.sub(r"^skip-list: .*", "skip-list: " + (re.sub(r"^skip-list: ", "", reason)[:60]), reason)
        by_reason[reason].append(r)
    w("| Tests | Reason | Test sets (top 5 by count) |")
    w("| --: | --- | --- |")
    for reason, rs in sorted(by_reason.items(), key=lambda kv: -len(kv[1])):
        sets = collections.Counter(set_label(r["set"]) for r in rs).most_common(5)
        w(f"| {len(rs)} | `{md(reason, 100)}` | {', '.join(f'{s} ({c})' for s, c in sets)} |")
w("")

# ----------------------------------------------------------------------------- out of scope

w("## Out of scope" + (" (other languages and versions)" if suite == "qt3" else " (buckets B, C, D, E)"))
w("")
w("| Tests | Reason |")
w("| --: | --- |")
oos = collections.Counter(r["detail"] for r in rows if r["_class"] == "out of scope")
for reason, c in oos.most_common():
    w(f"| {c} | `{md(reason, 100)}` |")
w("")

# ----------------------------------------------------------------------------- per test set

w("## By test set")
w("")
w("Only sets that have at least one in-scope test (passing, failing or not runnable). "
  "Sets with failing or not-runnable tests come first.")
w("")
w("| Test set | Passing | Failing | Not runnable | Out of scope | Pass rate (of in-scope) |")
w("| --- | --: | --: | --: | --: | --: |")
by_set = collections.defaultdict(collections.Counter)
for r in rows:
    by_set[r["set"]][r["_class"]] += 1


def insc(c):
    return c["passing"] + c["failing"] + c["not runnable"]


sets = [s for s in by_set if insc(by_set[s])]
sets.sort(key=lambda s: (by_set[s]["failing"] + by_set[s]["not runnable"] == 0, -(by_set[s]["failing"] + by_set[s]["not runnable"]), s))
for s in sets:
    c = by_set[s]
    w(f"| {set_label(s)} | {c['passing']} | {c['failing']} | {c['not runnable']} | {c['out of scope']} | {pct(c['passing'], insc(c))} |")
w("")
fully_oos = sorted(set_label(s) for s in by_set if not insc(by_set[s]))
w(f"{len(fully_oos)} further test sets contain only out-of-scope tests and are not listed "
  f"(for example: {', '.join(fully_oos[:8])}).")
w("")

open(dst, "w", encoding="utf-8", newline="\n").write("\n".join(out))
print(f"wrote {dst}: {dict(total)}")
