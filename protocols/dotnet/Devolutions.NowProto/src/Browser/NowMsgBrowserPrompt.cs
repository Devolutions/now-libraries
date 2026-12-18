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

        uint INowSerialize.BodySize =>
            FixedPartSize
            + Origin.Size
            + EmbedderOrigin.Size
            + NowVarStr.LengthOf(Title)
            + NowBrowserWire.PayloadSize(Payload.Size);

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

        uint INowSerialize.BodySize => 4 + _status.Size + 1 + NowBrowserWire.PayloadSize((uint)_payload.Length);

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
}