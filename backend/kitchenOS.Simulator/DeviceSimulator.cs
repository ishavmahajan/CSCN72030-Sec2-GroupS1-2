using System.Text.Json;
using kitchenOS_Scada.Contract.Enums;
using kitchenOS_Scada.Contract.Events;
using kitchenOS_Scada.Contract.Infrastructure.Bus;
using kitchenOS_Scada.Contract.Messaging;
using kitchenOS.Simulator.Devices;


namespace kitchenOS.Simulator;

public class DeviceSimulator : IDeviceSimulator
{
    private readonly List<SimulatedDevice> _devices = [];
    private readonly Dictionary<string, IReadOnlyList<DeviceAlarm>> _alarmDefinitions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> _deviceStops = [];
    private readonly Dictionary<string, Task> _deviceTasks = [];
    private readonly Dictionary<string, Task> _alarmTasks = [];
    private readonly object _deviceLock = new();
    private IMessageBus? _messageBus;
    private bool _running;
    private bool _commandsSubscribed;
    private bool _inventoryUpdatesSubscribed;

    public void Load(string devicesString, string simulationString, IMessageBus messageBus)
    {
        var parsedSimulation = JsonDocument.Parse(simulationString);
        JsonElement parsedSimulationRoot = parsedSimulation.RootElement;
        _messageBus = messageBus ?? throw new ArgumentNullException(nameof(messageBus));
        StopAsync().GetAwaiter().GetResult();

        lock (_deviceLock)
        {
            _devices.Clear();
        }

        using JsonDocument parsedDevices = JsonDocument.Parse(devicesString);
        int deviceIndex = 0;
        foreach (JsonElement definition in parsedDevices.RootElement.EnumerateArray())
        {
            deviceIndex++;
            string deviceType = definition.TryGetProperty("deviceType", out JsonElement deviceTypeElement)
                ? deviceTypeElement.GetString() ?? ""
                : "";
            if (string.IsNullOrWhiteSpace(deviceType) ||
                !parsedSimulationRoot.TryGetProperty(deviceType, out JsonElement deviceJson))
            {
                continue;
            }

            SimulatedDevice device = SimulatedDevice.Create(deviceType, deviceJson.Clone());
            if (definition.TryGetProperty("deviceId", out JsonElement deviceIdElement))
            {
                device.setDeviceId(deviceIdElement.GetString() ?? "");
            }
            else
            {
                device.setDeviceId($"{deviceType}-{deviceIndex}");
            }
            if (definition.TryGetProperty("deviceName", out JsonElement deviceNameElement))
            {
                device.setDeviceName(deviceNameElement.GetString() ?? "");
            }
            if (definition.TryGetProperty("description", out JsonElement descriptionElement))
            {
                device.setDescription(descriptionElement.GetString() ?? "");
            }
            device.setJson(deviceJson.Clone());
            ApplyAlarmDefinitions(device);

            lock (_deviceLock)
            {
                _devices.Add(device);
            }
        }

        //listen for device inventory messages  on the message bus
        _messageBus.Subscribe(MessageChannels.DeviceInventory, async (List<DeviceInventoryDefinition> devices, CancellationToken cancellationToken) =>
        {
            await StopAllDeviceSimulationsAsync();
            lock (_deviceLock)
            {
                _devices.Clear();
            }

            foreach (DeviceInventoryDefinition definition in devices)
            { 
                string deviceType = definition.DeviceType.ToFriendlyString();
                JsonElement dummyData = parsedSimulationRoot.GetProperty(deviceType);
                SimulatedDevice device = SimulatedDevice.Create(deviceType, dummyData.Clone());
                device.setDeviceId(definition.DeviceId);
                device.setDeviceName(definition.DeviceName);
                device.setDescription(definition.Description);
                device.setJson(dummyData.Clone());
                ApplyAlarmDefinitions(device);
                await StartDeviceSimulation(device, cancellationToken);
                lock (_deviceLock)
                {
                    _devices.Add(device);
                }
            }
        });

        SubscribeToDeviceInventoryUpdates(parsedSimulationRoot);

    }

