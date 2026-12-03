# Coverage: conversion

The cases in `conversion/*.json` check how a converter turns a 1.x policy document into a 2.x one, as `policies/CONTRACT.conversion.md` defines.
Each section below names an anchor of that contract and the cases that check it; a name ending in `*` stands for every case with that prefix.
Every expected document, difference and refusal reason is written by hand from the cited anchor, never produced by a converter.
The one exception in form is `conv-match-version-exact-256-entries-converts`, whose 256 rules repeat one pattern that a short script wrote; the script is not a converter, and a reader can redo any rule of it by hand.
A case that refuses an input for one broken rule differs in that rule only from a case that converts, which is `conv-input-minimal-converts`, `conv-rule-minimal-converts` or the `*-converts` case next to it.

## Cases by anchor

### §result

- Converted documents compare as JSON values, with list order significant: every `converted` case, and `conv-doc-trusted-sources-every-manager-in-order`, `conv-doc-rules-keep-document-order`, `conv-sel-operations-keep-their-order`, `conv-overlap-pattern-values-differ-in-order-key-dropped`.
- Copies keep exact code points and repeated entries: `conv-doc-rule-reason-code-points-copied`, `conv-doc-metadata-every-key-copied`, `conv-grant-install-location-patterns`, `conv-ver-exact-version-*-copied`.
- The result depends on the input bytes only: every case fixes one result for its input.

### §absent

- `null` means absent for the listed keys: `conv-doc-metadata-null-optional-keys-absent`, `conv-doc-audit-mode-null-no-enforcement`, `conv-doc-rule-reason-null-absent`, `conv-rule-deny-with-null-constraints-converts`, `conv-sel-packages-null-absent`, `conv-ver-null-absent`, `conv-match-version-range-null-bound-converts`, `conv-forbid-deny-null-setting-absent`, `conv-pre-match-null-absent`.
- `null` anywhere else is a wrong type: `conv-input-rules-null`, `conv-input-metadata-null`, `conv-meta-publisher-null`, `conv-enf-default-decision-null`, `conv-rule-enabled-null`, `conv-match-operations-null`, `conv-match-version-range-include-prerelease-null`, `conv-constraints-boolean-null`, `conv-constraints-list-null`.
- An empty list means absent for the listed keys: `conv-sel-empty-lists-absent`, `conv-grant-install-location-patterns-empty-list-absent`.
  `Scopes` in `Match`, whose empty list would give the `Select` a `Scopes` condition with no entry: `conv-sel-scopes-empty-list-absent`, against the control `conv-doc-deny-rule-no-forbids`, whose `Match` has no `Scopes`.
  `AllowedCustomParameters`, `AllowedCustomParameterPatterns` and `DeniedCustomParameters` in `Constraints`, whose empty lists would leave no `CustomParameters` grant or an `Except` with no entry, and no `InstallerArguments` grant: `conv-grant-allowed-parameters-empty-list-absent`, `conv-grant-allowed-parameter-patterns-empty-list-absent`, `conv-grant-denied-parameters-empty-list-absent`, against the control `conv-grant-no-constraints-every-grant`, whose rule has no `Constraints` key.
- An empty list anywhere else is a wrong type or breaks its count: `conv-constraints-empty-list`, `conv-match-packages-exact-empty-list`.
- Rules about present keys apply after the replacements: `conv-match-only-empty-list`, `conv-match-only-null-criterion`, `conv-match-version-range-both-bounds-null`.

### §lengths

- Lengths count code points: `conv-meta-support-url-length-counts-code-points-converts`.
- Entries are distinct by code points, so entries that differ in case are distinct: `conv-match-source-names-differing-in-case-distinct-converts`, `conv-rule-ids-differing-in-case-convert`.

### §input and §document-keys

- Encoding, size, byte order mark, malformed input and repeated keys: `conv-input-*`.
- Required keys, unknown keys and key case: `conv-input-missing-*`, `conv-input-unknown-top-level-key`, `conv-input-2x-key-trusted-sources-unknown`, `conv-input-key-differing-in-case-unknown`, `conv-input-rules-not-a-list`.
- `Rules` may be empty: `conv-input-minimal-converts`.

### §format-version

- 1.x format versions and their bounds: `conv-version-*-converts`.
- Every other value: `conv-version-*-unsupported`.

### §identifiers

- `conv-id-policy-*` for `Metadata.Id` and `conv-id-rule-*` for a rule's `Id`.

### §metadata

- Required keys, unknown keys and types: `conv-meta-missing-*`, `conv-meta-unknown-key`, `conv-id-policy-number`, `conv-meta-description-number`.
- `Publisher`: `conv-meta-publisher-*`.
- `Revision`: `conv-meta-revision-*`.
- Timestamps and the validity window: `conv-meta-published-at-*`, `conv-meta-valid-from-not-a-timestamp`, `conv-meta-window-*`.
- `SupportUrl`: `conv-meta-support-url-*`.

### §enforcement

- `conv-enf-*`.

### §rules

- Keys, types and bounds: `conv-rule-*`.
- Rule ids are unique, with exact characters: `conv-rule-duplicate-id`, `conv-rule-ids-differing-in-case-convert`.
- A Deny rule has no `Constraints`: `conv-rule-deny-with-constraints`, `conv-rule-deny-with-empty-constraints`, with control `conv-rule-deny-with-null-constraints-converts`.

### §match

- At least one key, unknown keys and types: `conv-match-empty`, `conv-match-unknown-key`, `conv-match-not-an-object`, `conv-match-boolean-criterion-*`, `conv-refuse-pre-release-wrong-type-invalid`.
- `Operations`, `Scopes`, `Architectures`, `ExecutionElevation`: `conv-match-operations-*`, `conv-match-scopes-*`, `conv-match-architectures-*`, `conv-match-elevation-*`.
- `Managers` and `SourceNames`: `conv-match-managers-*`, `conv-match-source-names-*`.
- `PackageIdentifiers`: `conv-match-packages-*`, with `conv-match-packages-patterns-1024-entries-converts` as the control of `conv-match-packages-patterns-1025-entries`.
- `Version`, `Exact` and `Range`, with range bounds: `conv-match-version-*`, with `conv-match-version-exact-256-entries-converts` as the control of `conv-match-version-exact-257-entries`.

### §constraints

- `conv-constraints-*`.

### §pre-release-settings

- `AllowPreRelease` `true` places no constraint: `conv-pre-constraint-true-no-difference`, `conv-grant-constraints-all-true-every-grant`.
- Which rules exclude pre-releases, through `Match`, `Constraints` or both: `conv-pre-match-false-*`, `conv-pre-constraint-false-*`, `conv-pre-match-false-and-constraint-false`.

### §converted-document, §converted-metadata and §converted-trusted-sources

- Top-level keys and `Enforcement`: `conv-doc-audit-mode-*`, `conv-doc-default-allow-with-audit-mode`.
- Metadata copies: `conv-doc-metadata-*`.
- Trusted sources: `conv-doc-trusted-sources-every-manager-in-order`, and every `converted` case.

### §converted-rules

