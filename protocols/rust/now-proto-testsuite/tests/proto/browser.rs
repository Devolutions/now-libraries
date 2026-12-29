use expect_test::{expect, Expect};
use now_browser_pdu::now_proto_pdu::ironrdp_core::{decode, encode_vec};
use now_browser_pdu::now_proto_pdu::{
    NowChannelCloseMsg, NowChannelHeartbeatMsg, NowMessageClass, NowProtoError, NowStatusError,
};
use now_browser_pdu::*;

fn roundtrip(message: impl Into<NowBrowserMessage>, expected: Expect) -> NowBrowserMessage {
    let message = message.into();
    let encoded = encode_vec(&message).unwrap();
    expected.assert_eq(&format!("{encoded:02X?}"));
    let decoded: NowBrowserMessage = decode(&encoded).unwrap();
    assert_eq!(decoded, message);
    decoded
}

#[test]
fn capset_roundtrip() {
    let mut capset = NowBrowserCapsetMsg::new("ab")
        .with_prompt_caps(NowBrowserPromptCaps::PERMISSION | NowBrowserPromptCaps::JS_DIALOG)
        .with_languages("fr");
    capset.heartbeat_interval = Some(60);
    roundtrip(
        capset,
        expect!["[1F, 00, 00, 00, 20, 01, 01, 00, 01, 00, 00, 00, 3C, 00, 00, 00, 00, 00, 10, 00, 00, 00, 00, 00, 01, 05, 22, 03, 00, 00, 00, 02, 66, 72, 00, 02, 61, 62, 00]"],
    );
}

#[test]
fn capset_negotiation_keeps_shared_capabilities() {
    let client = NowBrowserCapsetMsg::new("client")
        .with_prompt_caps(NowBrowserPromptCaps::PERMISSION | NowBrowserPromptCaps::JS_DIALOG)
        .with_capability(NowBrowserMessageClass::POPUP, 0x1);
    let mut server = NowBrowserCapsetMsg::new("server").with_prompt_caps(NowBrowserPromptCaps::JS_DIALOG);
    server.max_message_size = MIN_MAX_MESSAGE_SIZE;
    let reply = client.negotiate(&server).unwrap();
    assert_eq!(reply.prompt_caps(), NowBrowserPromptCaps::JS_DIALOG);
    assert_eq!(reply.flags(NowBrowserMessageClass::POPUP), 0);
    assert_eq!(reply.max_message_size, MIN_MAX_MESSAGE_SIZE);
    assert!(reply.languages.is_empty());
}

#[test]
fn capset_negotiation_takes_the_smaller_heartbeat_and_minor_version() {
    let mut client = NowBrowserCapsetMsg::new("client");
    client.heartbeat_interval = Some(60);
    client.version_minor = 3;
    let mut server = NowBrowserCapsetMsg::new("server");
    server.heartbeat_interval = Some(300);
    let reply = client.negotiate(&server).unwrap();
    assert_eq!(reply.heartbeat_interval, Some(60));
    assert_eq!(reply.version_minor, NOW_BROWSER_VERSION_MINOR);

    client.heartbeat_interval = None;
    assert_eq!(client.negotiate(&server).unwrap().heartbeat_interval, Some(300));
}

#[test]
fn capset_negotiation_refuses_another_major_version() {
    let mut client = NowBrowserCapsetMsg::new("client");
    client.version_major = 2;
    let server = NowBrowserCapsetMsg::new("server");
    assert_eq!(client.negotiate(&server), Err(NowProtoError::ProtocolVersion));
}

#[test]
fn capset_negotiation_drops_capabilities_missing_their_prerequisites() {
    // Download delivery without transfer push, and notification replies without notifications.
    let client = NowBrowserCapsetMsg::new("client")
        .with_capability(NowBrowserMessageClass::DOWNLOAD, 0x3)
        .with_capability(NowBrowserMessageClass::TRANSFER, 0x1)
        .with_capability(NowBrowserMessageClass::NOTIFICATION, 0x4);
    let server = NowBrowserCapsetMsg::new("server")
        .with_capability(NowBrowserMessageClass::DOWNLOAD, 0x3)
        .with_capability(NowBrowserMessageClass::TRANSFER, 0x5)
        .with_capability(NowBrowserMessageClass::NOTIFICATION, 0x7);
    let reply = client.negotiate(&server).unwrap();
    assert_eq!(reply.flags(NowBrowserMessageClass::DOWNLOAD), 0x1);
    assert_eq!(reply.flags(NowBrowserMessageClass::TRANSFER), 0x1);
    assert_eq!(reply.flags(NowBrowserMessageClass::NOTIFICATION), 0);
}

#[test]
fn capset_negotiation_needs_a_delivery_for_file_pickers() {
    // File open (0x4), folder (0x8), save (0x10) and write (0x4000), with stream delivery (0x1000)
    // over transfer reads (0x1) only: nothing can be written, so save and write go.
    let client = NowBrowserCapsetMsg::new("client")
        .with_capability(NowBrowserMessageClass::PICKER, 0x501C)
        .with_capability(NowBrowserMessageClass::TRANSFER, 0x1);
    let reply = client.negotiate(&client).unwrap();
    assert_eq!(reply.flags(NowBrowserMessageClass::PICKER), 0x100C);

    // Without transfer reads, stream delivery goes, and every picker needing a delivery with it.
    let client = client.with_capability(NowBrowserMessageClass::TRANSFER, 0);
    let reply = client.negotiate(&client).unwrap();
    assert_eq!(reply.flags(NowBrowserMessageClass::PICKER), 0);

    // Drive delivery (0x2000) serves them all.
    let client = client.with_capability(NowBrowserMessageClass::PICKER, 0x601C);
    let reply = client.negotiate(&client).unwrap();
    assert_eq!(reply.flags(NowBrowserMessageClass::PICKER), 0x601C);
}

#[test]
fn capset_reply_check_accepts_the_negotiated_reply_only() {
    let mut client = NowBrowserCapsetMsg::new("client")
        .with_prompt_caps(NowBrowserPromptCaps::PERMISSION | NowBrowserPromptCaps::JS_DIALOG)
        .with_languages("fr");
    client.heartbeat_interval = Some(60);
    let server = NowBrowserCapsetMsg::new("server").with_prompt_caps(NowBrowserPromptCaps::all());
    let reply = client.negotiate(&server).unwrap();
    assert_eq!(client.check_reply(&reply), Ok(()));

    let invalid = [
        reply.clone().with_prompt_caps(NowBrowserPromptCaps::HTTP_AUTH),
        reply.clone().with_languages("en"),
        NowBrowserCapsetMsg {
            max_message_size: DEFAULT_MAX_MESSAGE_SIZE + 1,
            ..reply.clone()
        },
        NowBrowserCapsetMsg {
            heartbeat_interval: Some(61),
            ..reply.clone()
        },
        NowBrowserCapsetMsg {
            heartbeat_interval: None,
            ..reply.clone()
        },
        NowBrowserCapsetMsg {
            version_minor: NOW_BROWSER_VERSION_MINOR + 1,
            ..reply.clone()
        },
        // Notification replies (0x4) without notifications.
        NowBrowserCapsetMsg {
            capabilities: vec![NowBrowserCapability {
                class: NowBrowserMessageClass::NOTIFICATION,
                flags: 0x4,
            }],
            ..reply
        },
    ];
    let client = client.with_capability(NowBrowserMessageClass::NOTIFICATION, 0x4);
    for reply in &invalid {
        assert_eq!(
            client.check_reply(reply),
            Err(NowProtoError::InvalidRequest),
            "{reply:?}"
        );
    }
}

#[test]
fn capset_rejects_a_message_size_below_the_minimum() {
    let mut capset = NowBrowserCapsetMsg::new("");
    capset.max_message_size = MIN_MAX_MESSAGE_SIZE - 1;
    assert!(encode_vec(&NowBrowserMessage::from(capset)).is_err());

    // maxMessageSize is at offset 16, after the header and three fields.
    let mut encoded = encode_vec(&NowBrowserMessage::from(NowBrowserCapsetMsg::new(""))).unwrap();
    encoded[16..20].copy_from_slice(&(MIN_MAX_MESSAGE_SIZE - 1).to_le_bytes());
    assert!(decode::<NowBrowserMessage>(&encoded).is_err());
}

#[test]
fn capset_rejects_a_class_listed_twice() {
    let mut capset = NowBrowserCapsetMsg::new("");
    capset.capabilities = vec![
        NowBrowserCapability {
            class: NowBrowserMessageClass::PROMPT,
            flags: 1,
        },
        NowBrowserCapability {
            class: NowBrowserMessageClass::PROMPT,
            flags: 2,
        },
    ];
    assert!(encode_vec(&NowBrowserMessage::from(capset.clone())).is_err());

    // The second capability's class byte is at offset 32 (after two 1-byte record length prefixes).
    capset.capabilities[1].class = NowBrowserMessageClass::POPUP;
    let mut encoded = encode_vec(&NowBrowserMessage::from(capset)).unwrap();
    assert_eq!(encoded[32], NowBrowserMessageClass::POPUP.0);
    encoded[32] = NowBrowserMessageClass::PROMPT.0;
    assert!(decode::<NowBrowserMessage>(&encoded).is_err());
}

#[test]
fn now_proto_capset_is_rejected() {
    let bytes = [0x00, 0x00, 0x00, 0x00, 0x10, 0x01, 0x00, 0x00];
    assert!(decode::<NowBrowserMessage>(&bytes).is_err());
}

#[test]
fn resync_roundtrip() {
    roundtrip(NowBrowserResyncMsg, expect!["[00, 00, 00, 00, 20, 02, 00, 00]"]);
}

#[test]
fn permission_prompt_roundtrip() {
    let request = NowBrowserPromptReqMsg::new(
        7,
        NowBrowserContext {
            tab_id: 1,
            document_id: 2,
        },
        NowBrowserOrigin::new("https://a.b", "a.b"),
        "",
        NowBrowserPromptPayload::Permission {
            scopes: NowBrowserScope::ONCE | NowBrowserScope::PERSISTENT,
            permissions: vec![NowBrowserPermissionRequest {
                permission: NowBrowserPermission::CLIPBOARD,
                optional: false,
                label: "c".to_owned(),
                detail: String::new(),
            }],
        },
    )
    .with_flags(NowBrowserPromptFlags::USER_GESTURE);
    let decoded = roundtrip(
        request,
        expect!["[3A, 00, 00, 00, 22, 01, 01, 00, 07, 00, 00, 00, 01, 00, 00, 00, 02, 00, 00, 00, 01, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 00, 00, 0F, 05, 00, 00, 00, 01, 09, 06, 00, 00, 00, 01, 63, 00, 00, 00]"],
    );
    let NowBrowserMessage::PromptReq(request) = decoded else {
        panic!("expected a prompt request")
    };
    assert_eq!(request.kind(), NowBrowserPromptKind::PERMISSION);
}

#[test]
fn js_prompt_answer_roundtrip() {
    let request = NowBrowserPromptReqMsg::new(
        3,
        NowBrowserContext::default(),
        NowBrowserOrigin::default(),
        "t",
        NowBrowserPromptPayload::JsDialog {
            dialog: NowBrowserJsDialog::Prompt,
            message: "Name?".to_owned(),
            default_value: "x".to_owned(),
        },
    );
    let NowBrowserMessage::PromptReq(request) = roundtrip(
        request,
        expect!["[28, 00, 00, 00, 22, 01, 00, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 04, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 74, 00, 0A, 05, 4E, 61, 6D, 65, 3F, 00, 01, 78, 00]"],
    ) else {
        panic!("expected a prompt request")
    };
    let answer = NowBrowserPromptAnswer::Text("Ada".to_owned());
    let response = NowBrowserPromptRspMsg::new(3, NowBrowserDecision::Allow, &answer).unwrap();
    let NowBrowserMessage::PromptRsp(response) = roundtrip(
        response,
        expect!["[15, 00, 00, 00, 22, 02, 00, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 05, 03, 41, 64, 61, 00]"],
    ) else {
        panic!("expected a prompt response")
    };
    assert_eq!(response.answer(request.kind()).unwrap(), answer);
}

