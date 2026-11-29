; BornoTSF Pro installer (Inno Setup 6)
; Build: ISCC.exe installer\BornoTSF.iss   (after building Release|x64 and Release|Win32)

#define AppName "BornoTSF Pro"
#define AppVersion "2026.11.29.5"
#define AppPublisher "Codepotro (BornoTSF) + Borno Pro changes"
#define SrcRoot ".."

[Setup]
; Same AppId as the original BornoTSF so this installs over it as an upgrade.
AppId={{E81A2B3C-4F5D-6E7A-8B9C-0D1E2F3A4B5C}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/codepotro/BornoTSF
DefaultDirName={autopf}\Codepotro\BornoTSF
DefaultGroupName=BornoTSF
DisableProgramGroupPage=yes
LicenseFile={#SrcRoot}\LICENSE.md
OutputDir=Output
OutputBaseFilename=BornoTSF_Pro_Setup_v{#AppVersion}
SetupIconFile={#SrcRoot}\assets\image\BornoTSF.ico
UninstallDisplayIcon={app}\BornoTSF.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x86compatible x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=6.3
CloseApplications=yes
RestartIfNeededByRun=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; 64-bit Windows: 64-bit DLL in System32 + 32-bit DLL in SysWOW64 (for 32-bit apps)
Source: "{#SrcRoot}\x64\Release\BornoTSF.dll"; DestDir: "{sys}"; Flags: ignoreversion regserver restartreplace uninsrestartdelete 64bit; Check: Is64BitInstallMode
Source: "{#SrcRoot}\Release\BornoTSF.dll"; DestDir: "{syswow64}"; Flags: ignoreversion regserver restartreplace uninsrestartdelete 32bit; Check: Is64BitInstallMode
; 32-bit Windows
Source: "{#SrcRoot}\Release\BornoTSF.dll"; DestDir: "{sys}"; Flags: ignoreversion regserver restartreplace uninsrestartdelete 32bit; Check: not Is64BitInstallMode

; Data shared by all users (ProgramData\BornoTSF)
Source: "{#SrcRoot}\assets\entries\ac.json"; DestDir: "{commonappdata}\BornoTSF\dictionaries"; Flags: ignoreversion
Source: "{#SrcRoot}\assets\dictionary\words.txt"; DestDir: "{commonappdata}\BornoTSF\dictionaries"; Flags: ignoreversion
Source: "{#SrcRoot}\assets\dictionary\english.txt"; DestDir: "{commonappdata}\BornoTSF\dictionaries"; Flags: ignoreversion
Source: "{#SrcRoot}\assets\dictionary\bigrams.txt"; DestDir: "{commonappdata}\BornoTSF\dictionaries"; Flags: ignoreversion
Source: "{#SrcRoot}\layoutParsers\khipro-port\bn-khipro.mim"; DestDir: "{commonappdata}\BornoTSF\layouts"; Flags: ignoreversion
Source: "{#SrcRoot}\docs\BornoTSF-Tutorial.html"; DestDir: "{commonappdata}\BornoTSF\docs"; Flags: ignoreversion
Source: "{#SrcRoot}\docs\Avro-Shikhun.html"; DestDir: "{commonappdata}\BornoTSF\docs"; Flags: ignoreversion

; Per-user copies (the IME prefers these, so a user can customise them)
Source: "{#SrcRoot}\assets\entries\ac.json"; DestDir: "{userappdata}\BornoTSF\dictionaries"; Flags: ignoreversion onlyifdoesntexist
Source: "{#SrcRoot}\layoutParsers\khipro-port\bn-khipro.mim"; DestDir: "{userappdata}\BornoTSF\layouts"; Flags: ignoreversion onlyifdoesntexist

; Program folder
Source: "{#SrcRoot}\docs\BornoTSF-Tutorial.html"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SrcRoot}\docs\Avro-Shikhun.html"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SrcRoot}\assets\image\BornoTSF.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SrcRoot}\LICENSE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SrcRoot}\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\অভ্র শিখুন (Learn Avro)"; Filename: "{app}\Avro-Shikhun.html"
Name: "{group}\BornoTSF Tutorial (টিউটোরিয়াল)"; Filename: "{app}\BornoTSF-Tutorial.html"
Name: "{group}\Uninstall BornoTSF"; Filename: "{uninstallexe}"

[Registry]
Root: HKCU; Subkey: "Software\BornoTSF"; Flags: uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\BornoTSF"; ValueType: dword; ValueName: "Suggestions"; ValueData: "1"; Flags: createvalueifdoesntexist
Root: HKCU; Subkey: "Software\BornoTSF"; ValueType: dword; ValueName: "LearnSelections"; ValueData: "1"; Flags: createvalueifdoesntexist
Root: HKCU; Subkey: "Software\BornoTSF"; ValueType: dword; ValueName: "ShowEnglishCandidate"; ValueData: "1"; Flags: createvalueifdoesntexist
Root: HKCU; Subkey: "Software\BornoTSF"; ValueType: dword; ValueName: "BanglaMode"; ValueData: "1"; Flags: createvalueifdoesntexist

[Run]
Filename: "{app}\Avro-Shikhun.html"; Description: "অভ্র শেখার কোর্স খুলুন (Learn Avro)"; Flags: postinstall shellexec skipifsilent nowait
Filename: "{app}\BornoTSF-Tutorial.html"; Description: "Open the tutorial (টিউটোরিয়াল খুলুন)"; Flags: postinstall shellexec skipifsilent nowait unchecked

[UninstallDelete]
Type: filesandordirs; Name: "{commonappdata}\BornoTSF\dictionaries\words.txt"
Type: filesandordirs; Name: "{commonappdata}\BornoTSF\dictionaries\english.txt"
Type: filesandordirs; Name: "{commonappdata}\BornoTSF\dictionaries\bigrams.txt"
Type: filesandordirs; Name: "{commonappdata}\BornoTSF\docs"

[Code]
var
  LayoutPage: TInputOptionWizardPage;
  HotkeyPage: TInputOptionWizardPage;

procedure InitializeWizard;
begin
  LayoutPage := CreateInputOptionPage(wpSelectDir,
    'Select keyboard layouts', 'Which layouts should appear in the Windows input switcher (Win + Space)?',
    'You can change this later from the Borno tray menu > Settings.', False, False);
  LayoutPage.Add('Borno Phonetic  (বর্ণ ফোনেটিক — with word suggestions)');
  LayoutPage.Add('Avro Phonetic  (অভ্র ফোনেটিক — with word suggestions)');
  LayoutPage.Add('Khipro  (ক্ষিপ্র — compositional)');
  LayoutPage.Add('Jatiyo / National  (জাতীয় — fixed)');
  LayoutPage.Add('Probhat  (প্রভাত — fixed)');
  LayoutPage.Values[0] := True;
  LayoutPage.Values[1] := True;
  LayoutPage.Values[2] := False;
  LayoutPage.Values[3] := True;
  LayoutPage.Values[4] := False;

  HotkeyPage := CreateInputOptionPage(LayoutPage.ID,
    'Bangla / English switch key', 'Which key should switch between Bangla and English?',
    'You can also left-click the Borno icon in the taskbar. This can be changed later in Settings.', True, False);
  HotkeyPage.Add('F12  (same as Avro Keyboard)');
  HotkeyPage.Add('Ctrl + Space');
  HotkeyPage.Add('Ctrl + Alt + B');
  HotkeyPage.Values[0] := True;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (LayoutPage <> nil) and (CurPageID = LayoutPage.ID) then
    if not (LayoutPage.Values[0] or LayoutPage.Values[1] or LayoutPage.Values[2] or LayoutPage.Values[3] or LayoutPage.Values[4]) then
    begin
      MsgBox('Please select at least one keyboard layout.', mbError, MB_OK);
      Result := False;
    end;
end;

function SelectedLayouts(): String;
begin
  Result := '';
  if LayoutPage.Values[0] then Result := Result + '1,';
  if LayoutPage.Values[1] then Result := Result + '3,';
  if LayoutPage.Values[2] then Result := Result + '2,';
  if LayoutPage.Values[3] then Result := Result + '5,';
  if LayoutPage.Values[4] then Result := Result + '6,';
  if Length(Result) > 0 then Delete(Result, Length(Result), 1) else Result := '1';
end;

function SystemParametersInfoW(uiAction, uiParam, pvParam, fWinIni: Cardinal): Boolean;
  external 'SystemParametersInfoW@user32.dll stdcall';

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // DllRegisterServer reads this value to decide which layouts to enable,
  // so write it before the files are installed and registered.
  if CurStep = ssInstall then
  begin
    RegWriteStringValue(HKEY_CURRENT_USER, 'Software\BornoTSF', 'EnabledLayouts', SelectedLayouts());
    if HotkeyPage.Values[0] then
      RegWriteDWordValue(HKEY_CURRENT_USER, 'Software\BornoTSF', 'ToggleHotkey', 1)
    else if HotkeyPage.Values[2] then
      RegWriteDWordValue(HKEY_CURRENT_USER, 'Software\BornoTSF', 'ToggleHotkey', 2)
    else
      RegWriteDWordValue(HKEY_CURRENT_USER, 'Software\BornoTSF', 'ToggleHotkey', 0);
    // Keep the chosen keyboard when a new app/tab opens (turns off Windows'
    // "Let me use a different input method for each app window").
    RegWriteDWordValue(HKEY_CURRENT_USER, 'Software\BornoTSF', 'SameKeyboardAllApps', 1);
    SystemParametersInfoW($104F, 0, 0, 3);
  end;
end;
