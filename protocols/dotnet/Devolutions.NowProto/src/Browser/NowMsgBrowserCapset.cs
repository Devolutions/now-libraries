using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Capabilities of a side. The client sends its capabilities first; the server replies with
    /// what both sides support (see <see cref="Negotiate"/>).
    ///
    /// NOW-BROWSER: NOW_BROWSER_CAPSET_MSG
    /// </summary>
    public sealed record NowMsgBrowserCapset : INowSerialize, INowDeserialize<NowMsgBrowserCapset>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Channel;
        public static byte TypeMessageKind => (byte)BrowserChannelMessageKind.Capset;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Channel;
        byte INowMessage.MessageKind => (byte)BrowserChannelMessageKind.Capset;

        // -- INowDeserialize --

        static NowMsgBrowserCapset INowDeserialize<NowMsgBrowserCapset>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var versionMajor = cursor.ReadUInt16Le();
            var versionMinor = cursor.ReadUInt16Le();
            var heartbeat = cursor.ReadUInt32Le();
            var maxMessageSize = cursor.ReadUInt32Le();
            if (maxMessageSize < NowBrowser.MinMaxMessageSize)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.MaxMessageSizeTooSmall);
            }

            var maxImageCacheSize = cursor.ReadUInt32Le();
            var count = cursor.ReadCount();
            var capabilities = new List<NowBrowserCapability>();
            for (var i = 0; i < count; i++)
            {
                cursor.EnsureEnoughBytes(NowBrowserCapability.Size);
                var messageClass = cursor.ReadByte();
                var classFlags = cursor.ReadUInt32Le();
                if (capabilities.Any(capability => capability.MessageClass == messageClass))
                {
                    throw new NowDecodeException(NowDecodeException.ErrorKind.DuplicateCapability);
                }

                capabilities.Add(new NowBrowserCapability(messageClass, classFlags));
            }

            var languages = cursor.ReadVarStr();
            var clientName = cursor.ReadVarStr();

            return new NowMsgBrowserCapset(clientName)
            {
                VersionMajor = versionMajor,
                VersionMinor = versionMinor,
                HeartbeatInterval = (flags & SetHeartbeat) != 0 ? heartbeat : null,
                MaxMessageSize = maxMessageSize,
                MaxImageCacheSize = maxImageCacheSize,
                Capabilities = capabilities,
                Languages = languages,
            };
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => HeartbeatInterval != null ? SetHeartbeat : (ushort)0;

        uint INowSerialize.BodySize =>
            FixedPartSize
            + NowVarU32.LengthOf((uint)Capabilities.Count)
            + (uint)Capabilities.Count * NowBrowserCapability.Size
            + NowVarStr.LengthOf(Languages)
            + NowVarStr.LengthOf(ClientName);

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint16Le(VersionMajor);
            cursor.WriteUint16Le(VersionMinor);
            cursor.WriteUint32Le(HeartbeatInterval ?? 0);
            cursor.WriteUint32Le(MaxMessageSize);
            cursor.WriteUint32Le(MaxImageCacheSize);
            cursor.WriteVarU32((uint)Capabilities.Count);
            foreach (var capability in Capabilities)
            {
                cursor.EnsureEnoughBytes(NowBrowserCapability.Size);
                cursor.WriteByte(capability.MessageClass);
                cursor.WriteUint32Le(capability.Flags);
            }

            cursor.WriteVarStr(Languages);
            cursor.WriteVarStr(ClientName);
        }

        // -- impl --

        private const uint FixedPartSize = 16;

        /// <summary>
        /// NOW-BROWSER: NOW_BROWSER_CAPSET_SET_HEARTBEAT
        /// </summary>
        private const ushort SetHeartbeat = 0x0001;

        /// <summary>
        /// A capset of this library's protocol version with no capabilities.
        /// </summary>
        /// <param name="clientName">The sending implementation and version, for diagnostics.</param>
        public NowMsgBrowserCapset(string clientName)
        {
            ClientName = clientName;
        }

        public ushort VersionMajor { get; init; } = NowBrowser.VersionMajor;
        public ushort VersionMinor { get; init; } = NowBrowser.VersionMinor;

        /// <summary>
        /// The heartbeat interval hint in seconds, as NOW-PROTO's capset carries it, or null.
        /// </summary>
        public uint? HeartbeatInterval { get; init; }

        public uint MaxMessageSize { get; init; } = NowBrowser.DefaultMaxMessageSize;
        public uint MaxImageCacheSize { get; init; }

        /// <summary>
        /// At most one entry per message class.
        /// </summary>
        public IReadOnlyList<NowBrowserCapability> Capabilities { get; init; } = [];

        /// <summary>
        /// The client user's interface languages as comma-separated BCP 47 tags; empty from the server.
        /// </summary>
        public string Languages { get; init; } = "";

        public string ClientName { get; init; }

        /// <summary>
        /// A copy with the flags of the class replaced; empty flags remove the class.
        /// </summary>
        public NowMsgBrowserCapset WithCapability(byte messageClass, uint flags)
        {
            var capabilities = Capabilities.Where(capability => capability.MessageClass != messageClass).ToList();
            if (flags != 0)
            {
                capabilities.Add(new NowBrowserCapability(messageClass, flags));
            }

            return this with { Capabilities = capabilities };
        }

        public NowMsgBrowserCapset WithPromptCaps(NowBrowserPromptCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Prompt, (uint)caps);
        }

        /// <summary>
        /// The flags announced for the class, 0 if none.
        /// </summary>
        public uint FlagsOf(byte messageClass)
        {
            foreach (var capability in Capabilities)
            {
                if (capability.MessageClass == messageClass)
                {
                    return capability.Flags;
                }
            }

            return 0;
        }

        /// <summary>
        /// The prompt class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserPromptCaps PromptCaps => (NowBrowserPromptCaps)(FlagsOf(NowBrowserMessageClass.Prompt) & KnownPromptCaps);

        /// <summary>
        /// The server's reply to this capset from a client: the client's major version and the
        /// smaller minor version, the smaller heartbeat hint, message size and image cache, the
        /// capabilities both sides support whose prerequisites are also negotiated, and no languages.
        /// </summary>
        /// <exception cref="NowProtocolException">
        /// With <see cref="NowProtocolErrorCode.ProtocolVersion"/> when the major versions differ; the
        /// server then closes the channel with that error instead of replying.
        /// </exception>
        public NowMsgBrowserCapset Negotiate(NowMsgBrowserCapset server)
        {
            if (VersionMajor != server.VersionMajor)
            {
                throw new NowProtocolException(NowProtocolErrorCode.ProtocolVersion);
            }

            var heartbeat = (HeartbeatInterval, server.HeartbeatInterval) switch
            {
                ({ } client, { } fromServer) => Math.Min(client, fromServer),
                (var client, var fromServer) => client ?? fromServer,
            };
            var reply = new NowMsgBrowserCapset(server.ClientName)
            {
                VersionMajor = VersionMajor,
                VersionMinor = Math.Min(VersionMinor, server.VersionMinor),
                HeartbeatInterval = heartbeat,
                MaxMessageSize = Math.Min(MaxMessageSize, server.MaxMessageSize),
                MaxImageCacheSize = Math.Min(MaxImageCacheSize, server.MaxImageCacheSize),
            };
            foreach (var capability in Capabilities)
            {
                reply = reply.WithCapability(capability.MessageClass, capability.Flags & server.FlagsOf(capability.MessageClass));
            }

            return reply.WithoutMissingPrerequisites();
        }

        /// <summary>
        /// Clears the flags whose prerequisites are not set, until none is left.
        /// </summary>
        private NowMsgBrowserCapset WithoutMissingPrerequisites()
        {
            var capset = this;
            while (true)
            {
                var missing = CapabilityDependencies.FirstOrDefault(dependency =>
                    (capset.FlagsOf(dependency.MessageClass) & dependency.Flag) != 0
                    && dependency.Requires.Any(required => (capset.FlagsOf(required.MessageClass) & required.Flag) != required.Flag)
                );
                if (missing == null)
                {
                    return capset;
                }

                capset = capset.WithCapability(missing.MessageClass, capset.FlagsOf(missing.MessageClass) & ~missing.Flag);
            }
        }

        private sealed record CapabilityDependency(byte MessageClass, uint Flag, (byte MessageClass, uint Flag)[] Requires);

        /// <summary>
        /// NOW-BROWSER: Capability Dependencies
        /// </summary>
        private static readonly CapabilityDependency[] CapabilityDependencies =
        [
            // NOW_BROWSER_CAP_DOWNLOAD_DELIVER needs NOW_BROWSER_CAP_TRANSFER_PUSH.
            new(NowBrowserMessageClass.Download, 0x0000_0002, [(NowBrowserMessageClass.Transfer, 0x0000_0004)]),
            // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM needs NOW_BROWSER_CAP_TRANSFER_READ.
            new(NowBrowserMessageClass.Picker, 0x0000_1000, [(NowBrowserMessageClass.Transfer, 0x0000_0001)]),
            // NOW_BROWSER_CAP_HANDOFF_SHARE_FILES needs NOW_BROWSER_CAP_HANDOFF_SHARE and NOW_BROWSER_CAP_TRANSFER_READ.
            new(
                NowBrowserMessageClass.Handoff,
                0x0000_0008,
                [(NowBrowserMessageClass.Handoff, 0x0000_0004), (NowBrowserMessageClass.Transfer, 0x0000_0001)]
            ),
            // NOW_BROWSER_CAP_NOTIFICATION_ACTIONS and NOW_BROWSER_CAP_NOTIFICATION_REPLY need NOW_BROWSER_CAP_NOTIFICATION_SHOW.
            new(NowBrowserMessageClass.Notification, 0x0000_0002, [(NowBrowserMessageClass.Notification, 0x0000_0001)]),
            new(NowBrowserMessageClass.Notification, 0x0000_0004, [(NowBrowserMessageClass.Notification, 0x0000_0001)]),
        ];

        private const uint KnownPromptCaps = 0x0000_0FFF;
    }

    /// <summary>
    /// Cancels an outstanding request of a class that has no cancel message of its own; prompts and
    /// pickers use theirs.
    ///
    /// NOW-BROWSER: NOW_BROWSER_CANCEL_MSG
    /// </summary>
    public sealed record NowMsgBrowserCancel(byte RequestClass, byte RequestKind, uint RequestId, NowBrowserCancelReason Reason)
        : INowSerialize, INowDeserialize<NowMsgBrowserCancel>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Channel;
        public static byte TypeMessageKind => (byte)BrowserChannelMessageKind.Cancel;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Channel;
        byte INowMessage.MessageKind => (byte)BrowserChannelMessageKind.Cancel;

        // -- INowDeserialize --

        static NowMsgBrowserCancel INowDeserialize<NowMsgBrowserCancel>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var requestClass = cursor.ReadByte();
            var requestKind = cursor.ReadByte();
            var requestId = cursor.ReadUInt32Le();
            var reason = (NowBrowserCancelReason)cursor.ReadByte();
            return new NowMsgBrowserCancel(requestClass, requestKind, requestId, reason);
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => Size;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            cursor.WriteByte(RequestClass);
            cursor.WriteByte(RequestKind);
            cursor.WriteUint32Le(RequestId);
            cursor.WriteByte((byte)Reason);
        }

        private const uint Size = 7;
    }

    /// <summary>
    /// Asks the server to resend the state the client renders.
    ///
    /// NOW-BROWSER: NOW_BROWSER_RESYNC_MSG
    /// </summary>
    public sealed class NowMsgBrowserResync : INowSerialize, INowDeserialize<NowMsgBrowserResync>
    {
        // -- INowMessage --

        public static byte TypeMessageClass => NowBrowserMessageClass.Channel;
        public static byte TypeMessageKind => (byte)BrowserChannelMessageKind.Resync;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Channel;
        byte INowMessage.MessageKind => (byte)BrowserChannelMessageKind.Resync;

        // -- INowDeserialize --

        static NowMsgBrowserResync INowDeserialize<NowMsgBrowserResync>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            return new NowMsgBrowserResync();
        }

        // -- INowSerialize --

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 0;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
        }
    }
}