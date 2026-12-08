using System.Text.Json;
using kitchenOS_Scada.Contract.Enums;

namespace kitchenOS.Simulator.Devices;

// Simulates oven temperature, timing, power, door, and operating mode points.
public class Oven : SimulatedDevice
{
    public double Temperature { get; set; }
    public double Setpoint { get; set; }
    public double Timer { get; set; }
    public string Door { get; set; } = "closed";
    public string Mode { get; set; } = "bake";
    public double Power { get; set; }
    public double Energy { get; set; }
    public override int RefreshRate { get; } = 71000;
    public override int AlarmRefreshRate { get; } = 43000;
    public override IReadOnlyList<DeviceAlarm> AlarmDefinitions { get; } =
    [
        new("door-open", "warning", "Oven door remained open past the alarm delay during a cooking cycle"),
        new("fault", "critical", "Oven cavity temperature probe is disconnected or shorted"),
        new("preheat-timeout", "warning", "Oven did not finish preheating within the allotted time"),
        new("convection-fan-stalled", "warning", "Oven convection fan stopped during a cycle"),
        new("door-switch-fault", "warning", "Oven door switch did not change state when the latch engaged"),
        new("heating-element-open", "warning", "Oven heating element drew no current when commanded on"),
        new("heating-relay-stuck", "critical", "Oven heating relay remained closed after a stop command"),
        new("timer-fault", "warning", "Oven cycle timer stopped advancing"),
        new("controller-communication-loss", "warning", "Oven display lost communication with the oven controller"),
        new("power-interruption", "warning", "Oven restarted after a power interruption and the cooking cycle was aborted")
    ];


    public Oven() : base( DeviceTypes.Oven)
    {
    }

    public static Oven FromJson(JsonElement json)
    {
        // Select an initial value from each configured simulation range.
        var oven = new Oven();
        Random random = new Random();
        oven.Temperature = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "temperature"), oven.Temperature, false);
        oven.Setpoint = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "setpoint"), oven.Setpoint, false);
        oven.Timer = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "timer"), oven.Timer, false);
        oven.Door = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "door"));
        oven.Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"));
        oven.Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), oven.Power, false);
        oven.Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), oven.Energy, false);
        oven.setJson(json);
        return oven;
    }

    public override void refreshFromJson()
    {
        Random random = new Random();
        JsonElement json = _json;
        Temperature = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "temperature"), Temperature, false);
        // Setpoint = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "setpoint"), Setpoint, false);
        Timer = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "timer"), Timer, false);
        Door = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "door"));
        // Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"));
        Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), Power, false);
        Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), Energy, false);
    }

    public override List<PointReading> ReadPoints()
    {
        return new List<PointReading>
        {
            new PointReading("temperature", Temperature, "C", null),
            new PointReading("setpoint", Setpoint, "C", null),
            new PointReading("timer", Timer, "s", null),
            new PointReading("door", Door, null, null),
            new PointReading("mode", Mode, null, null),
            new PointReading("power", Power, "W", null),
            new PointReading("energy", Energy, "kWh", null)
        };
    }

    public override bool TrySetValue<T>(string name, T value, string? component, out string? reason)
    {
        // Oven points are scalar values and do not use a component identifier.

        if (name == "temperature" && value is double temperature)
        {
            Temperature = temperature;
            reason = null;
            return true;
        }

        if (name == "setpoint" && value is double setpoint)
        {
            Setpoint = setpoint;
            reason = null;
            return true;
        }

        if (name == "timer" && value is double timer)
        {
            Timer = timer;
            reason = null;
            return true;
        }

        if (name == "door" && value is string door)
        {
            Door = door;
            reason = null;
            return true;
        }
        reason = "unknown property";
        return false;
    }

    public override bool StartComponent(string? component)
    {
        Mode = "bake";
        return true;
    }

    public override bool StopComponent(string? component)
    {
        Mode = "off";
        return true;
    }

    public override bool TrySetMode(string mode, string? component, out string? reason)
    {
        Mode = mode;
        reason = null;
        return true;
    }
}
