# SentoBar for Windows

## Install and update

Download the x64 or ARM64 installer or portable ZIP. Starting with 2.0.0, the executable is `SentoBar.exe`. [SentoBar releases](https://github.com/MrBogomoll/SentoBar/releases) Install updates manually. Close the app through its tray menu before replacing a running portable copy.

## Use the panel

Hover for the mini panel and click to expand. With wheel navigation enabled, scroll to change panels and hold **Ctrl** while scrolling to move through a list. Drag the scrollbar to move through longer lists. Choose text, dots or icons in the panel navigation settings. Timer duration fields have their own wheel controls.

Music follows the selected Windows media session. For [Spotify favorites](spotify.md), connect your own Spotify application. For timed lyrics, the panel can use public sources or an imported LRC file.

Under **Settings → Music & sound**, try the three lyric styles in the live example. **Slide** moves the lines upward together. **Focus** centers the current line in larger type and dims its neighbors. **Karaoke** fills words or syllables in time with the song when the lyrics include that timing. With line timing alone, the color advances across the line. You can also turn on **Karaoke** from the **Lyrics** menu in the expanded Music panel.

## Translate text

Open **Translator** and choose **Google Translate** or **Yandex Translate**. The panel shows the website’s language controls, text field and translation in a compact view. You can type or paste text without an API key. Each service loads its web app and handles any consent or verification prompts. Set your preferred service under **Settings → Widgets → Translator**.

To use SentoBar’s own text fields with a cloud provider, open **Advanced** in the translator settings, save your personal API key and enable that provider’s API switch. API requests use your cloud account and may incur charges.

On Windows x64, choose **Offline**, select English → Russian or Russian → English and download the language package. The widget shows the download size for that direction and includes the shared engine in the first download. Once the package is installed, translation works without a connection.

## Sento

Open the assistant from the panel character. Set up a chat provider in Settings, or choose **Continue with ChatGPT** for plan-based text chat. Voice, local speech and Hermes have separate setup steps. [Assistant setup](assistant.md) · [Local voice](local-voice.md) · [Hermes](hermes.md).

## Local data

Preferences and saved content live in `%LOCALAPPDATA%\SentoBar`, including notes and tasks in `productivity.json`. On first migration from the Russian fork, the previous profile remains in `%LOCALAPPDATA%\NabyScape`. Quit SentoBar before copying its profile for backup. Provider credentials use Windows-protected storage.

The Windows uninstall dialog offers removal of SentoBar data and downloaded models. Clear the data-removal option to keep them. The previous fork’s backup profile is kept separately.

## Google Drive sync

Open **Settings → General → Sync with Google Drive**. On both PCs choose the same folder inside the mirrored Google Drive. Use the sync button for panel appearance and widgets, notes and tasks, or both in turn. SentoBar prepares revisions in that folder. [Google Drive for desktop](https://support.google.com/drive/answer/13401938) transfers them between the two PCs.

A first connection with different data or independent edits on both PCs asks which version to apply. Prior revisions remain under `SentoBar Sync`. Settings that depend on one PC, accounts, file paths, background images, clipboard history and Sento chat archives stay local. Shared folders expose synced notes and tasks to people who have access to that folder.

## Build from source

On Windows, install the .NET 10 SDK. In the repository root run `.\build.ps1 -OutputDirectory artifacts -Runtime win-x64`. The built program is `artifacts\SentoBar.exe`. [Release packaging](RELEASING.md) · [Русская инструкция](../README.md).

[Historical NabyScape guide](upstream-guide-archive.md).
