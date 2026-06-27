# Third-party notices

> **DRAFT: owner to review legal wording.** This file only records the origin of third-party-derived data and the license names and URLs as publicly documented by their publishers. It makes no legal conclusion; the owner must decide the final notice text and whether the listed licenses require anything further (attribution text, copy of the license, etc.).

The Xslt libraries themselves are licensed under the EULA in `docs/EULA.md` (`EULA.md` in the NuGet packages). The items below are not covered by that EULA; they are derived from third-party material.

## 1. Unicode Character Database (category data)

| | |
| --- | --- |
| File | `src/Xslt.XPath/Functions/UnicodeCategoryData.cs` (generated, `internal`) |
| Source | `UnicodeData.txt` of the Unicode Character Database |
| Version | Unicode 9.0.0 (stated in the generated file header; generator `tools/gen-unicode-categories.py` is not present in the repository at the time of writing) |
| Used for | General category code point ranges for regular-expression category escapes (`\p{..}`); pinned to Unicode 9.0 on purpose, as the W3C regex tests expect |
| Publisher | Unicode, Inc. |
| License as publicly documented | Unicode Terms of Use / Unicode License v3 (data files and software): https://www.unicode.org/copyright.html and https://www.unicode.org/license.txt |
| To verify | The exact copyright header of the original `UnicodeData.txt` 9.0.0 (Unicode 9.0 era files carry "Copyright (c) 1991-2016 Unicode, Inc.") |

## 2. Unicode SpecialCasing (full case mapping)

| | |
| --- | --- |
| File | `src/Xslt.XPath/Functions/FullCaseMapping.cs` (`internal`) |
| Source | `SpecialCasing.txt` of the Unicode Character Database, unconditional one-to-many entries |
| Version | The source comment says "ucd/latest" without a version number; the owner should record the exact Unicode version used |
| Used for | `fn:upper-case` and `fn:lower-case` multi-character mappings |
| Publisher | Unicode, Inc. |
| License as publicly documented | Unicode Terms of Use / Unicode License v3: https://www.unicode.org/copyright.html and https://www.unicode.org/license.txt |

## 3. XPath and XQuery Functions and Operators 3.1 signatures

| | |
| --- | --- |
| File | `src/Xslt.XPath/Functions/Signatures/SignatureData.cs` (`internal`) |
| Source | W3C Recommendation "XPath and XQuery Functions and Operators 3.1" (21 March 2017), https://www.w3.org/TR/xpath-functions-31/ |
| Content | Function names and parameter and result types transcribed into a compact notation |
| Publisher | World Wide Web Consortium (W3C) |
| License as publicly documented | W3C Software and Document License: https://www.w3.org/copyright/software-license-2023/ (older version: https://www.w3.org/Consortium/Legal/2015/doc-license) |

## 4. W3C conformance test suites (not bundled)

The W3C test suites (QT3 `qt3tests`, `xslt30-test`) are **not** included in the repository or the packages. Only derived artifacts are kept: lists of passing test names (baselines in `tools/Qt3Runner` and `tools/XsltRunner`) and generated status reports in `docs/`.

| | |
| --- | --- |
| Sources | https://github.com/w3c/qt3tests and https://github.com/w3c/xslt30-test |
| Publisher | W3C and contributors |
| License as publicly documented | W3C Software and Document License: https://www.w3.org/copyright/software-license-2023/ ; W3C test suite licensing: https://www.w3.org/copyright/test-suites-licenses/ (the owner should confirm which license applies to each suite) |

## 5. Specifications implemented

The implementation follows the W3C specifications for XPath, XSLT, F&O, XDM and Serialization; no specification text is bundled in the packages except as stated in section 3.

## Open points for the owner

- Choose the final attribution and license text for items 1 to 3 (copies of the Unicode and W3C license texts, copyright lines).
- Record the exact Unicode version of the SpecialCasing data.
- Decide whether the generator script for `UnicodeCategoryData.cs` should be added to the repository.
- Confirm the license of each W3C test suite for the derived baselines.
