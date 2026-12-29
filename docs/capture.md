[VHS Capture Studio v1.5.0](../README.md) · **Capture** · [Edit](edit.md) · [Export](export.md)

# Capture your first tape

Start with a short section that has motion and sound. A player running across the court makes it easy to spot uneven motion. A bouncing ball gives you a clear sound to compare with the picture.

## 1. Choose a workspace

Open **Workspace → Choose workspace** and pick a folder with room for the full tape. VCS keeps short tests in **Test Videos**, masters in **Captures**, and finished copies in **Exports** by default.

![Empty workspace with Captures selected, available drive space, and the default output path](../Screenshots/01-VCS-Workspace.png)

To write exports to another drive, use **Choose…** beside **Output Folder**. This setting covers both MKV and MP4. **Reset** restores the workspace default. Changing it leaves existing files where they are.

## 2. Set up the capture device

1. Connect the VCR to your capture device and connect the device to the PC. Open **Settings**. Use **Refresh devices** if necessary.
2. Check the FFmpeg and FFprobe versions and paths in **Settings**. With the installer defaults, both executables are in `Tools\FFmpeg`. Select **Use bundled tools** to switch FFmpeg and FFprobe together to the installed pair. If you keep your own builds, use **Choose bin folder** and **Choose mpv.exe**.
3. Under **DirectShow inputs**, select the video device and its matching audio input. Check that you selected the capture device's line input instead of a PC microphone.
4. Select the video mode, display aspect ratio, and field order for your equipment. Save the profile so you can reuse it.

![Settings showing the VIDBOX video and line inputs, NTSC mode, aspect ratio, field order and archival recording format](../Screenshots/02-VCS-Capture-Setup.png)

The example uses NTSC at 720 × 480, 29.97 fps, and YUYV 4:2:2 with a 4:3 display aspect ratio. The saved master uses FFV1 level 3 and 16-bit stereo PCM at 48 kHz. Your device and tape determine the input settings.

## 3. Run a 30-second test

Open **Capture**, select your profile, and click **Start preview**. Play the tape. Watch both meters and listen to the monitor. Muting the monitor silences local playback while recording continues to capture the input audio.

Click **30 s test**. Wait for the check to finish, then open the result in **Workspace → Test Videos**. Check speech sync, motion, and both audio channels.

![The 30-second test finishing its checks with the Test Videos destination shown](../Screenshots/03-VCS-30-Second-Test.png)

**Estimate storage.** The test shown is about 196 MiB. Two hours contain 240 such intervals, so a similar tape would need roughly 46 GiB for the master. Allow extra room because the data rate varies with the picture.

## 4. Record the tape

1. Cue the tape and enter a recording name.
2. For a timed capture, enable **Stop after** and enter hours, minutes, and seconds. The screenshot uses `00:01:00`. For two hours, enter `02:00:00`. Leave the box clear to stop manually.
3. Click **Record**. If you enabled **3 s warmup**, wait for the red **Recording** indicator before starting the tape. The timer excludes warmup.
4. Watch the remaining time and free space. VCS saves automatically at the limit. **Stop & save** lets you finish early.

![Timed recording with live audio meters, a one-minute limit, and 32 seconds left](../Screenshots/04-VCS-Timed-Recording.png)

## 5. Find the master

Wait for VCS to finish saving. Open **Workspace → Captures** and check the name and length. This example uses `Basketball-Timed.mkv`.

![The saved basketball recording listed under Captures with its size and duration](../Screenshots/05-VCS-Saved-Recording-Confirmation.png)

## 6. Check the recording

Open the MKV and select **Recording info**. Check the video format, display aspect ratio, audio channels, and file location. Play a section with fast motion and another near the end to check sync.

![Recording info showing FFV1 video at 720 × 480 and stereo PCM audio at 48 kHz](../Screenshots/06-VCS-Master-Recording-Information.png)

**Reading the field order.** Screenshot 06 shows version 0.9.8. Its Bottom field first label can disagree with the capture profile. Since v1.0.0, VCS checks the decoded frame flags when an FFV1 stream reports an ambiguous tag. These flags describe the recording metadata. Check motion with deinterlacing enabled before changing the capture profile. If order is uncertain, keep the master and review a fast pan or a running player.

[Next — Mark ranges and restore audio →](edit.md)
