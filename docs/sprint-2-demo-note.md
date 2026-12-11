# Sprint 2 demo note — KitchenOS

## What to expect

This demo shows how KitchenOS supports a complete equipment-monitoring workflow:

- Sign in as a Viewer, Operator, or Administrator and see the permissions for each role.
- Register equipment, receive live readings, and remove it from active monitoring.
- Start and stop supported equipment, change modes and setpoints, and receive command results.
- Use two laptops on the same network to show that a state change made on either laptop reaches both connected dashboards through telemetry.
- Review device alarms, acknowledge them, and revisit saved alarm history.
- Show that inventory and monitoring records remain available after service restarts.

The demonstration will use two laptops on the same network connected to one shared built application stack, followed by a brief start/stop/continue retrospective. The second laptop demonstrates telemetry broadcast to another client; it does not run a separate simulator or database.

**Review date:** November 27, 2026. **Commit range:** after the previous sprint-demo baseline `158ebe3` through current development HEAD `06530af` (November 16–27 changes). Stories are reconstructed from committed code; acceptance criteria below require demonstration. No builds or tests were run for this update. The November 20 TypeScript/Webpack checks apply only to that earlier revision, not this candidate.

**Opening:** “We have extended live monitoring into an authenticated SCADA workflow: operators can control equipment and acknowledge recorded alarms, while administrators can register and remove devices. Equipment inventory, telemetry events, and alarm records now use PostgreSQL persistence.”

**Suggested short demo:** Prioritize sign-in and permissions, device registration/removal, and alarm acknowledgement/history. Use device commands and persisted telemetry to connect those stories into one workflow.

## Story 1 — Start and stop equipment remotely

**As a kitchen operator, I want to start and stop supported equipment so I can control it from the monitoring screen.**

**Implementation tasks**

- Add `POST /devices/{deviceId}/commands` and validate requests.
- Generate command IDs and return HTTP 202 with a queued receipt.
- Publish commands through Redis and subscribe in the simulator.
- Invoke the target device operation and publish a correlated result.
- Connect supported dashboard controls to the command API.

**AC to demonstrate:** A valid command receives a queued receipt; the simulator returns an acknowledgement with the same command ID; the intended device's reported state changes on both connected dashboards without a manual refresh. An unknown device returns 404 and malformed requests return 400.

**Demo:** Open the same mixer on both laptops. Stop it from laptop A and show the changed motor state on both dashboards. Start it from laptop B and show both dashboards update again. Inspect the incoming WebSocket telemetry on both clients, matching the device ID and reported state, to distinguish broadcast telemetry from a local UI update. Show command acknowledgement on the submitting laptop. Successful state-changing commands now publish telemetry immediately; use “Request Current Status” only as an additional check.

**Commit evidence:** `f938ac9`, `b0c4cf1`, `834ae21`, `4c6547b`; mixer test expectation corrected in `29e816f`.

## Story 2 — Change equipment modes and setpoints

**As a kitchen operator, I want to change supported modes and target settings so I can adjust equipment operation.**

**Implementation tasks**

- Implement device-specific writable values and modes.
- Define available controls, units, options, and numeric limits in device configuration.
- Build mode selectors and value-entry controls.
- Send `setMode` and `setValue` requests through the command pipeline.
- Extend simulated-device tests for the new behavior.

**AC to demonstrate:** A supported mode and setpoint can be submitted and acknowledged; fresh telemetry shows the updated values. The UI prevents submission of values outside its configured limits. Controls match the selected device's configured capabilities.

**Demo:** Select the oven, change its mode to Roast, and set a target temperature within 50–220 °C. Request fresh status and show both values. Enter an out-of-range target to demonstrate UI validation.

**Commit evidence:** `1738235`, `4c6547b`; immediate state-change telemetry in `4c70e0f`.

## Story 3 — Know whether a command succeeded

**As a kitchen operator, I want clear command feedback so I know whether an action was queued, accepted, rejected, or timed out.**

**Implementation tasks**

- Correlate WebSocket command results with HTTP receipt IDs.
- Display queued, success, and error notifications.
- Prevent another submission to the same device while a command is pending.
- Handle results that arrive before the HTTP receipt.
- Clear pending state on failure or after the 15-second timeout.

