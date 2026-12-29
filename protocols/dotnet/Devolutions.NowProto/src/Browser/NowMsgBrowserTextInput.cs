using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Text input class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserTextCaps : uint
    {
        None = 0,
        Composition = 0x0000_0001,
        Surrounding = 0x0000_0002,
        VirtualKeyboard = 0x0000_0004,
    }

    [Flags]
    public enum NowBrowserTextFlags : ushort
    {
        None = 0,
        Focused = 0x0001,
        Multiline = 0x0002,
        Secret = 0x0004,
        NoSpellcheck = 0x0008,
        NoAutocorrect = 0x0010,
        ShowKeyboard = 0x0020,
        HideKeyboard = 0x0040,
    }

    public enum NowBrowserInputType : byte
    {
        Text = 0,
        Password = 1,
        Email = 2,
        Number = 3,
        Tel = 4,
        Url = 5,
        Search = 6,
        Textarea = 7,
        ContentEditable = 8,
    }

    public enum NowBrowserInputMode : byte
    {
        Default = 0,
        None = 1,
        Text = 2,
        Decimal = 3,
        Numeric = 4,
        Tel = 5,
        Search = 6,
        Email = 7,
        Url = 8,
    }

    public enum NowBrowserEnterKeyHint : byte
    {
        Default = 0,
        Enter = 1,
        Done = 2,
        Go = 3,
        Next = 4,
        Previous = 5,
        Search = 6,
        Send = 7,
    }

    public enum NowBrowserAutocapitalize : byte
    {
        Default = 0,
        None = 1,
        Sentences = 2,
        Words = 3,
        Characters = 4,
    }

    /// <summary>
    /// Reports the focused editable element, or that none has focus.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TEXT_STATE_MSG
    /// </summary>
    public sealed record NowMsgBrowserTextState(
        NowBrowserContext Context,
        NowBrowserTextFlags Flags = NowBrowserTextFlags.None,
        uint FocusId = 0,
        NowBrowserInputType InputType = NowBrowserInputType.Text,
        NowBrowserInputMode InputMode = NowBrowserInputMode.Default,
        NowBrowserEnterKeyHint EnterKeyHint = NowBrowserEnterKeyHint.Default,
        NowBrowserAutocapitalize Autocapitalize = NowBrowserAutocapitalize.Default,
        NowBrowserRect CaretRect = default,
        NowBrowserRect FieldRect = default,
        uint SelectionStart = 0,
        uint SelectionEnd = 0,
        string SurroundingText = ""
    ) : INowSerialize, INowDeserialize<NowMsgBrowserTextState>
    {
        private const uint FixedPartSize = NowBrowserContext.Size + 8 + NowBrowserRect.Size * 2 + 8;

        public static byte TypeMessageClass => NowBrowserMessageClass.Text;
        public static byte TypeMessageKind => (byte)BrowserTextMessageKind.State;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Text;
        byte INowMessage.MessageKind => (byte)BrowserTextMessageKind.State;

        static NowMsgBrowserTextState INowDeserialize<NowMsgBrowserTextState>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var context = NowBrowserContext.Deserialize(cursor);
            var focusId = cursor.ReadUInt32Le();
            var inputType = (NowBrowserInputType)cursor.ReadByte();
            var inputMode = (NowBrowserInputMode)cursor.ReadByte();
            var enterKeyHint = (NowBrowserEnterKeyHint)cursor.ReadByte();
            var autocapitalize = (NowBrowserAutocapitalize)cursor.ReadByte();
            var caretRect = NowBrowserRect.Deserialize(cursor);
            var fieldRect = NowBrowserRect.Deserialize(cursor);
            var selectionStart = cursor.ReadUInt32Le();
            var selectionEnd = cursor.ReadUInt32Le();
            var surroundingText = cursor.ReadBrowserStr();
            return new NowMsgBrowserTextState(
                context,
                (NowBrowserTextFlags)flags,
                focusId,
                inputType,
                inputMode,
                enterKeyHint,
                autocapitalize,
                caretRect,
                fieldRect,
                selectionStart,
                selectionEnd,
                surroundingText
            );
        }

        ushort INowSerialize.Flags => (ushort)Flags;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(SurroundingText)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            Context.Serialize(cursor);
            cursor.WriteUint32Le(FocusId);
            cursor.WriteByte((byte)InputType);
            cursor.WriteByte((byte)InputMode);
            cursor.WriteByte((byte)EnterKeyHint);
            cursor.WriteByte((byte)Autocapitalize);
            CaretRect.Serialize(cursor);
            FieldRect.Serialize(cursor);
            cursor.WriteUint32Le(SelectionStart);
            cursor.WriteUint32Le(SelectionEnd);
            cursor.WriteBrowserStr(SurroundingText);
        }
    }

    public enum NowBrowserUnderlineStyle : byte
    {
        Thin = 0,
        Thick = 1,
        Selected = 2,
    }

    public readonly record struct NowBrowserCompositionSpan(uint Start, uint End, NowBrowserUnderlineStyle Style)
    {
        internal const uint Size = 9;

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteUint32Le(Start);
            cursor.WriteUint32Le(End);
            cursor.WriteByte((byte)Style);
        }

        internal static NowBrowserCompositionSpan Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var start = cursor.ReadUInt32Le();
            var end = cursor.ReadUInt32Le();
            var style = (NowBrowserUnderlineStyle)cursor.ReadByte();
            return new NowBrowserCompositionSpan(start, end, style);
        }
    }

    /// <summary>
    /// Updates or cancels an active IME composition on the server.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TEXT_COMPOSITION_MSG
    /// </summary>
    public sealed record NowMsgBrowserTextComposition(
        NowBrowserContext Context,
        uint FocusId,
        uint Cursor,
        string Text,
        IReadOnlyList<NowBrowserCompositionSpan> Spans,
        bool Cancel = false
    ) : INowSerialize, INowDeserialize<NowMsgBrowserTextComposition>
    {
        private const ushort CancelFlag = 0x0001;
        private const uint FixedPartSize = NowBrowserContext.Size + 8;

        public static byte TypeMessageClass => NowBrowserMessageClass.Text;
        public static byte TypeMessageKind => (byte)BrowserTextMessageKind.Composition;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Text;
        byte INowMessage.MessageKind => (byte)BrowserTextMessageKind.Composition;

        static NowMsgBrowserTextComposition INowDeserialize<NowMsgBrowserTextComposition>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var context = NowBrowserContext.Deserialize(cursor);
            var focusId = cursor.ReadUInt32Le();
            var caret = cursor.ReadUInt32Le();
            var text = cursor.ReadBrowserStr();
            var count = cursor.ReadCount();
            var spans = new List<NowBrowserCompositionSpan>();
            for (var i = 0; i < count; i++)
            {
                spans.Add(cursor.ReadRecord(NowBrowserCompositionSpan.Deserialize));
            }

            return new NowMsgBrowserTextComposition(context, focusId, caret, text, spans, (flags & CancelFlag) != 0);
        }

        ushort INowSerialize.Flags => Cancel ? CancelFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(Text)
            + NowVarU32.LengthOf((uint)Spans.Count)
            + (uint)Spans.Count * NowBrowserWire.RecordSize(NowBrowserCompositionSpan.Size)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            Context.Serialize(cursor);
            cursor.WriteUint32Le(FocusId);
            cursor.WriteUint32Le(Cursor);
            cursor.WriteBrowserStr(Text);
            cursor.WriteVarU32((uint)Spans.Count);
            foreach (var span in Spans)
            {
                cursor.WriteRecord(NowBrowserCompositionSpan.Size, span.Serialize);
            }
        }
    }

    /// <summary>
    /// Commits composed IME or virtual-keyboard text at the caret.
    ///
    /// NOW-BROWSER: NOW_BROWSER_TEXT_COMMIT_MSG
    /// </summary>
    public sealed record NowMsgBrowserTextCommit(NowBrowserContext Context, uint FocusId, string Text)
        : INowSerialize, INowDeserialize<NowMsgBrowserTextCommit>
    {
        private const uint FixedPartSize = NowBrowserContext.Size + 4;

        public static byte TypeMessageClass => NowBrowserMessageClass.Text;
        public static byte TypeMessageKind => (byte)BrowserTextMessageKind.Commit;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Text;
        byte INowMessage.MessageKind => (byte)BrowserTextMessageKind.Commit;

        static NowMsgBrowserTextCommit INowDeserialize<NowMsgBrowserTextCommit>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var context = NowBrowserContext.Deserialize(cursor);
            var focusId = cursor.ReadUInt32Le();
            var text = cursor.ReadBrowserStr();
            return new NowMsgBrowserTextCommit(context, focusId, text);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Text)));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            Context.Serialize(cursor);
            cursor.WriteUint32Le(FocusId);
            cursor.WriteBrowserStr(Text);
        }
    }
}
