; Script generated for Anzee Private AI Setup Wizard.
#define AppName "Anzee Private AI V205"
#define AppVersion "V205"
#define AppPublisher "Chancellor & Gallaha Law Company"
#define AppExeName "LocalPrivateAIChat.exe"

[Setup]
AppId={{D37D0B7A-6D5C-4E34-A5C8-BC15CC017DC4}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName}
AppPublisher={#AppPublisher}
DefaultDirName={localappdata}\Programs\Anzee Private AI
DefaultGroupName=Anzee Private AI V205
DisableProgramGroupPage=yes
; Allow the user to choose the installation drive (folder name and path remain fixed)
DisableDirPage=no
UsePreviousAppDir=no
UsePreviousTasks=no
; PrivilegesRequired=lowest specifies user-level installation without needing UAC admin rights
PrivilegesRequired=lowest
OutputDir=Output
OutputBaseFilename=AnzeePrivateAI_Setup
Compression=lzma2/normal
SolidCompression=yes
; AI engines are downloaded inside the application on demand after installation
DiskSpanning=no
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=app_logo.ico
VersionInfoCompany=Chancellor & Gallaha Law Company
VersionInfoDescription=Anzee Private AI Setup Wizard
VersionInfoVersion=2.0.4.0
VersionInfoCopyright=Copyright (C) 2026 Chancellor & Gallaha Law Company
VersionInfoProductName=Anzee Private AI
VersionInfoProductVersion=2.0.4.0

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
SetupWindowTitle=Install - %1
SelectDirLabel3=By default, [name] is installed in the following folder.
SelectDirBrowseLabel=To continue, click Next. To install on a different drive, select a drive below.
DiskSpaceGBLabel=[gb] GB
DiskSpaceMBLabel=[mb] MB

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Dirs]
Name: "{app}\Models"

[Files]
; Setup header logo, custom font, drive icon, and 3D disk usage bar assets (extracted instantly on startup)
Source: "Images\AnzeeLogo_Header.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "PoiretOne-Regular.ttf"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Images\Drive_Icon.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Images\Track_BG.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Images\Bar_Fill.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Images\Bar_Cap.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Images\WinStart_Icon.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "Images\FolderOpen_Icon.bmp"; DestDir: "{tmp}"; Flags: dontcopy
Source: "ANZEE_LICENSE.txt"; DestDir: "{tmp}"; Flags: dontcopy

; Copy all self-contained published files (includes wwwroot, engine llama-server, and .NET runtime)
Source: "bin\Release\net8.0\win-x64\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

; Copy app_logo.ico to application root
Source: "app_logo.ico"; DestDir: "{app}"; Flags: ignoreversion

; Official Microsoft Visual C++ 2015-2022 Redistributable installer
Source: "redist\VC_redist.x64.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\app_logo.ico"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon; WorkingDir: "{app}"; IconFilename: "{app}\app_logo.ico"

[Run]
; Install Microsoft Visual C++ Redistributable silently if not already present on target machine
Filename: "{tmp}\VC_redist.x64.exe"; Parameters: "/install /passive /norestart"; Check: VCRedistNeedsInstall; StatusMsg: "Installing Microsoft Visual C++ 2015-2022 Redistributable (x64)..."; Flags: waituntilterminated runascurrentuser

Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent; WorkingDir: "{app}"

[Code]
const
  FR_PRIVATE = $10;
  DRIVE_FIXED = 3;

function AddFontResourceEx(lpszFilename: String; fl: DWORD; pdv: DWORD): Integer;
  external 'AddFontResourceExW@gdi32.dll stdcall';
function RemoveFontResourceEx(lpszFilename: String; fl: DWORD; pdv: DWORD): BOOL;
  external 'RemoveFontResourceExW@gdi32.dll stdcall';
function BitBlt(hDestDC: LongWord; X, Y, Width, Height: Integer; hSrcDC: LongWord; SrcX, SrcY: Integer; Rop: DWORD): BOOL;
  external 'BitBlt@gdi32.dll stdcall';
function GetLogicalDrives: DWORD;
  external 'GetLogicalDrives@kernel32.dll stdcall';
function GetDriveType(lpRootPathName: String): UINT;
  external 'GetDriveTypeW@kernel32.dll stdcall';
function GetVolumeInformation(
  lpRootPathName: String;
  lpVolumeNameBuffer: String;
  nVolumeNameSize: DWORD;
  var lpVolumeSerialNumber: DWORD;
  var lpMaximumComponentLength: DWORD;
  var lpFileSystemFlags: DWORD;
  lpFileSystemNameBuffer: String;
  nFileSystemNameSize: DWORD): BOOL;
  external 'GetVolumeInformationW@kernel32.dll stdcall';

var
  SysReqPage: TOutputMsgWizardPage;
  LicenseAgreementPage: TWizardPage;
  CustomTitleBar: TPanel;
  LogoImage: TBitmapImage;
  TitleLabel: TLabel;
  HeaderLicenseLabel: TLabel;
  HeaderBorder: TPanel;
  LicenseInstructionLabel: TLabel;
  LicenseAgreementMemo: TNewMemo;
  LicenseAcceptRadio: TNewRadioButton;
  LicenseRejectRadio: TNewRadioButton;

  DriveLabel: TLabel;
  DriveCombo: TNewComboBox;
  DriveLetters: array of String;
  OsDrive: String;
  FixedRelativeSubPath: String;
  OrigInnerNotebookTop: Integer;
  OrigInnerNotebookHeight: Integer;

  // Disk Space Card UI controls
  DiskCardBorder: TPanel;
  DiskCardInner: TPanel;
  DiskCardAccent: TPanel;
  DiskIconImage: TBitmapImage;
  DiskTitleLabel: TLabel;
  DiskSubLabel: TLabel;
  StatusBadgeBorder: TPanel;
  StatusBadgeInner: TPanel;
  StatusBadgeLabel: TLabel;
  DiskBarImage: TBitmapImage;
  TrackBmp: TBitmap;
  BarBmp: TBitmap;
  CapBmp: TBitmap;
  DiskBarWidth: Integer;
  ReqDot: TPanel;
  ReqTitleLabel: TLabel;
  ReqValueLabel: TLabel;
  AvailDot: TPanel;
  AvailTitleLabel: TLabel;
  AvailValueLabel: TLabel;

  // Custom Finish Page UI controls
  FinishIntroLabel: TLabel;
  FinishCard1Border: TPanel;
  FinishCard1Inner: TPanel;
  FinishCard1Title: TLabel;
  FinishLaunchCheck: TNewCheckBox;
  FinishCard1Sub: TLabel;
  FinishCard2Border: TPanel;
  FinishCard2Inner: TPanel;
  FinishCard2Title: TLabel;
  FinishStartIcon: TBitmapImage;
  FinishCard2Text: TLabel;
  FinishCard3Border: TPanel;
  FinishCard3Inner: TPanel;
  FinishCard3Title: TLabel;
  FinishLocateLink: TLabel;
  FinishDirIcon: TBitmapImage;
  FinishDirPathLabel: TLabel;
  FinishExitLabel: TLabel;

