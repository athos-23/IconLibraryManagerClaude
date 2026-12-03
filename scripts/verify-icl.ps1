# Verifica con le API di Windows che le icone della libreria siano leggibili.
param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][int]$Expected)
$ErrorActionPreference = 'Stop'
Add-Type -Namespace Native -Name Icons -MemberDefinition @'
[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
public static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint count, uint flags);
[DllImport("user32.dll")]
public static extern bool DestroyIcon(IntPtr icon);
'@
$full = (Resolve-Path $Path).Path
$count = [Native.Icons]::ExtractIconEx($full, -1, $null, $null, 0)
if ($count -ne $Expected) { throw "Windows vede $count icone, attese $Expected." }
for ($i = 0; $i -lt $count; $i++) {
    foreach ($size in 16, 32, 256) {
        $handle = [IntPtr[]]::new(1)
        $id = [uint32[]]::new(1)
        $n = [Native.Icons]::PrivateExtractIcons($full, $i, $size, $size, $handle, $id, 1, 0)
        if ($n -ne 1 -or $handle[0] -eq [IntPtr]::Zero) { throw "Icona $i non estraibile a $size px." }
        [void][Native.Icons]::DestroyIcon($handle[0])
    }
}
Write-Host "OK: $count icone lette da Windows."
