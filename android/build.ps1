# Builds Topline.apk without Android Studio. Needs a JDK, Android build-tools and an Android platform, unpacked under one folder.
param([string]$Tools = "$env:USERPROFILE\AndroidTools", [string]$Project = $PSScriptRoot, [string]$Name = 'Topline')
$ErrorActionPreference = 'Stop'
function Find-Tool($name) { $f = Get-ChildItem $Tools -Filter $name -Recurse -File | Select-Object -First 1; if (-not $f) { throw "$name not found under $Tools" }; $f.FullName }
function Assert-Ok($what) { if ($LASTEXITCODE) { throw "$what failed" } }
$aapt = Find-Tool 'aapt2.exe'; $align = Find-Tool 'zipalign.exe'; $jar = Find-Tool 'android.jar'; $bin = Split-Path (Find-Tool 'javac.exe'); $lib = Join-Path (Split-Path $aapt) 'lib'
$out = "$Project\out"; if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }; New-Item -ItemType Directory "$out\gen", "$out\classes", "$out\dex" | Out-Null

& $aapt compile --dir "$Project\res" -o "$out\res.zip"; Assert-Ok 'resources'
& $aapt link -o "$out\base.apk" -I $jar --manifest "$Project\AndroidManifest.xml" --java "$out\gen" --min-sdk-version 26 --target-sdk-version 33 --version-code 3 --version-name 0.3 "$out\res.zip"; Assert-Ok 'linking'
$src = Get-ChildItem "$Project\src", "$out\gen" -Filter *.java -Recurse | ForEach-Object FullName
& "$bin\javac.exe" -encoding UTF-8 -source 11 -target 11 -nowarn -Xlint:-options -cp $jar -d "$out\classes" $src; Assert-Ok 'javac'
$classes = Get-ChildItem "$out\classes" -Filter *.class -Recurse | ForEach-Object FullName
& "$bin\java.exe" -cp "$lib\d8.jar" com.android.tools.r8.D8 --release --min-api 26 --lib $jar --output "$out\dex" $classes; Assert-Ok 'd8'
Copy-Item "$out\base.apk" "$out\full.apk"; & "$bin\jar.exe" uf "$out\full.apk" -C "$out\dex" classes.dex; Assert-Ok 'packing'
& $align -f 4 "$out\full.apk" "$out\aligned.apk"; Assert-Ok 'zipalign'

# The key stays on this computer, outside the project. The same key is needed for every update.
$key = "$Tools\topline.jks"; $word = "$Tools\topline.key.txt"
if (-not (Test-Path $key)) {
    $b = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [IO.File]::WriteAllText($word, ([Convert]::ToBase64String($b) -replace '[+/=]', 'x'))
    & "$bin\keytool.exe" -genkeypair -keystore $key -alias topline -keyalg RSA -keysize 3072 -validity 10000 -dname 'CN=Topline' -storepass:file $word; Assert-Ok 'key'
}
& "$bin\java.exe" -jar "$lib\apksigner.jar" sign --ks $key --ks-pass "file:$word" --out "$out\$Name.apk" "$out\aligned.apk"; Assert-Ok 'signing'
& "$bin\java.exe" -jar "$lib\apksigner.jar" verify "$out\$Name.apk"; Assert-Ok 'verifying'
"Built $out\$Name.apk, $([math]::Round((Get-Item "$out\$Name.apk").Length / 1KB)) KB"
