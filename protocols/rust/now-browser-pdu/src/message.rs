//! Message dispatch by class and type.

use alloc::vec::Vec;

use ironrdp_core::{
    ensure_size, invalid_field_err, Decode, DecodeResult, Encode, EncodeResult, IntoOwned as _, ReadCursor, WriteCursor,
};
use now_proto_pdu::{
    NowChannelCloseMsg, NowChannelHeartbeatMsg, NowChannelMsgKind, NowHeader, NowMessageClass, OwnedNowChannelCloseMsg,
};

use crate::{
    NowBrowserCancelMsg, NowBrowserCapsetMsg, NowBrowserCertReleaseMsg, NowBrowserCertSelectReqMsg,
    NowBrowserCertSelectRspMsg, NowBrowserCertSignReqMsg, NowBrowserCertSignRspMsg, NowBrowserChannelMsgKind,
    NowBrowserChooserActionMsg, NowBrowserChooserItemsMsg, NowBrowserChooserStateMsg, NowBrowserCredFillReqMsg,
    NowBrowserCredFillRspMsg, NowBrowserCredFormMsg, NowBrowserCredMsgKind, NowBrowserCredSaveReqMsg,
    NowBrowserCredSaveRspMsg, NowBrowserCredSuggestionsMsg, NowBrowserDownloadActionMsg, NowBrowserDownloadMsgKind,
    NowBrowserDownloadRemovedMsg, NowBrowserDownloadStateMsg, NowBrowserEnvMsgKind, NowBrowserEnvUpdateMsg,
    NowBrowserHandoffMsgKind, NowBrowserImageDeleteMsg, NowBrowserImagePutMsg, NowBrowserMediaActionMsg,
    NowBrowserMediaClearedMsg, NowBrowserMediaMsgKind, NowBrowserMediaSessionMsg, NowBrowserNotificationCloseMsg,
    NowBrowserNotificationEventMsg, NowBrowserNotificationMsgKind, NowBrowserNotificationShowMsg,
    NowBrowserOmniboxQueryMsg, NowBrowserOmniboxResultMsg, NowBrowserOpenExternalReqMsg, NowBrowserOpenExternalRspMsg,
    NowBrowserOpenUrlMsg, NowBrowserPickerCancelMsg, NowBrowserPickerFilesMsg, NowBrowserPickerMsgKind,
    NowBrowserPickerReqMsg, NowBrowserPickerRspMsg, NowBrowserPopupEventMsg, NowBrowserPopupHideMsg,
    NowBrowserPopupMsgKind, NowBrowserPopupRspMsg, NowBrowserPopupShowMsg, NowBrowserPopupUpdateMsg,
    NowBrowserPromptCancelMsg, NowBrowserPromptMsgKind, NowBrowserPromptReqMsg, NowBrowserPromptRspMsg,
    NowBrowserResyncMsg, NowBrowserSensorDataMsg, NowBrowserSensorStartMsg, NowBrowserSensorStopMsg,
    NowBrowserShareReqMsg, NowBrowserShareRspMsg, NowBrowserSitePermissionSetMsg, NowBrowserSitePermissionsReqMsg,
    NowBrowserSitePermissionsRspMsg, NowBrowserTabClosedMsg, NowBrowserTabCommandMsg, NowBrowserTabFindResultMsg,
    NowBrowserTabFullscreenMsg, NowBrowserTabHistoryReqMsg, NowBrowserTabHistoryRspMsg, NowBrowserTabIndicatorsMsg,
    NowBrowserTabMsgKind, NowBrowserTabStateMsg, NowBrowserTabStatusTextMsg, NowBrowserTextCommitMsg,
    NowBrowserTextCompositionMsg, NowBrowserTextMsgKind, NowBrowserTextStateMsg, NowBrowserTooltipMsg,
    NowBrowserTransferCloseMsg, NowBrowserTransferCommitReqMsg, NowBrowserTransferCommitRspMsg,
    NowBrowserTransferCreditMsg, NowBrowserTransferMsgKind, NowBrowserTransferOpenMsg, NowBrowserTransferPushMsg,
    NowBrowserTransferReadReqMsg, NowBrowserTransferReadRspMsg, NowBrowserTransferWriteReqMsg,
    NowBrowserTransferWriteRspMsg,
};

/// NOW-BROWSER message classes. Their values do not overlap NOW-PROTO's.
pub struct NowBrowserMessageClass;

impl NowBrowserMessageClass {
    pub const CHANNEL: NowMessageClass = NowMessageClass(0x20);
    pub const TAB: NowMessageClass = NowMessageClass(0x21);
    pub const PROMPT: NowMessageClass = NowMessageClass(0x22);
    pub const POPUP: NowMessageClass = NowMessageClass(0x23);
    pub const PICKER: NowMessageClass = NowMessageClass(0x24);
    pub const TRANSFER: NowMessageClass = NowMessageClass(0x25);
    pub const DOWNLOAD: NowMessageClass = NowMessageClass(0x26);
    pub const NOTIFICATION: NowMessageClass = NowMessageClass(0x27);
    pub const HANDOFF: NowMessageClass = NowMessageClass(0x28);
    pub const MEDIA: NowMessageClass = NowMessageClass(0x29);
    pub const ENV: NowMessageClass = NowMessageClass(0x2A);
    pub const TEXT: NowMessageClass = NowMessageClass(0x2B);
    pub const CRED: NowMessageClass = NowMessageClass(0x2C);
}

