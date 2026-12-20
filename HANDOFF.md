# 小狼毫 × 雾凇拼音融合安装包（weasel-rime-ice）项目交接文档

## 1. 任务目标与当前阶段
- **目标**：将 `rime/weasel`（小狼毫 v0.18.0，内置 `librime 1.18.0`）与 `iDvel/rime-ice`（雾凇拼音最新主线 `a324536f15d6`）打包为单个 Windows `.exe` 安装程序，内置原生热更新/首选字/皮肤工坊管理工具，并支持动态艺术底板与机甲核心顶部炎龙特效。
- **当前阶段（v1.3.0 / Weasel 0.18.0）**：
  - 已同步升级上游小狼毫内核至 **`0.18.0`**（2026-12-18 发布，含 DirectComposition 候选窗渲染重写、全面迁移至 TSF 移除旧版 `.ime` 组件、新增 `WeaselLanguageProfile.ps1`、新增字体设置窗与动态外观预览，系统要求 Windows 8.1+）。
  - 已按 PE 架构头（`0x8664` / `0x014C`）精准分拣 0.18.0 双架构二进制（`WeaselServer.exe`、`WeaselDeployer.exe`、`rime.dll`、`WinSparkle.dll`）至 `payload\weasel`（x64）与 `payload\weasel_x86`（x86）。
  - 已修复适配 0.18.0 细节：`RimeIceUpdater.cs` 新增对 `VS_FIXEDFILEINFO` 数值版本字段的兜底读取（解决 0.18.0 `WeaselServer.exe` 文本版 `FileVersion`/`ProductVersion` 为空的问题）；`WeaselRimeIce.nsi` 升级安装时自动清理旧版 `0.17.x` 遗留的 `*.ime` 与 `data\preview`，卸载段补充清理 `WeaselLanguageProfile.ps1`；`install_helpers.ps1` 同步 `rime_version: 1.18.0`。
  - 保留并延续 v1.2.3 全部动态皮肤能力：
    - 全部 6 款高清宽幅艺术底板皮肤（`quantum_holo`、`cyber_overdrive`、`matrix_core`、`mecha_core` 含顶部黑金炎龙、`redline_hud`、`qinglv_liuli`）+ 30fps 无边框透明叠层守护引擎（`SkinFxEngine.cs` 嵌入式编译进 `RimeIceUpdater.exe`）。
    - 已确认 0.18.0 候选窗类名仍为 `WeaselPanel` 且保持 TSF 弹出样式，`SkinFxEngine` 追踪机制兼容（首次在目标机器安装 0.18.0 后建议实机目视确认 DirectComposition 透明合成与高 DPI 贴合度）。

## 2. 最新构建产物与校验结果
- **最终安装包**：`E:\Antigravity\weasel-rime-ice\outputs\Weasel-RimeIce-0.18.0-Setup.exe`
  - 体积：`25,404,663` 字节（约 24.23 MB，LZMA 固实压缩，共 180 个文件）
  - SHA256：`67cddcec3861c3b2b9a41234f6fc84da695c74aa1fc663ee1bc556dcd762ca54`
  - 校验：`csc.exe` 0 警告 0 错误；NSIS v3.13 Unicode 0 警告 0 错误；`7z t` 校验 `Everything is Ok`；旧版 `0.17.4` 安装包已清理。
- **热更新与动态画境管理工具**：`E:\Antigravity\weasel-rime-ice\updater\RimeIceUpdater.exe`
  - 体积：`611,840` 字节（约 597.5 KB）
  - SHA256：`c3ad456c683be79fc92ee22d626a292818dddc070a4994b229ca13307088f3ec`
  - 支持命令行：`--fx-daemon`、`--fx-stop`、`--export-previews <目录>`、`--notify-check`、`--check`。
- **GitHub 仓库**：`https://github.com/zsiri026-del/weasel-rime-ice-fusion`（`release-manifest.json` 已更新至 `v1.3.0`，待确认后提交并发布 GitHub Release `v1.3.0`）。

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
& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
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
