using Devolutions.NowProto.Exceptions;

namespace Devolutions.NowProto
{
    /// <summary>
    /// Wrapper type for messages transferred over the NOW-PROTO communication channel.
    ///
    /// NOW-PROTO: NOW_*_MSG messages
    /// </summary>
    public class NowMessage
    {
        // NOW-PROTO: NOW_CHANNEL_MSG_CLASS_ID
        public const byte ClassChannel = 0x10;

        // NOW-PROTO: NOW_SYSTEM_MSG_CLASS_ID
        public const byte ClassSystem = 0x11;

        // NOW-PROTO: NOW_SESSION_MSG_CLASS_ID
        public const byte ClassSession = 0x12;

        // NOW-PROTO: NOW_EXEC_MSG_CLASS_ID
        public const byte ClassExec = 0x13;

        // NOW-PROTO: NOW_RDM_MSG_CLASS_ID
        public const byte ClassRdm = 0x14;

        /// <summary>
        /// Immutable message view. Allows to read message header and body without deserialization
        /// or to perform deserialization to specific message type on demand.
        /// </summary>
        public readonly struct NowMessageView
        {
            internal NowMessageView(NowHeader header, ArraySegment<byte> body)
            {
                _header = header;
                _body = body;
            }

            /// <summary>
            /// Converts stack allocated message view to owned reference-counted message.
            /// </summary>
            public NowMessage ToOwned()
            {
                var bodyCopy = new byte[_body.Count];
                _body.CopyTo(bodyCopy);
                return new NowMessage(_header, bodyCopy);
            }

            /// <summary>
            /// Deserializes message to a specific message type.
            /// </summary>
            public T Deserialize<T>() where T : INowDeserialize<T>
            {
                if (_header.MsgClass != T.TypeMessageClass)
                {
                    throw new NowDecodeException(NowDecodeException.ErrorKind.UnexpectedMessageClass);
                }

                if (_header.MsgKind != T.TypeMessageKind)
                {
                    throw new NowDecodeException(NowDecodeException.ErrorKind.UnexpectedMessageKind);
                }

                var reader = new NowReadCursor(_body);
                return T.Deserialize(_header.Flags, reader);
            }

            /// <summary>
            /// Gets the total size of the message including header and body.
            /// </summary>
            public uint FrameSize => checked(NowHeader.FixedPartSize + _header.Size);

            public byte MessageClass => _header.MsgClass;
            public byte MessageKind => _header.MsgKind;
            public ushort Flags => _header.Flags;
            public ReadOnlySpan<byte> Body => _body;

            private readonly NowHeader _header;
            private readonly ArraySegment<byte> _body;
        }

        /// <summary>
        /// Constructs new arbitrary message. Underlying body/class/kind correctness is not validated.
        /// </summary>
        public NowMessage(byte msgClass, byte msgKind, ushort flags, byte[] body)
        {
            _header = new NowHeader
            {
                Size = (uint)body.Length,
                MsgClass = msgClass,
                MsgKind = msgKind,
                Flags = flags,
            };

            _body = body;
        }

        private NowMessage(NowHeader header, byte[] body)
        {
            _header = header;
            _body = body;
        }

        /// <summary>
        /// Helper method to ensure enough bytes are available in the input span to read a full message
        /// prior to deserialization.
        /// </summary>
        public static bool IsInputHasEnoughBytes(ArraySegment<byte> input)
        {
            if (input.Count < NowHeader.FixedPartSize)
            {
                return false;
            }
            var header = NowHeader.Deserialize(new NowReadCursor(input));
            // In 64 bits, so that a size close to uint.MaxValue does not wrap to a small total.
            return (ulong)input.Count >= (ulong)NowHeader.FixedPartSize + header.Size;
        }

        /// <summary>
        /// Reads NowMessage from the input span represented as a `NowMessageView`.
        /// Note that the actual message body deserialization is not performed here.
        /// See `NowMessageView` methods for deserialization.
        /// </summary>
        public static NowMessageView Read(NowReadCursor cursor)
        {
            var header = NowHeader.Deserialize(cursor);
            var body = cursor.ReadBytes(header.Size);

            return new NowMessageView(header, body);
        }

        /// <summary>
        /// Reads NowMessage from the input cursor, rejecting frames whose total size (header plus
        /// body) exceeds <paramref name="maxMessageSize"/>.
        /// </summary>
        public static NowMessageView Read(NowReadCursor cursor, uint maxMessageSize)
        {
            var header = NowHeader.Deserialize(cursor);
            if ((ulong)NowHeader.FixedPartSize + header.Size > maxMessageSize)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.MessageTooLarge);
            }

            var body = cursor.ReadBytes(header.Size);

            return new NowMessageView(header, body);
        }

        public NowMessageView Inspect()
        {
            return new NowMessageView(_header, _body);
        }

        private readonly NowHeader _header;
        private readonly byte[] _body;
    }
}