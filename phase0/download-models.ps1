# Downloads the phase 0 OCR models, checks every file against a pinned SHA256 (published by RapidOCR for the models,
# recorded from the first download for the dictionaries), and shows which characters each dictionary can output.
# ASCII-only on purpose (Windows PowerShell 5.1 misreads non-ASCII in BOM-less scripts).
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$ProgressPreference = 'SilentlyContinue'  # the PS 5.1 progress bar makes Invoke-WebRequest very slow
$ms = 'https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0'
$root = Join-Path $PSScriptRoot 'models'
$files = @(
  @{ Url = "$ms/onnx/PP-OCRv6/det/PP-OCRv6_det_small.onnx"; Out = "$root\v6\PP-OCRv6_det_small.onnx"; Sha = '090f04abcd9d9a7498bc4ebf677e4cb9bdce1fe4197ddb7e529f1ef44e1ff94f' }
  @{ Url = "$ms/onnx/PP-OCRv6/rec/PP-OCRv6_rec_small.onnx"; Out = "$root\v6\PP-OCRv6_rec_small.onnx"; Sha = '6f327246b50388f3c176ae304bd95767ea6dc0c9ae92153ef8cbe210b3c14884' }
  @{ Url = "$ms/paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt"; Out = "$root\v6\ppocrv6_dict.txt"; Sha = 'b5f2bfe2bdd9448429e3e82b51c789775d9b42f2403d082b00662eb77e401c5d' }
  @{ Url = "$ms/onnx/PP-OCRv5/rec/ch_PP-OCRv5_rec_mobile.onnx"; Out = "$root\v5\ch_PP-OCRv5_rec_mobile.onnx"; Sha = '5825fc7ebf84ae7a412be049820b4d86d77620f204a041697b0494669b1742c5' }
  @{ Url = "$ms/paddle/PP-OCRv5/rec/ch_PP-OCRv5_rec_mobile/ppocrv5_dict.txt"; Out = "$root\v5\ppocrv5_dict.txt"; Sha = 'd1979e9f794c464c0d2e0b70a7fe14dd978e9dc644c0e71f14158cdf8342af1b' }
)
foreach ($f in $files) {
  New-Item -ItemType Directory -Force (Split-Path $f.Out) | Out-Null
  Invoke-WebRequest -Uri $f.Url -OutFile $f.Out -UseBasicParsing
  $hash = (Get-FileHash $f.Out -Algorithm SHA256).Hash.ToLower()
  if ($hash -eq $f.Sha) { $state = 'SHA256 OK' } else { Remove-Item $f.Out; $state = 'SHA256 MISMATCH -> deleted' }
  '{0,-30} {1,7:N1} MB  {2}' -f (Split-Path $f.Out -Leaf), ((Get-Item $f.Out -ErrorAction SilentlyContinue).Length / 1MB), $state
}
# Which of our target characters can each recognizer output at all? (a model can only emit characters in its dictionary)
$probe = [ordered]@{ 'a-acute' = 0xE1; 'e-acute' = 0xE9; 'n-tilde' = 0xF1; 'inverted-question' = 0xBF; 'inverted-exclamation' = 0xA1; 'hiragana-a' = 0x3042; 'katakana-a' = 0x30A2; 'cantonese-dei6' = 0x54CB; 'simplified-zhe' = 0x8FD9 }
foreach ($d in Get-ChildItem $root -Recurse -Filter '*_dict.txt') {
  $chars = Get-Content $d.FullName -Encoding UTF8
  $found = foreach ($k in $probe.Keys) { '{0}={1}' -f $k, $(if ($chars -ccontains [string][char]$probe[$k]) { 'yes' } else { 'NO' }) }
  '{0}: {1} characters | {2}' -f $d.Name, $chars.Count, ($found -join ' ')
}
