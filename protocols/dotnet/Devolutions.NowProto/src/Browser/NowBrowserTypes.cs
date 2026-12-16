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
    /// "https://example.com", for use as a key, and the text to show the user for it.
    ///
    /// NOW-BROWSER: NOW_BROWSER_ORIGIN
    /// </summary>
    public sealed record NowBrowserOrigin(string Serialized, string Display)
    {
        public static NowBrowserOrigin Empty { get; } = new("", "");

        public bool IsEmpty => Serialized.Length == 0 && Display.Length == 0;

        internal uint Size => NowVarStr.LengthOf(Serialized) + NowVarStr.LengthOf(Display);

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.WriteVarStr(Serialized);
            cursor.WriteVarStr(Display);
        }

        internal static NowBrowserOrigin Deserialize(NowReadCursor cursor)
        {
            var serialized = cursor.ReadVarStr();
            var display = cursor.ReadVarStr();
            return new NowBrowserOrigin(serialized, display);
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
    }

    /// <summary>
    /// How long a permission answer lasts.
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
    /// Why the server withdrew a prompt. Values this library does not know are kept.
    /// </summary>
    public enum NowBrowserCancelReason : byte
    {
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