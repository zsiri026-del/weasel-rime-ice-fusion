# 小狼毫 × 雾凇拼音融合安装包（weasel-rime-ice）项目交接文档

## 1. 任务目标与当前阶段
- **目标**：将 `rime/weasel`（小狼毫 v0.18.0，内置 `librime 1.18.0`）与 `iDvel/rime-ice`（雾凇拼音最新主线 `a324536f15d6`）打包为单个 Windows `.exe` 安装程序，内置原生热更新/首选字/皮肤工坊管理工具，并支持动态艺术底板与机甲核心顶部炎龙特效。
- **当前阶段（v1.3.2 / Weasel 0.18.0）**：
  - **v1.3.2 跨大版本覆盖升级修复**：
    - 根治 `0.17.4 → 0.18.0` 覆盖安装时因 `UIStyle` 新增 `vertical_right_to_left` 字段、旧版 `weaselx64.dll` 被运行中进程锁定导致的跨版本 IPC 颜色/布局错位白块问题。
    - `install_helpers.ps1` 新增 `StageLockedDlls`（自动重命名锁定中的旧版 DLL 并通过 `MoveFileEx(..., MOVEFILE_DELAY_UNTIL_REBOOT)` 登记重启清理）与 `WeaselServer.exe` / `weaselx64.dll` 版本一致性验收；`WeaselRimeIce.nsi` 自动设置 `SetRebootFlag true` 并在完成时提示重启电脑或重启对应软件。
  - **v1.3.1 热修复**：
    - 修复 `RunDeployAsync` 在 `librime` 增量跳过重写 `build\weasel.yaml` 时误报部署失败的问题；修复 `_btnSelfUpdate` 与 `_btnOpenWeaselRelease` 按钮坐标重叠遮挡，检测到新内核且融合版已同步时优先直达融合版安装包下载。
  - **v1.3.0 上游同步**：
    - 同步上游 `rime/weasel 0.18.0`（DirectComposition 候选窗重写、纯 TSF 移除 `.ime`、新增 `WeaselLanguageProfile.ps1`，系统要求 Windows 8.1+）；按 PE 架构头分拣双架构二进制；`RimeIceUpdater.cs` 支持 `VS_FIXEDFILEINFO` 数值版本兜底读取。
  - 保留全部 6 款高清宽幅艺术底板皮肤（`quantum_holo`、`cyber_overdrive`、`matrix_core`、`mecha_core` 含顶部黑金炎龙、`redline_hud`、`qinglv_liuli`）+ 30fps 无边框透明叠层守护引擎（`SkinFxEngine.cs` 嵌入式编译进 `RimeIceUpdater.exe`）。

## 2. 最新构建产物与校验结果
- **最终安装包**：`E:\Antigravity\weasel-rime-ice\outputs\Weasel-RimeIce-0.18.0-Setup.exe`
  - 体积：`25,410,077` 字节（约 24.23 MB，LZMA 固实压缩，共 180 个文件）
  - SHA256：`b25de0ee90d5e12b290a73aa81b6443fc7fe5b738fd534459e7066d1ec1173f4`
  - 校验：`install_helpers.ps1` 语法校验通过；`csc.exe /warnaserror+` 0 警告 0 错误；NSIS v3.13 Unicode 0 警告 0 错误；`7z t` 校验 `Everything is Ok`。
- **热更新与动态画境管理工具**：`E:\Antigravity\weasel-rime-ice\updater\RimeIceUpdater.exe`
  - 体积：`611,840` 字节（约 597.5 KB）
  - SHA256：`5af6904ec5f9af1d922f9ace2de78969a53db67a0e701fa3b7275ad8094c9922`
  - 支持命令行：`--fx-daemon`、`--fx-stop`、`--export-previews <目录>`、`--notify-check`、`--check`。
- **GitHub 仓库与最新 Release**：`https://github.com/zsiri026-del/weasel-rime-ice-fusion/releases/tag/v1.3.2`

## 3. 关键文件清单
- 安装包：`E:\Antigravity\weasel-rime-ice\outputs\Weasel-RimeIce-0.18.0-Setup.exe`
- 动态引擎源码：`E:\Antigravity\weasel-rime-ice\updater\SkinFxEngine.cs`
- 管理工具源码与产物：`E:\Antigravity\weasel-rime-ice\updater\RimeIceUpdater.cs`、`RimeIceUpdater.exe`
- 皮肤艺术素材：`E:\Antigravity\weasel-rime-ice\assets\skins\`（`dragon_top.png` + 6 张 `bg_*.jpg`）
- 安装脚本与辅助脚本：`E:\Antigravity\weasel-rime-ice\installer\WeaselRimeIce.nsi`、`E:\Antigravity\weasel-rime-ice\payload\custom\install_helpers.ps1`、`register_zh_cn_tsf.ps1`
- 定制配置：`E:\Antigravity\weasel-rime-ice\payload\custom\weasel.custom.yaml`、`default.custom.yaml`、`rime_ice.custom.yaml`、`custom_phrase.txt`
- 发布清单：`E:\Antigravity\weasel-rime-ice\release-manifest.json`

## 4. 编译与重打包命令
```powershell
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$root = 'E:\Antigravity\weasel-rime-ice'
$skins = "$root\assets\skins"
& $csc /nologo /warnaserror+ /target:winexe /optimize+ /platform:anycpu `
  /win32icon:"$root\assets\app_icon.ico" /out:"$root\updater\RimeIceUpdater.exe" `
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll `
  /resource:"$skins\dragon_top.png,dragon_top.png" `
  /resource:"$skins\bg_quantum_holo.jpg,bg_quantum_holo.jpg" `
  /resource:"$skins\bg_cyber_overdrive.jpg,bg_cyber_overdrive.jpg" `
  /resource:"$skins\bg_matrix_core.jpg,bg_matrix_core.jpg" `
  /resource:"$skins\bg_mecha_core.jpg,bg_mecha_core.jpg" `
  /resource:"$skins\bg_redline_hud.jpg,bg_redline_hud.jpg" `
  /resource:"$skins\bg_qinglv_liuli.jpg,bg_qinglv_liuli.jpg" `
  "$root\updater\RimeIceUpdater.cs" "$root\updater\SkinFxEngine.cs"

& 'C:\Program Files (x86)\NSIS\makensis.exe' /INPUTCHARSET UTF8 /V2 "$root\installer\WeaselRimeIce.nsi"
```
