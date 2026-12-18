# Wire conformance suite

Language-neutral cases for the 2.0 request and response bodies defined in `policies/CONTRACT.wire.md`.
Every implementation of the wire contract runs the same files, so implementations that pass agree on every case here.
Every expected value comes from the contract section that the case cites, never from an implementation.

## Layout

- `messages/*.json`: message cases; a body either deserializes as its message type or does not.
- `endpoints.json`: the endpoint table of the contract's §endpoints.
- `error-codes.json`: the error code table of the contract's §errors.

A runner loads every `*.json` file in `messages/`, so new files need no registration.

## Message cases

A file is `{ "cases": [ <case>, ... ] }`, and every case is an object with these keys.

| Key         | Required | Value |
| ----------- | -------- | ----- |
| `name`      | yes      | kebab-case, unique across all message files |
| `oracle`    | yes      | `contract policies/CONTRACT.wire.md §<anchor>` (or `CONTRACT.policy.md §<anchor>`), the section that decides the expected result |
| `note`      | no       | how the expectation follows, when the section alone does not make it obvious |
| `type`      | yes      | one of the message type names below |
| `input`     | one of   | a JSON value; the runner serializes it and deserializes that text as `type` |
| `inputText` | one of   | a string; the exact body text, for inputs a JSON value cannot hold (repeated keys, exact number spellings) |
| `expect`    | yes      | below |

`expect` is one of:

| Value                                       | Meaning |
| ------------------------------------------- | ------- |
| `{ "accepted": true }`                      | deserializing succeeds, and serializing the result gives a JSON value equal to the input |
| `{ "accepted": true, "serializesAs": <v> }` | deserializing succeeds, and serializing the result gives a JSON value equal to `<v>` (for a response with a member the contract does not define, which a client ignores) |
| `{ "rejected": true }`                      | deserializing fails: for a request type, the request is `BadRequest`; for a response type, it is a response the contract does not allow (§errors) |

JSON value equality: same keys with equal values in any key order, lists equal entry by entry in order, strings equal by code points, numbers equal by value.

A negative case changes one thing in a valid case, its control, which its `note` names as `Control: <name>`, so it can fail only for the defect it names.

### Message types

| Type                   | Contract section |
| ---------------------- | ---------------- |
| `HealthResponse`       | §health |
| `CapabilitiesResponse` | §capabilities |
| `EvaluationRequest`    | §evaluate (a package request, no `RequestId`) |
| `EvaluationResponse`   | §evaluate |
| `ExecutionRequest`     | §execute |
| `ExecutionResponse`    | §execute |
| `BypassRequest`        | §bypass (body only; the header is not part of the body) |
| `BypassResponse`       | §bypass |
| `StatusResponse`       | §status |
| `CancelResponse`       | §cancel |
| `ManagementResponse`   | §management |
| `ValidationRequest`    | §validation |
| `ValidationResponse`   | §validation |
| `ReplacementRequest`   | §replacement |
| `ReplacementResponse`  | §replacement |
| `ErrorResponse`        | §errors |

### Scope

A message case checks only what the body alone decides.
Rules that need broker state, the header, the HTTP layer, the policy, or the reading (`CONTRACT.policy.md` §reading) are out of scope: a well-formed but unreadable request is `accepted`.
Body encoding defects (byte order mark, invalid UTF-8, malformed JSON) are the server's framing job and out of scope.
An object that repeats a key is in scope, because a typical JSON library accepts one by default.

## endpoints.json

`{ "endpoints": [ { "method": "GET", "path": "/v2/health", "bodyLimit": 0, "client": "any" | "authenticated" | "administrator", "requestType": "<type>" | null, "responseType": "<type>" }, ... ] }`, one entry per row of §endpoints, in the table's order.
`path` keeps `{OperationId}` literally.

## error-codes.json

`{ "errorCodes": [ { "code": "BrokerBusy", "status": 503 }, ... ] }`, one entry per row of the §errors code table, in the table's order, which is not the precedence list.

## Coverage

In a name, `*` stands for any characters, so a name with `*` stands for every case it matches.

### Checked

- §json, requests: absent required members (`pkg-missing-*`, `rid-execution-missing-request-id-rejected`, `opt-in-*-empty-object-rejected`), unknown members (`pkg-unknown-member-*`, `pkg-key-other-case-unknown`, `opt-in-unknown-key-rejected`, `rid-execution-unknown-member-rejected`, `*-unknown-member-rejected`), wrong JSON types including integers for enum strings (`*-integer-rejected`, `*-string-rejected`, `*-object-rejected`, `opt-in-*-true-rejected`), and `null` for optional and required members (`*-null-rejected`).
- §json, repeated keys, including a key repeated only after escapes are decoded, and escaped keys and values that match: `text-*`.
- §json, responses: unknown members ignored at the top level and in nested objects, with `serializesAs`: `*-unknown-*-ignored`.
- §json, integers in responses: a number written with a fraction (`3.0`) or an exponent (`3e0`, `3E0`) is not an integer, for `ExitCode`, `Revision` and `OperationTimeoutSeconds`, and neither are `-0` and `-3.0` for `ExitCode`, the one of them whose domain holds zero and negative numbers (`status-number-*`, `eval-resp-number-*`, `caps-number-*`).
  Each negative case is `inputText`, and its control differs from it only in the number's spelling.
