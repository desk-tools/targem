# Targem — מתרגם טקסט מסומן ל-Windows

כלי אישי (C# / WPF, ‏.NET 10). תיעוד למשתמש: `README.md`.

- build ובדיקות: `dotnet build Targem.slnx`, ‏`dotnet test Targem.slnx`.
  `TARGEM_LIVE=1` מפעיל קריאות רשת אמיתיות למנועים החינמיים.
- התקנה או עדכון אחרי שינוי: `scripts\install.ps1` (עוצר את התהליך הרץ, מפרסם EXE יחיד ומתקין
  ב-`%LOCALAPPDATA%\Programs\Targem`).
- הגדרות: `%APPDATA%\Targem\settings.json`. מפתחות API רק דרך `EngineConfig.ApiKey` (DPAPI). לא לכתוב מפתח גלוי.
- מנוע חדש: מחלקה שיורשת מ-`TranslationEngine` ונרשמת ב-`EngineRegistry`. הודעות שגיאה למשתמש
  זורקים כ-`EngineException` בעברית.
- `SelectionCapture`: מקשי המסכה (vkE8 ואחריו הקשה על LCtrl) חייבים להישלח לפני ה-await הראשון. בלעדיהם
  Alt שמשתחרר לבד מפעיל את תפריט האפליקציה ובולע את ה-Ctrl+C. ב-Notepad של Windows 11 רק Ctrl עוזר.
  vkE8, ‏F24 ו-Shift לא עוזרים שם (נבדק בניסוי).
- אחרי שינוי ממשק: לבדוק בעין, בהיר וכהה, ו-RTL.
