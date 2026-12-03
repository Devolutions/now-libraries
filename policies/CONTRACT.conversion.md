# Policy conversion contract

This contract defines how a policy document in format 1.x converts to format 2.x, which differences a conversion reports, and when a document is refused instead.
The parties are the package broker inside Devolutions Agent, which converts a 1.x policy file when it loads it, and editors, such as RDM and UniGetUI, which convert a 1.x file and save it as 2.x.
The broker converts with a Rust implementation and editors with a C# implementation, and every rule here binds both.
[`CONTRACT.policy.md`](CONTRACT.policy.md) defines format 2.x and how a policy decides a request, and its terms keep their meaning here.
[`INTENT.legacy.md` §format-1](INTENT.legacy.md#format-1) explains the choices; this contract states the rules.

<a id="definitions"></a>
## Definitions

<a id="def-1x-document"></a>
### 1.x document

A 1.x document is an input that satisfies every rule of [§input](#input).

<a id="def-converter"></a>
### Converter

A converter is an implementation of this contract.
Its input is a sequence of bytes, and its result is a conversion or a refusal ([§result](#result)).

<a id="def-converted-document"></a>
### Converted document

The converted document of a 1.x document is the 2.x policy document that [§converted](#converted) defines for it.

<a id="def-converted-rule"></a>
### Converted rule

A converted rule is a rule of the converted document that stands for a 1.x rule.
A 1.x rule has no converted rule when it is omitted ([§omitted-rules](#omitted-rules)), and otherwise the converted rules that [§converted-operations](#converted-operations) and [§converted-version](#converted-version) give it.
The default rule ([§converted-default](#converted-default)) is not a converted rule.

<a id="def-difference"></a>
### Difference

A difference is an entry of the closed set of [§differences](#differences): a 1.x construct that the converted document does not carry over exactly, a 1.x rule that matches no request, a 1.x `Range` that matches no version, or a 1.x setting that [§meaning](#meaning) judges from what the broker runs rather than from what the client declares.
A conversion lists its differences, and a conversion without any decides every request as the 1.x document does ([§faithfulness](#faithfulness)).
*Avoid:* warning, which [CONTRACT.policy.md §risk-guidance](CONTRACT.policy.md#risk-guidance) uses for a valid 2.x document.

<a id="def-refusal"></a>
### Refusal

A refusal is the result for an input that has no converted document.
It carries one refusal reason ([§reasons](#reasons)).
*Avoid:* error, failure; a refusal is a defined result.

<a id="def-criterion"></a>
### Criterion

A criterion is a key of a 1.x rule's `Match` ([§match](#match)).
*Avoid:* condition, which is a key of a 2.x selection.

<a id="def-opt-in-setting"></a>
### Opt-in setting

An opt-in setting is a `Match` key or a `Constraints` key of a row of [§opt-in-settings](#opt-in-settings).
A request has a row's opt-ins when it uses at least one opt-in of that row.

<a id="def-effective-operations"></a>
### Effective operations

The effective operations of a 1.x rule are the entries of its `Operations` in their order, or `Install`, `Update` and `Uninstall` in that order when it has none.

<a id="def-1x-outcome"></a>
### 1.x outcome

The 1.x outcome is what a 1.x document decides for a request at an evaluation time: `Allow` or `Deny`, and whether it is audited ([§outcome](#outcome)).

<a id="general"></a>
## General rules

These rules apply throughout this contract and are not repeated.

<a id="result"></a>
### Result

The result of a converter depends only on the bytes of its input, never on the time, the machine or an earlier conversion.
The result for a 1.x document is a conversion: its converted document and its differences.
The result for every other input is a refusal.
Two converted documents are the same when they are equal as JSON values: objects with the same keys and the same value for each key, lists with the same entries in the same order, strings with the same code points, and numbers with the same value.
A converter is free in everything else about the text it writes, such as key order, whitespace and escapes.
The order of list entries is fixed here, although [CONTRACT.policy.md §json](CONTRACT.policy.md#json) gives it no meaning, so that both implementations save the same document for the same file.
A value that this contract copies keeps its exact code points, and a copied list keeps its entries in their order, repeated entries included.

<a id="absent"></a>
### Absent values

In a 1.x document, `null` as the value of one of these keys means that the key is absent: `ValidFrom`, `ValidUntil`, `Description`, `SupportUrl`, `AuditMode`, `Reason`, `Constraints`, `PackageIdentifiers`, `Version`, `MinVersion`, `MaxVersion` and the eight boolean criteria of [§match](#match).
Anywhere else, `null` is a value of the wrong type.
An empty list as the value of `Operations`, `Managers`, `SourceNames`, `Scopes`, `Architectures`, `ExecutionElevation` or one of the four lists of [§constraints](#constraints) also means that the key is absent.
Every rule of this contract about a present or absent key, and every JSON Pointer it gives, applies after these replacements, so no pointer names a key that they make absent.

<a id="lengths"></a>
### Lengths and entries

The length of a string is its number of code points.
The entries of a list are distinct when no two of them have the same code points.

<a id="input"></a>
## 1.x document

The rules of [CONTRACT.policy.md §json](CONTRACT.policy.md#json) on encoding, size, the byte order mark, malformed documents and keys apply to the input, and [§absent](#absent) replaces its rule on `null`.
In every object of this section, a required key is present, no key appears twice, no key appears that the object's table does not list, and every value has the type and the domain its table gives.

<a id="document-keys"></a>
### Top-level keys

| Key                   | Required | Value                                                     |
| --------------------- | -------- | --------------------------------------------------------- |
| `PolicyFormatVersion` | yes      | a 1.x format version ([§format-version](#format-version)) |
| `Metadata`            | yes      | a metadata object ([§metadata](#metadata))                |
| `Enforcement`         | yes      | an enforcement object ([§enforcement](#enforcement))      |
| `Rules`               | yes      | a list of rules, possibly empty ([§rules](#rules))        |

<a id="format-version"></a>
### Format version

A 1.x format version is a string made of `1.`, a number, `.` and a number, where a number is `0` or a sequence of ASCII digits that does not start with `0`, and the value of each number is at most 18446744073709551615.
So `1.0.0` and `1.12.3` are 1.x format versions, and `1.0`, `1.01.0`, `2.0.0` and `v1.0.0` are not.

<a id="identifiers"></a>
### Identifiers

An identifier is a string of 1 to 128 characters: an ASCII letter or digit followed by ASCII letters, digits, `.`, `_`, `:` and `-`.

<a id="metadata"></a>
### Metadata

| Key           | Required | Value                                                                         |
| ------------- | -------- | ----------------------------------------------------------------------------- |
| `Id`          | yes      | an identifier ([§identifiers](#identifiers))                                  |
| `Publisher`   | yes      | a non-empty string                                                            |
| `Revision`    | yes      | an integer from 1 to 2147483647, written without a fraction or an exponent    |
| `PublishedAt` | yes      | a timestamp ([CONTRACT.policy.md §timestamps](CONTRACT.policy.md#timestamps)) |
| `ValidFrom`   | no       | a timestamp                                                                   |
| `ValidUntil`  | no       | a timestamp                                                                   |
| `Description` | no       | a string                                                                      |
| `SupportUrl`  | no       | a string of length at most 2048 that starts with `http://` or `https://`, ignoring ASCII case, followed by at least one character |

When `ValidFrom` and `ValidUntil` are both present, `ValidFrom` is earlier than `ValidUntil`.

<a id="enforcement"></a>
### Enforcement

| Key               | Required | Value                           |
| ----------------- | -------- | ------------------------------- |
| `DefaultDecision` | yes      | `Allow` or `Deny`               |
| `AuditMode`       | no       | a boolean; absent means `false` |

<a id="rules"></a>
### Rules

| Key           | Required | Value                                                                      |
| ------------- | -------- | -------------------------------------------------------------------------- |
| `Id`          | yes      | an identifier ([§identifiers](#identifiers))                               |
| `Enabled`     | no       | a boolean; absent means `true`                                             |
| `Priority`    | yes      | an integer from 0 to 4294967295, written without a fraction or an exponent |
| `Decision`    | yes      | `Allow` or `Deny`                                                          |
| `Reason`      | no       | a string                                                                   |
| `Match`       | yes      | a match object ([§match](#match))                                          |
| `Constraints` | no       | a constraints object ([§constraints](#constraints))                        |

No two rules have the same `Id`.
A rule whose `Decision` is `Deny` has no `Constraints`.

<a id="match"></a>
### Match

A match object has at least one key, and every key is optional.
The operations, manager identifiers, scopes and architectures are those of [CONTRACT.policy.md §request-properties](CONTRACT.policy.md#request-properties) and [§managers](CONTRACT.policy.md#managers).

| Key                  | Value                                                     |
| -------------------- | --------------------------------------------------------- |
| `Operations`         | a list of distinct operations                             |
| `Managers`           | a list of at most 16 distinct manager identifiers         |
| `SourceNames`        | a list of at most 128 distinct strings of length 1 to 128 |
| `PackageIdentifiers` | a package identifiers object, below                       |
| `Version`            | a version object, below                                   |
| `Scopes`             | a list of distinct scopes                                 |
| `Architectures`      | a list of distinct architectures                          |
| `ExecutionElevation` | a list of distinct values among `Standard` and `Elevated` |
| `Interactive`, `SkipHashCheck`, `PreRelease`, `HasCustomParameters`, `HasCustomInstallLocation`, `HasPrePostCommands`, `HasKillBeforeOperation`, `HasUninstallPrevious` | a boolean |

A match object with `SourceNames` has `Managers` with exactly one entry.

A package identifiers object has exactly one of these keys.

| Key        | Value                                                   |
| ---------- | ------------------------------------------------------- |
| `Exact`    | a list of 1 to 1024 distinct strings of length 1 to 256, made only of ASCII letters, digits and the characters `. - _ + @ / : [ ] , # $ % { }` |
| `Patterns` | a list of 1 to 1024 distinct strings of length 1 to 256 |

A version object has exactly one of these keys.

| Key     | Value                                                  |
| ------- | ------------------------------------------------------ |
| `Exact` | a list of 1 to 256 distinct strings of length 1 to 128 |
| `Range` | a range object, below                                  |

A range object has `MinVersion`, `MaxVersion` or both.

| Key                 | Required | Value                           |
| ------------------- | -------- | ------------------------------- |
| `MinVersion`        | no       | a range bound, below            |
| `MaxVersion`        | no       | a range bound, below            |
| `IncludePrerelease` | no       | a boolean; absent means `false` |

A range bound is a version as [Semantic Versioning 2.0.0][semver] defines it, of length at most 128, whose major, minor and patch numbers are each at most 18446744073709551615.

<a id="constraints"></a>
### Constraints

Every key of a constraints object is optional, and a constraints object may have no key.

| Key                              | Value                                |
| -------------------------------- | ------------------------------------ |
| `AllowInteractive`, `AllowSkipHashCheck`, `AllowPreRelease`, `AllowCustomInstallLocation`, `AllowCustomParameters`, `AllowPrePostCommands`, `AllowKillBeforeOperation`, `AllowUninstallPrevious`, `AllowUpgrade` | a boolean; absent means `true` |
| `AllowedInstallLocationPatterns` | a list of strings of length 1 to 256 |
| `AllowedCustomParameters`        | a list of strings of length 1 to 512 |
| `AllowedCustomParameterPatterns` | a list of strings of length 1 to 512 |
| `DeniedCustomParameters`         | a list of strings of length 1 to 512 |

These four lists may repeat an entry with no effect.

<a id="meaning"></a>
## Meaning of a 1.x document

This section states what a 1.x document decides, which is what a conversion is measured against ([§faithfulness](#faithfulness)).
It reads a request as [CONTRACT.policy.md §requests](CONTRACT.policy.md#requests) does: the request is a well-formed package request, and its properties, its opt-ins, what is unknown, and every comparison of text, patterns and versions are those of that contract.
It therefore states what a 1.x document decides for a package request, whatever a reader of the earlier request encoding decides.
In the earlier request encoding, a client declares whether it accepts pre-release versions and names a source with an uninstall, and such a reader judges the source names and pre-release settings of a 1.x document from those declarations ([INTENT.legacy.md §format-1](INTENT.legacy.md#format-1)).
This section judges them from what the broker runs: a source name places no constraint on an Uninstall ([§criteria](#criteria)), and a pre-release setting tests the version that the command installs ([§pre-release-settings](#pre-release-settings)).
So a converted document may allow a request that such a reader denies, or deny one that it allows.

<a id="outcome"></a>
### Outcome

The 1.x outcome of a request under a 1.x document at an evaluation time is the first of these that applies.

1. When the check `UnreadableRequest`, `ValidityWindow`, `InstallLocation` or `MissingVersion` of [CONTRACT.policy.md §precedence](CONTRACT.policy.md#precedence) holds, with the document's `ValidFrom` and `ValidUntil` as the validity window, the outcome is `Deny`, not audited.
2. When the rules decide `Allow`, the outcome is `Allow`, not audited.
3. When `AuditMode` is `true`, the outcome is `Allow`, audited.
4. Otherwise the outcome is `Deny`, not audited.

The rules decide as the matching rule ([§rule-matching](#rule-matching)) with the lowest `Priority` number says, and as a Deny rule says when an Allow rule and a Deny rule both match with that number.
When no rule matches, the rules decide as `DefaultDecision` says.

<a id="rule-matching"></a>
### Matching rules

A criterion matches, does not match, or is unknown, as [§criteria](#criteria) states.
A rule whose `Enabled` is `false` never matches.
An enabled Allow rule matches a request when every criterion of its `Match` matches and its constraints pass ([§constraints-meaning](#constraints-meaning)).
An enabled Deny rule matches a request when no criterion of its `Match` does not match, so an unknown criterion counts as matching.

<a id="criteria"></a>
### Criteria

Where this table says "as the condition", the criterion matches, does not match or is unknown as that condition of [CONTRACT.policy.md §selection](CONTRACT.policy.md#selection) does with the criterion's entries as its value.

| Criterion            | Matches                                                                                  |
| -------------------- | ---------------------------------------------------------------------------------------- |
| `Operations`         | as the condition `Operations`                                                            |
| `Managers`           | when the request's manager is an entry; never unknown                                    |
| `SourceNames`        | on an Install or Update, as the condition `Sources` with one `Source` selector of the rule's manager per entry; always on an Uninstall |
| `PackageIdentifiers` | as the condition `Packages` with the entries of `Exact` or `Patterns` as patterns        |
| `Version`            | as [§version-meaning](#version-meaning) states                                           |
| `Scopes`             | as the condition `Scopes`                                                                |
| `Architectures`      | as the condition `Architectures`                                                         |
| `ExecutionElevation` | when the request's elevation is `NonElevated` and `Standard` is an entry, or is `Elevated` and `Elevated` is an entry; never unknown |
| an opt-in setting of `Match` | when its value is `true` and the request has its row's opt-ins, or its value is `false` and the request has none of them ([§opt-in-settings](#opt-in-settings)); never unknown |
| `PreRelease`         | as [§pre-release-settings](#pre-release-settings) states                                 |

On an Uninstall, `SourceNames` places no constraint, because no command the broker builds limits an uninstall to the packages installed from a source ([CONTRACT.policy.md §managers](CONTRACT.policy.md#managers)), so a source name decides nothing about what the uninstall removes; the rule's `Managers` still tests the manager.
`ExecutionElevation` tests the request's `Elevation` alone, because every package request whose `Scope` is `Machine` is `Elevated` ([CONTRACT.wire.md §package-request](CONTRACT.wire.md#package-request)).

<a id="version-meaning"></a>
### Version criterion

A `Version` criterion does not match an Uninstall and is never unknown for one, whatever the rule's `Decision`.
For an Install or Update:

- `Range` matches as a version condition ([CONTRACT.policy.md §version-condition](CONTRACT.policy.md#version-condition)) whose `Minimum` is `MinVersion` and whose `Maximum` is `MaxVersion`;
- on an Allow rule, unless `IncludePrerelease` is `true`, `Range` also does not match a version that is a pre-release ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme));
- on a Deny rule, `IncludePrerelease` has no effect;
- a `Range` whose `MinVersion` is higher than its `MaxVersion` matches no version, and is unknown when a version condition is;
- an `Exact` entry that is a version ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme)) matches as a version condition whose `Minimum` and `Maximum` are both that entry;
- an `Exact` entry that is not a version matches a request whose version equals it ignoring case ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison)), is unknown when the request's version is unknown, and otherwise does not match;
- `Exact` matches when one of its entries matches, otherwise is unknown when one of its entries is unknown, and otherwise does not match.

<a id="opt-in-settings"></a>
### Opt-in settings

Each row names the opt-ins that its `Match` key and its `Constraints` key test.

| `Match` key                | `Constraints` key            | Opt-ins                                  |
| -------------------------- | ---------------------------- | ---------------------------------------- |
| `Interactive`              | `AllowInteractive`           | `Interactive`                            |
| `SkipHashCheck`            | `AllowSkipHashCheck`         | `SkipHashCheck`                          |
| `HasCustomInstallLocation` | `AllowCustomInstallLocation` | `CustomInstallLocation`                  |
| `HasCustomParameters`      | `AllowCustomParameters`      | `CustomParameters`, `InstallerArguments` |
| `HasPrePostCommands`       | `AllowPrePostCommands`       | `PrePostCommands`                        |
| `HasKillBeforeOperation`   | `AllowKillBeforeOperation`   | `KillBeforeOperation`                    |
| `HasUninstallPrevious`     | `AllowUninstallPrevious`     | `UninstallPrevious`                      |
| none                       | `AllowUpgrade`               | `NoUpgrade`                              |

`InstallerArguments` shares the row of `CustomParameters`, because format 1.x knows installer arguments only as custom parameters: the option `--custom` or `--override` and its value.

<a id="constraints-meaning"></a>
### Constraints

The constraints of an Allow rule pass for a request when all of these hold; a rule without `Constraints` has every key absent.

- No `Constraints` key of [§opt-in-settings](#opt-in-settings) is `false` while the request has its row's opt-ins.
- When the request uses `CustomInstallLocation` and `AllowedInstallLocationPatterns` is present, its location is covered by a grant whose `Patterns` is that list ([CONTRACT.policy.md §grants](CONTRACT.policy.md#grants)).
- The rule's lists admit each custom parameter of the request.
- When the request uses `InstallerArguments`, the rule's lists admit its option and its `Arguments`, where the option is `--custom` when its `Mode` is `Append` and `--override` when it is `Replace`.
- `AllowPreRelease` is not `false`, or the request is an Uninstall, or the pre-release exclusion matches it ([§pre-release-settings](#pre-release-settings)).

A rule's lists admit a string when it matches no pattern of `DeniedCustomParameters` and, when `AllowedCustomParameters` or `AllowedCustomParameterPatterns` is present, it equals an entry of `AllowedCustomParameters` ignoring case ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison)) or matches a pattern of `AllowedCustomParameterPatterns`.
An entry of `AllowedCustomParameters` is not a pattern, so a `*` in it stands only for itself.

<a id="pre-release-settings"></a>
### Pre-release settings

`PreRelease` and `AllowPreRelease` test the version that an Install or Update installs.
The pre-release exclusion is the version condition `{ "Prerelease": "Exclude" }`, which matches an Install or Update, does not match it or is unknown as [CONTRACT.policy.md §version-condition](CONTRACT.policy.md#version-condition) states.
`PreRelease` with the value `false` matches every Uninstall, because an Uninstall installs no version, and matches an Install or Update as the pre-release exclusion does.
`PreRelease` with the value `true` does not match an Uninstall and is never unknown for one; it matches an Install or Update that the pre-release exclusion does not match, does not match one that the exclusion matches, and is unknown when the exclusion is.
A 1.x rule excludes pre-releases when its `Match` has `PreRelease` with the value `false` or its `Constraints` has `AllowPreRelease` with the value `false`.
`AllowPreRelease` with the value `true` places no constraint.
A package request has no member by which the client says that it accepts pre-release versions ([INTENT.wire.md §fields](INTENT.wire.md#fields)), so the version that the command installs is all that these settings can test.

<a id="converted"></a>
## Converted document

Where a 1.x construct has no exact 2.x form, this section gives the form that stands for it, and [§differences](#differences) names the construct.

<a id="converted-document"></a>
### Top-level keys

| Key                   | Present                    | Value                                                    |
| --------------------- | -------------------------- | -------------------------------------------------------- |
| `PolicyFormatVersion` | always                     | `"2.0.0"`                                                |
| `Metadata`            | always                     | [§converted-metadata](#converted-metadata)               |
| `Enforcement`         | when `AuditMode` is `true` | `{ "AuditMode": true }`                                  |
| `TrustedSources`      | always                     | [§converted-trusted-sources](#converted-trusted-sources) |
| `Rules`               | always                     | [§converted-rules](#converted-rules)                     |

<a id="converted-metadata"></a>
### Metadata

`Metadata` has a copy of `Id`, `Publisher`, `Revision` and `PublishedAt`, and of each of `ValidFrom`, `ValidUntil`, `Description` and `SupportUrl` that is present, and no other key.
The converted document keeps `Id` and `Revision` because it is the same policy in another format.
So, for a broker whose accepted policy is that converted document, the revision check of a replacement ([CONTRACT.wire.md §replacement](CONTRACT.wire.md#replacement)) gives `RevisionNotHigher` for a document with the same `Id` whose `Revision` is not higher, the converted document itself included, and passes a document with the same `Id` and a higher `Revision`; the other checks of a replacement apply as they do to any document.

<a id="converted-trusted-sources"></a>
### Trusted sources

`TrustedSources` has one selector `{ "Manager": <identifier>, "AnySource": true }` for each manager identifier, in the order of [CONTRACT.policy.md §managers](CONTRACT.policy.md#managers).
Format 1.x has no list of trusted sources and accepts every source that its rules let through, which these selectors say explicitly.

<a id="converted-rules"></a>
### Rules

`Rules` has the converted rules of each 1.x rule, in the order of the 1.x rules, followed by the default rule when `DefaultDecision` is `Allow` ([§converted-default](#converted-default)).
A rule whose `Enabled` is `false` converts like any other rule and gives the same differences, so that the saved document keeps it; only [§priority-order](#priority-order) and [§grants-overlap](#grants-overlap) leave it out.
Enabling it in the saved document is an edit of a 2.x document, whose result this contract does not compare with the 1.x document.

| Key        | Present                                        | Value                                                    |
| ---------- | ---------------------------------------------- | -------------------------------------------------------- |
| `Id`       | always                                         | a copy of `Id`, except where [§converted-operations](#converted-operations) or [§converted-version](#converted-version) gives the converted rule another id |
| `Enabled`  | when `Enabled` is `false`                      | `false`                                                  |
| `Decision` | always                                         | a copy of `Decision`                                     |
| `Reason`   | when `Reason` is present                       | a copy of `Reason`                                       |
| `Select`   | always                                         | [§converted-select](#converted-select)                   |
| `Except`   | when one of its entries is present             | `{ "Operations": ["Install", "Update"], "Version": { "Prerelease": "Exclude" } }` when `Match` has `PreRelease` with the value `true`, then the entry that [§converted-version](#converted-version) gives a Deny rule whose `Version` names no version |
| `Grants`   | on an Allow rule, when it has at least one key | [§converted-grants](#converted-grants), then [§grants-overlap](#grants-overlap) |
| `Forbids`  | on a Deny rule, when it has at least one key   | [§converted-forbids](#converted-forbids)                 |

The `Except` entry whose `Version` is `{ "Prerelease": "Exclude" }` is the pre-release exclusion ([§pre-release-settings](#pre-release-settings)) with the operations it can apply to, so the converted rule leaves out every install and update that the exclusion matches.
`Priority` has no counterpart: a Deny rule wins whatever its `Priority` ([§priority-order](#priority-order)).

<a id="omitted-rules"></a>
### Omitted rules

A 1.x rule is omitted, so it has no converted rule, when one of these holds:

- it is an Allow rule and an opt-in setting of its `Match` is `true`, because whether a 2.x Allow rule is applicable never depends on the opt-ins a request uses, so a converted rule would allow requests without the opt-in;
- it has no kept operation ([§converted-operations](#converted-operations)), because it matches no request;
- it is an Allow rule and its `Version` has no 2.x form ([§converted-version](#converted-version)), because no version condition selects only the requests that its `Version` matches, and a converted rule without one would let other versions through.

<a id="converted-operations"></a>
### Operations and uninstalls

The kept operations of a 1.x rule are its effective operations, without `Uninstall` when its `Match` has `Version` or has `PreRelease` with the value `true`, which changes no outcome, because such a rule matches no Uninstall ([§version-meaning](#version-meaning), [§pre-release-settings](#pre-release-settings)).

A rule that is not omitted is split when its kept operations include `Uninstall`, and its `Match` has `SourceNames` or the rule excludes pre-releases ([§pre-release-settings](#pre-release-settings)).
Such a rule tests a source name or a version on installs and updates and neither on uninstalls, while a 2.x selection that tests one of them has `Operations` without `Uninstall` ([CONTRACT.policy.md §selection](CONTRACT.policy.md#selection)).
A rule that is not split has one converted rule, or the converted rules that [§converted-version](#converted-version) gives it when it is split by version, and the operations of each are the kept operations.
A split rule has a converted rule whose operations are the kept operations without `Uninstall`, unless no operation is left, followed by an uninstall rule, whose only operation is `Uninstall`.

The uninstall rule has the `Enabled`, `Decision`, `Reason`, and `Grants` or `Forbids` that [§converted-rules](#converted-rules) gives the rule, and its `Select` tests neither a source name nor a version ([§converted-select](#converted-select)).
The `Id` of the uninstall rule is a copy of the rule's `Id` when it is the rule's only converted rule.
Otherwise it is the first of `<Id>.Uninstall`, `<Id>.Uninstall.2`, `<Id>.Uninstall.3` and so on, each next one with the next integer, that is not the `Id` of a rule of the 1.x document, where `<Id>` is the rule's `Id`.

<a id="converted-select"></a>
### Select

`Select` has exactly the conditions whose row applies, so it is `{}` when none does.

| Condition       | Present when                                            | Value                                                         |
| --------------- | ------------------------------------------------------- | ------------------------------------------------------------- |
| `Operations`    | `Match` has `Operations`, `Version`, `SourceNames` or `PreRelease`, or the rule excludes pre-releases ([§pre-release-settings](#pre-release-settings)) | the operations of the converted rule ([§converted-operations](#converted-operations)), in the order of the effective operations |
| `Sources`       | `Match` has `Managers`                                  | below                                                         |
| `Packages`      | `Match` has `PackageIdentifiers`                        | a copy of its `Exact` or `Patterns`                           |
| `Version`       | the converted rule is not an uninstall rule, and [§converted-version](#converted-version) gives the condition at least one key | [§converted-version](#converted-version) |
| `Scopes`        | `Match` has `Scopes`                                    | a copy of it                                                  |
| `Architectures` | `Match` has `Architectures`                             | a copy of it                                                  |
| `Elevation`     | `Match` has `ExecutionElevation` with exactly one entry | `NonElevated` for `Standard`, `Elevated` for `Elevated`       |

`Sources` is:

- without `SourceNames`, one `{ "Manager": <entry>, "AnySource": true }` per entry of `Managers`, in its order;
- with `SourceNames`, on an uninstall rule, the one selector `{ "Manager": <the manager>, "AnySource": true }`;
- with `SourceNames`, on any other converted rule, one `{ "Manager": <the manager>, "Source": <entry> }` per entry of `SourceNames`, in its order.

`ExecutionElevation` with both values places no constraint, so it adds no condition.

<a id="converted-version"></a>
### Version

A 2.x version condition is one range of versions, and it is unknown for a request whose version is not a version ([CONTRACT.policy.md §version-condition](CONTRACT.policy.md#version-condition), [§version-scheme](CONTRACT.policy.md#version-scheme)).
An `Exact` entry that is not a version matches by its text ([§version-meaning](#version-meaning)), which no version condition does.
An `Exact` entry is a case variant of a version when it is not a version and replacing each `ı` (U+0131) in it by `i` and each `ſ` (U+017F) by `s` gives one, as for `1.0-ſ` and not for `latestſ`.
The lowest version of a case variant is the string that this replacement gives with each of its ASCII letters in upper case, a `v` at its start and the letters of its build metadata included, and its highest version is that string with each of its ASCII letters in lower case, so those of `1.0-ſ` are `1.0-S` and `1.0-s`, and those of `v1.0+ı` are `V1.0+I` and `v1.0+i`.
An entry of an `Exact` is kept when it is a version, or when the rule is a Deny rule and the entry is a case variant of a version.
The `Version` of a rule has no 2.x form when one of these holds:

- it has a `Range` to which `EmptyVersionRange` applies ([§differences](#differences));
- it has an `Exact` and no entry of the `Exact` is kept.

An Allow rule whose `Version` has no 2.x form is omitted ([§omitted-rules](#omitted-rules)).
A Deny rule whose `Version` has no 2.x form is not omitted for that reason, and its operations still exclude `Uninstall` ([§converted-operations](#converted-operations)), so it is omitted when no operation is left ([§omitted-rules](#omitted-rules)).

The `Version` of a Deny rule names no version when it has no 2.x form.
Such a `Version` matches no request whose version is a version, so the rule can match only a request whose version is unknown or is not a version ([§version-meaning](#version-meaning)): a `Range` of this kind matches no version, and a request version that equals an `Exact` entry of this kind ignoring case is not a version.
A version has only ASCII characters, and `ı` and `ſ` are the only code points above U+007F whose simple uppercase mapping is an ASCII character ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison)), so an entry that equals a version ignoring case has only ASCII characters, `ı` and `ſ`.
Replacing `ı` by `i` and `ſ` by `s` keeps the simple uppercase mapping of each character, so it gives a string of ASCII characters that equals the same version ignoring case, and the version scheme accepts a string whatever the case of its ASCII letters, so that string is a version.
So an entry that is not a version equals a version ignoring case only when it is a case variant of a version, which no entry of this kind is.
The converted rule of such a rule selects those requests and no other: its `Version` condition has `Minimum` and `Maximum` with the value `"0"`, and its `Except` has the entry `{ "Operations": ["Install", "Update"], "Version": { "Minimum": "0", "Maximum": "0" } }` ([§converted-rules](#converted-rules)).
A request whose version is a version either does not satisfy the condition of `Select` or matches that entry, so the converted rule is not applicable to it.
A request whose version is unknown or is not a version makes both unknown, so the converted rule is applicable to it unless another condition of its `Select` does not match ([CONTRACT.policy.md §applicability](CONTRACT.policy.md#applicability)).
Any version in place of `0` would make the converted rule applicable to the same requests; the fixed version `0` makes every converter write the same document and report the same `PriorityOrder` differences.
For a `Range`, these are the requests that the 1.x rule matches.
For an `Exact`, the converted rule also denies a request whose version is not a version and equals no entry, and `UnsupportedVersion` applies to each entry ([§differences](#differences)).
[§rule-pairs](#rule-pairs) reads this condition by its `Minimum` and `Maximum` like any other, so its `Version` condition does not make this Deny rule disjoint from an Allow rule whose `Version` condition has no `Minimum` higher than `0` and no `Maximum` lower than `0`, and `PriorityOrder` can then name that Allow rule, although no request makes both applicable: an Allow rule with a `Version` condition is applicable only to a request whose version is a version, and this Deny rule only to one whose version is unknown or is not a version.

A case variant of a version equals a version ignoring case, as `1.0-ſ` equals `1.0-S` and `1.0-s`, so a Deny rule with one can match a request whose version is a version, by its text.
Each version that it equals ignoring case is the string that the replacement gives, with each of its ASCII letters in either case.
None of them is lower than its lowest version or higher than its highest version: the case of a letter changes a comparison only in a pre-release identifier, where [Semantic Versioning 2.0.0][semver] orders two identifiers that have a letter by their ASCII characters, and every upper-case ASCII letter comes before every lower-case one.
So a version condition whose `Minimum` is the lowest version and whose `Maximum` is the highest version matches every request that the entry matches and whose version is a version.
A request whose version is unknown or is not a version makes the condition unknown, so the converted Deny rule is applicable to it.
The condition also matches the other versions of that range, such as `1.0-T` and `1.0.0-s` for `1.0-ſ`, so the converted rule denies requests that the 1.x rule does not, and `UnsupportedVersion` applies to the entry ([§differences](#differences)).
The two bounds are the same version, so the range is one version, when the entry has no ASCII letter, `ı` or `ſ` in a pre-release, as for `1.0+ı`.

A rule that is not omitted is split by version when its `Version` has a 2.x form and more than one entry of its `Exact` is kept, so that the converted document tests each of these entries, where one version condition tests a single range.
Such a rule has one converted rule for each kept entry of the `Exact`, in the order of the entries, also when two of them stand for the same versions, and these converted rules differ only in their `Id` and in the `Minimum` and `Maximum` of their `Version` condition.
A rule whose `Version` has a 2.x form and that is not split by version has one converted rule, which keeps the rule's `Id` ([§converted-rules](#converted-rules)) and, with an `Exact`, stands for its one kept entry.
Either way, an entry that is not kept has no converted rule.
On an Allow rule, the converted document then allows no request through that entry, and `UnsupportedVersion` applies to it ([§differences](#differences)).
On a Deny rule, the converted rules deny every request that such an entry matches, so it gives no difference: the entry is neither a version nor a case variant of one, so a request version that equals it ignoring case is not a version, as stated above; a request version that is unknown or is not a version makes the version condition of each converted rule unknown, which makes a Deny rule applicable ([CONTRACT.policy.md §applicability](CONTRACT.policy.md#applicability)).
A rule that is split by version has no uninstall rule, because a rule with `Version` has no `Uninstall` among its kept operations, so it is not split ([§converted-operations](#converted-operations)).

The `Id` of the converted rule of entry `k` of the `Exact` of a rule that is split by version is `<stem>.<k>`, where `k` is the entry's index, counted from 0 and written in ASCII decimal digits without a leading zero, `0` for the first entry.
The stem is the first of `<Id>.Version`, `<Id>.Version.2`, `<Id>.Version.3` and so on, each next one with the next integer, such that no rule of the 1.x document has an `Id` that starts with the stem followed by `.`, where `<Id>` is the rule's `Id`.
That `Id` equals no `Id` of a rule of the 1.x document, by the choice of the stem, so it equals no id that a converted rule copies from its 1.x rule.
Every other id of an uninstall rule is `<Id>.Uninstall`, or `<Id>.Uninstall.` and an integer ([§converted-operations](#converted-operations)), and the id of the default rule is `DefaultDecision.Allow`, or `DefaultDecision.Allow.` and an integer ([§converted-default](#converted-default)).
Split at each `.`, the last element that is not an integer is `Uninstall` in the first, `Allow` in the second and `Version` in `<stem>.<k>`, so `<stem>.<k>` equals neither.
It equals no `Id` of a converted rule of another rule that is split by version, because two rules with different ids have different stems.

The `Version` condition has these keys and no other:

- for a `Range` whose `Version` has a 2.x form, `Minimum` with a copy of `MinVersion` when it is present, and `Maximum` with a copy of `MaxVersion` when it is present;
- for an `Exact` whose `Version` has a 2.x form, `Minimum` and `Maximum`: each a copy of the entry that the converted rule stands for when that entry is a version, and otherwise the lowest and the highest version of that case variant;
- for the `Version` of a Deny rule that names no version, `Minimum` and `Maximum`, each `"0"`;
- `Prerelease` with the value `Exclude`, when the rule excludes pre-releases ([§pre-release-settings](#pre-release-settings)), or is an Allow rule whose `Match` has a `Range` whose `IncludePrerelease` is not `true`.

So the `Version` condition of a rule that excludes pre-releases and whose `Match` has no `Version` is `{ "Prerelease": "Exclude" }`.

<a id="converted-grants"></a>
### Grants

A row of [§opt-in-settings](#opt-in-settings) is open on an Allow rule when its `Match` key is absent and its `Constraints` key is absent or `true`.
A `Match` key with the value `false` closes its row, as a `Constraints` key with the value `false` does: either way the rule lets no request through that has the row's opt-ins.
The pattern list of a rule is `["*"]` when `AllowedCustomParameters` and `AllowedCustomParameterPatterns` are both absent, and otherwise the entries of `AllowedCustomParameters` that contain no `*`, followed by the entries of `AllowedCustomParameterPatterns`.
An entry of `AllowedCustomParameters` that contains `*` is left out because a 2.x pattern would read its `*` as a wildcard.
The grants of an Allow rule have these keys and no other.

| Key                     | Present when                                      | Value                                    |
| ----------------------- | ------------------------------------------------- | ---------------------------------------- |
| `Interactive`, `SkipHashCheck`, `PrePostCommands`, `KillBeforeOperation`, `UninstallPrevious`, `NoUpgrade` | its row is open | `{}`       |
| `CustomInstallLocation` | its row is open                                   | `{ "Patterns": <list> }`, where the list is a copy of `AllowedInstallLocationPatterns`, or `["*"]` when that key is absent |
| `CustomParameters`      | its row is open and the pattern list is not empty | `{ "Patterns": <the pattern list> }`, with `"Except": <a copy of DeniedCustomParameters>` when that key is present |
| `InstallerArguments`    | its row is open, and `AllowedCustomParameters`, `AllowedCustomParameterPatterns` and `DeniedCustomParameters` are all absent | `{}` |

`AllowedInstallLocationPatterns` and the three custom parameter lists have no effect on a rule whose row is closed.
A rule with one of the three custom parameter lists does not grant `InstallerArguments`, because a 2.x grant of it has no patterns and so cannot let through only the arguments that the lists admit.
`Grants` of each converted rule of an Allow rule is these grants, unless [§grants-overlap](#grants-overlap) reduces them.

<a id="converted-forbids"></a>
### Forbids

`Forbids` of a Deny rule has one key for each opt-in of the row of each opt-in setting of its `Match` that is `true`.
The value is `{ "Patterns": ["*"] }` for `CustomParameters` and `CustomInstallLocation`, and `{}` for every other opt-in.
A Deny rule with no opt-in setting that is `true` has no `Forbids`, and an opt-in setting that is `false` has no counterpart in the converted rule.
So a Deny rule with two settings that are `true` denies a request that has the opt-ins of either row, and a Deny rule with a setting that is `false` also denies requests that have its row's opt-ins.

<a id="converted-default"></a>
### Default decision

When `DefaultDecision` is `Deny`, the converted document has no rule beyond the converted rules, because the default decision of format 2.x is always Deny.
When `DefaultDecision` is `Allow`, `Rules` ends with this default rule, a catch-all Allow rule that grants every opt-in:

```json
{
  "Id": "DefaultDecision.Allow",
  "Decision": "Allow",
  "Select": {},
  "Grants": {
    "Interactive": {},
    "SkipHashCheck": {},
    "CustomInstallLocation": { "Patterns": ["*"] },
    "CustomParameters": { "Patterns": ["*"] },
    "InstallerArguments": {},
    "PrePostCommands": {},
    "KillBeforeOperation": {},
    "UninstallPrevious": {},
    "NoUpgrade": {}
  }
}
```

Its `Id` is the first of `DefaultDecision.Allow`, `DefaultDecision.Allow.2`, `DefaultDecision.Allow.3` and so on, each next one with the next integer, that is not the `Id` of a rule of the 1.x document.
That `Id` never equals the id of an uninstall rule, which is the `Id` of a rule of the 1.x document or ends with `.Uninstall` or with `.Uninstall.` and an integer.

<a id="rule-pairs"></a>
### Pairs of rules

[§priority-order](#priority-order) and [§grants-overlap](#grants-overlap) compare 1.x rules whose `Enabled` is not `false`.
Two 1.x rules are disjoint when every converted rule of one is disjoint from every converted rule of the other, so an omitted rule is disjoint from every rule.
Two converted rules are disjoint when at least one of these holds for their `Select` objects:

- both have `Operations`, and no operation is in both;
- both have `Sources`, and no selector of one overlaps a selector of the other, where two selectors overlap when they name the same manager and either one has `AnySource` or their `Source` values are equal ignoring case ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison));
- both have `Packages`, and no pattern of one can share a name with a pattern of the other;
- both have `Version`, and the `Maximum` of one is lower than the `Minimum` of the other, whichever of the two has that `Maximum` ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme));
- both have `Scopes`, and no scope is in both;
- both have `Architectures`, and no architecture is in both;
- both have `Elevation`, with different values.

The folded form of a string replaces each code point by its simple uppercase mapping ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison)), then each run of one or more of `-`, `_` and `.` by one `-`.
The head of a pattern is its text before its first `*`, or the whole pattern when it has no `*`.
Two patterns can share a name unless one of these holds:

- neither contains `*`, and their folded forms differ;
- the folded form of neither head starts with the folded form of the other head.

Two package names that some manager's canonical form makes equal, or equal ignoring case, have the same folded form, and the folded form of a name starts with the folded form of the head of every pattern that matches it, so two patterns that cannot share a name never match the same package name ([CONTRACT.policy.md §package-identity](CONTRACT.policy.md#package-identity)).
This holds because every canonical form of that contract changes a name only by mapping ASCII letters to another case and by replacing a run of `-`, `_` and `.` with a non-empty run of those characters; a canonical form that changes a name in another way changes this test with it.
No request makes an Allow rule applicable together with a rule that is disjoint from it.
This test is the whole analysis: a converter performs no other, so two rules that no request makes both applicable, yet that the test does not find disjoint, count as not disjoint.
It reads `Select` alone, and of a `Version` only `Minimum` and `Maximum`, so neither `Except` nor `Prerelease` makes two rules disjoint.

<a id="priority-order"></a>
### Priority order

In format 1.x an Allow rule with a lower `Priority` number decides a request that a Deny rule also matches, and in format 2.x the Deny rule decides it.
The converted document keeps every Deny rule, so it denies such a request, and `PriorityOrder` names each Allow rule that can lose a request this way ([§differences](#differences)).
`PriorityOrder` applies to an enabled Allow rule that is not omitted when an enabled Deny rule has a higher `Priority` number, is not disjoint from the Allow rule ([§rule-pairs](#rule-pairs)) and is not kept apart from it by opt-ins.
Opt-ins keep the two apart when the Deny rule's converted rules have `Forbids`, which is the same in each of them ([§converted-rules](#converted-rules)), and no key of it is a key of the Allow rule's grants as [§converted-grants](#converted-grants) gives them.
A Deny rule whose `Priority` number is equal or lower decides such a request in both formats, so it gives no difference.

<a id="grants-overlap"></a>
### Grants overlap

In format 1.x an Allow rule lets a request through only when that one rule lets all its opt-ins through, and in format 2.x the grants of every applicable Allow rule add up.
So that no two converted rules together grant what neither 1.x rule allows, the grants of two enabled Allow rules that are not disjoint ([§rule-pairs](#rule-pairs)) are nested: one includes the other.
A set of grants includes another when it has every key of the other and, for each `CustomParameters` or `CustomInstallLocation` key of the other, its value either equals the other's value as a JSON value or is exactly `{ "Patterns": ["*"] }`.
A rule without grants has a set with no key.

When `DefaultDecision` is `Deny`, the grants of the enabled Allow rules that are not omitted are settled one rule after another, in the order of `Rules`.
The overlapping rules of an Allow rule are the earlier enabled Allow rules that are not disjoint from it.
When, for every overlapping rule, the rule's grants as [§converted-grants](#converted-grants) gives them include that rule's settled grants or are included in them, the rule's settled grants are its grants unchanged.
Otherwise `GrantsOverlap` applies to the rule ([§differences](#differences)), and its settled grants keep a key of its grants only when every overlapping rule's settled grants have it too.
A `CustomParameters` or `CustomInstallLocation` key is kept only when, in addition, the values that are not exactly `{ "Patterns": ["*"] }`, among the rule's own and those of its overlapping rules' settled grants, are all equal as JSON values; its value is then that common value, or `{ "Patterns": ["*"] }` when there is none.
`Grants` of each converted rule of the rule is its settled grants.

When `DefaultDecision` is `Allow`, or a rule's `Enabled` is `false`, `Grants` is as [§converted-grants](#converted-grants) gives it and `GrantsOverlap` does not apply.
With `DefaultDecision` `Allow` the default rule grants every opt-in to every request, as format 1.x then allows every request that no Deny rule decides.

<a id="differences"></a>
## Differences

This table is the closed set of differences.
Each difference carries its code and a [JSON Pointer][rfc6901] into the input, where `i` is the index of a rule in the input's `Rules` and `<key>` is the opt-in setting.
A rule can select `Winget` requests when its `Match` has no `Managers` or its `Managers` has the entry `Winget`.
Every row except the last two applies to each rule that meets it, whatever its `Enabled` and whether or not it is omitted.

| Difference                     | Applies when                                                                                   | Pointer                                          |
| ------------------------------ | ---------------------------------------------------------------------------------------------- | ------------------------------------------------ |
| `RequiredOptIn`                | an opt-in setting of the `Match` of an Allow rule is `true`                                    | `/Rules/i/Match/<key>`                           |
| `AbsentOptIn`                  | an opt-in setting of the `Match` of a Deny rule is `false`                                     | `/Rules/i/Match/<key>`                           |
| `OptInConjunction`             | two or more opt-in settings of the `Match` of a Deny rule are `true`                           | `/Rules/i/Match`                                 |
| `VersionOnUninstall`           | a `Match` has `Version` and the rule's effective operations are only `Uninstall`               | `/Rules/i/Match/Version`                         |
| `UnsupportedVersion`           | entry `k` of the `Exact` of a `Version` is not a version ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme)), and the rule is an Allow rule, its `Version` has no 2.x form or the entry is a case variant of a version ([§converted-version](#converted-version)) | `/Rules/i/Match/Version/Exact/k` |
| `EmptyVersionRange`            | a `Range` has a `MinVersion` higher than its `MaxVersion` ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme)) | `/Rules/i/Match/Version/Range` |
| `SourceOnUninstall`            | a `Match` has `SourceNames` and the rule's kept operations include `Uninstall` ([§converted-operations](#converted-operations)) | `/Rules/i/Match/SourceNames` |
| `PreReleaseSetting`            | a `Match` has `PreRelease`, whatever its value                                                 | `/Rules/i/Match/PreRelease`                      |
| `PreReleaseSetting`            | a `Constraints` has `AllowPreRelease` with the value `false`                                   | `/Rules/i/Constraints/AllowPreRelease`           |
| `LiteralAsterisk`              | the `CustomParameters` row of an Allow rule is open and entry `k` of its `AllowedCustomParameters` contains `*` | `/Rules/i/Constraints/AllowedCustomParameters/k` |
| `RestrictedInstallerArguments` | an Allow rule that can select `Winget` requests has an open `CustomParameters` row, has at least one of the three custom parameter lists, and its lists admit `--override` or `--custom` ([§constraints-meaning](#constraints-meaning)) | `/Rules/i/Constraints` |
| `PriorityOrder`                | [§priority-order](#priority-order)                                                             | `/Rules/i/Priority`, of the Allow rule           |
| `GrantsOverlap`                | [§grants-overlap](#grants-overlap)                                                             | `/Rules/i`, of the rule whose grants are reduced |

A conversion lists every difference that applies to its input, each pair of code and pointer once, in any order.
Each difference except `SourceOnUninstall` and `PreReleaseSetting` marks a place where the converted document may deny or audit a request that the 1.x document allows, or names a rule that matches no request or a range that matches no version.
`SourceOnUninstall` and `PreReleaseSetting` mark a setting that [§meaning](#meaning) judges from what the broker runs, so the converted document may allow a request that a reader of the earlier request encoding denies, or deny one that it allows.
`PreReleaseSetting` may also name a rule that matches no request because of its pre-release settings.

<a id="refusals"></a>
## Refusals

<a id="reasons"></a>
### Refusal reasons

This table is the closed set of refusal reasons.
Each reason carries its code and a [JSON Pointer][rfc6901] into the input.

| Reason                     | Applies when                                                                                   | Pointer                |
| -------------------------- | ---------------------------------------------------------------------------------------------- | ---------------------- |
| `UnsupportedFormatVersion` | the input is within the size limit, is not malformed, repeats no key in any object, and its `PolicyFormatVersion` is absent or is not a 1.x format version, whatever else it contains | `/PolicyFormatVersion` |
| `InvalidDocument`          | the input breaks a rule of [§input](#input) and `UnsupportedFormatVersion` does not apply      | the empty pointer      |

<a id="report"></a>
### Report

`UnsupportedFormatVersion` and `InvalidDocument` never apply together, and one of them applies to every input that is not a 1.x document, so a refusal carries exactly one refusal reason.
A refusal carries no difference and no converted document.

<a id="broker-use"></a>
## Use by the broker

The broker converts a policy file that is within the size limit, is not malformed, repeats no key in any object, and has a 1.x format version as its `PolicyFormatVersion`, and reads every other policy file as a 2.x policy document.
When the result is a conversion, the converted document is the broker's accepted policy, and the broker decides requests against it as [CONTRACT.policy.md §evaluation](CONTRACT.policy.md#evaluation) states.
When the result is a refusal, the broker holds no accepted policy, and its policy management state has the `InvalidReason` `Unconvertible`, whatever the refusal reason ([CONTRACT.wire.md §management-state](CONTRACT.wire.md#management-state)).

<a id="properties"></a>
## Properties

These properties follow from the rules above, so an implementation that breaks one breaks a rule.
[§validity](#validity) also states what an editor does when it saves a converted document, which no rule above states.

<a id="faithfulness"></a>
### Faithfulness

For every 1.x document that converts without a difference, every well-formed package request and every evaluation time, the decision under the converted document has the outcome and the audited value of the 1.x outcome ([§outcome](#outcome)).
For every 1.x document that converts, a decision under the converted document that is `Allow` and not audited has a 1.x outcome that is `Allow` and not audited.
So a converted document denies or audits every request that the 1.x document denies or audits.
The 1.x outcome is the one that [§meaning](#meaning) states, so these properties say nothing of what a reader of the earlier request encoding decides from the source name sent with an uninstall or from the client's pre-release declaration.
The check, the rules and the opt-ins that a decision names are those of format 2.x and have no 1.x counterpart.

<a id="validity"></a>
### Validity

Every converted document has none of the errors of [CONTRACT.policy.md §errors](CONTRACT.policy.md#errors), except `DocumentTooLarge`.
A converted document can be larger than its input, as when a rule is split by version ([§converted-version](#converted-version)), so a converted document can exceed that limit however it is written.
The limit binds a saved document, not the conversion: a broker holds such a converted document as its accepted policy.
An editor that saves a converted document measures its compact form: the document in UTF-8, without a byte order mark and without whitespace between its tokens, where an integer has only its digits and a string has `\"` for `"`, `\\` for `\`, the escapes `\b`, `\t`, `\n`, `\f` and `\r` for the code points they stand for, `\u` with four hexadecimal digits for every other code point below U+0020, and every other code point as itself.
The order of keys does not change its length, so every editor finds the same number of bytes for the same converted document.
When the compact form exceeds the size limit of [CONTRACT.policy.md §json](CONTRACT.policy.md#json), the editor writes nothing and reports `DocumentTooLarge`, so that it never replaces a 1.x file that readers accept with a file that every reader refuses.
Otherwise it writes a JSON text of the document that does not exceed that limit, of which the compact form is one.
This binds the editor's save, not the converter's result.

<a id="agreement"></a>
### Agreement

For every input, the Rust and C# implementations both convert it or both refuse it.
When they convert it, their converted documents are the same ([§result](#result)) and they list the same differences, and when they refuse it, they give the same refusal reason.

[rfc6901]: https://www.rfc-editor.org/rfc/rfc6901
[semver]: https://semver.org/spec/v2.0.0.html
