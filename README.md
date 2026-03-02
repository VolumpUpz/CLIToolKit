# SearchFileInFolder

A .NET 10 CLI tool that searches for patterns inside `.dat` files within a folder (recursively) and stores the results in a SQL Server database.

## Features

- 🔍 **Two search modes**: plain string `contains` (case-insensitive) or compiled `regex`
- 📡 **Channel-based producer/consumer** — a bounded `System.Threading.Channels` pipeline replaces raw parallel loops: one producer enqueues files, N configurable workers process them concurrently
- ⚙️ **Configurable worker count** — set `AppSettings:ChannelWorker` in `appsettings.json` (defaults to 4)
- 🗂️ **Configurable file extensions** — file types to search are defined in `appsettings.json` (`AppSettings:FilterExtensionFiles`)
- 📂 **Live file support** — files opened with `FileShare.ReadWrite` so actively written files (e.g. live logs) can be searched without errors
- 🔢 **Rich results** — every match captures the relative folder path, file name, matched pattern, line number, and full line content
- ⚠️ **Separate error reporting** — file read errors are collected and displayed as a second JSON block, independent of successful results
- 🗄️ **SQL Server persistence** — results are upserted into a dedicated table per run using `SqlBulkCopy` (batch size: 10 000)
- 🎨 **Colored console logging** with timestamps (`INFO`, `SUCCESS`, `WARNING`, `ERROR`)
- 🌀 **Animated spinner** shown during the search
- 📦 **JSON output** printed to the console after the search completes

## Project Structure

```
SearchFileInFolder.sln
├── SearchFileInFolder/          # CLI entry point
│   ├── Program.cs               # Command definition and orchestration
│   ├── Logger.cs                # Thread-safe colored console logger
│   ├── Channels/
│   │   └── FileSearchChannel.cs # Bounded channel: 1 producer + N workers
│   ├── Models/
│   │   └── SearchMatchResult.cs # ViewModel for successful match results (JSON output)
│   └── Services/
│       ├── SpinnerService.cs    # Animated terminal spinner (IDisposable)
│       └── SqlService.cs        # SQL Server table creation, delete, bulk insert
└── CoreUtils/                   # Shared class library
    ├── appsettings.json         # Application configuration (copied to output)
    ├── Configurations/
    │   └── AppConfiguration.cs  # IConfiguration builder (JSON + secrets + env vars)
    ├── Enums/
    │   └── SearchMode.cs        # Contains | StartsWith | EndsWith | Exact | Regex
    ├── Extensions/
    │   └── OptionExtensions.cs  # System.CommandLine fluent helpers
    ├── Models/
    │   ├── AppSettings.cs       # Strongly-typed config model (FilterExtensionFiles, ChannelWorker)
    │   └── SearchFileResult.cs  # Search result with optional ErrorMessage (JSON-ignored when null)
    └── Services/
        └── FileStreamService.cs # Async line-by-line file reader, matcher, and relative path resolver
```

## Prerequisites

| Requirement | Version |
|---|---|
| .NET SDK | 10.0+ |
| SQL Server | Any edition (local or remote) |

## Configuration

`appsettings.json` lives in the `CoreUtils` project and is automatically copied to the build output directory (`PreserveNewest`). Edit it there:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Database=YourDb;Trusted_Connection=True;TrustServerCertificate=True;"
  },
  "AppSettings": {
    "FilterExtensionFiles": [".dat", ".sql", ".go", ".ps1", ".py", ".txt"],
    "ChannelWorker": 6
  }
}
```

| Key | Description | Default |
|---|---|---|
| `FilterExtensionFiles` | File extensions to include in the search (case-insensitive) | `[]` |
| `ChannelWorker` | Number of concurrent consumer workers in the channel pipeline | `4` |

### Configuration priority (highest → lowest)

| Source | Notes |
|---|---|
| Environment variables | `ConnectionStrings__DefaultConnection=...` |
| `appsettings.{DOTNET_ENVIRONMENT}.json` | e.g. `appsettings.Development.json` |
| User Secrets | Recommended for local development |
| `appsettings.json` | Base defaults |

**User Secrets** — both projects have User Secrets configured independently:

```bash
# CoreUtils project secrets
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=...;Database=...;" --project CoreUtils

