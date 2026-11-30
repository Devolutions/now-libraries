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
A 1.x rule has no converted rule when it is omitted ([§omitted-rules](#omitted-rules)), two when it is a Deny rule that [§converted-operations](#converted-operations) splits, and one otherwise.
The default rule ([§converted-default](#converted-default)) is not a converted rule.

<a id="def-difference"></a>
### Difference

A difference is a 1.x construct that the converted document does not carry over exactly, from the closed set of [§differences](#differences).
A conversion lists its differences, and a conversion without any decides every request as the 1.x document does ([§faithfulness](#faithfulness)).
*Avoid:* warning, which [CONTRACT.policy.md §risk-guidance](CONTRACT.policy.md#risk-guidance) uses for a valid 2.x document.

<a id="def-refusal"></a>
### Refusal

A refusal is the result for an input that has no converted document.
It carries one or more refusal reasons ([§reasons](#reasons)).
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
The result for a 1.x document that has no refusal reason is a conversion: its converted document and its differences.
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
| `SourceNames`        | on an Install or Update, as the condition `Sources` with one `Source` selector of the rule's manager per entry; on an Uninstall, when the request's manager is the rule's manager and its `Source.Name` equals an entry ignoring case ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison)), never unknown |
| `PackageIdentifiers` | as the condition `Packages` with the entries of `Exact` or `Patterns` as patterns        |
| `Version`            | as [§version-meaning](#version-meaning) states                                           |
| `Scopes`             | as the condition `Scopes`                                                                |
| `Architectures`      | as the condition `Architectures`                                                         |
| `ExecutionElevation` | when the request's elevation is `NonElevated` and `Standard` is an entry, or is `Elevated` and `Elevated` is an entry; never unknown |
| an opt-in setting of `Match` | when its value is `true` and the request has its row's opt-ins, or its value is `false` and the request has none of them ([§opt-in-settings](#opt-in-settings)); never unknown |
| `PreRelease`         | has no value for a package request ([§pre-release-flag](#pre-release-flag))              |

On an Uninstall, `SourceNames` compares a name that a package request carries but that no 2.x selection can test, because the name does not limit what the uninstall removes ([CONTRACT.policy.md §managers](CONTRACT.policy.md#managers)).
`ExecutionElevation` tests the request's `Elevation` alone, because every package request whose `Scope` is `Machine` is `Elevated` ([CONTRACT.wire.md §package-request](CONTRACT.wire.md#package-request)).

<a id="version-meaning"></a>
### Version criterion

No `Version` criterion matches an Uninstall, whatever the rule's `Decision`.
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
- `AllowPreRelease` is not `false`, or the pre-release flag is not set ([§pre-release-flag](#pre-release-flag)).

A rule's lists admit a string when it matches no pattern of `DeniedCustomParameters` and, when `AllowedCustomParameters` or `AllowedCustomParameterPatterns` is present, it equals an entry of `AllowedCustomParameters` ignoring case ([CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison)) or matches a pattern of `AllowedCustomParameterPatterns`.
An entry of `AllowedCustomParameters` is not a pattern, so a `*` in it stands only for itself.

<a id="pre-release-flag"></a>
### Pre-release flag

`PreRelease` and `AllowPreRelease` test a flag with which a request in the earlier encoding said that it accepted pre-release versions.
A package request carries no such flag ([INTENT.wire.md §fields](INTENT.wire.md#fields)), so a document that depends on it has no outcome for a package request and is refused ([§reasons](#reasons)).
`AllowPreRelease` with the value `true` places no constraint, so it does not make a document depend on the flag.
`IncludePrerelease` tests the version rather than the flag, so it converts ([§converted-version](#converted-version)).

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
So a broker whose accepted policy is that converted document answers `RevisionNotHigher` to a replacement by it, and accepts it once its `Revision` is higher ([CONTRACT.wire.md §replacement](CONTRACT.wire.md#replacement)).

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
| `Id`       | always                                         | a copy of `Id`, or the uninstall rule's id ([§converted-operations](#converted-operations)) |
| `Enabled`  | when `Enabled` is `false`                      | `false`                                                  |
| `Decision` | always                                         | a copy of `Decision`                                     |
| `Reason`   | when `Reason` is present                       | a copy of `Reason`                                       |
| `Select`   | always                                         | [§converted-select](#converted-select)                   |
| `Grants`   | on an Allow rule, when it has at least one key | [§converted-grants](#converted-grants), then [§grants-overlap](#grants-overlap) |
| `Forbids`  | on a Deny rule, when it has at least one key   | [§converted-forbids](#converted-forbids)                 |

A converted rule has no `Except`, and `Priority` has no counterpart: a Deny rule wins whatever its `Priority` ([§priority-order](#priority-order)).

<a id="omitted-rules"></a>
### Omitted rules

A 1.x rule is omitted, so it has no converted rule, when one of these holds:

- it is an Allow rule and an opt-in setting of its `Match` is `true`, because whether a 2.x Allow rule is applicable never depends on the opt-ins a request uses, so a converted rule would allow requests without the opt-in;
- its `Match` has `Version` and its effective operations are only `Uninstall`, because it matches no request ([§version-meaning](#version-meaning));
- it is an Allow rule and its `Version` has no 2.x form ([§converted-version](#converted-version)), because any version condition would let other versions through;
- it is an Allow rule, its `Match` has `SourceNames`, and its effective operations are only `Uninstall`, because no 2.x selection tests the source name of an uninstall ([§converted-operations](#converted-operations)).

<a id="converted-operations"></a>
### Operations and uninstalls

The kept operations of a 1.x rule are its effective operations, without `Uninstall` when its `Match` has `Version`, which changes no outcome ([§version-meaning](#version-meaning)).
A rule that is not omitted, and whose `Match` has no `SourceNames` or whose kept operations do not include `Uninstall`, has one converted rule, and its operations are the kept operations.

A rule whose `Match` has `SourceNames` and whose kept operations include `Uninstall` tests the source name of an uninstall, which no 2.x selection can do ([CONTRACT.policy.md §selection](CONTRACT.policy.md#selection)).
Its converted rules never allow an uninstall that it did not allow, and never leave out an uninstall that it denied:

- an Allow rule has one converted rule, whose operations are the kept operations without `Uninstall`, so it allows no uninstall, and it is omitted when no operation is left ([§omitted-rules](#omitted-rules));
- a Deny rule has a converted rule whose operations are the kept operations without `Uninstall`, unless no operation is left, followed by an uninstall rule, so it denies the uninstalls of its manager whatever source name they carry.

The uninstall rule of a Deny rule is the converted rule it would have without `SourceNames` and with `Uninstall` as its only effective operation, so it has the rule's `Enabled`, `Reason`, `Forbids` and every other condition, and its `Operations` is `["Uninstall"]`.
The `Id` of the uninstall rule is a copy of the rule's `Id` when it is the rule's only converted rule.
Otherwise it is the first of `<Id>.Uninstall`, `<Id>.Uninstall.2`, `<Id>.Uninstall.3` and so on, each next one with the next integer, that is not the `Id` of a rule of the 1.x document, where `<Id>` is the rule's `Id`.

<a id="converted-select"></a>
### Select

`Select` has exactly the conditions whose row applies, so it is `{}` when none does.

| Condition       | Present when                                            | Value                                                         |
| --------------- | ------------------------------------------------------- | ------------------------------------------------------------- |
| `Operations`    | `Match` has `Operations`, `Version` or `SourceNames`    | the operations of the converted rule ([§converted-operations](#converted-operations)), in the order of the effective operations |
| `Sources`       | `Match` has `Managers`                                  | below                                                         |
| `Packages`      | `Match` has `PackageIdentifiers`                        | a copy of its `Exact` or `Patterns`                           |
| `Version`       | `Match` has a `Version` that has a 2.x form             | [§converted-version](#converted-version)                      |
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

A `Version` has no 2.x form when `SeveralExactVersions`, `UnsupportedVersion` or `EmptyVersionRange` applies to it ([§differences](#differences)): a 2.x version condition is one non-empty range of versions, and a rule is not split into one rule for each of its versions.
A Deny rule whose `Version` has no 2.x form has no `Version` condition, so its converted rule applies to every version, and its operations still exclude `Uninstall` ([§converted-operations](#converted-operations)).
An Allow rule whose `Version` has no 2.x form is omitted ([§omitted-rules](#omitted-rules)).

For any other `Range`, `Version` has `Minimum` with a copy of `MinVersion` when it is present, `Maximum` with a copy of `MaxVersion` when it is present, and `Prerelease` with the value `Exclude` when the rule is an Allow rule and `IncludePrerelease` is not `true`.
For any other `Exact`, `Version` has `Minimum` and `Maximum`, each a copy of its single entry.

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
`Grants` of the converted rule is these grants, unless [§grants-overlap](#grants-overlap) reduces them.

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
That `Id` never equals the id of an uninstall rule, which ends with `.Uninstall` or with `.Uninstall.` and an integer.

<a id="rule-pairs"></a>
### Pairs of rules

[§priority-order](#priority-order) and [§grants-overlap](#grants-overlap) compare converted rules whose `Enabled` is not `false`.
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
This holds because every canonical form of that contract changes a name only in the case of its letters and in its runs of `-`, `_` and `.`; a canonical form that changes a name in another way changes this test with it.
No request makes an Allow rule applicable together with a rule that is disjoint from it.
This test is the whole analysis: a converter performs no other, so two rules that no request makes both applicable, yet that the test does not find disjoint, count as not disjoint.

<a id="priority-order"></a>
### Priority order

In format 1.x an Allow rule with a lower `Priority` number decides a request that a Deny rule also matches, and in format 2.x the Deny rule decides it.
The converted document keeps every Deny rule, so it denies such a request, and `PriorityOrder` names each Allow rule that can lose a request this way ([§differences](#differences)).
`PriorityOrder` applies to an enabled Allow rule that is not omitted when an enabled Deny rule has a higher `Priority` number, and a converted rule of that Deny rule is neither disjoint from the Allow rule's converted rule nor kept apart from it by opt-ins.
Opt-ins keep the two apart when the converted Deny rule has `Forbids` and no key of that `Forbids` is a key of the Allow rule's grants as [§converted-grants](#converted-grants) gives them.
A Deny rule whose `Priority` number is equal or lower decides such a request in both formats, so it gives no difference.

<a id="grants-overlap"></a>
### Grants overlap

In format 1.x an Allow rule lets a request through only when that one rule lets all its opt-ins through, and in format 2.x the grants of every applicable Allow rule add up.
So that no two converted rules together grant what neither 1.x rule allows, the grants of two enabled Allow rules whose converted rules are not disjoint are nested: one includes the other.
A set of grants includes another when it has every key of the other and, for each `CustomParameters` or `CustomInstallLocation` key of the other, its value either equals the other's value as a JSON value or is exactly `{ "Patterns": ["*"] }`.
A rule without grants has a set with no key.

When `DefaultDecision` is `Deny`, the grants of the enabled Allow rules that are not omitted are settled one rule after another, in the order of `Rules`.
The overlapping rules of an Allow rule are the earlier enabled Allow rules whose converted rules are not disjoint from its own ([§rule-pairs](#rule-pairs)).
When, for every overlapping rule, the rule's grants as [§converted-grants](#converted-grants) gives them include that rule's settled grants or are included in them, the rule's settled grants are its grants unchanged.
Otherwise `GrantsOverlap` applies to the rule ([§differences](#differences)), and its settled grants keep a key of its grants only when every overlapping rule's settled grants have it too.
A `CustomParameters` or `CustomInstallLocation` key is kept only when, in addition, the values that are not exactly `{ "Patterns": ["*"] }`, among the rule's own and those of its overlapping rules' settled grants, are all equal as JSON values; its value is then that common value, or `{ "Patterns": ["*"] }` when there is none.
`Grants` of the converted rule is its settled grants.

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
| `SeveralExactVersions`         | a `Version` has an `Exact` with more than one entry                                            | `/Rules/i/Match/Version/Exact`                   |
| `UnsupportedVersion`           | a `Version` has an `Exact` whose only entry is not a version ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme)) | `/Rules/i/Match/Version/Exact/0` |
| `EmptyVersionRange`            | a `Range` has a `MinVersion` higher than its `MaxVersion` ([CONTRACT.policy.md §version-scheme](CONTRACT.policy.md#version-scheme)) | `/Rules/i/Match/Version/Range` |
| `SourceOnUninstall`            | a `Match` has `SourceNames` and no `Version`, and the rule's effective operations include `Uninstall` | `/Rules/i/Match/SourceNames`              |
| `LiteralAsterisk`              | the `CustomParameters` row of an Allow rule is open and entry `k` of its `AllowedCustomParameters` contains `*` | `/Rules/i/Constraints/AllowedCustomParameters/k` |
| `RestrictedInstallerArguments` | an Allow rule that can select `Winget` requests has an open `CustomParameters` row, has at least one of the three custom parameter lists, and its lists admit `--override` or `--custom` ([§constraints-meaning](#constraints-meaning)) | `/Rules/i/Constraints` |
| `PriorityOrder`                | [§priority-order](#priority-order)                                                             | `/Rules/i/Priority`, of the Allow rule           |
| `GrantsOverlap`                | [§grants-overlap](#grants-overlap)                                                             | `/Rules/i`, of the rule whose grants are reduced |

A conversion lists every difference that applies to its input, each pair of code and pointer once, in any order.
Each difference marks a place where the converted document may deny or audit a request that the 1.x document allows, or names a rule that matches no request.

<a id="refusals"></a>
## Refusals

<a id="reasons"></a>
### Refusal reasons

This table is the closed set of refusal reasons.
Each reason carries its code and a [JSON Pointer][rfc6901] into the input, where `i` is the index of a rule in `Rules`.

| Reason                     | Applies when                                                                                   | Pointer                                |
| -------------------------- | ---------------------------------------------------------------------------------------------- | -------------------------------------- |
| `UnsupportedFormatVersion` | the input is within the size limit, is not malformed, repeats no key in any object, and its `PolicyFormatVersion` is absent or is not a 1.x format version, whatever else it contains | `/PolicyFormatVersion` |
| `InvalidDocument`          | the input breaks a rule of [§input](#input) and `UnsupportedFormatVersion` does not apply      | the empty pointer                      |
| `PreReleaseSetting`        | a `Match` has `PreRelease`, whatever its value                                                 | `/Rules/i/Match/PreRelease`            |
| `PreReleaseSetting`        | a `Constraints` has `AllowPreRelease` with the value `false`                                   | `/Rules/i/Constraints/AllowPreRelease` |

`PreReleaseSetting` applies to a rule whatever its `Enabled`, because no converted rule could stand for it once enabled ([§pre-release-flag](#pre-release-flag)).

<a id="report"></a>
### Report

A refusal lists every refusal reason that applies to the input, each pair of code and pointer once, in any order, where:

- `UnsupportedFormatVersion` and `InvalidDocument` never apply together, and each is the only reason of its refusal, listed once;
- `PreReleaseSetting` applies only to a 1.x document.

A refusal carries no difference and no converted document.

<a id="broker-use"></a>
## Use by the broker

The broker converts a policy file that is within the size limit, is not malformed, repeats no key in any object, and has a 1.x format version as its `PolicyFormatVersion`, and reads every other policy file as a 2.x policy document.
When the result is a conversion, the converted document is the broker's accepted policy, and the broker decides requests against it as [CONTRACT.policy.md §evaluation](CONTRACT.policy.md#evaluation) states.
When the result is a refusal, the broker holds no accepted policy, and its policy management state has the `InvalidReason` `Unconvertible`, whatever the refusal reasons ([CONTRACT.wire.md §management-state](CONTRACT.wire.md#management-state)).

<a id="properties"></a>
## Properties

These properties follow from the rules above, so an implementation that breaks one breaks a rule.

<a id="faithfulness"></a>
### Faithfulness

For every 1.x document that converts without a difference, every well-formed package request and every evaluation time, the decision under the converted document has the outcome and the audited value of the 1.x outcome ([§outcome](#outcome)).
For every 1.x document that converts, a decision under the converted document that is `Allow` and not audited has a 1.x outcome that is `Allow` and not audited.
So a converted document denies or audits every request that the 1.x document denies or audits.
The check, the rules and the opt-ins that a decision names are those of format 2.x and have no 1.x counterpart.

<a id="validity"></a>
### Validity

Every converted document has none of the errors of [CONTRACT.policy.md §errors](CONTRACT.policy.md#errors), except `DocumentTooLarge`.
A converted document can be larger than its input, so the converted document of an input near the size limit can exceed that limit however it is written.
The limit binds a saved document, not the conversion: a broker holds such a converted document as its accepted policy, and a file an editor saves with it is refused as `DocumentTooLarge` by every reader.

<a id="agreement"></a>
### Agreement

For every input, the Rust and C# implementations both convert it or both refuse it.
When they convert it, their converted documents are the same ([§result](#result)) and they list the same differences, and when they refuse it, they list the same refusal reasons.

[rfc6901]: https://www.rfc-editor.org/rfc/rfc6901
[semver]: https://semver.org/spec/v2.0.0.html
