
<!--
TOC is generated in [Obsidian](obsidian.md) via
[TOC plugin](https://github.com/hipstersmoothie/obsidian-plugin-toc)
-->
# NOW-BROWSER 1.1
- [Overview](#overview)
	- [Purpose](#purpose)
	- [Roles](#roles)
	- [Relationship to NOW-PROTO and RDP](#relationship-to-now-proto-and-rdp)
	- [Design Rules](#design-rules)
- [Transport](#transport)
- [Message Syntax](#message-syntax)
	- [Common Structures](#common-structures)
		- [Reused NOW-PROTO Structures](#reused-now-proto-structures)
		- [NOW_BROWSER_ID](#now_browser_id)
		- [NOW_BROWSER_LIST](#now_browser_list)
		- [NOW_BROWSER_RECORD_LIST](#now_browser_record_list)
		- [NOW_BROWSER_CONTEXT](#now_browser_context)
		- [NOW_BROWSER_ORIGIN](#now_browser_origin)
		- [NOW_BROWSER_RECT](#now_browser_rect)
		- [NOW_BROWSER_F64](#now_browser_f64)
		- [NOW_BROWSER_TIMESTAMP](#now_browser_timestamp)
		- [NOW_BROWSER_IMAGE_REF](#now_browser_image_ref)
		- [NOW_BROWSER_DECISION](#now_browser_decision)
		- [Text Offsets](#text-offsets)
		- [Message Classes](#message-classes)
	- [Channel Messages](#channel-messages)
		- [NOW_BROWSER_CAPSET_MSG](#now_browser_capset_msg)
		- [Capability Dependencies](#capability-dependencies)
		- [NOW_BROWSER_RESYNC_MSG](#now_browser_resync_msg)
		- [NOW_BROWSER_CANCEL_MSG](#now_browser_cancel_msg)
	- [Tab Messages](#tab-messages)
	- [Prompt Messages](#prompt-messages)
	- [Popup Messages](#popup-messages)
	- [Picker Messages](#picker-messages)
	- [Transfer Messages](#transfer-messages)
	- [Download Messages](#download-messages)
	- [Notification Messages](#notification-messages)
	- [Handoff Messages](#handoff-messages)
	- [Media Messages](#media-messages)
	- [Environment Messages](#environment-messages)
	- [Text Input Messages](#text-input-messages)
	- [Credential Messages](#credential-messages)
- [Behavior](#behavior)
	- [Capability Negotiation and Fallback](#capability-negotiation-and-fallback)
	- [Request Life Cycle](#request-life-cycle)
	- [Coordinates and Overlays](#coordinates-and-overlays)
	- [Channel Loss and Resynchronization](#channel-loss-and-resynchronization)
- [Security Considerations](#security-considerations)
- [Implementation Notes](#implementation-notes)
- [Version History](#version-history)

# Overview

## Purpose

A browser that runs on an RDP server renders web pages into the remote desktop. RDP and its
extensions already carry the desktop image, input, audio, devices, drives, printers, the clipboard,
location and WebAuthn. What they cannot carry is the browser's own user interface: the permission
prompt that asks to share a location, the menu of a `<select>` element, a context menu, a
notification, a JavaScript `alert()`, an HTTP sign-in dialog, a device chooser, a date picker, a
file dialog, the address bar and the tab strip.

A browser drawing that interface into the desktop works, but the interface then looks and behaves
like the server's, not the client's, and some of it cannot work at all: a windowless browser cannot
show its tab-modal dialogs, so a page waits forever for an answer nobody can give.

NOW-BROWSER lets the browser hand each such piece of interface to the RDP client, which renders it
with native controls, collects the user's answer and sends it back. The browser keeps every
decision's enforcement and every piece of web content; the client only presents and asks.

## Roles

- The **server** is the remote browser: the program on the RDP server that renders pages, owns the
  browser profile, and enforces permissions and policy.
- The **client** is the RDP client, or a component it hosts, that renders the interface and talks
  to the user.

Each message states its direction: S→C (server to client), C→S (client to server) or both.

## Relationship to NOW-PROTO and RDP

NOW-BROWSER is a sibling of NOW-PROTO, the remote execution protocol carried on the
"Devolutions::Now::Agent" channel. It reuses NOW-PROTO's message framing, its variable-length
integer, string, buffer and GUID encodings, its status structure, and its channel heartbeat and
close messages without change (see [Reused NOW-PROTO Structures](#reused-now-proto-structures)). Its
request life cycle follows the one NOW-PROTO uses for execution sessions: an identifier chosen by
the requester, a single terminal answer carrying a `NOW_STATUS`, and cancellation by either side.

NOW-BROWSER covers only what RDP cannot. Where an RDP channel exists for a function, the function
stays on that channel and NOW-BROWSER carries at most the interface around it:

| Function | Carried by | NOW-BROWSER part |
|----------|------------|------------------|
| Desktop image, cursor, resize | MS-RDPBCGR, MS-RDPEGFX, MS-RDPEDISP | Overlay geometry for client-rendered popups. |
| Keyboard, mouse, touch, pen | MS-RDPBCGR, MS-RDPEI | Composition text and text field context ([Text Input](#text-input-messages)). |
| Clipboard | MS-RDPECLIP | None. |
| Camera, microphone, audio | MS-RDPECAM, MS-RDPEAI, MS-RDPEA | The permission prompt and the in-use indicator. |
| Location | MS-RDPEL | The permission prompt and the in-use indicator. |
| WebAuthn | MS-RDPEWA | None. |
| Client drives, printers | MS-RDPEFS, MS-RDPEPC, MS-RDPEXPS | Native file dialogs whose result names a path on a redirected drive. |
| USB devices | MS-RDPEUSB | The device chooser. |

## Design Rules

1. **The server decides, the client asks.** The server remains the only place that grants,
   persists and enforces permissions, policy and web-visible state. A client answer is user input,
   as a key press is, and the server validates it like one.
2. **Nothing waits on a client that cannot answer.** The server routes an interface to the client
   only if the client advertised it ([Capability Negotiation and Fallback](#capability-negotiation-and-fallback)),
   and resolves every outstanding request when the channel closes.
3. **Every request is bound to the document that made it.** Requests carry the tab and document
   they belong to, the server cancels them when that document goes away, and a late answer is
   discarded rather than applied to another page.
4. **Origins are shown as the server computed them.** The server sends both the canonical origin
   and the form to display after its spoofing checks; the client shows the latter and never derives
   one from page-controlled text.
5. **Unknown is not fatal.** A client that meets a permission kind, chooser kind or property it
   does not know renders the server's fallback text or skips the entry; it does not close the
   channel.
6. **Messages grow only at their end.** A minor version may append fields to a message, to a
   payload, or to any structured record carried inside a
   [NOW_BROWSER_RECORD_LIST](#now_browser_record_list), which is why every payload and every record
   element is length-prefixed. A receiver ignores the bytes that follow the fields it knows, at the
   end of a message, a payload, and a record element.

# Transport

The NOW-BROWSER protocol uses an RDP dynamic virtual channel named "Devolutions::Now::Browser"
([MS-RDPEDYC]). The server opens the channel; the client sends the first message,
[NOW_BROWSER_CAPSET_MSG](#now_browser_capset_msg).

A single message MUST NOT exceed the `maxMessageSize` both sides negotiated, which defaults to
1 MiB. The dynamic channel layer fragments messages; NOW-BROWSER adds no fragmentation of its own.
Bulk data travels in [Transfer Messages](#transfer-messages) in chunks no larger than 64 KiB, so
that interface messages are never stuck behind a large transfer.

# Message Syntax

Unless otherwise specified, all fields use the little-endian format. Every message starts with a
NOW_HEADER. To keep this document short, message descriptions omit `msgSize`, `msgClass` and
`msgType`, which always have the meaning NOW_HEADER gives them, and describe `msgFlags` only when
the message defines flags; otherwise `msgFlags` MUST be 0 and is ignored.

A message is malformed when it cannot be decoded or breaks a rule this specification gives for its
fields. A malformed request whose identifier the receiver can read is answered with
NOW_CODE_INVALID_REQUEST, and a malformed answer whose identifier it can read ends its request as an
answer with an error status would. Any other malformed message closes the channel with
NOW_CHANNEL_CLOSE_MSG carrying NOW_CODE_INVALID_REQUEST.

## Common Structures

### Reused NOW-PROTO Structures

The following NOW-PROTO structures are used unchanged, with the definitions of the NOW-PROTO
specification ([NOW-spec.md](./NOW-spec.md)):

| Structure | Use in NOW-BROWSER |
|-----------|--------------------|
| NOW_HEADER | Header of every message. |
| NOW_VARU32 | Counts, lengths and small enumerations. |
| NOW_VARSTR | All text: UTF-8, followed by its 0x00 terminator exactly as NOW-PROTO encodes it. The text MUST NOT contain U+0000, so that no receiver passing it to a C string API sees it truncated; a message breaking either rule is malformed. |
| NOW_GUID | Identifiers that outlive a channel, such as notification identifiers. |
| NOW_VARBUF | Binary data: images, file data, certificates, signatures. |
| NOW_STATUS | The outcome of every request. |
| NOW_CHANNEL_HEARTBEAT_MSG | Channel liveness, class 0x10, type 0x02. |
| NOW_CHANNEL_CLOSE_MSG | Graceful channel close, class 0x10, type 0x03. |

NOW_CHANNEL_CAPSET_MSG (class 0x10, type 0x01) MUST NOT be sent on this channel; NOW-BROWSER
negotiates with [NOW_BROWSER_CAPSET_MSG](#now_browser_capset_msg) instead, and a receiver treats a
NOW_CHANNEL_CAPSET_MSG as malformed. The heartbeat interval negotiated there governs
NOW_CHANNEL_HEARTBEAT_MSG exactly as it does in NOW-PROTO.

NOW_STATUS codes keep their NOW-PROTO meaning. NOW-BROWSER uses them as follows:

| Code | Use |
|------|-----|
| NOW_CODE_ABORTED | The request was cancelled by its requester, or overtaken by navigation. |
| NOW_CODE_INVALID_REQUEST | The message is malformed, or names an identifier that is not outstanding. |
| NOW_CODE_NOT_FOUND | A referenced tab, document, stream, image or credential no longer exists. |
| NOW_CODE_ACCESS_DENIED | Local policy on the answering side refused the request without asking the user. |
| NOW_CODE_NOT_IMPLEMENTED | The request needs a capability that was not negotiated. |
| NOW_CODE_INTERNAL | The answering side failed. |

A user's choice is never an error: declining a prompt is a successful request whose
[NOW_BROWSER_DECISION](#now_browser_decision) is `DENY`.

### NOW_BROWSER_ID

A 32-bit unsigned identifier for a tab, document, request, popup, stream, image, download or key.
The value 0 means "none". Identifiers are allocated by the side that creates the object: identifiers
allocated by the client have the most significant bit set (0x80000000), identifiers allocated by the
server have it clear, so the two sides never collide. Neither 0 nor 0x80000000 is ever allocated. An
identifier MUST NOT be reused for another object of the same kind while the channel is open, so that
a late message never reaches the wrong object; a message that updates an object, such as
[NOW_BROWSER_IMAGE_PUT_MSG](#now_browser_image_put_msg) replacing an image, names the same object
again rather than reusing its identifier. A side that has allocated every identifier of a kind
closes the channel and negotiates a new one. A request whose identifier is 0, or was allocated by
the wrong side, is malformed.

### NOW_BROWSER_LIST

A list of primitive or self-framing elements of one type (such as integers, floating-point numbers,
`NOW_VARSTR`, `NOW_VARBUF`, or `NOW_BROWSER_ENV_PROPERTY`).

```mermaid
packet-beta
  0-31: "count (variable)"
  32-63: "elements (variable)"
```

**count (variable)**: A NOW_VARU32 containing the number of elements.

**elements (variable)**: `count` elements, encoded one after the other.

### NOW_BROWSER_RECORD_LIST

A list of structured record elements of one type, each individually length-prefixed so that future
minor versions may append fields to the record without breaking older peers.

```mermaid
packet-beta
  0-31: "count (variable)"
  32-63: "records (variable)"
```

**count (variable)**: A NOW_VARU32 containing the number of records.

**records (variable)**: `count` records, each framed as a `NOW_VARBUF` (a `NOW_VARU32` byte length
followed by that many bytes of the encoded record). When decoding each record, a receiver creates a
bounded cursor over its `NOW_VARBUF` slice and silently ignores any trailing bytes beyond the fields
it knows.

### NOW_BROWSER_CONTEXT

The tab and document a message belongs to.

```mermaid
packet-beta
  0-31: "tabId"
  32-63: "documentId"
```

**tabId (4 bytes)**: A NOW_BROWSER_ID naming the tab.

**documentId (4 bytes)**: A NOW_BROWSER_ID naming the document loaded in the tab when the message
was sent. The server allocates a new document identifier for every cross-document navigation, so a
request that names an earlier document is stale.

### NOW_BROWSER_ORIGIN

A web origin, as the server computed it.

```mermaid
packet-beta
  0-31: "serialized (variable)"
  32-63: "display (variable)"
```

**serialized (variable)**: A NOW_VARSTR containing the origin's ASCII serialization
(`scheme://host[:port]`, with internationalized host names in Punycode), the four characters `null`
for an opaque origin, or the empty string where a field allows no origin. Clients use it as a key,
never for display.

Every opaque origin, such as a sandboxed frame or a `data:` URL, serializes to the same `null`, so
it identifies no site. Clients MUST NOT store anything for an opaque or empty origin, nor match
anything stored against one: no remembered answer, "always allow" choice, saved credential or
suggestion. A choice made for such an origin applies to the one request it answers.

**display (variable)**: A NOW_VARSTR containing the text to show the user for this origin, after
the server's internationalized domain name spoofing checks, such as `example.com` or
`xn--80ak6aa92e.com`. Clients MUST show this text, and MUST NOT shorten it other than by eliding the
start of a long subdomain list.

### NOW_BROWSER_RECT

A rectangle in remote desktop coordinates (see [Coordinates and Overlays](#coordinates-and-overlays)).

```mermaid
packet-beta
  0-31: "x"
  32-63: "y"
  64-95: "width"
  96-127: "height"
```

**x (4 bytes)**, **y (4 bytes)**: Signed 32-bit integers containing the top-left corner, in pixels.

**width (4 bytes)**, **height (4 bytes)**: Unsigned 32-bit integers containing the size, in pixels.

### NOW_BROWSER_F64

An IEEE 754 binary64 floating-point number, 8 bytes, little-endian. NaN and infinities MUST NOT be
sent.

### NOW_BROWSER_TIMESTAMP

An unsigned 64-bit integer containing UTC time in milliseconds since the Unix epoch.

### NOW_BROWSER_IMAGE_REF

A 32-bit unsigned integer naming an image previously sent with
[NOW_BROWSER_IMAGE_PUT_MSG](#now_browser_image_put_msg); 0 means "no image".

### NOW_BROWSER_DECISION

A 1-byte answer to a question the user was asked.

| Value | Meaning |
|-------|---------|
| NOW_BROWSER_DECISION_DISMISS<br>0x00 | The user closed the question without answering, or it timed out on the client. Browsers treat a dismissal differently from a refusal, for example for prompt embargo. |
| NOW_BROWSER_DECISION_ALLOW<br>0x01 | The user accepted. |
| NOW_BROWSER_DECISION_DENY<br>0x02 | The user refused. |

### Text Offsets

Offsets into text, such as caret positions, selections and composition spans, count UTF-16 code
units of the text, as platform text and input method interfaces do, although the text itself
travels as UTF-8. A receiver clamps an offset past the end of its text to the end, moves an offset
that falls between the two halves of a surrogate pair to the start of the pair, and reads a range
whose start follows its end as the range between the two.

### Message Classes

| Value | Class | Purpose |
|-------|-------|---------|
| NOW_CHANNEL_MSG_CLASS_ID<br>0x10 | Reused NOW-PROTO channel class | Heartbeat and close only. |
| NOW_BROWSER_CHANNEL_MSG_CLASS_ID<br>0x20 | Channel | Capabilities and resynchronization. |
| NOW_BROWSER_TAB_MSG_CLASS_ID<br>0x21 | Tab | Tab state, navigation commands, indicators, find, address bar. |
| NOW_BROWSER_PROMPT_MSG_CLASS_ID<br>0x22 | Prompt | Permission prompts, JavaScript dialogs, sign-in, confirmations, choosers, site permissions. |
| NOW_BROWSER_POPUP_MSG_CLASS_ID<br>0x23 | Popup | Anchored menus: context menus, `<select>`, autofill, datalist; tooltips. |
| NOW_BROWSER_PICKER_MSG_CLASS_ID<br>0x24 | Picker | Value pickers: color, date and time, files and folders, eyedropper, contacts. |
| NOW_BROWSER_TRANSFER_MSG_CLASS_ID<br>0x25 | Transfer | Byte streams and the image cache. |
| NOW_BROWSER_DOWNLOAD_MSG_CLASS_ID<br>0x26 | Download | Download progress and actions. |
| NOW_BROWSER_NOTIFICATION_MSG_CLASS_ID<br>0x27 | Notification | Web notifications. |
| NOW_BROWSER_HANDOFF_MSG_CLASS_ID<br>0x28 | Handoff | External protocols, sharing, opening links on the other side. |
| NOW_BROWSER_MEDIA_MSG_CLASS_ID<br>0x29 | Media | Media session metadata and controls. |
| NOW_BROWSER_ENV_MSG_CLASS_ID<br>0x2A | Environment | Client appearance, languages, power, network, idle state, screens, sensors. |
| NOW_BROWSER_TEXT_MSG_CLASS_ID<br>0x2B | Text input | Focused field context, IME composition, virtual keyboard. |
| NOW_BROWSER_CRED_MSG_CLASS_ID<br>0x2C | Credential | Password and form autofill, saving credentials, client certificates. |

Class values do not overlap NOW-PROTO's, so one decoder can serve both protocols.

## Channel Messages

### NOW_BROWSER_CAPSET_MSG

Direction: both. Class NOW_BROWSER_CHANNEL_MSG_CLASS_ID (0x20), type NOW_BROWSER_CAPSET_MSG_ID
(0x01).

The client sends this message first, listing what it can render. The server replies with the same
message, keeping only the capabilities both sides support, as NOW_CHANNEL_CAPSET_MSG does in
NOW-PROTO. Neither side sends any other message before the server's reply, except
NOW_CHANNEL_CLOSE_MSG. If the major versions differ, the server replies with NOW_CHANNEL_CLOSE_MSG
carrying NOW_CODE_PROTOCOL_VERSION instead. A side that receives a capset with a `maxMessageSize`
below the minimum, or a class listed twice, closes the channel with NOW_CHANNEL_CLOSE_MSG carrying
NOW_CODE_INVALID_REQUEST.

The server's reply carries:

- the client's major version and the smaller of the two minor versions;
- the heartbeat hint as NOW-PROTO negotiates it: the smaller of the two hints set, or the one hint
  set, or none;
- the smaller `maxMessageSize` and the smaller `maxImageCacheSize`;
- for each class, the flags both sides set, after clearing flags whose prerequisites are missing
  (see [Capability Dependencies](#capability-dependencies));
- empty `languages`, and the server's own `clientName`.

The client checks the reply against what it sent: the same major version; a minor version,
`maxMessageSize` and `maxImageCacheSize` no larger than its own, and a heartbeat hint no larger than
its own if it set one; no flag it did not set and no flag whose prerequisites are missing; and empty
`languages`. A reply that fails the check is malformed, and the client closes the channel with
NOW_CHANNEL_CLOSE_MSG carrying NOW_CODE_INVALID_REQUEST.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-79: "versionMajor"
  80-95: "versionMinor"
  96-127: "heartbeatInterval"
  128-159: "maxMessageSize"
  160-191: "maxImageCacheSize"
  192-223: "capabilities (variable)"
  224-255: "languages (variable)"
  256-287: "clientName (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_CAPSET_SET_HEARTBEAT<br>0x0001 | `heartbeatInterval` holds a value, with NOW_CHANNEL_SET_HEARTBEAT's meaning. |

**versionMajor (2 bytes)**, **versionMinor (2 bytes)**: The protocol version, 1.1 for this
specification. A minor version adds messages, flags or capabilities that an older peer never
receives, because they are negotiated.

**heartbeatInterval (4 bytes)**: The heartbeat interval hint in seconds, as in
NOW_CHANNEL_CAPSET_MSG. Ignored unless NOW_BROWSER_CAPSET_SET_HEARTBEAT is set. A side that sets no
hint states no preference, so the other side's hint applies; when neither sets one, the server sends
heartbeats every 60 seconds, NOW-PROTO's default. A hint of 0 asks for no heartbeats, and as the
smallest hint it wins the negotiation.

**maxMessageSize (4 bytes)**: The largest message, header included, the sender accepts. At least
131 072, so a 64 KiB transfer chunk always fits; a smaller value is invalid. The negotiated value is
the smaller of the two.

**maxImageCacheSize (4 bytes)**: The total size in bytes of image data the client keeps (see
[NOW_BROWSER_IMAGE_PUT_MSG](#now_browser_image_put_msg)). The server echoes the client's value or
less, and keeps the images it sends within it.

**capabilities (variable)**: A NOW_BROWSER_RECORD_LIST of NOW_BROWSER_CAPABILITY structures, at most
one per class. A class missing from the list has no capabilities.

**languages (variable)**: A NOW_VARSTR containing the client user's interface languages as a
comma-separated list of BCP 47 tags, most preferred first, such as `fr-CA,fr,en`. The server uses
the first language it supports for every fallback text it sends. Empty in the server's reply.

**clientName (variable)**: A NOW_VARSTR naming the sending implementation and its version, for
diagnostics only.

#### NOW_BROWSER_CAPABILITY

```mermaid
packet-beta
  0-7: "msgClass"
  8-39: "flags"
```

**msgClass (1 byte)**: A message class value from [Message Classes](#message-classes).

**flags (4 bytes)**: The capability flags of that class, defined below. Unknown flags MUST be
cleared in the server's reply.

| Class | Flag | Meaning |
|-------|------|---------|
| Tab | NOW_BROWSER_CAP_TAB_CLIENT_CHROME<br>0x00000001 | The client draws the tab strip, toolbar and address bar; the server draws only the page, and the remote desktop is the page viewport. |
| Tab | NOW_BROWSER_CAP_TAB_INDICATORS<br>0x00000002 | The client shows in-use indicators (camera, microphone, screen sharing, location, devices). |
| Tab | NOW_BROWSER_CAP_TAB_FULLSCREEN<br>0x00000004 | The client follows page fullscreen requests and shows the exit hint. |
| Tab | NOW_BROWSER_CAP_TAB_STATUS_TEXT<br>0x00000008 | The client shows the status text (link targets on hover). |
| Tab | NOW_BROWSER_CAP_TAB_FIND<br>0x00000010 | The client provides find in page. |
| Tab | NOW_BROWSER_CAP_TAB_OMNIBOX<br>0x00000020 | The client asks the server for address bar suggestions. |
| Tab | NOW_BROWSER_CAP_TAB_HISTORY<br>0x00000040 | The client shows a tab's back and forward history. |
| Tab | NOW_BROWSER_CAP_TAB_STATE<br>0x00000080 | The client follows tab states (identifiers, titles, origins, the active tab) without drawing any tab interface, for example to place tab-modal prompts. |
| Prompt | NOW_BROWSER_CAP_PROMPT_PERMISSION<br>0x00000001 | Permission prompts. |
| Prompt | NOW_BROWSER_CAP_PROMPT_JS_DIALOG<br>0x00000002 | `alert()`, `confirm()`, `prompt()` and leave-page confirmations. |
| Prompt | NOW_BROWSER_CAP_PROMPT_HTTP_AUTH<br>0x00000004 | HTTP and proxy sign-in. |
| Prompt | NOW_BROWSER_CAP_PROMPT_CONFIRM<br>0x00000008 | Browser confirmations: folder uploads, dangerous saves, blocked locations, form resubmission. |
| Prompt | NOW_BROWSER_CAP_PROMPT_CHOOSER_USB<br>0x00000010 | WebUSB device chooser. |
| Prompt | NOW_BROWSER_CAP_PROMPT_CHOOSER_HID<br>0x00000020 | WebHID device chooser. |
| Prompt | NOW_BROWSER_CAP_PROMPT_CHOOSER_SERIAL<br>0x00000040 | Web Serial port chooser. |
| Prompt | NOW_BROWSER_CAP_PROMPT_CHOOSER_BLUETOOTH<br>0x00000080 | Web Bluetooth device chooser. |
| Prompt | NOW_BROWSER_CAP_PROMPT_CHOOSER_CAPTURE<br>0x00000100 | Screen, window and tab chooser for `getDisplayMedia()`. |
| Prompt | NOW_BROWSER_CAP_PROMPT_IDENTITY<br>0x00000200 | Federated sign-in account chooser (FedCM). |
| Prompt | NOW_BROWSER_CAP_PROMPT_APP_INSTALL<br>0x00000400 | Web app installation. |
| Prompt | NOW_BROWSER_CAP_PROMPT_SITE_PERMISSIONS<br>0x00000800 | The client shows and edits stored site permissions. |
| Popup | NOW_BROWSER_CAP_POPUP_CONTEXT_MENU<br>0x00000001 | Context menus. |
| Popup | NOW_BROWSER_CAP_POPUP_SELECT<br>0x00000002 | `<select>` menus. |
| Popup | NOW_BROWSER_CAP_POPUP_AUTOFILL<br>0x00000004 | Autofill and password suggestion menus. |
| Popup | NOW_BROWSER_CAP_POPUP_DATALIST<br>0x00000008 | `<datalist>` and form history suggestions. |
| Popup | NOW_BROWSER_CAP_POPUP_TOOLTIP<br>0x00000010 | Tooltips (`title` attributes). |
| Picker | NOW_BROWSER_CAP_PICKER_COLOR<br>0x00000001 | `<input type=color>`. |
| Picker | NOW_BROWSER_CAP_PICKER_DATE_TIME<br>0x00000002 | `<input>` of type date, time, datetime-local, month and week. |
| Picker | NOW_BROWSER_CAP_PICKER_FILE_OPEN<br>0x00000004 | File choosers and `showOpenFilePicker()`. |
| Picker | NOW_BROWSER_CAP_PICKER_FOLDER<br>0x00000008 | Folder uploads and `showDirectoryPicker()`. |
| Picker | NOW_BROWSER_CAP_PICKER_FILE_SAVE<br>0x00000010 | `showSaveFilePicker()` and "Save as". |
| Picker | NOW_BROWSER_CAP_PICKER_EYEDROPPER<br>0x00000020 | The EyeDropper API. |
| Picker | NOW_BROWSER_CAP_PICKER_CONTACTS<br>0x00000040 | The Contact Picker API. |
| Picker | NOW_BROWSER_CAP_PICKER_DELIVER_STREAM<br>0x00001000 | Picked files can be read and written through [Transfer Messages](#transfer-messages). |
| Picker | NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE<br>0x00002000 | Picked files can be named as paths on a drive redirected with MS-RDPEFS. |
| Picker | NOW_BROWSER_CAP_PICKER_WRITE<br>0x00004000 | Picked files and folders can be granted for writing. |
| Transfer | NOW_BROWSER_CAP_TRANSFER_READ<br>0x00000001 | Positioned reads ([NOW_BROWSER_TRANSFER_READ_REQ_MSG](#now_browser_transfer_read_req_msg)). |
| Transfer | NOW_BROWSER_CAP_TRANSFER_WRITE<br>0x00000002 | Positioned writes ([NOW_BROWSER_TRANSFER_WRITE_REQ_MSG](#now_browser_transfer_write_req_msg)). |
| Transfer | NOW_BROWSER_CAP_TRANSFER_PUSH<br>0x00000004 | Sequential pushes with credit flow control. |
| Transfer | NOW_BROWSER_CAP_TRANSFER_IMAGES<br>0x00000008 | The image cache. Without it, every image reference is 0. |
| Download | NOW_BROWSER_CAP_DOWNLOAD_STATE<br>0x00000001 | The client shows download progress and offers download actions. |
| Download | NOW_BROWSER_CAP_DOWNLOAD_DELIVER<br>0x00000002 | Finished downloads are pushed to the client, which stores them where its user chooses. |
| Download | NOW_BROWSER_CAP_DOWNLOAD_DANGER<br>0x00000004 | The client asks its user to keep or discard dangerous downloads. |
| Notification | NOW_BROWSER_CAP_NOTIFICATION_SHOW<br>0x00000001 | Web notifications. |
| Notification | NOW_BROWSER_CAP_NOTIFICATION_ACTIONS<br>0x00000002 | Notification action buttons. |
| Notification | NOW_BROWSER_CAP_NOTIFICATION_REPLY<br>0x00000004 | Notification text replies. |
| Handoff | NOW_BROWSER_CAP_HANDOFF_EXTERNAL<br>0x00000001 | External protocols (`mailto:`, `tel:`, application schemes) are launched on the client. |
| Handoff | NOW_BROWSER_CAP_HANDOFF_CLIENT_BROWSER<br>0x00000002 | Links can be opened in the client's own browser. |
| Handoff | NOW_BROWSER_CAP_HANDOFF_SHARE<br>0x00000004 | The Web Share API uses the client's share sheet. |
| Handoff | NOW_BROWSER_CAP_HANDOFF_SHARE_FILES<br>0x00000008 | Shares can include files. |
| Handoff | NOW_BROWSER_CAP_HANDOFF_OPEN_URL<br>0x00000010 | The client can open links in the remote browser. |
| Media | NOW_BROWSER_CAP_MEDIA_SESSION<br>0x00000001 | Media session metadata and system media controls. |
| Environment | NOW_BROWSER_CAP_ENV_APPEARANCE<br>0x00000001 | Color scheme, contrast, motion, transparency, accent color, text scale. |
| Environment | NOW_BROWSER_CAP_ENV_LANGUAGES<br>0x00000002 | Content languages. |
| Environment | NOW_BROWSER_CAP_ENV_POWER<br>0x00000004 | Battery state. |
| Environment | NOW_BROWSER_CAP_ENV_NETWORK<br>0x00000008 | Network state. |
| Environment | NOW_BROWSER_CAP_ENV_IDLE<br>0x00000010 | User idle and screen lock state. |
| Environment | NOW_BROWSER_CAP_ENV_SCREENS<br>0x00000020 | Client screen layout. |
| Environment | NOW_BROWSER_CAP_ENV_SENSORS<br>0x00000040 | Motion, orientation and ambient light sensors. |
| Text input | NOW_BROWSER_CAP_TEXT_COMPOSITION<br>0x00000001 | IME composition on the client. |
| Text input | NOW_BROWSER_CAP_TEXT_SURROUNDING<br>0x00000002 | The client may receive the text around the caret. |
| Text input | NOW_BROWSER_CAP_TEXT_VIRTUAL_KEYBOARD<br>0x00000004 | The client shows its on-screen keyboard for focused fields. |
| Credential | NOW_BROWSER_CAP_CRED_PASSWORDS<br>0x00000001 | The client fills sign-in forms from its credential store. |
| Credential | NOW_BROWSER_CAP_CRED_ADDRESSES<br>0x00000002 | The client fills address forms. |
| Credential | NOW_BROWSER_CAP_CRED_PAYMENT<br>0x00000004 | The client fills payment card forms. |
| Credential | NOW_BROWSER_CAP_CRED_OTP<br>0x00000008 | The client fills one-time codes. |
| Credential | NOW_BROWSER_CAP_CRED_SAVE<br>0x00000010 | The client offers to save submitted credentials. |
| Credential | NOW_BROWSER_CAP_CRED_CLIENT_CERT<br>0x00000020 | TLS client certificates come from the client, which signs with keys that never leave it. |

### Capability Dependencies

Some capabilities only work with others. The server clears a flag in its reply when its
requirement is not negotiated, repeating until every remaining flag's requirement is, so a
negotiated capability never relies on one that is not:

| Capability | Requires |
|------------|----------|
| NOW_BROWSER_CAP_DOWNLOAD_DELIVER | NOW_BROWSER_CAP_TRANSFER_PUSH: deliveries are pushed streams. |
| NOW_BROWSER_CAP_PICKER_DELIVER_STREAM | NOW_BROWSER_CAP_TRANSFER_READ: the server reads picked files. |
| NOW_BROWSER_CAP_PICKER_FILE_OPEN, NOW_BROWSER_CAP_PICKER_FOLDER | NOW_BROWSER_CAP_PICKER_DELIVER_STREAM or NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE: an answer needs a way to deliver files. |
| NOW_BROWSER_CAP_PICKER_FILE_SAVE, NOW_BROWSER_CAP_PICKER_WRITE | NOW_BROWSER_CAP_PICKER_DELIVER_STREAM and NOW_BROWSER_CAP_TRANSFER_WRITE, or NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE: the server writes through a stream or a redirected drive. |
| NOW_BROWSER_CAP_HANDOFF_SHARE_FILES | NOW_BROWSER_CAP_HANDOFF_SHARE and NOW_BROWSER_CAP_TRANSFER_READ: shared files are streams the client reads. |
| NOW_BROWSER_CAP_NOTIFICATION_ACTIONS | NOW_BROWSER_CAP_NOTIFICATION_SHOW |
| NOW_BROWSER_CAP_NOTIFICATION_REPLY | NOW_BROWSER_CAP_NOTIFICATION_SHOW |

Picked files and save targets are granted for writing through streams only when
NOW_BROWSER_CAP_TRANSFER_WRITE is negotiated; otherwise only through a redirected drive.

### NOW_BROWSER_RESYNC_MSG

Direction: both. Class 0x20, type NOW_BROWSER_RESYNC_MSG_ID (0x02).

From the client, asks the server to resend the state the client renders (see
[Channel Loss and Resynchronization](#channel-loss-and-resynchronization)), for example after the
client recreated its interface. From the server, marks where that state starts: the server sends it
once for each request, before the state it resends. The message has no body.

### NOW_BROWSER_CANCEL_MSG

Direction: both. Class 0x20, type NOW_BROWSER_CANCEL_MSG_ID (0x03).

Cancels an outstanding request that has no dedicated cancel or hide message of its own, following
the [Request Life Cycle](#request-life-cycle). Dedicated cancel/hide messages apply only to the
three specific message pairs:

- `(0x22, 0x01)` [NOW_BROWSER_PROMPT_REQ_MSG](#now_browser_prompt_req_msg) — withdrawn with
  [NOW_BROWSER_PROMPT_CANCEL_MSG](#now_browser_prompt_cancel_msg).
- `(0x23, 0x01)` [NOW_BROWSER_POPUP_SHOW_MSG](#now_browser_popup_show_msg) — hidden with
  [NOW_BROWSER_POPUP_HIDE_MSG](#now_browser_popup_hide_msg).
- `(0x24, 0x01)` [NOW_BROWSER_PICKER_REQ_MSG](#now_browser_picker_req_msg) — withdrawn with
  [NOW_BROWSER_PICKER_CANCEL_MSG](#now_browser_picker_cancel_msg).

A receiver ignores `NOW_BROWSER_CANCEL_MSG` for those three `(class, type)` pairs. Other requests in
those classes — in particular `(0x22, 0x07)`
[NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG](#now_browser_site_permissions_req_msg) — ARE cancellable via
`NOW_BROWSER_CANCEL_MSG`.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-71: "requestClass"
  72-79: "requestType"
  80-111: "requestId"
  112-119: "reason"
```

**requestClass (1 byte)**, **requestType (1 byte)**: The class and type of the request, such as
NOW_BROWSER_CRED_MSG_CLASS_ID and NOW_BROWSER_CRED_FILL_REQ_MSG_ID.

**requestId (4 bytes)**: The request's identifier.

**reason (1 byte)**: As in [NOW_BROWSER_PROMPT_CANCEL_MSG](#now_browser_prompt_cancel_msg).

## Tab Messages

Class NOW_BROWSER_TAB_MSG_CLASS_ID (0x21).

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_TAB_STATE_MSG](#now_browser_tab_state_msg) | S→C |
| 0x02 | [NOW_BROWSER_TAB_CLOSED_MSG](#now_browser_tab_closed_msg) | S→C |
| 0x03 | [NOW_BROWSER_TAB_COMMAND_MSG](#now_browser_tab_command_msg) | C→S |
| 0x04 | [NOW_BROWSER_TAB_INDICATORS_MSG](#now_browser_tab_indicators_msg) | S→C |
| 0x05 | [NOW_BROWSER_TAB_FULLSCREEN_MSG](#now_browser_tab_fullscreen_msg) | S→C |
| 0x06 | [NOW_BROWSER_TAB_STATUS_TEXT_MSG](#now_browser_tab_status_text_msg) | S→C |
| 0x07 | [NOW_BROWSER_TAB_FIND_RESULT_MSG](#now_browser_tab_find_result_msg) | S→C |
| 0x08 | [NOW_BROWSER_TAB_HISTORY_REQ_MSG](#now_browser_tab_history_req_msg) | C→S |
| 0x09 | [NOW_BROWSER_TAB_HISTORY_RSP_MSG](#now_browser_tab_history_rsp_msg) | S→C |
| 0x0A | [NOW_BROWSER_OMNIBOX_QUERY_MSG](#now_browser_omnibox_query_msg) | C→S |
| 0x0B | [NOW_BROWSER_OMNIBOX_RESULT_MSG](#now_browser_omnibox_result_msg) | S→C |

Tab state and tab closed messages are sent whenever any Tab capability is negotiated, because
indicators, find, history and prompts name tabs. A client that draws no tab interface but needs tab
identifiers or the active tab, for example to place tab-modal prompts, negotiates
NOW_BROWSER_CAP_TAB_STATE. Without tab states, a client shows a prompt without tying it to a visible
tab. Without NOW_BROWSER_CAP_TAB_CLIENT_CHROME the server keeps drawing its own tab strip and
toolbar and ignores NOW_BROWSER_TAB_COMMAND_MSG commands other than find and fullscreen exit.

### NOW_BROWSER_TAB_STATE_MSG

Announces a tab or reports changes to it. The first message for a tab carries every field;
later messages carry the fields named in `changed` and repeat the others unchanged.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-127: "context"
  128-159: "changed"
  160-191: "state"
  192-223: "index"
  224-255: "openerTabId"
  256-287: "loadProgress"
  288-319: "zoomPercent"
  320-327: "security"
  328-359: "favicon"
  360-391: "title (variable)"
  392-423: "url (variable)"
  424-455: "origin (variable)"
  456-487: "securitySummary (variable)"
```

**context (8 bytes)**: A NOW_BROWSER_CONTEXT naming the tab and its current document.

**changed (4 bytes)**: The fields this message changes.

| Flag | Field |
|------|-------|
| 0x00000001 | `state` |
| 0x00000002 | `index` |
| 0x00000004 | `loadProgress` |
| 0x00000008 | `zoomPercent` |
| 0x00000010 | `security`, `securitySummary` |
| 0x00000020 | `favicon` |
| 0x00000040 | `title` |
| 0x00000080 | `url`, `origin` |
| 0x00000100 | `documentId` (a navigation committed) |

**state (4 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_TAB_ACTIVE<br>0x00000001 | The tab is the one shown in the remote desktop. |
| NOW_BROWSER_TAB_LOADING<br>0x00000002 | The tab is loading. |
| NOW_BROWSER_TAB_CAN_GO_BACK<br>0x00000004 | The tab has a previous history entry. |
| NOW_BROWSER_TAB_CAN_GO_FORWARD<br>0x00000008 | The tab has a next history entry. |
| NOW_BROWSER_TAB_AUDIBLE<br>0x00000010 | The tab is playing sound. |
| NOW_BROWSER_TAB_MUTED<br>0x00000020 | The tab is muted. |
| NOW_BROWSER_TAB_CRASHED<br>0x00000040 | The tab's renderer process ended. |
| NOW_BROWSER_TAB_PINNED<br>0x00000080 | The tab is pinned. |
| NOW_BROWSER_TAB_BLOCKED<br>0x00000100 | A modal prompt blocks the tab. |

**index (4 bytes)**: The tab's position in the tab strip, from 0.

**openerTabId (4 bytes)**: The tab that opened this one, or 0.

**loadProgress (4 bytes)**: Load progress in thousandths, from 0 to 1000.

**zoomPercent (4 bytes)**: The page zoom level in percent, such as 100.

**security (1 byte)**:

| Value | Meaning |
|-------|---------|
| 0x00 | Not secure (HTTP), or not applicable. |
| 0x01 | Secure (HTTPS with a valid certificate). |
| 0x02 | Secure with warnings, such as mixed passive content. |
| 0x03 | Dangerous: certificate error bypassed, or a known malicious site. |
| 0x04 | Internal page of the browser. |

**favicon (4 bytes)**: A NOW_BROWSER_IMAGE_REF for the tab's icon.

**title (variable)**: A NOW_VARSTR containing the page title. Page-controlled.

**url (variable)**: A NOW_VARSTR containing the URL to show in the address bar, as the server
formats it for display.

**origin (variable)**: A NOW_BROWSER_ORIGIN for the current document.

**securitySummary (variable)**: A NOW_VARSTR containing the server's description of the connection
and certificate (subject, issuer, validity), in the negotiated language, for a page information
view. Empty if not applicable.

### NOW_BROWSER_TAB_CLOSED_MSG

Reports that a tab closed. Closing a tab implicitly cancels every outstanding request bound to that
`tabId` (prompts, choosers, popups, pickers, credential fill/save/certificate-selection requests,
history and omnibox queries, open-external and share requests) and clears all per-tab client UI
state (in-use indicators, fullscreen state, status text, tooltip, find results, media session,
focused text field state, and non-persistent notifications bound to that `tabId`). The client
removes those objects without sending responses, and the server does not need to send separate
cancel, hide, or clear messages for them. Persistent notifications (`tabId == 0`) and downloads
survive tab closure.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
```

**tabId (4 bytes)**: The closed tab.

### NOW_BROWSER_TAB_COMMAND_MSG

Asks the server to act on a tab, as a toolbar button or menu entry would. Commands are
fire-and-forget: their effect shows in later state messages.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
  96-111: "command"
  112-143: "value"
  144-175: "text (variable)"
```

**tabId (4 bytes)**: The tab to act on, or 0 for commands that create a tab.

**command (2 bytes)**:

| Value | Command | value | text |
|-------|---------|-------|------|
| 0x0001 | Navigate | Disposition: 0 current tab, 1 new foreground tab, 2 new background tab, 3 new window | URL, or text the server turns into a search |
| 0x0002 | Back | Steps, 0 meaning 1 | |
| 0x0003 | Forward | Steps, 0 meaning 1 | |
| 0x0004 | Reload | 1 to bypass the cache | |
| 0x0005 | Stop | | |
| 0x0006 | Home | | |
| 0x0007 | New tab | | Optional URL |
| 0x0008 | Activate | | |
| 0x0009 | Close | | |
| 0x000A | Move | New index | |
| 0x000B | Duplicate | | |
| 0x000C | Set muted | 1 muted, 0 unmuted | |
| 0x000D | Set zoom | Percent, 0 to reset | |
| 0x000E | Print | | |
| 0x000F | Save page | | |
| 0x0010 | Find | Flags: 0x1 forward, 0x2 match case, 0x4 find next | Search text |
| 0x0011 | Stop finding | 1 to activate the current match | |
| 0x0012 | Exit fullscreen | | |
| 0x0013 | Edit | 1 undo, 2 redo, 3 cut, 4 copy, 5 paste, 6 paste as plain text, 7 select all, 8 delete | |
| 0x0014 | Go to history entry | Entry offset, signed | |
| 0x0015 | Set pinned | 1 pinned, 0 unpinned | |
| 0x0016 | Reload crashed tab | | |

A server ignores unknown commands and commands for unknown tabs.

### NOW_BROWSER_TAB_INDICATORS_MSG

Reports what a tab is using, so the client can show it outside the page where the page cannot hide
or imitate it.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-127: "context"
  128-159: "inUse"
  160-191: "origin (variable)"
```

**context (8 bytes)**: The tab and document.

**inUse (4 bytes)**: The resources in use; 0 clears the tab's indicators.

| Flag | Resource |
|------|----------|
| 0x00000001 | Camera |
| 0x00000002 | Microphone |
| 0x00000004 | Screen, window or tab capture |
| 0x00000008 | Location |
| 0x00000010 | A USB, HID, serial or Bluetooth device |
| 0x00000020 | Pointer lock |
| 0x00000040 | Keyboard lock |
| 0x00000080 | MIDI |
| 0x00000100 | The tab is being captured by another page |

**origin (variable)**: The NOW_BROWSER_ORIGIN using the resources.

### NOW_BROWSER_TAB_FULLSCREEN_MSG

Reports that a page entered or left fullscreen. On entry the client makes its window fullscreen if
it can, and shows its own hint naming the origin and how to leave; the user leaving fullscreen on
the client sends the Exit fullscreen command.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-127: "context"
  128-159: "origin (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_FULLSCREEN_ENTERED<br>0x0001 | Set on entry, clear on exit. |
| NOW_BROWSER_FULLSCREEN_KEYBOARD_LOCK<br>0x0002 | The page also locked the keyboard, so the client's hint asks the user to press and hold Escape. |

**context (8 bytes)**: The tab and document.

**origin (variable)**: The NOW_BROWSER_ORIGIN that requested fullscreen.

### NOW_BROWSER_TAB_STATUS_TEXT_MSG

Reports the status text, such as the target of a hovered link. Empty text hides it.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
  96-127: "text (variable)"
```

### NOW_BROWSER_TAB_FIND_RESULT_MSG

Reports find-in-page progress for the last Find command.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
  96-127: "matches"
  128-159: "activeOrdinal"
  160-287: "activeRect"
```

**msgFlags (2 bytes)**: NOW_BROWSER_FIND_FINAL (0x0001) when the count is final.

**matches (4 bytes)**: The number of matches so far.

**activeOrdinal (4 bytes)**: The 1-based position of the highlighted match, or 0.

**activeRect (16 bytes)**: A NOW_BROWSER_RECT around the highlighted match.

### NOW_BROWSER_TAB_HISTORY_REQ_MSG

Asks for a tab's session history, for a back or forward menu.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "tabId"
```

### NOW_BROWSER_TAB_HISTORY_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-159: "currentIndex"
  160-191: "entries (variable)"
```

**status (variable)**: A NOW_STATUS. On error, `currentIndex` is 0 and `entries` is empty, and the
client ignores both.

**currentIndex (4 bytes)**: The index of the current entry in `entries`. When `entries` is empty
(for example, a newly opened tab before any navigation commits), `currentIndex` is 0 and ignored;
otherwise `currentIndex` MUST be less than the number of entries.

**entries (variable)**: A NOW_BROWSER_RECORD_LIST of entries, oldest first, each a
NOW_BROWSER_IMAGE_REF (icon), a NOW_VARSTR (title) and a NOW_VARSTR (display URL). The Go to
history entry command takes an offset from `currentIndex`.

### NOW_BROWSER_OMNIBOX_QUERY_MSG

Sent as the user types in a client-drawn address bar. A new query replaces the previous one: the
server sends nothing more for the earlier `requestId`, and the client ignores results for it that
crossed the new query. A client that closes its address bar sends
[NOW_BROWSER_CANCEL_MSG](#now_browser_cancel_msg) for the last query unless its final result
arrived.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "tabId"
  128-159: "cursor"
  160-191: "text (variable)"
```

**cursor (4 bytes)**: The caret position in `text`, in UTF-16 code units (see
[Text Offsets](#text-offsets)).

### NOW_BROWSER_OMNIBOX_RESULT_MSG

Answers a [NOW_BROWSER_OMNIBOX_QUERY_MSG](#now_browser_omnibox_query_msg). Each result carries the
complete suggestion list and replaces the previous result for the same request.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "inlineCompletion (variable)"
  128-159: "suggestions (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_OMNIBOX_FINAL (0x0001) when no more results follow for this
request.

**inlineCompletion (variable)**: A NOW_VARSTR the client may append after the typed text, selected.

**suggestions (variable)**: A NOW_BROWSER_RECORD_LIST of suggestions, each:

```mermaid
packet-beta
  0-7: "kind"
  8-39: "icon"
  40-71: "contents (variable)"
  72-103: "description (variable)"
  104-135: "navigateText (variable)"
```

**kind (1 byte)**: 0 URL, 1 history, 2 bookmark, 3 search, 4 open tab, 5 browser command.

**icon (4 bytes)**: A NOW_BROWSER_IMAGE_REF.

**contents (variable)**, **description (variable)**: NOW_VARSTR texts to show.

**navigateText (variable)**: A NOW_VARSTR the client sends in a Navigate command when the user
picks the suggestion.

## Prompt Messages

Class NOW_BROWSER_PROMPT_MSG_CLASS_ID (0x22). A prompt is a question the server asks the user
through the client, with one answer.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_PROMPT_REQ_MSG](#now_browser_prompt_req_msg) | S→C |
| 0x02 | [NOW_BROWSER_PROMPT_RSP_MSG](#now_browser_prompt_rsp_msg) | C→S |
| 0x03 | [NOW_BROWSER_PROMPT_CANCEL_MSG](#now_browser_prompt_cancel_msg) | S→C |
| 0x04 | [NOW_BROWSER_CHOOSER_ITEMS_MSG](#now_browser_chooser_items_msg) | S→C |
| 0x05 | [NOW_BROWSER_CHOOSER_STATE_MSG](#now_browser_chooser_state_msg) | S→C |
| 0x06 | [NOW_BROWSER_CHOOSER_ACTION_MSG](#now_browser_chooser_action_msg) | C→S |
| 0x07 | [NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG](#now_browser_site_permissions_req_msg) | C→S |
| 0x08 | [NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG](#now_browser_site_permissions_rsp_msg) | S→C |
| 0x09 | [NOW_BROWSER_SITE_PERMISSION_SET_MSG](#now_browser_site_permission_set_msg) | C→S |

### NOW_BROWSER_PROMPT_REQ_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-159: "context"
  160-175: "kind"
  176-207: "timeout"
  208-239: "origin (variable)"
  240-271: "embedderOrigin (variable)"
  272-303: "title (variable)"
  304-335: "payload (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_PROMPT_USER_GESTURE<br>0x0001 | The page asked in response to a user action. |
| NOW_BROWSER_PROMPT_QUIET<br>0x0002 | The server suggests an unobtrusive presentation, such as an icon in the address bar instead of a dialog, for origins that are often refused. |
| NOW_BROWSER_PROMPT_TAB_MODAL<br>0x0004 | The page is blocked until the answer. The client keeps the prompt visible whenever the tab is. |
| NOW_BROWSER_PROMPT_EMBEDDED<br>0x0008 | The request comes from an embedded frame; `embedderOrigin` is set. |
| NOW_BROWSER_PROMPT_RELOAD<br>0x0010 | For Leave page (`0x0005`), the navigation reloads the page rather than leaving it. |

**requestId (4 bytes)**: A NOW_BROWSER_ID for this prompt.

**context (8 bytes)**: The tab and document asking.

**kind (2 bytes)**: The prompt kind, which defines `payload` and the answer's `payload`.

| Value | Kind | Capability |
|-------|------|-----------|
| 0x0001 | [Permission](#permission-prompts) | PROMPT_PERMISSION |
| 0x0002 | [JavaScript alert](#javascript-dialogs) | PROMPT_JS_DIALOG |
| 0x0003 | [JavaScript confirm](#javascript-dialogs) | PROMPT_JS_DIALOG |
| 0x0004 | [JavaScript prompt](#javascript-dialogs) | PROMPT_JS_DIALOG |
| 0x0005 | [Leave page](#javascript-dialogs) | PROMPT_JS_DIALOG |
| 0x0006 | [HTTP sign-in](#http-sign-in) | PROMPT_HTTP_AUTH |
| 0x0007 | [Confirmation](#confirmations) | PROMPT_CONFIRM |
| 0x0008 | [Chooser](#choosers) | PROMPT_CHOOSER_* for its chooser kind |
| 0x0009 | [Identity account](#identity-accounts) | PROMPT_IDENTITY |
| 0x000A | [App installation](#app-installation) | PROMPT_APP_INSTALL |

**timeout (4 bytes)**: Seconds after which the server will cancel the prompt, or 0 for none. The
client MAY show the remaining time.

**origin (variable)**: The NOW_BROWSER_ORIGIN asking.

**embedderOrigin (variable)**: The NOW_BROWSER_ORIGIN of the top-level page when
NOW_BROWSER_PROMPT_EMBEDDED is set; otherwise both of its strings are empty.

**title (variable)**: A NOW_VARSTR containing the server's title for the prompt in the negotiated
language. Clients that render the kind natively MAY use their own wording; clients that do not
recognize it use this text.

**payload (variable)**: A NOW_VARBUF holding the kind's request payload, which the kind's section
below describes. A client that does not know the kind renders `title` and skips the payload.

### NOW_BROWSER_PROMPT_RSP_MSG

The client's one answer to a prompt.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-135: "decision"
  136-167: "payload (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_PROMPT_SUPPRESS<br>0x0001 | The user asked not to be asked again by this page, as with "Prevent this page from creating additional dialogs". |

**status (variable)**: A NOW_STATUS. On error, `decision` is DISMISS and `payload` is empty; the
server treats the prompt as dismissed.

**decision (1 byte)**: A NOW_BROWSER_DECISION.

**payload (variable)**: A NOW_VARBUF holding the kind's answer payload, empty unless the kind
defines one for the response's `decision`. A successful response whose payload lacks what its kind
requires is malformed, and the server treats the prompt as dismissed. The server ignores a payload
where the kind defines none.

### NOW_BROWSER_PROMPT_CANCEL_MSG

Withdraws a prompt: its tab closed, its document navigated away, its timeout expired, or the page
no longer needs it. The client removes the prompt and sends no answer for it; an answer already in
flight is ignored by the server.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-103: "reason"
```

**reason (1 byte)**: 0 withdrawn by the requester (the page, or for a request the client made, the
client or its user), 1 navigation, 2 tab closed, 3 timeout, 4 answered elsewhere (for example on the
server by policy).

### Permission prompts

Kind 0x0001. Browsers group requests made together, such as camera and microphone, into one
prompt; the payload lists each permission so the client can show one question and answer each.

Request payload:

```mermaid
packet-beta
  0-31: "scopes"
  32-63: "permissions (variable)"
```

**scopes (4 bytes)**: The answer scopes the server accepts.

| Flag | Scope |
|------|-------|
| NOW_BROWSER_SCOPE_ONCE<br>0x00000001 | This request only ("Allow this time"). |
| NOW_BROWSER_SCOPE_SESSION<br>0x00000002 | Until the user leaves the site or the browser session ends. |
| NOW_BROWSER_SCOPE_PERSISTENT<br>0x00000004 | Remembered in the browser profile. |

**permissions (variable)**: A NOW_BROWSER_RECORD_LIST of NOW_BROWSER_PERMISSION_REQUEST:

```mermaid
packet-beta
  0-15: "permission"
  16-31: "options"
  32-63: "label (variable)"
  64-95: "detail (variable)"
```

**permission (2 bytes)**: The permission.

| Value | Permission |
|-------|------------|
| 0x0001 | Location |
| 0x0002 | Notifications |
| 0x0003 | Camera |
| 0x0004 | Microphone |
| 0x0005 | Camera pan, tilt and zoom |
| 0x0006 | Clipboard read and write |
| 0x0007 | MIDI devices |
| 0x0008 | MIDI devices with system exclusive messages |
| 0x0009 | Protected content identifiers |
| 0x000A | Persistent storage |
| 0x000B | Idle detection |
| 0x000C | Window management (multiple screens) |
| 0x000D | Local fonts |
| 0x000E | Storage access from an embedded site |
| 0x000F | Top-level storage access |
| 0x0010 | File editing (File System Access write) |
| 0x0011 | Automatic downloads |
| 0x0012 | Pop-ups and redirects |
| 0x0013 | Keyboard lock |
| 0x0014 | Pointer lock |
| 0x0015 | Motion sensors |
| 0x0016 | NFC devices |
| 0x0017 | Virtual reality |
| 0x0018 | Augmented reality |
| 0x0019 | Hand tracking |
| 0x001A | Captured surface control |
| 0x001B | Local network access |
| 0x001C | Payment handler installation |
| 0x001D | Protocol handler registration |
| 0x001E | Web app installation |
| 0x001F | Web printing |
| 0x0020 | Smart card |
| 0x0021 | File viewing (File System Access read restore) |

New values may be added without a version change. A client that does not know a value shows
`label`.

**options (2 bytes)**: 0x0001 when the permission is optional within the group, so the user may
grant the others without it.

**label (variable)**: A NOW_VARSTR naming the permission in the negotiated language, such as
"Know your location".

**detail (variable)**: A NOW_VARSTR with server-provided detail, such as the device a camera
request would use, or the protocol and handler of a protocol handler registration. Page-controlled
when it comes from the page. Empty if none.

Answer payload, required in every successful response whatever its `decision`:

```mermaid
packet-beta
  0-31: "scope"
  32-63: "answers (variable)"
```

**scope (4 bytes)**: One NOW_BROWSER_SCOPE_* flag the user chose; it MUST be one the request
offered, and for an opaque origin it MUST be NOW_BROWSER_SCOPE_ONCE. Ignored unless some answer is
ALLOW. Receivers keep flags they do not know rather than clearing them, so the server's check
against what it offered sees them.

**answers (variable)**: A NOW_BROWSER_LIST with one NOW_BROWSER_DECISION per requested permission,
in request order. The message's `decision` summarizes them: ALLOW if any permission was allowed,
otherwise DENY or DISMISS.

### JavaScript dialogs

Kinds 0x0002 to 0x0005. These are always tab-modal. Their text is page-controlled.

Request payload:

```mermaid
packet-beta
  0-31: "message (variable)"
  32-63: "defaultValue (variable)"
```

**message (variable)**: A NOW_VARSTR with the page's message. For Leave page, the server's own text,
because browsers do not show page text there.

**defaultValue (variable)**: A NOW_VARSTR with the default text of a JavaScript prompt; empty for the
other kinds.

Decisions: ALLOW is OK (alert, confirm, prompt) or Leave (leave page); DENY is Cancel or Stay;
DISMISS is treated as Cancel or Stay. A JavaScript prompt answered with ALLOW carries an answer
payload of one NOW_VARSTR, the text the user entered.

### HTTP sign-in

Kind 0x0006. Asks for credentials for an HTTP or proxy authentication challenge.

Request payload:

```mermaid
packet-beta
  0-7: "flags"
  8-39: "realm (variable)"
  40-71: "scheme (variable)"
```

**flags (1 byte)**: 0x01 proxy authentication; 0x02 the previous attempt failed; 0x04 the connection
is not secure, so credentials would be sent in the clear.

**realm (variable)**: A NOW_VARSTR with the server-provided realm. Untrusted.

**scheme (variable)**: A NOW_VARSTR with the scheme, such as `Basic`, `Digest`, `NTLM`, `Negotiate`.

For a proxy, `origin` names the proxy.

Answer payload, required when ALLOW: a NOW_VARSTR user name followed by a NOW_VARSTR password.
Both are sensitive (see [Security Considerations](#security-considerations)).

### Confirmations

Kind 0x0007. A yes-or-no question the browser itself asks about an action the page started.

Request payload:

```mermaid
packet-beta
  0-15: "confirmation"
  16-47: "count"
  48-79: "subject (variable)"
  80-111: "message (variable)"
```

**confirmation (2 bytes)**:

| Value | Confirmation | ALLOW means |
|-------|--------------|-------------|
| 0x0001 | Upload all files of a folder to the site. `subject` is the folder name, `count` the number of files. | Upload. |
| 0x0002 | Save a file type that can harm the computer. `subject` is the file name. | Save anyway. |
| 0x0003 | A file picker chose a location the browser keeps away from pages, such as a system folder. `subject` is the path. | Pick another location (DENY cancels the picker). |
| 0x0004 | Resubmit a form to reload the page. | Resubmit. |
| 0x0005 | Let the site edit a file or folder already picked for reading. `subject` is its name. | Allow editing. |

**count (4 bytes)**: The count, where the confirmation defines one; otherwise 0.

**subject (variable)**: A NOW_VARSTR as defined per confirmation.

**message (variable)**: A NOW_VARSTR with the server's full question in the negotiated language.

### Choosers

Kind 0x0008. Lets the user pick one item from a list that changes while it is shown, such as
devices found by a scan, or screens and windows to share.

Request payload:

```mermaid
packet-beta
  0-7: "chooser"
  8-15: "flags"
  16-47: "message (variable)"
```

**chooser (1 byte)**: 0x01 USB device, 0x02 HID device, 0x03 serial port, 0x04 Bluetooth device,
0x05 capture source.

**flags (1 byte)**: 0x01 several items may be chosen; 0x02 the chooser can rescan; 0x04 the capture
also offers audio ("Share tab audio").

**message (variable)**: A NOW_VARSTR with the server's explanation in the negotiated language.

Items arrive in [NOW_BROWSER_CHOOSER_ITEMS_MSG](#now_browser_chooser_items_msg) after the request.
Answer payload, required when ALLOW: a NOW_BROWSER_LIST of the chosen item identifiers (4 bytes
each), followed by one flags byte (0x01: share audio, for capture sources).

A capture-source chooser lists what the server's display offers. When a client wants its user to
share the client's own screen instead, that is a function for an RDP channel, not for this chooser.

### Identity accounts

Kind 0x0009. A federated sign-in account chooser.

Request payload: a NOW_BROWSER_ORIGIN for the identity provider, followed by a
NOW_BROWSER_RECORD_LIST of accounts, each a NOW_VARSTR identifier, NOW_VARSTR name, NOW_VARSTR
email, NOW_BROWSER_IMAGE_REF picture, and a flags byte (0x01: returning user). Answer payload,
required when ALLOW: the chosen account's NOW_VARSTR identifier.

### App installation

Kind 0x000A. Asks to install the page as an application. Request payload: a NOW_VARSTR name, a
NOW_VARSTR start URL, and a NOW_BROWSER_IMAGE_REF icon. ALLOW installs the application on the
server; a client that can create a local shortcut that opens the application through the remote
browser MAY do so as well.

### NOW_BROWSER_CHOOSER_ITEMS_MSG

Adds, updates or removes chooser items. The server sends it after the request and whenever its
list changes.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "items (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_CHOOSER_REPLACE (0x0001): the list replaces every item shown.

**items (variable)**: A NOW_BROWSER_RECORD_LIST of items:

```mermaid
packet-beta
  0-31: "itemId"
  32-39: "operation"
  40-47: "flags"
  48-55: "signal"
  56-87: "image"
  88-119: "label (variable)"
  120-151: "detail (variable)"
```

**itemId (4 bytes)**: A NOW_BROWSER_ID for the item.

**operation (1 byte)**: 0 add or update, 1 remove. A removal carries empty strings.

**flags (1 byte)**: 0x01 paired or previously allowed; 0x02 connected; 0x04 the item is a window;
0x08 the item is a screen; 0x10 the item is a browser tab.

**signal (1 byte)**: Signal strength from 0 to 4 for wireless devices, 0xFF otherwise.

**image (4 bytes)**: A NOW_BROWSER_IMAGE_REF, such as a capture thumbnail. The server MAY update it.

**label (variable)**, **detail (variable)**: NOW_VARSTR texts, such as a device name and its serial
number. Device-provided text is untrusted.

### NOW_BROWSER_CHOOSER_STATE_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-103: "state"
  104-135: "message (variable)"
```

**state (1 byte)**: 0 idle, 1 scanning, 2 adapter off, 3 no permission at the operating system
level, 4 adapter missing.

**message (variable)**: A NOW_VARSTR explaining the state, or empty.

### NOW_BROWSER_CHOOSER_ACTION_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-103: "action"
  104-135: "itemId"
```

**action (1 byte)**: 0 rescan; 1 highlight `itemId` (a capture chooser MAY then refresh its
thumbnail more often).

### NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG

Asks for the stored permissions of an origin, or of every origin, so the client can show site
settings.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "origin (variable)"
```

**origin (variable)**: A NOW_VARSTR with a serialized origin, or empty for every origin with a
stored permission.

### NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG

The answer to a request, or, with `requestId` 0, an unsolicited report of permissions that changed.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-159: "entries (variable)"
```

**entries (variable)**: A NOW_BROWSER_RECORD_LIST of entries, each a NOW_BROWSER_ORIGIN, a
permission (2 bytes, as in [Permission prompts](#permission-prompts)), a setting (1 byte: 0 ask,
1 allow, 2 block; unknown values are preserved for forward compatibility), a flags byte (0x01: set
by policy, so the client shows it read-only) and a NOW_VARSTR label.

### NOW_BROWSER_SITE_PERMISSION_SET_MSG

Changes a stored permission. The server applies it unless policy fixes the setting, then reports
the result in an unsolicited NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG, which it sends even when it
changed nothing, so the client always shows the setting the server kept. A change for an opaque or
empty origin is malformed.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "origin (variable)"
  96-111: "permission"
  112-119: "setting"
```

## Popup Messages

Class NOW_BROWSER_POPUP_MSG_CLASS_ID (0x23). A popup is a menu anchored to a point of the page.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_POPUP_SHOW_MSG](#now_browser_popup_show_msg) | S→C |
| 0x02 | [NOW_BROWSER_POPUP_UPDATE_MSG](#now_browser_popup_update_msg) | S→C |
| 0x03 | [NOW_BROWSER_POPUP_HIDE_MSG](#now_browser_popup_hide_msg) | S→C |
| 0x04 | [NOW_BROWSER_POPUP_RSP_MSG](#now_browser_popup_rsp_msg) | C→S |
| 0x05 | [NOW_BROWSER_POPUP_EVENT_MSG](#now_browser_popup_event_msg) | C→S |
| 0x06 | [NOW_BROWSER_TOOLTIP_MSG](#now_browser_tooltip_msg) | S→C |

### NOW_BROWSER_POPUP_SHOW_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "popupId"
  96-159: "context"
  160-167: "kind"
  168-175: "keyboard"
  176-303: "anchor"
  304-335: "selectedItemId"
  336-367: "fontSize"
  368-399: "items (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_POPUP_RTL<br>0x0001 | Right-to-left layout. |
| NOW_BROWSER_POPUP_ALIGN_END<br>0x0002 | Align the popup with the anchor's end edge. |
| NOW_BROWSER_POPUP_MULTI_SELECT<br>0x0004 | Several items can be selected (`<select multiple>` shown as a popup on touch clients). |
| NOW_BROWSER_POPUP_FROM_TOUCH<br>0x0008 | Opened by touch; the client MAY use touch-sized items. |

**popupId (4 bytes)**: A NOW_BROWSER_ID for this popup.

**context (8 bytes)**: The tab and document.

**kind (1 byte)**: 0x01 context menu, 0x02 `<select>`, 0x03 autofill, 0x04 datalist or form history.

**keyboard (1 byte)**: Who gets the keyboard while the popup is open.

| Value | Meaning |
|-------|---------|
| 0x00 | Capture: the popup takes every key. The client sends none to the server until the popup closes. Used for context menus and `<select>`. |
| 0x01 | Navigation: the focused field keeps the keyboard. The client takes only Up, Down, Page Up, Page Down, Enter, Escape and Tab (and Shift+Delete to delete an entry) and sends every other key to the server as usual. Used for autofill and datalist. |

**anchor (16 bytes)**: A NOW_BROWSER_RECT the popup attaches to: the element for `<select>`,
autofill and datalist, a zero-size rectangle at the pointer for a context menu.

**selectedItemId (4 bytes)**: The initially selected item, or 0.

**fontSize (4 bytes)**: A size hint in pixels at the desktop scale, for `<select>` popups whose
page sets it; 0 for the client's default.

**items (variable)**: A NOW_BROWSER_RECORD_LIST of NOW_BROWSER_POPUP_ITEM in display order. An item
of a submenu names the submenu item in `parentId`; items of one submenu appear in the list in their
display order, anywhere after their parent.

#### NOW_BROWSER_POPUP_ITEM

```mermaid
packet-beta
  0-31: "itemId"
  32-63: "parentId"
  64-71: "type"
  72-79: "flags"
  80-111: "icon"
  112-143: "label (variable)"
  144-175: "sublabel (variable)"
  176-207: "accelerator (variable)"
```

**itemId (4 bytes)**: A NOW_BROWSER_ID unique within the popup.

**parentId (4 bytes)**: The submenu item this item belongs to, or 0 for the top level.

**type (1 byte)**: 0 command or option, 1 checkbox, 2 radio, 3 separator, 4 submenu, 5 group
heading (`<optgroup>`), 6 footer action (such as "Manage passwords").

**flags (1 byte)**: 0x01 enabled; 0x02 checked or selected; 0x04 deletable (autofill entries the
user may remove); 0x08 the label is page-controlled.

**icon (4 bytes)**: A NOW_BROWSER_IMAGE_REF.

**label (variable)**, **sublabel (variable)**: NOW_VARSTR texts, such as a user name and the masked
password of an autofill entry. Autofill items never carry secrets: the value is filled on the
server when chosen.

**accelerator (variable)**: A NOW_VARSTR shortcut text such as `Ctrl+C`, or empty.

### NOW_BROWSER_POPUP_UPDATE_MSG

Replaces the items and selection of an open popup, as when autofill suggestions narrow while the
user types, or a page changes a `<select>` while it is open.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "popupId"
  96-223: "anchor"
  224-255: "selectedItemId"
  256-287: "items (variable)"
```

### NOW_BROWSER_POPUP_HIDE_MSG

Closes a popup from the server side, for example because the field lost focus or the page
scrolled. The client sends no answer for it.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "popupId"
```

### NOW_BROWSER_POPUP_RSP_MSG

The client's one answer to a popup.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "popupId"
  96-127: "selected (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_POPUP_CANCELLED (0x0001) when the user closed the popup without
choosing; then `selected` is empty.

**selected (variable)**: A NOW_BROWSER_LIST of chosen item identifiers (4 bytes each); one item
unless NOW_BROWSER_POPUP_MULTI_SELECT was set.

### NOW_BROWSER_POPUP_EVENT_MSG

Reports what the user does in an open popup before answering.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "popupId"
  96-103: "event"
  104-135: "itemId"
```

**event (1 byte)**: 0 highlighted `itemId` (the server MAY preview an autofill entry in the form);
1 highlight cleared; 2 the user asked to delete `itemId` (the server asks a
[Confirmation](#confirmations) if it wants one, then updates the popup).

### NOW_BROWSER_TOOLTIP_MSG

Shows a tooltip near a point, or hides it when `text` is empty.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
  96-223: "anchor"
  224-255: "text (variable)"
```

**anchor (16 bytes)**: A NOW_BROWSER_RECT the tooltip avoids covering, such as the hovered element
or the pointer.

**text (variable)**: A NOW_VARSTR with the tooltip text. Page-controlled.

## Picker Messages

Class NOW_BROWSER_PICKER_MSG_CLASS_ID (0x24). A picker asks the user for a value, using the
client's native control.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_PICKER_REQ_MSG](#now_browser_picker_req_msg) | S→C |
| 0x02 | [NOW_BROWSER_PICKER_RSP_MSG](#now_browser_picker_rsp_msg) | C→S |
| 0x03 | [NOW_BROWSER_PICKER_CANCEL_MSG](#now_browser_picker_cancel_msg) | S→C |
| 0x04 | [NOW_BROWSER_PICKER_FILES_MSG](#now_browser_picker_files_msg) | C→S |

### NOW_BROWSER_PICKER_REQ_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "pickerId"
  96-159: "context"
  160-167: "kind"
  168-295: "anchor"
  296-327: "origin (variable)"
  328-359: "payload (variable)"
```

**pickerId (4 bytes)**: A NOW_BROWSER_ID for this picker.

**context (8 bytes)**: The tab and document.

**kind (1 byte)**:

| Value | Kind | Request payload | Answer payload |
|-------|------|-----------------|----------------|
| 0x01 | Color | Current color (4 bytes, 0xRRGGBBAA), then a NOW_BROWSER_LIST of suggested colors (4 bytes each). | The color (4 bytes). |
| 0x02 | Date and time | Input type (1 byte: 0 date, 1 time, 2 datetime-local, 3 month, 4 week), then NOW_VARSTR value, min, max and step, in HTML form syntax. | The NOW_VARSTR value, or empty to clear. |
| 0x03 | File open | [File request](#file-requests). | [File answer](#file-answers). |
| 0x04 | Folder open | [File request](#file-requests). | [File answer](#file-answers). |
| 0x05 | File save | [File request](#file-requests). | [File answer](#file-answers) with one entry. |
| 0x06 | Eyedropper | None. | The color under the pointer (4 bytes). |
| 0x07 | Contacts | Properties (1 byte: 0x01 name, 0x02 email, 0x04 telephone, 0x08 address), then a flags byte (0x01 several contacts). | A NOW_BROWSER_RECORD_LIST of contacts, each four NOW_BROWSER_LISTs of NOW_VARSTR: names, emails, telephones and addresses, in that order; a list is empty when its property was not requested. |

**anchor (16 bytes)**: A NOW_BROWSER_RECT of the element that opened the picker, for clients that
attach pickers to elements; zero for file pickers.

**origin (variable)**: The NOW_BROWSER_ORIGIN asking. File pickers show it, so the user knows who
gets the files.

**payload (variable)**: A NOW_VARBUF holding the kind's request payload.

#### File requests

```mermaid
packet-beta
  0-7: "flags"
  8-15: "startIn"
  16-47: "accept (variable)"
  48-79: "suggestedName (variable)"
  80-111: "title (variable)"
```

**flags (1 byte)**:

| Flag | Meaning |
|------|---------|
| 0x01 | Several files may be picked. |
| 0x02 | The page asks for write access (File System Access with `mode: 'readwrite'`, or any save). |
| 0x04 | The page accepts every file type in addition to `accept`. |
| 0x08 | The answer may use stream delivery. |
| 0x10 | The answer may use drive delivery. |

**startIn (1 byte)**: The folder to open in: 0 the client's choice, 1 documents, 2 downloads,
3 desktop, 4 pictures, 5 music, 6 videos.

**accept (variable)**: A NOW_BROWSER_RECORD_LIST of file types, each a NOW_VARSTR description,
followed by a NOW_VARSTR comma-separated list of media types and extensions such as
`image/png,.png,.apng`.

**suggestedName (variable)**: A NOW_VARSTR file name for saves; empty otherwise. Page-controlled.

**title (variable)**: A NOW_VARSTR dialog title, or empty for the client's default.

#### File answers

The client lists what the user picked. For a folder, the entries are every file under the folder,
each with its path relative to the folder's parent, as `webkitdirectory` uploads present them; the
first entry's `relativePath` starts with the folder name. The client lists only files inside the
picked folder: it does not follow a symbolic link, junction or other reparse point that leads out of
it.

When the entries do not fit in one message, the client sends the first ones in
[NOW_BROWSER_PICKER_FILES_MSG](#now_browser_picker_files_msg) messages before the response, and the
response's list holds the last ones; the answer is every entry, in the order sent.

A NOW_BROWSER_RECORD_LIST of NOW_BROWSER_PICKED_FILE:

```mermaid
packet-beta
  0-7: "delivery"
  8-15: "flags"
  16-79: "size"
  80-143: "lastModified"
  144-175: "streamId"
  176-207: "driveDeviceId"
  208-239: "name (variable)"
  240-271: "relativePath (variable)"
  272-303: "mediaType (variable)"
  304-335: "drivePath (variable)"
```

**delivery (1 byte)**: 0x01 stream: the server reads, and if granted writes, the file through the
transfer stream `streamId`, which the client opened before answering. A stream needs no open file
behind it: the client MAY open the file at the first read and close it while idle, so a large folder
holds no handle per file. 0x02 drive: the file is `drivePath` on the MS-RDPEFS device
`driveDeviceId`, which the server opens itself.

**flags (1 byte)**: 0x01 writable: the user granted write access.

**size (8 bytes)**: The file size in bytes.

**lastModified (8 bytes)**: A NOW_BROWSER_TIMESTAMP.

**streamId (4 bytes)**: The transfer stream for stream delivery, otherwise 0.

**driveDeviceId (4 bytes)**: The MS-RDPEFS DeviceId for drive delivery, otherwise 0.

**name (variable)**: A NOW_VARSTR file name without folders. It MUST NOT contain `/`, `\`, or `:`,
and MUST NOT be `.` or `..`; a message breaking this rule is malformed.

**relativePath (variable)**: A NOW_VARSTR path with `/` separators for folder picks; empty otherwise.
Each of its segments is a file or folder name: it is not empty, `.` or `..`, and contains no `\` or
`:`, so the path never leads outside the folder or names a drive or alternate data stream. A message
breaking this rule is malformed.

**mediaType (variable)**: A NOW_VARSTR media type if the client knows it, otherwise empty.

**drivePath (variable)**: A NOW_VARSTR path on the redirected drive, in MS-RDPEFS form; empty for
stream delivery.

For a save, the one entry names where the server writes: a writable stream the client opened, or a
writable path on a redirected drive. For a folder picked with write access and drive delivery, the
first entry names the folder itself, with `size` 0 and `name` the folder name, so the server can
create files in it.

### NOW_BROWSER_PICKER_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "pickerId"
  96-127: "status (variable)"
  128-135: "decision"
  136-167: "payload (variable)"
```

**decision (1 byte)**: ALLOW with the kind's answer payload when the user picked a value; DISMISS
when the user cancelled, with an empty payload.

**payload (variable)**: A NOW_VARBUF holding the kind's answer payload.

### NOW_BROWSER_PICKER_FILES_MSG

Carries entries of a [file answer](#file-answers) that do not fit in the response. The server keeps
them until the response arrives, and drops them if the picker is cancelled.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "pickerId"
  96-127: "files (variable)"
```

**files (variable)**: A NOW_BROWSER_RECORD_LIST of NOW_BROWSER_PICKED_FILE, the next entries of
the answer.

### NOW_BROWSER_PICKER_CANCEL_MSG

Withdraws a picker, as [NOW_BROWSER_PROMPT_CANCEL_MSG](#now_browser_prompt_cancel_msg) withdraws a
prompt. A client that already opened transfer streams for an answer it will not send closes them.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "pickerId"
  96-103: "reason"
```

## Transfer Messages

Class NOW_BROWSER_TRANSFER_MSG_CLASS_ID (0x25). A stream is a file-like object one side owns and
the other side reads, writes or receives.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_TRANSFER_OPEN_MSG](#now_browser_transfer_open_msg) | both |
| 0x02 | [NOW_BROWSER_TRANSFER_READ_REQ_MSG](#now_browser_transfer_read_req_msg) | both |
| 0x03 | [NOW_BROWSER_TRANSFER_READ_RSP_MSG](#now_browser_transfer_read_rsp_msg) | both |
| 0x04 | [NOW_BROWSER_TRANSFER_WRITE_REQ_MSG](#now_browser_transfer_write_req_msg) | both |
| 0x05 | [NOW_BROWSER_TRANSFER_WRITE_RSP_MSG](#now_browser_transfer_write_rsp_msg) | both |
| 0x06 | [NOW_BROWSER_TRANSFER_PUSH_MSG](#now_browser_transfer_push_msg) | both |
| 0x07 | [NOW_BROWSER_TRANSFER_CREDIT_MSG](#now_browser_transfer_credit_msg) | both |
| 0x08 | [NOW_BROWSER_TRANSFER_CLOSE_MSG](#now_browser_transfer_close_msg) | both |
| 0x09 | [NOW_BROWSER_IMAGE_PUT_MSG](#now_browser_image_put_msg) | S→C |
| 0x0A | [NOW_BROWSER_IMAGE_DELETE_MSG](#now_browser_image_delete_msg) | S→C |
| 0x0B | [NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG](#now_browser_transfer_commit_req_msg) | both |
| 0x0C | [NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG](#now_browser_transfer_commit_rsp_msg) | both |

The **owner** opens a stream and holds its data: the client for files its user picked, the server
for downloads, print documents and shared files. The **peer** uses it. Positioned reads and writes
suit files a page reads in slices or edits in place; pushes suit data that only flows one way, in
order.

### NOW_BROWSER_TRANSFER_OPEN_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "streamId"
  96-103: "purpose"
  104-111: "access"
  112-175: "size"
  176-207: "name (variable)"
  208-239: "mediaType (variable)"
```

**streamId (4 bytes)**: A NOW_BROWSER_ID for the stream.

**purpose (1 byte)**: 0x01 picked file, 0x02 save target, 0x03 download, 0x04 print document,
0x05 shared file.

**access (1 byte)**: 0x01 the peer may read; 0x02 the peer may write; 0x04 the owner pushes the
data in order.

**size (8 bytes)**: The size in bytes, or 0xFFFFFFFFFFFFFFFF if unknown.

A pushed stream starts with no credit: the owner pushes nothing until the receiver grants credit
with [NOW_BROWSER_TRANSFER_CREDIT_MSG](#now_browser_transfer_credit_msg).

**name (variable)**, **mediaType (variable)**: NOW_VARSTR texts describing the data.

### NOW_BROWSER_TRANSFER_READ_REQ_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "streamId"
  128-191: "offset"
  192-223: "length"
```

**length (4 bytes)**: At most 65 536.

### NOW_BROWSER_TRANSFER_READ_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-159: "data (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_TRANSFER_EOF (0x0001) when `data` ends at the end of the stream.

**data (variable)**: A NOW_VARBUF of at most the requested length (at most 65 536 bytes); shorter
only at the end.

### NOW_BROWSER_TRANSFER_WRITE_REQ_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "streamId"
  128-191: "offset"
  192-223: "data (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_TRANSFER_TRUNCATE (0x0001): after writing, the stream ends at
`offset` plus the data length. With empty data this truncates.

**data (variable)**: A NOW_VARBUF of at most 65 536 bytes.

### NOW_BROWSER_TRANSFER_WRITE_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
```

### NOW_BROWSER_TRANSFER_PUSH_MSG

Carries the next chunk of a pushed stream, within the credit the receiver granted.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "streamId"
  96-127: "data (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_TRANSFER_LAST (0x0001): the stream's data is complete, as
NOW_EXEC_FLAG_DATA_LAST ends an execution stream.

**data (variable)**: A NOW_VARBUF of at most 65 536 bytes and at most the remaining credit.

### NOW_BROWSER_TRANSFER_CREDIT_MSG

Lets the owner of a pushed stream send more data, so neither side has to buffer a whole download.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "streamId"
  96-127: "bytes"
```

**bytes (4 bytes)**: Additional bytes the owner may push. The receiver keeps the credit it has
granted and not yet received at or below 0xFFFFFFFF. A push beyond the remaining credit, or credit
that would exceed that bound, is malformed, and the side that sees it closes the stream with
NOW_BROWSER_TRANSFER_CLOSE_MSG carrying NOW_CODE_INVALID_REQUEST.

### NOW_BROWSER_TRANSFER_CLOSE_MSG

Ends a stream. Either side may send it; afterwards neither side uses the identifier, and
outstanding reads and writes on it fail with NOW_CODE_ABORTED.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "streamId"
  96-127: "status (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_TRANSFER_COMMIT (0x0001), sent by the peer after writing: keep
the written data. Without it, written data is discarded. The owner SHOULD make a committed save
replace the target at once, as File System Access writes to a swap file and moves it into place.
When the peer needs confirmation that the commit succeeded (for example to report disk-full,
locked-file, or permission errors back to a web page), it sends
[NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG](#now_browser_transfer_commit_req_msg) before closing instead
of relying on a fire-and-forget commit flag.

### NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG

Asks the owner of a writable stream to flush and atomically commit the written data, reporting the
outcome in [NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG](#now_browser_transfer_commit_rsp_msg).

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "streamId"
```

**streamId (4 bytes)**: The writable stream to commit.

### NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG

Reports whether committing a writable stream succeeded or failed (for example due to disk full, a
sharing violation, or access denied).

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "streamId"
  96-127: "status (variable)"
```

**streamId (4 bytes)**: The stream that was committed.

**status (variable)**: A NOW_STATUS reporting success or the commit failure. After a successful
commit, the peer closes the stream with [NOW_BROWSER_TRANSFER_CLOSE_MSG](#now_browser_transfer_close_msg)
(without needing `NOW_BROWSER_TRANSFER_COMMIT`).

### NOW_BROWSER_IMAGE_PUT_MSG

Stores an image the client keeps until deleted, so icons, favicons, thumbnails and pictures are
sent once and referenced by identifier.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "imageId"
  96-111: "width"
  112-127: "height"
  128-159: "scale"
  160-191: "data (variable)"
```

**imageId (4 bytes)**: A NOW_BROWSER_ID. Putting an image under an identifier already stored
replaces that image, which stays the same object.

**width (2 bytes)**, **height (2 bytes)**: The image size in pixels, each in `1..=1024`.

**scale (4 bytes)**: The density the image was made for, in percent: 100 for one image pixel per
desktop pixel, 200 for two. MUST be non-zero.

**data (variable)**: A non-empty NOW_VARBUF holding a PNG image. The server MUST decode and
re-encode page-supplied images before sending them, so the client never parses an image as the page
wrote it.

The server keeps the total size of stored images within the negotiated `maxImageCacheSize`,
deleting images to make room, and scales down an image whose message would exceed `maxMessageSize`.

### NOW_BROWSER_IMAGE_DELETE_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "imageId"
```

## Download Messages

Class NOW_BROWSER_DOWNLOAD_MSG_CLASS_ID (0x26).

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_DOWNLOAD_STATE_MSG](#now_browser_download_state_msg) | S→C |
| 0x02 | [NOW_BROWSER_DOWNLOAD_ACTION_MSG](#now_browser_download_action_msg) | C→S |
| 0x03 | [NOW_BROWSER_DOWNLOAD_REMOVED_MSG](#now_browser_download_removed_msg) | S→C |

When NOW_BROWSER_CAP_DOWNLOAD_DELIVER is negotiated, a finished download that the client should
store is pushed through a stream of purpose 0x03, which the client saves where its user chooses.
This makes a redirected download drive unnecessary.

### NOW_BROWSER_DOWNLOAD_STATE_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "downloadId"
  96-127: "tabId"
  128-135: "state"
  136-143: "danger"
  144-207: "received"
  208-271: "total"
  272-303: "streamId"
  304-335: "fileName (variable)"
  336-367: "origin (variable)"
  368-399: "dangerText (variable)"
```

**downloadId (4 bytes)**: A NOW_BROWSER_ID for the download.

**tabId (4 bytes)**: The tab that started it, or 0.

**state (1 byte)**: 0 in progress, 1 paused, 2 complete, 3 cancelled, 4 failed, 5 waiting for the
user to keep or discard it.

**danger (1 byte)**: 0 safe; 1 dangerous file type; 2 known malicious; 3 uncommon; 4 blocked by
policy; 5 encrypted archive the browser could not scan.

**received (8 bytes)**, **total (8 bytes)**: Bytes received, and the total or 0xFFFFFFFFFFFFFFFF.

**streamId (4 bytes)**: The pushed stream delivering the file, once it is open; otherwise 0.

**fileName (variable)**: A NOW_VARSTR with the file name.

**origin (variable)**: The NOW_BROWSER_ORIGIN the file came from.

**dangerText (variable)**: A NOW_VARSTR with the server's warning in the negotiated language, or
empty when safe.

### NOW_BROWSER_DOWNLOAD_ACTION_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "downloadId"
  96-103: "action"
```

**action (1 byte)**: 0 pause, 1 resume, 2 cancel, 3 keep (a dangerous download), 4 discard,
5 deliver to the client (push it now), 6 remove from the list.

### NOW_BROWSER_DOWNLOAD_REMOVED_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "downloadId"
```

## Notification Messages

Class NOW_BROWSER_NOTIFICATION_MSG_CLASS_ID (0x27).

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_NOTIFICATION_SHOW_MSG](#now_browser_notification_show_msg) | S→C |
| 0x02 | [NOW_BROWSER_NOTIFICATION_CLOSE_MSG](#now_browser_notification_close_msg) | S→C |
| 0x03 | [NOW_BROWSER_NOTIFICATION_EVENT_MSG](#now_browser_notification_event_msg) | C→S |

The client shows notifications with its operating system's notification service where it can.

### NOW_BROWSER_NOTIFICATION_SHOW_MSG

Shows a notification, or replaces the shown notification with the same identifier.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "notificationId (variable)"
  96-127: "tabId"
  128-191: "timestamp"
  192-223: "icon"
  224-255: "image"
  256-287: "badge"
  288-319: "origin (variable)"
  320-351: "title (variable)"
  352-383: "body (variable)"
  384-415: "lang (variable)"
  416-447: "actions (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_NOTIFICATION_REQUIRE_INTERACTION<br>0x0001 | Keep the notification until the user acts on it. |
| NOW_BROWSER_NOTIFICATION_SILENT<br>0x0002 | No sound or vibration. |
| NOW_BROWSER_NOTIFICATION_RENOTIFY<br>0x0004 | Alert again although it replaces a shown notification. |
| NOW_BROWSER_NOTIFICATION_PERSISTENT<br>0x0008 | Shown by a service worker; it can outlive its tab. |
| NOW_BROWSER_NOTIFICATION_RTL<br>0x0010 | Right-to-left text. |

**notificationId (variable)**: A NOW_GUID, stable across channel reconnections.

**tabId (4 bytes)**: The tab that showed it, or 0 for persistent notifications.

**timestamp (8 bytes)**: A NOW_BROWSER_TIMESTAMP the page attached.

**icon (4 bytes)**, **image (4 bytes)**, **badge (4 bytes)**: NOW_BROWSER_IMAGE_REF values.

**origin (variable)**: The NOW_BROWSER_ORIGIN that showed it; the client MUST show its display form.

**title (variable)**, **body (variable)**: NOW_VARSTR texts. Page-controlled.

**lang (variable)**: A NOW_VARSTR BCP 47 tag, or empty.

**actions (variable)**: A NOW_BROWSER_RECORD_LIST of at most 256 actions (bounded by the 1-byte
`actionIndex` in [NOW_BROWSER_NOTIFICATION_EVENT_MSG](#now_browser_notification_event_msg)), each a
type byte (0 button, 1 text reply), a NOW_BROWSER_IMAGE_REF icon, a NOW_VARSTR title and a
NOW_VARSTR reply placeholder.

### NOW_BROWSER_NOTIFICATION_CLOSE_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "notificationId (variable)"
```

### NOW_BROWSER_NOTIFICATION_EVENT_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "notificationId (variable)"
  96-103: "event"
  104-111: "actionIndex"
  112-143: "reply (variable)"
```

**event (1 byte)**: 0 clicked, 1 closed by the user, 2 action clicked, 3 reply sent, 4 the user
turned notifications off for the origin (the server then blocks the permission).

**actionIndex (1 byte)**: The action's position, for events 2 and 3; otherwise 0.

**reply (variable)**: A NOW_VARSTR with the reply text, for event 3; otherwise empty.

A click brings the tab forward on the server; a client that draws the chrome also activates it.

## Handoff Messages

Class NOW_BROWSER_HANDOFF_MSG_CLASS_ID (0x28).

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG](#now_browser_open_external_req_msg) | S→C |
| 0x02 | [NOW_BROWSER_OPEN_EXTERNAL_RSP_MSG](#now_browser_open_external_rsp_msg) | C→S |
| 0x03 | [NOW_BROWSER_SHARE_REQ_MSG](#now_browser_share_req_msg) | S→C |
| 0x04 | [NOW_BROWSER_SHARE_RSP_MSG](#now_browser_share_rsp_msg) | C→S |
| 0x05 | [NOW_BROWSER_OPEN_URL_MSG](#now_browser_open_url_msg) | C→S |

### NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG

Asks the client to open a URL with an application of the client, instead of the remote browser.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-159: "context"
  160-167: "kind"
  168-199: "origin (variable)"
  200-231: "url (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_HANDOFF_USER_GESTURE (0x0001) when the page acted on a user
action.

**kind (1 byte)**: 0x01 external protocol (a scheme the browser does not handle, such as `mailto:`,
`tel:` or `zoommtg:`); 0x02 a web link the user chose to open in the client's browser.

**origin (variable)**: The NOW_BROWSER_ORIGIN that asked.

**url (variable)**: A NOW_VARSTR with the URL.

The client asks its user before launching, naming the origin and the application, unless its user
already chose to always allow that origin and scheme. It refuses a URL whose scheme, lowercased,
does not match `[a-z][a-z0-9+.-]*`. For kind 0x02 it opens only `http:` and `https:` URLs. For kind
0x01 it MUST refuse `http:`, `https:`, `javascript:`, `data:`, `blob:`, `filesystem:`, `file:`,
`vbscript:` and schemes of the remote browser itself, and SHOULD refuse schemes its operating system
handlers make dangerous, such as `ms-msdt:`, `search-ms:` and `ms-appinstaller:` on Windows; an
administrator-defined list of allowed schemes is the safer choice where the client supports one.

### NOW_BROWSER_OPEN_EXTERNAL_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-135: "decision"
```

**decision (1 byte)**: ALLOW if launched, DENY if the user or the client's policy refused, DISMISS
otherwise. NOW_CODE_NOT_FOUND reports that no application handles the scheme.

### NOW_BROWSER_SHARE_REQ_MSG

Shares data through the client's share sheet (`navigator.share()`).

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-159: "context"
  160-191: "origin (variable)"
  192-223: "title (variable)"
  224-255: "text (variable)"
  256-287: "url (variable)"
  288-319: "files (variable)"
```

**files (variable)**: A NOW_BROWSER_LIST of readable stream identifiers (4 bytes each), opened by
the server before the request with purpose 0x05. Empty unless NOW_BROWSER_CAP_HANDOFF_SHARE_FILES
was negotiated.

### NOW_BROWSER_SHARE_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-135: "decision"
```

**decision (1 byte)**: ALLOW once shared, DISMISS if the user cancelled (the page sees an
`AbortError`). The server closes the file streams after the answer.

### NOW_BROWSER_OPEN_URL_MSG

Opens a link of the client in the remote browser, for example when the client is the default
browser of its system and forwards links.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-71: "disposition"
  72-103: "url (variable)"
```

**disposition (1 byte)**: As the Navigate command's value. The server applies its URL policy.

The client sends only `http:` and `https:` URLs, and the server ignores any other.

## Media Messages

Class NOW_BROWSER_MEDIA_MSG_CLASS_ID (0x29). Lets the client's system media controls, such as
media keys and the lock screen player, show and control what a tab plays. Audio itself stays on
MS-RDPEA.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_MEDIA_SESSION_MSG](#now_browser_media_session_msg) | S→C |
| 0x02 | [NOW_BROWSER_MEDIA_CLEARED_MSG](#now_browser_media_cleared_msg) | S→C |
| 0x03 | [NOW_BROWSER_MEDIA_ACTION_MSG](#now_browser_media_action_msg) | C→S |

### NOW_BROWSER_MEDIA_SESSION_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
  96-103: "playback"
  104-135: "actions"
  136-199: "durationMs"
  200-263: "positionMs"
  264-327: "rate"
  328-359: "artwork"
  360-391: "title (variable)"
  392-423: "artist (variable)"
  424-455: "album (variable)"
```

**playback (1 byte)**: 0 none, 1 paused, 2 playing.

**actions (4 bytes)**: The supported actions, as bit `1 << action` for each action value of
[NOW_BROWSER_MEDIA_ACTION_MSG](#now_browser_media_action_msg).

**durationMs (8 bytes)**, **positionMs (8 bytes)**: Unsigned milliseconds; duration 0 when unknown
or live.

**rate (8 bytes)**: A NOW_BROWSER_F64 playback rate.

**artwork (4 bytes)**: A NOW_BROWSER_IMAGE_REF.

**title (variable)**, **artist (variable)**, **album (variable)**: NOW_VARSTR texts. Page-controlled.

### NOW_BROWSER_MEDIA_CLEARED_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
```

### NOW_BROWSER_MEDIA_ACTION_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "tabId"
  96-103: "action"
  104-167: "seekMs"
```

**action (1 byte)**: 0 play, 1 pause, 2 stop, 3 previous track, 4 next track, 5 seek backward,
6 seek forward, 7 seek to `seekMs`, 8 skip ad, 9 toggle microphone, 10 toggle camera, 11 hang up.

**seekMs (8 bytes)**: The target position for action 7, or the offset for actions 5 and 6 (0 for the
page's default).

## Environment Messages

Class NOW_BROWSER_ENV_MSG_CLASS_ID (0x2A). The client reports facts about its system that pages can
observe, so a page sees the user's real environment rather than the server's. The server applies
them through emulation of the corresponding web APIs and media queries.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_ENV_UPDATE_MSG](#now_browser_env_update_msg) | C→S |
| 0x02 | [NOW_BROWSER_SENSOR_START_MSG](#now_browser_sensor_start_msg) | S→C |
| 0x03 | [NOW_BROWSER_SENSOR_STOP_MSG](#now_browser_sensor_stop_msg) | S→C |
| 0x04 | [NOW_BROWSER_SENSOR_DATA_MSG](#now_browser_sensor_data_msg) | C→S |

Time zone, keyboard layout and display scale are already carried by RDP and are not repeated here.
Position is carried by MS-RDPEL.

### NOW_BROWSER_ENV_UPDATE_MSG

Sent after the capability exchange with every negotiated property, then whenever a property changes,
with the changed properties.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "properties (variable)"
```

**properties (variable)**: A NOW_BROWSER_LIST of NOW_BROWSER_ENV_PROPERTY, each a property
identifier (2 bytes) followed by a NOW_VARBUF value, so a receiver skips properties it does not know.

| Property | Capability | Value |
|----------|-----------|-------|
| 0x0001 Color scheme | ENV_APPEARANCE | 1 byte: 0 light, 1 dark. |
| 0x0002 Contrast | ENV_APPEARANCE | 1 byte: 0 no preference, 1 more, 2 less, 3 forced colors. |
| 0x0003 Reduced motion | ENV_APPEARANCE | 1 byte: 0 no preference, 1 reduce. |
| 0x0004 Reduced transparency | ENV_APPEARANCE | 1 byte: 0 no preference, 1 reduce. |
| 0x0005 Accent color | ENV_APPEARANCE | 4 bytes: 0xRRGGBBAA. |
| 0x0006 Text scale | ENV_APPEARANCE | 4 bytes: percent, 100 by default. |
| 0x0007 Content languages | ENV_LANGUAGES | NOW_VARSTR: comma-separated BCP 47 tags for `Accept-Language` and `navigator.languages`. |
| 0x0008 Battery | ENV_POWER | 1 byte charging (0 or 1), 1 byte level in percent, 4 bytes seconds until full, 4 bytes seconds until empty; 0xFFFFFFFF when unknown. |
| 0x0009 Network | ENV_NETWORK | 1 byte online, 1 byte type (0 unknown, 1 ethernet, 2 wifi, 3 cellular, 4 none), 1 byte effective type (0 slow-2g, 1 2g, 2 3g, 3 4g), 1 byte save-data, 4 bytes downlink in kbit/s, 4 bytes round-trip time in ms. |
| 0x000A Idle | ENV_IDLE | 1 byte user idle (0 or 1), 1 byte screen locked (0 or 1). |
| 0x000B Screens | ENV_SCREENS | A NOW_BROWSER_RECORD_LIST of screens, each a NOW_BROWSER_RECT in client screen coordinates, a NOW_BROWSER_RECT work area, 4 bytes scale in percent, 1 byte flags (0x01 primary, 0x02 internal, 0x04 holds the RDP window) and a NOW_VARSTR label. |

The server exposes the client's screens to the Window Management API only after the page was granted
that permission, and keeps its desktop layout on MS-RDPEDISP.

### NOW_BROWSER_SENSOR_START_MSG

Asks the client to report a sensor, after a page that was granted motion sensors started using it.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-71: "sensor"
  72-103: "frequency"
```

**sensor (1 byte)**: 0x01 accelerometer, 0x02 linear acceleration, 0x03 gravity, 0x04 gyroscope,
0x05 magnetometer, 0x06 absolute orientation, 0x07 relative orientation, 0x08 ambient light.

**frequency (4 bytes)**: Readings per second the server wants, at most 60.

### NOW_BROWSER_SENSOR_STOP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-71: "sensor"
```

### NOW_BROWSER_SENSOR_DATA_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-71: "sensor"
  72-135: "timestamp"
  136-167: "values (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_SENSOR_UNAVAILABLE (0x0001): the client has no such sensor or
lost it; `values` is empty and the server stops expecting readings.

**timestamp (8 bytes)**: A NOW_BROWSER_TIMESTAMP of the reading.

**values (variable)**: A NOW_BROWSER_LIST of NOW_BROWSER_F64 in the Generic Sensor API's units and
order: x, y, z for motion sensors (m/s², rad/s, µT); a quaternion x, y, z, w for orientation; lux
for ambient light.

## Text Input Messages

Class NOW_BROWSER_TEXT_MSG_CLASS_ID (0x2B). Typing stays on RDP keyboard input. These messages add
what keyboard events cannot express: what kind of field has focus and where, so the client can show
the right on-screen keyboard and its IME candidates next to the caret, and composed text the
client's IME produced.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_TEXT_STATE_MSG](#now_browser_text_state_msg) | S→C |
| 0x02 | [NOW_BROWSER_TEXT_COMPOSITION_MSG](#now_browser_text_composition_msg) | C→S |
| 0x03 | [NOW_BROWSER_TEXT_COMMIT_MSG](#now_browser_text_commit_msg) | C→S |

### NOW_BROWSER_TEXT_STATE_MSG

Reports the focused editable element, or that none has focus.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-127: "context"
  128-159: "focusId"
  160-167: "inputType"
  168-175: "inputMode"
  176-183: "enterKeyHint"
  184-191: "autocapitalize"
  192-319: "caretRect"
  320-447: "fieldRect"
  448-479: "selectionStart"
  480-511: "selectionEnd"
  512-543: "surroundingText (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_TEXT_FOCUSED<br>0x0001 | An editable element has focus. Clear when focus left; the other fields are then zero and the strings empty. |
| NOW_BROWSER_TEXT_MULTILINE<br>0x0002 | The element accepts line breaks. |
| NOW_BROWSER_TEXT_SECRET<br>0x0004 | A password field: the client disables IME, prediction and learning. |
| NOW_BROWSER_TEXT_NO_SPELLCHECK<br>0x0008 | The page turned off spell checking. |
| NOW_BROWSER_TEXT_NO_AUTOCORRECT<br>0x0010 | The page turned off autocorrection. |
| NOW_BROWSER_TEXT_SHOW_KEYBOARD<br>0x0020 | Focus came from a user action, or the page called `navigator.virtualKeyboard.show()`; show the on-screen keyboard. |
| NOW_BROWSER_TEXT_HIDE_KEYBOARD<br>0x0040 | The page asked to hide the on-screen keyboard. |

**context (8 bytes)**: The tab and document.

**focusId (4 bytes)**: A NOW_BROWSER_ID the server assigns each time an editable element gains
focus, so text meant for one field never reaches another field of the same document. Unchanged
while the same element keeps focus; 0 when no element has focus.

**inputType (1 byte)**: 0 text, 1 password, 2 email, 3 number, 4 telephone, 5 URL, 6 search,
7 textarea, 8 content-editable.

**inputMode (1 byte)**: The `inputmode` attribute: 0 none given, 1 none, 2 text, 3 decimal,
4 numeric, 5 tel, 6 search, 7 email, 8 url.

**enterKeyHint (1 byte)**: 0 none given, 1 enter, 2 done, 3 go, 4 next, 5 previous, 6 search, 7 send.

**autocapitalize (1 byte)**: 0 default, 1 none, 2 sentences, 3 words, 4 characters.

**caretRect (16 bytes)**, **fieldRect (16 bytes)**: NOW_BROWSER_RECT values for the caret and the
element.

**selectionStart (4 bytes)**, **selectionEnd (4 bytes)**: The selection in `surroundingText`, in
UTF-16 code units (see [Text Offsets](#text-offsets)), or 0 when `surroundingText` is empty.

**surroundingText (variable)**: A NOW_VARSTR with up to 1 000 characters around the caret, sent only
when NOW_BROWSER_CAP_TEXT_SURROUNDING was negotiated and never for secret fields; otherwise empty.
IMEs use it for context-aware conversion.

### NOW_BROWSER_TEXT_COMPOSITION_MSG

Shows or updates text being composed by the client's IME. The page sees composition events; the
text is not yet committed.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-127: "context"
  128-159: "focusId"
  160-191: "cursor"
  192-223: "text (variable)"
  224-255: "spans (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_TEXT_CANCEL (0x0001): end the composition without committing;
`text` and `spans` are empty.

**focusId (4 bytes)**: The `focusId` of the NOW_BROWSER_TEXT_STATE_MSG the composition is for.

**cursor (4 bytes)**: The caret position in `text`, in UTF-16 code units (see
[Text Offsets](#text-offsets)).

**text (variable)**: A NOW_VARSTR with the composed text.

**spans (variable)**: A NOW_BROWSER_RECORD_LIST of underline spans, each a start and end (4 bytes
each, UTF-16 code units) and a style byte (0 thin, 1 thick for the clause being converted, 2 selected).

### NOW_BROWSER_TEXT_COMMIT_MSG

Inserts text at the caret, replacing any composition, as typing it would. Clients use it for
committed IME text and for on-screen keyboard input that has no key equivalent.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-127: "context"
  128-159: "focusId"
  160-191: "text (variable)"
```

**focusId (4 bytes)**: The `focusId` of the NOW_BROWSER_TEXT_STATE_MSG the text is for.

The server drops a composition or commit whose context or `focusId` no longer has focus, and ends
any composition when focus moves.

## Credential Messages

Class NOW_BROWSER_CRED_MSG_CLASS_ID (0x2C). Lets the client's credential store, such as a password
manager on the client, fill forms in the remote browser and keep what the user submits, and lets
TLS client certificates come from the client's certificate store, smart card or TPM without the
private key leaving the client.

| Value | Message | Direction |
|-------|---------|-----------|
| 0x01 | [NOW_BROWSER_CRED_FORM_MSG](#now_browser_cred_form_msg) | S→C |
| 0x02 | [NOW_BROWSER_CRED_SUGGESTIONS_MSG](#now_browser_cred_suggestions_msg) | C→S |
| 0x03 | [NOW_BROWSER_CRED_FILL_REQ_MSG](#now_browser_cred_fill_req_msg) | S→C |
| 0x04 | [NOW_BROWSER_CRED_FILL_RSP_MSG](#now_browser_cred_fill_rsp_msg) | C→S |
| 0x05 | [NOW_BROWSER_CRED_SAVE_REQ_MSG](#now_browser_cred_save_req_msg) | S→C |
| 0x06 | [NOW_BROWSER_CRED_SAVE_RSP_MSG](#now_browser_cred_save_rsp_msg) | C→S |
| 0x07 | [NOW_BROWSER_CERT_SELECT_REQ_MSG](#now_browser_cert_select_req_msg) | S→C |
| 0x08 | [NOW_BROWSER_CERT_SELECT_RSP_MSG](#now_browser_cert_select_rsp_msg) | C→S |
| 0x09 | [NOW_BROWSER_CERT_SIGN_REQ_MSG](#now_browser_cert_sign_req_msg) | S→C |
| 0x0A | [NOW_BROWSER_CERT_SIGN_RSP_MSG](#now_browser_cert_sign_rsp_msg) | C→S |
| 0x0B | [NOW_BROWSER_CERT_RELEASE_MSG](#now_browser_cert_release_msg) | S→C |

Filling follows the browser's own autofill flow: the server detects a form and tells the client;
the client offers suggestions, which the server shows in its autofill popup (through
[Popup Messages](#popup-messages) when negotiated); when the user picks one, the server asks the
client for the values and fills them. Suggestions carry labels only, so secrets cross the channel
only for the entry the user picked, and only to fill the form they were offered for.

### NOW_BROWSER_CRED_FORM_MSG

Reports a form the server can fill, when a field of it gets focus.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "formId"
  96-159: "context"
  160-167: "formKind"
  168-199: "focusedFieldId"
  200-231: "origin (variable)"
  232-263: "embedderOrigin (variable)"
  264-295: "fields (variable)"
```

**msgFlags (2 bytes)**:

| Flag | Meaning |
|------|---------|
| NOW_BROWSER_CRED_EMBEDDED<br>0x0001 | The form is in an embedded frame; `embedderOrigin` is set. |
| NOW_BROWSER_CRED_NOT_SECURE<br>0x0002 | The frame was not loaded over a secure connection, or the user bypassed a certificate error for it. |

**formId (4 bytes)**: A NOW_BROWSER_ID for the form within its document.

**formKind (1 byte)**: 0x01 sign-in, 0x02 sign-up, 0x03 password change, 0x04 one-time code,
0x05 address, 0x06 payment card.

**focusedFieldId (4 bytes)**: The field that has focus.

**origin (variable)**: The NOW_BROWSER_ORIGIN of the frame holding the form. Clients match stored
credentials against it, never against a URL the page controls.

**embedderOrigin (variable)**: The NOW_BROWSER_ORIGIN of the top-level page when
NOW_BROWSER_CRED_EMBEDDED is set; otherwise both of its strings are empty.

Clients apply the rules browsers apply to their own autofill: they SHOULD NOT suggest payment cards
for a form in a frame of another origin than its top-level page, nor anything for a form flagged
NOW_BROWSER_CRED_NOT_SECURE without warning their user, and they show `embedderOrigin` when they
suggest for an embedded form.

**fields (variable)**: A NOW_BROWSER_RECORD_LIST of fields, each a field identifier (4 bytes), a
field type (2 bytes) and a NOW_VARSTR label as the page shows it. Field types: 0x0001 user name,
0x0002 email, 0x0003 current password, 0x0004 new password, 0x0005 one-time code, 0x0010 full name,
0x0011 given name, 0x0012 family name, 0x0013 organization, 0x0014 street address, 0x0015 city,
0x0016 region, 0x0017 postal code, 0x0018 country, 0x0019 telephone, 0x0020 card holder, 0x0021
card number, 0x0022 card expiry month, 0x0023 card expiry year, 0x0024 card security code, 0xFFFF
unknown.

### NOW_BROWSER_CRED_SUGGESTIONS_MSG

The client's suggestions for a form. Sending none is valid.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "formId"
  96-159: "context"
  160-191: "suggestions (variable)"
```

**suggestions (variable)**: A NOW_BROWSER_RECORD_LIST of suggestions, each a NOW_VARSTR credential
identifier the client chooses (opaque to the server), a NOW_VARSTR label (such as the user name), a
NOW_VARSTR sublabel (such as the store or entry name) and a NOW_BROWSER_IMAGE_REF icon, which is 0
because the client sends no images.

### NOW_BROWSER_CRED_FILL_REQ_MSG

Asks for the values of the suggestion the user picked.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "formId"
  128-191: "context"
  192-223: "credentialId (variable)"
  224-255: "fieldIds (variable)"
```

**fieldIds (variable)**: A NOW_BROWSER_LIST of the field identifiers to fill (4 bytes each).

The client answers only for a `credentialId` it suggested for this `formId` and `context`, and
returns a value only for a field of that form's latest NOW_BROWSER_CRED_FORM_MSG whose type asks for
that value: never a password into a field not typed as a password, nor a card number or security
code into a field not typed as one. Other fields get no value. The client MAY ask its user to unlock
the store or confirm before answering.

### NOW_BROWSER_CRED_FILL_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-159: "values (variable)"
```

**values (variable)**: A NOW_BROWSER_RECORD_LIST of field values, each a field identifier (4 bytes)
and a NOW_VARSTR value. Sensitive.

The server fills the values only if the form's document is still the one in the request.

### NOW_BROWSER_CRED_SAVE_REQ_MSG

Offers to save the user name and password the user submitted in a form. Addresses and payment cards
are filled from the client's store but never saved through this channel.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-159: "context"
  160-191: "origin (variable)"
  192-223: "username (variable)"
  224-255: "password (variable)"
  256-287: "previousUsername (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_CRED_UPDATE (0x0001): the submission changes the password of a
credential the client filled; `previousUsername` names it.

**username (variable)**, **password (variable)**: NOW_VARSTR values. Sensitive.

The client asks its user before storing anything.

### NOW_BROWSER_CRED_SAVE_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-135: "decision"
```

**msgFlags (2 bytes)**: NOW_BROWSER_CRED_NEVER (0x0001): the user asked never to save for this
origin; the server stops offering.

### NOW_BROWSER_CERT_SELECT_REQ_MSG

Asks for a client certificate when a server requests TLS client authentication.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-159: "context"
  160-191: "pageOrigin (variable)"
  192-223: "hostPort (variable)"
  224-255: "authorities (variable)"
  256-287: "algorithms (variable)"
```

**msgFlags (2 bytes)**: NOW_BROWSER_CERT_PROXY (0x0001) for a proxy's request.

**pageOrigin (variable)**: The NOW_BROWSER_ORIGIN of the top-level page of the tab whose connection
asks, so the client can show which site the certificate is for as well as which host; empty strings
when no page asks, such as for a connection the browser made on its own.

**hostPort (variable)**: A NOW_VARSTR `host:port` asking.

**authorities (variable)**: A NOW_BROWSER_LIST of NOW_VARBUF DER-encoded distinguished names of
acceptable issuers; empty for any.

**algorithms (variable)**: A NOW_BROWSER_LIST of TLS SignatureScheme values (2 bytes each) the
connection accepts.

### NOW_BROWSER_CERT_SELECT_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-135: "decision"
  136-167: "keyId"
  168-199: "chain (variable)"
  200-231: "algorithms (variable)"
```

**decision (1 byte)**: ALLOW with a certificate; DENY to continue without one; DISMISS to abort the
connection.

**keyId (4 bytes)**: A client NOW_BROWSER_ID for the certificate's private key.

**chain (variable)**: A NOW_BROWSER_LIST of NOW_VARBUF DER certificates, leaf first.

**algorithms (variable)**: A NOW_BROWSER_LIST of the requested SignatureScheme values the key can
sign with, in the client's preference order.

### NOW_BROWSER_CERT_SIGN_REQ_MSG

Asks the client to sign the TLS handshake with a selected key.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "keyId"
  128-143: "algorithm"
  144-175: "input (variable)"
```

**algorithm (2 bytes)**: A SignatureScheme from the selection answer.

**input (variable)**: A NOW_VARBUF with the data to sign as TLS defines it for the scheme; the
client hashes it as the scheme requires.

The client signs only with a key its user selected in a NOW_BROWSER_CERT_SELECT_RSP_MSG of this
channel, and only with a scheme that answer listed. It cannot check that `input` is a TLS handshake
(see [Security Considerations](#security-considerations)), so it limits how long a selection lasts:
it MAY ask its user for a PIN or consent, at most once per key and host per session unless its key
store or policy demands more, and it MAY refuse further signatures with a key after a number or a
time of its choosing, answering NOW_CODE_ACCESS_DENIED, which makes the server select again.

### NOW_BROWSER_CERT_SIGN_RSP_MSG

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "requestId"
  96-127: "status (variable)"
  128-159: "signature (variable)"
```

### NOW_BROWSER_CERT_RELEASE_MSG

Tells the client the server will not sign with a key again, so it may close its key handle.

```mermaid
packet-beta
  0-31: "msgSize"
  32-39: "msgClass"
  40-47: "msgType"
  48-63: "msgFlags"
  64-95: "keyId"
```

# Behavior

## Capability Negotiation and Fallback

A capability is the client's promise to render an interface and answer for it. The server routes
an interface to the client only when the capability was negotiated; otherwise it handles the
interface as it would without this channel: its own interface drawn in the desktop, its policy
default, or a refusal. In particular, a server that cannot show a tab-modal dialog in the desktop
and has no negotiated capability for it answers the page as though the user dismissed it, so the
page never waits.

The server MAY route only some instances of a capability to the client, for example keep its own
`<select>` popup for a page in a mode the client cannot render.

## Request Life Cycle

Prompts, popups, pickers and every message pair named `*_REQ`/`*_RSP` follow one life cycle:

1. The requester allocates an identifier and sends the request.
2. The answering side sends exactly one answer unless it first receives a cancel for the request.
   Every answer carries a NOW_STATUS except [NOW_BROWSER_POPUP_RSP_MSG](#now_browser_popup_rsp_msg),
   whose NOW_BROWSER_POPUP_CANCELLED flag stands for a failure as well as for the user closing the
   popup. Address bar queries are the other exception: a query gets
   [NOW_BROWSER_OMNIBOX_RESULT_MSG](#now_browser_omnibox_result_msg) messages without a status until
   one carries NOW_BROWSER_OMNIBOX_FINAL, and a newer query ends it without one.
3. The requester MAY cancel at any time before the answer:
   [NOW_BROWSER_PROMPT_REQ_MSG](#now_browser_prompt_req_msg) (`0x22, 0x01`) with
   [NOW_BROWSER_PROMPT_CANCEL_MSG](#now_browser_prompt_cancel_msg),
   [NOW_BROWSER_POPUP_SHOW_MSG](#now_browser_popup_show_msg) (`0x23, 0x01`) with
   [NOW_BROWSER_POPUP_HIDE_MSG](#now_browser_popup_hide_msg),
   [NOW_BROWSER_PICKER_REQ_MSG](#now_browser_picker_req_msg) (`0x24, 0x01`) with
   [NOW_BROWSER_PICKER_CANCEL_MSG](#now_browser_picker_cancel_msg), and every other request
   (including [NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG](#now_browser_site_permissions_req_msg)) with
   [NOW_BROWSER_CANCEL_MSG](#now_browser_cancel_msg). After a cancel, the answering side sends
   nothing for the request, and the requester ignores an answer that crossed the cancel.
4. An answer for an identifier that is not outstanding is ignored.

The server cancels a request whose document navigated away or whose tab closed. Several requests may
be outstanding at once, including several prompts for one tab; the client decides how to present
them, but MUST NOT let one tab's tab-modal prompt block another tab.

Server-side timeouts belong to the server: the client never answers on the server's behalf when a
`timeout` expires; the server sends the cancel.

## Coordinates and Overlays

All rectangles are in remote desktop coordinates: pixels of the desktop the server sends over
RDP, with the origin at its top-left corner, as the latest MS-RDPEDISP layout defines it. With
NOW_BROWSER_CAP_TAB_CLIENT_CHROME, the desktop is the active tab's viewport, so page coordinates and
desktop coordinates differ only by the desktop scale.

A client that shows the desktop scaled or panned maps rectangles the same way it maps the desktop
image, and places popups, tooltips and pickers over the mapped anchor, using the desktop scale
factor RDP negotiated to size their text. A popup MAY extend past the remote desktop onto the
client's screen.

Popup and tooltip anchors are valid when sent. When the page scrolls or the element moves, the
server sends an update or hides the popup; the client does not track page content.

## Channel Loss and Resynchronization

When the channel closes, the server resolves every outstanding request it sent: prompts and pickers
as dismissed, popups as cancelled, fill and signature requests as failed, and transfer streams as
aborted. It then falls back to its own handling until a channel is negotiated again.

After a new capability exchange, the server resends the current state: tab states, indicators,
fullscreen state, media sessions, download states, shown notifications, the focused field, and any
prompt or picker still waiting for an answer. Every NOW_BROWSER_ID in it is fresh, since nothing
from the previous channel is outstanding any more. Notification identifiers are NOW_GUIDs and stay
the same, so the client replaces a notification it still shows instead of showing it twice. The
client discards everything else it held for the previous channel, including cached images.

[NOW_BROWSER_RESYNC_MSG](#now_browser_resync_msg) does not start a new channel: every identifier
stays valid and every outstanding request stays outstanding. The server answers the client's
`NOW_BROWSER_RESYNC_MSG` with a `NOW_BROWSER_RESYNC_MSG` of its own and then resends the current
rendered state with the identifiers it already uses. Messages the server sent before its
`NOW_BROWSER_RESYNC_MSG`, which may arrive after the client asked, still apply to the client's state
as usual.

Resynchronization follows these rules:

- **Image cache ordering**: Both sides treat the image cache as empty starting at the server's
  `NOW_BROWSER_RESYNC_MSG`. The server MUST resend [NOW_BROWSER_IMAGE_PUT_MSG](#now_browser_image_put_msg)
  for every referenced image **before** the state, popup, prompt, notification, or media messages
  that reference it.
- **Complete UI state**: The server resends all current tab states, in-use indicators, fullscreen
  state, non-empty status text ([NOW_BROWSER_TAB_STATUS_TEXT_MSG](#now_browser_tab_status_text_msg)),
  active find results ([NOW_BROWSER_TAB_FIND_RESULT_MSG](#now_browser_tab_find_result_msg)), active
  tooltip ([NOW_BROWSER_TOOLTIP_MSG](#now_browser_tooltip_msg)), media sessions, download states,
  shown notifications, focused text field state, open popups
  ([NOW_BROWSER_POPUP_SHOW_MSG](#now_browser_popup_show_msg)), outstanding prompts
  ([NOW_BROWSER_PROMPT_REQ_MSG](#now_browser_prompt_req_msg)) followed by their current chooser
  items ([NOW_BROWSER_CHOOSER_ITEMS_MSG](#now_browser_chooser_items_msg) with
  `NOW_BROWSER_CHOOSER_REPLACE`) and chooser state
  ([NOW_BROWSER_CHOOSER_STATE_MSG](#now_browser_chooser_state_msg)), and outstanding pickers
  ([NOW_BROWSER_PICKER_REQ_MSG](#now_browser_picker_req_msg)). The client replaces what it holds for
  those identifiers instead of duplicating them.
- **Non-duplication for signing requests**: The server MUST NOT resend in-flight
  [NOW_BROWSER_CERT_SIGN_REQ_MSG](#now_browser_cert_sign_req_msg) requests on resync, because
  private-key signing is non-idempotent and may trigger a hardware PIN prompt. In addition, the
  client ignores a duplicate `requestId` for any request it is already handling.
- **Partial picker file batches**: On resync, the server drops any partially buffered
  [NOW_BROWSER_PICKER_FILES_MSG](#now_browser_picker_files_msg) entries held for pickers that have
  not yet received [NOW_BROWSER_PICKER_RSP_MSG](#now_browser_picker_rsp_msg), and the client does
  not resume a half-sent `NOW_BROWSER_PICKER_FILES_MSG` sequence across a resync.

# Security Considerations

**Enforcement.** The client renders and answers; it never enforces. The server validates every
answer against what it asked: a permission answer may grant only permissions and scopes the request
offered, a popup answer may name only items the popup offered, and a picker answer is checked like
any user-picked file. Server policy that fixes a decision is applied without asking the client.

**Trust in answers.** A client answer carries the authority of the user signed in to the RDP
session, like the user's keyboard input. A deployment that must not let the user grant a permission
sets server policy, not client configuration.

**Spoofing.** Fields marked page-controlled are written by web content. Clients MUST render them as
plain text, never as markup or links, and MUST show them so they cannot pass for the client's own
text or for an origin: the origin is always shown from its NOW_BROWSER_ORIGIN `display` string, in a
position the page's text cannot occupy. Popups and prompts MUST NOT cover the client's own origin or
indicator display. The server truncates page-controlled text to the limits browsers apply: 256
characters for titles and labels, 2 048 for messages and notification bodies, 8 192 for URLs.

**Stale answers.** Requests name their document, and the server cancels them on navigation, so an
answer meant for one page is never applied to the next, even when the answer crosses the
navigation on the wire.

**Sensitive data.** HTTP sign-in answers, credential fill values, credential save requests and
signature inputs and outputs are sensitive. Implementations MUST NOT log them, SHOULD wipe them from
memory once used, and MUST send them only on a channel whose RDP connection is encrypted.

**Keys stay on the client.** Client certificate private keys never cross the channel; only
signatures do, and only with keys the user selected. The client cannot tell a TLS handshake from
other data, and TLS 1.2 signs the handshake without a context string, so a compromised server can
obtain signatures over data of its choice with a selected key until the client stops signing with
it, as smart card redirection allows. Keeping the key on the client prevents its theft, not its use
while selected. Clients bound that use (see
[NOW_BROWSER_CERT_SIGN_REQ_MSG](#now_browser_cert_sign_req_msg)); deployments that cannot accept it
do not negotiate NOW_BROWSER_CAP_CRED_CLIENT_CERT.

**Origins that identify no site.** Opaque and empty origins never key stored choices or credentials
(see [NOW_BROWSER_ORIGIN](#now_browser_origin)), because every sandboxed frame on the web shares
them.

**Files.** Stream delivery gives the server only the files its user picked. Drive delivery names
paths on a drive redirected with MS-RDPEFS, through which the server can reach the whole redirected
drive, not only the picked files; deployments isolating an untrusted browser SHOULD NOT negotiate
NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE. Picked folder entries never lead outside the folder (see
[File answers](#file-answers)).

**Untrusted data on the client.** Images are re-encoded by the server before they reach the client.
Text, device names and realms are untrusted input; clients bound their lengths and render them
without interpretation.

**Launching applications.** External URLs reach the client's applications, so the client asks its
user unless the user chose otherwise for that origin and scheme, and refuses schemes that execute
script, reach local files or have dangerous handlers on its system (see
[NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG](#now_browser_open_external_req_msg)).

**Abuse.** The server limits how often a page can prompt, notify or open pickers, as browsers do:
one JavaScript dialog per tab at a time, prompt embargo after repeated dismissals, and user
activation where the web platform requires it. A client MAY drop notifications or ignore requests
beyond its own limits by answering with NOW_CODE_ACCESS_DENIED.

**Privacy of the environment.** Environment properties are sent only when negotiated, and sensor
readings only between SENSOR_START and SENSOR_STOP, which the server sends only for pages granted the
corresponding permission.

# Implementation Notes

This section is informative.

**Code reuse.** The structures this protocol shares with NOW-PROTO (NOW_HEADER, NOW_VARU32,
NOW_VARSTR, NOW_GUID, NOW_VARBUF, NOW_STATUS and the channel heartbeat and close messages) have one
implementation per language. In Rust, the `now-browser-pdu` crate uses the public `core` module of
`now-proto-pdu`. In .NET, NOW-BROWSER lives in the `Devolutions.NowProto.Browser` namespace of
`Devolutions.NowProto`, whose message interfaces and encodings are internal to that library. The
structures NOW-BROWSER adds (NOW_BROWSER_LIST, NOW_BROWSER_RECT, NOW_BROWSER_F64 and the others)
belong with the browser messages unless NOW-PROTO adopts them.

**Mapping to a Chromium Embedded Framework server.** A server built on CEF finds most entry points
in CEF's handlers:

| Interface | CEF entry point |
|-----------|-----------------|
| Permission prompts | `CefPermissionHandler::OnShowPermissionPrompt`, `OnRequestMediaAccessPermission` |
| JavaScript dialogs | `CefJSDialogHandler::OnJSDialog`, `OnBeforeUnloadDialog` |
| HTTP sign-in | `CefRequestHandler::GetAuthCredentials` |
| Client certificates | `CefRequestHandler::OnSelectClientCertificate`; signing needs a custom `net::SSLPrivateKey` |
| Context menus | `CefContextMenuHandler::RunContextMenu` |
| File pickers | `CefDialogHandler::OnFileDialog` |
| Title, favicon, address, status text, tooltips, fullscreen | `CefDisplayHandler` |
| Find in page | `CefFindHandler` |
| Downloads | `CefDownloadHandler` |
| Media session, notifications, device and capture choosers, `<select>` and date pickers, autofill, FedCM, Web Share | Chromium internals CEF does not expose; they need patches to the runtime, as cef-distro carries for other embedder hooks |

`<select>`, color and date pickers are drawn by Chromium as popup widgets; a server that routes them
to the client must intercept them before they render, rather than translate their pixels.

# Version History
- 1.1
    - Added `NOW_BROWSER_PROMPT_RELOAD` (`0x0010`) on `NOW_BROWSER_PROMPT_REQ_MSG` so leave-page prompts distinguish reloads without parsing localized title text.
    - Added `NOW_BROWSER_RECORD_LIST` framing (`NOW_VARBUF` per structured record element) for all 17 structured element lists so future minor versions can append fields to list elements without breaking peers.
    - Added `NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG` (`0x25, 0x0B`) and `NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG` (`0x25, 0x0C`) for acknowledged commits on writable transfer streams.
    - Clarified `NOW_BROWSER_CANCEL_MSG` scope (excluding only `(0x22, 0x01)`, `(0x23, 0x01)`, and `(0x24, 0x01)`), empty `NOW_BROWSER_TAB_HISTORY_RSP_MSG`, `NOW_BROWSER_RESYNC_MSG` ordering and deduplication, `NOW_BROWSER_TAB_CLOSED_MSG` cleanup, and wire bounds (`PickedFile.name`/`:`, 64 KiB `TransferReadRsp`, `ImagePut` non-zero invariants, and 256 notification actions limit).
- 1.0
    - Initial protocol version.