- Order of rules: `conv-doc-rules-keep-document-order`, `conv-doc-default-allow-default-rule-last`, `conv-sel-source-names-deny-split-between-neighbours`.
- `Enabled`, `Reason`, `Grants` and `Forbids` presence: `conv-doc-rule-*`, `conv-doc-deny-rule-no-forbids`, `conv-doc-allow-rule-all-rows-closed-no-grants`.
- A disabled rule converts and gives its differences: `conv-sel-source-names-disabled-allow-difference`, `conv-ver-exact-several-allow-disabled`, `conv-pre-disabled-rule-difference`, `conv-grant-disabled-rule-differences`, `conv-forbid-deny-disabled-differences`, `conv-require-allow-requires-disabled-omitted`.
- `Except` for `PreRelease` `true`, with `Install` and `Update` whatever the rule's operations, and on no other rule: `conv-pre-match-true-*`, `conv-pre-range-match-true-*`, `conv-pre-range-include-prerelease-true-match-true-allow`, `conv-pre-exact-match-true`, `conv-pre-exact-several-match-true`, `conv-pre-both-settings-one-rule`, `conv-pre-match-false-*`.
- `Except` for a Deny rule whose `Version` names no version, as its only entry, or after the pre-release entry in the order the contract gives, and on no other rule: `conv-ver-range-empty-deny-names-no-version`, `conv-ver-range-empty-deny-include-prerelease-true`, `conv-ver-range-empty-deny-other-criteria`, `conv-ver-range-empty-deny-pre-release-false`, `conv-ver-range-empty-deny-disabled`, `conv-ver-range-empty-deny-operations-with-uninstall`, `conv-ver-range-empty-deny-install-only`, `conv-ver-exact-not-a-version-*-deny-names-no-version` (one entry, also with `ı`, `ſ`, `é`, U+212A, `İ` and `ß`, none of which makes the entry a case variant of a version), `conv-ver-exact-several-deny-no-version-entry`, `conv-ver-exact-several-deny-no-version-entry-long-s-and-dotless-i-names-no-version`, `conv-ver-exact-several-deny-no-version-entry-one-e-acute`, `conv-ver-exact-several-deny-no-version-entry-one-e-acute-after-1-0`, `conv-ver-exact-several-deny-no-version-entry-first-e-acute`, `conv-ver-exact-deny-entry-kelvin-sign-names-no-version`, `conv-ver-exact-deny-entry-long-s-leading-zero-identifier-names-no-version`, `conv-ver-exact-deny-entry-dotless-i-and-e-acute-names-no-version`, `conv-ver-exact-deny-entry-long-s-alone-names-no-version`, `conv-ver-exact-deny-entry-dotted-capital-i-names-no-version`, `conv-pre-exact-no-version-entry-deny-excludes`; two entries: `conv-ver-range-empty-deny-pre-release-true`, `conv-pre-exact-no-version-entry-deny-match-true`.
- No `Except` on a Deny rule whose `Version` has a 2.x form through an `Exact` entry that is a case variant of a version, and none beside `PreRelease` `false`: `conv-ver-exact-deny-entry-long-s-equal-to-version-ignoring-case-range`, `conv-ver-exact-deny-entry-dotless-i-equal-to-version-ignoring-case-range`, `conv-ver-exact-deny-entry-dotless-i-in-build-metadata-range`, `conv-ver-exact-deny-entry-v-prefix-dotless-i-in-build-metadata-range`, `conv-ver-exact-deny-entry-dotless-i-after-build-letters-range`, `conv-ver-exact-deny-entry-long-s-numeric-identifier-range`, `conv-ver-exact-deny-entry-long-s-and-dotless-i-range`, `conv-ver-exact-deny-entry-v-prefix-long-s-range`, `conv-ver-exact-deny-entry-long-s-and-dotless-i-identifiers-range`, `conv-ver-exact-deny-entry-long-s-after-letters-range`, `conv-ver-exact-deny-entry-long-s-and-mixed-case-identifier-range`, `conv-ver-exact-several-deny-case-variant-long-s-entry`, `conv-ver-exact-several-deny-case-variant-dotless-i-entry`, `conv-ver-exact-several-deny-case-variant-first-then-version`, `conv-ver-exact-several-deny-two-case-variants`, `conv-ver-exact-several-deny-version-and-case-variant-of-same-version`, `conv-ver-exact-several-deny-neither-case-variant-and-version`, `conv-ver-exact-several-deny-two-versions-and-case-variant-long-s-entry`, `conv-ver-exact-several-deny-no-version-entry-one-dotless-i`, `conv-ver-exact-several-deny-no-version-entry-first-long-s`, `conv-ver-exact-several-deny-no-version-entry-long-s-and-case-variant-range`, `conv-pre-exact-case-variant-long-s-deny-excludes`, `conv-pre-exact-case-variant-single-deny-excludes`; `PreRelease` `true` gives the one `Except` entry of §converted-rules and no other: `conv-pre-exact-case-variant-deny-match-true`.

### §omitted-rules

- Allow rule with a `true` opt-in setting: `conv-require-allow-*`.
- No kept operation, through `Version` or `PreRelease` `true` with only `Uninstall`: `conv-ver-uninstall-only-*`, `conv-ver-with-source-names-uninstall-only-omitted`, `conv-pre-match-true-uninstall-only-*`, `conv-pre-version-uninstall-only-omitted`.
- Allow rule whose `Version` has no 2.x form, because no entry of its `Exact` is a version or its `Range` is empty, is omitted: `conv-ver-exact-not-a-version-allow-omitted`, `conv-ver-exact-several-allow-no-version-entry-omitted`, `conv-ver-range-empty-allow-omitted`, `conv-pre-exact-no-version-entry-allow-omitted`.
  The Allow controls of the Deny rules whose `Version` names no version are `conv-ver-range-empty-allow-omitted`, `conv-ver-range-empty-allow-include-prerelease-omitted` and `conv-ver-exact-not-a-version-allow-omitted`.
  An Allow rule whose one entry is not a version is omitted whatever character the entry has, because no entry is a version, and an Allow rule keeps only its entries that are versions (§converted-version): `conv-ver-exact-not-a-version-dotless-i-allow-omitted`, `conv-ver-exact-not-a-version-long-s-allow-omitted`, `conv-ver-exact-not-a-version-e-acute-allow-omitted`, `conv-ver-exact-not-a-version-kelvin-sign-allow-omitted`, `conv-ver-exact-not-a-version-dotted-capital-i-allow-omitted`, `conv-ver-exact-not-a-version-sharp-s-allow-omitted`, `conv-ver-exact-not-a-version-long-s-and-e-acute-allow-omitted`.
  Their control is `conv-ver-exact-not-a-version-allow-omitted`, whose entry has no added character, except that the control of the case with both `ſ` and `é` is the case with `ſ`.
  An entry that is a case variant of a version, as `1.0-ſ`, is still not a version, so an Allow rule whose only entry it is is omitted: `conv-ver-exact-allow-entry-long-s-equal-to-version-ignoring-case-omitted` and `conv-ver-exact-allow-entry-dotless-i-equal-to-version-ignoring-case-omitted`, whose controls `conv-ver-exact-allow-entry-upper-s-is-a-version` and `conv-ver-exact-allow-entry-upper-i-is-a-version` have a version for entry and are not omitted.
  The Allow rule is omitted whether or not its entry is a case variant of a version: `conv-ver-exact-allow-entry-dotless-i-in-build-metadata-omitted` (`1.0+ı`, a case variant) and `conv-ver-exact-allow-entry-long-s-leading-zero-identifier-omitted` (`1.0-ſ.01`, not one), whose controls are the Deny rules with the same entries, `conv-ver-exact-deny-entry-dotless-i-in-build-metadata-range` and `conv-ver-exact-deny-entry-long-s-leading-zero-identifier-names-no-version`, which are not omitted.
  Several entries, none a version, one of them with `ı`: `conv-ver-exact-several-allow-no-version-entry-one-dotless-i-omitted`, against `conv-ver-exact-several-allow-no-version-entry-omitted`.
  An Allow rule with such an entry beside a version is not omitted: `conv-ver-exact-several-allow-non-version-dotless-i-entry`, `conv-ver-exact-several-allow-non-version-long-s-entry`, `conv-ver-exact-several-allow-non-version-e-acute-entry`, `conv-ver-exact-several-allow-non-version-kelvin-sign-entry`, `conv-ver-exact-several-allow-non-version-dotted-capital-i-entry`, `conv-ver-exact-several-allow-non-version-sharp-s-entry`, `conv-ver-exact-several-allow-non-version-long-s-and-e-acute-entry`.
  An Allow rule keeps only its entries that are versions, so an Allow rule with a version beside a case variant of a version is not omitted, has a 2.x form and gives the case variant no converted rule: `conv-ver-exact-several-allow-case-variant-long-s-entry` and `conv-ver-exact-several-allow-two-versions-and-case-variant-long-s-entry`, against the Deny rules with the same entries, `conv-ver-exact-several-deny-case-variant-long-s-entry` and `conv-ver-exact-several-deny-two-versions-and-case-variant-long-s-entry`, which keep the case variant and give it a converted rule.
