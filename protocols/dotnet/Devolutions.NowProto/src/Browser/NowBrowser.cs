namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// NOW-BROWSER channel constants.
    ///
    /// NOW-BROWSER: the browser interface extension of NOW-PROTO
    /// </summary>
    public static class NowBrowser
    {
        /// <summary>
        /// The name of the dynamic virtual channel NOW-BROWSER runs on.
        /// </summary>
        public const string ChannelName = "Devolutions::Now::Browser";

        /// <summary>
        /// The protocol version this library implements.
        /// </summary>
        public const ushort VersionMajor = 1;

        public const ushort VersionMinor = 0;

        /// <summary>
        /// The largest message a side accepts unless it says otherwise.
        /// </summary>
        public const uint DefaultMaxMessageSize = 1024 * 1024;

        /// <summary>
        /// The smallest maxMessageSize a side may announce, so a 64 KiB transfer chunk always fits.
        /// </summary>
        public const uint MinMaxMessageSize = 128 * 1024;

        /// <summary>
        /// The bit set in identifiers the client allocates, so that they never collide with the server's.
        ///
        /// NOW-BROWSER: NOW_BROWSER_ID
        /// </summary>
        public const uint ClientAllocatedId = 0x8000_0000;

        /// <summary>
        /// Returns whether <paramref name="message"/> is a NOW-PROTO channel capset
        /// (<c>NOW_CHANNEL_CAPSET_MSG</c>, class <c>0x10</c>, kind <c>0x01</c>), which is forbidden on
        /// the NOW-BROWSER channel.
        /// </summary>
        public static bool IsForbiddenChannelCapset(this NowMessage.NowMessageView message) =>
            message.MessageClass == NowMessage.ClassChannel
            && message.MessageKind == (byte)ChannelMessageKind.Capset;
    }

    /// <summary>
    /// NOW-BROWSER message classes. Their values do not overlap NOW-PROTO's, whose channel heartbeat
    /// and close messages the channel reuses unchanged.
    /// </summary>
    public static class NowBrowserMessageClass
    {
        public const byte Channel = 0x20;
        public const byte Tab = 0x21;
        public const byte Prompt = 0x22;
        public const byte Popup = 0x23;
        public const byte Picker = 0x24;
        public const byte Transfer = 0x25;
        public const byte Download = 0x26;
        public const byte Notification = 0x27;
        public const byte Handoff = 0x28;
        public const byte Media = 0x29;
        public const byte Env = 0x2A;
        public const byte Text = 0x2B;
        public const byte Cred = 0x2C;
    }

    /// <summary>
    /// Message types of the NOW-BROWSER channel class.
    /// </summary>
    public enum BrowserChannelMessageKind : byte
    {
        Capset = 0x01,
        Resync = 0x02,
        Cancel = 0x03,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER tab class.
    /// </summary>
    public enum BrowserTabMessageKind : byte
    {
        State = 0x01,
        Closed = 0x02,
        Command = 0x03,
        Indicators = 0x04,
        Fullscreen = 0x05,
        StatusText = 0x06,
        FindResult = 0x07,
        HistoryReq = 0x08,
        HistoryRsp = 0x09,
        OmniboxQuery = 0x0A,
        OmniboxResult = 0x0B,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER prompt class.
    /// </summary>
    public enum BrowserPromptMessageKind : byte
    {
        Req = 0x01,
        Rsp = 0x02,
        Cancel = 0x03,
        ChooserItems = 0x04,
        ChooserState = 0x05,
        ChooserAction = 0x06,
        SitePermissionsReq = 0x07,
        SitePermissionsRsp = 0x08,
        SitePermissionSet = 0x09,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER popup class.
    /// </summary>
    public enum BrowserPopupMessageKind : byte
    {
        Show = 0x01,
        Update = 0x02,
        Hide = 0x03,
        Rsp = 0x04,
        Event = 0x05,
        Tooltip = 0x06,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER transfer class.
    /// </summary>
    public enum BrowserTransferMessageKind : byte
    {
        Open = 0x01,
        ReadReq = 0x02,
        ReadRsp = 0x03,
        WriteReq = 0x04,
        WriteRsp = 0x05,
        Push = 0x06,
        Credit = 0x07,
        Close = 0x08,
        ImagePut = 0x09,
        ImageDelete = 0x0A,
        CommitReq = 0x0B,
        CommitRsp = 0x0C,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER handoff class.
    /// </summary>
    public enum BrowserHandoffMessageKind : byte
    {
        OpenExternalReq = 0x01,
        OpenExternalRsp = 0x02,
        ShareReq = 0x03,
        ShareRsp = 0x04,
        OpenUrl = 0x05,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER environment class.
    /// </summary>
    public enum BrowserEnvMessageKind : byte
    {
        Update = 0x01,
        SensorStart = 0x02,
        SensorStop = 0x03,
        SensorData = 0x04,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER download class.
    /// </summary>
    public enum BrowserDownloadMessageKind : byte
    {
        State = 0x01,
        Action = 0x02,
        Removed = 0x03,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER picker class.
    /// </summary>
    public enum BrowserPickerMessageKind : byte
    {
        Req = 0x01,
        Rsp = 0x02,
        Cancel = 0x03,
        Files = 0x04,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER notification class.
    /// </summary>
    public enum BrowserNotificationMessageKind : byte
    {
        Show = 0x01,
        Close = 0x02,
        Event = 0x03,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER media class.
    /// </summary>
    public enum BrowserMediaMessageKind : byte
    {
        Session = 0x01,
        Cleared = 0x02,
        Action = 0x03,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER text input class.
    /// </summary>
    public enum BrowserTextMessageKind : byte
    {
        State = 0x01,
        Composition = 0x02,
        Commit = 0x03,
    }

    /// <summary>
    /// Message types of the NOW-BROWSER credential class.
    /// </summary>
    public enum BrowserCredMessageKind : byte
    {
        Form = 0x01,
        Suggestions = 0x02,
        FillReq = 0x03,
        FillRsp = 0x04,
        SaveReq = 0x05,
        SaveRsp = 0x06,
        CertSelectReq = 0x07,
        CertSelectRsp = 0x08,
        CertSignReq = 0x09,
        CertSignRsp = 0x0A,
        CertRelease = 0x0B,
    }
}