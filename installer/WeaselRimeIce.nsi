; ============================================================================
; 小狼毫 (rime/weasel 0.18.0) × 雾凇拼音 (iDvel/rime-ice) 一体化安装脚本
; ============================================================================

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"

!define APP_NAME "小狼毫雾凇拼音融合版"
!define APP_VERSION "0.18.0"
!define APP_PUBLISHER "Rime Weasel + iDvel rime-ice"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\WeaselRimeIce"

Name "${APP_NAME} v${APP_VERSION}"
OutFile "..\outputs\Weasel-RimeIce-${APP_VERSION}-Setup.exe"
InstallDir "D:\Rime\Weasel"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetCompressorDictSize 32

Var UserDataDir
Var SyncDir
Var InstallErrors
Var UninstErrors
Var NeedReboot

; === UI 配置 ===
!define MUI_ICON "..\assets\app_icon.ico"
!define MUI_UNICON "..\assets\app_icon.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "欢迎安装 ${APP_NAME} v${APP_VERSION}"
!define MUI_WELCOMEPAGE_TEXT "本安装程序已融合：$\r$\n• 小狼毫 (rime/weasel ${APP_VERSION}) 原生 64/32 位内核$\r$\n• 雾凇拼音 (iDvel/rime-ice) 最新词库与方案$\r$\n• 默认安装至 D 盘（程序目录授予沙盒读取权限，用户记忆目录独立隔离）$\r$\n• 自动注册 zh-CN (TSF) 并设为当前用户默认输入法$\r$\n• 内置青绿琉璃皮肤（适配浅色与深色模式）、离线记忆与在线比对热更新$\r$\n$\r$\n点击「下一步」开始安装。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\RimeIceUpdater.exe"
!define MUI_FINISHPAGE_RUN_TEXT "打开「雾凇拼音热更新与首选字」管理工具"
!define MUI_FINISHPAGE_RUN_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

Function .onInit
  InitPluginsDir
  ; 若目标机器没有 D 盘，自动回退到 C:\Rime\Weasel
  IfFileExists "D:\*.*" +2 0
    StrCpy $INSTDIR "C:\Rime\Weasel"
FunctionEnd

Function .onVerifyInstDir
  ; 禁止安装到 <盘符>:\Rime 或 <盘符>:\Rime\UserData，确保程序目录与用户数据目录严格分离
  StrCpy $0 $INSTDIR 2
  ${If} $INSTDIR == "$0\Rime"
    Abort
  ${EndIf}
  ${If} $INSTDIR == "$0\Rime\UserData"
    Abort
  ${EndIf}
FunctionEnd

