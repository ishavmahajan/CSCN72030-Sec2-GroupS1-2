# Running KitchenOS tests

## Unit and integration tests with coverage

From the repository root, use the project's .NET 10 Docker SDK:

```sh
docker compose exec -w /app backend dotnet test kitchenOS_Scada.slnx --filter "TestCategory!=System" --collect:"XPlat Code Coverage"
```

Or with the .NET 10 SDK installed locally:

```sh
dotnet test backend/kitchenOS_Scada.slnx --filter "TestCategory!=System" --collect:"XPlat Code Coverage"
```

The console lists the path to the generated `coverage.cobertura.xml` in the test results directory. Compare line and branch coverage against a baseline run of the same suite on development. Do not count the system tests as contributing to this coverage report: their application processes run outside the test process.

## System tests

These MSTest cases use the running API, PostgreSQL, Redis and simulator rather than a test host. Use a disposable local development database and a configured administrator account. The tests create unique temporary mixers and deactivate them during cleanup (inactive records and telemetry may remain in the test database).

1. Start the Docker Compose stack and wait until both the API and simulator are running.
2. From PowerShell on the host with the .NET 10 SDK, set the following variables to the actual test administrator credentials:

```powershell
$env:KITCHENOS_SYSTEM_URL = "http://localhost:8080"
$env:KITCHENOS_SYSTEM_ADMIN_EMAIL = "<test admin email>"
$env:KITCHENOS_SYSTEM_ADMIN_PASSWORD = "<test admin password>"
dotnet test backend/kitchenOS_Scada.slnx --filter "TestCategory=System"
Remove-Item Env:KITCHENOS_SYSTEM_ADMIN_PASSWORD
```

For a shell inside the running backend container (`docker compose exec backend /bin/bash`), set the same environment variables and run `cd /app && dotnet test kitchenOS_Scada.slnx --filter "TestCategory=System"`. Do not commit credentials. When the system URL is absent, these tests are marked inconclusive instead of attempting to connect.

| Test | Expected result |
| --- | --- |
| Register, read and remove a temporary mixer | HTTP 201, detail and inventory include the mixer, HTTP 204 on delete, HTTP 404 and absence from active inventory after removal. |
| Start and stop a temporary mixer | Live simulator telemetry arrives in PostgreSQL; commands receive HTTP 202 and matching WebSocket acknowledgements; persisted motor state changes to on, then off. |

The system suite validates backend workflows; it does not drive or render the browser HMI.
