$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '..\Assets\Chrome'
function Read-LuxiText([string]$Name) {
    return [IO.File]::ReadAllText((Join-Path $root "accounts\$Name")).Replace("`r`n","`n")
}
$html = Read-LuxiText 'index.html'
$script = (Read-LuxiText 'config.js') + "`n" + (Read-LuxiText 'vault.js')
$css = Read-LuxiText 'vault.css'
foreach ($font in 'inter','jakarta','mono') {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $root "fonts\$font.woff2"))
    $css = $css.Replace("../fonts/$font.woff2",'data:font/woff2;base64,'+[Convert]::ToBase64String($bytes))
}
$sha = [Security.Cryptography.SHA256]::Create()
$hash = [Convert]::ToBase64String($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($script)))
$sha.Dispose()
$html = $html.Replace("script-src 'self'; style-src 'self'; font-src 'self'", "script-src 'sha256-$hash'; style-src 'unsafe-inline'; font-src data:")
$html = $html.Replace('<link rel="stylesheet" href="vault.css">',"<style>$css</style>")
$html = $html.Replace('<script defer src="config.js"></script>', '').Replace('<script defer src="vault.js"></script>', '')
$html = $html.Replace('</body>',"<script>$script</script></body>")
$dist = Join-Path $PSScriptRoot '..\dist'
[IO.Directory]::CreateDirectory($dist) | Out-Null
[IO.File]::WriteAllText((Join-Path $dist 'LuxiAccount.html'),$html,[Text.UTF8Encoding]::new($false))
