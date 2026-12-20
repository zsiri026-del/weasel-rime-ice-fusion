param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('StopScoped', 'StageLockedDlls', 'IsolateUserDir', 'WriteInstallationYaml', 'VerifyDeployAndServer', 'RegisterAutoCheckTask', 'RemoveAutoCheckTask')]
    [string]$Action,

    [string]$TargetDir = '',
    [string]$SyncDir = '',
    [string]$Drive = 'D:',
    [string]$Version = '0.18.0'
)

$ErrorActionPreference = 'Stop'

switch ($Action) {
    'StopScoped' {
        if (-not $TargetDir) { exit 0 }
        $root = [System.IO.Path]::GetFullPath($TargetDir).TrimEnd('\') + '\'
        $curSession = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
        $procs = Get-CimInstance Win32_Process -Filter "Name='WeaselServer.exe' OR Name='WeaselDeployer.exe'" -ErrorAction SilentlyContinue
        $failed = $false
        foreach ($p in $procs) {
            if ($p.SessionId -ne $curSession) { continue }
            if ($p.ExecutablePath -and $p.ExecutablePath.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) {
                try {
                    Stop-Process -Id $p.ProcessId -Force -ErrorAction Stop
                } catch {
                    Write-Error "无法停止进程 PID=$($p.ProcessId): $($_.Exception.Message)"
                    $failed = $true
                }
            }
        }
        if ($failed) { exit 1 }
        exit 0
    }

    'StageLockedDlls' {
        if (-not $TargetDir -or -not (Test-Path -LiteralPath $TargetDir)) { exit 0 }

        # 顺手清理上次升级残留的 .old.* 文件
        Get-ChildItem -LiteralPath $TargetDir -Filter '*.old.*' -File -ErrorAction SilentlyContinue | ForEach-Object {
            try { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction Stop } catch { }
        }

        Add-Type -Namespace 'WeaselNative' -Name 'FileOps' -MemberDefinition @'
            [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            public static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, int dwFlags);
'@ -ErrorAction SilentlyContinue

        $ts = Get-Date -Format 'yyyyMMddHHmmss'
        $renamedAny = $false
        $targets = @('weasel.dll', 'weaselx64.dll', 'weaselARM.dll', 'weaselARM64.dll', 'weaselARM64X.dll', 'rime.dll', 'WinSparkle.dll')
        foreach ($name in $targets) {
            $full = Join-Path $TargetDir $name
            if (-not (Test-Path -LiteralPath $full)) { continue }
            try {
                Remove-Item -LiteralPath $full -Force -ErrorAction Stop
            } catch {
                # 文件正被已运行程序映射锁定：Windows 允许重命名已加载 DLL 并登记重启删除
                $moved = "$full.old.$ts"
                try {
                    Move-Item -LiteralPath $full -Destination $moved -Force -ErrorAction Stop
                    [void][WeaselNative.FileOps]::MoveFileEx($moved, $null, 4) # MOVEFILE_DELAY_UNTIL_REBOOT
                    Write-Output "检测到运行中进程正在占用 $name，已安全重命名为 $([System.IO.Path]::GetFileName($moved)) 并登记重启后清理。"
                    $renamedAny = $true
                } catch {
                    Write-Error "无法替换被占用的组件 $name ：$($_.Exception.Message)"
                    exit 1
                }
            }
        }
        if ($renamedAny) { exit 3010 }
        exit 0
    }

    'IsolateUserDir' {
        $sids = New-Object System.Collections.Generic.HashSet[string]
        [void]$sids.Add([System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value)

        # 兼容跨账户 UAC：同时授予当前会话交互桌面 (explorer.exe) 所属用户完全控制权
        try {
            $curSession = [System.Diagnostics.Process]::GetCurrentProcess().SessionId
            $exp = Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" -ErrorAction SilentlyContinue |
                Where-Object { $_.SessionId -eq $curSession } | Select-Object -First 1
            if ($exp) {
                $ownerSid = (Invoke-CimMethod -InputObject $exp -MethodName GetOwnerSid -ErrorAction SilentlyContinue).Sid
                if ($ownerSid) { [void]$sids.Add($ownerSid) }
            }
        } catch { }

        foreach ($d in @($TargetDir, $SyncDir)) {
            if ($d -and (Test-Path -LiteralPath $d)) {
                # 第 1 步：仅在根目录设置纯净隔离 ACL（不加 /T，避免 /inheritance:r + (OI)(CI) 清空已有子文件权限）
                $icaclsArgs = @(
                    $d,
                    '/inheritance:r',
                    '/remove:g', '*S-1-5-32-545',
                    '/remove:g', '*S-1-15-2-1',
                    '/remove:g', '*S-1-15-2-2',
                    '/grant:r', '*S-1-5-18:(OI)(CI)F',
                    '/grant:r', '*S-1-5-32-544:(OI)(CI)F'
                )
                foreach ($s in $sids) {
                    $icaclsArgs += @('/grant:r', "*$($s):(OI)(CI)F")
                }
                $icaclsArgs += @('/C', '/Q')
                & icacls.exe @icaclsArgs
                if ($LASTEXITCODE -ne 0) {
                    Write-Error "icacls 根目录隔离失败 ($d)，退出码：$LASTEXITCODE"
                    exit $LASTEXITCODE
                }

                # 第 2 步：若目录内已有旧文件/子目录，使用 /reset /T 清除所有旧显式权限并干净继承根目录隔离权限
                $children = Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue
                if ($children -and $children.Count -gt 0) {
                    & icacls.exe (Join-Path $d '*') /reset /T /C /Q
                    if ($LASTEXITCODE -ne 0) {
                        Write-Error "icacls 子项权限重置失败 ($d)，退出码：$LASTEXITCODE"
                        exit $LASTEXITCODE
                    }
                }
            }
        }
        exit 0
    }

    'WriteInstallationYaml' {
        if (-not $TargetDir) { exit 1 }
        $outPath = Join-Path $TargetDir 'installation.yaml'
        if (Test-Path -LiteralPath $outPath) { exit 0 }
        $today = Get-Date -Format 'yyyy-MM-dd'
        $content = @(
            'distribution_code_name: Weasel'
            'distribution_name: "小狼毫雾凇融合版"'
            "distribution_version: $Version"
            "install_time: `"$today`""
            'installation_id: "weasel-rime-ice"'
            'rime_version: 1.18.0'
            "sync_dir: '$Drive/Rime/Sync'"
        ) -join "`r`n"
        $content += "`r`n"
        [System.IO.File]::WriteAllText($outPath, $content, [System.Text.UTF8Encoding]::new($false))
        exit 0
    }

    'VerifyDeployAndServer' {
        $buildWeasel = Join-Path $TargetDir 'build\weasel.yaml'
        $buildTable  = Join-Path $TargetDir 'build\rime_ice.table.bin'
        $errs = @()
        if (-not (Test-Path -LiteralPath $buildWeasel)) { $errs += '缺少 build\weasel.yaml' }
        if (-not (Test-Path -LiteralPath $buildTable))  { $errs += '缺少 build\rime_ice.table.bin' }
        if (-not (Test-Path 'HKLM:\SOFTWARE\Microsoft\CTF\TIP\{A3F4CDED-B1E9-41EE-9CA6-7B4D0DE6CB0A}')) {
            $errs += '注册表未检测到小狼毫 TSF TIP'
        }
        $srv = Get-Process -Name 'WeaselServer' -ErrorAction SilentlyContinue
        if (-not $srv) { $errs += 'WeaselServer.exe 未处于运行状态' }
        # 校验程序目录中 WeaselServer.exe 与 weaselx64.dll 主次版本一致，防止跨版本 IPC 错位
        if ($SyncDir -and (Test-Path -LiteralPath (Join-Path $SyncDir 'WeaselServer.exe')) -and (Test-Path -LiteralPath (Join-Path $SyncDir 'weaselx64.dll'))) {
            $vSrv = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $SyncDir 'WeaselServer.exe'))
            $vDll = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $SyncDir 'weaselx64.dll'))
            $sVer = "$($vSrv.FileMajorPart).$($vSrv.FileMinorPart).$($vSrv.FileBuildPart)"
            $dVer = "$($vDll.FileMajorPart).$($vDll.FileMinorPart).$($vDll.FileBuildPart)"
            if ($sVer -ne $dVer) {
                $errs += "内核与 TSF 组件版本不一致（WeaselServer=$sVer vs weaselx64.dll=$dVer），请重启后重新安装"
            }
        }
        if ($errs.Count -gt 0) {
            Write-Error ('安装验收未通过：' + ($errs -join '；'))
            exit 1
        }
        Write-Output '安装验收通过：TSF 注册、词库皮肤编译与 WeaselServer 服务均已就绪。'
        exit 0
    }

    'RegisterAutoCheckTask' {
        $exe = Join-Path $TargetDir 'RimeIceUpdater.exe'
        if (-not (Test-Path -LiteralPath $exe)) { exit 1 }
        $taskName = 'WeaselRimeIceAutoCheck'
        try {
            $act = New-ScheduledTaskAction -Execute $exe -Argument '--notify-check'
            $tLogon = New-ScheduledTaskTrigger -AtLogOn
            $tLogon.Delay = 'PT2M'
            $tRepeat = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(10) -RepetitionInterval (New-TimeSpan -Hours 12)
            $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable
            Register-ScheduledTask -TaskName $taskName -Action $act -Trigger @($tLogon, $tRepeat) -Settings $settings -Force | Out-Null
            Write-Output "已注册定时热更新推送任务：$taskName（开机延迟2分钟 + 每12小时静默检测）"
            exit 0
        } catch {
            Write-Error ("注册计划任务失败：" + $_.Exception.Message)
            exit 1
        }
    }

    'RemoveAutoCheckTask' {
        Unregister-ScheduledTask -TaskName 'WeaselRimeIceAutoCheck' -Confirm:$false -ErrorAction SilentlyContinue
        exit 0
    }
}