#[test]
fn permission_answer_roundtrip() {
    let answer = NowBrowserPromptAnswer::Permission {
        scope: NowBrowserScope::ONCE,
        answers: vec![NowBrowserDecision::Deny],
    };
    let response = NowBrowserPromptRspMsg::new(9, NowBrowserDecision::Deny, &answer)
        .unwrap()
        .with_suppress(true);
    let NowBrowserMessage::PromptRsp(response) = roundtrip(
        response,
        expect!["[16, 00, 00, 00, 22, 02, 01, 00, 09, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 02, 06, 01, 00, 00, 00, 01, 02]"],
    ) else {
        panic!("expected a prompt response")
    };
    assert!(response.suppress());
    assert_eq!(response.answer(NowBrowserPromptKind::PERMISSION).unwrap(), answer);
}

#[test]
fn allowed_answers_missing_their_payload_are_rejected() {
    let empty = NowBrowserPromptRspMsg::new(1, NowBrowserDecision::Allow, &NowBrowserPromptAnswer::None).unwrap();
    assert!(empty.answer(NowBrowserPromptKind::PERMISSION).is_err());
    assert!(empty.answer(NowBrowserPromptKind::JS_PROMPT).is_err());
    assert!(empty.answer(NowBrowserPromptKind::HTTP_AUTH).is_err());
    assert_eq!(
        empty.answer(NowBrowserPromptKind::JS_CONFIRM).unwrap(),
        NowBrowserPromptAnswer::None
    );

    let denied = NowBrowserPromptRspMsg::new(1, NowBrowserDecision::Deny, &NowBrowserPromptAnswer::None).unwrap();
    assert_eq!(
        denied.answer(NowBrowserPromptKind::JS_PROMPT).unwrap(),
        NowBrowserPromptAnswer::None
    );
    assert!(denied.answer(NowBrowserPromptKind::PERMISSION).is_err());
}

#[test]
fn chooser_and_account_answers_roundtrip() {
    let answer = NowBrowserPromptAnswer::Chooser {
        items: vec![0x10, 0x20],
        flags: 0x01,
    };
    let response = NowBrowserPromptRspMsg::new(2, NowBrowserDecision::Allow, &answer).unwrap();
    let NowBrowserMessage::PromptRsp(response) = roundtrip(response, expect!["[1A, 00, 00, 00, 22, 02, 00, 00, 02, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 0A, 02, 10, 00, 00, 00, 20, 00, 00, 00, 01]"]) else {
        panic!("expected a prompt response")
    };
    assert_eq!(response.answer(NowBrowserPromptKind::CHOOSER).unwrap(), answer);

    let answer = NowBrowserPromptAnswer::Account("acct".to_owned());
    let response = NowBrowserPromptRspMsg::new(2, NowBrowserDecision::Allow, &answer).unwrap();
    assert_eq!(response.answer(NowBrowserPromptKind::IDENTITY).unwrap(), answer);

    let empty = NowBrowserPromptRspMsg::new(2, NowBrowserDecision::Allow, &NowBrowserPromptAnswer::None).unwrap();
    assert!(empty.answer(NowBrowserPromptKind::CHOOSER).is_err());
    assert!(empty.answer(NowBrowserPromptKind::IDENTITY).is_err());
}

#[test]
fn answers_skip_what_they_do_not_know() {
    // Bytes after the JavaScript prompt's text, as a newer minor version may append.
    let payload = [0x01, b'a', 0x00, 0xFF];
    assert_eq!(
        NowBrowserPromptAnswer::decode(NowBrowserPromptKind::JS_PROMPT, NowBrowserDecision::Allow, &payload).unwrap(),
        NowBrowserPromptAnswer::Text("a".to_owned())
    );
    // A payload where the kind defines none.
    assert_eq!(
        NowBrowserPromptAnswer::decode(NowBrowserPromptKind::JS_PROMPT, NowBrowserDecision::Deny, &payload).unwrap(),
        NowBrowserPromptAnswer::None
    );
    // A kind this crate does not know keeps its payload.
    assert_eq!(
        NowBrowserPromptAnswer::decode(NowBrowserPromptKind(0x0100), NowBrowserDecision::Allow, &payload).unwrap(),
        NowBrowserPromptAnswer::Other(payload.to_vec())
    );
}

#[test]
fn permission_scope_keeps_unknown_flags() {
    let scope = NowBrowserScope::from_bits_retain(0x8);
    let answer = NowBrowserPromptAnswer::Permission {
        scope,
        answers: vec![NowBrowserDecision::Allow],
    };
    let response = NowBrowserPromptRspMsg::new(1, NowBrowserDecision::Allow, &answer).unwrap();
    assert_eq!(response.answer(NowBrowserPromptKind::PERMISSION).unwrap(), answer);
}

#[test]
fn request_payload_is_length_prefixed() {
    // A newer minor version's field after the payload, and one appended inside it.
    let request = NowBrowserPromptReqMsg::new(
        3,
        NowBrowserContext::default(),
        NowBrowserOrigin::default(),
        "",
        NowBrowserPromptPayload::JsDialog {
            dialog: NowBrowserJsDialog::Alert,
            message: "m".to_owned(),
            default_value: String::new(),
        },
    );
    let mut encoded = encode_vec(&NowBrowserMessage::from(request.clone())).unwrap();
    let payload_len_at = encoded.len() - 6;
    assert_eq!(encoded[payload_len_at], 5);
    encoded[payload_len_at] = 6;
    encoded.extend_from_slice(&[0xEE, 0xFF]);
    encoded[0] += 2;
    let decoded: NowBrowserMessage = decode(&encoded).unwrap();
    assert_eq!(decoded, NowBrowserMessage::PromptReq(request));
}

#[test]
fn strings_with_a_null_character_are_rejected() {
    let request = NowBrowserPromptReqMsg::new(
        3,
        NowBrowserContext::default(),
        NowBrowserOrigin::default(),
        "a\0b",
        NowBrowserPromptPayload::Other {
            kind: NowBrowserPromptKind::APP_INSTALL,
            payload: Vec::new(),
        },
    );
    assert!(encode_vec(&NowBrowserMessage::from(request)).is_err());

    let request = NowBrowserPromptReqMsg::new(
        3,
        NowBrowserContext::default(),
        NowBrowserOrigin::default(),
        "a?b",
        NowBrowserPromptPayload::Other {
            kind: NowBrowserPromptKind::APP_INSTALL,
            payload: Vec::new(),
        },
    );
    let encoded = encode_vec(&NowBrowserMessage::from(request)).unwrap();
    let question_mark = encoded.iter().position(|&byte| byte == b'?').unwrap();

    let mut interior_null = encoded.clone();
    interior_null[question_mark] = 0;
    assert!(decode::<NowBrowserMessage>(&interior_null).is_err());

    // The title's terminator follows "b".
    let mut bad_terminator = encoded;
    bad_terminator[question_mark + 2] = b'!';
    assert!(decode::<NowBrowserMessage>(&bad_terminator).is_err());
}

#[test]
fn opaque_and_empty_origins_identify_no_site() {
    assert!(NowBrowserOrigin::new("https://a.b", "a.b").identifies_site());
    let opaque = NowBrowserOrigin::new(NowBrowserOrigin::OPAQUE, "");
    assert!(opaque.is_opaque());
    assert!(!opaque.identifies_site());
    assert!(!NowBrowserOrigin::default().identifies_site());
}

#[test]
fn close_keeps_its_status_message() {
    let error = NowStatusError::new_proto(NowProtoError::InvalidRequest)
        .with_message("bad")
        .unwrap();
    let close = NowChannelCloseMsg::from_error(error.clone()).unwrap();
    let NowBrowserMessage::Close(close) = roundtrip(
        close,
        expect!["[0D, 00, 00, 00, 10, 03, 00, 00, 03, 00, 01, 00, 02, 00, 00, 00, 03, 62, 61, 64, 00]"],
    ) else {
        panic!("expected a close")
    };
    assert_eq!(close.to_result(), Err(error));
}

#[test]
fn error_response_reads_as_dismissed() {
    let response = NowBrowserPromptRspMsg::from_error(4, NowProtoError::NotImplemented);
    let decoded = roundtrip(
        response,
        expect!["[10, 00, 00, 00, 22, 02, 00, 00, 04, 00, 00, 00, 01, 00, 01, 00, 07, 00, 00, 00, 00, 00, 00, 00]"],
    );
    let NowBrowserMessage::PromptRsp(response) = decoded else {
        panic!("expected a prompt response")
    };
    assert!(response.to_result().is_err());
    assert_eq!(response.decision(), NowBrowserDecision::Dismiss);
    assert_eq!(
        response.answer(NowBrowserPromptKind::PERMISSION).unwrap(),
        NowBrowserPromptAnswer::None
    );
}

#[test]
fn cancel_and_reused_channel_messages_roundtrip() {
    roundtrip(
        NowBrowserPromptCancelMsg {
            request_id: 5,
            reason: NowBrowserCancelReason::NAVIGATION,
        },
        expect!["[05, 00, 00, 00, 22, 03, 00, 00, 05, 00, 00, 00, 01]"],
    );
    roundtrip(
        NowChannelHeartbeatMsg::default(),
        expect!["[00, 00, 00, 00, 10, 02, 00, 00]"],
    );
    roundtrip(
        NowChannelCloseMsg::from_error(NowProtoError::ProtocolVersion).unwrap(),
        expect!["[0A, 00, 00, 00, 10, 03, 00, 00, 01, 00, 01, 00, 08, 00, 00, 00, 00, 00]"],
    );
}

#[test]
fn generic_cancel_roundtrip() {
    roundtrip(
        NowBrowserCancelMsg {
            request_class: NowBrowserMessageClass::CRED,
            request_kind: 0x03,
            request_id: 0x8000_0001,
            reason: NowBrowserCancelReason::NAVIGATION,
        },
        expect!["[07, 00, 00, 00, 20, 03, 00, 00, 2C, 03, 01, 00, 00, 80, 01]"],
    );
}

#[test]
fn unknown_class_is_kept_as_encoded() {
    let bytes = [0x02, 0x00, 0x00, 0x00, 0x2D, 0x01, 0x00, 0x00, 0xAA, 0xBB];
    let decoded: NowBrowserMessage = decode(&bytes).unwrap();
    assert_eq!(
        decoded,
        NowBrowserMessage::Unknown {
            class: NowMessageClass(0x2D),
            kind: 1,
            flags: 0,
            body: vec![0xAA, 0xBB],
        }
    );
    assert_eq!(encode_vec(&decoded).unwrap(), bytes);
}

#[test]
fn truncated_message_is_rejected() {
    let bytes = [0x05, 0x00, 0x00, 0x00, 0x22, 0x03, 0x00, 0x00, 0x05];
    assert!(decode::<NowBrowserMessage>(&bytes).is_err());
}

fn tab_state() -> NowBrowserTabStateMsg {
    let mut state = NowBrowserTabStateMsg::new(NowBrowserContext {
        tab_id: 3,
        document_id: 7,
    });
    state.state = NowBrowserTabFlags::ACTIVE | NowBrowserTabFlags::CAN_GO_BACK;
    state.index = 1;
    state.load_progress = 1000;
    state.security = NowBrowserSecurity::SECURE;
    state.title = "T".to_owned();
    state.url = "a.b".to_owned();
    state.origin = NowBrowserOrigin::new("https://a.b", "a.b");
    state
}

#[test]
fn tab_state_roundtrip() {
    roundtrip(
        tab_state(),
        expect!["[41, 00, 00, 00, 21, 01, 00, 00, 03, 00, 00, 00, 07, 00, 00, 00, FF, 01, 00, 00, 05, 00, 00, 00, 01, 00, 00, 00, 00, 00, 00, 00, E8, 03, 00, 00, 64, 00, 00, 00, 01, 00, 00, 00, 00, 01, 54, 00, 03, 61, 2E, 62, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00]"],
    );
}

#[test]
fn tab_state_names_only_the_fields_that_changed() {
    let previous = tab_state();
    let mut next = previous.clone();
    // oracle: the spec's `changed` table pairs each field with one flag; url and origin share one.
    assert_eq!(next.changes_since(&previous), NowBrowserTabChanged::empty());
    next.title = "U".to_owned();
    next.origin = NowBrowserOrigin::new("https://c.d", "c.d");
    next.state.remove(NowBrowserTabFlags::ACTIVE);
    next.context.document_id = 8;
    // mutant: comparing origin under TITLE, or ignoring document_id, fails here.
    assert_eq!(
        next.changes_since(&previous),
        NowBrowserTabChanged::TITLE
            | NowBrowserTabChanged::URL
            | NowBrowserTabChanged::STATE
            | NowBrowserTabChanged::DOCUMENT
    );
}

