Fixes the "Method not found: System.String.Split" error in 1.0.0. That version installed the firmware correctly but could not talk to the Antuino afterwards, so calibration, checks and measurements did not work.

**If you have 1.0.0:** install this over it and go through the steps again from step 1. Your backups stay where they are. The firmware itself (3.0.0) has not changed.

The firmware has been written to a real Antuino and verified there. Its measurements have so far been tested only on a simulated one. The app makes a full backup first and can put it back.

Download the zip, extract it and run the setup file. Windows may warn you because the installer is not code-signed. Click "More info", then "Run anyway". Only for units with the graphical screen.
