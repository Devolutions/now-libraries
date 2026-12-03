Devolutions NOW package broker API for .NET
===========================================

`Devolutions.Now.Policy.Api` contains the .NET DTOs for the Devolutions NOW package broker API. It is the C# mirror of the Rust `now-policy-api` model crate and is validated against the OpenAPI schema generated from Rust.

Purpose
-------

This package contains request, response, status, health, capabilities, active-policy inspection and management, and error DTOs for package broker clients and implementations. It does not perform HTTP transport, named-pipe I/O, policy validation/evaluation, persistence, or package-manager execution.

Top-level request DTOs carry `RequestKind` and `RequestVersion`; top-level response DTOs carry
`ResponseKind` and `ResponseVersion`. Kind properties are fixed discriminators that serialize
automatically and reject mismatched values on deserialization. This is required for further protocol
evolution and allows the client to switch transport from HTTP to other mechanisms without changing
the wire schema.

The DTOs are used to:

- serialize package broker requests from .NET clients;
- deserialize broker health, capability, active-policy, evaluation, execution, status, and error responses;
- share the same JSON wire shape as the Rust source-of-truth model;
- provide compatibility conversions between package broker API enums and the `Devolutions.Now.Policy.Model` policy enums.

Embedded policy documents and response policy projections use the software-managed `PolicyFormatVersion` field. New values are stamped as `1.0.0`; supported numeric versions in the 1.x line are accepted and preserved.

Architecture
------------

- `RequestModels.cs` defines `PackageRequest` and request context/options.
- `ResponseModels.cs` defines active-policy, evaluation, and execution responses plus shared response context, summaries, decisions, policy info, diagnostics, and operation submission. `PolicyResponse` embeds the canonical `Devolutions.Now.Policy.Model.PolicyDocument`.
- `PolicyManagementModels.cs` defines atomic management snapshots, raw JSON draft requests, versioned validation findings/receipts, optimistic replacement intents, and management responses.
- `StatusModels.cs` defines status query request/response DTOs.
- `MetaModels.cs` defines health, capabilities, manager capability, and error DTOs.
- `Enums.cs` defines package broker API enums and JSON string enum converters.
- `BrokerSerializer.cs` defines source-generated serializer options for the broker wire format. Public `BrokerSerializer.Options` and `BrokerSerializer.PrettyOptions` support every broker DTO, including the embedded policy model, without reflection and reject JSON null for non-nullable contract members.
- Both strict and non-strict broker deserialization reject duplicate property names before typed deserialization, including duplicates inside opaque draft JSON and embedded policy/management response objects. Embedded policy models also reject unknown members on every broker input path so removed restrictions cannot be discarded. Escaped names are decoded and compared with ordinal, case-sensitive equality.
- `PolicyCompatibility.cs` maps compatible API enums to and from `Devolutions.Now.Policy.Model` enums.

Opaque policy store tokens and validation receipts are restricted to safe printable ASCII (`A-Z`, `a-z`, `0-9`, `.`, `_`, `~`, `:`, `-`) beginning with an ASCII alphanumeric character, so Rust and .NET enforce identical bounds.

`BrokerApi.MaxPolicyManagementBodyBytes` exposes the fixed 16 MiB limit for the complete serialized
HTTP body of policy validation and replacement requests. It is separate from the package-operation
limit advertised by broker capabilities.

Policy replacement retains the validation receipt, expected store token, operation, and explicit overwrite-conflict handling.
Validation warnings are advisory findings for inline client UX and do not require a wire-level acknowledgement to save a valid draft.

Because policy documents are JSON-only, configured `.yaml`, `.yml`, extensionless, and other
non-JSON paths use `PolicyReadOnlyReason.UnsupportedFormat` in management snapshots and
`ErrorCode.UnsupportedPolicyFormat` for structured HTTP 422 errors.

2.0 wire types
--------------

The `Devolutions.Now.Policy.Api.V2` namespace holds the types of the 2.0 requests and responses of `policies/CONTRACT.wire.md`.
It shares nothing with the 1.x types of this package or with `Devolutions.Now.Policy.Model`, so that a later release can delete both.

- One class per message and nested object, and one enum per closed set, such as `Operation`, `Manager`, `OperationStatus` and `ErrorCode`.
- `BrokerV2.Endpoints` is the endpoint table, `BrokerV2.HttpStatus` maps an `ErrorCode` to its HTTP status, and `BrokerV2.OperationPath` builds the path of an operation.
- `BypassToken.IsValid` checks the domain of a bypass token, which travels in the `BrokerV2.BypassTokenHeader` header.
- `Timestamp` holds a timestamp as the text it was read from, because `DateTimeOffset` cannot hold the 9 fractional digits the wire allows.
  Equality compares instants, and `Timestamp.FromDateTimeOffset` writes an instant in UTC with the offset `Z`.
- `BrokerV2Serializer.Serialize` and `Deserialize` use source-generated metadata only.
  `Deserialize` throws `JsonException` for whatever the contract rejects: members a request type does not define, repeated keys, `null`, enum text that does not match exactly, integers written with a fraction or exponent, strings and lists outside their limits, and a response member whose presence disagrees with the contract.
  A response type ignores members the contract does not define.
  `Serialize` writes optional members only when set and does not validate.

OpenAPI relationship
--------------------

The OpenAPI document is generated by the Rust server template and published under:

```text
policies\rust\now-policy-api\openapi\now-policy-api.yaml
```

Regenerate it with:

```powershell
cargo run -p now-policy-server-template --bin generate-now-policy-api-openapi --locked
```

After schema changes, run the .NET client tests to verify these DTOs still match the Rust contract.

Validation
----------

Useful targeted checks:

```powershell
dotnet test policies\dotnet\Devolutions.Now.Policy.Client.Tests\Devolutions.Now.Policy.Client.Tests.csproj
dotnet format policies\dotnet\Devolutions.Now.Policy.slnx --verify-no-changes
```

Run the Rust `now-policy-api` and `now-policy-server-template` tests when changing shared API semantics.
