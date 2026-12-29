using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Notification class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserNotificationCaps : uint
    {
        None = 0,
        Show = 0x0000_0001,
        Actions = 0x0000_0002,
        Reply = 0x0000_0004,
    }

    [Flags]
    public enum NowBrowserNotificationFlags : ushort
    {
        None = 0,
        RequireInteraction = 0x0001,
        Silent = 0x0002,
        Renotify = 0x0004,
        Persistent = 0x0008,
        Rtl = 0x0010,
    }

    public enum NowBrowserNotificationActionKind : byte
    {
        Button = 0,
        TextReply = 1,
    }

    public sealed record NowBrowserNotificationAction(
        NowBrowserNotificationActionKind Kind,
        uint Icon,
        string Title,
        string Placeholder = ""
    )
    {
        private const uint FixedPartSize = 5;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Title) + NowVarStr.LengthOf(Placeholder)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteByte((byte)Kind);
            cursor.WriteUint32Le(Icon);
            cursor.WriteBrowserStr(Title);
            cursor.WriteBrowserStr(Placeholder);
        }

        internal static NowBrowserNotificationAction Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var kind = (NowBrowserNotificationActionKind)cursor.ReadByte();
            var icon = cursor.ReadUInt32Le();
            var title = cursor.ReadBrowserStr();
            var placeholder = cursor.ReadBrowserStr();
            return new NowBrowserNotificationAction(kind, icon, title, placeholder);
        }
    }

    /// <summary>
    /// Shows or replaces a web notification on the client.
    ///
    /// NOW-BROWSER: NOW_BROWSER_NOTIFICATION_SHOW_MSG
    /// </summary>
    public sealed record NowMsgBrowserNotificationShow(
        Guid NotificationId,
        uint TabId,
        NowBrowserOrigin Origin,
        string Title,
        string Body,
        NowBrowserNotificationFlags Flags = NowBrowserNotificationFlags.None,
        ulong Timestamp = 0,
        uint Icon = 0,
        uint Image = 0,
        uint Badge = 0,
        string Lang = "",
        IReadOnlyList<NowBrowserNotificationAction>? Actions = null
    ) : INowSerialize, INowDeserialize<NowMsgBrowserNotificationShow>
    {
        private const uint FixedPartSize = 24;

        /// <summary>
        /// Maximum number of actions on a notification (limited by the 1-byte actionIndex in
        /// <see cref="NowMsgBrowserNotificationEvent"/>).
        /// </summary>
        public const int MaxActions = 256;

        public IReadOnlyList<NowBrowserNotificationAction> ActionList => Actions ?? [];

        public static byte TypeMessageClass => NowBrowserMessageClass.Notification;
        public static byte TypeMessageKind => (byte)BrowserNotificationMessageKind.Show;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Notification;
        byte INowMessage.MessageKind => (byte)BrowserNotificationMessageKind.Show;

        static NowMsgBrowserNotificationShow INowDeserialize<NowMsgBrowserNotificationShow>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            var notificationId = cursor.ReadGuid();
            cursor.EnsureEnoughBytes(FixedPartSize);
            var tabId = cursor.ReadUInt32Le();
            var timestamp = cursor.ReadUInt64Le();
            var icon = cursor.ReadUInt32Le();
            var image = cursor.ReadUInt32Le();
            var badge = cursor.ReadUInt32Le();
            var origin = NowBrowserOrigin.Deserialize(cursor);
            var title = cursor.ReadBrowserStr();
            var body = cursor.ReadBrowserStr();
            var lang = cursor.ReadBrowserStr();
            var count = cursor.ReadCount();
            if (count > MaxActions)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.TooManyNotificationActions);
            }

            var actions = new List<NowBrowserNotificationAction>();
            for (var i = 0; i < count; i++)
            {
                actions.Add(cursor.ReadRecord(NowBrowserNotificationAction.Deserialize));
            }

            return new NowMsgBrowserNotificationShow(
                notificationId,
                tabId,
                origin,
                title,
                body,
                (NowBrowserNotificationFlags)flags,
                timestamp,
                icon,
                image,
                badge,
                lang,
                actions
            );
        }

        ushort INowSerialize.Flags => (ushort)Flags;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            NowGuid.LengthOf(NotificationId)
            + FixedPartSize
            + Origin.Size
            + NowVarStr.LengthOf(Title)
            + NowVarStr.LengthOf(Body)
            + NowVarStr.LengthOf(Lang)
            + NowVarU32.LengthOf((uint)ActionList.Count)
            + ActionList.Aggregate(0u, (size, action) => checked(size + NowBrowserWire.RecordSize(action.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (ActionList.Count > MaxActions)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.TooManyNotificationActions);
            }

            cursor.WriteGuid(NotificationId);
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(TabId);
            cursor.WriteUint64Le(Timestamp);
            cursor.WriteUint32Le(Icon);
            cursor.WriteUint32Le(Image);
            cursor.WriteUint32Le(Badge);
            Origin.Serialize(cursor);
            cursor.WriteBrowserStr(Title);
            cursor.WriteBrowserStr(Body);
            cursor.WriteBrowserStr(Lang);
            cursor.WriteVarU32((uint)ActionList.Count);
            foreach (var action in ActionList)
            {
                cursor.WriteRecord(action.Size, action.Serialize);
            }
        }
    }

    /// <summary>
    /// Closes a shown notification.
    ///
    /// NOW-BROWSER: NOW_BROWSER_NOTIFICATION_CLOSE_MSG
    /// </summary>
    public sealed record NowMsgBrowserNotificationClose(Guid NotificationId)
        : INowSerialize, INowDeserialize<NowMsgBrowserNotificationClose>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Notification;
        public static byte TypeMessageKind => (byte)BrowserNotificationMessageKind.Close;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Notification;
        byte INowMessage.MessageKind => (byte)BrowserNotificationMessageKind.Close;

        static NowMsgBrowserNotificationClose INowDeserialize<NowMsgBrowserNotificationClose>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            return new NowMsgBrowserNotificationClose(cursor.ReadGuid());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowGuid.LengthOf(NotificationId);

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.WriteGuid(NotificationId);
        }
    }

    public enum NowBrowserNotificationEventKind : byte
    {
        Clicked = 0,
        Closed = 1,
        ActionClicked = 2,
        ReplySent = 3,
        Blocked = 4,
    }

    /// <summary>
    /// Reports how the user interacted with a notification.
    ///
    /// NOW-BROWSER: NOW_BROWSER_NOTIFICATION_EVENT_MSG
    /// </summary>
    public sealed record NowMsgBrowserNotificationEvent(
        Guid NotificationId,
        NowBrowserNotificationEventKind Event,
        byte ActionIndex = 0,
        string Reply = ""
    ) : INowSerialize, INowDeserialize<NowMsgBrowserNotificationEvent>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Notification;
        public static byte TypeMessageKind => (byte)BrowserNotificationMessageKind.Event;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Notification;
        byte INowMessage.MessageKind => (byte)BrowserNotificationMessageKind.Event;

        static NowMsgBrowserNotificationEvent INowDeserialize<NowMsgBrowserNotificationEvent>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            var notificationId = cursor.ReadGuid();
            cursor.EnsureEnoughBytes(2);
            var kind = (NowBrowserNotificationEventKind)cursor.ReadByte();
            var actionIndex = cursor.ReadByte();
            var reply = cursor.ReadBrowserStr();
            return new NowMsgBrowserNotificationEvent(notificationId, kind, actionIndex, reply);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(NowGuid.LengthOf(NotificationId) + 2 + NowVarStr.LengthOf(Reply)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.WriteGuid(NotificationId);
            cursor.EnsureEnoughBytes(2);
            cursor.WriteByte((byte)Event);
            cursor.WriteByte(ActionIndex);
            cursor.WriteBrowserStr(Reply);
        }
    }
}
