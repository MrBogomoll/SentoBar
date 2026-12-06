param([switch]$Quiet,[switch]$KeepData,[switch]$RemoveData)
$ErrorActionPreference = 'Stop'

function Get-SentoBarDataRoots([string]$LocalRoot, [string]$TempRoot) {
    $local = [IO.Path]::GetFullPath($LocalRoot)
    $temp = [IO.Path]::GetFullPath($TempRoot)
    $roots = @('SentoBar','SentoBar-Updates') | ForEach-Object { Join-Path $local $_ }
    # Interrupted profile migrations and speech jobs belong to this app only.
    foreach ($parent in @($local,$temp)) {
        if (Test-Path -LiteralPath $parent -PathType Container) {
            $roots += @(Get-ChildItem -LiteralPath $parent -Directory -Force | Where-Object {
                ($parent -eq $local -and $_.Name -match '^SentoBar\.migration-[a-f0-9]{32}$') -or
                ($parent -eq $temp -and $_.Name -match '^SentoBar-speech-[a-f0-9]{32}$')
            } | ForEach-Object FullName)
        }
    }
    foreach ($name in @('SentoBar','SentoBar-Setup','SentoBar-win-x64-Setup','SentoBar-win-arm64-Setup','SentoBar-UpdateHelper','SentoBar-Previous')) {
        $roots += Join-Path (Join-Path $temp '.net') $name
    }
    $net=Join-Path $temp '.net'
    if (Test-Path -LiteralPath $net -PathType Container) {
        $roots += @(Get-ChildItem -LiteralPath $net -Directory -Force | Where-Object {
            $_.Name -match '^SentoBar-\d+\.\d+\.\d+(?:_b\.\d+)?-win-(?:x64|arm64)-Setup$'
        } | ForEach-Object FullName)
    }
    return @($roots | ForEach-Object { [IO.Path]::GetFullPath($_) } | Select-Object -Unique)
}

