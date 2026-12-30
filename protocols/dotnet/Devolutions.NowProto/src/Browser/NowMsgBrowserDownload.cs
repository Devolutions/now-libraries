using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Where a download stands. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserDownloadState : byte
    {
        InProgress = 0,
        Paused = 1,
        Complete = 2,
        Cancelled = 3,
        Failed = 4,

        /// <summary>
        /// Waiting for the user to keep or discard the download.
        /// </summary>
        Waiting = 5,
    }

    /// <summary>
    /// Why a download may be dangerous. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserDownloadDanger : byte
    {
        Safe = 0,
        DangerousFileType = 1,
        KnownMalicious = 2,
        Uncommon = 3,
        BlockedByPolicy = 4,

        /// <summary>
        /// An encrypted archive the browser could not scan.
        /// </summary>
        EncryptedArchive = 5,
    }

    /// <summary>
    /// What a <see cref="NowMsgBrowserDownloadAction"/> asks. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserDownloadAction : byte
    {
        Pause = 0,
        Resume = 1,
        Cancel = 2,

        /// <summary>
        /// Keep a dangerous download.
        /// </summary>
        Keep = 3,

        /// <summary>
        /// Discard a dangerous download.
        /// </summary>
        Discard = 4,

        /// <summary>
        /// Push the download to the client now.
        /// </summary>
        Deliver = 5,

        /// <summary>
        /// Remove the download from the list.
        /// </summary>
        Remove = 6,
    }

    /// <summary>
    /// Announces a download or reports its progress. The new message is a safe download in
    /// progress with nothing received, of unknown size, started by no tab.
    ///
    /// NOW-BROWSER: NOW_BROWSER_DOWNLOAD_STATE_MSG
    /// </summary>
    public sealed record NowMsgBrowserDownloadState(uint DownloadId, string FileName, NowBrowserOrigin Origin)
        : INowSerialize, INowDeserialize<NowMsgBrowserDownloadState>
    {
        /// <summary>
        /// The <see cref="Total"/> of a download whose size is unknown.
        /// </summary>
        public const ulong UnknownTotal = ulong.MaxValue;

        /// <summary>
        /// The tab that started the download, or 0.
        /// </summary>
        public uint TabId { get; init; }

        public NowBrowserDownloadState State { get; init; } = NowBrowserDownloadState.InProgress;
        public NowBrowserDownloadDanger Danger { get; init; } = NowBrowserDownloadDanger.Safe;

        /// <summary>
        /// Bytes received.
        /// </summary>
        public ulong Received { get; init; }

        /// <summary>
        /// The total size in bytes, or <see cref="UnknownTotal"/>.
        /// </summary>
        public ulong Total { get; init; } = UnknownTotal;

        /// <summary>
        /// The pushed stream delivering the file, once it is open; otherwise 0.
        /// </summary>
        public uint StreamId { get; init; }

        /// <summary>
        /// The server's warning in the negotiated language, empty when safe.
        /// </summary>
        public string DangerText { get; init; } = "";

        /// <summary>
        /// The total size in bytes, null if unknown.
        /// </summary>
        public ulong? KnownTotal => Total != UnknownTotal ? Total : null;

        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Download;
        public static byte TypeMessageKind => (byte)BrowserDownloadMessageKind.State;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Download;
        byte INowMessage.MessageKind => (byte)BrowserDownloadMessageKind.State;

        // -- INowDeserialize --

        static NowMsgBrowserDownloadState INowDeserialize<NowMsgBrowserDownloadState>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var downloadId = cursor.ReadUInt32Le();
            var tabId = cursor.ReadUInt32Le();
            var state = (NowBrowserDownloadState)cursor.ReadByte();
            var danger = (NowBrowserDownloadDanger)cursor.ReadByte();
            var received = cursor.ReadUInt64Le();
            var total = cursor.ReadUInt64Le();
            var streamId = cursor.ReadUInt32Le();
            var fileName = cursor.ReadBrowserStr();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var dangerText = cursor.ReadBrowserStr();
            return new NowMsgBrowserDownloadState(downloadId, fileName, origin)
            {
                TabId = tabId,
                State = state,
                Danger = danger,
                Received = received,
                Total = total,
                StreamId = streamId,
                DangerText = dangerText,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(FileName)
            + Origin.Size
            + NowVarStr.LengthOf(DangerText)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(DownloadId);
            cursor.WriteUint32Le(TabId);
            cursor.WriteByte((byte)State);
            cursor.WriteByte((byte)Danger);
            cursor.WriteUint64Le(Received);
            cursor.WriteUint64Le(Total);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteBrowserStr(FileName);
            Origin.Serialize(cursor);
            cursor.WriteBrowserStr(DangerText);
        }

        private const uint FixedPartSize = 30;
    }

    /// <summary>
    /// Asks the server to act on a download.
    ///
    /// NOW-BROWSER: NOW_BROWSER_DOWNLOAD_ACTION_MSG
    /// </summary>
    public sealed record NowMsgBrowserDownloadAction(uint DownloadId, NowBrowserDownloadAction Action)
        : INowSerialize, INowDeserialize<NowMsgBrowserDownloadAction>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Download;
        public static byte TypeMessageKind => (byte)BrowserDownloadMessageKind.Action;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Download;
        byte INowMessage.MessageKind => (byte)BrowserDownloadMessageKind.Action;

        // -- INowDeserialize --

        static NowMsgBrowserDownloadAction INowDeserialize<NowMsgBrowserDownloadAction>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var downloadId = cursor.ReadUInt32Le();
            var action = (NowBrowserDownloadAction)cursor.ReadByte();
            return new NowMsgBrowserDownloadAction(downloadId, action);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(DownloadId);
            cursor.WriteByte((byte)Action);
        }

        private const uint Size = 5;
    }

    /// <summary>
    /// Reports that a download left the server's list.
    ///
    /// NOW-BROWSER: NOW_BROWSER_DOWNLOAD_REMOVED_MSG
    /// </summary>
    public sealed record NowMsgBrowserDownloadRemoved(uint DownloadId)
        : INowSerialize, INowDeserialize<NowMsgBrowserDownloadRemoved>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Download;
        public static byte TypeMessageKind => (byte)BrowserDownloadMessageKind.Removed;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Download;
        byte INowMessage.MessageKind => (byte)BrowserDownloadMessageKind.Removed;

        // -- INowDeserialize --

        static NowMsgBrowserDownloadRemoved INowDeserialize<NowMsgBrowserDownloadRemoved>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            return new NowMsgBrowserDownloadRemoved(cursor.ReadUInt32Le());
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(DownloadId);
        }

        private const uint Size = 4;
    }
}