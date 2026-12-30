# PixSmith.MindRecord

Open-source (MIT) Android app, .NET 10 MAUI, no backend. The user picks or shares an MP3 → it is
transcribed by a Whisper-compatible API → the user's prompt runs over the transcript on an
OpenAI-compatible chat API → a Markdown note is written to a folder they chose (e.g. an Obsidian vault).

## Commands

```bash
dotnet build PixSmith.MindRecord.slnx
dotnet test                                  # tests/PixSmith.MindRecord.UnitTests
dotnet test --filter "FullyQualifiedName~RecordingProcessor"
```

Core, Storage and the tests build with any .NET 10 SDK. The app needs an SDK with the
`maui-android` workload (Fedora's distro SDK can't install workloads), JDK 17/21 (`JAVA_HOME`)
and the Android SDK (`ANDROID_HOME`, default `~/Android/Sdk`).

```bash
scripts/android.sh run           # build (Debug), install and start on the connected phone
scripts/android.sh run --logs    # ...and follow the app's log
scripts/android.sh logs          # follow the log of the running app
scripts/android.sh devices       # what adb sees
```

In VS Code (C# Dev Kit + .NET MAUI extensions): F5 with **MindRecord (Android phone)** builds,
installs and attaches the debugger (`.vscode/launch.json`, `.vscode/tasks.json`).

## CI

`.github/workflows/ci.yml` runs on pushes to `main` and on pull requests: the unit tests, a Release
build of the Android app (which trims, like a real release) uploaded as an APK artifact, and
`scripts/ci/check-vulnerable.sh` on every project. Actions are pinned to commit SHAs; Dependabot
(`.github/dependabot.yml`) updates them and the NuGet packages, but never to FluentAssertions 8+
(commercial licence). The CI APK is signed with a throwaway debug key: it is for sideloading, not
for release. Release signing will use GitHub Actions secrets only.

## Architecture

| Project | What | May reference |
|---|---|---|
| `src/PixSmith.MindRecord.Core` | Contracts (`IRecordingSource`, `ITranscriber`, `ISummarizer`, `IDestination`, `IProcessingStore`), the `RecordingProcessor` pipeline, the Whisper and chat-completions HTTP clients, Markdown output, `Result<T>` | BCL only. No packages, no MAUI |
| `src/PixSmith.MindRecord.Storage` | `SqliteProcessingStore` (Microsoft.Data.Sqlite) | Core |
| `tests/PixSmith.MindRecord.UnitTests` | Tests for both; the processor tests use the real SQLite store on a temp file | Core, Storage |
| `src/PixSmith.MindRecord.App` | MAUI, Android only. Pages, `ProcessingCoordinator`, `Inbox` (the `IRecordingSource`), `AppSettings`, and in `Platforms/Android` the SAF pickers, `SafFolderDestination` and share handling. DI composition root | everything |

Core is this repo's Domain + Application layer in one project; it is called Core, not Domain, because it holds the use case and HTTP clients too.

## Key design points

- **No double processing.** A recording is keyed by the SHA-256 of its bytes, not its URI or name, so a re-share or a copy is recognised. `TryClaimAsync` takes a lease in a `BEGIN IMMEDIATE` transaction; a crashed run's lease expires after `RecordingProcessor.LeaseDuration`.
- **Retries resume.** The transcript and summary are saved as each step finishes, so a retry never re-uploads audio or re-pays for a summary. Both are cleared once the note is written. `Force` (a manual retry) reuses the transcript but always re-summarises.
- **Transient vs permanent.** Every expected failure is an `Error` with `IsTransient`. Only transient ones get an automatic `NextAttemptAt` (`RetryPolicy`). Map new HTTP failures in `OpenAiHttp.MapFailure`.
- **Label outgoing data.** Every step exposes `DataEgress? Egress` (null = stays on the phone), and `ProcessingProgress` carries it while it is sending. A new step that sends data must set it; the UI must show it.
- **http:// is allowed, with a warning.** `ServiceEndpoint.SecurityWarning` is set for every non-https address; the UI must show it. Android cleartext traffic must be enabled in the app's network security config for this to work.
- **API keys.** Only in SecureStorage (excluded from backups), passed in as `ApiKey`, whose `ToString()` is `***`. Never store a key in SQLite, settings or logs. `ApiKey.Reveal()` is internal on purpose.
- **Privacy.** The real file name is never uploaded (`WhisperApiTranscriber.UploadFileName`). No telemetry, no analytics, no crash reporting that sends data.
- **Android storage.** Sources and destinations use content URIs and the Storage Access Framework (persisted folder permission), never `System.IO` paths. `IRecordingSource.OpenReadAsync` must return a fresh stream each call (the processor reads the file twice).
- **Trimming.** Core and Storage are marked trimmable/AOT-compatible; use source-generated `System.Text.Json` (see `ChatJsonContext`), not reflection-based serialization.
- **Schema.** `SqliteProcessingStore` versions its schema with `PRAGMA user_version`; add a new `if (version < N)` step, never edit an old one. `ProcessingStatus` values are stored as integers: never renumber.
- **Release signing.** The signing key lives only in GitHub Actions secrets; never commit a keystore or its passwords.

## App specifics

- **Inbox.** A picked or shared file is copied into app-private `inbox/` at once, because a share's URI permission ends with the activity. The copy is the source for every attempt and is deleted once the note is written. `RecordingInfo.SourceId` is the inbox ID, which is how list rows join store records.
- **One runner.** `ProcessingCoordinator` processes one recording at a time while the app is open (on start, after a pick/share/save, and every minute for due retries), and calls `ReleaseAllLeasesAsync` on start. Nothing runs in the background yet, so a long upload can be cut off if Android kills the app.
- **Backups.** `Platforms/Android/Resources/xml/backup_rules.xml` and `data_extraction_rules.xml` exclude SecureStorage, the database and the inbox. The SecureStorage file name contains the application ID, so update both if `ApplicationId` changes.
- **Cleartext.** `network_security_config.xml` allows http:// for every host; the warning in the UI is the safeguard.

## Later (not built yet)

Background folder checks (`IProcessingStore.ListDueForRetryAsync` is ready for them), on-phone Whisper (an `ITranscriber` with `Egress = null`), a separate companion app for Bluetooth recorder sync.