#[test]
fn tab_state_skips_fields_a_newer_version_appends() {
    let mut encoded = encode_vec(&NowBrowserMessage::from(tab_state())).unwrap();
    encoded.extend_from_slice(&[0xAA, 0xBB]);
    encoded[0] += 2;
    let decoded: NowBrowserMessage = decode(&encoded).unwrap();
    assert_eq!(decoded, NowBrowserMessage::TabState(tab_state()));
}

#[test]
fn truncated_tab_state_is_rejected() {
    let encoded = encode_vec(&NowBrowserMessage::from(tab_state())).unwrap();
    let mut truncated = encoded[..encoded.len() - 1].to_vec();
    truncated[0] -= 1;
    assert!(decode::<NowBrowserMessage>(&truncated).is_err());
}

#[test]
fn tab_closed_roundtrip() {
    roundtrip(
        NowBrowserTabClosedMsg { tab_id: 3 },
        expect!["[04, 00, 00, 00, 21, 02, 00, 00, 03, 00, 00, 00]"],
    );
}

#[test]
fn tab_command_roundtrip() {
    roundtrip(
        NowBrowserTabCommandMsg::new(3, NowBrowserTabCommand::NAVIGATE)
            .with_value(NowBrowserTabCommandMsg::DISPOSITION_FOREGROUND_TAB)
            .with_text("a.b"),
        expect!["[0F, 00, 00, 00, 21, 03, 00, 00, 03, 00, 00, 00, 01, 00, 01, 00, 00, 00, 03, 61, 2E, 62, 00]"],
    );
}

#[test]
fn unknown_tab_command_is_decoded_for_the_server_to_ignore() {
    let bytes = [
        0x0C, 0x00, 0x00, 0x00, 0x21, 0x03, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x34, 0x12, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00,
    ];
    let decoded: NowBrowserMessage = decode(&bytes).unwrap();
    let NowBrowserMessage::TabCommand(command) = decoded else {
        panic!("not a tab command: {decoded:?}");
    };
    assert_eq!(command.command, NowBrowserTabCommand(0x1234));
}

#[test]
fn capset_negotiation_grants_client_chrome_only_when_both_sides_set_it() {
    let client =
        NowBrowserCapsetMsg::new("client").with_tab_caps(NowBrowserTabCaps::CLIENT_CHROME | NowBrowserTabCaps::STATE);
    let server = NowBrowserCapsetMsg::new("server").with_tab_caps(NowBrowserTabCaps::STATE);
    assert_eq!(client.negotiate(&server).unwrap().tab_caps(), NowBrowserTabCaps::STATE);
    let server = server.with_tab_caps(NowBrowserTabCaps::all());
    let reply = client.negotiate(&server).unwrap();
    assert_eq!(
        reply.tab_caps(),
        NowBrowserTabCaps::CLIENT_CHROME | NowBrowserTabCaps::STATE
    );
    client.check_reply(&reply).unwrap();
}

#[test]
fn find_command_carries_its_flags_in_value() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_COMMAND_MSG
    // command 0x0010, value 0x1 forward | 0x2 match case = 0x3, text "a".
    roundtrip(
        NowBrowserTabCommandMsg::new(3, NowBrowserTabCommand::FIND)
            .with_value(NowBrowserTabCommandMsg::FIND_FORWARD | NowBrowserTabCommandMsg::FIND_MATCH_CASE)
            .with_text("a"),
        expect!["[0D, 00, 00, 00, 21, 03, 00, 00, 03, 00, 00, 00, 10, 00, 03, 00, 00, 00, 01, 61, 00]"],
    );
    assert_eq!(NowBrowserTabCommandMsg::FIND_NEXT, 0x4);
}

#[test]
fn tab_status_text_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_STATUS_TEXT_MSG
    // tabId 3, text "a.b".
    roundtrip(
        NowBrowserTabStatusTextMsg::new(3, "a.b"),
        expect!["[09, 00, 00, 00, 21, 06, 00, 00, 03, 00, 00, 00, 03, 61, 2E, 62, 00]"],
    );
}

fn find_result() -> NowBrowserTabFindResultMsg {
    NowBrowserTabFindResultMsg::new(3, 5, 2, NowBrowserRect::new(-1, 20, 30, 40)).with_final(true)
}

#[test]
fn tab_find_result_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_FIND_RESULT_MSG
    // msgFlags FINAL; tabId 3, matches 5, activeOrdinal 2, activeRect x -1 (signed), y 20, 30 x 40.
    let decoded = roundtrip(
        find_result(),
        expect!["[1C, 00, 00, 00, 21, 07, 01, 00, 03, 00, 00, 00, 05, 00, 00, 00, 02, 00, 00, 00, FF, FF, FF, FF, 14, 00, 00, 00, 1E, 00, 00, 00, 28, 00, 00, 00]"],
    );
    let NowBrowserMessage::TabFindResult(result) = decoded else {
        panic!("expected a find result")
    };
    assert!(result.is_final);
    assert_eq!(result.active_rect.x, -1);
}

#[test]
fn truncated_tab_find_result_is_rejected() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_RECT
    // The rectangle is 16 bytes; one short of it cannot be decoded.
    let encoded = encode_vec(&NowBrowserMessage::from(find_result())).unwrap();
    let mut truncated = encoded[..encoded.len() - 1].to_vec();
    truncated[0] -= 1;
    assert!(decode::<NowBrowserMessage>(&truncated).is_err());
}

#[test]
fn tab_history_request_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_REQ_MSG
    // requestId 0x80000001 (client-allocated), tabId 3.
    roundtrip(
        NowBrowserTabHistoryReqMsg::new(0x8000_0001, 3),
        expect!["[08, 00, 00, 00, 21, 08, 00, 00, 01, 00, 00, 80, 03, 00, 00, 00]"],
    );
}

fn history() -> NowBrowserTabHistoryRspMsg {
    NowBrowserTabHistoryRspMsg::new(
        0x8000_0001,
        1,
        vec![
            NowBrowserHistoryEntry::new(0, "A", "a.b"),
            NowBrowserHistoryEntry::new(9, "B", "c.d"),
        ],
    )
    .unwrap()
}

#[test]
fn tab_history_response_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_RSP_MSG
    // requestId, a 10-byte success NOW_STATUS, currentIndex 1, two entries of icon, title and URL.
    let decoded = roundtrip(
        history(),
        expect!["[2D, 00, 00, 00, 21, 09, 00, 00, 01, 00, 00, 80, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 00, 00, 00, 02, 0C, 00, 00, 00, 00, 01, 41, 00, 03, 61, 2E, 62, 00, 0C, 09, 00, 00, 00, 01, 42, 00, 03, 63, 2E, 64, 00]"],
    );
    let NowBrowserMessage::TabHistoryRsp(response) = decoded else {
        panic!("expected a history response")
    };
    assert_eq!(response.to_result(), Ok(()));
    assert_eq!(
        response.current_entry(),
        Some(&NowBrowserHistoryEntry::new(9, "B", "c.d"))
    );
}

#[test]
fn tab_history_error_response_carries_no_history() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_RSP_MSG
    // An error NOW_STATUS (NOW_CODE_NOT_FOUND, 0x0004), currentIndex 0, no entries.
    let response = NowBrowserTabHistoryRspMsg::from_error(0x8000_0001, NowProtoError::NotFound);
    let NowBrowserMessage::TabHistoryRsp(response) = roundtrip(
        response,
        expect!["[13, 00, 00, 00, 21, 09, 00, 00, 01, 00, 00, 80, 01, 00, 01, 00, 04, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00]"],
    ) else {
        panic!("expected a history response")
    };
    assert!(response.to_result().is_err());
    assert!(response.entries().is_empty());
    assert_eq!(response.current_entry(), None);

    // The receiver ignores the history of an error answer, so a non-zero index (at offset 22) does
    // not make it malformed.
    let mut encoded = encode_vec(&NowBrowserMessage::from(response.clone())).unwrap();
    encoded[22] = 5;
    assert_eq!(
        decode::<NowBrowserMessage>(&encoded).unwrap(),
        NowBrowserMessage::TabHistoryRsp(response)
    );
}

#[test]
fn tab_history_current_index_must_name_an_entry() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_HISTORY_RSP_MSG
    // Empty history is allowed on success; non-empty history requires currentIndex < entries.len().
    let empty = NowBrowserTabHistoryRspMsg::new(1, 0, Vec::new()).unwrap();
    assert!(empty.entries().is_empty());
    assert_eq!(empty.current_entry(), None);
    let empty_bytes = encode_vec(&NowBrowserMessage::from(empty.clone())).unwrap();
    assert_eq!(
        decode::<NowBrowserMessage>(&empty_bytes).unwrap(),
        NowBrowserMessage::TabHistoryRsp(empty)
    );

    assert!(NowBrowserTabHistoryRspMsg::new(1, 2, vec![NowBrowserHistoryEntry::default(); 2]).is_err());

    // currentIndex is at offset 22, after the header, the request identifier and the status.
    let mut encoded = encode_vec(&NowBrowserMessage::from(history())).unwrap();
    assert_eq!(encoded[22], 1);
    encoded[22] = 2;
    assert!(decode::<NowBrowserMessage>(&encoded).is_err());
}

fn download_state() -> NowBrowserDownloadStateMsg {
    let mut state = NowBrowserDownloadStateMsg::new(0x10, "f.zip", NowBrowserOrigin::new("https://a.b", "a.b"));
    state.tab_id = 3;
    state.state = NowBrowserDownloadState::WAITING;
    state.danger = NowBrowserDownloadDanger::DANGEROUS_FILE_TYPE;
    state.received = 0x0102;
    state.danger_text = "!".to_owned();
    state
}

#[test]
fn download_state_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_STATE_MSG
    // downloadId 0x10, tabId 3, state 5 (waiting), danger 1 (dangerous file type), received 0x102,
    // total unknown (all ones), streamId 0, fileName "f.zip", origin, dangerText "!".
    let decoded = roundtrip(
        download_state(),
        expect!["[3A, 00, 00, 00, 26, 01, 00, 00, 10, 00, 00, 00, 03, 00, 00, 00, 05, 01, 02, 01, 00, 00, 00, 00, 00, 00, FF, FF, FF, FF, FF, FF, FF, FF, 00, 00, 00, 00, 05, 66, 2E, 7A, 69, 70, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 01, 21, 00]"],
    );
    let NowBrowserMessage::DownloadState(state) = decoded else {
        panic!("expected a download state")
    };
    assert_eq!(state.known_total(), None);
}

#[test]
fn download_total_is_known_unless_all_ones() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_STATE_MSG
    let mut state = download_state();
    state.total = 0xFFFF_FFFF_FFFF_FFFE;
    assert_eq!(state.known_total(), Some(0xFFFF_FFFF_FFFF_FFFE));
    state.total = 0;
    assert_eq!(state.known_total(), Some(0));
}

#[test]
fn download_action_and_removed_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_ACTION_MSG
    // downloadId 0x10, action 5 (deliver).
    roundtrip(
        NowBrowserDownloadActionMsg::new(0x10, NowBrowserDownloadAction::DELIVER),
        expect!["[05, 00, 00, 00, 26, 02, 00, 00, 10, 00, 00, 00, 05]"],
    );
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_DOWNLOAD_REMOVED_MSG
    roundtrip(
        NowBrowserDownloadRemovedMsg { download_id: 0x10 },
        expect!["[04, 00, 00, 00, 26, 03, 00, 00, 10, 00, 00, 00]"],
    );
}

#[test]
fn capset_negotiation_delivers_downloads_only_with_transfer_push() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Capability Dependencies
    let client = NowBrowserCapsetMsg::new("client")
        .with_download_caps(NowBrowserDownloadCaps::all())
        .with_capability(NowBrowserMessageClass::TRANSFER, 0x4);
    let server = NowBrowserCapsetMsg::new("server").with_download_caps(NowBrowserDownloadCaps::all());
    assert_eq!(
        client.negotiate(&server).unwrap().download_caps(),
        NowBrowserDownloadCaps::STATE | NowBrowserDownloadCaps::DANGER
    );

    let server = server.with_capability(NowBrowserMessageClass::TRANSFER, 0x4);
    let reply = client.negotiate(&server).unwrap();
    assert_eq!(reply.download_caps(), NowBrowserDownloadCaps::all());
    client.check_reply(&reply).unwrap();
}

