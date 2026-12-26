<#
.SYNOPSIS
  Downloads the free (CC0) third-party art used by Rescue City into unity/RescueCity/Assets/ThirdParty/.

.DESCRIPTION
  Reproducible, login-free asset fetch. Every source and file is listed in the tables below.
  Downloads are cached in %LOCALAPPDATA%\RescueCity\asset-cache and copied/unzipped into
  Assets/ThirdParty/<Source>/<Pack>/. Checksums:
    - Poly Haven: MD5 from the Poly Haven API is verified.
    - Grab3D: byte size from each model's manifest.json is verified.
    - everything: SHA-256 is compared with tools/fetch-assets.lock.json (written with -UpdateLock).
  After fetching, open the Unity project and run "Rescue City/Art/Rebuild Art Library" (or
  RescueCity.Art.EditorTools.ArtLibraryBuilder.BuildAll) to (re)generate materials, prefabs and catalog entries.

.PARAMETER Only
  Restrict to sources: PolyHaven, Grab3D, Vuena, Quaternius.
.PARAMETER Force
  Re-download even if the cached file exists.
.PARAMETER UpdateLock
  Write the SHA-256 of every fetched file to tools/fetch-assets.lock.json.
.EXAMPLE
  powershell -File tools/fetch-assets.ps1
  powershell -File tools/fetch-assets.ps1 -Only Grab3D -UpdateLock
#>
param(
    [string]$Project = (Join-Path $PSScriptRoot '..\unity\RescueCity'),
    [string]$Cache = (Join-Path $env:LOCALAPPDATA 'RescueCity\asset-cache'),
    [string[]]$Only,
    [switch]$Force,
    [switch]$UpdateLock
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) RescueCityAssetFetch/1.0'
$ThirdParty = Join-Path (Resolve-Path $Project) 'Assets\ThirdParty'
$LockPath = Join-Path $PSScriptRoot 'fetch-assets.lock.json'
New-Item -ItemType Directory -Force $Cache, $ThirdParty | Out-Null

# ---------------------------------------------------------------------------------------------
# Asset list (keep in sync with unity/THIRD_PARTY.md and unity/ART_SHORTLIST.md)
# ---------------------------------------------------------------------------------------------

# Poly Haven (CC0) – https://polyhaven.com/license
$PolyHavenHdris = @(
    @{ id = 'kloofendal_48d_partly_cloudy_puresky'; res = '4k' }   # clear day (main sky)
    @{ id = 'qwantani_sunset_puresky'; res = '2k' }                # sunset
)
$PolyHavenTextures = @(
    @{ id = 'asphalt_02'; res = '2k' }          # roads
    @{ id = 'concrete_pavement'; res = '2k' }   # sidewalks
    @{ id = 'red_brick_03'; res = '1k' }        # brick walls
    @{ id = 'white_plaster_02'; res = '1k' }    # plaster walls
    @{ id = 'roof_tiles_14'; res = '1k' }       # roof tiles
    @{ id = 'leafy_grass'; res = '2k' }         # lawns / parks
    @{ id = 'coast_sand_01'; res = '1k' }       # beach sand
    @{ id = 'park_dirt'; res = '1k' }           # dirt / construction site
)
# arm = AO/Rough/Metal packed (glTF ORM layout); the Unity importer swizzles it into a URP mask map
$PolyHavenMaps = @('Diffuse', 'nor_gl', 'arm')

