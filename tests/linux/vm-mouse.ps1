# Miš probnog VM-a (cab-secureboot-test) preko VirtualBox API-ja; prevlačenje usput snima ekran u snapshots/vm.
#   vm-mouse.ps1 move X Y | click X Y | rclick X Y | drag X1 Y1 X2 Y2 [-Name ime] | info
param([string]$Action, [int]$A = 0, [int]$B = 0, [int]$C = 0, [int]$D = 0, [string]$Name = 'now')

$shots = Join-Path (Split-Path (Split-Path $PSScriptRoot)) "snapshots\vm"
New-Item -ItemType Directory -Force $shots | Out-Null
$vbox = New-Object -ComObject VirtualBox.VirtualBox
$machine = $vbox.FindMachine('cab-secureboot-test')
$session = New-Object -ComObject VirtualBox.Session
$machine.LockMachine($session, 1)   # 1 = deljeno zaključavanje (VM već radi)
try {
    $mouse = $session.Console.Mouse
    function At([int]$x, [int]$y, [int]$buttons) { $mouse.PutMouseEventAbsolute($x + 1, $y + 1, 0, 0, $buttons); Start-Sleep -Milliseconds 60 }
    switch ($Action) {
        'move'   { At $A $B 0 }
        'click'  { At $A $B 0; At $A $B 1; At $A $B 0 }
        'rclick' { At $A $B 0; At $A $B 2; At $A $B 0 }
        'drag'   {
            At $A $B 0; Start-Sleep -Milliseconds 200; At $A $B 1; Start-Sleep -Milliseconds 300
            for ($i = 1; $i -le 24; $i++) { At ([int]($A + ($C - $A) * $i / 24)) ([int]($B + ($D - $B) * $i / 24)) 1 }
            Start-Sleep -Milliseconds 700
            # snimak dok se još prevlači (oznaka uz pokazivač), pa puštanje
            & "C:\Program Files\Oracle\VirtualBox\VBoxManage.exe" controlvm cab-secureboot-test screenshotpng (Join-Path $shots "$Name-drag.png")
            At $C $D 0
        }
        'info'   { "absolute=$($mouse.AbsoluteSupported) relative=$($mouse.RelativeSupported)" }
    }
} finally {
    $session.UnlockMachine()
}
