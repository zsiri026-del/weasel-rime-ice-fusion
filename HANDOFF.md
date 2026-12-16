# 小狼毫 × 雾凇拼音融合安装包（weasel-rime-ice）项目交接文档

## 1. 任务目标与当前阶段
- **目标**：将 `rime/weasel`（小狼毫 v0.17.4）与 `iDvel/rime-ice`（雾凇拼音最新主线 `a324536f15d6`）打包为单个 Windows `.exe` 安装程序，内置原生热更新/首选字/皮肤工坊管理工具，并支持动态艺术底板与机甲核心顶部炎龙特效。
- **当前阶段（v1.2.2）**：
  - 取消背景原画晃动缩放（保持 6 张原画稳如磐石，仅保留细腻流光/粒子/云雾/雨丝/火星/炎龙动态光效）。
  - 彻底清除小狼毫编码与候选项背后的残留暗色方框（`shadow_radius: 0`、`shadow_color` / `candidate_shadow_color` / `hilited_shadow_color` 全部清零、`hover_type: none`）。
  - 已完成 **「机甲核心 · 黑金炎龙 (`mecha_core`)」顶部黑金熔岩机械神龙**（透明抠图 + 呼吸浮动 + 金焰光晕 + 上升火星粒子，精准盘踞在候选框顶边）。
  - 已为 **全部 6 款皮肤** 定制高清宽幅艺术底板原画，并结合 **30fps 实时程序化动态光效**（Ken Burns 视差微动 + 专属粒子/流光/雨丝/代码雨/云雾动画）：
    1. `quantum_holo`（量子全息）：星际虫洞与全息光环底板 + 扫描光束、旋转能量环与星尘粒子
    2. `cyber_overdrive`（赛博超频）：雨夜赛博都市天际线底板 + 斜向霓虹雨丝与紫红/电青呼吸脉冲
    3. `matrix_core`（矩阵终端）：翡翠数字神殿电路底板 + 瀑布荧光绿代码雨与水平扫描线
    4. `mecha_core`（机甲核心 · 黑金炎龙）：黑曜石钛合金熔炉裂纹底板 + 熔金流光与火星余烬 + **顶部盘踞黑金炎龙**
    5. `redline_hud`（星舰红警）：舰桥猩红超新星底板 + 曲速星轨流光与战术雷达扫描
    6. `qinglv_liuli`（青绿琉璃）：千里江山青绿山水云海底板 + 流动薄雾与金青萤火
  - 已构建零依赖 `.NET Framework 4.x` 双层无边框透明叠层守护引擎（`SkinFxEngine.cs` 编译嵌入 `RimeIceUpdater.exe`，通过 `--fx-daemon` 运行）：
    - 纯 Win32 `UpdateLayeredWindow` + `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`，绝不抢焦点、绝不挡点击。
    - 底板叠层紧贴 `Weasel` 候选框正后方（配合 `weasel.custom.yaml` 的半透玻璃底色 `0x72...`），炎龙叠层紧贴 `mecha_core` 候选框正上方；未打字时自动隐藏休眠（~0% CPU）。
  - 所有 7 张高清艺术素材直接作为嵌入式资源编入 `RimeIceUpdater.exe`（单文件仅 594 KB，无外部散文件依赖，旧版一键自更新即可完整获得）。

## 2. 最新构建产物与校验结果
- **最终安装包**：`E:\Antigravity\weasel-rime-ice\outputs\Weasel-RimeIce-0.17.4-Setup.exe`
  - 体积：`24,155,552` 字节（约 23.04 MB，LZMA 固实压缩，共 205 个文件）
  - SHA256：`c8638c8c0609ea834e04cd687a4260dcb4056c4322c2c1cb068fdf75728fa6d6`
  - 校验：`csc.exe` 0 警告 0 错误；NSIS v3.13 Unicode 0 警告 0 错误；`7z t` 校验 `Everything is Ok`。
- **热更新与动态画境管理工具**：`E:\Antigravity\weasel-rime-ice\updater\RimeIceUpdater.exe`
  - 体积：`610,304` 字节（约 596 KB）
  - SHA256：`250eb42036923d53be7583d4d6d2283d525c43e14f00b936bb7fb5f1a42d1269`
  - 新增命令行模式：`--fx-daemon`（启动后台动态画境与炎龙叠层守护）、`--fx-stop`（优雅停止守护）、`--export-previews <目录>`（批量导出 6 款皮肤渲染预览图）。
- **GitHub 仓库**：`https://github.com/zsiri026-del/weasel-rime-ice-fusion`（`release-manifest.json` 已更新至 `v1.2.0`，如需发布 GitHub Release `v1.2.0` 可随时推送）。

## 3. 关键文件清单
- 安装包：`E:\Antigravity\weasel-rime-ice\outputs\Weasel-RimeIce-0.17.4-Setup.exe`
- 动态引擎源码：`E:\Antigravity\weasel-rime-ice\updater\SkinFxEngine.cs`
- 管理工具源码与产物：`E:\Antigravity\weasel-rime-ice\updater\RimeIceUpdater.cs`、`RimeIceUpdater.exe`
- 皮肤艺术素材：`E:\Antigravity\weasel-rime-ice\assets\skins\`（`dragon_top.png` + 6 张 `bg_*.jpg`）
- 安装脚本：`E:\Antigravity\weasel-rime-ice\installer\WeaselRimeIce.nsi`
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
