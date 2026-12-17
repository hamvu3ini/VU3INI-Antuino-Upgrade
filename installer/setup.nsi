; VU3INI Antuino Upgrade installer. Built by build.sh, which passes VERSION, STAGE and OUTPUT.
Unicode true
!include MUI2.nsh
!include LogicLib.nsh
!include WinVer.nsh
!include x64.nsh
!include FileFunc.nsh
!define NAME "VU3INI Antuino Upgrade"
!define EXE "VU3INI Antuino Upgrade.exe"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\VU3INI_Antuino_Upgrade"
Name "${NAME} ${VERSION}"
OutFile "${OUTPUT}"
InstallDir "$PROGRAMFILES64\VU3INI\Antuino Upgrade"
InstallDirRegKey HKLM "Software\VU3INI\Antuino Upgrade" "Folder"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
CRCCheck force
BrandingText "By Sasanka Boruah -VU3INI"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "${NAME} installer"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "VU3INI"
VIAddVersionKey "LegalCopyright" "Sasanka Boruah VU3INI, GNU GPL v3"
!define MUI_ICON "app.ico"
!define MUI_UNICON "app.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Start ${NAME}"
!define MUI_FINISHPAGE_RUN_FUNCTION StartApp
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${STAGE}\licences\GPL-3.0.txt"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function StartApp
  ; through Explorer, so the app does not inherit the installer's administrator rights
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\${EXE}"'
FunctionEnd

Function .onInit
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "${NAME} needs Windows 10 or 11."
    Abort
  ${EndIf}
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "${NAME} needs 64-bit Windows."
    Abort
  ${EndIf}
  SetRegView 64
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  ${If} $0 < 393295
    MessageBox MB_ICONSTOP "The .NET Framework 4.6 that comes with Windows is missing. Please run Windows Update and try again."
    Abort
  ${EndIf}
FunctionEnd

!macro CheckRunning
  ClearErrors
  ${If} ${FileExists} "$INSTDIR\${EXE}"
    ${Do}
      ClearErrors
      FileOpen $0 "$INSTDIR\${EXE}" a
      ${IfNot} ${Errors}
        FileClose $0
        ${Break}
      ${EndIf}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Please close ${NAME} first." /SD IDCANCEL IDRETRY +2
      Abort
    ${Loop}
  ${EndIf}
!macroend

Section "${NAME}" Main
  SectionIn RO
  SetRegView 64
  SetShellVarContext all
  !insertmacro CheckRunning
  SetOutPath "$INSTDIR"
  File /r "${STAGE}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateDirectory "$SMPROGRAMS\VU3INI"
  CreateShortcut "$SMPROGRAMS\VU3INI\${NAME}.lnk" "$INSTDIR\${EXE}"
  WriteRegStr HKLM "Software\VU3INI\Antuino Upgrade" "Folder" "$INSTDIR"
  WriteRegStr HKLM "${KEY}" "DisplayName" "${NAME}"
  WriteRegStr HKLM "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${KEY}" "Publisher" "Sasanka Boruah VU3INI"
  WriteRegStr HKLM "${KEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKLM "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKLM "${KEY}" "EstimatedSize" "$0"
SectionEnd

Section "Desktop shortcut" Desktop
  SetShellVarContext all
  CreateShortcut "$DESKTOP\${NAME}.lnk" "$INSTDIR\${EXE}"
SectionEnd

Section "Uninstall"
  SetRegView 64
  SetShellVarContext all
  !insertmacro CheckRunning
  ; only what was installed, so nothing of the user's is removed if a shared folder was chosen
  RMDir /r "$INSTDIR\tools"
  RMDir /r "$INSTDIR\firmware"
  RMDir /r "$INSTDIR\driver"
  RMDir /r "$INSTDIR\licences"
  RMDir /r "$INSTDIR\source"
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\${EXE}.config"
  Delete "$INSTDIR\User guide.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  RMDir "$PROGRAMFILES64\VU3INI"
  Delete "$SMPROGRAMS\VU3INI\${NAME}.lnk"
  RMDir "$SMPROGRAMS\VU3INI"
  Delete "$DESKTOP\${NAME}.lnk"
  DeleteRegKey HKLM "${KEY}"
  DeleteRegKey HKLM "Software\VU3INI\Antuino Upgrade"
SectionEnd
