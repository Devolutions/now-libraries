using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Transfer class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserTransferCaps : uint
    {
        None = 0,
        Read = 0x0000_0001,
        Write = 0x0000_0002,
        Push = 0x0000_0004,
        Images = 0x0000_0008,
    }

    /// <summary>
    /// What a transfer stream carries.
    /// </summary>
    public enum NowBrowserTransferPurpose : byte
    {
        PickedFile = 0x01,
        SaveTarget = 0x02,
        Download = 0x03,
        PrintDocument = 0x04,
        SharedFile = 0x05,
    }

    /// <summary>
    /// How the peer may use a transfer stream.
    /// </summary>
    [Flags]
    public enum NowBrowserTransferAccess : byte
    {
        None = 0,
        Read = 0x01,
        Write = 0x02,
        Push = 0x04,
    }

    /// <summary>
    /// Opens a transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_OPEN_MSG
    /// </summary>
    public sealed record NowMsgBrowserTransferOpen(
        uint StreamId,
        NowBrowserTransferPurpose Purpose,
        NowBrowserTransferAccess Access,
        ulong Size,
        string Name,
        string MediaType
    ) : INowSerialize, INowDeserialize<NowMsgBrowserTransferOpen>
    {
        public const ulong UnknownSize = ulong.MaxValue;
        public ulong? KnownSize => Size != UnknownSize ? Size : null;

        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.Open;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.Open;

        static NowMsgBrowserTransferOpen INowDeserialize<NowMsgBrowserTransferOpen>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var streamId = cursor.ReadUInt32Le();
            var purpose = (NowBrowserTransferPurpose)cursor.ReadByte();
            var access = (NowBrowserTransferAccess)cursor.ReadByte();
            var size = cursor.ReadUInt64Le();
            var name = cursor.ReadBrowserStr();
            var mediaType = cursor.ReadBrowserStr();
            return new NowMsgBrowserTransferOpen(streamId, purpose, access, size, name, mediaType);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Name) + NowVarStr.LengthOf(MediaType)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteByte((byte)Purpose);
            cursor.WriteByte((byte)Access);
            cursor.WriteUint64Le(Size);
            cursor.WriteBrowserStr(Name);
            cursor.WriteBrowserStr(MediaType);
        }

        private const uint FixedPartSize = 14;
    }

    /// <summary>
    /// Positioned read request on a transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_READ_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserTransferReadReq(uint RequestId, uint StreamId, ulong Offset, uint Length)
        : INowSerialize, INowDeserialize<NowMsgBrowserTransferReadReq>
    {
        public const uint MaxChunkSize = 65_536;

        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.ReadReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.ReadReq;

        static NowMsgBrowserTransferReadReq INowDeserialize<NowMsgBrowserTransferReadReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var requestId = cursor.ReadUInt32Le();
            var streamId = cursor.ReadUInt32Le();
            var offset = cursor.ReadUInt64Le();
            var length = cursor.ReadUInt32Le();
            if (length > MaxChunkSize)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.TransferChunkTooLarge);
            }

            return new NowMsgBrowserTransferReadReq(requestId, streamId, offset, length);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Length > MaxChunkSize)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.TransferChunkTooLarge);
            }

            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteUint64Le(Offset);
            cursor.WriteUint32Le(Length);
        }

        private const uint Size = 20;
    }

    /// <summary>
    /// Positioned read response on a transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_READ_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserTransferReadRsp : INowSerialize, INowDeserialize<NowMsgBrowserTransferReadRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.ReadRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.ReadRsp;

        static NowMsgBrowserTransferReadRsp INowDeserialize<NowMsgBrowserTransferReadRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var data = cursor.ReadVarBuf();
            if (data.Count > NowMsgBrowserTransferReadReq.MaxChunkSize)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.TransferChunkTooLarge);
            }

            return new NowMsgBrowserTransferReadRsp(requestId, status, data.ToArray(), (flags & EofFlag) != 0);
        }

        ushort INowSerialize.Flags => IsEof ? EofFlag : (ushort)0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size + NowBrowserWire.PayloadSize((uint)Data.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Data.Length > NowMsgBrowserTransferReadReq.MaxChunkSize)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.TransferChunkTooLarge);
            }

            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteVarBuf(Data);
        }

        private NowMsgBrowserTransferReadRsp(uint requestId, NowStatus status, byte[] data, bool isEof)
        {
            RequestId = requestId;
            _status = status;
            Data = data;
            IsEof = isEof;
        }

        public NowMsgBrowserTransferReadRsp(uint requestId, byte[] data, bool isEof)
            : this(requestId, NowStatus.Success(), data, isEof)
        {
        }

        public static NowMsgBrowserTransferReadRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserTransferReadRsp(requestId, NowStatus.Error(error), [], false);
        }

        public uint RequestId { get; }
        public byte[] Data { get; }
        public bool IsEof { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private const ushort EofFlag = 0x0001;
        private readonly NowStatus _status;
    }

    /// <summary>
    /// Positioned write request on a transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_WRITE_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserTransferWriteReq(
        uint RequestId,
        uint StreamId,
        ulong Offset,
        byte[] Data,
        bool Truncate = false
    ) : INowSerialize, INowDeserialize<NowMsgBrowserTransferWriteReq>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.WriteReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.WriteReq;

        static NowMsgBrowserTransferWriteReq INowDeserialize<NowMsgBrowserTransferWriteReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var streamId = cursor.ReadUInt32Le();
            var offset = cursor.ReadUInt64Le();
            var data = cursor.ReadVarBuf();
            if (data.Count > NowMsgBrowserTransferReadReq.MaxChunkSize)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.TransferChunkTooLarge);
            }

            return new NowMsgBrowserTransferWriteReq(requestId, streamId, offset, data.ToArray(), (flags & TruncateFlag) != 0);
        }

        ushort INowSerialize.Flags => Truncate ? TruncateFlag : (ushort)0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowBrowserWire.PayloadSize((uint)Data.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Data.Length > NowMsgBrowserTransferReadReq.MaxChunkSize)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.TransferChunkTooLarge);
            }

            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteUint64Le(Offset);
            cursor.WriteVarBuf(Data);
        }

        private const ushort TruncateFlag = 0x0001;
        private const uint FixedPartSize = 16;
    }

    /// <summary>
    /// Positioned write response on a transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_WRITE_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserTransferWriteRsp : INowSerialize, INowDeserialize<NowMsgBrowserTransferWriteRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.WriteRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.WriteRsp;

        static NowMsgBrowserTransferWriteRsp INowDeserialize<NowMsgBrowserTransferWriteRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            return new NowMsgBrowserTransferWriteRsp(requestId, status);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
        }

        private NowMsgBrowserTransferWriteRsp(uint requestId, NowStatus status)
        {
            RequestId = requestId;
            _status = status;
        }

        public NowMsgBrowserTransferWriteRsp(uint requestId)
            : this(requestId, NowStatus.Success())
        {
        }

        public static NowMsgBrowserTransferWriteRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserTransferWriteRsp(requestId, NowStatus.Error(error));
        }

        public uint RequestId { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Next chunk of a pushed transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_PUSH_MSG
    /// </summary>
    public sealed record NowMsgBrowserTransferPush(uint StreamId, byte[] Data, bool Last)
        : INowSerialize, INowDeserialize<NowMsgBrowserTransferPush>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.Push;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.Push;

        static NowMsgBrowserTransferPush INowDeserialize<NowMsgBrowserTransferPush>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var streamId = cursor.ReadUInt32Le();
            var data = cursor.ReadVarBuf();
            if (data.Count > NowMsgBrowserTransferReadReq.MaxChunkSize)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.TransferChunkTooLarge);
            }

            return new NowMsgBrowserTransferPush(streamId, data.ToArray(), (flags & LastFlag) != 0);
        }

        ushort INowSerialize.Flags => Last ? LastFlag : (ushort)0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + NowBrowserWire.PayloadSize((uint)Data.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Data.Length > NowMsgBrowserTransferReadReq.MaxChunkSize)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.TransferChunkTooLarge);
            }

            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteVarBuf(Data);
        }

        private const ushort LastFlag = 0x0001;
    }

    /// <summary>
    /// Grants flow-control credit for a pushed transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_CREDIT_MSG
    /// </summary>
    public sealed record NowMsgBrowserTransferCredit(uint StreamId, uint Bytes)
        : INowSerialize, INowDeserialize<NowMsgBrowserTransferCredit>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.Credit;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.Credit;

        static NowMsgBrowserTransferCredit INowDeserialize<NowMsgBrowserTransferCredit>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(8);
            var streamId = cursor.ReadUInt32Le();
            var bytes = cursor.ReadUInt32Le();
            return new NowMsgBrowserTransferCredit(streamId, bytes);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 8;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(8);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteUint32Le(Bytes);
        }
    }

    /// <summary>
    /// Closes a transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_CLOSE_MSG
    /// </summary>
    public sealed class NowMsgBrowserTransferClose : INowSerialize, INowDeserialize<NowMsgBrowserTransferClose>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.Close;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.Close;

        static NowMsgBrowserTransferClose INowDeserialize<NowMsgBrowserTransferClose>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var streamId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            return new NowMsgBrowserTransferClose(streamId, status, (flags & CommitFlag) != 0);
        }

        ushort INowSerialize.Flags => Commit ? CommitFlag : (ushort)0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(StreamId);
            _status.Serialize(cursor);
        }

        private NowMsgBrowserTransferClose(uint streamId, NowStatus status, bool commit)
        {
            StreamId = streamId;
            _status = status;
            Commit = commit;
        }

        public NowMsgBrowserTransferClose(uint streamId, bool commit)
            : this(streamId, NowStatus.Success(), commit)
        {
        }

        public static NowMsgBrowserTransferClose FromError(uint streamId, NowStatusException error)
        {
            return new NowMsgBrowserTransferClose(streamId, NowStatus.Error(error), false);
        }

        public uint StreamId { get; }
        public bool Commit { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private const ushort CommitFlag = 0x0001;
        private readonly NowStatus _status;
    }

    /// <summary>
    /// Stores or replaces a PNG image in the client's image cache.
    ///
    /// NOW-BROWSER: NOW_BROWSER_IMAGE_PUT_MSG
    /// </summary>
    public sealed record NowMsgBrowserImagePut(uint ImageId, ushort Width, ushort Height, uint Scale, byte[] Data)
        : INowSerialize, INowDeserialize<NowMsgBrowserImagePut>
    {
        public const ushort MaxDimension = 1024;

        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.ImagePut;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.ImagePut;

        static NowMsgBrowserImagePut INowDeserialize<NowMsgBrowserImagePut>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var imageId = cursor.ReadUInt32Le();
            var width = cursor.ReadUInt16Le();
            var height = cursor.ReadUInt16Le();
            if (width > MaxDimension || height > MaxDimension)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.ImageDimensionTooLarge);
            }

            if (width == 0 || height == 0)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidImage);
            }

            var scale = cursor.ReadUInt32Le();
            if (scale == 0)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidImage);
            }

            var data = cursor.ReadVarBuf();
            if (data.Count == 0)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidImage);
            }

            return new NowMsgBrowserImagePut(imageId, width, height, scale, data.ToArray());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowBrowserWire.PayloadSize((uint)Data.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Width > MaxDimension || Height > MaxDimension)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.ImageDimensionTooLarge);
            }

            if (Width == 0 || Height == 0 || Scale == 0 || Data.Length == 0)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.InvalidImage);
            }

            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(ImageId);
            cursor.WriteUint16Le(Width);
            cursor.WriteUint16Le(Height);
            cursor.WriteUint32Le(Scale);
            cursor.WriteVarBuf(Data);
        }

        private const uint FixedPartSize = 12;
    }

    /// <summary>
    /// Removes an image from the client's image cache.
    ///
    /// NOW-BROWSER: NOW_BROWSER_IMAGE_DELETE_MSG
    /// </summary>
    public sealed record NowMsgBrowserImageDelete(uint ImageId)
        : INowSerialize, INowDeserialize<NowMsgBrowserImageDelete>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.ImageDelete;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.ImageDelete;

        static NowMsgBrowserImageDelete INowDeserialize<NowMsgBrowserImageDelete>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            return new NowMsgBrowserImageDelete(cursor.ReadUInt32Le());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 4;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(ImageId);
        }
    }

    /// <summary>
    /// Asks the owner of a writable transfer stream to flush and commit the written data, reporting
    /// any commit error in <see cref="NowMsgBrowserTransferCommitRsp"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_COMMIT_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserTransferCommitReq(uint RequestId, uint StreamId)
        : INowSerialize, INowDeserialize<NowMsgBrowserTransferCommitReq>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.CommitReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.CommitReq;

        static NowMsgBrowserTransferCommitReq INowDeserialize<NowMsgBrowserTransferCommitReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(8);
            var requestId = cursor.ReadUInt32Le();
            var streamId = cursor.ReadUInt32Le();
            return new NowMsgBrowserTransferCommitReq(requestId, streamId);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 8;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(8);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(StreamId);
        }
    }

    /// <summary>
    /// Reports the outcome of committing a writable transfer stream.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TRANSFER_COMMIT_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserTransferCommitRsp : INowSerialize, INowDeserialize<NowMsgBrowserTransferCommitRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Transfer;
        public static byte TypeMessageKind => (byte)BrowserTransferMessageKind.CommitRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Transfer;
        byte INowMessage.MessageKind => (byte)BrowserTransferMessageKind.CommitRsp;

        static NowMsgBrowserTransferCommitRsp INowDeserialize<NowMsgBrowserTransferCommitRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            return new NowMsgBrowserTransferCommitRsp(requestId, status);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
        }

        private NowMsgBrowserTransferCommitRsp(uint requestId, NowStatus status)
        {
            RequestId = requestId;
            _status = status;
        }

        public NowMsgBrowserTransferCommitRsp(uint requestId)
            : this(requestId, NowStatus.Success())
        {
        }

        public static NowMsgBrowserTransferCommitRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserTransferCommitRsp(requestId, NowStatus.Error(error));
        }

        public uint RequestId { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private readonly NowStatus _status;
    }
}