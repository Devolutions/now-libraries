NOW-BROWSER PDU encoding/decoding library
=========================================

This crate encodes and decodes messages of NOW-BROWSER, the protocol a remote browser uses to hand
its user interface to the RDP client on the "Devolutions::Now::Browser" dynamic channel
([specification](../../docs/NOW-BROWSER-spec.md)).

NOW-BROWSER shares NOW-PROTO's message header, variable-length encodings, status structure and
channel heartbeat and close messages, which this crate takes from `now-proto-pdu`.

The crate implements the channel class (capabilities and resynchronization), the prompt class
(permission prompts, JavaScript dialogs, HTTP sign-in and confirmations, and the answers of chooser
and identity account prompts), the tab class (states, commands, indicators, fullscreen, status
text, find results, history and address bar suggestions), and the download class. Other messages
decode as [`NowBrowserMessage::Unknown`], so a peer that sends them does not break the channel.

- `#[no_std]` compatible. Requires `alloc`.
- Messages own their data.