- A Deny rule whose `Version` names no version is not omitted for it, and is omitted for no kept operation alone: `conv-ver-range-empty-deny-*`, `conv-ver-range-empty-deny-uninstall-only-omitted`.
- An omitted rule still gives the differences of its rows, `UnsupportedVersion` included: `conv-require-allow-omitted-reports-non-version-entries`, `conv-ver-uninstall-only-and-no-version-entries-both-differences`.
- An Allow rule whose `Exact` has several entries that are versions is not omitted for its `Version`: `conv-ver-exact-several-allow-split`, and `conv-require-allow-omitted-reports-other-rows`, which is omitted for its opt-in only.

### §converted-operations

- Kept operations and their order: `conv-ver-operations-*`, `conv-ver-exact-several-allow-operations-with-uninstall`, `conv-ver-exact-several-deny-split`, `conv-ver-with-source-names-no-source-difference`, `conv-pre-match-true-operations-uninstall-removed-in-order`, `conv-pre-match-true-allow`, and for a Deny rule that names no version `conv-ver-range-empty-deny-operations-with-uninstall`, `conv-ver-range-empty-deny-install-only`, `conv-ver-exact-not-a-version-deny-operations-with-uninstall`.
- `SourceNames` or a pre-release exclusion without an uninstall, so no split: `conv-sel-source-names-install-only`, `conv-sel-source-names-install-update-deny`, `conv-pre-match-false-install-only-not-split`, `conv-pre-constraint-false-install-only`, `conv-pre-range-deny-excludes-pre-release`.
- A rule with `SourceNames` is split, Allow or Deny, and what its uninstall rule keeps: `conv-sel-source-names-allow-*`, `conv-sel-source-names-deny-*`, `conv-sel-two-split-rules`.
- A rule that excludes pre-releases is split, Allow or Deny, and what its uninstall rule keeps: `conv-pre-match-false-*-split`, `conv-pre-constraint-false-no-operations-split`, `conv-pre-split-keeps-other-keys`, `conv-pre-source-names-and-exclusion-split`.
- Id of the uninstall rule: `conv-sel-uninstall-rule-id-*`, `conv-pre-uninstall-rule-id-taken`, `conv-sel-source-names-deny-uninstall-only`, `conv-sel-source-names-allow-uninstall-only`, `conv-pre-match-false-uninstall-only`, `conv-pre-match-false-allow-uninstall-only`, `conv-pre-constraint-false-allow-uninstall-only`.

### §converted-select

- Each condition and its value: `conv-sel-*`.
- `Operations` and `Version` from a pre-release setting, and no `Version` on an uninstall rule: `conv-pre-constraint-false-no-operations-split`, `conv-pre-match-false-*`, `conv-pre-match-true-*`.
- An opt-in setting adds no condition: `conv-grant-match-false-only-key-select-empty`, `conv-forbid-deny-false-only-key`.

### §converted-version