fn tab_context() -> NowBrowserContext {
    NowBrowserContext {
        tab_id: 3,
        document_id: 7,
    }
}

#[test]
fn tab_indicators_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_INDICATORS_MSG
    // context tab 3, document 7; inUse camera 0x1 | microphone 0x2 | captured by another page 0x100;
    // origin "https://a.b", displayed "a.b".
    let decoded = roundtrip(
        NowBrowserTabIndicatorsMsg::new(
            tab_context(),
            NowBrowserIndicators::CAMERA | NowBrowserIndicators::MICROPHONE | NowBrowserIndicators::CAPTURED,
            NowBrowserOrigin::new("https://a.b", "a.b"),
        ),
        expect!["[1E, 00, 00, 00, 21, 04, 00, 00, 03, 00, 00, 00, 07, 00, 00, 00, 03, 01, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00]"],
    );
    let NowBrowserMessage::TabIndicators(indicators) = decoded else {
        panic!("expected tab indicators")
    };
    assert!(indicators.in_use.contains(NowBrowserIndicators::CAPTURED));
}

#[test]
fn tab_indicators_define_nine_resources() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_INDICATORS_MSG
    // Camera 0x1 through "captured by another page" 0x100.
    assert_eq!(NowBrowserIndicators::all().bits(), 0x1FF);
    assert_eq!(NowBrowserIndicators::SCREEN_CAPTURE.bits(), 0x4);
    assert_eq!(NowBrowserIndicators::LOCATION.bits(), 0x8);
    assert_eq!(NowBrowserIndicators::DEVICE.bits(), 0x10);
    assert_eq!(NowBrowserIndicators::POINTER_LOCK.bits(), 0x20);
    assert_eq!(NowBrowserIndicators::KEYBOARD_LOCK.bits(), 0x40);
    assert_eq!(NowBrowserIndicators::MIDI.bits(), 0x80);
}

#[test]
fn tab_fullscreen_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_FULLSCREEN_MSG
    // msgFlags ENTERED 0x0001 | KEYBOARD_LOCK 0x0002; context tab 3, document 7; origin.
    let decoded = roundtrip(
        NowBrowserTabFullscreenMsg::new(
            tab_context(),
            NowBrowserFullscreenFlags::ENTERED | NowBrowserFullscreenFlags::KEYBOARD_LOCK,
            NowBrowserOrigin::new("https://a.b", "a.b"),
        ),
        expect!["[1A, 00, 00, 00, 21, 05, 03, 00, 03, 00, 00, 00, 07, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00]"],
    );
    let NowBrowserMessage::TabFullscreen(fullscreen) = decoded else {
        panic!("expected a fullscreen message")
    };
    assert!(fullscreen.flags.contains(NowBrowserFullscreenFlags::ENTERED));
}

#[test]
fn tab_fullscreen_exit_clears_entered() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_TAB_FULLSCREEN_MSG
    // ENTERED is clear on exit: msgFlags 0; an empty origin is two empty NOW_VARSTRs.
    roundtrip(
        NowBrowserTabFullscreenMsg::new(
            tab_context(),
            NowBrowserFullscreenFlags::empty(),
            NowBrowserOrigin::default(),
        ),
        expect!["[0C, 00, 00, 00, 21, 05, 00, 00, 03, 00, 00, 00, 07, 00, 00, 00, 00, 00, 00, 00]"],
    );
}

#[test]
fn omnibox_query_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_QUERY_MSG
    // requestId 0x80000002 (client-allocated), tabId 3, cursor 2, text "ab".
    roundtrip(
        NowBrowserOmniboxQueryMsg::new(0x8000_0002, 3, 2, "ab"),
        expect!["[10, 00, 00, 00, 21, 0A, 00, 00, 02, 00, 00, 80, 03, 00, 00, 00, 02, 00, 00, 00, 02, 61, 62, 00]"],
    );
}

fn omnibox_result() -> NowBrowserOmniboxResultMsg {
    NowBrowserOmniboxResultMsg::new(
        0x8000_0002,
        ".b",
        vec![NowBrowserOmniboxSuggestion::new(
            NowBrowserOmniboxKind::SEARCH,
            9,
            "ab",
            "S",
            "ab",
        )],
    )
    .with_final(true)
}

#[test]
fn omnibox_result_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_RESULT_MSG
    // msgFlags FINAL; requestId 0x80000002, inlineCompletion ".b", one suggestion: kind 3 (search),
    // icon 9, contents "ab", description "S", navigateText "ab".
    let decoded = roundtrip(
        omnibox_result(),
        expect!["[1A, 00, 00, 00, 21, 0B, 01, 00, 02, 00, 00, 80, 02, 2E, 62, 00, 01, 10, 03, 09, 00, 00, 00, 02, 61, 62, 00, 01, 53, 00, 02, 61, 62, 00]"],
    );
    let NowBrowserMessage::OmniboxResult(result) = decoded else {
        panic!("expected an omnibox result")
    };
    assert!(result.is_final);
    assert_eq!(result.suggestions[0].kind, NowBrowserOmniboxKind::SEARCH);
}

#[test]
fn omnibox_result_keeps_unknown_kinds() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_RESULT_MSG
    // kind is at offset 18, after the header, requestId, inlineCompletion, the list count, and the record length.
    let mut encoded = encode_vec(&NowBrowserMessage::from(omnibox_result())).unwrap();
    assert_eq!(encoded[18], 3);
    encoded[18] = 0x42;
    let NowBrowserMessage::OmniboxResult(result) = decode::<NowBrowserMessage>(&encoded).unwrap() else {
        panic!("expected an omnibox result")
    };
    assert_eq!(result.suggestions[0].kind, NowBrowserOmniboxKind(0x42));
}

#[test]
fn truncated_omnibox_result_is_rejected() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_OMNIBOX_RESULT_MSG
    // The list announces one suggestion; without its last byte it cannot be decoded.
    let encoded = encode_vec(&NowBrowserMessage::from(omnibox_result())).unwrap();
    let mut truncated = encoded[..encoded.len() - 1].to_vec();
    truncated[0] -= 1;
    assert!(decode::<NowBrowserMessage>(&truncated).is_err());
}

#[test]
fn prompt_credentials_debug_redacts_password() {
    let answer = NowBrowserPromptAnswer::Credentials {
        username: "ada".to_owned(),
        password: "super-secret-password".to_owned(),
    };
    let debug = format!("{answer:?}");
    assert!(debug.contains("ada"), "{debug}");
    assert!(!debug.contains("super-secret-password"), "{debug}");

    let rsp = NowBrowserPromptRspMsg::new(7, NowBrowserDecision::Allow, &answer).unwrap();
    let rsp_debug = format!("{rsp:?}");
    assert!(!rsp_debug.contains("super-secret-password"), "{rsp_debug}");
}

#[test]
fn prompt_leave_page_reload_flag_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_PROMPT_REQ_MSG
    let req = NowBrowserPromptReqMsg::new(
        7,
        NowBrowserContext {
            tab_id: 1,
            document_id: 2,
        },
        NowBrowserOrigin::new("https://a.b", "a.b"),
        "Reload",
        NowBrowserPromptPayload::JsDialog {
            dialog: NowBrowserJsDialog::LeavePage,
            message: String::new(),
            default_value: String::new(),
        },
    )
    .with_flags(NowBrowserPromptFlags::TAB_MODAL | NowBrowserPromptFlags::RELOAD);
    roundtrip(req, expect!["[35, 00, 00, 00, 22, 01, 14, 00, 07, 00, 00, 00, 01, 00, 00, 00, 02, 00, 00, 00, 05, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 06, 52, 65, 6C, 6F, 61, 64, 00, 04, 00, 00, 00, 00]"]);
}

#[test]
fn site_permissions_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG
    roundtrip(
        NowBrowserSitePermissionsReqMsg::new(0x8000_0001, "https://a.b"),
        expect!["[11, 00, 00, 00, 22, 07, 00, 00, 01, 00, 00, 80, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00]"],
    );
    roundtrip(
        NowBrowserSitePermissionsRspMsg::new(
            0x8000_0001,
            vec![NowBrowserSitePermissionEntry::new(
                NowBrowserOrigin::new("https://a.b", "a.b"),
                NowBrowserPermission::CAMERA,
                NowBrowserSitePermissionSetting::ALLOW,
                NowBrowserSitePermissionFlags::POLICY,
                "Camera",
            )],
        ),
        expect!["[2E, 00, 00, 00, 22, 08, 00, 00, 01, 00, 00, 80, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 1E, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 03, 00, 01, 01, 06, 43, 61, 6D, 65, 72, 61, 00]"],
    );
    roundtrip(
        NowBrowserSitePermissionSetMsg::new(
            "https://a.b",
            NowBrowserPermission::CAMERA,
            NowBrowserSitePermissionSetting::BLOCK,
        )
        .unwrap(),
        expect!["[10, 00, 00, 00, 22, 09, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 00, 02]"],
    );
    assert!(NowBrowserSitePermissionSetMsg::new(
        "",
        NowBrowserPermission::CAMERA,
        NowBrowserSitePermissionSetting::ALLOW
    )
    .is_err());
    assert!(NowBrowserSitePermissionSetMsg::new(
        NowBrowserOrigin::OPAQUE,
        NowBrowserPermission::CAMERA,
        NowBrowserSitePermissionSetting::ALLOW
    )
    .is_err());
}

