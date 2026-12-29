using Devolutions.NowProto.Exceptions;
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

        /// <summary>
        /// The fields of this state that differ from <paramref name="previous"/>, the last state sent
        /// for the same tab.
        /// </summary>
        public NowBrowserTabChanged ChangesSince(NowMsgBrowserTabState previous)
        {
            var changed = NowBrowserTabChanged.None;
            if (State != previous.State) changed |= NowBrowserTabChanged.State;
            if (Index != previous.Index) changed |= NowBrowserTabChanged.Index;
            if (LoadProgress != previous.LoadProgress) changed |= NowBrowserTabChanged.LoadProgress;
            if (ZoomPercent != previous.ZoomPercent) changed |= NowBrowserTabChanged.Zoom;
            if (Security != previous.Security || SecuritySummary != previous.SecuritySummary) changed |= NowBrowserTabChanged.Security;
            if (Favicon != previous.Favicon) changed |= NowBrowserTabChanged.Favicon;
            if (Title != previous.Title) changed |= NowBrowserTabChanged.Title;
            if (Url != previous.Url || Origin != previous.Origin) changed |= NowBrowserTabChanged.Url;
            if (Context.DocumentId != previous.Context.DocumentId) changed |= NowBrowserTabChanged.Document;
            return changed;
        }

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

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(Title)
            + NowVarStr.LengthOf(Url)
            + Origin.Size
            + NowVarStr.LengthOf(SecuritySummary)
        ));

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

        /// <summary>
        /// Find flag: search forward from the current match rather than backward.
        /// </summary>
        public const uint FindForward = 0x1;
        public const uint FindMatchCase = 0x2;

        /// <summary>
        /// Find flag: move to the next match of the same text rather than start a new search.
        /// </summary>
        public const uint FindNext = 0x4;

        /// <summary>
        /// Edit command values for <see cref="NowBrowserTabCommand.Edit"/>.
        /// </summary>
        public const uint EditUndo = 1;
        public const uint EditRedo = 2;
        public const uint EditCut = 3;
        public const uint EditCopy = 4;
        public const uint EditPaste = 5;
        public const uint EditPastePlainText = 6;
        public const uint EditSelectAll = 7;
        public const uint EditDelete = 8;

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
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Text)));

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

    /// <summary>
    /// The resources a tab uses, which the client shows outside the page.
    /// </summary>
    [Flags]
    public enum NowBrowserIndicators : uint
    {
        None = 0,
        Camera = 0x0000_0001,
        Microphone = 0x0000_0002,

        /// <summary>
        /// Screen, window or tab capture.
        /// </summary>
        ScreenCapture = 0x0000_0004,
        Location = 0x0000_0008,

        /// <summary>
        /// A USB, HID, serial or Bluetooth device.
        /// </summary>
        Device = 0x0000_0010,
        PointerLock = 0x0000_0020,
        KeyboardLock = 0x0000_0040,
        Midi = 0x0000_0080,

        /// <summary>
        /// The tab is being captured by another page.
        /// </summary>
        Captured = 0x0000_0100,
    }

    /// <summary>
    /// Reports what a tab is using, so the client can show it outside the page where the page cannot
    /// hide or imitate it. InUse None clears the tab's indicators; Origin is the origin using the
    /// resources.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_INDICATORS_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabIndicators(NowBrowserContext Context, NowBrowserIndicators InUse, NowBrowserOrigin Origin)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabIndicators>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.Indicators;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.Indicators;

        // -- INowDeserialize --

        static NowMsgBrowserTabIndicators INowDeserialize<NowMsgBrowserTabIndicators>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var context = NowBrowserContext.Deserialize(cursor);
            var inUse = (NowBrowserIndicators)cursor.ReadUInt32Le();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            return new NowMsgBrowserTabIndicators(context, inUse, origin);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + Origin.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            Context.Serialize(cursor);
            cursor.WriteUint32Le((uint)InUse);
            Origin.Serialize(cursor);
        }

        private const uint FixedPartSize = NowBrowserContext.Size + 4;
    }

    /// <summary>
    /// The flags of a <see cref="NowMsgBrowserTabFullscreen"/>.
    /// </summary>
    [Flags]
    public enum NowBrowserFullscreenFlags : ushort
    {
        None = 0,

        /// <summary>
        /// Set when the page enters fullscreen, clear when it leaves.
        ///
        /// NOW-BROWSER: NOW_BROWSER_FULLSCREEN_ENTERED
        /// </summary>
        Entered = 0x0001,

        /// <summary>
        /// The page also locked the keyboard, so the client's hint asks the user to press and hold
        /// Escape.
        ///
        /// NOW-BROWSER: NOW_BROWSER_FULLSCREEN_KEYBOARD_LOCK
        /// </summary>
        KeyboardLock = 0x0002,
    }

    /// <summary>
    /// Reports that a page entered or left fullscreen. On entry the client makes its window
    /// fullscreen if it can and shows its own hint naming the origin and how to leave; the user
    /// leaving fullscreen on the client sends the Exit fullscreen command. Origin is the origin that
    /// requested fullscreen.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_FULLSCREEN_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabFullscreen(NowBrowserContext Context, NowBrowserFullscreenFlags Flags, NowBrowserOrigin Origin)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabFullscreen>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.Fullscreen;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.Fullscreen;

        // -- INowDeserialize --

        static NowMsgBrowserTabFullscreen INowDeserialize<NowMsgBrowserTabFullscreen>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(NowBrowserContext.Size);
            var context = NowBrowserContext.Deserialize(cursor);
            var origin = NowBrowserOrigin.Deserialize(cursor);
            return new NowMsgBrowserTabFullscreen(context, (NowBrowserFullscreenFlags)flags, origin);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => (ushort)Flags;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(NowBrowserContext.Size + Origin.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(NowBrowserContext.Size);
            Context.Serialize(cursor);
            Origin.Serialize(cursor);
        }
    }

    /// <summary>
    /// Reports the status text, such as the target of a hovered link. Empty text hides it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_STATUS_TEXT_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabStatusText(uint TabId, string Text)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabStatusText>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.StatusText;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.StatusText;

        // -- INowDeserialize --

        static NowMsgBrowserTabStatusText INowDeserialize<NowMsgBrowserTabStatusText>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var tabId = cursor.ReadUInt32Le();
            var text = cursor.ReadBrowserStr();
            return new NowMsgBrowserTabStatusText(tabId, text);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Text)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(TabId);
            cursor.WriteBrowserStr(Text);
        }

        private const uint FixedPartSize = 4;
    }

    /// <summary>
    /// Reports find-in-page progress for the last Find command: the number of matches so far, the
    /// 1-based position of the highlighted match or 0, and the rectangle around it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_FIND_RESULT_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabFindResult(uint TabId, uint Matches, uint ActiveOrdinal, NowBrowserRect ActiveRect)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabFindResult>
    {
        /// <summary>
        /// The count of matches is final.
        /// </summary>
        public bool IsFinal { get; init; }

        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.FindResult;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.FindResult;

        // -- INowDeserialize --

        static NowMsgBrowserTabFindResult INowDeserialize<NowMsgBrowserTabFindResult>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var tabId = cursor.ReadUInt32Le();
            var matches = cursor.ReadUInt32Le();
            var activeOrdinal = cursor.ReadUInt32Le();
            var activeRect = NowBrowserRect.Deserialize(cursor);
            return new NowMsgBrowserTabFindResult(tabId, matches, activeOrdinal, activeRect)
            {
                IsFinal = (flags & FinalFlag) != 0,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => IsFinal ? FinalFlag : (ushort)0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(TabId);
            cursor.WriteUint32Le(Matches);
            cursor.WriteUint32Le(ActiveOrdinal);
            ActiveRect.Serialize(cursor);
        }

        /// <summary>
        /// NOW-BROWSER: NOW_BROWSER_FIND_FINAL
        /// </summary>
        private const ushort FinalFlag = 0x0001;

        private const uint Size = 12 + NowBrowserRect.Size;
    }

    /// <summary>
    /// Asks for a tab's session history, for a back or forward menu.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_HISTORY_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserTabHistoryReq(uint RequestId, uint TabId)
        : INowSerialize, INowDeserialize<NowMsgBrowserTabHistoryReq>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.HistoryReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.HistoryReq;

        // -- INowDeserialize --

        static NowMsgBrowserTabHistoryReq INowDeserialize<NowMsgBrowserTabHistoryReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var requestId = cursor.ReadUInt32Le();
            var tabId = cursor.ReadUInt32Le();
            return new NowMsgBrowserTabHistoryReq(requestId, tabId);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(TabId);
        }

        private const uint Size = 8;
    }

    /// <summary>
    /// One entry of a tab's session history: a NOW_BROWSER_IMAGE_REF for its icon (0 for none), the
    /// page title, which is page-controlled, and the URL formatted for display.
    /// </summary>
    public sealed record NowBrowserHistoryEntry(uint Icon, string Title, string Url)
    {
        internal uint Size => NowBrowserWire.CheckedSize(() => checked(4 + NowVarStr.LengthOf(Title) + NowVarStr.LengthOf(Url)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(Icon);
            cursor.WriteBrowserStr(Title);
            cursor.WriteBrowserStr(Url);
        }

        internal static NowBrowserHistoryEntry Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var icon = cursor.ReadUInt32Le();
            var title = cursor.ReadBrowserStr();
            var url = cursor.ReadBrowserStr();
            return new NowBrowserHistoryEntry(icon, title, url);
        }
    }

    /// <summary>
    /// The server's answer to a <see cref="NowMsgBrowserTabHistoryReq"/>: the tab's session history,
    /// oldest first.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TAB_HISTORY_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserTabHistoryRsp : INowSerialize, INowDeserialize<NowMsgBrowserTabHistoryRsp>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.HistoryRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.HistoryRsp;

        // -- INowDeserialize --

        /// <summary>
        /// A successful answer whose current index names no entry is malformed; an error answer's
        /// history is ignored.
        /// </summary>
        static NowMsgBrowserTabHistoryRsp INowDeserialize<NowMsgBrowserTabHistoryRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            cursor.EnsureEnoughBytes(4);
            var currentIndex = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            var entries = new List<NowBrowserHistoryEntry>();
            for (var i = 0; i < count; i++)
            {
                entries.Add(cursor.ReadRecord(NowBrowserHistoryEntry.Deserialize));
            }

            if (!status.IsSuccess)
            {
                return new NowMsgBrowserTabHistoryRsp(requestId, status, 0, []);
            }

            if (entries.Count > 0 && currentIndex >= entries.Count)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidHistoryIndex);
            }

            return new NowMsgBrowserTabHistoryRsp(requestId, status, currentIndex, entries);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            8
            + _status.Size
            + NowVarU32.LengthOf((uint)Entries.Count)
            + Entries.Aggregate(0u, (size, entry) => checked(size + NowBrowserWire.RecordSize(entry.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(CurrentIndex);
            cursor.WriteVarU32((uint)Entries.Count);
            foreach (var entry in Entries)
            {
                cursor.WriteRecord(entry.Size, entry.Serialize);
            }
        }

        // -- impl --

        private NowMsgBrowserTabHistoryRsp(
            uint requestId,
            NowStatus status,
            uint currentIndex,
            IReadOnlyList<NowBrowserHistoryEntry> entries
        )
        {
            RequestId = requestId;
            _status = status;
            CurrentIndex = currentIndex;
            Entries = entries;
        }

        /// <summary>
        /// A successful answer.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">
        /// When <paramref name="entries"/> is non-empty and <paramref name="currentIndex"/> names none of <paramref name="entries"/>.
        /// </exception>
        public NowMsgBrowserTabHistoryRsp(uint requestId, uint currentIndex, IReadOnlyList<NowBrowserHistoryEntry> entries)
            : this(requestId, NowStatus.Success(), currentIndex, entries)
        {
            if (entries.Count > 0)
            {
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(currentIndex, (uint)entries.Count);
            }
        }

        /// <summary>
        /// An answer reporting that the server failed, which carries no history.
        /// </summary>
        public static NowMsgBrowserTabHistoryRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserTabHistoryRsp(requestId, NowStatus.Error(error), 0, []);
        }

        public uint RequestId { get; }

        /// <summary>
        /// The index of the current entry in <see cref="Entries"/>. The Go to history entry command
        /// takes an offset from it.
        /// </summary>
        public uint CurrentIndex { get; }

        /// <summary>
        /// The entries, oldest first; empty in an error answer.
        /// </summary>
        public IReadOnlyList<NowBrowserHistoryEntry> Entries { get; }

        /// <summary>
        /// The entry the tab shows, null in an error answer.
        /// </summary>
        public NowBrowserHistoryEntry? CurrentEntry => CurrentIndex < Entries.Count ? Entries[(int)CurrentIndex] : null;

        public bool IsSuccess => _status.IsSuccess;

        /// <summary>
        /// Throws the server's error if the response carries one.
        /// </summary>
        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Sent as the user types in a client-drawn address bar. A new query replaces the previous one:
    /// the server sends nothing more for the earlier request, and the client ignores results for it
    /// that crossed the new query. Cursor is the caret position in Text, in UTF-16 code units.
    ///
    /// NOW-BROWSER: NOW_BROWSER_OMNIBOX_QUERY_MSG
    /// </summary>
    public sealed record NowMsgBrowserOmniboxQuery(uint RequestId, uint TabId, uint Cursor, string Text)
        : INowSerialize, INowDeserialize<NowMsgBrowserOmniboxQuery>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.OmniboxQuery;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.OmniboxQuery;

        // -- INowDeserialize --

        static NowMsgBrowserOmniboxQuery INowDeserialize<NowMsgBrowserOmniboxQuery>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var tabId = cursor.ReadUInt32Le();
            var caret = cursor.ReadUInt32Le();
            var text = cursor.ReadBrowserStr();
            return new NowMsgBrowserOmniboxQuery(requestId, tabId, caret, text);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Text)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(TabId);
            cursor.WriteUint32Le(Cursor);
            cursor.WriteBrowserStr(Text);
        }

        private const uint FixedPartSize = 12;
    }

    /// <summary>
    /// What an address bar suggestion is. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserOmniboxKind : byte
    {
        Url = 0,
        History = 1,
        Bookmark = 2,
        Search = 3,
        OpenTab = 4,

        /// <summary>
        /// A browser command.
        /// </summary>
        Command = 5,
    }

    /// <summary>
    /// One address bar suggestion: its kind, a NOW_BROWSER_IMAGE_REF for its icon (0 for none), the
    /// contents and description to show, and the text the client sends in a Navigate command when
    /// the user picks it.
    /// </summary>
    public sealed record NowBrowserOmniboxSuggestion(
        NowBrowserOmniboxKind Kind,
        uint Icon,
        string Contents,
        string Description,
        string NavigateText
    )
    {
        internal uint Size => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(Contents)
            + NowVarStr.LengthOf(Description)
            + NowVarStr.LengthOf(NavigateText)
        ));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteByte((byte)Kind);
            cursor.WriteUint32Le(Icon);
            cursor.WriteBrowserStr(Contents);
            cursor.WriteBrowserStr(Description);
            cursor.WriteBrowserStr(NavigateText);
        }

        internal static NowBrowserOmniboxSuggestion Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var kind = (NowBrowserOmniboxKind)cursor.ReadByte();
            var icon = cursor.ReadUInt32Le();
            var contents = cursor.ReadBrowserStr();
            var description = cursor.ReadBrowserStr();
            var navigateText = cursor.ReadBrowserStr();
            return new NowBrowserOmniboxSuggestion(kind, icon, contents, description, navigateText);
        }

        private const uint FixedPartSize = 5;
    }

    /// <summary>
    /// Address bar suggestions for a <see cref="NowMsgBrowserOmniboxQuery"/>: text the client may
    /// append after the typed text, selected, and the suggestions. Each result carries the complete
    /// suggestion list and replaces the previous one; a query gets results until one is final, or
    /// until a newer query replaces it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_OMNIBOX_RESULT_MSG
    /// </summary>
    public sealed record NowMsgBrowserOmniboxResult(
        uint RequestId,
        string InlineCompletion,
        IReadOnlyList<NowBrowserOmniboxSuggestion> Suggestions
    ) : INowSerialize, INowDeserialize<NowMsgBrowserOmniboxResult>
    {
        /// <summary>
        /// No more results follow for this request.
        /// </summary>
        public bool IsFinal { get; init; }

        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Tab;
        public static byte TypeMessageKind => (byte)BrowserTabMessageKind.OmniboxResult;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Tab;
        byte INowMessage.MessageKind => (byte)BrowserTabMessageKind.OmniboxResult;

        // -- INowDeserialize --

        static NowMsgBrowserOmniboxResult INowDeserialize<NowMsgBrowserOmniboxResult>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var inlineCompletion = cursor.ReadBrowserStr();
            var count = cursor.ReadCount();
            var suggestions = new List<NowBrowserOmniboxSuggestion>();
            for (var i = 0; i < count; i++)
            {
                suggestions.Add(cursor.ReadRecord(NowBrowserOmniboxSuggestion.Deserialize));
            }

            return new NowMsgBrowserOmniboxResult(requestId, inlineCompletion, suggestions)
            {
                IsFinal = (flags & FinalFlag) != 0,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => IsFinal ? FinalFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4
            + NowVarStr.LengthOf(InlineCompletion)
            + NowVarU32.LengthOf((uint)Suggestions.Count)
            + Suggestions.Aggregate(0u, (size, suggestion) => checked(size + NowBrowserWire.RecordSize(suggestion.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteBrowserStr(InlineCompletion);
            cursor.WriteVarU32((uint)Suggestions.Count);
            foreach (var suggestion in Suggestions)
            {
                cursor.WriteRecord(suggestion.Size, suggestion.Serialize);
            }
        }

        /// <summary>
        /// NOW-BROWSER: NOW_BROWSER_OMNIBOX_FINAL
        /// </summary>
        private const ushort FinalFlag = 0x0001;
    }
}