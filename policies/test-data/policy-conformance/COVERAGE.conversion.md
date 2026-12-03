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

### §omitted-rules

- Allow rule with a `true` opt-in setting: `conv-require-allow-*`.
- No kept operation, through `Version` or `PreRelease` `true` with only `Uninstall`: `conv-ver-uninstall-only-*`, `conv-ver-with-source-names-uninstall-only-omitted`, `conv-pre-match-true-uninstall-only-*`, `conv-pre-version-uninstall-only-omitted`.
- Allow rule whose `Version` has no 2.x form, because no entry of its `Exact` is a version or its `Range` is empty: `conv-ver-exact-not-a-version-allow-omitted`, `conv-ver-exact-several-allow-no-version-entry-omitted`, `conv-ver-range-empty-allow-omitted`, `conv-pre-exact-no-version-entry-allow-omitted`.
- An omitted rule still gives the differences of its rows, `UnsupportedVersion` included: `conv-require-allow-omitted-reports-non-version-entries`, `conv-ver-uninstall-only-and-no-version-entries-both-differences`.
- An Allow rule whose `Exact` has several entries that are versions is not omitted for its `Version`: `conv-ver-exact-several-allow-split`, and `conv-require-allow-omitted-reports-other-rows`, which is omitted for its opt-in only.

### §converted-operations

- Kept operations and their order: `conv-ver-operations-*`, `conv-ver-exact-several-allow-operations-with-uninstall`, `conv-ver-exact-several-deny-split`, `conv-ver-with-source-names-no-source-difference`, `conv-pre-match-true-operations-uninstall-removed-in-order`, `conv-pre-match-true-allow`.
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
- No 2.x form on a Deny rule, so no `Minimum` and no `Maximum` and one converted rule with the id of the rule: `conv-ver-exact-not-a-version-*-deny-widened`, `conv-ver-exact-several-deny-no-version-entry`, `conv-ver-exact-several-deny-non-version-non-ascii-entry` (with `conv-ver-exact-several-deny-non-version-one-character-ascii` as its control, which differs in one character, and `conv-ver-exact-several-deny-non-version-ascii-entry` as a further neighbour), `conv-ver-range-empty-deny-widened`, `conv-pre-exact-no-version-entry-deny-excludes`.
- Split by version, Allow or Deny, with one converted rule for each entry that is a version: `conv-ver-exact-several-allow-split`, `conv-ver-exact-several-deny-split`, `conv-match-version-exact-256-entries-converts`, `conv-pre-exact-several-deny-excludes`, `conv-pre-exact-several-allow-constraint-excludes`, `conv-pre-exact-several-match-true`.
- The converted rules follow the order of the entries: `conv-ver-exact-several-allow-split-order-kept`.
- Entries that are equal as versions each get a rule: `conv-ver-exact-several-versions-equal-as-versions`.
- An entry that is not a version gets no rule, and the index in an id counts every entry: `conv-ver-exact-several-allow-non-version-entries`, `conv-ver-exact-several-deny-non-version-ascii-entry`.
- An `Exact` with one entry that is a version among several: the id of its one converted rule has the index of the entry, and the position decides it: `conv-ver-exact-several-allow-one-version-entry-second`, `conv-ver-exact-several-allow-one-version-entry-first`.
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
  `UnsupportedVersion` applies to an entry that is not a version on an Allow rule, and on a Deny rule only when its `Version` has no 2.x form; the neighbour that gives none is `conv-ver-exact-several-deny-non-version-ascii-entry`.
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
- A rule whose `Version` has no 2.x form is not split by version either, so it has one converted rule with the id of the rule.
- The index in the id of a converted rule is that of the entry in the whole `Exact`, so an entry that is not a version leaves a gap.
- A 1.x `Id` that equals the stem, or continues it with a character other than `.`, does not force the next stem; one that starts with the stem and `.` does, whatever follows.
- A Deny rule whose `Version` has a 2.x form gives no difference for an `Exact` entry that is an ASCII string and not a version, and the entry gets no converted rule.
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
- §validity: an editor does not save a converted document whose file would exceed the size limit, and reports `DocumentTooLarge` for it; no conversion case observes a save.

## Met by the suite as a whole

- §validity: a runner checks that every expected converted document is a valid 2.x policy document, and a runner that runs a converter checks the text that the implementation writes for its converted document in the same way.
- §agreement: both implementations passing these cases, which fix the converted document, the differences and the refusal reason, is the evidence that they agree.
- §differences and §reasons are closed sets: every case uses only listed codes, so a runner comparing exactly also rejects other codes.

## Left unchecked

- A converted document larger than the size limit, because a runner checks every expected document against the 2.x rules, the size limit included, so no case expects one, although a few dozen rules that are split by version give one.
- Simple uppercase mapping outside ASCII is checked in folded forms for two characters only, and not in the comparison of source names.
- Lists near their largest sizes other than those of §match are checked with small inputs only.
- An input that breaks several rules of §input at once is checked only for `InvalidDocument` being listed once.
- Count bounds are checked at their limits for `Managers`, `SourceNames`, `PackageIdentifiers.Patterns` and `Version.Exact`; `PackageIdentifiers.Exact` shares the bound of `Patterns` and is checked for its characters and lengths only.
