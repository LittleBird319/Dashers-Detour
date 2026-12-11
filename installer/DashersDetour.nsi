; Dasher's Detour installer.
; Installs just for the current user (no administrator prompt) into AppData\Local\Programs\Dasher's Detour.
; Never touches the best time or settings (in AppData\Roaming\Dasher's Detour), on install, update or uninstall.
; Quiet update mode, used by the game's updater:  "Dashers Detour Setup x.exe" /S /UPDATE
;   waits for the game to close, installs, and opens it again.

Unicode true
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!ifndef BUILD
  !define BUILD "..\build"
!endif

!define APP "Dasher's Detour"
!define EXE "Dashers Detour.exe"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DashersDetour"

!ifdef ICON
  Icon "${ICON}"
  UninstallIcon "${ICON}"
!endif

Name "${APP}"
OutFile "${OUTDIR}\Dashers Detour Setup ${VERSION}.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\${APP}"
InstallDirRegKey HKCU "Software\${APP}" "InstallDir"
SetCompressor /SOLID lzma
BrandingText "${APP} ${VERSION}"
VIProductVersion "${VERSION}.0.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "${APP} installer"
VIAddVersionKey "LegalCopyright" "${APP}"

!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

Var IsUpdate

!define MUI_ABORTWARNING
!define MUI_ABORTWARNING_TEXT "Stop installing Dasher's Detour? Nothing has been changed yet."

!define MUI_WELCOMEPAGE_TITLE "Welcome to Dasher's Detour ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "This installs Dasher's Detour, an audio game, for you on this computer. It doesn't need administrator permission.$\r$\n$\r$\nInstalling, updating or uninstalling never changes your best time or settings.$\r$\n$\r$\nPress Next to continue."
!insertmacro MUI_PAGE_WELCOME

!define MUI_DIRECTORYPAGE_TEXT_TOP "Dasher's Detour will be installed in this folder. The suggested folder is fine for most people."
!insertmacro MUI_PAGE_DIRECTORY

!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "Dasher's Detour is installed"
!define MUI_FINISHPAGE_TEXT "Dasher's Detour is in your Start menu. To remove it later, use Installed apps in Windows Settings; your best time and settings are kept."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Play Dasher's Detour now"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Add a Dasher's Detour shortcut on the desktop"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION MakeDesktopShortcut
!insertmacro MUI_PAGE_FINISH

!define MUI_UNCONFIRMPAGE_TEXT_TOP "This removes Dasher's Detour and its shortcuts. Your best time and settings are not removed."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Function .onInit
  StrCpy $IsUpdate "0"
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/UPDATE" $R1
  ${IfNot} ${Errors}
    StrCpy $IsUpdate "1"
  ${EndIf}
  ; An update installs where the game already is.
  ReadRegStr $R2 HKCU "Software\${APP}" "InstallDir"
  ${If} $R2 != ""
    StrCpy $INSTDIR $R2
  ${EndIf}
FunctionEnd

; Waits until the game is closed, so its program file can be replaced.
Function WaitForAppToClose
  IfFileExists "$INSTDIR\${EXE}" 0 done
  StrCpy $R5 0
  loop:
    ClearErrors
    FileOpen $R4 "$INSTDIR\${EXE}" a
    ${IfNot} ${Errors}
      FileClose $R4
      Goto done
    ${EndIf}
    ${If} $IsUpdate == "1"
      IntOp $R5 $R5 + 1
      ${If} $R5 > 60
        Abort
      ${EndIf}
      Sleep 500
      Goto loop
    ${EndIf}
    MessageBox MB_RETRYCANCEL|MB_ICONINFORMATION "Dasher's Detour is open. Please close it, then choose Retry." IDRETRY loop
    Abort
  done:
FunctionEnd

Section "Dasher's Detour" Main
  SectionIn RO
  Call WaitForAppToClose
  SetOutPath "$INSTDIR"
  File "${BUILD}\${EXE}"
  File "${BUILD}\${EXE}.config"
  File "${BUILD}\*.dll"
  File "/oname=README.txt" "${BUILD}\..\README.md"
  File "${BUILD}\..\help\Help.html"
  ; Sounds are replaced whole, so sounds dropped from the game don't linger.
  RMDir /r "$INSTDIR\sounds"
  SetOutPath "$INSTDIR\sounds"
  File /r "${BUILD}\sounds\*.*"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall Dashers Detour.exe"

  CreateShortCut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "Help Dasher dodge his trip for an hour."

  WriteRegStr HKCU "Software\${APP}" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "${APP}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall Dashers Detour.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall Dashers Detour.exe" /S'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $R0 $R1 $R2
  IntFmt $R0 "0x%08X" $R0
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" "$R0"
SectionEnd

Function MakeDesktopShortcut
  CreateShortCut "$DESKTOP\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "Help Dasher dodge his trip for an hour."
FunctionEnd

Function .onInstSuccess
  ; After a quiet update, open the game again.
  ${If} $IsUpdate == "1"
    Exec '"$INSTDIR\${EXE}"'
  ${EndIf}
FunctionEnd

Section "Uninstall"
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\${EXE}.config"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\Help.html"
  Delete "$INSTDIR\NAudio.Core.dll"
  Delete "$INSTDIR\NAudio.WinMM.dll"
  Delete "$INSTDIR\NVorbis.dll"
  Delete "$INSTDIR\System.Buffers.dll"
  Delete "$INSTDIR\System.Memory.dll"
  Delete "$INSTDIR\System.Numerics.Vectors.dll"
  Delete "$INSTDIR\System.Runtime.CompilerServices.Unsafe.dll"
  Delete "$INSTDIR\System.ValueTuple.dll"
  RMDir /r "$INSTDIR\sounds"
  Delete "$INSTDIR\Uninstall Dashers Detour.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  DeleteRegKey HKCU "Software\${APP}"
SectionEnd
