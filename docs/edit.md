[VHS Capture Studio v1.0.0](../README.md) · [Capture](capture.md) · **Edit** · [Export](export.md)

# Edit the recording

Open the master in **Workspace → Captures** and select **Edit**. A range identifies a section of the original recording. You can change its boundaries, give it a name, or remove it from the list while keeping the master intact.

## 7. Mark the sections to keep

1. Choose **New range** and enter an **Output name**.
2. Seek to the first moment you want to keep. Use the frame buttons beside **Play** to fine-tune the position, then choose **Mark In**.
3. Move to the end and choose **Mark Out**. Check **Length** and use **Preview** to review the cut.
4. Select **Add range**. To revise a saved range, select it, adjust the marks, and click **Update range**.

![The second of three basketball ranges selected from 17.000 to 37.220 seconds](../Screenshots/07-VCS-Range-Editing.png)

**For adjoining clips**, use **Split at playhead** to give both ranges the same boundary. No gap is necessary. For two different games separated by unrelated footage, mark each game separately and use **Export all** to get two files.

## 8. Set a baseline for the recording

Under **Restoration**, choose **Recording**. Start with a representative scene. Compare changes with **Show original**, then choose **Apply**. Ranges that use recording settings share these adjustments.

![Recording defaults with original stereo, gain set to −2.5 dB and a −1 dBFS peak limiter](../Screenshots/08-VCS-Restoration.png)

The basketball example uses **Original stereo**, **−2.5 dB** gain, and a **−1 dBFS** peak limiter. Listen to your own recording before choosing a gain. Lowering gain can tame loud sections, but it cannot recover peaks already clipped in the source.

If sound comes through only one side, listen to each channel first. If the right channel has clear speech and the left has only noise, choose **Mono · Right to both** to put the clear channel in both speakers.

## 9. Adjust one loud scene

Select the range, choose **This range**, and switch to **Custom settings**. Start with the inherited values. In this example the second range needs a little more attenuation, so its gain changes from −2.5 dB to **−4.0 dB**. The other ranges keep the recording defaults.

![Custom settings for Basketball-Timed_02 showing −4.0 dB gain with the limiter enabled](../Screenshots/09-VCS-Individual-Range-Audio-Adjustments.png)

Select **Apply** and listen across both boundaries. The range's −4.0 dB replaces the recording gain for that section. The two values do not add together.

**Choose MP4 to hear these changes in the export.** Lossless MKV trims preserve the source audio and video without restoration.

[← Capture](capture.md) · [Next — Export and verify →](export.md)
