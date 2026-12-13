# Сборка KidGuard.exe и KidGuardAdmin.exe встроенным компилятором C# (.NET Framework 4.x).
$ErrorActionPreference = 'Stop'
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw 'csc.exe'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.ServiceProcess.dll',
          'System.Xml.dll','System.Management.dll','System.DirectoryServices.AccountManagement.dll',
          'System.Web.Extensions.dll',
          "$fw\WPF\UIAutomationClient.dll","$fw\WPF\UIAutomationTypes.dll","$fw\WPF\WindowsBase.dll") | ForEach-Object { "/r:$_" }

$src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName }
$iconMain = Join-Path $root 'assets\kidguard.ico'
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/win32icon:$iconMain" "/out:$out\KidGuard.exe" $refs $src
if ($LASTEXITCODE -ne 0) { throw "Сборка KidGuard.exe завершилась с ошибкой" }
Write-Host "Готово: $out\KidGuard.exe"

# Сборка клиента суперадминистратора (Windows)
$adminSrc = @(
    (Join-Path $root 'admin\AdminApp.cs'),
    (Join-Path $root 'src\Common.cs'),
    (Join-Path $root 'src\Native.cs'),
    (Join-Path $root 'src\Rules.cs'),
    (Join-Path $root 'src\Catalog.cs'),
    (Join-Path $root 'src\System.cs'),
    (Join-Path $root 'src\QrCode.cs'),
    (Join-Path $root 'src\RemoteProto.cs'),
    (Join-Path $root 'src\RemoteServer.cs'),
    (Join-Path $root 'src\Service.cs'),
    (Join-Path $root 'src\Agent.cs'),
    (Join-Path $root 'src\UI.cs'),
    (Join-Path $root 'src\Pages.cs'),
    (Join-Path $root 'src\RemotePage.cs'),
    (Join-Path $root 'src\Dialogs.cs')
)
$iconAdmin = Join-Path $root 'assets\kidguard-admin.ico'
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/win32icon:$iconAdmin" "/out:$out\KidGuardAdmin.exe" $refs $adminSrc
if ($LASTEXITCODE -ne 0) { throw "Сборка KidGuardAdmin.exe завершилась с ошибкой" }
Write-Host "Готово: $out\KidGuardAdmin.exe"
