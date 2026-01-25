"""Generate docs/qt3-status.md from a Qt3Runner results.csv.

Usage (from the repository root, stdlib only):

    dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results
    python -I tools/qt3-status.py [qt3-results/results.csv] [docs/qt3-status.md]

Every test lands in exactly one of four classes:

  passing        the engine ran the test and the verdict matched
  failing        the engine ran the test and the verdict did not match (a real defect to fix)
  not runnable   skipped because the runner/engine cannot run it today but it is in scope of XPath 2.0
                 (unsupported feature, environment the runner cannot build, assertion kind not implemented)
  out of scope   skipped because it targets another language or version (XQuery, XPath 3.x, XSD 1.1, ...)
"""
import collections
import csv
import datetime
import re
import sys

src = sys.argv[1] if len(sys.argv) > 1 else "qt3-results/results.csv"
dst = sys.argv[2] if len(sys.argv) > 2 else "docs/qt3-status.md"

rows = list(csv.DictReader(open(src, encoding="utf-8", newline="")))

# Skip-reason classification. The reason text comes from the runner (Applicability.cs / Execution.cs).
OUT_OF_SCOPE_FEATURES = {
    # features that belong to other languages/versions, not to XPath 2.0
    "higherOrderFunctions", "serialization", "xsd-version=1.1", "xml-version=1.1",
    "XQUpdate", "moduleImport", "typedData", "collection-stability",
}


def classify(reason: str) -> str:
    if reason.startswith("dep:spec="):
        return "out of scope"
    if reason.startswith("dep:xsd-version") or reason.startswith("dep:xml-version"):
        return "out of scope"
    if reason.startswith("dep:feature="):
        return "out of scope" if reason[len("dep:feature="):] in OUT_OF_SCOPE_FEATURES else "not runnable"
    if reason == "xquery-prolog":
        return "out of scope"
    return "not runnable"  # env:*, unsupported-assert:*, other dependencies, unicode/collation data, ...


def area(set_name: str) -> str:
    return set_name.split("-")[0]


def cls(r) -> str:
    if r["status"] == "pass":
        return "passing"
    if r["status"] == "skip":
        return classify(r["detail"])
    return "failing"  # fail / crash / timeout


for r in rows:
    r["_class"] = cls(r)

CLASSES = ["passing", "failing", "not runnable", "out of scope"]
total = collections.Counter(r["_class"] for r in rows)
n = len(rows)
in_scope = total["passing"] + total["failing"] + total["not runnable"]


def pct(a, b):
    return f"{100.0 * a / b:.1f} %" if b else "n/a"


out = []
w = out.append
w("# QT3 conformance status")
w("")
w(f"Generated {datetime.date.today().isoformat()} by `tools/qt3-status.py` from `{src}` "
  f"(`tools/Qt3Runner`). Regenerate after every conformance change (commands at the top of the script). "
  "Do not edit by hand.")
w("")
w("Every QT3 test falls into exactly one class:")
w("")
w("| Class | Meaning |")
w("| --- | --- |")
w("| **passing** | the engine ran it and the verdict matched |")
w("| **failing** | the engine ran it and the verdict did not match: a real defect |")
w("| **not runnable** | in scope for XPath 2.0 but skipped: unsupported feature, environment or assertion kind the runner cannot handle, missing Unicode/collation data |")
w("| **out of scope** | targets another language or version (XQuery, XPath 3.x, XSD 1.1, higher-order functions, ...) |")
w("")
w("## Summary")
w("")
w("| Class | Tests | Share of all |")
w("| --- | --: | --: |")
for c in CLASSES:
    w(f"| {c} | {total[c]} | {pct(total[c], n)} |")
w(f"| **all** | **{n}** | |")
w("")
w(f"XPath 2.0 scope (passing + failing + not runnable) is **{in_scope}** tests. "
  f"Of those, **{total['passing']}** pass ({pct(total['passing'], in_scope)}), "
  f"**{total['failing']}** fail, **{total['not runnable']}** are not runnable. "
  f"Of the tests the engine can actually run, {pct(total['passing'], total['passing'] + total['failing'])} pass.")
w("")

# ---- by area
w("## By area")
w("")
w("Area is the first part of the test-set name (`fn-abs` is area `fn`).")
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

# ---- failing tests
w("## Failing tests (run, but wrong result)")
w("")
failing = [r for r in rows if r["_class"] == "failing"]
if not failing:
    w("None. Every in-scope test the engine can run passes.")
else:
    w("| Test | Status | Expected | Actual | Detail |")
    w("| --- | --- | --- | --- | --- |")
    for r in failing:
        d = r["detail"].replace("|", "\\|").replace("\n", " ")[:160]
        w(f"| `{r['set']}/{r['test']}` | {r['status']} | {r['expected']} | {r['actual']} | {d} |")
w("")

# ---- not runnable, by reason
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
        by_reason[reason].append(r)
    w("| Tests | Reason | Test sets (top 5 by count) |")
    w("| --: | --- | --- |")
    for reason, rs in sorted(by_reason.items(), key=lambda kv: -len(kv[1])):
        sets = collections.Counter(r["set"] for r in rs).most_common(5)
        w(f"| {len(rs)} | `{reason}` | {', '.join(f'{s} ({c})' for s, c in sets)} |")
w("")

# ---- out of scope, by reason
w("## Out of scope (other languages and versions)")
w("")
w("| Tests | Reason |")
w("| --: | --- |")
oos = collections.Counter(r["detail"] for r in rows if r["_class"] == "out of scope")
for reason, c in oos.most_common():
    w(f"| {c} | `{reason}` |")
w("")

# ---- per test set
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
def insc(c): return c["passing"] + c["failing"] + c["not runnable"]
sets = [s for s in by_set if insc(by_set[s])]
sets.sort(key=lambda s: (by_set[s]["failing"] + by_set[s]["not runnable"] == 0, -(by_set[s]["failing"] + by_set[s]["not runnable"]), s))
for s in sets:
    c = by_set[s]
    w(f"| {s} | {c['passing']} | {c['failing']} | {c['not runnable']} | {c['out of scope']} | {pct(c['passing'], insc(c))} |")
w("")
fully_oos = sorted(s for s in by_set if not insc(by_set[s]))
w(f"{len(fully_oos)} further test sets contain only out-of-scope tests and are not listed "
  f"(for example: {', '.join(fully_oos[:8])}).")
w("")

open(dst, "w", encoding="utf-8", newline="\n").write("\n".join(out))
print(f"wrote {dst}: {dict(total)}")
