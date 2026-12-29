using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Picker class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserPickerCaps : uint
    {
        None = 0,
        Color = 0x0000_0001,
        DateTime = 0x0000_0002,
        FileOpen = 0x0000_0004,
        Folder = 0x0000_0008,
        FileSave = 0x0000_0010,
        Eyedropper = 0x0000_0020,
        Contacts = 0x0000_0040,
        DeliverStream = 0x0000_1000,
        DeliverDrive = 0x0000_2000,
        Write = 0x0000_4000,
    }

    public enum NowBrowserPickerKind : byte
    {
        Color = 0x01,
        DateTime = 0x02,
        FileOpen = 0x03,
        FolderOpen = 0x04,
        FileSave = 0x05,
        Eyedropper = 0x06,
        Contacts = 0x07,
    }

    public enum NowBrowserDateTimeKind : byte
    {
        Date = 0,
        Time = 1,
        DateTimeLocal = 2,
        Month = 3,
        Week = 4,
    }

    [Flags]
    public enum NowBrowserFileRequestFlags : byte
    {
        None = 0,
        Multiple = 0x01,
        Write = 0x02,
        AcceptAll = 0x04,
        DeliverStream = 0x08,
        DeliverDrive = 0x10,
    }

    public enum NowBrowserStartIn : byte
    {
        Default = 0,
        Documents = 1,
        Downloads = 2,
        Desktop = 3,
        Pictures = 4,
        Music = 5,
        Videos = 6,
    }

    public sealed record NowBrowserFileFilter(string Description, string Accept)
    {
        internal uint Size => NowBrowserWire.CheckedSize(() => checked(NowVarStr.LengthOf(Description) + NowVarStr.LengthOf(Accept)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.WriteBrowserStr(Description);
            cursor.WriteBrowserStr(Accept);
        }

        internal static NowBrowserFileFilter Deserialize(NowReadCursor cursor)
        {
            var description = cursor.ReadBrowserStr();
            var accept = cursor.ReadBrowserStr();
            return new NowBrowserFileFilter(description, accept);
        }
    }

    public sealed record NowBrowserFileRequest(
        NowBrowserFileRequestFlags Flags,
        NowBrowserStartIn StartIn,
        IReadOnlyList<NowBrowserFileFilter> Accept,
        string SuggestedName = "",
        string Title = ""
    )
    {
        internal uint Size => NowBrowserWire.CheckedSize(() => checked(
            2
            + NowVarU32.LengthOf((uint)Accept.Count)
            + Accept.Aggregate(0u, (size, filter) => checked(size + NowBrowserWire.RecordSize(filter.Size)))
            + NowVarStr.LengthOf(SuggestedName)
            + NowVarStr.LengthOf(Title)
        ));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(2);
            cursor.WriteByte((byte)Flags);
            cursor.WriteByte((byte)StartIn);
            cursor.WriteVarU32((uint)Accept.Count);
            foreach (var filter in Accept)
            {
                cursor.WriteRecord(filter.Size, filter.Serialize);
            }

            cursor.WriteBrowserStr(SuggestedName);
            cursor.WriteBrowserStr(Title);
        }

        internal static NowBrowserFileRequest Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(2);
            var flags = (NowBrowserFileRequestFlags)cursor.ReadByte();
            var startIn = (NowBrowserStartIn)cursor.ReadByte();
            var count = cursor.ReadCount();
            var accept = new List<NowBrowserFileFilter>();
            for (var i = 0; i < count; i++)
            {
                accept.Add(cursor.ReadRecord(NowBrowserFileFilter.Deserialize));
            }

            var suggestedName = cursor.ReadBrowserStr();
            var title = cursor.ReadBrowserStr();
            return new NowBrowserFileRequest(flags, startIn, accept, suggestedName, title);
        }
    }

    [Flags]
    public enum NowBrowserContactProperties : byte
    {
        None = 0,
        Name = 0x01,
        Email = 0x02,
        Telephone = 0x04,
        Address = 0x08,
    }

    [Flags]
    public enum NowBrowserContactFlags : byte
    {
        None = 0,
        Multiple = 0x01,
    }

    public sealed record NowBrowserContact(
        IReadOnlyList<string> Names,
        IReadOnlyList<string> Emails,
        IReadOnlyList<string> Telephones,
        IReadOnlyList<string> Addresses
    )
    {
        private static uint ListSize(IReadOnlyList<string> values) => NowBrowserWire.CheckedSize(() => checked(
            NowVarU32.LengthOf((uint)values.Count) + values.Aggregate(0u, (size, value) => checked(size + NowVarStr.LengthOf(value)))
        ));

        private static void WriteList(NowWriteCursor cursor, IReadOnlyList<string> values)
        {
            cursor.WriteVarU32((uint)values.Count);
            foreach (var value in values)
            {
                cursor.WriteBrowserStr(value);
            }
        }

        private static List<string> ReadList(NowReadCursor cursor)
        {
            var count = cursor.ReadCount();
            var values = new List<string>();
            for (var i = 0; i < count; i++)
            {
                values.Add(cursor.ReadBrowserStr());
            }

            return values;
        }

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(ListSize(Names) + ListSize(Emails) + ListSize(Telephones) + ListSize(Addresses)));

        internal void Serialize(NowWriteCursor cursor)
        {
            WriteList(cursor, Names);
            WriteList(cursor, Emails);
            WriteList(cursor, Telephones);
            WriteList(cursor, Addresses);
        }

        internal static NowBrowserContact Deserialize(NowReadCursor cursor)
        {
            var names = ReadList(cursor);
            var emails = ReadList(cursor);
            var telephones = ReadList(cursor);
            var addresses = ReadList(cursor);
            return new NowBrowserContact(names, emails, telephones, addresses);
        }
    }

    public enum NowBrowserFileDelivery : byte
    {
        Stream = 0x01,
        Drive = 0x02,
    }

    [Flags]
    public enum NowBrowserPickedFileFlags : byte
    {
        None = 0,
        Writable = 0x01,
    }

    /// <summary>
    /// One picked file or directory entry.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PICKED_FILE
    /// </summary>
    public sealed record NowBrowserPickedFile(
        NowBrowserFileDelivery Delivery,
        NowBrowserPickedFileFlags Flags,
        ulong Size,
        ulong LastModified,
        uint StreamId,
        uint DriveDeviceId,
        string Name,
        string RelativePath = "",
        string MediaType = "",
        string DrivePath = ""
    )
    {
        private const uint FixedPartSize = 26;

        public static bool IsValidName(string name)
        {
            return name != "."
                && name != ".."
                && !name.Contains('/')
                && !name.Contains('\\')
                && !name.Contains(':');
        }

        public static bool IsValidRelativePath(string path)
        {
            if (path.Length == 0)
            {
                return true;
            }

            if (path.Contains('\\') || path.Contains(':'))
            {
                return false;
            }

            foreach (var segment in path.Split('/'))
            {
                if (segment.Length == 0 || segment == "." || segment == "..")
                {
                    return false;
                }
            }

            return true;
        }

        internal uint EncodedSize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(Name)
            + NowVarStr.LengthOf(RelativePath)
            + NowVarStr.LengthOf(MediaType)
            + NowVarStr.LengthOf(DrivePath)
        ));

        internal void Serialize(NowWriteCursor cursor)
        {
            if (!IsValidName(Name))
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.InvalidFileName);
            }

            if (!IsValidRelativePath(RelativePath))
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.InvalidRelativePath);
            }

            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteByte((byte)Delivery);
            cursor.WriteByte((byte)Flags);
            cursor.WriteUint64Le(Size);
            cursor.WriteUint64Le(LastModified);
            cursor.WriteUint32Le(StreamId);
            cursor.WriteUint32Le(DriveDeviceId);
            cursor.WriteBrowserStr(Name);
            cursor.WriteBrowserStr(RelativePath);
            cursor.WriteBrowserStr(MediaType);
            cursor.WriteBrowserStr(DrivePath);
        }

        internal static NowBrowserPickedFile Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var delivery = (NowBrowserFileDelivery)cursor.ReadByte();
            var flags = (NowBrowserPickedFileFlags)cursor.ReadByte();
            var size = cursor.ReadUInt64Le();
            var lastModified = cursor.ReadUInt64Le();
            var streamId = cursor.ReadUInt32Le();
            var driveDeviceId = cursor.ReadUInt32Le();
            var name = cursor.ReadBrowserStr();
            if (!IsValidName(name))
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidFileName);
            }

            var relativePath = cursor.ReadBrowserStr();
            if (!IsValidRelativePath(relativePath))
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidRelativePath);
            }

            var mediaType = cursor.ReadBrowserStr();
            var drivePath = cursor.ReadBrowserStr();
            return new NowBrowserPickedFile(
                delivery,
                flags,
                size,
                lastModified,
                streamId,
                driveDeviceId,
                name,
                relativePath,
                mediaType,
                drivePath
            );
        }
    }

    public abstract record NowBrowserPickerReqPayload
    {
        private protected NowBrowserPickerReqPayload()
        {
        }

        public abstract NowBrowserPickerKind Kind { get; }

        internal abstract uint Size { get; }

        internal abstract void Serialize(NowWriteCursor cursor);

        public sealed record Color(uint Current, IReadOnlyList<uint> Suggested) : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.Color;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(
                4 + NowVarU32.LengthOf((uint)Suggested.Count) + (uint)Suggested.Count * 4
            ));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.EnsureEnoughBytes(4);
                cursor.WriteUint32Le(Current);
                cursor.WriteVarU32((uint)Suggested.Count);
                foreach (var color in Suggested)
                {
                    cursor.EnsureEnoughBytes(4);
                    cursor.WriteUint32Le(color);
                }
            }
        }

        public sealed record DateTime(
            NowBrowserDateTimeKind InputType,
            string Value,
            string Min = "",
            string Max = "",
            string Step = ""
        ) : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.DateTime;

            internal override uint Size => NowBrowserWire.CheckedSize(() => checked(
                1
                + NowVarStr.LengthOf(Value)
                + NowVarStr.LengthOf(Min)
                + NowVarStr.LengthOf(Max)
                + NowVarStr.LengthOf(Step)
            ));

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.EnsureEnoughBytes(1);
                cursor.WriteByte((byte)InputType);
                cursor.WriteBrowserStr(Value);
                cursor.WriteBrowserStr(Min);
                cursor.WriteBrowserStr(Max);
                cursor.WriteBrowserStr(Step);
            }
        }

        public sealed record FileOpen(NowBrowserFileRequest Request) : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.FileOpen;
            internal override uint Size => Request.Size;
            internal override void Serialize(NowWriteCursor cursor) => Request.Serialize(cursor);
        }

        public sealed record FolderOpen(NowBrowserFileRequest Request) : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.FolderOpen;
            internal override uint Size => Request.Size;
            internal override void Serialize(NowWriteCursor cursor) => Request.Serialize(cursor);
        }

        public sealed record FileSave(NowBrowserFileRequest Request) : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.FileSave;
            internal override uint Size => Request.Size;
            internal override void Serialize(NowWriteCursor cursor) => Request.Serialize(cursor);
        }

        public sealed record Eyedropper : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.Eyedropper;
            internal override uint Size => 0;
            internal override void Serialize(NowWriteCursor cursor)
            {
            }
        }

        public sealed record Contacts(NowBrowserContactProperties Properties, NowBrowserContactFlags Flags)
            : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => NowBrowserPickerKind.Contacts;
            internal override uint Size => 2;

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.EnsureEnoughBytes(2);
                cursor.WriteByte((byte)Properties);
                cursor.WriteByte((byte)Flags);
            }
        }

        public sealed record Other(NowBrowserPickerKind OtherKind, byte[] Payload) : NowBrowserPickerReqPayload
        {
            public override NowBrowserPickerKind Kind => OtherKind;
            internal override uint Size => (uint)Payload.Length;

            internal override void Serialize(NowWriteCursor cursor)
            {
                cursor.EnsureEnoughBytes((uint)Payload.Length);
                cursor.WriteBytes(Payload);
            }
        }

        internal static NowBrowserPickerReqPayload Deserialize(NowBrowserPickerKind kind, byte[] bytes)
        {
            var cursor = new NowReadCursor(bytes);
            return kind switch
            {
                NowBrowserPickerKind.Color => DeserializeColor(cursor),
                NowBrowserPickerKind.DateTime => DeserializeDateTime(cursor),
                NowBrowserPickerKind.FileOpen => new FileOpen(NowBrowserFileRequest.Deserialize(cursor)),
                NowBrowserPickerKind.FolderOpen => new FolderOpen(NowBrowserFileRequest.Deserialize(cursor)),
                NowBrowserPickerKind.FileSave => new FileSave(NowBrowserFileRequest.Deserialize(cursor)),
                NowBrowserPickerKind.Eyedropper => new Eyedropper(),
                NowBrowserPickerKind.Contacts => DeserializeContacts(cursor),
                _ => new Other(kind, bytes),
            };
        }

        private static Color DeserializeColor(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var current = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            if ((ulong)count * 4 > (ulong)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var suggested = new List<uint>();
            for (var i = 0; i < count; i++)
            {
                suggested.Add(cursor.ReadUInt32Le());
            }

            return new Color(current, suggested);
        }

        private static DateTime DeserializeDateTime(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(1);
            var inputType = (NowBrowserDateTimeKind)cursor.ReadByte();
            var value = cursor.ReadBrowserStr();
            var min = cursor.ReadBrowserStr();
            var max = cursor.ReadBrowserStr();
            var step = cursor.ReadBrowserStr();
            return new DateTime(inputType, value, min, max, step);
        }

        private static Contacts DeserializeContacts(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(2);
            var properties = (NowBrowserContactProperties)cursor.ReadByte();
            var flags = (NowBrowserContactFlags)cursor.ReadByte();
            return new Contacts(properties, flags);
        }
    }

    /// <summary>
    /// Asks the client to open a native picker control.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PICKER_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserPickerReq(
        uint PickerId,
        NowBrowserContext Context,
        NowBrowserRect Anchor,
        NowBrowserOrigin Origin,
        NowBrowserPickerReqPayload Payload
    ) : INowSerialize, INowDeserialize<NowMsgBrowserPickerReq>
    {
        private const uint FixedPartSize = 4 + NowBrowserContext.Size + 1 + NowBrowserRect.Size;

        public static byte TypeMessageClass => NowBrowserMessageClass.Picker;
        public static byte TypeMessageKind => (byte)BrowserPickerMessageKind.Req;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Picker;
        byte INowMessage.MessageKind => (byte)BrowserPickerMessageKind.Req;

        static NowMsgBrowserPickerReq INowDeserialize<NowMsgBrowserPickerReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var pickerId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var kind = (NowBrowserPickerKind)cursor.ReadByte();
            var anchor = NowBrowserRect.Deserialize(cursor);
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var rawPayload = cursor.ReadVarBuf().ToArray();
            var payload = NowBrowserPickerReqPayload.Deserialize(kind, rawPayload);
            return new NowMsgBrowserPickerReq(pickerId, context, anchor, origin, payload);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize + Origin.Size + NowBrowserWire.PayloadSize(Payload.Size)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(PickerId);
            Context.Serialize(cursor);
            cursor.WriteByte((byte)Payload.Kind);
            Anchor.Serialize(cursor);
            Origin.Serialize(cursor);
            cursor.WriteVarU32(Payload.Size);
            Payload.Serialize(cursor);
        }
    }

    public abstract record NowBrowserPickerAnswer
    {
        private protected NowBrowserPickerAnswer()
        {
        }

        internal abstract byte[] Encode();

        public sealed record Empty : NowBrowserPickerAnswer
        {
            internal override byte[] Encode() => [];
        }

        public sealed record Color(uint Value) : NowBrowserPickerAnswer
        {
            internal override byte[] Encode()
            {
                var buffer = new byte[4];
                var cursor = new NowWriteCursor(buffer);
                cursor.WriteUint32Le(Value);
                return buffer;
            }
        }

        public sealed record DateTime(string Value) : NowBrowserPickerAnswer
        {
            internal override byte[] Encode()
            {
                var buffer = new byte[NowVarStr.LengthOf(Value)];
                var cursor = new NowWriteCursor(buffer);
                cursor.WriteBrowserStr(Value);
                return buffer;
            }
        }

        public sealed record Files(IReadOnlyList<NowBrowserPickedFile> Entries) : NowBrowserPickerAnswer
        {
            internal override byte[] Encode()
            {
                var size = NowBrowserWire.CheckedSize(() => checked(
                    NowVarU32.LengthOf((uint)Entries.Count)
                    + Entries.Aggregate(0u, (acc, file) => checked(acc + NowBrowserWire.RecordSize(file.EncodedSize)))
                ));
                var buffer = new byte[size];
                var cursor = new NowWriteCursor(buffer);
                cursor.WriteVarU32((uint)Entries.Count);
                foreach (var entry in Entries)
                {
                    cursor.WriteRecord(entry.EncodedSize, entry.Serialize);
                }

                return buffer;
            }
        }

        public sealed record Contacts(IReadOnlyList<NowBrowserContact> Entries) : NowBrowserPickerAnswer
        {
            internal override byte[] Encode()
            {
                var size = NowBrowserWire.CheckedSize(() => checked(
                    NowVarU32.LengthOf((uint)Entries.Count)
                    + Entries.Aggregate(0u, (acc, contact) => checked(acc + NowBrowserWire.RecordSize(contact.Size)))
                ));
                var buffer = new byte[size];
                var cursor = new NowWriteCursor(buffer);
                cursor.WriteVarU32((uint)Entries.Count);
                foreach (var entry in Entries)
                {
                    cursor.WriteRecord(entry.Size, entry.Serialize);
                }

                return buffer;
            }
        }

        public sealed record Raw(byte[] Bytes) : NowBrowserPickerAnswer
        {
            internal override byte[] Encode() => Bytes;
        }

        internal static NowBrowserPickerAnswer Decode(NowBrowserPickerKind kind, NowBrowserDecision decision, byte[] bytes)
        {
            if (decision != NowBrowserDecision.Allow)
            {
                return new Empty();
            }

            var cursor = new NowReadCursor(bytes);
            return kind switch
            {
                NowBrowserPickerKind.Color or NowBrowserPickerKind.Eyedropper => DecodeColor(cursor),
                NowBrowserPickerKind.DateTime => new DateTime(cursor.ReadBrowserStr()),
                NowBrowserPickerKind.FileOpen or NowBrowserPickerKind.FolderOpen or NowBrowserPickerKind.FileSave => DecodeFiles(cursor),
                NowBrowserPickerKind.Contacts => DecodeContacts(cursor),
                _ => new Raw(bytes),
            };
        }

        private static Color DecodeColor(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            return new Color(cursor.ReadUInt32Le());
        }

        private static Files DecodeFiles(NowReadCursor cursor)
        {
            var count = cursor.ReadCount();
            var entries = new List<NowBrowserPickedFile>();
            for (var i = 0; i < count; i++)
            {
                entries.Add(cursor.ReadRecord(NowBrowserPickedFile.Deserialize));
            }

            return new Files(entries);
        }

        private static Contacts DecodeContacts(NowReadCursor cursor)
        {
            var count = cursor.ReadCount();
            var entries = new List<NowBrowserContact>();
            for (var i = 0; i < count; i++)
            {
                entries.Add(cursor.ReadRecord(NowBrowserContact.Deserialize));
            }

            return new Contacts(entries);
        }
    }

    /// <summary>
    /// Answer to <see cref="NowMsgBrowserPickerReq"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PICKER_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserPickerRsp : INowSerialize, INowDeserialize<NowMsgBrowserPickerRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Picker;
        public static byte TypeMessageKind => (byte)BrowserPickerMessageKind.Rsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Picker;
        byte INowMessage.MessageKind => (byte)BrowserPickerMessageKind.Rsp;

        static NowMsgBrowserPickerRsp INowDeserialize<NowMsgBrowserPickerRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var pickerId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var decision = cursor.ReadDecision();
            var payload = cursor.ReadVarBuf().ToArray();
            return new NowMsgBrowserPickerRsp(pickerId, status, decision, payload);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4 + _status.Size + 1 + NowBrowserWire.PayloadSize((uint)_payload.Length)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(PickerId);
            _status.Serialize(cursor);
            cursor.EnsureEnoughBytes(1);
            cursor.WriteByte((byte)Decision);
            cursor.WriteVarBuf(_payload);
        }

        public NowMsgBrowserPickerRsp(uint pickerId, NowBrowserDecision decision, NowBrowserPickerAnswer answer)
            : this(
                pickerId,
                NowStatus.Success(),
                decision,
                decision == NowBrowserDecision.Allow ? answer.Encode() : []
            )
        {
        }

        public static NowMsgBrowserPickerRsp FromError(uint pickerId, NowStatusException error) =>
            new(pickerId, NowStatus.Error(error), NowBrowserDecision.Dismiss, []);

        private NowMsgBrowserPickerRsp(uint pickerId, NowStatus status, NowBrowserDecision decision, byte[] payload)
        {
            PickerId = pickerId;
            _status = status;
            Decision = decision;
            _payload = payload;
        }

        public uint PickerId { get; }
        public NowBrowserDecision Decision { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError() => _status.ThrowIfError();

        public NowBrowserPickerAnswer Answer(NowBrowserPickerKind kind) =>
            !_status.IsSuccess ? new NowBrowserPickerAnswer.Empty() : NowBrowserPickerAnswer.Decode(kind, Decision, _payload);

        private readonly NowStatus _status;
        private readonly byte[] _payload;
    }

    /// <summary>
    /// Withdraws an outstanding picker request.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PICKER_CANCEL_MSG
    /// </summary>
    public sealed record NowMsgBrowserPickerCancel(uint PickerId, NowBrowserCancelReason Reason)
        : INowSerialize, INowDeserialize<NowMsgBrowserPickerCancel>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Picker;
        public static byte TypeMessageKind => (byte)BrowserPickerMessageKind.Cancel;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Picker;
        byte INowMessage.MessageKind => (byte)BrowserPickerMessageKind.Cancel;

        static NowMsgBrowserPickerCancel INowDeserialize<NowMsgBrowserPickerCancel>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(5);
            var pickerId = cursor.ReadUInt32Le();
            var reason = (NowBrowserCancelReason)cursor.ReadByte();
            return new NowMsgBrowserPickerCancel(pickerId, reason);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 5;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(5);
            cursor.WriteUint32Le(PickerId);
            cursor.WriteByte((byte)Reason);
        }
    }

    /// <summary>
    /// Carries overflow entries of a file picker answer before <see cref="NowMsgBrowserPickerRsp"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PICKER_FILES_MSG
    /// </summary>
    public sealed record NowMsgBrowserPickerFiles(uint PickerId, IReadOnlyList<NowBrowserPickedFile> Files)
        : INowSerialize, INowDeserialize<NowMsgBrowserPickerFiles>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Picker;
        public static byte TypeMessageKind => (byte)BrowserPickerMessageKind.Files;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Picker;
        byte INowMessage.MessageKind => (byte)BrowserPickerMessageKind.Files;

        static NowMsgBrowserPickerFiles INowDeserialize<NowMsgBrowserPickerFiles>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var pickerId = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            var files = new List<NowBrowserPickedFile>();
            for (var i = 0; i < count; i++)
            {
                files.Add(cursor.ReadRecord(NowBrowserPickedFile.Deserialize));
            }

            return new NowMsgBrowserPickerFiles(pickerId, files);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4
            + NowVarU32.LengthOf((uint)Files.Count)
            + Files.Aggregate(0u, (size, file) => checked(size + NowBrowserWire.RecordSize(file.EncodedSize)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(PickerId);
            cursor.WriteVarU32((uint)Files.Count);
            foreach (var file in Files)
            {
                cursor.WriteRecord(file.EncodedSize, file.Serialize);
            }
        }
    }
}
