# 小狼毫 × 雾凇拼音融合安装包（weasel-rime-ice）项目交接文档

## 1. 任务目标与当前阶段
- **目标**：将 `rime/weasel`（小狼毫 v0.18.0，内置 `librime 1.18.0`）与 `iDvel/rime-ice`（雾凇拼音最新主线 `a324536f15d6`）打包为单个 Windows `.exe` 安装程序，内置原生热更新/首选字/皮肤工坊管理工具，并支持动态艺术底板与机甲核心顶部炎龙特效。
- **当前阶段（v1.3.1 / Weasel 0.18.0）**：
  - **v1.3.1 热修复**：
    1. 修复 `RunDeployAsync` 误报：上游 `librime` 仅在 `weasel.custom.yaml` 发生变化时才重写 `build\weasel.yaml`，改为校验 `build\weasel.yaml` 不旧于 `weasel.custom.yaml`（并在切换皮肤时校验目标 `color_scheme`），根除直接点击「重新部署」误报 `build\weasel.yaml 未刷新` 的问题。
    2. 修复按钮重叠遮挡：将 `_btnOpenWeaselRelease` 移至 `(586, 117)`（宽 `164`），不再与 `(680, 77)` 的 `_btnSelfUpdate` 重叠；且在融合版已同步新内核时优先打开融合版安装包直链（避免误装上游原版覆盖定制）。
  - **v1.3.0 上游同步**：
    - 已同步升级上游小狼毫内核至 **`0.18.0`**（DirectComposition 候选窗重写、全面迁移至 TSF 移除旧版 `.ime`、新增 `WeaselLanguageProfile.ps1`，系统要求 Windows 8.1+）。
    - 已按 PE 架构头分拣双架构二进制至 `payload\weasel`（x64）与 `payload\weasel_x86`（x86）；`RimeIceUpdater.cs` 支持读取 `VS_FIXEDFILEINFO` 数值版本字段；`WeaselRimeIce.nsi` 覆盖升级自动清理旧 `.ime` 与 `data\preview`，卸载段补充清理 `WeaselLanguageProfile.ps1`。
  - 保留全部 6 款高清宽幅艺术底板皮肤（`quantum_holo`、`cyber_overdrive`、`matrix_core`、`mecha_core` 含顶部黑金炎龙、`redline_hud`、`qinglv_liuli`）+ 30fps 无边框透明叠层守护引擎（`SkinFxEngine.cs` 嵌入式编译进 `RimeIceUpdater.exe`）。

## 2. 最新构建产物与校验结果
- **最终安装包**：`E:\Antigravity\weasel-rime-ice\outputs\Weasel-RimeIce-0.18.0-Setup.exe`
  - 体积：`25,404,577` 字节（约 24.23 MB，LZMA 固实压缩，共 180 个文件）
  - SHA256：`7f83f03a8b9fd56a63e870559f3c984328631a302de9f964dc9b50925c26a7b9`
  - 校验：`csc.exe /warnaserror+` 0 警告 0 错误；NSIS v3.13 Unicode 0 警告 0 错误；`7z t` 校验 `Everything is Ok`。
- **热更新与动态画境管理工具**：`E:\Antigravity\weasel-rime-ice\updater\RimeIceUpdater.exe`
  - 体积：`611,840` 字节（约 597.5 KB）
  - SHA256：`e173bb2bf80eac0c7a243209e4a9d90029c0fa8958fe1ac652ba51829085bd05`
  - 支持命令行：`--fx-daemon`、`--fx-stop`、`--export-previews <目录>`、`--notify-check`、`--check`。
- **GitHub 仓库与最新 Release**：`https://github.com/zsiri026-del/weasel-rime-ice-fusion/releases/tag/v1.3.1`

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
