# Mystic Light to Armoury Crate and Vice Versa

A Windows RGB bridge for MSI Mystic Light and ASUS Aura Sync. Keep the bridge running while changing effects in the source app.

**Tested hardware** — An MSI MAG B550 Tomahawk Max WiFi (MS-7C91) successfully controlled Steady and Rainbow on an ASUS TUF RTX 3080 with four lighting zones.

**Reverse sync test** — The bridge read RGB(51, 102, 255) from Armoury Crate. With the MSI SDK flag enabled, the GPU and all-device launchers both reported MSI discovery error `-2`. The original mode 2 returned `API_ERROR` during login. No MSI lighting write was confirmed. The test system has an MSI motherboard and ASUS GPU. An ASUS motherboard with an MSI GPU still needs hardware testing.

## Download and run on Windows

[Download the Windows ZIP](https://github.com/soulofswords/mystic-light-to-armoury-crate-and-vice-versa/releases/download/v1.0.0/Mystic-Light-Armoury-Crate-v1.0.0.zip) · [Release notes](https://github.com/soulofswords/mystic-light-to-armoury-crate-and-vice-versa/releases/tag/v1.0.0)

1. Use Windows 10 or 11 with .NET Framework 4.8. Install MSI Center with Mystic Light and ASUS Armoury Crate with Aura Sync. Check that each app recognizes its own hardware.
2. Download the Windows ZIP above and choose **Extract All**. Keep the launchers and the `bin` folder together. The ZIP includes unsigned x86 executables and requires no compiler.
3. For an MSI motherboard and ASUS graphics card, double-click **Start MSI to ASUS.bat**. In MSI Center → Mystic Light, select the motherboard and choose **Steady** or **Rainbow**, then **Apply**.
4. Allow 30–60 seconds for Aura discovery. Look for the GPU zone count. A SONiX DDR warning can appear during a successful GPU scan.
5. Leave the console open while syncing. Type **q** and press **Enter** to release the GPU. Quit before switching directions. To target every writable Aura device, use **MSI Center to All Aura.bat** instead.

### Trying the reverse direction

This direction supports a single static source color. Successful MSI lighting writes are unverified.

1. In Armoury Crate → Lighting & Aura Sync → Sync devices, check the ASUS source. Choose **Aura Effects → Static → Single**. Run **Check Aura Color.bat** to check the saved RGB value.
2. Obtain the [Mystic Light SDK from MSI](https://www.msi.com/Landing/mystic-light-rgb-gaming-pc/download). Place the x86 `MysticLight_SDK.dll` beside `CrossBrand.exe` in `bin\x86\CrossBrand`. The vendor DLL is distributed separately by MSI.
3. MSI writes require SDK access. If your MSI Center version lacks that option or device discovery stalls, reverse sync may be unavailable. The option to overwrite third-party software after reboot is a separate setting.
4. Run **List MSI Devices.bat**. If it lists your target, run **Armoury Crate to MSI GPU.bat** or **Armoury Crate to All MSI.bat**. Check for accepted zones and confirm the physical lights change. A source RGB reading alone only verifies the input.


## Build from source

1. Install MSI Center with Mystic Light, Armoury Crate with Aura Sync, and Visual Studio 2022 Build Tools with the .NET Framework 4.8 targeting pack. The build scripts use the default Build Tools installation path.
2. Run `build_csc.bat` for the GPU bridge and `build_cross.bat` for the additional launchers.
3. Open **Start MSI to ASUS.bat**, select **Rainbow** or **Steady** in Mystic Light, and click **Apply**. Allow up to a minute for discovery.
4. Type `q` and press Enter to release control before switching launchers.

## Cross-brand launchers

Run only one bridge at a time. Press Q in CrossBrand or type q and Enter in the original bridge before switching. These launchers mirror a saved color or supported Rainbow effect while running. They do not create device tiles in vendor apps.

| Launcher | Source | Destination |
|---|---|---|
| MSI Center to All Aura.bat | Mystic Light motherboard Rainbow or Steady | All writable Aura SDK devices, including compatible third-party hardware |
| Armoury Crate to MSI GPU.bat | Aura Sync Static, Single | Mystic Light GPU or VGA types |
| Armoury Crate to All MSI.bat | Same | All devices exposed by the MSI SDK |
| Check Aura Color.bat | Saved Aura script | Prints RGB without writing |
| List MSI Devices.bat | Mystic Light SDK | Prints types and zone counts |

For Armoury Crate, check the source device in Lighting & Aura Sync → Sync devices. Select Aura Effects → Static → Single. The bridge reads LightingService's saved LastScript.xml. This format may differ between versions. If the source stops being readable, the last applied color can remain. MSI writes need compatible MSI Center and Mystic Light versions and third-party control. Error -3 means MSI's SDK could not find a supported MSI application. A device with a different type identifier can be selected with `bin\x86\CrossBrand\CrossBrand.exe type:ID` using the exact ID from List MSI Devices.

Press R to reapply after connecting hardware. Only the MSI to Aura direction supports Rainbow. The Aura SDK can take up to a minute to scan. The device list depends on installed lighting services and hardware support.

Build with `build_cross.bat`. For MSI writes place the signed x86 MysticLight_SDK.dll from [MSI's development kit](https://www.msi.com/Landing/mystic-light-rgb-gaming-pc/download) next to CrossBrand.exe in bin\x86\CrossBrand. The original GPU-only launcher remains available.

## MSI motherboard to ASUS GPU

Double-click **Start MSI to ASUS.bat**. In MSI Center, open Mystic Light, select the motherboard, choose Rainbow or Steady and click Apply. Keep the bridge open. Allow 30–60 seconds for Aura discovery. A SONiX DDR error can appear during discovery even when the GPU works. Look for the GPU zone count and the ASUS color. Type `q` and press Enter to release the GPU.

Mode 1 reads the saved motherboard setting and only writes to the GPU during automatic sync. Leave the MSI SDK toggle unchanged for this use. On the MS-7C91 board the bridge recognizes Rainbow from the PCH setting and generates a continuous hue sweep across the available GPU zones. The speed levels use 12, 6 and 3 seconds per cycle. Brightness scales with the saved level. The motherboard and GPU have independent clocks and can show different colors at the same instant. A manual `c` command in mode 1 attempts writes to both controllers.

## Modes

Start the exe and press a number (or pass `-d N`):

| Key | Mode | What happens |
|-----|------|--------------|
| 1 | MSI -> ASUS | Board colour is the source, GPU follows it |
| 2 | ASUS -> MSI | GPU colour is the source, board follows it |
| 3 | MSI only | No mirroring; `c <RRGGBB>` sends colours to the board only |
| 4 | ASUS only | No mirroring; `c <RRGGBB>` sends colours to the GPU only |

You can switch mode at any time by typing `1`, `2`, `3` or `4` at the prompt.

## Requirements

- Windows 10/11, .NET Framework 4.8
- ASUS Armoury Crate installed with the Aura SDK (the bridge talks to `aura.sdk.1` over COM)
- MSI Center with Mystic Light installed
- Only motherboard writes require MSI third-party control. Automatic mode 1 works with this off.

Check the MSI side at any time:

```
MSI_ASUS_RGB_Bridge.exe --test-msi
```

## Build

```batch
build_csc.bat
```

Output: `bin\x86\Release\MSI_ASUS_RGB_Bridge.exe` (must stay x86: the MSI router is an x86 assembly).

## Usage

```
MSI_ASUS_RGB_Bridge.exe           ask which mode to use
MSI_ASUS_RGB_Bridge.exe -d 2      start straight in mode 2
MSI_ASUS_RGB_Bridge.exe -d 1 -i 200
MSI_ASUS_RGB_Bridge.exe --setrgb FF0000 -d 4    send one colour and exit
MSI_ASUS_RGB_Bridge.exe --test-msi              report MSI link + SDK toggle
```

Options: `-d <1|2|3|4>` mode, `-i <ms>` poll interval (default 500).

At the prompt:

```
1 2 3 4      switch mode
c <RRGGBB>   send a colour (mode 1/2: both sides, mode 3: board, mode 4: GPU)
s            show mode and last colour sent
h            help
q            quit
```

## How it reads each side

- **GPU colour** comes from the Aura SDK: every light of the GPU device is read and the brightest one is used
  (so a zone that is switched off does not send the board to black).
- **Board colour** comes from the PCH entry in MSI Center's LED SettingData registry value, with Profile_v2.txt as fallback.
  `C:\MSI\MSI Center\Mystic Light\Profile\Profile_v2.txt`, which holds the last colour set in the Mystic Light UI.
- For static colors only a *change* is pushed to the other side, so the two ends cannot chase each other.
  Mode 2 additionally waits for a colour to hold for two polls, so an animated GPU effect does not make the board strobe.

## Known limits

- Other animations fall back to the saved color. The Rainbow style number is specific to the tested MSI board.
- MSI writes need the third-party control toggle; without it the bridge reports the refusal instead of pretending to work.
- The Aura SDK's first device scan takes about 30 seconds at startup (its own DRAM/SONiX probe times out).
  Polling after that is fast.
- On exit the bridge releases lighting control so Armoury Crate takes its own effect back.

## Tests

Run `regression.bat` to test with simulated Aura lights and MSI settings. The separate `--test-msi` command attempts to set the board to white if MSI writes are enabled.

## Project layout

```
Program.cs           menu, prompt, argument parsing
SyncCoordinator.cs   the four modes and the polling loop
AsusAuraSDK.cs       Aura SDK COM wrapper (read + write)
MsiMysticLight.cs    MSI RouterAPI wrapper (write) + profile reader (colour)
BridgeEngine.cs      unused leftovers
```

## License

MIT - see LICENSE.