function Assert-SentoBarOwnedPath([string]$Path,[string]$Root) {
    $full = [IO.Path]::GetFullPath($Path)
    $base = [IO.Path]::GetFullPath($Root).TrimEnd('\','/')
    if ($base -eq [IO.Path]::GetPathRoot($base).TrimEnd('\','/') -or
        ($full -ne $base -and -not $full.StartsWith($base+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase))) {
        throw 'Путь очистки находится вне отдельной папки приложения.'
    }
    # Validate ancestors too: no junction may redirect a validated root elsewhere.
    $cursor = $full
    while ($cursor) {
        if (Test-Path -LiteralPath $cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Очистка остановлена: найдена ссылка на папку или файл: $cursor"
            }
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
    return $full
}

function New-SentoBarRemovalPlan([string[]]$Roots) {
    $files = New-Object 'Collections.Generic.List[object]'
    $directories = New-Object 'Collections.Generic.List[object]'
    foreach ($root in $Roots) {
        $full = Assert-SentoBarOwnedPath $root $root
        if (-not (Test-Path -LiteralPath $full)) { continue }
        if (-not (Test-Path -LiteralPath $full -PathType Container)) { throw "Ожидалась папка приложения: $full" }
        $pending = New-Object 'Collections.Generic.Stack[string]'
        $pending.Push($full)
        while ($pending.Count -gt 0) {
            $folder = $pending.Pop()
            $null = Assert-SentoBarOwnedPath $folder $full
            $directories.Add([pscustomobject]@{Path=$folder;Root=$full})
            foreach ($entry in Get-ChildItem -LiteralPath $folder -Force) {
                $path = Assert-SentoBarOwnedPath $entry.FullName $full
                if ($entry.PSIsContainer) { $pending.Push($path) }
                else { $files.Add([pscustomobject]@{Path=$path;Root=$full}) }
            }
        }
    }
    return [pscustomobject]@{Files=$files.ToArray();Directories=@($directories.ToArray() | Sort-Object { $_.Path.Length } -Descending)}
}

function Remove-SentoBarPlannedData($Plan) {
    # Preflight the entire plan before the first mutation, then check each item again.
    foreach ($entry in @($Plan.Files)+@($Plan.Directories)) { $null = Assert-SentoBarOwnedPath $entry.Path $entry.Root }
    foreach ($entry in $Plan.Files) {
        $path = Assert-SentoBarOwnedPath $entry.Path $entry.Root
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
    }
    foreach ($entry in $Plan.Directories) {
        $path = Assert-SentoBarOwnedPath $entry.Path $entry.Root
        # A concurrent writer is an error; never recursively delete an unplanned item.
        if (Test-Path -LiteralPath $path -PathType Container) { [IO.Directory]::Delete($path,$false) }
    }
}

function Remove-SentoBarSavedKeys {
    if (-not ('SentoBarUninstallCredentials' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
public static class SentoBarUninstallCredentials {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] private struct Credential {
        public uint Flags,Type; public string TargetName; public string Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME Written; public uint Size;
        public IntPtr Blob; public uint Persist,Count; public IntPtr Attributes; public string Alias,UserName;
    }
    [DllImport("advapi32",EntryPoint="CredEnumerateW",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)] private static extern bool Enumerate(string filter,uint flags,out uint count,out IntPtr list);
    [DllImport("advapi32",EntryPoint="CredDeleteW",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)] private static extern bool Delete(string target,uint type,uint flags);
    [DllImport("advapi32")] private static extern void CredFree(IntPtr pointer);
    public static void Remove() {
        uint count; IntPtr list;
        if(!Enumerate("SentoBar/Assistant/*",0,out count,out list)) {
            int code=Marshal.GetLastWin32Error();if(code==1168)return;throw new Win32Exception(code);
        }
        try {
            for(int i=0;i<count;i++) {
                var entry=(Credential)Marshal.PtrToStructure(Marshal.ReadIntPtr(list,i*IntPtr.Size),typeof(Credential));
                if(entry.Type!=1 || !Regex.IsMatch(entry.TargetName,@"^SentoBar/Assistant/[a-fA-F0-9]{32}$"))continue;
                if(!Delete(entry.TargetName,1,0) && Marshal.GetLastWin32Error()!=1168)throw new Win32Exception(Marshal.GetLastWin32Error());
            }
        } finally { CredFree(list); }
    }
}
'@
    }
    [SentoBarUninstallCredentials]::Remove()
}

function New-SentoBarUninstallDialog([bool]$RemoveAll) {
    Add-Type -AssemblyName System.Windows.Forms
    [Windows.Forms.Application]::EnableVisualStyles()
    $form = New-Object Windows.Forms.Form
    $form.Text='Удаление SentoBar';$form.ClientSize=New-Object Drawing.Size(620,285)
    $form.FormBorderStyle='FixedDialog';$form.StartPosition='CenterScreen';$form.MaximizeBox=$false;$form.MinimizeBox=$false
    $heading=New-Object Windows.Forms.Label;$heading.Text='Удалить SentoBar с этого компьютера?';$heading.Location=New-Object Drawing.Point(24,22);$heading.Size=New-Object Drawing.Size(570,30)
    $heading.Font=New-Object Drawing.Font('Segoe UI',14);$form.Controls.Add($heading)
    $choice=New-Object Windows.Forms.CheckBox;$choice.Text='Также удалить мои данные и скачанные голосовые модели';$choice.Checked=$removeAll;$choice.Location=New-Object Drawing.Point(24,68);$choice.Size=New-Object Drawing.Size(570,38);$form.Controls.Add($choice)
    $detail=New-Object Windows.Forms.Label;$detail.Text='Включает настройки, историю, кэши, скачанные движки и сохранённые ключи API. Файлы вне SentoBar и общие компоненты Windows сохранятся.';$detail.Location=New-Object Drawing.Point(24,108);$detail.Size=New-Object Drawing.Size(570,72);$form.Controls.Add($detail)
    $confirm=New-Object Windows.Forms.Button;$confirm.Text='Удалить';$confirm.DialogResult='OK';$confirm.Location=New-Object Drawing.Point(380,222);$confirm.Size=New-Object Drawing.Size(100,34);$form.Controls.Add($confirm)
    $cancel=New-Object Windows.Forms.Button;$cancel.Text='Отмена';$cancel.DialogResult='Cancel';$cancel.Location=New-Object Drawing.Point(492,222);$cancel.Size=New-Object Drawing.Size(100,34);$form.Controls.Add($cancel)
    $form.AcceptButton=$confirm;$form.CancelButton=$cancel
    $form.Tag=$choice
    return $form
}

function Invoke-SentoBarUninstall {
    if ($KeepData -and $RemoveData) { throw 'Выберите только один параметр: KeepData или RemoveData.' }
    $removeAll = -not $KeepData
    $islandTarget = [IO.Path]::GetFullPath($PSScriptRoot)
    $uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SentoBar'
    $registered = (Get-ItemProperty -LiteralPath $uninstallKey -Name InstallLocation -ErrorAction Stop).InstallLocation
    if ($islandTarget -ne [IO.Path]::GetFullPath($registered)) { throw 'Неверное расположение программы удаления.' }
    $null = Assert-SentoBarOwnedPath $islandTarget $islandTarget
    if (-not $Quiet) {
        $form=New-SentoBarUninstallDialog $removeAll
        try { if ($form.ShowDialog() -ne 'OK') { return };$removeAll=$form.Tag.Checked } finally { $form.Dispose() }
    }
    $local=[Environment]::GetFolderPath('LocalApplicationData')
    $roots=Get-SentoBarDataRoots $local ([IO.Path]::GetTempPath())
    # Validate roots before stopping anything. Imported engines outside these roots are not owned.
    foreach ($root in $roots) { $null=Assert-SentoBarOwnedPath $root $root }
    $appExe=Join-Path $islandTarget 'SentoBar.exe'
    if (Test-Path -LiteralPath $appExe) { Start-Process -FilePath $appExe -ArgumentList '--exit' -WindowStyle Hidden -Wait }
    Start-Sleep -Milliseconds 800
    foreach ($process in Get-Process) {
        try { $processPath=$process.Path } catch { continue }
        if (-not $processPath -or $process.Id -eq $PID) { continue }
        $owned=$processPath.StartsWith($islandTarget.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)
        foreach ($root in $roots) { if ($processPath.StartsWith($root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) { $owned=$true } }
        if ($owned) {
            try { if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction Stop };if(-not $process.WaitForExit(10000)){throw 'Процесс приложения не завершился. Закройте SentoBar и повторите попытку.'} }
            catch { if (-not $process.HasExited) { throw } }
        }
    }
    if ($removeAll) {
        $plan=New-SentoBarRemovalPlan $roots
        Remove-SentoBarSavedKeys
        Remove-SentoBarPlannedData $plan
    }
    $startupKey='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    foreach ($name in @('SentoBar','LumaIsland','BillyNabilaIsland')) {
        $value=(Get-ItemProperty -LiteralPath $startupKey -Name $name -ErrorAction SilentlyContinue).$name
        if ($value -and $value.Contains($islandTarget)) { Remove-ItemProperty -LiteralPath $startupKey -Name $name }
    }
    $programs=[Environment]::GetFolderPath('Programs')
    $shell=New-Object -ComObject WScript.Shell
    try {
        foreach ($name in @('SentoBar.lnk','Uninstall SentoBar.lnk','Luma Island.lnk','BillyNabila Island.lnk')) {
            $shortcut=Join-Path $programs $name
            if (-not (Test-Path -LiteralPath $shortcut)) { continue }
            $link=$shell.CreateShortcut($shortcut)
            try {
                $ownedExecutables=@($appExe,(Join-Path $islandTarget 'LumaIsland.exe'),(Join-Path $islandTarget 'BillyNabilaIsland.exe'))
                $ownedUninstall=$name -eq 'Uninstall SentoBar.lnk' -and $link.Arguments.Contains(('"'+(Join-Path $islandTarget 'Uninstall.ps1')+'"'))
                if ($ownedExecutables -contains $link.TargetPath -or $ownedUninstall) { Remove-Item -LiteralPath $shortcut -Force }
            }
            finally { [Runtime.InteropServices.Marshal]::FinalReleaseComObject($link) | Out-Null }
        }
    } finally { [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) | Out-Null }
    foreach ($name in @('SentoBar.exe','SentoBar.UI.exe','SentoBar.Core.exe','SentoBar.ico','LumaIsland.exe','BillyNabilaIsland.exe','Uninstall.ps1','LICENSE','LUCIDE-LICENSE.txt','MANROPE-OFL.txt','NAudio-LICENSE.txt','System.Speech-LICENSE.txt','DOTNET-LICENSE.txt','DOTNET-ThirdPartyNotices.txt','ROMAJI-ThirdPartyNotices.txt','LYRICS-LANGUAGE-LICENSE.txt','WebView2-Notices.txt','NATIVE-ThirdPartyNotices.txt','RUST-Library-COPYRIGHT.html')) {
        $path=Assert-SentoBarOwnedPath (Join-Path $islandTarget $name) $islandTarget
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
    }
    if ((Test-Path -LiteralPath $islandTarget -PathType Container) -and -not (Get-ChildItem -LiteralPath $islandTarget -Force | Select-Object -First 1)) { [IO.Directory]::Delete($islandTarget,$false) }
    Remove-Item -LiteralPath $uninstallKey -Force
    if (-not $Quiet) { [Windows.Forms.MessageBox]::Show('SentoBar удалён.','SentoBar') | Out-Null }
}

# Dot-source only exposes helpers for isolated fixture tests; no Registry or credential changes.
if ($MyInvocation.InvocationName -eq '.') { return }
try { Invoke-SentoBarUninstall }
catch {
    if (-not $Quiet) { Add-Type -AssemblyName System.Windows.Forms;[Windows.Forms.MessageBox]::Show(('Не удалось завершить удаление. '+$_.Exception.Message),'SentoBar') | Out-Null }
    else { [Console]::Error.WriteLine($_.Exception.Message) }
    exit 1
}