- §values: closed-set values match with exact characters (`*-lowercase-rejected`, `*-uppercase-rejected`, `*-other-case-rejected`); the identifier character set, bounds and first-character rule (`rid-identifier-*`, `exec-resp-operation-id-*`, `bypass-resp-operation-id-*`).
- §package-request: every manager identifier, operation and architecture (`pkg-manager-*-valid`, `pkg-operation-*-valid`, `pkg-architecture-*-valid`); string bounds in UTF-8 bytes with characters of 2 and 4 bytes, at and one past each bound (`pkg-source-name-*`, `pkg-version-*`); the `Package.Id` character set with no first-character rule (`pkg-id-*`); `Scope` `Machine` with `NonElevated` and `Scope` `User` with `Elevated` rejected, and the other two combinations and an elevated request without `Scope` accepted (`pkg-scope-*`); for execution requests, the two rejections and an elevated request without `Scope` accepted (`rid-execution-*elevated-*`); for bypass requests, the two rejections (`bypass-*elevated-rejected`).
- §opt-ins: `OptIns` absent and `{}` each round-tripping to itself, every key alone, every value's members, string bounds in UTF-8 bytes, list bounds, `PrePostCommands` with neither member, image names without `*` or `?`, and repeated list entries kept in order: `opt-in-*`.
- §evaluate and §execute requests: `RequestId` rejected in an evaluation request and required in an execution request; `Source` required for an execution Uninstall: `rid-*`.
- §bypass request body: `Source` optional for Install and Update and rejected for Uninstall, `OptIns` limited to `NoUpgrade`, no `Package.Architecture`, `RequestId` required: `bypass-*` except `bypass-resp-*`.
- §validation and §replacement requests, and the store token character set, bounds and first-character rule: `validate-request-*`, `replace-request-*`, `replace-store-token-*`.
- §evaluate, §execute and §bypass responses: members always present, `OperationId` and `Status` present when `Outcome` is `Allow`, `EventPipe` optional, the event pipe character set and bounds with no first-character rule: `eval-resp-*`, `exec-resp-*`, `bypass-resp-*`.
- §decision: every check, closed sets of outcomes, checks and opt-in names, rule `Reason` absent rather than `null`: `eval-resp-check-*`, `eval-resp-outcome-*`, `eval-resp-opt-in-*`, `eval-resp-rule-*`.
- §policy-identity: `Revision` from 1 to 2147483647 and a non-empty `Id`, the domains of the policy's `Revision` and `Id` in `CONTRACT.policy.md` §metadata: `eval-resp-revision-*`, `eval-resp-policy-*`.
- `CONTRACT.policy.md` §timestamps: `Z`, fractions of 1 and 9 digits, the year and time bounds, and invalid strings (lowercase `t` and `z`, 30 February, 29 February of a common year, hour 24, minute and second 60, offset 24:00, no offset, 10 fraction digits, an empty fraction, a space separator, year 0000): `time-*`.
- §status: presence of `StartedAt`, `CompletedAt` and `ExitCode` implied by each status, the `ExitCode` bounds, the `Message` bound in UTF-8 bytes: `status-*`.
- §cancel: the status after a cancel request is `Canceling` or terminal: `cancel-*`.
- §health and §capabilities: closed sets, every member present, string and integer bounds, a non-empty `Operations`, managers named once: `health-*`, `caps-*`.
- §management-state and §policy-errors: presence of `Document`, `InvalidReason` and `Errors`, the `MonitoringUnavailable` pairing of reasons, closed sets of states and reasons, `Path` bounded in UTF-16 code units, store token bounds, JSON Pointer syntax: `mgmt-*`.
- §validation and §replacement responses: `Errors` present and possibly empty, the replacement state `Active`: `validate-resp-*`, `replace-resp-*`.
- §errors: every code with the members its presence conditions require, `Message` bounds, `Decision`, `Management` and `Errors` required for their codes, a `NotRunnable` decision with `Outcome` `Allow`: `error-*`.

### Deliberately unchecked

- Timestamps with an offset other than `Z` in a response: §values has the broker write every timestamp with `Z`, but §errors lists a value outside its domain, and an offset timestamp is a timestamp.
  Accepted timestamps are written in their shortest form with `Z`, since the contract does not fix how many fraction digits the broker writes.
- A defined member present when its presence condition does not hold, such as `OperationId` with a `Deny` decision, `Decision` in an error other than `NotRunnable`, `StartedAt` while `Starting`, or `Document` in a `Missing` state: the broker never writes one, but §errors does not list it among responses the contract does not allow.
- Whether a decision's values agree with each other (outcome, check, audited flag, rules and opt-ins of each check, opt-in order), and whether a `Completed` status has `ExitCode` 0: these are consistency between values rather than the domain of one value.
- A response object that repeats a key the contract defines: §json makes a repeated key malformed in a request, but §errors does not list it among responses the contract does not allow.
- Repeated entries in the capability lists `Operations`, `Scopes`, `Architectures` and `OptIns`, which the contract neither allows nor forbids.
- The domains of a rule's `Id` and `Reason`, defined by `CONTRACT.policy.md` §rules.
- Whether a list of policy errors is one report a reader could give for some document.
- Everything outside the body: headers, the bypass token, HTTP status, path matching, body limits, framing, broker state such as `RequestId` replay and store token currency, and the event channel frames.