#[test]
fn popup_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Popup Messages
    let item = NowBrowserPopupItem {
        item_id: 10,
        parent_id: 0,
        item_type: NowBrowserPopupItemType::COMMAND,
        flags: NowBrowserPopupItemFlags::ENABLED,
        icon: 0,
        label: "Copy".to_owned(),
        sublabel: String::new(),
        accelerator: "Ctrl+C".to_owned(),
    };
    roundtrip(
        NowBrowserPopupShowMsg::new(
            1,
            NowBrowserContext { tab_id: 3, document_id: 4 },
            NowBrowserPopupKind::CONTEXT_MENU,
            NowBrowserPopupKeyboard::CAPTURE,
            NowBrowserRect::new(10, 20, 0, 0),
            vec![item.clone()],
        ),
        expect!["[46, 00, 00, 00, 23, 01, 00, 00, 01, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 01, 00, 0A, 00, 00, 00, 14, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 1E, 0A, 00, 00, 00, 00, 00, 00, 00, 00, 01, 00, 00, 00, 00, 04, 43, 6F, 70, 79, 00, 00, 00, 06, 43, 74, 72, 6C, 2B, 43, 00]"],
    );
    roundtrip(
        NowBrowserPopupUpdateMsg::new(1, NowBrowserRect::new(10, 20, 0, 0), 10, vec![item]),
        expect!["[38, 00, 00, 00, 23, 02, 00, 00, 01, 00, 00, 00, 0A, 00, 00, 00, 14, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 0A, 00, 00, 00, 01, 1E, 0A, 00, 00, 00, 00, 00, 00, 00, 00, 01, 00, 00, 00, 00, 04, 43, 6F, 70, 79, 00, 00, 00, 06, 43, 74, 72, 6C, 2B, 43, 00]"],
    );
    roundtrip(
        NowBrowserPopupHideMsg { popup_id: 1 },
        expect!["[04, 00, 00, 00, 23, 03, 00, 00, 01, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserPopupRspMsg::selected(1, vec![10]),
        expect!["[09, 00, 00, 00, 23, 04, 00, 00, 01, 00, 00, 00, 01, 0A, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserPopupRspMsg::cancelled(1),
        expect!["[05, 00, 00, 00, 23, 04, 01, 00, 01, 00, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserPopupEventMsg::new(1, NowBrowserPopupEventKind::HIGHLIGHTED, 10),
        expect!["[09, 00, 00, 00, 23, 05, 00, 00, 01, 00, 00, 00, 00, 0A, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserTooltipMsg::new(3, NowBrowserRect::new(5, 6, 7, 8), "Tip"),
        expect!["[19, 00, 00, 00, 23, 06, 00, 00, 03, 00, 00, 00, 05, 00, 00, 00, 06, 00, 00, 00, 07, 00, 00, 00, 08, 00, 00, 00, 03, 54, 69, 70, 00]"],
    );
}

#[test]
fn transfer_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Transfer Messages
    roundtrip(
        NowBrowserTransferOpenMsg::new(
            1,
            NowBrowserTransferPurpose::DOWNLOAD,
            NowBrowserTransferAccess::PUSH,
            1024,
            "a.bin",
            "application/octet-stream",
        ),
        expect!["[2F, 00, 00, 00, 25, 01, 00, 00, 01, 00, 00, 00, 03, 04, 00, 04, 00, 00, 00, 00, 00, 00, 05, 61, 2E, 62, 69, 6E, 00, 18, 61, 70, 70, 6C, 69, 63, 61, 74, 69, 6F, 6E, 2F, 6F, 63, 74, 65, 74, 2D, 73, 74, 72, 65, 61, 6D, 00]"],
    );
    roundtrip(NowBrowserTransferReadReqMsg::new(2, 1, 0, 4096), expect!["[14, 00, 00, 00, 25, 02, 00, 00, 02, 00, 00, 00, 01, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 10, 00, 00]"]);
    roundtrip(
        NowBrowserTransferReadRspMsg::new(2, vec![1, 2, 3], true),
        expect![
            "[12, 00, 00, 00, 25, 03, 01, 00, 02, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 03, 01, 02, 03]"
        ],
    );
    roundtrip(
        NowBrowserTransferWriteReqMsg::new(3, 1, 64, vec![4, 5]).with_truncate(true),
        expect!["[13, 00, 00, 00, 25, 04, 01, 00, 03, 00, 00, 00, 01, 00, 00, 00, 40, 00, 00, 00, 00, 00, 00, 00, 02, 04, 05]"],
    );
    roundtrip(
        NowBrowserTransferWriteRspMsg::new(3),
        expect!["[0E, 00, 00, 00, 25, 05, 00, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserTransferPushMsg::new(1, vec![6, 7], true),
        expect!["[07, 00, 00, 00, 25, 06, 01, 00, 01, 00, 00, 00, 02, 06, 07]"],
    );
    roundtrip(
        NowBrowserTransferCreditMsg::new(1, 65_536),
        expect!["[08, 00, 00, 00, 25, 07, 00, 00, 01, 00, 00, 00, 00, 00, 01, 00]"],
    );
    roundtrip(
        NowBrowserTransferCloseMsg::new(1, true),
        expect!["[0E, 00, 00, 00, 25, 08, 01, 00, 01, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserImagePutMsg::new(9, 16, 16, 100, vec![0x89, 0x50, 0x4E, 0x47]),
        expect!["[11, 00, 00, 00, 25, 09, 00, 00, 09, 00, 00, 00, 10, 00, 10, 00, 64, 00, 00, 00, 04, 89, 50, 4E, 47]"],
    );
    roundtrip(
        NowBrowserImageDeleteMsg { image_id: 9 },
        expect!["[04, 00, 00, 00, 25, 0A, 00, 00, 09, 00, 00, 00]"],
    );
    assert!(encode_vec(&NowBrowserMessage::from(NowBrowserImagePutMsg::new(
        1,
        MAX_IMAGE_DIMENSION + 1,
        16,
        100,
        vec![],
    )))
    .is_err());
    assert!(encode_vec(&NowBrowserMessage::from(NowBrowserTransferReadReqMsg::new(
        1,
        1,
        0,
        MAX_TRANSFER_CHUNK_SIZE + 1,
    )))
    .is_err());
}

#[test]
fn handoff_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Handoff Messages
    roundtrip(
        NowBrowserOpenExternalReqMsg::new(
            1,
            NowBrowserContext { tab_id: 3, document_id: 4 },
            NowBrowserExternalKind::EXTERNAL_PROTOCOL,
            NowBrowserOrigin::new("https://a.b", "a.b"),
            "mailto:a@b",
        )
        .with_user_gesture(true),
        expect!["[2B, 00, 00, 00, 28, 01, 01, 00, 01, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 01, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 0A, 6D, 61, 69, 6C, 74, 6F, 3A, 61, 40, 62, 00]"],
    );
    roundtrip(
        NowBrowserOpenExternalRspMsg::new(1, NowBrowserDecision::Allow),
        expect!["[0F, 00, 00, 00, 28, 02, 00, 00, 01, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01]"],
    );
    roundtrip(
        NowBrowserShareReqMsg::new(
            2,
            NowBrowserContext { tab_id: 3, document_id: 4 },
            NowBrowserOrigin::new("https://a.b", "a.b"),
            "T",
            "B",
            "https://a.b",
            vec![5],
        ),
        expect!["[36, 00, 00, 00, 28, 03, 00, 00, 02, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 01, 54, 00, 01, 42, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 01, 05, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserShareRspMsg::new(2, NowBrowserDecision::Dismiss),
        expect!["[0F, 00, 00, 00, 28, 04, 00, 00, 02, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserOpenUrlMsg::new(1, "https://a.b"),
        expect!["[0E, 00, 00, 00, 28, 05, 00, 00, 01, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00]"],
    );
}

#[test]
fn env_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Environment Messages
    roundtrip(
        NowBrowserEnvUpdateMsg::new(vec![
            NowBrowserEnvProperty::color_scheme(NowBrowserColorScheme::DARK),
            NowBrowserEnvProperty::content_languages("fr-CA,en").unwrap(),
        ]),
        expect![
            "[12, 00, 00, 00, 2A, 01, 00, 00, 02, 01, 00, 01, 01, 07, 00, 0A, 08, 66, 72, 2D, 43, 41, 2C, 65, 6E, 00]"
        ],
    );
    roundtrip(
        NowBrowserSensorStartMsg::new(NowBrowserSensorKind::AMBIENT_LIGHT, 10),
        expect!["[05, 00, 00, 00, 2A, 02, 00, 00, 08, 0A, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserSensorStopMsg {
            sensor: NowBrowserSensorKind::AMBIENT_LIGHT,
        },
        expect!["[01, 00, 00, 00, 2A, 03, 00, 00, 08]"],
    );
    roundtrip(
        NowBrowserSensorDataMsg::new(
            NowBrowserSensorKind::AMBIENT_LIGHT,
            1_700_000_000_000,
            vec![NowBrowserF64::new(42.5).unwrap()],
        ),
        expect![
            "[12, 00, 00, 00, 2A, 04, 00, 00, 08, 00, 68, E5, CF, 8B, 01, 00, 00, 01, 00, 00, 00, 00, 00, 40, 45, 40]"
        ],
    );
    assert!(NowBrowserF64::new(f64::NAN).is_none());
    assert!(NowBrowserF64::new(f64::INFINITY).is_none());
    assert!(encode_vec(&NowBrowserMessage::from(NowBrowserSensorStartMsg::new(
        NowBrowserSensorKind::AMBIENT_LIGHT,
        61,
    )))
    .is_err());
}

#[test]
fn picker_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Picker Messages
    let ctx = NowBrowserContext {
        tab_id: 3,
        document_id: 4,
    };
    let origin = NowBrowserOrigin::new("https://a.b", "a.b");

    roundtrip(
        NowBrowserPickerReqMsg::new(
            1,
            ctx,
            NowBrowserRect::new(10, 20, 30, 40),
            origin.clone(),
            NowBrowserPickerReqPayload::Color {
                current: 0x1122_33FF,
                suggested: vec![0xFF00_00FF],
            },
        ),
        expect!["[39, 00, 00, 00, 24, 01, 00, 00, 01, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 01, 0A, 00, 00, 00, 14, 00, 00, 00, 1E, 00, 00, 00, 28, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 09, FF, 33, 22, 11, 01, FF, 00, 00, FF]"],
    );
    roundtrip(
        NowBrowserPickerReqMsg::new(
            2,
            ctx,
            NowBrowserRect::default(),
            origin,
            NowBrowserPickerReqPayload::FileOpen(NowBrowserFileRequest {
                flags: NowBrowserFileRequestFlags::MULTIPLE | NowBrowserFileRequestFlags::DELIVER_STREAM,
                start_in: NowBrowserStartIn::DOCUMENTS,
                accept: vec![NowBrowserFileFilter::new("Images", ".png")],
                suggested_name: String::new(),
                title: "Open".to_owned(),
            }),
        ),
        expect!["[4A, 00, 00, 00, 24, 01, 00, 00, 02, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 1A, 09, 01, 01, 0E, 06, 49, 6D, 61, 67, 65, 73, 00, 04, 2E, 70, 6E, 67, 00, 00, 00, 04, 4F, 70, 65, 6E, 00]"],
    );

    let mut picked = NowBrowserPickedFile::via_stream(0x8000_0001, "a.png", 128, 1_700_000_000_000);
    picked.relative_path = "dir/a.png".to_owned();
    picked.media_type = "image/png".to_owned();
    let rsp = NowBrowserPickerRspMsg::new(
        2,
        NowBrowserDecision::Allow,
        &NowBrowserPickerAnswer::Files(vec![picked.clone()]),
    )
    .unwrap();
    let decoded = roundtrip(rsp, expect!["[4B, 00, 00, 00, 24, 02, 00, 00, 02, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 3B, 01, 39, 01, 00, 80, 00, 00, 00, 00, 00, 00, 00, 00, 68, E5, CF, 8B, 01, 00, 00, 01, 00, 00, 80, 00, 00, 00, 00, 05, 61, 2E, 70, 6E, 67, 00, 09, 64, 69, 72, 2F, 61, 2E, 70, 6E, 67, 00, 09, 69, 6D, 61, 67, 65, 2F, 70, 6E, 67, 00, 00, 00]"]);
    let NowBrowserMessage::PickerRsp(decoded_rsp) = decoded else {
        panic!("expected PickerRsp");
    };
    assert_eq!(
        decoded_rsp.answer(NowBrowserPickerKind::FILE_OPEN).unwrap(),
        NowBrowserPickerAnswer::Files(vec![picked.clone()])
    );

    roundtrip(NowBrowserPickerFilesMsg::new(2, vec![picked]), expect!["[3F, 00, 00, 00, 24, 04, 00, 00, 02, 00, 00, 00, 01, 39, 01, 00, 80, 00, 00, 00, 00, 00, 00, 00, 00, 68, E5, CF, 8B, 01, 00, 00, 01, 00, 00, 80, 00, 00, 00, 00, 05, 61, 2E, 70, 6E, 67, 00, 09, 64, 69, 72, 2F, 61, 2E, 70, 6E, 67, 00, 09, 69, 6D, 61, 67, 65, 2F, 70, 6E, 67, 00, 00, 00]"]);
    roundtrip(
        NowBrowserPickerCancelMsg {
            picker_id: 2,
            reason: NowBrowserCancelReason::NAVIGATION,
        },
        expect!["[05, 00, 00, 00, 24, 03, 00, 00, 02, 00, 00, 00, 01]"],
    );

    assert!(NowBrowserPickedFile::is_valid_relative_path(""));
    assert!(NowBrowserPickedFile::is_valid_relative_path("dir/sub/file.txt"));
    assert!(!NowBrowserPickedFile::is_valid_relative_path("../secret"));
    assert!(!NowBrowserPickedFile::is_valid_relative_path("dir\\file.txt"));
    assert!(!NowBrowserPickedFile::is_valid_relative_path("/leading"));
    assert!(!NowBrowserPickedFile::is_valid_relative_path("dir//file"));
    let mut bad_file = NowBrowserPickedFile::via_stream(1, "x", 0, 0);
    bad_file.relative_path = "../escape".to_owned();
    assert!(encode_vec(&NowBrowserMessage::from(NowBrowserPickerFilesMsg::new(
        1,
        vec![bad_file]
    )))
    .is_err());
}

#[test]
fn notification_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Notification Messages
    let id = now_proto_pdu::NowGuid::new(now_proto_pdu::Uuid::from_u128(0x00112233_4455_6677_8899_aabbccddeeff));
    let mut show = NowBrowserNotificationShowMsg::new(id, 3, NowBrowserOrigin::new("https://a.b", "a.b"), "Hi", "Msg");
    show.flags = NowBrowserNotificationFlags::REQUIRE_INTERACTION | NowBrowserNotificationFlags::SILENT;
    show.timestamp = 1_700_000_000_000;
    show.icon = 5;
    show.lang = "en".to_owned();
    show.actions = vec![
        NowBrowserNotificationAction::button("Open", 0),
        NowBrowserNotificationAction::text_reply("Reply", "Type...", 0),
    ];
    roundtrip(show, expect!["[82, 00, 00, 00, 27, 01, 03, 00, 24, 30, 30, 31, 31, 32, 32, 33, 33, 2D, 34, 34, 35, 35, 2D, 36, 36, 37, 37, 2D, 38, 38, 39, 39, 2D, 61, 61, 62, 62, 63, 63, 64, 64, 65, 65, 66, 66, 00, 03, 00, 00, 00, 00, 68, E5, CF, 8B, 01, 00, 00, 05, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 02, 48, 69, 00, 03, 4D, 73, 67, 00, 02, 65, 6E, 00, 02, 0D, 00, 00, 00, 00, 00, 04, 4F, 70, 65, 6E, 00, 00, 00, 15, 01, 00, 00, 00, 00, 05, 52, 65, 70, 6C, 79, 00, 07, 54, 79, 70, 65, 2E, 2E, 2E, 00]"]);
    roundtrip(NowBrowserNotificationCloseMsg { notification_id: id }, expect!["[26, 00, 00, 00, 27, 02, 00, 00, 24, 30, 30, 31, 31, 32, 32, 33, 33, 2D, 34, 34, 35, 35, 2D, 36, 36, 37, 37, 2D, 38, 38, 39, 39, 2D, 61, 61, 62, 62, 63, 63, 64, 64, 65, 65, 66, 66, 00]"]);
    let mut ev = NowBrowserNotificationEventMsg::new(id, NowBrowserNotificationEventKind::REPLY_SENT);
    ev.action_index = 1;
    ev.reply = "OK".to_owned();
    roundtrip(ev, expect!["[2C, 00, 00, 00, 27, 03, 00, 00, 24, 30, 30, 31, 31, 32, 32, 33, 33, 2D, 34, 34, 35, 35, 2D, 36, 36, 37, 37, 2D, 38, 38, 39, 39, 2D, 61, 61, 62, 62, 63, 63, 64, 64, 65, 65, 66, 66, 00, 03, 01, 02, 4F, 4B, 00]"]);
}

#[test]
fn media_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Media Messages
    let mut session = NowBrowserMediaSessionMsg::new(3, NowBrowserPlaybackState::PLAYING);
    session.actions =
        NowBrowserMediaActionMask::PLAY | NowBrowserMediaActionMask::PAUSE | NowBrowserMediaActionMask::SEEK_TO;
    session.duration_ms = 180_000;
    session.position_ms = 30_000;
    session.rate = NowBrowserF64::new(1.5).unwrap();
    session.artwork = 9;
    session.title = "Song".to_owned();
    session.artist = "Art".to_owned();
    session.album = "Alb".to_owned();
    roundtrip(session, expect!["[35, 00, 00, 00, 29, 01, 00, 00, 03, 00, 00, 00, 02, 83, 00, 00, 00, 20, BF, 02, 00, 00, 00, 00, 00, 30, 75, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, F8, 3F, 09, 00, 00, 00, 04, 53, 6F, 6E, 67, 00, 03, 41, 72, 74, 00, 03, 41, 6C, 62, 00]"]);
    roundtrip(
        NowBrowserMediaClearedMsg { tab_id: 3 },
        expect!["[04, 00, 00, 00, 29, 02, 00, 00, 03, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserMediaActionMsg::new(3, NowBrowserMediaAction::SEEK_TO, 45_000),
        expect!["[0D, 00, 00, 00, 29, 03, 00, 00, 03, 00, 00, 00, 07, C8, AF, 00, 00, 00, 00, 00, 00]"],
    );
}

#[test]
fn text_input_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Text Input Messages
    let ctx = NowBrowserContext {
        tab_id: 3,
        document_id: 4,
    };
    let state = NowBrowserTextStateMsg {
        flags: NowBrowserTextFlags::FOCUSED | NowBrowserTextFlags::SHOW_KEYBOARD,
        context: ctx,
        focus_id: 7,
        input_type: NowBrowserInputType::EMAIL,
        input_mode: NowBrowserInputMode::EMAIL,
        enter_key_hint: NowBrowserEnterKeyHint::SEND,
        autocapitalize: NowBrowserAutocapitalize::NONE,
        caret_rect: NowBrowserRect::new(10, 20, 2, 16),
        field_rect: NowBrowserRect::new(8, 18, 200, 24),
        selection_start: 1,
        selection_end: 3,
        surrounding_text: "a@b".to_owned(),
    };
    roundtrip(state, expect!["[3D, 00, 00, 00, 2B, 01, 21, 00, 03, 00, 00, 00, 04, 00, 00, 00, 07, 00, 00, 00, 02, 07, 07, 01, 0A, 00, 00, 00, 14, 00, 00, 00, 02, 00, 00, 00, 10, 00, 00, 00, 08, 00, 00, 00, 12, 00, 00, 00, C8, 00, 00, 00, 18, 00, 00, 00, 01, 00, 00, 00, 03, 00, 00, 00, 03, 61, 40, 62, 00]"]);
    roundtrip(
        NowBrowserTextCompositionMsg::update(
            ctx,
            7,
            2,
            "ni",
            vec![NowBrowserCompositionSpan::new(0, 2, NowBrowserUnderlineStyle::THICK)],
        ),
        expect!["[1F, 00, 00, 00, 2B, 02, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 07, 00, 00, 00, 02, 00, 00, 00, 02, 6E, 69, 00, 01, 09, 00, 00, 00, 00, 02, 00, 00, 00, 01]"],
    );
    roundtrip(
        NowBrowserTextCommitMsg::new(ctx, 7, "ok"),
        expect!["[10, 00, 00, 00, 2B, 03, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 07, 00, 00, 00, 02, 6F, 6B, 00]"],
    );
}

#[test]
fn credential_messages_roundtrip_and_redact_secrets() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Credential Messages
    let ctx = NowBrowserContext {
        tab_id: 3,
        document_id: 4,
    };
    let origin = NowBrowserOrigin::new("https://a.b", "a.b");

    let mut form = NowBrowserCredFormMsg::new(
        1,
        ctx,
        NowBrowserCredFormKind::SIGN_IN,
        10,
        origin.clone(),
        vec![
            NowBrowserCredField::new(10, NowBrowserCredFieldType::USERNAME, "User"),
            NowBrowserCredField::new(11, NowBrowserCredFieldType::CURRENT_PASSWORD, "Pass"),
        ],
    );
    form.flags = NowBrowserCredFormFlags::NOT_SECURE;
    roundtrip(form, expect!["[42, 00, 00, 00, 2C, 01, 02, 00, 01, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 01, 0A, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 02, 0C, 0A, 00, 00, 00, 01, 00, 04, 55, 73, 65, 72, 00, 0C, 0B, 00, 00, 00, 03, 00, 04, 50, 61, 73, 73, 00]"]);

    roundtrip(
        NowBrowserCredSuggestionsMsg::new(
            1,
            ctx,
            vec![NowBrowserCredSuggestion::new("c1", "ada", "Vault")],
        ),
        expect!["[22, 00, 00, 00, 2C, 02, 00, 00, 01, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 01, 14, 02, 63, 31, 00, 03, 61, 64, 61, 00, 05, 56, 61, 75, 6C, 74, 00, 00, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserCredFillReqMsg::new(2, 1, ctx, "c1", vec![10, 11]),
        expect!["[1D, 00, 00, 00, 2C, 03, 00, 00, 02, 00, 00, 00, 01, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 02, 63, 31, 00, 02, 0A, 00, 00, 00, 0B, 00, 00, 00]"],
    );

    let fill_rsp = NowBrowserCredFillRspMsg::new(
        2,
        vec![
            NowBrowserCredFieldValue::new(10, "ada"),
            NowBrowserCredFieldValue::new(11, "secret-value"),
        ],
    );
    let fill_debug = format!("{fill_rsp:?}");
    assert!(!fill_debug.contains("secret-value"), "{fill_debug}");
    let val_debug = format!("{:?}", fill_rsp.values()[1]);
    assert!(!val_debug.contains("secret-value"), "{val_debug}");
    roundtrip(fill_rsp, expect!["[2C, 00, 00, 00, 2C, 04, 00, 00, 02, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 02, 09, 0A, 00, 00, 00, 03, 61, 64, 61, 00, 12, 0B, 00, 00, 00, 0C, 73, 65, 63, 72, 65, 74, 2D, 76, 61, 6C, 75, 65, 00]"]);

    let mut save_req = NowBrowserCredSaveReqMsg::new(3, ctx, origin.clone(), "ada", "new-secret");
    save_req.update = true;
    save_req.previous_username = "ada-old".to_owned();
    let save_debug = format!("{save_req:?}");
    assert!(!save_debug.contains("new-secret"), "{save_debug}");
    roundtrip(save_req, expect!["[38, 00, 00, 00, 2C, 05, 01, 00, 03, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 03, 61, 64, 61, 00, 0A, 6E, 65, 77, 2D, 73, 65, 63, 72, 65, 74, 00, 07, 61, 64, 61, 2D, 6F, 6C, 64, 00]"]);

    roundtrip(
        NowBrowserCredSaveRspMsg::new(3, NowBrowserDecision::Deny, true),
        expect!["[0F, 00, 00, 00, 2C, 06, 01, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 02]"],
    );

    roundtrip(
        NowBrowserCertSelectReqMsg::new(
            4,
            ctx,
            origin,
            "a.b:443",
            vec![vec![0x30, 0x00]],
            vec![0x0403, 0x0804],
        ),
        expect!["[30, 00, 00, 00, 2C, 07, 00, 00, 04, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 07, 61, 2E, 62, 3A, 34, 34, 33, 00, 01, 02, 30, 00, 02, 03, 04, 04, 08]"],
    );
    roundtrip(
        NowBrowserCertSelectRspMsg::new(
            4,
            NowBrowserDecision::Allow,
            0x8000_0005,
            vec![vec![0x30, 0x02, 0x05, 0x00]],
            vec![0x0403],
        ),
        expect!["[1C, 00, 00, 00, 2C, 08, 00, 00, 04, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 05, 00, 00, 80, 01, 04, 30, 02, 05, 00, 01, 03, 04]"],
    );
    roundtrip(
        NowBrowserCertSignReqMsg::new(5, 0x8000_0005, 0x0403, vec![0xDE, 0xAD]),
        expect!["[0D, 00, 00, 00, 2C, 09, 00, 00, 05, 00, 00, 00, 05, 00, 00, 80, 03, 04, 02, DE, AD]"],
    );
    roundtrip(
        NowBrowserCertSignRspMsg::new(5, vec![0xBE, 0xEF]),
        expect!["[11, 00, 00, 00, 2C, 0A, 00, 00, 05, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 02, BE, EF]"],
    );
    roundtrip(
        NowBrowserCertReleaseMsg { key_id: 0x8000_0005 },
        expect!["[04, 00, 00, 00, 2C, 0B, 00, 00, 05, 00, 00, 80]"],
    );
}

#[test]
fn prompt_chooser_identity_app_install_and_chooser_messages_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §Choosers, §Identity accounts, §App installation
    let ctx = NowBrowserContext {
        tab_id: 3,
        document_id: 4,
    };
    let origin = NowBrowserOrigin::new("https://a.b", "a.b");

    roundtrip(
        NowBrowserPromptReqMsg::new(
            10,
            ctx,
            origin.clone(),
            "Pick",
            NowBrowserPromptPayload::Chooser {
                chooser: NowBrowserChooserKind::CAPTURE,
                flags: NowBrowserChooserFlags::RESCAN | NowBrowserChooserFlags::AUDIO,
                message: "Share".to_owned(),
            },
        ),
        expect!["[38, 00, 00, 00, 22, 01, 00, 00, 0A, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 08, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 04, 50, 69, 63, 6B, 00, 09, 05, 06, 05, 53, 68, 61, 72, 65, 00]"],
    );
    roundtrip(
        NowBrowserPromptReqMsg::new(
            11,
            ctx,
            origin.clone(),
            "Sign in",
            NowBrowserPromptPayload::Identity {
                provider: NowBrowserOrigin::new("https://idp.test", "idp.test"),
                accounts: vec![NowBrowserIdentityAccount::new(
                    "acc1",
                    "Ada",
                    "ada@idp.test",
                    5,
                    NowBrowserIdentityAccountFlags::RETURNING,
                )],
            },
        ),
        expect!["[6E, 00, 00, 00, 22, 01, 00, 00, 0B, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 09, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 07, 53, 69, 67, 6E, 20, 69, 6E, 00, 3C, 10, 68, 74, 74, 70, 73, 3A, 2F, 2F, 69, 64, 70, 2E, 74, 65, 73, 74, 00, 08, 69, 64, 70, 2E, 74, 65, 73, 74, 00, 01, 1E, 04, 61, 63, 63, 31, 00, 03, 41, 64, 61, 00, 0C, 61, 64, 61, 40, 69, 64, 70, 2E, 74, 65, 73, 74, 00, 05, 00, 00, 00, 01]"],
    );
    roundtrip(
        NowBrowserPromptReqMsg::new(
            12,
            ctx,
            origin,
            "Install",
            NowBrowserPromptPayload::AppInstall {
                name: "App".to_owned(),
                start_url: "https://a.b/".to_owned(),
                icon: 6,
            },
        ),
        expect!["[49, 00, 00, 00, 22, 01, 00, 00, 0C, 00, 00, 00, 03, 00, 00, 00, 04, 00, 00, 00, 0A, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 07, 49, 6E, 73, 74, 61, 6C, 6C, 00, 17, 03, 41, 70, 70, 00, 0C, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 2F, 00, 06, 00, 00, 00]"],
    );

    let mut item = NowBrowserChooserItem::upsert(1, "Screen 1", "1920x1080");
    item.flags = NowBrowserChooserItemFlags::SCREEN;
    item.image = 8;
    roundtrip(
        NowBrowserChooserItemsMsg::new(10, true, vec![item, NowBrowserChooserItem::remove(2)]),
        expect!["[36, 00, 00, 00, 22, 04, 01, 00, 0A, 00, 00, 00, 02, 20, 01, 00, 00, 00, 00, 08, FF, 08, 00, 00, 00, 08, 53, 63, 72, 65, 65, 6E, 20, 31, 00, 09, 31, 39, 32, 30, 78, 31, 30, 38, 30, 00, 0F, 02, 00, 00, 00, 01, 00, FF, 00, 00, 00, 00, 00, 00, 00, 00]"],
    );
    roundtrip(
        NowBrowserChooserStateMsg::new(10, NowBrowserChooserState::SCANNING, "Searching"),
        expect!["[10, 00, 00, 00, 22, 05, 00, 00, 0A, 00, 00, 00, 01, 09, 53, 65, 61, 72, 63, 68, 69, 6E, 67, 00]"],
    );
    roundtrip(
        NowBrowserChooserActionMsg::new(10, NowBrowserChooserAction::HIGHLIGHT, 1),
        expect!["[09, 00, 00, 00, 22, 06, 00, 00, 0A, 00, 00, 00, 01, 01, 00, 00, 00]"],
    );
}

