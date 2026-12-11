# KitchenOS Backend Class Diagram

The API and simulator each have a `Program.cs` entry point. Each process builds its own service container and registers its own Redis adapter against the shared `IMessageBus` interface.

```mermaid
classDiagram
    direction LR

    class ApiProgram["API Program.cs"] {
        <<entrypoint>>
    }
    class SimulatorProgram["Simulator Program.cs"] {
        <<entrypoint>>
    }
    class ApiRedisBus["RedisMessageBus (API)"]
    class SimulatorRedisBus["RedisMessageBus (Simulator)"]
    class IMessageBus {
        <<interface>>
    }
    class IConnectionMultiplexer {
        <<interface>>
    }
    class IClientNotifier {
        <<interface>>
    }
    class IDeviceCommandService {
        <<interface>>
    }
    class IAlarmAcknowledgementService {
        <<interface>>
    }

    ApiProgram ..> ApiRedisBus : registers singleton
    ApiProgram ..> IConnectionMultiplexer : registers singleton
    ApiProgram ..> MessageBusService : registers hosted service
    ApiProgram ..> WebSocketClientNotifier : registers singleton and maps /ws
    ApiProgram ..> DeviceCommandService : registers scoped
    ApiProgram ..> KitchenOsDbContext : adds persistence and migrates
    ApiProgram ..> IdentityDataContext : adds security and initializes Identity

    SimulatorProgram ..> SimulatorRedisBus : registers singleton
    SimulatorProgram ..> IConnectionMultiplexer : registers singleton
    SimulatorProgram ..> DeviceSimulator : registers singleton
    SimulatorProgram ..> SimulatorWorker : registers hosted service

    IMessageBus <|.. ApiRedisBus
    IMessageBus <|.. SimulatorRedisBus
    ApiRedisBus --> IConnectionMultiplexer
    SimulatorRedisBus --> IConnectionMultiplexer
    SimulatorWorker --> DeviceSimulator : loads and runs
    SimulatorWorker --> IMessageBus : passes to simulator
    DeviceSimulator --> IMessageBus : publishes and subscribes

    class IDeviceSimulator {
        <<interface>>
    }
    class ISimulatedDevice {
        <<interface>>
        ReadPoints()
        UpdateProperties(random)
        refreshFromJson()
    }
    class SimulatedDevice {
        <<abstract>>
        DeviceId
        DeviceType
        Description
        Create(deviceType, json)
    }
    IDeviceSimulator <|.. DeviceSimulator
    DeviceSimulator "1" o-- "0..*" SimulatedDevice : manages
    ISimulatedDevice <|.. SimulatedDevice
    SimulatedDevice <|-- Blender
    SimulatedDevice <|-- Dishwasher
    SimulatedDevice <|-- ExhaustFan
    SimulatedDevice <|-- Mixer
    SimulatedDevice <|-- Oven
    SimulatedDevice <|-- Sink
    SimulatedDevice <|-- Stove
    SimulatedDevice <|-- WalkInFreezer

    MessageBusService --> IMessageBus : subscribes
    MessageBusService --> TelemetryEventHandler : dispatches telemetry
    MessageBusService --> AlarmEventHandler : dispatches alarms
    MessageBusService --> CommandResultEventHandler : dispatches results
    IDeviceCommandService <|.. DeviceCommandService
    DeviceCommandService --> IMessageBus : publishes commands
    IClientNotifier <|.. WebSocketClientNotifier
    TelemetryEventHandler --> IClientNotifier : forwards telemetry
    CommandResultEventHandler --> IClientNotifier : forwards results
    AlarmEventHandler --> IAlarmAcknowledgementService : records alarm
    IAlarmAcknowledgementService <|.. AlarmAcknowledgementService
    AlarmAcknowledgementService --> IClientNotifier : forwards alarms

    class AppDbContextFactory["IDbContextFactory for KitchenOsDbContext"]
    class KitchenOsDbContext {
        DbSet~EventEntity~ Events
        DbSet~AlarmEntity~ Alarms
        SaveChangesAsync(token)
    }
    class PostgreSQL {
        <<database>>
    }
    ApiProgram ..> AppDbContextFactory : registers via AddKitchenOsPersistence
    TelemetryEventHandler --> AppDbContextFactory : creates context for telemetry
    AlarmAcknowledgementService --> AppDbContextFactory : creates context for alarms
    AppDbContextFactory ..> KitchenOsDbContext : creates
    KitchenOsDbContext --> EventEntity : Events
    KitchenOsDbContext --> AlarmEntity : Alarms
    KitchenOsDbContext --> PostgreSQL : uses Npgsql
```

## Event persistence

`TelemetryEventHandler` inserts an `EventEntity` through `KitchenOsDbContext.Events` and calls `SaveChangesAsync` before notifying WebSocket clients. `AlarmEventHandler` delegates to `AlarmAcknowledgementService.RecordAlarmAsync`, which inserts an `AlarmEntity` through `KitchenOsDbContext.Alarms` and saves it before broadcasting the alarm with its database-generated ID.

## Startup and endpoints

The API registers its event handlers as singletons. After building the host, it initializes Identity, migrates the application database, and publishes the device inventory snapshot. It configures WebSockets, CORS, HTTPS redirection, and security middleware. It maps auth routes, controllers, `/health`, `/health/database`, and the monitoring-protected `/ws` endpoint. OpenAPI is mapped in Development.

The simulator builds a .NET Generic Host and runs `SimulatorWorker`. The worker loads the device, simulation, and alarm fixtures and starts `DeviceSimulator`. The simulator creates and manages device instances through `SimulatedDevice.Create`.

## Source files

- [API Program.cs](../backend/kitchenOS_Scada.Api/Program.cs)
- [Simulator Program.cs](../backend/kitchenOS.Simulator/Program.cs)
- [DeviceSimulator.cs](../backend/kitchenOS.Simulator/DeviceSimulator.cs)
- [SimulatedDevice.cs](../backend/kitchenOS.Simulator/Devices/SimulatedDevice.cs)
