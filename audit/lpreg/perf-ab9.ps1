# A/B perf round 9 (session 112: hyphen print rewrite no.38, melisma left-align +
# span reservation + extender held-end no.39, audit tags only thereafter).
# 999-bar inputs, interleaved runs, median-of-5 BOTH orders.
# Base = fc028f84 (the commit before this session's first repair).
# Heavy sides of THESE changes:
#  - perf-lyrmel1k: hyphen + __ ~ extender EVERY bar = AppendDashes per hyphen,
#    collector marker rewrites, melisma left-align edges, HeldEndInkRight's
#    systems scan per extender (the only O(bars) probe per item this session).
#    Hyphen Y/thickness and extender end moved BY DESIGN -> no hash.
#  - perf-lyrplain1k: plain centred syllables = the common-case cost of the
#    (Left, Centre) edges refactor and the span reservation rewrite with NO
#    melisma anywhere. Output must be HASH-IDENTICAL to base.
$base = 'C:\MyProj\LilySharp-perfbase-5026\LilySharp.Cli\bin\Release\net9.0\lysc.dll'
$curr = 'C:\MyProj\LilySharp\LilySharp.Cli\bin\Release\net9.0\lysc.dll'
if (-not (Test-Path $base)) { throw 'baseline dll missing' }
if (-not (Test-Path $curr)) { throw 'current dll missing' }

$inputs = @(
  @{ Name='lyrmel1k (hyphen+melisma extender; moved by design)'; File='C:\MyProj\LilySharp\audit\lpreg\perf-lyrmel1k.lys'; Hash=$false },
  @{ Name='lyrplain1k (plain lyrics; hash must match)'; File='C:\MyProj\LilySharp\audit\lpreg\perf-lyrplain1k.lys'; Hash=$true }
)

function MedianOf($xs) { $s = $xs | Sort-Object; $s[[int](($s.Count - 1) / 2)] }

# lysc names each output for its book (<stem>.svg); -d picks the folder, one per side.
$out = 'C:\MyProj\LilySharp\audit\lpreg'
function Invoke-PerfSvg($dll, $file, $dir) { & dotnet $dll svg -d (Join-Path $out $dir) $file 2>&1 | Out-Null }

foreach ($inp in $inputs) {
  $stem = [IO.Path]::GetFileNameWithoutExtension($inp.File)
  foreach ($order in 'base-first', 'curr-first') {
    $tb = @(); $tc = @()
    Invoke-PerfSvg $base $inp.File 'perf-wb'
    Invoke-PerfSvg $curr $inp.File 'perf-wc'
    for ($i = 0; $i -lt 5; $i++) {
      if ($order -eq 'base-first') {
        $tb += (Measure-Command { Invoke-PerfSvg $base $inp.File 'perf-b' }).TotalMilliseconds
        $tc += (Measure-Command { Invoke-PerfSvg $curr $inp.File 'perf-c' }).TotalMilliseconds
      } else {
        $tc += (Measure-Command { Invoke-PerfSvg $curr $inp.File 'perf-c' }).TotalMilliseconds
        $tb += (Measure-Command { Invoke-PerfSvg $base $inp.File 'perf-b' }).TotalMilliseconds
      }
    }
    $mb = MedianOf $tb; $mc = MedianOf $tc
    "{0} [{1}]: base med {2:F0} ms | curr med {3:F0} ms | delta {4:+0.0;-0.0}%  (base: {5} / curr: {6})" -f `
      $inp.Name, $order, $mb, $mc, (($mc - $mb) / $mb * 100),
      (($tb | ForEach-Object { '{0:F0}' -f $_ }) -join ' '), (($tc | ForEach-Object { '{0:F0}' -f $_ }) -join ' ')
  }
  if ($inp.Hash) {
    $hb = (Get-FileHash (Join-Path $out "perf-b\$stem.svg")).Hash
    $hc = (Get-FileHash (Join-Path $out "perf-c\$stem.svg")).Hash
    "  svg hash: base $($hb.Substring(0,12)) / curr $($hc.Substring(0,12)) match=$($hb -eq $hc)"
  }
}
