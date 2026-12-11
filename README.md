# Handshake Stabilizer V3

[Leer en Español](README_ES.md) · [Latest Releases](https://github.com/Oakstream-art/Handshake-Stabilizer/releases)

**Handshake Stabilizer** is a free, open-source Windows accessibility tool that smooths out hand tremors in real time—helping people with neurological or physical tremors use Windows, draw/edit (e.g., Photoshop), and play **offline single-player games**.

- **100% Local & Private:** No internet required, no telemetry, no account needed.
- **Portable USB-Ready:** Just one lightweight `.exe` (`~109 KB`)—no installer.
- **Older PC Friendly:** Uses `< 0.2%` CPU and `< 0.05 ms` latency.

![Handshake Stabilizer V3 — Raw Hand Tremor (Red) vs. Stabilized Output (Green)](assets/preview.png)

[▶ Watch Demo Video (MP4)](assets/demo.mp4)

> **⚠️ Important Disclaimer (Anti-Cheat & Online Games):**  
> This app is an accessibility tool made for **Windows Desktop and offline / single-player games**. Because it intercepts mouse input (especially in **Gaming (Interception Driver)** mode), online multiplayer anti-cheats may flag it as a cheat and ban your account. **Any use in online games is strictly at your own risk.**

---

## Quick Start (3 Steps)

1. Download the latest `HandshakeStabilizer.exe` from [GitHub Releases](https://github.com/Oakstream-art/Handshake-Stabilizer/releases) (or build from source) and double-click it.
2. Click **Auto-Calibrate (6 steps)** and follow the on-screen circles, **or** adjust the 3 simple sliders:
   - **Overall Stabilization Strength** — How much tremor to remove.
   - **Responsiveness & Smoothness** — How fast the cursor reacts to quick moves.
   - **Click-Hold Stability** — Extra steadiness while holding Left or Right click.
3. Press **`F8`** anytime (even inside a game) to turn stabilization **ON / OFF**.
4. Click **Updates** in the top bar (or tray menu) anytime to check for new versions on GitHub.

### Upgrading from V2 (Keeping Your Settings & Learned Model)
Copy **`settings.json`** and **`user_model.json`** from your V2 folder into the same folder as V3's `HandshakeStabilizer.exe`. All your sliders, profiles, and learned tremor frequencies carry over automatically.

### Reading the Canvas
- **Red line:** Raw hand movement (no click held)
- **Blue line:** Raw hand movement while holding a click
- **Green line:** Smoothed output

---

## Desktop & Gaming Modes

- **Desktop & Apps:** Best for Windows, browsing, Photoshop, and 2D/cursor games.
- **Gaming 3D (Windows Hook):** For standard 3D games (turn **OFF** *Raw Input* in the game's settings if available).
- **Gaming (Interception Driver):** For offline 3D games that ignore Windows hooks.
  > **Note:** Third-party driver binaries (`interception.dll` / `install-interception.exe`) are **NOT included** in this repository. Download them directly from the original author:
  1. Download `Interception.zip` from [oblitum/Interception Releases](https://github.com/oblitum/Interception/releases).
  2. Run `install-interception.exe /install` as **Administrator**, then **restart Windows**.
  3. Copy `library\x64\interception.dll` into the same folder as `HandshakeStabilizer.exe`.

*(Remove anytime with `install-interception.exe /uninstall` + restart.)*

---

<details>
<summary><strong>Advanced Sliders & Smart Features (Click to expand)</strong></summary>

### V3 Smart Features (Enabled by Default)
- **Real-Time Auto-Adapt:** Ramps smoothing up automatically when shaking starts, while keeping a light protective floor when calm.
- **Frequency Cancellation (WFLC):** Tracks your X/Y shake frequency (Hz) and cancels the wave without lagging smooth curves.
- **Continuous Auto-Learning (`user_model.json`):** Quietly learns your long-term tremor profile in `< 4 KB` (ignoring idle time and clean sweeps). Use **Freeze model** / **Reset model** anytime.

### Advanced Mode Sliders
| Setting | What it does |
| :--- | :--- |
| **Left/Right Stability (`MinCutoff X`)** | Lower = calmer horizontal shaking. |
| **Up/Down Stability (`MinCutoff Y`)** | Lower = calmer vertical shaking. |
| **Speed Responsiveness (`Beta`)** | Higher = faster reaction on quick moves. |
| **Slow Movement Precision** | Reduces lag when creeping slowly onto small buttons. |
| **Calm-Moment Minimum Smoothing** | Keeps gentle smoothing even when calm to prevent finger-tension slips. |
| **Left/Right & Up/Down Deadzones** | Elliptical radius (px) that ignores small shakes without creating square corners. |
| **Left-Click / Right-Click Hold Boost** | Separate extra smoothing while holding Left or Right click. |
| **Click-Hold Deadzone / Freeze / Breakout** | Prevents the cursor from jerking off-target at the moment you press a click. |
| **Relative 3D Aim Sensitivity** | Turn speed multiplier in 3D Gaming modes. |

</details>

---

## Build from Source

Requires only Windows and the built-in .NET Framework 4.x compiler (no Visual Studio needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Credits & License

- **License:** [MIT License](LICENSE)
- **1€ Filter:** Casiez, G., Roussel, N., & Vogel, D. (CHI 2012)
- **WFLC Tremor Cancellation:** Riviere, C. N., Rader, R. S., & Thakor, N. V. (IEEE 1998)
- **Optional External Driver:** [oblitum/Interception](https://github.com/oblitum/Interception) by Francisco Lopes (third-party project, downloaded separately)