- `Range` and `Prerelease`: `conv-ver-range-*`.
- `Prerelease` from a rule that excludes pre-releases, alone or beside `Minimum` and `Maximum`, on an Allow or a Deny rule: `conv-pre-match-false-*`, `conv-pre-constraint-false-*`, `conv-pre-range-*`, `conv-pre-exact-excludes-pre-release`, `conv-pre-exact-pre-release-version-match-false`, `conv-pre-exact-several-deny-excludes`, `conv-pre-exact-several-allow-constraint-excludes`, `conv-pre-exact-several-allow-pre-release-entry`, `conv-pre-exact-several-deny-pre-release-entry`, `conv-pre-exact-no-version-entry-deny-excludes`.
- Single `Exact` entry that is a version: `conv-ver-exact-single-version*`, `conv-ver-exact-version-*-copied`.
- A Deny rule whose `Version` names no version (an empty `Range`, or an `Exact` with no kept entry, so no entry that is a version and none that is a case variant of a version) has one converted rule with the id of the rule, `Minimum` and `Maximum` `"0"` in its `Version` condition and the `Except` entry for the same range: `conv-ver-range-empty-deny-names-no-version` and `conv-ver-range-max-pre-release-of-min-empty` for a `Range`, `conv-ver-exact-not-a-version-*-deny-names-no-version` for one entry, `conv-ver-exact-several-deny-no-version-entry` for several.
- That form beside other criteria, `Reason` and `Forbids`: `conv-ver-range-empty-deny-other-criteria`; beside `IncludePrerelease` `true`, which a Deny rule ignores: `conv-ver-range-empty-deny-include-prerelease-true`; beside `PreRelease` `true` and `false`: `conv-ver-range-empty-deny-pre-release-true`, `conv-ver-range-empty-deny-pre-release-false`, `conv-pre-exact-no-version-entry-deny-match-true`, `conv-pre-exact-no-version-entry-deny-excludes`; disabled: `conv-ver-range-empty-deny-disabled`, `conv-ver-exact-not-a-version-deny-disabled`; with other operations: `conv-ver-range-empty-deny-operations-with-uninstall`, `conv-ver-range-empty-deny-install-only`, `conv-ver-exact-not-a-version-deny-operations-with-uninstall`.
- A case variant of a version is an `Exact` entry that is not a version and becomes one when each `ı` (U+0131) is replaced by `i` and each `ſ` (U+017F) by `s`.
  It is one when the result is a version, as `1.0-ſ` and `1.0-ı` (`1.0-S` and `1.0-I` ignoring case), `1.0+ı` (build metadata), `1.0-ſı`, `v1.0-ſ`, `1.0-ſ.ı`, `1.0-ſ.1`, `1.0-rcſ` and `1.0-ſ.Beta`: `conv-ver-exact-deny-entry-long-s-equal-to-version-ignoring-case-range`, `conv-ver-exact-deny-entry-dotless-i-equal-to-version-ignoring-case-range`, `conv-ver-exact-deny-entry-dotless-i-in-build-metadata-range`, `conv-ver-exact-deny-entry-v-prefix-dotless-i-in-build-metadata-range`, `conv-ver-exact-deny-entry-dotless-i-after-build-letters-range`, `conv-ver-exact-deny-entry-long-s-numeric-identifier-range`, `conv-ver-exact-deny-entry-long-s-and-dotless-i-range`, `conv-ver-exact-deny-entry-v-prefix-long-s-range`, `conv-ver-exact-deny-entry-long-s-and-dotless-i-identifiers-range`, `conv-ver-exact-deny-entry-long-s-after-letters-range`, `conv-ver-exact-deny-entry-long-s-and-mixed-case-identifier-range`.
  Entries that are versions, with the ASCII letter where the others have `ı` or `ſ`, are the controls: `conv-ver-exact-deny-entry-upper-s-is-a-version`, `conv-ver-exact-deny-entry-upper-i-is-a-version`, `conv-ver-exact-deny-entry-build-letter-is-a-version`.
  It is not one when the result is not a version, although the entry has `ı` or `ſ`: `1.0-ſ.01` (a numeric identifier with a leading zero), `1.0-ıé` (`é` is not ASCII) and `ſ` (no release component): `conv-ver-exact-deny-entry-long-s-leading-zero-identifier-names-no-version`, `conv-ver-exact-deny-entry-dotless-i-and-e-acute-names-no-version`, `conv-ver-exact-deny-entry-long-s-alone-names-no-version`.
  The replacement changes `ı` and `ſ` only, so an entry with `é`, with U+212A KELVIN SIGN, with `İ` (U+0130) or with `ß` (U+00DF) is not a case variant, and nor is an entry with both `ſ` and `é`.
  An entry that a comparison by lowercase or by case folding would treat differently from the simple uppercase mapping, and that is not a case variant: `conv-ver-exact-deny-entry-kelvin-sign-names-no-version` (`1.0-` and U+212A) against `conv-ver-exact-deny-entry-upper-k-is-a-version`, and `conv-ver-exact-deny-entry-dotted-capital-i-names-no-version` (`1.0-İ`) against `conv-ver-exact-deny-entry-upper-i-is-a-version`.
- A Deny rule keeps an `Exact` entry that is a case variant of a version and gives it a converted rule, and `UnsupportedVersion` applies to the entry, because the range of the converted rule also holds versions that the entry does not equal.
  The lowest version of the entry is the result of the replacement with each ASCII letter in upper case, and it is the `Minimum`; the highest version has each in lower case, and it is the `Maximum`.
  One entry, whose converted rule has the id of the rule, no `Except` and no other bounds: the cases of the first list above.
  The prefix `v` and the letters of the entry are changed in case too, whichever the case in the entry: `conv-ver-exact-deny-entry-v-prefix-long-s-range`, `conv-ver-exact-deny-entry-v-prefix-dotless-i-in-build-metadata-range`, `conv-ver-exact-deny-entry-long-s-after-letters-range`, `conv-ver-exact-deny-entry-long-s-and-mixed-case-identifier-range`, against `conv-ver-exact-deny-entry-long-s-equal-to-version-ignoring-case-range`.
  An entry with both `ſ` and `ı`: `conv-ver-exact-deny-entry-long-s-and-dotless-i-range`, `conv-ver-exact-deny-entry-long-s-and-dotless-i-identifiers-range`.
  An entry with no letter in a pre-release, whose two bounds are the same version, as `1.0+ı` with `1.0+I` and `1.0+i`, and `1.0+abı` with `1.0+ABI` and `1.0+abi`: `conv-ver-exact-deny-entry-dotless-i-in-build-metadata-range`, `conv-ver-exact-deny-entry-v-prefix-dotless-i-in-build-metadata-range` and `conv-ver-exact-deny-entry-dotless-i-after-build-letters-range`, against `conv-ver-exact-deny-entry-build-letter-is-a-version`.
- A rule is split by version when more than one entry is kept, and a Deny rule keeps its case variants as well as its versions.
  One version and one case variant, in both orders: `conv-ver-exact-several-deny-case-variant-long-s-entry`, `conv-ver-exact-several-deny-case-variant-dotless-i-entry` and `conv-ver-exact-several-deny-case-variant-first-then-version`, against the controls `conv-ver-exact-several-deny-non-version-long-s-entry` and `conv-ver-exact-several-deny-non-version-dotless-i-entry`, whose entry 1 is `1.1.0` and the character, which is not kept, so those rules are not split.
  Two case variants: `conv-ver-exact-several-deny-two-case-variants`.
  A version and a case variant of the same version, each of which gets a rule: `conv-ver-exact-several-deny-version-and-case-variant-of-same-version`, beside `conv-ver-exact-several-versions-equal-as-versions` for an Allow rule.
  Two versions and one case variant: `conv-ver-exact-several-deny-two-versions-and-case-variant-long-s-entry`, against the control `conv-ver-exact-several-deny-two-versions-and-long-s-entry`, which has two converted rules.
  An entry that is not kept before the case variant, whose index leaves a gap in the ids: `conv-ver-exact-several-deny-neither-case-variant-and-version`.
  One case variant and entries that are not kept, so that one entry is kept and the rule is not split and keeps its id: `conv-ver-exact-several-deny-no-version-entry-one-dotless-i` (entry 1, `1.0-ı`), `conv-ver-exact-several-deny-no-version-entry-first-long-s` (entry 0, `1.0-ſ`) and `conv-ver-exact-several-deny-no-version-entry-long-s-and-case-variant-range` (`latestſ` and `1.0-ſ`), against `conv-ver-exact-several-deny-no-version-entry-one-e-acute-after-1-0`, `conv-ver-exact-several-deny-no-version-entry-first-e-acute` and `conv-ver-exact-several-deny-no-version-entry-long-s-and-dotless-i-names-no-version`, which keep no entry and name no version.
  Beside a pre-release setting, where the `Version` condition of each converted rule also has `Prerelease` `Exclude`: `conv-pre-exact-case-variant-long-s-deny-excludes` (two entries) and `conv-pre-exact-case-variant-single-deny-excludes` (one entry), against `conv-pre-exact-long-s-deny-excludes`, `conv-pre-exact-dotless-i-deny-excludes`, `conv-pre-exact-e-acute-deny-excludes` and `conv-pre-exact-plain-e-deny-excludes`, whose second entry is not kept; and `conv-pre-exact-case-variant-deny-match-true` for `PreRelease` `true`.
