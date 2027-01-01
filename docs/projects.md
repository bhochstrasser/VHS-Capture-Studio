[VHS Capture Studio](../README.md) · [Capture](capture.md) · [Video editing](edit.md) · [Audio Tools](audio.md) · [Export](export.md)

# Projects — save and resume a restoration

**Applies to VHS Capture Studio 1.6.0.** A project is a non-destructive editing document, not a copy of your recordings. Keep your captures and associated WAVs separately.

![Named multi-source project with Source dropdown, Add source, Remove and Assembly controls](../Screenshots/Projects/PJ-01-project-overview.png)

## Create a project

1. Open **Workspace**, select a recording and click **Edit**. This starts an untitled project. Alternatively select a recording and choose **File → New project from recording…** (Ctrl+N).
2. For a project starting with multiple recordings, Ctrl-click or Shift-click compatible MKV, MP4 or standalone unencrypted VOB files in Workspace and choose **Edit N recordings**. You can also add them later.
3. In Video Editing, mark and add a range. In Audio Tools, apply the wanted settings or save an audio section.
4. Press **Ctrl+S** or choose **File → Save project**. Give the document a name and save it as a `.vhs` file.

Entering the editor imports any existing path-keyed legacy edits into an isolated working copy. Saving this project does not overwrite those legacy edits or the original recording. If you want to see this project's edits later, reopen the project rather than starting a new project from the media.

![File menu with New, Open, Save, Save As, Close and Recent projects](../Screenshots/Projects/PJ-02-file-menu.png)

## What the project saves

| Stored in the project | Kept separately or not persisted |
| --- | --- |
| References to original recordings and replacement WAVs, with file identity information | Original video/audio bytes and exported media |
| Applied video ranges and restoration, channel mapping/levels, EQ, cleanup, saved audio sections and global preset | Unapplied drafts, preview files and runtime analysis caches |
| Supported export and finishing choices for each source | Undo/Redo stacks, removed-source recovery history and transient playback state |
| Source selection, saved source views, range selection/checked state, and the ordered Assembly snapshots | Independent local playhead bookmarks; ordinary seek changes do not make the project dirty |

A project file contains versioned JSON. It is designed to be written by VCS, not edited manually. All media needed to reproduce the edit must remain available.

## Save, branch and reopen

- An asterisk beside the project name means there are applied project changes that have not been saved to the .vhs file. Click the appropriate **Apply**, **Add range**, **Update range**, **Save new** or **Update** first, then Ctrl+S. Merely choosing a setting or previewing a draft may not commit it.
- Use **File → Save project as…** (Ctrl+Shift+S) to branch a new project without duplicating the media. If the filename already identifies an existing valid project, VCS asks for confirmation: Yes replaces it with a backup of the previous revision; No allows another filename; Cancel leaves it unchanged.
- **Close project**, Back or closing the application prompts before discarding unapplied or unsaved changes when applicable. Save if you want to keep the current recipe.
- Use **File → Open project…** (Ctrl+O) or **File → Recent projects**. Recent projects list up to ten paths. A saved multi-source project opens with its active source and saved Assembly.
- If Setup's optional .vhs association is selected, Windows **Open with** can open a project directly in VCS. Windows controls which app is the default. Existing VCS .vcs project files remain readable; Save As uses .vhs.

![Save As confirmation explaining that the previous version is preserved as a backup](../Screenshots/Projects/PJ-03-replace-confirmation.png)

### Backups and locks

VCS saves a previous valid project version in a `.vhs.bak` file when replacing or updating it. A persistent `.vhs.lock` file is used for safe writes and is marked hidden on Windows when possible; it may remain after the project closes. Do not delete lock files to try to bypass a save conflict. If another instance changed the project, open the latest version or save your work separately.

A backup is not a replacement for your own project and media backups. Do not keep your only capture, WAV and project on one drive.

## Manage project sources

The source row is visible in an open project even with one recording. With one source, the dropdown, Remove and Assembly are unavailable; **+ Add source** is available for compatible media when the editor is ready.

