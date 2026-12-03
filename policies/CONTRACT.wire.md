# Package broker wire contract

This contract defines the 2.0 encoding of the requests and responses between the package broker and its clients on the broker's named pipe, and the event channel of an operation.
The parties are the package broker inside Devolutions Agent and its clients, such as UniGetUI and RDM.
`policies/INTENT.wire.md` explains the design choices; this contract states the rules.
`CONTRACT.policy.md` defines the policy and how it decides a package request; this contract defines the shape of that request and how it travels.

<a id="definitions"></a>
## Definitions

<a id="def-broker"></a>
### Broker

The broker is the package broker inside Devolutions Agent, which serves requests on its pipe ([§transport](#transport)).

<a id="def-client"></a>
### Client

A client is a program that sends requests to the broker, such as UniGetUI or RDM.

<a id="def-owner"></a>
### Owner

The owner of a request is the client process that sent it, identified by the security identifier (SID) of the Windows user of its token and the full path of the executable file it runs ([§authentication](#authentication)).
Two owners are the same when their SIDs are equal and their paths are equal ignoring case as [CONTRACT.policy.md §text-comparison](CONTRACT.policy.md#text-comparison) defines.

<a id="def-package-request"></a>
### Package request

A package request asks the broker to install, update or uninstall one package through one manager ([§package-request](#package-request)).

<a id="def-opt-in"></a>
### Opt-in

An opt-in is something a package request asks for beyond a plain request, as [CONTRACT.policy.md §def-opt-in](CONTRACT.policy.md#def-opt-in) defines.

<a id="def-decision"></a>
### Decision

A decision is the result of evaluating a package request against the broker's policy ([CONTRACT.policy.md §decision](CONTRACT.policy.md#decision)), written as [§decision](#decision) states.
A decision's `Outcome` is `Allow` or `Deny`, and a `Deny` decision, an unreadable request's included, comes in an evaluation or execution response ([§evaluate](#evaluate), [§execute](#execute)), never in an error response.
In this contract, the outcome of a request is the response the rules of this contract give it, which `InternalError` may replace ([§errors](#errors)); it is not a decision's `Outcome`.

<a id="def-error"></a>
### Error

An error is a result that [CONTRACT.policy.md §def-error](CONTRACT.policy.md#def-error) lists; in this contract, an error is an error response ([§errors](#errors)) or a policy error ([§policy-errors](#policy-errors)), and neither is a decision.
Only an error response whose `Code` is `NotRunnable` carries a decision ([§not-runnable](#not-runnable)), and [§errors](#errors) states which codes leave the outcome of the request unknown.

<a id="def-accepted-policy"></a>
### Accepted policy

The accepted policy is the one policy the broker holds and evaluates package requests with ([CONTRACT.policy.md §evaluation](CONTRACT.policy.md#evaluation)).

<a id="def-operation"></a>
### Operation

An operation is one run of a package request that the broker started for an execution request or a bypass request, identified by its `OperationId` ([§operations](#operations)).

<a id="def-manager-process"></a>
### Manager process

The manager process of an operation is the process the broker launches to run the manager's command for the operation's package request, which may be a command interpreter that runs the manager.
Where it is a command interpreter, its exit code is the interpreter's, which may differ from the code the manager exited with, and a manager that the interpreter cannot start is not a manager process that cannot be launched ([§operations](#operations)).
A client therefore cannot tell from `ExitCode` alone which code the manager exited with ([§status](#status)).
The output of the manager process is what it and the processes it starts write to the standard output and standard error that the broker gives it ([§frame-order](#frame-order)).

<a id="def-bypass-token"></a>
### Bypass token

A bypass token is a single-use authorization that Devolutions Agent gives the broker for one bypass request of one Windows user ([§bypass](#bypass)); how the Agent issues it is outside this contract.

<a id="def-event-channel"></a>
### Event channel

An event channel is a one-way pipe from the broker to the owner of one operation, carrying frames about that operation ([§event-channel](#event-channel)).

<a id="general"></a>
## General rules

These rules apply throughout this contract and are not repeated.

<a id="values"></a>
### Values

Lengths of strings count bytes in UTF-8.
An identifier is a string of 1 to 128 ASCII letters, digits, `.`, `_`, `:` and `-` whose first character is an ASCII letter or digit.
A timestamp is a timestamp of [CONTRACT.policy.md §timestamps](CONTRACT.policy.md#timestamps), and the broker writes every timestamp with the offset `Z`.
A value from a closed set this contract defines or cites, such as `Install` or `Elevated`, matches only with its exact characters.

<a id="json"></a>
### JSON bodies

A request body is one JSON value encoded in UTF-8.
It is malformed when it is a malformed document under [CONTRACT.policy.md §json](CONTRACT.policy.md#json), when it starts with a byte order mark, which [RFC 8259][rfc8259] forbids a sender to add, or when it has an object that repeats a key after JSON escapes are decoded.
Keys, `null`, key order and whitespace are read as [CONTRACT.policy.md §json](CONTRACT.policy.md#json) reads them in a document, so an optional member is absent rather than `null`; the order of entries in a list, which that section gives no meaning in a policy, is part of a request's value ([§equal-requests](#equal-requests)).
In every request object this contract defines, a member its table does not list, an absent required member, a value of the wrong JSON type, and a value outside the domain its table gives each make the request `BadRequest` ([§errors](#errors)), so that no part of a request goes unread.

A response body is one JSON object, encoded in UTF-8 without a byte order mark.
The broker writes exactly the members that the response's table lists and whose presence condition holds.
A client accepts any key order and whitespace, and ignores a response member this contract does not define.

An integer in a request or response body is a JSON number written without a fraction, without an exponent and without a minus sign on zero, so `3.0`, `3e0` and `-0` are not integers.
A number written in one of these ways is outside the domain of a member whose value is an integer.

<a id="transport"></a>
## Transport

The broker listens on the local named pipe `\\.\pipe\Devolutions.Now.PackageBroker.v1`.
Each connection carries one HTTP/1.1 request ([RFC 9112][rfc9112]) and the broker's response to it, and the broker closes the connection after sending the response.
A client sends one request per connection.
A request body is framed by `Content-Length` or by the chunked transfer coding.
This contract defines the broker's response to every request whose path starts with `/v2/`; a request with another path is outside this contract.
The request target is the path, optionally followed by a query, which the broker ignores.
A client sends a header section of at most 8192 bytes.
A larger header section, a message that RFC 9112 does not allow, a request with both `Content-Length` and `Transfer-Encoding`, and a request with an `Expect` header are outside this contract.
A request to an endpoint with a request body ([§endpoints](#endpoints)) is `UnsupportedMediaType` when its `Content-Type` is absent or does not have the media type `application/json`, compared ignoring ASCII case; media type parameters such as `charset` are ignored, and the body is UTF-8 whatever they say.
The broker ignores `Content-Type` on a request to an endpoint without a request body.
Every response defined here has the media type `application/json` and the HTTP status that [§errors](#errors) gives its error code, or 200 when it is not an error response.
The broker may close a connection without a response when the request header is not complete 5 seconds after the connection opened, or when the exchange is not complete 30 seconds after it opened.
While the broker serves other connections, it may have no pipe instance listening, so that opening the pipe fails with `ERROR_PIPE_BUSY`, or it may answer a request with `BrokerBusy`, except as [§bypass](#bypass) states ([§errors](#errors)).
In either case the client may send the request again, after waiting for an instance with `WaitNamedPipe` when opening the pipe failed.
The broker may also close a connection without reading it and without a response while it serves as many connections as it allows and reads or answers as many further ones as it allows, both implementation-defined.
The broker starts and changes nothing for a connection it closes without reading it, whatever request the connection carries ([§bypass](#bypass)), and the client, for which the request has no response ([§errors](#errors)), may send the same request again.

<a id="endpoints"></a>
### Endpoints

This table is the closed set of endpoints.
A method and path that match no row are `UnknownEndpoint`.
A body larger than the endpoint's limit, counting every byte after decoding the transfer coding, is `RequestTooLarge`, so any non-empty body sent to an endpoint without a request body is `RequestTooLarge`.

| Method | Path                                  | Request body                             | Response                                  | Body limit (bytes) | Client must be                           |
| ------ | ------------------------------------- | ---------------------------------------- | ----------------------------------------- | ------------------ | ---------------------------------------- |
| `GET`  | `/v2/health`                          | none                                     | [§health](#health)                        | 0                  | any                                      |
| `GET`  | `/v2/capabilities`                    | none                                     | [§capabilities](#capabilities)            | 0                  | authenticated                            |
| `POST` | `/v2/package-requests/evaluate`       | [§evaluate](#evaluate)                   | [§evaluate](#evaluate)                    | 262144             | authenticated                            |
| `POST` | `/v2/package-requests/execute`        | [§execute](#execute)                     | [§execute](#execute)                      | 262144             | authenticated                            |
| `POST` | `/v2/package-requests/execute-bypass` | [§bypass](#bypass)                       | [§bypass](#bypass)                        | 262144             | authenticated                            |
| `GET`  | `/v2/operations/{OperationId}`        | none                                     | [§status](#status)                        | 0                  | authenticated                            |
| `POST` | `/v2/operations/{OperationId}/cancel` | none                                     | [§cancel](#cancel)                        | 0                  | authenticated                            |
| `GET`  | `/v2/policy/management`               | none                                     | [§management](#management)                | 0                  | authenticated                            |
| `POST` | `/v2/policy/validate`                 | [§validation](#validation)               | [§validation](#validation)                | 33554432           | authenticated                            |
| `POST` | `/v2/policy`                          | [§replacement](#replacement)             | [§replacement](#replacement)              | 33554432           | authenticated, an elevated administrator |

A path matches a row only when it has the same characters, with no decoding or normalization, and `{OperationId}` matches one or more characters other than `/`.
Those characters are the operation id the request names, so a segment that is not an identifier, such as one holding a percent-encoding, names no operation.
A request whose target is in absolute form, and a request with the method `HEAD`, are outside this contract.

<a id="authentication"></a>
### Authentication

The broker identifies the client by the process connected to the pipe, as its owner ([§def-owner](#def-owner)) states.
No request member names the client, because the broker reads its identity from the pipe.
A request to an endpoint whose client must be authenticated is `Unauthenticated` when the broker does not authenticate the client process.
Which processes the broker authenticates is set by its deployment, such as requiring a Devolutions Authenticode signature on the executable file, and is outside this contract.
A request to `POST /v2/policy` is `AdministratorRequired` when the broker authenticates the client process but its token is not elevated or does not have the Administrators group SID enabled.

<a id="errors"></a>
## Errors

An error response has these members.

| Member       | Present                                                                                         | Value                                                                    |
| ------------ | ----------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------ |
| `Code`       | always                                                                                          | an error code from the table below                                       |
| `Message`    | always                                                                                          | a string of at most 2048 bytes, which carries no meaning a client may depend on |
| `Decision`   | when `Code` is `NotRunnable`                                                                    | a decision ([§decision](#decision))                                      |
| `Management` | when `Code` is `StaleStoreToken`, `PolicyNotWritable`, `RevisionNotHigher` or `ActivationFailed` | the policy management state ([§management-state](#management-state)) after the request |
| `Errors`     | when `Code` is `InvalidPolicy`                                                                  | a non-empty list of policy errors ([§policy-errors](#policy-errors))     |

This table is the closed set of error codes.

| Code                    | HTTP status | The request                                                                                        |
| ----------------------- | ----------- | -------------------------------------------------------------------------------------------------- |
| `BrokerBusy`            | 503         | arrives while the broker serves as many connections as it allows, which is implementation-defined, except as [§bypass](#bypass) states for a bypass request whose token the broker holds |
| `UnknownEndpoint`       | 404         | has a method and path that match no endpoint ([§endpoints](#endpoints))                            |
| `UnsupportedMediaType`  | 415         | has no `application/json` content type ([§transport](#transport))                                  |
| `Unauthenticated`       | 401         | comes from a client process the broker does not authenticate ([§authentication](#authentication)) |
| `AdministratorRequired` | 403         | replaces the policy from a process that is not an elevated administrator                           |
| `RequestTooLarge`       | 413         | has a body larger than its endpoint's limit ([§endpoints](#endpoints))                             |
| `BadRequest`            | 400         | has a malformed body ([§json](#json)), or a request object this contract does not allow            |
| `PolicyUnavailable`     | 503         | is an evaluation or execution request while the broker holds no accepted policy                    |
| `RequestIdConflict`     | 409         | reuses a `RequestId` for a different package request ([§execute](#execute))                        |
| `NotRunnable`           | 422         | is allowed, but the broker will not run it ([§not-runnable](#not-runnable))                        |
| `BypassTokenRejected`   | 403         | is a bypass request that no bypass token authorizes ([§bypass](#bypass))                           |
| `ProtectedPackage`      | 422         | is a protected uninstall ([§protected-package](#protected-package))                                |
| `BypassRequestUnreadable` | 422       | is a bypass request that is unreadable ([§bypass-reading](#bypass-reading))                        |
| `OperationNotFound`     | 404         | names an operation the broker does not hold for its owner ([§operations](#operations))             |
| `StaleStoreToken`       | 409         | replaces the policy with a store token that is not current ([§replacement](#replacement))          |
| `PolicyNotWritable`     | 409         | replaces the policy while the broker cannot write it ([§replacement](#replacement))                |
| `InvalidPolicy`         | 422         | replaces the policy with a document that is not valid ([§replacement](#replacement))               |
| `RevisionNotHigher`     | 409         | replaces the policy with one of the same `Id` and no higher `Revision` ([§replacement](#replacement)) |
| `PersistenceFailed`     | 500         | replaces the policy, and the broker failed to write it                                             |
| `ActivationFailed`      | 500         | replaces the policy, and the broker wrote it but failed to load it                                 |
| `InternalError`         | 500         | met a broker failure that no other code names                                                      |

When several outcomes apply to a request, the earliest in this list is the response; this fixes which outcome wins, not the order in which the broker runs its checks:

1. `BrokerBusy`;
2. `UnknownEndpoint`;
3. `UnsupportedMediaType`;
4. `Unauthenticated`;
5. `AdministratorRequired`;
6. `RequestTooLarge`;
7. `BadRequest`;
8. the outcomes of the endpoint's own section, in the order that section gives.

For outcomes 1 to 5 the broker sends the response without waiting for any byte of the body, so an unauthenticated client cannot make it read one.
A client that fails to send its body still reads the response.
For a request that is `BrokerBusy`, the broker starts and changes nothing, and the client may send the request again; except as [§bypass](#bypass) states for a token the broker holds, the response says nothing about any other request.
`InternalError` may replace an outcome of item 8.
A response is one this contract does not allow when its body is not a JSON object, lacks a member its table makes present, has a member whose value is outside its domain, or has an HTTP status other than the one its `Code` gives, or other than 200 for a response that is not an error response.
A client that receives `InternalError`, no response, or a response this contract does not allow treats the outcome of its request as unknown; [§execute](#execute) and [§replacement](#replacement) state how a client recovers from an unknown outcome.

<a id="health"></a>
## Health

The response has one member, `Status`: `Ready` when the broker holds an accepted policy, and `Paused` otherwise.
It names no policy, because any client may send it; an authenticated client learns the accepted policy from [§management](#management).

<a id="capabilities"></a>
## Capabilities

The response has these members.

| Member                    | Value                                                           |
| ------------------------- | --------------------------------------------------------------- |
| `ServerVersion`           | a string of 1 to 128 bytes, the version of the Devolutions Agent that hosts the broker |
| `OperationTimeoutSeconds` | an integer from 1 to 2147483647 ([§operations](#operations))   |
| `Managers`                | a list of manager capabilities, each naming a different manager |

A manager capability has these members.

| Member          | Value                                                                                         |
| --------------- | --------------------------------------------------------------------------------------------- |
| `Manager`       | a manager identifier ([CONTRACT.policy.md §managers](CONTRACT.policy.md#managers))            |
| `Operations`    | a non-empty list of operations ([CONTRACT.policy.md §request-properties](CONTRACT.policy.md#request-properties)) |
| `Scopes`        | a list of scopes                                                                              |
| `Architectures` | a list of architectures                                                                       |
| `OptIns`        | a list of `OptIns` keys ([§opt-ins](#opt-ins))                                               |

Which managers the list holds and what each entry contains are implementation-defined and may depend on the client's user.
A capability is advisory: whether a package request runs is decided only by [§evaluate](#evaluate) and [§execute](#execute).
A client learns what the broker supports from the other members, and infers nothing about it from `ServerVersion`.

<a id="package-request"></a>
## Package request

A package request is an object with these members.
It is the request that [CONTRACT.policy.md](CONTRACT.policy.md) evaluates, and an execution request also has `RequestId` ([§execute](#execute)).

| Member      | Required | Value                                                                                                 |
| ----------- | -------- | ----------------------------------------------------------------------------------------------------- |
| `Operation` | yes      | an operation ([CONTRACT.policy.md §request-properties](CONTRACT.policy.md#request-properties))      |
| `Manager`   | yes      | a manager identifier ([CONTRACT.policy.md §managers](CONTRACT.policy.md#managers))                  |
| `Source`    | yes      | an object with one member, `Name`, a string of 1 to 128 bytes                                         |
| `Package`   | yes      | a package object                                                                                      |
| `Scope`     | no       | a scope ([CONTRACT.policy.md §request-properties](CONTRACT.policy.md#request-properties))           |
| `Elevation` | yes      | an elevation ([CONTRACT.policy.md §request-properties](CONTRACT.policy.md#request-properties))      |
| `OptIns`    | no       | an opt-ins object ([§opt-ins](#opt-ins))                                                              |

A package object has these members.

| Member         | Required | Value                                                                                                   |
| -------------- | -------- | ------------------------------------------------------------------------------------------------------- |
| `Id`           | yes      | a string of 1 to 256 ASCII letters, digits and `.`, `_`, `+`, `@`, `/`, `:`, `[`, `]`, `,`, `#`, `$`, `%`, `{`, `}` and `-` |
| `Version`      | no       | a string of 1 to 128 bytes                                                                              |
| `Architecture` | no       | an architecture ([CONTRACT.policy.md §request-properties](CONTRACT.policy.md#request-properties))     |

A package request whose `Scope` is `Machine` and whose `Elevation` is `NonElevated` is `BadRequest`, because it contradicts itself; the broker does not elevate it silently.
A package request whose `Scope` is `User` and whose `Elevation` is `Elevated` is `BadRequest`, because a run as administrator would write with administrator rights into folders that the user's non-elevated processes can change.
A package request that is not `BadRequest` is well-formed.
This contract defines only the shape of a package request: a well-formed request may still be unreadable under [CONTRACT.policy.md §reading](CONTRACT.policy.md#reading), and evaluating it then gives a decision, `Deny` with the check `UnreadableRequest`, not an error.

<a id="opt-ins"></a>
### Opt-ins

`OptIns` lists the opt-ins the request asks for, keyed by the opt-in names of [CONTRACT.policy.md §opt-ins](CONTRACT.policy.md#opt-ins), as a policy's `Grants` and `Forbids` are.
A key present asks for its opt-in, and a request without `OptIns`, or with `OptIns` set to `{}`, asks for none.
This table gives the value of each key.

| Key                     | Value                                                                                   |
| ----------------------- | --------------------------------------------------------------------------------------- |
| `Interactive`           | `{}`                                                                                    |
| `SkipHashCheck`         | `{}`                                                                                    |
| `CustomInstallLocation` | an object with one member, `Path`, a string of 1 to 2048 bytes                          |
| `CustomParameters`      | an object with one member, `Values`, a list of 1 to 64 strings of 1 to 512 bytes        |
| `InstallerArguments`    | an object with the members `Arguments`, a string of 1 to 2048 bytes, and `Mode`, `Append` or `Replace` |
| `PrePostCommands`       | an object with the members `Pre` and `Post`, each optional and a string of 1 to 2048 bytes, at least one of them present |
| `KillBeforeOperation`   | an object with one member, `Processes`, a list of 1 to 64 image names, each a string of 1 to 128 bytes without `*` or `?` |
| `UninstallPrevious`     | `{}`                                                                                    |
| `NoUpgrade`             | `{}`                                                                                    |

An image name, such as `notepad.exe`, is the file name of a process's executable, and the operation stops the processes with that image name as [`taskkill /F /IM`][taskkill] does, among the processes in the Windows session that its request's owner ([§def-owner](#def-owner)) ran in when it sent the request only.
The broker runs that `taskkill` as it runs the operation's other processes, so a request whose `Elevation` is `NonElevated` runs it with its user's own token, the one the broker runs the operation's processes with, and stops only the processes that this token can stop.
Where that user is an administrator and User Account Control is disabled, that token is an elevated administrator token, and [§bypass](#bypass) and [§operations](#operations) state which operations then run.
When the request's `Elevation` is `Elevated`, the operation stops only those of them that run as the owner's Windows user, so that a run as administrator stops no other user's process.
`*` is excluded because `taskkill` reads it as a wildcard, and `?` because no Windows file name contains it.
The broker stops no process for an image name that contains `\`, `/`, `:`, `"`, `'` or a control character (Unicode general category Cc), because it passes each name to `taskkill` on a command line, or for one that starts with `-`, because `taskkill` reads such a name as one of its switches and not as an image name.
It stops the processes of every other image name, whatever the name's extension, and for a name without a `.`, those of that name followed by `.exe`, so `notepad` stops the processes of `notepad.exe`; a name it stops no process for is still well-formed.

Every key is well-formed with every manager; which managers accept a key is defined by [CONTRACT.policy.md §reading](CONTRACT.policy.md#reading), and what a value does by that contract's [§reading](CONTRACT.policy.md#reading), [§opt-ins](CONTRACT.policy.md#opt-ins), [§install-location](CONTRACT.policy.md#install-location) and [§managers](CONTRACT.policy.md#managers), and by [§operations](#operations) here.

<a id="equal-requests"></a>
### Equal package requests

Two package requests are equal when they have the same members with equal values, ignoring `RequestId`.
Two strings are equal when they have the same code points, two lists when they have equal entries in the same order, and two objects when they have the same keys with equal values, whatever the order of their keys.

<a id="policy-identity"></a>
## Policy identity

A policy identity is an object with these members, copied from the policy's `Metadata` ([CONTRACT.policy.md §metadata](CONTRACT.policy.md#metadata)).

| Member     | Value                               |
| ---------- | ----------------------------------- |
| `Id`       | the policy's `Id`, a string         |
| `Revision` | the policy's `Revision`, an integer |

<a id="decision"></a>
## Decision

A decision is an object with these members, whose values are those of [CONTRACT.policy.md §decision](CONTRACT.policy.md#decision) for the request, the accepted policy and the evaluation time.

| Member    | Value                                                                                                |
| --------- | ---------------------------------------------------------------------------------------------------- |
| `Outcome` | `Allow` or `Deny`                                                                                    |
| `Check`   | a check from [CONTRACT.policy.md §precedence](CONTRACT.policy.md#precedence)                         |
| `Rules`   | a list, possibly empty, of rule objects in the order that contract gives                             |
| `OptIns`  | a list, possibly empty, of opt-in names from [CONTRACT.policy.md §opt-ins](CONTRACT.policy.md#opt-ins), in the order of its table |
| `Audited` | a boolean                                                                                            |

A rule object has the member `Id`, the rule's id, and the member `Reason`, the rule's `Reason`, present only when the rule has one.

<a id="evaluate"></a>
## Evaluate

An evaluation request is a package request ([§package-request](#package-request)), and a `RequestId` in it is `BadRequest`.
The broker evaluates it against its accepted policy at its current time, starts nothing and changes nothing.
Its outcomes, in the order of [§errors](#errors) item 8, are:

1. `ProtectedPackage`, when the request is a protected uninstall ([§protected-package](#protected-package));
2. `PolicyUnavailable`, when the broker holds no accepted policy;
3. `NotRunnable`, when the decision's `Outcome` is `Allow` and [§not-runnable](#not-runnable) applies;
4. the evaluation response.

The evaluation response has these members.

| Member        | Value                                                                          |
| ------------- | ------------------------------------------------------------------------------ |
| `Decision`    | the decision ([§decision](#decision))                                          |
| `Policy`      | the identity of the policy that decided ([§policy-identity](#policy-identity)) |
| `EvaluatedAt` | the evaluation time, a timestamp                                               |

An evaluation response means that an execution request at that time, with a `RequestId` the broker does not hold, would start an operation exactly when its `Outcome` is `Allow`, unless that request's outcome is one of items 1 to 7 of [§errors](#errors) or `InternalError`, or the broker closes its connection without a response ([§transport](#transport)); it reserves nothing, and a later execution request is evaluated again.

<a id="not-runnable"></a>
### Not runnable

An allowed request whose `OptIns` has `PrePostCommands` and whose `Elevation` is `Elevated` is `NotRunnable`, because the broker never runs such a command with administrator rights, whatever the decision's `Audited`.
The error response carries the decision, whose `Outcome` is `Allow`, and the broker runs nothing for the request.
For a request, an accepted policy and an evaluation time, an evaluation request and an execution request get the same `NotRunnable` outcome.
[§operations](#operations) states how an operation ends when the broker would run its commands with an elevated token although its request's `Elevation` is `NonElevated`.

<a id="execute"></a>
## Execute

An execution request is a package request ([§package-request](#package-request)) with this member besides.

| Member      | Required | Value                                                                    |
| ----------- | -------- | ------------------------------------------------------------------------ |
| `RequestId` | yes      | an identifier the owner chooses, new for each operation it wants started |

Its outcomes, in the order of [§errors](#errors) item 8, are:

1. `RequestIdConflict`, when the broker holds an operation started for an execution request of the same owner with the same `RequestId`, and the two package requests are not equal ([§equal-requests](#equal-requests));
2. the replayed execution response, when the broker holds such an operation and the package requests are equal;
3. `ProtectedPackage`, when the request is a protected uninstall ([§protected-package](#protected-package));
4. `PolicyUnavailable`, when the broker holds no accepted policy;
5. `NotRunnable`, when the decision's `Outcome` is `Allow` and [§not-runnable](#not-runnable) applies;
6. the execution response.

The execution response has these members.

| Member        | Present                                                    | Value                                                                          |
| ------------- | ---------------------------------------------------------- | ------------------------------------------------------------------------------ |
| `Decision`    | always                                                     | the decision ([§decision](#decision))                                          |
| `Policy`      | always                                                     | the identity of the policy that decided ([§policy-identity](#policy-identity)) |
| `EvaluatedAt` | always                                                     | the evaluation time, a timestamp                                               |
| `OperationId` | when `Decision.Outcome` is `Allow`                         | the operation's id, an identifier                                              |
| `Status`      | when `Decision.Outcome` is `Allow`                         | the operation's status when the response is written ([§operations](#operations)) |
| `EventPipe`   | when the broker created an event channel for the operation | the name of the operation's event channel pipe, a string of 1 to 256 ASCII letters, digits, `.`, `_` and `-` ([§event-channel](#event-channel)) |

When `Decision.Outcome` is `Allow`, the broker starts one operation for the request before writing the response, and the operation's owner is the request's owner.
An execution request that starts no operation, whatever its outcome, leaves its `RequestId` unused.
`BrokerBusy` is such an outcome, and since the broker reads none of the body, it does not tell whether an earlier request with the same `RequestId` started an operation.
A replayed execution response has the `Decision`, `Policy`, `EvaluatedAt`, `OperationId` and `EventPipe` of the response to the request that started the operation, and the operation's current `Status`; the broker evaluates nothing and starts nothing for it.
When several execution requests of one owner with one `RequestId` arrive together, the broker starts at most one operation for them, and every response to them that carries an `OperationId` carries that operation's.
A client that does not know the outcome of an execution request sends the same request again with the same `RequestId`, and gets the operation that request started, if any, without starting a second one, for as long as the broker holds the operation ([§operations](#operations)).
Once the broker no longer holds it, including after the broker restarts, the same request is evaluated again and, when allowed, starts a second operation.

<a id="protected-package"></a>
### Protected package

The broker, which Devolutions Agent hosts, starts no operation for a request that names the Agent as a package to uninstall: no policy and no bypass token lets a protected uninstall start one.
A request removes a package when its `Operation` is `Uninstall`, or when its `OptIns` has `UninstallPrevious`, which has the manager uninstall the installed version ([CONTRACT.policy.md §opt-ins](CONTRACT.policy.md#opt-ins)).
A protected uninstall is an evaluation request, an execution request or a bypass request that removes a package and either names Devolutions Agent, or has the `Manager` `Winget` and arrives while the broker cannot read the product code of the installed Devolutions Agent, so that the broker cannot verify that its `Package.Id` does not contain it.
A request names Devolutions Agent when its `Manager` and `Package.Id` are `Winget` and `Devolutions.Agent`, or `Chocolatey` and `devo-agent`, comparing `Package.Id` ignoring ASCII case after removing its text from its first `#` and then its text from its last `@`, or when its `Manager` is `Winget` and its `Package.Id` contains the product code of the installed Devolutions Agent in hyphenated form, ignoring ASCII case.
When no Devolutions Agent is installed from its MSI package, there is no product code: the broker reads that there is none, which is not a failure to read it, and no `Package.Id` contains one.
An Install or Update that names Devolutions Agent and has no `UninstallPrevious` is not a protected uninstall.
[§evaluate](#evaluate), [§execute](#execute) and [§bypass](#bypass) give where `ProtectedPackage` falls among their outcomes.

<a id="bypass"></a>
## Bypass

A bypass request asks the broker to run a package request that a bypass token authorizes, without evaluating it against any policy, so the broker runs it whether or not it holds an accepted policy.
It carries the token as the value of an `X-Devolutions-Bypass-Token` header, and its body is an execution request ([§execute](#execute)) with these differences:

- `Source` is optional when `Operation` is `Install` or `Update`, and the request is `BadRequest` when `Operation` is `Uninstall` and `Source` is present;
- `OptIns` has no key other than `NoUpgrade`, and any other key is `BadRequest`;
- `Package` has no `Architecture`, and one is `BadRequest`.

A bypass token is a string of 1 to 2048 ASCII letters, digits, `.`, `_`, `~`, `:` and `-` whose first character is an ASCII letter or digit.
The Agent gives the broker each token with the bypass request it binds, `RequestId` included, and the SID of the Windows user it binds.
The broker holds a token until the token is used up or the broker discards it, and discards it no later than 60 seconds after the Agent gave it, so a token authorizes no request after that and an unused token never starts an operation later.
A restart of the broker discards every token, and the broker may discard one earlier.
A bypass token authorizes a bypass request when the broker holds it, the request has exactly one `X-Devolutions-Bypass-Token` header and that header's field value ([RFC 9110 §5.5][rfc9110-field-values]) is the token with exact characters, the request's body is equal to the bound request ([§equal-requests](#equal-requests)) with the same `RequestId`, and the SID of the request's owner is the bound user's.
In a bypass request, `RequestId` is the one the token binds, which the Agent chooses rather than the owner.
No response and no event channel frame carries a bypass token.
A bypass request with exactly one `X-Devolutions-Bypass-Token` header whose field value is a token the broker holds is `BrokerBusy` only while the broker serves another bypass request with exactly one such header and the same field value, so that each token the broker holds needs at most one connection beyond those the broker allows.
This limits the `BrokerBusy` response only: the broker may still close the connection of such a request without a response as [§transport](#transport) states.
The outcomes of a bypass request, in the order of [§errors](#errors) item 8, are:

1. the replayed bypass response, when the request has exactly one `X-Devolutions-Bypass-Token` header and the broker holds an operation started for a bypass request of the same owner whose header carried the same token, with an equal body and the same `RequestId`;
2. `BypassTokenRejected`, when no bypass token authorizes the request;
3. `ProtectedPackage`, when the request is a protected uninstall ([§protected-package](#protected-package));
4. `BypassRequestUnreadable`, when the request is unreadable ([§bypass-reading](#bypass-reading));
5. the bypass response.

The bypass response has these members.

| Member        | Present                                                    | Value                                                                            |
| ------------- | ---------------------------------------------------------- | -------------------------------------------------------------------------------- |
| `OperationId` | always                                                     | the operation's id, an identifier                                                |
| `Status`      | always                                                     | the operation's status when the response is written ([§operations](#operations)) |
| `EventPipe`   | when the broker created an event channel for the operation | the name of the operation's event channel pipe, as in [§execute](#execute)      |

For the bypass response, the broker uses up the token and starts one operation for the request before writing the response, and the operation's owner is the request's owner.
The broker runs every process of the operation with a token of the bound user that is elevated exactly when `Elevation` is `Elevated`; when it cannot, the operation runs no step and ends `Failed`.
A used-up token never authorizes a request again, even when its operation fails or the response is lost.
The broker remembers a used-up token until 60 seconds after the Agent gave it, and does not hold a token that the Agent gives again while the broker remembers it.
After that, or after a restart, the broker need not tell a used-up token from one it was never given, so the rule that a token starts at most one operation relies on the Agent giving each token once, which belongs to the Agent's contract ([CONTRACT.package-management.md][agent-contract]).
A token with the characters of a used-up token that the Agent gives after that is a new token, which the broker holds as any other, except that, while the broker holds the operation that a request with those characters started, it may treat the new token as used up and not hold it.
A bypass request that starts no operation does not use up its token, and its response says nothing about any other request with the same token: `BypassTokenRejected` does not tell whether another request used the token up, and `BrokerBusy` does not tell whether an earlier request did, since the broker reads none of the body and may discard a token before 60 seconds.
A replayed bypass response has the `OperationId` and `EventPipe` of the response to the request that started the operation, and the operation's current `Status`; the broker starts nothing for it.
When several bypass requests with one token arrive together, the broker starts at most one operation for them, every response to them that carries an `OperationId` carries that operation's, and each of them that has the owner, body and `RequestId` of the one that started it gets the bypass response or the replayed bypass response.
A client that does not know the outcome of a bypass request sends the same request again with the same token, and gets the operation that request started, if any, without starting a second one, for as long as the broker holds the operation ([§operations](#operations)); once it no longer holds it, the request is `BypassTokenRejected`.
The `RequestId` of a bypass request neither conflicts with nor replays an execution request, and that of an execution request neither conflicts with nor replays a bypass request.

<a id="bypass-reading"></a>
### Reading a bypass request

A bypass request with `Source` is read as the package request with the same members, without `RequestId`, under [CONTRACT.policy.md §reading](CONTRACT.policy.md#reading), and the broker runs the command that reading describes.
A bypass request is not evaluated, so an unreadable one gets the error `BypassRequestUnreadable` rather than a decision.
A bypass request without `Source` leaves the choice of source to the manager.
It is read in the same way, with the `Source.Name` this list gives it, or with none; within a case of a reading, a test of `Source.Name` applies only when the request has one, and a test of other members alone still applies, also where the case joins the two with "or":

- under a manager whose reading names its only source name, or the only source name of the request's operation, `Source.Name` is that name, and the broker runs the command for it;
- under `Scoop`, the request has no `Source.Name`, the broker passes `Package.Id` alone, which Scoop looks up in its buckets, and the request is unreadable unless `Package.Id` is one or more ASCII letters, digits, `-`, `_` and `.`, contains no `...`, does not end with `.`, and does not end with `.json` ignoring ASCII case;
- under `Vcpkg`, the request has no `Source.Name`, the broker passes `Package.Id` as it is, so the command uses its triplet, or Vcpkg's default triplet when it has none, and the architecture is unknown;
- in every other case, the request has no `Source.Name`, and the broker passes no source to the manager, which uses the sources configured for it.

An Install or Update without `Source` whose `Elevation` is `Elevated` is unreadable unless its manager is `Winget` or `Chocolatey`, because a run as administrator uses only sources from machine-wide configuration that only an administrator can change, and the sources that those two managers are configured with are such sources.
This includes such a request under `PowerShell`.
The broker runs an `Elevated` Install or Update under `PowerShell` with a repository store that only administrators can change, but [CONTRACT.policy.md §manager-powershell](CONTRACT.policy.md#manager-powershell) makes such a run readable only for a request that names `PSGallery`, and a request without `Source` names no source.

<a id="operations"></a>
## Operations

An operation runs these steps in order, skipping a step whose `OptIns` member its request lacks:

1. it stops the processes of `KillBeforeOperation`;
2. it runs the `Pre` command of `PrePostCommands`;
3. it runs the manager process ([§def-manager-process](#def-manager-process)), which carries out the package request;
4. it runs the `Post` command of `PrePostCommands`.

This table is the closed set of operation statuses.

| Status      | Terminal | The operation                                                                 |
| ----------- | -------- | ----------------------------------------------------------------------------- |
| `Starting`  | no       | was started, and its manager process has not been launched                    |
| `Running`   | no       | has launched its manager process                                              |
| `Canceling` | no       | was asked to cancel and has not ended                                         |
| `Completed` | yes      | ended after its manager process exited on its own with code 0                 |
| `Failed`    | yes      | ended otherwise, as the rules below state                                     |
| `Canceled`  | yes      | was ended by the broker on a cancel request ([§cancel](#cancel))              |

A status changes only from `Starting` to `Running`, from `Starting` or `Running` to `Canceling`, and from a status that is not terminal to a terminal one, so a terminal status never changes.
A process of the operation runs too long when it runs longer than `OperationTimeoutSeconds` ([§capabilities](#capabilities)), and the broker then stops it.
These rules decide how an operation that is not canceled ends:

- when its request has `PrePostCommands` and the token the broker would run its processes with is elevated, such as when User Account Control is disabled, it runs no step and ends `Failed`, because the broker never runs a `Pre` or `Post` command with an elevated token;
- when its request is an Update that has `Source` and for which [CONTRACT.policy.md §managers](CONTRACT.policy.md#managers) has the broker check the recorded source, and the broker has not read records that all name its `Source.Name`, it runs no step and ends `Failed`;
- a failure to stop a process of `KillBeforeOperation` is ignored;
- when the `Pre` command cannot be run, exits with a code other than 0 or runs too long, it runs no later step and ends `Failed`;
- when the manager process cannot be launched or runs too long, it runs no later step and ends `Failed`;
- when the manager process exits on its own, it runs the `Post` command and then ends `Completed` when the manager process's exit code is 0, and `Failed` otherwise, however the `Post` command ends.

The broker never gives two operations the same `OperationId`.
An operation started by a request outside this contract is not an operation of this contract: no request of this contract names it, and its request's id neither conflicts with nor replays an execution request of this contract.
While the broker keeps running, it holds every operation whose status is not terminal, and holds a terminal operation for at least 300 seconds after it ended; a restart of the broker forgets every operation.
Once the broker no longer holds an operation, a request naming its `OperationId` is `OperationNotFound`, and its `RequestId` is unused again.
A status or cancel request names an operation the broker holds for its owner only when the operation's owner is the request's owner, so that the response for another owner's operation is the same as for an operation the broker does not hold.

<a id="status"></a>
## Status

The request is `OperationNotFound` when the broker holds no operation with the path's `OperationId` for the request's owner.
Otherwise the response has these members.

| Member        | Present                                                                                     | Value                                                     |
| ------------- | ------------------------------------------------------------------------------------------- | --------------------------------------------------------- |
| `Status`      | always                                                                                      | the operation's current status                            |
| `StartedAt`   | once the operation's manager process was launched                                           | when it was launched, a timestamp                         |
| `CompletedAt` | when the status is terminal                                                                 | when the operation ended, a timestamp                     |
| `ExitCode`    | when the status is terminal and the manager process exited on its own                       | the manager process's exit code, an integer from -2147483648 to 2147483647 |
| `Message`     | optional                                                                                    | a string of at most 2048 bytes, which carries no meaning a client may depend on |

<a id="cancel"></a>
## Cancel

The request is `OperationNotFound` when the broker holds no operation with the path's `OperationId` for the request's owner.
Otherwise, when the operation's status is not terminal, the broker sets it to `Canceling` and runs no later step.
Before the manager process has exited on its own, the broker stops the operation's running process and the operation ends `Canceled`, unless the rules of [§operations](#operations) ended it first.
Once the manager process has exited on its own, the broker stops or skips the `Post` command, and the operation ends as that exit decides ([§operations](#operations)).
The response has one member, `Status`, the operation's status after the request: `Canceling` when it was not terminal, and its terminal status otherwise.
Sending a cancel request again has no other effect.

<a id="event-channel"></a>
## Event channel

For every operation it starts, the broker creates the pipe `\\.\pipe\` followed by the response's `EventPipe` before writing the execution or bypass response, unless creating the pipe fails, in which case the response has no `EventPipe`.
The broker creates the pipe as the first instance of its name and allows no other instance, so creating it fails when another process created that name first.
Any process of the operation owner's Windows user, the local system and members of the Administrators group can open the pipe, for reading only; another process of the same user can therefore read the frames of an operation started by an execution request.
The broker serves at most one connection on the pipe.
For an operation started by a bypass request, the broker sends frames only on a connection from a process it authenticates ([§authentication](#authentication)) as the operation's owner ([§def-owner](#def-owner)), and closes any other connection without sending a frame; that connection is not the one it serves.
After it closes such a connection, the broker does not listen on the pipe for one second, which limits how often a process that keeps connecting makes the broker identify it.
Until the broker closes the channel, opening the pipe fails with `ERROR_PIPE_BUSY` while a process is connected to it or the broker is not listening on it.
A client that finds the pipe busy waits for an instance, such as with `WaitNamedPipe`, and opens it again.
The channel is closed once opening the pipe fails with `ERROR_FILE_NOT_FOUND`.
The channel promises no delivery to the owner: another process that can open the pipe can connect to its single instance before the owner does, and for an operation started by a bypass request can keep the pipe busy by connecting again and again.
The broker closes the channel only:

- after sending `FINISH`;
- when no connection it serves has opened 60 seconds after the operation's status became terminal;
- when a frame is not fully written 30 seconds after the broker began writing it;
- when the client closes its end;
- when a failure of the broker leaves it unable to tell which process is connected to the pipe: listening on the pipe fails, the identification of a connected process does not complete, or closing a connection it does not serve fails or does not complete;
- when the broker stops.

Closing the channel never affects the operation.
A client that cannot open the channel, or whose channel closes before the `FINISH` frame, learns the operation's status with status requests.

<a id="frames"></a>
### Frames

The channel carries a sequence of frames, and every integer in a frame is unsigned and little-endian.
A frame is a 4-byte body size, a 2-byte frame kind, and a body of that size.
A fatal frame defect ends the channel for the client: it closes the channel and learns the operation's status with status requests.
A body size larger than 65536 is a fatal frame defect.
This table is the closed set of frame kinds.

| Kind     | Name              | Body                                                                 |
| -------- | ----------------- | -------------------------------------------------------------------- |
| `0x0000` | `HELLO`           | 4 bytes: a 2-byte major version `2`, then a 2-byte minor version `0` |
| `0x0001` | `STATUS_UPDATED`  | empty                                                                |
| `0x0002` | `FINISH`          | empty                                                                |
| `0x0003` | `STDOUT`          | 1 to 65536 bytes of UTF-8 text                                       |
| `0x0004` | `STDERR`          | 1 to 65536 bytes of UTF-8 text                                       |
| `0x0005` | `STDOUT_OVERFLOW` | 4 bytes: a number of standard output bytes dropped                   |
| `0x0006` | `STDERR_OVERFLOW` | 4 bytes: a number of standard error bytes dropped                    |

A frame of a kind in the table whose body has another size, or a `STDOUT` or `STDERR` body that is not valid UTF-8, is a fatal frame defect.
A client skips a frame whose kind is not in the table, and a `HELLO` major version other than `2` is a fatal frame defect.
The end of the stream inside a frame is a fatal frame defect, not a close.

<a id="frame-order"></a>
### Frame order

The broker sends only the frame kinds in the table.
`HELLO` is the first frame and is sent once.
The broker sends `STATUS_UPDATED` after each change of the operation's status, which the client reads with a status request.
Once the operation reaches a terminal status, the broker sends `STATUS_UPDATED`, may then send data and overflow frames for output it read earlier, and sends `FINISH` last.
An operation has one standard output stream and one standard error stream, each the concatenation of that output of the `Pre` command and then of the manager process, in the order the broker read it; `STDOUT` and `STDERR` carry them.
The broker decodes each stream as one UTF-8 sequence, replacing each maximal subpart of an ill-formed sequence, including an incomplete sequence at the end of the stream, with U+FFFD, as the [Unicode Standard 16.0.0][unicode16] chapter 3.9 describes for U+FFFD substitution of maximal subparts.
A code point is never split across frames.
When the client reads too slowly, the broker may drop the oldest decoded output of a stream that it has not sent; it then sends that stream's overflow frame before the next data frame of that stream or before `FINISH`.
The numbers of a stream's overflow frames count the bytes of decoded output dropped, and add up to all the bytes dropped since the previous data frame of that stream, using several frames when one number cannot hold them.
The broker drops no `HELLO`, `STATUS_UPDATED` or `FINISH` frame while the channel is open.

<a id="management"></a>
## Policy management

The response has one member, `Management`, the broker's policy management state.

<a id="management-state"></a>
### Policy management state

| Member           | Present                                    | Value                                                                    |
| ---------------- | ------------------------------------------ | ------------------------------------------------------------------------ |
| `State`          | always                                     | `Active`, `Missing` or `Invalid`                                         |
| `Path`           | always                                     | the path of the policy file the broker reads, a non-empty string of at most 32767 UTF-16 code units |
| `StoreToken`     | always                                     | a store token                                                            |
| `ReadOnlyReason` | when a replacement cannot write the policy | a reason from the table below                                            |
| `Document`       | when `State` is `Active`                   | the content of the policy file, as a string                              |
| `InvalidReason`  | when `State` is `Invalid`                  | a reason from the table below                                            |
| `Errors`         | when `InvalidReason` is `InvalidDocument`  | a non-empty list of policy errors ([§policy-errors](#policy-errors))     |

`State` is `Active` when the broker holds an accepted policy read from the policy file, `Missing` when no file exists at `Path`, and `Invalid` otherwise; the broker holds no accepted policy unless `State` is `Active`.
A store token is a string of 1 to 512 ASCII letters, digits, `.`, `_`, `~`, `:` and `-` whose first character is an ASCII letter or digit, which a client only compares and sends back.
The broker gives each content of the policy file, and its absence, its own store token, so two states carry the same store token only when the broker observed no change of the policy file between them.
`Document` is the file's bytes decoded as UTF-8, so a leading byte order mark becomes a leading U+FEFF, and a document the broker accepted from a replacement comes back exactly as it was sent.
When the accepted policy was converted from an earlier policy format, `Document` holds the file's text in that format.
That sentence and the `InvalidReason` `Unconvertible` apply only to a policy file in an earlier format ([INTENT.legacy.md §format-1](INTENT.legacy.md#format-1)), and leave this contract when the broker stops reading that format.
This table is the closed set of `InvalidReason` values.

| InvalidReason           | The policy file                                                                          |
| ----------------------- | ---------------------------------------------------------------------------------------- |
| `ReadFailed`            | cannot be opened or read                                                                 |
| `UnsupportedPath`       | has a path whose form or extension the broker does not read                              |
| `InsecureStorage`       | or its location fails the broker's storage security checks                               |
| `InvalidDocument`       | is not a valid policy document ([CONTRACT.policy.md §errors](CONTRACT.policy.md#errors)) |
| `Unconvertible`         | holds a policy in an earlier format that the broker refuses to convert                   |
| `MonitoringUnavailable` | cannot be watched for changes, so the broker does not rely on it                         |

This table is the closed set of `ReadOnlyReason` values.

| ReadOnlyReason            | The broker cannot write the policy file because                       |
| ------------------------- | --------------------------------------------------------------------- |
| `MonitoringUnavailable`   | it cannot watch the file for changes                                  |
| `UnsupportedPath`         | the path has a form or extension it does not write                    |
| `UnsafePath`              | the path or its location fails its storage security checks            |
| `InsufficientPermissions` | it lacks the permissions to write it                                  |
| `UnsupportedFileSystem`   | the file system cannot replace the file atomically                    |

A state whose `InvalidReason` is `MonitoringUnavailable` has the `ReadOnlyReason` `MonitoringUnavailable`.
Which reason applies is implementation-defined when several do.

<a id="policy-errors"></a>
### Policy errors

A policy error is an object with these members, reporting one error of [CONTRACT.policy.md §errors](CONTRACT.policy.md#errors).

| Member    | Value                                                                  |
| --------- | ---------------------------------------------------------------------- |
| `Code`    | an error code from that section                                        |
| `Pointer` | the error's location, a [JSON Pointer][rfc6901] string, possibly empty |

A list of policy errors may hold one error, with the same `Code` and `Pointer`, more than once, as a reader may report it more than once ([CONTRACT.policy.md §errors](CONTRACT.policy.md#errors)).

<a id="validation"></a>
## Policy validation

A policy validation request is an object with this member.

| Member     | Required | Value                                   |
| ---------- | -------- | --------------------------------------- |
| `Document` | yes      | a string, the text of a policy document |

The document is the UTF-8 encoding of the string, so the rules of [CONTRACT.policy.md §json](CONTRACT.policy.md#json) apply to it, including its size limit and its byte order mark.
The body limit of [§endpoints](#endpoints) holds any document within that size limit, whatever escapes the client writes in the string.
The response has one member, `Errors`, the list of policy errors that the policy contract has a reader report for the document, which is empty exactly when the document is valid.
Validation reads and changes nothing the broker stores.

<a id="replacement"></a>
## Policy replacement

A policy replacement request is an object with these members.

| Member               | Required | Value                                                                     |
| -------------------- | -------- | ------------------------------------------------------------------------- |
| `ExpectedStoreToken` | yes      | a store token ([§management-state](#management-state))                    |
| `Document`           | yes      | a string, the text of a policy document, as in [§validation](#validation) |

The current store token is the store token of the policy file as it is when the broker decides the request, or when it writes the file for a request it writes.
Its outcomes, in the order of [§errors](#errors) item 8, are:

1. `StaleStoreToken`, when `ExpectedStoreToken` is not the current store token;
2. `PolicyNotWritable`, when the current state has a `ReadOnlyReason`;
3. `InvalidPolicy`, when the document is not valid, with its errors as [§validation](#validation) gives them;
4. `RevisionNotHigher`, when the broker holds an accepted policy whose `Id` equals the document's and whose `Revision` is not lower than the document's;
5. `PersistenceFailed`, when the broker failed to write the policy file;
6. `ActivationFailed`, when the broker wrote the policy file and does not hold the document as its accepted policy;
7. the replacement response.

A policy file that changes after the broker checked `ExpectedStoreToken` and before it writes makes the request `StaleStoreToken`, and the broker never writes over that change.
A document whose `Id` differs from the accepted policy's may have any `Revision`, and so may any document while the broker holds no accepted policy.
On success, the broker writes the UTF-8 encoding of `Document` as the whole content of the policy file, without changing it, and holds that document as its accepted policy before writing the response.
The replacement response has one member, `Management`, whose `State` is `Active`, whose `Document` equals the request's, and whose `StoreToken` differs from `ExpectedStoreToken`.
A package request evaluated after the response is evaluated against the new policy.
When several replacement requests with the same `ExpectedStoreToken` arrive together, at most one of them succeeds, and no other writes the policy file.
A client that does not know the outcome of a replacement reads the policy management state: a `Document` equal to the one it sent shows that its replacement, or one with the same document, succeeded.

[agent-contract]: https://github.com/Devolutions/devolutions-gateway/blob/master/crates/agent-channel-proto/CONTRACT.package-management.md
[rfc6901]: https://www.rfc-editor.org/rfc/rfc6901
[rfc8259]: https://www.rfc-editor.org/rfc/rfc8259
[rfc9110-field-values]: https://www.rfc-editor.org/rfc/rfc9110#section-5.5
[rfc9112]: https://www.rfc-editor.org/rfc/rfc9112
[taskkill]: https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/taskkill
[unicode16]: https://www.unicode.org/versions/Unicode16.0.0/
