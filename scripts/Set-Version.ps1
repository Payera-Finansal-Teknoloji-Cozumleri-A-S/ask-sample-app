<#
.SYNOPSIS
    Ürün sürümünü tek komutla değiştirir. Windows PowerShell 5.1 ve PowerShell 7 (macOS dahil) ile çalışır.

.DESCRIPTION
    Günceller:
      - Directory.Build.props   <Version>
      - README.md, docs/*.md   "Sürüm x.y.z" satırları ve indirme bağlantıları
      - Bütün .cs ve .axaml dosyalarının imza başlığı (başlığı olmayan dosyaya ekler)
    CHANGELOG.md'ye sürüm notunu siz yazın.

    Sürümleme kuralı:  BÜYÜK.KÜÇÜK.YAMA
      YAMA  (1.0.0 -> 1.0.1)  hata düzeltmesi, metin değişikliği
      KÜÇÜK (1.0.x -> 1.1.0)  yeni özellik; mevcut entegrasyonlar bozulmaz
      BÜYÜK (1.x.x -> 2.0.0)  entegratörün kodunu değiştirmesini gerektiren değişiklik

.EXAMPLE
    pwsh scripts/Set-Version.ps1 1.0.1
#>
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-Text($path) { [System.IO.File]::ReadAllText($path) }
function Write-Text($path, $text) { [System.IO.File]::WriteAllText($path, $text, $utf8) }

# --- Directory.Build.props: sürüm burada yaşar; kimlik bilgisi de buradan okunur ---
$propsPath = Join-Path $root 'Directory.Build.props'
$props = Read-Text $propsPath
$props = [regex]::Replace($props, '<Version>[^<]*</Version>', "<Version>$Version</Version>")
Write-Text $propsPath $props

function Get-Prop($name) { ([regex]::Match($props, "<$name>([^<]*)</$name>")).Groups[1].Value }
$product = Get-Prop 'Product'
$company = Get-Prop 'Company'

# --- Belgeler ---
$docs = @(Join-Path $root 'README.md') +
    @(Get-ChildItem (Join-Path $root 'docs') -Filter '*.md' -File | ForEach-Object { $_.FullName })
foreach ($path in $docs) {
    if (Test-Path $path) {
        $text = [regex]::Replace((Read-Text $path), 'Sürüm \d+\.\d+\.\d+', "Sürüm $Version")
        # Doğrudan indirme bağlantıları: .../releases/download/v<sürüm>/AskSampleApp-<sürüm>-<platform>...zip
        $text = [regex]::Replace($text, 'releases/download/v\d+\.\d+\.\d+/AskSampleApp-\d+\.\d+\.\d+-',
            "releases/download/v$Version/AskSampleApp-$Version-")
        Write-Text $path $text
    }
}

# --- Kod başlıkları ---
$bodyLines = @(
    "$product · Sürüm $Version",
    "$company ürünüdür. Bu bir örnek uygulamadır."
)
$rule = '-' * 81

$files = Get-ChildItem -Path (Join-Path $root 'src'), (Join-Path $root 'tools'), (Join-Path $root 'tests'), (Join-Path $root 'samples') `
    -Recurse -File -Include '*.cs', '*.axaml' |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }

$updated = 0
foreach ($file in $files) {
    $text = Read-Text $file.FullName
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }

    if ($file.Extension -eq '.cs') {
        $header = (@("// $rule") + ($bodyLines | ForEach-Object { "//  $_" }) + @("// $rule")) -join $nl
        $pattern = '^// -{81}\r?\n(//.*\r?\n)*?// -{81}'
    } else {
        # XML yorumu "--" içeremez; XAML başlığında çizgi "=" ile çizilir.
        $xmlRule = '=' * 81
        $header = (@("<!-- $xmlRule") + ($bodyLines | ForEach-Object { "     $_" }) + @("     $xmlRule -->")) -join $nl
        $pattern = '^<!-- ={81}[\s\S]*?={81} -->'
    }

    $new = if ([regex]::IsMatch($text, $pattern)) {
        [regex]::Replace($text, $pattern, $header.Replace('$', '$$'), 1)
    } else {
        $header + $nl + $nl + $text
    }

    if ($new -ne $text) {
        Write-Text $file.FullName $new
        $updated++
    }
}

Write-Host "Sürüm $Version olarak ayarlandı. Güncellenen kod dosyası: $updated."
Write-Host "Şimdi CHANGELOG.md'ye '## $Version' başlığıyla değişiklik notunu ekleyin."
Write-Host "Yayımlamak için: CHANGELOG başlığına tarihi yazın, main'e birleştirin, sonra pwsh scripts/Release.ps1"
