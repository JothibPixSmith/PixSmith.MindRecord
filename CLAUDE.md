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

The MAUI app project doesn't exist yet; Core and Storage build and test on any OS with the .NET 10 SDK.

## Architecture

| Project | What | May reference |
|---|---|---|
| `src/PixSmith.MindRecord.Core` | Contracts (`IRecordingSource`, `ITranscriber`, `ISummarizer`, `IDestination`, `IProcessingStore`), the `RecordingProcessor` pipeline, the Whisper and chat-completions HTTP clients, Markdown output, `Result<T>` | BCL only. No packages, no MAUI |
| `src/PixSmith.MindRecord.Storage` | `SqliteProcessingStore` (Microsoft.Data.Sqlite) | Core |
| `tests/PixSmith.MindRecord.UnitTests` | Tests for both; the processor tests use the real SQLite store on a temp file | Core, Storage |
| (later) the MAUI app | UI, Android source/destination implementations, SecureStorage, DI composition root | everything |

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

## Later (not built yet)

Background folder checks (`IProcessingStore.ListDueForRetryAsync` is ready for them), on-phone Whisper (an `ITranscriber` with `Egress = null`), a separate companion app for Bluetooth recorder sync.
