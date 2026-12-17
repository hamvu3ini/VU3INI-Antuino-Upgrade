<p align="center"><img src="docs/logo.png" width="140" alt="VU3INI logo"></p>

<h1 align="center">VU3INI Antuino Upgrade</h1>

<p align="center">New firmware for the HF Signals Antuino antenna analyzer, and a Windows 10/11 app that installs it step by step.<br>
By Sasanka Boruah, VU3INI. Based on <a href="https://github.com/afarhan/antuinov2.1">Antuino v2.1</a> by Ashhar Farhan, VU2ESE.</p>

<p align="center"><a href="../../releases/latest"><b>Download the installer</b></a></p>

> **Before you install:** the firmware has been written to a real Antuino and verified there, but its measurements have so far been tested only on a simulated one. The app makes a full backup first and can put it back. The Nano's bootloader is never changed, so an interrupted install can be repeated. Use it at your own risk. Version 1.0.0 stops with a "Method not found" error after the install, so please use 1.0.1 or later.

![Antuino screens](docs/screenshots/antuino-screens.png)

## What you need

- An Antuino v2 with the graphical screen. The older model with a two-line text display is not supported, and the app refuses it.
- 64-bit Windows 10 or 11 and a USB data cable.
- For the best accuracy, a short for RF IN and 50 and 100 ohm resistors with very short leads.

## Install

1. Download the zip from [Releases](../../releases/latest) and extract it.
2. Run the setup file. It is not code-signed, so Windows SmartScreen may warn you. Click "More info", then "Run anyway".
3. Open the Upgrade page and follow the seven steps. Each one has to pass its checks before the next opens.

Everything is in the zip, including the USB driver. No internet connection is needed.

Choose only the port called USB-SERIAL CH340. Opening a transceiver's port can key its transmitter.

## What changes on the Antuino

- Ham band buttons from 160 m to 70 cm
- SWR to two decimals, from averaged readings
- Calibration at 15 frequencies, with open and short
- The live SWR reading uses the calibration for the tuned frequency. Version 2.1 always used the HF value
- Wide plots on 80, 40 and 30 m are no longer blank
- Readings are corrected for the supply voltage
- A QRM mark when an outside signal disturbs the SWR
- Image rejection in PWR mode from 50 to 150 MHz
- [USB commands](docs/PROTOCOL.md) for your own programs

The Antuino measures the size of a reflection, not its phase, so R, X and Smith charts are still out of reach.

## What the Windows app does

It backs up, installs, calibrates, checks and restores. After the upgrade it also runs sweeps with overlays and CSV files, finds resonance and the 2:1 bandwidth, corrects for coax loss, measures filters, cables and crystals, and draws a beam's pattern.

| Install | Measure | Beam pattern |
| --- | --- | --- |
| ![Install](docs/screenshots/install.png) | ![Measure](docs/screenshots/measure.png) | ![Beam](docs/screenshots/beam.png) |

The readings in these pictures come from the simulator.

## Build and test

`build.sh` builds the firmware, the app and the installer on Ubuntu. The tools it needs are listed at the top of the file. `tests/sim` holds the simulated Antuino used by the tests, and the results are in the [test report](docs/vu3ini-test-report.md).

## Licence and credits

GNU GPL v3, see [LICENSE](LICENSE). The original Antuino hardware and firmware are by Ashhar Farhan, VU2ESE. This project also carries the Arduino GLCD library and parts of the Arduino core (LGPL), AVRDUDE 8.1 (GPL v2) with its source, and the CH340 driver by WCH, unchanged and signed by Microsoft.

This is not an HF Signals product. Questions about it go to hamvu3ini@gmail.com, not to HF Signals.
