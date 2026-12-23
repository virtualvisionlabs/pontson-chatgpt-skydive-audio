# Takes a picture of every state of the window, off screen, into build\look.
# The Windows microphone is not touched (a text file plays its part) and the secret is practically inaudible.
param([string]$Only = '')
$root = Split-Path $PSScriptRoot
$build = Join-Path $root 'build'
$exe = Join-Path $build 'PontSon.exe'
$out = Join-Path $build 'look'
New-Item -ItemType Directory -Force $out | Out-Null

Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class Look
{
    public struct R { public int L, T, Rt, B; }
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out R r, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
    delegate bool Each(IntPtr h, IntPtr x);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each f, IntPtr x);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    public static IntPtr Window(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, x) =>
        {
            int p; GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h)) found = h;
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static void Aware() { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
    public static string Shoot(IntPtr h, string file)
    {
        R w, v; GetWindowRect(h, out w); DwmGetWindowAttribute(h, 9, out v, 16);
        using (var all = new Bitmap(w.Rt - w.L, w.B - w.T))
        {
            using (Graphics g = Graphics.FromImage(all)) { IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
            var cut = new Rectangle(v.L - w.L, v.T - w.T, v.Rt - v.L, v.B - v.T);
            using (Bitmap seen = all.Clone(cut, PixelFormat.Format24bppRgb)) seen.Save(file, ImageFormat.Png);
            return cut.Width + "x" + cut.Height;
        }
    }
}
'@
[Look]::Aware()

function Start-Case([string]$name, [string]$arguments, [string]$app, [scriptblock]$during, [string]$defaults = "A`r`nA`r`nA`r`nA") {
    if ($Only -and $name -notlike $Only) { return }
    $folder = Join-Path $out "data-$name"
    New-Item -ItemType Directory -Force $folder | Out-Null
    [IO.File]::WriteAllText((Join-Path $folder 'windows.txt'), $defaults)
    $env:PONTSON_TEST_DIR = $folder
    $env:PONTSON_TEST_APP = $app
    $script:case = $name
    $p = Start-Process $exe -ArgumentList $arguments -PassThru
    try {
        Start-Sleep -Milliseconds 3500
        $script:window = [Look]::Window($p.Id)
        & $during
    }
    finally {
        & $exe --stop | Out-Null
        if (-not $p.WaitForExit(10000)) { $p.Kill(); "$name had to be killed" }
        $env:PONTSON_TEST_DIR = $null; $env:PONTSON_TEST_APP = $null
    }
}
function Save-Look([string]$suffix = '') {
    $size = [Look]::Shoot($script:window, (Join-Path $out "$($script:case)$suffix.png"))
    "$($script:case)$suffix.png $size"
}

$fake = Join-Path $build 'FakeSkydive.exe'
Copy-Item (Join-Path $build 'Tests.exe') $fake -Force

foreach ($l in 'english', 'french') {
    Start-Case "off-$l" "--$l" $null { Save-Look }
    Start-Case "on-$l" "--$l --start" $null { Save-Look }
    Start-Case "speakers-$l" "--$l --start --voice speakers" $null { Save-Look }
    Start-Case "headphones-$l" "--$l --start --voice headphones" $null { Save-Look }
    foreach ($problem in 'no-cable', 'output-is-cable', 'cable-in-speakers', 'blocked', 'small-screen') {
        $env:PONTSON_TEST_PRETEND = $problem
        Start-Case "$problem-$l" "--$l --start" $null { Save-Look }
        $env:PONTSON_TEST_PRETEND = $null
    }
    Start-Case "cable-is-mic-$l" "--$l" $null { Save-Look } "cable`r`ncable`r`ncable`r`nA"
    Start-Case "mic-changed-$l" "--$l --start" $null {
        [IO.File]::WriteAllText("$env:PONTSON_TEST_DIR\windows.txt", "B`r`nB`r`nB`r`nA`r`nB"); Start-Sleep -Milliseconds 1500; Save-Look
        1..6 | ForEach-Object {
            [IO.File]::WriteAllText("$env:PONTSON_TEST_DIR\windows.txt", "B`r`nB`r`nB`r`nA`r`nB"); Start-Sleep -Milliseconds 500
        }
        Save-Look '-again'
    }
    Start-Case "problem-$l" "--$l --start" 'FakeSkydive.exe' {
        $f = Start-Process $fake -ArgumentList 'record-real-mic 5' -PassThru -WindowStyle Hidden
        Start-Sleep -Milliseconds 2500; Save-Look; $f.WaitForExit()
    }
    Start-Case "blind-off-$l" "--$l" $null {
        & $exe --blind-test | Out-String -Stream; Start-Sleep -Milliseconds 700; Save-Look '-1-playing'
        Start-Sleep -Seconds 24; Save-Look '-2-sealed'
        & $exe --reveal | Out-String -Stream; Start-Sleep -Milliseconds 700; Save-Look '-3-revealed'
    }
    Start-Case "blind-on-$l" "--$l --start" $null { & $exe --blind-test | Out-String -Stream; Start-Sleep -Milliseconds 700; Save-Look }
}
