# Mystic Light to Armoury Crate and Vice Versa

[Download v1.5.0 for Windows](https://github.com/soulofswords/mystic-light-to-armoury-crate-and-vice-versa/releases/download/v1.5.0/Mystic-Light-Armoury-Crate-v1.5.0.zip) · [Release notes](https://github.com/soulofswords/mystic-light-to-armoury-crate-and-vice-versa/releases/tag/v1.5.0)

Choose one app as the source. The bridge watches its saved lighting effect and drives compatible hardware from the other brand. It runs in the Windows notification area. This does not add hardware tiles or change the effect picker in the receiving app.

## Setup

Use Windows 10 or 11, .NET Framework 4.8, MSI Center with Mystic Light, and ASUS Aura Sync. Confirm each app recognizes its hardware after setup. Download the ZIP above and choose **Extract All**. Keep the launchers and bin folder together. The bridge executables are unsigned.

### ASUS Aura setup

The bridge checks for the [ASUS Lighting Service and 32-bit Aura SDK](https://www.asus.com/microsite/aurareadydevportal/installation.html). If the SDK is missing and the verified ASUS SDK 3.08.01 installer is cached, approve the repair. Otherwise the bridge offers to download, verify and launch the official [Armoury Crate installer](https://www.asus.com/campaign/aura/us/download.php). Accept the Windows permission prompt and choose Armoury Crate with Aura Sync if ASUS asks. Device components, license terms and restarts are handled by ASUS. When setup finishes, the bridge checks both components again. Choose **Restart sync** after a reboot or if ASUS completes in a separate window.

This revised v1.5.0 keeps the existing version number. If you installed the original v1.5.0, exit the tray app and extract the revised ZIP over the old folder once. The automatic updater only offers higher version numbers.

### Background sync and sign-in

1. Exit any older bridge. Open **RGB Bridge.exe**. Look for a rainbow ring next to the clock or under **Show hidden icons**. The first launch uses MSI → ASUS GPU.
2. Right-click the ring to see the connection status or change direction. The bridge remembers your choice. Switching waits for the previous worker to release the lights. Initial discovery can take a minute.
3. Check **Start at sign-in** to start automatically for your Windows account. The option defaults to off. Reverse sync still prompts for administrator approval. If Windows disables startup, check Startup apps in Windows Settings.
4. Choose **Restart sync** after changing devices, or **Exit and release lights** to stop. Closing a terminal has no effect. Ending the bridge itself stops synchronization. Exit leaves the sign-in choice intact.

Before moving or removing the folder, uncheck **Start at sign-in**, then exit. Re-enable it if you move the app to a new folder. The sign-in option uses the current user's Run entry named MysticAuraBridge. No Windows service is installed.

### Updating the bridge

Starting with v1.4.0, the tray app checks the public GitHub repository for the latest stable release about 30 seconds after launch and daily while running. If the check fails, it retries in an hour. Right-click the rainbow ring and choose **Check for updates** to check immediately.

When a newer release is available, choose **Update to v…**. This downloads the Windows ZIP, verifies its SHA-256 against GitHub’s release metadata, replaces the bridge files and restarts sync. Keep the folder writable. Your mode, sign-in preference and MSI SDK stay in place. Reverse sync may ask for administrator approval again. An interrupted download leaves the running version in place. If file replacement fails the bridge attempts to restore the old files.

**Upgrading from v1.3.0 or earlier** requires one manual download because those versions have no updater. Exit the old tray app, extract the ZIP, copy the contents of its versioned folder over your existing bridge folder and open **RGB Bridge.exe**. Keep the original folder path to preserve sign-in startup.

### MSI Center controls ASUS lighting

1. Open **Start MSI to ASUS.bat** for ASUS graphics cards or **MSI Center to All Aura.bat** for all writable Aura devices, including compatible third-party lights.
2. In Mystic Light, select the motherboard and **Select All**, choose an LED Style, then click **Apply**. Allow up to a minute for the first scan.
3. Change styles and click **Apply** again. If the bridge is already running, switch modes from the tray menu.

The MS-7C91 board supplies the effect, speed and brightness through its PCH settings. The bridge renders the pattern locally. Other MSI boards fall back to color. Different clocks and LED layouts can produce different phases and timing.

### Armoury Crate controls MSI lighting

1. Choose an Aura → MSI target from the tray or run **List MSI Devices.bat**. On first use, the bridge automatically downloads [MSI's Mystic Light SDK](https://www.msi.com/Landing/mystic-light-rgb-gaming-pc/download) and installs only the verified x86 DLL (1.0.0.8) in **bin\x86\CrossBrand**. Keep the extracted folder writable. Future runs reuse the file offline.
2. In Armoury Crate → Lighting & Aura Sync → Sync devices, check the source device. Choose an effect under **Aura Effects**. Use **Single** for color effects. **Check Aura Color.bat** reports the detected effect and color when available.
3. MSI discovery and writes request Windows administrator approval. On the test system, ordinary user access timed out. No registry permission change or reboot override is needed.
4. Run **Armoury Crate to All MSI.bat** for all listed devices or **Armoury Crate to MSI GPU.bat** for graphics cards only. Approve the prompt for the trusted local build. Look for **Syncing** in the tray menu. Reapply the desired profile in Mystic Light after quitting if needed.

If setup fails, check your connection and select the MSI target again. A different DLL is never overwritten. Move an unrecognized DLL out of the folder before retrying. If MSI changes the package, check for a bridge update. MSI → ASUS operation does not require this SDK.

## Effect support

| Source | Destination | Verification |
|---|---|---|
| Mystic Light Rainbow, Breathing, Steady | Aura zone animations or steady color | Tested on an ASUS TUF RTX 3080 |
| Mystic Light Off, Meteor, Stack, Flashing, Double Flashing, Lightning, Random, Color Ring, Planetary, Double Meteor, Energy, rainbow flashes | Generated patterns, Off sets black | Approximations, limited by zone layout |
| Aura Static, Breathing, Rainbow, Dark | MSI NoAnimation, Breathing, Rainbow, Off | All five zones accepted each effect on a MAG B550 Tomahawk Max WiFi |
| Aura Strobing, Color Cycle, Starry Night | MSI Flashing, Color Shift or Rainbow, Random or Meteor | Depends on the device's advertised styles. Physical results unverified |

An MSI graphics card with an ASUS motherboard still needs hardware testing. When the only matching MSI device is a motherboard supporting Direct All Sync, the bridge sends Static, Breathing, Rainbow, Color Cycle and Off in batches. It uses the speed from the Aura script when available. Use Exit and release lights to return to a native MSI effect on exit. Other devices, mixed targets and failed batch writes use native per-zone commands, which can take longer.

After startup, the bridge checks for changes roughly every 33–40 ms plus any extra time spent waiting for hardware. On the test board, two Breathing switches took 60 and 62 ms from the saved Aura settings to MSI batch acceptance. These measurements exclude time before the settings were saved and any delay before the LEDs respond. The first ASUS scan can still take up to a minute. Restart the bridge after changing hardware. A zone may retry after a transient rejection. The bridge cannot reproduce music, live temperature, screen-reactive effects, custom layers or exact gradients. Unsupported modes may leave the last effect active or use a saved color. Avoid flashing effects if sensitive to flashing lights.

## Development

Run **build_csc.bat** and **build_cross.bat** with Visual Studio 2022 Build Tools and the .NET Framework 4.8 targeting pack in their default locations. Run **regression.bat** for simulated device checks. The build targets x86.

For console diagnostics, exit the tray app and run `bin\x86\Release\MSI_ASUS_RGB_Bridge.exe -d 1` or `bin\x86\CrossBrand\CrossBrand.exe all`. Mode 1 in the original console drives the ASUS GPU. Interactive mode 2 hands off to CrossBrand for MSI_MB. The legacy manual motherboard commands use a separate RouterAPI path that failed login on the test system. Use the cross-brand launchers above for effect sync.

MIT license for the bridge. Vendor software and SDKs are separate.
