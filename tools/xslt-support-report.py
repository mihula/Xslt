#!/usr/bin/env python3
"""Regenerates the "documented failures" part of docs/xslt-support.md.

Reads the runner's results.csv and tools/XsltRunner/known-failures.csv (one row per failing test, or a glob such as
``regex-classes/*``: ``set/test,category,reason``) and rewrites the text between the markers

    <!-- BEGIN documented-failures -->  ...  <!-- END documented-failures -->

of the support document. Standard library only.

Usage (from the repository root, after the runner has written xslt-results/results.csv):

    python -I tools/xslt-support-report.py                 # rewrite docs/xslt-support.md
    python -I tools/xslt-support-report.py --check         # do not write; exit 1 if the document is out of date

The script exits with status 2 and lists the tests when a failing bucket A test has no entry in known-failures.csv, so a new failure
cannot go unnoticed. Entries of tests that pass now are reported on stderr (remove them) but are not an error.
"""
import argparse
import collections
import csv
import fnmatch
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

CATEGORIES = [
    ("engine-bug", "Engine bug", "The engine deviates from the specification."),
    ("engine-limit", "Documented engine limit", "A known, documented limitation (see the sections above)."),
    ("needs-xslt30", "Needs XSLT 3.0", "The test is marked XSLT 2.0-compatible but uses an XSLT 3.0 or XPath 3.0 feature in the stylesheet."),
    ("xpath30-assertion", "XPath 3.0 syntax in assertions", "The result is fine as far as the runner can tell, but the assertion uses XPath 3.0 syntax that the XPath 2.0 engine used for assertions rejects."),
    ("unicode-version", "Unicode data version", "The expected result depends on the category data of an older Unicode version than the pinned Unicode 9.0 (a processor has one Unicode version)."),
    ("spec-ambiguity", "Spec erratum, ambiguity or 2.0/3.0 policy", "The specification text or an erratum leaves room, or the test expects 2.0-only behaviour where the engine deliberately follows XSLT 3.0 (see xslt-architecture.md); the engine chose one reading."),
    ("test-data", "Test data issue", "The expected result cannot be produced by a conformant processor, or the test depends on something outside the suite."),
]
CAT_NAMES = {c: n for c, n, _ in CATEGORIES}

SKIP_KINDS = [
    ("dependency:", "Optional dependency not applicable", "The test requires an optional feature the engine lacks, or requires one the engine has to be absent (value-aware rules in `SupportTable`)."),
    ("env: environment imports a schema", "Schema import in the environment", "Schema awareness is out of scope."),
    ("env: packages", "Packages", "`xsl:package` is XSLT 3.0."),
    ("skip-list:", "Quarantined (skip list)", "Kills or stalls the worker; see `tools/XsltRunner/skiplist.txt`."),
    ("excluded:", "Not run in this measurement", "Excluded with `--exclude-set` (the heavy `misc/unicode-90` set)."),
    ("unsupported-assert:", "Assertion kind not implemented", "The runner cannot evaluate the assertion."),
    ("env:", "Environment the runner cannot set up", "See the detail text."),
]


def load_known(path):
    entries = []
    with open(path, encoding="utf-8", newline="") as f:
        for row in csv.DictReader(f):
            if None in row:
                sys.exit("known-failures.csv: more than three fields for %s (quote a reason that contains commas)" % row["test"])
            if row["category"] not in CAT_NAMES:
                sys.exit("known-failures.csv: unknown category %r for %s" % (row["category"], row["test"]))
            entries.append((row["test"], row["category"], row["reason"]))
    return entries


def md(text):
    """Escapes table pipes and angle brackets outside `code` spans so that raw markup in a reason survives rendering."""
    parts = text.split("`")
    for i in range(0, len(parts), 2):
        parts[i] = parts[i].replace("|", "\\|").replace("<", "&lt;").replace(">", "&gt;")
    return "`".join(parts)


