; Online installer. Build with Build-Installer.cmd and Inno Setup 7.1.1 or newer.
#define ProductName "VHS Capture Studio"
#define ProgramExe ProductName + ".exe"
#define ProjectProgId "BryanHochstrasser.VHSCaptureStudio.Project"
#ifndef PublishDir
  #error Run Build-Installer.cmd to prepare the Python runtime and notices.
#endif
#define Payload PublishDir
#define Flavor "Online"
#if !FileExists(AddBackslash(SourcePath) + Payload + "\Tools\manifest.json")
  #error Missing staged runtime. Run Build-Installer.cmd.
#endif
#if !FileExists(AddBackslash(SourcePath) + Payload + "\" + ProgramExe)
  #error VCS executable missing. Build Release first or run Build-Installer.cmd.
#endif
#define VerHigh
#define VerLow
#define FileVer GetVersionNumbers(AddBackslash(SourcePath) + Payload + "\" + ProgramExe, VerHigh, VerLow)
#if FileVer == ""
  #error Could not read VCS file version.
#endif

#define ReleaseName GetStringFileInfo(AddBackslash(SourcePath) + Payload + "\" + ProductName + ".dll", "ProductVersion")
#if ReleaseName == ""
  #error Missing product version
#endif

[Setup]
AppId={{5CF88D18-8DA1-4AB3-B2DE-0C185CB142B3}
AppName={#ProductName}
AppVersion={#ReleaseName}
AppPublisher=Bryan Hochstrasser
VersionInfoVersion={#FileVer}
VersionInfoProductName={#ProductName}
DefaultDirName={autopf}\{#ProductName}
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
WizardStyle=modern
SetupIconFile=Assets\VCS.ico
UninstallDisplayIcon={app}\{#ProgramExe}
OutputDir=bin\Installer
OutputBaseFilename=VCS-{#ReleaseName}-win-x64-{#Flavor}-Setup
Compression=lzma2
SolidCompression=yes
ArchiveExtraction=basic
CloseApplications=no
RestartApplications=no
ChangesAssociations=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

Name: "associatevhs"; Description: "Associate .vhs project files with VHS Capture Studio (Open with)"; GroupDescription: "File associations:"; Flags: unchecked

[Registry]
; Retire only the exact handler values created by dev03a. Never change
; the .vcs default, other apps' OpenWith entries, or Windows UserChoice.
Root: HKA; Subkey: "Software\Classes\.vcs\OpenWithProgids"; ValueType: none; ValueName: "{#ProjectProgId}"; Flags: deletevalue
Root: HKA; Subkey: "Software\Classes\Applications\{#ProgramExe}\SupportedTypes"; ValueType: none; ValueName: ".vcs"; Flags: deletevalue

; Register .vhs only if selected. Windows retains control of the default app.
Root: HKA; Subkey: "Software\Classes\.vhs\OpenWithProgids"; ValueType: string; ValueName: "{#ProjectProgId}"; ValueData: ""; Flags: uninsdeletevalue; Tasks: associatevhs
Root: HKA; Subkey: "Software\Classes\{#ProjectProgId}"; ValueType: string; ValueName: ""; ValueData: "VHS Capture Studio Project"; Flags: uninsdeletekey; Tasks: associatevhs
Root: HKA; Subkey: "Software\Classes\{#ProjectProgId}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#ProgramExe}"",0"; Tasks: associatevhs
Root: HKA; Subkey: "Software\Classes\{#ProjectProgId}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#ProgramExe}"" ""%1"""; Tasks: associatevhs
Root: HKA; Subkey: "Software\Classes\Applications\{#ProgramExe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#ProductName}"; Flags: uninsdeletevalue; Tasks: associatevhs
Root: HKA; Subkey: "Software\Classes\Applications\{#ProgramExe}\SupportedTypes"; ValueType: string; ValueName: ".vhs"; ValueData: ""; Flags: uninsdeletevalue; Tasks: associatevhs
Root: HKA; Subkey: "Software\Classes\Applications\{#ProgramExe}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#ProgramExe}"" ""%1"""; Flags: uninsdeletevalue; Tasks: associatevhs

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Excludes: "*.pdb,ffmpeg.exe,ffprobe.exe,ffplay.exe,mpv.exe"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{tmp}\vcs-media\ffmpeg.exe"; DestDir: "{app}\Tools\FFmpeg"; ExternalSize: 231078400; Flags: external ignoreversion
Source: "{tmp}\vcs-media\ffprobe.exe"; DestDir: "{app}\Tools\FFmpeg"; ExternalSize: 230862848; Flags: external ignoreversion
Source: "{tmp}\vcs-player\mpv.exe"; DestDir: "{app}\Tools\mpv"; ExternalSize: 140000000; Flags: external ignoreversion
Source: "{tmp}\vcs-media\LICENSE"; DestDir: "{app}\Tools\FFmpeg"; ExternalSize: 36000; Flags: external ignoreversion
Source: "{tmp}\vcs-media\README.txt"; DestDir: "{app}\Tools\FFmpeg"; ExternalSize: 65536; Flags: external ignoreversion

[Messages]
ReadyLabel2a=Close VHS Capture Studio before continuing. Internet access is required. Setup downloads FFmpeg Full and FFprobe from Gyan and mpv from GitHub, then verifies their SHA-256 checksums. Allow 2 GB free for temporary files. Click Install to continue.

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\{#ProgramExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\{#ProgramExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ProgramExe}"; WorkingDir: "{app}"; Description: "Launch {#ProductName}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
const
  FFUrl = 'https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-full_build.7z';
  FFHash = '1a86f2c8b51b4990ae9a0b0f8bd4f345f5c79389d293ac3fda128a58ec507b16';
  MPUrl = 'https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261210/mpv-x86_64-20261210-git-afd386480c.7z';
  MPHash = 'f91b579ecbbf620c7dcd4de100e5a79589fb5ea224e9d2e95c78c792d5eea63a';

var
  Downloads: TDownloadWizardPage;
  Unpack: TExtractionWizardPage;
  MediaReady: Boolean;

procedure InitializeWizard;
begin
  Downloads := CreateDownloadPage('Downloading media tools',
    'Setup verifies the FFmpeg and mpv archives before installation.', nil);
  Unpack := CreateExtractionPage('Preparing media tools',
    'Extracting the verified archives into temporary storage.', nil);
end;

procedure RequireMediaFile(const Name: String);
begin
  if not FileExists(Name) then
    RaiseException('Missing file in verified archive: ' + ExtractFileName(Name));
end;

procedure StageMedia;
var
  FFDir, MPDir: String;
begin
  FFDir := ExpandConstant('{tmp}\vcs-media');
  MPDir := ExpandConstant('{tmp}\vcs-player');
  if DirExists(FFDir) then
    if not DelTree(FFDir, True, True, True) then RaiseException('Cannot clear FFmpeg staging folder.');
  if DirExists(MPDir) then
    if not DelTree(MPDir, True, True, True) then RaiseException('Cannot clear mpv staging folder.');
  if not ForceDirectories(FFDir) or not ForceDirectories(MPDir) then
    RaiseException('Cannot create temporary media folders.');
  Downloads.Clear;
  Downloads.Add(FFUrl, 'ffmpeg-full.7z', FFHash);
  Downloads.Add(MPUrl, 'mpv-x64.7z', MPHash);
  Downloads.Show;
  try
    Downloads.Download;
  finally
    Downloads.Hide;
  end;
  Unpack.Clear;
  Unpack.Add(ExpandConstant('{tmp}\ffmpeg-full.7z'), FFDir, False);
  Unpack.Add(ExpandConstant('{tmp}\mpv-x64.7z'), MPDir, False);
  Unpack.Show;
  try
    Unpack.Extract;
  finally
    Unpack.Hide;
  end;
  RequireMediaFile(FFDir + '\ffmpeg.exe');
  RequireMediaFile(FFDir + '\ffprobe.exe');
  RequireMediaFile(FFDir + '\LICENSE');
  RequireMediaFile(FFDir + '\README.txt');
  RequireMediaFile(MPDir + '\mpv.exe');
  MediaReady := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  while not MediaReady do begin
    try
      StageMedia;
    except
      Result := GetExceptionMessage;
      if Downloads.AbortedByUser or Unpack.AbortedByUser then begin
        Result := 'Media setup cancelled. No application files were installed.';
        Exit;
      end;
      DeleteFile(ExpandConstant('{tmp}\ffmpeg-full.7z'));
      DeleteFile(ExpandConstant('{tmp}\mpv-x64.7z'));
      Result := 'Could not prepare verified media tools.' + #13#10 + Result + #13#10 +
        'Check your internet connection and free space. If verification repeatedly fails, obtain an updated installer.';
      if WizardSilent then Exit;
      if MsgBox(Result, mbError, MB_RETRYCANCEL) <> IDRETRY then Exit;
      Result := '';
    end;
  end;
end;
