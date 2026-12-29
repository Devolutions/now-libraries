using System.Diagnostics;

namespace Devolutions.NowProto.Exceptions
{
    /// <summary>
    /// NOW-proto encoding exception.
    /// </summary>
    public class NowEncodeException : NowException
    {
        internal NowEncodeException(ErrorKind kind)
            : base(KindToMessage(kind))
        {
            Kind = kind;
        }

        public enum ErrorKind
        {
            NotEnoughBytes,
            VarU32OutOfRange,
            HeartbeatOutOfRange,
            InvalidApartmentState,
            StringContainsNull,
            MaxMessageSizeTooSmall,
            DuplicateCapability,
            TransferChunkTooLarge,
            ImageDimensionTooLarge,
            SensorFrequencyTooHigh,
            NonFiniteFloat,
            InvalidSitePermissionOrigin,
            InvalidRelativePath,
            InvalidFileName,
            MessageTooLarge,
            InvalidImage,
            TooManyNotificationActions,
        }

        private static string KindToMessage(ErrorKind kind)
        {
            return kind switch
            {
                ErrorKind.NotEnoughBytes => "Not enough bytes to encode the value.",
                ErrorKind.VarU32OutOfRange => "Failed to encode VarU32, value out of range.",
                ErrorKind.HeartbeatOutOfRange => "Failed to encode heartbeat interval, value out of range.",
                ErrorKind.InvalidApartmentState => "Invalid apartment state.",
                ErrorKind.StringContainsNull => "The string contains U+0000.",
                ErrorKind.MaxMessageSizeTooSmall => "The maximum message size is below the minimum.",
                ErrorKind.DuplicateCapability => "A message class is listed twice in the capabilities.",
                ErrorKind.TransferChunkTooLarge => "The transfer chunk exceeds the 64 KiB limit.",
                ErrorKind.ImageDimensionTooLarge => "The image dimension exceeds 1024 pixels.",
                ErrorKind.SensorFrequencyTooHigh => "The sensor frequency exceeds 60 Hz.",
                ErrorKind.NonFiniteFloat => "NOW_BROWSER_F64 must be finite.",
                ErrorKind.InvalidSitePermissionOrigin => "Site permission origin must identify a site.",
                ErrorKind.InvalidRelativePath => "Picked file relative path is invalid.",
                ErrorKind.InvalidFileName => "Picked file name is invalid.",
                ErrorKind.MessageTooLarge => "The encoded message size overflows uint.",
                ErrorKind.InvalidImage => "Image dimensions, scale, or data are invalid.",
                ErrorKind.TooManyNotificationActions => "Notification exceeds 256 actions.",
                _ => throw new UnreachableException("Should not be constructed with invalid kind.")
            };
        }

        public ErrorKind Kind { get; }
    }
}