NEEDED = [
    ("dependency: maximum_number_of_decimal_digits", "More decimal digits than the 28 of `System.Decimal` (the engine's `xs:decimal`)."),
    ("dependency: available_documents", "Network access to www.w3.org, or a local mirror of the page the test names."),
    ("dependency: disabling_output_escaping (absent required)", "Optional in XSLT 2.0 (section 20.2): these tests check the recoverable error XTRE1620/XTRE1630 of a processor that does not support `disable-output-escaping`. The engine supports it (and passes the tests that need it), so they do not apply."),
    ("dependency: backwards_compatibility (absent required)", "Backwards-compatible mode (`version=\"1.0\"`) is required by XSLT 2.0 and implemented; `system-property('xsl:supports-backwards-compatibility')` answers `yes`. The test targets a processor without it, so it does not apply."),
    ("dependency: ignore_doc_failure (absent required)", "The engine recovers from an unreadable document (the `ignore_doc_failure` test passes), so the test that expects the error does not apply."),
    ("dependency: year_component_values", "The engine supports negative years and years above 9999; the test targets a processor that does not, so it does not apply."),
    ("(absent required)", "An engine configuration without that feature (the test requires its absence); the engine always has it, so the test does not apply."),
    ("env: packages", "Packages are XSLT 3.0: the test runs at the XSLT 3.0 level (`--xslt 30`)."),
    ("env: environment imports a schema", "Schema awareness (out of scope)."),
    ("env: source select did not yield", "A source `select` that yields a document: the XPath 3.0 function `parse-xml`, or a special case in the runner."),
    ("env: environment expression", "A source `select` that the engine's XPath 2.0 can evaluate (this one uses XPath 3.0, for example `parse-xml`)."),
    ("skip-list:", "A faster translation of huge Unicode character classes; then remove the line from `skiplist.txt`."),
    ("unsupported-assert:", "The runner has to implement the assertion kind."),
]


def needed(detail):
    for marker, text in NEEDED:
        if marker in detail:
            return text
    return ""


def lookup(entries, key):
    for pattern, category, reason in entries:
        if pattern == key or ("*" in pattern or "?" in pattern) and fnmatch.fnmatchcase(key, pattern):
            return category, reason
    return None


def skip_kind(detail):
    for prefix, name, _ in SKIP_KINDS:
        if detail.startswith(prefix):
            return name
    return "Other"


