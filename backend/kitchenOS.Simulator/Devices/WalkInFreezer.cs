using System.Text.Json;
using kitchenOS_Scada.Contract.Enums;

namespace kitchenOS.Simulator.Devices;

public class WalkInFreezer : SimulatedDevice
{
    public double Temperature { get; set; }
    public double Setpoint { get; set; }
    public string Compressor { get; set; } = "off";
    public string Door { get; set; } = "closed";
    public double Power { get; set; }
    public double Energy { get; set; }
    public string Mode { get; set; } = "";
    public bool IsRunning { get; private set; } = true;

    public override int RefreshRate { get; } = 101000;
    public override int AlarmRefreshRate { get; } = 43000;
    public override IReadOnlyList<DeviceAlarm> AlarmDefinitions { get; } =
    [
        new("over-temperature", "critical", "Freezer air temperature stayed above the high limit after the alarm delay"),
        new("under-temperature", "warning", "Freezer air temperature stayed below the low limit after the alarm delay"),
        new("door-open", "warning", "Freezer door has been open longer than the door alarm delay"),
        new("fault", "critical", "Freezer compressor overload protection tripped"),
        new("evaporator-fan-stalled", "critical", "Freezer evaporator fan stopped while cooling"),
        new("defrost-timeout", "warning", "Freezer defrost cycle did not finish"),
        new("evaporator-iced", "warning", "Ice is obstructing the freezer evaporator"),
        new("air-probe-fault", "critical", "Freezer air temperature probe is disconnected or shorted"),
        new("drain-pan-high-level", "warning", "Freezer drain pan high-level switch is active"),
        new("refrigerant-pressure-low", "critical", "Freezer refrigeration circuit pressure is low")
    ];

    private readonly List<string> doorChoices = new();
    private bool doorSetByCommand;

    public WalkInFreezer() : base( DeviceTypes.WalkInFreezer)
    {
    }

    public static WalkInFreezer FromJson(JsonElement json)
    {
        var device = new WalkInFreezer();
        Random random = new Random();
        device.Temperature = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "temperature"), device.Temperature, false);
        device.Setpoint = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "setpoint"), device.Setpoint, false);
        device.Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"), device.Mode, false);
        device.Compressor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "compressor"));
        device.Door = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "door"));
        // device.doorChoices.AddRange(DeviceJson.ReadTextList(json, "door"));
        device.Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), device.Power, false);
        device.Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), device.Energy, false);
        return device;
    }

    public override void refreshFromJson()
    {
        Random random = new Random();
        JsonElement json = _json;
        Temperature = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "temperature"), Temperature, false);
        // Setpoint = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "setpoint"), Setpoint, false);
        // Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"), Mode, false);
        Compressor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "compressor"));
        Door = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "door"));
        Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), Power, false);
        Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), Energy, false);
    }

    public override void UpdateProperties(Random random)
    {
        Door = DeviceJson.Pick(random, doorChoices, Door, doorSetByCommand);
    }

    public override List<PointReading> ReadPoints()
    {
        return new List<PointReading>
        {
            new PointReading("temperature", Temperature, "C", null),
            new PointReading("setpoint", Setpoint, "C", null),
            new PointReading("mode", Mode, null, null),
            new PointReading("compressor", Compressor, null, null),
            new PointReading("door", Door, null, null),
            new PointReading("power", Power, "W", null),
            new PointReading("energy", Energy, "kWh", null),
            new PointReading("isRunning", IsRunning, null, null)
        };
    }

    public override bool StartComponent(string? component)
    {
        if (!string.IsNullOrEmpty(component)) return false;
        IsRunning = true;
        return true;
    }

    public override bool StopComponent(string? component)
    {
        if (!string.IsNullOrEmpty(component)) return false;
        IsRunning = false;
        return true;
    }

    public override bool TrySetValue<T>(string name, T value, string? component, out string? reason)
    {
        if (name == "setpoint" && value is double setpoint)
        {
            Setpoint = setpoint;
            reason = null;
            return true;
        }

        if (name == "mode" && value is string mode)
        {
            Mode = mode;
            reason = null;
            return true;
        }

        reason = "unknown property";
        return false;
    }

    public override bool TrySetMode(string mode, string? component, out string? reason)
    {
        Mode = mode;
        reason = null;
        return true;
    }
}