/// A message of the "Devolutions::Now::Browser" channel.
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum NowBrowserMessage {
    /// NOW-PROTO's channel heartbeat, reused unchanged.
    Heartbeat(NowChannelHeartbeatMsg),
    /// NOW-PROTO's channel close, reused unchanged.
    Close(OwnedNowChannelCloseMsg),
    Capset(NowBrowserCapsetMsg),
    Resync(NowBrowserResyncMsg),
    Cancel(NowBrowserCancelMsg),
    TabState(NowBrowserTabStateMsg),
    TabClosed(NowBrowserTabClosedMsg),
    TabCommand(NowBrowserTabCommandMsg),
    TabIndicators(NowBrowserTabIndicatorsMsg),
    TabFullscreen(NowBrowserTabFullscreenMsg),
    TabStatusText(NowBrowserTabStatusTextMsg),
    TabFindResult(NowBrowserTabFindResultMsg),
    TabHistoryReq(NowBrowserTabHistoryReqMsg),
    TabHistoryRsp(NowBrowserTabHistoryRspMsg),
    OmniboxQuery(NowBrowserOmniboxQueryMsg),
    OmniboxResult(NowBrowserOmniboxResultMsg),
    PromptReq(NowBrowserPromptReqMsg),
    PromptRsp(NowBrowserPromptRspMsg),
    PromptCancel(NowBrowserPromptCancelMsg),
    ChooserItems(NowBrowserChooserItemsMsg),
    ChooserState(NowBrowserChooserStateMsg),
    ChooserAction(NowBrowserChooserActionMsg),
    SitePermissionsReq(NowBrowserSitePermissionsReqMsg),
    SitePermissionsRsp(NowBrowserSitePermissionsRspMsg),
    SitePermissionSet(NowBrowserSitePermissionSetMsg),
    PopupShow(NowBrowserPopupShowMsg),
    PopupUpdate(NowBrowserPopupUpdateMsg),
    PopupHide(NowBrowserPopupHideMsg),
    PopupRsp(NowBrowserPopupRspMsg),
    PopupEvent(NowBrowserPopupEventMsg),
    Tooltip(NowBrowserTooltipMsg),
    PickerReq(NowBrowserPickerReqMsg),
    PickerRsp(NowBrowserPickerRspMsg),
    PickerCancel(NowBrowserPickerCancelMsg),
    PickerFiles(NowBrowserPickerFilesMsg),
    TransferOpen(NowBrowserTransferOpenMsg),
    TransferReadReq(NowBrowserTransferReadReqMsg),
    TransferReadRsp(NowBrowserTransferReadRspMsg),
    TransferWriteReq(NowBrowserTransferWriteReqMsg),
    TransferWriteRsp(NowBrowserTransferWriteRspMsg),
    TransferPush(NowBrowserTransferPushMsg),
    TransferCredit(NowBrowserTransferCreditMsg),
    TransferClose(NowBrowserTransferCloseMsg),
    TransferCommitReq(NowBrowserTransferCommitReqMsg),
    TransferCommitRsp(NowBrowserTransferCommitRspMsg),
    ImagePut(NowBrowserImagePutMsg),
    ImageDelete(NowBrowserImageDeleteMsg),
    DownloadState(NowBrowserDownloadStateMsg),
    DownloadAction(NowBrowserDownloadActionMsg),
    DownloadRemoved(NowBrowserDownloadRemovedMsg),
    NotificationShow(NowBrowserNotificationShowMsg),
    NotificationClose(NowBrowserNotificationCloseMsg),
    NotificationEvent(NowBrowserNotificationEventMsg),
    OpenExternalReq(NowBrowserOpenExternalReqMsg),
    OpenExternalRsp(NowBrowserOpenExternalRspMsg),
    ShareReq(NowBrowserShareReqMsg),
    ShareRsp(NowBrowserShareRspMsg),
    OpenUrl(NowBrowserOpenUrlMsg),
    MediaSession(NowBrowserMediaSessionMsg),
    MediaCleared(NowBrowserMediaClearedMsg),
    MediaAction(NowBrowserMediaActionMsg),
    EnvUpdate(NowBrowserEnvUpdateMsg),
    SensorStart(NowBrowserSensorStartMsg),
    SensorStop(NowBrowserSensorStopMsg),
    SensorData(NowBrowserSensorDataMsg),
    TextState(NowBrowserTextStateMsg),
    TextComposition(NowBrowserTextCompositionMsg),
    TextCommit(NowBrowserTextCommitMsg),
    CredForm(NowBrowserCredFormMsg),
    CredSuggestions(NowBrowserCredSuggestionsMsg),
    CredFillReq(NowBrowserCredFillReqMsg),
    CredFillRsp(NowBrowserCredFillRspMsg),
    CredSaveReq(NowBrowserCredSaveReqMsg),
    CredSaveRsp(NowBrowserCredSaveRspMsg),
    CertSelectReq(NowBrowserCertSelectReqMsg),
    CertSelectRsp(NowBrowserCertSelectRspMsg),
    CertSignReq(NowBrowserCertSignReqMsg),
    CertSignRsp(NowBrowserCertSignRspMsg),
    CertRelease(NowBrowserCertReleaseMsg),
    /// A message this crate does not model, kept as encoded so a receiver can ignore it. NOW-PROTO's
    /// channel capset, which this channel forbids, is a decode error instead.
    Unknown {
        class: NowMessageClass,
        kind: u8,
        flags: u16,
        body: Vec<u8>,
    },
}

