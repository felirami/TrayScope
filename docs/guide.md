# Using TrayScope

## Start monitoring

Open **TrayScope.exe** from its own folder. When upgrading, choose **Exit TrayScope** in the old version first. The EXE includes the sensor reader, libraries and licenses. No installer or separate CPU utility is required.

- **Enable CPU readings** asks Windows to run the CPU reader with administrator rights. Start TrayScope normally to keep the dashboard at standard user privileges. Windows can prompt again on the next launch.
- **Use basic monitoring** skips the driver. You can still monitor resource use and supported GPU sensors. Declining the Windows prompt also leaves basic monitoring available.
- Open **Sensors → Set up** to change the choice or retry a failed reader. **Settings → General → CPU temperatures** pauses all CPU temperature polling. **Settings → About → Open-source licenses** shows the bundled notices.

The reader uses the Microsoft-signed [HAWK driver](https://github.com/Blacktempel/BlackSharp.Driver) on demand. TrayScope itself is unsigned. Verify the [release checksums](https://github.com/felirami/TrayScope/releases/latest) or build from source. Keep Windows protections enabled if hardware access is blocked. CPU support depends on firmware, processor family and security policy.

## Choose your widgets

Open **Settings → Widgets** to select a layout. Each preset replaces the current widget selection, colors, readings and ordering. It does not change cooling or power.

- **Everyday** shows the main performance counters, traffic, power and temperatures.
- **Gaming** puts CPU and GPU temperatures in the notification area. The strip adds load, memory and the slower of the two supported fans.
- **Minimal** keeps CPU, memory and network on a smaller strip.

Toggle **Tray** and **Strip** separately. Click a reading to cycle its source, the style button to cycle the graph type, and the color dot to change its tint. The arrows change the strip order. Windows controls the order of native tray icons. You can drag them out of the overflow menu. If you disable every tray module, a single app icon remains.

The floating strip is a separate window, so it works without changing Explorer. Drag the dotted grip to reposition it. Double-click the grip to open the overview. **Settings → General** controls whether it stays above other windows. An exclusive full-screen game can hide overlays. Use borderless windowed mode or a second monitor if needed.

A number in the CPU or GPU widget represents percentage load or °C according to its reading. The sensor fan widget uses the lower RPM, with thousands of RPM in the tray. Network shorthand uses B, K, M and G for bytes, KiB, MiB and GiB per second. Open a module for full units. Pinned panels stay open when you click elsewhere. Drag a panel by its title and dismiss it with **Esc** or the close button.

## Get reliable readings

- Look for **Built-in** under **Sensors → Processor sensors**. The label identifies the selected temperature. Package, die and control temperatures can differ considerably from individual core readings. TrayScope uses the device values as supplied. It does not guess CPU temperature from a generic motherboard thermal zone.
- **Settings → General → Display and graph** defaults to **Package / die**. Choose **Hottest core** to graph that value in the tray, strip, dashboard and sessions. If only one reading is available it is used automatically. For the built-in source, clock speed is the mean reported core clock where available. Package power is reported in watts.
- If the built-in sensor is unavailable, TrayScope can read [Core Temp](https://www.alcpu.com/CoreTemp/developers.html) shared memory in absolute mode on one socket, or use a running [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) WMI provider. TrayScope never launches those programs. A dash indicates missing data.
- NVIDIA readings use the system driver's NVML library and its first adapter. When utilization is unavailable, Windows counters give the busiest engine across available GPUs. On multi-GPU PCs this can be a different adapter. Other NVIDIA details and driver-dependent readings may be blank. Disable graphics polling under General if you want to avoid waking a discrete GPU.
- CPU rankings use a process's CPU time divided by the sampling time and logical processor count. Memory rankings use working set. Some processes deny access. Rankings warm up after a few seconds.
- Windows may omit battery, Bluetooth, power, clock or performance-counter data. Bluetooth shows the local device inventory, including paired devices that may be offline. The app does not scan the air or initiate pairing. Capacity and health estimates depend on firmware reporting.
- Chart history is held in memory for up to an hour. The axis grows as samples arrive. Move the pointer over a graph to read a point. Timestamps reflect local time.

## Compare two power plans

![Sensor and fan controls with example readings](https://raw.githubusercontent.com/felirami/TrayScope/main/docs/images/sensors.png)

This procedure applies to the supported Lenovo configuration. Both tests use the same firmware fan mode. This compares **Windows power plans** while holding the firmware fan mode constant. Keep the same temperature source and display choice for both runs. If sources change between eligible samples, TrayScope flags the comparison and suppresses the automatic temperature conclusion.

1. Plug in. Open **Sensors** and choose **Restart as administrator** if shown. Permit the Windows prompt only for a trusted build. Elevation restarts the app, beginning a new file if logging was active.
2. Select **Maximum**, then **Balanced**. Wait for both fan readings to stabilize. Keep any other cooling utility from changing modes during the test.
3. Warm up a repeatable game scene. Click **Sessions → New session**. Play for ten minutes with fixed resolution, frame cap and graphics settings.
4. Switch to **Performance** from the tray or the live controls. The optional **Ctrl + Alt + F9** shortcut is under General. It works when registered in an elevated, supported session. Recheck the fan readings after switching.
5. Repeat the same scene for ten minutes, pause logging, then inspect the averages, peaks and CPU 95th percentile. Repeat in reverse order to reduce warm-up bias. Check FPS separately using the game or its benchmark.
6. Choose **Automatic** to leave forced cooling. It restores the stock fan mode for the recognized plan, using Balanced when an appropriate Performance mode is unavailable. Closing TrayScope leaves hardware settings unchanged. Sleep, restart, Fn+Q or another utility can override them. Check Sensors after resuming.

The top summary uses all rows. The plan table accepts only plugged-in samples with a recognized Legion Windows plan, Lenovo Custom mode 255, a confirmed maximum request, both fans at **5,100 RPM or more** and both temperatures present. The **GPU ≥ 50%** filter further limits the table and history. This threshold filters workload. It cannot identify games. The CPU percentile uses nearest rank in 1°C bins. Averages are per sample. Keep the same sampling interval in each run.

History uses sample order and compresses long runs into groups, retaining the highest CPU and GPU value for each group. Mixed or ineligible groups use a neutral band. Hover over the plot to inspect a group. Pauses and mode transitions can leave gaps in wall-clock time. The table is descriptive. A short run with a different workload cannot establish a thermal advantage.

### Limits and recovery

- Firmware writes are restricted to Lenovo machine type **82JQ** and BIOS **GKCN65WW**. The selector recognizes Lenovo's English Legion Balance/Balanced Mode and Legion Performance Mode plan names. Renamed plans can disable comparison controls.
- Maximum fans require AC. The app requests the firmware's full-speed flag. It does not write fan tables, set power limits, overclock or disable thermal protections. The optional CPU sensor driver has no role in the fan control path. There is no countdown. The app does not continuously override a manual mode change.
- The default CPU warning threshold of 95°C is configurable. Warnings and the hot sample count use the warmer of package and hottest core when both are available. A warning can therefore occur above the displayed temperature. Notifications can be suppressed by Windows, and short spikes can occur between samples. Alerts are informational. They do not perform emergency shutdown or automatic throttling.
- If the app cannot verify a change it attempts to restore the previous settings. If recovery fails, check Lenovo Vantage or use **Fn+Q** to select a stock mode. Stop a heavy workload if the computer is overheating or shutting down.

## Your data

- Preferences are stored in `%LOCALAPPDATA%\TrayScope\settings.txt`. CSV files go to `%LOCALAPPDATA%\TrayScope\Sessions`. No upload or account is involved.
- **New session** starts a new file. **Pause logging** keeps live charts and alerts running. **Open CSV** reviews an earlier TrayScope or compatible Legion Cooling recording. Reviewing a file does not pause a live recording.
- CSVs include timestamps, plan class, mode, power status, fan readings, temperatures, loads, power, usage, transfer rates and comparison flags. Empty fields mean unavailable. Names of users, processes, adapters and peripherals are excluded. Files may still reveal operating patterns. Review them before sharing.
- From version 0.2, `cpu_C` holds the displayed reading, `cpu_package_C` holds package or die temperature, and `hottest_core_C` holds the hottest available core. The `temperature_source` field identifies the selected source. Older logs retain their original CPU reading.
- Recording is opt-in, has no automatic expiry and uses disk space until paused. The review dialog accepts files up to 128 MiB. Start a new file for each benchmark.
- To remove TrayScope, choose **Exit TrayScope**, delete the EXE and any extracted guide or license files, then remove its local data folder only if you no longer need the settings or recordings. The reader releases its driver session during normal exit. A pre-existing shared HAWK installation is left in place.

## Launch options

| Option | Effect |
| --- | --- |
| `--basic` | Skip first-run setup and the built-in reader for this launch. Keeps the saved choice. |
| `--tray` | Hide the main dashboard at startup. The configured floating strip is independent. |
| `--show` | Show the main dashboard even if small startup is selected. |
| `--sensors` | Open the Sensors page. This alone does not elevate the app. |
| `--log` | Begin a new local session on launch. |

A second launch asks the existing instance to open its overview. Close the running instance before launching with new options.
