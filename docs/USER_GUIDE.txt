INSTANT MULTILINGUAL TRANSLATOR (IMT)
Screen translator: select part of the screen and the translation appears on
top of the original text. It reads Chinese (Simplified and Traditional),
Japanese, English and Spanish, and translates into more than 80 languages.


==============================================================================
WHAT YOU NEED
==============================================================================
- Windows 10 or 11, 64-bit.
- Internet: the translation is done by Groq, a cloud AI service.
- Your own Groq API key. It is free (see step 3).
- Nothing else: .NET is already included in this package.


==============================================================================
SETUP (about 5 minutes)
==============================================================================
1. UNZIP the whole .zip into a permanent folder, for example:
       Documents\Instant Multilingual Translator
   Do not run the app from inside the .zip without extracting it: it will
   not work.

2. OPEN "IMT.exe".
   The first time, Windows may show "Windows protected your PC" because the
   app is not digitally signed. Click "More info" and then "Run anyway".

3. GET YOUR GROQ KEY (free):
   a) Go to https://console.groq.com and create an account (with Google,
      GitHub or email). If Groq rejects the sign-up, try a Gmail address and
      turn off any VPN.
   b) Open https://console.groq.com/keys and click "Create API Key". Give it
      any name.
   c) Copy the key (it starts with "gsk_"). Keep it somewhere safe: Groq
      shows it only once.

4. PASTE THE KEY INTO THE APP:
   In the app's panel, "Groq (AI)" tab, paste the key into "API key" and
   click "Save". The top of the panel should say "● Active".
   You only do this once: the key is stored encrypted in your Windows user.
   The field stays empty on purpose, so the key is never shown. Do not share
   the key: anyone who has it can use up your translation limit.

5. (Optional) START WITH WINDOWS:
   In the panel, "General" tab, check "Start with Windows" and click
   "Save". The app then starts quietly in the system tray every time you
   sign in. If you move the app's folder later, check it again.

6. (Optional) CREATE A SHORTCUT:
   Right-click IMT.exe > "Show more options" > "Send to" >
   "Desktop (create shortcut)".


==============================================================================
HOW TO USE IT
==============================================================================
- Press Win+Shift+Q (Windows key + Shift + Q).
- The screen darkens: drag a rectangle over the text you want to translate.
- In 1 or 2 seconds the translation appears on top of the text. On the
  toolbar:
      ✨ Detected language ▾    change it if it was detected wrong
      Target language ▾         language to translate into (has a search box)
      Show original             switches between the original and the translation
      Copy                      copies the translation
      ✕, Esc or click outside   closes the translation
- The app lives in the system tray: the blue "文" icon next to the clock (if
  you do not see it, it is inside the "^" arrow). Right-click the icon to
  open the panel, translate or exit.
- When you open IMT.exe, the app starts in the tray and shows a short
  notification; the panel opens by itself only while the Groq key is
  missing. To open the panel: right-click the "文" icon > "Open panel", or
  open IMT.exe again.
- Closing the panel window does not stop the app. To turn it off completely:
  panel > "Close the app". To open it again: IMT.exe or its shortcut.


==============================================================================
THE PANEL
==============================================================================
- General: target language, keyboard shortcut (if Win+Shift+Q does not
  work for you, change it here) and "Start with Windows".
- Appearance: toolbar theme, frame color, font and size of the translated
  text, and how much the screen darkens while snipping.
- Groq (AI): your key and the model. The recommended one is
  qwen/qwen3.8-27b; if Groq ever retires it, type the name of another model
  here.
- Pause: turns the shortcut off and frees memory until you click "Resume".


==============================================================================
LIMITS AND COMMON PROBLEMS
==============================================================================
- Groq's free plan allows about 1,000 translations a day and has a
  per-minute limit (this may change). If you go over it, the app tells you:
  wait a moment and try again.
- "Your Groq key is missing": paste your key in the panel (step 4).
- "Windows couldn't unlock your saved Groq key": wait a moment and try
  again. If it keeps happening, paste the key again (step 4).
- "Your Groq key is not valid": check that you copied all of it, or create a
  new one.
- "No connection to Groq": check your internet.
- "Shortcut in use": another app uses Win+Shift+Q. Choose another one in the
  panel (General).
- "No text found in the snip": make the snip bigger or pick sharper text.
- Full-screen games: if the translation does not appear over the game,
  switch the game to "borderless window" mode.
- Protected videos (Netflix and similar) are captured as black: they cannot
  be translated.
- If something fails, the app shows a notification: click it to see the
  details. They are also saved in %AppData%\IMT\errors.log.


==============================================================================
PRIVACY
==============================================================================
- The snip image never leaves your PC: the text is read on your PC.
- Only the text that was read is sent to Groq to translate it. According to
  its terms, Groq does not use it to train models. If your account allows
  it, you can turn on "Zero Data Retention" at console.groq.com (Data
  Controls section) so it is not stored either.


==============================================================================
UNINSTALL
==============================================================================
1. Panel > "General": uncheck "Start with Windows" and click "Save". Then
   click "Close the app".
2. Delete the folder where you unzipped the app, and its shortcut.
3. To also delete your settings and your key, delete the folder
   %AppData%\IMT (paste that path into the File Explorer address bar).