#[test]
fn env_complex_properties_roundtrip() {
    // oracle: spec protocols/docs/NOW-BROWSER-spec.md §NOW_BROWSER_ENV_UPDATE_MSG
    let battery = NowBrowserBatteryInfo {
        charging: true,
        level_percent: 85,
        charging_time_secs: 1800,
        discharging_time_secs: NowBrowserBatteryInfo::UNKNOWN_TIME,
    };
    let network = NowBrowserNetworkInfo {
        online: true,
        connection_type: NowBrowserNetworkType::WIFI,
        effective_type: NowBrowserEffectiveConnectionType::FOUR_G,
        save_data: false,
        downlink_kbps: 50_000,
        rtt_ms: 25,
    };
    let idle = NowBrowserIdleInfo {
        user_idle: false,
        screen_locked: true,
    };
    let screen = NowBrowserScreenInfo {
        bounds: NowBrowserRect::new(0, 0, 1920, 1080),
        work_area: NowBrowserRect::new(0, 0, 1920, 1040),
        scale_percent: 150,
        flags: NowBrowserScreenFlags::PRIMARY | NowBrowserScreenFlags::HOLDS_WINDOW,
        label: "Main".to_owned(),
    };
    let msg = NowBrowserEnvUpdateMsg::new(vec![
        NowBrowserEnvProperty::battery(&battery),
        NowBrowserEnvProperty::network(&network),
        NowBrowserEnvProperty::idle(idle),
        NowBrowserEnvProperty::screens(core::slice::from_ref(&screen)).unwrap(),
    ]);
    let decoded = roundtrip(msg, expect!["[52, 00, 00, 00, 2A, 01, 00, 00, 04, 08, 00, 0A, 01, 55, 08, 07, 00, 00, FF, FF, FF, FF, 09, 00, 0C, 01, 02, 03, 00, 50, C3, 00, 00, 19, 00, 00, 00, 0A, 00, 02, 00, 01, 0B, 00, 2D, 01, 2B, 00, 00, 00, 00, 00, 00, 00, 00, 80, 07, 00, 00, 38, 04, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 80, 07, 00, 00, 10, 04, 00, 00, 96, 00, 00, 00, 05, 04, 4D, 61, 69, 6E, 00]"]);
    let NowBrowserMessage::EnvUpdate(env) = decoded else {
        panic!("expected EnvUpdate");
    };
    assert_eq!(env.properties[0].as_battery().unwrap().unwrap(), battery);
    assert_eq!(env.properties[1].as_network().unwrap().unwrap(), network);
    assert_eq!(env.properties[2].as_idle().unwrap().unwrap(), idle);
    assert_eq!(env.properties[3].as_screens().unwrap().unwrap(), vec![screen]);
}

