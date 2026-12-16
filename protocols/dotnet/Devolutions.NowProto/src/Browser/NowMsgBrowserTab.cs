using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// The fields a <see cref="NowMsgBrowserTabState"/> changes.
    /// </summary>
    [Flags]
    public enum NowBrowserTabChanged : uint
    {
        None = 0,
        State = 0x0000_0001,
        Index = 0x0000_0002,
        LoadProgress = 0x0000_0004,
        Zoom = 0x0000_0008,
        Security = 0x0000_0010,
        Favicon = 0x0000_0020,
        Title = 0x0000_0040,
        Url = 0x0000_0080,

        /// <summary>
        /// A navigation committed: the context names a new document.
        /// </summary>
        Document = 0x0000_0100,
        All = 0x0000_01FF,
    }

    /// <summary>
    /// A tab's state flags.
    /// </summary>
    [Flags]
    public enum NowBrowserTabFlags : uint
    {
        None = 0,

        /// <summary>
        /// The tab is the one shown in the remote desktop.
        /// </summary>
        Active = 0x0000_0001,
        Loading = 0x0000_0002,
        CanGoBack = 0x0000_0004,
        CanGoForward = 0x0000_0008,
        Audible = 0x0000_0010,
        Muted = 0x0000_0020,

        /// <summary>
        /// The tab's renderer process ended.
        /// </summary>
        Crashed = 0x0000_0040,
        Pinned = 0x0000_0080,

        /// <summary>
        /// A modal prompt blocks the tab.
        /// </summary>
        Blocked = 0x0000_0100,
    }

    /// <summary>
    /// The connection security of a tab's page. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserSecurity : byte
    {
        /// <summary>
        /// Not secure (HTTP), or not applicable.
        /// </summary>
        None = 0,
        Secure = 1,
        Warning = 2,
        Dangerous = 3,
        Internal = 4,
    }

    /// <summary>
    /// What a <see cref="NowMsgBrowserTabCommand"/> asks. A server ignores commands it does not know.
    /// </summary>
    public enum NowBrowserTabCommand : ushort
    {
        Navigate = 0x0001,
        Back = 0x0002,
        Forward = 0x0003,
        Reload = 0x0004,
        Stop = 0x0005,
        Home = 0x0006,
        NewTab = 0x0007,
        Activate = 0x0008,
        Close = 0x0009,
        Move = 0x000A,
        Duplicate = 0x000B,
        SetMuted = 0x000C,
        SetZoom = 0x000D,
        Print = 0x000E,
        SavePage = 0x000F,
        Find = 0x0010,
        StopFinding = 0x0011,
        ExitFullscreen = 0x0012,
        Edit = 0x0013,
        GoToHistoryEntry = 0x0014,
        SetPinned = 0x0015,
        ReloadCrashed = 0x0016,
    }

    /// <summary>
    /// Announces a tab or reports changes to it. Every field is always present: the first message
    /// for a tab sets every bit of Changed, and later ones repeat the fields they do not change.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_STATE_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabState(NowBrowserContext Context)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabState>
    {
        public NowBrowserTabChanged Changed { get; init; } = NowBrowserTabChanged.All;
        public NowBrowserTabFlags State { get; init; }

        /// <summary>
        /// The tab's position in the tab strip, from 0.
        /// </summary>
        public uint Index { get; init; }

        /// <summary>
        /// The tab that opened this one, or 0.
        /// </summary>
        public uint OpenerTabId { get; init; }

        /// <summary>
        /// Load progress in thousandths, from 0 to 1000.
        /// </summary>
        public uint LoadProgress { get; init; }

        public uint ZoomPercent { get; init; } = 100;
        public NowBrowserSecurity Security { get; init; }

        /// <summary>
        /// A NOW_BROWSER_IMAGE_REF for the tab's icon, 0 for none.
        /// </summary>
        public uint Favicon { get; init; }

        /// <summary>
        /// The page title. Page-controlled.
        /// </summary>
        public string Title { get; init; } = "";

        /// <summary>
        /// The URL to show in the address bar, formatted for display.
        /// </summary>
        public string Url { get; init; } = "";

        public NowBrowserOrigin Origin { get; init; } = NowBrowserOrigin.Empty;

        /// <summary>
        /// The server's description of the connection and certificate, empty if not applicable.
        /// </summary>
        public string SecuritySummary { get; init; } = "";

        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.State;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.State;

        // -- INowDeserialize --

        static NowMsgBrowserTabState INowDeserialize<NowMsgBrowserTabState>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var context = NowBrowserContext.Deserialize(cursor);
            var changed = (NowBrowserTabChanged)cursor.ReadUInt32Le();
            var state = (NowBrowserTabFlags)cursor.ReadUInt32Le();
            var index = cursor.ReadUInt32Le();
            var opener = cursor.ReadUInt32Le();
            var progress = cursor.ReadUInt32Le();
            var zoom = cursor.ReadUInt32Le();
            var security = (NowBrowserSecurity)cursor.ReadByte();
            var favicon = cursor.ReadUInt32Le();
            var title = cursor.ReadBrowserStr();
            var url = cursor.ReadBrowserStr();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var summary = cursor.ReadBrowserStr();
            return new NowMsgBrowserTabState(context)
            {
                Changed = changed,
                State = state,
                Index = index,
                OpenerTabId = opener,
                LoadProgress = progress,
                ZoomPercent = zoom,
                Security = security,
                Favicon = favicon,
                Title = title,
                Url = url,
                Origin = origin,
                SecuritySummary = summary,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => FixedPartSize
            + NowVarStr.LengthOf(Title)
            + NowVarStr.LengthOf(Url)
            + Origin.Size
            + NowVarStr.LengthOf(SecuritySummary);

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            Context.Serialize(cursor);
            cursor.WriteUint32Le((uint)Changed);
            cursor.WriteUint32Le((uint)State);
            cursor.WriteUint32Le(Index);
            cursor.WriteUint32Le(OpenerTabId);
            cursor.WriteUint32Le(LoadProgress);
            cursor.WriteUint32Le(ZoomPercent);
            cursor.WriteByte((byte)Security);
            cursor.WriteUint32Le(Favicon);
            cursor.WriteBrowserStr(Title);
            cursor.WriteBrowserStr(Url);
            Origin.Serialize(cursor);
            cursor.WriteBrowserStr(SecuritySummary);
        }

        private const uint FixedPartSize = NowBrowserContext.Size + 4 * 6 + 1 + 4;
    }

    /// <summary>
    /// Reports that a tab closed. Every outstanding request of the tab is cancelled with it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_CLOSED_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabClosed(uint TabId) : INowSerialize, INowDeserialize<NowMsgBrowserTabClosed>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.Closed;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.Closed;

        // -- INowDeserialize --

        static NowMsgBrowserTabClosed INowDeserialize<NowMsgBrowserTabClosed>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            return new NowMsgBrowserTabClosed(cursor.ReadUInt32Le());
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(TabId);
        }

        private const uint Size = 4;
    }

    /// <summary>
    /// Asks the server to act on a tab, as a toolbar button or menu entry would. Commands are
    /// fire-and-forget: their effect shows in later state messages. TabId is 0 for commands that
    /// create a tab.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_COMMAND_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabCommand(uint TabId, NowBrowserTabCommand Command)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabCommand>
    {
        /// <summary>
        /// Navigate dispositions.
        /// </summary>
        public const uint DispositionCurrent = 0;
        public const uint DispositionForegroundTab = 1;
        public const uint DispositionBackgroundTab = 2;
        public const uint DispositionWindow = 3;

        public uint Value { get; init; }
        public string Text { get; init; } = "";

        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.Command;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.Command;

        // -- INowDeserialize --

        static NowMsgBrowserTabCommand INowDeserialize<NowMsgBrowserTabCommand>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var tabId = cursor.ReadUInt32Le();
            var command = (NowBrowserTabCommand)cursor.ReadUInt16Le();
            var value = cursor.ReadUInt32Le();
            var text = cursor.ReadBrowserStr();
            return new NowMsgBrowserTabCommand(tabId, command) { Value = value, Text = text };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => FixedPartSize + NowVarStr.LengthOf(Text);

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(TabId);
            cursor.WriteUint16Le((ushort)Command);
            cursor.WriteUint32Le(Value);
            cursor.WriteBrowserStr(Text);
        }

        private const uint FixedPartSize = 10;
    }
}