- A Deny rule whose `Version` has no 2.x form because it keeps no entry, which is so when no entry is a version and none is a case variant, names no version, also when an entry has `ı` or `ſ`.
  One entry: `conv-ver-exact-not-a-version-dotless-i-deny-names-no-version`, `conv-ver-exact-not-a-version-long-s-deny-names-no-version`, `conv-ver-exact-not-a-version-e-acute-deny-names-no-version`, `conv-ver-exact-not-a-version-kelvin-sign-deny-names-no-version`, `conv-ver-exact-not-a-version-dotted-capital-i-deny-names-no-version`, `conv-ver-exact-not-a-version-sharp-s-deny-names-no-version`, `conv-ver-exact-not-a-version-long-s-and-e-acute-deny-names-no-version`, against the control `conv-ver-exact-not-a-version-word-deny-names-no-version`, whose entry has no added character, except that the control of the case with both `ſ` and `é` is the case with `ſ`.
  Several entries: `conv-ver-exact-several-deny-no-version-entry-one-e-acute` against `conv-ver-exact-several-deny-no-version-entry`, and `conv-ver-exact-several-deny-no-version-entry-long-s-and-dotless-i-names-no-version`, whose entries have `ſ` and `ı` and no case variant.
  Beside a pre-release setting: `conv-pre-exact-no-version-entry-deny-excludes`.
  Beside an Allow rule with a range above `0`, disjoint from it: `conv-prio-deny-dotless-i-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-long-s-exact-allow-range-above-zero-disjoint` and `conv-prio-deny-long-s-and-e-acute-exact-allow-range-above-zero-disjoint`, against `conv-prio-deny-exact-one-entry-allow-range-above-zero-disjoint`.
- A Deny rule whose `Version` has a 2.x form gives no difference and no `Except` for an `Exact` entry that is not a version and is not a case variant of a version, also when the entry has `ı` or `ſ`, and the entry gets no converted rule.
  One entry that is a version and one that is not: `conv-ver-exact-several-deny-non-version-dotless-i-entry`, `conv-ver-exact-several-deny-non-version-long-s-entry`, `conv-ver-exact-several-deny-non-version-e-acute-entry`, `conv-ver-exact-several-deny-non-version-kelvin-sign-entry`, `conv-ver-exact-several-deny-non-version-dotted-capital-i-entry`, `conv-ver-exact-several-deny-non-version-sharp-s-entry`, `conv-ver-exact-several-deny-non-version-long-s-and-e-acute-entry`, against the control `conv-ver-exact-several-deny-non-version-plain-e-entry`.
  Two entries that are versions and one that is not, so that the rule is split by version: `conv-ver-exact-several-deny-two-versions-and-dotless-i-entry`, `conv-ver-exact-several-deny-two-versions-and-long-s-entry`, `conv-ver-exact-several-deny-two-versions-and-e-acute-entry`, `conv-ver-exact-several-deny-two-versions-and-kelvin-sign-entry`, `conv-ver-exact-several-deny-two-versions-and-dotted-capital-i-entry`, `conv-ver-exact-several-deny-two-versions-and-sharp-s-entry`, `conv-ver-exact-several-deny-two-versions-and-long-s-and-e-acute-entry`, against the control `conv-ver-exact-several-deny-two-versions-and-plain-e-entry`.
  Beside a pre-release setting: `conv-pre-exact-dotless-i-deny-excludes`, `conv-pre-exact-long-s-deny-excludes` and `conv-pre-exact-e-acute-deny-excludes`, against the control `conv-pre-exact-plain-e-deny-excludes`.
- An Allow rule with the same `Version` values does not get the form: `conv-ver-range-empty-allow-omitted`, `conv-ver-range-empty-allow-include-prerelease-omitted`, `conv-ver-exact-not-a-version-allow-omitted`, `conv-ver-exact-allow-entry-dotless-i-in-build-metadata-omitted`, `conv-ver-exact-allow-entry-long-s-leading-zero-identifier-omitted`, `conv-ver-exact-not-a-version-dotless-i-allow-omitted`, `conv-ver-exact-not-a-version-long-s-allow-omitted`, `conv-ver-exact-not-a-version-e-acute-allow-omitted`, `conv-ver-exact-not-a-version-kelvin-sign-allow-omitted`, `conv-ver-exact-not-a-version-dotted-capital-i-allow-omitted`, `conv-ver-exact-not-a-version-sharp-s-allow-omitted`, `conv-ver-exact-not-a-version-long-s-and-e-acute-allow-omitted`, `conv-ver-exact-several-allow-non-version-plain-e-entry`, `conv-ver-exact-several-allow-non-version-dotless-i-entry`, `conv-ver-exact-several-allow-non-version-long-s-entry`, `conv-ver-exact-several-allow-non-version-e-acute-entry`, `conv-ver-exact-several-allow-non-version-kelvin-sign-entry`, `conv-ver-exact-several-allow-non-version-dotted-capital-i-entry`, `conv-ver-exact-several-allow-non-version-sharp-s-entry`, `conv-ver-exact-several-allow-non-version-long-s-and-e-acute-entry`.
- An Allow rule with two entries that are versions and one that is not is split by version whatever the character of the third entry, and `UnsupportedVersion` applies to it: `conv-ver-exact-several-allow-two-versions-and-plain-e-entry`, `conv-ver-exact-several-allow-two-versions-and-dotless-i-entry`, `conv-ver-exact-several-allow-two-versions-and-long-s-entry`, `conv-ver-exact-several-allow-two-versions-and-e-acute-entry`, `conv-ver-exact-several-allow-two-versions-and-kelvin-sign-entry`, `conv-ver-exact-several-allow-two-versions-and-dotted-capital-i-entry`, `conv-ver-exact-several-allow-two-versions-and-sharp-s-entry`, `conv-ver-exact-several-allow-two-versions-and-long-s-and-e-acute-entry`.
- Split by version, Allow or Deny, with one converted rule for each kept entry: `conv-ver-exact-several-allow-split`, `conv-ver-exact-several-deny-split`, `conv-match-version-exact-256-entries-converts`, `conv-pre-exact-several-deny-excludes`, `conv-pre-exact-several-allow-constraint-excludes`, `conv-pre-exact-several-match-true`.
- The converted rules follow the order of the entries: `conv-ver-exact-several-allow-split-order-kept`.
- Entries that are equal as versions each get a rule: `conv-ver-exact-several-versions-equal-as-versions`.
- An entry that is not kept gets no rule, and the index in an id counts every entry: `conv-ver-exact-several-allow-non-version-entries`, `conv-ver-exact-several-deny-non-version-word-entry`, `conv-ver-exact-several-deny-neither-case-variant-and-version`.
- An `Exact` with exactly one entry that is a version among several is not split by version: its one converted rule keeps the id of the rule whatever the position of the entry, on an Allow rule and on a Deny rule: `conv-ver-exact-several-allow-one-version-entry-first`, `conv-ver-exact-several-allow-one-version-entry-second`, `conv-ver-exact-several-allow-one-version-entry-middle`, `conv-ver-exact-several-deny-non-version-plain-e-entry`, `conv-ver-exact-several-deny-non-version-word-entry`, `conv-ver-exact-several-deny-one-version-entry-middle`, `conv-ver-exact-several-deny-one-version-entry-last`.
- An `Exact` with exactly two entries that are versions among several is split, with the index of each entry in the id, on a Deny rule too: `conv-ver-exact-several-deny-two-version-entries-among-four`, with `conv-ver-exact-several-allow-non-version-entries` for an Allow rule.
- A rule that is not split by version consumes no stem, and another rule whose `Id` has the form of a converted id keeps it: `conv-ver-exact-one-version-entry-allow-id-like-index-id`, `conv-ver-exact-one-version-entry-deny-id-like-index-id`.
- An entry that is a pre-release version is copied like any other when the rule excludes pre-releases, Allow or Deny: `conv-pre-exact-several-allow-pre-release-entry`, `conv-pre-exact-several-deny-pre-release-entry`.
- The converted rules differ in `Id`, `Minimum` and `Maximum` only: `conv-ver-exact-several-allow-split-keeps-other-keys`, `conv-ver-exact-several-deny-split-keeps-forbids`, `conv-pre-exact-several-match-true`.
- The `Id` of a converted rule and its stem: `conv-ver-exact-stem-close-ids-keep-first-stem`, `conv-ver-exact-stem-second`, `conv-ver-exact-stem-second-id-equals-second-stem`, `conv-ver-exact-stem-third`, `conv-ver-exact-stem-rule-named-like-stem-also-split`.
- An index of two digits: `conv-ver-exact-index-two-digits`, `conv-match-version-exact-256-entries-converts`.

