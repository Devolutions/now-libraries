using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Credential class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserCredCaps : uint
    {
        None = 0,
        Passwords = 0x0000_0001,
        Addresses = 0x0000_0002,
        Payment = 0x0000_0004,
        Otp = 0x0000_0008,
        Save = 0x0000_0010,
        ClientCert = 0x0000_0020,
    }

    [Flags]
    public enum NowBrowserCredFormFlags : ushort
    {
        None = 0,
        Embedded = 0x0001,
        NotSecure = 0x0002,
    }

    public enum NowBrowserCredFormKind : byte
    {
        SignIn = 0x01,
        SignUp = 0x02,
        PasswordChange = 0x03,
        Otp = 0x04,
        Address = 0x05,
        PaymentCard = 0x06,
    }

    public enum NowBrowserCredFieldType : ushort
    {
        Username = 0x0001,
        Email = 0x0002,
        CurrentPassword = 0x0003,
        NewPassword = 0x0004,
        Otp = 0x0005,
        FullName = 0x0010,
        GivenName = 0x0011,
        FamilyName = 0x0012,
        Organization = 0x0013,
        StreetAddress = 0x0014,
        City = 0x0015,
        Region = 0x0016,
        PostalCode = 0x0017,
        Country = 0x0018,
        Telephone = 0x0019,
        CardHolder = 0x0020,
        CardNumber = 0x0021,
        CardExpiryMonth = 0x0022,
        CardExpiryYear = 0x0023,
        CardSecurityCode = 0x0024,
        Unknown = 0xFFFF,
    }

    public sealed record NowBrowserCredField(uint FieldId, NowBrowserCredFieldType FieldType, string Label)
    {
        private const uint FixedPartSize = 6;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Label)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(FieldId);
            cursor.WriteUint16Le((ushort)FieldType);
            cursor.WriteBrowserStr(Label);
        }

        internal static NowBrowserCredField Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var fieldId = cursor.ReadUInt32Le();
            var fieldType = (NowBrowserCredFieldType)cursor.ReadUInt16Le();
            var label = cursor.ReadBrowserStr();
            return new NowBrowserCredField(fieldId, fieldType, label);
        }
    }

    /// <summary>
    /// Reports a fillable form when one of its fields receives focus.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CRED_FORM_MSG
    /// </summary>
    public sealed record NowMsgBrowserCredForm(
        uint FormId,
        NowBrowserContext Context,
        NowBrowserCredFormKind FormKind,
        uint FocusedFieldId,
        NowBrowserOrigin Origin,
        IReadOnlyList<NowBrowserCredField> Fields,
        NowBrowserCredFormFlags Flags = NowBrowserCredFormFlags.None,
        NowBrowserOrigin? EmbedderOrigin = null
    ) : INowSerialize, INowDeserialize<NowMsgBrowserCredForm>
    {
        private const uint FixedPartSize = 4 + NowBrowserContext.Size + 1 + 4;

        public NowBrowserOrigin EffectiveEmbedderOrigin => EmbedderOrigin ?? NowBrowserOrigin.Empty;

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.Form;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.Form;

        static NowMsgBrowserCredForm INowDeserialize<NowMsgBrowserCredForm>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var formId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var formKind = (NowBrowserCredFormKind)cursor.ReadByte();
            var focusedFieldId = cursor.ReadUInt32Le();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var embedderOrigin = NowBrowserOrigin.Deserialize(cursor);
            var count = cursor.ReadCount();
            var fields = new List<NowBrowserCredField>();
            for (var i = 0; i < count; i++)
            {
                fields.Add(cursor.ReadRecord(NowBrowserCredField.Deserialize));
            }

            return new NowMsgBrowserCredForm(
                formId,
                context,
                formKind,
                focusedFieldId,
                origin,
                fields,
                (NowBrowserCredFormFlags)flags,
                embedderOrigin
            );
        }

        ushort INowSerialize.Flags => (ushort)Flags;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + Origin.Size
            + EffectiveEmbedderOrigin.Size
            + NowVarU32.LengthOf((uint)Fields.Count)
            + Fields.Aggregate(0u, (size, item) => checked(size + NowBrowserWire.RecordSize(item.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(FormId);
            Context.Serialize(cursor);
            cursor.WriteByte((byte)FormKind);
            cursor.WriteUint32Le(FocusedFieldId);
            Origin.Serialize(cursor);
            EffectiveEmbedderOrigin.Serialize(cursor);
            cursor.WriteVarU32((uint)Fields.Count);
            foreach (var field in Fields)
            {
                cursor.WriteRecord(field.Size, field.Serialize);
            }
        }
    }

    public sealed record NowBrowserCredSuggestion(string CredentialId, string Label, string Sublabel, uint Icon = 0)
    {
        internal uint Size => NowBrowserWire.CheckedSize(() => checked(
            NowVarStr.LengthOf(CredentialId) + NowVarStr.LengthOf(Label) + NowVarStr.LengthOf(Sublabel) + 4
        ));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.WriteBrowserStr(CredentialId);
            cursor.WriteBrowserStr(Label);
            cursor.WriteBrowserStr(Sublabel);
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(Icon);
        }

        internal static NowBrowserCredSuggestion Deserialize(NowReadCursor cursor)
        {
            var credentialId = cursor.ReadBrowserStr();
            var label = cursor.ReadBrowserStr();
            var sublabel = cursor.ReadBrowserStr();
            cursor.EnsureEnoughBytes(4);
            var icon = cursor.ReadUInt32Le();
            return new NowBrowserCredSuggestion(credentialId, label, sublabel, icon);
        }
    }

    /// <summary>
    /// Lists the client's autofill suggestions for a reported form.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CRED_SUGGESTIONS_MSG
    /// </summary>
    public sealed record NowMsgBrowserCredSuggestions(
        uint FormId,
        NowBrowserContext Context,
        IReadOnlyList<NowBrowserCredSuggestion> Suggestions
    ) : INowSerialize, INowDeserialize<NowMsgBrowserCredSuggestions>
    {
        private const uint FixedPartSize = 4 + NowBrowserContext.Size;

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.Suggestions;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.Suggestions;

        static NowMsgBrowserCredSuggestions INowDeserialize<NowMsgBrowserCredSuggestions>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var formId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var count = cursor.ReadCount();
            var suggestions = new List<NowBrowserCredSuggestion>();
            for (var i = 0; i < count; i++)
            {
                suggestions.Add(cursor.ReadRecord(NowBrowserCredSuggestion.Deserialize));
            }

            return new NowMsgBrowserCredSuggestions(formId, context, suggestions);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarU32.LengthOf((uint)Suggestions.Count)
            + Suggestions.Aggregate(0u, (size, suggestion) => checked(size + NowBrowserWire.RecordSize(suggestion.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(FormId);
            Context.Serialize(cursor);
            cursor.WriteVarU32((uint)Suggestions.Count);
            foreach (var suggestion in Suggestions)
            {
                cursor.WriteRecord(suggestion.Size, suggestion.Serialize);
            }
        }
    }

    /// <summary>
    /// Asks the client for the field values of the suggestion the user selected.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CRED_FILL_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserCredFillReq(
        uint RequestId,
        uint FormId,
        NowBrowserContext Context,
        string CredentialId,
        IReadOnlyList<uint> FieldIds
    ) : INowSerialize, INowDeserialize<NowMsgBrowserCredFillReq>
    {
        private const uint FixedPartSize = 8 + NowBrowserContext.Size;

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.FillReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.FillReq;

        static NowMsgBrowserCredFillReq INowDeserialize<NowMsgBrowserCredFillReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var formId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var credentialId = cursor.ReadBrowserStr();
            var count = cursor.ReadCount();
            if ((ulong)count * 4 > (ulong)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var fieldIds = new List<uint>();
            for (var i = 0; i < count; i++)
            {
                fieldIds.Add(cursor.ReadUInt32Le());
            }

            return new NowMsgBrowserCredFillReq(requestId, formId, context, credentialId, fieldIds);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(CredentialId)
            + NowVarU32.LengthOf((uint)FieldIds.Count)
            + (uint)FieldIds.Count * 4
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(FormId);
            Context.Serialize(cursor);
            cursor.WriteBrowserStr(CredentialId);
            cursor.WriteVarU32((uint)FieldIds.Count);
            foreach (var fieldId in FieldIds)
            {
                cursor.EnsureEnoughBytes(4);
                cursor.WriteUint32Le(fieldId);
            }
        }
    }

    public sealed record NowBrowserCredFieldValue(uint FieldId, string Value)
    {
        public override string ToString() => $"NowBrowserCredFieldValue {{ FieldId = {FieldId}, Value = <redacted> }}";

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(4 + NowVarStr.LengthOf(Value)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(FieldId);
            cursor.WriteBrowserStr(Value);
        }

        internal static NowBrowserCredFieldValue Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var fieldId = cursor.ReadUInt32Le();
            var value = cursor.ReadBrowserStr();
            return new NowBrowserCredFieldValue(fieldId, value);
        }
    }

    /// <summary>
    /// Returns sensitive field values to fill a form.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CRED_FILL_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserCredFillRsp : INowSerialize, INowDeserialize<NowMsgBrowserCredFillRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.FillRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.FillRsp;

        static NowMsgBrowserCredFillRsp INowDeserialize<NowMsgBrowserCredFillRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var count = cursor.ReadCount();
            var values = new List<NowBrowserCredFieldValue>();
            for (var i = 0; i < count; i++)
            {
                values.Add(cursor.ReadRecord(NowBrowserCredFieldValue.Deserialize));
            }

            return new NowMsgBrowserCredFillRsp(requestId, status, values);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4
            + _status.Size
            + NowVarU32.LengthOf((uint)Values.Count)
            + Values.Aggregate(0u, (size, value) => checked(size + NowBrowserWire.RecordSize(value.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteVarU32((uint)Values.Count);
            foreach (var value in Values)
            {
                cursor.WriteRecord(value.Size, value.Serialize);
            }
        }

        public NowMsgBrowserCredFillRsp(uint requestId, IReadOnlyList<NowBrowserCredFieldValue> values)
            : this(requestId, NowStatus.Success(), values)
        {
        }

        public static NowMsgBrowserCredFillRsp FromError(uint requestId, NowStatusException error) =>
            new(requestId, NowStatus.Error(error), []);

        private NowMsgBrowserCredFillRsp(uint requestId, NowStatus status, IReadOnlyList<NowBrowserCredFieldValue> values)
        {
            RequestId = requestId;
            _status = status;
            Values = values;
        }

        public uint RequestId { get; }
        public IReadOnlyList<NowBrowserCredFieldValue> Values { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError() => _status.ThrowIfError();

        public override string ToString() => $"NowMsgBrowserCredFillRsp {{ RequestId = {RequestId}, ValueCount = {Values.Count} }}";

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Offers to save or update submitted credentials on the client.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CRED_SAVE_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserCredSaveReq(
        uint RequestId,
        NowBrowserContext Context,
        NowBrowserOrigin Origin,
        string Username,
        string Password,
        bool Update = false,
        string PreviousUsername = ""
    ) : INowSerialize, INowDeserialize<NowMsgBrowserCredSaveReq>
    {
        private const ushort UpdateFlag = 0x0001;
        private const uint FixedPartSize = 4 + NowBrowserContext.Size;

        public override string ToString() =>
            $"NowMsgBrowserCredSaveReq {{ RequestId = {RequestId}, Context = {Context}, Origin = {Origin}, Username = {Username}, Password = <redacted>, Update = {Update} }}";

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.SaveReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.SaveReq;

        static NowMsgBrowserCredSaveReq INowDeserialize<NowMsgBrowserCredSaveReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var username = cursor.ReadBrowserStr();
            var password = cursor.ReadBrowserStr();
            var previousUsername = cursor.ReadBrowserStr();
            return new NowMsgBrowserCredSaveReq(
                requestId,
                context,
                origin,
                username,
                password,
                (flags & UpdateFlag) != 0,
                previousUsername
            );
        }

        ushort INowSerialize.Flags => Update ? UpdateFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + Origin.Size
            + NowVarStr.LengthOf(Username)
            + NowVarStr.LengthOf(Password)
            + NowVarStr.LengthOf(PreviousUsername)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            Context.Serialize(cursor);
            Origin.Serialize(cursor);
            cursor.WriteBrowserStr(Username);
            cursor.WriteBrowserStr(Password);
            cursor.WriteBrowserStr(PreviousUsername);
        }
    }

    /// <summary>
    /// Answer to <see cref="NowMsgBrowserCredSaveReq"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CRED_SAVE_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserCredSaveRsp : INowSerialize, INowDeserialize<NowMsgBrowserCredSaveRsp>
    {
        private const ushort NeverFlag = 0x0001;

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.SaveRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.SaveRsp;

        static NowMsgBrowserCredSaveRsp INowDeserialize<NowMsgBrowserCredSaveRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var decision = cursor.ReadDecision();
            return new NowMsgBrowserCredSaveRsp(requestId, status, decision, (flags & NeverFlag) != 0);
        }

        ushort INowSerialize.Flags => Never ? NeverFlag : (ushort)0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size + 1));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.EnsureEnoughBytes(1);
            cursor.WriteByte((byte)Decision);
        }

        public NowMsgBrowserCredSaveRsp(uint requestId, NowBrowserDecision decision, bool never = false)
            : this(requestId, NowStatus.Success(), decision, never)
        {
        }

        public static NowMsgBrowserCredSaveRsp FromError(uint requestId, NowStatusException error) =>
            new(requestId, NowStatus.Error(error), NowBrowserDecision.Dismiss, false);

        private NowMsgBrowserCredSaveRsp(uint requestId, NowStatus status, NowBrowserDecision decision, bool never)
        {
            RequestId = requestId;
            _status = status;
            Decision = decision;
            Never = never;
        }

        public uint RequestId { get; }
        public NowBrowserDecision Decision { get; }
        public bool Never { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError() => _status.ThrowIfError();

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Asks the client to select a TLS client certificate.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CERT_SELECT_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserCertSelectReq(
        uint RequestId,
        NowBrowserContext Context,
        NowBrowserOrigin PageOrigin,
        string HostPort,
        IReadOnlyList<byte[]> Authorities,
        IReadOnlyList<ushort> Algorithms,
        bool Proxy = false
    ) : INowSerialize, INowDeserialize<NowMsgBrowserCertSelectReq>
    {
        private const ushort ProxyFlag = 0x0001;
        private const uint FixedPartSize = 4 + NowBrowserContext.Size;

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.CertSelectReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.CertSelectReq;

        static NowMsgBrowserCertSelectReq INowDeserialize<NowMsgBrowserCertSelectReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var pageOrigin = NowBrowserOrigin.Deserialize(cursor);
            var hostPort = cursor.ReadBrowserStr();
            var authCount = cursor.ReadCount();
            var authorities = new List<byte[]>();
            for (var i = 0; i < authCount; i++)
            {
                authorities.Add(cursor.ReadVarBuf().ToArray());
            }

            var algCount = cursor.ReadCount();
            if ((ulong)algCount * 2 > (ulong)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var algorithms = new List<ushort>();
            for (var i = 0; i < algCount; i++)
            {
                algorithms.Add(cursor.ReadUInt16Le());
            }

            return new NowMsgBrowserCertSelectReq(
                requestId,
                context,
                pageOrigin,
                hostPort,
                authorities,
                algorithms,
                (flags & ProxyFlag) != 0
            );
        }

        ushort INowSerialize.Flags => Proxy ? ProxyFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + PageOrigin.Size
            + NowVarStr.LengthOf(HostPort)
            + NowVarU32.LengthOf((uint)Authorities.Count)
            + Authorities.Aggregate(0u, (size, authority) => checked(size + NowBrowserWire.PayloadSize((uint)authority.Length)))
            + NowVarU32.LengthOf((uint)Algorithms.Count)
            + (uint)Algorithms.Count * 2
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            Context.Serialize(cursor);
            PageOrigin.Serialize(cursor);
            cursor.WriteBrowserStr(HostPort);
            cursor.WriteVarU32((uint)Authorities.Count);
            foreach (var authority in Authorities)
            {
                cursor.WriteVarBuf(authority);
            }

            cursor.WriteVarU32((uint)Algorithms.Count);
            foreach (var algorithm in Algorithms)
            {
                cursor.EnsureEnoughBytes(2);
                cursor.WriteUint16Le(algorithm);
            }
        }
    }

    /// <summary>
    /// Answer to <see cref="NowMsgBrowserCertSelectReq"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CERT_SELECT_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserCertSelectRsp : INowSerialize, INowDeserialize<NowMsgBrowserCertSelectRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.CertSelectRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.CertSelectRsp;

        static NowMsgBrowserCertSelectRsp INowDeserialize<NowMsgBrowserCertSelectRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var decision = cursor.ReadDecision();
            cursor.EnsureEnoughBytes(4);
            var keyId = cursor.ReadUInt32Le();
            var chainCount = cursor.ReadCount();
            var chain = new List<byte[]>();
            for (var i = 0; i < chainCount; i++)
            {
                chain.Add(cursor.ReadVarBuf().ToArray());
            }

            var algCount = cursor.ReadCount();
            if ((ulong)algCount * 2 > (ulong)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var algorithms = new List<ushort>();
            for (var i = 0; i < algCount; i++)
            {
                algorithms.Add(cursor.ReadUInt16Le());
            }

            return new NowMsgBrowserCertSelectRsp(requestId, status, decision, keyId, chain, algorithms);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            4
            + _status.Size
            + 5
            + NowVarU32.LengthOf((uint)Chain.Count)
            + Chain.Aggregate(0u, (size, cert) => checked(size + NowBrowserWire.PayloadSize((uint)cert.Length)))
            + NowVarU32.LengthOf((uint)Algorithms.Count)
            + (uint)Algorithms.Count * 2
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.EnsureEnoughBytes(5);
            cursor.WriteByte((byte)Decision);
            cursor.WriteUint32Le(KeyId);
            cursor.WriteVarU32((uint)Chain.Count);
            foreach (var cert in Chain)
            {
                cursor.WriteVarBuf(cert);
            }

            cursor.WriteVarU32((uint)Algorithms.Count);
            foreach (var algorithm in Algorithms)
            {
                cursor.EnsureEnoughBytes(2);
                cursor.WriteUint16Le(algorithm);
            }
        }

        public NowMsgBrowserCertSelectRsp(
            uint requestId,
            NowBrowserDecision decision,
            uint keyId,
            IReadOnlyList<byte[]> chain,
            IReadOnlyList<ushort> algorithms
        )
            : this(requestId, NowStatus.Success(), decision, keyId, chain, algorithms)
        {
        }

        public static NowMsgBrowserCertSelectRsp FromError(uint requestId, NowStatusException error) =>
            new(requestId, NowStatus.Error(error), NowBrowserDecision.Dismiss, 0, [], []);

        private NowMsgBrowserCertSelectRsp(
            uint requestId,
            NowStatus status,
            NowBrowserDecision decision,
            uint keyId,
            IReadOnlyList<byte[]> chain,
            IReadOnlyList<ushort> algorithms
        )
        {
            RequestId = requestId;
            _status = status;
            Decision = decision;
            KeyId = keyId;
            Chain = chain;
            Algorithms = algorithms;
        }

        public uint RequestId { get; }
        public NowBrowserDecision Decision { get; }
        public uint KeyId { get; }
        public IReadOnlyList<byte[]> Chain { get; }
        public IReadOnlyList<ushort> Algorithms { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError() => _status.ThrowIfError();

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Asks the client to sign TLS handshake data with a previously selected private key.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CERT_SIGN_REQ_MSG
    /// </summary>
    public sealed record NowMsgBrowserCertSignReq(uint RequestId, uint KeyId, ushort Algorithm, byte[] Input)
        : INowSerialize, INowDeserialize<NowMsgBrowserCertSignReq>
    {
        private const uint FixedPartSize = 10;

        public override string ToString() =>
            $"NowMsgBrowserCertSignReq {{ RequestId = {RequestId}, KeyId = {KeyId}, Algorithm = {Algorithm}, InputLength = {Input.Length} }}";

        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.CertSignReq;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.CertSignReq;

        static NowMsgBrowserCertSignReq INowDeserialize<NowMsgBrowserCertSignReq>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var requestId = cursor.ReadUInt32Le();
            var keyId = cursor.ReadUInt32Le();
            var algorithm = cursor.ReadUInt16Le();
            var input = cursor.ReadVarBuf().ToArray();
            return new NowMsgBrowserCertSignReq(requestId, keyId, algorithm, input);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowBrowserWire.PayloadSize((uint)Input.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteUint32Le(KeyId);
            cursor.WriteUint16Le(Algorithm);
            cursor.WriteVarBuf(Input);
        }
    }

    /// <summary>
    /// Answer to <see cref="NowMsgBrowserCertSignReq"/>.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CERT_SIGN_RSP_MSG
    /// </summary>
    public sealed class NowMsgBrowserCertSignRsp : INowSerialize, INowDeserialize<NowMsgBrowserCertSignRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.CertSignRsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.CertSignRsp;

        static NowMsgBrowserCertSignRsp INowDeserialize<NowMsgBrowserCertSignRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var requestId = cursor.ReadUInt32Le();
            var status = NowStatus.Deserialize(cursor);
            var signature = cursor.ReadVarBuf().ToArray();
            return new NowMsgBrowserCertSignRsp(requestId, status, signature);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + _status.Size + NowBrowserWire.PayloadSize((uint)Signature.Length)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(RequestId);
            _status.Serialize(cursor);
            cursor.WriteVarBuf(Signature);
        }

        public NowMsgBrowserCertSignRsp(uint requestId, byte[] signature)
            : this(requestId, NowStatus.Success(), signature)
        {
        }

        public static NowMsgBrowserCertSignRsp FromError(uint requestId, NowStatusException error) =>
            new(requestId, NowStatus.Error(error), []);

        private NowMsgBrowserCertSignRsp(uint requestId, NowStatus status, byte[] signature)
        {
            RequestId = requestId;
            _status = status;
            Signature = signature;
        }

        public uint RequestId { get; }
        public byte[] Signature { get; }
        public bool IsSuccess => _status.IsSuccess;

        public void ThrowIfError() => _status.ThrowIfError();

        public override string ToString() =>
            $"NowMsgBrowserCertSignRsp {{ RequestId = {RequestId}, SignatureLength = {Signature.Length} }}";

        private readonly NowStatus _status;
    }

    /// <summary>
    /// Releases a previously selected client certificate key handle.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CERT_RELEASE_MSG
    /// </summary>
    public sealed record NowMsgBrowserCertRelease(uint KeyId)
        : INowSerialize, INowDeserialize<NowMsgBrowserCertRelease>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Cred;
        public static byte TypeMessageKind => (byte)BrowserCredMessageKind.CertRelease;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Cred;
        byte INowMessage.MessageKind => (byte)BrowserCredMessageKind.CertRelease;

        static NowMsgBrowserCertRelease INowDeserialize<NowMsgBrowserCertRelease>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            return new NowMsgBrowserCertRelease(cursor.ReadUInt32Le());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 4;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(KeyId);
        }
    }
}
