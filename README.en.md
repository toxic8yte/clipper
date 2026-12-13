# Clipper AI

An animated paperclip for Windows with local reactions, optional AI chat and offline Russian dictation.

LLM integration contributed by [DNAshx/clipper](https://github.com/DNAshx/clipper). Without a key, Clipper uses local Russian dialogue and app reactions. Right-click for wardrobe, tone and profile settings. Profiles control local timing. The selected tone also guides generated dialogue.

![Clipper](site/img/default.png)

Install from [GitHub Releases](https://github.com/toxic8yte/clipper/releases/latest). Choose either EXE or MSI for a per-user installation with offline Russian dictation. Both include .NET and add a Start menu shortcut. The unsigned installers ship with SHA-256 checksums. The portable ZIP is also available.

## Version 0.4.0

Clipper checks GitHub Releases for a stable update once a day, even without an AI key. Right-click **Обновления и журналы** or use the tray to check manually or disable **Проверять раз в сутки**. Your choice is saved in `%LOCALAPPDATA%\Clipper\updates.json`. Upgrade from 0.3.0 manually using the same installer type.

After you confirm, Clipper checks the download size and SHA-256 against GitHub release metadata. Installed copies back up the local dictionary to `%LOCALAPPDATA%\Clipper\Backups`, start the matching EXE or MSI and close. Portable copies open the folder containing the verified ZIP. Extract it into a new directory. You can verify build provenance separately with `gh attestation verify clipper-0.4.0-win-x64-setup.exe -R toxic8yte/clipper`.

Local diagnostics in `%LOCALAPPDATA%\Clipper\Logs` contain UTC timestamps and event codes only. Each of the three files is capped at 512 KiB. No messages, window titles, audio or credentials are recorded. The Vosk model is checked before use and repaired if damaged. Saving over an unreadable style file preserves a backup. When a provider is missing, choose a provider again and opt back into window sharing. Switching characters now clears the last captured title and preserves request cooldowns.

## Recovery and local reactions

Character changes validate artwork before saving. If a saved character is unavailable, Clipper tries an available character without overwriting the selection. If Windows cannot read the encrypted settings file, character changes from the menu are blocked. Explicitly saving from the settings dialog preserves the old bytes as a sibling `.bak` file.

Edit `Data/Reactions/ru.json` beside the executable and restart to customize the 48 local rule sets. Rules are processed in order. The first matching rule wins. Use process names without `.exe`, a probability between 0 and 1 and cooldowns in seconds. A missing or invalid catalog falls back to the embedded copy. Back up custom changes before upgrading.

## Features

- Twelve characters with layered animated eyes and cursor tracking.
- **Character personalities:** All characters have an independent, editable LLM personality prompt. Switching characters also switches prompts.
- **Three providers:** OpenAI (the models behind ChatGPT), Anthropic Claude, and Google Gemini, using their official APIs.
- **Bring your own API key:** separate credentials and model selections for each provider, saved with Windows DPAPI encryption for the current Windows user.
- **Model selection:** a compact, fast model selected by default for each provider, plus an editable model ID for other models available to your account.
- **Live model catalogs:** models load automatically when a key is entered or saved-key settings are opened. The original presets remain available when offline or if the catalog request fails. **Обновить модели** refreshes the list manually without changing your selected model.
- **Claude workspace support:** organization-wide keys automatically use the workspace when exactly one is available. An optional Workspace ID field supports accounts with multiple workspaces.
- **Generated dialogue:** greeting, left-click reaction, “Say something,” waking up, optional application-change reactions, and “What do I notice?” Without a configured provider, the local library remains available.
- **Left click:** the paperclip playfully acknowledges being touched and asks what you want. Click and drag still moves the character.
- **Editable prompts:** customize the character's personality and all six event prompts in the settings window.
- **Language selection:** Russian by default; English, Spanish, or a language you type yourself.
- **Optional context:** sharing the foreground application name and window title is off by default, as are automatic AI application reactions.
- **Responsive networking:** asynchronous requests, cancellation, a 25-second timeout, a short click cooldown, and longer background cooldowns.
- **English documentation and Windows CI:** build, offline checks, and a downloadable self-contained Windows x64 build artifact.

## Requirements

- Windows 10 or Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source.
- For AI dialogue only, an API key and API access/quota for at least one supported provider.
- Internet access for AI requests, update checks, downloading a missing or damaged voice model and the first dictation setup in the portable version.

The settings and context menus currently use Russian labels. The speech language is configurable independently.

## Build and run

```powershell
git clone https://github.com/toxic8yte/clipper.git
cd clipper
dotnet build clipper.slnx -c Release
dotnet run --project clipper/clipper.csproj -c Release
```

To enable AI, right-click the character and choose **Настройки LLM и промпты…**.

1. Select **OpenAI**, **Anthropic**, or **Gemini**.
2. Paste your provider's API key into the masked API-key field. **Получить API-ключ** opens the provider's key page.
3. The app loads the provider's text models using your key. Keep the recommended model, choose a loaded model or preset, or enter an exact API model ID. The built-in list stays available throughout.
4. Choose the speech language. Select a character and edit its personality under **Персонаж**; shared instructions and event prompts are under **Промпты**.
5. Click **Проверить подключение** to generate a test greeting with the current draft settings. This makes one real API request and may incur a charge.
6. Click **Сохранить** to save. **Отмена** discards unsaved changes. **Удалить ключ** clears the selected provider's key after you save.

These are direct provider **API-key connections**. Subscription sign-in/OAuth for ChatGPT, Claude, or Gemini is not implemented in this version; use the provider's API credentials.

### Claude connection troubleshooting

Some Anthropic keys can access multiple workspaces and require the `anthropic-workspace-id` header. Clipper detects this error, looks up accessible workspaces, and retries with the sole available workspace. If there are several, enter your intended `wrkspc_...` ID in **Claude Workspace ID**. Keys already scoped to a workspace can leave this field empty. Save settings to keep the resolved ID.

Loading the model catalog confirms API access but does not prove that generation has sufficient credits. Clipper reports insufficient API balance separately from invalid keys, missing workspace selection, and rate limits. Check **Plans & Billing** in your [Claude Console](https://platform.claude.com/) if the API reports a low credit balance.

The workspace behavior follows the [Anthropic workspace documentation](https://platform.claude.com/docs/en/manage-claude/workspaces). Provider catalogs use the official [OpenAI Models API](https://developers.openai.com/api/reference/resources/models/methods/list), [Claude Models API](https://platform.claude.com/docs/en/api/models/list), and [Gemini Models API](https://ai.google.dev/api/models). Model-list requests do not generate speech; connection tests do.

## Recommended models

| Provider | Default API model | Rationale |
| --- | --- | --- |
| OpenAI | `gpt-6-luna` | Efficient model for focused tasks; reasoning is disabled for short replies. |
| Anthropic | `claude-haiku-4-5` | Anthropic's fast, compact Claude option. |
| Google | `gemini-3.5-flash-lite` | Low latency and low cost; minimal thinking for quick speech. |

The defaults were checked against the [OpenAI model documentation](https://developers.openai.com/api/docs/models/gpt-6-luna), [Claude model catalog](https://platform.claude.com/docs/en/models/overview), and [Gemini model documentation](https://ai.google.dev/gemini-api/docs/models/gemini-3.5-flash-lite) on October 6, 2026. Availability and actual latency depend on your provider account and service conditions. Enter a custom ID when a provider updates its catalog.

## Controls

| Action | Behavior |
| --- | --- |
| Left click on the character | Generate a playful “you poked me” reply and a question about what you want. |
| Click and drag | Move the character without generating a click reply. |
| Right click → **Сказать что-нибудь** | Generate a fresh, short remark. |
| Right click → **Что я сейчас вижу?** | Generate a comment on the last observed external application; requires context sharing. |
| Right click → **Настройки LLM и промпты…** | Open provider, model, language, privacy, and prompt settings. |
| Right click → **Персонаж** | Switch character and save the selection immediately. |
| Right click → **Вернуться в угол** | Return to the bottom-right corner. |
| Right click → **Спрятаться в трей** | Hide and cancel pending speech. |
| Tray double click | Show the character again. |
| Tray menu → **Настройки LLM и промпты…** | Configure the app even while the character is hidden. |
| Menu → **Выйти** | Exit the application. |

The character sleeps after three minutes of inactivity. Most characters wake when you resume input; Metalcore automatically wakes only when FL Studio is active. Clicking a sleeping character always wakes it. Repeated clicks do not create a request queue. Explicit user actions take priority over background requests. Automatic AI application reactions have a 45-second global cooldown, including failed attempts, and a two-minute per-process cooldown modified by the character's behavior. Gopnique has no per-process delay, but the global API cooldown still applies. Goth Girl does not start automatic greetings, wake-up remarks, or application reactions; explicit clicks and menu commands still generate speech.

## Personality and prompts

| Character | Default voice | Upstream behavior |
| --- | --- | --- |
| Skrepysh / Скрепыш | Warm, curious paperclip with gentle office humor. | Normal reactions and wake behavior. |
| Goth Girl / Готичка | Reserved, dry wit; moonlight, rain, and theatrical melancholy. | Responds to explicit interaction; no automatic speech. |
| Gopnique / Гопник | Friendly, cheeky neighborhood banter and mild informal slang. | More frequent reactions, subject to the global API cooldown. |
| Metalcore / Металкорщик | Energetic riffs, rehearsal humor, and creative encouragement. | Automatic waking triggered by FL Studio; direct clicks can always wake it. |

Select a character through the right-click menu or **Персонаж** in settings. Each personality can be edited and reset independently with **Восстановить характер персонажа**. Appearance changes made in settings apply only after saving; switching through the right-click menu saves immediately. All six speech events use the selected personality in addition to shared instructions. On character changes, pending speech is canceled and recent dialogue is cleared so the previous character cannot answer afterward.

Speech bubble replies are limited to one or two short sentences and at most 180 characters, without formatting. The last five generated lines are included in subsequent requests to discourage repetition; they stay in memory and are cleared when settings or the character change or the app exits. Older saved settings acquire the new character defaults automatically; customized prompts, keys, model choices, and privacy preferences are preserved.

The **“Say something”** prompt is:

> The user selected 'Say something'. Surprise them with one delightful little remark: a character-specific observation, gentle office absurdity, tiny encouragement, or playful question. Use the suggested theme only as inspiration. Do not assume what the user is doing. Prefer an original conversational line over a generic productivity reminder.

A character-specific theme and a randomly selected conversational angle add variety without embedding prewritten dialogue. The left-click prompt asks the model to acknowledge the poke, sound amused and curious, and ask what the user wants. Edit event prompts and shared system instructions under **Промпты**; **Восстановить общие промпты** restores those defaults in the draft until you save, without resetting individual character personalities.

## Data and credentials

Wardrobe and local personality preferences are in %LOCALAPPDATA%/Clipper/style.json. AI settings are stored at `%LOCALAPPDATA%\ClipperAI\settings.dat`. The entire file, including keys and prompts, is encrypted using Windows DPAPI with `CurrentUser` scope. It is tied to your Windows account and should not be copied between users. Reset settings by closing Clipper and removing that file.

Chat sends your message and up to six previous exchanges to the selected provider. Click a speech bubble to chat. The microphone transcribes Russian locally with Vosk using the bundled model in EXE/MSI or a one-time model download in the portable ZIP. Review the text and press Enter to send. Scroll over the character to resize it from 30% to 150%. Chat replies can exceed the bubble limit.

API requests go directly to the selected provider. They contain your configured prompts, chosen language, event description, and up to five recent character replies. OpenAI requests set `store: false`. When context sharing is enabled, requests can also contain the foreground process name and up to 160 characters of its window title. Titles may include document names, chat names, or other private information. No screenshots, file contents, executable paths, or clipboard contents are sent.

Context sharing and automatic application reactions are separate switches, both off by default. Automatic application reactions require both switches to be enabled. Status labels such as loading, missing credentials, and connection errors are ordinary application UI and are kept separate from generated character dialogue. If generation fails, the app reports the error instead of inventing a fallback reply.

## Checks

The Windows tests use simulated HTTP responses and run without API keys or paid services.

```powershell
dotnet run --project tests/Clipper.Tests -c Release
```

It checks provider endpoints/authentication/payloads, response parsing, hidden thinking blocks, error sanitization, cancellation, reply length, context privacy, encrypted settings round trips, corrupt-settings recovery, and settings-window provider switching. It does not validate live provider availability or generated reply quality. Use the in-app connection test for your own account.

Add `-- --render` to include character and settings rendering. The tests also cover model-catalog pagination, text-model filtering, fallback presets, preserved selections, stale responses, workspace auto-resolution, separate billing errors, all twelve sprite sets, character policies, personality migration, and character switching in the main window. To explicitly diagnose Claude with your current Windows user's encrypted key, run `dotnet run --project tests/Clipper.Tests -c Release -- --check-claude`. This opt-in command loads the real model list and makes one short generation request that may incur an API charge; it never prints credentials or generated content. Normal test runs remain offline.

## Publish a portable Windows build

```powershell
dotnet publish clipper/clipper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/ClipperAI-win-x64
```

Run `artifacts/ClipperAI-win-x64/clipper.exe`. Keep its **Assets**, **Archetypes** and **Data** folders alongside the executable. The build includes the .NET runtime, so the target machine does not need a separate .NET installation. GitHub Actions packages a Windows x64 ZIP and SHA-256 checksum using clipper/publish-beta.ps1.

## Project layout

The WPF host in `clipper/` owns XAML, windows, animations and the tray. `App.xaml.cs` wires the services. The solution contains four libraries.

| Project | Responsibility |
| --- | --- |
| [Domain](clipper/Domain) | Character definitions, behavior, states and local reaction data |
| [Application](clipper/Application) | Companion lifecycle, speech, chat, dictation and service contracts |
| [Infrastructure](clipper/Infrastructure) | Windows APIs, persistence, provider clients, microphone and Vosk |
| [Presentation](clipper/Presentation/ViewModels) | Platform-independent view models, commands and editable drafts |

To add a provider, implement [ILlmProvider](clipper/Application/Services/LlmService.cs) with a stable ID, an HTTPS key URL and model presets. Register the adapter in [BuiltInProviders.Create](clipper/Infrastructure/Services/AI/BuiltInProviders.cs) and rebuild. The first model is the default. The settings editor uses the same registration. See [the architecture guide in Russian](clipper/ARCHITECTURE.md) and [the offline test provider](tests/Clipper.Tests/LayerChecks.cs).

## Upstream attribution

LLM integration and provider tests from [DNAshx/clipper](https://github.com/DNAshx/clipper). Git history preserves the original contributions.
