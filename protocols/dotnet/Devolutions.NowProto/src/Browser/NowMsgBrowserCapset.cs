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
                var capability = cursor.ReadRecord(record =>
                {
                    record.EnsureEnoughBytes(NowBrowserCapability.Size);
                    var messageClass = record.ReadByte();
                    var classFlags = record.ReadUInt32Le();
                    return new NowBrowserCapability(messageClass, classFlags);
                });
                if (capabilities.Any(existing => existing.MessageClass == capability.MessageClass))
                {
                    throw new NowDecodeException(NowDecodeException.ErrorKind.DuplicateCapability);
                }

                capabilities.Add(capability);
            }

            var languages = cursor.ReadBrowserStr();
            var clientName = cursor.ReadBrowserStr();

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

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize
            + NowVarU32.LengthOf((uint)Capabilities.Count)
            + (uint)Capabilities.Count * NowBrowserWire.RecordSize(NowBrowserCapability.Size)
            + NowVarStr.LengthOf(Languages)
            + NowVarStr.LengthOf(ClientName)
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            // The receiver closes the channel on either, so refuse to send them.
            if (MaxMessageSize < NowBrowser.MinMaxMessageSize)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.MaxMessageSizeTooSmall);
            }

            if (Capabilities.Select(capability => capability.MessageClass).Distinct().Count() != Capabilities.Count)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.DuplicateCapability);
            }

            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteUint16Le(VersionMajor);
            cursor.WriteUint16Le(VersionMinor);
            cursor.WriteUint32Le(HeartbeatInterval ?? 0);
            cursor.WriteUint32Le(MaxMessageSize);
            cursor.WriteUint32Le(MaxImageCacheSize);
            cursor.WriteVarU32((uint)Capabilities.Count);
            foreach (var capability in Capabilities)
            {
                cursor.WriteRecord(NowBrowserCapability.Size, record =>
                {
                    record.EnsureEnoughBytes(NowBrowserCapability.Size);
                    record.WriteByte(capability.MessageClass);
                    record.WriteUint32Le(capability.Flags);
                });
            }

            cursor.WriteBrowserStr(Languages);
            cursor.WriteBrowserStr(ClientName);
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

        public NowMsgBrowserCapset WithTabCaps(NowBrowserTabCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Tab, (uint)caps);
        }

        public NowMsgBrowserCapset WithDownloadCaps(NowBrowserDownloadCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Download, (uint)caps);
        }

        public NowMsgBrowserCapset WithPopupCaps(NowBrowserPopupCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Popup, (uint)caps);
        }

        public NowMsgBrowserCapset WithTransferCaps(NowBrowserTransferCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Transfer, (uint)caps);
        }

        public NowMsgBrowserCapset WithHandoffCaps(NowBrowserHandoffCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Handoff, (uint)caps);
        }

        public NowMsgBrowserCapset WithEnvCaps(NowBrowserEnvCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Env, (uint)caps);
        }

        public NowMsgBrowserCapset WithPickerCaps(NowBrowserPickerCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Picker, (uint)caps);
        }

        public NowMsgBrowserCapset WithNotificationCaps(NowBrowserNotificationCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Notification, (uint)caps);
        }

        public NowMsgBrowserCapset WithMediaCaps(NowBrowserMediaCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Media, (uint)caps);
        }

        public NowMsgBrowserCapset WithTextCaps(NowBrowserTextCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Text, (uint)caps);
        }

        public NowMsgBrowserCapset WithCredCaps(NowBrowserCredCaps caps)
        {
            return WithCapability(NowBrowserMessageClass.Cred, (uint)caps);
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
        /// The tab class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserTabCaps TabCaps => (NowBrowserTabCaps)(FlagsOf(NowBrowserMessageClass.Tab) & KnownTabCaps);

        /// <summary>
        /// The download class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserDownloadCaps DownloadCaps =>
            (NowBrowserDownloadCaps)(FlagsOf(NowBrowserMessageClass.Download) & KnownDownloadCaps);

        /// <summary>
        /// The popup class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserPopupCaps PopupCaps =>
            (NowBrowserPopupCaps)(FlagsOf(NowBrowserMessageClass.Popup) & KnownPopupCaps);

        /// <summary>
        /// The transfer class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserTransferCaps TransferCaps =>
            (NowBrowserTransferCaps)(FlagsOf(NowBrowserMessageClass.Transfer) & KnownTransferCaps);

        /// <summary>
        /// The handoff class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserHandoffCaps HandoffCaps =>
            (NowBrowserHandoffCaps)(FlagsOf(NowBrowserMessageClass.Handoff) & KnownHandoffCaps);

        /// <summary>
        /// The environment class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserEnvCaps EnvCaps =>
            (NowBrowserEnvCaps)(FlagsOf(NowBrowserMessageClass.Env) & KnownEnvCaps);

        /// <summary>
        /// The picker class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserPickerCaps PickerCaps =>
            (NowBrowserPickerCaps)(FlagsOf(NowBrowserMessageClass.Picker) & KnownPickerCaps);

        /// <summary>
        /// The notification class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserNotificationCaps NotificationCaps =>
            (NowBrowserNotificationCaps)(FlagsOf(NowBrowserMessageClass.Notification) & KnownNotificationCaps);

        /// <summary>
        /// The media class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserMediaCaps MediaCaps =>
            (NowBrowserMediaCaps)(FlagsOf(NowBrowserMessageClass.Media) & KnownMediaCaps);

        /// <summary>
        /// The text input class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserTextCaps TextCaps =>
            (NowBrowserTextCaps)(FlagsOf(NowBrowserMessageClass.Text) & KnownTextCaps);

        /// <summary>
        /// The credential class flags, with unknown ones dropped.
        /// </summary>
        public NowBrowserCredCaps CredCaps =>
            (NowBrowserCredCaps)(FlagsOf(NowBrowserMessageClass.Cred) & KnownCredCaps);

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
        /// Checks the server's reply to this capset, sent by this client: the same major version, a
        /// minor version, message size, image cache and heartbeat hint no larger than this capset's,
        /// no flag this capset does not set, no flag whose prerequisites are missing, and no languages.
        /// </summary>
        /// <exception cref="NowProtocolException">
        /// With <see cref="NowProtocolErrorCode.InvalidRequest"/>, the code the client then closes the
        /// channel with.
        /// </exception>
        public void CheckReply(NowMsgBrowserCapset reply)
        {
            var heartbeatValid = (HeartbeatInterval, reply.HeartbeatInterval) switch
            {
                ({ } own, { } replied) => replied <= own,
                ({ }, null) => false,
                (null, _) => true,
            };
            var flagsValid = reply.Capabilities.All(capability => (capability.Flags & ~FlagsOf(capability.MessageClass)) == 0)
                && reply.Capabilities.Select(capability => capability.MessageClass).Distinct().Count() == reply.Capabilities.Count;
            var valid = reply.VersionMajor == VersionMajor
                && reply.VersionMinor <= VersionMinor
                && reply.MaxMessageSize <= MaxMessageSize
                && reply.MaxMessageSize >= NowBrowser.MinMaxMessageSize
                && reply.MaxImageCacheSize <= MaxImageCacheSize
                && heartbeatValid
                && flagsValid
                && reply.MissingPrerequisite() == null
                && reply.Languages.Length == 0;
            if (!valid)
            {
                throw new NowProtocolException(NowProtocolErrorCode.InvalidRequest);
            }
        }

        /// <summary>
        /// Clears the flags whose prerequisites are not set, until none is left.
        /// </summary>
        private NowMsgBrowserCapset WithoutMissingPrerequisites()
        {
            var capset = this;
            while (capset.MissingPrerequisite() is { } missing)
            {
                capset = capset.WithCapability(missing.MessageClass, capset.FlagsOf(missing.MessageClass) & ~missing.Flag);
            }

            return capset;
        }

        /// <summary>
        /// A set flag whose prerequisites are not set.
        /// </summary>
        private CapabilityDependency? MissingPrerequisite()
        {
            return CapabilityDependencies.FirstOrDefault(dependency =>
                (FlagsOf(dependency.MessageClass) & dependency.Flag) != 0
                && !dependency.Requires.Any(allOf => allOf.All(required => (FlagsOf(required.MessageClass) & required.Flag) == required.Flag))
            );
        }

        /// <summary>
        /// A capability flag that only works with others. Requires lists alternatives, any of which is
        /// enough; each lists flags that must all be set.
        /// </summary>
        private sealed record CapabilityDependency(byte MessageClass, uint Flag, (byte MessageClass, uint Flag)[][] Requires);

        private static readonly (byte, uint) TransferRead = (NowBrowserMessageClass.Transfer, 0x0000_0001);
        private static readonly (byte, uint) TransferWrite = (NowBrowserMessageClass.Transfer, 0x0000_0002);
        private static readonly (byte, uint) TransferPush = (NowBrowserMessageClass.Transfer, 0x0000_0004);
        private static readonly (byte, uint) PickerDeliverStream = (NowBrowserMessageClass.Picker, 0x0000_1000);
        private static readonly (byte, uint) PickerDeliverDrive = (NowBrowserMessageClass.Picker, 0x0000_2000);
        private static readonly (byte, uint) HandoffShare = (NowBrowserMessageClass.Handoff, 0x0000_0004);
        private static readonly (byte, uint) NotificationShow = (NowBrowserMessageClass.Notification, 0x0000_0001);

        /// <summary>
        /// NOW-BROWSER: Capability Dependencies
        /// </summary>
        private static readonly CapabilityDependency[] CapabilityDependencies =
        [
            // NOW_BROWSER_CAP_DOWNLOAD_DELIVER needs NOW_BROWSER_CAP_TRANSFER_PUSH.
            new(NowBrowserMessageClass.Download, (uint)NowBrowserDownloadCaps.Deliver, [[TransferPush]]),
            // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM needs NOW_BROWSER_CAP_TRANSFER_READ.
            new(NowBrowserMessageClass.Picker, 0x0000_1000, [[TransferRead]]),
            // NOW_BROWSER_CAP_PICKER_FILE_OPEN and NOW_BROWSER_CAP_PICKER_FOLDER need a delivery:
            // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM or NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE.
            new(NowBrowserMessageClass.Picker, 0x0000_0004, [[PickerDeliverStream], [PickerDeliverDrive]]),
            new(NowBrowserMessageClass.Picker, 0x0000_0008, [[PickerDeliverStream], [PickerDeliverDrive]]),
            // NOW_BROWSER_CAP_PICKER_FILE_SAVE and NOW_BROWSER_CAP_PICKER_WRITE need a writable delivery:
            // NOW_BROWSER_CAP_PICKER_DELIVER_STREAM with NOW_BROWSER_CAP_TRANSFER_WRITE, or
            // NOW_BROWSER_CAP_PICKER_DELIVER_DRIVE.
            new(NowBrowserMessageClass.Picker, 0x0000_0010, [[PickerDeliverStream, TransferWrite], [PickerDeliverDrive]]),
            new(NowBrowserMessageClass.Picker, 0x0000_4000, [[PickerDeliverStream, TransferWrite], [PickerDeliverDrive]]),
            // NOW_BROWSER_CAP_HANDOFF_SHARE_FILES needs NOW_BROWSER_CAP_HANDOFF_SHARE and NOW_BROWSER_CAP_TRANSFER_READ.
            new(NowBrowserMessageClass.Handoff, 0x0000_0008, [[HandoffShare, TransferRead]]),
            // NOW_BROWSER_CAP_NOTIFICATION_ACTIONS and NOW_BROWSER_CAP_NOTIFICATION_REPLY need NOW_BROWSER_CAP_NOTIFICATION_SHOW.
            new(NowBrowserMessageClass.Notification, 0x0000_0002, [[NotificationShow]]),
            new(NowBrowserMessageClass.Notification, 0x0000_0004, [[NotificationShow]]),
        ];

        private const uint KnownPromptCaps = 0x0000_0FFF;
        private const uint KnownTabCaps = 0x0000_00FF;
        private const uint KnownDownloadCaps = 0x0000_0007;
        private const uint KnownPopupCaps = 0x0000_001F;
        private const uint KnownTransferCaps = 0x0000_000F;
        private const uint KnownHandoffCaps = 0x0000_001F;
        private const uint KnownEnvCaps = 0x0000_007F;
        private const uint KnownPickerCaps = 0x0000_707F;
        private const uint KnownNotificationCaps = 0x0000_0007;
        private const uint KnownMediaCaps = 0x0000_0001;
        private const uint KnownTextCaps = 0x0000_0007;
        private const uint KnownCredCaps = 0x0000_003F;
    }

    /// <summary>
    /// Cancels an outstanding request that has no dedicated cancel/hide message of its own
    /// (PromptReq (0x22, 0x01), PopupShow (0x23, 0x01), and PickerReq (0x24, 0x01) use their own
    /// cancel/hide messages; other requests such as SitePermissionsReq (0x22, 0x07) use this message).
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
    /// From the client, asks the server to resend the state the client renders; from the server,
    /// marks where that state starts, so the client clears its image cache there rather than when it
    /// asked.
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