# Grab3D (CC0, no login) – https://grab3d.com/license/ ; slug -> kit folder
$Grab3D = [ordered]@{
    'CozyDowntownCityKit'          = @('office-tower', 'art-deco-skyscraper', 'high-rise-apartment', 'hotel', 'department-store', 'mixed-use-building', 'corner-shop', 'convenience-store', 'pharmacy')
    'CozyBuildingsKit'             = @('skyscraper', 'office-building', 'suburban-family-house', 'cottage-house', 'warehouse', 'factory', 'police-station', 'fire-station', 'hospital')
    'CozyHomesAroundTheWorldKit'   = @('modern-house', 'bungalow', 'colonial-house')
    'CozyCafeBakeryKit'            = @('cafe-building')
    'CozyPoliceEmergencyKit'       = @('police-station-building', 'fire-station-building', 'police-car-cozy', 'fire-truck-cozy', 'rescue-van-cozy')
    'CozyVehiclesKit'              = @('sedan', 'taxi', 'hatchback', 'delivery-van', 'pickup-truck', 'suv', 'city-bus', 'police-car', 'fire-truck', 'ambulance')
    'CozyCarsKit'                  = @('compact-car', 'minivan', 'electric-car')
    'CozyNatureKit'                = @('oak-tree', 'maple-tree', 'birch-tree', 'bush')
    'CozyPlantsKit'                = @('berry-bush')
    'UrbanStreetKit'               = @('street-light', 'fire-hydrant', 'park-bench', 'street-planter', 'traffic-light', 'bus-stop-shelter')
    'CozyGasStationRoadsideKit'    = @('roadside-trash-bin')
    'Misc'                         = @('trash-can', 'shipping-container-proz')
    'CozyHousesVillageKit'         = @('fountain')
    'CozyPlaygroundGymKit'         = @('play-tower', 'playground-slide', 'climbing-frame')
    'CozyToysKit'                  = @('swing-set')
    'CozyConstructionKit'          = @('construction-crane')
    'CozyVillagersKit'             = @('cozy-villager-police-officer', 'cozy-villager-firefighter', 'cozy-villager-doctor', 'cozy-villager-kid', 'cozy-villager-teen', 'cozy-villager-shopkeeper', 'cozy-villager-teacher', 'cozy-villager-gardener', 'cozy-villager-hiker', 'cozy-villager-grandma', 'cozy-villager-grandpa', 'cozy-villager-mail-carrier', 'cozy-villager-baker')
}

# Vuena free low-poly animals (CC0) – https://github.com/Vuena/free-low-poly-animals-cc0
$VuenaRepo = 'Vuena/free-low-poly-animals-cc0'
$VuenaFiles = @('FBX/animal_cat.fbx', 'FBX/animal_owl.fbx', 'Textures/animal_cat_albedo.png', 'Textures/animal_cat_orm.png',
                'Textures/animal_owl_albedo.png', 'Textures/animal_owl_orm.png', 'LICENSE.txt', 'README.md')

# Quaternius (CC0) single models mirrored on Poly Pizza (direct GLB, no login). Quaternius' own
# Google Drive links hit "quota exceeded" too often to be reproducible.
$PolyPizza = @(
    @{ pack = 'UltimateAnimatedAnimals'; file = 'ShibaInu.glb'; page = 'https://poly.pizza/m/y4wdQpg767'; url = 'https://static.poly.pizza/ba6d0ee3-bcc0-4ef0-9d3c-a3e245b41c77.glb' }
)
# Quaternius itch.io "Standard" (free, name-your-own-price, no login) – zip + which entries to keep
$QuaterniusItch = @(
    # humanoid animation clips (idle/walk/run/jump/wave...) retargeted onto the auto-rigged Grab3D villagers
    @{ pack = 'UniversalAnimationLibrary'; project = 'universal-animation-library'; upload = 'Universal Animation Library[Standard].zip'
       keep = @('Unity/UAL1_Standard.fbx', 'License.txt', 'README.txt') }
)

# ---------------------------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------------------------
$script:Lock = @{}
if (Test-Path $LockPath) { (Get-Content $LockPath -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $script:Lock[$_.Name] = $_.Value } }
$script:Fetched = New-Object System.Collections.Generic.List[string]

function Want([string]$source) { -not $Only -or ($Only -contains $source) }

function Get-Http([string]$url, [string]$outFile, [string]$cookieJar) {
    New-Item -ItemType Directory -Force (Split-Path $outFile) | Out-Null
    $tmp = "$outFile.part"
    $args = @('-sSfL', '--retry', '3', '-A', $UA, '-o', $tmp)
    if ($cookieJar) { $args += @('-c', $cookieJar, '-b', $cookieJar) }
    & curl.exe @args $url
    if ($LASTEXITCODE -ne 0) { Remove-Item $tmp -ErrorAction SilentlyContinue; throw "Download failed ($LASTEXITCODE): $url" }
    Move-Item $tmp $outFile -Force
}

