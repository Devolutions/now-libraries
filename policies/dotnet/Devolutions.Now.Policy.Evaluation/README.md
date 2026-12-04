Devolutions NOW policy evaluation for .NET
==========================================

`Devolutions.Now.Policy.Evaluation` reads and validates the format 2.x policy documents that `policies/CONTRACT.policy.md` specifies, and decides package requests against them.
It is the C# counterpart of the Rust crate `now-policy-eval`, and both pass the same conformance suite in `policies/test-data/policy-conformance`.

`PolicyReader.Read` takes the bytes of a document and returns either a `Policy` or the non-empty list of its `ValidationError` values, each with an error code and an RFC 6901 pointer.
`RiskGuidance.Evaluate` takes a valid `Policy` and returns the `RiskWarning` values that `policies/CONTRACT.policy.md` §risk-guidance describes, each with a level, a table row and a JSON Pointer.
`Timestamp` reads the contract's timestamps and compares them as instants at nanosecond precision.

`PolicyEvaluator.Evaluate` takes a `Policy`, a `PackageRequest` and an evaluation `Timestamp`, and returns a `Decision`: the outcome, the check that produced it, the rules and opt-ins it names, and whether audit mode let a denied request run.
`PackageRequest` is the package request of `policies/CONTRACT.wire.md` without its `RequestId`.
A request that is not well-formed under that contract, such as an out-of-range length, an undefined enum value or a string with an unpaired surrogate, gets no decision: `Evaluate` throws `BadRequestException`, and `PolicyEvaluator.IsWellFormed` checks a request beforehand.
An unreadable request is well-formed and gets a `Deny` decision with the check `UnreadableRequest`.

The package follows the contract where .NET defaults differ from it.
Case-insensitive comparison uses the simple uppercase mappings of Unicode 16.0.0 in `UnicodeTables.g.cs`, never the platform's casing.
The JSON reader is hand-written, because the contract rejects duplicate keys, unpaired surrogates and nesting deeper than 64 levels, which `System.Text.Json` accepts or handles differently by default.
Regenerate `UnicodeTables.g.cs` with `cargo xtask unicode tables`.