    private void SubscribeToDeviceInventoryUpdates(JsonElement simulationRoot)
    {
        if (_messageBus is null || _inventoryUpdatesSubscribed)
        {
            return;
        }

        _messageBus.Subscribe<DeviceRegistered>(
            MessageChannels.DeviceInventoryUpdates,
            (integrationEvent, cancellationToken) =>
                OnDeviceRegisteredAsync(integrationEvent, simulationRoot, cancellationToken));

        _messageBus.Subscribe<DeviceRemoved>(
            MessageChannels.DeviceInventoryRemovals,
            (integrationEvent, _) =>
                StopDeviceSimulationAsync(integrationEvent.DeviceId));

        _inventoryUpdatesSubscribed = true;
    }

    private async Task OnDeviceRegisteredAsync(
        DeviceRegistered integrationEvent,
        JsonElement simulationRoot,
        CancellationToken cancellationToken)
    {
        DeviceInventoryDefinition definition = integrationEvent.Device;
        string deviceType = definition.DeviceType.ToFriendlyString();

        if (!simulationRoot.TryGetProperty(deviceType, out JsonElement deviceJson))
        {
            Console.WriteLine(
                $"Cannot start device {definition.DeviceId}: no simulation configuration exists for {deviceType}.");
            return;
        }

        lock (_deviceLock)
        {
            if (_deviceTasks.ContainsKey(definition.DeviceId))
            {
                return;
            }
        }

        SimulatedDevice device = SimulatedDevice.Create(deviceType, deviceJson.Clone());
        device.setDeviceId(definition.DeviceId);
        device.setDeviceName(definition.DeviceName);
        device.setDescription(definition.Description);
        device.setJson(deviceJson.Clone());
        ApplyAlarmDefinitions(device);

        await StartDeviceSimulation(device, cancellationToken);

        lock (_deviceLock)
        {
            if (_devices.All(existing => existing.DeviceId != device.DeviceId))
            {
                _devices.Add(device);
            }
        }

        Console.WriteLine($"Added and started simulation for device {device.DeviceId}.");
    }

    // Reads alarm.json once and assigns each device its own alarm definitions.
    public void LoadAlarms(string alarmsString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alarmsString);

        using JsonDocument document = JsonDocument.Parse(alarmsString);
        Dictionary<string, IReadOnlyList<DeviceAlarm>> loaded = new(StringComparer.OrdinalIgnoreCase);

        foreach (JsonProperty deviceProperty in document.RootElement.EnumerateObject())
        {
            if (deviceProperty.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            List<DeviceAlarm> alarms = [];
            foreach (JsonElement alarmElement in deviceProperty.Value.EnumerateArray())
            {
                if (!alarmElement.TryGetProperty("code", out JsonElement codeElement) ||
                    !alarmElement.TryGetProperty("severity", out JsonElement severityElement) ||
                    !alarmElement.TryGetProperty("text", out JsonElement textElement))
                {
                    continue;
                }

                alarms.Add(new DeviceAlarm(
                    codeElement.GetString() ?? "",
                    severityElement.GetString() ?? "",
                    textElement.GetString() ?? ""));
            }

            loaded[deviceProperty.Name.ToUpperInvariant()] = alarms;
        }

        lock (_deviceLock)
        {
            _alarmDefinitions.Clear();
            foreach ((string deviceType, IReadOnlyList<DeviceAlarm> alarms) in loaded)
            {
                _alarmDefinitions[deviceType] = alarms;
            }

            foreach (SimulatedDevice device in _devices)
            {
                ApplyAlarmDefinitions(device);
            }
        }
    }

    private void ApplyAlarmDefinitions(SimulatedDevice device)
    {
        string deviceType = device.DeviceType.ToFriendlyString();
        IReadOnlyList<DeviceAlarm> alarms =
            _alarmDefinitions.TryGetValue(deviceType, out IReadOnlyList<DeviceAlarm>? configured)
                ? configured
                : Array.Empty<DeviceAlarm>();
        device.SetAlarmDefinitions(alarms);
    }

    public IReadOnlyList<DeviceAlarm> GetAlarms(string deviceId)
    {
        lock (_deviceLock)
        {
            SimulatedDevice? device = _devices.Find(candidate => candidate.DeviceId == deviceId);
            if (device is null)
            {
                throw new KeyNotFoundException($"Device '{deviceId}' was not found.");
            }

            return device.AlarmDefinitions;
        }
    }