# SearchFileInFolder project secrets
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=...;Database=...;" --project SearchFileInFolder
```

## Installation

```bash
git clone <repository-url>
cd SearchFileInFolder
dotnet build
```

## Usage

### Run with `dotnet run`

```bash
dotnet run --project SearchFileInFolder -- --path <folder> --mode <mode> --search <pattern>
```

### Publish as a self-contained executable

```bash
dotnet publish SearchFileInFolder -c Release -r win-x64 --self-contained true -o ./publish
./publish/SearchFileInFolder.exe --path <folder> --mode <mode> --search <pattern>
```

### Options

| Option | Required | Description |
|---|---|---|
| `--path` | ✅ | Absolute or relative path to the folder to search |
| `--mode` | ✅ | `contains` (case-insensitive) or `regex` — value is case-insensitive |
| `--search` | ✅ | The string to find or the regex pattern to match |

### Examples

**Contains search** — find all `.dat` files containing the word `ERROR` (case-insensitive):

```bash
dotnet run --project SearchFileInFolder -- --path "C:\Logs" --mode contains --search "ERROR"
```

**Regex search** — find lines matching an IP address pattern:

```bash
dotnet run --project SearchFileInFolder -- --path "C:\Logs" --mode regex --search "\b\d{1,3}(\.\d{1,3}){3}\b"
```

**Using environment variable for environment override:**

```bash
set DOTNET_ENVIRONMENT=Development
dotnet run --project SearchFileInFolder -- --path "C:\Logs" --mode contains --search "WARN"
```

## How It Works

1. **Startup** — configuration is loaded (`appsettings.json` + User Secrets + environment variables) before any CLI action runs, resolving: connection string, allowed file extensions (`FilterExtensionFiles`), and worker count (`ChannelWorker`). If `ChannelWorker` is not set or is `≤ 0`, it defaults to `4`.
2. **Validation** — CLI validates `--path` existence, `--mode` allowed values, and regex syntax before any file I/O. The regex is compiled once (`RegexOptions.Compiled`) and shared across all workers.
3. **Channel pipeline** (`FileSearchChannel`) — a bounded `System.Threading.Channels` pipeline with capacity `100` and `FullMode.Wait`:
   - **Producer** (1 task) — enumerates all files under `--path` recursively, filters by `FilterExtensionFiles`, and writes each path into the channel. Marks the channel complete when done.
   - **Consumers** (N workers from `ChannelWorker`) — each worker reads from the channel concurrently. For every file, `FileStreamService.FileStreamSearchInFileAsync` streams it line by line using `FileOptions.Asynchronous | FileOptions.SequentialScan` and `FileShare.ReadWrite`. All tasks are awaited together via `Task.WhenAll`.
4. **Result model** — every match from `FileStreamService` is a `SearchFileResult` with:
   - **`Path`** — folder path relative to `--path` (computed by `GetProjectRelativeFolder`)
   - **`FileName`** — file name only
   - **`SearchPattern`** — the matched text
   - **`LineNumber`** — 1-based line number of the match
   - **`LineContent`** — full content of the matched line
   - **`ErrorMessage?`** — populated only on file read errors; `null` for successful matches (JSON-ignored when null)
5. **Deduplication & splitting** — channel results are split into two `ConcurrentDictionary` stores:
   - `uniqueDict` — successful matches, keyed by `(Path, FileName, SearchPattern, LineNumber)`, stored as `SearchMatchResult`
   - `uniqueErrorDict` — error entries (non-null `ErrorMessage`), stored as `SearchFileResult`
6. **SQL persistence** — if matches exist:
   - `search_file_in_folder` table is created if it does not exist (checked via `sys.tables`), with columns `Path`, `FileName`, `SearchPattern`, `LineNumber`, `LineContent`.
   - Previous rows with the same `SearchPattern` are deleted.
   - All results are bulk-inserted using `SqlBulkCopy` with `TableLock` and a batch size of 10 000. Column mappings are resolved dynamically via reflection.
7. **Output** — successful matches are printed as indented JSON. If any file errors occurred, they are printed as a separate JSON block prefixed with `[ERROR] Search results error:`.

## Output

Console output example:

```
[2025-01-01 12:00:00.000] [INFO] Starting search in folder: C:\Logs , Mode:regex , search word : ERROR
[2025-01-01 12:00:00.001] [INFO] Using 6 worker(s) for processing files.

[2025-01-01 12:00:00.050] [INFO] Compiled regex pattern: ERROR
[2025-01-01 12:00:00.051] [INFO] Table is Ready
[2025-01-01 12:00:00.120] [INFO] Removed records successfully: 'ERROR'.
[2025-01-01 12:00:00.200] [INFO] Inserted 3 records successfully.

[SUCCESS] Search results:

[
  {
    "Path": "Logs\\",
    "FileName": "app.dat",
    "SearchPattern": "ERROR",
    "LineNumber": 42,
    "LineContent": "2025-01-01 12:00:00 ERROR Something went wrong"
  }
]

[ERROR] Search results error:

[
  {
    "Path": "Logs\\",
    "FileName": "locked.dat",
    "SearchPattern": "",
    "LineNumber": 0,
    "LineContent": "",
    "ErrorMessage": "The process cannot access the file because it is being used by another process."
  }
]

Search completed.
```

### Log levels

| Level | Color | Meaning |
|---|---|---|
| `INFO` | Blue | General progress messages |
| `SUCCESS` | Green | Operation completed successfully |
| `WARNING` | Yellow | No matches found or non-critical issues |
| `ERROR` | Red | File read errors or unexpected exceptions |

## Dependencies

### SearchFileInFolder

| Package | Version | Purpose |
|---|---|---|
| `System.CommandLine` | 2.0.3 | CLI argument parsing and validation |
| `Microsoft.Data.SqlClient` | 7.0.0-preview3 | SQL Server data access and bulk copy |
| `Microsoft.Extensions.Configuration.*` | 10.0.3 | Configuration pipeline |

### CoreUtils

| Package | Version | Purpose |
|---|---|---|
| `System.CommandLine` | 2.0.3 | Fluent option extension helpers |
| `Microsoft.Extensions.Configuration.*` | 10.0.3 | `AppConfiguration.Build()` implementation |
