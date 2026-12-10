[Setup]
AppId={{B7E2A914-4C3D-4E5F-9A12-8F0D3E1A5C71}
AppName=AutoDXF Export Pro
AppVersion=1.0.0
AppPublisher=AutoDXF
DefaultDirName={commonappdata}\Autodesk\Inventor Addins\AutoDXF
DefaultGroupName=AutoDXF Export Pro
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=Output
OutputBaseFilename=AutoDXFSetup
SetupIconFile=AutoDXF\Resources\AutoDXF.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern

[Dirs]
Name: "{commonappdata}\Autodesk\Inventor Addins\AutoDXF"

[Files]
; Add-in compilado en Release junto a AutoDXF.slnx (AutoDXF.dll, AutoDXF.addin, .deps.json, .runtimeconfig.json)
Source: "Release\*"; DestDir: "{app}"; Excludes: "*.pdb,README.txt"; Flags: ignoreversion recursesubdirs createallsubdirs overwritereadonly

[Icons]
Name: "{group}\Desinstalar AutoDXF Export Pro"; Filename: "{uninstallexe}"
