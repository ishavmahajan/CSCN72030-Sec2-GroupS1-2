using System.Text.Json;
using kitchenOS_Scada.Contract.Enums;


namespace kitchenOS.Simulator.Devices;

// Simulates blender motor, speed, power, and energy telemetry.
public class Blender : SimulatedDevice
{
    public string Motor { get; set; } = "off";
    public string Mode { get; set; } = "LOW";
    public double Speed { get; set; }
    public double Power { get; set; }
    public double Energy { get; set; }
    public override int RefreshRate { get; } = 140000;
  public override int AlarmRefreshRate {get; } = 100000;
  public override IReadOnlyList<DeviceAlarm> AlarmDefinitions { get; } =
  [
      new("fault", "critical", "Blender motor overload protection tripped"),
      new("lid-unlocked", "warning", "Blender lid unlocked during operation"),
      new("jar-unseated", "warning", "Blender jar is no longer seated on the base"),
      new("blade-jammed", "critical", "Blender blade stopped turning while the motor was energized"),
      new("speed-feedback-lost", "warning", "Blender speed sensor stopped reporting"),
      new("acceleration-timeout", "warning", "Blender motor failed to reach the selected speed within the startup window"),
      new("motor-thermal-trip", "critical", "Blender motor thermal protection tripped"),
      new("liquid-in-base", "critical", "Blender base moisture sensor detected liquid"),
      new("lid-interlock-fault", "critical", "Blender lid interlock failed its self-check and motor start is inhibited"),
      new("pulse-control-stuck", "critical", "Blender pulse control remained active after release")
  ];


    private readonly List<double> speedChoices = new();
    private bool speedSetByCommand;

    public Blender() : base(DeviceTypes.Blender)
    {
        
    }

    public static Blender FromJson(JsonElement json)
    {
        var blender = new Blender();
        blender.Motor = DeviceJson.ReadText(json, "motor");
        blender.Mode = DeviceJson.ReadText(json, "mode");
        blender.Speed = DeviceJson.ReadNumber(json, "speed");
        blender.speedChoices.AddRange(DeviceJson.ReadNumberList(json, "speed"));
        blender.Power = DeviceJson.ReadNumber(json, "power");
        blender.Energy = DeviceJson.ReadNumber(json, "energy");
        return blender;
    }

    public override void refreshFromJson()
    {
        Random random = new Random();
        JsonElement json = _json;
        Motor = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "motor"));
        // Mode = DeviceJson.Pick(random, DeviceJson.ReadTextList(json, "mode"));
        Speed = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "speed"), Speed, false);
        Power = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "power"), Power, false);
        Energy = DeviceJson.Pick(random, DeviceJson.ReadNumberList(json, "energy"), Energy, false);
    }


    public override void UpdateProperties(Random random)
    {
        // Do not overwrite a speed explicitly set through a command.
        Speed = DeviceJson.Pick(random, speedChoices, Speed, speedSetByCommand);
    }

    public override List<PointReading> ReadPoints()
    {
        return new List<PointReading>
        {
            new PointReading("motor", Motor, null, null),
            new PointReading("mode", Mode, null, null),
            new PointReading("speed", Speed, "rpm", null),
            new PointReading("power", Power, "W", null),
            new PointReading("energy", Energy, "kWh", null)
        };
    }

    public override bool TrySetValue<T>(string name, T value, string? component, out string? reason)
    {
        if (name == "speed" && value is double speed)
        {
            Speed = speed;
            reason = null;
            return true;
        }

        if (name == "motor" && value is string motor)
        {
            Motor = motor;
            reason = null;
            return true;
        }
        
        reason = "unknown property";
        return false;
    }

    public override bool StartComponent(string? component)
    {
        Motor = "on";
        return true;
    }

    public override bool StopComponent(string? component)
    {
        Motor = "off";
        return true;
    } 

    public override bool TrySetMode(string mode, string? component, out string? reason)
    {
        Mode = mode;
        reason = null;
        return true;
    }
}