Section "主程序与雾凇拼音" SecMain
  SectionIn RO
  StrCpy $InstallErrors ""
  StrCpy $NeedReboot "0"

  ; 根据安装路径所在盘符确定用户数据目录（默认 D:\Rime\UserData）
  StrCpy $0 $INSTDIR 2
  StrCpy $UserDataDir "$0\Rime\UserData"
  StrCpy $SyncDir "$0\Rime\Sync"

  ; 0. 先将本次安装包内置的可信辅助脚本释放到临时 $PLUGINSDIR，绝不执行目标目录中的既有旧脚本或程序
  SetOutPath "$PLUGINSDIR"
  File "..\payload\custom\install_helpers.ps1"

  DetailPrint "正在按路径停止当前会话中旧版小狼毫及动态画境进程（如正在运行）..."
  IfFileExists "$INSTDIR\RimeIceUpdater.exe" 0 +2
    nsExec::ExecToLog '"$INSTDIR\RimeIceUpdater.exe" --fx-stop'
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\install_helpers.ps1" -Action StopScoped -TargetDir "$INSTDIR"'
  Pop $R0
  ${If} $R0 != 0
    DetailPrint "警告：停止旧版小狼毫进程返回非零退出码 ($R0)。"
    StrCpy $InstallErrors "$InstallErrors$\r$\n- 停止旧版小狼毫进程失败 (退出码 $R0)"
  ${EndIf}
  Sleep 600

  ; 1. 复制小狼毫核心文件（默认原生 64 位，32 位系统自动覆盖为 x86）
  ;    清理旧版 0.17.x 遗留的废弃 .ime 与 preview 目录（0.18.0 已全面迁移至 TSF 与动态预览）
  Delete "$INSTDIR\weasel.ime"
  Delete "$INSTDIR\weaselx64.ime"
  Delete "$INSTDIR\weaselARM.ime"
  Delete "$INSTDIR\weaselARM64.ime"
  Delete "$INSTDIR\weaselARM64X.ime"
  Delete "$INSTDIR\data\preview\*.png"
  RMDir "$INSTDIR\data\preview"

  ;    处理被已打开应用占用的旧版 weaselx64.dll / weasel.dll：安全重命名并登记重启清理，确保新版 100% 写入
  DetailPrint "正在检查并安全释放被占用中的旧版输入法 DLL 组件..."
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\install_helpers.ps1" -Action StageLockedDlls -TargetDir "$INSTDIR"'
  Pop $R0
  ${If} $R0 == 3010
    StrCpy $NeedReboot "1"
    SetRebootFlag true
    DetailPrint "检测到有应用正在加载旧版输入法 DLL，已启用无缝热替换（重启应用或重启系统后彻底生效）。"
  ${ElseIf} $R0 != 0
    DetailPrint "错误：替换被占用的旧版 DLL 失败 (退出码 $R0)。"
    StrCpy $InstallErrors "$InstallErrors$\r$\n- 替换被占用的旧版 DLL 失败 (退出码 $R0)"
  ${EndIf}

  DetailPrint "正在安装小狼毫 ${APP_VERSION} 核心文件至 $INSTDIR ..."
  SetOutPath "$INSTDIR"
  File /r "..\payload\weasel\*.*"
  ${IfNot} ${RunningX64}
    File /r "..\payload\weasel_x86\*.*"
  ${EndIf}

  ; 2. 安装原生热更新工具与辅助脚本
  DetailPrint "正在安装在线比对热更新与首选字管理工具..."
  SetOutPath "$INSTDIR"
  File "..\updater\RimeIceUpdater.exe"
  File "..\payload\custom\register_zh_cn_tsf.ps1"
  File "..\payload\custom\install_helpers.ps1"

  ; 3. 写入 32 位与 64 位注册表路径 + 开机自启
  SetRegView 32
  WriteRegStr HKLM "SOFTWARE\Rime\Weasel" "WeaselRoot" "$INSTDIR"
  WriteRegStr HKLM "SOFTWARE\Rime\Weasel" "ServerExecutable" "WeaselServer.exe"
  ${If} ${RunningX64}
    SetRegView 64
    WriteRegStr HKLM "SOFTWARE\Rime\Weasel" "WeaselRoot" "$INSTDIR"
    WriteRegStr HKLM "SOFTWARE\Rime\Weasel" "ServerExecutable" "WeaselServer.exe"
  ${EndIf}
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Run" "WeaselServer" "$INSTDIR\WeaselServer.exe"
  SetRegView 32
  WriteRegStr HKCU "Software\Rime\Weasel" "RimeUserDir" "$UserDataDir"

  ; 4. 权限最小化与旧版过度权限清除：
  ;    - 仅向 $INSTDIR 授予 AppContainer (S-1-15-2-1/2) 与 Users 读取执行权限
  ;    - $UserDataDir 与 $SyncDir 递归移除旧版 Users/AppContainer 显式权限并仅授权 SYSTEM/Administrators/当前及桌面用户
  DetailPrint "正在配置程序目录沙盒访问权限与用户数据目录账户隔离权限..."
  CreateDirectory "$UserDataDir"
  CreateDirectory "$SyncDir"

  nsExec::ExecToLog 'icacls "$INSTDIR" /grant "*S-1-15-2-1:(OI)(CI)(RX)" /grant "*S-1-15-2-2:(OI)(CI)(RX)" /grant "*S-1-5-32-545:(OI)(CI)(RX)" /T /C /Q'
  Pop $R0
  ${If} $R0 != 0
    DetailPrint "错误：程序目录 ACL 授权失败 (退出码 $R0)。"
    StrCpy $InstallErrors "$InstallErrors$\r$\n- 程序目录沙盒 ACL 授权失败 (退出码 $R0)"
  ${EndIf}

  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\install_helpers.ps1" -Action IsolateUserDir -TargetDir "$UserDataDir" -SyncDir "$SyncDir"'
  Pop $R0
  ${If} $R0 != 0
    DetailPrint "严重错误：用户数据目录账户隔离失败 (退出码 $R0)，为保护个人数据已中止写入。"
    SetErrorLevel 1
    Abort "用户数据目录权限隔离失败 (退出码 $R0)，安装已中止。"
  ${EndIf}

  ; 5. 部署雾凇拼音词库与配置到用户数据目录
  DetailPrint "正在部署雾凇拼音词库至 $UserDataDir ..."
  SetOutPath "$UserDataDir"
  File /r "..\payload\rime-ice\*.*"

  ; 6. 写入自定义配置（覆盖安装时保护用户已修改的定制配置与首选字）
  DetailPrint "正在应用青绿琉璃皮肤与离线记忆/首选字配置（保留已有个人修改）..."
  SetOutPath "$UserDataDir"
  ${IfNot} ${FileExists} "$UserDataDir\weasel.custom.yaml"
    File "..\payload\custom\weasel.custom.yaml"
  ${EndIf}
  ${IfNot} ${FileExists} "$UserDataDir\default.custom.yaml"
    File "..\payload\custom\default.custom.yaml"
  ${EndIf}
  ${IfNot} ${FileExists} "$UserDataDir\rime_ice.custom.yaml"
    File "..\payload\custom\rime_ice.custom.yaml"
  ${EndIf}
  ${IfNot} ${FileExists} "$UserDataDir\custom_phrase.txt"
    File "..\payload\custom\custom_phrase.txt"
  ${EndIf}

  ; 使用纯 UTF-8（无 BOM）写入 installation.yaml（不覆盖已有文件）
  ${IfNot} ${FileExists} "$UserDataDir\installation.yaml"
    nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\install_helpers.ps1" -Action WriteInstallationYaml -TargetDir "$UserDataDir" -Drive "$0" -Version "${APP_VERSION}"'
    Pop $R0
    ${If} $R0 != 0
      DetailPrint "警告：写入 UTF-8 installation.yaml 失败 (退出码 $R0)。"
      StrCpy $InstallErrors "$InstallErrors$\r$\n- 写入 installation.yaml 失败 (退出码 $R0)"
    ${EndIf}
  ${EndIf}

  ; 7. 注册 TSF 组件至 zh-CN 并置顶设为默认输入法
  DetailPrint "正在注册 TSF 组件至 zh-CN 输入法列表并设置用户目录..."
  nsExec::ExecToLog '"$INSTDIR\WeaselSetup.exe" /s'
  Pop $R0
  ${If} $R0 != 0
    DetailPrint "错误：WeaselSetup.exe /s 返回非零退出码 ($R0)。"
    StrCpy $InstallErrors "$InstallErrors$\r$\n- TSF 组件注册 (WeaselSetup /s) 失败 (退出码 $R0)"
  ${EndIf}
  WriteRegStr HKCU "Software\Rime\Weasel" "RimeUserDir" "$UserDataDir"

  DetailPrint "正在将小狼毫设为当前用户 Windows zh-CN 默认首选输入法..."
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\register_zh_cn_tsf.ps1"'
  Pop $R0
  ${If} $R0 != 0
    DetailPrint "错误：设置 zh-CN 默认输入法失败 (退出码 $R0)。"
    StrCpy $InstallErrors "$InstallErrors$\r$\n- 设置 zh-CN 默认输入法失败 (退出码 $R0)"
  ${EndIf}

  ; 8. 编译部署雾凇拼音词库与青绿琉璃皮肤（仅调用无界面的 /deploy，绝不调用会弹交互窗口的 /install）
  DetailPrint "正在编译部署雾凇拼音词库与青绿琉璃皮肤（约需 10~20 秒）..."
  nsExec::ExecToLog /TIMEOUT=120000 '"$INSTDIR\WeaselDeployer.exe" /deploy'
  Pop $R0
  ${If} $R0 != 0
    StrCpy $InstallErrors "$InstallErrors$\r$\n- WeaselDeployer /deploy 返回非零或超时 (结果 $R0)"
  ${EndIf}

  ; 9. 以普通桌面用户权限启动 WeaselServer 与动态画境叠层服务，并执行端到端验收
  DetailPrint "正在以普通用户权限启动小狼毫算法服务与动态画境炎龙引擎并执行验收..."
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "WeaselRimeIceSkinFx" '"$INSTDIR\RimeIceUpdater.exe" --fx-daemon'
  Exec 'explorer.exe "$INSTDIR\WeaselServer.exe"'
  Exec '"$INSTDIR\RimeIceUpdater.exe" --fx-daemon'
  Sleep 1500
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\install_helpers.ps1" -Action VerifyDeployAndServer -TargetDir "$UserDataDir" -SyncDir "$INSTDIR"'
  Pop $R0
  ${If} $R0 != 0
    StrCpy $InstallErrors "$InstallErrors$\r$\n- 安装验收未通过（请检查 build 词库/皮肤产物、TSF 注册与 WeaselServer 服务状态）"
  ${EndIf}

  ; 10. 注册开机延迟 2 分钟 + 每 12 小时静默热更新推送计划任务（0 常驻内存）
  DetailPrint "正在注册开机与每 12 小时静默热更新推送任务..."
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PLUGINSDIR\install_helpers.ps1" -Action RegisterAutoCheckTask -TargetDir "$INSTDIR"'
  Pop $R0

  ; 11. 创建开始菜单快捷方式与卸载入口
  CreateDirectory "$SMPROGRAMS\${APP_NAME}"
  CreateShortCut "$SMPROGRAMS\${APP_NAME}\雾凇拼音热更新与首选字.lnk" "$INSTDIR\RimeIceUpdater.exe"
  CreateShortCut "$SMPROGRAMS\${APP_NAME}\重新部署雾凇拼音.lnk" "$INSTDIR\WeaselDeployer.exe" "/deploy"
  CreateShortCut "$SMPROGRAMS\${APP_NAME}\打开用户词库目录.lnk" "explorer.exe" '"$UserDataDir"'
  CreateShortCut "$SMPROGRAMS\${APP_NAME}\启动小狼毫服务.lnk" "$INSTDIR\WeaselServer.exe"
  CreateShortCut "$SMPROGRAMS\${APP_NAME}\卸载${APP_NAME}.lnk" "$INSTDIR\Uninstall.exe"
  CreateShortCut "$DESKTOP\雾凇拼音热更新.lnk" "$INSTDIR\RimeIceUpdater.exe"

  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayName" "${APP_NAME} v${APP_VERSION}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKLM "${UNINST_KEY}" "Publisher" "${APP_PUBLISHER}"
  WriteRegStr HKLM "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoRepair" 1

  ${If} $InstallErrors != ""
    DetailPrint "安装已完成，但存在以下异常步骤：$InstallErrors"
    SetErrorLevel 1
    MessageBox MB_ICONEXCLAMATION|MB_OK "安装已完成，但以下关键验收项未通过：$InstallErrors$\r$\n$\r$\n请尝试以桌面登录账号运行开始菜单中的「重新部署雾凇拼音」，或在 Windows 输入法设置中手动确认小狼毫。"
  ${ElseIf} $NeedReboot == "1"
    DetailPrint "安装与全部验收通过！检测到部分运行中的应用曾加载旧版 DLL，建议重启电脑或重启对应软件。"
    MessageBox MB_ICONINFORMATION|MB_OK "小狼毫 ${APP_VERSION} 融合版已安装并验收通过！$\r$\n$\r$\n检测到部分已打开的软件正在使用旧版输入法组件，新内核已安全就绪。$\r$\n为避免跨版本候选框显示异常，请「重启电脑」或关闭并重新打开正在打字的软件。"
  ${Else}
    DetailPrint "安装、TSF 注册、权限隔离、词库皮肤编译与服务存活全部验收通过！"
  ${EndIf}
