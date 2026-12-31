# BaseFPS for MSI Afterburner

See the estimated rate of frames rendered by the game alongside the total frame rate reported by RTSS. For example, **FPS 120 FPS 40 BASE** means 120 displayed frames per second and about 40 rendered by the game.

BaseFPS uses the same detection rules for every game. It counts real frames from AMD FSR and Intel XeSS frame markers, NVIDIA frame IDs, RTSS per-frame Reflex timestamps and game present markers, and falls back to an estimate from GPU timings. You do not need to add a game profile or choose a multiplier.

[**Download BaseFPS Setup for Windows**](https://github.com/jukandu7/BaseFPS/raw/refs/heads/main/downloads/BaseFPS-Setup.exe) · [ZIP with guide](https://github.com/jukandu7/BaseFPS/raw/refs/heads/main/downloads/BaseFPS-Windows.zip)

## Install

**Already have MSI Afterburner and RivaTuner Statistics Server (RTSS)?** Run **BaseFPS-Setup.exe**, approve the Windows administrator prompt and click **Install BaseFPS**. Both programs can be closed. If you chose the ZIP, extract it first.

**Missing either program?** Run BaseFPS setup anyway. It tells you what is missing and offers to open the [official MSI Afterburner page](https://www.msi.com/Landing/afterburner/graphics-cards). Install Afterburner with RTSS selected, then click **Retry** in BaseFPS setup to continue. It does not install third-party software automatically.

Setup initializes the monitoring profile if needed, backs up existing settings and enables the FPS text for automatic inline placement. It starts RTSS if needed, opens or restarts Afterburner and checks that the sensor is registered. You can close setup after installation. The plugin runs inside Afterburner, with no separate BaseFPS app running in the background.

**After restarting Windows** both Afterburner and RTSS need to be running for the overlay. Select **Start Afterburner minimized when I sign in** during setup to opt into Afterburner's own Windows startup setting. Afterburner normally launches RTSS when the overlay is active. You can change this later under Afterburner’s **Settings > General**. Existing startup preferences are preserved unless you opt in.

The monitoring plugin was tested on Windows with MSI Afterburner 4.6.6 and RTSS 7.3.7. Setup uses .NET Framework 4.5 or newer and is unsigned.

## How to update

1. Download **BaseFPS-Setup.exe** from the [latest release](https://github.com/jukandu7/BaseFPS/releases/latest).
2. Run it and leave the overlay style box unticked to keep your current look.
3. Click **Apply settings**.

There is no need to uninstall first. Setup backs up your files, replaces the plugin, keeps your layout and placement, and restarts Afterburner. BaseFPS does not check for updates itself. From 1.3.1 on, setup shows its version at the top of the window.

## Change the display

Run setup again, choose **Placement** and click **Apply settings**.

| Mode | What appears |
| --- | --- |
| Automatic inline (default) | Base FPS follows the total on the same row. Setup enables Framerate if hidden, uses the current group and matches supported size and color rules. If a graph or custom format prevents inline placement, it explains why and uses Standalone. |
| Standalone | A separate row such as **Base 40 FPS**. The total stays in place. |
| Custom | Choose a group and check **Show in Afterburner OSD**, or leave it unchecked to use the sensor in your own overlay. In RTSS OverlayEditor, add **Base FPS** from MSI Afterburner as a data source and place it in your layout. |

**Using your own layout?** Automatic inline adapts to it. It finds your existing FPS row, puts Base FPS next to it and copies that row's color and size rules. Your other sensors, order and colors are left alone.

After changing the Framerate group or switching layouts, run setup again and reapply Automatic inline. Placement is configured when you apply settings. Setup does not edit RTSS overlay files. The preview uses sample values and fonts.

### Optional overlay style

Check **Use the BaseFPS creator's overlay style** to replace your overlay's look in one step. It is off by default. It shows GPU, VRAM, CPU, RAM, FPS, Base FPS, a frametime graph, average FPS and 1% low, with green and orange labels. Sensors your PC does not provide are skipped, and other sensors are hidden from the overlay but still monitored. On a PC with several GPUs it uses the one already on your overlay, or otherwise the one with the most sensors. Text size, font and position stay as set in RTSS. Your previous settings are backed up first.

**To undo it**, run setup again and click **Restore previous overlay**. This brings back the colors, order, visible stats and Base FPS placement you had before the style was first applied. Settings you changed since, such as hotkeys or startup, are kept. The button appears only after the style has been applied and needs the backup folder to still be there.

## Frame generation support

| Technology | How BaseFPS gets the number | Requirements |
| --- | --- | --- |
| AMD FSR Frame Generation | Counts original frame markers when it sees FSR generated frames. | An integration that emits PresentMon frame types. AMD documents [frame type reporting](https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/blob/main/Kits/FidelityFX/docs/techniques/frame-interpolation-swap-chain.md#frame-type-reporting) for the FSR 4.0.0 swapchain on DirectX 12. Older versions and Vulkan may lack these markers. |
| Intel XeSS Frame Generation (XeFG) | Counts original frame markers when it sees XeFG generated frames. | The game must emit application-level [PresentMon frame types](https://github.com/GameTechDev/PresentMon/blob/main/PresentData/ETW/Intel_PresentMon.h). Driver-only flip events are unsupported. |
| NVIDIA frame IDs | Measures the rate of distinct frame IDs when several consecutive groups of presentations share IDs and total FPS is substantially higher. | The game or runtime must provide [PCL out-of-band present markers](https://github.com/GameTechDev/PresentMon/blob/main/PresentData/ETW/Nvidia_PCL.h) with consistent IDs. This can work even when RTSS reports no Reflex timings. |
| Any frame generator in a game with Reflex data | **Measured.** Counts how often the simulation-start timestamp in the RTSS Reflex report changes. Generated frames run no simulation, so it changes once per real frame. | RTSS must receive fresh Reflex reports, which needs an NVIDIA GPU. No administrator rights needed. |
| Any frame generator in a game that emits PCL present markers | **Measured.** Counts the distinct frame IDs the game marks as presented. | The game must emit ordinary PCL present markers, for example through NVIDIA Streamline. Intended for AMD and Intel GPUs too, but not yet verified on any GPU. |
| Any frame generator in a game using Intel XeLL | **Measured.** Counts the per-frame simulation or present events XeLL reports through the Intel-PresentMon provider. | XeLL must be active and Afterburner must run as administrator. Not tied to one GPU brand by design. |
| Last resort | **Estimated** from recent GPU frame times. | Used only when nothing above counted frames. Unreliable when the CPU or frame generator affects GPU timings. |

### What has been verified

| Case | Status |
| --- | --- |
| Marvel Rivals, FSR frame generation, RTX 5070 Ti | Verified live on 2026-12-31. 128 to 158 base against 255 to 317 total, a steady 2.0x. The FSR library in the game (1.0.1.41314) has no frame type reporting, so the marker method cannot work there. |
| Marvel Rivals, FSR frame generation, Reflex Off, On and On + Boost | Reported working by the user on the same PC |
| Marvel Rivals, FSR frame generation, Intel XeLL | Reported working by the user on the same PC after XeLL events were added |
| Marvel Rivals, frame generation off, Reflex on | Verified live on 2026-12-31. 227 to 235 counted against 236 to 239 total, and Base FPS stays hidden |
| Other games with frame generation off | Simulated only |
| Marvel Rivals, XeSS frame generation | Reported working by the user on the same PC. Readings were not captured. |
| 007 First Light, DLSS frame generation, RTX 5070 Ti | Measured live on 2026-12-31. 53 base against 158 total, about 3x. |
| DLSS frame generation in other games and at other multipliers | Simulated only at 2x to 6x with the timestamp count |
| AMD and Intel GPUs | Not tested. Reflex timestamps are unavailable, so these depend on the marker methods. |
| NVIDIA Smooth Motion | Not tested. Works only if RTSS counts the generated frames in the total and the game provides Reflex data. |
| AMD Fluid Motion Frames (AFMF) | Not supported. The driver adds frames after the point RTSS counts, so the total already is the base rate and nothing is shown. |

FSR frame generation without frame markers, Reflex reports or PCL markers leaves no usable signal, and BaseFPS stays blank.

### Multiplier and quality sensors

Two extra sensors are listed in Afterburner's Monitoring tab and are off by default. **Frame gen multiplier** is total divided by base FPS, calculated from the live readings. **Base FPS quality** is 2 when the value is a count of real frames and 1 when it is an estimate. All three are blank when frame generation is off.

### Why PresentMon's Presented and Displayed values can match

Frame generators such as FSR present their generated frames through the application's own swapchain. PresentMon then counts those frames as both presented and displayed, so neither value is the base rate.

**Do I need Reflex?** The AMD and Intel marker paths work without it. The Reflex setting alone cannot guarantee timing data. Upscaling and frame generation are separate settings. Selecting FSR or XeSS for upscaling does not say which technology generates frames. Driver-level AMD Fluid Motion Frames (AFMF) is outside the current marker support.

BaseFPS uses the foreground process reported by RTSS. It subscribes to Intel-PresentMon and NVIDIA PCL through Event Tracing for Windows (ETW), filters by process ID and measures frame intervals over roughly one second. Explicit frame types take priority, followed by repeated frame IDs, the Reflex timestamp count, game present markers and the GPU timing estimate. If a count shows no gap from the total, frame generation is treated as off and the estimate is ignored. While timestamps are arriving, the plugin checks RTSS shared memory about once per millisecond and leaves out intervals where a late check could have hidden a frame. A pause, process change or stale data clears the corresponding reading. The plugin does not assume a multiplier, install a service, launch PresentMon, read game logs or save trace files.

**Permissions.** Afterburner needs permission to start a [real-time ETW session](https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-starttracew). An elevated Afterburner process normally has this permission. Without access, BaseFPS continues with the Reflex timestamp count and estimate. Setup does not change account permissions. If Afterburner crashes, Windows can keep the old tracing session open. BaseFPS closes that leftover session the next time it starts.

Allow a few seconds of steady gameplay. Compatibility depends on which frame data the game, graphics driver and RTSS provide. A working total FPS counter alone cannot identify the original frames. BaseFPS stays blank if it cannot distinguish them. Timing estimates can miss frame generation or misidentify a timing gap.

If the value stays blank, check that RTSS is running, that the game supplies compatible timing data and that **Base FPS** is enabled in Monitoring. If a custom layout already draws this value, use Custom with **Show in Afterburner OSD** unchecked to avoid duplicates.

## Files and recovery

All paths below are relative to the MSI Afterburner installation folder.

- The plugin and its display settings are in `Plugins\Monitoring\BaseFPS.dll` and `Plugins\Monitoring\BaseFPS.cfg`.
- Setup updates `Profiles\MSIAfterburner.cfg`. Before making changes, it saves the existing profile and any previous plugin files under `Profiles\BaseFPS Backups` in a dated folder.
- To remove BaseFPS, run setup again and click **Uninstall** at the top right. It backs up your settings, removes the plugin and its Base FPS entry, and restarts Afterburner if it was open. The rest of your overlay stays as it is. If you applied the optional overlay style and want your old overlay back, use **Restore previous overlay** first. Afterburner and RTSS are not uninstalled, the backup folder is kept, and so is the sign-in option if you turned it on.
- To restore a previous configuration, exit Afterburner, keep a copy of the current files and copy the desired backup files back to their original locations. Restoring a whole profile also reverts any later settings changes.

## Build from the source ZIP

Use an x86 Visual Studio Developer Command Prompt with MSVC C++17, the Windows SDK and the .NET Framework C# compiler installed. The build reads headers from the Afterburner and RTSS `SDK\Include` folders under Program Files (x86). For other locations set `AB_SDK` and `RTSS_SDK` to the corresponding include directories. Third-party SDK headers are not bundled.

Run `build.cmd` to compile the 32-bit plugin and setup tool and run the synthetic timing, loading, layout and installation tests. Outputs go to `out`. Building does not install the plugin.

The tests replay identical timing data under different application names, foreground processes and RTSS graphics API flags. They check that the same input gives the same result and that switching processes clears old samples. These are simulated inputs. Actual games can expose different data, and native FSR and XeFG marker support still needs in-game validation.

For an optional Windows tracing test, run `out\MarkerTests.exe --live` in an elevated prompt. It sends synthetic XeFG and FSR frames with a separate test provider, compares the measured FPS against the emission rate, and checks that the value clears when generation stops. It also ends a process in the middle of tracing and checks that the abandoned session is recovered. This test does not require a game.

To check a running game, run `out\LiveTests.exe 15`. It prints the total, counted and estimated rates twice a second without installing anything.