    public void UpdateProperties()
    {
        // foreach (var device in _devices)
        // {
        //     device.UpdateProperties(_random);
        // }
    }

    public async Task PublishEvents(CancellationToken cancellationToken = default)
    {
        foreach (var device in _devices)
        {
            await PublishTelemetry(device, cancellationToken);
        }
    }

    public async Task Start(CancellationToken cancellationToken = default)
    {
        SubscribeToCommands(cancellationToken);
    }

    private void SubscribeToCommands(CancellationToken cancellationToken)
    {
        if (_messageBus is null || _commandsSubscribed)
        {
            return;
        }

        _running = true;
        Bus.Subscribe<DeviceCommand>(MessageChannels.Commands,
            (command, _) => OnCommand(command, cancellationToken));
        _commandsSubscribed = true;
    }

    public Task StartDeviceSimulation(SimulatedDevice device, CancellationToken cancellationToken)
    {
        if (_messageBus is null)
        {
            throw new InvalidOperationException("Call Load before Start.");
        }

        lock (_deviceLock)
        {
            if (_deviceTasks.ContainsKey(device.DeviceId))
            {
                return Task.CompletedTask;
            }

            CancellationTokenSource deviceStop =
            CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task deviceTask = RunDeviceSimulationAsync(device, deviceStop.Token);
            Task alarmTask = RunAlarmSimulationAsync(device, deviceStop.Token);

            _deviceStops[device.DeviceId] = deviceStop;
            _deviceTasks[device.DeviceId] = deviceTask;
            _alarmTasks[device.DeviceId] = alarmTask;
            _running = true;
        }

        return Task.CompletedTask;
    }

    public void Stop()
    {
        _running = false;
        StopAsync().GetAwaiter().GetResult();
    }

    public async Task StopAsync()
    {
        _running = false;
        await StopAllDeviceSimulationsAsync();
    }

    public async Task StopDeviceSimulationAsync(string deviceId)
    {
        CancellationTokenSource? deviceStop;
        Task? deviceTask;
        Task? alarmTask;

        lock (_deviceLock)
        {
            _deviceStops.Remove(deviceId, out deviceStop);
            _deviceTasks.Remove(deviceId, out deviceTask);
            _alarmTasks.Remove(deviceId, out alarmTask);
            _devices.RemoveAll(device => device.DeviceId == deviceId);
        }

        if (deviceStop is null)
        {
            return;
        }

        try
        {
            deviceStop.Cancel();

            List<Task> tasks = new(2);
            if (deviceTask is not null)
            {
                tasks.Add(deviceTask);
            }

            if (alarmTask is not null)
            {
                tasks.Add(alarmTask);
            }

            if (tasks.Count > 0)
            {
                await Task.WhenAll(tasks);
            }
        }
        finally
        {
            deviceStop.Dispose();
        }
    }

    private async Task StopAllDeviceSimulationsAsync()
    {
        string[] deviceIds;
        lock (_deviceLock)
        {
            deviceIds = _deviceStops.Keys.ToArray();
        }

        foreach (string deviceId in deviceIds)
        {
            await StopDeviceSimulationAsync(deviceId);
        }
    }