SectionEnd

Section "Uninstall"
  StrCpy $UninstErrors ""
  DetailPrint "正在停止当前安装目录的小狼毫及动态画境服务并注销 zh-CN TSF 输入法..."
  IfFileExists "$INSTDIR\RimeIceUpdater.exe" 0 +3
    nsExec::ExecToLog '"$INSTDIR\RimeIceUpdater.exe" --fx-stop'
    Pop $R0
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "WeaselRimeIceSkinFx"
  IfFileExists "$INSTDIR\install_helpers.ps1" 0 +5
    nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\install_helpers.ps1" -Action StopScoped -TargetDir "$INSTDIR"'
    Pop $R0
    nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\install_helpers.ps1" -Action RemoveAutoCheckTask'
    Pop $R0
  nsExec::ExecToLog '"$INSTDIR\WeaselSetup.exe" /u'
  Pop $R0
  ${If} $R0 != 0
    StrCpy $UninstErrors "$UninstErrors$\r$\n- WeaselSetup /u 注销返回非零退出码 ($R0)"
  ${EndIf}
  Sleep 600

  ; 清理开机自启、快捷方式与注册表
  ${If} ${RunningX64}
    SetRegView 64
  ${EndIf}
  DeleteRegValue HKLM "Software\Microsoft\Windows\CurrentVersion\Run" "WeaselServer"
  SetRegView 32
  Delete "$DESKTOP\雾凇拼音热更新.lnk"
  RMDir /r "$SMPROGRAMS\${APP_NAME}"
  DeleteRegKey HKLM "${UNINST_KEY}"

  ; 安全删除：仅逐个删除本安装包部署的明确文件，绝不对 $INSTDIR 或 $INSTDIR\data 执行 RMDir /r
  Delete "$INSTDIR\data\opencc\*.json"
  Delete "$INSTDIR\data\opencc\*.ocd2"
  RMDir "$INSTDIR\data\opencc"
  Delete "$INSTDIR\data\preview\*.png"
  RMDir "$INSTDIR\data\preview"
  Delete "$INSTDIR\data\*.yaml"
  Delete "$INSTDIR\data\essay.txt"
  RMDir "$INSTDIR\data"

  Delete "$INSTDIR\WeaselServer.exe"
  Delete "$INSTDIR\WeaselDeployer.exe"
  Delete "$INSTDIR\WeaselSetup.exe"
  Delete "$INSTDIR\WeaselLanguageProfile.ps1"
  Delete "$INSTDIR\RimeIceUpdater.exe"
  Delete "$INSTDIR\register_zh_cn_tsf.ps1"
  Delete "$INSTDIR\install_helpers.ps1"
  Delete "$INSTDIR\rime.dll"
  Delete "$INSTDIR\weasel.dll"
  Delete "$INSTDIR\weasel.ime"
  Delete "$INSTDIR\weaselx64.dll"
  Delete "$INSTDIR\weaselx64.ime"
  Delete "$INSTDIR\weaselARM.dll"
  Delete "$INSTDIR\weaselARM.ime"
  Delete "$INSTDIR\weaselARM64.dll"
  Delete "$INSTDIR\weaselARM64.ime"
  Delete "$INSTDIR\weaselARM64X.dll"
  Delete "$INSTDIR\weaselARM64X.ime"
  Delete "$INSTDIR\WinSparkle.dll"
  Delete "$INSTDIR\7z.exe"
  Delete "$INSTDIR\7z.dll"
  Delete "$INSTDIR\7-zip-license.txt"
  Delete "$INSTDIR\curl.exe"
  Delete "$INSTDIR\curl-ca-bundle.crt"
  Delete "$INSTDIR\COPYING-curl.txt"
  Delete "$INSTDIR\rime-install.bat"
  Delete "$INSTDIR\rime-install-config.bat"
  Delete "$INSTDIR\start_service.bat"
  Delete "$INSTDIR\stop_service.bat"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"

  ${If} $UninstErrors != ""
    SetErrorLevel 1
    MessageBox MB_ICONEXCLAMATION|MB_OK "卸载已完成，但存在以下异常：$UninstErrors$\r$\n您的离线输入记忆与首选字配置仍保留在 Rime\UserData 目录中。"
  ${Else}
    MessageBox MB_ICONINFORMATION|MB_OK "已卸载小狼毫程序并注销 TSF 输入法组件。$\r$\n您的离线输入记忆与首选字配置已保留在 Rime\UserData 目录中。"
  ${EndIf}
SectionEnd
