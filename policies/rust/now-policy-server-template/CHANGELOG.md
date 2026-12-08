# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

## [[0.8.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.7.1...now-policy-server-template-v0.8.0)] - 2026-12-03

### <!-- 1 -->Features

- [**breaking**] Update `now-policy-api` to 0.8, re-exporting `ErrorCode::BrokerBusy` ([#136](https://github.com/Devolutions/now-libraries/issues/136)) ([4b672ee9c7](https://github.com/Devolutions/now-libraries/commit/4b672ee9c7c04aa913dc7a739bd941b49e1ee9f6))
- Map `ErrorCode::BrokerBusy` to `503 Service Unavailable` ([#136](https://github.com/Devolutions/now-libraries/issues/136)) ([4b672ee9c7](https://github.com/Devolutions/now-libraries/commit/4b672ee9c7c04aa913dc7a739bd941b49e1ee9f6))
- Pass `ErrorCode::BrokerBusy` from `PackageBrokerServer::execute_grant` through `POST /v1/package-operations/execute-grant` ([#136](https://github.com/Devolutions/now-libraries/issues/136)) ([4b672ee9c7](https://github.com/Devolutions/now-libraries/commit/4b672ee9c7c04aa913dc7a739bd941b49e1ee9f6))
- Document HTTP `503` error responses on `POST /v1/package-operations/execute-grant` in generated OpenAPI documents ([#136](https://github.com/Devolutions/now-libraries/issues/136)) ([4b672ee9c7](https://github.com/Devolutions/now-libraries/commit/4b672ee9c7c04aa913dc7a739bd941b49e1ee9f6))

## [[0.7.1](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.7.0...now-policy-server-template-v0.7.1)] - 2026-11-15

### <!-- 1 -->Features

- Add grant execution route and client ([#130](https://github.com/Devolutions/now-libraries/issues/130)) ([59c2ad76be](https://github.com/Devolutions/now-libraries/commit/59c2ad76be879abb4efd09caaa48387c2d6a0f62)) 

## [[0.7.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.6.0...now-policy-server-template-v0.7.0)] - 2026-09-19

### <!-- 1 -->Features

- [**breaking**] Remove replacement warning acknowledgement ([#111](https://github.com/Devolutions/now-libraries/issues/111)) ([b5201f0581](https://github.com/Devolutions/now-libraries/commit/b5201f0581512deacb21b74e4a91dbcd5a9d4e9e)) 

  - Remove `WarningsAcknowledged` from `PolicyReplacementRequest` in the
  Rust and .NET API models, OpenAPI schema, and all shared fixtures.
  - Remove the obsolete `WarningConfirmationRequired` error code while
  retaining validation receipts, validation findings, store-token
  concurrency, and explicit overwrite confirmation.
  - Bump `now-policy-api` and `now-policy-server-template` to 0.7.0 and
  require the template's new API version.



## [[0.6.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.5.0...now-policy-server-template-v0.6.0)] - 2026-09-17

### <!-- 1 -->Features

- [**breaking**] Update the re-exported policy API models to the `now-policy-api` 0.6 and `now-policy` 0.5 policy document contract ([#109](https://github.com/Devolutions/now-libraries/issues/109)) ([3ab49ad765](https://github.com/Devolutions/now-libraries/commit/3ab49ad76590c325293f50ac4129230ec2b2191a))
- Generate OpenAPI documents with OpenAPI 3.1 type unions for nullable values instead of the legacy `nullable` keyword ([#109](https://github.com/Devolutions/now-libraries/issues/109)) ([3ab49ad765](https://github.com/Devolutions/now-libraries/commit/3ab49ad76590c325293f50ac4129230ec2b2191a))



## [[0.5.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.4.0...now-policy-server-template-v0.5.0)] - 2026-09-15

### <!-- 1 -->Features

- [**breaking**] Update policy endpoint payloads and generated OpenAPI schemas to omit `$schema` and use `PolicyFormatVersion` instead of `PolicyVersion` ([#106](https://github.com/Devolutions/now-libraries/issues/106)) ([cc841bf6e5](https://github.com/Devolutions/now-libraries/commit/cc841bf6e59547ddefbb6287f7a0ef8466aedb10))
- [**breaking**] Update the re-exported `PolicyFindingCode` to replace `UnsupportedPolicyVersion` with `UnsupportedPolicyFormatVersion` and remove `UnsupportedSchema` ([#106](https://github.com/Devolutions/now-libraries/issues/106)) ([cc841bf6e5](https://github.com/Devolutions/now-libraries/commit/cc841bf6e59547ddefbb6287f7a0ef8466aedb10))

## [[0.4.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.3.0...now-policy-server-template-v0.4.0)] - 2026-09-03

### <!-- 1 -->Features

- [**breaking**] Add the required `PackageBrokerServer::active_policy` method ([#93](https://github.com/Devolutions/now-libraries/issues/93)) ([cd5a6e9f8e](https://github.com/Devolutions/now-libraries/commit/cd5a6e9f8eeb3c70cc9ef9003ffeb46716ceced6))
- Expose active policy inspection through `GET /v1/policy` ([#93](https://github.com/Devolutions/now-libraries/issues/93)) ([cd5a6e9f8e](https://github.com/Devolutions/now-libraries/commit/cd5a6e9f8eeb3c70cc9ef9003ffeb46716ceced6))
- Return `404 Not Found` when no active policy is configured ([#93](https://github.com/Devolutions/now-libraries/issues/93)) ([cd5a6e9f8e](https://github.com/Devolutions/now-libraries/commit/cd5a6e9f8eeb3c70cc9ef9003ffeb46716ceced6))
- [**breaking**] Add the required `PackageBrokerServer::policy_management` method and expose it through `GET /v1/policy/management` ([#99](https://github.com/Devolutions/now-libraries/issues/99)) ([cd7f3ba741](https://github.com/Devolutions/now-libraries/commit/cd7f3ba7416358f9cc137dcd1774511e9aab0e9b))
- [**breaking**] Add the required `PackageBrokerServer::validate_policy` method and expose it through `POST /v1/policy/validate` ([#99](https://github.com/Devolutions/now-libraries/issues/99)) ([cd7f3ba741](https://github.com/Devolutions/now-libraries/commit/cd7f3ba7416358f9cc137dcd1774511e9aab0e9b))
- [**breaking**] Add the required `PackageBrokerServer::replace_policy` method and expose it through `PUT /v1/policy` ([#99](https://github.com/Devolutions/now-libraries/issues/99)) ([cd7f3ba741](https://github.com/Devolutions/now-libraries/commit/cd7f3ba7416358f9cc137dcd1774511e9aab0e9b))
- Map policy management failures to structured HTTP status responses ([#99](https://github.com/Devolutions/now-libraries/issues/99)) ([cd7f3ba741](https://github.com/Devolutions/now-libraries/commit/cd7f3ba7416358f9cc137dcd1774511e9aab0e9b))
- Add the public 16 MiB `MAX_POLICY_MANAGEMENT_BODY_BYTES` limit for policy validation and replacement requests ([#99](https://github.com/Devolutions/now-libraries/issues/99)) ([cd7f3ba741](https://github.com/Devolutions/now-libraries/commit/cd7f3ba7416358f9cc137dcd1774511e9aab0e9b))

### <!-- 4 -->Bug Fixes

- [**breaking**] Remove the public `MockPackageBrokerServer` test double from the crate API ([#97](https://github.com/Devolutions/now-libraries/issues/97)) ([2f8f425def](https://github.com/Devolutions/now-libraries/commit/2f8f425def03720189a96a657571551918e1034d))

## [[0.3.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.2.0...now-policy-server-template-v0.3.0)] - 2026-08-05

### <!-- 1 -->Features

- Add package operation cancelation support ([#88](https://github.com/Devolutions/now-libraries/issues/88)) ([d8ba0f8515](https://github.com/Devolutions/now-libraries/commit/d8ba0f85153f2d1c54953a4c2f7dd4e6a37e5448)) 

- Add per-operation event channel protocol ([#89](https://github.com/Devolutions/now-libraries/issues/89)) ([d25e7eb631](https://github.com/Devolutions/now-libraries/commit/d25e7eb631b1f6c00ef1ee27c5b1d16a1381d298)) 

## [[0.2.0](https://github.com/Devolutions/now-libraries/compare/now-policy-server-template-v0.1.0...now-policy-server-template-v0.2.0)] - 2026-07-27

### <!-- 1 -->Features

- Advertise the new package managers (Apt, Bun, Cargo, Chocolatey, Dnf, Dotnet, Flatpak, Homebrew, Npm, Pacman, Pip, Scoop, Snap, Vcpkg) in the mock broker capabilities and sample documents ([#84](https://github.com/Devolutions/now-libraries/issues/84)) ([7157ff6d25](https://github.com/Devolutions/now-libraries/commit/7157ff6d252417afed41521b59f73f44b5433d66))

## [[0.1.0](https://github.com/Devolutions/now-libraries/releases)] - 2026-06-30

### <!-- 1 -->Features

- Initial release of the Devolutions NOW policy package broker server template and mock broker
