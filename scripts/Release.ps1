<#
.SYNOPSIS
    Sürümü GitHub'da yayımlar: paketi üretir, kodu yayın kimliğiyle gönderir ve sürüm notuyla birlikte sürümü (release) açar.

.DESCRIPTION
    Yazılım evleri paketi GitHub'daki sürüm sayfasından indirir; sahadaki örnek uygulamalar da yeni sürümü oradan
    öğrenir ve sürüm notunu güncelleme penceresinde gösterir. Bu yüzden yayımlanan not, CHANGELOG.md'deki o sürümün
    bölümünün aynısıdır: not tek yerde yazılır.

    GitHub deposu yayın içindir; geliştirme geçmişi origin'de (GitLab) kalır. GitHub'a her sürüm tek commit olarak
    gider ("Sürüm <sürüm>"; içeriği main'in o anki hali, öncülü bir önceki sürümün commit'i). O commit'in yazarı
    geliştiricinin kendi adresi değil, yayın kimliğidir (-PublisherName, -PublisherEmail). GitHub'da doğrudan
    değişiklik yapmayın: bir sonraki yayım onu ezer.

    Yayımı yayın hesabı yapar (-Account); gh'de oturumu açık olmalıdır. gh'deki etkin hesap değiştirilmez: yayın
    hesabı yalnızca bu betik çalışırken kullanılır, başka depolardaki çalışmanız kendi hesabınızla sürer.

    Sırayla:
      1. Denetler: çalışma kopyası temiz, dal main ve origin/main ile aynı; CHANGELOG.md'de "## <sürüm> — <tarih>"
         bölümü var ("yayımlanmadı" değil); sürüm GitHub'da yayımlanmamış; yayın hesabı depoya yazabiliyor.
      2. Testleri çalıştırır (dotnet test).
      3. Paketleri üretir (scripts/Publish.ps1): dist/AskSampleApp-<sürüm>-<platform>.zip (tam paket) ve
         dist/AskSampleApp-<sürüm>-<platform>-uygulama.zip (yalnızca uygulama).
      4. Özeti gösterir ve onay ister.
      5. v<sürüm> etiketini oluşturup origin'e gönderir; GitHub'a sürümün commit'ini ve aynı adlı etiketi gönderir.
         (İki etiket aynı içeriği gösterir: origin'deki geliştirme commit'ini, GitHub'daki yayın commit'ini.)
      6. GitHub'da sürümü açar: başlık "Sürüm <sürüm>", not CHANGELOG bölümü, ekler paketler.

    Sürüm numarası ve depo adresi Directory.Build.props'tan okunur (Version, RepositoryUrl). Yarıda kalırsa
    (ör. yükleme sırasında ağ koptu) yeniden çalıştırılabilir: gönderdiği commit'i ve etiketi tanır.

    -Update yayımlanmış sürümü günceller (belge düzeltmesi, sonradan eklenen paket): GitHub'daki main'i bu içeriğe
    getirir, sürümde olmayan paketleri ekler, sürüm notunu CHANGELOG'la eşitler. Yayımlanmış paketleri değiştirmez,
    etiketlere dokunmaz; uygulamanın kodu değiştiyse sürümü artırıp yeni sürüm yayımlayın.

    Gerekenler: git; GitHub CLI (gh) ve yayın hesabıyla bir kez "gh auth login" (ardından "gh auth switch" ile kendi
    hesabınıza dönün); .NET SDK; Windows paketi için Android SDK platform-tools (adb).

    Uygulama paketi adından tanır: AskSampleApp-<sürüm>-<platform>.zip. Sürüme elle dosya eklerken bu adı bozmayın.

.EXAMPLE
    pwsh scripts/Release.ps1                       # Windows x64 paketiyle yayımlar
    pwsh scripts/Release.ps1 win-x64, osx-arm64    # Windows + Apple Silicon Mac
    pwsh scripts/Release.ps1 -DryRun               # Denetler ve paketi üretir; GitHub'a hiçbir şey göndermez
    pwsh scripts/Release.ps1 -Update               # Yayımlanmış sürümü günceller: belgeler, eksik paket, sürüm notu