/// Re-frames a message body by injecting `extra` trailing bytes into a single record whose
/// 1-byte `NOW_VARU32` length prefix sits at `record_len_offset` (from the start of the frame).
fn append_trailing_bytes_to_record(encoded: &[u8], record_len_offset: usize, extra: &[u8]) -> Vec<u8> {
    let old_record_len = usize::from(encoded[record_len_offset]);
    assert!(
        old_record_len + extra.len() <= 0x3F,
        "test helper expects 1-byte VarU32"
    );
    let insert_at = record_len_offset + 1 + old_record_len;
    let mut out = Vec::with_capacity(encoded.len() + extra.len());
    out.extend_from_slice(&encoded[..insert_at]);
    out.extend_from_slice(extra);
    out.extend_from_slice(&encoded[insert_at..]);
    out[record_len_offset] = u8::try_from(old_record_len + extra.len()).unwrap();
    let old_msg_size = u32::from_le_bytes(out[0..4].try_into().unwrap());
    let new_msg_size = old_msg_size + u32::try_from(extra.len()).unwrap();
    out[0..4].copy_from_slice(&new_msg_size.to_le_bytes());
    out
}

#[test]
fn record_list_forward_compat_ignores_trailing_bytes_per_record() {
    // 1. NowBrowserCapability in Capset: trailing bytes on first cap leave second cap and trailing strings intact.
    let capset = NowBrowserCapsetMsg::new("client-v1")
        .with_prompt_caps(NowBrowserPromptCaps::PERMISSION)
        .with_popup_caps(NowBrowserPopupCaps::CONTEXT_MENU)
        .with_languages("fr-CA");
    let encoded = encode_vec(&NowBrowserMessage::from(capset.clone())).unwrap();
    // Header(8) + fixed(16) + count(1) = 25 is the first capability record's length prefix (5).
    assert_eq!(encoded[25], 5);
    let extended = append_trailing_bytes_to_record(&encoded, 25, &[0xDE, 0xAD]);
    assert_eq!(
        decode::<NowBrowserMessage>(&extended).unwrap(),
        NowBrowserMessage::Capset(capset)
    );

    // 2. NowBrowserPopupItem in PopupShow: trailing bytes on first item leave second item intact.
    let show = NowBrowserPopupShowMsg::new(
        1,
        NowBrowserContext {
            tab_id: 3,
            document_id: 4,
        },
        NowBrowserPopupKind::CONTEXT_MENU,
        NowBrowserPopupKeyboard::CAPTURE,
        NowBrowserRect::new(10, 20, 0, 0),
        vec![
            NowBrowserPopupItem::command(10, "Copy", true),
            NowBrowserPopupItem::command(11, "Paste", true),
        ],
    );
    let encoded = encode_vec(&NowBrowserMessage::from(show.clone())).unwrap();
    // Header(8) + fixed(38) + count(1) = 47 is the first item record's length prefix.
    let extended = append_trailing_bytes_to_record(&encoded, 47, &[0xFE, 0xED]);
    assert_eq!(
        decode::<NowBrowserMessage>(&extended).unwrap(),
        NowBrowserMessage::PopupShow(show)
    );

    // 3. NowBrowserPickedFile in PickerFiles: trailing bytes on first file leave second file intact.
    let files = NowBrowserPickerFilesMsg::new(
        2,
        vec![
            NowBrowserPickedFile::via_stream(0x8000_0001, "a.txt", 10, 100),
            NowBrowserPickedFile::via_stream(0x8000_0002, "b.txt", 20, 200),
        ],
    );
    let encoded = encode_vec(&NowBrowserMessage::from(files.clone())).unwrap();
    // Header(8) + pickerId(4) + count(1) = 13 is the first file record's length prefix.
    let extended = append_trailing_bytes_to_record(&encoded, 13, &[0xBA, 0xAD]);
    assert_eq!(
        decode::<NowBrowserMessage>(&extended).unwrap(),
        NowBrowserMessage::PickerFiles(files)
    );

    // 4. NowBrowserOmniboxSuggestion in OmniboxResult: trailing bytes on first suggestion leave second intact.
    let omnibox = NowBrowserOmniboxResultMsg::new(
        0x8000_0002,
        ".b",
        vec![
            NowBrowserOmniboxSuggestion::new(NowBrowserOmniboxKind::SEARCH, 1, "a", "d1", "a"),
            NowBrowserOmniboxSuggestion::new(NowBrowserOmniboxKind::URL, 2, "b", "d2", "b"),
        ],
    );
    let encoded = encode_vec(&NowBrowserMessage::from(omnibox.clone())).unwrap();
    // Header(8) + requestId(4) + inlineCompletion ".b"(4) + count(1) = 17 is the first suggestion record's length prefix.
    let extended = append_trailing_bytes_to_record(&encoded, 17, &[0xCA, 0xFE]);
    assert_eq!(
        decode::<NowBrowserMessage>(&extended).unwrap(),
        NowBrowserMessage::OmniboxResult(omnibox)
    );
}

#[test]
fn picker_contacts_roundtrip_and_record_forward_compat() {
    let contact = NowBrowserContact {
        names: vec!["Ada".to_owned()],
        emails: vec!["a@b".to_owned()],
        telephones: Vec::new(),
        addresses: Vec::new(),
    };
    let rsp = NowBrowserPickerRspMsg::new(
        7,
        NowBrowserDecision::Allow,
        &NowBrowserPickerAnswer::Contacts(vec![contact.clone()]),
    )
    .unwrap();
    let decoded = roundtrip(
        rsp,
        expect!["[20, 00, 00, 00, 24, 02, 00, 00, 07, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 10, 01, 0E, 01, 03, 41, 64, 61, 00, 01, 03, 61, 40, 62, 00, 00, 00]"],
    );
    let NowBrowserMessage::PickerRsp(rsp) = decoded else {
        panic!("expected PickerRsp");
    };
    assert_eq!(
        rsp.answer(NowBrowserPickerKind::CONTACTS).unwrap(),
        NowBrowserPickerAnswer::Contacts(vec![contact])
    );
}

#[test]
fn transfer_commit_messages_roundtrip() {
    roundtrip(
        NowBrowserTransferCommitReqMsg::new(9, 0x8000_0001),
        expect!["[08, 00, 00, 00, 25, 0B, 00, 00, 09, 00, 00, 00, 01, 00, 00, 80]"],
    );
    let ok_rsp = NowBrowserTransferCommitRspMsg::new(9);
    let NowBrowserMessage::TransferCommitRsp(decoded_ok) = roundtrip(
        ok_rsp,
        expect!["[0E, 00, 00, 00, 25, 0C, 00, 00, 09, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00]"],
    ) else {
        panic!("expected TransferCommitRsp");
    };
    assert_eq!(decoded_ok.request_id(), 9);
    assert_eq!(decoded_ok.to_result(), Ok(()));

    let err_rsp = NowBrowserTransferCommitRspMsg::from_error(9, NowStatusError::new_proto(NowProtoError::AccessDenied));
    let NowBrowserMessage::TransferCommitRsp(decoded_err) = roundtrip(
        err_rsp,
        expect!["[0E, 00, 00, 00, 25, 0C, 00, 00, 09, 00, 00, 00, 01, 00, 01, 00, 05, 00, 00, 00, 00, 00]"],
    ) else {
        panic!("expected TransferCommitRsp");
    };
    assert_eq!(decoded_err.request_id(), 9);
    assert!(decoded_err.to_result().is_err());
}

