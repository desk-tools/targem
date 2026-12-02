# Builds a ZIP that can be sent to someone else: self-contained single-file Targem.exe
# (no .NET install needed) + Install.cmd / Uninstall.cmd + a Hebrew readme.
# Output: dist\Targem-<version>.zip
# -Small: framework-dependent build (ZIP of a few hundred KB). Install.cmd installs the
#         .NET 10 Desktop Runtime through winget when it is missing.
#         Output: dist\Targem-<version>-small.zip
param([switch]$Small)
$ErrorActionPreference = 'Stop'
$root    = Split-Path -Parent $PSScriptRoot
$proj    = Join-Path $root 'src\Targem\Targem.csproj'
$stage   = Join-Path $root 'dist\package'
$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$suffix  = if ($Small) { '-small' } else { '' }
$zip     = Join-Path $root "dist\Targem-$version$suffix.zip"

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetPath = if ($dotnet) { $dotnet.Source } else { 'C:\Program Files\dotnet\dotnet.exe' }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

if ($Small) {
    Write-Output "Publishing framework-dependent build $version..."
    & $dotnetPath publish $proj -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=none `
        -o (Join-Path $stage 'bin') -nologo -v q
} else {
    Write-Output "Publishing self-contained build $version..."
    & $dotnetPath publish $proj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
        -o (Join-Path $stage 'bin') -nologo -v q
}
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }
Move-Item (Join-Path $stage 'bin\Targem.exe') (Join-Path $stage 'Targem.exe')
Remove-Item (Join-Path $stage 'bin') -Recurse -Force

# cmd files stay ASCII so they run correctly under any console code page. Hebrew messages
# are shown as RTL message boxes: the PowerShell script is passed as -EncodedCommand
# (base64 UTF-16), so the .cmd itself contains only ASCII.
function New-HebrewDialog([string]$text, [switch]$YesNo, [switch]$Warning) {
    $buttons = if ($YesNo) { 'YesNo' } else { 'OK' }
    $icon = if ($Warning) { 'Warning' } elseif ($YesNo) { 'Question' } else { 'Information' }
    $script = "Add-Type -AssemblyName System.Windows.Forms; " +
        "`$r = [System.Windows.Forms.MessageBox]::Show('" + $text.Replace("'", "''") + "', 'תרגם (Targem)', " +
        "'$buttons', '$icon', 'Button1', 'RtlReading, RightAlign'); if (`$r -eq 'No') { exit 1 } else { exit 0 }"
    $b64 = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($script))
    "powershell -NoProfile -ExecutionPolicy Bypass -EncodedCommand $b64"
}

$msgNoExe = New-HebrewDialog -Warning @'
הקובץ Targem.exe לא נמצא ליד קובץ ההתקנה.

כנראה ההתקנה הופעלה מתוך ה-ZIP עצמו.
יש לחלץ קודם את כל ה-ZIP לתיקייה (קליק ימני > "חלץ הכל"),
ואז להפעיל את Install.cmd מתוך התיקייה שחולצה.
'@

$msgRuntimeAsk = New-HebrewDialog -YesNo @'
כדי לפעול, תרגם צריך רכיב חינמי של Microsoft בשם:
.NET 10 Desktop Runtime

הרכיב הזה לא מותקן כרגע במחשב.

אם תלחץ "כן":
• הרכיב יורד ויותקן מהמקור הרשמי של Microsoft (כ-60MB, פעם אחת בלבד).
• Windows עשוי לבקש אישור להתקנה. יש לאשר.
• אחר כך תרגם יותקן ויופעל אוטומטית.

זה רכיב רשמי של Microsoft, ותוכנות רבות אחרות משתמשות בו.

להמשיך בהתקנה?
'@

$msgRuntimeFail = New-HebrewDialog -Warning @'
ההתקנה האוטומטית של הרכיב לא הצליחה.

עכשיו ייפתח דף ההורדה של Microsoft. שם:
1. תחת ".NET Desktop Runtime" בוחרים Windows x64 ומורידים.
2. מתקינים את הקובץ שירד.
3. מפעילים שוב את Install.cmd.
'@

$msgCopyFail = New-HebrewDialog -Warning @'
ההעתקה של התוכנה נכשלה, כנראה כי תרגם עדיין פועל.

סגור את תרגם: קליק ימני על האייקון ליד השעון > יציאה.
אחר כך הפעל שוב את Install.cmd.
'@

