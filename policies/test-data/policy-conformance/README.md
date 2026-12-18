# Policy conformance suite

Language-neutral cases for the 2.x policy format defined in `policies/CONTRACT.policy.md` and for the conversion of 1.x policies defined in `policies/CONTRACT.conversion.md`.
Every implementation of a contract runs the same files, so implementations that pass agree on every case here.
Every expected value comes from the contract or a published source that the case cites, never from an implementation.

## Layout

- `documents/*.json`: validation cases; a document is either valid or has the listed errors.
- `evaluation/*.json`: decision cases; a valid policy, a request and an evaluation time give one decision.
- `conversion/*.json`: conversion cases; a 1.x input either converts to one 2.x document with the listed differences or is refused with the listed reason.
- `COVERAGE.*.md`: which cases check each contract section, and what is deliberately left unchecked, one file per part of the suite.

A runner loads every `*.json` file of the directories it runs, so new files need no registration.

## Common case fields

Every case is an object in the `cases` array of its file.

| Key      | Required | Value                                                                                         |
| -------- | -------- | --------------------------------------------------------------------------------------------- |
| `name`   | yes      | a kebab-case name, unique across the suite                                                     |
| `oracle` | yes      | where the expected value comes from, as `contract policies/CONTRACT.policy.md §<anchor>` or `contract policies/CONTRACT.conversion.md §<anchor>`, or another source kind with its reference |
| `note`   | no       | how the expected value was derived, when the cited section alone does not make it obvious     |

## Document cases

A document case has exactly one of these keys for its input:

| Key        | Value                                                                                          |
| ---------- | ---------------------------------------------------------------------------------------------- |
| `document` | any JSON value; the input is the exact bytes of that value as written in the case file         |
| `text`     | a string; the input is that string encoded in UTF-8                                            |
| `base64`   | a string; the input is the bytes it encodes, for inputs that are not valid UTF-8 or carry a byte order mark |

`document` keeps the case file's own spelling, so numbers, escapes, key order and repeated keys reach the reader unchanged.
A runner reads it as raw text, such as `serde_json::value::RawValue` in Rust or `JsonElement.GetRawText()` in C#, and never re-serializes it.

An optional `padTo` is a byte count: the runner appends ASCII spaces (U+0020) after the input until it is that long.
It builds documents near the 4 MiB limit without storing them.

`expect` is one of:

| Value                                   | Meaning                                                                                                   |
| --------------------------------------- | --------------------------------------------------------------------------------------------------------- |
| `{ "valid": true }`                     | the reader accepts the document and reports no error                                                       |
| `{ "errors": [ <error>, ... ] }`        | the reader reports each of these errors at least once and no other error; order and repeats do not matter  |
| `{ "someOf": [ <error>, ... ] }`        | the reader reports a non-empty set of errors, each of them in this list, for documents with several defects |

An `<error>` is `{ "code": "<error code>", "pointer": "<JSON Pointer>" }`, with the codes of the contract's §errors and an RFC 6901 pointer, `""` for the whole document.

## Evaluation cases

An evaluation file may set `policy` and `time` at its top level, and a case may set either to replace them for that case.

| Key       | Value                                                                                               |
| --------- | --------------------------------------------------------------------------------------------------- |
| `policy`  | a valid policy document as a JSON value; the runner first checks that it is valid and fails the case otherwise |
| `time`    | the evaluation time as a contract timestamp (§timestamps)                                           |
| `request` | the request, below                                                                                  |
| `expect`  | the decision, below                                                                                 |

### Request

A request is a package request as `policies/CONTRACT.wire.md` §package-request defines it, without `RequestId`:

```json
{
  "Operation": "Install",
  "Manager": "Winget",
  "Source": { "Name": "winget" },
  "Package": { "Id": "Contoso.Tool", "Version": "1.2.3", "Architecture": "X64" },
  "Scope": "Machine",
  "Elevation": "Elevated",
  "OptIns": {
    "Interactive": {},
    "SkipHashCheck": {},
    "CustomInstallLocation": { "Path": "C:\\Apps" },
    "CustomParameters": { "Values": ["--locale", "en-US"] },
    "InstallerArguments": { "Arguments": "/quiet", "Mode": "Append" },
    "PrePostCommands": { "Pre": "cmd /c echo", "Post": "cmd /c echo" },
    "KillBeforeOperation": { "Processes": ["tool.exe"] },
    "UninstallPrevious": {},
    "NoUpgrade": {}
  }
}
```

A request uses an opt-in exactly when its key is present in `OptIns`; an absent optional member is absent from the request.

Every request in the suite is well-formed under that section and its §opt-ins.
A runner rejects a case whose request is not well-formed instead of evaluating it: a request with an unknown member, a missing required member, a value outside its domain, `Scope` `Machine` with `Elevation` `NonElevated`, or `Scope` `User` with `Elevation` `Elevated`.
A well-formed request can still be unreadable under the policy contract's §reading, and its expected decision then says so.

### Decision

| Key       | Value                                                                                          |
| --------- | ---------------------------------------------------------------------------------------------- |
| `outcome` | `Allow` or `Deny`                                                                              |
| `check`   | the check name from the contract's §precedence                                                 |
| `rules`   | a list of `{ "id": "<rule id>" }` or `{ "id": "<rule id>", "reason": "<Reason>" }`, in the order the decision names them |
| `optIns`  | a list of opt-in names, in the order the decision names them                                   |
| `audited` | a boolean                                                                                       |

A runner compares all five values exactly, including list order.

## Conversion cases

A conversion case has its input under `document`, `text` or `base64`, with an optional `padTo`, exactly as a document case does; the input is a 1.x policy document or what stands in for one.

`expect` is one of:

| Value                                                               | Meaning                                                                                       |
| ------------------------------------------------------------------- | --------------------------------------------------------------------------------------------- |
| `{ "converted": <document>, "differences": [ <difference>, ... ] }` | the converter returns this 2.x policy document and exactly these differences, in any order    |
| `{ "refused": [ <reason> ] }`                                       | the converter refuses the input with exactly this reason                                      |

`differences` is always present, and is `[]` for a conversion without a difference.
A `<difference>` or a `<reason>` is `{ "code": "<code>", "pointer": "<JSON Pointer>" }`, with the codes of the conversion contract's §differences or §reasons and an RFC 6901 pointer into the input, `""` for the whole input.

A runner compares a converted document with the expected one as JSON values, as the conversion contract's §result defines: object keys in any order, list entries in the same order, strings by code point and numbers by value.
A runner first checks that the expected document is a valid 2.x policy document and fails the case otherwise; no case has a converted document larger than the size limit.
A runner that runs a converter also has the implementation write its converted document as it writes a policy file, reads that text as a 2.x policy document, and fails the case when that text has an error (the conversion contract's §validity), because a text can equal the expected document as a JSON value and still be invalid, as one whose `Revision` is written `1.0` is.
