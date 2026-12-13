$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try
{
    $assets=@(
        '/resource:plates.py,plates.py'
        '/resource:Screen.ico,logo'
        '/resource:E:\elements\corner_style_assets\02_halftone_top_right.png,dots'
        '/resource:E:\elements\icon_assets\15_folder.png,folder'
        '/resource:E:\elements\icon_assets\16_gear.png,gear'
        '/resource:..\Tribbie\06_共视点\000.png,model'
    )
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /reference:System.Web.Extensions.dll /win32icon:Screen.ico @assets /out:..\EInkScreen.exe App.cs Display.cs
    if ($LASTEXITCODE -ne 0) {throw 'Compilation failed'}
}
finally
{
    Pop-Location
}
