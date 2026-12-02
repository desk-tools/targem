# Builds a ZIP that can be sent to someone else: self-contained single-file Targem.exe
# (no .NET install needed) + Install.cmd / Uninstall.cmd + a Hebrew readme.
# Output: dist\Targem-<version>.zip
$ErrorActionPreference = 'Stop'
$root    = Split-Path -Parent $PSScriptRoot
$proj    = Join-Path $root 'src\Targem\Targem.csproj'
$stage   = Join-Path $root 'dist\package'
$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$zip     = Join-Path $root "dist\Targem-$version.zip"

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetPath = if ($dotnet) { $dotnet.Source } else { 'C:\Program Files\dotnet\dotnet.exe' }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

Write-Output "Publishing self-contained build $version..."
& $dotnetPath publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o (Join-Path $stage 'bin') -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Move-Item (Join-Path $stage 'bin\Targem.exe') (Join-Path $stage 'Targem.exe')
Remove-Item (Join-Path $stage 'bin') -Recurse -Force

# cmd files stay ASCII so they run correctly under any console code page.
$install = @'
@echo off
setlocal
set "SRC=%~dp0Targem.exe"
set "DEST=%LOCALAPPDATA%\Programs\Targem"
if not exist "%SRC%" (
  echo Targem.exe was not found next to this file. Extract the whole ZIP to a folder first.
  pause
  exit /b 1
)
taskkill /im Targem.exe /f >nul 2>&1
if not exist "%DEST%" mkdir "%DEST%"
rem The old process may need a moment to release the file: retry (ping = portable 1s delay).
set /a TRIES=0
:copy
copy /y "%SRC%" "%DEST%\Targem.exe" >nul 2>&1
if not errorlevel 1 goto copied
set /a TRIES+=1
if %TRIES% geq 10 (
  echo Copy failed. Close Targem from the tray icon and run Install.cmd again.
  pause
  exit /b 1
)
ping -n 2 127.0.0.1 >nul
goto copy
:copied
powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "Unblock-File -LiteralPath $env:DEST\Targem.exe;" ^
  "$s = (New-Object -ComObject WScript.Shell).CreateShortcut([Environment]::GetFolderPath('Programs') + '\Targem.lnk');" ^
  "$s.TargetPath = \"$env:DEST\Targem.exe\"; $s.WorkingDirectory = $env:DEST; $s.Description = 'Targem'; $s.Save()"
start "" "%DEST%\Targem.exe"
echo.
echo Targem is installed and running (icon in the system tray).
echo Select text in any program and press Ctrl+Alt+T.
echo.
pause
'@

$uninstall = @'
@echo off
taskkill /im Targem.exe /f >nul 2>&1
ping -n 3 127.0.0.1 >nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Targem /f >nul 2>&1
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Targem.lnk" >nul 2>&1
rmdir /s /q "%LOCALAPPDATA%\Programs\Targem" >nul 2>&1
echo Targem was removed. Settings remain in %APPDATA%\Targem (delete that folder to remove them too).
pause
'@

$readme = @'
תרגם (Targem) - מתרגם טקסט מסומן ל-Windows
==========================================

מה זה עושה
-----------
מסמנים טקסט בכל תוכנה (דפדפן, Word, טרמינל, Claude Code ועוד)
ולוחצים Ctrl+Alt+T. חלונית קטנה ליד העכבר מציגה את התרגום לעברית.
טקסט בעברית מתורגם אוטומטית לאנגלית.

התקנה
-----
1. מחלצים את כל קובץ ה-ZIP לתיקייה: קליק ימני > "חלץ הכל".
   לא להריץ מתוך ה-ZIP עצמו.
2. לוחצים פעמיים על Install.cmd.
   - אם מופיעה אזהרה "Windows protected your PC": לוחצים "מידע נוסף" (More info),
     ואז "הפעל בכל זאת" (Run anyway). התוכנה לא חתומה דיגיטלית, ולכן Windows מזהיר.
3. זהו. אייקון כחול עם האות ת מופיע ליד השעון.
   התוכנה עולה אוטומטית עם Windows.

לא צריך להתקין שום דבר נוסף. לא צריך הרשאות מנהל, לא צריך .NET, ולא צריך מנוי.

שימוש
-----
- Ctrl+Alt+T: תרגום הטקסט המסומן.
- Esc, או לחיצה מחוץ לחלונית: סגירה.
- Ctrl+C בחלונית: העתקת כל התרגום.
- Ctrl+גלגלת העכבר: הגדלה או הקטנה של הגופן.
- הנעץ בחלונית: הצמדה, כך שהחלונית לא תיסגר.
- בתחתית החלונית: החלפת מנוע תרגום או שפת יעד.
- קליק על האייקון ליד השעון: הגדרות (קיצור מקלדת, שפות, מנועים, גודל החלונית).

מנועי תרגום
-----------
- Google Translate ו-MyMemory עובדים מיד, בלי הרשמה.
- Microsoft Azure, DeepL, Google Cloud ו-LibreTranslate דורשים מפתח API.
  יש להם מכסה חינמית. מזינים את המפתח בהגדרות > "מנועי תרגום".
  ליד כל מנוע יש קישור "איך משיגים מפתח" וכפתור "בדיקת חיבור".

הסרה
----
לוחצים פעמיים על Uninstall.cmd.

פרטיות
-------
הטקסט נשלח רק למנוע התרגום שנבחר. מפתחות API נשמרים מוצפנים במחשב.
התרגומים לא נשמרים בדיסק.
'@

Set-Content -Path (Join-Path $stage 'Install.cmd') -Value $install -Encoding ASCII
Set-Content -Path (Join-Path $stage 'Uninstall.cmd') -Value $uninstall -Encoding ASCII
[IO.File]::WriteAllText((Join-Path $stage 'README.txt'), $readme, (New-Object Text.UTF8Encoding $true))

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$mb = [Math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Output "Package: $zip ($mb MB)"
