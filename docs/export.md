[VHS Capture Studio v1.6.0](../README.md) · [Capture](capture.md) · [Edit](edit.md) · **Export**

# Export and verify

Start by deciding what the finished file should contain. Steps 10 and 11 describe two alternative formats. You can make either copy directly from the master.

Saved video range/recording channel mapping, EQ and FFmpeg cleanup are applied directly when exporting restored MP4s. For a single recording, Advanced output → Primary audio · MP4 can also use **Restored · saved audio sections** or **Replacement WAV · as supplied**. Optionally keep original audio as a secondary track in supported exports. [Choose the appropriate audio output](audio.md#which-settings-are-used-in-the-final-output). Cross-recording assemblies retain the earlier effective video-edit audio path; remux a restored soundtrack first if needed, and avoid applying filters twice.

## 10. Keep a lossless trim

Choose **Lossless MKV · FFV1 / PCM** to remove an unwanted lead-in or extra footage at the end. This keeps the source cadence and skips restoration and MP4 finishing.

![Export format menu showing lossless MKV and the NVIDIA and CPU choices for MP4](../Screenshots/10-VCS-Lossless-Trimming.png)

Check the path under **Output Folder**. For example, you can read from `E:\VHS Capture Studio\Captures` and write the trim to `C:\VHS Capture Studio\Exports`. The filename can stay the same in a different folder. VCS blocks an export to the open recording's exact path.

## 11. Make an AV1 viewing copy

Choose **AV1 MP4 · NVIDIA / AAC** on a compatible system, or select the CPU option. The example uses preset P6, constant quality 24, automatic deinterlacing, and 192 kbps AAC. Open **Advanced output** to review these settings.

![AV1 NVIDIA export with NVDEC verification enabled and three checked ranges ready to join](../Screenshots/11-VCS-AV1-Export-Configuration.png)

| Desired result | Action |
| --- | --- |
| One file for the highlighted range | **Export selected** |
| One file per saved range | **Export all** |
| One continuous file from checked ranges | Expand **Join checked ranges**, put the ranges in playback order, enter a name, and select **Join**. |

**Check the joins.** Range 2 in the example ends at `00:00:37.220` and range 3 begins at `00:00:37.154`. That repeats about 66 milliseconds of action. For a seamless cut, set the two marks to the same time before joining. For a deliberate cutaway, leave a gap to skip the unwanted footage.

### Set MP4 fades

![MP4 finishing and Join checked ranges with separate fade controls and a choice of Fade to black or Cross fade](../Screenshots/16-VCS-MP4-Transitions.png)

*Three checked ranges create two transitions. Here each transition lasts two seconds, with one-second fades at the beginning and end of the joined movie.*

Expand **MP4 finishing** for separate files. Turn on **Fade in**, **Fade out** or both and choose 1, 2 or 3 seconds for each. These settings apply to every file created by Export selected or Export all.

Expand **Join checked ranges** to set an independent opening and closing for the complete joined movie. Check at least two ranges to enable **Fade between ranges**. Select one transition style for every internal cut, in checked list order.

| Option | What a 2-second transition does | Two 10-second ranges |
| --- | --- | --- |
| Off | Cuts directly to the next range | 20 seconds |
| Fade to black | Fades picture and sound out for one second and back in for one second without a pause | 20 seconds |
| Cross fade | Blends the last two seconds of one range with the first two seconds of the next | 18 seconds |

Check the duration above the join controls. Overlapping speech can be hard to follow, so listen around the cuts after export. If fades would overlap within a short range, VCS shortens them proportionally and displays a notice. A crossfade needs at least one output frame. For a very short insert, extend it or use a direct cut.

Fades start unchecked at one second when the editor opens. Normalization and audio offset apply to both types of MP4 export. Fades are export effects only. Editor playback and lossless MKV exports stay unchanged.

## 12. Follow the export

The panel shows the active filename, stage, and progress. Here the three checked ranges produce a single file named `Basketball-Timed_joined.mp4`. Wait through both encoding and verification.

![Joined basketball export in the encoding stage at 35 percent](../Screenshots/12-VCS-Encoding-Process.png)

## 13. Confirm the file was saved

Look for **Decode verified** and confirm the destination. If verification fails, keep the master and use **Open logs** to investigate before relying on the export.

![One joined export saved to the workspace Exports folder with successful NVDEC verification](../Screenshots/13-VCS-Successful-Decode-Verification.png)

## 14. Watch the finished copy

Open **Workspace → Exports**, or **Custom Exports** if you picked a different destination. Open the MP4 and check the source information along the bottom. This example shows AV1 at 720 × 480, 59.94 fps progressive, and 48 kHz AAC audio.

![The finished basketball MP4 playing with active audio meters and the AV1 source details visible](../Screenshots/14-VCS-Finished-AV1-Playback.png)

Decode verification checks that the file can be decoded. Play through the joins to catch repeated action or missing words, listen for changes in volume, and check sync near the end. Keep the original MKV backed up so you can make another version later.

[← Edit and restore](edit.md) · [Back to VHS Capture Studio](../README.md)
