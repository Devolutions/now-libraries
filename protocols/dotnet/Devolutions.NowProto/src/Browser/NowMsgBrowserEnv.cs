using Devolutions.NowProto.Exceptions;
using Devolutions.NowProto.Types;

namespace Devolutions.NowProto.Browser
{
    /// <summary>
    /// Environment class capabilities.
    /// </summary>
    [Flags]
    public enum NowBrowserEnvCaps : uint
    {
        None = 0,
        Appearance = 0x0000_0001,
        Languages = 0x0000_0002,
        Power = 0x0000_0004,
        Network = 0x0000_0008,
        Idle = 0x0000_0010,
        Screens = 0x0000_0020,
        Sensors = 0x0000_0040,
    }

    /// <summary>
    /// Identifier of an environment property in <see cref="NowMsgBrowserEnvUpdate"/>.
    /// </summary>
    public enum NowBrowserEnvPropertyId : ushort
    {
        ColorScheme = 0x0001,
        Contrast = 0x0002,
        ReducedMotion = 0x0003,
        ReducedTransparency = 0x0004,
        AccentColor = 0x0005,
        TextScale = 0x0006,
        ContentLanguages = 0x0007,
        Battery = 0x0008,
        Network = 0x0009,
        Idle = 0x000A,
        Screens = 0x000B,
    }

    /// <summary>
    /// Preferred color scheme (0x0001).
    /// </summary>
    public enum NowBrowserColorScheme : byte
    {
        Light = 0,
        Dark = 1,
    }

    /// <summary>
    /// Preferred contrast (0x0002).
    /// </summary>
    public enum NowBrowserContrast : byte
    {
        NoPreference = 0,
        More = 1,
        Less = 2,
        ForcedColors = 3,
    }

    /// <summary>
    /// One environment property: identifier plus length-prefixed value.
    ///
    /// NOW-BROWSER: NOW_BROWSER_ENV_PROPERTY
    /// </summary>
    public sealed record NowBrowserEnvProperty(NowBrowserEnvPropertyId Id, byte[] Value)
    {
        public static NowBrowserEnvProperty FromColorScheme(NowBrowserColorScheme scheme) =>
            new(NowBrowserEnvPropertyId.ColorScheme, [(byte)scheme]);

        public static NowBrowserEnvProperty FromContrast(NowBrowserContrast contrast) =>
            new(NowBrowserEnvPropertyId.Contrast, [(byte)contrast]);

        public static NowBrowserEnvProperty FromReducedMotion(bool reduce) =>
            new(NowBrowserEnvPropertyId.ReducedMotion, [reduce ? (byte)1 : (byte)0]);

        public static NowBrowserEnvProperty FromReducedTransparency(bool reduce) =>
            new(NowBrowserEnvPropertyId.ReducedTransparency, [reduce ? (byte)1 : (byte)0]);

        public static NowBrowserEnvProperty FromAccentColor(uint rgba)
        {
            var buf = new byte[4];
            new NowWriteCursor(buf).WriteUint32Le(rgba);
            return new NowBrowserEnvProperty(NowBrowserEnvPropertyId.AccentColor, buf);
        }

        public static NowBrowserEnvProperty FromTextScale(uint percent)
        {
            var buf = new byte[4];
            new NowWriteCursor(buf).WriteUint32Le(percent);
            return new NowBrowserEnvProperty(NowBrowserEnvPropertyId.TextScale, buf);
        }

        public static NowBrowserEnvProperty FromContentLanguages(string languages)
        {
            var buf = new byte[NowVarStr.LengthOf(languages)];
            new NowWriteCursor(buf).WriteBrowserStr(languages);
            return new NowBrowserEnvProperty(NowBrowserEnvPropertyId.ContentLanguages, buf);
        }

