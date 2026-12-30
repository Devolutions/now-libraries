using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Popup class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserPopupCaps : uint
    {
        None = 0,
        ContextMenu = 0x0000_0001,
        Select = 0x0000_0002,
        Autofill = 0x0000_0004,
        Datalist = 0x0000_0008,
        Tooltip = 0x0000_0010,
    }

    /// <summary>
    /// Presentation flags of a <see cref="NowMsgBrowserPopupShow"/>.
    /// </summary>
    [Flags]
    public enum NowBrowserPopupFlags : ushort
    {
        None = 0,
        Rtl = 0x0001,
        AlignEnd = 0x0002,
        MultiSelect = 0x0004,
        FromTouch = 0x0008,
    }

    /// <summary>
    /// What kind of popup a <see cref="NowMsgBrowserPopupShow"/> opens.
    /// </summary>
    public enum NowBrowserPopupKind : byte
    {
        ContextMenu = 0x01,
        Select = 0x02,
        Autofill = 0x03,
        Datalist = 0x04,
    }

    /// <summary>
    /// Who receives keyboard input while a popup is open.
    /// </summary>
    public enum NowBrowserPopupKeyboard : byte
    {
        Capture = 0x00,
        Navigation = 0x01,
    }

    /// <summary>
    /// What kind of entry a <see cref="NowBrowserPopupItem"/> is.
    /// </summary>
    public enum NowBrowserPopupItemType : byte
    {
        Command = 0,
        Checkbox = 1,
        Radio = 2,
        Separator = 3,
        Submenu = 4,
        GroupHeading = 5,
        FooterAction = 6,
    }

    /// <summary>
    /// Flags of a <see cref="NowBrowserPopupItem"/>.
    /// </summary>
    [Flags]
    public enum NowBrowserPopupItemFlags : byte
    {
        None = 0,
        Enabled = 0x01,
        Checked = 0x02,
        Deletable = 0x04,
        PageControlled = 0x08,
    }

    /// <summary>
    /// One entry in a popup menu.
    ///
    /// NOW-BROWSER: NOW_BROWSER_POPUP_ITEM
    /// </summary>
    public sealed record NowBrowserPopupItem(
        uint ItemId,
        uint ParentId,
        NowBrowserPopupItemType ItemType,
        NowBrowserPopupItemFlags Flags,
        uint Icon,
        string Label,
        string Sublabel,
        string Accelerator
    )
    {
        internal const uint FixedPartSize = 14;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(Label)
            + NowVarStr.LengthOf(Sublabel)
            + NowVarStr.LengthOf(Accelerator)
        ));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(ItemId);
            cursor.WriteUint32Le(ParentId);
            cursor.WriteByte((byte)ItemType);
            cursor.WriteByte((byte)Flags);
            cursor.WriteUint32Le(Icon);
            cursor.WriteBrowserStr(Label);
            cursor.WriteBrowserStr(Sublabel);
            cursor.WriteBrowserStr(Accelerator);
        }

        internal static NowBrowserPopupItem Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var itemId = cursor.ReadUInt32Le();
            var parentId = cursor.ReadUInt32Le();
            var itemType = (NowBrowserPopupItemType)cursor.ReadByte();
            var flags = (NowBrowserPopupItemFlags)cursor.ReadByte();
            var icon = cursor.ReadUInt32Le();
            var label = cursor.ReadBrowserStr();
            var sublabel = cursor.ReadBrowserStr();
            var accelerator = cursor.ReadBrowserStr();
            return new NowBrowserPopupItem(itemId, parentId, itemType, flags, icon, label, sublabel, accelerator);
        }
    }

    /// <summary>
    /// Opens a popup anchored to a rectangle in the remote desktop.
    ///
    /// NOW-BROWSER: NOW_BROWSER_POPUP_SHOW_MSG
    /// </summary>
    public sealed record NowMsgBrowserPopupShow(
        uint PopupId,
        NowBrowserContext Context,
        NowBrowserPopupKind Kind,
        NowBrowserPopupKeyboard Keyboard,
        NowBrowserRect Anchor,
        IReadOnlyList<NowBrowserPopupItem> Items
    ) : INowSerialize, INowDeserialize<NowMsgBrowserPopupShow>
    {
        public NowBrowserPopupFlags Flags { get; init; } = NowBrowserPopupFlags.None;
        public uint SelectedItemId { get; init; }
        public uint FontSize { get; init; }

        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Popup;
        public static byte TypeMessageKind => (byte)BrowserPopupMessageKind.Show;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Popup;
        byte INowMessage.MessageKind => (byte)BrowserPopupMessageKind.Show;

        // -- INowDeserialize --

        static NowMsgBrowserPopupShow INowDeserialize<NowMsgBrowserPopupShow>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var popupId = cursor.ReadUInt32Le();
            var context = NowBrowserContext.Deserialize(cursor);
            var kind = (NowBrowserPopupKind)cursor.ReadByte();
            var keyboard = (NowBrowserPopupKeyboard)cursor.ReadByte();
            var anchor = NowBrowserRect.Deserialize(cursor);
            var selectedItemId = cursor.ReadUInt32Le();
            var fontSize = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            var items = new List<NowBrowserPopupItem>();
            for (var i = 0; i < count; i++)
            {
                items.Add(cursor.ReadRecord(NowBrowserPopupItem.Deserialize));
            }

            return new NowMsgBrowserPopupShow(popupId, context, kind, keyboard, anchor, items)
            {
                Flags = (NowBrowserPopupFlags)flags,
                SelectedItemId = selectedItemId,
                FontSize = fontSize,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => (ushort)Flags;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarU32.LengthOf((uint)Items.Count)
            + Items.Aggregate(0u, (size, item) => checked(size + NowBrowserWire.RecordSize(item.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(PopupId);
            Context.Serialize(cursor);
            cursor.WriteByte((byte)Kind);
            cursor.WriteByte((byte)Keyboard);
            Anchor.Serialize(cursor);
            cursor.WriteUint32Le(SelectedItemId);
            cursor.WriteUint32Le(FontSize);
            cursor.WriteVarU32((uint)Items.Count);
            foreach (var item in Items)
            {
                cursor.WriteRecord(item.Size, item.Serialize);
            }
        }

        private const uint FixedPartSize = 4 + NowBrowserContext.Size + 2 + NowBrowserRect.Size + 8;
    }

    /// <summary>
    /// Replaces the anchor, selection and items of an open popup.
    ///
    /// NOW-BROWSER: NOW_BROWSER_POPUP_UPDATE_MSG
    /// </summary>
    public sealed record NowMsgBrowserPopupUpdate(
        uint PopupId,
        NowBrowserRect Anchor,
        uint SelectedItemId,
        IReadOnlyList<NowBrowserPopupItem> Items
    ) : INowSerialize, INowDeserialize<NowMsgBrowserPopupUpdate>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Popup;
        public static byte TypeMessageKind => (byte)BrowserPopupMessageKind.Update;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Popup;
        byte INowMessage.MessageKind => (byte)BrowserPopupMessageKind.Update;

        // -- INowDeserialize --

        static NowMsgBrowserPopupUpdate INowDeserialize<NowMsgBrowserPopupUpdate>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var popupId = cursor.ReadUInt32Le();
            var anchor = NowBrowserRect.Deserialize(cursor);
            var selectedItemId = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            var items = new List<NowBrowserPopupItem>();
            for (var i = 0; i < count; i++)
            {
                items.Add(cursor.ReadRecord(NowBrowserPopupItem.Deserialize));
            }

            return new NowMsgBrowserPopupUpdate(popupId, anchor, selectedItemId, items);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarU32.LengthOf((uint)Items.Count)
            + Items.Aggregate(0u, (size, item) => checked(size + NowBrowserWire.RecordSize(item.Size)))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(PopupId);
            Anchor.Serialize(cursor);
            cursor.WriteUint32Le(SelectedItemId);
            cursor.WriteVarU32((uint)Items.Count);
            foreach (var item in Items)
            {
                cursor.WriteRecord(item.Size, item.Serialize);
            }
        }

        private const uint FixedPartSize = 4 + NowBrowserRect.Size + 4;
    }

    /// <summary>
    /// Closes an open popup from the server side.
    ///
    /// NOW-BROWSER: NOW_BROWSER_POPUP_HIDE_MSG
    /// </summary>
    public sealed record NowMsgBrowserPopupHide(uint PopupId)
        : INowSerialize, INowDeserialize<NowMsgBrowserPopupHide>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Popup;
        public static byte TypeMessageKind => (byte)BrowserPopupMessageKind.Hide;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Popup;
        byte INowMessage.MessageKind => (byte)BrowserPopupMessageKind.Hide;

        static NowMsgBrowserPopupHide INowDeserialize<NowMsgBrowserPopupHide>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            return new NowMsgBrowserPopupHide(cursor.ReadUInt32Le());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 4;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(PopupId);
        }
    }

    /// <summary>
    /// The client's one answer to an open popup.
    ///
    /// NOW-BROWSER: NOW_BROWSER_POPUP_RSP_MSG
    /// </summary>
    public sealed record NowMsgBrowserPopupRsp(uint PopupId, IReadOnlyList<uint> Selected, bool Cancelled = false)
        : INowSerialize, INowDeserialize<NowMsgBrowserPopupRsp>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Popup;
        public static byte TypeMessageKind => (byte)BrowserPopupMessageKind.Rsp;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Popup;
        byte INowMessage.MessageKind => (byte)BrowserPopupMessageKind.Rsp;

        static NowMsgBrowserPopupRsp INowDeserialize<NowMsgBrowserPopupRsp>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            var popupId = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            if ((ulong)count * 4 > (ulong)cursor.Remaining().Length)
            {
                throw new Exceptions.NowDecodeException(Exceptions.NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var selected = new List<uint>();
            for (var i = 0; i < count; i++)
            {
                selected.Add(cursor.ReadUInt32Le());
            }

            return new NowMsgBrowserPopupRsp(popupId, selected, (flags & CancelledFlag) != 0);
        }

        ushort INowSerialize.Flags => Cancelled ? CancelledFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(4 + NowVarU32.LengthOf((uint)Selected.Count) + (uint)Selected.Count * 4));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(PopupId);
            cursor.WriteVarU32((uint)Selected.Count);
            foreach (var itemId in Selected)
            {
                cursor.WriteUint32Le(itemId);
            }
        }

        private const ushort CancelledFlag = 0x0001;
    }

    /// <summary>
    /// What happened in an open popup before answering.
    /// </summary>
    public enum NowBrowserPopupEventKind : byte
    {
        Highlighted = 0,
        HighlightCleared = 1,
        DeleteRequested = 2,
    }

    /// <summary>
    /// Reports user interaction with an open popup before answering.
    ///
    /// NOW-BROWSER: NOW_BROWSER_POPUP_EVENT_MSG
    /// </summary>
    public sealed record NowMsgBrowserPopupEvent(uint PopupId, NowBrowserPopupEventKind Event, uint ItemId)
        : INowSerialize, INowDeserialize<NowMsgBrowserPopupEvent>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Popup;
        public static byte TypeMessageKind => (byte)BrowserPopupMessageKind.Event;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Popup;
        byte INowMessage.MessageKind => (byte)BrowserPopupMessageKind.Event;

        static NowMsgBrowserPopupEvent INowDeserialize<NowMsgBrowserPopupEvent>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var popupId = cursor.ReadUInt32Le();
            var ev = (NowBrowserPopupEventKind)cursor.ReadByte();
            var itemId = cursor.ReadUInt32Le();
            return new NowMsgBrowserPopupEvent(popupId, ev, itemId);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(PopupId);
            cursor.WriteByte((byte)Event);
            cursor.WriteUint32Le(ItemId);
        }

        private const uint Size = 9;
    }

    /// <summary>
    /// Shows a tooltip near an anchor rectangle, or hides it when Text is empty.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TOOLTIP_MSG
    /// </summary>
    public sealed record NowMsgBrowserTooltip(uint TabId, NowBrowserRect Anchor, string Text)
        : INowSerialize, INowDeserialize<NowMsgBrowserTooltip>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Popup;
        public static byte TypeMessageKind => (byte)BrowserPopupMessageKind.Tooltip;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Popup;
        byte INowMessage.MessageKind => (byte)BrowserPopupMessageKind.Tooltip;

        static NowMsgBrowserTooltip INowDeserialize<NowMsgBrowserTooltip>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var tabId = cursor.ReadUInt32Le();
            var anchor = NowBrowserRect.Deserialize(cursor);
            var text = cursor.ReadBrowserStr();
            return new NowMsgBrowserTooltip(tabId, anchor, text);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Text)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(TabId);
            Anchor.Serialize(cursor);
            cursor.WriteBrowserStr(Text);
        }

        private const uint FixedPartSize = 4 + NowBrowserRect.Size;
    }
}