---
question: Windows says "Windows protected your PC" — is the installer safe?
order: 17
---

Windows SmartScreen shows that warning for any installer that isn't code-signed and hasn't been downloaded by many people. SkinAuto's installer is unsigned, so expect it. Click **More info → Run anyway** to install.

What you can check instead of a signature: every release is built by GitHub Actions from the public source code, so you can read exactly what went into it — or build it yourself.

Only download SkinAuto from the project's [GitHub Releases](https://github.com/skinauto-admin/skinauto/releases/latest). Updates after that come from the same place, from inside the app.
