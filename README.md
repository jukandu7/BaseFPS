# BaseFPS for MSI Afterburner

See the estimated rate of frames rendered by the game alongside the total frame rate reported by RTSS. For example, **FPS 120 FPS 40 BASE** means 120 displayed frames per second and about 40 rendered by the game.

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

## When will a number appear?

The plugin reads the foreground application's timing counters from RTSS shared memory. It estimates base FPS from recent NVIDIA Reflex frame times and looks for a sustained gap between rendered and displayed FPS. It uses the Afterburner hardware polling interval for updates. It does not select games by name.

Allow a few seconds of steady gameplay. The plugin reports no value when timings are missing, stale or too close to total FPS. Detection is an estimate and can miss frame generation or misidentify a timing gap. It cannot guarantee support for every DLSS, FSR or XeSS game. There is no dedicated AMD or Intel timing provider in this build.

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