#>
param(
    [ValidateSet('win-x64', 'win-arm64', 'osx-arm64', 'osx-x64', 'linux-x64')]
    [string[]]$Runtimes = @('win-x64'),

    # GitHub'daki commit'lerin yazarı (yayın kimliği). Adres, yayın hesabının GitHub'daki adreslerinden biri olmalı ki
    # commit'ler o hesaba bağlansın.
    [string]$PublisherName = 'Payera',
    [string]$PublisherEmail = 'community@payera.com.tr',

    # Yayımı yapacak GitHub hesabı; gh'de oturumu açık olmalı. Boş verilirse (-Account '') oturumu açık hesaplardan
    # depoya yazabilen kullanılır.
    [string]$Account = 'payeradeveloper',

    # Yeni sürüm açmaz, yayımlanmış sürümü günceller: GitHub'daki main, eksik paketler ve sürüm notu.
    [switch]$Update,

    # Testleri atlar (önermeyiz; yalnızca az önce çalıştırdıysanız).
    [switch]$SkipTests,

    # Onay sormadan yayımlar.
    [switch]$Yes,

    # Denetler, testleri çalıştırır ve paketi üretir; etiket oluşturmaz, GitHub'a hiçbir şey göndermez.
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$root = Split-Path -Parent $PSScriptRoot
$utf8 = New-Object System.Text.UTF8Encoding($false)

# Yerel komutlar (git, gh, dotnet): Windows PowerShell 5.1 yerel komutun stderr çıktısını hata sayabildiği için
# sonuç çıkış kodundan okunur.
function Invoke-Tool {
    $ErrorActionPreference = 'Continue'
    $tool = $args[0]
    $rest = @($args | Select-Object -Skip 1)
    & $tool @rest
    if ($LASTEXITCODE -ne 0) { throw "$tool $($rest -join ' ') başarısız oldu (çıkış kodu $LASTEXITCODE)." }
}
function Test-Tool {
    $ErrorActionPreference = 'Continue'
    $tool = $args[0]
    $rest = @($args | Select-Object -Skip 1)
    & $tool @rest 2>&1 | Out-Null
    return ($LASTEXITCODE -eq 0)
}
function Get-ToolText {
    $ErrorActionPreference = 'Continue'
    $tool = $args[0]
    $rest = @($args | Select-Object -Skip 1)
    $output = & $tool @rest 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return (($output | Out-String).Trim())
}

# --- Sürüm ve depo: Directory.Build.props ---
$props = [System.IO.File]::ReadAllText((Join-Path $root 'Directory.Build.props'))
function Get-Prop($name) { ([regex]::Match($props, "<$name>([^<]*)</$name>")).Groups[1].Value }
$version = Get-Prop 'Version'
$repositoryUrl = (Get-Prop 'RepositoryUrl').TrimEnd('/')
if ($repositoryUrl -notmatch '^https://github\.com/([^/]+)/([^/]+)$') {
    throw "Directory.Build.props'taki RepositoryUrl bir GitHub deposu değil: '$repositoryUrl'"
}
$repository = "$($Matches[1])/$($Matches[2])"
$gitHubUrl = "$repositoryUrl.git"
$tag = "v$version"

# --- Sürüm notu: CHANGELOG.md'deki bölüm ---
$changelog = [System.IO.File]::ReadAllText((Join-Path $root 'CHANGELOG.md'))
$pattern = "(?ms)^## $([regex]::Escape($version))[ \t]*[—-][ \t]*(?<date>[^\r\n]*)\r?\n(?<notes>.*?)(?=^## |\z)"
$section = [regex]::Match($changelog, $pattern)
if (-not $section.Success) { throw "CHANGELOG.md'de '## $version — <tarih>' bölümü yok. Önce sürüm notunu yazın." }
$date = $section.Groups['date'].Value.Trim()
if ($date -notmatch '^\d{4}-\d{2}-\d{2}$') {
    throw "CHANGELOG.md'de $version bölümünün başlığı '## $version — $date'. Yayımlanacak sürümün başlığına tarih yazın: '## $version — $(Get-Date -Format 'yyyy-MM-dd')'."
}
$notes = $section.Groups['notes'].Value.Trim().Replace("`r`n", "`n")
if (-not $notes) { throw "CHANGELOG.md'de $version bölümü boş." }

foreach ($tool in 'git', 'gh', 'dotnet') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) { throw "$tool bulunamadı. Kurup yeniden deneyin." }
}