$msgDone = New-HebrewDialog @'
תרגם הותקן ופועל.

האייקון שלו (ת כחולה) נמצא ליד השעון. אם הוא לא מופיע, לחץ על החץ ^ ליד השעון.

איך משתמשים:
מסמנים טקסט בכל תוכנה ולוחצים Ctrl+Alt+T.
חלונית עם התרגום לעברית תופיע ליד העכבר.

התוכנה תעלה אוטומטית בכל הפעלה של Windows.
'@

$msgRemoved = New-HebrewDialog @'
תרגם הוסר מהמחשב.

ההגדרות נשארו בתיקייה AppData\Roaming\Targem שבתיקיית המשתמש.
כדי למחוק גם אותן, אפשר למחוק את התיקייה הזו.
'@

$install = @'
@echo off
setlocal
set "SRC=%~dp0Targem.exe"
set "DEST=%LOCALAPPDATA%\Programs\Targem"
if not exist "%SRC%" (
  @@MSG_NOEXE@@
  exit /b 1
)
@@RUNTIME@@
taskkill /im Targem.exe /f >nul 2>&1
if not exist "%DEST%" mkdir "%DEST%"
rem The old process may need a moment to release the file: retry (ping = portable 1s delay).
set /a TRIES=0
:copy
copy /y "%SRC%" "%DEST%\Targem.exe" >nul 2>&1
if not errorlevel 1 goto copied
set /a TRIES+=1
if %TRIES% geq 10 (
  @@MSG_COPYFAIL@@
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
@@MSG_DONE@@
'@

$runtimeCheck = @'
dir /b /ad "%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\10.*" >nul 2>&1
if not errorlevel 1 goto runtime_ok
@@MSG_RUNTIMEASK@@
if errorlevel 1 exit /b 1
echo Installing Microsoft .NET 10 Desktop Runtime...
winget install -e --id Microsoft.DotNet.DesktopRuntime.10 --silent --accept-package-agreements --accept-source-agreements
dir /b /ad "%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\10.*" >nul 2>&1
if not errorlevel 1 goto runtime_ok
@@MSG_RUNTIMEFAIL@@
start "" "https://dotnet.microsoft.com/download/dotnet/10.0"
exit /b 1
:runtime_ok
'@
$install = $install.Replace('@@RUNTIME@@', $(if ($Small) { $runtimeCheck.TrimEnd() } else { 'rem self-contained build: no runtime needed' }))
$install = $install.Replace('@@MSG_NOEXE@@', $msgNoExe).Replace('@@MSG_COPYFAIL@@', $msgCopyFail).
    Replace('@@MSG_DONE@@', $msgDone).Replace('@@MSG_RUNTIMEASK@@', $msgRuntimeAsk).
    Replace('@@MSG_RUNTIMEFAIL@@', $msgRuntimeFail)

$uninstall = @'
@echo off
taskkill /im Targem.exe /f >nul 2>&1
ping -n 3 127.0.0.1 >nul
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v Targem /f >nul 2>&1
del "%APPDATA%\Microsoft\Windows\Start Menu\Programs\Targem.lnk" >nul 2>&1
rmdir /s /q "%LOCALAPPDATA%\Programs\Targem" >nul 2>&1
@@MSG_REMOVED@@
'@
$uninstall = $uninstall.Replace('@@MSG_REMOVED@@', $msgRemoved)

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

if ($Small) {
    $readme = $readme.Replace('לא צריך להתקין שום דבר נוסף. לא צריך הרשאות מנהל, לא צריך .NET, ולא צריך מנוי.',
        "התוכנה צריכה את Microsoft .NET 10 Desktop Runtime. אם הוא חסר, Install.cmd מתקין אותו`r`nאוטומטית (פעם אחת, כ-60MB). אם Windows מבקש אישור, מאשרים. לא צריך מנוי.")
}

# cmd needs CRLF line endings for labels and goto to work reliably.
Set-Content -Path (Join-Path $stage 'Install.cmd') -Value ($install -replace "`r?`n", "`r`n") -Encoding ASCII
Set-Content -Path (Join-Path $stage 'Uninstall.cmd') -Value ($uninstall -replace "`r?`n", "`r`n") -Encoding ASCII
[IO.File]::WriteAllText((Join-Path $stage 'README.txt'), $readme, (New-Object Text.UTF8Encoding $true))

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
$mb = [Math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Output "Package: $zip ($mb MB)"