### §converted-grants

- Open and closed rows: `conv-grant-no-constraints-every-grant`, `conv-grant-constraint-*-false-closes-row`, `conv-grant-match-*-false-closes-row`, `conv-grant-match-false-and-constraint-true-row-closed`.
- `CustomInstallLocation` patterns: `conv-grant-install-location-*`.
- Pattern list, `Except` and `InstallerArguments`: `conv-grant-allowed-parameters-*`, `conv-grant-denied-parameters-except`, `conv-grant-literal-asterisk-*`.
- Lists on a closed row: `conv-grant-parameter-lists-row-closed*`, `conv-grant-install-location-patterns-row-closed`.

### §converted-forbids

- Each row, two rows, and `false` settings: `conv-forbid-deny-*`.
- Both converted rules of a split Deny rule: `conv-sel-source-names-deny-split-keeps-other-keys`, `conv-pre-split-keeps-other-keys`.
- Each converted rule of a Deny rule split by version: `conv-ver-exact-several-deny-split-keeps-forbids`.

### §converted-default

- Default rule and its id: `conv-doc-default-*`.
- Beside ids of a rule split by version: `conv-ver-exact-several-default-allow`, and `conv-ver-exact-several-default-allow-rule-id-taken` where a 1.x rule has the default rule's id.

### §rule-pairs

- Each disjointness clause with a neighbour that is not disjoint: `conv-pair-operations-*`, `conv-pair-managers-*`, `conv-pair-source-*`, `conv-pair-same-source-name-other-manager`, `conv-pair-version-*`, `conv-pair-scopes-*`, `conv-pair-architectures-*`, `conv-pair-elevation-*`.
- A clause needs the condition in both rules: `conv-pair-operations-one-side-absent`, `conv-pair-different-conditions-not-disjoint`.
- Folded forms and pattern heads: `conv-pair-packages-*`.
- Disabled rules are not compared: `conv-prio-disabled-*`, `conv-overlap-disabled-*`.
- Two rules are disjoint only when every converted rule of one is disjoint from every one of the other, also for a rule split by version: `conv-pair-version-several-exact-*`, `conv-overlap-several-exact-*`.
- `Except` and `Prerelease` make no two rules disjoint: `conv-pair-prerelease-and-except-not-disjoint`, `conv-pair-version-prerelease-alone-not-disjoint`.

### §priority-order

- Priority numbers decide, not rule order: `conv-prio-allow-*`, `conv-prio-equal-priority-no-difference`, `conv-prio-document-order-irrelevant`.
- Omitted rules: `conv-prio-omitted-*`.
- Kept apart by opt-ins, also when the Deny rule is split: `conv-prio-apart-*`, `conv-prio-not-apart-*`, including `conv-prio-apart-split-by-version-deny-forbids` and its neighbour `conv-prio-not-apart-split-by-version-deny-forbids` for a Deny rule split by version.
- Converted rules of a rule split by version, Deny or Allow, disjoint from every one or not from one: `conv-pair-version-several-exact-deny-disjoint`, `conv-pair-version-several-exact-deny-one-entry-overlaps`, `conv-pair-version-several-exact-allow-deny-disjoint`, `conv-pair-version-several-exact-allow-deny-second-entry-overlaps`.
- A Deny rule whose `Version` names no version, read through its `Select` like any other (`Minimum` and `Maximum` `"0"`): an Allow rule with a lower `Priority` number and no `Version`, a range that contains `0` or starts at it as `0.0.0`, and an exact version `0.0.0` are not disjoint from it and give `PriorityOrder`; a range or an exact version above `0`, down to `0.0.1`, is disjoint and gives none; an Allow rule split by version with one entry `0` gives one: `conv-prio-deny-no-version-*`, `conv-prio-deny-exact-no-version-entry-*`.
- The Deny rule of that kind gives none when its `Priority` number is lower or when it is disabled: `conv-prio-deny-no-version-lower-number-no-difference`, `conv-prio-deny-no-version-disabled-no-difference`.
- A Deny rule with an `Exact` entry that is a case variant of a version has the range from the lowest to the highest version of the entry, read by its `Minimum` and `Maximum` like any other: an Allow rule whose bound is higher than that `Maximum`, or lower than that `Minimum`, is disjoint from it and gives no `PriorityOrder`, and one whose bound equals the `Maximum` or the `Minimum` is not disjoint and gives one.
  With `1.0-ſ`, a range from `1.0-S` to `1.0-s`, against a lower bound or a higher bound on each side: `conv-prio-deny-case-variant-allow-min-above-highest-disjoint` (`1.0.0-t`), `conv-prio-deny-case-variant-allow-min-equal-to-highest-difference` (`1.0.0-s`), `conv-prio-deny-case-variant-allow-max-below-lowest-disjoint` (`1.0.0-R`), `conv-prio-deny-case-variant-allow-max-equal-to-lowest-difference` (`1.0.0-S`), and `conv-prio-deny-case-variant-exact-allow-range-above-zero-disjoint` for an Allow `Minimum` of `1.0.0`, which is higher than the pre-release `1.0-s`.
  With `1.0+ı`, whose bounds are the one version `1.0`: `conv-prio-deny-case-variant-build-allow-min-equal-difference` (`1.0.0`) and `conv-prio-deny-case-variant-build-allow-min-above-disjoint` (`1.0.1`).
  A Deny rule with an entry that is neither a version nor a case variant names no version, so the rules are disjoint from an Allow rule with a range above `0` and no `PriorityOrder` applies, also with `ı` or `ſ` in the entry: `conv-prio-deny-dotless-i-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-long-s-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-long-s-and-e-acute-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-e-acute-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-kelvin-sign-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-dotted-capital-i-exact-allow-range-above-zero-disjoint`, `conv-prio-deny-sharp-s-exact-allow-range-above-zero-disjoint`; the control with no added character is `conv-prio-deny-exact-one-entry-allow-range-above-zero-disjoint`.