# GitHub'a giden git komutları kimliği gh'den, yayın hesabının belirteciyle (GH_TOKEN) alır; makinedeki öteki kimlik
# yardımcıları (gh'deki etkin hesap, Git Credential Manager) devreye girmez.
$gitHub = @('-C', $root, '-c', 'credential.helper=', '-c', 'credential.helper=!gh auth git-credential')

# Yayın hesabının belirteci yalnızca betik çalışırken GH_TOKEN'da durur; çıkışta eski değer geri konur.
$environmentToken = $env:GH_TOKEN
try {
    # --- Denetimler ---
    $problems = @()

    if (Get-ToolText git -C $root status --porcelain) { $problems += 'Çalışma kopyasında kaydedilmemiş değişiklik var; önce commit edin.' }
    $branch = Get-ToolText git -C $root rev-parse --abbrev-ref HEAD
    if ($branch -ne 'main') { $problems += "Dal main değil ($branch). Sürüm main dalından yayımlanır." }
    $commit = Get-ToolText git -C $root rev-parse HEAD
    $tree = Get-ToolText git -C $root rev-parse 'HEAD^{tree}'

    # Yayımlanan kod origin'deki (GitLab) main ile aynı olmalı: iki depoda farklı sürüm kalmasın.
    if (Test-Tool git -C $root fetch origin main --quiet) {
        if ((Get-ToolText git -C $root rev-parse origin/main) -ne $commit) {
            $problems += 'Bu kopya origin/main ile aynı değil; önce birleştirip gönderin (ya da çekin).'
        }
    } else {
        $problems += 'origin/main alınamadı (ağ ya da yetki); yayımlanan kodun origin ile aynı olduğu doğrulanamadı.'
    }

    # origin'deki etiket: yoksa oluşturulacak; varsa bu commit'i göstermeli (yarıda kalan yayımın devamı).
    # Güncellemede etiket yayımlandığı commit'te kalır.
    $tagCommit = Get-ToolText git -C $root rev-parse --verify --quiet "refs/tags/$tag^{commit}"
    if (-not $Update -and $tagCommit -and $tagCommit -ne $commit) {
        $problems += "$tag etiketi başka bir commit'i gösteriyor ($($tagCommit.Substring(0, 7))). Yeni sürüm için sürüm numarasını artırın (scripts/Set-Version.ps1)."
    }

    # Yayın hesabı: gh'de oturumu açık hesaplardan bu depoya yazabilen.
    $logins = @((Get-ToolText gh auth status --hostname github.com --json hosts --jq '.hosts[][].login') -split '\s+' | Where-Object { $_ })
    $tokens = [ordered]@{}
    foreach ($login in $logins) {
        if ($Account -and $login -ne $Account) { continue }
        $tokens[$login] = Get-ToolText gh auth token --hostname github.com --user $login
    }
    $writers = @()
    foreach ($login in @($tokens.Keys)) {
        if (-not $tokens[$login]) { continue }
        $env:GH_TOKEN = $tokens[$login]
        if ((Get-ToolText gh api "repos/$repository" --jq .permissions.push) -eq 'true') { $writers += $login }
    }
    $publisher = $null
    if ($writers.Count -eq 1) {
        $publisher = $writers[0]
        $env:GH_TOKEN = $tokens[$publisher]
    } else {
        $env:GH_TOKEN = $environmentToken
        $signIn = 'gh auth login --hostname github.com --git-protocol https --web'
        if (-not $logins) {
            $problems += "GitHub CLI oturumu yok. Yayın hesabıyla giriş yapın: $signIn"
        } elseif ($Account -and $tokens.Count -eq 0) {
            $problems += "gh'de '$Account' hesabının oturumu yok (oturumu açık: $($logins -join ', ')). Giriş yapın: $signIn"
        } elseif ($writers.Count -eq 0) {
            $problems += "gh'de oturumu açık hesap ($(@($tokens.Keys) -join ', ')) $repository deposuna yazamıyor. Yayın hesabıyla giriş yapın: $signIn  (ardından kendi hesabınıza dönmek için: gh auth switch)"
        } else {
            $problems += "Birden çok hesap $repository deposuna yazabiliyor ($($writers -join ', ')). Yayın hesabını -Account ile seçin."
        }
    }

    # Paketler: her platform için tam paket ve yalnızca uygulama. Güncellemede yalnızca sürümde olmayanlar yüklenir.
    $packages = @($Runtimes | ForEach-Object { "AskSampleApp-$version-$_.zip", "AskSampleApp-$version-$_-uygulama.zip" } |
        ForEach-Object { Join-Path $root "dist/$_" })
    $upload = $packages
    $released = Test-Tool gh release view $tag --repo $repository
    if ($Update) {
        if (-not $released) {
            $problems += "$tag GitHub'da yayımlanmamış; -Update yalnızca yayımlanmış sürümü günceller."
        } else {
            $published = Get-ToolText gh release view $tag --repo $repository --json assets --jq '.assets[].name'
            if ($null -eq $published) {
                $problems += "$tag sürümünün paket listesi okunamadı."
            } else {
                $published = @($published -split '\s+' | Where-Object { $_ })
                $upload = @($packages | Where-Object { $published -notcontains (Split-Path -Leaf $_) })
            }
        }
    } elseif ($released) {
        $problems += "$tag GitHub'da zaten yayımlanmış: $repositoryUrl/releases/tag/$tag  (belge düzeltmesi ya da eksik paket için: -Update)"
    }

    # GitHub'daki durum. $snapshot bu sürümün oradaki commit'idir: main bu içerikteyse odur (yarıda kalan yayımın
    # devamı), değilse yayım sırasında oluşturulur.
    $snapshot = $null
    $publishedMain = $null
    $publishedTag = $null
    $refs = Get-ToolText git @gitHub ls-remote $gitHubUrl refs/heads/main "refs/tags/$tag"
    if ($null -eq $refs) {
        $problems += "GitHub deposu okunamadı ($gitHubUrl): ağ ya da yetki."
    } else {
        foreach ($line in ($refs -split "`n")) {
            $sha, $ref = $line.Trim() -split '\s+', 2
            if ($ref -eq 'refs/heads/main') { $publishedMain = $sha }
            if ($ref -eq "refs/tags/$tag") { $publishedTag = $sha }
        }
        if ($publishedMain) {
            if (Test-Tool git @gitHub fetch --no-tags --quiet $gitHubUrl refs/heads/main) {
                if ((Get-ToolText git -C $root rev-parse "$publishedMain^{tree}") -eq $tree) { $snapshot = $publishedMain }
            } else {
                $problems += "GitHub'daki main alınamadı (ağ ya da yetki)."
            }
        }
        if (-not $Update -and $publishedTag -and $publishedTag -ne $snapshot) {
            $problems += "$tag etiketi GitHub'da başka bir içeriği gösteriyor. Yeni sürüm için sürüm numarasını artırın (scripts/Set-Version.ps1)."
        }
    }

    if ($problems) {
        $problems | ForEach-Object { Write-Host "  ! $_" -ForegroundColor Yellow }
        if (-not $DryRun) { throw 'Yayımlanamaz: yukarıdaki sorunları giderin. (Yalnızca denemek için: -DryRun)' }
        Write-Host 'DryRun: sorunlara rağmen sürdürülüyor.' -ForegroundColor Yellow
    }

    # --- Testler ---
    if (-not $SkipTests) {
        Write-Host 'Testler çalışıyor'
        Push-Location $root
        try { Invoke-Tool dotnet test } finally { Pop-Location }
    }

    # --- Paketler ---
    # Güncellemede eklenecek paket yoksa (yalnızca belge ya da sürüm notu değiştiyse) paket üretilmez.
    if ($upload) {
        & (Join-Path $PSScriptRoot 'Publish.ps1') -Runtimes $Runtimes
        foreach ($package in $upload) {
            if (-not (Test-Path $package)) { throw "Paket üretilmedi: $package" }
        }
    }

    $notesFile = Join-Path ([System.IO.Path]::GetTempPath()) "AskSampleApp-$version-notlar.md"
    [System.IO.File]::WriteAllText($notesFile, $notes + "`n", $utf8)

    # --- Özet ve onay ---
    $publisherText = if ($publisher) { $publisher } else { '(yok)' }
    $message = if ($Update) { "Sürüm $version (güncelleme)" } else { "Sürüm $version" }
    $commitText = if ($snapshot) {
        'değişmez (main zaten bu içerikte)'
    } else {
        "`"$message`", yazar $PublisherName <$PublisherEmail> (geliştirme geçmişi gönderilmez)"
    }
    Write-Host ''
    if ($Update) {
        Write-Host "Güncellenen sürüm  : $version  ($tag yayımlandığı yerde kalır; içerik commit $($commit.Substring(0, 7)))"
    } else {
        Write-Host "Yayımlanacak sürüm : $version  ($tag, commit $($commit.Substring(0, 7)))"
    }
    Write-Host "GitHub deposu      : $repositoryUrl"
    Write-Host "GitHub hesabı      : $publisherText"
    Write-Host "GitHub'daki commit : $commitText"
    if ($Update) { Write-Host 'Eklenecek paketler :' } else { Write-Host 'Paketler           :' }
    $upload | ForEach-Object { Write-Host ("  {0}  ({1:N1} MB)" -f (Split-Path -Leaf $_), ((Get-Item $_).Length / 1MB)) }
    if (-not $upload) { Write-Host '  (yok; yayımlanmış paketler olduğu gibi kalır)' }
    Write-Host "Sürüm notu (CHANGELOG.md, $date):"
    $notes.Split("`n") | ForEach-Object { Write-Host "  $_" }
    Write-Host ''

    if ($DryRun) {
        Write-Host "DryRun: etiket oluşturulmadı, GitHub'a hiçbir şey gönderilmedi. Not dosyası: $notesFile"
        return
    }
    if (-not $Yes) {
        $question = if ($Update) {
            "Yayımlanmış $tag sürümü herkese açık olarak güncellenecek. Güncellemek için 'evet' yazın"
        } else {
            "Bu sürüm herkese açık yayımlanacak ve sahadaki uygulamalar güncelleme soracak. Yayımlamak için 'evet' yazın"
        }
        $answer = Read-Host $question
        if ($answer -ne 'evet') { Write-Host 'Vazgeçildi; hiçbir şey gönderilmedi.'; return }
    }

    # --- Yayım ---
    if (-not $Update -and -not $tagCommit) { Invoke-Tool git -C $root tag -a $tag -m "Surum $version" }

    # GitHub'a giden commit: içerik HEAD'in ağacı, öncül GitHub'daki main, yazar yayın kimliği. Yerel etiket ve
    # geliştirme commit'leri GitHub'a gönderilmez.
    if (-not $snapshot) {
        $parent = @()
        if ($publishedMain) { $parent = @('-p', $publishedMain) }
        $snapshot = Get-ToolText git -C $root -c "user.name=$PublisherName" -c "user.email=$PublisherEmail" commit-tree $tree @parent -m $message
        if (-not $snapshot) { throw "GitHub'a gidecek commit oluşturulamadı (git commit-tree)." }
    }
    if ($snapshot -ne $publishedMain) { Invoke-Tool git @gitHub push $gitHubUrl "${snapshot}:refs/heads/main" }

    if ($Update) {
        # Yayımlanmış paketler ve etiketler olduğu gibi kalır; yalnızca eksik paket eklenir, not eşitlenir.
        if ($upload) {
            $uploadArguments = @('release', 'upload', $tag) + $upload + @('--repo', $repository)
            Invoke-Tool gh @uploadArguments
        }
        Invoke-Tool gh release edit $tag --repo $repository --notes-file $notesFile
        Write-Host ''
        Write-Host "Güncellendi: $repositoryUrl/releases/tag/$tag"
        return
    }

    if (-not $publishedTag) { Invoke-Tool git @gitHub push $gitHubUrl "${snapshot}:refs/tags/$tag" }
    Invoke-Tool git -C $root push origin $tag

    $releaseArguments = @('release', 'create', $tag) + $packages +
        @('--repo', $repository, '--title', "Sürüm $version", '--notes-file', $notesFile, '--verify-tag')
    Invoke-Tool gh @releaseArguments

    Write-Host ''
    Write-Host "Yayımlandı: $repositoryUrl/releases/tag/$tag"
    Write-Host 'Sahadaki uygulamalar bir sonraki açılışta (ya da en geç 6 saat içinde) bu sürümü soracak.'
} finally {
    $env:GH_TOKEN = $environmentToken
}
