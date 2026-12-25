# سِجِل (Sijil) — notes for Claude

Osama's personal "second brain" app: prayers with escalating reminders, agenda and tasks, notes,
daily Quran wird with tafsir, reports, an encrypted vault, Google Drive sync and a Claude/Duet bridge.
He talks in Syrian Arabic; UI text is Levantine Arabic, code and comments are English.

## How changes ship
- Every push to `main` runs `.github/workflows/release.yml`: tests → signed APK → GitHub release `v1.0.{run}`.
  The app offers the update itself (`UpdateChecker`). So: **only push code that builds and passes tests.**
- A failed run opens an issue titled `فشل … · #N` with the errors. Read it at
  https://github.com/OsamaAlRashed/Sijil/issues and fix from there (the Actions logs need a sign-in).
- Never touch `build/android/sijil.keystore.enc`, the signing alias, or `ApplicationId`: changing any of them
  breaks updating over the installed app.
- Write the commit message as release notes he'll read: short, Arabic, what changed for him.

## Talking to Sijil from a chat (Google Drive connector)
- Use the Drive account Sijil syncs to (he has two connected; the one with a `Sijil` folder).
- Read `Sijil/claude/today.md` for his day. Put request files in the same `Sijil/claude` folder.
- Requests need "نفّذ الطلبات يلي بيبعتها Claude" on in Settings (it asks Google for drive.readonly then; off by default
  so other users only grant the non-sensitive drive.file).
- To add something: `create_file` a NEW text file titled `SijilRequest <yyyy-MM-dd HHmm>`, one request per line
  (`موعد بكرا 5 مع أحمد`, `مهمة …`, anything else becomes a note). Never edit Sijil's files: the connector can't, and Sijil
  records each request file as handled (`claude.request.handled`), so a file runs once.
- today.md may list «أوامر ما فهمها سِجِل» as `` `#3f9a2` raw text ``. Answer each with a request line `#3f9a2 <command Sijil parses>`
  (forms are listed right there in today.md). That runs it and clears it from the queue (`commands.resolved`).
- 🎙 lines there are spoken commands: the text is the phone's transcript (Levantine speech recognition), so fix mishearings
  (e.g. «مو عيد» = موعد) and answer with `#code <command>` like the others. A 🎙 with no text can't be answered: leave it.
- When the parser misses a phrasing, also add it to `ReminderPhrasingTests`/`CommandParserTests` and teach `CommandParser`.

## Code style (match his NuGet packages: EasyRefreshToken, EasyDriveFilesManager)
- Folders per project: Abstractions, Services, Models, Events, Options, DependencyInjection.
- Expected failures return `SijilResult<T>` (Success/Failed, implicit from T). Exceptions are for bugs.
- Time only through `IDateTimeProvider`. Registration through `AddSijilX()` extensions.
- Everything is an event: `[SijilEvent("stream.action")]` records appended to the event store, state is replayed.
  Imports are idempotent (that is what makes multi-device sync safe). Never edit or delete events.
- `Sijil.Vault` stays isolated: nothing references it, it is synced only as the already-encrypted file.
- Work chats and work email never come into this app.
- Directory.Build.props: nullable, warnings as errors (except Sijil.App), XML docs on public API.
- Tests: xUnit, `_sut`, `// Arrange // Act // Assert`, names like `Method_Should_When`. Add a test with every fix.

## Layout
- `src/Sijil.Core` event store, results, clock · `Sijil.Prayer` times (offline, Dubai method tuned to IACAD) and reminders
- `Sijil.Agenda` appointments + tasks + repeating reminders (`Reminders/`) · `Sijil.Notes` · `Sijil.Quran` wird + bundled text/tafsir · `Sijil.Reports`
- `Sijil.Commands` Arabic command parser · `Sijil.Sync` Drive/folder sync + Claude bridge · `Sijil.Vault`
- `Sijil.Storage.Sqlite` · `Sijil.App` MAUI Blazor Hybrid (RTL; design system in `wwwroot/css/sijil.css`)
- Design reference: the "سِجِل — تصميم التطبيق" artifact.

## Not yet
Expenses (deferred by Osama). Biometric vault unlock. Windows notifications.
