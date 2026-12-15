# 注册并将小狼毫 TSF TIP 置顶为当前用户的 Windows zh-CN (简体中文) 默认输入法
$ErrorActionPreference = 'Stop'
$tip = '0804:{A3F4CDED-B1E9-41EE-9CA6-7B4D0DE6CB0A}{3D02CAB6-2B8E-4781-BA20-1C9267529467}'

try {
    if (-not (Test-Path 'HKLM:\SOFTWARE\Microsoft\CTF\TIP\{A3F4CDED-B1E9-41EE-9CA6-7B4D0DE6CB0A}')) {
        Write-Error "系统注册表中未找到小狼毫 TSF TIP ({A3F4CDED-...})，TSF 组件未成功注册。"
        exit 1
    }

    $list = Get-WinUserLanguageList
    $zh = $list | Where-Object { $_.LanguageTag -eq 'zh-Hans-CN' -or $_.LanguageTag -eq 'zh-CN' } | Select-Object -First 1
    if (-not $zh) {
        $newLang = New-WinUserLanguageList 'zh-Hans-CN'
        $list.Add($newLang[0])
        $zh = $list[$list.Count - 1]
    }

    while ($zh.InputMethodTips.Contains($tip)) {
        [void]$zh.InputMethodTips.Remove($tip)
    }
    $zh.InputMethodTips.Insert(0, $tip)
    Set-WinUserLanguageList $list -Force
    Set-WinDefaultInputMethodOverride -InputTip $tip

    # 双重校验：列表首位 + 默认输入法覆盖值
    $verifyList = Get-WinUserLanguageList
    $verifyZh = $verifyList | Where-Object { $_.LanguageTag -eq 'zh-Hans-CN' -or $_.LanguageTag -eq 'zh-CN' } | Select-Object -First 1
    if (-not $verifyZh -or $verifyZh.InputMethodTips.Count -eq 0 -or $verifyZh.InputMethodTips[0] -ne $tip) {
        Write-Error "zh-CN 输入法列表校验失败：小狼毫 TIP 未处于首位。"
        exit 1
    }

    $override = Get-WinDefaultInputMethodOverride
    if (-not $override -or $override.InputMethodTip -ne $tip) {
        Write-Error "默认输入法覆盖校验失败：当前值为 $($override.InputMethodTip)"
        exit 1
    }

    Write-Output "zh-CN TSF TIP 注册与默认首选校验全部通过：$tip"
    exit 0
}
catch {
    Write-Error ("设置 zh-CN 默认输入法失败：" + $_.Exception.Message)
    exit 1
}
