Devolutions NOW policy evaluation for .NET
==========================================

`Devolutions.Now.Policy.Evaluation` reads and validates the format 2.x policy documents that `policies/CONTRACT.policy.md` specifies.
It is the C# counterpart of the Rust crate `now-policy-eval`, and both pass the same conformance suite in `policies/test-data/policy-conformance`.

`PolicyReader.Read` takes the bytes of a document and returns either a `Policy` or the non-empty list of its `ValidationError` values, each with an error code and an RFC 6901 pointer.
`Timestamp` reads the contract's timestamps and compares them as instants at nanosecond precision.

The package follows the contract where .NET defaults differ from it.
Case-insensitive comparison uses the simple uppercase mappings of Unicode 16.0.0 in `UnicodeTables.g.cs`, never the platform's casing.
The JSON reader is hand-written, because the contract rejects duplicate keys, unpaired surrogates and nesting deeper than 64 levels, which `System.Text.Json` accepts or handles differently by default.
Regenerate `UnicodeTables.g.cs` with `cargo xtask unicode tables`.