- An Allow rule whose `Version` is a pre-release of `0`, which is lower than `0`: an `Exact` entry `0-rc.1` or a `Range` with `MaxVersion` `0.0.0-rc.1` is disjoint from the Deny rule that names no version, and a `Range` with `MinVersion` `0.0.0-rc.1` is not: `conv-prio-deny-no-version-allow-exact-pre-release-of-zero-disjoint`, `conv-prio-deny-no-version-allow-range-max-pre-release-of-zero-disjoint`, `conv-prio-deny-no-version-allow-range-min-pre-release-of-zero-difference`.
- An Allow rule with no `Version` whose pre-release setting gives its `Version` condition `Prerelease` alone has no bounds, so it is not disjoint from that Deny rule, through `Match` or through `Constraints`: `conv-prio-deny-no-version-allow-pre-release-setting-difference`, `conv-prio-deny-no-version-allow-constraint-pre-release-difference`; the pair with the roles exchanged is `conv-pair-version-prerelease-alone-not-disjoint`.
- Converted rules of a split rule, Deny or Allow: `conv-prio-uninstall-rule-of-split-deny`, `conv-prio-split-deny-both-converted-rules-disjoint`, `conv-prio-uninstall-rule-of-split-allow`, `conv-prio-split-allow-both-converted-rules-disjoint`, `conv-prio-uninstall-rule-of-deny-split-by-pre-release`.

### §grants-overlap

- Nested grants stay unchanged: `conv-overlap-equal-grants`, `conv-overlap-nested-*`, `conv-overlap-earlier-rule-without-grants-nested`, `conv-overlap-pattern-value-*`, `conv-overlap-pattern-values-equal`.
- Grants that are not nested are reduced, in rule order and against settled grants: `conv-overlap-not-nested-*`, `conv-overlap-document-order-not-priority`, `conv-overlap-third-rule-includes-both-settled`, `conv-overlap-compares-with-settled-grants`, `conv-overlap-two-earlier-rules`, `conv-overlap-reduced-to-no-grants`.
- Pattern values: `conv-overlap-pattern-values-differ-*`, `conv-overlap-pattern-common-value-kept`, `conv-overlap-custom-parameters-values-differ`.
- Converted rules of a split Allow rule, and its settled grants on both: `conv-overlap-uninstall-rule-of-split-allow`, `conv-overlap-split-rule-settled-grants-on-both-converted-rules`.
- Converted rules of an Allow rule split by version that overlaps another rule in one version, the settled grants on every one of them, and the neighbour that is disjoint: `conv-overlap-several-exact-settled-grants-on-every-converted-rule`, `conv-overlap-several-exact-disjoint-versions-unchanged`.
- Rules left out: `conv-overlap-default-allow-unchanged`, `conv-overlap-disabled-*`, `conv-overlap-omitted-rule-ignored`, `conv-overlap-deny-rule-ignored`, `conv-overlap-packages-heads-differ-disjoint`.

### §differences

- Each code has a case where it applies and a neighbour where it does not.
  `RequiredOptIn`: `conv-require-allow-*`, `conv-grant-match-*-false-closes-row`.
  `AbsentOptIn` and `OptInConjunction`: `conv-forbid-deny-*`.
  `VersionOnUninstall`, `UnsupportedVersion`, `EmptyVersionRange`: `conv-ver-*`, and `conv-pre-exact-no-version-entry-*` for `UnsupportedVersion` beside a pre-release setting.
  `EmptyVersionRange` on a Deny rule, where the converted rule replaces the range without changing a decision: `conv-ver-range-empty-deny-*`, `conv-prio-deny-no-version-*`.
  `UnsupportedVersion` applies to an entry that is not a version on an Allow rule, on a Deny rule when its `Version` has no 2.x form, which is so when no entry is kept, and on a Deny rule for each entry that is a case variant of a version, whether or not another entry is kept: the cases of the case variants listed under §converted-version; the neighbours whose `Version` has a 2.x form and that give none for an entry that is neither a version nor a case variant are `conv-ver-exact-several-deny-non-version-word-entry`, `conv-ver-exact-several-deny-non-version-plain-e-entry`, `conv-ver-exact-several-deny-non-version-e-acute-entry`, `conv-ver-exact-several-deny-non-version-dotless-i-entry`, `conv-ver-exact-several-deny-non-version-long-s-entry`, `conv-ver-exact-several-deny-neither-case-variant-and-version`, `conv-ver-exact-several-deny-no-version-entry-one-dotless-i`, `conv-ver-exact-several-deny-one-version-entry-middle` and `conv-ver-exact-several-deny-one-version-entry-last`.
  `SourceOnUninstall`: `conv-sel-source-names-*`, `conv-ver-with-source-names-*`, `conv-pre-source-names-and-match-true-no-source-difference`.
  `PreReleaseSetting`, both pointers: `conv-pre-*`, with `conv-pre-match-null-absent` and `conv-pre-constraint-true-no-difference` as the neighbours.
  `LiteralAsterisk`: `conv-grant-literal-asterisk-*`, `conv-grant-parameter-lists-row-closed*`.
  `RestrictedInstallerArguments`: `conv-grant-denied-*`, `conv-grant-allowed-*`, `conv-grant-restricted-arguments-*`.
  `PriorityOrder`: `conv-prio-*`, `conv-pair-*`.
  `GrantsOverlap`: `conv-overlap-*`.
- Rows apply to disabled and omitted rules, and pointers use the rule's index in the input: `conv-require-allow-omitted-others-kept`, `conv-require-allow-omitted-reports-other-rows`, `conv-ver-uninstall-only-and-several-exact-one-difference`, `conv-grant-disabled-rule-differences`, `conv-pre-disabled-rule-difference`, `conv-pre-omitted-rule-difference`, `conv-sel-source-names-omitted-allow-difference`, `conv-pre-several-rules-every-difference`, `conv-require-allow-omitted-reports-non-version-entries`, `conv-ver-uninstall-only-and-no-version-entries-both-differences`.
- Each pair of code and pointer is listed once: `conv-prio-two-denies-one-difference`, `conv-forbid-deny-three-true-one-difference`.

### §reasons and §report

