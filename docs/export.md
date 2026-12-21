[VHS Capture Studio v1.0.0](../README.md) · [Capture](capture.md) · [Edit](edit.md) · **Export**

# Export and verify

Start by deciding what the finished file should contain. Steps 10 and 11 describe two alternative formats. You can make either copy directly from the master.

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
