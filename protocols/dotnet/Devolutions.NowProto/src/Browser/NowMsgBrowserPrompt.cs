using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// A question for the user.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PROMPT_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserPromptReq : INowSerialize, INowDeserialize<NowMsgBrowserPromptReq>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.Req;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.Req;

        // -- INowDeserialize --

        static NowMsgBrowserPromptReq INowDeserialize<NowMsgBrowserPromptReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var kind = (NowBrowserPromptKind)cursor.ReadUInt16Le();
            var timeout = cursor.ReadUInt32Le();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var embedderOrigin = NowBrowserOrigin.Deserialize(cursor);
            var title = cursor.ReadBrowserStr();
            var payload = NowBrowserPromptPayload.Deserialize(kind, cursor.ReadPayload());

            return new NowMsgBrowserPromptReq(requestId, context, origin, title, payload)
            {
                Flags = (NowBrowserPromptFlags)flags,
                Timeout = timeout,
                EmbedderOrigin = embedderOrigin,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => (ushort)Flags;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + Origin.Size
            + EmbedderOrigin.Size
            + NowVarStr.LengthOf(Title)
            + NowBrowserWire.PayloadSize(Payload.Size)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            Context.Serialize(cursor);
            cursor.WriteUint16Le((ushort)Payload.Kind);
            cursor.WriteUint32Le(Timeout);
            Origin.Serialize(cursor);
            EmbedderOrigin.Serialize(cursor);
            cursor.WriteBrowserStr(Title);
            cursor.WriteVarU32(Payload.Size);
            Payload.Serialize(cursor);
        }

        // -- impl --

        private const uint FixedPartSize = 18;

        public NowMsgBrowserPromptReq(
            uint requestId,
            NowBrowserContext context,
            NowBrowserOrigin origin,
            string title,
            NowBrowserPromptPayload payload
        )
        {
            RequestId = requestId;
            Context = context;
            Origin = origin;
            Title = title;
            Payload = payload;
        }

        public NowBrowserPromptFlags Flags { get; init; } = NowBrowserPromptFlags.None;
        public uint RequestId { get; init; }
        public NowBrowserContext Context { get; init; }

        /// <summary>
        /// Seconds after which the server cancels the prompt, or 0.
        /// </summary>
        public uint Timeout { get; init; }

        public NowBrowserOrigin Origin { get; init; }

        /// <summary>
        /// The top-level page's origin when <see cref="NowBrowserPromptFlags.Embedded"/> is set.
        /// </summary>
        public NowBrowserOrigin EmbedderOrigin { get; init; } = NowBrowserOrigin.Empty;

        /// <summary>
        /// The server's title in the negotiated language.
        /// </summary>
        public string Title { get; init; }

        public NowBrowserPromptPayload Payload { get; init; }

        public NowBrowserPromptKind Kind => Payload.Kind;
    }

    /// <summary>
    /// The client's one answer to a prompt. A response with an error status reports that the client
    /// failed; the server treats the prompt as dismissed.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PROMPT_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserPromptRsp : INowSerialize, INowDeserialize<NowMsgBrowserPromptRsp>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.Rsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.Rsp;

        // -- INowDeserialize --

        static NowMsgBrowserPromptRsp INowDeserialize<NowMsgBrowserPromptRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var decision = cursor.ReadDecision();
            var payload = cursor.ReadVarBuf().ToArray();

            return new NowMsgBrowserPromptRsp(requestId, status, decision, payload)
            {
                Suppress = (flags & SuppressFlag) != 0,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => Suppress ? SuppressFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size + 1 + NowBrowserWire.PayloadSize((uint)_payload.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteByte((byte)Decision);
            cursor.WriteVarBuf(_payload);
        }

        // -- impl --

        /// <summary>
        /// NOW-BROWSER: NOW_BROWSER_PROMPT_SUPPRESS
        /// </summary>
        private const ushort SuppressFlag = 0x0001;

        private NowMsgBrowserPromptRsp(uint requestId, NowStatus status, NowBrowserDecision decision, byte[] payload)
        {
            RequestId = requestId;
            _status = status;
            Decision = decision;
            _payload = payload;
        }

        /// <summary>
        /// A successful answer.
        /// </summary>
        public NowMsgBrowserPromptRsp(uint requestId, NowBrowserDecision decision, NowBrowserPromptAnswer answer)
            : this(requestId, NowStatus.Success(), decision, Encode(answer))
        {
        }

        /// <summary>
        /// An answer reporting that the client failed.
        /// </summary>
        public static NowMsgBrowserPromptRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserPromptRsp(requestId, NowStatus.Error(error), NowBrowserDecision.Dismiss, []);
        }

        public uint RequestId { get; }

        public NowBrowserDecision Decision { get; }

        /// <summary>
        /// The user asked not to be asked again by this page.
        /// </summary>
        public bool Suppress { get; init; }

        public bool IsSuccess => _status.IsSuccess;

        /// <summary>
        /// Throws the client's error if the response carries one.
        /// </summary>
        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        /// <summary>
        /// The answer, read as the answer to a prompt of the given kind. A response with an error
        /// status has no answer.
        /// </summary>
        public NowBrowserPromptAnswer Answer(NowBrowserPromptKind kind)
        {
            if (!_status.IsSuccess)
            {
                return NowBrowserPromptAnswer.None.Instance;
            }

            return NowBrowserPromptAnswer.Deserialize(kind, Decision, _payload);
        }

        private static byte[] Encode(NowBrowserPromptAnswer answer)
        {
            var payload = new byte[answer.Size];
            answer.Serialize(new NowWriteCursor(payload));
            return payload;
        }

        private readonly NowStatus _status;
        private readonly byte[] _payload;
    }

    /// <summary>
    /// Withdraws a prompt; the client sends no answer for it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PROMPT_CANCEL_MSG
    /// </summary>
    public sealed record NowMsgBrowserPromptCancel(uint RequestId, NowBrowserCancelReason Reason)
        : INowSerialize, INowDeserialize<NowMsgBrowserPromptCancel>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.Cancel;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.Cancel;

        // -- INowDeserialize --

        static NowMsgBrowserPromptCancel INowDeserialize<NowMsgBrowserPromptCancel>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var requestId = cursor.ReadUInt32Le();
            var reason = (NowBrowserCancelReason)cursor.ReadByte();
            return new NowMsgBrowserPromptCancel(requestId, reason);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteByte((byte)Reason);
        }

        private const uint Size = 5;
    }

    /// <summary>
    /// Stored setting for a site permission.
    /// </summary>
    public enum NowBrowserSitePermissionSetting : byte
    {
        Ask = 0,
        Allow = 1,
        Block = 2,
    }

    /// <summary>
    /// Flags of a <see cref="NowBrowserSitePermissionEntry"/>.
    /// </summary>
    [Flags]
    public enum NowBrowserSitePermissionFlags : byte
    {
        None = 0,
        Policy = 0x01,
    }

    /// <summary>
    /// One stored permission entry returned by <see cref="NowMsgBrowserSitePermissionsRsp"/>.
    /// </summary>
    public sealed record NowBrowserSitePermissionEntry(
        NowBrowserOrigin Origin,
        NowBrowserPermission Permission,
        NowBrowserSitePermissionSetting Setting,
        NowBrowserSitePermissionFlags Flags,
        string Label
    )
    {
        internal const uint FixedPartSize = 4;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + Origin.Size + NowVarStr.LengthOf(Label)));

        internal void Serialize(NowWriteCursor cursor)
        {
            Origin.Serialize(cursor);
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint16Le((ushort)Permission);
            cursor.WriteByte((byte)Setting);
            cursor.WriteByte((byte)Flags);
            cursor.WriteBrowserStr(Label);
        }

        internal static NowBrowserSitePermissionEntry Deserialize(NowReadCursor cursor)
        {
            var origin = NowBrowserOrigin.Deserialize(cursor);
            cursor.EnsureEnoughBytes(FixedPartSize);
            var permission = (NowBrowserPermission)cursor.ReadUInt16Le();
            var setting = (NowBrowserSitePermissionSetting)cursor.ReadByte();
            var flags = (NowBrowserSitePermissionFlags)cursor.ReadByte();
            var label = cursor.ReadBrowserStr();
            return new NowBrowserSitePermissionEntry(origin, permission, setting, flags, label);
        }
    }

    /// <summary>
    /// Asks for stored permissions of one origin, or all origins when Origin is empty.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SITE_PERMISSIONS_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserSitePermissionsReq(uint RequestId, string Origin)
        : INowSerialize, INowDeserialize<NowMsgBrowserSitePermissionsReq>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.SitePermissionsReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.SitePermissionsReq;

        static NowMsgBrowserSitePermissionsReq INowDeserialize<NowMsgBrowserSitePermissionsReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var origin = cursor.ReadBrowserStr();
            return new NowMsgBrowserSitePermissionsReq(requestId, origin);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + NowVarStr.LengthOf(Origin)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteBrowserStr(Origin);
        }
    }

    /// <summary>
    /// Answer to <see cref="NowMsgBrowserSitePermissionsReq"/>, or unsolicited update when RequestId is 0.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SITE_PERMISSIONS_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserSitePermissionsRsp : INowSerialize, INowDeserialize<NowMsgBrowserSitePermissionsRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.SitePermissionsRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.SitePermissionsRsp;

        static NowMsgBrowserSitePermissionsRsp INowDeserialize<NowMsgBrowserSitePermissionsRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var count = cursor.ReadCount();
            var entries = new List<NowBrowserSitePermissionEntry>();
            for (var i = 0; i < count; i++)
            {
                entries.Add(cursor.ReadRecord(NowBrowserSitePermissionEntry.Deserialize));
            }

            if (!status.IsSuccess)
            {
                return new NowMsgBrowserSitePermissionsRsp(requestId, status, []);
            }

            return new NowMsgBrowserSitePermissionsRsp(requestId, status, entries);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4
            + _status.Size
            + NowVarU32.LengthOf((uint)Entries.Count)
            + Entries.Aggregate(0u, (size, entry) => checked(size + NowBrowserWire.RecordSize(entry.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteVarU32((uint)Entries.Count);
            foreach (var entry in Entries)
            {
                cursor.WriteRecord(entry.Size, entry.Serialize);
            }
        }

        private NowMsgBrowserSitePermissionsRsp(uint requestId, NowStatus status, IReadOnlyList<NowBrowserSitePermissionEntry> entries)
        {
            RequestId = requestId;
            _status = status;
            Entries = entries;
        }

        public NowMsgBrowserSitePermissionsRsp(uint requestId, IReadOnlyList<NowBrowserSitePermissionEntry> entries)
            : this(requestId, NowStatus.Success(), entries)
        {
        }

        public static NowMsgBrowserSitePermissionsRsp FromError(uint requestId, NowStatusException error)
        {
            return new NowMsgBrowserSitePermissionsRsp(requestId, NowStatus.Error(error), []);
        }

        public uint RequestId { get; }
        public IReadOnlyList<NowBrowserSitePermissionEntry> Entries { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError()
        {
            _status.ThrowIfError();
        }

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Changes a stored permission for a non-empty, non-opaque origin.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SITE_PERMISSION_SET_MSG
    /// </summary>
    public sealed record NowMsgBrowserSitePermissionSet(
        string Origin,
        NowBrowserPermission Permission,
        NowBrowserSitePermissionSetting Setting
    ) : INowSerialize, INowDeserialize<NowMsgBrowserSitePermissionSet>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.SitePermissionSet;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.SitePermissionSet;

        static NowMsgBrowserSitePermissionSet INowDeserialize<NowMsgBrowserSitePermissionSet>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            var origin = cursor.ReadBrowserStr();
            if (origin.Length == 0 || origin == NowBrowserOrigin.Opaque)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidSitePermissionOrigin);
            }

            cursor.EnsureEnoughBytes(3);
            var permission = (NowBrowserPermission)cursor.ReadUInt16Le();
            var setting = (NowBrowserSitePermissionSetting)cursor.ReadByte();

            return new NowMsgBrowserSitePermissionSet(origin, permission, setting);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(NowVarStr.LengthOf(Origin) + 3));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Origin.Length == 0 || Origin == NowBrowserOrigin.Opaque)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.InvalidSitePermissionOrigin);
            }

            cursor.WriteBrowserStr(Origin);
            cursor.EnsureEnoughBytes(3);
            cursor.WriteUint16Le((ushort)Permission);
            cursor.WriteByte((byte)Setting);
        }
    }

    public enum NowBrowserChooserKind : byte
    {
        Usb = 0x01,
        Hid = 0x02,
        Serial = 0x03,
        Bluetooth = 0x04,
        Capture = 0x05,
    }

    [Flags]
    public enum NowBrowserChooserFlags : byte
    {
        None = 0,
        Multiple = 0x01,
        Rescan = 0x02,
        Audio = 0x04,
    }

    [Flags]
    public enum NowBrowserIdentityAccountFlags : byte
    {
        None = 0,
        Returning = 0x01,
    }

    public sealed record NowBrowserIdentityAccount(
        string AccountId,
        string Name,
        string Email,
        uint Picture = 0,
        NowBrowserIdentityAccountFlags Flags = NowBrowserIdentityAccountFlags.None
    )
    {
        internal uint Size => NowBrowserWire.CheckedSize(() => checked(
            NowVarStr.LengthOf(AccountId) + NowVarStr.LengthOf(Name) + NowVarStr.LengthOf(Email) + 5
        ));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.WriteBrowserStr(AccountId);
            cursor.WriteBrowserStr(Name);
            cursor.WriteBrowserStr(Email);
            cursor.EnsureEnoughBytes(5);
            cursor.WriteUint32Le(Picture);
            cursor.WriteByte((byte)Flags);
        }

        internal static NowBrowserIdentityAccount Deserialize(NowReadCursor cursor)
        {
            var accountId = cursor.ReadBrowserStr();
            var name = cursor.ReadBrowserStr();
            var email = cursor.ReadBrowserStr();
            cursor.EnsureEnoughBytes(5);
            var picture = cursor.ReadUInt32Le();
            var flags = (NowBrowserIdentityAccountFlags)cursor.ReadByte();
            return new NowBrowserIdentityAccount(accountId, name, email, picture, flags);
        }
    }

    public enum NowBrowserChooserItemOp : byte
    {
        Upsert = 0,
        Remove = 1,
    }

    [Flags]
    public enum NowBrowserChooserItemFlags : byte
    {
        None = 0,
        Paired = 0x01,
        Connected = 0x02,
        Window = 0x04,
        Screen = 0x08,
        Tab = 0x10,
    }

    public sealed record NowBrowserChooserItem(
        uint ItemId,
        NowBrowserChooserItemOp Operation,
        NowBrowserChooserItemFlags Flags = NowBrowserChooserItemFlags.None,
        byte Signal = 0xFF,
        uint Image = 0,
        string Label = "",
        string Detail = ""
    )
    {
        private const uint FixedPartSize = 11;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Label) + NowVarStr.LengthOf(Detail)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(ItemId);
            cursor.WriteByte((byte)Operation);
            cursor.WriteByte((byte)Flags);
            cursor.WriteByte(Signal);
            cursor.WriteUint32Le(Image);
            cursor.WriteBrowserStr(Label);
            cursor.WriteBrowserStr(Detail);
        }

        internal static NowBrowserChooserItem Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var itemId = cursor.ReadUInt32Le();
            var op = (NowBrowserChooserItemOp)cursor.ReadByte();
            var flags = (NowBrowserChooserItemFlags)cursor.ReadByte();
            var signal = cursor.ReadByte();
            var image = cursor.ReadUInt32Le();
            var label = cursor.ReadBrowserStr();
            var detail = cursor.ReadBrowserStr();
            return new NowBrowserChooserItem(itemId, op, flags, signal, image, label, detail);
        }
    }

    /// <summary>
    /// Adds, updates, or removes items in an open chooser prompt.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CHOOSER_ITEMS_MSG
    /// </summary>
    public sealed record NowMsgBrowserChooserItems(
        uint RequestId,
        IReadOnlyList<NowBrowserChooserItem> Items,
        bool Replace = false
    ) : INowSerialize, INowDeserialize<NowMsgBrowserChooserItems>
    {
        private const ushort ReplaceFlag = 0x0001;

        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.ChooserItems;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.ChooserItems;

        static NowMsgBrowserChooserItems INowDeserialize<NowMsgBrowserChooserItems>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            var items = new List<NowBrowserChooserItem>();
            for (var i = 0; i < count; i++)
            {
                items.Add(cursor.ReadRecord(NowBrowserChooserItem.Deserialize));
            }

            return new NowMsgBrowserChooserItems(requestId, items, (flags & ReplaceFlag) != 0);
        }

        ushort INowSerialize.Flags => Replace ? ReplaceFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4
            + NowVarU32.LengthOf((uint)Items.Count)
            + Items.Aggregate(0u, (size, item) => checked(size + NowBrowserWire.RecordSize(item.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteVarU32((uint)Items.Count);
            foreach (var item in Items)
            {
                cursor.WriteRecord(item.Size, item.Serialize);
            }
        }
    }

    public enum NowBrowserChooserState : byte
    {
        Idle = 0,
        Scanning = 1,
        AdapterOff = 2,
        NoPermission = 3,
        AdapterMissing = 4,
    }

    /// <summary>
    /// Reports scanning or adapter state for an open chooser prompt.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CHOOSER_STATE_MSG
    /// </summary>
    public sealed record NowMsgBrowserChooserState(uint RequestId, NowBrowserChooserState State, string Message = "")
        : INowSerialize, INowDeserialize<NowMsgBrowserChooserState>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.ChooserState;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.ChooserState;

        static NowMsgBrowserChooserState INowDeserialize<NowMsgBrowserChooserState>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(5);
            var requestId = cursor.ReadUInt32Le();
            var state = (NowBrowserChooserState)cursor.ReadByte();
            var message = cursor.ReadBrowserStr();
            return new NowMsgBrowserChooserState(requestId, state, message);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(5 + NowVarStr.LengthOf(Message)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(5);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteByte((byte)State);
            cursor.WriteBrowserStr(Message);
        }
    }

    public enum NowBrowserChooserAction : byte
    {
        Rescan = 0,
        Highlight = 1,
    }

    /// <summary>
    /// Asks the server to rescan or highlight an item in an open chooser prompt.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CHOOSER_ACTION_MSG
    /// </summary>
    public sealed record NowMsgBrowserChooserAction(uint RequestId, NowBrowserChooserAction Action, uint ItemId = 0)
        : INowSerialize, INowDeserialize<NowMsgBrowserChooserAction>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Prompt;
        public static byte TypeMessageKind => (byte)BrowserPromptMessageKind.ChooserAction;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Prompt;
        byte INowMessage.MessageKind => (byte)BrowserPromptMessageKind.ChooserAction;

        static NowMsgBrowserChooserAction INowDeserialize<NowMsgBrowserChooserAction>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(9);
            var requestId = cursor.ReadUInt32Le();
            var action = (NowBrowserChooserAction)cursor.ReadByte();
            var itemId = cursor.ReadUInt32Le();
            return new NowMsgBrowserChooserAction(requestId, action, itemId);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 9;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(9);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteByte((byte)Action);
            cursor.WriteUint32Le(ItemId);
        }
    }
}