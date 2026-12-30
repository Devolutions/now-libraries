using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Handoff class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserHandoffCaps : uint
    {
        None = 0,
        External = 0x0000_0001,
        ClientBrowser = 0x0000_0002,
        Share = 0x0000_0004,
        ShareFiles = 0x0000_0008,
        OpenUrl = 0x0000_0010,
    }

    /// <summary>
    /// Kind of external URL handoff.
    /// </summary>
    public enum NowBrowserExternalKind : byte
    {
        ExternalProtocol = 0x01,
        ClientBrowser = 0x02,
    }

    /// <summary>
    /// Asks the client to open a URL with a local application.
    ///
    /// NOW-BROWSER: NOW_BROWSER_OPEN_EXTERNAL_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserOpenExternalReq(
        uint RequestId,
        NowBrowserContext Context,
        NowBrowserExternalKind Kind,
        NowBrowserOrigin Origin,
        string Url,
        bool UserGesture = false
    ) : INowSerialize, INowDeserialize<NowMsgBrowserOpenExternalReq>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Handoff;
        public static byte TypeMessageKind => (byte)BrowserHandoffMessageKind.OpenExternalReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Handoff;
        byte INowMessage.MessageKind => (byte)BrowserHandoffMessageKind.OpenExternalReq;

        static NowMsgBrowserOpenExternalReq INowDeserialize<NowMsgBrowserOpenExternalReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var kind = (NowBrowserExternalKind)cursor.ReadByte();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var url = cursor.ReadBrowserStr();
            return new NowMsgBrowserOpenExternalReq(requestId, context, kind, origin, url, (flags & UserGestureFlag) != 0);
        }

        ushort INowSerialize.Flags => UserGesture ? UserGestureFlag : (ushort)0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + Origin.Size + NowVarStr.LengthOf(Url)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            Context.Serialize(cursor);
            cursor.WriteByte((byte)Kind);
            Origin.Serialize(cursor);
            cursor.WriteBrowserStr(Url);
        }

        private const ushort UserGestureFlag = 0x0001;
        private const uint FixedPartSize = 4 + NowBrowserContext.Size + 1;
    }

    /// <summary>
    /// Client's answer to a <see cref="NowMsgBrowserOpenExternalReq"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_OPEN_EXTERNAL_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserOpenExternalRsp : INowSerialize, INowDeserialize<NowMsgBrowserOpenExternalRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Handoff;
        public static byte TypeMessageKind => (byte)BrowserHandoffMessageKind.OpenExternalRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Handoff;
        byte INowMessage.MessageKind => (byte)BrowserHandoffMessageKind.OpenExternalRsp;

        static NowMsgBrowserOpenExternalRsp INowDeserialize<NowMsgBrowserOpenExternalRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var decision = cursor.ReadDecision();
            return new NowMsgBrowserOpenExternalRsp(requestId, status, decision);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(5 + _status.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteByte((byte)Decision);
        }

        private NowMsgBrowserOpenExternalRsp(uint requestId, NowStatus status, NowBrowserDecision decision)
        {
            RequestId = requestId;
            _status = status;
            Decision = decision;
        }

        public NowMsgBrowserOpenExternalRsp(uint requestId, NowBrowserDecision decision)
            : this(requestId, NowStatus.Success(), decision)
        {
        }

        public static NowMsgBrowserOpenExternalRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserOpenExternalRsp(requestId, NowStatus.Error(error), NowBrowserDecision.Dismiss);
        }

        public uint RequestId { get; }
        public NowBrowserDecision Decision { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Shares data through the client's share sheet.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SHARE_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserShareReq(
        uint RequestId,
        NowBrowserContext Context,
        NowBrowserOrigin Origin,
        string Title,
        string Text,
        string Url,
        IReadOnlyList<uint> Files
    ) : INowSerialize, INowDeserialize<NowMsgBrowserShareReq>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Handoff;
        public static byte TypeMessageKind => (byte)BrowserHandoffMessageKind.ShareReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Handoff;
        byte INowMessage.MessageKind => (byte)BrowserHandoffMessageKind.ShareReq;

        static NowMsgBrowserShareReq INowDeserialize<NowMsgBrowserShareReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var title = cursor.ReadBrowserStr();
            var text = cursor.ReadBrowserStr();
            var url = cursor.ReadBrowserStr();
            var count = cursor.ReadCount();
            if ((ulong)count * 4 > (ulong)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var files = new List<uint>();
            for (var i = 0; i < count; i++)
            {
                files.Add(cursor.ReadUInt32Le());
            }

            return new NowMsgBrowserShareReq(requestId, context, origin, title, text, url, files);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + Origin.Size
            + NowVarStr.LengthOf(Title)
            + NowVarStr.LengthOf(Text)
            + NowVarStr.LengthOf(Url)
            + NowVarU32.LengthOf((uint)Files.Count)
            + (uint)Files.Count * 4
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            Context.Serialize(cursor);
            Origin.Serialize(cursor);
            cursor.WriteBrowserStr(Title);
            cursor.WriteBrowserStr(Text);
            cursor.WriteBrowserStr(Url);
            cursor.WriteVarU32((uint)Files.Count);
            foreach (var streamId in Files)
            {
                cursor.WriteUint32Le(streamId);
            }
        }

        private const uint FixedPartSize = 4 + NowBrowserContext.Size;
    }

    /// <summary>
    /// Client's answer to a <see cref="NowMsgBrowserShareReq"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SHARE_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserShareRsp : INowSerialize, INowDeserialize<NowMsgBrowserShareRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Handoff;
        public static byte TypeMessageKind => (byte)BrowserHandoffMessageKind.ShareRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Handoff;
        byte INowMessage.MessageKind => (byte)BrowserHandoffMessageKind.ShareRsp;

        static NowMsgBrowserShareRsp INowDeserialize<NowMsgBrowserShareRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var decision = cursor.ReadDecision();
            return new NowMsgBrowserShareRsp(requestId, status, decision);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(5 + _status.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteByte((byte)Decision);
        }

        private NowMsgBrowserShareRsp(uint requestId, NowStatus status, NowBrowserDecision decision)
        {
            RequestId = requestId;
            _status = status;
            Decision = decision;
        }

        public NowMsgBrowserShareRsp(uint requestId, NowBrowserDecision decision)
            : this(requestId, NowStatus.Success(), decision)
        {
        }

        public static NowMsgBrowserShareRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserShareRsp(requestId, NowStatus.Error(error), NowBrowserDecision.Dismiss);
        }

        public uint RequestId { get; }
        public NowBrowserDecision Decision { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Opens an http: or https: URL from the client in the remote browser.
    ///
    /// NOW-BROWSER: NOW_BROWSER_OPEN_URL_MSG
    /// </summary>
    public sealed record NowMsgBrowserOpenUrl(byte Disposition, string Url)
        : INowSerialize, INowDeserialize<NowMsgBrowserOpenUrl>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Handoff;
        public static byte TypeMessageKind => (byte)BrowserHandoffMessageKind.OpenUrl;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Handoff;
        byte INowMessage.MessageKind => (byte)BrowserHandoffMessageKind.OpenUrl;

        static NowMsgBrowserOpenUrl INowDeserialize<NowMsgBrowserOpenUrl>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(1);
            var disposition = cursor.ReadByte();
            var url = cursor.ReadBrowserStr();
            return new NowMsgBrowserOpenUrl(disposition, url);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(1 + NowVarStr.LengthOf(Url)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(1);
            cursor.WriteByte(Disposition);
            cursor.WriteBrowserStr(Url);
        }
    }
}