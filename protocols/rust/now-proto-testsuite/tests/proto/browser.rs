use expect_test::{expect, Expect};
use now_browser_pdu::now_proto_pdu::ironrdp_core::{decode, encode_vec};
use now_browser_pdu::now_proto_pdu::{NowChannelCloseMsg, NowChannelHeartbeatMsg, NowMessageClass, NowProtoError};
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
fn capset_rejects_a_message_size_below_the_minimum() {
    let mut capset = NowBrowserCapsetMsg::new("");
    capset.max_message_size = MIN_MAX_MESSAGE_SIZE - 1;
    let encoded = encode_vec(&NowBrowserMessage::from(capset)).unwrap();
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
    let encoded = encode_vec(&NowBrowserMessage::from(capset)).unwrap();
    assert!(decode::<NowBrowserMessage>(&encoded).is_err());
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
        expect!["[38, 00, 00, 00, 22, 01, 01, 00, 07, 00, 00, 00, 01, 00, 00, 00, 02, 00, 00, 00, 01, 00, 00, 00, 00, 00, 0B, 68, 74, 74, 70, 73, 3A, 2F, 2F, 61, 2E, 62, 00, 03, 61, 2E, 62, 00, 00, 00, 00, 00, 00, 00, 05, 00, 00, 00, 01, 06, 00, 00, 00, 01, 63, 00, 00, 00]"],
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
        expect!["[27, 00, 00, 00, 22, 01, 00, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 04, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 74, 00, 05, 4E, 61, 6D, 65, 3F, 00, 01, 78, 00]"],
    ) else {
        panic!("expected a prompt request")
    };
    let answer = NowBrowserPromptAnswer::Text("Ada".to_owned());
    let response = NowBrowserPromptRspMsg::new(3, NowBrowserDecision::Allow, &answer).unwrap();
    let NowBrowserMessage::PromptRsp(response) = roundtrip(
        response,
        expect!["[14, 00, 00, 00, 22, 02, 00, 00, 03, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 01, 03, 41, 64, 61, 00]"],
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
        expect!["[15, 00, 00, 00, 22, 02, 01, 00, 09, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 00, 02, 01, 00, 00, 00, 01, 02]"],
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
fn error_response_reads_as_dismissed() {
    let response = NowBrowserPromptRspMsg::from_error(4, NowProtoError::NotImplemented);
    let decoded = roundtrip(
        response,
        expect!["[0F, 00, 00, 00, 22, 02, 00, 00, 04, 00, 00, 00, 01, 00, 01, 00, 07, 00, 00, 00, 00, 00, 00]"],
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
