# vu3ini-test report: VU3INI Antuino Upgrade 1.0.0 (firmware 3.0.0)
Date: 2026-12-17   Result: PASS WITH NOTES

The notes: nothing here has run on a real Antuino or on real Windows yet. The firmware ran on a simulated Antuino (ATmega328P, display, Si5351a, receiver, knob and the Nano's own bootloader). The Windows program ran under Wine, with the bundled Windows avrdude.

## Fixed during testing
| Issue | Reference | Where | Fix |
|---|---|---|---|
| Program crashed when it opened the port after the install | CWE-755 | DeviceLink.cs | .NET's SerialPort replaced by direct Windows calls (SerialChannel.cs) |
| Restore left the end of the longer program in the chip | Data integrity | Backup.cs | The whole program area is written, the result is identical to the backup |
| Port name check accepted a trailing line break | CWE-20 | PortFinder.cs | Anchored with \z |
| Knob clicks lost while the band screen was drawn | Race hazard | input.cpp, ui.cpp | Knob realigned at each click, input cleared before drawing |
| Status line kept an old message after a step had passed | Race hazard | UpgradePage.cs | Late progress messages are dropped |
| Axis labels overlapped | Cosmetic | Chart.cs | Moved |

## Open issues
| Issue | Severity | Reference | Where | Suggested fix |
|---|---|---|---|---|
| The installer has no code signing certificate, so Windows shows a SmartScreen warning | Low | A08 | Installer | Buy a certificate, or compare the SHA-256 value in the zip |
| The CH340 driver files are from 2014. They are signed by Microsoft, and Windows Update may offer a newer one | Low | A03 | driver folder | Use Windows Update when online |

## Checks run
| Stage | Check | Result |
|---|---|---|
| 1 | quick_scan, bandit, ruff | No real findings |
| 2 | Review against security, performance and design lists | Done. No shell strings, no network access, replies from the Antuino checked for type, range and length, time limits on every wait |
| 3 | Firmware, 25 tests: splash time, SWR of 25, 50, 100 and 150 ohm on 7 frequencies, supply 4.5 to 5.25 V, interference, image rejection, all 13 bands by knob and USB, clocks at 37 frequencies, calibration and its refusals, damaged and blank memory, bad commands, random bytes, two minutes running | 25 passed |
| 3 | App core, 69 tests: damaged and fuzzed files, SWR, bandwidth, coax, cable, crystal and beam sums, Assamese file name | 69 passed |
| 3 | Whole app on the simulated Antuino, starting from the real unit's memory: 7 steps, sweeps, tools, beam plot, restore | 108 passed, memory identical after the restore |
| 3 | Failures: foreign firmware, install killed halfway, cancelled backup, changed backup, cable pulled during a sweep | 10 passed |
| 3 | Installer under Wine: install, install over an older build, start, detect COM port, back up, upgrade, calibrate, sweep, restore, uninstall | Passed |
| 3 | Offline | The program and firmware never use the network |

## Checks not run
| Check | Why | How Sasanka can run it |
|---|---|---|
| Real Antuino | No hardware here | Follow the seven steps. Step 2 makes a backup first |
| Accuracy against real resistors | No hardware here | Step 6 with 50 and 100 ohm |
| Image rejection on 2 m (oscillator at 171 MHz in divide-by-4 mode) | Based on the Si5351 documentation only | PWR mode, 146 MHz, whip on RF IN, key a handheld nearby on low power. A clear rise in level means it works |
| Real Windows 10 and 11, display scaling above 100 % | Wine only | Install and look through the pages |
| USB driver button | Needs real Windows | Only needed if no CH340 port appears |

## False positives
| Finding | Why it is safe |
|---|---|
| bandit B108, B101, ruff S603, S101 in tests | Test code only, not used by the program |
| while True in sim.py | Ends when the simulator answers or stops |
