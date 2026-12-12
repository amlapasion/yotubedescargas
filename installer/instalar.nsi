Unicode true
!ifndef APP_VERSION
!define APP_VERSION "2.2.1"
!endif
!include "FileFunc.nsh"
Var Updating
!include "MUI2.nsh"
!include "x64.nsh"

Name "YOTUBE DESCARGAS"
OutFile "..\release\Instalar-YOTUBE-DESCARGAS.exe"
InstallDir "$LOCALAPPDATA\Programs\YOTUBE DESCARGAS"
InstallDirRegKey HKCU "Software\YOTUBE DESCARGAS" "Instalacion"
RequestExecutionLevel user
SetCompressor zlib
SetCompress off
ShowInstDetails show
VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=1034 "ProductName" "YOTUBE DESCARGAS"
VIAddVersionKey /LANG=1034 "FileDescription" "Instalador de YOTUBE DESCARGAS"
VIAddVersionKey /LANG=1034 "FileVersion" "${APP_VERSION}"

!define MUI_ICON "yotube.ico"
!define MUI_UNICON "yotube.ico"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\YOTUBE-DESCARGAS.exe"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Spanish"

Function .onInit
  ${GetParameters} $0
  StrCmp $0 "/UPDATE" 0 normal
  StrCpy $Updating "1"
  SetSilent silent
  Sleep 1500
  normal:
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Se requiere Windows de 64 bits."
    Abort
  ${EndIf}
FunctionEnd

Section "YOTUBE DESCARGAS"
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File "..\release\YOTUBE-DESCARGAS.exe"
  File "..\LICENCIA-FFmpeg.txt"
  File "..\README.md"
  WriteUninstaller "$INSTDIR\Desinstalar.exe"
  CreateDirectory "$SMPROGRAMS\YOTUBE DESCARGAS"
  CreateShortCut "$SMPROGRAMS\YOTUBE DESCARGAS\YOTUBE DESCARGAS.lnk" "$INSTDIR\YOTUBE-DESCARGAS.exe" "" "$INSTDIR\YOTUBE-DESCARGAS.exe" 0
  CreateShortCut "$DESKTOP\YOTUBE DESCARGAS.lnk" "$INSTDIR\YOTUBE-DESCARGAS.exe" "" "$INSTDIR\YOTUBE-DESCARGAS.exe" 0
  WriteRegStr HKCU "Software\YOTUBE DESCARGAS" "Instalacion" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS" "DisplayName" "YOTUBE DESCARGAS"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS" "DisplayIcon" "$INSTDIR\YOTUBE-DESCARGAS.exe"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS" "UninstallString" '"$INSTDIR\Desinstalar.exe"'
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS" "NoRepair" 1
SectionEnd

Function .onInstSuccess
  StrCmp $Updating "1" 0 done
  Exec '"$INSTDIR\YOTUBE-DESCARGAS.exe"'
  done:
FunctionEnd

Section "Uninstall"
  SetShellVarContext current
  Delete "$DESKTOP\YOTUBE DESCARGAS.lnk"
  Delete "$SMPROGRAMS\YOTUBE DESCARGAS\YOTUBE DESCARGAS.lnk"
  RMDir "$SMPROGRAMS\YOTUBE DESCARGAS"
  Delete "$INSTDIR\YOTUBE-DESCARGAS.exe"
  Delete "$INSTDIR\LICENCIA-FFmpeg.txt"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\Desinstalar.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\YOTUBE DESCARGAS"
  DeleteRegKey HKCU "Software\YOTUBE DESCARGAS"
SectionEnd
