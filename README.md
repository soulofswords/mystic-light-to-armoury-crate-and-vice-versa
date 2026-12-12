# Mystic Light to Armoury Crate and Vice Versa

[Download v1.2.0 for Windows](https://github.com/soulofswords/mystic-light-to-armoury-crate-and-vice-versa/releases/download/v1.2.0/Mystic-Light-Armoury-Crate-v1.2.0.zip) · [Release notes](https://github.com/soulofswords/mystic-light-to-armoury-crate-and-vice-versa/releases/tag/v1.2.0)

Choose one app as the source. The bridge watches its saved lighting effect and drives compatible hardware from the other brand. Keep the console open. Quit before switching direction. This does not add hardware tiles or change the effect picker in the receiving app.

## Setup

Use Windows 10 or 11, .NET Framework 4.8, MSI Center with Mystic Light, and Armoury Crate with Aura Sync. Confirm each app recognizes its hardware. Download the ZIP above and choose **Extract All**. Keep the launchers and bin folder together. The bridge executables are unsigned.

### MSI Center controls ASUS lighting

1. Open **Start MSI to ASUS.bat** for ASUS graphics cards or **MSI Center to All Aura.bat** for all writable Aura devices, including compatible third-party lights.
2. In Mystic Light, select the motherboard and **Select All**, choose an LED Style, then click **Apply**. Allow up to a minute for the first scan. A SONiX memory warning can appear before a successful GPU scan.
3. Change styles and click **Apply** again. Type **q** and press Enter to release control.

The MS-7C91 board supplies the effect, speed and brightness through its PCH settings. The bridge renders the pattern locally. Other MSI boards fall back to color. Different clocks and LED layouts can produce different phases and timing.

### Armoury Crate controls MSI lighting

1. Download [MSI's Mystic Light SDK](https://www.msi.com/Landing/mystic-light-rgb-gaming-pc/download). Copy **MysticLight_SDK.dll** from the x86 build (version 1.0.0.8) to **bin\x86\CrossBrand** next to CrossBrand.exe. The vendor DLL is separate. The bridge checks the tested DLL's SHA-256 before use.
2. In Armoury Crate → Lighting & Aura Sync → Sync devices, check the source device. Choose an effect under **Aura Effects**. Use **Single** for color effects. **Check Aura Color.bat** reports the detected effect and color when available.
3. Run **List MSI Devices.bat**. MSI discovery and writes request Windows administrator approval. On the test system, ordinary user access timed out. No registry permission change or reboot override is needed.
4. Run **Armoury Crate to All MSI.bat** for all listed devices or **Armoury Crate to MSI GPU.bat** for graphics cards only. Approve the prompt for the trusted local build. In the new console look for a Sent message or accepted zones. Press **R** to rescan or **Q** to quit. Reapply the desired profile in Mystic Light after quitting if needed.

## Effect support

| Source | Destination | Verification |
|---|---|---|
| Mystic Light Rainbow, Breathing, Steady | Aura zone animations or steady color | Tested on an ASUS TUF RTX 3080 |
| Mystic Light Off, Meteor, Stack, Flashing, Double Flashing, Lightning, Random, Color Ring, Planetary, Double Meteor, Energy, rainbow flashes | Generated patterns, Off sets black | Approximations, limited by zone layout |
| Aura Static, Breathing, Rainbow, Dark | MSI NoAnimation, Breathing, Rainbow, Off | All five zones accepted each effect on a MAG B550 Tomahawk Max WiFi |
| Aura Strobing, Color Cycle, Starry Night | MSI Flashing, Color Shift or Rainbow, Random or Meteor | Depends on the device's advertised styles. Physical results unverified |

An MSI graphics card with an ASUS motherboard still needs hardware testing. When the only matching MSI device is a motherboard supporting Direct All Sync, the bridge sends Static, Breathing, Rainbow, Color Cycle and Off in batches. It uses the speed from the Aura script when available. Press Q to return to a native MSI effect on exit. Other devices, mixed targets and failed batch writes use native per-zone commands, which can take longer.

After startup, the bridge checks for changes roughly every 33–40 ms plus any extra time spent waiting for hardware. On the test board, two Breathing switches took 60 and 62 ms from the saved Aura settings to MSI batch acceptance. These measurements exclude time before the settings were saved and any delay before the LEDs respond. The first ASUS scan can still take up to a minute. Restart the bridge after changing hardware. A zone may retry after a transient rejection. The bridge cannot reproduce music, live temperature, screen-reactive effects, custom layers or exact gradients. Unsupported modes may leave the last effect active or use a saved color. Avoid flashing effects if sensitive to flashing lights.

## Development

Run **build_csc.bat** and **build_cross.bat** with Visual Studio 2022 Build Tools and the .NET Framework 4.8 targeting pack in their default locations. Run **regression.bat** for simulated device checks. The build targets x86.

Mode 1 in the original console drives the ASUS GPU. Interactive mode 2 hands off to CrossBrand for MSI_MB. The legacy manual motherboard commands use a separate RouterAPI path that failed login on the test system. Use the cross-brand launchers above for effect sync.

MIT license for the bridge. Vendor software and SDKs are separate.
