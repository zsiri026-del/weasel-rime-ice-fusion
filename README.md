# 小狼毫 × 雾凇拼音融合版 (Weasel × rime-ice Fusion)

将 [rime/weasel](https://github.com/rime/weasel)（小狼毫 `v0.18.0`）与 [iDvel/rime-ice](https://github.com/iDvel/rime-ice)（雾凇拼音）融合打包为单个 Windows 安装程序（`.exe`），开箱即用。

## 核心特性
- **默认安装到 D 盘**：程序目录 `D:\Rime\Weasel`，用户词库与离线记忆目录 `D:\Rime\UserData`，并自动为程序目录配置 AppContainer 沙盒访问权限（解决 WebView2 / Tauri / Lucent / UWP 沙盒打字问题），同时严格隔离 `UserData` 账户权限。
- **自动注册 `zh-CN` TSF 输入法**：自动注册并置顶设为 Windows 简体中文默认输入法，编译部署完毕即生效。
- **强化离线记忆与首选字**：开启 LevelDB 用户词库自动调频、自动造词与上屏历史编码，内置 `custom_phrase.txt` 可视化首选字管理与记忆库备份。
- **6 款原创皮肤工坊（实时预览一键切换）**：青绿琉璃（默认）、寒梅映雪、赛博霓虹、琥珀流金、樱吹绯雪、翡翠森屿，浅色/深色模式全覆盖。
- **双通道热更新 + 定时静默推送**：安装自动注册开机延迟 2 分钟 + 每 12 小时静默检测任务（0 常驻内存），发现雾凇词库、小狼毫内核或本融合版新皮肤/工具时自动右下角气泡推送，支持 Git Blob SHA-1 与 SHA-256 双重校验和事务回滚。

## 下载安装
前往 [Releases](https://github.com/zsiri026-del/weasel-rime-ice-fusion/releases/latest) 下载 `Weasel-RimeIce-0.18.0-Setup.exe` 双击安装即可。
