# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).


## [[0.1.0](https://github.com/Devolutions/now-libraries/releases/tag/now-browser-pdu-v0.1.0)] - 2026-12-18

### <!-- 1 -->Features

- Add NOW-BROWSER, the browser interface extension ([#149](https://github.com/Devolutions/now-libraries/issues/149)) ([6e6d764074](https://github.com/Devolutions/now-libraries/commit/6e6d764074b87085846441da31d16beda910835e)) 

  NOW-BROWSER is a virtual channel extension, on the
  "Devolutions::Now::Browser" dynamic channel, for remoting a web browser
  over RDP. Its goal is to let the client draw browser UI that RDP cannot
  carry. Examples are permission prompts, JavaScript dialogs, HTTP
  authentication and confirmations, which a server would otherwise have to
  draw into the remote desktop.
  
  It reuses NOW-PROTO's core structures (header, variable-length numbers,
  strings, buffers, GUIDs and status) as well as its heartbeat and close
  messages. It adds its own message classes, and the two sides negotiate
  which of them the client handles.
  
  - `protocols/docs/NOW-BROWSER-spec.md` specifies the channel, capability
  negotiation and the message classes.
  - `now-browser-pdu` is the Rust implementation of the channel class
  (capabilities and resynchronization) and the prompt class (requests,
  responses and cancellations). Messages of classes it does not model
  decode as unknown and keep their bytes.
  - `now-proto-pdu` makes its core encodings public so that both protocols
  share one implementation of them. The wire format does not change.
  - `now-proto-testsuite` adds round-trip and negotiation tests for the
  new messages.
  - `Devolutions.NowProto` implements the same messages in the
  `Devolutions.NowProto.Browser` namespace. Its tests check the same byte
  vectors as the Rust tests, so the two implementations agree on the wire.
  The messages live in that library rather than a separate one because its
  message interfaces and core encodings are internal to it.
  
  Notes for reviewers:
  
  - The specification states that text carries its null terminator, which
  is how NOW-PROTO encodes strings.
  - The IronRDP browser server and agent use this crate pinned to 9ce8dc5
  on this branch, with end-to-end tests for both client-drawn and
  server-drawn prompts. A client of another major version gets a channel
  close instead of a capset.
  
  🤖 Generated with [Claude Code](https://claude.com/claude-code)
  
  ---------