**AC to demonstrate:** A submitted command produces feedback tied to the correct device; acknowledgement produces success feedback. API failure or missing simulator acknowledgement produces an error or timeout, and controls become available again.

**Demo:** Show a successful command notification. Then stop only the simulator, submit another command, and show the timeout after approximately 15 seconds. Restart the simulator and confirm a new command succeeds. Rehearse this recovery before the meeting.

**Commit evidence:** `4c6547b`; command validation, bus-failure, and correlated-result tests added in `f938ac9` and refined in `b0c4cf1`.

## Story 4 — Review and acknowledge equipment alarms

**As a kitchen operator, I want recorded alarms identified by device name and acknowledgement status so I can track which equipment issues have been reviewed.**

**Implementation tasks**

- Load alarm definitions and periodically publish applicable simulated alarms through Redis.
- Persist alarm occurrences and return their generated IDs to connected clients.
- Load saved alarm history through `GET /alarms`.
- Record acknowledgements through `POST /alarms/acknowledgements`, using the authenticated operator identity.
- Display device names, acknowledgement details, status/device filters, pagination, and bulk acknowledgement controls.
- Keep browser-local dismissal separate from server-side acknowledgement.

**AC to demonstrate:** A simulated alarm appears without refreshing and identifies its equipment by name. An Operator can acknowledge it and see the recorded acknowledgement after reloading. A Viewer can read alarms but cannot acknowledge them. Filters and pagination allow the operator to find recorded entries.

**Demo:** Wait for a simulated alarm, match it to an equipment card, and acknowledge it as an Operator. Reload to confirm the saved state. Filter by device and acknowledgement status; show bulk acknowledgement if multiple entries are available. Explain that local dismissal only changes the browser view.

**Commit evidence:** `22380c5`, `a01d634` (live alarm generation and names); `6df2c8d`, `12d895f`, `2a96ff3` (alarm management and acknowledgement/history controls).

**Scope:** Alarms are randomly selected simulation scenarios, not detected physical faults. Acknowledgement records operator review; it does not prove that an equipment fault has cleared. The acknowledgement endpoint applies to existing occurrences of the selected code for the device, rather than acknowledging future occurrences.

## Story 5 — Sign in with the appropriate equipment permissions

**As a system administrator, I want authenticated accounts with defined roles so users can perform only the equipment actions allowed for their role.**

**Implementation tasks**

- Add ASP.NET Core Identity accounts and database migrations.
- Implement cookie-based login, current-user lookup, logout, and administrator-only account creation.
- Define Viewer, Operator, and Administrator policies for monitoring, control, and inventory administration.
- Integrate the login screen and authenticated requests with the HMI.
- Add login rate limiting and antiforgery support; configure allowed development frontend origins.

**AC to demonstrate:** Invalid credentials are rejected. A Viewer can monitor but cannot send commands or administer devices. An Operator can send commands and acknowledge alarms. An Administrator can register/remove devices and create accounts. After logout, protected requests require authentication.

**Demo:** Use prepared accounts to compare Viewer and Operator access, then switch to Administrator for inventory management. Demonstrate one rejected API operation as well as the available UI controls.

**Commit evidence:** `d94d0c5`, `79dee0e`, `78202fc`, `1e4caea`. Earlier JWT work was replaced by ASP.NET Core Identity; present the current cookie-based design.

## Story 6 — Register equipment and receive its live readings

**As an administrator, I want to register equipment from the HMI so it joins the monitored inventory without editing simulator fixture files.**

**Implementation tasks**

- Add persisted inventory queries and `POST /devices` registration.
- Generate device IDs on the backend and validate registration data.
- Publish inventory changes to the simulator through Redis.
- Add registration UI and update equipment cards from live inventory/telemetry events.

**AC to demonstrate:** An Administrator registers a supported device and receives its generated ID. The device appears in the HMI and produces live telemetry without restarting the stack. Reloading retains the inventory entry. Invalid registration data is rejected.

**Demo:** Register a clearly named demo mixer, wait for its card/readings, then reload and locate the same generated ID.

**Commit evidence:** `d62ccec`, `79a95ac`, `6fa8a61`, `2fb38c8`, `7cf8240`.