- `UnsupportedFormatVersion` and its precedence over the rest of §input: `conv-version-*-unsupported`, `conv-version-unsupported-whatever-else`, `conv-refuse-unsupported-version-only-reason`.
- `InvalidDocument` for an input over the size limit, malformed or repeating a key, whatever its format version: `conv-input-size-over-limit*`, `conv-input-*-malformed`, `conv-input-malformed-other-version`, `conv-input-nesting-*`, `conv-input-unpaired-surrogate-other-version`, `conv-input-surrogate-pair-other-version`, `conv-input-duplicate-*`.
- `InvalidDocument` is the only reason, listed once: `conv-refuse-invalid-document-*`.
- A refusal carries no difference: `conv-refuse-no-differences-with-refusal`, with `conv-refuse-no-differences-with-refusal-control-converts` as its control, which lists the differences of the same rules.

## Readings these cases rely on

- A `Match` setting `false` on an Allow rule closes its row and gives no difference, because `RequiredOptIn` names only a setting that is `true` and `AbsentOptIn` only a Deny rule.
- An omitted or disabled rule is still a rule of the 1.x document, so its `Id` is taken when an uninstall rule or the default rule gets its id.
- An `Exact` with a single entry that is a version is not split by version, so its converted rule keeps the id of the rule.
- A rule whose `Version` has no 2.x form is not split by version either, so it has one converted rule with the id of the rule: `conv-ver-exact-several-deny-no-version-entry` and `conv-ver-exact-several-deny-no-version-entry-long-s-and-dotless-i-names-no-version`, with several entries and none kept.
- A Deny rule whose `Version` names no version, which has no `Minimum` and no `Maximum` from its range or entries, gets `"0"` for both in its `Version` condition and in its one `Except` entry, beside the `Prerelease` `Exclude` of a rule that excludes pre-releases in `Select` and beside the pre-release entry of `PreRelease` `true` in `Except`, which comes first.
- A version object has exactly one of `Exact` and `Range` (§match), and `IncludePrerelease` is a key of the range object, so a rule with `IncludePrerelease` has no `Exact` and no case variant of a version; the pre-release settings of an `Exact` are the cases `conv-pre-exact-*-deny-excludes` and `conv-pre-exact-case-variant-deny-match-true`.
- `IncludePrerelease` has no effect on a Deny rule, so an empty `Range` with it still names no version.
- An Allow rule cannot be given a `Version` condition for such values and is omitted; a Deny rule has no `Constraints`, so no `AllowPreRelease` setting applies to a Deny rule that names no version.
- The index in the id of a converted rule is that of the entry in the whole `Exact`, so an entry that is not a version leaves a gap.
- A 1.x `Id` that equals the stem, or continues it with a character other than `.`, does not force the next stem; one that starts with the stem and `.` does, whatever follows.
- A Deny rule whose `Version` has a 2.x form gives no difference for an `Exact` entry that is not a version and is not a case variant of a version, and the entry gets no converted rule: with one version beside it, `conv-ver-exact-several-deny-non-version-dotless-i-entry`, `conv-ver-exact-several-deny-non-version-long-s-entry`, `conv-ver-exact-several-deny-non-version-long-s-and-e-acute-entry`, `conv-ver-exact-several-deny-non-version-e-acute-entry`, `conv-ver-exact-several-deny-non-version-kelvin-sign-entry`, `conv-ver-exact-several-deny-non-version-dotted-capital-i-entry`, `conv-ver-exact-several-deny-non-version-sharp-s-entry` and `conv-ver-exact-several-deny-non-version-plain-e-entry`; with two, `conv-ver-exact-several-deny-two-versions-and-dotless-i-entry`, `conv-ver-exact-several-deny-two-versions-and-long-s-entry`, `conv-ver-exact-several-deny-two-versions-and-long-s-and-e-acute-entry`, `conv-ver-exact-several-deny-two-versions-and-e-acute-entry`, `conv-ver-exact-several-deny-two-versions-and-kelvin-sign-entry`, `conv-ver-exact-several-deny-two-versions-and-dotted-capital-i-entry`, `conv-ver-exact-several-deny-two-versions-and-sharp-s-entry` and `conv-ver-exact-several-deny-two-versions-and-plain-e-entry`.
- Two rules are disjoint only when every converted rule of one is disjoint from every converted rule of the other, so one version of a split rule that is not disjoint makes the pair count, and the settled grants then apply to every converted rule of that rule.
- `RestrictedInstallerArguments` reads "admit" as §constraints-meaning does, so a `DeniedCustomParameters` pattern and an `AllowedCustomParameters` entry compare ignoring case, and a `*` in an `AllowedCustomParameters` entry admits nothing but itself.
- A rule without `Operations` and with `SourceNames`, `Version` or a pre-release setting has `Operations` in its converted rules, in the order `Install`, `Update`, `Uninstall` less the removed ones.
- A rule with `PreRelease` `true` is never split, so no uninstall rule has `Except`.
- The `Sources` of an uninstall rule without `SourceNames` is the one that `Managers` gives, and it is absent without `Managers`.

## Verified by review only

- §meaning: what a 1.x document decides for a request; no case evaluates a request.
- §faithfulness: a converted document never allows, unaudited, a request whose 1.x outcome is not an unaudited `Allow`, and a conversion without a difference decides every request as the 1.x document does.
  The cases fix the converted document and the differences, and the contract's rules, not a case, carry the argument that this document decides as stated.
- §rule-pairs: two rules that the test finds disjoint are applicable to no common request, which holds only while every canonical form of `CONTRACT.policy.md` §package-identity changes a name in its letter case and its runs of `-`, `_` and `.` alone.
- §broker-use: which files the broker converts, and the management state after a refusal.
- §converted-metadata: what a broker answers to a replacement by the converted document.
- §validity: an editor measures the compact form of a converted document, writes nothing and reports `DocumentTooLarge` when that form exceeds the size limit, and otherwise writes bytes that do not exceed it.
  No case has a converted document above the size limit, so no case observes that an editor writes nothing and reports `DocumentTooLarge`.
  The clause that it otherwise writes a JSON text that does not exceed the limit is observable only through a case whose converted document is near the 4 MiB limit, which the suite does not carry.

## Met by the suite as a whole

- §validity: a runner checks that every expected converted document is a valid 2.x policy document, and a runner that runs a converter checks the text that the implementation writes for its converted document in the same way.
- §agreement: both implementations passing these cases, which fix the converted document, the differences and the refusal reason, is the evidence that they agree.
- §differences and §reasons are closed sets: every case uses only listed codes, so a runner comparing exactly also rejects other codes.

## Left unchecked

- A converted document larger than the size limit, because a runner checks every expected document against the 2.x rules, the size limit included, so no case expects one, although a few dozen rules that are split by version give one.
- Simple uppercase mapping outside ASCII is checked in folded forms for two characters only, and not in the comparison of source names.
- The statement that `ı` and `ſ` are the only code points above U+007F whose simple uppercase mapping is an ASCII character is checked only through the characters that the cases use: `ı`, `ſ`, `é`, U+212A, `İ` and `ß`.
- Lists near their largest sizes other than those of §match are checked with small inputs only.
- An input that breaks several rules of §input at once is checked only for `InvalidDocument` being listed once.
- Count bounds are checked at their limits for `Managers`, `SourceNames`, `PackageIdentifiers.Patterns` and `Version.Exact`; `PackageIdentifiers.Exact` shares the bound of `Patterns` and is checked for its characters and lengths only.