        public static NowBrowserEnvProperty FromBattery(NowBrowserBatteryInfo info)
        {
            var buf = new byte[NowBrowserBatteryInfo.Size];
            var cursor = new NowWriteCursor(buf);
            cursor.WriteByte(info.Charging ? (byte)1 : (byte)0);
            cursor.WriteByte(info.LevelPercent);
            cursor.WriteUint32Le(info.ChargingTimeSecs);
            cursor.WriteUint32Le(info.DischargingTimeSecs);
            return new NowBrowserEnvProperty(NowBrowserEnvPropertyId.Battery, buf);
        }

        public static NowBrowserEnvProperty FromNetwork(NowBrowserNetworkInfo info)
        {
            var buf = new byte[NowBrowserNetworkInfo.Size];
            var cursor = new NowWriteCursor(buf);
            cursor.WriteByte(info.Online ? (byte)1 : (byte)0);
            cursor.WriteByte((byte)info.ConnectionType);
            cursor.WriteByte((byte)info.EffectiveType);
            cursor.WriteByte(info.SaveData ? (byte)1 : (byte)0);
            cursor.WriteUint32Le(info.DownlinkKbps);
            cursor.WriteUint32Le(info.RttMs);
            return new NowBrowserEnvProperty(NowBrowserEnvPropertyId.Network, buf);
        }

        public static NowBrowserEnvProperty FromIdle(NowBrowserIdleInfo info) =>
            new(
                NowBrowserEnvPropertyId.Idle,
                [info.UserIdle ? (byte)1 : (byte)0, info.ScreenLocked ? (byte)1 : (byte)0]
            );

        public static NowBrowserEnvProperty FromScreens(IReadOnlyList<NowBrowserScreenInfo> screens)
        {
            var size = NowBrowserWire.CheckedSize(() => checked(
                NowVarU32.LengthOf((uint)screens.Count)
                + screens.Aggregate(0u, (acc, s) => checked(acc + NowBrowserWire.RecordSize(s.Size)))
            ));
            var buf = new byte[size];
            var cursor = new NowWriteCursor(buf);
            cursor.WriteVarU32((uint)screens.Count);
            foreach (var screen in screens)
            {
                cursor.WriteRecord(screen.Size, screen.Serialize);
            }

            return new NowBrowserEnvProperty(NowBrowserEnvPropertyId.Screens, buf);
        }

        public NowBrowserColorScheme? AsColorScheme() =>
            Id == NowBrowserEnvPropertyId.ColorScheme && Value.Length >= 1
                ? (NowBrowserColorScheme)Value[0]
                : null;

        public NowBrowserContrast? AsContrast() =>
            Id == NowBrowserEnvPropertyId.Contrast && Value.Length >= 1
                ? (NowBrowserContrast)Value[0]
                : null;

        public bool? AsReducedMotion() =>
            Id == NowBrowserEnvPropertyId.ReducedMotion && Value.Length >= 1
                ? Value[0] != 0
                : null;

        public bool? AsReducedTransparency() =>
            Id == NowBrowserEnvPropertyId.ReducedTransparency && Value.Length >= 1
                ? Value[0] != 0
                : null;

        public uint? AsAccentColor() =>
            Id == NowBrowserEnvPropertyId.AccentColor && Value.Length >= 4
                ? new NowReadCursor(Value).ReadUInt32Le()
                : null;

        public uint? AsTextScale() =>
            Id == NowBrowserEnvPropertyId.TextScale && Value.Length >= 4
                ? new NowReadCursor(Value).ReadUInt32Le()
                : null;

        public string? AsContentLanguages() =>
            Id == NowBrowserEnvPropertyId.ContentLanguages
                ? new NowReadCursor(Value).ReadBrowserStr()
                : null;

        public NowBrowserBatteryInfo? AsBattery() =>
            Id == NowBrowserEnvPropertyId.Battery ? NowBrowserBatteryInfo.Deserialize(new NowReadCursor(Value)) : null;

        public NowBrowserNetworkInfo? AsNetwork() =>
            Id == NowBrowserEnvPropertyId.Network ? NowBrowserNetworkInfo.Deserialize(new NowReadCursor(Value)) : null;