function Get-Cached([string]$url, [string]$cacheRel, [string]$md5, [long]$bytes, [string]$cookieJar) {
    $file = Join-Path $Cache $cacheRel
    if ($Force -or -not (Test-Path $file)) {
        Write-Host "  GET $url"
        Get-Http $url $file $cookieJar
    }
    if ($md5) {
        $h = (Get-FileHash $file -Algorithm MD5).Hash
        if ($h -ne $md5.ToUpperInvariant()) { Remove-Item $file; throw "MD5 mismatch for $url ($h vs $md5)" }
    }
    if ($bytes -gt 0 -and (Get-Item $file).Length -ne $bytes) { Remove-Item $file; throw "Size mismatch for $url" }
    return $file
}

function Install-File([string]$src, [string]$destRel) {
    $dest = Join-Path $ThirdParty $destRel
    New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
    Copy-Item $src $dest -Force
    $key = $destRel.Replace('\', '/')
    $sha = (Get-FileHash $dest -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($script:Lock.ContainsKey($key) -and $script:Lock[$key] -ne $sha -and -not $UpdateLock) {
        Write-Warning "Upstream changed: $key (sha256 $sha, lock $($script:Lock[$key])). Re-run with -UpdateLock after checking it."
    }
    $script:Lock[$key] = $sha
    $script:Fetched.Add($key)
}

function Get-ItchUpload([string]$project, [string]$uploadName, [string]$outFile) {
    if (-not $Force -and (Test-Path $outFile)) { return }
    $jar = Join-Path $Cache 'itch.cookies'
    Remove-Item $jar -ErrorAction SilentlyContinue
    $base = "https://quaternius.itch.io/$project"
    $page = (& curl.exe -sSfL -A $UA -c $jar -b $jar $base) -join "`n"
    $csrf = [regex]::Match($page, 'name="csrf_token" value="([^"]+)"').Groups[1].Value
    # "No thanks, just take me to the downloads": free ($0 minimum) packs need no account.
    $dl = ((& curl.exe -sSfL -A $UA -c $jar -b $jar -X POST --data-urlencode "csrf_token=$csrf" "$base/download_url") -join '' | ConvertFrom-Json).url
    $dlPage = (& curl.exe -sSfL -A $UA -c $jar -b $jar $dl) -join "`n"
    $csrf = [regex]::Match($dlPage, 'name="csrf_token" value="([^"]+)"').Groups[1].Value
    $up = [regex]::Matches($dlPage, '(?s)data-upload_id="(\d+)".{0,800}?title="([^"]+)"') |
        ForEach-Object { @{ id = $_.Groups[1].Value; name = [System.Net.WebUtility]::HtmlDecode($_.Groups[2].Value) } } |
        Where-Object { $_.name -eq $uploadName } | Select-Object -First 1
    if (-not $up) { throw "itch.io upload '$uploadName' not found on $base" }
    $resp = (& curl.exe -sSfL -A $UA -c $jar -b $jar -H 'X-Requested-With: XMLHttpRequest' -e $dl -X POST `
        --data-urlencode "csrf_token=$csrf" "$base/file/$($up.id)?source=view_game&as_props=1&after_download_lightbox=true") -join ''
    $url = ($resp | ConvertFrom-Json).url
    if (-not $url) { throw "itch.io did not return a download URL for $uploadName" }
    Write-Host "  GET itch.io $project / $uploadName"
    Get-Http $url $outFile
}

# ---------------------------------------------------------------------------------------------
# Poly Haven
# ---------------------------------------------------------------------------------------------
if (Want 'PolyHaven') {
    Write-Host '== Poly Haven (CC0)'
    foreach ($h in $PolyHavenHdris) {
        $files = Invoke-RestMethod "https://api.polyhaven.com/files/$($h.id)" -UserAgent $UA
        $f = $files.hdri.($h.res).hdr
        $c = Get-Cached $f.url "polyhaven/hdri/$($h.id)_$($h.res).hdr" $f.md5 0
        Install-File $c "PolyHaven/HDRI/$($h.id)_$($h.res).hdr"
    }
    foreach ($t in $PolyHavenTextures) {
        $files = Invoke-RestMethod "https://api.polyhaven.com/files/$($t.id)" -UserAgent $UA
        foreach ($map in $PolyHavenMaps) {
            $node = $files.$map
            if (-not $node) { continue }
            $f = $node.($t.res).jpg
            if (-not $f) { $f = $node.($t.res).png }
            $name = Split-Path $f.url -Leaf
            $c = Get-Cached $f.url "polyhaven/tex/$name" $f.md5 0
            Install-File $c "PolyHaven/Textures/$($t.id)/$name"
        }
    }
}

# ---------------------------------------------------------------------------------------------
# Grab3D
# ---------------------------------------------------------------------------------------------
if (Want 'Grab3D') {
    Write-Host '== Grab3D (CC0)'
    $licenseDone = $false
    foreach ($kit in $Grab3D.Keys) {
        foreach ($slug in $Grab3D[$kit]) {
            $mfFile = Get-Cached "https://grab3d.com/dl/$slug/manifest.json" "grab3d/$slug/manifest.json" $null 0
            $mf = Get-Content $mfFile -Raw | ConvertFrom-Json
            if ($mf.extras.license -ne 'CC0-1.0') { throw "$slug is not CC0 ($($mf.extras.license))" }
            $glb = $mf.files.glb
            $c = Get-Cached "https://grab3d.com/dl/$slug/$($glb.name)" "grab3d/$slug/$($glb.name)" $null $glb.bytes
            Install-File $c "Grab3D/$kit/$($glb.name)"
            Install-File $mfFile "Grab3D/$kit/$slug.manifest.json"
            if (-not $licenseDone) {
                $lic = Get-Cached "https://grab3d.com/dl/$slug/LICENSE.txt" "grab3d/LICENSE.txt" $null 0
                Install-File $lic 'Grab3D/LICENSE.txt'
                $licenseDone = $true
            }
        }
    }
}

# ---------------------------------------------------------------------------------------------
# Vuena (GitHub)
# ---------------------------------------------------------------------------------------------
if (Want 'Vuena') {
    Write-Host '== Vuena free low-poly animals (CC0)'
    foreach ($f in $VuenaFiles) {
        $c = Get-Cached "https://raw.githubusercontent.com/$VuenaRepo/HEAD/$f" "vuena/$f" $null 0
        $leaf = Split-Path $f -Leaf
        Install-File $c "Vuena/LowPolyAnimals/$leaf"
    }
}

# ---------------------------------------------------------------------------------------------
# Quaternius
# ---------------------------------------------------------------------------------------------
if (Want 'Quaternius') {
    Write-Host '== Quaternius (CC0)'
    foreach ($q in $PolyPizza) {
        $c = Get-Cached $q.url "quaternius/$($q.pack)/$($q.file)" $null 0
        Install-File $c "Quaternius/$($q.pack)/$($q.file)"
    }
    foreach ($q in $QuaterniusItch) {
        $zip = Join-Path $Cache "quaternius/$($q.pack).zip"
        Get-ItchUpload $q.project $q.upload $zip
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $za = [IO.Compression.ZipFile]::OpenRead($zip)
        try {
            foreach ($k in $q.keep) {
                $e = $za.Entries | Where-Object { $_.FullName -like "*/$k" } | Select-Object -First 1
                if (-not $e) { throw "$($q.pack): $k not in zip" }
                $tmp = Join-Path $Cache "quaternius/$($q.pack)/$(Split-Path $k -Leaf)"
                New-Item -ItemType Directory -Force (Split-Path $tmp) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $tmp, $true)
                Install-File $tmp "Quaternius/$($q.pack)/$(Split-Path $k -Leaf)"
            }
        } finally { $za.Dispose() }
    }
}

if ($UpdateLock) {
    $ordered = [ordered]@{}
    foreach ($k in ($script:Lock.Keys | Sort-Object)) {
        if (Test-Path (Join-Path $ThirdParty $k)) { $ordered[$k] = $script:Lock[$k] }   # drop files no longer fetched
    }
    $ordered | ConvertTo-Json | Set-Content $LockPath -Encoding utf8
    Write-Host "Lock written: $LockPath"
}
Write-Host "Done: $($script:Fetched.Count) files in $ThirdParty"







