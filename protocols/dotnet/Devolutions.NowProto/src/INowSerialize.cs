using Devolutions.NowProto.Exceptions;

namespace Devolutions.NowProto
{
    /// <summary>
    /// Serializable NowProto message.
    /// </summary>
    public interface INowSerialize : INowMessage
    {
        /// <summary>
        /// Header flags
        /// </summary>
        ushort Flags { get; }
        /// <summary>
        ///  Serialized message body size.
        /// </summary>
        protected uint BodySize { get; }

        /// <summary>
        /// Serialize message body to the cursor.
        /// </summary>
        protected void SerializeBody(NowWriteCursor cursor);

        /// <summary>
        /// Serialized message size (with header).
        /// </summary>
        sealed uint Size
        {
            get
            {
                try
                {
                    return checked(NowHeader.FixedPartSize + BodySize);
                }
                catch (OverflowException)
                {
                    throw new NowEncodeException(NowEncodeException.ErrorKind.MessageTooLarge);
                }
            }
        }

        /// <summary>
        /// Serialize complete message to the cursor.
        /// </summary>
        sealed void Serialize(NowWriteCursor cursor)
        {
            var header = new NowHeader
            {
                Size = BodySize,
                Flags = Flags,
                MsgClass = MessageClass,
                MsgKind = MessageKind,
            };

            header.Serialize(cursor);
            SerializeBody(cursor);
        }
    }
}