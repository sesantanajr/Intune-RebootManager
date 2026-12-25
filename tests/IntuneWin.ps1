# Opens a .intunewin file: a ZIP file with an encrypted ZIP file and, in Detection.xml, the key for it. Dot-sourced by the tests.
function Expand-IntuneWin([string]$Path, [string]$Destination) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $work = Join-Path ([IO.Path]::GetTempPath()) ('rm-' + [guid]::NewGuid().ToString('N'))
    [IO.Compression.ZipFile]::ExtractToDirectory($Path, $work)
    $info = ([xml][IO.File]::ReadAllText("$work\IntuneWinPackage\Metadata\Detection.xml")).ApplicationInfo
    $aes = New-Object Security.Cryptography.AesCryptoServiceProvider
    $aes.Key = [Convert]::FromBase64String($info.EncryptionInfo.EncryptionKey)
    $aes.IV = [Convert]::FromBase64String($info.EncryptionInfo.InitializationVector)
    $source = [IO.File]::OpenRead((Get-ChildItem "$work\IntuneWinPackage\Contents" -File)[0].FullName)
    [void]$source.Seek(48, 'Begin') # after the checksum (32 bytes) and the initialization vector (16 bytes)
    $target = [IO.File]::Create("$work\content.zip")
    $decrypt = New-Object Security.Cryptography.CryptoStream($source, $aes.CreateDecryptor(), 'Read')
    $decrypt.CopyTo($target)
    $decrypt.Dispose(); $target.Dispose()
    [IO.Compression.ZipFile]::ExtractToDirectory("$work\content.zip", $Destination)
    Remove-Item $work -Recurse -Force
    return $info
}
