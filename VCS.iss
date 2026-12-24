; Place beside VHSStudio.csproj. Inno Setup 6.3 or newer.
; Compile directly for the existing x64 Release build, or run Build-Installer.cmd
; to publish a fresh self-contained build and include the .NET runtime.
#define ProductName "VHS Capture Studio"
#define ProgramExe ProductName + ".exe"
#ifndef PublishDir
  #define Payload "bin\Release\net11.0-windows"
  #define Flavor "DesktopRuntimeRequired"
#else
  #define Payload PublishDir
  #define Flavor "SelfContained"
  #if !FileExists(AddBackslash(SourcePath) + Payload + "\coreclr.dll") || !FileExists(AddBackslash(SourcePath) + Payload + "\PresentationFramework.dll")
    #error Missing .NET Desktop runtime files. Run Build-Installer.cmd again.
  #endif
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
CloseApplications=no
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
#ifdef PublishDir
Source: "{#Payload}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
#else
Source: "{#Payload}\*.py"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\{#ProgramExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\{#ProductName}.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\{#ProductName}.deps.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}\{#ProductName}.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion
#endif

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\{#ProgramExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\{#ProgramExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ProgramExe}"; WorkingDir: "{app}"; Description: "Launch {#ProductName}"; Flags: nowait postinstall skipifsilent runasoriginaluser