function GetDriveDisplayName(const DriveStr: String): String;
var
  VolName, FsName, CleanName: String;
  SerialNum, MaxCompLen, FsFlags: DWORD;
  NullPos: Integer;
begin
  SetLength(VolName, 260);
  SetLength(FsName, 260);
  CleanName := '';

  if GetVolumeInformation(DriveStr + '\', VolName, Length(VolName), SerialNum, MaxCompLen, FsFlags, FsName, Length(FsName)) then
  begin
    NullPos := Pos(#0, VolName);
    if NullPos > 0 then
      CleanName := Trim(Copy(VolName, 1, NullPos - 1))
    else
      CleanName := Trim(VolName);
  end;

  if CleanName = '' then
    CleanName := 'Local Disk';

  Result := CleanName + ' (' + DriveStr + ')';
end;

function FormatDiskSize(Bytes: Int64): String;
var
  GB, MB: Extended;
begin
  if Bytes < 0 then
  begin
    Result := 'Unknown';
    Exit;
  end;

  GB := Extended(Bytes) / (1024.0 * 1024.0 * 1024.0);
  if GB >= 1.0 then
    Result := Format('%.2f GB', [GB])
  else
  begin
    MB := Extended(Bytes) / (1024.0 * 1024.0);
    Result := Format('%.1f MB', [MB]);
  end;
end;

procedure DrawDiskUsageBar(FillWidth: Integer);
var
  DrawTrackW: Integer;
begin
  if (DiskBarImage = nil) or (TrackBmp = nil) or (BarBmp = nil) or (CapBmp = nil) then Exit;
  if DiskBarWidth <= 0 then Exit;

  DrawTrackW := DiskBarWidth;
  if DrawTrackW > TrackBmp.Width then
    DrawTrackW := TrackBmp.Width;

  // 1. Blit clean 3D rounded gray track across the full bar width
  BitBlt(DiskBarImage.Bitmap.Canvas.Handle, 0, 0, DrawTrackW - 8, 19, TrackBmp.Canvas.Handle, 0, 0, $00CC0020);
  BitBlt(DiskBarImage.Bitmap.Canvas.Handle, DrawTrackW - 8, 0, 8, 19, TrackBmp.Canvas.Handle, TrackBmp.Width - 8, 0, $00CC0020);

  // 2. Blit high-quality 3D glowing blue fill bar
  if FillWidth > 0 then
  begin
    if FillWidth > DrawTrackW then
      FillWidth := DrawTrackW;

    if FillWidth <= 12 then
    begin
      BitBlt(DiskBarImage.Bitmap.Canvas.Handle, 0, 0, FillWidth, 19, BarBmp.Canvas.Handle, 0, 0, $00CC0020);
    end
    else
    begin
      BitBlt(DiskBarImage.Bitmap.Canvas.Handle, 0, 0, FillWidth - 8, 19, BarBmp.Canvas.Handle, 0, 0, $00CC0020);
      BitBlt(DiskBarImage.Bitmap.Canvas.Handle, FillWidth - 8, 0, 8, 19, CapBmp.Canvas.Handle, 0, 0, $00CC0020);
    end;
  end;

  DiskBarImage.Repaint;
end;

procedure UpdateSelectedDriveInfo;
var
  Idx, UsedPct, FillWidth, RightEdge: Integer;
  SelectedDrive, DriveRoot, ReqText: String;
  FreeBytes, TotalBytes, UsedBytes: Int64;
  HasEnoughSpace: Boolean;
begin
  if DriveCombo = nil then Exit;
  Idx := DriveCombo.ItemIndex;
  if (Idx < 0) or (Idx >= GetArrayLength(DriveLetters)) then Exit;

  SelectedDrive := DriveLetters[Idx];
  DriveRoot := SelectedDrive + '\';

  // Lock folder location and folder name; only change the drive letter
  WizardForm.DirEdit.Text := SelectedDrive + FixedRelativeSubPath;
  WizardForm.DirEdit.SelStart := 0;
  WizardForm.DirEdit.SelLength := 0;

  // Real Windows drive display name (e.g. "Windows (C:)" or "Local Disk (D:)")
  DiskTitleLabel.Caption := GetDriveDisplayName(SelectedDrive);

  // Sync exact required space calculated by Inno Setup
  ReqText := Trim(WizardForm.DiskSpaceLabel.Caption);
  if ReqText = '' then
    ReqText := '415.6 MB';
  ReqValueLabel.Caption := ReqText;
  ReqValueLabel.Left := ReqTitleLabel.Left + ReqTitleLabel.Width + ScaleX(3);

  if GetSpaceOnDisk64(DriveRoot, FreeBytes, TotalBytes) and (TotalBytes > 0) then
  begin
    UsedBytes := TotalBytes - FreeBytes;
    if UsedBytes < 0 then UsedBytes := 0;

    UsedPct := Integer((UsedBytes * 100) div TotalBytes);
    if UsedPct > 100 then UsedPct := 100;
    if UsedPct < 0 then UsedPct := 0;

    DiskSubLabel.Caption := FormatDiskSize(UsedBytes) + ' used of ' + FormatDiskSize(TotalBytes) + '  (' + IntToStr(UsedPct) + '% used)';

    FillWidth := Integer((UsedBytes * DiskBarWidth) div TotalBytes);
    if (UsedBytes > 0) and (FillWidth < 14) then
      FillWidth := 14;
    DrawDiskUsageBar(FillWidth);

    // Check against minimum comfortable installation requirement (~500 MB)
    HasEnoughSpace := (FreeBytes >= 524288000);

    AvailValueLabel.Caption := FormatDiskSize(FreeBytes) + ' free';
    if HasEnoughSpace then
    begin
      AvailValueLabel.Font.Color := $3D8015; // Emerald Green (#15803D)
      AvailDot.Color := $4AA316;             // Green dot (#16A34A)
      StatusBadgeBorder.Color := $ACEF86;    // Soft Green border (#86EFAC)
      StatusBadgeInner.Color := $F4FDF0;     // Mint fill (#F0FDF4)
      StatusBadgeLabel.Font.Color := $3D8015;
      StatusBadgeLabel.Caption := #$2713 + ' Ready to Install';
    end
    else
    begin
      AvailValueLabel.Font.Color := $2626DC; // Red (#DC2626)
      AvailDot.Color := $2626DC;             // Red dot (#DC2626)
      StatusBadgeBorder.Color := $A5A5FC;    // Soft Red border (#FCA5A5)
      StatusBadgeInner.Color := $F2F2FE;     // Soft Rose fill (#FEF2F2)
      StatusBadgeLabel.Font.Color := $2626DC;
      StatusBadgeLabel.Caption := '! Low Disk Space';
    end;
  end
  else
  begin
    DiskSubLabel.Caption := 'Unable to read drive capacity';
    DrawDiskUsageBar(0);
    AvailValueLabel.Caption := 'Unavailable';
    AvailValueLabel.Font.Color := $8B7464;
    AvailDot.Color := $B8A394;
    StatusBadgeBorder.Color := $E1D5CB;
    StatusBadgeInner.Color := $F9F5F1;
    StatusBadgeLabel.Font.Color := $8B7464;
    StatusBadgeLabel.Caption := 'Checking...';
  end;

  // Right-align Available space group cleanly inside the card
  RightEdge := DiskCardInner.Width - ScaleX(12);
  AvailValueLabel.Left := RightEdge - AvailValueLabel.Width;
  AvailTitleLabel.Left := AvailValueLabel.Left - AvailTitleLabel.Width - ScaleX(3);
  AvailDot.Left := AvailTitleLabel.Left - AvailDot.Width - ScaleX(5);
end;

procedure DriveComboChange(Sender: TObject);
begin
  UpdateSelectedDriveInfo;
end;

procedure UpdateLicenseRadioState(Sender: TObject);
begin
  if (LicenseAgreementPage <> nil) and (WizardForm.CurPageID = LicenseAgreementPage.ID) then
    WizardForm.NextButton.Enabled := LicenseAcceptRadio.Checked;
end;

procedure FinishLaunchCheckClick(Sender: TObject);
begin
  if WizardForm.RunList.Items.Count > 0 then
    WizardForm.RunList.Checked[0] := FinishLaunchCheck.Checked;
end;

procedure LocateExeClick(Sender: TObject);
var
  ExePath: String;
  ErrorCode: Integer;
begin
  ExePath := ExpandConstant('{app}\{#AppExeName}');
  if FileExists(ExePath) then
    ShellExec('open', 'explorer.exe', '/select,"' + ExePath + '"', '', SW_SHOWNORMAL, ewNoWait, ErrorCode)
  else
    ShellExec('open', 'explorer.exe', '"' + ExpandConstant('{app}') + '"', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
end;

procedure PopulateDrives;
var
  Mask: DWORD;
  I, Count, DefaultIdx: Integer;
  Letter, DriveStr, DriveRoot, DisplayText: String;
  FreeBytes, TotalBytes: Int64;
begin
  DriveCombo.Items.Clear;
  Count := 0;
  DefaultIdx := 0;
  SetArrayLength(DriveLetters, 0);

  Mask := GetLogicalDrives;
  for I := 0 to 25 do
  begin
    if (Mask and (1 shl I)) <> 0 then
    begin
      Letter := Chr(Ord('A') + I);
      DriveStr := Letter + ':';
      DriveRoot := DriveStr + '\';
      if GetDriveType(DriveRoot) = DRIVE_FIXED then
      begin
        SetArrayLength(DriveLetters, Count + 1);
        DriveLetters[Count] := DriveStr;

        if GetSpaceOnDisk64(DriveRoot, FreeBytes, TotalBytes) then
          DisplayText := GetDriveDisplayName(DriveStr) + '  -  ' + FormatDiskSize(FreeBytes) + ' available'
        else
          DisplayText := GetDriveDisplayName(DriveStr);

        DriveCombo.Items.Add(DisplayText);

        if Uppercase(DriveStr) = Uppercase(OsDrive) then
          DefaultIdx := Count;

        Count := Count + 1;
      end;
    end;
  end;

  if Count > 0 then
  begin
    DriveCombo.ItemIndex := DefaultIdx;
    UpdateSelectedDriveInfo;
  end;
end;

procedure InitializeWizard;
var
  FontPath, DefaultDir: String;
  FullEditWidth, FinishLeft, FinishWidth: Integer;
  LicenseBytes: AnsiString;
begin
  // Extract and register custom Poiret One font privately for the setup wizard
  try
    ExtractTemporaryFile('PoiretOne-Regular.ttf');
    FontPath := ExpandConstant('{tmp}\PoiretOne-Regular.ttf');
    AddFontResourceEx(FontPath, FR_PRIVATE, 0);
  except
  end;

  // Extract custom header logo, drive icon, finish icons, license text, and 3D disk usage bar assets
  try
    ExtractTemporaryFile('AnzeeLogo_Header.bmp');
    ExtractTemporaryFile('Drive_Icon.bmp');
    ExtractTemporaryFile('Track_BG.bmp');
    ExtractTemporaryFile('Bar_Fill.bmp');
    ExtractTemporaryFile('Bar_Cap.bmp');
    ExtractTemporaryFile('WinStart_Icon.bmp');
    ExtractTemporaryFile('FolderOpen_Icon.bmp');
    ExtractTemporaryFile('ANZEE_LICENSE.txt');
  except
  end;

  TrackBmp := TBitmap.Create;
  TrackBmp.LoadFromFile(ExpandConstant('{tmp}\Track_BG.bmp'));
  BarBmp := TBitmap.Create;
  BarBmp.LoadFromFile(ExpandConstant('{tmp}\Bar_Fill.bmp'));
  CapBmp := TBitmap.Create;
  CapBmp.LoadFromFile(ExpandConstant('{tmp}\Bar_Cap.bmp'));

  // Set wizard client height with spacious room for the disk space card
  WizardForm.ClientHeight := 464;
  WizardForm.OuterNotebook.Top := 62;
  WizardForm.OuterNotebook.Height := 354;

  // Align page icon (WizardSmallBitmapImage) with page controls
  WizardForm.WizardSmallBitmapImage.Left := WizardForm.InnerNotebook.Left + WizardForm.InnerNotebook.Width - WizardForm.WizardSmallBitmapImage.Width;

  // Align PageNameLabel with PageDescriptionLabel (move right) and make description bold like PageNameLabel
  WizardForm.PageNameLabel.Left := WizardForm.PageDescriptionLabel.Left;
  WizardForm.PageNameLabel.Width := WizardForm.WizardSmallBitmapImage.Left - WizardForm.PageNameLabel.Left - ScaleX(8);
  WizardForm.PageDescriptionLabel.Width := WizardForm.WizardSmallBitmapImage.Left - WizardForm.PageDescriptionLabel.Left - ScaleX(8);
  WizardForm.PageDescriptionLabel.Font.Style := [fsBold];

  // Position bevel divider and bottom buttons with native standard margins
  WizardForm.Bevel.Top := 416;
  WizardForm.BeveledLabel.Top := 416 - 7;
  WizardForm.BackButton.Top := 429;
  WizardForm.NextButton.Top := 429;
  WizardForm.CancelButton.Top := 429;

  // Create custom 62px header panel (Solid White, no subtitle line)
  CustomTitleBar := TPanel.Create(WizardForm);
  CustomTitleBar.Parent := WizardForm;
  CustomTitleBar.Left := 0;
  CustomTitleBar.Top := 0;
  CustomTitleBar.Width := WizardForm.ClientWidth;
  CustomTitleBar.Height := 62;
  CustomTitleBar.ParentBackground := False;
  CustomTitleBar.Color := clWhite;
  CustomTitleBar.BevelOuter := bvNone;

  // Bottom 1px divider line (#ECECEC)
  HeaderBorder := TPanel.Create(WizardForm);
  HeaderBorder.Parent := CustomTitleBar;
  HeaderBorder.Left := 0;
  HeaderBorder.Top := 61;
  HeaderBorder.Width := CustomTitleBar.Width;
  HeaderBorder.Height := 1;
  HeaderBorder.ParentBackground := False;
  HeaderBorder.Color := $ECECEC;
  HeaderBorder.BevelOuter := bvNone;

  // Header Logo Image: AnzeeLogo
  LogoImage := TBitmapImage.Create(WizardForm);
  LogoImage.Parent := CustomTitleBar;
  LogoImage.Left := 18;
  LogoImage.Top := 15;
  LogoImage.Width := 78;
  LogoImage.Height := 31;
  LogoImage.AutoSize := False;
  LogoImage.Stretch := True;
  try
    LogoImage.Bitmap.LoadFromFile(ExpandConstant('{tmp}\AnzeeLogo_Header.bmp'));
  except
  end;

  // Heading label: "AI Desktop App" (Poiret One)
  TitleLabel := TLabel.Create(WizardForm);
  TitleLabel.Parent := CustomTitleBar;
  TitleLabel.Left := 102;
  TitleLabel.Top := 7;
  TitleLabel.Caption := 'AI Desktop App';
  TitleLabel.Font.Name := 'Poiret One';
  TitleLabel.Font.Size := 22;
  TitleLabel.Font.Style := [];
  TitleLabel.Font.Color := $000000;
  TitleLabel.Transparent := True;

  // Header "LICENSE AGREEMENT" label (shown centered on same line as logo on License Agreement page)
  HeaderLicenseLabel := TLabel.Create(WizardForm);
  HeaderLicenseLabel.Parent := CustomTitleBar;
  HeaderLicenseLabel.AutoSize := False;
  HeaderLicenseLabel.Alignment := taCenter;
  HeaderLicenseLabel.Left := TitleLabel.Left + TitleLabel.Width + ScaleX(8);
  HeaderLicenseLabel.Top := 21;
  HeaderLicenseLabel.Width := CustomTitleBar.Width - HeaderLicenseLabel.Left - ScaleX(12);
  HeaderLicenseLabel.Height := 24;
  HeaderLicenseLabel.Caption := 'LICENSE AGREEMENT';
  HeaderLicenseLabel.Font.Name := 'Segoe UI';
  HeaderLicenseLabel.Font.Size := 11;
  HeaderLicenseLabel.Font.Style := [fsBold];
  HeaderLicenseLabel.Font.Color := $2A170F;
  HeaderLicenseLabel.Transparent := True;
  HeaderLicenseLabel.Visible := False;

  // Capture OS drive and fixed relative installation subpath
  DefaultDir := WizardForm.DirEdit.Text;
  OsDrive := Uppercase(ExtractFileDrive(ExpandConstant('{win}')));
  if OsDrive = '' then
    OsDrive := Uppercase(ExtractFileDrive(DefaultDir));

  if (Length(DefaultDir) >= 3) and (DefaultDir[2] = ':') then
    FixedRelativeSubPath := Copy(DefaultDir, 3, Length(DefaultDir) - 2)
  else
    FixedRelativeSubPath := '\Programs\Anzee Private AI';

  // Lock destination folder name and path (user can only change drive letter)
  FullEditWidth := (WizardForm.DirBrowseButton.Left + WizardForm.DirBrowseButton.Width) - WizardForm.DirEdit.Left;
  WizardForm.DirBrowseButton.Visible := False;
  WizardForm.DirBrowseButton.Enabled := False;

  WizardForm.DirEdit.Width := FullEditWidth;
  WizardForm.DirEdit.ReadOnly := True;
  WizardForm.DirEdit.Color := clBtnFace;
  WizardForm.DirEdit.TabStop := False;

  // Hide raw plain DiskSpaceLabel (its value is shown inside the styled Storage Card)
  WizardForm.DiskSpaceLabel.Visible := False;

  // Drive selector label
  DriveLabel := TLabel.Create(WizardForm);
  DriveLabel.Parent := WizardForm.SelectDirPage;
  DriveLabel.Left := WizardForm.DirEdit.Left;
  DriveLabel.Top := WizardForm.DirEdit.Top + WizardForm.DirEdit.Height + ScaleY(10);
  DriveLabel.Caption := 'Select Installation Drive:';
  DriveLabel.Font.Name := 'Segoe UI';
  DriveLabel.Font.Size := 9;
  DriveLabel.Font.Style := [fsBold];
  DriveLabel.Font.Color := $2A170F;
  DriveLabel.Transparent := True;

  // Drive selector dropdown (lists fixed drives with OS drive default and free space)
  DriveCombo := TNewComboBox.Create(WizardForm);
  DriveCombo.Parent := WizardForm.SelectDirPage;
  DriveCombo.Style := csDropDownList;
  DriveCombo.Left := WizardForm.DirEdit.Left;
  DriveCombo.Top := DriveLabel.Top + DriveLabel.Height + ScaleY(4);
  DriveCombo.Width := FullEditWidth;
  DriveCombo.OnChange := @DriveComboChange;

  // --- Professional Disk Space Card UI ---
  DiskCardBorder := TPanel.Create(WizardForm);
  DiskCardBorder.Parent := WizardForm.SelectDirPage;
  DiskCardBorder.Left := WizardForm.DirEdit.Left;
  DiskCardBorder.Top := DriveCombo.Top + DriveCombo.Height + ScaleY(12);
  DiskCardBorder.Width := FullEditWidth;
  DiskCardBorder.Height := ScaleY(106);
  DiskCardBorder.ParentBackground := False;
  DiskCardBorder.Color := $E1D5CB; // Crisp slate border (#CBD5E1)
  DiskCardBorder.BevelOuter := bvNone;

  DiskCardInner := TPanel.Create(WizardForm);
  DiskCardInner.Parent := DiskCardBorder;
  DiskCardInner.Left := 1;
  DiskCardInner.Top := 1;
  DiskCardInner.Width := DiskCardBorder.Width - 2;
  DiskCardInner.Height := DiskCardBorder.Height - 2;
  DiskCardInner.ParentBackground := False;
  DiskCardInner.Color := clWhite;
  DiskCardInner.BevelOuter := bvNone;

  // Top 3px brand-blue accent strip
  DiskCardAccent := TPanel.Create(WizardForm);
  DiskCardAccent.Parent := DiskCardInner;
  DiskCardAccent.Left := 0;
  DiskCardAccent.Top := 0;
  DiskCardAccent.Width := DiskCardInner.Width;
  DiskCardAccent.Height := 3;
  DiskCardAccent.ParentBackground := False;
  DiskCardAccent.Color := $EB6325; // Brand blue (#2563EB)
  DiskCardAccent.BevelOuter := bvNone;

  // Crisp SSD/Hard Drive Icon
  DiskIconImage := TBitmapImage.Create(WizardForm);
  DiskIconImage.Parent := DiskCardInner;
  DiskIconImage.Left := ScaleX(12);
  DiskIconImage.Top := ScaleY(12);
  DiskIconImage.Width := 32;
  DiskIconImage.Height := 32;
  DiskIconImage.AutoSize := False;
  DiskIconImage.Stretch := True;
  try
    DiskIconImage.Bitmap.LoadFromFile(ExpandConstant('{tmp}\Drive_Icon.bmp'));
  except
  end;

  // Drive Name & OS tag
  DiskTitleLabel := TLabel.Create(WizardForm);
  DiskTitleLabel.Parent := DiskCardInner;
  DiskTitleLabel.Left := DiskIconImage.Left + DiskIconImage.Width + ScaleX(10);
  DiskTitleLabel.Top := ScaleY(12);
  DiskTitleLabel.Font.Name := 'Segoe UI';
  DiskTitleLabel.Font.Size := 9;
  DiskTitleLabel.Font.Style := [fsBold];
  DiskTitleLabel.Font.Color := $2A170F; // Slate 900 (#0F172A)
  DiskTitleLabel.Transparent := True;
  DiskTitleLabel.Caption := 'Local Disk';

  // Used / Total capacity subtitle
  DiskSubLabel := TLabel.Create(WizardForm);
  DiskSubLabel.Parent := DiskCardInner;
  DiskSubLabel.Left := DiskTitleLabel.Left;
  DiskSubLabel.Top := ScaleY(29);
  DiskSubLabel.Font.Name := 'Segoe UI';
  DiskSubLabel.Font.Size := 8;
  DiskSubLabel.Font.Color := $8B7464; // Slate 500 (#64748B)
  DiskSubLabel.Transparent := True;
  DiskSubLabel.Caption := '';

  // Status Pill Badge (top-right inside card)
  StatusBadgeBorder := TPanel.Create(WizardForm);
  StatusBadgeBorder.Parent := DiskCardInner;
  StatusBadgeBorder.Width := ScaleX(108);
  StatusBadgeBorder.Height := ScaleY(22);
  StatusBadgeBorder.Left := DiskCardInner.Width - ScaleX(12) - StatusBadgeBorder.Width;
  StatusBadgeBorder.Top := ScaleY(14);
  StatusBadgeBorder.ParentBackground := False;
  StatusBadgeBorder.Color := $ACEF86;
  StatusBadgeBorder.BevelOuter := bvNone;

  StatusBadgeInner := TPanel.Create(WizardForm);
  StatusBadgeInner.Parent := StatusBadgeBorder;
  StatusBadgeInner.Left := 1;
  StatusBadgeInner.Top := 1;
  StatusBadgeInner.Width := StatusBadgeBorder.Width - 2;
  StatusBadgeInner.Height := StatusBadgeBorder.Height - 2;
  StatusBadgeInner.ParentBackground := False;
  StatusBadgeInner.Color := $F4FDF0;
  StatusBadgeInner.BevelOuter := bvNone;

  StatusBadgeLabel := TLabel.Create(WizardForm);
  StatusBadgeLabel.Parent := StatusBadgeInner;
  StatusBadgeLabel.AutoSize := False;
  StatusBadgeLabel.Left := 0;
  StatusBadgeLabel.Top := ScaleY(3);
  StatusBadgeLabel.Width := StatusBadgeInner.Width;
  StatusBadgeLabel.Height := StatusBadgeInner.Height - ScaleY(4);
  StatusBadgeLabel.Alignment := taCenter;
  StatusBadgeLabel.Font.Name := 'Segoe UI';
  StatusBadgeLabel.Font.Size := 8;
  StatusBadgeLabel.Font.Style := [fsBold];
  StatusBadgeLabel.Font.Color := $3D8015;
  StatusBadgeLabel.Transparent := True;
  StatusBadgeLabel.Caption := #$2713 + ' Ready to Install';

  // 3D Blue Disk Space Bar
  DiskBarWidth := DiskCardInner.Width - ScaleX(24);
  DiskBarImage := TBitmapImage.Create(WizardForm);
  DiskBarImage.Parent := DiskCardInner;
  DiskBarImage.Left := ScaleX(12);
  DiskBarImage.Top := ScaleY(52);
  DiskBarImage.Width := DiskBarWidth;
  DiskBarImage.Height := 19;
  DiskBarImage.AutoSize := False;
  DiskBarImage.Stretch := False;
  DiskBarImage.Bitmap.Width := DiskBarWidth;
  DiskBarImage.Bitmap.Height := 19;

  // Bottom Row Left: Blue Dot + Required Space
  ReqDot := TPanel.Create(WizardForm);
  ReqDot.Parent := DiskCardInner;
  ReqDot.Left := ScaleX(12);
  ReqDot.Top := ScaleY(82);
  ReqDot.Width := ScaleX(8);
  ReqDot.Height := ScaleY(8);
  ReqDot.ParentBackground := False;
  ReqDot.Color := $EB6325; // Brand blue (#2563EB)
  ReqDot.BevelOuter := bvNone;

  ReqTitleLabel := TLabel.Create(WizardForm);
  ReqTitleLabel.Parent := DiskCardInner;
  ReqTitleLabel.Left := ReqDot.Left + ReqDot.Width + ScaleX(5);
  ReqTitleLabel.Top := ScaleY(78);
  ReqTitleLabel.Font.Name := 'Segoe UI';
  ReqTitleLabel.Font.Size := 8;
  ReqTitleLabel.Font.Color := $8B7464;
  ReqTitleLabel.Transparent := True;
  ReqTitleLabel.Caption := 'Required:';

  ReqValueLabel := TLabel.Create(WizardForm);
  ReqValueLabel.Parent := DiskCardInner;
  ReqValueLabel.Left := ReqTitleLabel.Left + ReqTitleLabel.Width + ScaleX(3);
  ReqValueLabel.Top := ScaleY(78);
  ReqValueLabel.Font.Name := 'Segoe UI';
  ReqValueLabel.Font.Size := 8;
  ReqValueLabel.Font.Style := [fsBold];
  ReqValueLabel.Font.Color := $2A170F;
  ReqValueLabel.Transparent := True;
  ReqValueLabel.Caption := '';

  // Bottom Row Right: Green/Red Dot + Available Disk Space
  AvailDot := TPanel.Create(WizardForm);
  AvailDot.Parent := DiskCardInner;
  AvailDot.Left := ScaleX(200);
  AvailDot.Top := ScaleY(82);
  AvailDot.Width := ScaleX(8);
  AvailDot.Height := ScaleY(8);
  AvailDot.ParentBackground := False;
  AvailDot.Color := $4AA316; // Emerald green (#16A34A)
  AvailDot.BevelOuter := bvNone;

  AvailTitleLabel := TLabel.Create(WizardForm);
  AvailTitleLabel.Parent := DiskCardInner;
  AvailTitleLabel.Left := ScaleX(212);
  AvailTitleLabel.Top := ScaleY(78);
  AvailTitleLabel.Font.Name := 'Segoe UI';
  AvailTitleLabel.Font.Size := 8;
  AvailTitleLabel.Font.Color := $8B7464;
  AvailTitleLabel.Transparent := True;
  AvailTitleLabel.Caption := 'Available:';

  AvailValueLabel := TLabel.Create(WizardForm);
  AvailValueLabel.Parent := DiskCardInner;
  AvailValueLabel.Left := ScaleX(270);
  AvailValueLabel.Top := ScaleY(78);
  AvailValueLabel.Font.Name := 'Segoe UI';
  AvailValueLabel.Font.Size := 8;
  AvailValueLabel.Font.Style := [fsBold];
  AvailValueLabel.Font.Color := $3D8015;
  AvailValueLabel.Transparent := True;
  AvailValueLabel.Caption := '';

  PopulateDrives;

  // Save original InnerNotebook geometry and simplify Select Additional Tasks page
  OrigInnerNotebookTop := WizardForm.InnerNotebook.Top;
  OrigInnerNotebookHeight := WizardForm.InnerNotebook.Height;

  WizardForm.SelectTasksLabel.Visible := False;
  WizardForm.TasksList.Top := WizardForm.SelectTasksLabel.Top;
  WizardForm.TasksList.Height := ScaleY(40);
  if WizardForm.TasksList.Items.Count > 0 then
    WizardForm.TasksList.Checked[0] := False;

  // Dedicated Wizard page for Minimum System Requirements
  SysReqPage := CreateOutputMsgPage(
    wpSelectTasks,
    'System Requirements',
    'Verify your computer meets the minimum hardware specifications',
    'Anzee Private AI runs advanced artificial intelligence engines directly on your computer without transmitting data to any cloud service.'#13#10#13#10 +
    'Please verify that your system meets or exceeds the following requirements:'#13#10#13#10 +
    '  • Memory (RAM): 16 GB RAM minimum (Required to load and run AI engines locally)'#13#10 +
    '  • Operating System: Windows 10 or Windows 11 (64-bit required)'#13#10 +
    '  • Storage: 3 GB available disk space'#13#10 +
    '  • Network: Internet connection required on first launch to download an AI engine inside the app'#13#10#13#10 +
    'Click Next to continue if your system meets these specifications.');

  // Dedicated License Agreement page shown right before Install
  LicenseAgreementPage := CreateCustomPage(SysReqPage.ID, '', '');

  LicenseInstructionLabel := TLabel.Create(WizardForm);
  LicenseInstructionLabel.Parent := LicenseAgreementPage.Surface;
  LicenseInstructionLabel.AutoSize := False;
  LicenseInstructionLabel.WordWrap := True;
  LicenseInstructionLabel.Left := 0;
  LicenseInstructionLabel.Top := 0;
  LicenseInstructionLabel.Width := LicenseAgreementPage.SurfaceWidth;
  LicenseInstructionLabel.Height := ScaleY(34);
  LicenseInstructionLabel.Font.Name := 'Segoe UI';
  LicenseInstructionLabel.Font.Size := 9;
  LicenseInstructionLabel.Font.Color := $2A170F;
  LicenseInstructionLabel.Transparent := True;
  LicenseInstructionLabel.Caption := 'Please read and understand the entire agreement - for your convenience, a vertical scroll bar is supplied.';

  LicenseAgreementMemo := TNewMemo.Create(WizardForm);
  LicenseAgreementMemo.Parent := LicenseAgreementPage.Surface;
  LicenseAgreementMemo.Left := 0;
  LicenseAgreementMemo.Top := ScaleY(38);
  LicenseAgreementMemo.Width := LicenseAgreementPage.SurfaceWidth;
  LicenseAgreementMemo.Height := ScaleY(226);
  LicenseAgreementMemo.ScrollBars := ssVertical;
  LicenseAgreementMemo.ReadOnly := True;
  LicenseAgreementMemo.WordWrap := True;
  LicenseAgreementMemo.Color := clWhite;
  LicenseAgreementMemo.Font.Name := 'Segoe UI';
  LicenseAgreementMemo.Font.Size := 9;
  LicenseAgreementMemo.Font.Color := $2A170F;
  try
    if LoadStringFromFile(ExpandConstant('{tmp}\ANZEE_LICENSE.txt'), LicenseBytes) then
      LicenseAgreementMemo.Text := Utf8Decode(LicenseBytes);
  except
  end;

  LicenseAcceptRadio := TNewRadioButton.Create(WizardForm);
  LicenseAcceptRadio.Parent := LicenseAgreementPage.Surface;
  LicenseAcceptRadio.Left := 0;
  LicenseAcceptRadio.Top := ScaleY(274);
  LicenseAcceptRadio.Width := LicenseAgreementPage.SurfaceWidth;
  LicenseAcceptRadio.Height := ScaleY(18);
  LicenseAcceptRadio.Caption := 'I &accept the agreement';
  LicenseAcceptRadio.OnClick := @UpdateLicenseRadioState;

  LicenseRejectRadio := TNewRadioButton.Create(WizardForm);
  LicenseRejectRadio.Parent := LicenseAgreementPage.Surface;
  LicenseRejectRadio.Left := 0;
  LicenseRejectRadio.Top := ScaleY(296);
  LicenseRejectRadio.Width := LicenseAgreementPage.SurfaceWidth;
  LicenseRejectRadio.Height := ScaleY(18);
  LicenseRejectRadio.Caption := 'I &do not accept the agreement';
  LicenseRejectRadio.Checked := True;
  LicenseRejectRadio.OnClick := @UpdateLicenseRadioState;

  // --- Custom Styled Final Completion Screen (wpFinished) ---
  WizardForm.WizardBitmapImage2.Width := ScaleX(148);
  FinishLeft := ScaleX(160);
  FinishWidth := WizardForm.ClientWidth - FinishLeft - ScaleX(14);

  WizardForm.FinishedHeadingLabel.Left := FinishLeft;
  WizardForm.FinishedHeadingLabel.Top := ScaleY(10);
  WizardForm.FinishedHeadingLabel.Width := FinishWidth;
  WizardForm.FinishedHeadingLabel.Height := ScaleY(46);

  // Hide default FinishedLabel and RunList (replaced by the 3 structured launch cards)
  WizardForm.FinishedLabel.Visible := False;
  WizardForm.RunList.Visible := False;

  FinishIntroLabel := TLabel.Create(WizardForm);
  FinishIntroLabel.Parent := WizardForm.FinishedPage;
  FinishIntroLabel.AutoSize := False;
  FinishIntroLabel.WordWrap := True;
  FinishIntroLabel.Left := FinishLeft;
  FinishIntroLabel.Top := ScaleY(56);
  FinishIntroLabel.Width := FinishWidth;
  FinishIntroLabel.Height := ScaleY(32);
  FinishIntroLabel.Font.Name := 'Segoe UI';
  FinishIntroLabel.Font.Size := 8;
  FinishIntroLabel.Font.Color := $2A170F;
  FinishIntroLabel.Transparent := True;
  FinishIntroLabel.Caption := 'Setup has finished installing {#AppName} on your computer.' + #13#10 +
                              'You can launch and enter the application in 3 ways:';

  // Card 1: Launch directly on finish
  FinishCard1Border := TPanel.Create(WizardForm);
  FinishCard1Border.Parent := WizardForm.FinishedPage;
  FinishCard1Border.Left := FinishLeft;
  FinishCard1Border.Top := ScaleY(92);
  FinishCard1Border.Width := FinishWidth;
  FinishCard1Border.Height := ScaleY(68);
  FinishCard1Border.ParentBackground := False;
  FinishCard1Border.Color := $EBE7E5;
  FinishCard1Border.BevelOuter := bvNone;

  FinishCard1Inner := TPanel.Create(WizardForm);
  FinishCard1Inner.Parent := FinishCard1Border;
  FinishCard1Inner.Left := 1;
  FinishCard1Inner.Top := 1;
  FinishCard1Inner.Width := FinishCard1Border.Width - 2;
  FinishCard1Inner.Height := FinishCard1Border.Height - 2;
  FinishCard1Inner.ParentBackground := False;
  FinishCard1Inner.Color := $F6F4F3;
  FinishCard1Inner.BevelOuter := bvNone;

  FinishCard1Title := TLabel.Create(WizardForm);
  FinishCard1Title.Parent := FinishCard1Inner;
  FinishCard1Title.Left := ScaleX(10);
  FinishCard1Title.Top := ScaleY(7);
  FinishCard1Title.Font.Name := 'Segoe UI';
  FinishCard1Title.Font.Size := 8;
  FinishCard1Title.Font.Style := [fsBold];
  FinishCard1Title.Font.Color := $271811;
  FinishCard1Title.Transparent := True;
  FinishCard1Title.Caption := '1. Launch directly on finish';

  FinishLaunchCheck := TNewCheckBox.Create(WizardForm);
  FinishLaunchCheck.Parent := FinishCard1Inner;
  FinishLaunchCheck.Left := ScaleX(10);
  FinishLaunchCheck.Top := ScaleY(25);
  FinishLaunchCheck.Width := FinishCard1Inner.Width - ScaleX(20);
  FinishLaunchCheck.Height := ScaleY(18);
  FinishLaunchCheck.Color := $F6F4F3;
  FinishLaunchCheck.Font.Name := 'Segoe UI';
  FinishLaunchCheck.Font.Size := 8;
  FinishLaunchCheck.Font.Color := $271811;
  FinishLaunchCheck.Caption := 'Launch {#AppName}';
  FinishLaunchCheck.Checked := True;
  FinishLaunchCheck.OnClick := @FinishLaunchCheckClick;

  FinishCard1Sub := TLabel.Create(WizardForm);
  FinishCard1Sub.Parent := FinishCard1Inner;
  FinishCard1Sub.AutoSize := False;
  FinishCard1Sub.WordWrap := True;
  FinishCard1Sub.Left := ScaleX(26);
  FinishCard1Sub.Top := ScaleY(44);
  FinishCard1Sub.Width := FinishCard1Inner.Width - ScaleX(32);
  FinishCard1Sub.Height := ScaleY(20);
  FinishCard1Sub.Font.Name := 'Segoe UI';
  FinishCard1Sub.Font.Size := 7;
  FinishCard1Sub.Font.Color := $80726B;
  FinishCard1Sub.Transparent := True;
  FinishCard1Sub.Caption := '(Click the ''Finish'' button below to start the application immediately)';

  // Card 2: Via Windows Start Menu
  FinishCard2Border := TPanel.Create(WizardForm);
  FinishCard2Border.Parent := WizardForm.FinishedPage;
  FinishCard2Border.Left := FinishLeft;
  FinishCard2Border.Top := ScaleY(167);
  FinishCard2Border.Width := FinishWidth;
  FinishCard2Border.Height := ScaleY(48);
  FinishCard2Border.ParentBackground := False;
  FinishCard2Border.Color := $EBE7E5;
  FinishCard2Border.BevelOuter := bvNone;

  FinishCard2Inner := TPanel.Create(WizardForm);
  FinishCard2Inner.Parent := FinishCard2Border;
  FinishCard2Inner.Left := 1;
  FinishCard2Inner.Top := 1;
  FinishCard2Inner.Width := FinishCard2Border.Width - 2;
  FinishCard2Inner.Height := FinishCard2Border.Height - 2;
  FinishCard2Inner.ParentBackground := False;
  FinishCard2Inner.Color := $F6F4F3;
  FinishCard2Inner.BevelOuter := bvNone;

  FinishCard2Title := TLabel.Create(WizardForm);
  FinishCard2Title.Parent := FinishCard2Inner;
  FinishCard2Title.Left := ScaleX(10);
  FinishCard2Title.Top := ScaleY(7);
  FinishCard2Title.Font.Name := 'Segoe UI';
  FinishCard2Title.Font.Size := 8;
  FinishCard2Title.Font.Style := [fsBold];
  FinishCard2Title.Font.Color := $271811;
  FinishCard2Title.Transparent := True;
  FinishCard2Title.Caption := '2. Via Windows Start Menu';

  FinishStartIcon := TBitmapImage.Create(WizardForm);
  FinishStartIcon.Parent := FinishCard2Inner;
  FinishStartIcon.Left := ScaleX(10);
  FinishStartIcon.Top := ScaleY(25);
  FinishStartIcon.Width := 14;
  FinishStartIcon.Height := 14;
  FinishStartIcon.AutoSize := False;
  FinishStartIcon.Stretch := True;
  try
    FinishStartIcon.Bitmap.LoadFromFile(ExpandConstant('{tmp}\WinStart_Icon.bmp'));
  except
  end;

  FinishCard2Text := TLabel.Create(WizardForm);
  FinishCard2Text.Parent := FinishCard2Inner;
  FinishCard2Text.Left := ScaleX(29);
  FinishCard2Text.Top := ScaleY(24);
  FinishCard2Text.Font.Name := 'Segoe UI';
  FinishCard2Text.Font.Size := 8;
  FinishCard2Text.Font.Color := $37291F;
  FinishCard2Text.Transparent := True;
  FinishCard2Text.Caption := 'Go to Start > All Apps > {#AppName}';

  // Card 3: From Installation Directory (shows actual installed exe path & locates it in Explorer)
  FinishCard3Border := TPanel.Create(WizardForm);
  FinishCard3Border.Parent := WizardForm.FinishedPage;
  FinishCard3Border.Left := FinishLeft;
  FinishCard3Border.Top := ScaleY(222);
  FinishCard3Border.Width := FinishWidth;
  FinishCard3Border.Height := ScaleY(78);
  FinishCard3Border.ParentBackground := False;
  FinishCard3Border.Color := $EBE7E5;
  FinishCard3Border.BevelOuter := bvNone;

  FinishCard3Inner := TPanel.Create(WizardForm);
  FinishCard3Inner.Parent := FinishCard3Border;
  FinishCard3Inner.Left := 1;
  FinishCard3Inner.Top := 1;
  FinishCard3Inner.Width := FinishCard3Border.Width - 2;
  FinishCard3Inner.Height := FinishCard3Border.Height - 2;
  FinishCard3Inner.ParentBackground := False;
  FinishCard3Inner.Color := $F6F4F3;
  FinishCard3Inner.BevelOuter := bvNone;

  FinishCard3Title := TLabel.Create(WizardForm);
  FinishCard3Title.Parent := FinishCard3Inner;
  FinishCard3Title.Left := ScaleX(10);
  FinishCard3Title.Top := ScaleY(7);
  FinishCard3Title.Font.Name := 'Segoe UI';
  FinishCard3Title.Font.Size := 8;
  FinishCard3Title.Font.Style := [fsBold];
  FinishCard3Title.Font.Color := $271811;
  FinishCard3Title.Transparent := True;
  FinishCard3Title.Caption := '3. From Installation Directory';

  FinishLocateLink := TLabel.Create(WizardForm);
  FinishLocateLink.Parent := FinishCard3Inner;
  FinishLocateLink.Font.Name := 'Segoe UI';
  FinishLocateLink.Font.Size := 8;
  FinishLocateLink.Font.Style := [fsBold, fsUnderline];
  FinishLocateLink.Font.Color := $EB6325;
  FinishLocateLink.Transparent := True;
  FinishLocateLink.Cursor := crHandPoint;
  FinishLocateLink.Caption := 'Locate File';
  FinishLocateLink.Top := ScaleY(7);
  FinishLocateLink.Left := FinishCard3Inner.Width - FinishLocateLink.Width - ScaleX(10);
  FinishLocateLink.OnClick := @LocateExeClick;

  FinishDirIcon := TBitmapImage.Create(WizardForm);
  FinishDirIcon.Parent := FinishCard3Inner;
  FinishDirIcon.Left := ScaleX(10);
  FinishDirIcon.Top := ScaleY(26);
  FinishDirIcon.Width := 14;
  FinishDirIcon.Height := 14;
  FinishDirIcon.AutoSize := False;
  FinishDirIcon.Stretch := True;
  try
    FinishDirIcon.Bitmap.LoadFromFile(ExpandConstant('{tmp}\FolderOpen_Icon.bmp'));
  except
  end;

  FinishDirPathLabel := TLabel.Create(WizardForm);
  FinishDirPathLabel.Parent := FinishCard3Inner;
  FinishDirPathLabel.AutoSize := False;
  FinishDirPathLabel.WordWrap := True;
  FinishDirPathLabel.Left := ScaleX(29);
  FinishDirPathLabel.Top := ScaleY(24);
  FinishDirPathLabel.Width := FinishCard3Inner.Width - ScaleX(38);
  FinishDirPathLabel.Height := ScaleY(48);
  FinishDirPathLabel.Font.Name := 'Segoe UI';
  FinishDirPathLabel.Font.Size := 8;
  FinishDirPathLabel.Font.Color := $37291F;
  FinishDirPathLabel.Transparent := True;
  FinishDirPathLabel.Cursor := crHandPoint;
  FinishDirPathLabel.OnClick := @LocateExeClick;
  FinishDirPathLabel.Caption := '';

  FinishExitLabel := TLabel.Create(WizardForm);
  FinishExitLabel.Parent := WizardForm.FinishedPage;
  FinishExitLabel.Left := FinishLeft;
  FinishExitLabel.Top := ScaleY(310);
  FinishExitLabel.Font.Name := 'Segoe UI';
  FinishExitLabel.Font.Size := 8;
  FinishExitLabel.Font.Color := $2A170F;
  FinishExitLabel.Transparent := True;
  FinishExitLabel.Caption := 'Click Finish to exit Setup.';
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpSelectTasks then
  begin
    HeaderLicenseLabel.Visible := False;
    WizardForm.MainPanel.Visible := False;
    WizardForm.Bevel1.Visible := False;
    WizardForm.InnerNotebook.Top := ScaleY(24);
    WizardForm.InnerNotebook.Height := WizardForm.OuterNotebook.Height - ScaleY(24);
    WizardForm.NextButton.Enabled := True;
  end
  else if (LicenseAgreementPage <> nil) and (CurPageID = LicenseAgreementPage.ID) then
  begin
    HeaderLicenseLabel.Visible := True;
    WizardForm.MainPanel.Visible := False;
    WizardForm.Bevel1.Visible := False;
    WizardForm.InnerNotebook.Top := ScaleY(12);
    WizardForm.InnerNotebook.Height := WizardForm.OuterNotebook.Height - ScaleY(16);
    WizardForm.NextButton.Enabled := LicenseAcceptRadio.Checked;
    LicenseAgreementMemo.SelStart := 0;
    LicenseAgreementMemo.SelLength := 0;
  end
  else
  begin
    HeaderLicenseLabel.Visible := False;
    WizardForm.MainPanel.Visible := True;
    WizardForm.Bevel1.Visible := True;
    WizardForm.InnerNotebook.Top := OrigInnerNotebookTop;
    WizardForm.InnerNotebook.Height := OrigInnerNotebookHeight;
    WizardForm.NextButton.Enabled := True;
  end;

  if CurPageID = wpSelectDir then
  begin
    UpdateSelectedDriveInfo;
    if DriveCombo.CanFocus then
      WizardForm.ActiveControl := DriveCombo;
  end;

  if CurPageID = wpFinished then
  begin
    WizardForm.FinishedLabel.Visible := False;
    WizardForm.RunList.Visible := False;
    FinishDirPathLabel.Caption := 'Navigate to: ' + ExpandConstant('{app}\{#AppExeName}');
    if WizardForm.RunList.Items.Count > 0 then
    begin
      WizardForm.RunList.Checked[0] := FinishLaunchCheck.Checked;
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (LicenseAgreementPage <> nil) and (CurPageID = LicenseAgreementPage.ID) then
  begin
    if not LicenseAcceptRadio.Checked then
    begin
      MsgBox('You must accept the License Agreement to proceed with installation.', mbInformation, MB_OK);
      Result := False;
      Exit;
    end;
  end;

  if CurPageID = wpFinished then
  begin
    if WizardForm.RunList.Items.Count > 0 then
      WizardForm.RunList.Checked[0] := FinishLaunchCheck.Checked;
  end;
end;

function VCRedistNeedsInstall: Boolean;
var
  Installed: Cardinal;
begin
  // Check if VC++ 2015-2022 x64 is already installed in Windows Registry
  if RegQueryDWordValue(HKEY_LOCAL_MACHINE, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64', 'Installed', Installed) then
  begin
    Result := (Installed = 0);
  end
  else
  begin
    Result := True;
  end;
end;

procedure DeinitializeSetup;
begin
  try
    RemoveFontResourceEx(ExpandConstant('{tmp}\PoiretOne-Regular.ttf'), FR_PRIVATE, 0);
  except
  end;
end;
