$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $env:PACMAN_DIR
Add-Type -Name ConsoleSignal -Namespace Lan -MemberDefinition '
[DllImport("kernel32.dll")] public static extern bool FreeConsole();
[DllImport("kernel32.dll")] public static extern bool AttachConsole(uint id);
[DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(IntPtr fn, bool ignore);
[DllImport("kernel32.dll")] public static extern bool GenerateConsoleCtrlEvent(uint signal, uint group);'
$arguments = 'Pacman.Server.dll --address {0} --port {1} --database "{2}"' -f $env:PACMAN_IP,$env:PACMAN_PORT,$env:PACMAN_DB
if (Test-Path stop) { exit 0 }
$child = Start-Process dotnet.exe -WorkingDirectory $env:PACMAN_DIR -ArgumentList $arguments -WindowStyle Hidden -PassThru -RedirectStandardOutput server.log -RedirectStandardError error.log
try {
    while (!$child.HasExited -and !(Test-Path stop)) {
        if (!(Test-Path ready)) {
            $listener = Get-NetTCPConnection -State Listen -LocalAddress $env:PACMAN_IP -LocalPort $env:PACMAN_PORT -OwningProcess $child.Id -ErrorAction SilentlyContinue
            if ($listener) { New-Item ready -ItemType File | Out-Null }
        }
        Start-Sleep -Milliseconds 200
    }
} finally {
    if (!$child.HasExited) {
        # Start-Process gives this server a private console.
        [void][Lan.ConsoleSignal]::FreeConsole()
        if ([Lan.ConsoleSignal]::AttachConsole($child.Id)) {
            [void][Lan.ConsoleSignal]::SetConsoleCtrlHandler([IntPtr]::Zero,$true)
            [void][Lan.ConsoleSignal]::GenerateConsoleCtrlEvent(0,0)
            [void]$child.WaitForExit(5000)
        }
        if (!$child.HasExited) {
            Write-Warning 'Server required forced shutdown'
            $child.Kill()
        }
    }
    $child.WaitForExit()
}
