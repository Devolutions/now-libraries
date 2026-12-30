using System.Text;

using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// The tab and document a message belongs to. The document identifier changes with every
    /// cross-document navigation of the tab, so a request naming an earlier document is stale.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CONTEXT
    /// </summary>
    public readonly record struct NowBrowserContext(uint TabId, uint DocumentId)
    {
        internal const uint Size = 8;

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(TabId);
            cursor.WriteUint32Le(DocumentId);
        }

        internal static NowBrowserContext Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var tabId = cursor.ReadUInt32Le();
            var documentId = cursor.ReadUInt32Le();
            return new NowBrowserContext(tabId, documentId);
        }
    }

    /// <summary>
    /// A web origin as the server computed it: its ASCII serialization, such as
    /// "https://example.com", for use as a key ("null" for an opaque origin, empty where a field
    /// allows no origin), and the text to show the user for it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_ORIGIN
    /// </summary>
    public sealed record NowBrowserOrigin(string Serialized, string Display)
    {
        /// <summary>
        /// The serialization every opaque origin shares, such as a sandboxed frame's or a data: URL's.
        /// </summary>
        public const string Opaque = "null";

        public static NowBrowserOrigin Empty { get; } = new("", "");

        public bool IsEmpty => Serialized.Length == 0 && Display.Length == 0;

        /// <summary>
        /// Whether this is an opaque origin. All opaque origins serialize alike, so one never keys a
        /// stored choice or credential.
        /// </summary>
        public bool IsOpaque => Serialized == Opaque;

        /// <summary>
        /// Whether the origin identifies a site, so that choices and credentials may be stored for
        /// it: it is neither empty nor opaque.
        /// </summary>
        public bool IdentifiesSite => Serialized.Length != 0 && !IsOpaque;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(NowVarStr.LengthOf(Serialized) + NowVarStr.LengthOf(Display)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.WriteBrowserStr(Serialized);
            cursor.WriteBrowserStr(Display);
        }

        internal static NowBrowserOrigin Deserialize(NowReadCursor cursor)
        {
            var serialized = cursor.ReadBrowserStr();
            var display = cursor.ReadBrowserStr();
            return new NowBrowserOrigin(serialized, display);
        }
    }

    /// <summary>
    /// A rectangle in remote desktop coordinates, in pixels: the top-left corner and the size.
    ///
    /// NOW-BROWSER: NOW_BROWSER_RECT
    /// </summary>
    public readonly record struct NowBrowserRect(int X, int Y, uint Width, uint Height)
    {
        internal const uint Size = 16;

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(unchecked((uint)X));
            cursor.WriteUint32Le(unchecked((uint)Y));
            cursor.WriteUint32Le(Width);
            cursor.WriteUint32Le(Height);
        }

        internal static NowBrowserRect Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var x = unchecked((int)cursor.ReadUInt32Le());
            var y = unchecked((int)cursor.ReadUInt32Le());
            var width = cursor.ReadUInt32Le();
            var height = cursor.ReadUInt32Le();
            return new NowBrowserRect(x, y, width, height);
        }
    }

    /// <summary>
    /// An answer to a question the user was asked.
    ///
    /// NOW-BROWSER: NOW_BROWSER_DECISION
    /// </summary>
    public enum NowBrowserDecision : byte
    {
        /// <summary>
        /// The user closed the question without answering.
        /// </summary>
        Dismiss = 0,
        Allow = 1,
        Deny = 2,
    }

    /// <summary>
    /// Prompt class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserPromptCaps : uint
    {
        None = 0,
        Permission = 0x0000_0001,
        JsDialog = 0x0000_0002,
        HttpAuth = 0x0000_0004,
        Confirm = 0x0000_0008,
        ChooserUsb = 0x0000_0010,
        ChooserHid = 0x0000_0020,
        ChooserSerial = 0x0000_0040,
        ChooserBluetooth = 0x0000_0080,
        ChooserCapture = 0x0000_0100,
        Identity = 0x0000_0200,
        AppInstall = 0x0000_0400,
        SitePermissions = 0x0000_0800,
    }

    /// <summary>
    /// Tab class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserTabCaps : uint
    {
        None = 0,

        /// <summary>
        /// The client draws the tab strip, toolbar and address bar; the remote desktop is the page viewport.
        /// </summary>
        ClientChrome = 0x0000_0001,
        Indicators = 0x0000_0002,
        Fullscreen = 0x0000_0004,
        StatusText = 0x0000_0008,
        Find = 0x0000_0010,
        Omnibox = 0x0000_0020,
        History = 0x0000_0040,

        /// <summary>
        /// The client follows tab states without drawing any tab interface.
        /// </summary>
        State = 0x0000_0080,
    }

    /// <summary>
    /// Download class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserDownloadCaps : uint
    {
        None = 0,

        /// <summary>
        /// The client shows download progress and offers download actions.
        /// </summary>
        State = 0x0000_0001,

        /// <summary>
        /// Finished downloads are pushed to the client, which stores them where its user chooses.
        /// Needs the transfer class's push capability.
        /// </summary>
        Deliver = 0x0000_0002,

        /// <summary>
        /// The client asks its user to keep or discard dangerous downloads.
        /// </summary>
        Danger = 0x0000_0004,
    }

    /// <summary>
    /// The capability flags of one message class.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CAPABILITY
    /// </summary>
    public readonly record struct NowBrowserCapability(byte MessageClass, uint Flags)
    {
        internal const uint Size = 5;
    }

    /// <summary>
    /// What a prompt asks, which defines its payloads. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserPromptKind : ushort
    {
        Permission = 0x0001,
        JsAlert = 0x0002,
        JsConfirm = 0x0003,
        JsPrompt = 0x0004,
        LeavePage = 0x0005,
        HttpAuth = 0x0006,
        Confirmation = 0x0007,
        Chooser = 0x0008,
        Identity = 0x0009,
        AppInstall = 0x000A,
    }

    /// <summary>
    /// Presentation hints of a prompt request.
    /// </summary>
    [Flags]
    public enum NowBrowserPromptFlags : ushort
    {
        None = 0,
        UserGesture = 0x0001,
        Quiet = 0x0002,

        /// <summary>
        /// The page waits for the answer.
        /// </summary>
        TabModal = 0x0004,
        Embedded = 0x0008,

        /// <summary>
        /// For LeavePage (0x0005), the navigation reloads the page rather than leaving it.
        /// </summary>
        Reload = 0x0010,
    }

    /// <summary>
    /// Flags of an HTTP sign-in prompt payload.
    /// </summary>
    [Flags]
    public enum NowBrowserHttpAuthFlags : byte
    {
        None = 0,
        Proxy = 0x01,
        Failed = 0x02,
        Insecure = 0x04,
    }

    /// <summary>
    /// Kind of confirmation prompt (0x0007).
    /// </summary>
    public enum NowBrowserConfirmationKind : ushort
    {
        FolderUpload = 0x0001,
        DangerousSave = 0x0002,
        BlockedLocation = 0x0003,
        FormResubmission = 0x0004,
        FileEditing = 0x0005,
    }

    /// <summary>
    /// How long a permission answer lasts. Decoding keeps unknown flags, so the server's check
    /// against the scopes it offered sees them.
    /// </summary>
    [Flags]
    public enum NowBrowserScope : uint
    {
        None = 0,
        Once = 0x0000_0001,
        Session = 0x0000_0002,
        Persistent = 0x0000_0004,
    }

    /// <summary>
    /// A permission a page asks for. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserPermission : ushort
    {
        Location = 0x0001,
        Notifications = 0x0002,
        Camera = 0x0003,
        Microphone = 0x0004,
        CameraPanTiltZoom = 0x0005,
        Clipboard = 0x0006,
        Midi = 0x0007,
        MidiSysex = 0x0008,
        ProtectedContent = 0x0009,
        PersistentStorage = 0x000A,
        IdleDetection = 0x000B,
        WindowManagement = 0x000C,
        LocalFonts = 0x000D,
        StorageAccess = 0x000E,
        TopLevelStorageAccess = 0x000F,
        FileEditing = 0x0010,
        AutomaticDownloads = 0x0011,
        Popups = 0x0012,
        KeyboardLock = 0x0013,
        PointerLock = 0x0014,
        MotionSensors = 0x0015,
        Nfc = 0x0016,
        VirtualReality = 0x0017,
        AugmentedReality = 0x0018,
        HandTracking = 0x0019,
        CapturedSurfaceControl = 0x001A,
        LocalNetworkAccess = 0x001B,
        PaymentHandler = 0x001C,
        ProtocolHandler = 0x001D,
        WebAppInstallation = 0x001E,
        WebPrinting = 0x001F,
        SmartCard = 0x0020,
        FileViewing = 0x0021,
    }

    /// <summary>
    /// One permission of a permission prompt. Optional permissions may be granted without the others;
    /// the label is the permission's name in the negotiated language, for clients that do not know it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_PERMISSION_REQUEST
    /// </summary>
    public sealed record NowBrowserPermissionRequest(
        NowBrowserPermission Permission,
        bool Optional,
        string Label,
        string Detail
    );

    /// <summary>
    /// Which JavaScript dialog a page opened.
    /// </summary>
    public enum NowBrowserJsDialog
    {
        Alert,
        Confirm,
        Prompt,

        /// <summary>
        /// The page asks to confirm leaving it.
        /// </summary>
        LeavePage,
    }

    /// <summary>
    /// Why a request was withdrawn. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserCancelReason : byte
    {
        /// <summary>
        /// Withdrawn by the requester: the page, or for a request the client made, the client or its user.
        /// </summary>
        Withdrawn = 0,
        Navigation = 1,
        TabClosed = 2,
        Timeout = 3,
        AnsweredElsewhere = 4,
    }

    /// <summary>
    /// Encoding helpers the NOW-BROWSER messages share.
    /// </summary>
    internal static class NowBrowserWire
    {
        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>
        /// Runs a size calculation whose caller uses <c>checked(...)</c>, converting arithmetic overflow
        /// into <see cref="NowEncodeException"/> with <see cref="NowEncodeException.ErrorKind.MessageTooLarge"/>.
        /// </summary>
        public static uint CheckedSize(Func<uint> compute)
        {
            try
            {
                return compute();
            }
            catch (OverflowException)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.MessageTooLarge);
            }
        }

        public static uint CheckedAdd(uint a, uint b)
        {
            try
            {
                return checked(a + b);
            }
            catch (OverflowException)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.MessageTooLarge);
            }
        }

        public static uint CheckedMul(uint a, uint b)
        {
            try
            {
                return checked(a * b);
            }
            catch (OverflowException)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.MessageTooLarge);
            }
        }

        /// <summary>
        /// Reads a NOW_BROWSER_LIST count no larger than the bytes left, since every element takes
        /// at least one byte.
        /// </summary>
        public static uint ReadCount(this NowReadCursor cursor)
        {
            var count = cursor.ReadVarU32();
            if (count > (uint)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.ListCountExceedsMessage);
            }

            return count;
        }

        /// <summary>
        /// Reads a NOW_VARSTR, refusing invalid UTF-8, a terminator other than 0x00, or embedded U+0000.
        /// NOW-BROWSER text never contains U+0000, so that a receiver handing it to a C string API
        /// does not see it truncated.
        /// </summary>
        public static string ReadBrowserStr(this NowReadCursor cursor)
        {
            var length = cursor.ReadVarU32();
            var data = cursor.ReadBytes(length);
            if (cursor.ReadByte() != 0)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidStringTerminator);
            }

            string value;
            try
            {
                value = StrictUtf8.GetString(data);
            }
            catch (DecoderFallbackException)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidUtf8);
            }

            if (value.Contains('\0'))
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.StringContainsNull);
            }

            return value;
        }

        public static void WriteBrowserStr(this NowWriteCursor cursor, string value)
        {
            if (value.Contains('\0'))
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.StringContainsNull);
            }

            cursor.WriteVarStr(value);
        }

        /// <summary>
        /// The encoded size of a payload of the given length, which travels as a NOW_VARBUF.
        /// </summary>
        public static uint PayloadSize(uint length)
        {
            return CheckedAdd(NowVarU32.LengthOf(length), length);
        }

        /// <summary>
        /// The encoded size of one record in a NOW_BROWSER_RECORD_LIST, framed as a NOW_VARBUF.
        /// </summary>
        public static uint RecordSize(uint innerLength)
        {
            return PayloadSize(innerLength);
        }

        /// <summary>
        /// Writes one NOW_BROWSER_RECORD_LIST record framed as a NOW_VARBUF.
        /// </summary>
        public static void WriteRecord(this NowWriteCursor cursor, uint innerLength, Action<NowWriteCursor> write)
        {
            cursor.WriteVarU32(innerLength);
            cursor.EnsureEnoughBytes(innerLength);
            write(cursor);
        }

        /// <summary>
        /// Reads one NOW_BROWSER_RECORD_LIST record from its NOW_VARBUF slice, silently ignoring
        /// any trailing bytes appended by a newer minor version.
        /// </summary>
        public static T ReadRecord<T>(this NowReadCursor cursor, Func<NowReadCursor, T> read)
        {
            return read(cursor.ReadPayload());
        }

        /// <summary>
        /// Reads a NOW_VARBUF payload as a cursor of its own. Its reader ignores the bytes after the
        /// fields it knows, which a newer minor version may have appended.
        /// </summary>
        public static NowReadCursor ReadPayload(this NowReadCursor cursor)
        {
            return new NowReadCursor(cursor.ReadVarBuf());
        }

        public static NowBrowserDecision ReadDecision(this NowReadCursor cursor)
        {
            var value = cursor.ReadByte();
            if (value > (byte)NowBrowserDecision.Deny)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.InvalidDecision);
            }

            return (NowBrowserDecision)value;
        }
    }
}