        public NowBrowserIdleInfo? AsIdle() =>
            Id == NowBrowserEnvPropertyId.Idle ? NowBrowserIdleInfo.Deserialize(new NowReadCursor(Value)) : null;

        public IReadOnlyList<NowBrowserScreenInfo>? AsScreens()
        {
            if (Id != NowBrowserEnvPropertyId.Screens)
            {
                return null;
            }

            var cursor = new NowReadCursor(Value);
            var count = cursor.ReadCount();
            var screens = new List<NowBrowserScreenInfo>();
            for (var i = 0; i < count; i++)
            {
                screens.Add(cursor.ReadRecord(NowBrowserScreenInfo.Deserialize));
            }

            return screens;
        }

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(2 + NowBrowserWire.PayloadSize((uint)Value.Length)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(2);
            cursor.WriteUint16Le((ushort)Id);
            cursor.WriteVarBuf(Value);
        }

        internal static NowBrowserEnvProperty Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(2);
            var id = (NowBrowserEnvPropertyId)cursor.ReadUInt16Le();
            var value = cursor.ReadVarBuf().ToArray();
            return new NowBrowserEnvProperty(id, value);
        }
    }

    public readonly record struct NowBrowserBatteryInfo(
        bool Charging,
        byte LevelPercent,
        uint ChargingTimeSecs,
        uint DischargingTimeSecs
    )
    {
        public const uint UnknownTime = uint.MaxValue;
        internal const uint Size = 10;

        internal static NowBrowserBatteryInfo Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var charging = cursor.ReadByte() != 0;
            var level = cursor.ReadByte();
            var chargingTime = cursor.ReadUInt32Le();
            var dischargingTime = cursor.ReadUInt32Le();
            return new NowBrowserBatteryInfo(charging, level, chargingTime, dischargingTime);
        }
    }

    public enum NowBrowserNetworkType : byte
    {
        Unknown = 0,
        Ethernet = 1,
        Wifi = 2,
        Cellular = 3,
        None = 4,
    }

    public enum NowBrowserEffectiveConnectionType : byte
    {
        Slow2G = 0,
        TwoG = 1,
        ThreeG = 2,
        FourG = 3,
    }

    public readonly record struct NowBrowserNetworkInfo(
        bool Online,
        NowBrowserNetworkType ConnectionType,
        NowBrowserEffectiveConnectionType EffectiveType,
        bool SaveData,
        uint DownlinkKbps,
        uint RttMs
    )
    {
        internal const uint Size = 12;

        internal static NowBrowserNetworkInfo Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var online = cursor.ReadByte() != 0;
            var connType = (NowBrowserNetworkType)cursor.ReadByte();
            var effType = (NowBrowserEffectiveConnectionType)cursor.ReadByte();
            var saveData = cursor.ReadByte() != 0;
            var downlink = cursor.ReadUInt32Le();
            var rtt = cursor.ReadUInt32Le();
            return new NowBrowserNetworkInfo(online, connType, effType, saveData, downlink, rtt);
        }
    }

    public readonly record struct NowBrowserIdleInfo(bool UserIdle, bool ScreenLocked)
    {
        internal const uint Size = 2;

        internal static NowBrowserIdleInfo Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(Size);
            var idle = cursor.ReadByte() != 0;
            var locked = cursor.ReadByte() != 0;
            return new NowBrowserIdleInfo(idle, locked);
        }
    }

    [Flags]
    public enum NowBrowserScreenFlags : byte
    {
        None = 0,
        Primary = 0x01,
        Internal = 0x02,
        HoldsWindow = 0x04,
    }

    public sealed record NowBrowserScreenInfo(
        NowBrowserRect Bounds,
        NowBrowserRect WorkArea,
        uint ScalePercent,
        NowBrowserScreenFlags Flags,
        string Label
    )
    {
        private const uint FixedPartSize = NowBrowserRect.Size * 2 + 5;

        internal uint Size => NowBrowserWire.CheckedSize(() => checked(FixedPartSize + NowVarStr.LengthOf(Label)));

        internal void Serialize(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            Bounds.Serialize(cursor);
            WorkArea.Serialize(cursor);
            cursor.WriteUint32Le(ScalePercent);
            cursor.WriteByte((byte)Flags);
            cursor.WriteBrowserStr(Label);
        }

        internal static NowBrowserScreenInfo Deserialize(NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var bounds = NowBrowserRect.Deserialize(cursor);
            var workArea = NowBrowserRect.Deserialize(cursor);
            var scale = cursor.ReadUInt32Le();
            var flags = (NowBrowserScreenFlags)cursor.ReadByte();
            var label = cursor.ReadBrowserStr();
            return new NowBrowserScreenInfo(bounds, workArea, scale, flags, label);
        }
    }

    /// <summary>
    /// Reports client environment properties to the server.
    ///
    /// NOW-BROWSER: NOW_BROWSER_ENV_UPDATE_MSG
    /// </summary>
    public sealed record NowMsgBrowserEnvUpdate(IReadOnlyList<NowBrowserEnvProperty> Properties)
        : INowSerialize, INowDeserialize<NowMsgBrowserEnvUpdate>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Env;
        public static byte TypeMessageKind => (byte)BrowserEnvMessageKind.Update;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Env;
        byte INowMessage.MessageKind => (byte)BrowserEnvMessageKind.Update;

        static NowMsgBrowserEnvUpdate INowDeserialize<NowMsgBrowserEnvUpdate>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            var count = cursor.ReadCount();
            var properties = new List<NowBrowserEnvProperty>();
            for (var i = 0; i < count; i++)
            {
                properties.Add(NowBrowserEnvProperty.Deserialize(cursor));
            }

            return new NowMsgBrowserEnvUpdate(properties);
        }

        ushort INowSerialize.Flags => 0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            NowVarU32.LengthOf((uint)Properties.Count)
            + Properties.Aggregate(0u, (size, property) => checked(size + property.Size))
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.WriteVarU32((uint)Properties.Count);
            foreach (var property in Properties)
            {
                property.Serialize(cursor);
            }
        }
    }

    /// <summary>
    /// Kind of hardware sensor.
    /// </summary>
    public enum NowBrowserSensorKind : byte
    {
        Accelerometer = 0x01,
        LinearAcceleration = 0x02,
        Gravity = 0x03,
        Gyroscope = 0x04,
        Magnetometer = 0x05,
        AbsoluteOrientation = 0x06,
        RelativeOrientation = 0x07,
        AmbientLight = 0x08,
    }

    /// <summary>
    /// Asks the client to begin reporting readings for a sensor.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SENSOR_START_MSG
    /// </summary>
    public sealed record NowMsgBrowserSensorStart(NowBrowserSensorKind Sensor, uint Frequency)
        : INowSerialize, INowDeserialize<NowMsgBrowserSensorStart>
    {
        public const uint MaxFrequency = 60;

        public static byte TypeMessageClass => NowBrowserMessageClass.Env;
        public static byte TypeMessageKind => (byte)BrowserEnvMessageKind.SensorStart;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Env;
        byte INowMessage.MessageKind => (byte)BrowserEnvMessageKind.SensorStart;

        static NowMsgBrowserSensorStart INowDeserialize<NowMsgBrowserSensorStart>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(5);
            var sensor = (NowBrowserSensorKind)cursor.ReadByte();
            var frequency = cursor.ReadUInt32Le();
            if (frequency > MaxFrequency)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.SensorFrequencyTooHigh);
            }

            return new NowMsgBrowserSensorStart(sensor, frequency);
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 5;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            if (Frequency > MaxFrequency)
            {
                throw new NowEncodeException(NowEncodeException.ErrorKind.SensorFrequencyTooHigh);
            }

            cursor.EnsureEnoughBytes(5);
            cursor.WriteByte((byte)Sensor);
            cursor.WriteUint32Le(Frequency);
        }
    }

    /// <summary>
    /// Asks the client to stop reporting a sensor.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SENSOR_STOP_MSG
    /// </summary>
    public sealed record NowMsgBrowserSensorStop(NowBrowserSensorKind Sensor)
        : INowSerialize, INowDeserialize<NowMsgBrowserSensorStop>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Env;
        public static byte TypeMessageKind => (byte)BrowserEnvMessageKind.SensorStop;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Env;
        byte INowMessage.MessageKind => (byte)BrowserEnvMessageKind.SensorStop;

        static NowMsgBrowserSensorStop INowDeserialize<NowMsgBrowserSensorStop>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(1);
            return new NowMsgBrowserSensorStop((NowBrowserSensorKind)cursor.ReadByte());
        }

        ushort INowSerialize.Flags => 0;
        uint INowSerialize.BodySize => 1;

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            cursor.EnsureEnoughBytes(1);
            cursor.WriteByte((byte)Sensor);
        }
    }

    /// <summary>
    /// Reports a sensor reading or unavailability.
    ///
    /// NOW-BROWSER: NOW_BROWSER_SENSOR_DATA_MSG
    /// </summary>
    public sealed record NowMsgBrowserSensorData(
        NowBrowserSensorKind Sensor,
        ulong Timestamp,
        IReadOnlyList<double> Values,
        bool Unavailable = false
    ) : INowSerialize, INowDeserialize<NowMsgBrowserSensorData>
    {
        public static byte TypeMessageClass => NowBrowserMessageClass.Env;
        public static byte TypeMessageKind => (byte)BrowserEnvMessageKind.SensorData;

        byte INowMessage.MessageClass => NowBrowserMessageClass.Env;
        byte INowMessage.MessageKind => (byte)BrowserEnvMessageKind.SensorData;

        static NowMsgBrowserSensorData INowDeserialize<NowMsgBrowserSensorData>.Deserialize(ushort flags, NowReadCursor cursor)
        {
            cursor.EnsureEnoughBytes(FixedPartSize);
            var sensor = (NowBrowserSensorKind)cursor.ReadByte();
            var timestamp = cursor.ReadUInt64Le();
            var count = cursor.ReadCount();
            if ((ulong)count * 8 > (ulong)cursor.Remaining().Length)
            {
                throw new NowDecodeException(NowDecodeException.ErrorKind.NotEnoughBytes);
            }

            var values = new List<double>();
            for (var i = 0; i < count; i++)
            {
                var value = BitConverter.UInt64BitsToDouble(cursor.ReadUInt64Le());
                if (!double.IsFinite(value))
                {
                    throw new NowDecodeException(NowDecodeException.ErrorKind.NonFiniteFloat);
                }

                values.Add(value);
            }

            return new NowMsgBrowserSensorData(sensor, timestamp, values, (flags & UnavailableFlag) != 0);
        }

        ushort INowSerialize.Flags => Unavailable ? UnavailableFlag : (ushort)0;

        uint INowSerialize.BodySize => NowBrowserWire.CheckedSize(() => checked(
            FixedPartSize + NowVarU32.LengthOf((uint)Values.Count) + (uint)Values.Count * 8
        ));

        void INowSerialize.SerializeBody(NowWriteCursor cursor)
        {
            foreach (var value in Values)
            {
                if (!double.IsFinite(value))
                {
                    throw new NowEncodeException(NowEncodeException.ErrorKind.NonFiniteFloat);
                }
            }

            cursor.EnsureEnoughBytes(FixedPartSize);
            cursor.WriteByte((byte)Sensor);
            cursor.WriteUint64Le(Timestamp);
            cursor.WriteVarU32((uint)Values.Count);
            foreach (var value in Values)
            {
                cursor.WriteUint64Le(BitConverter.DoubleToUInt64Bits(value));
            }
        }

        private const ushort UnavailableFlag = 0x0001;
        private const uint FixedPartSize = 9;
    }
}