def build(results_path, known_path):
    rows = list(csv.DictReader(open(results_path, encoding="utf-8", newline="")))
    known = load_known(known_path)
    failing = [r for r in rows if r["status"] == "fail"]
    skipped = [r for r in rows if r["status"] == "skip" and not r["detail"].startswith("bucket ")]
    passing = sum(1 for r in rows if r["status"] == "pass")

    by_cat = collections.defaultdict(list)
    unclassified = []
    for r in failing:
        key = r["set"] + "/" + r["test"]
        hit = lookup(known, key)
        if hit is None:
            unclassified.append(key)
            continue
        by_cat[hit[0]].append((key, hit[1]))
    stale = [e[0] for e in known if not any(
        (r["set"] + "/" + r["test"] == e[0]) or (("*" in e[0] or "?" in e[0]) and fnmatch.fnmatchcase(r["set"] + "/" + r["test"], e[0])) for r in failing)]

    skip_by_kind = collections.defaultdict(list)
    for r in skipped:
        skip_by_kind[skip_kind(r["detail"])].append(r)

    out = []
    w = out.append
    w("Generated by `tools/xslt-support-report.py` from `xslt-results/results.csv` and `tools/XsltRunner/known-failures.csv`. Do not edit by hand.")
    w("")
    w("In this measurement %d tests pass, %d bucket A tests fail and %d bucket A tests are not run." % (passing, len(failing), len(skipped)))
    w("")
    w("### Failing tests by reason category")
    w("")
    w("| Category | Failing tests | Meaning |")
    w("| --- | --: | --- |")
    for code, name, meaning in CATEGORIES:
        w("| %s | %d | %s |" % (name, len(by_cat.get(code, [])), meaning))
    w("| **Total** | **%d** | |" % (len(failing) - len(unclassified)))
    if unclassified:
        w("| *Unclassified* | %d | add them to `known-failures.csv` |" % len(unclassified))
    w("")
    w("### Bucket A tests that are not run")
    w("")
    w("| Reason | Tests | Meaning |")
    w("| --- | --: | --- |")
    for _, name, meaning in SKIP_KINDS:
        if name in skip_by_kind:
            w("| %s | %d | %s |" % (name, len(skip_by_kind[name]), meaning))
    w("")
    for _, name, _ in SKIP_KINDS:
        rs = skip_by_kind.get(name)
        if not rs or name.startswith("Not run"):
            continue
        w("**%s**" % name)
        w("")
        w("| Test | Detail | Needed to run it |")
        w("| --- | --- | --- |")
        for r in sorted(rs, key=lambda r: (r["set"], r["test"])):
            w("| `%s/%s` | %s | %s |" % (r["set"], r["test"], md(r["detail"]), needed(r["detail"])))
        w("")
    w("### Every failing test")
    w("")
    w("The expected assertion and the actual outcome come from the runner; the reason is the first-pass classification in `known-failures.csv`.")
    w("")
    for code, name, _ in CATEGORIES:
        items = sorted(by_cat.get(code, []))
        if not items:
            continue
        w("#### %s (%d)" % (name, len(items)))
        w("")
        if code == "unicode-version":
            groups = collections.defaultdict(list)
            for key, reason in items:
                groups[reason].append(key.split("/", 1)[1])
            for reason, tests in groups.items():
                w("- %s: %s" % (md(reason), ", ".join("`%s`" % t for t in tests)))
            w("")
            continue
        w("| Test | Reason |")
        w("| --- | --- |")
        for key, reason in items:
            w("| `%s` | %s |" % (key, md(reason)))
        w("")
    return "\n".join(out).rstrip() + "\n", unclassified, stale


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--results", default=os.path.join(ROOT, "xslt-results", "results.csv"))
    ap.add_argument("--known", default=os.path.join(ROOT, "tools", "XsltRunner", "known-failures.csv"))
    ap.add_argument("--doc", default=os.path.join(ROOT, "docs", "xslt-support.md"))
    ap.add_argument("--check", action="store_true", help="do not write; exit 1 if the document would change")
    ap.add_argument("--prune", action="store_true", help="remove the entries of known-failures.csv whose tests no longer fail")
    a = ap.parse_args()

    text, unclassified, stale = build(a.results, a.known)
    begin, end = "<!-- BEGIN documented-failures -->", "<!-- END documented-failures -->"
    doc = open(a.doc, encoding="utf-8", newline="").read()
    nl = "\r\n" if "\r\n" in doc else "\n"
    doc = doc.replace("\r\n", "\n")
    if begin not in doc or end not in doc:
        sys.exit("%s: markers %s / %s not found" % (a.doc, begin, end))
    head, rest = doc.split(begin, 1)
    _, tail = rest.split(end, 1)
    new = head + begin + "\n\n" + text + "\n" + end + tail

    if a.prune and stale:
        with open(a.known, encoding="utf-8", newline="") as f:
            lines = f.read().splitlines(keepends=True)
        gone = set(stale)
        kept = [ln for ln in lines if ln.split(",", 1)[0] not in gone]
        with open(a.known, "w", encoding="utf-8", newline="") as f:
            f.writelines(kept)
        print("pruned %d entries from %s" % (len(lines) - len(kept), a.known))
        stale = []
    for k in stale:
        print("note: known-failures.csv entry no longer fails: " + k + " (run with --prune to remove)", file=sys.stderr)
    if unclassified:
        print("error: failing tests without an entry in known-failures.csv:", file=sys.stderr)
        for k in unclassified:
            print("  " + k, file=sys.stderr)
    if a.check:
        if new != doc:
            print("docs/xslt-support.md is out of date", file=sys.stderr)
            return 1
    elif new != doc:
        with open(a.doc, "w", encoding="utf-8", newline="") as f:
            f.write(new.replace("\n", nl))
        print("wrote " + a.doc)
    return 2 if unclassified else 0


if __name__ == "__main__":
    sys.exit(main())
