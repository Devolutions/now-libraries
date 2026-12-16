NOW-proto
=========

Devolutions::Now::Agent RDP virtual channel protocol libraries and clients.

### Specification

Current protocol specification: [read](./docs/NOW-spec.md)

NOW-BROWSER, the browser interface extension on the "Devolutions::Now::Browser" channel, which reuses NOW-PROTO's core structures: [read](./docs/NOW-BROWSER-spec.md)

### Updating protocol

In order to update the protocol, the following steps should be followed:

1. Update the protocol specification in `./docs/NOW-spec.md`.
    - Bump the protocol version number.
1. Update the Rust implementation of the protocol in `./rust/now-proto-pdu`.
    - Bump current protocol version defined in `now_proto_pdu::channel::capset::NowProtoVersion::CURRENT`
1. Update the C# implementation of the protocol in `./dotnet/Devolutions.NowProto`
    - Bump current protocol version in `Devolutions.NowProto.NowProtoVersion.Current`

To update NOW-BROWSER, follow the same steps with its own files:

1. Update the specification in `./docs/NOW-BROWSER-spec.md`, its version number and its version history.
1. Update the Rust implementation in `./rust/now-browser-pdu`.
    - Bump `NOW_BROWSER_VERSION_MAJOR` / `NOW_BROWSER_VERSION_MINOR`
1. Update the C# implementation in `./dotnet/Devolutions.NowProto/src/Browser`.
    - Bump `Devolutions.NowProto.Browser.NowBrowser.VersionMajor` / `VersionMinor`
1. Keep the shared test vectors in `./rust/now-proto-testsuite/tests/proto/browser.rs` and
   `./dotnet/Devolutions.NowProto.Tests/src/MsgBrowser.cs` identical, so both implementations encode
   the same bytes.