1. Click **+ Add source** to browse for one or more MKV, MP4 or standalone VOB recordings, including recordings outside configured Workspace folders.
2. VCS checks the new media, prevents duplicates, and adds them to the project without closing the active source. Existing edits remain isolated and unchanged.
3. Choose a different source in the dropdown. It opens directly; if switching requires discarding a draft, review the prompt first. Range edits and exports apply to the active recording.
4. Add ranges from different sources to the [Assembly](edit.md#session-assembly). Press Ctrl+S to persist source additions, changes and ordering.

![Single-source project with Add source available and Remove and Assembly disabled](../Screenshots/Projects/PJ-04-single-source.png)

### Remove or re-add a recording

Choose the source, click **− Remove** and read the confirmation. Its project-local ranges, audio settings, WAV link and relevant Assembly entries are removed, not the disk files. With two sources, removing one clears the entire Assembly because an Assembly requires multiple recordings. You cannot remove the last recording.

During the same open project, click **+ Add source** and select the removed file again. Choose:

- **Yes** — restore previous saved edits and settings, source history and applicable Assembly entries.
- **No** — add as a fresh recording with clean settings, without the removed project's edits or older legacy edits.
- **Cancel** — abandon the entire current Add selection, even if multiple files were selected.

**Edit → Restore removed source** restores the most recently removed source as a shortcut. If an old Assembly entry now refers to an absent source or duplicates an existing entry, VCS preserves the current Assembly and reports the omitted entries. Restoration is available only while this project remains open; save to persist the result. Removed-source history itself is not saved to .vhs.

![Re-add removed source dialog showing Yes, No and Cancel options](../Screenshots/Projects/PJ-05-readd-source.png)

### Undo and Redo

Use **Edit → Undo** (Ctrl+Z) or **Edit → Redo** (Ctrl+Y) for supported video-range and audio-section actions. The command names describe the next action. Video Editing and Audio Tools use distinct histories for each recording. In Audio Tools, Undo/Redo addresses saved audio sections and the global preset. Applying EQ or FFmpeg cleanup to a selected video range records a video-range action: switch to **Video Editing** to undo or redo that action. Text fields keep their native text undo. A new action clears the redo branch. These histories are not stored across project close/reopen. Use Restore removed source for source removal rather than Ctrl+Z.

![Edit menu displaying a descriptive Undo action and optional Restore removed source shortcut](../Screenshots/Projects/PJ-06-undo-redo.png)

## Move a project or locate missing media

Keep the .vhs, recording files and replacement WAVs together where practical. Projects retain relative paths where available and last-known locations. If media have been renamed or moved, open the project and follow the **Locate missing media** prompt.

1. Read the expected name, last known path, size and modification time.
2. Click OK and browse to the matching file. The dialog is prefilled with the expected filename.
3. VCS verifies the media type, size and saved timestamp (or a saved SHA-256 when available); a merely similar filename is not enough.
4. If verification fails, choose the actual original or a verified copy. Repeat for each missing recording/WAV. Cancel leaves the current project and disk files untouched.
5. Save the successfully relinked project to retain the new paths.

![Locate missing media dialog describing the expected recording and identity](../Screenshots/Projects/PJ-07-missing-media.png)

## Recover interrupted work

While the editor is ready and contains valid applied unsaved project changes, VCS attempts a local recovery snapshot approximately every ten seconds. It skips busy or invalid states and retains the last good checkpoint if a new one fails. It does not overwrite the named project and cannot recover every unapplied draft.

If VCS is interrupted, the next normal startup offers to open the most recent interrupted project. Select Yes to inspect the recovered copy, or No to keep it available for later under **File → Recover projects**. The menu also lets you discard an unwanted snapshot without modifying media or saved project files.

![Recover interrupted project startup prompt](../Screenshots/Projects/PJ-08-recovery.png)

Review the recovered changes before saving.

- A recovered copy may replace the original only if it is valid, unchanged since the saved checkpoint, and you explicitly confirm the replacement. The previous project is backed up.
- If the original has become newer, changed, missing or unreadable, choose a separate new filename.
- If a saved project is unreadable but a valid .bak exists, VCS can offer to open the backup as a recovered copy. Leave the damaged original and backup untouched and save that copy separately.
- Recovery snapshots are local to this Windows account under `%LocalAppData%\VHS Capture Studio\ProjectRecovery`. They are cleared after successful deliberate save or intentional discard/close. They do not include media bytes.

## Before you archive a project

- Apply the desired treatments and Ctrl+S. Reopen to check the references and saved edits.
- Retain the source files, replacement WAVs, .vhs and any important older project versions.
- Make separate verified viewing copies using [Export](export.md) or the [Audio Tools workflows](audio.md).
- Keep backups on separate storage. The project is a recipe for restoring/exporting media, not a preservation master or a disc-writing system.
