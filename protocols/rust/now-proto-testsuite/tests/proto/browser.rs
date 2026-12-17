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
        expect!["[1E, 00, 00, 00, 20, 01, 01, 00, 01, 00, 00, 00, 3C, 00, 00, 00, 00, 00, 10, 00, 00, 00, 00, 00, 01, 22, 03, 00, 00, 00, 02, 66, 72, 00, 02, 61, 62, 00]"],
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
    assert_eq!(reply.version_minor, 0);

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
            version_minor: 1,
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

    // The second capability's class byte is at offset 30.
    capset.capabilities[1].class = NowBrowserMessageClass::POPUP;
    let mut encoded = encode_vec(&NowBrowserMessage::from(capset)).unwrap();
    assert_eq!(encoded[30], NowBrowserMessageClass::POPUP.0);
    encoded[30] = NowBrowserMessageClass::PROMPT.0;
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
        expect!["[39, 00, 00, 00, 22, 01, 01, 00, 07, 00, 00, 00, 01, 00, 00, 00, 02, 00, 00, 00, 01, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 00, 00, 0E, 05, 00, 00, 00, 01, 06, 00, 00, 00, 01, 63, 00, 00, 00]"],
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
    let bytes = [0x02, 0x00, 0x00, 0x00, 0x23, 0x01, 0x00, 0x00, 0xAA, 0xBB];
    let decoded: NowBrowserMessage = decode(&bytes).unwrap();
    assert_eq!(
        decoded,
        NowBrowserMessage::Unknown {
            class: NowMessageClass(0x23),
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
        expect!["[2B, 00, 00, 00, 21, 09, 00, 00, 01, 00, 00, 80, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 00, 00, 00, 02, 00, 00, 00, 00, 01, 41, 00, 03, 61, 2E, 62, 00, 09, 00, 00, 00, 01, 42, 00, 03, 63, 2E, 64, 00]"],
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
    // currentIndex is the index of the current entry in entries, so a success without one is
    // malformed.
    assert!(NowBrowserTabHistoryRspMsg::new(1, 2, vec![NowBrowserHistoryEntry::default(); 2]).is_err());
    assert!(NowBrowserTabHistoryRspMsg::new(1, 0, Vec::new()).is_err());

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
        expect!["[19, 00, 00, 00, 21, 0B, 01, 00, 02, 00, 00, 80, 02, 2E, 62, 00, 01, 03, 09, 00, 00, 00, 02, 61, 62, 00, 01, 53, 00, 02, 61, 62, 00]"],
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
    // kind is at offset 17, after the header, requestId, inlineCompletion and the list count.
    let mut encoded = encode_vec(&NowBrowserMessage::from(omnibox_result())).unwrap();
    assert_eq!(encoded[17], 3);
    encoded[17] = 0x42;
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
