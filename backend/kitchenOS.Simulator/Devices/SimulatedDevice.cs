using System.Text.Json;
using kitchenOS.Simulator;
using kitchenOS_Scada.Contract.Enums;
using kitchenOS_Scada.Contract.Events;
using kitchenOS_Scada.Contract.Infrastructure.Bus;
using kitchenOS_Scada.Contract.Messaging;

namespace kitchenOS.Simulator.Devices;


// Provides shared identity, configuration, readings, and command behavior.
public abstract class SimulatedDevice : ISimulatedDevice
{
    protected JsonElement _json;
    private readonly Random _alarmRandom = new();
    private IReadOnlyList<DeviceAlarm> _alarmDefinitions = Array.Empty<DeviceAlarm>();
    private int _alarmRefreshRate = 25000;
    private IMessageBus? _alarmMessageBus;

    public string DeviceName { get; set; }
    public string Description { get; private set; }
    public virtual int RefreshRate { get; } = 50000;
    public virtual int AlarmRefreshRate => _alarmRefreshRate;
    public virtual IReadOnlyList<DeviceAlarm> AlarmDefinitions => _alarmDefinitions;


    public SimulatedDevice(DeviceTypes deviceType)
    {
        DeviceType = deviceType;
        DeviceName = "N/A";
        Description = "No description available";
    }

    abstract public void refreshFromJson();
    public string DeviceId { get; set; }
    public DeviceTypes DeviceType { get; }

    public virtual void UpdateProperties(Random random)
    {
    }

    internal void SetAlarmMessageBus(IMessageBus messageBus)
    {
        _alarmMessageBus = messageBus ?? throw new ArgumentNullException(nameof(messageBus));
    }

    internal async Task RunAlarmPublicationAsync(CancellationToken cancellationToken)
    {
        if (_alarmMessageBus is null)
        {
            throw new InvalidOperationException("An alarm message bus must be configured before alarm publication.");
        }

        while (AlarmDefinitions.Count > 0)
        {
            await Task.Delay(GetNextAlarmInterval(), cancellationToken);
            DeviceAlarm alarm = AlarmDefinitions[_alarmRandom.Next(AlarmDefinitions.Count)];
            await PublishAlarmAsync(alarm, cancellationToken);
        }
    }

    private Task PublishAlarmAsync(DeviceAlarm alarm, CancellationToken cancellationToken)
    {
        DateTime timestamp = DateTime.UtcNow;
        var envelope = new EventEnvelope
        {
            EventName = "alarm",
            DeviceId = DeviceId,
            DeviceType = DeviceType,
            Timestamp = timestamp.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            Message = new AlarmBody
            {
                Timestamp = timestamp,
                Code = alarm.Code,
                Severity = alarm.Severity,
                Text = alarm.Text
            }
        };

        return _alarmMessageBus!.PublishAsync(MessageChannels.AlarmEvents, envelope, cancellationToken);
    }

    private TimeSpan GetNextAlarmInterval()
    {
        if (AlarmRefreshRate <= 0)
        {
            throw new InvalidOperationException(
                $"Device '{DeviceId}' must have a positive alarm refresh rate.");
        }

        long refreshRate = AlarmRefreshRate;
        long variation = Math.Max(1L, refreshRate / 2);
        long minimum = Math.Max(1L, refreshRate - variation);
        long maximumExclusive = refreshRate + variation + 1;
        return TimeSpan.FromMilliseconds(_alarmRandom.NextInt64(minimum, maximumExclusive));
    }

    public virtual ISimulatedDevice setJson(JsonElement json)
    {
        _json = json;
        if (json.TryGetProperty("alarmRefreshRate", out JsonElement alarmRefreshElement) &&
            alarmRefreshElement.ValueKind == JsonValueKind.Number &&
            alarmRefreshElement.TryGetInt32(out int alarmRefreshRate) &&
            alarmRefreshRate > 0)
        {
            _alarmRefreshRate = alarmRefreshRate;
        }
        return this;
    }

    internal void SetAlarmDefinitions(IEnumerable<DeviceAlarm> alarms)
    {
        ArgumentNullException.ThrowIfNull(alarms);
        _alarmDefinitions = alarms.ToArray();
    }

    public virtual List<PointReading> ReadPoints()
    {
        return new List<PointReading>();
    }

    public virtual bool TrySetValue<T>(string name, T value, string? component, out string? reason)
    {
        reason = "unknown property";
        return false;
    }

    public virtual bool StartComponent(string? component)
    {
        return false;
    }

    public virtual bool StopComponent(string? component)
    {
        return false;
    }

    public virtual bool TrySetMode(string mode, string? component, out string? reason)
    {
        reason = "setMode is not accepted";
        return false;
    }

    public ISimulatedDevice setDeviceId(string deviceId)
    {
        DeviceId = deviceId;
        return this;
    }

    public static SimulatedDevice Create(string deviceType, JsonElement json)
    {
        // Keep device construction in one place so JSON loading uses the same mapping.
        if (deviceType == "WALK_IN_FREEZER") return WalkInFreezer.FromJson(json);
        if (deviceType == "STOVE") return Stove.FromJson(json);
        if (deviceType == "OVEN") return Oven.FromJson(json);
        if (deviceType == "MIXER") return Mixer.FromJson(json);
        if (deviceType == "EXHAUST_FAN") return ExhaustFan.FromJson(json);
        if (deviceType == "BLENDER") return Blender.FromJson(json);
        if (deviceType == "DISHWASHER") return Dishwasher.FromJson(json);
        if (deviceType == "SINK") return Sink.FromJson(json);

        throw new ArgumentException($"Unknown device type: {deviceType}");
    }

    public SimulatedDevice setDeviceName(string deviceName)
    {
        DeviceName = deviceName;
        return this;
    }

    public SimulatedDevice setDescription(string description)
    {
        Description = description;
        return this;
    }
    

}

