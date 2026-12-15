# Space Explorer

A short VR experience for the Meta Quest. You set up in an orbit lobby and land on a grim red planet with Mars gravity (3.71 m/s²), but the landing drained the shuttle. To get off the planet you must find three power cells and put them in the power port beside the shuttle door, then push the throttle up and press LAUNCH in the cockpit. One cell lies by a crashed probe to the north, one is traded by Mok in the alien village to the east (set an unbroken bottle down by his feet), and one sits on the altar in the stone circle to the south west, guarded by the red eyed watchers, who chase you when you take it. Zib, near the shuttle, gives hints. On the way you can walk, jump, throw and break bottles, plant flags, chase critters and talk to aliens.

All models are made by a Blender script, and all sounds and the music (one track inside, one outside) are made in code, so the project has no art or audio files besides what the scripts generate.

## What you need

Unity **6000.3.24f1** (Unity 6.3 LTS) installed through Unity Hub, with the **Android Build Support** module (it includes the Android SDK, NDK and OpenJDK). Blender 4.5 is only needed if you want to change the models.

## Run it in the editor (no headset needed)

1. Clone the repository.
2. In Unity Hub choose **Add > Add project from disk** and pick the cloned folder. Open it with 6000.3.24f1. The first open takes a few minutes while Unity downloads the packages.
3. Open `Assets/Scenes/Lobby.unity` and press **Play**.

The **Play with** buttons on the lobby panel pick how you play, and the choice is saved. **Headset** needs a connected headset. **Keyboard + mouse** uses plain first person controls (the table below), which is the easiest way to show the game on a monitor. **XR Simulator** uses Unity's XR Interaction Simulator, which fakes a headset and two controllers so the VR controls (rays, snap turn, teleport, two hand grab) can be shown without a headset; its keys are in its panel at the bottom left of the screen. Without a headset the game starts in keyboard and mouse mode. The panel shows a red warning when a headset is connected but one of the monitor modes is picked. Click the Game view first so it captures the mouse.

| Key | What it does |
|---|---|
| Mouse | Look around |
| W A S D | Walk (hold Shift to run) |
| Space | Jump. Hold it to jump again the moment you land |
| Left click | Click menu buttons, press cockpit buttons, talk to aliens. Hold it to grab and carry things. Everything must be within 3.5 m |
| Release left click | Drop what you are holding |
| Right click | Throw what you are holding |
| N | Open or close the wrist menu (it appears in front of you) |
| Esc | Free the mouse cursor |

Aim with the small plus in the middle of the screen.

Movement works like in Source engine games. Speed builds up and drops off quickly on the ground. In the air you keep your speed and can steer by holding A or D while turning the mouse the same way (air strafing). Jumping again right as you land skips the ground friction, so the speed is kept (bunny hopping).

With a PC VR headset (for example a Quest over Quest Link or Air Link, with the Meta Quest Link app set as the active OpenXR runtime), connect it before pressing Play and the game runs in the headset instead.

## Build and install on a Quest

1. Turn on developer mode for the headset in the Meta Horizon phone app and connect the Quest to the PC with a USB cable. Accept the USB debugging prompt inside the headset.
2. In Unity choose **Space Explorer > Build Quest APK**. The first build takes a while. The result is `Builds/SpaceExplorer.apk`.
3. Install it with **File > Build Profiles > Android > Run Device** set to your Quest and **Build And Run**, or from a terminal with `adb install -r Builds/SpaceExplorer.apk` (adb is in the Android SDK that came with Unity).
4. In the headset open **Library > Unknown Sources > Space Explorer**.

## Build for Windows

Choose **Space Explorer > Build Windows**. The result is `Builds/Windows/SpaceExplorer.exe`. It runs with a PC VR headset through OpenXR, or with the keyboard and mouse controls above when no headset is found.

## Rebuilding the generated content

The models, scenes and prefabs are made by scripts, and the generated files are already in the repository, so you only need this when you change those scripts.

- Models: `blender --background --factory-startup --python Tools/blender/make_models.py` (from the repository root) writes the FBX files into `Assets/Models`. To look at them without Unity, `blender --background --factory-startup --python Tools/blender/preview_models.py -- OUT_DIR alien shuttle` renders three pictures of each named model into OUT_DIR.
- Project settings and samples: **Space Explorer > 1. Setup Project**.
- Scenes and prefabs: **Space Explorer > 2. Build Scenes**. This overwrites the three scenes, so make layout changes in `Assets/Editor/SceneBuilder.cs`, not by hand, or stop using the builder.
- Baked lighting and occlusion culling (optional, slow): **Space Explorer > 3. Bake Lighting and Occlusion**.
