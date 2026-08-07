# NERO PICO 4 Ultra Unity Client

This folder is a separate Unity Android project. It reads the right PICO
controller's 6DoF pose and sends relative pose messages to the NERO WebSocket
gateway. It contains no robot-control code.

The repository embeds the official PICO Unity Integration SDK 3.4.0 as the
local package `Packages/com.unity.xr.picoxr`. Unity resolves that package from
`Packages/manifest.json`; no SDK download is needed on the build machine.

## Required external tools

The current development machine does not have Unity, Android SDK/ADB, or Java,
so an APK cannot be compiled locally. Install Unity 2022.3 LTS with Android
Build Support, Android SDK & NDK Tools, and OpenJDK. In the Unity Editor, run
the PICO project validation and configure the PICO loader/XR settings for PICO
4 Ultra before the first cloud build.

Official reference:
https://developer.picoxr.com/document/unity/pico-interaction-sample/

## Build

1. Open this folder as a Unity project.
2. Import and configure the PICO Unity Integration SDK.
3. Open `Assets/Scenes/PicoTeleop.unity` and confirm the host is the PC LAN IP.
4. Select `NERO > Build PICO APK`. The script selects Android, ARM64, package
   `com.nero.picoteleop`, and writes `Builds/NeroPicoTeleop.apk`.
5. Enable Developer Mode and USB debugging on the headset, then install:

```powershell
adb install -r .\Builds\NeroPicoTeleop.apk
```

## Runtime

1. On the PC console select PICO as the input source and choose Shadow or
   Hardware as the execution mode. Start the session.
2. Launch the APK. It connects to `ws://192.168.3.7:8768` and sends:
   `{"type":"pair","code":"1111"}`.
3. The server returns the Session ID automatically. The headset never asks
   the operator to type a Session ID.
4. Hold the right controller Grip button to engage the clutch and move the
   controller. Pose packets are sent at about 60 Hz.
5. Release Grip to send `clutch_release`.

The PC and headset must be on the same LAN. Windows Firewall must allow TCP
8768 on the Private network profile. The HTTP control page remains localhost
only.

## Safety

Test PICO input with Shadow execution first. Confirm axis directions and
tracking validity before using Hardware execution. Do not use PICO Hardware
until the NERO mapping has been checked and `mapping_verified` is true.