impl NowBrowserMessage {
    const NAME: &'static str = "NOW_BROWSER_MSG";

    /// Decodes one message, rejecting frames whose total size (header plus body) exceeds
    /// `max_message_size`. Fields a newer minor version appends to a known message are skipped.
    pub fn decode_with_max_size(src: &mut ReadCursor<'_>, max_message_size: u32) -> DecodeResult<Self> {
        let frame = src.remaining();
        let header = NowHeader::decode(src)?;
        let total_size = u64::from(header.size) + NowHeader::FIXED_PART_SIZE as u64;
        if total_size > u64::from(max_message_size) {
            return Err(invalid_field_err!("msgSize", "message exceeds max_message_size"));
        }
        let size =
            usize::try_from(header.size).map_err(|_| invalid_field_err!("msgSize", "message size does not fit"))?;
        ensure_size!(ctx: Self::NAME, in: src, size: size);
        let body = src.read_slice(size);
        let frame = frame
            .get(..NowHeader::FIXED_PART_SIZE.saturating_add(size))
            .ok_or_else(|| invalid_field_err!("msgSize", "message size does not fit"))?;
        Self::decode_frame(&header, frame, body)
    }

    /// Decodes the message `frame` holds, header included, whose header is `header` and body `body`.
    fn decode_frame(header: &NowHeader, frame: &[u8], body: &[u8]) -> DecodeResult<Self> {
        let src = &mut ReadCursor::new(body);
        let message = match (header.class, header.kind) {
            (NowMessageClass::CHANNEL, kind) if kind == NowChannelMsgKind::CAPSET.0 => {
                return Err(invalid_field_err!(
                    "msgType",
                    "NOW_CHANNEL_CAPSET_MSG is not allowed on this channel"
                ));
            }
            (NowMessageClass::CHANNEL, kind) if kind == NowChannelMsgKind::HEARTBEAT.0 => {
                Self::Heartbeat(NowChannelHeartbeatMsg::default())
            }
            (NowMessageClass::CHANNEL, kind) if kind == NowChannelMsgKind::CLOSE.0 => {
                // NOW-PROTO's own decoder keeps the status exactly as sent.
                Self::Close(NowChannelCloseMsg::decode(&mut ReadCursor::new(frame))?.into_owned())
            }
            (NowBrowserMessageClass::CHANNEL, NowBrowserChannelMsgKind::CAPSET) => {
                Self::Capset(NowBrowserCapsetMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::CHANNEL, NowBrowserChannelMsgKind::RESYNC) => Self::Resync(NowBrowserResyncMsg),
            (NowBrowserMessageClass::CHANNEL, NowBrowserChannelMsgKind::CANCEL) => {
                Self::Cancel(NowBrowserCancelMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::STATE) => {
                Self::TabState(NowBrowserTabStateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::CLOSED) => {
                Self::TabClosed(NowBrowserTabClosedMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::COMMAND) => {
                Self::TabCommand(NowBrowserTabCommandMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::INDICATORS) => {
                Self::TabIndicators(NowBrowserTabIndicatorsMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::FULLSCREEN) => {
                Self::TabFullscreen(NowBrowserTabFullscreenMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::STATUS_TEXT) => {
                Self::TabStatusText(NowBrowserTabStatusTextMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::FIND_RESULT) => {
                Self::TabFindResult(NowBrowserTabFindResultMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::HISTORY_REQ) => {
                Self::TabHistoryReq(NowBrowserTabHistoryReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::HISTORY_RSP) => {
                Self::TabHistoryRsp(NowBrowserTabHistoryRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::OMNIBOX_QUERY) => {
                Self::OmniboxQuery(NowBrowserOmniboxQueryMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TAB, NowBrowserTabMsgKind::OMNIBOX_RESULT) => {
                Self::OmniboxResult(NowBrowserOmniboxResultMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::REQ) => {
                Self::PromptReq(NowBrowserPromptReqMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::RSP) => {
                Self::PromptRsp(NowBrowserPromptRspMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::CANCEL) => {
                Self::PromptCancel(NowBrowserPromptCancelMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::CHOOSER_ITEMS) => {
                Self::ChooserItems(NowBrowserChooserItemsMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::CHOOSER_STATE) => {
                Self::ChooserState(NowBrowserChooserStateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::CHOOSER_ACTION) => {
                Self::ChooserAction(NowBrowserChooserActionMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::SITE_PERMISSIONS_REQ) => {
                Self::SitePermissionsReq(NowBrowserSitePermissionsReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::SITE_PERMISSIONS_RSP) => {
                Self::SitePermissionsRsp(NowBrowserSitePermissionsRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PROMPT, NowBrowserPromptMsgKind::SITE_PERMISSION_SET) => {
                Self::SitePermissionSet(NowBrowserSitePermissionSetMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::POPUP, NowBrowserPopupMsgKind::SHOW) => {
                Self::PopupShow(NowBrowserPopupShowMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::POPUP, NowBrowserPopupMsgKind::UPDATE) => {
                Self::PopupUpdate(NowBrowserPopupUpdateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::POPUP, NowBrowserPopupMsgKind::HIDE) => {
                Self::PopupHide(NowBrowserPopupHideMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::POPUP, NowBrowserPopupMsgKind::RSP) => {
                Self::PopupRsp(NowBrowserPopupRspMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::POPUP, NowBrowserPopupMsgKind::EVENT) => {
                Self::PopupEvent(NowBrowserPopupEventMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::POPUP, NowBrowserPopupMsgKind::TOOLTIP) => {
                Self::Tooltip(NowBrowserTooltipMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PICKER, NowBrowserPickerMsgKind::REQ) => {
                Self::PickerReq(NowBrowserPickerReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PICKER, NowBrowserPickerMsgKind::RSP) => {
                Self::PickerRsp(NowBrowserPickerRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PICKER, NowBrowserPickerMsgKind::CANCEL) => {
                Self::PickerCancel(NowBrowserPickerCancelMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::PICKER, NowBrowserPickerMsgKind::FILES) => {
                Self::PickerFiles(NowBrowserPickerFilesMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::OPEN) => {
                Self::TransferOpen(NowBrowserTransferOpenMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::READ_REQ) => {
                Self::TransferReadReq(NowBrowserTransferReadReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::READ_RSP) => {
                Self::TransferReadRsp(NowBrowserTransferReadRspMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::WRITE_REQ) => {
                Self::TransferWriteReq(NowBrowserTransferWriteReqMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::WRITE_RSP) => {
                Self::TransferWriteRsp(NowBrowserTransferWriteRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::PUSH) => {
                Self::TransferPush(NowBrowserTransferPushMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::CREDIT) => {
                Self::TransferCredit(NowBrowserTransferCreditMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::CLOSE) => {
                Self::TransferClose(NowBrowserTransferCloseMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::COMMIT_REQ) => {
                Self::TransferCommitReq(NowBrowserTransferCommitReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::COMMIT_RSP) => {
                Self::TransferCommitRsp(NowBrowserTransferCommitRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::IMAGE_PUT) => {
                Self::ImagePut(NowBrowserImagePutMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::TRANSFER, NowBrowserTransferMsgKind::IMAGE_DELETE) => {
                Self::ImageDelete(NowBrowserImageDeleteMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::DOWNLOAD, NowBrowserDownloadMsgKind::STATE) => {
                Self::DownloadState(NowBrowserDownloadStateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::DOWNLOAD, NowBrowserDownloadMsgKind::ACTION) => {
                Self::DownloadAction(NowBrowserDownloadActionMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::DOWNLOAD, NowBrowserDownloadMsgKind::REMOVED) => {
                Self::DownloadRemoved(NowBrowserDownloadRemovedMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::NOTIFICATION, NowBrowserNotificationMsgKind::SHOW) => {
                Self::NotificationShow(NowBrowserNotificationShowMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::NOTIFICATION, NowBrowserNotificationMsgKind::CLOSE) => {
                Self::NotificationClose(NowBrowserNotificationCloseMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::NOTIFICATION, NowBrowserNotificationMsgKind::EVENT) => {
                Self::NotificationEvent(NowBrowserNotificationEventMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::HANDOFF, NowBrowserHandoffMsgKind::OPEN_EXTERNAL_REQ) => {
                Self::OpenExternalReq(NowBrowserOpenExternalReqMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::HANDOFF, NowBrowserHandoffMsgKind::OPEN_EXTERNAL_RSP) => {
                Self::OpenExternalRsp(NowBrowserOpenExternalRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::HANDOFF, NowBrowserHandoffMsgKind::SHARE_REQ) => {
                Self::ShareReq(NowBrowserShareReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::HANDOFF, NowBrowserHandoffMsgKind::SHARE_RSP) => {
                Self::ShareRsp(NowBrowserShareRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::HANDOFF, NowBrowserHandoffMsgKind::OPEN_URL) => {
                Self::OpenUrl(NowBrowserOpenUrlMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::MEDIA, NowBrowserMediaMsgKind::SESSION) => {
                Self::MediaSession(NowBrowserMediaSessionMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::MEDIA, NowBrowserMediaMsgKind::CLEARED) => {
                Self::MediaCleared(NowBrowserMediaClearedMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::MEDIA, NowBrowserMediaMsgKind::ACTION) => {
                Self::MediaAction(NowBrowserMediaActionMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::ENV, NowBrowserEnvMsgKind::UPDATE) => {
                Self::EnvUpdate(NowBrowserEnvUpdateMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::ENV, NowBrowserEnvMsgKind::SENSOR_START) => {
                Self::SensorStart(NowBrowserSensorStartMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::ENV, NowBrowserEnvMsgKind::SENSOR_STOP) => {
                Self::SensorStop(NowBrowserSensorStopMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::ENV, NowBrowserEnvMsgKind::SENSOR_DATA) => {
                Self::SensorData(NowBrowserSensorDataMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TEXT, NowBrowserTextMsgKind::STATE) => {
                Self::TextState(NowBrowserTextStateMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TEXT, NowBrowserTextMsgKind::COMPOSITION) => {
                Self::TextComposition(NowBrowserTextCompositionMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::TEXT, NowBrowserTextMsgKind::COMMIT) => {
                Self::TextCommit(NowBrowserTextCommitMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::FORM) => {
                Self::CredForm(NowBrowserCredFormMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::SUGGESTIONS) => {
                Self::CredSuggestions(NowBrowserCredSuggestionsMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::FILL_REQ) => {
                Self::CredFillReq(NowBrowserCredFillReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::FILL_RSP) => {
                Self::CredFillRsp(NowBrowserCredFillRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::SAVE_REQ) => {
                Self::CredSaveReq(NowBrowserCredSaveReqMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::SAVE_RSP) => {
                Self::CredSaveRsp(NowBrowserCredSaveRspMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::CERT_SELECT_REQ) => {
                Self::CertSelectReq(NowBrowserCertSelectReqMsg::decode_body(header.flags, src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::CERT_SELECT_RSP) => {
                Self::CertSelectRsp(NowBrowserCertSelectRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::CERT_SIGN_REQ) => {
                Self::CertSignReq(NowBrowserCertSignReqMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::CERT_SIGN_RSP) => {
                Self::CertSignRsp(NowBrowserCertSignRspMsg::decode_body(src)?)
            }
            (NowBrowserMessageClass::CRED, NowBrowserCredMsgKind::CERT_RELEASE) => {
                Self::CertRelease(NowBrowserCertReleaseMsg::decode_body(src)?)
            }
            (class, kind) => Self::Unknown {
                class,
                kind,
                flags: header.flags,
                body: body.to_vec(),
            },
        };
        Ok(message)
    }
}

impl Encode for NowBrowserMessage {
    fn encode(&self, dst: &mut WriteCursor<'_>) -> EncodeResult<()> {
        match self {
            Self::Heartbeat(message) => message.encode(dst),
            Self::Close(message) => message.encode(dst),
            Self::Capset(message) => message.encode(dst),
            Self::Resync(message) => message.encode(dst),
            Self::Cancel(message) => message.encode(dst),
            Self::TabState(message) => message.encode(dst),
            Self::TabClosed(message) => message.encode(dst),
            Self::TabCommand(message) => message.encode(dst),
            Self::TabIndicators(message) => message.encode(dst),
            Self::TabFullscreen(message) => message.encode(dst),
            Self::TabStatusText(message) => message.encode(dst),
            Self::TabFindResult(message) => message.encode(dst),
            Self::TabHistoryReq(message) => message.encode(dst),
            Self::TabHistoryRsp(message) => message.encode(dst),
            Self::OmniboxQuery(message) => message.encode(dst),
            Self::OmniboxResult(message) => message.encode(dst),
            Self::PromptReq(message) => message.encode(dst),
            Self::PromptRsp(message) => message.encode(dst),
            Self::PromptCancel(message) => message.encode(dst),
            Self::ChooserItems(message) => message.encode(dst),
            Self::ChooserState(message) => message.encode(dst),
            Self::ChooserAction(message) => message.encode(dst),
            Self::SitePermissionsReq(message) => message.encode(dst),
            Self::SitePermissionsRsp(message) => message.encode(dst),
            Self::SitePermissionSet(message) => message.encode(dst),
            Self::PopupShow(message) => message.encode(dst),
            Self::PopupUpdate(message) => message.encode(dst),
            Self::PopupHide(message) => message.encode(dst),
            Self::PopupRsp(message) => message.encode(dst),
            Self::PopupEvent(message) => message.encode(dst),
            Self::Tooltip(message) => message.encode(dst),
            Self::PickerReq(message) => message.encode(dst),
            Self::PickerRsp(message) => message.encode(dst),
            Self::PickerCancel(message) => message.encode(dst),
            Self::PickerFiles(message) => message.encode(dst),
            Self::TransferOpen(message) => message.encode(dst),
            Self::TransferReadReq(message) => message.encode(dst),
            Self::TransferReadRsp(message) => message.encode(dst),
            Self::TransferWriteReq(message) => message.encode(dst),
            Self::TransferWriteRsp(message) => message.encode(dst),
            Self::TransferPush(message) => message.encode(dst),
            Self::TransferCredit(message) => message.encode(dst),
            Self::TransferClose(message) => message.encode(dst),
            Self::TransferCommitReq(message) => message.encode(dst),
            Self::TransferCommitRsp(message) => message.encode(dst),
            Self::ImagePut(message) => message.encode(dst),
            Self::ImageDelete(message) => message.encode(dst),
            Self::DownloadState(message) => message.encode(dst),
            Self::DownloadAction(message) => message.encode(dst),
            Self::DownloadRemoved(message) => message.encode(dst),
            Self::NotificationShow(message) => message.encode(dst),
            Self::NotificationClose(message) => message.encode(dst),
            Self::NotificationEvent(message) => message.encode(dst),
            Self::OpenExternalReq(message) => message.encode(dst),
            Self::OpenExternalRsp(message) => message.encode(dst),
            Self::ShareReq(message) => message.encode(dst),
            Self::ShareRsp(message) => message.encode(dst),
            Self::OpenUrl(message) => message.encode(dst),
            Self::MediaSession(message) => message.encode(dst),
            Self::MediaCleared(message) => message.encode(dst),
            Self::MediaAction(message) => message.encode(dst),
            Self::EnvUpdate(message) => message.encode(dst),
            Self::SensorStart(message) => message.encode(dst),
            Self::SensorStop(message) => message.encode(dst),
            Self::SensorData(message) => message.encode(dst),
            Self::TextState(message) => message.encode(dst),
            Self::TextComposition(message) => message.encode(dst),
            Self::TextCommit(message) => message.encode(dst),
            Self::CredForm(message) => message.encode(dst),
            Self::CredSuggestions(message) => message.encode(dst),
            Self::CredFillReq(message) => message.encode(dst),
            Self::CredFillRsp(message) => message.encode(dst),
            Self::CredSaveReq(message) => message.encode(dst),
            Self::CredSaveRsp(message) => message.encode(dst),
            Self::CertSelectReq(message) => message.encode(dst),
            Self::CertSelectRsp(message) => message.encode(dst),
            Self::CertSignReq(message) => message.encode(dst),
            Self::CertSignRsp(message) => message.encode(dst),
            Self::CertRelease(message) => message.encode(dst),
            Self::Unknown {
                class,
                kind,
                flags,
                body,
            } => {
                let header = NowHeader {
                    size: u32::try_from(body.len()).map_err(|_| invalid_field_err!("msgSize", "message too large"))?,
                    class: *class,
                    kind: *kind,
                    flags: *flags,
                };
                ensure_size!(ctx: Self::NAME, in: dst, size: self.size());
                header.encode(dst)?;
                dst.write_slice(body);
                Ok(())
            }
        }
    }

    fn name(&self) -> &'static str {
        match self {
            Self::Heartbeat(message) => message.name(),
            Self::Close(message) => message.name(),
            Self::Capset(message) => message.name(),
            Self::Resync(message) => message.name(),
            Self::Cancel(message) => message.name(),
            Self::TabState(message) => message.name(),
            Self::TabClosed(message) => message.name(),
            Self::TabCommand(message) => message.name(),
            Self::TabIndicators(message) => message.name(),
            Self::TabFullscreen(message) => message.name(),
            Self::TabStatusText(message) => message.name(),
            Self::TabFindResult(message) => message.name(),
            Self::TabHistoryReq(message) => message.name(),
            Self::TabHistoryRsp(message) => message.name(),
            Self::OmniboxQuery(message) => message.name(),
            Self::OmniboxResult(message) => message.name(),
            Self::PromptReq(message) => message.name(),
            Self::PromptRsp(message) => message.name(),
            Self::PromptCancel(message) => message.name(),
            Self::ChooserItems(message) => message.name(),
            Self::ChooserState(message) => message.name(),
            Self::ChooserAction(message) => message.name(),
            Self::SitePermissionsReq(message) => message.name(),
            Self::SitePermissionsRsp(message) => message.name(),
            Self::SitePermissionSet(message) => message.name(),
            Self::PopupShow(message) => message.name(),
            Self::PopupUpdate(message) => message.name(),
            Self::PopupHide(message) => message.name(),
            Self::PopupRsp(message) => message.name(),
            Self::PopupEvent(message) => message.name(),
            Self::Tooltip(message) => message.name(),
            Self::PickerReq(message) => message.name(),
            Self::PickerRsp(message) => message.name(),
            Self::PickerCancel(message) => message.name(),
            Self::PickerFiles(message) => message.name(),
            Self::TransferOpen(message) => message.name(),
            Self::TransferReadReq(message) => message.name(),
            Self::TransferReadRsp(message) => message.name(),
            Self::TransferWriteReq(message) => message.name(),
            Self::TransferWriteRsp(message) => message.name(),
            Self::TransferPush(message) => message.name(),
            Self::TransferCredit(message) => message.name(),
            Self::TransferClose(message) => message.name(),
            Self::TransferCommitReq(message) => message.name(),
            Self::TransferCommitRsp(message) => message.name(),
            Self::ImagePut(message) => message.name(),
            Self::ImageDelete(message) => message.name(),
            Self::DownloadState(message) => message.name(),
            Self::DownloadAction(message) => message.name(),
            Self::DownloadRemoved(message) => message.name(),
            Self::NotificationShow(message) => message.name(),
            Self::NotificationClose(message) => message.name(),
            Self::NotificationEvent(message) => message.name(),
            Self::OpenExternalReq(message) => message.name(),
            Self::OpenExternalRsp(message) => message.name(),
            Self::ShareReq(message) => message.name(),
            Self::ShareRsp(message) => message.name(),
            Self::OpenUrl(message) => message.name(),
            Self::MediaSession(message) => message.name(),
            Self::MediaCleared(message) => message.name(),
            Self::MediaAction(message) => message.name(),
            Self::EnvUpdate(message) => message.name(),
            Self::SensorStart(message) => message.name(),
            Self::SensorStop(message) => message.name(),
            Self::SensorData(message) => message.name(),
            Self::TextState(message) => message.name(),
            Self::TextComposition(message) => message.name(),
            Self::TextCommit(message) => message.name(),
            Self::CredForm(message) => message.name(),
            Self::CredSuggestions(message) => message.name(),
            Self::CredFillReq(message) => message.name(),
            Self::CredFillRsp(message) => message.name(),
            Self::CredSaveReq(message) => message.name(),
            Self::CredSaveRsp(message) => message.name(),
            Self::CertSelectReq(message) => message.name(),
            Self::CertSelectRsp(message) => message.name(),
            Self::CertSignReq(message) => message.name(),
            Self::CertSignRsp(message) => message.name(),
            Self::CertRelease(message) => message.name(),
            Self::Unknown { .. } => Self::NAME,
        }
    }

    fn size(&self) -> usize {
        match self {
            Self::Heartbeat(message) => message.size(),
            Self::Close(message) => message.size(),
            Self::Capset(message) => message.size(),
            Self::Resync(message) => message.size(),
            Self::Cancel(message) => message.size(),
            Self::TabState(message) => message.size(),
            Self::TabClosed(message) => message.size(),
            Self::TabCommand(message) => message.size(),
            Self::TabIndicators(message) => message.size(),
            Self::TabFullscreen(message) => message.size(),
            Self::TabStatusText(message) => message.size(),
            Self::TabFindResult(message) => message.size(),
            Self::TabHistoryReq(message) => message.size(),
            Self::TabHistoryRsp(message) => message.size(),
            Self::OmniboxQuery(message) => message.size(),
            Self::OmniboxResult(message) => message.size(),
            Self::PromptReq(message) => message.size(),
            Self::PromptRsp(message) => message.size(),
            Self::PromptCancel(message) => message.size(),
            Self::ChooserItems(message) => message.size(),
            Self::ChooserState(message) => message.size(),
            Self::ChooserAction(message) => message.size(),
            Self::SitePermissionsReq(message) => message.size(),
            Self::SitePermissionsRsp(message) => message.size(),
            Self::SitePermissionSet(message) => message.size(),
            Self::PopupShow(message) => message.size(),
            Self::PopupUpdate(message) => message.size(),
            Self::PopupHide(message) => message.size(),
            Self::PopupRsp(message) => message.size(),
            Self::PopupEvent(message) => message.size(),
            Self::Tooltip(message) => message.size(),
            Self::PickerReq(message) => message.size(),
            Self::PickerRsp(message) => message.size(),
            Self::PickerCancel(message) => message.size(),
            Self::PickerFiles(message) => message.size(),
            Self::TransferOpen(message) => message.size(),
            Self::TransferReadReq(message) => message.size(),
            Self::TransferReadRsp(message) => message.size(),
            Self::TransferWriteReq(message) => message.size(),
            Self::TransferWriteRsp(message) => message.size(),
            Self::TransferPush(message) => message.size(),
            Self::TransferCredit(message) => message.size(),
            Self::TransferClose(message) => message.size(),
            Self::TransferCommitReq(message) => message.size(),
            Self::TransferCommitRsp(message) => message.size(),
            Self::ImagePut(message) => message.size(),
            Self::ImageDelete(message) => message.size(),
            Self::DownloadState(message) => message.size(),
            Self::DownloadAction(message) => message.size(),
            Self::DownloadRemoved(message) => message.size(),
            Self::NotificationShow(message) => message.size(),
            Self::NotificationClose(message) => message.size(),
            Self::NotificationEvent(message) => message.size(),
            Self::OpenExternalReq(message) => message.size(),
            Self::OpenExternalRsp(message) => message.size(),
            Self::ShareReq(message) => message.size(),
            Self::ShareRsp(message) => message.size(),
            Self::OpenUrl(message) => message.size(),
            Self::MediaSession(message) => message.size(),
            Self::MediaCleared(message) => message.size(),
            Self::MediaAction(message) => message.size(),
            Self::EnvUpdate(message) => message.size(),
            Self::SensorStart(message) => message.size(),
            Self::SensorStop(message) => message.size(),
            Self::SensorData(message) => message.size(),
            Self::TextState(message) => message.size(),
            Self::TextComposition(message) => message.size(),
            Self::TextCommit(message) => message.size(),
            Self::CredForm(message) => message.size(),
            Self::CredSuggestions(message) => message.size(),
            Self::CredFillReq(message) => message.size(),
            Self::CredFillRsp(message) => message.size(),
            Self::CredSaveReq(message) => message.size(),
            Self::CredSaveRsp(message) => message.size(),
            Self::CertSelectReq(message) => message.size(),
            Self::CertSelectRsp(message) => message.size(),
            Self::CertSignReq(message) => message.size(),
            Self::CertSignRsp(message) => message.size(),
            Self::CertRelease(message) => message.size(),
            Self::Unknown { body, .. } => NowHeader::FIXED_PART_SIZE.saturating_add(body.len()),
        }
    }
}

impl Decode<'_> for NowBrowserMessage {
    /// Decodes one message. Fields a newer minor version appends to a known message are skipped.
    fn decode(src: &mut ReadCursor<'_>) -> DecodeResult<Self> {
        let frame = src.remaining();
        let header = NowHeader::decode(src)?;
        let size =
            usize::try_from(header.size).map_err(|_| invalid_field_err!("msgSize", "message size does not fit"))?;
        ensure_size!(ctx: Self::NAME, in: src, size: size);
        let body = src.read_slice(size);
        let frame = frame
            .get(..NowHeader::FIXED_PART_SIZE.saturating_add(size))
            .ok_or_else(|| invalid_field_err!("msgSize", "message size does not fit"))?;
        Self::decode_frame(&header, frame, body)
    }
}

macro_rules! impl_from_message {
    ($variant:ident, $ty:ty) => {
        impl From<$ty> for NowBrowserMessage {
            fn from(message: $ty) -> Self {
                Self::$variant(message)
            }
        }
    };
}

impl_from_message!(Heartbeat, NowChannelHeartbeatMsg);
impl_from_message!(Close, OwnedNowChannelCloseMsg);
impl_from_message!(Capset, NowBrowserCapsetMsg);
impl_from_message!(Resync, NowBrowserResyncMsg);
impl_from_message!(Cancel, NowBrowserCancelMsg);
impl_from_message!(TabState, NowBrowserTabStateMsg);
impl_from_message!(TabClosed, NowBrowserTabClosedMsg);
impl_from_message!(TabCommand, NowBrowserTabCommandMsg);
impl_from_message!(TabIndicators, NowBrowserTabIndicatorsMsg);
impl_from_message!(TabFullscreen, NowBrowserTabFullscreenMsg);
impl_from_message!(TabStatusText, NowBrowserTabStatusTextMsg);
impl_from_message!(TabFindResult, NowBrowserTabFindResultMsg);
impl_from_message!(TabHistoryReq, NowBrowserTabHistoryReqMsg);
impl_from_message!(TabHistoryRsp, NowBrowserTabHistoryRspMsg);
impl_from_message!(OmniboxQuery, NowBrowserOmniboxQueryMsg);
impl_from_message!(OmniboxResult, NowBrowserOmniboxResultMsg);
impl_from_message!(PromptReq, NowBrowserPromptReqMsg);
impl_from_message!(PromptRsp, NowBrowserPromptRspMsg);
impl_from_message!(PromptCancel, NowBrowserPromptCancelMsg);
impl_from_message!(ChooserItems, NowBrowserChooserItemsMsg);
impl_from_message!(ChooserState, NowBrowserChooserStateMsg);
impl_from_message!(ChooserAction, NowBrowserChooserActionMsg);
impl_from_message!(SitePermissionsReq, NowBrowserSitePermissionsReqMsg);
impl_from_message!(SitePermissionsRsp, NowBrowserSitePermissionsRspMsg);
impl_from_message!(SitePermissionSet, NowBrowserSitePermissionSetMsg);
impl_from_message!(PopupShow, NowBrowserPopupShowMsg);
impl_from_message!(PopupUpdate, NowBrowserPopupUpdateMsg);
impl_from_message!(PopupHide, NowBrowserPopupHideMsg);
impl_from_message!(PopupRsp, NowBrowserPopupRspMsg);
impl_from_message!(PopupEvent, NowBrowserPopupEventMsg);
impl_from_message!(Tooltip, NowBrowserTooltipMsg);
impl_from_message!(PickerReq, NowBrowserPickerReqMsg);
impl_from_message!(PickerRsp, NowBrowserPickerRspMsg);
impl_from_message!(PickerCancel, NowBrowserPickerCancelMsg);
impl_from_message!(PickerFiles, NowBrowserPickerFilesMsg);
impl_from_message!(TransferOpen, NowBrowserTransferOpenMsg);
impl_from_message!(TransferReadReq, NowBrowserTransferReadReqMsg);
impl_from_message!(TransferReadRsp, NowBrowserTransferReadRspMsg);
impl_from_message!(TransferWriteReq, NowBrowserTransferWriteReqMsg);
impl_from_message!(TransferWriteRsp, NowBrowserTransferWriteRspMsg);
impl_from_message!(TransferPush, NowBrowserTransferPushMsg);
impl_from_message!(TransferCredit, NowBrowserTransferCreditMsg);
impl_from_message!(TransferClose, NowBrowserTransferCloseMsg);
impl_from_message!(TransferCommitReq, NowBrowserTransferCommitReqMsg);
impl_from_message!(TransferCommitRsp, NowBrowserTransferCommitRspMsg);
impl_from_message!(ImagePut, NowBrowserImagePutMsg);
impl_from_message!(ImageDelete, NowBrowserImageDeleteMsg);
impl_from_message!(DownloadState, NowBrowserDownloadStateMsg);
impl_from_message!(DownloadAction, NowBrowserDownloadActionMsg);
impl_from_message!(DownloadRemoved, NowBrowserDownloadRemovedMsg);
impl_from_message!(NotificationShow, NowBrowserNotificationShowMsg);
impl_from_message!(NotificationClose, NowBrowserNotificationCloseMsg);
impl_from_message!(NotificationEvent, NowBrowserNotificationEventMsg);
impl_from_message!(OpenExternalReq, NowBrowserOpenExternalReqMsg);
impl_from_message!(OpenExternalRsp, NowBrowserOpenExternalRspMsg);
impl_from_message!(ShareReq, NowBrowserShareReqMsg);
impl_from_message!(ShareRsp, NowBrowserShareRspMsg);
impl_from_message!(OpenUrl, NowBrowserOpenUrlMsg);
impl_from_message!(MediaSession, NowBrowserMediaSessionMsg);
impl_from_message!(MediaCleared, NowBrowserMediaClearedMsg);
impl_from_message!(MediaAction, NowBrowserMediaActionMsg);
impl_from_message!(EnvUpdate, NowBrowserEnvUpdateMsg);
impl_from_message!(SensorStart, NowBrowserSensorStartMsg);
impl_from_message!(SensorStop, NowBrowserSensorStopMsg);
impl_from_message!(SensorData, NowBrowserSensorDataMsg);
impl_from_message!(TextState, NowBrowserTextStateMsg);
impl_from_message!(TextComposition, NowBrowserTextCompositionMsg);
impl_from_message!(TextCommit, NowBrowserTextCommitMsg);
impl_from_message!(CredForm, NowBrowserCredFormMsg);
impl_from_message!(CredSuggestions, NowBrowserCredSuggestionsMsg);
impl_from_message!(CredFillReq, NowBrowserCredFillReqMsg);
impl_from_message!(CredFillRsp, NowBrowserCredFillRspMsg);
impl_from_message!(CredSaveReq, NowBrowserCredSaveReqMsg);
impl_from_message!(CredSaveRsp, NowBrowserCredSaveRspMsg);
impl_from_message!(CertSelectReq, NowBrowserCertSelectReqMsg);
impl_from_message!(CertSelectRsp, NowBrowserCertSelectRspMsg);
impl_from_message!(CertSignReq, NowBrowserCertSignReqMsg);
impl_from_message!(CertSignRsp, NowBrowserCertSignRspMsg);
impl_from_message!(CertRelease, NowBrowserCertReleaseMsg);
