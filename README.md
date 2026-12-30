# BaseFPS for MSI Afterburner

See the estimated rate of frames rendered by the game alongside the total frame rate reported by RTSS. For example, **FPS 120 FPS 40 BASE** means 120 displayed frames per second and about 40 rendered by the game.

BaseFPS uses the same detection rules for every game. It checks for AMD FSR and Intel XeSS frame markers, NVIDIA frame IDs and RTSS Reflex timings. You do not need to add a game profile or choose a multiplier.

[**Download BaseFPS for Windows**](https://github.com/jukandu7/BaseFPS/raw/refs/heads/main/downloads/BaseFPS-Windows.zip)

The ZIP includes the setup tool and a guide. Download the source code separately using **Code > Download ZIP**.

## Install or change the display

Tested with MSI Afterburner 4.6.6 and RivaTuner Statistics Server (RTSS) 7.3.7 on Windows. Setup uses .NET Framework 4.x. This build is unsigned.

1. Start Afterburner and RTSS. In Afterburner's Monitoring settings, enable **Framerate** and show it as text in the on-screen display for inline placement. Save and close Settings.
2. Extract the Windows ZIP and run **BaseFPS-Setup.exe**. Windows will request administrator access to write to the Afterburner installation folder.
3. Pick a mode, review the placement example and select **Install plugin** or **Apply settings**. Setup restarts Afterburner if it was running. Otherwise, start Afterburner yourself.

Setup contains the DLL. Once setup exits, only the monitoring plugin runs inside Afterburner. Keep the setup file to change modes later.

| Mode | What appears |
| --- | --- |
| Automatic inline (default) | Base FPS follows the total on the same row. Setup uses the current Framerate group and matches supported size and color rules. If it cannot identify a compatible text row, it explains why and uses Standalone. |
| Standalone | A separate row such as **Base 40 FPS**. The total stays in place. |
| Custom | Choose a group and check **Show in Afterburner OSD**, or leave it unchecked to use the sensor in your own overlay. In RTSS OverlayEditor, add **Base FPS** from MSI Afterburner as a data source and place it in your layout. |

After changing the Framerate group or switching layouts, run setup again and reapply Automatic inline. Placement is configured when you apply settings. Setup does not edit RTSS overlay files. The preview uses sample values and fonts.

## Frame generation support

| Technology | How BaseFPS gets the number | Requirements |
| --- | --- | --- |
| AMD FSR Frame Generation | Counts original frame markers when it sees FSR generated frames. | An integration that emits PresentMon frame types. AMD documents [frame type reporting](https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/blob/main/Kits/FidelityFX/docs/techniques/frame-interpolation-swap-chain.md#frame-type-reporting) for the FSR 4.0.0 swapchain on DirectX 12. Older versions and Vulkan may lack these markers. |
| Intel XeSS Frame Generation (XeFG) | Counts original frame markers when it sees XeFG generated frames. | The game must emit application-level [PresentMon frame types](https://github.com/GameTechDev/PresentMon/blob/main/PresentData/ETW/Intel_PresentMon.h). Driver-only flip events are unsupported. |
| NVIDIA frame IDs | Measures the rate of distinct frame IDs when several consecutive groups of presentations share IDs and total FPS is substantially higher. | The game or runtime must provide [PCL out-of-band present markers](https://github.com/GameTechDev/PresentMon/blob/main/PresentData/ETW/Nvidia_PCL.h) with consistent IDs. This can work even when RTSS reports no Reflex timings. |
| Other games with Reflex timings | Estimates rendered FPS from recent GPU frame times and looks for a sustained gap from total FPS. | RTSS must receive fresh Reflex timing data. BaseFPS does not check the in-game Reflex switch. |

**Do I need Reflex?** The AMD and Intel marker paths work without it. The Reflex setting alone cannot guarantee timing data. Upscaling and frame generation are separate settings. Selecting FSR or XeSS for upscaling does not say which technology generates frames. Driver-level AMD Fluid Motion Frames (AFMF) is outside the current marker support.

BaseFPS uses the foreground process reported by RTSS. It subscribes to Intel-PresentMon and NVIDIA PCL through Event Tracing for Windows (ETW), filters by process ID and measures frame intervals over roughly one second. Explicit frame types take priority, followed by repeated frame IDs and the Reflex estimate. A pause, process change or stale data clears the corresponding reading. The plugin does not assume a multiplier, install a service, launch PresentMon, read game logs or save trace files.

**Permissions.** Afterburner needs permission to start a [real-time ETW session](https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-starttracew). An elevated Afterburner process normally has this permission. Without access, BaseFPS continues with the Reflex estimate. Setup does not change account permissions.

Allow a few seconds of steady gameplay. Compatibility depends on which frame data the game, graphics driver and RTSS provide. A working total FPS counter alone cannot identify the original frames. BaseFPS stays blank if it cannot distinguish them. Timing estimates can miss frame generation or misidentify a timing gap.

If the value stays blank, check that RTSS is running, that the game supplies compatible timing data and that **Base FPS** is enabled in Monitoring. If a custom layout already draws this value, use Custom with **Show in Afterburner OSD** unchecked to avoid duplicates.

## Files and recovery

All paths below are relative to the MSI Afterburner installation folder.

- The plugin and its display settings are in `Plugins\Monitoring\BaseFPS.dll` and `Plugins\Monitoring\BaseFPS.cfg`.
- Setup updates `Profiles\MSIAfterburner.cfg`. Before making changes, it saves the existing profile and any previous plugin files under `Profiles\BaseFPS Backups` in a dated folder.
- To remove the plugin, disable Base FPS in Monitoring, exit Afterburner completely and remove the two BaseFPS files from `Plugins\Monitoring`. Restart Afterburner.
- To restore a previous configuration, exit Afterburner, keep a copy of the current files and copy the desired backup files back to their original locations. Restoring a whole profile also reverts any later settings changes.

## Build from the source ZIP

Use an x86 Visual Studio Developer Command Prompt with MSVC C++17, the Windows SDK and the .NET Framework C# compiler installed. The build reads headers from the Afterburner and RTSS `SDK\Include` folders under Program Files (x86). For other locations set `AB_SDK` and `RTSS_SDK` to the corresponding include directories. Third-party SDK headers are not bundled.

Run `build.cmd` to compile the 32-bit plugin and setup tool and run the synthetic timing, loading, layout and installation tests. Outputs go to `out`. Building does not install the plugin.

The tests replay identical timing data under different application names, foreground processes and RTSS graphics API flags. They check that the same input gives the same result and that switching processes clears old samples. These are simulated inputs. Actual games can expose different data, and native FSR and XeFG marker support still needs in-game validation.

For an optional Windows tracing test, run `out\MarkerTests.exe --live` in an elevated prompt. It sends synthetic XeFG and FSR frames with a separate test provider, compares the measured FPS against the emission rate, and checks that the value clears when generation stops. This test does not require a game.