    private async Task RunDeviceSimulationAsync(
        SimulatedDevice device,
        CancellationToken cancellationToken)
    {
        try
        {
            Console.WriteLine($"Starting device simulation for {device.DeviceName}...");

            while (!cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine($"Updating device properties and publishing telemetry for {device.DeviceName} every {device.RefreshRate} ms...");

                device.refreshFromJson();
                await PublishTelemetry(device, cancellationToken);
                await Task.Delay(device.RefreshRate, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine($"Simulation cancelled for {device.DeviceId}.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Simulation error for {device.DeviceId}: {ex}");
        }
    }

    private async Task RunAlarmSimulationAsync(
        SimulatedDevice device,
        CancellationToken cancellationToken)
    {
        try
        {
            device.SetAlarmMessageBus(Bus);
            await device.RunAlarmPublicationAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Console.WriteLine($"Alarm simulation cancelled for {device.DeviceId}.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Alarm simulation error for {device.DeviceId}: {ex}");
        }
    }

    private async Task OnCommand(DeviceCommand command, CancellationToken cancellationToken)
    {
        if (!_running || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        SimulatedDevice? device = _devices.Find(candidate => candidate.DeviceId == command.DeviceId);
        if (device is null)
        {
            await PublishResult(command, null, "rejected", "Device was not found.", cancellationToken);
            return;
        }

        CommandArguments? arguments = command.Arguments;
        bool accepted;
        string? reason = null;

        switch (command.CommandName)
        {
            case "isOnline":
                await PublishTelemetry(device, cancellationToken);
                accepted = true;
                break;
            case "setValue":
                object? value = arguments?.Value.ValueKind switch
                {
                    JsonValueKind.Number when arguments.Value.TryGetDouble(out double number)
                        && double.IsFinite(number) => number,
                    JsonValueKind.String => arguments.Value.GetString(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => null
                };
                if (string.IsNullOrWhiteSpace(arguments?.Name) || value is null)
                {
                    accepted = false;
                    reason = "setValue requires a point name and a scalar value.";
                    break;
                }
                accepted = device.TrySetValue(arguments.Name, value, arguments.Component, out reason);
                if (accepted)
                {
                    await PublishTelemetry(device, cancellationToken);
                }
                break;
            case "start":
                accepted = device.StartComponent(arguments?.Component);
                 if (accepted)
                {
                    await PublishTelemetry(device, cancellationToken);
                }
                reason = accepted ? null : "The device or component cannot be started.";
                break;
            case "stop":
                accepted = device.StopComponent(arguments?.Component);
                  if (accepted)
                {
                    await PublishTelemetry(device, cancellationToken);
                }
                reason = accepted ? null : "The device or component cannot be stopped.";
                break;
            case "setMode":
                if (string.IsNullOrWhiteSpace(arguments?.Mode))
                {
                    accepted = false;
                    reason = "setMode requires a non-empty mode.";
                    break;
                }
                accepted = device.TrySetMode(arguments.Mode, arguments.Component, out reason);
                  if (accepted)
                {
                    await PublishTelemetry(device, cancellationToken);
                }
                break;
            default:
                accepted = false;
                reason = "The command is not supported.";
                break;
        }



        await PublishResult(command, device, accepted ? "acknowledged" : "rejected", reason, cancellationToken);
    }

    


    private Task PublishTelemetry(SimulatedDevice device, CancellationToken cancellationToken)
    {
        var timestamp = UtcNow();
        var envelope = new EventEnvelope
        {
            EventName = "telemetry",
            DeviceId = device.DeviceId.ToString(),
            DeviceType = device.DeviceType,
            Timestamp = timestamp,
            Message = new TelemetryBody
            {
                Timestamp = DateTime.UtcNow,
                Values = device.ReadPoints().Select(point => new TelemetryPoint
                {
                    Component = point.Component,
                    Name = point.Name,
                    Value = point.Value,
                    Unit = point.Unit
                }).ToList()
            }
        };

        return Bus.PublishAsync(MessageChannels.TelemetryEvents, envelope, cancellationToken);
    }


    private Task PublishResult(
        DeviceCommand command,
        SimulatedDevice? device,
        string status,
        string? reason,
        CancellationToken cancellationToken)
    {
        var timestamp = UtcNow();
        var envelope = new EventEnvelope
        {
            EventName = "command_result",
            DeviceId = command.DeviceId,
            DeviceType = device?.DeviceType ?? default,
            Timestamp = timestamp,
            Message = new CommandResultBody
            {
                Timestamp = DateTime.UtcNow,
                CommandId = command.CommandId,
                Status = status,
                Reason = reason
            }
        };

        return Bus.PublishAsync(MessageChannels.CommandResultEvents, envelope, cancellationToken);
    }

    private IMessageBus Bus => _messageBus ?? throw new InvalidOperationException("Call Load before publishing.");

    private static string UtcNow() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

    public List<SimulatedDevice> GetDevices()
    {
        return _devices;
    }
}


