using System.Diagnostics;

namespace Devolutions.NowProto.Exceptions
{
    /// <summary>
    /// NOW-proto decoding exception.
    /// </summary>
    public class NowDecodeException : NowException
    {
        internal NowDecodeException(ErrorKind kind)
            : base(KindToMessage(kind))
        {
            Kind = kind;
        }

        public enum ErrorKind
        {
            NotEnoughBytes,
            UnexpectedMessageClass,
            UnexpectedMessageKind,
            InvalidDataStreamFlags,
            InvalidApartmentStateFlags,
            InvalidKbdLayoutFlags,
            InvalidWindowRecEventFlags,
            ListCountExceedsMessage,
            DuplicateCapability,
            InvalidDecision,
            MissingAnswerPayload,
            MaxMessageSizeTooSmall,
            InvalidStringTerminator,
            StringContainsNull,
            InvalidHistoryIndex,
        }

        private static string KindToMessage(ErrorKind kind)
        {
            return kind switch
            {
                ErrorKind.NotEnoughBytes => "Not enough bytes to decode the value.",
                ErrorKind.UnexpectedMessageClass => "Unexpected message class.",
                ErrorKind.UnexpectedMessageKind => "Unexpected message kind.",
                ErrorKind.InvalidDataStreamFlags => "Invalid data stream flags.",
                ErrorKind.InvalidApartmentStateFlags => "Invalid apartment state flags.",
                ErrorKind.InvalidKbdLayoutFlags => "Invalid keyboard layout flags.",
                ErrorKind.InvalidWindowRecEventFlags => "Invalid window recording event flags.",
                ErrorKind.ListCountExceedsMessage => "List count exceeds the message.",
                ErrorKind.DuplicateCapability => "A message class is listed twice in the capabilities.",
                ErrorKind.InvalidDecision => "Unknown decision.",
                ErrorKind.MissingAnswerPayload => "The prompt answer payload is missing.",
                ErrorKind.MaxMessageSizeTooSmall => "The maximum message size is below the minimum.",
                ErrorKind.InvalidStringTerminator => "The string terminator is not 0x00.",
                ErrorKind.StringContainsNull => "The string contains U+0000.",
                ErrorKind.InvalidHistoryIndex => "The current history index names no entry.",
                _ => throw new UnreachableException("Should not be constructed with invalid kind."),
            };
        }

        public ErrorKind Kind { get; }
    }
}