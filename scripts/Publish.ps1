<#
.SYNOPSIS
    Dağıtılacak hazır paketleri üretir: çift tıklayınca çalışan tek dosya uygulamalar.

.DESCRIPTION
    Her platform için dist/ altında bir klasör ve iki zip oluşturur:

      dist/AskSampleApp-1.0.0-win-x64.zip            Tam paket: yazılım evleri için
        AskSampleApp.exe     Örnek Harici Satış Uygulaması
        AskSimulator.exe     Cihazsız deneme için ASK simülatörü
        BENIOKU.txt          Kısa kullanım
        README.md, CHANGELOG.md
        docs/                Belgeler: entegrasyon kılavuzu, cihaza bağlanma, protokol, sorun giderme
        platform-tools/      USB kablo için adb (yalnızca Windows paketinde)
        Kaynak/              Çözümün kaynak kodu (kütüphane, örnek uygulama, simülatör, testler, örnekler)
        Entegrasyon/         Yazılım evinin kendi projesine ekleyeceği her şey:
          Payera.Ask.Client.<sürüm>.nupkg   NuGet paketi (.NET 8+ ve .NET Framework 4.6.2+)
          Ornekler/          QuickStart (C#), Node.js, Java, Android (Kotlin + AIDL)

      dist/AskSampleApp-1.0.0-win-x64-uygulama.zip   Yalnızca uygulama: saha testi ve deneme için
        AskSampleApp.exe     Tam paketteki dosyanın aynısı
        BENIOKU.txt          Kısa kullanım
        platform-tools/      USB kablo için adb (yalnızca Windows paketinde)

    Örnek uygulama güncellemeyi tam paketten kurar ve onu adından tanır (AskSampleApp-<sürüm>-<platform>.zip);
    bu adları değiştirmeyin.

    Paketler .NET kurulumu gerektirmez (self-contained). Sürüm Directory.Build.props'tan okunur.

.EXAMPLE
    pwsh scripts/Publish.ps1                          # Windows x64
    pwsh scripts/Publish.ps1 win-x64, osx-arm64       # Windows + Apple Silicon Mac
#>
param(
    [ValidateSet('win-x64', 'win-arm64', 'osx-arm64', 'osx-x64', 'linux-x64')]
    [string[]]$Runtimes = @('win-x64')
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)

$props = [System.IO.File]::ReadAllText((Join-Path $root 'Directory.Build.props'))
function Get-Prop($name) { ([regex]::Match($props, "<$name>([^<]*)</$name>")).Groups[1].Value }
$version = Get-Prop 'Version'
$company = Get-Prop 'Company'
$repositoryUrl = Get-Prop 'RepositoryUrl'

$projects = @(
    (Join-Path $root 'src/Payera.Ask.SampleApp/Payera.Ask.SampleApp.csproj'),
    (Join-Path $root 'tools/Payera.Ask.Simulator/Payera.Ask.Simulator.csproj')
)

# Klasörün içeriğini zip'ler. Compress-Archive kullanılmaz: Windows PowerShell 5.1'de klasör ayıracını "\" yazar,
# macOS ve Linux öyle bir arşivi klasörlere açamaz.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
function New-Zip($directory, $zip) {
    if (Test-Path $zip) { Remove-Item $zip -Force }
    $base = (Resolve-Path $directory).Path.TrimEnd('\', '/')
    $archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem $base -Recurse -File -Force) {
            $entry = $file.FullName.Substring($base.Length + 1).Replace('\', '/')
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive, $file.FullName, $entry, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally {
        $archive.Dispose()
    }
}

# BENIOKU.txt: bölümler arasında birer boş satır, Windows satır sonu.
function Write-ReadMe($path, $sections) {
    $text = ($sections -join "`n`n").Replace("`r`n", "`n").Replace("`n", "`r`n")
    [System.IO.File]::WriteAllText($path, $text, $utf8)
}

foreach ($rid in $Runtimes) {
    $name = "AskSampleApp-$version-$rid"
    $out = Join-Path $root "dist/$name"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }

    foreach ($project in $projects) {
        Write-Host "Yayınlanıyor: $(Split-Path -Leaf $project) ($rid)"
        & dotnet publish $project -c Release -r $rid -o $out -p:PublishSingleFile=true -nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız: $project ($rid)" }
    }

    # Hata ayıklama sembolleri ve XML belgeleri pakete girmez (Avalonia'nın yerel kütüphaneleri ~100 MB .pdb bırakır).
    Get-ChildItem $out -File -Include '*.pdb', '*.xml' -Recurse | Remove-Item -Force

    # Belgeler depodaki yerinde durur (docs/): README'deki bağlantılar ve görsel pakette de çalışır.
    Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md'), (Join-Path $root 'LICENSE'), (Join-Path $root 'SECURITY.md') $out
    Copy-Item (Join-Path $root 'docs') $out -Recurse

    # USB kablo için adb uygulamanın yanına konur: teknisyen bilgisayarında Android SDK kurulu olmaz. Kütüphane adb'yi
    # önce SDK'da, sonra uygulamanın platform-tools klasöründe arar. Yalnızca Windows paketine konur.
    if ($rid -like 'win-*') {
        $sdkRoots = @($env:ANDROID_HOME, $env:ANDROID_SDK_ROOT, (Join-Path $env:LOCALAPPDATA 'Android\Sdk')) | Where-Object { $_ }
        $tools = $sdkRoots | ForEach-Object { Join-Path $_ 'platform-tools' } | Where-Object { Test-Path (Join-Path $_ 'adb.exe') } | Select-Object -First 1
        if (-not $tools) { throw "adb bulunamadı: Android SDK platform-tools kurulu olmalı (ANDROID_HOME)" }
        $adbOut = Join-Path $out 'platform-tools'
        New-Item -ItemType Directory -Force $adbOut | Out-Null
        foreach ($file in 'adb.exe', 'AdbWinApi.dll', 'AdbWinUsbApi.dll', 'NOTICE.txt') {
            Copy-Item (Join-Path $tools $file) $adbOut
        }
        Write-Host "adb eklendi: $tools"
    }

    # Entegrasyon: kütüphanenin NuGet paketi (iki hedef, XML belgeleriyle) ve örnek kodlar.
    $integration = Join-Path $out 'Entegrasyon'
    Write-Host "Paketleniyor: Payera.Ask.Client (NuGet)"
    & dotnet pack (Join-Path $root 'src/Payera.Ask.Client/Payera.Ask.Client.csproj') -c Release -o $integration -nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "dotnet pack başarısız: Payera.Ask.Client" }
    $samples = Join-Path $integration 'Ornekler'
    New-Item -ItemType Directory -Force (Join-Path $samples 'QuickStart') | Out-Null
    Copy-Item (Join-Path $root 'samples/Payera.Ask.QuickStart/Program.cs') (Join-Path $samples 'QuickStart')
    Copy-Item (Join-Path $root 'samples/nodejs'), (Join-Path $root 'samples/java'), (Join-Path $root 'samples/android') $samples -Recurse

    # Kaynak: çözümün tamamı (kütüphane, örnek uygulama, simülatör, testler, örnekler, belgeler). Derleme çıktıları,
    # IDE'nin yerel dosyaları ve paket klasörü girmez.
    Write-Host "Kaynak kopyalanıyor"
    $source = Join-Path $out 'Kaynak'
    $skip = '[\\/](bin|obj|dist|TestResults|\.vs|\.idea|\.claude|\.git|node_modules)([\\/]|$)'
    Get-ChildItem $root -Recurse -File -Force |
        Where-Object { $_.FullName.Substring($root.Length) -notmatch $skip -and $_.Name -notlike '*.user' } |
        ForEach-Object {
            $target = Join-Path $source $_.FullName.Substring($root.Length + 1)
            New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
            Copy-Item $_.FullName $target
        }

    # BENIOKU.txt bölümleri. İki paket aynı metni paylaşır; içindekiler pakete göre değişir, cihazsız deneme
    # (simülatör) yalnızca tam pakette anlatılır.
    $exe = if ($rid -like 'win-*') { '.exe' } else { '' }
    $heading = @"
Payera ASK Örnek Harici Satış Uygulaması · Sürüm $version
$company ürünüdür. Bu bir örnek uygulamadır.
"@
    $contents = @"
İÇİNDEKİLER
  AskSampleApp$exe    Örnek uygulama. Çift tıklayarak açın; .NET kurulumu gerekmez.
  AskSimulator$exe    ASK simülatörü. Cihaz olmadan denemek için.
  README.md           Genel bakış ve hızlı başlangıç. Buradan başlayın.
  docs\               Belgeler:
    ENTEGRASYON.md    Entegrasyon kılavuzu (kod örnekleriyle).
    BAGLANTI.md       Cihaza bağlanma: lisans, cihaz ayarları, Wi-Fi / Ethernet, USB kablo.
    UYGULAMA.md       Örnek uygulama ve simülatör.
    PROTOKOL.md       Mesaj protokolü; .NET dışı dillerde entegrasyon için.
    SORUN-GIDERME.md  Sık karşılaşılan iletiler ve çözümleri.
    GELISTIRME.md     Kaynak koddan derleme, testler, paket üretme.
  CHANGELOG.md        Sürüm notları.
  LICENSE             Kaynak kodun lisansı (MIT).
  SECURITY.md         Güvenlik açığı bildirme.
  Kaynak\             Çözümün kaynak kodu: kütüphane, örnek uygulama, simülatör, testler, örnekler.
                      Açmak için AskSampleApp.slnx (Visual Studio 2022 17.13+ ya da .NET 10 SDK).
  Entegrasyon\        Kendi projenize ekleyecekleriniz:
    Payera.Ask.Client.$version.nupkg   .NET kütüphanesi (.NET 8+ ve .NET Framework 4.6.2+). Visual Studio'da
                                       bu klasörü NuGet paket kaynağı olarak ekleyip "Payera.Ask.Client"ı kurun.
    Ornekler\QuickStart  En kısa C# entegrasyonu (bütün bağlantı yolları).
    Ornekler\nodejs, java  .NET dışı diller: soket ve REST.
    Ornekler\android     Cihazdaki Android uygulaması için AIDL dosyaları ve Kotlin istemci.
"@
    $simulator = @"
CİHAZ OLMADAN DENEMEK
  1. AskSimulator$exe dosyasını açın (konsol penceresinde "Dinleniyor: 0.0.0.0:9000" yazar).
  2. AskSampleApp$exe dosyasını açın.
  3. Yerel ağ · 127.0.0.1 · port 9000 · istemci "dev" · lisans "dev-license" ile Bağlan.
  4. Satışı başlat. Tutarın kuruşu sonucu belirler: ,51 red · ,52 zaman aşımı · ,53 vazgeçildi · ,54 belirsiz.
  5. Fişi kendiniz basacaksanız simülatörü komut satırından --print-owner 2 ile açın: müşteri fişi
     uygulamada metin olarak görünür. Diğer seçenekler docs\UYGULAMA.md'de.
"@
    $device = @"
CİHAZLA DENEMEK
  Wi-Fi / LAN : Cihazın IP adresi (servis menüsünde "IP adresi"), port 9000. Cihazda ASK yerel ağa açık
                olmalı: TSM'de SocketLanEnabled (ASK 1.0.4 ve üstü).
  USB kablo   : Listeden cihazı seçin. adb uygulamanın yanındaki platform-tools klasöründedir; ayrıca kurmayın.
                Payera Launcher'lı cihazda USB hata ayıklama yetkili servis menüsünden açılır ve servis modundan
                sonra da açık kalır. Bilgisayarı ilk kez bağlarken cihaz servis modunda olmalı: ekrandaki
                "Bu bilgisayara her zaman izin ver" onayı yalnızca servis modunda çıkar.
  Bluetooth ve REST (HTTP) bu sürümde şimdilik kapalıdır.
  Lisans      : Payera'nın (TSM'de) size tanımladığı istemci kodu ve lisans anahtarı.
"@
    $windows = @"
WINDOWS UYARISI
  İlk açılışta "Windows kişisel bilgisayarınızı korudu" uyarısı çıkarsa:
  "Ek bilgi" > "Yine de çalıştır".
"@
    $update = @"
GÜNCELLEME
  Yeni sürümler ve sürüm notları: $repositoryUrl/releases
  Uygulama açılışta yeni sürüm var mı diye bakar; varsa değişiklikleri gösterip güncellemeyi sorar. Onaylarsanız
  yeni paket bu klasörün yanına, kendi klasörüne (AskSampleApp-<sürüm>-$rid) kurulur ve yeni sürüm açılır.
  Bu klasöre dokunulmaz; bağlantı ayarlarınız ve kayıtlı lisans anahtarınız yeni sürüme taşınır.
  İnternet yoksa denetim atlanır. GitHub'a yalnızca sürüm listesi sorulur; cihaz ya da lisans bilgisi gönderilmez.
"@
    $issues = @"
SORUN BİLDİRİRKEN
  Uygulamanın sürümünü ($version) ve Mesaj trafiği > Kaydet ile aldığınız dosyayı ekleyin
  (lisans anahtarı bu dosyada maskelidir).
"@
    Write-ReadMe (Join-Path $out 'BENIOKU.txt') @($heading, $contents, $simulator, $device, $windows, $update, $issues)

    $zip = Join-Path $root "dist/$name.zip"
    New-Zip $out $zip

    # Yalnızca uygulama: tam paketteki uygulama dosyasının aynısı; simülatör, kaynak kod ve entegrasyon dosyaları yok.
    $appName = "$name-uygulama"
    $appOut = Join-Path $root "dist/$appName"
    if (Test-Path $appOut) { Remove-Item $appOut -Recurse -Force }
    New-Item -ItemType Directory -Force $appOut | Out-Null
    Copy-Item (Join-Path $out "AskSampleApp$exe") $appOut
    $appContents = @('İÇİNDEKİLER', "  AskSampleApp$exe    Örnek uygulama. Çift tıklayarak açın; .NET kurulumu gerekmez.")
    if (Test-Path (Join-Path $out 'platform-tools')) {
        Copy-Item (Join-Path $out 'platform-tools') $appOut -Recurse
        $appContents += '  platform-tools\     USB kablo için adb. Uygulamanın yanında kalmalı; silmeyin, taşımayın.'
    }
    $appContents += '', '  Bu paket yalnızca uygulamadır. Simülatör, kaynak kod, entegrasyon kütüphanesi ve örnekler tam pakettedir:',
        "  $repositoryUrl/releases"
    Write-ReadMe (Join-Path $appOut 'BENIOKU.txt') @($heading, ($appContents -join "`n"), $device, $windows, $update, $issues)

    $appZip = Join-Path $root "dist/$appName.zip"
    New-Zip $appOut $appZip
    Remove-Item $appOut -Recurse -Force

    foreach ($file in $zip, $appZip) {
        Write-Host ("Hazır: dist/{0} ({1:N1} MB)" -f (Split-Path -Leaf $file), ((Get-Item $file).Length / 1MB))
    }
}