#[test]
fn site_permissions_rsp_preserves_unknown_setting() {
    let rsp = NowBrowserSitePermissionsRspMsg::new(
        1,
        vec![NowBrowserSitePermissionEntry::new(
            NowBrowserOrigin::new("https://a.b", "a.b"),
            NowBrowserPermission::CAMERA,
            NowBrowserSitePermissionSetting(0x03),
            NowBrowserSitePermissionFlags::empty(),
            "Camera",
        )],
    );
    let encoded = encode_vec(&NowBrowserMessage::from(rsp)).unwrap();
    let NowBrowserMessage::SitePermissionsRsp(decoded) = decode::<NowBrowserMessage>(&encoded).unwrap() else {
        panic!("expected SitePermissionsRsp");
    };
    assert_eq!(decoded.entries()[0].setting, NowBrowserSitePermissionSetting(0x03));
}

#[test]
fn picked_file_validates_name_and_colon_in_relative_path() {
    assert!(NowBrowserPickedFile::is_valid_name("report.pdf"));
    for bad_name in [".", "..", "a/b", "a\\b", "C:file.txt", "file:stream"] {
        assert!(!NowBrowserPickedFile::is_valid_name(bad_name), "{bad_name}");
        let bad = NowBrowserPickedFile::via_stream(1, bad_name, 0, 0);
        assert!(encode_vec(&NowBrowserMessage::from(NowBrowserPickerFilesMsg::new(1, vec![bad]))).is_err());
    }

    for bad_path in ["C:foo", "dir/a:b", "dir/file:stream"] {
        assert!(!NowBrowserPickedFile::is_valid_relative_path(bad_path), "{bad_path}");
        let mut bad = NowBrowserPickedFile::via_stream(1, "ok.txt", 0, 0);
        bad.relative_path = bad_path.to_owned();
        assert!(encode_vec(&NowBrowserMessage::from(NowBrowserPickerFilesMsg::new(1, vec![bad]))).is_err());
    }

    // Wire decode must also reject invalid name and ':' in relativePath.
    let mut valid = NowBrowserPickedFile::via_stream(1, "a?b", 0, 0);
    valid.relative_path = "d/x?y".to_owned();
    let encoded = encode_vec(&NowBrowserMessage::from(NowBrowserPickerFilesMsg::new(1, vec![valid]))).unwrap();

    let name_q = encoded.iter().position(|&b| b == b'?').unwrap();
    let mut bad_name_wire = encoded.clone();
    bad_name_wire[name_q] = b'/';
    assert!(decode::<NowBrowserMessage>(&bad_name_wire).is_err());

    let mut bad_colon_name_wire = encoded.clone();
    bad_colon_name_wire[name_q] = b':';
    assert!(decode::<NowBrowserMessage>(&bad_colon_name_wire).is_err());

    let path_q = encoded.iter().rposition(|&b| b == b'?').unwrap();
    let mut bad_path_wire = encoded;
    bad_path_wire[path_q] = b':';
    assert!(decode::<NowBrowserMessage>(&bad_path_wire).is_err());
}

#[test]
fn transfer_read_rsp_enforces_64k_limit() {
    let max_ok = NowBrowserTransferReadRspMsg::new(1, vec![0xAA; MAX_TRANSFER_CHUNK_SIZE as usize], false);
    let encoded = encode_vec(&NowBrowserMessage::from(max_ok.clone())).unwrap();
    assert_eq!(
        decode::<NowBrowserMessage>(&encoded).unwrap(),
        NowBrowserMessage::TransferReadRsp(max_ok)
    );

    let too_large = NowBrowserTransferReadRspMsg::new(1, vec![0xAA; MAX_TRANSFER_CHUNK_SIZE as usize + 1], false);
    assert!(encode_vec(&NowBrowserMessage::from(too_large)).is_err());

    // Construct a wire ReadRsp carrying 65,537 bytes and confirm decode rejects it.
    let mut wire = Vec::new();
    let body_size: u32 = 4 + 10 + 3 + (MAX_TRANSFER_CHUNK_SIZE + 1);
    wire.extend_from_slice(&body_size.to_le_bytes());
    wire.extend_from_slice(&[
        NowBrowserMessageClass::TRANSFER.0,
        NowBrowserTransferMsgKind::READ_RSP,
        0,
        0,
    ]);
    wire.extend_from_slice(&1u32.to_le_bytes()); // request_id
    wire.extend_from_slice(&[0; 10]); // success NowStatus
                                      // VarU32 for 65537 = 0x010001 -> 3-byte big-endian with c=2 (0x80 | 0x01, 0x00, 0x01)
    wire.extend_from_slice(&[0x81, 0x00, 0x01]);
    wire.resize(wire.len() + MAX_TRANSFER_CHUNK_SIZE as usize + 1, 0);
    assert!(decode::<NowBrowserMessage>(&wire).is_err());
}

#[test]
fn image_put_enforces_invariants() {
    let png = vec![0x89, 0x50, 0x4E, 0x47];
    let invalid = [
        NowBrowserImagePutMsg::new(1, 0, 16, 100, png.clone()),
        NowBrowserImagePutMsg::new(1, 16, 0, 100, png.clone()),
        NowBrowserImagePutMsg::new(1, 16, 16, 0, png.clone()),
        NowBrowserImagePutMsg::new(1, 16, 16, 100, Vec::new()),
    ];
    for msg in invalid {
        assert!(encode_vec(&NowBrowserMessage::from(msg)).is_err());
    }

    // Wire decode checks for width=0, height=0, scale=0, empty data.
    let valid = encode_vec(&NowBrowserMessage::from(NowBrowserImagePutMsg::new(
        1, 16, 16, 100, png,
    )))
    .unwrap();
    // width at offset 12..14, height at 14..16, scale at 16..20
    let mut zero_w = valid.clone();
    zero_w[12..14].copy_from_slice(&0u16.to_le_bytes());
    assert!(decode::<NowBrowserMessage>(&zero_w).is_err());

    let mut zero_h = valid.clone();
    zero_h[14..16].copy_from_slice(&0u16.to_le_bytes());
    assert!(decode::<NowBrowserMessage>(&zero_h).is_err());

    let mut zero_scale = valid.clone();
    zero_scale[16..20].copy_from_slice(&0u32.to_le_bytes());
    assert!(decode::<NowBrowserMessage>(&zero_scale).is_err());

    let mut empty_data = valid[..21].to_vec();
    empty_data[20] = 0; // data len = 0
    let new_body_size = u32::try_from(empty_data.len() - 8).unwrap();
    empty_data[0..4].copy_from_slice(&new_body_size.to_le_bytes());
    assert!(decode::<NowBrowserMessage>(&empty_data).is_err());
}

#[test]
fn notification_show_enforces_256_actions_limit() {
    let id = now_proto_pdu::NowGuid::new(now_proto_pdu::Uuid::from_u128(0x00112233_4455_6677_8899_aabbccddeeff));
    let origin = NowBrowserOrigin::new("https://a.b", "a.b");

    let mut max_ok = NowBrowserNotificationShowMsg::new(id, 1, origin.clone(), "T", "B");
    max_ok.actions = vec![NowBrowserNotificationAction::button("A", 0); NowBrowserNotificationShowMsg::MAX_ACTIONS];
    let encoded = encode_vec(&NowBrowserMessage::from(max_ok.clone())).unwrap();
    assert_eq!(
        decode::<NowBrowserMessage>(&encoded).unwrap(),
        NowBrowserMessage::NotificationShow(max_ok)
    );

    let mut too_many = NowBrowserNotificationShowMsg::new(id, 1, origin, "T", "B");
    too_many.actions =
        vec![NowBrowserNotificationAction::button("A", 0); NowBrowserNotificationShowMsg::MAX_ACTIONS + 1];
    assert!(encode_vec(&NowBrowserMessage::from(too_many)).is_err());

    // Patch wire action count from 256 (0x41, 0x00) to 257 (0x41, 0x01) and append one valid record.
    let action_record = [0x0Au8, 0, 0, 0, 0, 0, 1, b'A', 0, 0, 0];
    assert_eq!(&encoded[encoded.len() - action_record.len()..], &action_record);
    let count_offset = encoded.len() - 256 * action_record.len() - 2;
    assert_eq!(&encoded[count_offset..count_offset + 2], &[0x41, 0x00]);
    let mut over_wire = encoded;
    over_wire[count_offset + 1] = 0x01;
    over_wire.extend_from_slice(&action_record);
    let new_body_size = u32::try_from(over_wire.len() - 8).unwrap();
    over_wire[0..4].copy_from_slice(&new_body_size.to_le_bytes());
    let err = decode::<NowBrowserMessage>(&over_wire).unwrap_err();
    assert!(err.to_string().contains("256"), "unexpected error: {err}");
}

#[test]
fn picker_rsp_error_short_circuits_answer_to_empty() {
    let err_rsp = NowBrowserPickerRspMsg::from_error(5, NowProtoError::Internal);
    let mut encoded = encode_vec(&NowBrowserMessage::from(err_rsp)).unwrap();
    // Flip decision byte (offset 22: header 8 + pickerId 4 + status 10) to Allow (1) with empty payload.
    assert_eq!(encoded[22], 0);
    encoded[22] = 1;
    let NowBrowserMessage::PickerRsp(decoded) = decode::<NowBrowserMessage>(&encoded).unwrap() else {
        panic!("expected PickerRsp");
    };
    assert!(decoded.to_result().is_err());
    assert_eq!(
        decoded.answer(NowBrowserPickerKind::COLOR).unwrap(),
        NowBrowserPickerAnswer::Empty
    );
}

#[test]
fn decode_with_max_size_enforces_frame_limit() {
    use now_browser_pdu::now_proto_pdu::ironrdp_core::ReadCursor;

    let msg = NowBrowserMessage::from(NowBrowserTabClosedMsg { tab_id: 42 });
    let encoded = encode_vec(&msg).unwrap();
    assert_eq!(encoded.len(), 12);

    assert_eq!(
        NowBrowserMessage::decode_with_max_size(&mut ReadCursor::new(&encoded), 12).unwrap(),
        msg
    );
    assert!(NowBrowserMessage::decode_with_max_size(&mut ReadCursor::new(&encoded), 11).is_err());

    // Header announcing u32::MAX must not overflow when adding header size.
    let overflow_header = [0xFF, 0xFF, 0xFF, 0xFF, 0x21, 0x02, 0x00, 0x00];
    assert!(NowBrowserMessage::decode_with_max_size(&mut ReadCursor::new(&overflow_header), u32::MAX).is_err());
}

#[test]
fn now_status_ignores_reserved_high_byte() {
    let rsp = NowBrowserTransferWriteRspMsg::from_error(3, NowProtoError::NotFound);
    let mut encoded = encode_vec(&NowBrowserMessage::from(rsp)).unwrap();
    // Header(8) + requestId(4) + flags(2) = 14 -> kind byte is 14, reserved byte is 15.
    assert_eq!(encoded[14], 0x01);
    assert_eq!(encoded[15], 0x00);
    encoded[15] = 0xAB;
    let NowBrowserMessage::TransferWriteRsp(decoded) = decode::<NowBrowserMessage>(&encoded).unwrap() else {
        panic!("expected TransferWriteRsp");
    };
    assert_eq!(
        decoded.to_result(),
        Err(NowStatusError::new_proto(NowProtoError::NotFound))
    );
}

#[test]
fn cert_sign_debug_redacts_raw_bytes() {
    let req = NowBrowserCertSignReqMsg::new(5, 0x8000_0005, 0x0403, vec![0xDE, 0xAD, 0xBE]);
    let req_debug = format!("{req:?}");
    assert!(req_debug.contains("input_len: 3"), "{req_debug}");
    assert!(!req_debug.contains("222"), "{req_debug}");

    let rsp = NowBrowserCertSignRspMsg::new(5, vec![0xBE, 0xEF]);
    let rsp_debug = format!("{rsp:?}");
    assert!(rsp_debug.contains("signature_len: 2"), "{rsp_debug}");
    assert!(!rsp_debug.contains("190"), "{rsp_debug}");
}