## Story 7 — Remove equipment from active monitoring

**As an administrator, I want to remove retired equipment so it no longer appears in the active inventory or continues simulating readings.**

**Implementation tasks**

- Add administrator-only `DELETE /devices/{deviceId}`.
- Deactivate the persisted inventory entry.
- Publish removal notifications to the simulator and HMI.
- Remove the device from active simulation and the equipment display.

**AC to demonstrate:** Removing the demo device returns success, removes its card, and stops its simulation. Reloading does not restore it to the active list. A non-administrator cannot remove equipment; an unknown ID returns 404.

**Demo:** Remove the device created in Story 6, confirm its card disappears, and reload. Verify its simulator no longer emits readings.

**Commit evidence:** `9495dab`, merged in `9c02386`.

**Scope:** Removal deactivates inventory; do not describe it as permanently deleting all historical records. If Redis publication fails after saving, the API reports that removal succeeded in storage but simulator notification failed.

## Story 8 — Retain equipment monitoring records

**As a kitchen operator, I want inventory and monitoring records stored in PostgreSQL so they remain available across SCADA service restarts.**

**Implementation tasks**

- Add EF Core entities, `KitchenOsDbContext`, migrations, and reference/device seed data.
- Replace API fixture-based inventory queries with persistence services/repositories.
- Save incoming telemetry event payloads with device IDs and UTC timestamps.
- Persist alarm records and acknowledgement details.
- Keep Identity account storage in its separate context/schema.

**AC to demonstrate:** Inventory, telemetry event records, and acknowledged alarms can be retrieved after API/simulator restarts while retaining the database volume. A fresh demo database can be initialized using the project's migration/startup workflow.

**Demo:** Show a known telemetry record in the database and an acknowledged alarm in the HMI. Restart API/simulator services, sign in again if needed, and retrieve the same stored records. This persistence check does not require deleting/recreating the database volume.

**Commit evidence:** `6316552`, `d62ccec`, `79a95ac`, `12d895f`.

## Supporting work and limits

- PostgreSQL now supports application persistence, beyond the earlier container-only setup. Identity has its own migrations/context.
- Dependency patches and frontend container changes were added in `7733242` and `d0236a5`.
- Demonstrate only configured device capabilities; do not claim every device supports every command.
- Distinguish stored telemetry from a completed trend/history UI. Use database inspection for telemetry persistence unless a corresponding screen is verified.
- Keep acknowledgement, local dismissal, and physical fault clearance distinct during the demo.

## Built-app preparation

Use two laptops on the same network and the exact rehearsed commit, with the editor closed. Host one shared API, simulator, Redis, PostgreSQL, and production frontend build on laptop A; laptop B opens the same application through the host’s LAN address. Prepare published Release API/simulator binaries. The default development Compose workflow is not evidence of a built release candidate.

**Assessment requirement:** The original demo instructions assess completeness from a single laptop running a built app. Keep all required stories demonstrable on laptop A; use laptop B to provide additional evidence of telemetry broadcast.

Before the meeting:

- Configure PostgreSQL/Redis, apply both application and Identity migrations, and prepare Administrator, Operator, and Viewer demo accounts without displaying credentials.
- Run the backend test suite and frontend production build against the candidate commit; record their actual results.
- Verify login/logout, role restrictions, WebSocket access, commands, immediate telemetry, registration/removal, and saved alarm acknowledgements.
- Configure the browser API/WebSocket URLs to use the host’s reachable LAN address rather than `localhost` on laptop B. Confirm the frontend origin is allowed and authenticated HTTP/WebSocket connections work from both laptops.
- Verify both laptops show a live connection and the same equipment ID before changing its state. Submit an action from each laptop in turn and confirm matching telemetry reaches both without refreshing.
- Rehearse the restart/persistence check and timeout recovery.
- Allow time for the periodic simulated alarm or prepare an already recorded example; avoid relying on a specific randomly selected fault.

## Quick retrospective

Suggested prompts: **Start** rehearsing a complete role-based demo against migrated databases and a built release. **Stop** treating UI success or a queued receipt as proof that downstream work completed. **Continue** focused feature PRs, shared contracts, and regression tests for inventory, commands, persistence, and alarms. Confirm these observations with the team.
