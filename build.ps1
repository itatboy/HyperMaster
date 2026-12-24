$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'publish'

Push-Location $root
try {
    # 框架依赖单文件：exe 约几百 KB，不内嵌 .NET；运行需目标机已安装 .NET 10 Desktop Runtime
    & dotnet publish HyperMaster.csproj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -o $out
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败，退出码 $LASTEXITCODE" }
    Get-ChildItem $out -File | Select-Object Name, @{N='KB';E={[math]::Round($_.Length/1KB,1)}} | Format-Table -AutoSize
} finally {
    Pop-Location
}
