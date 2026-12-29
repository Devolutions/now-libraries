using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Media class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserMediaCaps : uint
    {
        None = 0,
        Session = 0x0000_0001,
    }

    public enum NowBrowserPlaybackState : byte
    {
        None = 0,
        Paused = 1,
        Playing = 2,
    }

    public enum NowBrowserMediaAction : byte
    {
        Play = 0,
        Pause = 1,
        Stop = 2,
        PreviousTrack = 3,
        NextTrack = 4,
        SeekBackward = 5,
        SeekForward = 6,
        SeekTo = 7,
        SkipAd = 8,
        ToggleMicrophone = 9,
        ToggleCamera = 10,
        HangUp = 11,
    }

    [Flags]
    public enum NowBrowserMediaActionMask : uint
    {
        None = 0,
        Play = 1u << 0,
        Pause = 1u << 1,
        Stop = 1u << 2,
        PreviousTrack = 1u << 3,
        NextTrack = 1u << 4,
        SeekBackward = 1u << 5,
        SeekForward = 1u << 6,
        SeekTo = 1u << 7,
        SkipAd = 1u << 8,
        ToggleMicrophone = 1u << 9,
        ToggleCamera = 1u << 10,
        HangUp = 1u << 11,
    }

    /// <summary>
    /// Reports a tab's active media session metadata and playback state.
    ///
    /// NOW-BROWSER: NOW_BROWSER_MEDIA_SESSION_MSG
    /// </summary>
    public sealed record NowMsgBrowserMediaSession(
        uint TabId,
        NowBrowserPlaybackState Playback,
        NowBrowserMediaActionMask Actions = NowBrowserMediaActionMask.None,
        ulong DurationMs = 0,
        ulong PositionMs = 0,
        double Rate = 1.0,
        uint Artwork = 0,
        string Title = "",
        string Artist = "",
        string Album = ""
    ) : INowSerialize, INowDeserialize<NowMsgBrowserMediaSession>
    {
        private const uint FixedPartSize = 37;

        public static byte TypeMessageClass => NowBrowserMessageClass.Media;
        public static byte TypeMessageKind => (byte)BrowserMediaMessageKind.Session;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Media;
        byte INowMessage.MessageKind => (byte)BrowserMediaMessageKind.Session;

        static NowMsgBrowserMediaSession INowDeserialize<NowMsgBrowserMediaSession>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var tabId = cursor.ReadUInt32Le();
            var playback = (NowBrowserPlaybackState)cursor.ReadByte();
            var actions = (NowBrowserMediaActionMask)cursor.ReadUInt32Le();
            var durationMs = cursor.ReadUInt64Le();
            var positionMs = cursor.ReadUInt64Le();
            var rate = BitConverter.UInt64BitsToDouble(cursor.ReadUInt64Le());
            if (!double.IsFinite(rate))
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NonFiniteFloat);
            }

            var artwork = cursor.ReadUInt32Le();
            var title = cursor.ReadBrowserStr();
            var artist = cursor.ReadBrowserStr();
            var album = cursor.ReadBrowserStr();
            return new NowMsgBrowserMediaSession(
                tabId,
                playback,
                actions,
                durationMs,
                positionMs,
                rate,
                artwork,
                title,
                artist,
                album
            );
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarStr.LengthOf(Title)
            + NowVarStr.LengthOf(Artist)
            + NowVarStr.LengthOf(Album)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (!double.IsFinite(Rate))
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.NonFiniteFloat);
            }

            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint32Le(TabId);
            cursor.WriteByte((byte)Playback);
            cursor.WriteUint32Le((uint)Actions);
            cursor.WriteUint64Le(DurationMs);
            cursor.WriteUint64Le(PositionMs);
            cursor.WriteUint64Le(BitConverter.DoubleToUInt64Bits(Rate));
            cursor.WriteUint32Le(Artwork);
            cursor.WriteBrowserStr(Title);
            cursor.WriteBrowserStr(Artist);
            cursor.WriteBrowserStr(Album);
        }
    }

    /// <summary>
    /// Clears a tab's media session metadata on the client.
    ///
    /// NOW-BROWSER: NOW_BROWSER_MEDIA_CLEARED_MSG
    /// </summary>
    public sealed record NowMsgBrowserMediaCleared(uint TabId)
        : INowSerialize, INowDeserialize<NowMsgBrowserMediaCleared>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Media;
        public static byte TypeMessageKind => (byte)BrowserMediaMessageKind.Cleared;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Media;
        byte INowMessage.MessageKind => (byte)BrowserMediaMessageKind.Cleared;

        static NowMsgBrowserMediaCleared INowDeserialize<NowMsgBrowserMediaCleared>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            return new NowMsgBrowserMediaCleared(cursor.ReadUInt32Le());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 4;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(4);
            cursor.WriteUint32Le(TabId);
        }
    }

    /// <summary>
    /// Invokes a media control action on a tab from the client.
    ///
    /// NOW-BROWSER: NOW_BROWSER_MEDIA_ACTION_MSG
    /// </summary>
    public sealed record NowMsgBrowserMediaAction(uint TabId, NowBrowserMediaAction Action, ulong SeekMs = 0)
        : INowSerialize, INowDeserialize<NowMsgBrowserMediaAction>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Media;
        public static byte TypeMessageKind => (byte)BrowserMediaMessageKind.Action;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Media;
        byte INowMessage.MessageKind => (byte)BrowserMediaMessageKind.Action;

        static NowMsgBrowserMediaAction INowDeserialize<NowMsgBrowserMediaAction>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(13);
            var tabId = cursor.ReadUInt32Le();
            var action = (NowBrowserMediaAction)cursor.ReadByte();
            var seekMs = cursor.ReadUInt64Le();
            return new NowMsgBrowserMediaAction(tabId, action, seekMs);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 13;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(13);
            cursor.WriteUint32Le(TabId);
            cursor.WriteByte((byte)Action);
            cursor.WriteUint64Le(SeekMs);
        }
    }
}
